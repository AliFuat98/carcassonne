using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace Yol
{
    /// Which car and seat a player is in. Index -1 means on foot.
    public struct SeatRef : INetworkSerializable, IEquatable<SeatRef>
    {
        public NetworkBehaviourReference Car;
        public sbyte Index;

        public static SeatRef None => new() { Index = -1 };

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Car);
            s.SerializeValue(ref Index);
        }

        public bool Equals(SeatRef o) => Index == o.Index && Car.Equals(o.Car);
    }

    /// First-person player: walking, looking, interacting, sitting. The owner moves it; the server
    /// approves everything that touches the car (doors, seats).
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(CharacterController))]
    public class Player : NetworkBehaviour
    {
        public static readonly List<Player> All = new();
        public static Player Local { get; private set; }

        public PlayerBody Body;
        public CapsuleCollider Capsule;
        public float WalkSpeed = 2.7f, SprintSpeed = 5.2f, JumpSpeed = 4.2f;
        public float Reach = 2.4f;
        public CameraFeel Feel = new();

        const float BlendTime = .5f, ServerReach = 3.6f, MaxExitSpeed = 2.5f, StepBack = .25f;

        readonly NetworkVariable<SeatRef> seat = new(SeatRef.None);
        readonly NetworkVariable<byte> slot = new();
        readonly NetworkVariable<Vector2> look = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public Car Car { get; private set; }
        public int SeatIndex { get; private set; } = -1;
        public int Slot => slot.Value;
        public Inventory Inventory { get; private set; }
        public Needs Needs { get; private set; }
        public bool Down => Needs.Down;
        public float Speed => velocity.magnitude;
        /// Where this player is looking, on every computer.
        public Quaternion Aim => Car ? Car.transform.rotation * Quaternion.Euler(look.Value.y, look.Value.x, 0) : Quaternion.Euler(look.Value.y, look.Value.x, 0);
        public string Prompt { get; private set; }
        public bool PromptUsable { get; private set; }
        public Interactable Target { get; private set; }
        /// 0..1 while E is held on something that takes time.
        public float Progress { get; private set; }
        /// Friend under the crosshair, for feeding and giving.
        public Player Friend { get; private set; }

        CharacterController cc;
        Camera cam;
        float plainView;
        float yaw, pitch, fall, blend = 1, camBlend = 1;
        Vector3 planar, lastPos, velocity;
        Vector3 blendPos, camFromPos;
        Quaternion blendRot, camFromRot;
        Car camFrame;
        bool grounded, workDone;
        float work, worked;
        Interactable workTarget;
        Vector3? wakePoint;
        Vector3 seatedEye;      // in the car's space, before the head sways
        bool doorsOffered = true;
        Interactable aimBox;    // what others aim at to help or feed this player
        static readonly Collider[] around = new Collider[16];
        static readonly RaycastHit[] hits = new RaycastHit[16];
        static int interactMask, groundMask;

        /// The driver needs both hands, and a wheel fits on nobody's lap.
        public bool CanCarry(ItemKind big) => big == ItemKind.Wheel ? !Car : SeatIndex != 0;

        public bool IsIn(Car car, int index) => IsSpawned && seat.Value.Index == index && seat.Value.Car.TryGet(out Car c) && c == car;

        public static Player ById(ulong id)
        {
            foreach (var p in All)
                if (p.NetworkObjectId == id) return p;
            return null;
        }

        void Awake()
        {
            Inventory = GetComponent<Inventory>();
            Needs = GetComponent<Needs>();
            cc = GetComponent<CharacterController>();
            aimBox = GetComponentInChildren<Interactable>();
            // An enabled controller remembers where the prefab was created (the world origin) and drags the
            // player back there, so it stays off until Netcode has put the player at the spawn point.
            cc.enabled = false;
            interactMask = LayerMask.GetMask("Interact");
            groundMask = LayerMask.GetMask("Default");
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            if (IsServer) slot.Value = (byte)GameSession.Instance.SlotOf(OwnerClientId);
            slot.OnValueChanged += (_, v) => Body.SetColor(v);
            Body.SetColor(slot.Value);
            Body.SetOwnerView(IsOwner);
            lastPos = transform.position;
            cc.enabled = IsOwner;
            if (!IsOwner) return;
            Local = this;
            yaw = transform.eulerAngles.y;
            cam = Camera.main;
            // Glide from the title view into the player's eyes.
            StartCameraBlend(null);
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (Local == this) Local = null;
        }

        // --- requests: owner -> server -------------------------------------------------------------

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ToggleDoorRpc(NetworkBehaviourReference carRef, int i)
        {
            if (Down || !carRef.TryGet(out Car car) || i < 0 || i >= Car.Seats) return;
            bool seatedHere = IsIn(car, i);
            if (!seatedHere && (seat.Value.Index >= 0 || Vector3.Distance(transform.position + Vector3.up, car.HandlesOutside[i].position) > ServerReach)) return;
            car.ServerToggleDoor(i);
            ReachRpc(carRef, i, seatedHere);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ToggleTrunkRpc(NetworkBehaviourReference carRef)
        {
            if (Down || seat.Value.Index >= 0 || !carRef.TryGet(out Car car) || !Behind(car)) return;
            car.ServerToggleTrunk();
            ReachTrunkRpc(carRef);
        }

        [Rpc(SendTo.Everyone)]
        void ReachTrunkRpc(NetworkBehaviourReference carRef)
        {
            if (carRef.TryGet(out Car car)) Body.Reach(car.TailgateHandle, 1);
        }

        /// Standing at the back bumper.
        bool Behind(Car car)
        {
            Vector3 l = car.transform.InverseTransformPoint(transform.position);
            return l.z is < -1.8f and > -4.6f && Mathf.Abs(l.x) < 1.9f;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SitRpc(NetworkBehaviourReference carRef, int i)
        {
            if (seat.Value.Index >= 0 || !carRef.TryGet(out Car car) || i < 0 || i >= Car.Seats) return;
            if (Down || !car.IsDoorOpen(i) || car.Occupant(i) || Inventory.Hands && (i == 0 || Inventory.Hands.Kind == ItemKind.Wheel)) return;
            if (Vector3.Distance(transform.position + Vector3.up, car.SeatAnchors[i].position) > ServerReach) return;
            seat.Value = new SeatRef { Car = car, Index = (sbyte)i };
            if (i == 0) car.ServerSetDriver(OwnerClientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ExitRpc()
        {
            int i = seat.Value.Index;
            if (i < 0 || !seat.Value.Car.TryGet(out Car car)) return;
            if (Down || !car.IsDoorOpen(i) || car.Velocity.magnitude > MaxExitSpeed + 1) return;
            ServerLeaveSeat();
        }

        public void ServerLeaveSeat()
        {
            int i = seat.Value.Index;
            if (i < 0) return;
            seat.Value.Car.TryGet(out Car car);
            seat.Value = SeatRef.None;
            if (i == 0 && car) car.ServerSetDriver(NetworkManager.ServerClientId);
        }

        /// Pull a fainted friend out of the car.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void PullOutRpc(NetworkBehaviourReference friendRef)
        {
            if (Down || Car || !friendRef.TryGet(out Player friend) || !friend.Down || !friend.Car) return;
            if (!friend.Car.IsDoorOpen(friend.SeatIndex) || Vector3.Distance(transform.position, friend.transform.position) > ServerReach) return;
            friend.ServerLeaveSeat();
        }

        /// Wake up somewhere else after nobody came to help.
        [Rpc(SendTo.Owner)]
        public void WakeRpc(Vector3 point)
        {
            wakePoint = point;
            Hud.Notify("Kimse yetişemedi. Benzinlikte uyandın, eşyaların bayıldığın yerde kaldı.");
        }

        [Rpc(SendTo.Everyone)]
        void ReachRpc(NetworkBehaviourReference carRef, int i, bool inside)
        {
            if (!carRef.TryGet(out Car car)) return;
            Body.Reach(inside ? car.HandlesInside[i] : car.HandlesOutside[i], inside ? i % 2 : 1);
        }

        // --- owner input -----------------------------------------------------------------------------

        void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            SyncSeat();
            if (wakePoint is { } wake && !Car)
            {
                wakePoint = null;
                Teleport(wake);
                GetComponent<NetworkTransform>().Teleport(wake, transform.rotation, transform.localScale);
                camBlend = 1;
            }
            var f = GameInput.Read(Car && SeatIndex == 0);
            if (Down) f = new InputFrame { Look = f.Look };
            yaw += f.Look.x;
            pitch = Mathf.Clamp(pitch - f.Look.y, -80, Car ? 72 : 84);
            if (Car)
            {
                yaw = Mathf.Clamp(yaw, -125, 125);
                if (SeatIndex == 0 && Car.IsOwner)
                {
                    Car.Drive(f.Move, f.Handbrake, f.Engine);
                    if (f.Recover) Car.Recover();
                }
            }
            else
            {
                yaw = Mathf.Repeat(yaw, 360);
                Walk(f, Time.deltaTime);
            }
            var q = new Vector2(Mathf.Round(yaw * 2) / 2, Mathf.Round(pitch * 2) / 2);
            if (look.Value != q) look.Value = q;
            FindTarget();
            if (work > 0) Work(f);
            else
            {
                Progress = worked = 0;
                if (f.Interact && Target && PromptUsable) Interact();
            }
            if (!f.Hold) workDone = false;
            Inventory.OwnerUpdate(f, Friend);
        }

        void Walk(InputFrame f, float dt)
        {
            // Someone lying on the ground only turns their eyes.
            if (!Down) transform.rotation = Quaternion.Euler(0, yaw, 0);
            Vector3 wish = transform.rotation * Vector3.ClampMagnitude(new Vector3(f.Move.x, 0, f.Move.y), 1) * (f.Sprint && !Inventory.Hands ? SprintSpeed : WalkSpeed);
            planar = Vector3.Lerp(planar, wish, 1 - Mathf.Exp(-(cc.isGrounded ? 12 : 2.5f) * dt));
            if (cc.isGrounded)
            {
                fall = -2;
                if (f.Jump) fall = JumpSpeed;
            }
            else fall -= 12.5f * dt;
            cc.Move((planar + Vector3.up * fall) * dt);
            PushOutOfCars();
            if (transform.position.y < -40) Teleport(GameSession.SpawnPoint(Slot));
        }

        /// The car ignores character colliders so a standing friend cannot stop it like a wall.
        /// Instead each player moves themselves out, and gets shoved if the car is moving.
        void PushOutOfCars()
        {
            foreach (var car in GameSession.Cars)
            {
                if (!car || (car.transform.position - transform.position).sqrMagnitude > 25) continue;
                foreach (var c in car.BodyColliders)
                {
                    if (!Physics.ComputePenetration(Capsule, transform.position, transform.rotation, c, c.transform.position, c.transform.rotation, out var dir, out float dist)) continue;
                    if (dir.y < .5f) { dir.y = 0; dir.Normalize(); }
                    else fall = Mathf.Max(fall, -1);
                    cc.Move(dir * (dist + .002f));
                    float hit = Vector3.Dot(car.Velocity, dir);
                    if (hit < 2.5f) continue;
                    planar = dir * hit * 1.1f;
                    fall = Mathf.Min(5, 1.5f + hit * .25f);
                }
            }
        }

        void Teleport(Vector3 p)
        {
            cc.enabled = false;
            transform.position = p;
            fall = 0;
            planar = Vector3.zero;
            cc.enabled = true;
        }

        // --- interaction ----------------------------------------------------------------------------

        void FindTarget()
        {
            var last = Target;
            Target = null;
            Prompt = null;
            PromptUsable = false;
            Friend = null;
            work = 0;
            if (!cam || blend < 1 || Down) return;
            if (Car) { FindTargetSeated(last); return; }
            float wall = Physics.Raycast(cam.transform.position, cam.transform.forward, out var solid, Reach, groundMask, QueryTriggerInteraction.Ignore) ? solid.distance + .3f : Reach;
            // From a step behind the eye: a ray does not see a trigger it starts in, like an open door right in front.
            int n = Physics.RaycastNonAlloc(cam.transform.position - cam.transform.forward * StepBack, cam.transform.forward, hits, Reach + StepBack, interactMask, QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var it = hits[i].collider.GetComponent<Interactable>();
                float away = Mathf.Max(0, hits[i].distance - StepBack);
                if (!it || away > wall) continue;
                if (it.Player && it.Player != this && !it.Player.Down) { Friend = it.Player; continue; }
                // An open door is seen through its own doorway, so the panel wins over the gap. Someone who
                // fainted wins over the seat around them, what lies in the trunk over the trunk, and anything over a bush.
                float d = away + (it.Kind is InteractKind.Doorway or InteractKind.Bush or InteractKind.Trunk ? Reach : it.Kind == InteractKind.Player ? -Reach : 0);
                if (d < best && Offer(it)) best = d;
            }
            if (Target) return;
            // Standing inside a bush there is nothing to look at.
            n = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * .5f, .3f, around, interactMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var it = around[i].GetComponent<Interactable>();
                if (it && it.Kind == InteractKind.Bush && Offer(it)) return;
            }
        }

        /// In the car the physics world is no help: at 70 km/h its triggers are up to 40 cm away from where the
        /// car is drawn, by a different amount every frame, which made the prompt flicker. So this looks along the
        /// view in the car's own space, without the sway of the head.
        void FindTargetSeated(Interactable last)
        {
            Transform c = Car.transform;
            Vector3 eye = c.TransformPoint(seatedEye), dir = c.rotation * (Quaternion.Euler(pitch, yaw, 0) * Vector3.forward);
            float speed = Car.Velocity.magnitude;
            doorsOffered = speed < (doorsOffered ? MaxExitSpeed + 1 : MaxExitSpeed - .5f);
            float best = float.MaxValue;
            foreach (var it in Car.Spots)
            {
                if (it.Kind is not (InteractKind.Door or InteractKind.Doorway) || it.Index != SeatIndex) continue;
                // Nobody opens a door at speed, so looking out of the window stays free of prompts.
                if (it.Kind == InteractKind.Door && !doorsOffered && !Car.IsDoorOpen(it.Index)) continue;
                if (!Along(it, eye, dir, it == last ? .05f : 0, out float d)) continue;
                if (it.Kind == InteractKind.Doorway) d += Reach;
                if (d < best && Offer(it)) best = d;
            }
            foreach (var p in All)
            {
                if (p == this || p.Car != Car || !p.aimBox || !Along(p.aimBox, eye, dir, p.aimBox == last ? .05f : 0, out float d)) continue;
                if (!p.Down) Friend = p;
                else if (d - Reach < best && Offer(p.aimBox)) best = d - Reach;
            }
        }

        /// Distance to a box trigger where it is drawn right now, not where physics last had it.
        bool Along(Interactable it, Vector3 eye, Vector3 dir, float extra, out float distance)
        {
            var box = (BoxCollider)it.Shape;
            Transform t = box.transform;
            var ray = new Ray(t.InverseTransformPoint(eye), t.InverseTransformDirection(dir));
            return new Bounds(box.center, box.size + Vector3.one * (2 * extra)).IntersectRay(ray, out distance) && distance < Reach;
        }

        bool Offer(Interactable it)
        {
            if (!Describe(it, out var text, out bool usable, out float seconds)) return false;
            (Target, Prompt, PromptUsable, work) = (it, text, usable, seconds);
            return true;
        }

        /// E has to stay down on the same thing until the job is done.
        void Work(InputFrame f)
        {
            if (!f.Hold || !PromptUsable || workDone) { Progress = worked = 0; return; }
            if (Target != workTarget) worked = 0;
            workTarget = Target;
            worked += Time.deltaTime;
            Progress = Mathf.Clamp01(worked / work);
            if (Progress < 1) return;
            workDone = true;
            Progress = worked = 0;
            Interact();
        }

        /// False when there is nothing to do with it right now. Seconds above 0 mean E must be held.
        bool Describe(Interactable it, out string text, out bool usable, out float seconds)
        {
            text = null;
            usable = true;
            seconds = 0;
            bool open = it.Kind <= InteractKind.Doorway && it.Car.IsDoorOpen(it.Index);
            Item hands = Inventory.Hands, can = Inventory.Can;
            if (Car && it.Kind > InteractKind.Doorway && it.Kind != InteractKind.Player) return false;
            switch (it.Kind)
            {
                case InteractKind.Door:
                    if (Car && it.Index != SeatIndex) return false;
                    text = open ? "Kapıyı kapat" : "Kapıyı aç";
                    return true;
                case InteractKind.Seat:
                    if (Car || !open) return false;
                    bool full = it.Car.Occupant(it.Index), busy = hands && (it.Index == 0 || hands.Kind == ItemKind.Wheel);
                    usable = !full && !busy;
                    text = full ? "Koltuk dolu" : busy ? $"Önce {hands.Info.It} bırak" : it.Index == 0 ? "Direksiyona geç" : "Koltuğa otur";
                    return true;
                case InteractKind.Doorway:
                    if (Car != it.Car || it.Index != SeatIndex || !open) return false;
                    usable = Car.Velocity.magnitude < MaxExitSpeed;
                    text = usable ? "Arabadan in" : "İnmek için yavaşla";
                    return true;
                case InteractKind.Item:
                    var item = it.Item;
                    if (item.Kind == ItemKind.Bag) usable = !Inventory.Bag;
                    else if (!item.Info.Big) usable = Inventory.FreeSlot() >= 0;
                    if (item.Place.Where == ItemWhere.OnCar)
                    {
                        // With nothing free to take it, the trunk itself answers: put something in.
                        if (!item.Car || !item.Car.TrunkOpen || hands || !usable) return false;
                    }
                    text = usable ? item.Name == "Patlak teker" ? "Patlak tekeri al" : item.Info.Take
                        : item.Kind == ItemKind.Bag ? "Zaten çantan var" : Inventory.Bag ? "Çantan dolu" : "Ceplerin dolu, bir çanta bul";
                    if (hands) (usable, text) = (false, "Ellerin dolu");
                    if (item.Place.Where == ItemWhere.UnderCar && item.Car && !item.Car.Damage.Mounted(item.Place.Index)) (usable, text) = (false, "Önce tekeri tak");
                    return true;
                case InteractKind.Tailgate:
                    if (!Behind(it.Car)) return false;
                    text = it.Car.TrunkOpen ? "Bagajı kapat" : "Bagajı aç";
                    return true;
                case InteractKind.Trunk:
                    if (!it.Car.TrunkOpen || !Behind(it.Car)) return false;
                    var load = Inventory.Held;
                    if (!load) { text = "Bagajı kapat"; return true; }
                    usable = it.Car.FreeTrunkSlot(load.Kind) >= 0;
                    text = usable ? $"Bagaja koy: {load.Name}" : load.Kind == ItemKind.Wheel ? "Bagajda tekere yer yok" : load.Kind == ItemKind.Jerrycan ? "Bagajda bidona yer yok" : "Bagaj dolu";
                    return true;
                case InteractKind.Wheel: return DescribeWheel(it.Car, it.Index, hands, out text, out usable, out seconds);
                case InteractKind.Hood:
                    var damage = it.Car.Damage;
                    if (!damage.NeedsTools) return false;
                    bool kit = Inventory.Find(ItemKind.Tools), still = it.Car.Velocity.magnitude < .5f;
                    usable = kit && !hands && still;
                    text = usable ? "Tamir et" : !still ? "Önce arabayı durdur" : !kit ? $"Motor %{damage.Engine * 100:0}, tamir takımı lazım" : "Ellerin dolu";
                    if (usable) seconds = Mathf.Lerp(6, 3, damage.Engine);
                    return true;
                case InteractKind.Player:
                    if (it.Player == this || !it.Player.Down) return false;
                    if (Inventory.Find(ItemKind.FirstAid))
                    {
                        text = "Arkadaşını kaldır";
                        seconds = 3;
                    }
                    else if (!Car && it.Player.Car && it.Player.Car.IsDoorOpen(it.Player.SeatIndex)) text = "Arkadaşını arabadan çıkar";
                    else (usable, text) = (false, "Kaldırmak için ilk yardım çantası lazım");
                    return true;
                case InteractKind.Pump:
                    usable = can && can.Amount < can.Info.Full;
                    text = usable ? "Bidonu doldur" : can ? "Bidon dolu" : "Benzin almak için bidon lazım";
                    if (usable) seconds = .5f + Inventory.FillTime * (1 - can.Amount / can.Info.Full);
                    return true;
                case InteractKind.FuelCap:
                    float room = it.Car.Tank - it.Car.Fuel;
                    usable = can && can.Amount > 0 && room > .5f && it.Car.Velocity.magnitude < 1;
                    text = usable ? "Benzin doldur" : room <= .5f ? "Depo dolu" : can && can.Amount <= 0 ? "Bidon boş" : can ? "Önce arabayı durdur" : hands ? "Ellerin dolu"
                        : $"Depoda {it.Car.Fuel:0} litre var, doldurmak için bidon lazım";
                    if (usable) seconds = .5f + Inventory.PourTime * Mathf.Min(room, can.Amount) / can.Info.Full;
                    return true;

                case InteractKind.Tap:
                    var bottle = Inventory.Held;
                    seconds = 1.2f;
                    if (Needs.Smelly) (text, seconds) = ("Yıkan", 2.5f);
                    else if (bottle && bottle.Kind == ItemKind.Canteen && bottle.Amount < bottle.Info.Full) text = "Matarayı doldur";
                    else if (Needs.Water < 96) text = "Su iç";
                    else (usable, text) = (false, "Susamadın");
                    return true;
                case InteractKind.Toilet:
                    usable = Needs.Bladder >= 10;
                    text = usable ? "Tuvaleti kullan" : "Tuvaletin yok";
                    seconds = 3;
                    return true;
                case InteractKind.Bush:
                    if (Needs.Bladder < 30) return false;
                    text = Inventory.Find(ItemKind.Paper) ? "Tuvaletini yap" : "Tuvaletini yap (kâğıdın yok)";
                    seconds = 4;
                    return true;
            }
            return false;
        }

        /// Jack under the car, wheel off, wheel on. Silent on a good wheel nobody is working on.
        bool DescribeWheel(Car car, int i, Item hands, out string text, out bool usable, out float seconds)
        {
            text = null;
            usable = false;
            seconds = 0;
            var damage = car.Damage;
            int lifted = car.JackedWheel;
            if (lifted >= 0 && lifted != i) return false;
            if (lifted < 0)
            {
                bool jack = Inventory.Find(ItemKind.Jack), flat = damage.Flat(i);
                if (!jack && !flat) return false;
                usable = jack && !hands && car.Velocity.magnitude < .5f;
                text = usable ? "Krikoyu kur" : !jack ? "Lastik patlak, kriko lazım" : hands ? "Ellerin dolu" : "Önce arabayı durdur";
                seconds = usable ? 2.5f : 0;
                return true;
            }
            if (damage.Mounted(i))
            {
                usable = !hands;
                text = hands ? "Ellerin dolu" : damage.Flat(i) ? "Patlak tekeri sök" : "Tekeri sök";
            }
            else
            {
                usable = hands && hands.Kind == ItemKind.Wheel;
                text = usable ? hands.Amount > 0 ? "Tekeri tak" : "Patlak tekeri tak" : "Takmak için teker lazım";
            }
            seconds = usable ? 3 : 0;
            return true;
        }

        void Interact()
        {
            switch (Target.Kind)
            {
                case InteractKind.Tailgate: ToggleTrunkRpc(Target.Car); break;
                case InteractKind.Trunk when !Inventory.Held: ToggleTrunkRpc(Target.Car); break;
                case InteractKind.Door: ToggleDoorRpc(Target.Car, Target.Index); break;
                case InteractKind.Seat: SitRpc(Target.Car, Target.Index); break;
                case InteractKind.Doorway: ExitRpc(); break;
                case InteractKind.Item: Inventory.TakeRpc(Target.Item); break;
                case InteractKind.Player:
                    if (Inventory.Find(ItemKind.FirstAid)) Inventory.ReviveRpc(Target.Player);
                    else PullOutRpc(Target.Player);
                    break;
                default: Inventory.WorkRpc(Target.Kind, Target.Index); break;
            }
        }

        // --- seat transitions and pose (everyone) -------------------------------------------------------

        void SyncSeat()
        {
            Car car = null;
            int index = seat.Value.Index;
            if (index >= 0 && !seat.Value.Car.TryGet(out car)) index = -1; // car not spawned here yet
            if (car == Car && index == SeatIndex) return;
            Car old = Car;
            int oldIndex = SeatIndex;
            Car = car;
            SeatIndex = index;
            if (car)
            {
                blend = 0;
                blendPos = car.transform.InverseTransformPoint(transform.position);
                blendRot = Quaternion.Inverse(car.transform.rotation) * transform.rotation;
                cc.enabled = false;
                if (!IsOwner) return;
                yaw = Mathf.Clamp(Mathf.DeltaAngle(car.transform.eulerAngles.y, yaw), -125, 125);
                StartCameraBlend(car);
            }
            else
            {
                blend = 1;
                if (!IsOwner || !old) return;
                old.Drive(Vector2.zero, true);
                yaw = old.transform.eulerAngles.y + yaw;
                transform.rotation = Quaternion.Euler(0, yaw, 0);
                Teleport(old.ExitPoint(oldIndex));
                StartCameraBlend(old);
            }
        }

        void LateUpdate()
        {
            if (!IsSpawned) return;
            float dt = Time.deltaTime;
            SyncSeat();
            if (Car)
            {
                // Everyone snaps the passenger to their own smoothed copy of the car, so nobody jitters in the seat.
                blend = Mathf.Min(1, blend + dt / BlendTime);
                float t = Mathf.SmoothStep(0, 1, blend);
                Transform c = Car.transform;
                Vector3 seatLocal = Car.SeatAnchors[SeatIndex].localPosition - Body.HipsBind;
                Vector3 arc = Vector3.up * (Mathf.Sin(t * Mathf.PI) * .10f);
                transform.SetPositionAndRotation(c.TransformPoint(Vector3.Lerp(blendPos, seatLocal, t) + arc), c.rotation * Quaternion.Slerp(blendRot, Quaternion.identity, t));
            }
            Vector3 v = dt > 0 ? (transform.position - lastPos) / dt : Vector3.zero;
            velocity = v.magnitude > 25 ? Vector3.zero : Vector3.Lerp(velocity, v, 1 - Mathf.Exp(-18 * dt));
            lastPos = transform.position;
            grounded = Physics.Raycast(transform.position + Vector3.up * .3f, Vector3.down, .62f, groundMask, QueryTriggerInteraction.Ignore) || IsOwner && cc.enabled && cc.isGrounded || Mathf.Abs(velocity.y) < .4f;

            Vector2 view = IsOwner ? new Vector2(yaw, pitch) : look.Value;
            float relativeYaw = Car ? view.x : 0;
            Body.Down = Down;
            Body.Carrying = Inventory.Hands ? PlayerBody.Carry.Big : Inventory.Held ? PlayerBody.Carry.Small : PlayerBody.Carry.Nothing;
            if (Inventory.Hands) Body.CarryWidth = Inventory.Hands.Info.Grip;
            Body.Pose(dt, velocity, grounded, Car, SeatIndex, blend, relativeYaw, view.y);
            if (IsOwner) MoveCamera(dt, relativeYaw);
        }

        void StartCameraBlend(Car frame)
        {
            if (!cam) return;
            camBlend = 0;
            camFrame = frame;
            camFromPos = frame ? frame.transform.InverseTransformPoint(cam.transform.position) : cam.transform.position;
            camFromRot = frame ? Quaternion.Inverse(frame.transform.rotation) * cam.transform.rotation : cam.transform.rotation;
        }

        void MoveCamera(float dt, float relativeYaw)
        {
            if (!cam) return;
            Vector3 p = Body.Eye(relativeYaw, pitch);
            Quaternion r = transform.rotation * Quaternion.Euler(pitch, relativeYaw, 0);
            if (Down && !Car) r = Quaternion.Euler(pitch, yaw, 0);
            if (Car)
            {
                r = Car.transform.rotation * Quaternion.Euler(pitch, relativeYaw, 0);
                seatedEye = Car.transform.InverseTransformPoint(p);
            }
            Feel.Apply(Car, dt, ref p, ref r);
            if (plainView == 0) plainView = cam.fieldOfView;
            cam.fieldOfView = plainView + Feel.Fov(Car, dt);
            if (camBlend < 1)
            {
                camBlend = Mathf.Min(1, camBlend + dt / (camFrame ? BlendTime : .9f));
                float t = Mathf.SmoothStep(0, 1, camBlend);
                Vector3 fp = camFrame ? camFrame.transform.TransformPoint(camFromPos) : camFromPos;
                Quaternion fr = camFrame ? camFrame.transform.rotation * camFromRot : camFromRot;
                p = Vector3.Lerp(fp, p, t);
                r = Quaternion.Slerp(fr, r, t);
            }
            cam.transform.SetPositionAndRotation(p, r);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hook: jump somewhere on foot.
        public void DevMove(Vector3 p) => wakePoint = p;

        /// Playtest hook: turn the view toward a world point through the normal look state.
        public void LookAt(Vector3 point)
        {
            Vector3 d = point - cam.transform.position;
            if (Car) d = Quaternion.Inverse(Car.transform.rotation) * d;
            Vector3 e = Quaternion.LookRotation(d).eulerAngles;
            yaw = Car ? Mathf.DeltaAngle(0, e.y) : e.y;
            pitch = Mathf.DeltaAngle(0, e.x);
        }
#endif
    }
}
