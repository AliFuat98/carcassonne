using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// The truck's bed and the goods on it. The server moves them in the truck's own space: they stay put on a calm
    /// ride, slide and tip over in hard ones, knock against the boards, and fall off the back when the tailgate is open.
    /// Someone who holds them (BedRider) or a strap keeps them in place.
    [DefaultExecutionOrder(60)]
    [RequireComponent(typeof(Car))]
    public class CarCargo : NetworkBehaviour
    {
        /// Inside of the bed in the truck's space, as in ArtSource/truck.py: the floor, the boards above it, and the room.
        public const float Floor = 1.10f, Boards = .64f, Side = 1.04f, Front = 0, Back = -3.60f;
        /// How far in someone on the ground can push goods.
        public const float FromGround = -1.75f;
        const float Gravity = 9.81f, Evening = 14;

        [Tooltip("Straps on board")]
        public int Straps = 3;
        [Tooltip("Share of a strap that works loose per second for every m/s2 above a calm ride")]
        public float StrapWear = .034f;
        [Tooltip("How much harder a tight strap makes it to slide or tip")]
        public float StrapHold = 2.2f;
        public AudioClip Thud, Crack, Ratchet;

        class State
        {
            public Vector2 At, Speed, Lean;
            public float Y, Rise, Strap, NextHit, Loosens = 1;
            public byte Turn, Fallen;
            public Vector3 Slow;
            public bool Known;
        }

        readonly Dictionary<Item, State> states = new();
        static readonly List<Item> list = new(), gone = new();
        Car car;

        void Awake() => car = GetComponent<Car>();

        public override void OnNetworkSpawn() => states.Clear();

        // --- what is where (everyone) ---------------------------------------------------------------------

        public bool Has(Item it) => it.Place.Where == ItemWhere.Bed && it.Place.Holder == NetworkObjectId;

        public int Count
        {
            get
            {
                int n = 0;
                foreach (var it in Item.All)
                    if (Has(it)) n++;
                return n;
            }
        }

        public int FreeStraps
        {
            get
            {
                int n = Straps;
                foreach (var it in Item.All)
                    if (Has(it) && it.Bed.Strap > 0) n--;
                return n;
            }
        }

        /// How whole the worst of them is.
        public float Worst
        {
            get
            {
                float w = 1;
                foreach (var it in Item.All)
                    if (Has(it)) w = Mathf.Min(w, it.Amount);
                return w;
            }
        }

        bool Free(Vector2 at, Vector2 half, Item except)
        {
            const float gap = .005f;
            if (Mathf.Abs(at.x) + half.x > Side + gap || at.y + half.y > Front + gap || at.y - half.y < Back - gap) return false;
            foreach (var it in Item.All)
            {
                if (it == except || !Has(it)) continue;
                Vector2 h = it.Bed.HalfOf(it.Info), d = it.Bed.At - at;
                if (Mathf.Abs(d.x) < h.x + half.x - gap && Mathf.Abs(d.y) < h.y + half.y - gap) return false;
            }
            return true;
        }

        /// The free place nearest to a wish, at most this far away.
        public bool FindSpot(Item it, Vector2 wish, int turn, float reach, float deepest, out Vector2 spot)
        {
            Vector2 half = BedPose.Half(it.Info, turn, 0);
            wish = new Vector2(Mathf.Clamp(wish.x, -Side + half.x, Side - half.x), Mathf.Clamp(wish.y, Back + half.y, Front - half.y));
            spot = wish;
            if (wish.y <= deepest && Free(wish, half, it)) return true;
            const float step = .06f;
            float best = reach * reach;
            bool found = false;
            for (float x = -Side + half.x; x <= Side - half.x + .001f; x += step)
                for (float z = Back + half.y; z <= Mathf.Min(deepest, Front - half.y) + .001f; z += step)
                {
                    var p = new Vector2(x, z);
                    float d = (p - wish).sqrMagnitude;
                    if (d >= best || !Free(p, half, it)) continue;
                    (best, spot, found) = (d, p, true);
                }
            return found;
        }

        /// The place somebody points at, moved aside just enough to stand flush against what is already there.
        public bool Fit(Item it, Vector2 wish, int turn, float reach, float deepest, out Vector2 spot)
        {
            Vector2 half = BedPose.Half(it.Info, turn, 0);
            Vector2 Inside(Vector2 p) => new(Mathf.Clamp(p.x, -Side + half.x, Side - half.x), Mathf.Clamp(p.y, Back + half.y, Mathf.Min(deepest, Front - half.y)));
            wish = spot = Inside(wish);
            for (int i = 0; i < 8; i++)
            {
                bool moved = false;
                foreach (var other in Item.All)
                {
                    if (other == it || !Has(other)) continue;
                    Vector2 h = half + other.Bed.HalfOf(other.Info), d = spot - other.Bed.At;
                    float px = h.x - Mathf.Abs(d.x), pz = h.y - Mathf.Abs(d.y);
                    if (px <= .0005f || pz <= .0005f) continue;
                    // The shorter way out, unless the side of the bed is in the way.
                    Vector2 x = spot + new Vector2(d.x < 0 ? -px : px, 0), z = spot + new Vector2(0, d.y < 0 ? -pz : pz);
                    bool xFits = (Inside(x) - x).sqrMagnitude < 1e-6f, zFits = (Inside(z) - z).sqrMagnitude < 1e-6f;
                    spot = Inside(xFits == zFits ? px < pz ? x : z : xFits ? x : z);
                    moved = true;
                }
                if (!moved) break;
            }
            if ((spot - wish).sqrMagnitude <= reach * reach && Free(spot, half, it)) return true;
            spot = wish;
            return false;
        }

        /// Outside of the bed, beside or behind it; not at the cab. gap: from there to its edge, in the truck's space.
        public static bool Beside(Vector3 local, out Vector2 gap)
        {
            gap = new Vector2(Mathf.Clamp(local.x, -Side, Side) - local.x, Mathf.Clamp(local.z, Back, Front) - local.z);
            return local.z < Front && gap.sqrMagnitude > .0001f;
        }

        /// Where somebody who climbs up here can stand. False when goods are in the way.
        public bool Foothold(Vector2 from, out Vector2 spot)
        {
            const float room = BedRider.Radius + .06f;
            spot = from;
            for (int i = 0; i < 6; i++)
            {
                spot = KeepOut(spot, BedRider.Radius);
                spot = new Vector2(Mathf.Clamp(spot.x, -Side + room, Side - room), Mathf.Clamp(spot.y, Back + room, Front - room));
            }
            return (KeepOut(spot, BedRider.Radius) - spot).sqrMagnitude < .0004f && (spot - from).magnitude < 1.6f;
        }

        /// Pushes a round body of someone walking in the bed out of the goods.
        public Vector2 KeepOut(Vector2 p, float radius)
        {
            foreach (var it in Item.All)
            {
                if (!Has(it)) continue;
                Vector2 h = it.Bed.HalfOf(it.Info), c = it.Bed.At, d = p - c;
                var near = new Vector2(Mathf.Clamp(d.x, -h.x, h.x), Mathf.Clamp(d.y, -h.y, h.y));
                Vector2 off = d - near;
                float m = off.magnitude;
                if (m >= radius) continue;
                if (m > .001f) p += off / m * (radius - m);
                else if (h.x - Mathf.Abs(d.x) < h.y - Mathf.Abs(d.y)) p.x = c.x + Mathf.Sign(d.x) * (h.x + radius);
                else p.y = c.y + Mathf.Sign(d.y) * (h.y + radius);
            }
            return p;
        }

        // --- server -----------------------------------------------------------------------------------------------

        public void ServerPlace(Item it, Vector2 at, int turn)
        {
            var s = states[it] = new State { At = at, Turn = (byte)(turn & 3) };
            it.ServerPutInBed(car, Pose(s));
            SoundRpc(0, .35f, new Vector3(at.x, Floor, at.y));
        }

        /// Out of a save, just as it stood.
        public void ServerRestore(Item it, BedPose p)
        {
            var s = states[it] = new State { At = p.At, Lean = p.Lean, Turn = p.Turn, Fallen = p.Fallen, Strap = p.Strap / 100f };
            it.ServerPutInBed(car, Pose(s));
        }

        public bool ServerStrap(Item it, Player who = null)
        {
            if (!Has(it) || !states.TryGetValue(it, out var s) || s.Fallen != 0 || s.Strap <= 0 && FreeStraps <= 0) return false;
            (s.Strap, s.Loosens) = (1, Skills.By(who, Skill.KnotMaster, Skills.StrapWear));
            it.ServerSetBed(Pose(s));
            SoundRpc(2, 1, new Vector3(s.At.x, Floor + it.Info.Size.y, s.At.y));
            return true;
        }

        public void ServerUnstrap(Item it)
        {
            if (states.TryGetValue(it, out var s)) s.Strap = 0;
        }

        public void ServerStandUp(Item it)
        {
            if (!Has(it) || !states.TryGetValue(it, out var s) || s.Fallen == 0) return;
            if (!FindSpot(it, s.At, s.Turn, .8f, Front, out var spot)) return;
            (s.Fallen, s.At, s.Speed, s.Lean) = (0, spot, Vector2.zero, Vector2.zero);
        }

        static BedPose Pose(State s) => new()
        {
            X = (short)Mathf.RoundToInt(s.At.x * 1000), Z = (short)Mathf.RoundToInt(s.At.y * 1000), Y = (byte)Mathf.Clamp(Mathf.RoundToInt(s.Y * 100), 0, 255),
            LeanX = (sbyte)Mathf.RoundToInt(Mathf.Clamp(s.Lean.x, -1, 1) * 100), LeanZ = (sbyte)Mathf.RoundToInt(Mathf.Clamp(s.Lean.y, -1, 1) * 100),
            Turn = s.Turn, Fallen = s.Fallen, Strap = (byte)(s.Strap <= 0 ? 0 : Mathf.Max(1, Mathf.RoundToInt(s.Strap * 100)))
        };

        /// What pushes something at this place of the truck, in the truck's space: gravity on a tilted floor, braking,
        /// corners and bumps together. slow follows the speed there a little behind.
        public static Vector3 Pull(Car car, Vector3 local, ref Vector3 slow, ref bool known, float dt)
        {
            Transform c = car.transform;
            Vector3 v = car.Velocity + Vector3.Cross(car.Spin, c.rotation * local);
            // The first look, or the truck was put somewhere else.
            if (!known || (v - slow).sqrMagnitude > 900) (slow, known) = (v, true);
            slow = Vector3.Lerp(slow, v, 1 - Mathf.Exp(-Evening * dt));
            Vector3 pull = Quaternion.Inverse(c.rotation) * (Vector3.down * Gravity - (v - slow) * (Evening * Skills.By(car.Driver, Skill.GentleRide, Skills.Shaking)));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            pull += DevPull;
#endif
            return pull;
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            float dt = Time.fixedDeltaTime;
            list.Clear();
            foreach (var it in Item.All)
                if (Has(it)) list.Add(it);
            gone.Clear();
            foreach (var it in states.Keys)
                if (!it || !Has(it)) gone.Add(it);
            foreach (var it in gone) states.Remove(it);
            foreach (var it in list)
                if (states.TryGetValue(it, out var s)) Move(it, s, dt);
            foreach (var it in list)
                if (states.TryGetValue(it, out var s) && Has(it)) Collide(it, s);
            foreach (var it in list)
                if (states.TryGetValue(it, out var s) && Has(it)) it.ServerSetBed(Pose(s));
        }

        void Move(Item it, State s, float dt)
        {
            var info = it.Info;
            Vector3 f = Pull(car, new Vector3(s.At.x, Floor, s.At.y), ref s.Slow, ref s.Known, dt);
            var side = new Vector2(f.x, f.z);
            if (car.transform.up.y < .35f) { FallOff(it, s, "Kamyon devrildi, yük saçıldı!"); return; }

            // A hole or a hump throws what is loose into the air.
            if (s.Y > 0 || f.y > 0)
            {
                s.Rise += f.y * dt;
                s.Y += s.Rise * dt;
                if (s.Y <= 0)
                {
                    float hit = -s.Rise;
                    (s.Y, s.Rise) = (0, 0);
                    Knock(it, s, hit, .6f);
                }
            }
            float weight = s.Y > 0 ? 0 : Mathf.Max(0, -f.y) / Gravity;

            if (BedRider.Held(it, out var lean))
            {
                // In somebody's hands: their own computer knows how it stands.
                s.Lean = lean;
                s.Speed *= Mathf.Exp(-14 * dt);
                (s.Y, s.Rise) = (0, 0);
            }
            else
            {
                float hold = 1;
                if (s.Strap > 0)
                {
                    hold = 1 + (StrapHold - 1) * Mathf.InverseLerp(0, .4f, s.Strap);
                    s.Strap -= (Mathf.Max(0, side.magnitude - 2.5f) + Mathf.Max(0, Mathf.Abs(f.y + Gravity) - 6) * .5f) * StrapWear * s.Loosens * dt;
                    if (s.Strap <= 0)
                    {
                        s.Strap = 0;
                        TellRpc($"{info.Name}: kayış çözüldü!");
                    }
                }
                Tilt(it, s, side / (info.Tips * hold * Mathf.Max(.45f, weight)), dt);
                Slide(s, side, info.Slides * hold * weight * (s.Fallen == 0 ? 1 : .8f), dt);
            }
            s.At += s.Speed * dt;
        }

        /// Tall things lean first. What leans too far tips over.
        void Tilt(Item it, State s, Vector2 push, float dt)
        {
            if (s.Fallen != 0) { s.Lean = Vector2.zero; return; }
            // Low boxes only rock a little, for the looks.
            if (it.Info.Tips > 90) push *= 8;
            s.Lean = Vector2.Lerp(s.Lean, it.Info.Tips > 90 ? Vector2.ClampMagnitude(push, .9f) : push, 1 - Mathf.Exp(-5 * dt));
            if (s.Lean.magnitude < 1) return;
            bool across = Mathf.Abs(s.Lean.x) > Mathf.Abs(s.Lean.y);
            float to = Mathf.Sign(across ? s.Lean.x : s.Lean.y);
            Vector2 way = across ? new Vector2(to, 0) : new Vector2(0, to);
            Vector2 half = BedPose.Half(it.Info, s.Turn, 0);
            // Beside the board it cannot lie down: it leans on it, and goes over it when pushed hard.
            float room = across ? Side - to * s.At.x : to > 0 ? Front - s.At.y : car.GateOpen ? 9 : s.At.y - Back;
            if (room < half.x + .25f)
            {
                if (across && it.Info.Size.y > Boards * 1.6f && s.Lean.magnitude > 1.55f) { FallOff(it, s, null); return; }
                s.Lean = Vector2.ClampMagnitude(s.Lean, .99f);
                return;
            }
            s.At += way * (it.Info.Size.y / 2 - (across ? half.x : half.y));
            s.Fallen = (byte)(across ? to > 0 ? 1 : 2 : to > 0 ? 3 : 4);
            (s.Lean, s.Strap) = (Vector2.zero, 0);
            it.ServerHurt(it.Info.Fall);
            SoundRpc((byte)(it.Kind == ItemKind.Eggs ? 1 : 0), 1, new Vector3(s.At.x, Floor, s.At.y));
            TellRpc($"{it.Name} devrildi!");
        }

        static void Slide(State s, Vector2 push, float grip, float dt)
        {
            float v = s.Speed.magnitude;
            if (v < .03f && push.magnitude <= grip) { s.Speed = Vector2.zero; return; }
            s.Speed += push * dt;
            // Friction works against the movement and never turns it round.
            s.Speed = Vector2.MoveTowards(s.Speed, Vector2.zero, grip * dt);
        }

        void Collide(Item it, State s)
        {
            Vector2 half = BedPose.Half(it.Info, s.Turn, s.Fallen);
            bool over = s.Y > Boards - .08f;
            if (Mathf.Abs(s.At.x) + half.x > Side)
            {
                if (over && Mathf.Abs(s.Speed.x) > .5f) { FallOff(it, s, null); return; }
                float to = Mathf.Sign(s.At.x), hit = s.Speed.x * to;
                s.At.x = to * (Side - half.x);
                if (hit > 0) { s.Speed.x *= -.15f; Knock(it, s, hit, 1); }
            }
            if (s.At.y + half.y > Front)
            {
                float hit = s.Speed.y;
                s.At.y = Front - half.y;
                if (hit > 0) { s.Speed.y *= -.15f; Knock(it, s, hit, 1); }
            }
            if (car.GateOpen || over && s.Speed.y < -.5f)
            {
                if (s.At.y < Back) { FallOff(it, s, null); return; }
            }
            else if (s.At.y - half.y < Back)
            {
                float hit = -s.Speed.y;
                s.At.y = Back + half.y;
                if (hit > 0) { s.Speed.y *= -.15f; Knock(it, s, hit, 1); }
            }

            foreach (var other in list)
            {
                if (other == it || !states.TryGetValue(other, out var o) || !Has(other)) continue;
                Vector2 h = half + BedPose.Half(other.Info, o.Turn, o.Fallen), d = s.At - o.At;
                float px = h.x - Mathf.Abs(d.x), py = h.y - Mathf.Abs(d.y);
                if (px <= 0 || py <= 0) continue;
                // Along the shorter way out. The heavier one gives way less, and what somebody holds not at all.
                int axis = px < py ? 0 : 1;
                float to = d[axis] >= 0 ? 1 : -1, deep = axis == 0 ? px : py;
                float a = it.Info.Weight, b = other.Info.Weight;
                if (BedRider.Held(it, out _) || s.Strap > .3f) a *= 20;
                if (BedRider.Held(other, out _) || o.Strap > .3f) b *= 20;
                float share = b / (a + b);
                s.At[axis] += to * deep * share;
                o.At[axis] -= to * deep * (1 - share);
                float close = (o.Speed[axis] - s.Speed[axis]) * to;
                if (close <= 0) continue;
                s.Speed[axis] += to * close * share;
                o.Speed[axis] -= to * close * (1 - share);
                Knock(it, s, close * share, 1);
                Knock(other, o, close * (1 - share), 1);
            }
        }

        void Knock(Item it, State s, float speed, float share)
        {
            if (speed < .35f || Time.time < s.NextHit) return;
            s.NextHit = Time.time + .2f;
            float loss = Mathf.Max(0, speed - it.Info.Safe) * it.Info.Fragile * share * Skills.By(car.Driver, Skill.SteadyHands, Skills.HitLoss);
            it.ServerHurt(loss);
            SoundRpc((byte)(it.Kind == ItemKind.Eggs && loss > .03f ? 1 : 0), Mathf.InverseLerp(.2f, 3, speed), new Vector3(s.At.x, Floor, s.At.y));
        }

        /// Off the truck and onto the road. It can be fetched, but it does not do it good.
        void FallOff(Item it, State s, string text)
        {
            var (at, turn) = Pose(s).Local(it.Info);
            Transform c = car.transform;
            at.y += .1f;
            if (Mathf.Abs(at.x) > .3f && at.z > Back + .1f) at.x += Mathf.Sign(at.x) * .7f;
            Vector3 speed = car.Velocity + c.rotation * new Vector3(s.Speed.x * 1.2f, .6f, s.Speed.y);
            states.Remove(it);
            it.ServerHurt(it.Info.Fall * .6f + it.Info.Fragile * Mathf.InverseLerp(1, 12, speed.magnitude) * 2);
            it.ServerDrop(c.TransformPoint(at), c.rotation * turn, speed);
            TellRpc(text ?? $"{it.Name} yola düştü!");
        }

        // --- everyone ----------------------------------------------------------------------------------------------------

        [Rpc(SendTo.Everyone)]
        void TellRpc(string text)
        {
            if (Player.Local && Player.Local.Ride == car) Hud.Notify(text);
        }

        /// 0 a thud, 1 eggs, 2 the ratchet of a strap.
        [Rpc(SendTo.Everyone, Delivery = RpcDelivery.Unreliable)]
        void SoundRpc(byte what, float strength, Vector3 local)
        {
            var clip = what == 0 ? Thud : what == 1 ? Crack : Ratchet;
            if (clip) AudioSource.PlayClipAtPoint(clip, transform.TransformPoint(local), Mathf.Lerp(.15f, .9f, strength));
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hook: pushes everything on the bed, in the truck's space.
        public static Vector3 DevPull;

        /// Playtest hook, server only: goods straight onto the bed.
        public Item DevLoad(ItemKind kind, Vector2 at, int turn = 0, ushort origin = 0)
        {
            var it = Item.ServerSpawn(Station.Instance.ItemPrefab, kind, transform.position, Quaternion.identity, new Deed { Seller = Deed.Nobody, Origin = origin });
            ServerPlace(it, at, turn);
            return it;
        }
#endif
    }
}
