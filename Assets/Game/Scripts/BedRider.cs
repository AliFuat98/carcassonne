using System;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// Someone on the bed of the truck: walks there in the truck's own space, holds goods against the slide, carries and
    /// ties them down. The owner moves and holds, the server checks and moves the goods.
    [RequireComponent(typeof(Player))]
    public class BedRider : NetworkBehaviour
    {
        struct Grip : INetworkSerializeByMemcpy, IEquatable<Grip>
        {
            public ulong Item;
            public sbyte X, Z;
            public bool Equals(Grip o) => Item == o.Item && X == o.X && Z == o.Z;
        }

        [Header("On the bed")]
        public float WalkSpeed = 2.3f;
        [Tooltip("m/s a standing person is carried along for every m/s2 above Steady")]
        public float Stumble = .2f, Steady = 2;
        [Header("Holding goods")]
        [Tooltip("How fast goods get away from one person when pushed as hard as they can hold, per second")]
        public float Slip = 1.5f;
        [Tooltip("How far one degree of mouse pushes them back, and the most per second")]
        public float Push = .035f, MostPush = 4.5f;
        [Tooltip("Seconds until slippery hands can grab again")]
        public float Regrab = .7f;

        public const float Radius = .27f, Reach = 1.9f;

        /// Feet in the truck's space, the height counted from the bed's floor.
        readonly NetworkVariable<Vector3> stand = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<Grip> grip = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        Player player;
        Vector3 feet, slow, before;
        Vector2 speed, lean;
        float rise, noGrabUntil;
        bool known;

        void Awake() => player = GetComponent<Player>();

        /// The goods in this player's grip, on every computer.
        public Item Holding { get; private set; }
        /// -1..1 to the right and to the front of the truck: how far they are getting away. At 1 they are gone.
        public Vector2 Lean => IsOwner ? lean : new Vector2(grip.Value.X, grip.Value.Z) / 100f;
        public Vector3 Feet => IsOwner ? feet : shown;
        public bool OnFloor => Feet.y < .02f;
        /// m/s in the truck's space.
        public Vector3 Speed { get; private set; }
        Vector3 shown;

        public static bool Held(Item it, out Vector2 lean)
        {
            lean = Vector2.zero;
            int n = 0;
            foreach (var p in Player.All)
                if (p.Rider.Holding == it) { lean += p.Rider.Lean; n++; }
            if (n > 0) lean /= n;
            return n > 0;
        }

        static int Holders(Item it)
        {
            int n = 0;
            foreach (var p in Player.All)
                if (p.Rider.Holding == it) n++;
            return n;
        }

        // --- owner ------------------------------------------------------------------------------------------------

        /// Climbed up: begins just behind the edge.
        public void Begin(Car truck, Vector3 from)
        {
            Vector3 l = truck.transform.InverseTransformPoint(from);
            truck.Cargo.Foothold(new Vector2(l.x, l.z), out var p);
            feet = new Vector3(p.x, 0, p.y);
            speed = Vector2.zero;
            rise = over = 0;
            known = leaving = rising = false;
            stand.Value = feet;
        }

        public void End()
        {
            Release();
        }

        public void Release()
        {
            Holding = null;
            lean = Vector2.zero;
            if (IsOwner && !grip.Value.Equals(default)) grip.Value = default;
        }

        public void StartGrip(Item it)
        {
            if (Time.time < noGrabUntil) return;
            Holding = it;
            lean = it.Bed.Lean * .6f;
        }

        /// While holding, the mouse pushes the goods instead of turning the head.
        public void Hold(ref InputFrame f, float yaw, float dt)
        {
            if (!Holding) return;
            bool near = Holding.InBed && Holding.Bed.Fallen == 0 && Away(Holding) < Reach + .3f;
            if (!f.Hold || !near || player.Down) { Release(); return; }
            var info = Holding.Info;
            Vector2 pull = new(force.x, force.z);
            float m = pull.magnitude;
            pull = m > .5f ? pull * ((m - .5f) / m) : Vector2.zero;
            lean += pull / (info.Hold * Mathf.Max(1, Holders(Holding))) * (Slip * Skills.By(player, Skill.FirmGrip, Skills.SlipBy) * dt);
            lean *= Mathf.Exp(-.35f * dt); // they settle by themselves on a calm road
            // Mouse to the right pushes to the right of the view, away from you pushes away.
            float light = Mathf.Lerp(1.15f, .75f, Mathf.InverseLerp(15, 70, info.Weight));
            Vector3 push = Quaternion.Euler(0, yaw, 0) * new Vector3(f.Look.x, 0, f.Look.y) * (Push * light);
            lean += Vector2.ClampMagnitude(new Vector2(push.x, push.z), MostPush * dt);
            f.Look = Vector2.zero;
            f.Move = Vector2.zero;
            f.Jump = f.Interact = f.Use = f.Engine = f.Drop = false;
            if (lean.magnitude >= 1)
            {
                noGrabUntil = Time.time + Regrab;
                player.Feel.Hit(.2f);
                Hud.Notify("Elinden kaydı! Yeniden tut.");
                Release();
                return;
            }
            var g = new Grip { Item = Holding.NetworkObjectId, X = (sbyte)Mathf.RoundToInt(lean.x * 100), Z = (sbyte)Mathf.RoundToInt(lean.y * 100) };
            if (!g.Equals(grip.Value)) grip.Value = g;
        }

        Vector3 force = Vector3.down * 9.81f;
#if DEVELOPMENT_BUILD
        public Vector3 DevForce => force;
#endif

        /// Metres from the middle of the body to the goods.
        float Away(Item it)
        {
            var b = it.Bed;
            Vector2 h = b.HalfOf(it.Info), d = new Vector2(feet.x, feet.z) - b.At;
            return new Vector2(Mathf.Max(0, Mathf.Abs(d.x) - h.x), Mathf.Max(0, Mathf.Abs(d.y) - h.y)).magnitude;
        }

        public void Walk(Car truck, InputFrame f, float yaw, float dt)
        {
            if (dt <= 0) return;
            if (over > 0) { GoOver(dt); return; }
            force = CarCargo.Pull(truck, feet + Vector3.up * CarCargo.Floor, ref slow, ref known, dt);
            Vector3 w = Quaternion.Euler(0, yaw, 0) * Vector3.ClampMagnitude(new Vector3(f.Move.x, 0, f.Move.y), 1) * (WalkSpeed * player.Inventory.CarrySpeed);
            var wish = new Vector2(w.x, w.z);
            // Without a hand on something you are carried along.
            Vector2 pull = new(force.x, force.z);
            if (!Holding && !player.Down && pull.magnitude > Steady) wish += pull.normalized * ((Mathf.Min(pull.magnitude, 14) - Steady) * Stumble * Skills.By(player, Skill.Unshaken, Skills.StumbleBy));
            speed = Vector2.Lerp(speed, wish, 1 - Mathf.Exp(-(feet.y > 0 ? 2.5f : 9) * dt));

            rising &= f.JumpHold && rise > 0;
            airborne += dt;
            rise -= (rising && airborne > Player.Tap ? 5 : 11) * dt;
            if (feet.y <= 0)
            {
                rising = f.Jump && !player.Inventory.Hands;
                rise = rising ? 3.1f : 0;
                airborne = 0;
            }
            feet.y = Mathf.Max(0, feet.y + rise * dt);

            var p = new Vector2(feet.x, feet.z) + speed * dt;
            for (int i = 0; i < 2; i++)
            {
                p = truck.Cargo.KeepOut(p, Radius);
                p.x = Mathf.Clamp(p.x, -CarCargo.Side + Radius, CarCargo.Side - Radius);
                p.y = Mathf.Min(p.y, CarCargo.Front - Radius);
                if (!truck.GateOpen) p.y = Mathf.Max(p.y, CarCargo.Back + Radius);
            }
            feet = new Vector3(p.x, feet.y, p.y);
            if (feet.z < CarCargo.Back - .12f && !leaving)
            {
                leaving = true;
                player.StepOff(new Vector3(speed.x, rise, speed.y));
            }
            else if (feet.z >= CarCargo.Back) leaving = false;
            if (feet.y > .12f && !player.Inventory.Hands && !player.Down) StartOver(truck, w);
            Share();
        }

        void Share()
        {
            var q = new Vector3(Mathf.Round(feet.x * 100) / 100, Mathf.Round(feet.y * 100) / 100, Mathf.Round(feet.z * 100) / 100);
            if (q != stand.Value) stand.Value = q;
        }

        // Over the boards: a hand on them, up and down on the other side. 0..1 on the way, above that already falling.
        const float OverSeconds = .5f, OverHigh = .75f, OverFar = .58f;
        float over;
        Vector3 overFrom, overTo;

        /// Jumping against a side or the shut tailgate goes over it. wish is where the feet want to go, in the truck's space.
        void StartOver(Car truck, Vector3 wish)
        {
            const float close = Radius + .03f;
            float side = Mathf.Sign(feet.x);
            Vector3 way = Mathf.Abs(feet.x) > CarCargo.Side - close && wish.x * side > .5f * WalkSpeed ? new Vector3(side, 0, 0)
                : !truck.GateOpen && feet.z < CarCargo.Back + close && wish.z < -.5f * WalkSpeed ? Vector3.back : Vector3.zero;
            if (way == Vector3.zero) return;
            var to = new Vector3(way.x != 0 ? side * (CarCargo.Side + OverFar) : feet.x, .15f, way.z != 0 ? CarCargo.Back - OverFar : feet.z);
            // Not into a wall or a tree beside the truck.
            Vector3 at = truck.transform.TransformPoint(to + Vector3.up * CarCargo.Floor);
            if (Physics.CheckCapsule(at + Vector3.up * .35f, at + Vector3.up * 1.4f, Radius, 1, QueryTriggerInteraction.Ignore)) return;
            (over, overFrom, overTo) = (.0001f, feet, to);
        }

        void GoOver(float dt)
        {
            over += dt / OverSeconds;
            float t = Mathf.Min(1, over), late = (over - t) * OverSeconds;
            Vector3 go = (overTo - overFrom) / OverSeconds + Vector3.down * (OverHigh * Mathf.PI / OverSeconds);
            // The seat is given up by the server; until it answers the fall goes on here.
            feet = Vector3.Lerp(overFrom, overTo, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * OverHigh) + go * late;
            if (over >= 1 && !leaving)
            {
                leaving = true;
                player.StepOff(go);
            }
            if (late > 1) Begin(player.Bed, player.Bed.transform.TransformPoint(overFrom));
            Share();
        }

        bool leaving, rising;
        float airborne;

        // --- everyone ----------------------------------------------------------------------------------------------------

        /// Called by the player before it is drawn.
        public void Step(bool arrived, float dt)
        {
            if (!IsOwner)
            {
                shown = arrived ? stand.Value : Vector3.Lerp(shown, stand.Value, 1 - Mathf.Exp(-16 * dt));
                ulong id = grip.Value.Item;
                if (id == 0) Holding = null;
                else if (!Holding || Holding.NetworkObjectId != id)
                {
                    Holding = null;
                    foreach (var it in Item.All)
                        if (it.NetworkObjectId == id) Holding = it;
                }
                if (Holding && !Holding.InBed) Holding = null;
            }
            Vector3 now = Feet;
            if (arrived) before = now;
            if (dt > 0) Speed = Vector3.Lerp(Speed, (now - before) / dt, 1 - Mathf.Exp(-18 * dt));
            before = now;
        }

        // --- requests: owner -> server -----------------------------------------------------------------------------------------

        bool Reaches(Car truck, Item it) => it && truck.Cargo.Has(it) && Vector3.Distance(transform.position + Vector3.up * .5f, it.transform.position) < 3.2f;

        /// Put what is in the hands on the bed, on the place its owner chose in the truck's space.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void PlaceRpc(NetworkBehaviourReference truckRef, Vector2 wish, byte turn)
        {
            var it = player.Inventory.Hands;
            if (player.Down || player.Car || !it || !it.Info.Goods || !truckRef.TryGet(out Car truck)) return;
            Vector3 at = truck.transform.TransformPoint(new Vector3(wish.x, CarCargo.Floor, wish.y));
            if (Vector3.Distance(at, transform.position + Vector3.up * .5f) > 4) return;
            if (!player.Bed && !truck.GateOpen) return;
            if (truck.Cargo.Fit(it, wish, turn, Nudge, Deepest(player.Bed), out var spot)) truck.Cargo.ServerPlace(it, spot, turn);
        }

        /// How far goods may move aside from the chosen place to fit in.
        public const float Nudge = .8f;
        /// How far away from the feet they can be put down.
        public static float PlaceReach(bool onBed) => onBed ? 2.1f : 3;
        public static float Deepest(bool onBed) => onBed ? CarCargo.Front : CarCargo.FromGround;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void StrapRpc(NetworkBehaviourReference itemRef)
        {
            if (player.Down || !player.Bed || !itemRef.TryGet(out Item it) || !Reaches(player.Bed, it)) return;
            // A new strap needs a standing truck, or practice; pulling a loose one tight works on the road too.
            if (it.Bed.Strap == 0 && !player.Skills.Has(Skill.TieMoving) && player.Bed.Velocity.magnitude > StrapSpeed + .5f) return;
            if (it.Bed.Strap > 95) player.Bed.Cargo.ServerUnstrap(it);
            else player.Bed.Cargo.ServerStrap(it, player);
        }

        public const float StrapSpeed = 1;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void StandUpRpc(NetworkBehaviourReference itemRef)
        {
            if (!player.Down && player.Bed && itemRef.TryGet(out Item it) && Reaches(player.Bed, it)) player.Bed.Cargo.ServerStandUp(it);
        }
    }
}
