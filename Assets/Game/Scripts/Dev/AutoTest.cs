#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Yol
{
    /// Four-process playtest for development builds: Tools/playtest.sh starts one host and three
    /// clients with "-autotest host|join|reject -out folder". It feeds GameInput and checks results.
    [DefaultExecutionOrder(200)]
    public partial class AutoTest : MonoBehaviour
    {
        InputFrame next;
        string outDir, role;
        int failures;
        Func<(Vector3 pos, Vector3 target)> shotCamera;

        /// The journey of whoever plays on this computer stays out of it. The menu looks for one as soon as it opens.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void KeepOffTheSave()
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, "-autotest");
            if (i < 0) return;
            SaveGame.On = a[i + 1] is "journey" or "landsave";
            SaveGame.Folder = a[Array.IndexOf(a, "-out") + 1];
            int seed = Array.IndexOf(a, "-seed");
            // whoever joins has another country behind the title
            SaveGame.TestSeed = (seed < 0 ? Seed : int.Parse(a[seed + 1])) + (a[i + 1].EndsWith("join") ? 1 : 0);
        }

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
            // Lets several playtests run side by side.
            int port = Array.IndexOf(a, "-port");
            if (port >= 0) GameSession.TestTransport = nm => nm.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>().SetConnectionData("127.0.0.1", ushort.Parse(a[port + 1]), "0.0.0.0");
            // Same playtest over Steam's sockets instead of Unity's.
            if (a.Contains("-steamsockets")) GameSession.TestTransport = nm =>
            {
                var steam = nm.gameObject.AddComponent<SteamTransport>();
                steam.TestPort = GameSession.Port + 1;
                nm.NetworkConfig.NetworkTransport = steam;
            };
            Options.DevDefaults();
            QualitySettings.vSyncCount = 0;
            // -fps 10: how the car drives on a slow computer.
            int fps = Array.IndexOf(a, "-fps");
            Application.targetFrameRate = fps < 0 ? 60 : int.Parse(a[fps + 1]);
        }

        InputFrame Take()
        {
            var f = next;
            next.Interact = next.Jump = next.Recover = next.Use = next.Drop = next.DropBag = next.Engine = false;
            next.Slot = 0;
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
            // The head moves while turning, so let the aim settle like a person would.
            for (int i = 0; i < 4; i++) { Me.LookAt(at()); yield return null; }
            Check(Me.Prompt == prompt && Me.PromptUsable, $"prompt '{prompt}' (saw '{Me.Prompt}')");
            next.Interact = true;
            yield return null;
        }

        static float Side(int seat) => seat % 2 == 0 ? -1 : 1;
        Vector3 DoorSpot(int seat) => new(Side(seat) * 1.75f, 0, Car.SeatAnchors[seat].localPosition.z - .25f);
        Vector3 DoorPanel(int seat) => Car.HandlesOutside[seat].position;
        /// On the road next to the village, facing the way to the station.
        IEnumerator OnRoad(float speed = 0)
        {
            var (at, yaw) = RoadStart;
            yield return Place(at, yaw, speed);
        }

        (Vector3 at, float yaw) RoadStart
        {
            get
            {
                var road = Main;
                int i = road.Nearest(Middle(SpotOf(PlaceKind.Village)).Local) + 4;
                Vector3 d = road.Points[i + 1] - road.Points[i];
                return (road.Points[i], Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            }
        }

        IEnumerator Climb(float x)
        {
            yield return WalkTo(new Vector3(x < 0 ? -2 : 2, 0, -4.6f));
            yield return WalkTo(new Vector3(x, 0, -4.7f));
            Me.LookAt(Car.transform.TransformPoint(new Vector3(x, 1.6f, 0)));
            next.Move = Vector2.up;
            next.Jump = next.JumpHold = true;
            yield return Until(() => Me.Bed == Car, 2, "jumped onto the bed");
            next.Move = Vector2.zero;
            next.JumpHold = false;
            yield return new WaitForSeconds(.8f);
        }

        /// Walks on the bed to a place in the truck's space.
        IEnumerator Tread(float x, float z, float near = .12f, float timeout = 6)
        {
            float end = Time.time + timeout;
            Vector2 left = default;
            while (Time.time < end && Me.Bed)
            {
                left = new Vector2(x - Me.Rider.Feet.x, z - Me.Rider.Feet.z);
                if (left.magnitude < near) break;
                // walks sideways too, so the view stays where it is
                Vector3 m = Quaternion.Euler(0, -Me.ViewYaw, 0) * new Vector3(left.x, 0, left.y).normalized;
                next.Move = new Vector2(m.x, m.z) * Mathf.Clamp(left.magnitude * 3, .3f, 1);
                yield return null;
            }
            next.Move = Vector2.zero;
            Check(left.magnitude < near + .1f, $"walked on the bed to {x:0.0}, {z:0.0} (off by {left.magnitude:0.00} m)");
        }

        IEnumerator ClimbDown()
        {
            yield return Tread(Me.Rider.Feet.x, CarCargo.Back + .5f);
            Me.LookAt(Car.transform.TransformPoint(new Vector3(Me.Rider.Feet.x, 2.3f, -9)));
            next.Move = Vector2.up;
            next.Jump = true;
            yield return Until(() => !Me.Bed, 2, "off the bed, over its back");
            next.Move = Vector2.zero;
            yield return new WaitForSeconds(.7f);
            Vector3 local = Car.transform.InverseTransformPoint(Me.transform.position);
            Check(local.z < -3.7f && Mathf.Abs(local.y) < .8f, $"standing behind the truck at {local}");
        }

        Vector3 Gap(int seat) => Car.transform.TransformPoint(new Vector3(Side(seat) * 1.05f, 1.35f, Car.SeatAnchors[seat].localPosition.z - .25f));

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
            if (seat == 0) yield return StartEngine();
        }

        IEnumerator StartEngine()
        {
            if (Car.Motor == EngineState.Running) yield break;
            yield return Until(() => Car.IsOwner, 2, "has the car");
            next.Engine = true;
            yield return Until(() => Car.Motor == EngineState.Running, 5, "engine started");
            yield return new WaitForSeconds(.8f);
        }

        IEnumerator GetOut(int seat)
        {
            yield return Use(() => DoorPanel(seat), "Kapıyı aç");
            yield return Until(() => Car.IsDoorOpen(seat), 2, "door opened from inside");
            yield return new WaitForSeconds(.5f);
            yield return Use(() => Gap(seat), "Kamyondan in");
            yield return Until(() => !Me.Car, 2, "got out");
            yield return new WaitForSeconds(.7f);
            Vector3 local = Car.transform.InverseTransformPoint(Me.transform.position);
            Check(Mathf.Abs(local.x) > 1.05f && Mathf.Abs(local.y) < .8f, $"standing beside the car at {local}");
            yield return Use(() => DoorPanel(seat), "Kapıyı kapat");
            yield return Until(() => !Car.IsDoorOpen(seat), 2, "door closed from outside");
        }

        IEnumerator DriveRoad(float seconds, float cruise)
        {
            var road = Main;
            int start = road.Nearest(Car.transform.position);
            int dir = Vector3.Dot(road.Points[road.Clamp(start + 1)] - road.Points[road.Clamp(start - 1)], Car.transform.forward) > 0 ? 1 : -1;
            float end = Time.realtimeSinceStartup + seconds, top = 0, off = 0, tilt = 0;
            while (Time.realtimeSinceStartup < end)
            {
                int i = road.Nearest(Car.transform.position);
                Vector3 t = Car.transform.InverseTransformPoint(road.Points[road.Clamp(i + dir * 2)]);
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
            var last = WorldPoint.Of(Car.transform.position);
            float lastV = -1;
            while (Time.realtimeSinceStartup < end)
            {
                yield return new WaitForEndOfFrame();
                if (Me.SeatIndex < 0) { Check(false, "stayed in the seat"); yield break; }
                Vector3 l = Car.transform.InverseTransformPoint(Me.transform.position);
                worst = Mathf.Max(worst, Me.Bed ? Vector3.Distance(l, Me.Rider.Feet + Vector3.up * CarCargo.Floor) : Vector3.Distance(Car.transform.InverseTransformPoint(Me.transform.TransformPoint(Me.Body.HipsBind)), Car.SeatAnchors[Me.SeatIndex].localPosition));
                float v = Went(last, WorldPoint.Of(Car.transform.position)) / Time.deltaTime;
                if (lastV > 4) { jerk += Mathf.Abs(v - lastV) / lastV; frames++; if (v < lastV * .3f) stalls++; }
                lastV = v;
                last = WorldPoint.Of(Car.transform.position);
            }
            Check(worst < .02f, $"locked to the truck (max drift {worst * 1000:0.0} mm)");
            Check(frames > 0 && jerk / frames < .03f && stalls < frames * .02f, $"smooth ride ({(Car.IsOwner ? "own physics" : "synced")}): {jerk / Mathf.Max(1, frames) * 100:0.0}% speed change per frame, {stalls}/{frames} stalls");
        }

        IEnumerator Start()
        {
            yield return new WaitForSeconds(1);
            if (role == "solo") { yield return Solo(); Finish(); yield break; }
            if (role == "bench") { yield return Bench(); Finish(); yield break; }
            if (role.StartsWith("land")) { yield return LandTest(); Finish(); yield break; }
            if (role == "map") { yield return MapViews(); Finish(); yield break; }
            if (role is "seat0" or "seat1") { yield return SeatViews(role == "seat0" ? 0 : 1); Finish(); yield break; }
            if (role == "walk") { yield return WalkTest(); Finish(); yield break; }
            if (role == "road") { yield return RoadTest(); Finish(); yield break; }
            if (role == "views") { yield return ViewsTest(); Finish(); yield break; }
            if (role == "engine") { yield return EngineTest(); Finish(); yield break; }
            if (role is "load" or "loadroad") { yield return LoadTest(role == "loadroad"); Finish(); yield break; }
            // padreal leaves the real mouse and keyboard on
            if (role is "pad" or "padreal") { yield return PadTest(); Finish(); yield break; }
            if (role is "repair" or "repairjoin") { yield return RepairTest(role == "repair"); Finish(); yield break; }
            if (role is "crash" or "crashjoin") { yield return CrashTest(role == "crash"); Finish(); yield break; }
            if (role.StartsWith("drive")) { yield return DriveTest(); Finish(); yield break; }
            if (role.StartsWith("bed") || role.StartsWith("haul") || role is "hands" or "porter") { yield return BedTest(); Finish(); yield break; }
            if (role is "trade" or "freight" or "journey" or "deal" or "dealjoin") { yield return TradeTest(); Finish(); yield break; }
            if (role == "goods") { yield return GoodsTest(); Finish(); yield break; }
            if (role is "rescue" or "rescuejoin") { yield return RescueTest(role == "rescue"); Finish(); yield break; }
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
            Check(Vector3.Distance(Me.transform.position, Car.transform.position) < 5 && Player.All.All(p => p == Me || Vector3.Distance(p.transform.position, Me.transform.position) > .6f), "spawned beside the truck, each at a place of their own");
            yield return new WaitForSeconds(1.2f);
            Log($"car at {Car.transform.position} ride height {Car.WheelMeshes[0].localPosition.y:0.000}");
            yield return Shot($"s{me}_0_spawn");
            if (me == 3) yield return Outside("out_spawn", new Vector3(6.5f, 3.2f, 7.5f), new Vector3(0, 1.1f, 0));
            yield return new WaitForSeconds(me * .5f);
            if (me < 2) yield return GetIn(me, true);
            else yield return Climb(me == 2 ? -.5f : .5f);
            yield return Until(() => Enumerable.Range(0, 4).All(i => Player.All.Any(p => p.Slot == i && (i < 2 ? p.Car && p.SeatIndex == i : p.Bed))) && !Car.IsDoorOpen(0) && !Car.IsDoorOpen(1), 40, "two in the cab, two on the bed, doors shut");

            // --- first drive: slot 0 (the host) at the wheel ---
            if (me == 0)
            {
                Check(Car.IsOwner, "driver owns the car");
                yield return OnRoad();
                StartCoroutine(Photos0());
                StartCoroutine(Ride(12));
                yield return DriveRoad(16, 13);
            }
            else
            {
                Check(!Car.IsOwner, "passenger does not own the car");
                yield return Until(() => Car.Motor == EngineState.Running && Car.Rpm > 470, 8, "engine runs here too");
                yield return Until(() => Car.Velocity.magnitude > 4, 8, "car moving here too");
                Check(Mathf.Abs(Car.Load.Extra - 3 * Car.Load.Person) < 12, $"four people weigh {Car.Load.Extra:0} kg more than one");
                if (me == 1) Me.LookAt(Car.SeatAnchors[0].position + Vector3.up * .62f);
                else Me.LookAt(Car.transform.TransformPoint(new Vector3(me == 2 ? .5f : -.5f, 2.3f, -2)));
                yield return new WaitForSeconds(.3f);
                yield return Shot($"s{me}_3_ride");
                if (me == 3)
                {
                    yield return Outside("out_drive", new Vector3(-4.6f, 2.8f, 6.4f), new Vector3(0, 1.3f, -.4f));
                    yield return Outside("out_side", new Vector3(-4.6f, 3.2f, -4.6f), new Vector3(0, 1.6f, -1.6f));
                }
                yield return Ride(6);
                yield return Until(() => Car.Velocity.magnitude < .3f, 25, "car stopped here too");
            }
            yield return new WaitForSeconds(.5f + me * .3f);
            if (me < 2) yield return GetOut(me);
            else yield return ClimbDown();
            next.Handbrake = false;
            yield return Until(() => Enumerable.Range(0, 2).All(i => !Car.Occupant(i) && !Car.IsDoorOpen(i)) && Player.All.All(p => !p.Bed), 30, "everyone out, doors shut");

            // --- second drive: slot 1 (a client) takes the wheel, then drops out at speed ---
            if (me == 1)
            {
                yield return WalkTo(new Vector3(2.1f, 0, 4.5f));
                yield return WalkTo(new Vector3(-2.1f, 0, 4.5f));
                yield return GetIn(0, false);
                yield return Until(() => Car.IsOwner, 2, "client driver owns the car");
                yield return DriveRoad(8, 10);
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

        // --- items, needs, fuel ---------------------------------------------------------------------------

        Item Nearest(ItemKind kind) => Item.All.Where(i => i.Kind == kind && i.Place.Where == ItemWhere.Ground)
            .OrderBy(i => Vector3.Distance(i.transform.position, Me.transform.position)).FirstOrDefault();

        /// Stand on the ground at a point, and wait until the view has settled.
        IEnumerator Go(Vector3 p)
        {
            Land.Instance.Hold(p, 40);
            if (Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var hit, 8, 1, QueryTriggerInteraction.Ignore)) p = hit.point;
            Me.DevMove(p + Vector3.up * .05f);
            yield return new WaitForSeconds(.35f);
        }

        IEnumerator Look(Func<Vector3> at, string prompt, bool usable)
        {
            float end = Time.realtimeSinceStartup + 3;
            while ((Me.Prompt != prompt || Me.PromptUsable != usable) && Time.realtimeSinceStartup < end) { Me.LookAt(at()); yield return null; }
            Check(Me.Prompt == prompt && Me.PromptUsable == usable, $"prompt '{prompt}' usable {usable} (saw '{Me.Prompt}' {Me.PromptUsable})");
        }

        IEnumerator Hold(Func<Vector3> at, string prompt, Func<bool> done, string shot = null)
        {
            yield return Look(at, prompt, true);
            next.Hold = true;
            float end = Time.realtimeSinceStartup + 7;
            while (!done() && Time.realtimeSinceStartup < end)
            {
                Me.LookAt(at());
                if (shot != null && Me.Progress > .5f) { yield return Shot(shot); shot = null; }
                yield return null;
            }
            next.Hold = false;
            Check(done(), "held E: " + prompt);
            yield return null;
            yield return null;
        }

        IEnumerator Grab(ItemKind kind, Vector3 side)
        {
            var it = Nearest(kind);
            Check(it, "there is a " + kind);
            if (!it) yield break;
            yield return Go(it.transform.position + side);
            yield return Use(() => it.transform.position + Vector3.up * .07f, it.Info.Take);
            yield return Until(() => it.Place.Where != ItemWhere.Ground, 2, $"took {kind} (now aiming at {(Me.Target ? Me.Target.Kind.ToString() : "nothing")}, {Vector3.Distance(it.transform.position, Me.transform.position):0.0} m away)");
        }

        IEnumerator Select(ItemKind kind)
        {
            for (int i = 0; i < Me.Inventory.SlotCount; i++)
                if (Me.Inventory.Slot(i) is { } it && it && it.Kind == kind) { next.Slot = i + 1; break; }
            yield return Until(() => Me.Inventory.Held && Me.Inventory.Held.Kind == kind, 1, "holding " + kind);
        }

        Vector3 Spot(InteractKind kind) => FindObjectsByType<Interactable>(FindObjectsSortMode.None).Where(i => i.Kind == kind)
            .OrderBy(i => Vector3.Distance(i.transform.position, Me.transform.position)).First().GetComponent<Collider>().bounds.center;

        IEnumerator From(string name, Vector3 eye, Vector3 at)
        {
            shotCamera = () => (eye, at);
            Me.Body.SetOwnerView(false);
            yield return null;
            yield return Shot(name);
            shotCamera = null;
            Me.Body.SetOwnerView(true);
        }

        /// One player: everything that can be picked up, used, dropped and filled.
        IEnumerator GoodsTest()
        {
            GameSession.Instance.HostLan();
            yield return Until(() => Me && Item.All.Count > 10, 5, "hosting, goods are out");
            yield return new WaitForSeconds(1.2f);
            var bag = Me.Inventory;
            Vector3 back = -Car.transform.forward * 1.1f;
            Check(bag.SlotCount == 2, "two slots without a bag");
            yield return Go(Car.transform.TransformPoint(new Vector3(0, 0, -8.3f)));
            Me.LookAt(Car.transform.TransformPoint(new Vector3(0, .1f, -6.4f)));
            yield return Shot("g_start");
            yield return Grab(ItemKind.Canteen, back);
            yield return Grab(ItemKind.Apple, back);
            var sandwich = Nearest(ItemKind.Sandwich);
            yield return Go(sandwich.transform.position + back);
            yield return Look(() => sandwich.transform.position + Vector3.up * .07f, "Ceplerin dolu, bir çanta bul", false);
            yield return Grab(ItemKind.Bag, back);
            Check(bag.SlotCount == 6, "six slots with a bag");
            yield return Grab(ItemKind.Sandwich, back);
            yield return Grab(ItemKind.FirstAid, back);
            yield return Grab(ItemKind.Paper, back);
            yield return Select(ItemKind.Canteen);
            yield return Go(Car.transform.TransformPoint(new Vector3(-3.5f, 0, 0)));
            Me.LookAt(Car.transform.position + Vector3.up);
            yield return new WaitForSeconds(.5f);
            yield return Shot("g_hold");
            Transform b = Me.transform;
            yield return From("g_back", b.position + b.forward * -1.9f + b.right * 1.1f + Vector3.up * 1.6f, b.position + Vector3.up * 1.1f);
            yield return From("g_front", b.position + b.forward * 1.8f + b.right * .8f + Vector3.up * 1.5f, b.position + Vector3.up * 1.1f);

            // eating and drinking
            Me.Needs.DevSet(30, 20, 40);
            next.Use = true;
            yield return new WaitForSeconds(.6f);
            yield return Shot("g_drink");
            Check(Mathf.Abs(Me.Needs.Water - 55) < 2 && bag.Held.Amount == 2, $"drank (water {Me.Needs.Water:0}, {bag.Held.Amount} left)");
            for (int i = 0; i < 2; i++) { Me.Needs.DevSet(30, 20, 40); next.Use = true; yield return new WaitForSeconds(.3f); }
            Check(bag.Held && bag.Held.Amount == 0, "canteen is empty but not lost");
            yield return Select(ItemKind.Sandwich);
            next.Use = true;
            yield return Until(() => Me.Needs.Food > 70 && !bag.Find(ItemKind.Sandwich), 1, "ate the sandwich");

            // dropping
            yield return Select(ItemKind.Apple);
            var apple = bag.Held;
            next.Drop = true;
            yield return Until(() => apple.Place.Where == ItemWhere.Ground && apple.Place.Settled, 10, "dropped apple came to rest");
            Vector3 ap = apple.transform.position;
            Check(Vector3.Distance(ap, Me.transform.position) < 3.5f && Mathf.Abs(ap.y - Me.transform.position.y) < .6f, $"apple lies nearby ({ap - Me.transform.position})");
            var worn = bag.Bag;
            next.DropBag = true;
            yield return Until(() => worn.Place.Where == ItemWhere.Ground && worn.Place.Settled, 10, "dropped the bag");
            Check(bag.SlotCount == 2 && !bag.Find(ItemKind.FirstAid), "bag took its contents along");
            Me.LookAt(worn.transform.position);
            yield return Shot("g_dropped");
            yield return Grab(ItemKind.Bag, back);
            Check(bag.Find(ItemKind.FirstAid) && bag.Find(ItemKind.Paper), "contents are back");

            // station
            yield return Bring(PlaceKind.Station);
            Transform st = Built(PlaceKind.Station).transform;
            yield return From("st_road", st.TransformPoint(new Vector3(15, 3.2f, 15)), st.TransformPoint(new Vector3(0, 1.6f, -1)));
            yield return From("st_shop", st.TransformPoint(new Vector3(.2f, 1.7f, -4.5f)), st.TransformPoint(new Vector3(3.2f, .9f, -8.6f)));
            yield return Go(st.TransformPoint(new Vector3(7.2f, 0, -5.6f)));
            yield return Select(ItemKind.Canteen);
            yield return Hold(() => Spot(InteractKind.Tap), "Matarayı doldur", () => bag.Held && bag.Held.Amount == 3, "st_tap");
            Me.Needs.DevSet(80, 40, 60);
            yield return Hold(() => Spot(InteractKind.Tap), "Su iç", () => Me.Needs.Water > 65);
            Me.Needs.DevSet(80, 80, 60);
            yield return Go(st.TransformPoint(new Vector3(-3.75f, 0, -7.1f)));
            yield return Hold(() => Spot(InteractKind.Toilet), "Tuvaleti kullan", () => Me.Needs.Bladder < 1, "st_toilet");
            var bush = FindObjectsByType<Interactable>(FindObjectsSortMode.None).Where(i => i.Kind == InteractKind.Bush).OrderBy(i => Vector3.Distance(i.transform.position, st.position)).First();
            yield return Go(bush.transform.position);
            Me.Needs.DevSet(80, 80, 60);
            yield return Hold(() => bush.transform.position + Vector3.up * .5f, "Tuvaletini yap", () => Me.Needs.Bladder < 1);
            Check(!Me.Needs.Smelly && bag.Find(ItemKind.Paper).Amount == 2, "paper used, still clean");
            yield return Go(bush.transform.position + Vector3.right * 6);
            yield return Select(ItemKind.Paper);
            next.Drop = true;
            yield return new WaitForSeconds(.4f);
            yield return Go(bush.transform.position);
            Me.Needs.DevSet(80, 80, 60);
            yield return Hold(() => bush.transform.position + Vector3.up * .5f, "Tuvaletini yap (kâğıdın yok)", () => Me.Needs.Bladder < 1);
            yield return Until(() => Me.Needs.Smelly, 1, "smelly without paper");
            yield return new WaitForSeconds(1.5f);
            yield return From("g_stink", Me.transform.position + Me.transform.forward * 2.6f + Vector3.up * 1.6f, Me.transform.position + Vector3.up);
            yield return Go(st.TransformPoint(new Vector3(7.2f, 0, -5.6f)));
            yield return Hold(() => Spot(InteractKind.Tap), "Yıkan", () => !Me.Needs.Smelly);

            // jerrycan and fuel
            Car.DevFuel(5);
            var can = Item.All.First(i => i.Place.Where == ItemWhere.OnCar && i.Kind == ItemKind.Jerrycan);
            yield return Go(Car.transform.TransformPoint(new Vector3(1.95f, 0, -.45f)));
            yield return Use(() => Car.HatchHandle.position, "Alet dolabını aç");
            yield return new WaitForSeconds(.9f);
            yield return Until(() => { Me.LookAt(can.transform.position + Vector3.up * .2f); return Me.Prompt == "Bidonu al"; }, 2, "sees the jerrycan");
            yield return Shot("f_oncar");
            yield return Use(() => can.transform.position + Vector3.up * .2f, "Bidonu al");
            yield return Until(() => bag.Hands == can, 1, "carrying it");
            Vector3 cap = new(-1.85f, 0, Car.transform.InverseTransformPoint(Car.FuelCap.position).z);
            yield return Go(Car.transform.TransformPoint(cap));
            Me.LookAt(Car.transform.TransformPoint(new Vector3(-6, 0, -1)));
            yield return new WaitForSeconds(.5f);
            yield return Shot("f_carry");
            yield return From("f_carry_out", b.position + b.forward * 1.9f + b.right * .9f + Vector3.up * 1.5f, b.position + Vector3.up * 1.0f);
            yield return Hold(() => Car.FuelCap.position, "Benzin doldur", () => Car.Fuel > 24, "f_pour");
            Check(Mathf.Abs(Car.Fuel - 25) < .2f && can.Amount == 0, $"20 litres went in ({Car.Fuel:0.0}, can {can.Amount:0.0})");
            yield return Look(() => Car.FuelCap.position, "Bidon boş", false);
            Vector3 pump = Spot(InteractKind.Pump);
            yield return Go(pump + st.forward * 1.3f);
            yield return Hold(() => pump, "Bidonu doldur, 20 lira (veresiye)", () => can.Amount == 20, "f_pump");
            yield return Until(() => Trade.Instance.Debt == 20, 1, "no money on them: it goes on the slate");
            yield return Look(() => pump, "Bidon dolu", false);
            yield return Go(Car.transform.TransformPoint(DoorSpot(0)));
            yield return Use(() => DoorPanel(0), "Kapıyı aç");
            yield return new WaitForSeconds(.6f);
            yield return Look(() => Car.SeatAnchors[0].position + Vector3.up * .15f, "Önce bidonu bırak", false);
            yield return Go(Car.transform.TransformPoint(new Vector3(1.95f, 0, -.45f)));
            yield return Use(() => Car.TrunkSlots[2].position + Vector3.up * .1f, "Dolaba koy: Bidon");
            yield return Until(() => can.Place.Where == ItemWhere.OnCar && can.Place.Index == 2, 1, "jerrycan back in the locker");
            yield return Use(() => Car.Hatch.TransformPoint(new Vector3(0, .4f, 0)), "Dolabı kapat");
            yield return Until(() => !Car.TrunkOpen, 1, "locker closed");
            yield return Go(Car.transform.TransformPoint(DoorSpot(0)));
            yield return Use(() => Car.SeatAnchors[0].position + Vector3.up * .15f, "Direksiyona geç");
            yield return Until(() => Me.Car, 2, "at the wheel");
            yield return OnRoad();
            Car.DevFuel(20);
            next.Move = Vector2.up;
            yield return new WaitForSeconds(4);
            Check(Car.ForwardSpeed > 4 && Car.Fuel < 20 && Car.Fuel > 19, $"drives and burns fuel ({Car.ForwardSpeed:0.0} m/s, {Car.Fuel:0.00} l)");
            yield return Shot("f_drive");
            // throw something out of the window
            yield return Select(ItemKind.Canteen);
            var bottle = bag.Held;
            Vector3 window = Car.transform.position;
            next.Drop = true;
            yield return Until(() => bottle.Place.Where == ItemWhere.Ground && bottle.Place.Settled, 12, "thrown out of the window and at rest");
            Check(Vector3.Distance(bottle.transform.position, window) < 25 && Vector3.Distance(bottle.Place.Position.Local, window) > 1, $"it lies along the road, {Vector3.Distance(bottle.transform.position, window):0} m on");
            next.Move = Vector2.down;
            yield return Until(() => Mathf.Abs(Car.ForwardSpeed) < .5f, 8, "stopped");
            next.Move = Vector2.zero;
            next.Handbrake = true;
            yield return new WaitForSeconds(.5f);
            Vector3 p0 = Car.transform.position;
            Car.DevFuel(0);
            next.Handbrake = false;
            next.Move = Vector2.up;
            yield return new WaitForSeconds(2);
            Check(Car.Controls.y == 0, "engine is dead without fuel");
            yield return Shot("f_empty");
            next.Move = Vector2.zero;

            // fainting with nobody around
            Me.Needs.DevSet(50, 50, 100);
            yield return Until(() => Me.Needs.Smelly && Me.Needs.Bladder < 1, 1, "accident when the bladder is full");
            Me.Needs.DevSet(0, 50, 0);
            yield return Until(() => Me.Down, 1, "fainted from hunger at the wheel");
            yield return new WaitForSeconds(1.2f);
            yield return Shot("d_seat");
            yield return Until(() => !Me.Down, 12, "woke up");
            yield return Until(() => !Me.Car && Vector3.Distance(Me.transform.position, Car.transform.position) < 7, 3, "beside the truck");
            Check(!bag.Bag && !bag.Held && Me.Needs.Food > 60, "without belongings, rested");
            yield return Until(() => worn.Place.Settled, 10, "belongings lie where it happened");
            Check(Vector3.Distance(worn.transform.position, Car.transform.position) < 8, $"beside the car (bag {worn.transform.position} car {Car.transform.position}, {Car.transform.InverseTransformPoint(worn.transform.position)}, car moves {Car.Velocity.magnitude:0.0} m/s)");
        }

        /// Two players: help a friend, share things, leave.
        IEnumerator RescueTest(bool host)
        {
            if (host) GameSession.Instance.HostLan();
            else { yield return new WaitForSeconds(4); GameSession.Instance.JoinLan("127.0.0.1"); }
            yield return Until(() => Me && Item.All.Count > 10, 15, "in the game, goods are out");
            yield return new WaitForSeconds(1);
            Vector3 back = -Car.transform.forward * 1.1f;
            if (host)
            {
                // before the friend joins, so they must get the state afterwards
                yield return Grab(ItemKind.Bag, back);
                yield return Grab(ItemKind.Canteen, back);
                yield return Go(Car.transform.TransformPoint(new Vector3(-3.4f, 0, 1)));
                yield return Until(() => Player.All.Count == 2, 30, "friend joined");
                var friend = Player.All.First(p => p != Me);
                yield return Until(() => friend.Inventory.Find(ItemKind.FirstAid), 40, "friend has the first aid kit");
                Me.LookAt(Me.transform.position + Vector3.forward * 4 + Vector3.up * 1.6f);
                Me.Needs.DevSet(50, 0, 0);
                yield return Until(() => Me.Down, 1, "fainted");
                yield return new WaitForSeconds(1);
                yield return Shot("r_down_self");
                yield return Until(() => !Me.Down, 20, "a friend got me up");
                Check(Me.Needs.Water > 40, "feeling better");
                Me.Needs.DevSet(30, 60, 0);
                yield return Until(() => Me.Needs.Food > 50, 15, "a friend fed me");
                yield return Until(() => Me.Inventory.Find(ItemKind.Paper), 15, "a friend gave me paper");
                yield return GetIn(0, false);
                yield return Use(() => DoorPanel(0), "Kapıyı aç");
                yield return new WaitForSeconds(.6f);
                Me.Needs.DevSet(0, 50, 0);
                yield return Until(() => Me.Down, 1, "fainted at the wheel");
                yield return Until(() => !Me.Car, 20, "pulled out of the car");
                Check(Me.Down && Car.IsOwner, "still down, the seat is free");
                friend.Needs.DevSet(80, 80, 0);
                yield return Until(() => Player.All.Count == 1, 30, "friend left");
                yield return new WaitForSeconds(1);
                Check(Item.All.All(i => i.Place.Where == ItemWhere.Ground || i.Place.Where == ItemWhere.OnCar || Player.ById(i.Place.Holder) || i.Place.Where == ItemWhere.InBag), "nothing left with them");
                Check(Item.All.Any(i => i.Kind == ItemKind.Sandwich && !i.Untouched && i.Place.Where == ItemWhere.Ground), "their sandwich is on the ground");
                yield return Until(() => !Me.Down, 12, "alone: woke up");
                yield break;
            }
            var pal = Player.All.First(p => p != Me);
            yield return Until(() => pal.Inventory.Bag && pal.Inventory.Find(ItemKind.Canteen), 2, "late joiner sees what the host carries");
            Check(Car.Fuel > 5, "late joiner sees the fuel");
            yield return Grab(ItemKind.FirstAid, back);
            yield return Grab(ItemKind.Apple, back);
            yield return Until(() => pal.Down, 20, "host fainted here too");
            yield return Go(pal.transform.position + pal.transform.right * 1.5f);
            yield return new WaitForSeconds(1.2f);
            Me.LookAt(pal.transform.position + Vector3.up * .15f);
            yield return Shot("r_down_friend");
            yield return Hold(() => pal.transform.position + Vector3.up * .15f, "Arkadaşını kaldır", () => !pal.Down, "r_revive");
            Check(!Me.Inventory.Find(ItemKind.FirstAid), "kit is used up");
            yield return new WaitForSeconds(1.2f);
            Me.LookAt(pal.transform.position + Vector3.up);
            yield return Select(ItemKind.Apple);
            yield return Until(() => { Me.LookAt(pal.transform.position + Vector3.up); return Me.Inventory.UseText == "arkadaşına yedir"; }, 5, "can feed the friend");
            yield return Shot("r_feed");
            next.Use = true;
            yield return Until(() => pal.Needs.Food > 50 && !Me.Inventory.Find(ItemKind.Apple), 2, "fed the friend");
            yield return Grab(ItemKind.Paper, back);
            yield return Select(ItemKind.Paper);
            yield return Go(pal.transform.position + pal.transform.right * 1.5f);
            yield return Until(() => { Me.LookAt(pal.transform.position + Vector3.up); return Me.Inventory.UseText == "arkadaşına ver"; }, 5, "can give to the friend");
            next.Use = true;
            yield return Until(() => pal.Inventory.Find(ItemKind.Paper), 2, "gave the paper");
            yield return Grab(ItemKind.Sandwich, back);
            yield return Until(() => pal.Car && pal.Down, 40, "host fainted at the wheel here too");
            yield return Go(Car.transform.TransformPoint(DoorSpot(0)));
            yield return new WaitForSeconds(1);
            yield return Shot("r_seat");
            yield return Use(() => Car.SeatAnchors[0].position + Vector3.up * .35f, "Arkadaşını kamyondan çıkar");
            yield return Until(() => !pal.Car, 3, "friend is out of the car");
            yield return new WaitForSeconds(1.2f);
            Me.LookAt(pal.transform.position);
            yield return Look(() => pal.transform.position + Vector3.up * .15f, "Kaldırmak için ilk yardım çantası lazım", false);
            yield return Shot("r_needkit");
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
                float d = Vector3.Distance(Me.transform.position, Car.transform.position);
                Check(d < 5 && Player.All.Select(p => p.Slot).Distinct().Count() == Player.All.Count, $"spawn {i} beside the truck ({d:0.0} m away, slot {Me.Slot})");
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
            yield return OnRoad();
            StartCoroutine(Ride(8));
            StartCoroutine(Frames("driving"));
            yield return DriveRoad(10, 14);
            yield return Shot("solo_hd");
            var rb = Car.GetComponent<Rigidbody>();
            yield return Place(Field(), 0, 0);
            rb.position += Vector3.up * 3.4f; // clear of the ground, or it is thrown back onto its wheels
            rb.rotation = Car.transform.rotation * Quaternion.Euler(0, 0, 175);
            yield return new WaitForSeconds(3);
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

        // --- handling -------------------------------------------------------------------------------------

        Rigidbody CarBody => Car.GetComponent<Rigidbody>();
        /// Degrees between where the car points and where it goes.
        float Slide => Car.Velocity.magnitude < 3 ? 0 : Vector3.SignedAngle(Vector3.ProjectOnPlane(Car.transform.forward, Vector3.up), Vector3.ProjectOnPlane(Car.Velocity, Vector3.up), Vector3.up);

        /// The most level open field near the village, big enough to skid around in.
        Vector3 Field()
        {
            float best = float.MaxValue;
            Vector3 at = default, home = RoadStart.at;
            Land.Instance.Hold(home, 260);
            for (float x = home.x - 220; x <= home.x + 220; x += 10)
                for (float z = home.z - 220; z <= home.z + 220; z += 10)
                {
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int i = 0; i < 80; i++)
                    {
                        Vector3 p = new Vector3(x, 120, z) + Quaternion.Euler(0, i * 137.5f, 0) * Vector3.forward * (Mathf.Sqrt(i / 80f) * 34);
                        if (!Physics.SphereCast(p, .9f, Vector3.down, out var hit, 200, 1, QueryTriggerInteraction.Ignore)) { (lo, hi) = (0, 9999); break; } // nothing there
                        if (!hit.collider.name.StartsWith("Ground")) hi = Mathf.Max(hi, hit.point.y + 2);
                        lo = Mathf.Min(lo, hit.point.y);
                        hi = Mathf.Max(hi, hit.point.y);
                        if (hi - lo > best) break;
                    }
                    if (hi - lo < best) { best = hi - lo; at = new Vector3(x, (hi + lo) / 2, z); }
                }
            Log($"field at {at}, {best:0.0} m between lowest and highest point");
            return at;
        }

        IEnumerator Place(Vector3 at, float yaw, float speed)
        {
            next.Move = Vector2.zero;
            next.Handbrake = false;
            Land.Instance.Hold(at, 60);
            Physics.Raycast(at + Vector3.up * 40, Vector3.down, out var hit, 80, 1, QueryTriggerInteraction.Ignore);
            if (!hit.collider || !hit.collider.name.StartsWith("Ground")) Log($"HANDLING the truck is put on {(hit.collider ? hit.collider.name : "nothing")}");
            var rb = CarBody;
            rb.position = hit.point + Vector3.up * .08f;
            rb.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0, yaw, 0);
            rb.linearVelocity = rb.angularVelocity = Vector3.zero;
            yield return new WaitForSeconds(1.2f);
            rb.linearVelocity = Car.transform.forward * speed;
            yield return new WaitForSeconds(.25f);
        }

        /// Holds one input and reports what the car did.
        IEnumerator Hold(string what, Vector2 move, bool handbrake, float seconds, Action<float, float, float> result = null)
        {
            next.Move = move;
            next.Handbrake = handbrake;
            float end = Time.time + seconds, slide = 0, yaw = Car.transform.eulerAngles.y, turned = 0, v0 = Car.Velocity.magnitude;
            while (Time.time < end)
            {
                yield return null;
                if (Mathf.Abs(Slide) > Mathf.Abs(slide)) slide = Slide;
                turned += Mathf.DeltaAngle(yaw, Car.transform.eulerAngles.y);
                yaw = Car.transform.eulerAngles.y;
            }
            Log($"HANDLING {what}: {v0 * 3.6f:0} -> {Car.Velocity.magnitude * 3.6f:0} km/h, turned {turned:0} deg, slide max {slide:0} now {Slide:0} deg, gear {Car.Engine.Gear}, {Car.Rpm:0} rpm");
            result?.Invoke(Mathf.Abs(slide), Mathf.Abs(turned), Car.ForwardSpeed);
        }

        static float Loudness()
        {
            var s = new float[4096];
            AudioListener.GetOutputData(s, 0);
            return Mathf.Sqrt(s.Average(x => x * x));
        }

        /// Follows the road at a speed and reports how it went.
        IEnumerator Lap(float cruise, float seconds, Action<float, float> result, bool log = false)
        {
            var road = Main;
            int start = road.Nearest(Car.transform.position);
            int dir = Vector3.Dot(road.Points[road.Clamp(start + 1)] - road.Points[road.Clamp(start - 1)], Car.transform.forward) > 0 ? 1 : -1;
            float t0 = Time.time, slide = 0, loose = 0, top = 0, slowest = 0;
            int gear = Car.Engine.Gear, frames = 0;
            var passed = new System.Collections.Generic.HashSet<int>();
            while (Time.time < t0 + seconds && lapStop < t0)
            {
                int i = road.Nearest(Car.transform.position), ahead = Car.ForwardSpeed > 15 ? 3 : 2;
                Vector3 t = Car.transform.InverseTransformPoint(road.Points[road.Clamp(i + dir * ahead)]);
                float v = Car.ForwardSpeed;
                next.Move = new Vector2(Mathf.Clamp(Mathf.Atan2(t.x, t.z) * 2.4f, -1, 1), Mathf.Clamp((cruise - v) * .5f, -1, 1));
                slide = Mathf.Max(slide, Mathf.Abs(Slide));
                loose = Mathf.Max(loose, RoadPath.Instance.Looseness(Car.transform.position));
                top = Mathf.Max(top, v);
                slowest = Mathf.Max(slowest, Time.unscaledDeltaTime);
                frames++;
                if (log && Car.Engine.Gear != gear) Log($"HANDLING gear {gear} -> {gear = Car.Engine.Gear} at {v * 3.6f:0} km/h, {Time.time - t0:0.0} s, {Car.Rpm:0} rpm");
                if (log) for (int k = 30; k <= 90; k += 20) if (v * 3.6f > k && passed.Add(k)) Log($"HANDLING {k} km/h after {Time.time - t0:0.0} s");
                yield return null;
            }
            Log($"HANDLING road at {cruise * 3.6f:0} km/h: top {top * 3.6f:0}, slide max {slide:0} deg, furthest off the road {loose:0.0}, {frames / seconds:0} fps, slowest frame {slowest * 1000:0} ms");
            result(slide, loose);
        }

        /// Runs in parts side by side: drive1-3 on the road, drivedirt and drivegrass in a field.
        IEnumerator DriveTest()
        {
            GameSession.Instance.HostLan();
            yield return Until(() => Me, 5, "hosting");
            yield return new WaitForSeconds(1.5f);
            Check(Loudness() < .001f, "silent before anyone drives");
            yield return GetIn(0, false);
            yield return new WaitForSeconds(1);
            if (role == "drivedirt") { yield return FieldTest(0); yield break; }
            if (role == "drivegrass") { yield return FieldTest(1); yield break; }
            if (role == "drive2") { yield return CalmLap(15); yield return CalmLap(18); yield break; }
            if (role == "drive3") { yield return CalmLap(21); yield return LooksAndReverse(RoadStart.at, RoadStart.yaw); yield break; }

            var ear = Camera.main.gameObject.AddComponent<Ear>();
            yield return new WaitForSeconds(2);
            float idle = Loudness();
            Check(idle > .003f && Car.Rpm > 470 && Car.Rpm < 670, $"engine idles at {Car.Rpm:0} rpm, loudness {idle:0.000}");
            yield return OnRoad();
            next.Move = Vector2.up;
            yield return new WaitForSeconds(.12f);
            Check(Car.Controls.y > .05f && Car.Controls.y < .6f, $"gas builds up ({Car.Controls.y:0.00} after a tap)");

            yield return Lap(40, 14, (_, _) => { }, true);
            float driving = Loudness();
            ear.Save(Path.Combine(outDir, "drive.wav"));
            Check(driving > idle * 1.3f && driving < .5f, $"louder at speed ({driving:0.000})");
            yield return CalmLap(12);
        }

        /// Records what the player hears: 2 s idle, then full gas through the gears.
        class Ear : MonoBehaviour
        {
            readonly System.Collections.Generic.List<float> heard = new();
            int channels;

            void OnAudioFilterRead(float[] data, int n)
            {
                channels = n;
                lock (heard) heard.AddRange(data);
            }

            public void Save(string path)
            {
                enabled = false;
                lock (heard)
                {
                    using var f = new BinaryWriter(File.Create(path));
                    int rate = AudioSettings.outputSampleRate, bytes = heard.Count * 2;
                    f.Write("RIFF".ToCharArray()); f.Write(36 + bytes); f.Write("WAVEfmt ".ToCharArray()); f.Write(16);
                    f.Write((short)1); f.Write((short)channels); f.Write(rate); f.Write(rate * channels * 2); f.Write((short)(channels * 2)); f.Write((short)16);
                    f.Write("data".ToCharArray()); f.Write(bytes);
                    foreach (float s in heard) f.Write((short)(Mathf.Clamp(s, -1, 1) * 32767));
                }
            }
        }

        IEnumerator CalmLap(float cruise)
        {
            yield return OnRoad(6);
            yield return Lap(cruise, 20, (slide, loose) =>
            {
                if (cruise <= 15) Check(slide < 14 && loose <= .6f /* a puddle */, $"calm on the road at {cruise * 3.6f:0} km/h");
            });
        }

        IEnumerator FieldTest(float ground)
        {
            Vector3 field = Field();
            RoadPath.Instance.DevLooseness = ground;
            string on = ground == 0 ? "dirt" : "grass";
            float grown = 0;
            yield return Place(field - Vector3.forward * 28, 0, 0);
            yield return Hold(on + " full gas from rest", Vector2.up, false, 4);
            yield return Place(field - Vector3.forward * 28, 0, 15);
            float t0 = Time.time;
            Vector3 p0 = Car.transform.position;
            next.Move = Vector2.down;
            while (Car.ForwardSpeed > .5f && Time.time < t0 + 8) yield return null;
            Log($"HANDLING {on} braking from 54 km/h: {Time.time - t0:0.0} s, {Vector3.Distance(p0, Car.transform.position):0} m");
            yield return Place(field - Vector3.forward * 28, 0, 15);
            yield return Hold(on + " coasting", Vector2.zero, false, 2);
            foreach (float v in new[] { 9f, 14f, 20f })
            {
                yield return Place(field - Vector3.forward * 22 - Vector3.right * 12, 0, v);
                yield return Hold($"{on} full lock no gas {v * 3.6f:0} km/h", Vector2.right, false, 1.6f);
                yield return Place(field - Vector3.forward * 22 - Vector3.right * 12, 0, v);
                yield return Hold($"{on} full lock full gas {v * 3.6f:0} km/h", new Vector2(1, 1), false, 1.8f, (s, _, _) => grown = s);
                if (v == 14 && ground == 0) yield return Outside("drive_slide", new Vector3(-5.5f, 2.4f, -8), new Vector3(0, 1f, -.8f));
                yield return Hold($"{on}   then hands off", Vector2.zero, false, 1.5f);
                Check(Car.transform.up.y > .8f, $"{on} {v * 3.6f:0} km/h: stays on its wheels");
                if (v < 15) Check(grown < 60 && Mathf.Abs(Slide) < 12, $"{on} {v * 3.6f:0} km/h: slide of {grown:0} deg can be caught");
            }
            yield return Place(field - Vector3.forward * 22, 0, 12);
            yield return Hold(on + " handbrake turn", Vector2.right, true, 1.4f);
        }

        /// Bumps, puddles, the moving camera and its settings.
        IEnumerator RoadTest()
        {
            GameSession.Instance.HostLan();
            yield return Until(() => Me, 5, "hosting");
            yield return new WaitForSeconds(1.2f);
            var road = Main;
            Vector3 Along(int i) => (road.Points[i + 1] - road.Points[i]).normalized;
            Land.Instance.Hold(road.Points[road.Rough], 60);
            for (int i = road.Rough + 2; i < road.Rough + 5; i += 2)
                yield return From("road_holes" + i, road.Points[i] + Vector3.up * 1.7f, road.Points[i] + Along(i) * 7);
            FindFirstObjectByType<Hud>().SetPaused(true);
            yield return new WaitForSeconds(.3f);
            yield return Shot("road_menu");
            FindFirstObjectByType<Hud>().SetPaused(false);
            yield return GetIn(0, false);
            yield return new WaitForSeconds(1);
            Check(Me.Feel.Offset.magnitude < .3f, $"camera rests when parked ({Me.Feel.Offset.magnitude:0.00})");

            foreach (float cruise in new[] { 9f, 14f, 20f })
            {
                // from the first rough stretch on
                Vector3 dir = Along(road.Rough);
                yield return Place(road.Points[road.Rough], Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, cruise);
                Vector3 low = Vector3.zero, high = Vector3.zero;
                int thumps = Car.GetComponent<CarEffects>().Thumps;
                float air = 0, turn = 0, wide = 0;
                bool rolling = true;
                StartCoroutine(Lap(cruise, 11, (slide, loose) => rolling = false));
                while (rolling)
                {
                    yield return new WaitForEndOfFrame();
                    low = Vector3.Min(low, Me.Feel.Offset);
                    high = Vector3.Max(high, Me.Feel.Offset);
                    if (!Car.Touches(0, out _) && !Car.Touches(1, out _)) air += Time.deltaTime;
                    turn = Mathf.Max(turn, Quaternion.Angle(Quaternion.LookRotation(Car.transform.forward, Car.transform.up), Camera.main.transform.rotation));
                    wide = Mathf.Max(wide, Camera.main.fieldOfView);
                }
                Log($"HANDLING hardest knock on a wheel at {cruise * 3.6f:0} km/h: {Car.Damage.DevHardest:0} N, {Car.Damage.DevKnocks} wore a tyre, tyres {string.Join(" ", Enumerable.Range(0, 4).Select(i => Car.Damage.Tyre(i).ToString("0.00")))}");
                (Car.Damage.DevHardest, Car.Damage.DevKnocks) = (0, 0);
                Log($"HANDLING rough road at {cruise * 3.6f:0} km/h: head {low} .. {high}, both front wheels in the air {air:0.00} s, view {wide:0} deg wide");
                thumps = Car.GetComponent<CarEffects>().Thumps - thumps;
                Check(high.y - low.y > 1 && thumps is > 1 and < 45, $"bumps are felt, {thumps} thumps heard in 11 s");
            }

            // brakes, then the same with the setting off
            next.Move = Vector2.down;
            yield return new WaitForSeconds(.5f);
            Check(Me.Feel.Offset.z > 2, $"head goes forward when braking ({Me.Feel.Offset.z:0.0})");
            next.Move = Vector2.zero;
            float set = PlayerPrefs.GetFloat("yol.motion", 1);
            Options.Motion = 0;
            yield return Place(road.Points[road.Rough], 0, 0);
            yield return new WaitForEndOfFrame();
            Vector3 rest = Car.transform.InverseTransformPoint(Camera.main.transform.position);
            next.Move = Vector2.up;
            yield return new WaitForSeconds(1.5f);
            yield return new WaitForEndOfFrame();
            Check(Vector3.Distance(rest, Car.transform.InverseTransformPoint(Camera.main.transform.position)) < .012f && Mathf.Abs(Camera.main.fieldOfView - 68) < .01f, "camera fixed to the seat when switched off");
            Options.Motion = set; // the player's own setting, on disk
            Options.DevDefaults();

            if (road.Puddles.Length > 0)
            {
                Vector3 pool = road.Puddles[0];
                int at = road.Nearest(pool);
                Vector3 dir = Along(at);
                yield return Place(pool - dir * 14, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 13);
                float end = Time.time + 3;
                while (Time.time < end && !(Car.Touches(0, out var a) && RoadPath.Instance.InPuddle(a)) && !(Car.Touches(1, out var b) && RoadPath.Instance.InPuddle(b))) yield return null;
                Check(Time.time < end, "a wheel is in the puddle");
                yield return new WaitForSeconds(.08f);
                yield return Outside("road_splash", new Vector3(-4.4f, 1.9f, 6.5f), new Vector3(0, .6f, 1));
                yield return From("road_puddle", pool - dir * 5 + Vector3.up * 1.7f, pool);
            }
        }

        IEnumerator LookSide(float yaw, float pitch)
        {
            for (int i = 0; i < 12; i++) { Me.LookAt(Camera.main.transform.position + Car.transform.rotation * Quaternion.Euler(pitch, yaw, 0) * Vector3.forward * 5); yield return null; }
        }

        /// What you see from the seats, and prompts that hold still while driving.
        IEnumerator ViewsTest()
        {
            GameSession.Instance.HostLan();
            yield return Until(() => Me, 5, "hosting");
            yield return new WaitForSeconds(1.2f);
            foreach (int seat in new[] { 1, 0 })
            {
                yield return Go(Car.transform.TransformPoint(DoorSpot(seat)));
                yield return GetIn(seat, false);
                yield return new WaitForSeconds(.8f);
                foreach (var (name, yaw) in new[] { ("ahead", 0f), ("left", -90f), ("right", 90f), ("back", -125f) })
                {
                    yield return LookSide(yaw, name == "ahead" ? 6 : 4);
                    if (name is "ahead" or "left")
                    {
                        Vector3 eye = Car.transform.InverseTransformPoint(Camera.main.transform.position);
                        Log($"HANDLING eye in seat {seat} looking {name}: {eye}");
                    }
                    yield return Shot($"v{seat}_{name}");
                }
                yield return Outside($"v{seat}_out", new Vector3(Side(seat) * 3.2f, 2.0f, 2.6f), new Vector3(0, 1.75f, 1.0f));
                if (seat == 1) yield return GetOut(1);
            }

            yield return OnRoad();
            // the door stays open for this one: its panel is the target while the car moves
            yield return Use(() => DoorPanel(0), "Kapıyı aç");
            yield return new WaitForSeconds(.8f);
            yield return Steady("open door", () => DoorPanel(0), 14, "Kapıyı kapat");
            yield return Steady("doorway", () => Gap(0) + Car.transform.forward * .1f, 14, "İnmek için yavaşla");
            yield return Use(() => DoorPanel(0), "Kapıyı kapat");
            yield return new WaitForSeconds(.8f);
            yield return Steady("closed door", () => DoorPanel(0), 14, null);
            next.Move = Vector2.down;
            yield return Until(() => Mathf.Abs(Car.ForwardSpeed) < .4f, 8, "stopped");
            next.Move = Vector2.zero;
            next.Handbrake = true;
            yield return Look(() => DoorPanel(0), "Kapıyı aç", true);
        }

        /// Drives along the road looking at one thing and counts how often the prompt changes.
        IEnumerator Steady(string what, Func<Vector3> at, float cruise, string wanted)
        {
            StartCoroutine(Lap(cruise, 8, (_, _) => { }));
            yield return new WaitForSeconds(3.5f);
            float end = Time.time + 4;
            int changes = 0, frames = 0, before = 0;
            bool wasHit = false;
            var panel = Car.Spots.First(i => i.Kind == InteractKind.Door && i.Index == Me.SeatIndex);
            string last = Me.Prompt;
            Vector3 point = Car.transform.InverseTransformPoint(at());
            Vector3 eye = Car.transform.InverseTransformPoint(Camera.main.transform.position);
            float yaw = Mathf.Atan2(point.x - eye.x, point.z - eye.z) * Mathf.Rad2Deg, down = -Mathf.Atan2(point.y - eye.y, new Vector2(point.x - eye.x, point.z - eye.z).magnitude) * Mathf.Rad2Deg;
            yield return LookSide(yaw, down);
            last = Me.Prompt;
            while (Time.time < end)
            {
                yield return null;
                frames++;
                if (Me.Prompt != last) { changes++; last = Me.Prompt; }
                // for comparison: asking the physics world, as it was done before
                bool hit = Physics.RaycastAll(Camera.main.transform.position, Camera.main.transform.forward, 2.4f, 1 << panel.gameObject.layer, QueryTriggerInteraction.Collide).Any(h => h.collider == panel.Shape);
                if (hit != wasHit) { before++; wasHit = hit; }
            }
            Check(changes == 0 && last == wanted, $"{what} at {Car.ForwardSpeed * 3.6f:0} km/h: prompt '{last}' changed {changes} times in {frames} frames");
            Log($"HANDLING the old way would have flickered {before} times");
            yield return new WaitForSeconds(.6f);
        }

        /// Flat tyre, wheel change, wrecked engine, trunk. A friend who joins later must see all of it.
        IEnumerator RepairTest(bool host)
        {
            if (host) GameSession.Instance.HostLan();
            else { yield return new WaitForSeconds(9); GameSession.Instance.JoinLan("127.0.0.1"); }
            yield return Until(() => Me && Item.All.Count > 10, 15, "in the game");
            yield return new WaitForSeconds(1.2f);
            var harm = Car.Damage;
            if (!host)
            {
                Check(harm.Flat(0) && harm.Mounted(1), "late joiner sees the flat tyre");
                Check(Car.TrunkOpen && Item.At(ItemWhere.OnCar, Car.NetworkObjectId, 0), "and the open locker, and the spare wheel");
                yield return Go(Car.transform.TransformPoint(new Vector3(-4, 0, 5.4f)));
                yield return Until(() => Car.JackedWheel == 0, 40, "jack is under the car here too");
                yield return Until(() => !harm.Mounted(0) && Car.Hubs[0].activeSelf && !Car.WheelMeshes[0].gameObject.activeSelf, 20, "wheel is off here too");
                yield return From("p_friend", Car.transform.TransformPoint(new Vector3(-3.4f, 1.4f, 5.0f)), Car.transform.TransformPoint(new Vector3(-.9f, .5f, 2.4f)));
                yield return Until(() => harm.Mounted(0) && harm.Tyre(0) > .99f, 40, "new wheel is on here too");
                yield return Until(() => Car.JackedWheel < 0, 20, "jack is gone");
                yield return Until(() => harm.Engine < .9f && harm.Dents.x > .1f, 60, "wrecked engine and dents here too");
                yield return Until(() => harm.Engine == 1 && harm.Dents == Vector2.zero, 60, "repaired here too");
                yield break;
            }
            Vector3 locker = new(1.95f, 0, -.65f), spare = new(1.95f, 0, .2f), side = new(-2.05f, 0, 2.5f), wheel = new(-.95f, .44f, 2.45f);
            Vector3 At(Vector3 local) => Car.transform.TransformPoint(local);
            float level = Car.transform.InverseTransformPoint(Car.WheelMeshes[0].position).y;

            yield return Go(At(locker));
            yield return Use(() => Car.HatchHandle.position, "Alet dolabını aç");
            yield return new WaitForSeconds(.9f);
            Me.LookAt(At(new Vector3(.7f, .65f, -.65f)));
            yield return null;
            yield return Shot("p_trunk");
            yield return Go(At(spare));
            yield return Look(() => Item.At(ItemWhere.OnCar, Car.NetworkObjectId, 0).Trigger.bounds.center, "Tekeri al", true);
            yield return Shot("p_spare");
            yield return From("p_trunk_out", At(new Vector3(3.6f, 1.7f, -2.2f)), At(new Vector3(.6f, .9f, -.4f)));
            foreach (var kind in new[] { ItemKind.Jack, ItemKind.Tools })
            {
                var it = Item.All.First(i => i.Kind == kind && i.Place.Where == ItemWhere.OnCar);
                yield return Go(At(new Vector3(1.95f, 0, -.9f)));
                yield return Use(() => it.Trigger.bounds.center, it.Info.Take);
                yield return Until(() => Me.Inventory.Find(kind), 1, "has the " + kind);
            }

            // driving on a flat tyre
            harm.DevWear(0, 2);
            yield return new WaitForSeconds(1.2f);
            Check(harm.Flat(0), "tyre is flat");
            yield return From("p_flat", At(new Vector3(-3.4f, 1.1f, 4.2f)), At(new Vector3(-.9f, .5f, 2.4f)));
            yield return Until(() => Player.All.Count == 2, 30, "friend joined");
            yield return Go(At(DoorSpot(0)));
            yield return GetIn(0, false);
            float top = 0, yaw = Car.transform.eulerAngles.y;
            float end = Time.time + 5;
            next.Move = Vector2.up;
            while (Time.time < end) { top = Mathf.Max(top, Car.ForwardSpeed); yield return null; }
            Log($"HANDLING flat front left: {top * 3.6f:0} km/h after 5 s of full gas, turned {Mathf.DeltaAngle(yaw, Car.transform.eulerAngles.y):0} deg by itself");
            yield return LookSide(0, 6);
            yield return Shot("p_flat_drive");
            next.Move = Vector2.down;
            yield return Until(() => Car.ForwardSpeed < .3f, 8, "stopped");
            next.Move = Vector2.zero;
            next.Handbrake = true;
            yield return new WaitForSeconds(.5f);
            yield return GetOut(0);
            next.Handbrake = false;

            // jack, old wheel off
            yield return Go(At(side));
            yield return new WaitForSeconds(.5f);
            float low = At(new Vector3(-.8f, .5f, 2.45f)).y;
            yield return Hold(() => At(wheel), "Krikoyu kur", () => Car.JackedWheel == 0, "p_jacking");
            yield return new WaitForSeconds(1.8f);
            float up = At(new Vector3(-.8f, .5f, 2.45f)).y - low;
            Check(up > .1f && up < .35f, $"corner went up {up * 100:0} cm");
            yield return From("p_jacked", At(new Vector3(-3.4f, .9f, 4.0f)), At(new Vector3(-.9f, .4f, 2.2f)));
            yield return Hold(() => At(wheel), "Patlak tekeri sök", () => !harm.Mounted(0), "p_unscrew");
            yield return Until(() => Me.Inventory.Hands, 1, "old wheel in the hands");
            Check(Me.Inventory.Hands && Me.Inventory.Hands.Amount == 0, "and it is the flat one");
            yield return new WaitForSeconds(.5f);
            yield return Look(() => At(wheel), "Patlak tekeri tak", true);
            yield return Shot("p_hub");
            yield return From("p_carry", At(new Vector3(-3.8f, 1.6f, 4.6f)), At(new Vector3(-1.6f, .9f, 2.5f)));
            var old = Me.Inventory.Hands;
            yield return Go(At(new Vector3(-3.2f, 0, 0)));
            next.Drop = true;
            yield return Until(() => old.Place.Where == ItemWhere.Ground && old.Place.Settled, 10, "flat wheel lies on the ground");
            Check(Vector3.Distance(old.transform.position, Me.transform.position) < 5, "not far away");
            yield return Go(At(side));
            yield return Look(() => At(wheel), "Takmak için teker lazım", false);
            yield return Look(() => Car.JackPoint(0) - Vector3.up * .25f, "Önce tekeri tak", false);

            // spare on, jack away
            yield return Go(At(spare));
            yield return Use(() => Item.At(ItemWhere.OnCar, Car.NetworkObjectId, 0).Trigger.bounds.center, "Tekeri al");
            yield return Until(() => Me.Inventory.Hands, 1, "carrying the spare");
            yield return Go(At(side));
            yield return Hold(() => At(wheel), "Tekeri tak", () => harm.Mounted(0));
            Check(harm.Tyre(0) > .99f && !Me.Inventory.Hands, "spare is on the car");
            yield return Use(() => Car.JackPoint(0) - Vector3.up * .25f, "Krikoyu al");
            yield return Until(() => Car.JackedWheel < 0 && Me.Inventory.Find(ItemKind.Jack), 1, "jack is back in the pocket");
            yield return new WaitForSeconds(1.8f);
            Check(Mathf.Abs(Car.transform.InverseTransformPoint(Car.WheelMeshes[0].position).y - level) < .05f && Car.transform.up.y > .97f, "car stands level again");

            // the flat one goes into the trunk
            yield return Go(old.transform.position - Car.transform.forward * 1.2f);
            yield return Use(() => old.Trigger.bounds.center, "Patlak tekeri al");
            yield return Until(() => Me.Inventory.Hands == old, 1, "picked up the flat wheel");
            yield return Go(At(DoorSpot(0)));
            yield return Use(() => DoorPanel(0), "Kapıyı aç");
            yield return new WaitForSeconds(.6f);
            yield return Look(() => Car.SeatAnchors[0].position + Vector3.up * .15f, "Önce tekeri bırak", false);
            yield return Use(() => DoorPanel(0), "Kapıyı kapat");
            yield return Go(At(spare));
            yield return Use(() => At(new Vector3(.6f, 1.4f, .19f)), "Yedek tekeri yerine koy");
            yield return Until(() => old.Place.Where == ItemWhere.OnCar && old.Place.Index == 0, 1, "flat wheel is in the rack");
            yield return Go(At(locker));
            yield return Use(() => Car.Hatch.TransformPoint(new Vector3(0, .4f, 0)), "Dolabı kapat");
            yield return Until(() => !Car.TrunkOpen, 1, "locker closed");

            // a real crash, then a wreck
            yield return Go(At(DoorSpot(0)));
            yield return GetIn(0, false);
            yield return Place(Field(), 0, 0);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            wall.GetComponent<Renderer>().sharedMaterial = Car.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            wall.localScale = new Vector3(8, 6, 1);
            wall.position = Car.transform.position + Car.transform.forward * 7.6f;
            yield return new WaitForFixedUpdate();
            CarBody.linearVelocity = Car.transform.forward * 11;
            yield return Until(() => harm.Engine < .9f, 6, "the crash hurt the engine");
            Log($"HANDLING crash at 40 km/h: engine {harm.Engine:0.00}, pull {harm.Pull:0.00}, dents {harm.Dents}, tyres {harm.Tyre(0):0.00} {harm.Tyre(1):0.00}");
            Destroy(wall.gameObject);
            yield return new WaitForSeconds(1);
            yield return From("p_dent", At(new Vector3(-3.4f, 1.9f, 6.4f)), At(new Vector3(0, 1.0f, 2.6f)));
            Check(Car.Motor == EngineState.Off, "the crash killed the engine");
            harm.ServerHit(20, new Vector3(.6f, .9f, 3.4f));
            harm.ServerHit(20, new Vector3(-.6f, .9f, -3.6f));
            for (int i = 0; i < 4; i++) if (harm.Flat(i)) harm.ServerFitWheel(i, 1);
            yield return Place(Field(), 0, 0);
            yield return StartEngine();
            yaw = Car.transform.eulerAngles.y;
            next.Move = Vector2.up;
            yield return new WaitForSeconds(6);
            Log($"HANDLING wrecked engine ({harm.Engine:0.00}): {Car.ForwardSpeed * 3.6f:0} km/h after 6 s, pulled {Mathf.DeltaAngle(yaw, Car.transform.eulerAngles.y):0} deg to the {(harm.Pull > 0 ? "right" : "left")}");
            Check(Car.ForwardSpeed > 1.5f, "still drives, slowly");
            Check(harm.Smoke.particleCount > 3, $"smoke from the engine ({harm.Smoke.particleCount} puffs, {Car.Rpm:0} rpm)");
            yield return LookSide(0, 6);
            yield return Shot("p_wreck_drive");
            yield return Outside("p_wreck", new Vector3(-4.6f, 2.2f, 7f), new Vector3(0, 1.1f, 1.8f));
            yield return Outside("p_wreck_back", new Vector3(-4.0f, 2.2f, -7f), new Vector3(0, 1.1f, -1.8f));
            next.Move = Vector2.down;
            yield return Until(() => Car.ForwardSpeed < .3f, 8, "stopped");
            next.Move = Vector2.zero;
            next.Handbrake = true;
            yield return new WaitForSeconds(.5f);
            yield return GetOut(0);
            yield return Go(At(new Vector3(.2f, 0, 4.5f)));
            yield return Hold(() => At(new Vector3(0, 1.3f, 2.9f)), "Tamir et", () => !harm.NeedsTools, "p_repair");
            Check(harm.Engine == 1 && Me.Inventory.Find(ItemKind.Tools).Amount == 2, "engine is fine, two repairs left");
            yield return From("p_repaired", At(new Vector3(-3.4f, 1.9f, 6.4f)), At(new Vector3(0, 1.0f, 2.6f)));
            yield return Until(() => Player.All.Count == 1, 20, "friend is done");
        }

        /// The host drives into a wall with a friend beside them who holds something.
        IEnumerator CrashTest(bool host)
        {
            if (host) GameSession.Instance.HostLan();
            else { yield return new WaitForSeconds(2); GameSession.Instance.JoinLan("127.0.0.1"); }
            yield return Until(() => Me && Player.All.Count == 2, 25, "two players");
            yield return new WaitForSeconds(1.2f);
            var crash = Car.GetComponent<CarCrash>();
            if (!host)
            {
                yield return Grab(ItemKind.Apple, -Car.transform.forward * 1.1f);
                yield return Select(ItemKind.Apple);
                yield return Until(() => Car.Occupant(0) && !Car.IsDoorOpen(0), 25, "driver is in");
                yield return Go(Car.transform.TransformPoint(DoorSpot(1)));
                yield return GetIn(1, false);
                var apple = Me.Inventory.Held;
                yield return Until(() => crash.Count > 0, 40, "felt a light hit here too");
                float seen = Me.Feel.Trauma;
                yield return new WaitForSeconds(.2f);
                Check(seen > .05f && seen < .5f && Me.Inventory.Held == apple, $"light hit: small shake ({seen:0.00}), still holding the apple");
                yield return Until(() => crash.Last > crash.DropsThings, 40, "felt the hard hit");
                Check(Me.Feel.Trauma > .5f, $"hard hit shakes ({Me.Feel.Trauma:0.00})");
                yield return Shot("crash_inside");
                yield return Until(() => !Me.Inventory.Held && apple.Place.Where == ItemWhere.Ground, 2, "the apple flew out of the hand");
                yield return new WaitForSeconds(4);
                yield break;
            }
            yield return GetIn(0, false);
            yield return Until(() => Car.Occupant(1) && !Car.IsDoorOpen(1), 30, "friend is in");
            yield return Until(() => { Me.LookAt(Car.SeatAnchors[1].position + Vector3.up * .35f); return Me.Friend; }, 2, "can hand things to the friend in the next seat");
            yield return LookSide(0, 4);
            Vector3 field = Field();
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            wall.GetComponent<Renderer>().sharedMaterial = Car.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            wall.localScale = new Vector3(8, 6, 1);
            foreach (float v in new[] { 3.5f, 13 })
            {
                yield return Place(field, 0, 0);
                int hits = crash.Count;
                wall.position = Car.transform.position + Car.transform.forward * 5.4f;
                yield return new WaitForFixedUpdate();
                CarBody.linearVelocity = Car.transform.forward * v;
                yield return Until(() => crash.Count > hits, 6, $"hit the wall at {v * 3.6f:0} km/h");
                Log($"HANDLING crash at {v * 3.6f:0} km/h: lost {crash.Last * 3.6f:0} km/h, shake {Me.Feel.Trauma:0.00}, loudness {Loudness():0.000}");
                if (v > 5) yield return Outside("crash_wall", new Vector3(-5.5f, 2.2f, 2.5f), new Vector3(0, 1f, 2.5f));
                yield return new WaitForSeconds(2.5f);
                Check(crash.Count - hits <= 3, $"one crash is not many ({crash.Count - hits} hits)");
            }
            yield return new WaitForSeconds(2);
        }

        /// Key, starter, last drops of fuel, empty tank, stalling, getting out.
        IEnumerator EngineTest()
        {
            GameSession.Instance.HostLan();
            yield return Until(() => Me, 5, "hosting");
            yield return new WaitForSeconds(1.2f);
            var fx = Car.Effects;
            var ear = Camera.main.gameObject.AddComponent<Ear>();
            yield return WalkTo(DoorSpot(0));
            yield return Use(() => DoorPanel(0), "Kapıyı aç");
            yield return new WaitForSeconds(.6f);
            yield return Use(() => Car.SeatAnchors[0].position + Vector3.up * .15f, "Direksiyona geç");
            yield return Until(() => Me.SeatIndex == 0, 2, "at the wheel");
            yield return new WaitForSeconds(.8f);
            yield return Use(() => DoorPanel(0), "Kapıyı kapat");
            yield return new WaitForSeconds(1);
            yield return LookSide(0, 14);
            Check(Car.Motor == EngineState.Off && Car.Rpm < 1 && Loudness() < .001f, "engine is off and silent");
            yield return Shot("e_off");
            yield return LookSide(14, 26);
            yield return Shot("e_key");

            // the key
            Vector3 parked = Car.transform.position;
            float t0 = Time.time, tilt = 0, loud = 0;
            next.Engine = true;
            bool shot = false;
            while (Car.Motor != EngineState.Running && Time.time < t0 + 4)
            {
                yield return null;
                if (Car.Motor != EngineState.Cranking) continue;
                tilt = Mathf.Max(tilt, Vector3.Angle(Car.transform.up, Vector3.up));
                loud = Mathf.Max(loud, Loudness());
                if (!shot && Time.time > t0 + .32f) { shot = true; yield return Shot("e_crank"); }
            }
            float took = Time.time - t0;
            Check(took is > .7f and < 1.3f, $"starts after {took:0.0} s on the starter, loudness {loud:0.000}");
            float peak = 0;
            for (float end = Time.time + 1.2f; Time.time < end;) { peak = Mathf.Max(peak, Car.Rpm); yield return null; }
            yield return new WaitForSeconds(1);
            Check(peak > 800 && Car.Rpm is > 500 and < 640, $"revs jump to {peak:0} and settle at {Car.Rpm:0}");
            Check(Vector3.Distance(parked, Car.transform.position) < .06f, $"stays where it stands ({Vector3.Distance(parked, Car.transform.position) * 100:0.0} cm)");
            Log($"HANDLING idle loudness {Loudness():0.000}, tilt while cranking {tilt:0.00} deg");
            next.Engine = true;
            yield return new WaitForSeconds(1.5f);
            Check(Car.Motor == EngineState.Off && Car.Rpm < 40, "the key stops it");

            // stepping on the gas does the same
            yield return OnRoad();
            next.Move = Vector2.up;
            yield return new WaitForSeconds(3.5f);
            Check(Car.Motor == EngineState.Running && Car.ForwardSpeed > 5, $"gas starts it and drives off ({Car.ForwardSpeed * 3.6f:0} km/h after 3.5 s)");
            next.Engine = true;
            yield return new WaitForSeconds(1);
            Check(Car.Motor == EngineState.Off && Car.Controls.y == 0, "key works while rolling, held gas does not start it again");
            next.Move = Vector2.zero;
            yield return null;
            yield return StartEngine();

            // the last drops
            int coughs = fx.Coughs;
            Car.DevFuel(12);
            StartCoroutine(Lap(14, 5, (_, _) => { }));
            yield return new WaitForSeconds(5.2f);
            Check(fx.Coughs == coughs, "no coughing with fuel in the tank");
            Car.DevFuel(.5f);
            float from = Time.time, missing = 0, went = 0;
            StartCoroutine(Lap(14, 30, (_, _) => { }));
            bool photo = false;
            while (Car.Motor == EngineState.Running && Time.time < from + 25)
            {
                yield return null;
                if (Car.Missing) missing += Time.deltaTime;
                went += Car.ForwardSpeed * Time.deltaTime;
                if (!photo && fx.Coughs > coughs + 1) { photo = true; yield return Outside("e_cough", new Vector3(-4, 1.7f, -7), new Vector3(0, .8f, -1.8f)); }
            }
            float ran = Time.time - from;
            Check(fx.Coughs - coughs > 3, $"half a litre: {went:0} m in {ran:0} s, {fx.Coughs - coughs} coughs, {missing / ran * 100:0}% of the time without power");
            Check(Car.Motor == EngineState.Off && Car.Fuel == 0, "then the tank is empty and it stops");
            yield return new WaitForSeconds(.3f);
            yield return Shot("e_empty");
            StopAllLaps();
            next.Move = Vector2.down;
            yield return Until(() => Car.ForwardSpeed < .4f, 9, "rolled out");
            next.Move = Vector2.zero;
            yield return new WaitForSeconds(.5f);
            next.Engine = true;
            yield return new WaitForSeconds(.4f);
            Check(Car.Motor == EngineState.Cranking, "starter still turns without fuel");
            yield return new WaitForSeconds(1.5f);
            Check(Car.Motor == EngineState.Off, "but it does not catch");
            Car.DevFuel(10);

            // a wrecked engine takes longer
            Car.Damage.ServerHit(20, new Vector3(0, .9f, 3.4f));
            Car.Damage.ServerHit(20, new Vector3(0, .9f, 3.4f));
            t0 = Time.time;
            next.Engine = true;
            yield return Until(() => Car.Motor == EngineState.Running, 5, "wrecked engine starts");
            Check(Time.time - t0 > 1.8f, $"after {Time.time - t0:0.0} s");
            yield return GetOut(0);
            Check(Car.Motor == EngineState.Off, "getting out turns it off");
            ear.Save(Path.Combine(outDir, "engine.wav"));
        }

        /// Ends every running helper but not this test.
        void StopAllLaps() => lapStop = Time.time;
        float lapStop = -1;

        /// Alone and with three friends: pulling away, braking, cornering, rolling over.
        IEnumerator LoadTest(bool onRoad)
        {
            GameSession.Instance.HostLan();
            yield return Until(() => Me && Item.All.Count > 10, 5, "hosting");
            yield return new WaitForSeconds(1.2f);
            yield return GetIn(0, false);
            yield return new WaitForSeconds(1);
            var rb = CarBody;
            Check(Mathf.Abs(rb.mass - 2600) < 3 && (rb.centerOfMass - new Vector3(0, .66f, .45f)).magnitude < .01f, $"alone the truck is as it was tuned ({rb.mass:0.0} kg, centre {rb.centerOfMass:0.000})");
            if (onRoad) { Car.Load.DevFriends = 3; yield return new WaitForSeconds(1.6f); yield return FullOnRoad(); yield break; }
            Vector3 field = Field();
            var stop = new float[2]; var gain = new float[2]; var turn = new float[2]; var roll = new float[2]; var top = new float[2];
            for (int i = 0; i < 2; i++)
            {
                string who = i == 0 ? "alone" : "four people";
                Car.Load.DevFriends = i * 3;
                yield return new WaitForSeconds(1.6f);
                if (i == 1) Check(Mathf.Abs(rb.mass - 2855) < 5, $"with three friends {rb.mass:0} kg, centre {rb.centerOfMass:0.000}, grip {Car.Load.Grip:0.00}");
                RoadPath.Instance.DevLooseness = 0;
                yield return Place(field - Vector3.forward * 28, 0, 0);
                next.Move = Vector2.up;
                yield return new WaitForSeconds(4);
                gain[i] = Car.ForwardSpeed * 3.6f;
                yield return Place(field - Vector3.forward * 28, 0, 15);
                Vector3 p0 = Car.transform.position;
                next.Move = Vector2.down;
                float end = Time.time + 8;
                while (Car.ForwardSpeed > .5f && Time.time < end) yield return null;
                stop[i] = Vector3.Distance(p0, Car.transform.position);
                yield return Place(field - Vector3.forward * 22 - Vector3.right * 12, 0, 15);
                next.Move = Vector2.right;
                end = Time.time + 1.6f;
                float yaw = Car.transform.eulerAngles.y;
                while (Time.time < end)
                {
                    yield return new WaitForFixedUpdate();
                    roll[i] = Mathf.Max(roll[i], Mathf.Abs(Vector3.SignedAngle(Vector3.ProjectOnPlane(Vector3.up, Car.transform.forward), Car.transform.up, Car.transform.forward)));
                    turn[i] += Mathf.Abs(Mathf.DeltaAngle(yaw, Car.transform.eulerAngles.y));
                    yaw = Car.transform.eulerAngles.y;
                }
                next.Move = Vector2.zero;
                yield return new WaitForSeconds(1);
                Check(Car.transform.up.y > .8f, who + ": stays on its wheels");
                yield return Place(field - Vector3.forward * 22 - Vector3.right * 12, 0, 14);
                float grown = 0;
                yield return Hold(who + " full lock full gas 50 km/h", new Vector2(1, 1), false, 1.8f, (s, _, _) => grown = s);
                yield return Hold(who + "   then hands off", Vector2.zero, false, 1.5f);
                Check(grown < 60 && Mathf.Abs(Slide) < 12, $"{who}: slide of {grown:0} deg can be caught");
                RoadPath.Instance.DevLooseness = null;
                Log($"HANDLING {who}: {gain[i]:0} km/h after 4 s, stops from 54 km/h in {stop[i]:0.0} m, turns {turn[i]:0} deg in 1.6 s, leans {roll[i]:0.0} deg");
            }
            Check(gain[1] < gain[0] * .98f && stop[1] > stop[0] * 1.02f, "a full truck is slower and needs longer to stop");
        }

        IEnumerator FullOnRoad()
        {
            var road = Main;
            Vector3 dir = (road.Points[road.Rough + 1] - road.Points[road.Rough]).normalized;
            foreach (float v in new[] { 15f, 18f })
            {
                yield return Place(road.Points[road.Rough], Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 5);
                yield return Lap(v, 20, (slide, loose) => Check(slide < 16 && loose <= .6f /* a puddle */, $"full car is calm on the road at {v * 3.6f:0} km/h"));
                Log($"HANDLING full car, tyres after that: {string.Join(" ", Enumerable.Range(0, 4).Select(i => Car.Damage.Tyre(i).ToString("0.00")))}");
            }
            yield return Outside("l_full", new Vector3(-4.6f, 2f, 5.6f), new Vector3(0, 1.2f, 0));
            yield return LookSide(0, 6);
            yield return Shot("l_hud");
            // the worst that can happen: full car, wrecked engine, up the steepest bit of every road
            Car.Damage.ServerHit(20, new Vector3(0, .9f, 3.4f));
            Car.Damage.ServerHit(20, new Vector3(0, .9f, 3.4f));
            foreach (var way in Roads)
            {
                var p = way.Points;
                int steep = Enumerable.Range(0, p.Length - 1).OrderByDescending(i => Mathf.Abs(p[i + 1].y - p[i].y) / Vector3.Distance(p[i + 1], p[i])).First();
                dir = (p[steep + 1] - p[steep]).normalized;
                if (dir.y < 0) dir = -dir;
                yield return Place(p[steep], Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 0);
                yield return StartEngine();
                Vector3 low = Car.transform.position;
                next.Move = Vector2.up;
                yield return new WaitForSeconds(6);
                Check(Vector3.Dot(Car.transform.position - low, dir) > 6, $"wrecked and full ({CarBody.mass:0} kg) it still climbs {Mathf.Asin(dir.y) * Mathf.Rad2Deg:0.0} deg: {Vector3.Dot(Car.transform.position - low, dir):0.0} m in 6 s, now {Car.ForwardSpeed * 3.6f:0} km/h");
            }
        }

        /// Says why the screen went back to keyboard names.
        IEnumerator WatchFlips()
        {
            for (bool was = false; ; was = GameInput.UsingPad)
            {
                yield return null;
                if (was && !GameInput.UsingPad) Log($"HANDLING back to the keyboard: mouse {Mouse.current?.delta.ReadValue()}, button {Mouse.current?.leftButton.isPressed}, key {Keyboard.current?.allKeys.FirstOrDefault(k => k != null && k.isPressed)?.name}, pad {Gamepad.current?.name}, focus {Application.isFocused}");
            }
        }

        /// A made-up gamepad goes through the real mapping: menus, walking, driving, shaking.
        IEnumerator PadTest()
        {
            // An unfocused test window would ignore devices.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var pad = InputSystem.AddDevice<Gamepad>("PlaytestPad");
            var s = new GamepadState();
            void Send() => InputSystem.QueueStateEvent(pad, s);
            IEnumerator Press(GamepadButton b)
            {
                s = s.WithButton(b);
                Send();
                yield return null;
                yield return null;
                yield return null;
                s = s.WithButton(b, false);
                Send();
                yield return null;
                yield return null;
            }
            GameInput.Override = () =>
            {
                var f = new InputFrame();
                GameInput.AddPad(ref f, Me && Me.SeatIndex == 0);
                f.Look = Vector2.zero; // the playtest aims by itself
                return f;
            };
            IEnumerator PadUse(Func<Vector3> at, string prompt)
            {
                yield return Look(at, prompt, true);
                yield return Press(GamepadButton.West);
            }
            var ui = FindFirstObjectByType<UnityEngine.UIElements.UIDocument>().rootVisualElement;
            string Focused() => (ui.focusController.focusedElement as UnityEngine.UIElements.VisualElement)?.name;

            // Whoever sits at this computer may move the real mouse meanwhile; see what it does, then leave it out.
            float moved = 0;
            int moves = 0, keys = 0;
            for (float end = Time.time + 2; Time.time < end;)
            {
                yield return null;
                float d = Mouse.current != null ? Mouse.current.delta.ReadValue().magnitude : 0;
                if (d > 0) moves++;
                moved = Mathf.Max(moved, d);
                if (Keyboard.current != null && Keyboard.current.anyKey.isPressed) keys++;
            }
            Log($"HANDLING real devices in 2 s: mouse moved in {moves} frames, at most {moved:0} px; keys down in {keys} frames; window focused {Application.isFocused}");
            StartCoroutine(WatchFlips());
            if (role == "pad" && Mouse.current != null) InputSystem.DisableDevice(Mouse.current);
            if (role == "pad" && Keyboard.current != null) InputSystem.DisableDevice(Keyboard.current);

            // menu: down and up again, then host
            yield return Press(GamepadButton.DpadDown);
            yield return new WaitForSeconds(.3f);
            Check(GameInput.UsingPad && Focused() != null, $"title menu has focus ({Focused()})");
            string first = Focused();
            yield return Press(GamepadButton.DpadDown);
            yield return new WaitForSeconds(.3f);
            Check(Focused() != first, $"moves on in the menu ({first} -> {Focused()})");
            yield return Shot("k_title");
            for (int i = 0; i < 4 && Focused() != "host"; i++) { yield return Press(GamepadButton.DpadUp); yield return new WaitForSeconds(.3f); }
            Check(Focused() == "host", $"back on the first button ({Focused()})");
            yield return Press(GamepadButton.South);
            yield return Until(() => Me, 6, "button A hosts a game");
            if (!Me) yield break;
            yield return new WaitForSeconds(1.2f);
            Check(Focused() == null, "no hidden button keeps the focus");

            // pause
            yield return Press(GamepadButton.Start);
            yield return new WaitForSeconds(.4f);
            Check(Focused() == "resume", $"pause menu has focus ({Focused()})");
            yield return Shot("k_pause");
            yield return Press(GamepadButton.East);
            yield return new WaitForSeconds(.3f);
            Check(UnityEngine.UIElements.UQueryExtensions.Q(ui, "pause").ClassListContains("hidden"), "B closes it");

            // on foot
            yield return Go(Car.transform.TransformPoint(DoorSpot(0) + new Vector3(-3, 0, 0)));
            for (float end = Time.time + 6; Time.time < end;)
            {
                Vector3 d = Car.transform.TransformPoint(DoorSpot(0)) - Me.transform.position;
                d.y = 0;
                if (d.magnitude < .4f) break;
                Me.LookAt(Camera.main.transform.position + d.normalized * 5);
                s.leftStick = new Vector2(0, .8f);
                Send();
                yield return null;
            }
            s.leftStick = Vector2.zero;
            Send();
            Check(Vector3.Distance(Me.transform.position, Car.transform.TransformPoint(DoorSpot(0))) < 1, "left stick walks");
            yield return Look(() => DoorPanel(0), "Kapıyı aç", true);
            yield return Shot("k_door");
            yield return Press(GamepadButton.West);
            yield return new WaitForSeconds(.6f);
            yield return PadUse(() => Car.SeatAnchors[0].position + Vector3.up * .15f, "Direksiyona geç");
            yield return Until(() => Me.SeatIndex == 0, 2, "at the wheel");
            yield return new WaitForSeconds(.8f);
            yield return PadUse(() => DoorPanel(0), "Kapıyı kapat");
            yield return LookSide(0, 8);
            yield return Shot("k_seat");

            // driving
            yield return Press(GamepadButton.North);
            float shake = 0;
            for (float end = Time.time + .5f; Time.time < end;) { shake = Mathf.Max(shake, Rumble.Heavy); yield return null; }
            Check(shake > .1f && GameInput.UsingPad, $"starter shakes the pad ({shake:0.00})");
            yield return Until(() => Car.Motor == EngineState.Running, 3, "button Y starts the engine");
            yield return new WaitForSeconds(1);
            yield return Place(Field() - Vector3.forward * 28, 0, 0);
            s.rightTrigger = .4f;
            Send();
            yield return new WaitForSeconds(1.5f);
            Check(Car.Controls.y is > .3f and < .45f, $"half the trigger is half the gas ({Car.Controls.y:0.00})");
            float gentle = Car.ForwardSpeed;
            s.rightTrigger = 1;
            Send();
            yield return new WaitForSeconds(1.5f);
            Check(Car.Controls.y > .98f && Car.ForwardSpeed > gentle + 2, $"full trigger is full gas ({gentle * 3.6f:0} -> {Car.ForwardSpeed * 3.6f:0} km/h)");
            s.leftStick = new Vector2(.5f, 0);
            Send();
            yield return new WaitForSeconds(.5f);
            float half = Car.Controls.x;
            yield return Shot("k_drive");
            s.leftStick = new Vector2(1, 0);
            CarBody.linearVelocity = Car.transform.forward * 9; // the field may go uphill
            s = s.WithButton(GamepadButton.South); // the truck only slides with its wheels locked
            Send();
            shake = 0;
            for (float end = Time.time + 2; Time.time < end;) { shake = Mathf.Max(shake, Rumble.Fine); yield return null; }
            Check(half is > .15f and < .6f, $"half the stick steers less ({half:0.00})");
            Check(shake > .08f, $"a slide shakes the pad ({shake:0.00})");
            float set = PlayerPrefs.GetFloat("yol.rumble", 1);
            Options.Rumble = 0;
            yield return null;
            yield return null;
            Check(Rumble.Fine == 0 && Rumble.Heavy == 0, "and the setting switches that off");
            s = s.WithButton(GamepadButton.South, false);
            Send();
            Options.Rumble = set; // the player's own setting, on disk
            Options.DevDefaults();
            s.leftStick = Vector2.zero;
            s.rightTrigger = 0;
            Send();
            yield return Place(Field() - Vector3.forward * 28, 0, 12);
            s.leftTrigger = 1;
            Send();
            yield return new WaitForSeconds(.4f);
            Check(Car.Controls.z > .7f, $"left trigger brakes ({Car.Controls.z:0.00})");
            yield return Until(() => Car.ForwardSpeed < -1.5f, 8, "and then reverses");
            s.leftTrigger = 0;
            Send();
            s = s.WithButton(GamepadButton.South);
            Send();
            yield return Until(() => Car.Velocity.magnitude < .1f, 4, "A is the handbrake");
            s = s.WithButton(GamepadButton.South, false);
            Send();
            InputSystem.RemoveDevice(pad);
            yield return null;
            yield return null;
            Check(!GameInput.UsingPad || Gamepad.current != null, "keyboard names are back without a pad");
        }

        IEnumerator LooksAndReverse(Vector3 roadPlace, float roadYaw)
        {
            yield return Place(roadPlace, roadYaw, 14);
            StartCoroutine(Lap(16, 4, (_, _) => { }));
            yield return new WaitForSeconds(2.5f);
            yield return Outside("drive_dust", new Vector3(-6, 2.4f, -9), new Vector3(0, 1f, -1.5f));
            yield return Shot("drive_inside");
            yield return new WaitForSeconds(2);
            next.Move = Vector2.zero;
            next.Handbrake = true;
            yield return Until(() => Car.Velocity.magnitude < .05f, 6, "handbrake stops it");
            yield return new WaitForSeconds(1);
            Check(Car.Velocity.magnitude < .05f, "and holds it");
            next.Handbrake = false;
            next.Move = Vector2.down;
            yield return new WaitForSeconds(4);
            Check(Car.ForwardSpeed < -4 && Car.ForwardSpeed > -11 && Car.Engine.Gear == -1, $"reverses at {-Car.ForwardSpeed * 3.6f:0} km/h");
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
