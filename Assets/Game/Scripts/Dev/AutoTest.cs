#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Yol
{
    /// Four-process playtest for development builds: Tools/playtest.sh starts one host and three
    /// clients with "-autotest host|join|reject -out folder". It feeds GameInput and checks results.
    [DefaultExecutionOrder(200)]
    public class AutoTest : MonoBehaviour
    {
        InputFrame next;
        string outDir, role;
        int failures;
        Func<(Vector3 pos, Vector3 target)> shotCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, "-autotest");
            if (i < 0) return;
            var t = new GameObject("AutoTest").AddComponent<AutoTest>();
            DontDestroyOnLoad(t.gameObject);
            t.role = a[i + 1];
            t.outDir = a[Array.IndexOf(a, "-out") + 1];
            GameInput.Override = t.Take;
            // Same playtest over Steam's sockets instead of Unity's.
            if (a.Contains("-steamsockets")) GameSession.TestTransport = nm =>
            {
                var steam = nm.gameObject.AddComponent<SteamTransport>();
                steam.TestPort = GameSession.Port + 1;
                nm.NetworkConfig.NetworkTransport = steam;
            };
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
        }

        InputFrame Take()
        {
            var f = next;
            next.Interact = next.Jump = next.Recover = false;
            next.Look = Vector2.zero;
            return f;
        }

        Player Me => Player.Local;
        Car Car => GameSession.Cars[0];

        void Log(string s) => Debug.Log($"[TEST {role}{(Me ? Me.Slot.ToString() : "")}] {s}");

        void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Log((ok ? "PASS " : "FAIL ") + what);
        }

        IEnumerator Until(Func<bool> f, float timeout, string what)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (!f() && Time.realtimeSinceStartup < end) yield return null;
            Check(f(), what);
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, name + ".png"));
            yield return null;
            yield return null;
        }

        IEnumerator Outside(string name, Vector3 pos, Vector3 target)
        {
            shotCamera = () => (Car.transform.TransformPoint(pos), Car.transform.TransformPoint(target));
            Me.Body.SetOwnerView(false);
            yield return null;
            yield return Shot(name);
            shotCamera = null;
            Me.Body.SetOwnerView(true);
        }

        void LateUpdate()
        {
            if (shotCamera == null) return;
            var (p, t) = shotCamera();
            Camera.main.transform.SetPositionAndRotation(p, Quaternion.LookRotation(t - p));
        }

        IEnumerator WalkTo(Vector3 carLocal, float timeout = 8)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (Time.realtimeSinceStartup < end)
            {
                Vector3 d = Car.transform.TransformPoint(carLocal) - Me.transform.position;
                d.y = 0;
                if (d.magnitude < .3f) break;
                Me.LookAt(Camera.main.transform.position + d.normalized * 5);
                next.Move = new Vector2(0, d.magnitude > 1 ? 1 : .5f);
                yield return null;
            }
            next.Move = Vector2.zero;
            Vector3 left = Car.transform.TransformPoint(carLocal) - Me.transform.position;
            left.y = 0;
            Check(left.magnitude < .6f, $"walked to {carLocal} (off by {left.magnitude:0.00} m)");
        }

        IEnumerator Use(Func<Vector3> at, string prompt)
        {
            float end = Time.realtimeSinceStartup + 4;
            while (Me.Prompt != prompt && Time.realtimeSinceStartup < end) { Me.LookAt(at()); yield return null; }
            Check(Me.Prompt == prompt && Me.PromptUsable, $"prompt '{prompt}' (saw '{Me.Prompt}')");
            next.Interact = true;
            yield return null;
        }

        static float Side(int seat) => seat % 2 == 0 ? -1 : 1;
        Vector3 DoorSpot(int seat) => new(Side(seat) * 1.75f, 0, Car.SeatAnchors[seat].localPosition.z - .25f);
        Vector3 DoorPanel(int seat) => Car.HandlesOutside[seat].position;
        Vector3 Gap(int seat) => Car.transform.TransformPoint(new Vector3(Side(seat) * 1.6f, .75f, Car.SeatAnchors[seat].localPosition.z - .25f));

        IEnumerator GetIn(int seat, bool photos)
        {
            yield return WalkTo(DoorSpot(seat));
            yield return Use(() => DoorPanel(seat), "Kapıyı aç");
            if (photos) { yield return new WaitForSeconds(.25f); yield return Shot($"s{seat}_1_reach"); }
            yield return Until(() => Car.IsDoorOpen(seat), 2, "door opened");
            yield return new WaitForSeconds(.5f);
            yield return Use(() => Car.SeatAnchors[seat].position + Vector3.up * .15f, seat == 0 ? "Direksiyona geç" : "Koltuğa otur");
            yield return Until(() => Me.Car == Car && Me.SeatIndex == seat, 2, $"seated in {seat}");
            yield return new WaitForSeconds(.8f);
            yield return Use(() => DoorPanel(seat), "Kapıyı kapat");
            if (photos) { yield return new WaitForSeconds(.2f); yield return Shot($"s{seat}_2_close"); }
            yield return Until(() => !Car.IsDoorOpen(seat), 2, "door closed from inside");
        }

        IEnumerator GetOut(int seat)
        {
            yield return Use(() => DoorPanel(seat), "Kapıyı aç");
            yield return Until(() => Car.IsDoorOpen(seat), 2, "door opened from inside");
            yield return new WaitForSeconds(.5f);
            yield return Use(() => Gap(seat), "Arabadan in");
            yield return Until(() => !Me.Car, 2, "got out");
            yield return new WaitForSeconds(.7f);
            Vector3 local = Car.transform.InverseTransformPoint(Me.transform.position);
            Check(Mathf.Abs(local.x) > 1.05f && Mathf.Abs(local.y) < .8f, $"standing beside the car at {local}");
            yield return Use(() => DoorPanel(seat), "Kapıyı kapat");
            yield return Until(() => !Car.IsDoorOpen(seat), 2, "door closed from outside");
        }

        IEnumerator DriveRoad(float seconds, float cruise)
        {
            var road = FindFirstObjectByType<RoadPath>();
            int n = road.Points.Length, start = road.Nearest(Car.transform.position);
            int dir = Vector3.Dot(road.Points[(start + 1) % n] - road.Points[start], Car.transform.forward) > 0 ? 1 : -1;
            float end = Time.realtimeSinceStartup + seconds, top = 0, off = 0, tilt = 0;
            while (Time.realtimeSinceStartup < end)
            {
                int i = road.Nearest(Car.transform.position);
                Vector3 t = Car.transform.InverseTransformPoint(road.Points[(i + dir * 2 + n) % n]);
                float v = Car.ForwardSpeed;
                next.Move = new Vector2(Mathf.Clamp(Mathf.Atan2(t.x, t.z) * 2.4f, -1, 1), Mathf.Clamp((cruise - v) * .5f, -1, 1));
                top = Mathf.Max(top, v);
                tilt = Mathf.Max(tilt, Vector3.Angle(Car.transform.up, Vector3.up));
                Vector3 o = road.Points[i] - Car.transform.position;
                o.y = 0;
                off = Mathf.Max(off, o.magnitude);
                yield return null;
            }
            Check(top > cruise * .8f, $"reached {top * 3.6f:0} km/h");
            Check(off < 9 && tilt < 30, $"stayed near the road (max {off:0.0} m from a point), tilt {tilt:0} deg");
            float t0 = Time.realtimeSinceStartup;
            Vector3 p0 = Car.transform.position;
            while (Car.ForwardSpeed > .3f && Time.realtimeSinceStartup < t0 + 6) { next.Move = new Vector2(0, -1); yield return null; }
            next.Move = Vector2.zero;
            next.Handbrake = true;
            Check(Car.Velocity.magnitude < 1.5f, $"stopped in {Time.realtimeSinceStartup - t0:0.0} s, {Vector3.Distance(p0, Car.transform.position):0} m");
        }

        /// Passenger comfort: the eye must be steady relative to the car, and the car must move evenly.
        IEnumerator Ride(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds, worst = 0, jerk = 0;
            int frames = 0, stalls = 0;
            Vector3 last = Car.transform.position;
            float lastV = -1;
            while (Time.realtimeSinceStartup < end)
            {
                yield return new WaitForEndOfFrame();
                if (Me.SeatIndex < 0) { Check(false, "stayed in the seat"); yield break; }
                Vector3 hip = Car.transform.InverseTransformPoint(Me.transform.TransformPoint(Me.Body.HipsBind));
                worst = Mathf.Max(worst, Vector3.Distance(hip, Car.SeatAnchors[Me.SeatIndex].localPosition));
                float v = Vector3.Distance(last, Car.transform.position) / Time.deltaTime;
                if (lastV > 4) { jerk += Mathf.Abs(v - lastV) / lastV; frames++; if (v < lastV * .3f) stalls++; }
                lastV = v;
                last = Car.transform.position;
            }
            Check(worst < .02f, $"locked to seat (max drift {worst * 1000:0.0} mm)");
            Check(frames > 0 && jerk / frames < .03f && stalls < frames * .02f, $"smooth ride ({(Car.IsOwner ? "own physics" : "synced")}): {jerk / Mathf.Max(1, frames) * 100:0.0}% speed change per frame, {stalls}/{frames} stalls");
        }

        IEnumerator Start()
        {
            yield return new WaitForSeconds(1);
            if (role == "solo") { yield return Solo(); Finish(); yield break; }
            if (role == "steamroom") { yield return RealRoom(); Finish(); yield break; }
            if (role.StartsWith("spawn")) { yield return SpawnStress(role == "spawnhost"); Finish(); yield break; }
            if (role == "host") { yield return Shot("title"); GameSession.Instance.HostLan(); }
            else GameSession.Instance.JoinLan("127.0.0.1");
            if (role == "reject")
            {
                yield return Until(() => GameSession.LastMessage != null, 20, "fifth player refused");
                Log("message: " + GameSession.LastMessage);
                yield return new WaitForSeconds(1.5f);
                yield return Shot("reject");
                Finish();
                yield break;
            }
            yield return Until(() => Me && Player.All.Count == 4, 40, "four players connected");
            int me = Me.Slot;
            Check(Player.All.Select(p => p.Slot).Distinct().Count() == 4, "unique slots");
            Check(Vector3.Distance(Me.transform.position, GameSession.SpawnPoint(me)) < 1, "spawned at own point");
            yield return new WaitForSeconds(1.2f);
            Log($"car at {Car.transform.position} ride height {Car.WheelMeshes[0].localPosition.y:0.000}");
            yield return Shot($"s{me}_0_spawn");
            if (me == 3) yield return Outside("out_spawn", new Vector3(5.5f, 2.6f, 5.5f), new Vector3(0, .8f, 0));
            yield return new WaitForSeconds(me * .5f);
            yield return GetIn(me, true);
            yield return Until(() => Enumerable.Range(0, 4).All(i => Car.Occupant(i) && !Car.IsDoorOpen(i)), 20, "everyone in, doors shut");

            // --- first drive: slot 0 (the host) at the wheel ---
            if (me == 0)
            {
                Check(Car.IsOwner, "driver owns the car");
                StartCoroutine(Photos0());
                StartCoroutine(Ride(12));
                yield return DriveRoad(16, 15);
            }
            else
            {
                Check(!Car.IsOwner, "passenger does not own the car");
                yield return Until(() => Car.Velocity.magnitude > 4, 8, "car moving here too");
                if (me == 1) Me.LookAt(Car.SeatAnchors[0].position + Vector3.up * .62f);
                else if (me == 2) Me.LookAt(Car.SeatAnchors[1].position + Vector3.up * .55f);
                else Me.LookAt(Car.SeatAnchors[3].position + Car.transform.forward * .45f);
                yield return new WaitForSeconds(.3f);
                yield return Shot($"s{me}_3_ride");
                if (me == 3)
                {
                    yield return Outside("out_drive", new Vector3(-3.4f, 1.9f, 4.6f), new Vector3(0, .9f, .2f));
                    yield return Outside("out_side", new Vector3(-2.5f, 1.55f, .5f), new Vector3(0, 1f, .1f));
                }
                yield return Ride(6);
                yield return Until(() => Car.Velocity.magnitude < .3f, 25, "car stopped here too");
            }
            yield return new WaitForSeconds(.5f + me * .3f);
            yield return GetOut(me);
            next.Handbrake = false;
            yield return Until(() => Enumerable.Range(0, 4).All(i => !Car.Occupant(i) && !Car.IsDoorOpen(i)), 20, "everyone out, doors shut");

            // --- second drive: slot 1 (a client) takes the wheel, then drops out at speed ---
            if (me == 1)
            {
                yield return WalkTo(new Vector3(1.9f, 0, 3.1f));
                yield return WalkTo(new Vector3(-1.9f, 0, 3.1f));
                yield return GetIn(0, false);
                yield return Until(() => Car.IsOwner, 2, "client driver owns the car");
                yield return DriveRoad(7, 12);
                next.Handbrake = false;
                Log($"car parked at {Car.transform.position}");
                yield return new WaitForSeconds(1.5f);
                float end = Time.realtimeSinceStartup + 3;
                while (Time.realtimeSinceStartup < end) { next.Move = Vector2.up; yield return null; }
                Log($"quitting at {Car.ForwardSpeed * 3.6f:0} km/h");
                Finish();
                yield break;
            }
            if (me != 0) yield return WalkTo(new Vector3(Side(me) * 4, 0, -1.5f));
            yield return Until(() => Car.Occupant(0) && !Car.IsDoorOpen(0), 30, "client took the wheel");
            if (me == 2) { Me.LookAt(Car.transform.position + Vector3.up); yield return Shot("s2_4_watch"); }
            yield return Until(() => Car.Velocity.magnitude > 6, 10, "car driven by client moves here");
            yield return Until(() => Car.Velocity.magnitude < .1f, 20, "car stopped");
            yield return new WaitForSeconds(.4f);
            Log($"car parked at {Car.transform.position}");
            yield return Until(() => Player.All.Count == 3, 25, "driver dropped out");
            yield return new WaitForSeconds(.5f);
            Check(Car && !Car.Occupant(0), "seat freed, car still here");
            if (me == 0) Check(Car.IsOwner, "host took the car back");
            yield return Until(() => Car.Velocity.magnitude < .3f, 12, "driverless car rolled to a stop");
            if (me == 0) yield return new WaitForSeconds(3);
            Finish();
        }

        IEnumerator Photos0()
        {
            yield return new WaitForSeconds(4);
            Me.LookAt(Camera.main.transform.position + Car.transform.forward * 6 - Vector3.up * 1.6f);
            yield return Shot("s0_3_drive");
            Me.LookAt(Camera.main.transform.position + Car.transform.forward * 2 - Vector3.up * 3.6f);
            yield return Shot("s0_4_down");
            Me.LookAt(Car.SeatAnchors[1].position + Vector3.up * .5f);
            yield return Shot("s0_5_friend");
            Me.LookAt(Camera.main.transform.position + Car.transform.forward * 6 - Vector3.up);
        }

        /// Join and leave over and over; every spawn must be next to the car, on both ends.
        IEnumerator SpawnStress(bool host)
        {
            float end = Time.realtimeSinceStartup + 45;
            if (host)
            {
                GameSession.Instance.HostLan();
                while (Time.realtimeSinceStartup < end) yield return null;
                yield break;
            }
            yield return new WaitForSeconds(2);
            for (int i = 0; Time.realtimeSinceStartup < end - 6; i++)
            {
                GameSession.Instance.JoinLan("127.0.0.1");
                yield return Until(() => Me, 6, $"join {i}");
                if (!Me) yield break;
                yield return new WaitForSeconds(UnityEngine.Random.Range(.1f, .5f));
                float d = Vector3.Distance(Me.transform.position, GameSession.SpawnPoint(Me.Slot));
                Check(d < 1 && Player.All.Select(p => p.Slot).Distinct().Count() == Player.All.Count, $"spawn {i} at own point ({d:0.0} m off, slot {Me.Slot})");
                GameSession.Instance.Leave();
                yield return Until(() => !Me, 5, "left");
                yield return new WaitForSeconds(.6f);
            }
        }

        /// One player at full frame rate: performance, collisions, recovery, leaving and hosting again.
        IEnumerator Solo()
        {
            Application.targetFrameRate = -1;
            GameSession.Instance.HostLan();
            yield return Until(() => Me, 5, "hosting");
            yield return new WaitForSeconds(2);
            yield return Frames("standing");
            // walking into the car must not pass through it
            float end = Time.realtimeSinceStartup + 3;
            while (Time.realtimeSinceStartup < end) { Me.LookAt(Car.transform.position + Vector3.up * 1.6f); next.Move = Vector2.up; next.Sprint = true; yield return null; }
            next.Move = Vector2.zero;
            next.Sprint = false;
            Vector3 l = Car.transform.InverseTransformPoint(Me.transform.position);
            Check(Mathf.Abs(l.x) > 1.0f && l.y < .6f, $"car blocks walking ({l})");
            Me.LookAt(Me.transform.position + Me.transform.forward * .22f);
            yield return Shot("solo_feet");
            yield return GetIn(0, false);
            StartCoroutine(Ride(8));
            StartCoroutine(Frames("driving"));
            yield return DriveRoad(9, 18);
            yield return Shot("solo_hd");
            var rb = Car.GetComponent<Rigidbody>();
            rb.position += Vector3.up * 1.5f;
            rb.rotation = Car.transform.rotation * Quaternion.Euler(0, 0, 175);
            yield return new WaitForSeconds(4);
            Check(Car.transform.up.y < .5f, "car flipped for the recovery test");
            next.Recover = true;
            yield return new WaitForSeconds(2);
            Check(Car.transform.up.y > .9f, "R puts the car back on its wheels");
            GameSession.Instance.Leave();
            yield return Until(() => !Me, 5, "left the game");
            yield return new WaitForSeconds(1.5f);
            Check(GameSession.Instance.HostLan(), "hosting again");
            yield return Until(() => Me && Car && Car.IsSpawned, 5, "second session works");
            yield return new WaitForSeconds(1);
            yield return GetIn(0, false);
        }

        /// Opens a real room on this computer's Steam account. Invites nobody.
        IEnumerator RealRoom()
        {
            Check(SteamRoom.Ready, "connected to Steam");
            if (!SteamRoom.Ready) yield break;
            Log($"app {Steamworks.SteamUtils.GetAppID()}, {SteamRoom.Friends().Count} friends online, {SteamRoom.Rooms().Count} rooms");
            yield return Shot("steam_title");
            var ui = FindFirstObjectByType<UnityEngine.UIElements.UIDocument>().rootVisualElement;
            UnityEngine.UIElements.UQueryExtensions.Q(ui, "noRooms").AddToClassList("hidden");
            var names = new[] { "Deniz", "Çok uzun bir Steam adı olan arkadaşım", "<size=90>Ege</size>", "Иван 小明", "Can", "Ada" };
            Hud.Fill(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.ScrollView>(ui, "rooms"),
                names.Select((n, k) => (new Steamworks.CSteamID((ulong)k), n, k < 2 ? "Seni çağırıyor" : "Oyunda", "Katıl", true, (Action)(() => { }))));
            yield return null;
            yield return Shot("steam_list");
            for (int i = 0; i < 2; i++)
            {
                GameSession.Instance.HostSteam();
                yield return Until(() => Me, 15, $"hosting in a Steam room ({GameSession.LastMessage})");
                if (!Me) yield break;
                var room = SteamRoom.Current;
                Check(room.IsValid() && SteamRoom.IsMember(Steamworks.SteamUser.GetSteamID()), "in the room");
                Check(Steamworks.SteamMatchmaking.GetLobbyMemberLimit(room) == GameSession.MaxPlayers, "room for four");
                yield return new WaitForSeconds(1);
                FindFirstObjectByType<Hud>().SetPaused(true);
                yield return new WaitForSeconds(.5f);
                yield return Shot("steam_pause" + i);
                if (i == 1) break;
                yield return RelayLoopback();
                GameSession.Instance.Leave();
                yield return Until(() => !Me && !SteamRoom.Current.IsValid(), 5, "left the room");
                yield return new WaitForSeconds(1);
            }
            var relay = Steamworks.SteamNetworkingUtils.GetRelayNetworkStatus(out _);
            Check(relay == Steamworks.ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Current, $"relays reachable ({relay})");
            // Accept an invitation, to a room that is gone, in the middle of a game.
            SteamRoom.Wanted = new Steamworks.CSteamID(109775240000000001);
            yield return Until(() => !Me && GameSession.LastMessage != null, 20, "left the game for the invitation, closed room explained");
            Check(!SteamRoom.Current.IsValid() && !GameSession.Instance.Connecting, "back at the title screen");
            Log("message: " + GameSession.LastMessage);
            yield return Shot("steam_closed");
        }

        /// Connects to our own hosted game by Steam ID, the way a friend would.
        IEnumerator RelayLoopback()
        {
            var me = new Steamworks.SteamNetworkingIdentity();
            me.SetSteamID(Steamworks.SteamUser.GetSteamID());
            var c = Steamworks.SteamNetworkingSockets.ConnectP2P(ref me, 0, 0, null);
            Steamworks.SteamNetConnectionInfo_t info = default;
            yield return Until(() => Steamworks.SteamNetworkingSockets.GetConnectionInfo(c, out info)
                && info.m_eState == Steamworks.ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected, 20, "host accepts a connection by Steam ID");
            Log($"loopback {info.m_eState} {info.m_szConnectionDescription} {info.m_szEndDebug}");
            Steamworks.SteamNetworkingSockets.CloseConnection(c, 0, null, false);
            yield return new WaitForSeconds(1);
            Check(Me && Player.All.Count == 1, "host unaffected after it closes");
        }

        IEnumerator Frames(string what)
        {
            var ms = new System.Collections.Generic.List<float>();
            float end = Time.realtimeSinceStartup + 6;
            while (Time.realtimeSinceStartup < end) { yield return null; ms.Add(Time.unscaledDeltaTime * 1000); }
            ms.Sort();
            Log($"FRAMES {what} {Screen.width}x{Screen.height}: median {ms[ms.Count / 2]:0.00} ms, 99% {ms[ms.Count * 99 / 100]:0.00} ms");
        }

        void Finish()
        {
            Log($"DONE failures={failures}");
            Application.Quit();
        }
    }
}
#endif
