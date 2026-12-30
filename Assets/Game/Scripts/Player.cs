using System;
using System.Collections.Generic;
using Unity.Netcode;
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

        const float BlendTime = .5f, ServerReach = 3.6f, MaxExitSpeed = 2.5f;

        readonly NetworkVariable<SeatRef> seat = new(SeatRef.None);
        readonly NetworkVariable<byte> slot = new();
        readonly NetworkVariable<Vector2> look = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public Car Car { get; private set; }
        public int SeatIndex { get; private set; } = -1;
        public int Slot => slot.Value;
        public string Prompt { get; private set; }
        public bool PromptUsable { get; private set; }
        public Interactable Target { get; private set; }

        CharacterController cc;
        Camera cam;
        float yaw, pitch, fall, blend = 1, camBlend = 1;
        Vector3 planar, lastPos, velocity;
        Vector3 blendPos, camFromPos;
        Quaternion blendRot, camFromRot;
        Car camFrame;
        bool grounded;
        static readonly RaycastHit[] hits = new RaycastHit[16];
        static int interactMask, groundMask;

        public bool IsIn(Car car, int index) => IsSpawned && seat.Value.Index == index && seat.Value.Car.TryGet(out Car c) && c == car;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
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
            if (!carRef.TryGet(out Car car) || i < 0 || i >= Car.Seats) return;
            bool seatedHere = IsIn(car, i);
            if (!seatedHere && (seat.Value.Index >= 0 || Vector3.Distance(transform.position + Vector3.up, car.HandlesOutside[i].position) > ServerReach)) return;
            car.ServerToggleDoor(i);
            ReachRpc(carRef, i, seatedHere);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SitRpc(NetworkBehaviourReference carRef, int i)
        {
            if (seat.Value.Index >= 0 || !carRef.TryGet(out Car car) || i < 0 || i >= Car.Seats) return;
            if (!car.IsDoorOpen(i) || car.Occupant(i)) return;
            if (Vector3.Distance(transform.position + Vector3.up, car.SeatAnchors[i].position) > ServerReach) return;
            seat.Value = new SeatRef { Car = car, Index = (sbyte)i };
            if (i == 0) car.ServerSetDriver(OwnerClientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ExitRpc()
        {
            int i = seat.Value.Index;
            if (i < 0 || !seat.Value.Car.TryGet(out Car car)) return;
            if (!car.IsDoorOpen(i) || car.Velocity.magnitude > MaxExitSpeed + 1) return;
            seat.Value = SeatRef.None;
            if (i == 0) car.ServerSetDriver(NetworkManager.ServerClientId);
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
            var f = GameInput.Read();
            yaw += f.Look.x;
            pitch = Mathf.Clamp(pitch - f.Look.y, -80, Car ? 72 : 84);
            if (Car)
            {
                yaw = Mathf.Clamp(yaw, -125, 125);
                if (SeatIndex == 0 && Car.IsOwner)
                {
                    Car.Drive(f.Move, f.Handbrake);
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
            if (f.Interact && Target && PromptUsable) Interact();
        }

        void Walk(InputFrame f, float dt)
        {
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            Vector3 wish = transform.rotation * Vector3.ClampMagnitude(new Vector3(f.Move.x, 0, f.Move.y), 1) * (f.Sprint ? SprintSpeed : WalkSpeed);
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
            Target = null;
            Prompt = null;
            PromptUsable = false;
            if (!cam || blend < 1) return;
            int n = Physics.RaycastNonAlloc(cam.transform.position, cam.transform.forward, hits, Reach, interactMask, QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var it = hits[i].collider.GetComponent<Interactable>();
                if (!it) continue;
                // An open door is seen through its own doorway, so the panel wins over the gap.
                float d = hits[i].distance + (it.Kind == InteractKind.Doorway ? Reach : 0);
                if (d >= best || !Describe(it, out var text, out bool usable)) continue;
                best = d;
                Target = it;
                Prompt = text;
                PromptUsable = usable;
            }
        }

        bool Describe(Interactable it, out string text, out bool usable)
        {
            text = null;
            usable = true;
            bool open = it.Car.IsDoorOpen(it.Index);
            switch (it.Kind)
            {
                case InteractKind.Door:
                    if (Car && it.Index != SeatIndex) return false;
                    text = open ? "Kapıyı kapat" : "Kapıyı aç";
                    return true;
                case InteractKind.Seat:
                    if (Car || !open) return false;
                    usable = !it.Car.Occupant(it.Index);
                    text = !usable ? "Koltuk dolu" : it.Index == 0 ? "Direksiyona geç" : "Koltuğa otur";
                    return true;
                case InteractKind.Doorway:
                    if (Car != it.Car || it.Index != SeatIndex || !open) return false;
                    usable = Car.Velocity.magnitude < MaxExitSpeed;
                    text = usable ? "Arabadan in" : "İnmek için yavaşla";
                    return true;
            }
            return false;
        }

        void Interact()
        {
            switch (Target.Kind)
            {
                case InteractKind.Door: ToggleDoorRpc(Target.Car, Target.Index); break;
                case InteractKind.Seat: SitRpc(Target.Car, Target.Index); break;
                case InteractKind.Doorway: ExitRpc(); break;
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
            if (Car) r = Car.transform.rotation * Quaternion.Euler(pitch, relativeYaw, 0);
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
