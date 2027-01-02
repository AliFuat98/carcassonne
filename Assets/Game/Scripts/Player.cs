using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// Which car and seat a player is in. Index -1 means on foot, Car.BedPlace on the bed of the truck.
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
        [Tooltip("Pull of the ground in m/s2, and while rising with the jump key held: less of it jumps higher")]
        public float Gravity = 12.5f, HeldGravity = 6.2f;
        /// Shorter than this is a tap and changes nothing.
        public const float Tap = .1f;
        public CameraFeel Feel = new();
        public WalkFeel Steps = new();
        [Tooltip("See-through goods while choosing their place: it is free, it is taken")]
        public Material GhostFree, GhostTaken, FrameFree, FrameTaken;
        public Mesh FrameMesh;

        const float MostTurn = 152, /* far enough to see the crew through the window behind the seats */ BlendTime = .5f, GetInTime = .7f, GetOutTime = .65f, ServerReach = 3.6f, MaxExitSpeed = 2.5f, StepBack = .25f;

        readonly NetworkVariable<SeatRef> seat = new(SeatRef.None);
        readonly NetworkVariable<byte> slot = new();
        /// Where the server put this player at the start.
        readonly NetworkVariable<WorldPoint> start = new();
        readonly NetworkVariable<Vector2> look = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        /// The truck, while sitting in its cab. And while standing on its bed. And either.
        public Car Car { get; private set; }
        public Car Bed { get; private set; }
        public Car Ride => Car ? Car : Bed;
        public BedRider Rider { get; private set; }
        public int SeatIndex { get; private set; } = -1;
        public int Slot => slot.Value;
        public Inventory Inventory { get; private set; }
        public Needs Needs { get; private set; }
        public Skills Skills { get; private set; }
        public bool Down => Needs.Down;
        public float Speed => Bed ? Rider.Speed.magnitude : velocity.magnitude;
        /// Where this player is looking, on every computer.
        public Quaternion Aim => Ride ? Ride.transform.rotation * Quaternion.Euler(look.Value.y, look.Value.x, 0) : Quaternion.Euler(look.Value.y, look.Value.x, 0);
        public string Prompt { get; private set; }
        public bool PromptUsable { get; private set; }
        public Interactable Target { get; private set; }
        /// 0..1 while E is held on something that takes time.
        public float Progress { get; private set; }
        /// Friend under the crosshair, for feeding and giving.
        public Player Friend { get; private set; }
        /// Left mouse and F on the goods under the crosshair, for the screen; null when they do nothing.
        public string LiftText { get; private set; }
        public string StrapText { get; private set; }
        /// Choosing a place on the bed for the goods in the hands.
        public bool Placing => putOn;

        CharacterController cc;
        Camera cam;
        float plainView;
        float yaw, pitch, fall, blend = 1, camBlend = 1;
        Vector3 planar, lastPos, velocity;
        Vector3 blendPos, camFromPos;
        Quaternion blendRot, camFromRot;
        Car camFrame;
        bool grounded, workDone, rising;
        float airborne;         // seconds since the jump
        float dropped;          // fastest fall since the feet left the ground
        float work, worked;
        Interactable workTarget;
        WorldPoint? wakePoint;
        Vector3 seatedEye;      // in the car's space, before the head sways
        bool doorsOffered = true, arrived;
        Quaternion lying = Quaternion.identity;
        Interactable aimBox;    // what others aim at to help or feed this player
        static readonly Collider[] around = new Collider[16];
        static readonly RaycastHit[] hits = new RaycastHit[16];
        static int interactMask, groundMask;

        /// The driver needs both hands, and some things fit on nobody's lap.
        public bool CanCarry(ItemKind big) => ItemInfo.Of(big).NoLap ? !Car : SeatIndex != 0;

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
            Skills = GetComponent<Skills>();
            Rider = GetComponent<BedRider>();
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
            if (IsServer)
            {
                slot.Value = (byte)GameSession.Instance.SlotOf(OwnerClientId);
                start.Value = WorldPoint.Of(transform.position);
            }
            else transform.position = start.Value.Local; // the host counts from another middle
            Origin.Moved += Shifted;
            slot.OnValueChanged += (_, v) => Body.SetColor(v);
            Body.SetColor(slot.Value);
            Body.SetOwnerView(IsOwner);
            lastPos = transform.position;
            cc.enabled = IsOwner;
            if (!IsOwner) return;
            Local = this;
            yaw = transform.eulerAngles.y;
            cam = Camera.main;
            Land.Instance.Hold(transform.position, 40);
            // Glide from the title view into the player's eyes.
            if ((cam.transform.position - transform.position).sqrMagnitude > 60 * 60) cam.transform.SetPositionAndRotation(transform.position + transform.rotation * new Vector3(0, 2.6f, -4), transform.rotation);
            StartCameraBlend(null);
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            Origin.Moved -= Shifted;
            if (Local == this) Local = null;
        }

        /// The whole world has been moved back to the middle: so have the points remembered here.
        void Shifted(Vector3 by)
        {
            lastPos += by;
            outTo += by;
            if (!camFrame) camFromPos += by;
            Body.Shifted(by);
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
            if (Down || seat.Value.Index >= 0 || !carRef.TryGet(out Car car) || !AtLocker(car)) return;
            car.ServerToggleTrunk();
            ReachTrunkRpc(carRef, false);
        }

        [Rpc(SendTo.Everyone)]
        void ReachTrunkRpc(NetworkBehaviourReference carRef, bool gate)
        {
            if (carRef.TryGet(out Car car)) Body.Reach(gate ? car.GateHandle : car.HatchHandle, 1);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ToggleGateRpc(NetworkBehaviourReference carRef)
        {
            if (Down || Car || !carRef.TryGet(out Car car) || !Behind(car) && !(Bed == car && Rider.Feet.z < CarCargo.Back + 1.8f)) return;
            car.ServerToggleGate();
            ReachTrunkRpc(carRef, true);
        }

        /// Hand in the goods in both hands at a depot.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void DeliverRpc(int depot)
        {
            var it = Inventory.Hands;
            if (Down || Ride || !it || Station.Instance.Depot(depot) is not { } desk || !desk) return;
            if (Vector3.Distance(transform.position + Vector3.up, desk.transform.position) < ServerReach) Trade.Instance.ServerHandIn(it, depot, Inventory);
        }

        /// Take the job on a notice, or give it up. The id is that of the job the player was reading about.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void JobRpc(int notice, ushort id, bool take)
        {
            if (Down || Ride || Station.Instance.Notice(notice) is not { } paper || !paper || Vector3.Distance(transform.position + Vector3.up, paper.transform.position) > ServerReach) return;
            if (take) Freight.Instance.ServerTake(notice, id);
            else Freight.Instance.ServerGiveUp(notice, id);
        }

        /// Standing behind the bed.
        bool Behind(Car car)
        {
            Vector3 l = car.transform.InverseTransformPoint(transform.position);
            return !Bed && l.z is < -3.4f and > -6.2f && Mathf.Abs(l.x) < 1.9f;
        }

        /// Standing on the right, in front of the tool locker.
        bool AtLocker(Car car)
        {
            Vector3 l = car.transform.InverseTransformPoint(transform.position);
            return !Bed && l.x is > .8f and < 3.4f && l.z is < 1.3f and > -2.6f;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SitRpc(NetworkBehaviourReference carRef, int i)
        {
            if (seat.Value.Index >= 0 || !carRef.TryGet(out Car car) || i < 0 || i > Car.BedPlace) return;
            if (i == Car.BedPlace)
            {
                Vector3 l = car.transform.InverseTransformPoint(transform.position);
                if (!Down && CarCargo.Beside(l, out var gap) && gap.magnitude < 1.3f && car.Velocity.magnitude < MaxExitSpeed + 1) seat.Value = new SeatRef { Car = car, Index = (sbyte)i };
                return;
            }
            if (Down || !car.IsDoorOpen(i) || car.Occupant(i) || Inventory.Hands && (i == 0 || Inventory.Hands.Info.NoLap)) return;
            if (Vector3.Distance(transform.position + Vector3.up, car.SeatAnchors[i].position) > ServerReach) return;
            seat.Value = new SeatRef { Car = car, Index = (sbyte)i };
            if (i == 0) car.ServerSetDriver(OwnerClientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ExitRpc()
        {
            int i = seat.Value.Index;
            if (i < 0 || !seat.Value.Car.TryGet(out Car car)) return;
            if (i == Car.BedPlace) { ServerLeaveSeat(); return; } // may also fall off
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
            if (Down || Ride || !friendRef.TryGet(out Player friend) || !friend.Down || !friend.Car) return;
            if (!friend.Car.IsDoorOpen(friend.SeatIndex) || Vector3.Distance(transform.position, friend.transform.position) > ServerReach) return;
            friend.ServerLeaveSeat();
        }

        /// Wake up somewhere else after nobody came to help.
        [Rpc(SendTo.Owner)]
        public void WakeRpc(WorldPoint point)
        {
            wakePoint = point;
            Hud.Notify("Kimse yetişemedi. Kamyonun yanında uyandın, eşyaların bayıldığın yerde kaldı.");
        }

        [Rpc(SendTo.Everyone)]
        void ReachRpc(NetworkBehaviourReference carRef, int i, bool inside)
        {
            if (!carRef.TryGet(out Car car)) return;
            Body.Reach(inside ? car.HandlesInside[i] : car.HandlesOutside[i], inside ? i % 2 : 1);
        }

        /// Which way the local player looks, relative to what they are standing or sitting in.
        public float ViewYaw => yaw;

        // --- owner input -----------------------------------------------------------------------------

        void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            SyncSeat();
            if (wakePoint is { } wake && !Ride)
            {
                wakePoint = null;
                outOf = null;
                Teleport(wake.Local);
                GetComponent<PlayerSync>().Jump();
                camBlend = 1;
            }
            var f = GameInput.Read(Car && SeatIndex == 0);
            if (Down) f = new InputFrame { Look = f.Look };
            if (Bed) Rider.Hold(ref f, yaw, Time.deltaTime);
            yaw += f.Look.x;
            pitch = Mathf.Clamp(pitch - f.Look.y, -80, Car ? 72 : 84);
            // Whoever holds something looks up over it, to see the next bend coming.
            if (Rider.Holding) pitch = Mathf.Lerp(pitch, 8, 1 - Mathf.Exp(-3 * Time.deltaTime));
            if (Car)
            {
                yaw = Mathf.Clamp(yaw, -MostTurn, MostTurn);
                if (SeatIndex == 0 && Car.IsOwner)
                {
                    Car.Drive(f.Move, f.Handbrake, f.Engine);
                    if (f.Recover) Car.Recover();
                }
            }
            else
            {
                yaw = Mathf.Repeat(yaw, 360);
                if (Bed) Rider.Walk(Bed, f, yaw, Time.deltaTime);
                else if (!outOf) Walk(f, Time.deltaTime);
            }
            var q = new Vector2(Mathf.Round(yaw * 2) / 2, Mathf.Round(pitch * 2) / 2);
            if (look.Value != q) look.Value = q;
            if (Placing)
            {
                // Quarter turns, with the key or the mouse wheel.
                putTurn = (byte)(putTurn + (f.Scroll != 0 ? f.Scroll : f.Recover ? 1 : 0) & 3);
                f.Scroll = 0;
            }
            FindTarget();
            if (work > 0) Work(f);
            else
            {
                Progress = worked = 0;
                if (f.Interact && Target && PromptUsable) Interact();
                else if (f.Interact && Bed && Placing && PromptUsable) Rider.PlaceRpc(Bed, putAt, putTurn);
            }
            if (Bed && Target && Target.Item && Target.Item.InBed)
            {
                if (f.Use && LiftText != null) { Inventory.TakeRpc(Target.Item); f.Use = false; }
                if (f.Engine && StrapText != null) Rider.StrapRpc(Target.Item);
            }
            if (!f.Hold) workDone = false;
            Inventory.OwnerUpdate(f, Friend);
        }

        void Walk(InputFrame f, float dt)
        {
            Land.Instance.Hold(transform.position);
            // Someone lying on the ground only turns their eyes.
            if (!Down) transform.rotation = Quaternion.Euler(0, yaw, 0);
            Vector3 wish = transform.rotation * Vector3.ClampMagnitude(new Vector3(f.Move.x, 0, f.Move.y), 1) * (f.Sprint && !Inventory.Hands ? SprintSpeed : WalkSpeed) * Inventory.CarrySpeed;
            planar = Vector3.Lerp(planar, wish, 1 - Mathf.Exp(-(cc.isGrounded ? 12 : 2.5f) * dt));
            if (cc.isGrounded)
            {
                fall = -2;
                jumped = f.Jump;
                if (f.Jump) (fall, rising, airborne) = (JumpSpeed, true, 0);
            }
            else
            {
                rising &= f.JumpHold && fall > 0;
                airborne += dt;
                fall -= (rising && airborne > Tap ? HeldGravity : Gravity) * dt;
                if (jumped) TryClimb(wish);
            }
            cc.Move((planar + Vector3.up * fall) * dt);
            PushOutOfCars();
            if (transform.position.y < -40) Teleport(GameSession.BesideTruck(Slot));
        }

        const float Grab = .65f, ArmsReach = 1.25f; // metres to the bed, and how far above the feet the hands get hold

        /// Somebody stands close enough to jump onto the bed.
        public bool NearBed
        {
            get
            {
                if (Ride) return false;
                foreach (var car in GameSession.Cars)
                    if (car && CarCargo.Beside(car.transform.InverseTransformPoint(transform.position), out var gap) && gap.magnitude < 1.4f) return true;
                return false;
            }
        }

        /// A jump against the truck ends on its bed: over the lowered tailgate, or with the hands on the boards and over them.
        void TryClimb(Vector3 wish)
        {
            if (Down || Time.time < nextClimb || wish.magnitude < .5f) return;
            foreach (var car in GameSession.Cars)
            {
                if (!car) continue;
                Vector3 l = car.transform.InverseTransformPoint(transform.position), to = car.transform.InverseTransformDirection(wish).normalized;
                if (!CarCargo.Beside(l, out var gap) || gap.magnitude > Grab || Vector2.Dot(gap.normalized, new Vector2(to.x, to.z)) < .5f) continue;
                float edge = CarCargo.Floor + (car.GateOpen && Mathf.Abs(l.x) < CarCargo.Side ? 0 : CarCargo.Boards);
                if (l.y < Mathf.Max(.25f, edge - ArmsReach)) continue;
                nextClimb = Time.time + .6f;
                string no = car.Velocity.magnitude >= MaxExitSpeed ? "Kasaya çıkmak için kamyon yavaşlamalı."
                    : Inventory.Hands && edge > CarCargo.Floor ? "Ellerin doluyken yalnızca açık kapaktan çıkabilirsin."
                    : !car.Cargo.Foothold(new Vector2(l.x, l.z), out _) ? "Kasanın burasında basacak yer yok." : null;
                if (no == null) SitRpc(car, Car.BedPlace);
                else Hud.Notify(no);
                return;
            }
        }

        float nextClimb;
        bool jumped;

        /// The car ignores character colliders so a standing friend cannot stop it like a wall.
        /// Instead each player moves themselves out, and gets shoved if the car is moving.
        void PushOutOfCars()
        {
            foreach (var car in GameSession.Cars)
            {
                if (!car || (car.transform.position - transform.position).sqrMagnitude > 49) continue;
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
            putOn = null;
            LiftText = StrapText = null;
            if (!cam || blend < 1 || outOf || Down || Rider.Holding) return;
            if (Car) { FindTargetSeated(last); return; }
            if (Bed) { FindTargetInBed(last); return; }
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
                float d = away + (it.Kind is InteractKind.Doorway or InteractKind.Bush or InteractKind.Trunk or InteractKind.Bed ? Reach : it.Kind == InteractKind.Player ? -Reach : it.Kind == InteractKind.Wheel ? .8f /* the jack stands behind it */ : 0);
                if (d < best && Offer(it)) best = d;
            }
            if (Target && Target.Kind != InteractKind.Bed) putOn = null;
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

        Car putOn;              // the truck whose bed the view points at, with goods in the hands
        Item putItem;
        Vector2 putAt;          // in its space
        byte putTurn;
        bool putFree;

        /// Goods in the hands go where the view meets the floor of the bed, or in front of what already stands there.
        /// Eye and direction in the truck's space. False when the view passes the bed.
        bool ChoosePlace(Car truck, Vector3 eye, Vector3 dir, Item goods, out float distance)
        {
            var flat = new Vector2(dir.x, dir.z);
            float along = Mathf.Max(.001f, flat.magnitude), reach = BedRider.PlaceReach(Bed);
            distance = dir.y < -.01f ? (eye.y - CarCargo.Floor) / -dir.y : float.MaxValue;
            foreach (var it in Item.All)
                if (truck.Cargo.Has(it) && BedBox(it).IntersectRay(new Ray(eye, dir), out float d)) distance = Mathf.Min(distance, d);
            flat /= along;
            Vector2 wish = new Vector2(eye.x, eye.z) + flat * Mathf.Min(distance * along, reach);
            if (truck.GateOpen && Bed && wish.y < CarCargo.Back - .35f) return false;
            // Newly picked up, it is turned the way its owner stands.
            if (goods != putItem) (putItem, putTurn) = (goods, (byte)(Mathf.RoundToInt(Mathf.Atan2(flat.x, flat.y) * Mathf.Rad2Deg / 90) & 3));
            if (Bed)
            {
                // Not on the own feet: as far ahead as it takes to stand clear of them.
                Vector2 clear = BedPose.Half(goods.Info, putTurn, 0) + Vector2.one * (BedRider.Radius + .02f), off = wish - new Vector2(Rider.Feet.x, Rider.Feet.z);
                float x = (clear.x - off.x * Mathf.Sign(flat.x)) / Mathf.Max(.001f, Mathf.Abs(flat.x)), z = (clear.y - off.y * Mathf.Sign(flat.y)) / Mathf.Max(.001f, Mathf.Abs(flat.y));
                wish += flat * Mathf.Max(0, Mathf.Min(x, z));
            }
            putFree = truck.Cargo.Fit(goods, wish, putTurn, BedRider.Nudge, BedRider.Deepest(Bed), out putAt);
            putOn = truck;
            return true;
        }

        /// The room goods take on the bed, in the truck's space.
        static Bounds BedBox(Item it)
        {
            var pose = it.Bed;
            Vector2 h = pose.HalfOf(it.Info);
            float tall = pose.TallOf(it.Info);
            return new Bounds(new Vector3(pose.At.x, CarCargo.Floor + pose.Y / 100f + tall / 2, pose.At.y), new Vector3(h.x * 2, tall, h.y * 2));
        }

        Vector3 ghostAt;
        Quaternion ghostTurn;
        bool ghostSeen;

        /// Shows the goods in the hands where they would stand.
        void DrawGhost(float dt)
        {
            if (!Placing || !putItem) { ghostSeen = false; return; }
            var (at, turn) = new BedPose { X = (short)(putAt.x * 1000), Z = (short)(putAt.y * 1000), Turn = putTurn }.Local(putItem.Info);
            if (!ghostSeen)
            {
                // It glides over from the hands.
                ghostAt = putOn.transform.InverseTransformPoint(putItem.transform.position);
                ghostTurn = Quaternion.Inverse(putOn.transform.rotation) * putItem.transform.rotation;
            }
            float k = 1 - Mathf.Exp(-22 * dt);
            (ghostAt, ghostTurn, ghostSeen) = (Vector3.Lerp(ghostAt, at, k), Quaternion.Slerp(ghostTurn, turn, k), true);
            var mesh = putItem.Models[(int)putItem.Kind].GetComponent<MeshFilter>().sharedMesh;
            Matrix4x4 bed = putOn.transform.localToWorldMatrix, where = bed * Matrix4x4.TRS(ghostAt, ghostTurn, Vector3.one * 1.015f); // a little bigger than what may already stand there
            var look = new RenderParams(putFree ? GhostFree : GhostTaken) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            for (int i = 0; i < mesh.subMeshCount; i++) Graphics.RenderMesh(look, mesh, i, where);
            // The room it takes, as a frame on the floor.
            look.material = putFree ? FrameFree : FrameTaken;
            Vector2 half = BedPose.Half(putItem.Info, putTurn, 0);
            const float line = .025f;
            void Strip(float x, float z, float wide, float deep) => Graphics.RenderMesh(look, FrameMesh, 0, bed * Matrix4x4.TRS(new Vector3(putAt.x + x, CarCargo.Floor + .012f, putAt.y + z), Quaternion.Euler(90, 0, 0), new Vector3(wide, deep, 1)));
            foreach (int s in new[] { -1, 1 })
            {
                Strip(s * (half.x - line / 2), 0, line, half.y * 2);
                Strip(0, s * (half.y - line / 2), half.x * 2 - 2 * line, line);
            }
        }

        /// On the bed, for the same reason: everything is looked up in the truck's own space.
        void FindTargetInBed(Interactable last)
        {
            Transform c = Bed.transform;
            Vector3 dir = Quaternion.Euler(pitch, yaw, 0) * Vector3.forward, eye = seatedEye;
            Vector3 worldEye = c.TransformPoint(eye), worldDir = c.rotation * dir;
            float best = float.MaxValue;
            foreach (var p in All)
            {
                if (p == this || p.Bed != Bed || !p.aimBox || !Along(p.aimBox, worldEye, worldDir, p.aimBox == last ? .05f : 0, out float d)) continue;
                if (!p.Down) Friend = p;
                else if (d - Reach < best && Offer(p.aimBox)) best = d - Reach;
            }
            var hands = Inventory.Hands;
            if (hands && hands.Info.Goods)
            {
                if (best == float.MaxValue && ChoosePlace(Bed, eye, dir, hands, out float floor))
                {
                    if (LooksAtGate(eye, dir, floor)) putOn = null;
                    else (Prompt, PromptUsable) = (putFree ? "Buraya koy" : "Burada yer yok", putFree);
                }
            }
            else if (!hands)
                foreach (var it in Item.All)
                {
                    if (!Bed.Cargo.Has(it) || !it.Trigger) continue;
                    var box = BedBox(it);
                    if (last && last.Item == it) box.Expand(.06f);
                    if (!box.IntersectRay(new Ray(eye, dir), out float d) || d > Reach || d >= best) continue;
                    if (Offer(it.Trigger.GetComponent<Interactable>())) best = d;
                }
            if (Placing) return;
            if (Target && Target.Item is { } goods && goods.InBed)
            {
                LiftText = "kaldır";
                bool still = Bed.Velocity.magnitude < BedRider.StrapSpeed || Skills.Has(Skill.TieMoving);
                if (goods.Bed.Fallen != 0) { }
                else if (goods.Bed.Strap > 95) StrapText = "kayışı çöz";
                else if (goods.Bed.Strap > 0) StrapText = "kayışı sık";
                else if (Bed.Cargo.FreeStraps > 0) StrapText = still ? "kayışla bağla" : null;
                return;
            }
            foreach (var it in Bed.Spots)
            {
                if (it.Kind != InteractKind.Gate || !AlongGate(eye, dir, it == last ? .05f : 0, out float d)) continue;
                if (d < best && Offer(it)) best = d;
            }
        }

        /// Straight at the shut tailgate, not over something nearer.
        bool LooksAtGate(Vector3 eye, Vector3 dir, float nearer)
        {
            foreach (var it in Bed.Spots)
                if (it.Kind == InteractKind.Gate && AlongGate(eye, dir, 0, out float d) && d < nearer) return Offer(it);
            return false;
        }

        /// From the bed the tailgate answers where it stands when shut, also while it hangs down out of sight.
        bool AlongGate(Vector3 eye, Vector3 dir, float extra, out float distance) =>
            new Bounds(new Vector3(0, CarCargo.Floor + .33f, CarCargo.Back), new Vector3(2.0f, .68f, .16f) + Vector3.one * (2 * extra)).IntersectRay(new Ray(eye, dir), out distance) && distance < Reach;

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
            if (Bed && it.Kind is not (InteractKind.Item or InteractKind.Player or InteractKind.Gate)) return false;
            switch (it.Kind)
            {
                case InteractKind.Door:
                    if (Car && it.Index != SeatIndex) return false;
                    text = open ? "Kapıyı kapat" : "Kapıyı aç";
                    return true;
                case InteractKind.Seat:
                    if (Car || !open) return false;
                    bool full = it.Car.Occupant(it.Index), busy = hands && (it.Index == 0 || hands.Info.NoLap);
                    usable = !full && !busy;
                    text = full ? "Koltuk dolu" : busy ? $"Önce {hands.Info.It} bırak" : it.Index == 0 ? "Direksiyona geç" : "Koltuğa otur";
                    return true;
                case InteractKind.Doorway:
                    if (Car != it.Car || it.Index != SeatIndex || !open) return false;
                    usable = Car.Velocity.magnitude < MaxExitSpeed;
                    text = usable ? "Kamyondan in" : "İnmek için yavaşla";
                    return true;
                case InteractKind.Item:
                    var item = it.Item;
                    if (item.InBed)
                    {
                        string whole = $"{(item.Deed.Job != 0 ? "emanet, " : "")}%{item.Amount * 100:0} sağlam";
                        if (Bed)
                        {
                            bool fallen = item.Bed.Fallen != 0;
                            text = fallen ? $"{item.Name} devrik, dikelt" : $"{item.Name} ({whole}): tut";
                            if (fallen) seconds = 1.2f;
                            return true;
                        }
                        // From the ground, over the lowered tailgate. With goods in the hands the bed itself answers.
                        if (!item.Car || !item.Car.GateOpen || !Behind(item.Car) || hands && hands.Info.Goods) return false;
                        usable = !hands;
                        text = hands ? "Ellerin dolu" : $"{item.Info.Take} ({whole})";
                        return true;
                    }
                    if (item.Kind == ItemKind.Bag) usable = !Inventory.Bag;
                    else if (!item.Info.Big) usable = Inventory.HasRoom(item.Kind);
                    if (item.Place.Where == ItemWhere.OnCar)
                    {
                        // With nothing free to take it, the trunk itself answers: put something in.
                        if (!item.Car || !item.Car.InReach(item.Place.Index) || hands || !usable) return false;
                    }
                    text = usable ? item.Name == "Patlak teker" ? "Patlak tekeri al" : item.Info.Take
                        : item.Kind == ItemKind.Bag ? "Zaten çantan var" : Inventory.Bag ? "Çantan dolu" : "Ceplerin dolu, bir çanta bul";
                    if (usable && item.ForSale)
                    {
                        int price = Trade.Instance.PriceOf(item, this);
                        if (!Trade.Instance.CanBuy(item, Inventory)) (usable, text) = (false, $"{item.Name} {price} lira, üstündeki para yetmiyor");
                        else text += $", {price} lira{Slate(price)}";
                        if (item.Info.Goods) text += Judge(item.Deed.Seller, item.Kind, "bugün ucuz", "bugün pahalı");
                    }
                    else if (usable && item.Deed.Job != 0) text += $" (emanet, {Destination(item)} gidecek)";
                    if (hands) (usable, text) = (false, "Ellerin dolu");
                    if (item.Place.Where == ItemWhere.UnderCar && item.Car && !item.Car.Damage.Mounted(item.Place.Index)) (usable, text) = (false, "Önce tekeri tak");
                    return true;
                case InteractKind.Hatch:
                    if (!AtLocker(it.Car)) return false;
                    text = it.Car.TrunkOpen ? "Dolabı kapat" : "Alet dolabını aç";
                    return true;
                case InteractKind.Gate:
                    if (!Bed && !Behind(it.Car)) return false;
                    text = it.Car.GateOpen ? "Kapağı kapat" : "Kasa kapağını aç";
                    return true;
                case InteractKind.Bed:
                    // Only for loading. People jump up and down.
                    if (!Behind(it.Car) || !hands || !hands.Info.Goods) return false;
                    if (!it.Car.GateOpen) { (text, usable) = ("Önce kasa kapağını aç", false); return true; }
                    Transform truck = it.Car.transform;
                    ChoosePlace(it.Car, truck.InverseTransformPoint(cam.transform.position), truck.InverseTransformDirection(cam.transform.forward), hands, out _);
                    (text, usable) = (putFree ? "Kasaya yükle" : "Burada yer yok", putFree);
                    return true;
                case InteractKind.Depot:
                    if (!hands || !hands.Info.Goods) { (usable, text) = (false, "Satacağın malı ve emanetleri buraya getir"); return true; }
                    string state = $"{hands.Name}, %{hands.Amount * 100:0} sağlam";
                    string Owed(int sum) => Trade.Instance.Debt > 0 ? $", {Mathf.Min(sum, Trade.Instance.Debt)} lirası borca" : "";
                    if (hands.Deed.Job != 0)
                    {
                        usable = Freight.Instance.Find(hands.Deed.Job, out var freight, out _) && freight.To == it.Index;
                        int fee = usable ? Freight.Pay(freight, hands, this) : 0;
                        text = usable ? $"Emaneti teslim et: {state}, {fee} lira{Owed(fee)}" : $"Bu emanet {Destination(hands)} gidecek";
                        return true;
                    }
                    int pay = Trade.Instance.Offer(hands, it.Index, this), paid = hands.Deed.Paid;
                    text = Trade.Sells(it.Index, hands.Kind) ? $"Geri ver: {state}, {pay} lira" : $"Sat: {state}, {pay} lira";
                    if (!Trade.Sells(it.Index, hands.Kind)) text += Judge(it.Index, hands.Kind, "bugün fiyat düşük", "bugün fiyat iyi");
                    text += Owed(pay);
                    if (paid > 0) text += $" ({paid} liraya aldın)";
                    return true;
                case InteractKind.Job:
                    var job = Freight.Instance.At(it.Index);
                    if (job.Id == 0) return false;
                    if (job.Taken)
                    {
                        text = "İşten vazgeç, malı sahibine bırak";
                        seconds = 2;
                        return true;
                    }
                    usable = Freight.Instance.RoomFor(it.Index);
                    text = usable ? $"İşi al: {Places.All[job.To].To} {job.Count} {ItemInfo.Of(job.Kind).Name.ToLower(ItemInfo.Turkish)}, {job.Count * job.Fee} lira" : "Önce yükleme yerindeki malları al";
                    return true;
                case InteractKind.Trunk:
                    var load = Inventory.Held;
                    if (it.Index == 1)
                    {
                        if (!load || load.Kind != ItemKind.Wheel) return false;
                        usable = it.Car.FreeTrunkSlot(ItemKind.Wheel) >= 0;
                        text = usable ? "Yedek tekeri yerine koy" : "Yedek teker yeri dolu";
                        return true;
                    }
                    if (!it.Car.TrunkOpen || !AtLocker(it.Car) || load && (load.Kind == ItemKind.Wheel || load.Info.Goods)) return false;
                    if (!load) { text = "Dolabı kapat"; return true; }
                    usable = it.Car.FreeTrunkSlot(load.Kind) >= 0;
                    text = usable ? $"Dolaba koy: {load.Name}" : load.Kind == ItemKind.Jerrycan ? "Dolapta bidona yer yok" : "Dolap dolu";
                    return true;
                case InteractKind.Wheel:
                    bool known = DescribeWheel(it.Car, it.Index, hands, out text, out usable, out seconds);
                    seconds *= Skills.By(this, Skill.QuickHands, Skills.WorkTime);
                    return known;
                case InteractKind.Hood:
                    var damage = it.Car.Damage;
                    if (!damage.NeedsTools) return false;
                    bool kit = Inventory.Find(ItemKind.Tools), still = it.Car.Velocity.magnitude < .5f;
                    usable = kit && !hands && still;
                    text = usable ? "Tamir et" : !still ? "Önce kamyonu durdur" : !kit ? $"Motor %{damage.Engine * 100:0}, tamir takımı lazım" : "Ellerin dolu";
                    if (usable) seconds = Mathf.Lerp(6, 3, damage.Engine) * Skills.By(this, Skill.QuickHands, Skills.WorkTime);
                    return true;
                case InteractKind.Player:
                    if (it.Player == this || !it.Player.Down) return false;
                    if (Inventory.Find(ItemKind.FirstAid))
                    {
                        text = "Arkadaşını kaldır";
                        seconds = 3;
                    }
                    else if (!Ride && it.Player.Car && it.Player.Car.IsDoorOpen(it.Player.SeatIndex)) text = "Arkadaşını kamyondan çıkar";
                    else (usable, text) = (false, "Kaldırmak için ilk yardım çantası lazım");
                    return true;
                case InteractKind.Pump:
                    usable = can && can.Amount < can.Info.Full;
                    int fill = can ? Trade.Instance.FuelCost(can.Info.Full - can.Amount) : 0;
                    text = usable ? $"Bidonu doldur, {fill} lira{Slate(fill)}" : can ? "Bidon dolu" : "Benzin almak için bidon lazım";
                    if (usable) seconds = .5f + Inventory.FillTime * (1 - can.Amount / can.Info.Full);
                    return true;
                case InteractKind.FuelCap:
                    float room = it.Car.Tank - it.Car.Fuel;
                    usable = can && can.Amount > 0 && room > .5f && it.Car.Velocity.magnitude < 1;
                    text = usable ? "Benzin doldur" : room <= .5f ? "Depo dolu" : can && can.Amount <= 0 ? "Bidon boş" : can ? "Önce kamyonu durdur" : hands ? "Ellerin dolu"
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

        /// Whoever has an eye for it sees how today's price stands to the usual one.
        string Judge(int place, ItemKind kind, string low, string high)
        {
            if (!Skills.Has(Skill.GoodEye)) return "";
            float now = Trade.Instance.Compared(place, kind);
            return ", " + (now < .92f ? low : now > 1.08f ? high : "bugün her zamanki fiyat");
        }

        /// What the money in the pockets does not cover is written down as a debt.
        string Slate(int price) => price > Inventory.Money ? " (veresiye)" : "";

        static string Destination(Item freight) => Freight.Instance.Find(freight.Deed.Job, out var job, out _) ? Places.All[job.To].To : "sahibine";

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
                if (Inventory.CanPatch(car, i))
                {
                    usable = car.Velocity.magnitude < .5f;
                    text = usable ? "Lastiği yama" : "Önce kamyonu durdur";
                    seconds = usable ? 4 : 0;
                    return true;
                }
                bool jack = Inventory.Find(ItemKind.Jack), flat = damage.Flat(i);
                if (!jack && !flat) return false;
                usable = jack && !hands && car.Velocity.magnitude < .5f;
                text = usable ? "Krikoyu kur" : !jack ? "Lastik patlak, kriko lazım" : hands ? "Ellerin dolu" : "Önce kamyonu durdur";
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

        /// Off the bed, over its edge: out into the road, with the speed of the truck. push is in the truck's space.
        public void StepOff(Vector3 push)
        {
            flying = Bed.Velocity + Bed.transform.rotation * push;
            ExitRpc();
        }

        Vector3? flying;

        void Interact()
        {
            switch (Target.Kind)
            {
                case InteractKind.Hatch: ToggleTrunkRpc(Target.Car); break;
                case InteractKind.Gate: ToggleGateRpc(Target.Car); break;
                case InteractKind.Bed: Rider.PlaceRpc(Target.Car, putAt, putTurn); break;
                case InteractKind.Depot: DeliverRpc(Target.Index); break;
                case InteractKind.Job:
                    var job = Freight.Instance.At(Target.Index);
                    JobRpc(Target.Index, job.Id, !job.Taken);
                    break;
                case InteractKind.Item when Bed && Target.Item.InBed:
                    if (Target.Item.Bed.Fallen != 0) Rider.StandUpRpc(Target.Item);
                    else Rider.StartGrip(Target.Item);
                    break;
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
            if (car == Ride && index == SeatIndex) return;
            Car old = Ride;
            int oldIndex = SeatIndex;
            Car = index == Car.BedPlace ? null : car;
            Bed = index == Car.BedPlace ? car : null;
            SeatIndex = index;
            arrived = true;
            if (car)
            {
                blend = 0;
                outOf = null;
                blendPos = car.transform.InverseTransformPoint(transform.position);
                blendRot = Quaternion.Inverse(car.transform.rotation) * transform.rotation;
                cc.enabled = false;
                if (!IsOwner) return;
                yaw = Mathf.DeltaAngle(car.transform.eulerAngles.y, yaw);
                if (Bed) Rider.Begin(Bed, transform.position);
                else yaw = Mathf.Clamp(yaw, -MostTurn, MostTurn);
                planar = Vector3.zero;
                if (!Bed) StartCameraBlend(car, true); // up there the view simply goes along with the body
            }
            else
            {
                blend = 1;
                Rider.End();
                if (!IsOwner || !old) return;
                yaw = old.transform.eulerAngles.y + yaw;
                (outFrom, outTurn) = (old.transform.InverseTransformPoint(transform.position), Quaternion.Inverse(old.transform.rotation) * transform.rotation);
                if (oldIndex == Car.BedPlace)
                {
                    if (flying is { } off)
                    {
                        transform.rotation = Quaternion.Euler(0, yaw, 0);
                        Teleport(transform.position);
                        (planar, fall) = (new Vector3(off.x, 0, off.z), Mathf.Clamp(off.y, -8, 3));
                        flying = null;
                        return;
                    }
                    outTo = old.ClimbDownPoint(Rider.Feet.x);
                }
                else
                {
                    old.Drive(Vector2.zero, true);
                    outTo = old.ExitPoint(oldIndex);
                }
                (outOf, outBlend, outSeat) = (old, 0, oldIndex);
                cc.enabled = false;
                StartCameraBlend(old, true);
            }
        }

        // Getting off: the body travels from the seat to the ground and the eyes stay in its head.
        Car outOf;
        int outSeat;
        float outBlend;
        Vector3 outFrom, outTo;     // in the truck's space, in the world
        Quaternion outTurn;

        /// Between the seat and the ground, in the truck's space, through the doorway and not through the roof or the door.
        static Vector3 ThroughDoor(Vector3 ground, Vector3 seat, float t)
        {
            var door = new Vector3(Mathf.Sign(ground.x) * 1.2f, Mathf.Lerp(ground.y, seat.y, .7f), seat.z - .05f);
            return Vector3.Lerp(Vector3.Lerp(ground, door, t), Vector3.Lerp(door, seat, t), t);
        }

        void GetOff(float dt)
        {
            outBlend = Mathf.Min(1, outBlend + dt / GetOutTime);
            float t = Mathf.SmoothStep(0, 1, outBlend);
            Transform c = outOf.transform;
            Vector3 to = c.InverseTransformPoint(outTo);
            bool door = outSeat != Car.BedPlace && Mathf.Abs(to.x) > 1; // not out over the front or the back
            Vector3 p = door ? ThroughDoor(to, outFrom, 1 - t) : Vector3.Lerp(outFrom, to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * .3f);
            transform.SetPositionAndRotation(c.TransformPoint(p), Quaternion.Slerp(c.rotation * outTurn, Quaternion.Euler(0, yaw, 0), Mathf.SmoothStep(0, 1, outBlend * 1.8f))); // first turns to the way out
            if (outBlend < 1) return;
            outOf = null;
            Teleport(outTo);
        }

        void LateUpdate()
        {
            if (!IsSpawned) return;
            float dt = Time.deltaTime;
            SyncSeat();
            Rider.Step(arrived, dt);
            arrived = false;
            if (Ride)
            {
                // Everyone snaps the passenger to their own smoothed copy of the car, so nobody jitters in the seat.
                blend = Mathf.Min(1, blend + dt / (Bed ? BlendTime : GetInTime));
                // A jump goes on without stopping first.
                float t = Bed ? 1 - (1 - blend) * (1 - blend) : Mathf.SmoothStep(0, 1, blend);
                Transform c = Ride.transform;
                Vector3 seatLocal = Bed ? Rider.Feet + Vector3.up * CarCargo.Floor : Car.SeatAnchors[SeatIndex].localPosition - Body.HipsBind;
                Quaternion facing = Bed && !Down ? Quaternion.Euler(0, IsOwner ? yaw : look.Value.x, 0) : Bed ? lying : Quaternion.identity;
                if (Bed) lying = facing;
                Vector3 arc = Vector3.up * (Mathf.Sin(t * Mathf.PI) * (Mathf.Abs(blendPos.x) > CarCargo.Side || !Ride.GateOpen ? .6f : .2f)); // over the boards or not
                transform.SetPositionAndRotation(c.TransformPoint(Bed ? Vector3.Lerp(blendPos, seatLocal, t) + arc : ThroughDoor(blendPos, seatLocal, t)), c.rotation * Quaternion.Slerp(blendRot, facing, t));
            }
            else if (outOf) GetOff(dt);
            Vector3 v = dt > 0 ? (transform.position - lastPos) / dt : Vector3.zero;
            velocity = v.magnitude > 25 ? Vector3.zero : Vector3.Lerp(velocity, v, 1 - Mathf.Exp(-18 * dt));
            lastPos = transform.position;
            grounded = Physics.Raycast(transform.position + Vector3.up * .3f, Vector3.down, .62f, groundMask, QueryTriggerInteraction.Ignore) || IsOwner && cc.enabled && cc.isGrounded || Mathf.Abs(velocity.y) < .4f;
            Vector3 moving = velocity;
            if (Bed) (grounded, moving) = (Rider.OnFloor, Bed.transform.rotation * Rider.Speed);

            Vector2 view = IsOwner ? new Vector2(yaw, pitch) : look.Value;
            // How far the head is turned on the body, which itself still turns while getting in and out.
            float relativeYaw = Car ? Mathf.DeltaAngle((Quaternion.Inverse(Car.transform.rotation) * transform.rotation).eulerAngles.y, view.x) : outOf ? Mathf.DeltaAngle(transform.eulerAngles.y, yaw) : 0;
            Body.Down = Down;
            Body.Carrying = Inventory.Hands && !(IsOwner && Placing && !Inventory.Hands.Info.OnBack) ? Inventory.Hands.Info.OnBack ? PlayerBody.Carry.Back : PlayerBody.Carry.Big : Inventory.Held ? PlayerBody.Carry.Small : PlayerBody.Carry.Nothing;
            if (Inventory.Hands) Body.CarryWidth = Inventory.Hands.Info.Grip;
            Body.Brace(Rider.Holding);
            if (Inventory.Hands) Body.CarryDeep = Inventory.Hands.Info.Deep;
            Body.Pose(dt, moving, grounded, Car, SeatIndex, blend, relativeYaw, view.y);
            if (!IsOwner) return;
            Tread(dt, moving);
            MoveCamera(dt, relativeYaw);
            DrawGhost(dt);
        }

        /// What the own view feels of the feet.
        void Tread(float dt, Vector3 moving)
        {
            float speed = new Vector2(moving.x, moving.z).magnitude, landed = 0;
            bool walks = !Car && !Down;
            if (!walks) dropped = 0;
            else if (!grounded) dropped = Mathf.Max(dropped, -moving.y);
            else (landed, dropped) = (dropped, 0);
            Steps.Step(Body.Strides, walks && grounded ? speed : 0, walks ? Vector3.Dot(moving, transform.right) : 0, landed, dt);
        }

        /// inHead: the eyes go where the body goes, and only the view turns softly.
        void StartCameraBlend(Car frame, bool inHead = false)
        {
            if (!cam) return;
            camBlend = 0;
            camInHead = inHead;
            camFrame = frame;
            camFromPos = frame ? frame.transform.InverseTransformPoint(cam.transform.position) : cam.transform.position;
            camFromRot = frame ? Quaternion.Inverse(frame.transform.rotation) * cam.transform.rotation : cam.transform.rotation;
        }

        bool camInHead;
        Vector3 peek;

        /// Whoever holds something taller than themselves looks past it, on the side where they stand. In the truck's space.
        Vector3 Peek(float dt)
        {
            var it = Rider.Holding;
            Vector3 want = Vector3.zero;
            if (it && it.Info.Size.y > Body.EyeHeight)
            {
                Vector3 to = new Vector3(it.Bed.At.x, 0, it.Bed.At.y) - new Vector3(Rider.Feet.x, 0, Rider.Feet.z);
                Vector3 side = Mathf.Abs(to.x) > Mathf.Abs(to.z) ? Vector3.forward : Vector3.right;
                Vector2 half = it.Bed.HalfOf(it.Info);
                float off = -Vector3.Dot(to, side), way = Mathf.Abs(off) > .08f ? Mathf.Sign(off) : peek.sqrMagnitude > .01f ? Mathf.Sign(Vector3.Dot(peek, side)) : 1;
                want = side * (way * Mathf.Clamp((side.x > 0 ? half.x : half.y) + .16f - off * way, 0, .6f));
            }
            return peek = Vector3.Lerp(peek, want, 1 - Mathf.Exp(-6 * dt));
        }

        void MoveCamera(float dt, float relativeYaw)
        {
            if (!cam) return;
            Vector3 p = Body.Eye(relativeYaw, pitch);
            Quaternion r = transform.rotation * Quaternion.Euler(pitch, relativeYaw, 0);
            if (Down && !Car) r = Quaternion.Euler(pitch, yaw, 0);
            if (Car)
            {
                r = Car.transform.rotation * Quaternion.Euler(pitch, yaw, 0);
                seatedEye = Car.transform.InverseTransformPoint(p);
            }
            if (Bed)
            {
                r = Bed.transform.rotation * Quaternion.Euler(pitch, yaw, 0);
                seatedEye = Bed.transform.InverseTransformPoint(p);
                p += Bed.transform.rotation * Peek(dt);
            }
            Steps.Apply(ref p, ref r);
            Feel.Apply(Ride, dt, ref p, ref r);
            if (plainView == 0) plainView = cam.fieldOfView;
            cam.fieldOfView = plainView + Feel.Fov(Car, dt) + Steps.Fov(!Ride && velocity.magnitude > WalkSpeed + 1, dt);
            if (camBlend < 1)
            {
                camBlend = Mathf.Min(1, camBlend + dt / (camFrame ? BlendTime : .9f));
                float t = Mathf.SmoothStep(0, 1, camBlend);
                Vector3 fp = camFrame ? camFrame.transform.TransformPoint(camFromPos) : camFromPos;
                Quaternion fr = camFrame ? camFrame.transform.rotation * camFromRot : camFromRot;
                if (!camInHead) p = Vector3.Lerp(fp, p, t);
                r = Quaternion.Slerp(fr, r, t);
            }
            Body.SeenFromOutside(camBlend < 1 && !camInHead);
            cam.transform.SetPositionAndRotation(p, r);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hook: jump somewhere on foot.
        public void DevMove(Vector3 p) => wakePoint = WorldPoint.Of(p);

        public byte PutTurn => putTurn;

        /// Playtest hook: turn the view toward a world point through the normal look state.
        public void LookAt(Vector3 point)
        {
            Vector3 d = point - cam.transform.position;
            if (Ride) d = Quaternion.Inverse(Ride.transform.rotation) * d;
            Vector3 e = Quaternion.LookRotation(d).eulerAngles;
            yaw = Car ? Mathf.DeltaAngle(0, e.y) : e.y;
            pitch = Mathf.DeltaAngle(0, e.x);
        }
#endif
    }
}
