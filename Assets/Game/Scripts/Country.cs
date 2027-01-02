using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace Yol
{
    public enum PlaceKind : byte { Village, Station, Town, Farm, Pasture }

    /// What can stand on the ground, in the order of Land.Kinds. The names are those of the prefabs.
    public enum PropKind : byte
    {
        Pine_A, Pine_B, Broad_A, Broad_B, Broad_C, Poplar, Rock_A, Rock_B, Rock_C, Bush_A, Bush_B,
        Fence, Sign, Puddle, House_A, House_B, House_C, House_D
    }

    /// Flat ground for a building. Seen from above; X points along its front, which faces the road.
    public struct Pad
    {
        public float2 At, X, Half;
        /// Height, how wide the slope around it is, and metres its flat part is moved toward the road.
        public float H, Ease, Shift;
        /// A place's own buildings, not a home.
        public bool Core;

        /// Toward the road.
        public float2 Front => new(-X.y, X.x);

        /// Metres outside of it, 0 inside.
        public float Outside(float2 p)
        {
            float2 d = p - At;
            float2 q = new(math.abs(math.dot(d, X)) - Half.x, math.abs(math.dot(d, Front) - Shift) - Half.y);
            return math.length(math.max(q, 0));
        }
    }

    public struct Hole { public float2 At; public float R, Depth; public bool Wet; }
    public struct Hump { public float2 At, Along; public float Rise; }

    /// Something with a fixed place beside a road. Y only counts where OnPad; the rest stands on whatever ground is there.
    public struct Stand { public float2 At; public float Y, Yaw, Scale; public PropKind Kind; public bool OnPad; }

    /// The plan of an endless country, worked out from one number. Nothing is stored: any part of it can be asked for at any
    /// time, on any computer and any thread, and is always the same.
    ///
    /// The country is cut into squares of Region metres with one place in each. A place lies on a straight street; two
    /// roads may leave each end of it, to the places next to it. In every other field between four places at most one of the
    /// four roads around it is missing, so there is always a way around and no street ends in nothing.
    public sealed class Country
    {
        public const int Region = 2000;
        /// Metres between the points of a road.
        public const float Space = 2;
        public const float MainHalf = 4.7f, TrackHalf = 3;

        public const int East = 0, North = 1, West = 2, South = 3;
        static readonly int2[] Next = { new(1, 0), new(0, 1), new(-1, 0), new(0, -1) };

        public readonly int Seed;
        readonly PlaceKind[] kinds;
        readonly int firstName;
        readonly ConcurrentDictionary<int2, Spot> spots = new();
        readonly ConcurrentDictionary<int3, Road> roads = new();
        readonly ConcurrentDictionary<int2, Town> towns = new();

        public Country(int seed)
        {
            Seed = seed;
            var dice = Dice(0, 0, 1);
            // the first is the village where everything starts
            kinds = new[] { PlaceKind.Village, PlaceKind.Station, PlaceKind.Town, PlaceKind.Farm, PlaceKind.Pasture };
            for (int i = 4; i > 1; i--)
            {
                int k = dice.NextInt(1, i + 1);
                (kinds[i], kinds[k]) = (kinds[k], kinds[i]);
            }
            firstName = dice.NextInt(0, Names.Count);
        }

        // --- chance --------------------------------------------------------------------------------------------

        static uint Mix(uint h)
        {
            h ^= h >> 16;
            h *= 0x85ebca6b;
            h ^= h >> 13;
            h *= 0xc2b2ae35;
            return h ^ h >> 16;
        }

        uint Hash(int a, int b, int use) => Mix(Mix(Mix((uint)Seed * 2654435761u + (uint)use) + (uint)a * 3266489917u) + (uint)b * 668265263u);

        /// The same throws every time for the same numbers.
        public Random Dice(int a, int b, int use) => new(math.max(1u, Hash(a, b, use)));

        static int Mod(int a, int n) => (a % n + n) % n;

        // --- places ----------------------------------------------------------------------------------------------

        /// Where a place lies and what it is. Enough to lay the roads.
        public sealed class Spot
        {
            public int2 Id;
            public PlaceKind Kind;
            public string Name;
            /// Middle of its street, from the corner of its region.
            public float2 At;
            /// Along the street, from its end 0 to its end 1, and half its length.
            public float2 Dir;
            public float Long;
            /// Height of the street, and half its firm width.
            public float H, Half;
            /// Which side its own buildings are on: 1 right of Dir, -1 left.
            public int Side;

            public double X => (double)Id.x * Region + At.x;
            public double Z => (double)Id.y * Region + At.y;
            public bool Track => Kind == PlaceKind.Pasture;
        }

        /// A place with its buildings. Everything from the corner of its region.
        public sealed class Town
        {
            public Spot Spot;
            public Road Street;
            public Pad Core;
            public readonly List<(Pad pad, PropKind kind)> Homes = new();
        }

        public Spot SpotOf(int2 id) => spots.GetOrAdd(id, MakeSpot);

        PlaceKind KindOf(int2 id)
        {
            // Every place and its four neighbours are of five different kinds, so petrol is never more than one place away.
            var kind = kinds[Mod(id.x + 2 * id.y, 5)];
            if (kind == PlaceKind.Station || id.Equals(default)) return kind;
            var dice = Dice(id.x, id.y, 2);
            if (dice.NextFloat() < .7f) return kind;
            int other = dice.NextInt(0, 4);
            return other == 0 ? PlaceKind.Village : (PlaceKind)(other + 1);
        }

        float2 MiddleOf(int2 id)
        {
            var dice = Dice(id.x, id.y, 3);
            return Region / 2f + dice.NextFloat2(-260, 260);
        }

        static bool Even(int2 id) => Mod(id.x + id.y, 2) == 0;

        Spot MakeSpot(int2 id)
        {
            var dice = Dice(id.x, id.y, 4);
            var s = new Spot { Id = id, Kind = KindOf(id), At = MiddleOf(id), Side = dice.NextBool() ? 1 : -1 };
            // Its ends point between north and east and between south and west, or the other way around at every second place.
            float turn = math.radians((Even(id) ? 45 : 135) + dice.NextFloat(-17, 17));
            s.Dir = new float2(math.cos(turn), math.sin(turn));
            s.Long = s.Kind switch { PlaceKind.Town => 112, PlaceKind.Village => 96, _ => 78 };
            s.Half = s.Track ? TrackHalf : MainHalf;
            s.Name = Names.Of(firstName, id, s.Kind);
            var hills = new Hills(this, id);
            float sum = 0;
            for (int k = -3; k <= 3; k++) sum += hills.At(s.At + s.Dir * (k * 30));
            s.H = sum / 7;
            return s;
        }

        // --- which roads there are ------------------------------------------------------------------------------

        /// The field between four places whose roads this one belongs to, and which of them it is: below, above, left, right.
        static (int2 field, int which) Field(int2 id, int to)
        {
            if (to == West) (id, to) = (id + Next[West], East);
            if (to == South) (id, to) = (id + Next[South], North);
            if (to == East) return Even(id) ? (id, 0) : (id + Next[South], 1);
            return Even(id) ? (id, 2) : (id + Next[West], 3);
        }

        public bool Linked(int2 id, int to)
        {
            var (field, which) = Field(id, to);
            return Hash(field.x, field.y, 5) % 5 != which; // one time in five none is missing
        }

        public static int2 Beside(int2 id, int to) => id + Next[to];

        /// The places one road away.
        public IEnumerable<(int to, Spot place)> Neighbours(int2 id)
        {
            for (int to = 0; to < 4; to++)
                if (Linked(id, to)) yield return (to, SpotOf(Beside(id, to)));
        }

        /// Which end of the street a road leaves from.
        public static int EndOf(int2 id, int to) => Even(id) ? to is North or East ? 1 : 0 : to is North or West ? 1 : 0;

        /// How a road leaves a place: straight on from the street, then bending off to its side. Points from the end of the
        /// street on, and the direction it has at the last one.
        List<float2> Exit(Spot s, int to, out float2 dir)
        {
            const float radius = 75, step = 2;
            int end = EndOf(s.Id, to);
            float2 want = Next[to], at = s.At + s.Dir * (end == 1 ? s.Long : -s.Long);
            dir = s.Dir * (end == 1 ? 1 : -1);
            bool fork = false;
            for (int other = 0; other < 4; other++) fork |= other != to && EndOf(s.Id, other) == end && Linked(s.Id, other);
            float turn = math.radians(fork ? 40 : 12), side = dir.x * want.y - dir.y * want.x > 0 ? 1 : -1;
            var way = new List<float2> { at };
            for (float gone = 0; gone < turn; gone += step / radius)
            {
                at += Turned(dir, side * step / radius / 2) * step;
                dir = Turned(dir, side * step / radius);
                way.Add(at);
            }
            return way;
        }

        static float2 Turned(float2 v, float a)
        {
            math.sincos(a, out float s, out float c);
            return new float2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        // --- roads -------------------------------------------------------------------------------------------------

        public sealed class Road
        {
            /// The region whose corner its points are counted from, and the one it leads to.
            public int2 From, To;
            /// East or North; -1 for the street of a place.
            public int Axis;
            public float2[] P;
            public float[] H;
            public float Half, Rough;
            public bool Main;
            /// The box around it.
            public float2 Low, High;
            public Hole[] Holes = Array.Empty<Hole>();
            public Hump[] Humps = Array.Empty<Hump>();
            public readonly List<Stand> Stands = new();
            public readonly List<(Pad pad, PropKind kind)> Homes = new();

            public float2 Along(int i, int span = 3)
            {
                float2 d = P[math.min(P.Length - 1, i + span)] - P[math.max(0, i - span)];
                return math.normalize(d);
            }

            /// A point off metres to the right of the middle.
            public float2 Beside(int i, float off)
            {
                float2 t = Along(i, 1);
                return P[i] + new float2(t.y, -t.x) * off;
            }

            /// Index of the point nearest to p, and its distance. Looks at every eighth first.
            public int Nearest(float2 p, out float away)
            {
                int best = 0;
                float least = float.MaxValue;
                void Try(int i)
                {
                    float d = math.distancesq(P[i], p);
                    if (d < least) (least, best) = (d, i);
                }
                for (int i = 0; i < P.Length; i += 8) Try(i);
                int middle = best;
                for (int i = math.max(0, middle - 8); i <= math.min(P.Length - 1, middle + 8); i++) Try(i);
                away = math.sqrt(least);
                return best;
            }

            public void Box()
            {
                (Low, High) = (P[0], P[0]);
                foreach (var p in P) (Low, High) = (math.min(Low, p), math.max(High, p));
            }
        }

        /// The road that leaves a place to the east or to the north. Only for those that are Linked.
        public Road RoadOf(int2 id, int axis) => roads.GetOrAdd(new int3(id, axis), k => MakeRoad(k.xy, k.z));

        Road MakeRoad(int2 id, int axis)
        {
            Spot p = SpotOf(id), q = SpotOf(Beside(id, axis));
            var dice = Dice(id.x, id.y, 10 + axis);
            float2 shift = (float2)(q.Id - p.Id) * Region;
            List<float2> start = Exit(p, axis, out float2 da), finish = Exit(q, axis + 2, out float2 db);
            float2 a = start[^1], b = finish[^1] + shift;
            bool track = p.Track || q.Track || dice.NextFloat() < .15f;

            // the big bends
            var c = new List<float2> { a, a + da * 75 };
            float2 from = c[1], to = b + db * 75, line = to - from;
            float chord = math.length(line);
            int n = math.max(1, (int)math.round(chord / 330) - 1);
            float2 across = new float2(-line.y, line.x) / chord;
            for (int k = 1; k <= n; k++) c.Add(from + line * ((k + dice.NextFloat(-.15f, .15f)) / (n + 1)) + across * dice.NextFloat(-80, 80));
            c.Add(to);
            c.Add(b);
            start.RemoveAt(start.Count - 1);
            start.AddRange(Curve(c, da, -db));
            for (int k = finish.Count - 2; k >= 0; k--) start.Add(finish[k] + shift);
            var bends = Even(start);

            // the small ones, so that what stands on a truck has a reason to slide; none near the places
            float length = bends.Length * Space, phase1 = dice.NextFloat(6.28f), phase2 = dice.NextFloat(6.28f), wide = track ? 1.15f : 1;
            float2 waves = new(dice.NextFloat(290, 370), dice.NextFloat(125, 160));
            var winding = new List<float2>(bends.Length);
            for (int i = 0; i < bends.Length; i++)
            {
                float s = i * Space, calm = Step(90, 230, math.min(s, length - s));
                float2 t = math.normalize(bends[math.min(bends.Length - 1, i + 1)] - bends[math.max(0, i - 1)]);
                winding.Add(bends[i] + new float2(-t.y, t.x) * (calm * wide * (17 * math.sin(s / waves.x * 6.2832f + phase1) + 7.5f * math.sin(s / waves.y * 6.2832f + phase2))));
            }
            var road = new Road { From = id, To = q.Id, Axis = axis, P = Even(Ease(Even(winding), track ? 36 : 55)), Main = !track, Half = track ? TrackHalf : MainHalf, Rough = track ? 1 : .85f };
            road.H = Profile(road.P, id, p.H, q.H);
            road.Box();
            Dress(road, dice);
            return road;
        }

        /// A smooth line through the points, which may lie at any distance from each other.
        static List<float2> Curve(List<float2> c, float2 first, float2 last)
        {
            var line = new List<float2>();
            for (int i = 0; i + 1 < c.Count; i++)
            {
                float h = math.distance(c[i], c[i + 1]);
                float2 Lean(int k) => k == 0 ? first : k == c.Count - 1 ? last : (c[k + 1] - c[k - 1]) / (math.distance(c[k + 1], c[k]) + math.distance(c[k], c[k - 1]));
                float2 m0 = Lean(i) * h, m1 = Lean(i + 1) * h;
                int n = (int)math.ceil(h / 2);
                for (int k = 0; k < n; k++)
                {
                    float t = k / (float)n, t2 = t * t, t3 = t2 * t;
                    line.Add((2 * t3 - 3 * t2 + 1) * c[i] + (t3 - 2 * t2 + t) * m0 + (3 * t2 - 2 * t3) * c[i + 1] + (t3 - t2) * m1);
                }
            }
            line.Add(c[^1]);
            return line;
        }

        /// The same line with its points Space apart.
        static float2[] Even(List<float2> line)
        {
            float whole = 0;
            for (int i = 1; i < line.Count; i++) whole += math.distance(line[i - 1], line[i]);
            int n = math.max(2, (int)math.round(whole / Space) + 1), at = 1;
            var even = new float2[n];
            float run = 0, step = math.distance(line[0], line[1]);
            for (int i = 0; i < n; i++)
            {
                float s = whole * i / (n - 1);
                while (at < line.Count - 1 && run + step < s)
                {
                    run += step;
                    at++;
                    step = math.distance(line[at - 1], line[at]);
                }
                even[i] = math.lerp(line[at - 1], line[at], math.saturate((s - run) / math.max(step, 1e-5f)));
            }
            return even;
        }

        /// No bend tighter than this many metres of radius. The ends stay where they are and keep their direction.
        static List<float2> Ease(float2[] p, float least)
        {
            const int span = 6, still = 6;
            var next = (float2[])p.Clone();
            for (int pass = 0; pass < 400; pass++)
            {
                bool done = true;
                for (int i = still; i < p.Length - still; i++)
                {
                    int k = math.min(span, math.min(i, p.Length - 1 - i));
                    float2 middle = (p[i - k] + p[i + k]) / 2;
                    float chord = math.distance(p[i - k], p[i + k]) / 2, high = math.distance(p[i], middle), most = chord * chord / (2 * least);
                    next[i] = p[i];
                    if (high <= most) continue;
                    next[i] = math.lerp(p[i], middle, .5f * (1 - .9f * most / high));
                    done = false;
                }
                (p, next) = (next, p);
                if (done) break;
            }
            return new List<float2>(p);
        }

        /// Steepest a road gets: a full truck with a broken engine still climbs it.
        const float Steepest = .12f;

        /// Cuts through the tops and fills the dips where a road would be steeper than that. Its ends keep their height.
        static void Level(float[] h)
        {
            int n = h.Length;
            const float step = Steepest * Space;
            bool fine = true;
            for (int i = 1; i < n && fine; i++) fine = math.abs(h[i] - h[i - 1]) <= step;
            if (fine) return;
            float first = h[0], last = h[n - 1];
            for (int i = 0; i < n; i++)
            {
                h[i] = math.clamp(h[i], first - step * i, first + step * i);
                h[i] = math.clamp(h[i], last - step * (n - 1 - i), last + step * (n - 1 - i));
            }
            float[] over = (float[])h.Clone(), under = (float[])h.Clone();
            for (int i = 1; i < n; i++) (over[i], under[i]) = (math.min(over[i], over[i - 1] + step), math.max(under[i], under[i - 1] - step));
            for (int i = n - 2; i >= 0; i--) (over[i], under[i]) = (math.min(over[i], over[i + 1] + step), math.max(under[i], under[i + 1] - step));
            for (int i = 0; i < n; i++) over[i] = (over[i] + under[i]) / 2;
            // round off where a slope begins
            for (int i = 0; i < n; i++)
            {
                int half = math.min(20, math.min(i, n - 1 - i));
                float sum = 0;
                for (int k = -half; k <= half; k++) sum += over[i + k];
                h[i] = sum / (2 * half + 1);
            }
        }

        const int Window = 95; // points to each side that the height is averaged over

        /// Follows the hills, but softly, and meets the streets at both ends.
        float[] Profile(float2[] p, int2 id, float first, float last)
        {
            var hills = new Hills(this, id);
            int n = p.Length, half = Window / 2;
            var raw = new float[n];
            for (int i = 0; i < n; i++) raw[i] = hills.At(p[i]);
            var h = new float[n];
            for (int i = 0; i < n; i++)
            {
                float sum = 0, all = 0;
                for (int k = -half; k <= half; k++)
                {
                    float w = .5f + .5f * math.cos(math.PI * k / (half + 1));
                    sum += raw[math.clamp(i + k, 0, n - 1)] * w;
                    all += w;
                }
                h[i] = sum / all;
            }
            float off0 = first - h[0], off1 = last - h[n - 1];
            for (int i = 0; i < n; i++) h[i] += off0 * (1 - Step(6, 230, i * Space)) + off1 * (1 - Step(6, 230, (n - 1 - i) * Space));
            Level(h);
            return h;
        }

        /// What lies on a road and stands beside it.
        void Dress(Road r, Random dice)
        {
            var holes = new List<Hole>();
            var humps = new List<Hump>();
            const int part = 30; // points of one stretch, 60 m
            int first = 40, last = r.P.Length - 40, shift = dice.NextInt(0, 8);
            string stretches = r.Main ? "-o^-o~-^" : "-o~o^o-o"; // smooth, holes, hump, puddles
            float reach = r.Half - 1.2f;
            for (int q = first, k = shift; q + part < last; q += part, k++)
                switch (stretches[k % stretches.Length])
                {
                    case 'o':
                        for (int i = 0; i < 8; i++)
                        {
                            float wide = dice.NextFloat(.55f, .95f);
                            holes.Add(new Hole { At = r.Beside(q + dice.NextInt(2, 28), dice.NextFloat(.3f, reach) * (dice.NextBool() ? 1 : -1)), R = wide, Depth = wide * (r.Main ? dice.NextFloat(.14f, .19f) : dice.NextFloat(.15f, .20f)) });
                        }
                        break;
                    case '^':
                    {
                        int at = q + dice.NextInt(8, 22);
                        humps.Add(new Hump { At = r.P[at], Along = r.Along(at, 1), Rise = dice.NextFloat(.10f, .15f) });
                        break;
                    }
                    case '~':
                        foreach (var (lo, hi) in new[] { (3, 11), (18, 27) })
                        {
                            int at = q + dice.NextInt(lo, hi);
                            var pool = new Hole { At = r.Beside(at, dice.NextFloat(.5f, reach - .6f) * (dice.NextBool() ? 1 : -1)), R = dice.NextFloat(1.5f, 1.9f), Depth = .16f, Wet = true };
                            holes.Add(pool);
                            r.Stands.Add(new Stand { At = pool.At, Y = r.H[at] - .06f - .055f, Scale = pool.R, Kind = PropKind.Puddle, OnPad = true });
                        }
                        break;
                }
            (r.Holes, r.Humps) = (holes.ToArray(), humps.ToArray());

            // a house on its own now and then
            for (int n = dice.NextInt(0, 3); n > 0; n--)
            {
                int i = dice.NextInt(150, r.P.Length - 150);
                var home = Home(r, i, dice.NextBool() ? 1 : -1, 9, dice.NextFloat(-12, 12));
                if (!Crowded(r.Homes, home) && Clear(r, home, 3)) r.Homes.Add((home, (PropKind)((int)PropKind.House_A + dice.NextInt(0, 3))));
            }
            bool Free(float2 p, float room)
            {
                foreach (var (pad, _) in r.Homes) if (pad.Outside(p) < room) return false;
                r.Nearest(p, out float away);
                return away > r.Half + 1;
            }
            for (int n = dice.NextInt(2, 6); n > 0; n--)
            {
                int i = dice.NextInt(60, r.P.Length - 100), side = dice.NextBool() ? 1 : -1;
                for (int k = dice.NextInt(8, 19); k > 0; k--)
                {
                    float at = i + k * (3.2f / Space); // panels of 3.2 m
                    float2 p = math.lerp(r.Beside((int)at, (r.Half + 3.2f) * side), r.Beside((int)at + 1, (r.Half + 3.2f) * side), at % 1);
                    if (Free(p, 3)) r.Stands.Add(new Stand { At = p, Yaw = Yaw(r.Along((int)at)) + 90, Scale = 1, Kind = PropKind.Fence });
                }
            }
            for (int n = dice.NextInt(0, 3); n > 0; n--)
            {
                int i = dice.NextInt(80, r.P.Length - 80);
                float2 p = r.Beside(i, r.Half + 1.6f);
                if (Free(p, 3)) r.Stands.Add(new Stand { At = p, Yaw = Yaw(r.Along(i)) + 180, Scale = 1, Kind = PropKind.Sign });
            }
        }

        /// Degrees to turn something in Unity so that it faces this way.
        public static float Yaw(float2 d) => math.degrees(math.atan2(d.x, d.y));

        // --- buildings -----------------------------------------------------------------------------------------------

        /// Room for a house beside a road: side 1 right of its direction, gap metres from its edge, turned by some degrees.
        static Pad Home(Road r, int i, int side, float gap, float turn)
        {
            float2 t = r.Along(i, 6);
            return new Pad { At = r.Beside(i, (r.Half + gap + 4.8f) * side), X = Turned(t * side, math.radians(turn)), Half = new float2(5.2f, 4.8f), H = r.H[i] - .06f, Ease = 7 };
        }

        static bool Crowded(List<(Pad pad, PropKind)> homes, Pad next)
        {
            foreach (var (pad, _) in homes) if (math.distance(pad.At, next.At) < 13.2f) return true;
            return false;
        }

        static bool Clear(Road r, Pad pad, float room)
        {
            if (math.any(pad.At < r.Low - 40) || math.any(pad.At > r.High + 40)) return true;
            r.Nearest(pad.At, out float away);
            return away > r.Half + 6.5f + room;
        }

        public Town TownOf(int2 id) => towns.GetOrAdd(id, MakeTown);

        Town MakeTown(int2 id)
        {
            var s = SpotOf(id);
            var dice = Dice(id.x, id.y, 6);
            int n = (int)math.round(s.Long * 2 / Space) + 1;
            var street = new Road { From = id, To = id, Axis = -1, P = new float2[n], H = new float[n], Half = s.Half, Main = !s.Track, Rough = s.Track ? 1 : .85f };
            for (int i = 0; i < n; i++) (street.P[i], street.H[i]) = (s.At + s.Dir * (s.Long * (2f * i / (n - 1) - 1)), s.H);
            street.Box();
            var town = new Town { Spot = s, Street = street };
            float2 right = new(s.Dir.y, -s.Dir.x);
            town.Core = new Pad { At = s.At + right * (s.Side * (s.Half + 10.1f)), X = s.Dir * s.Side, Half = new float2(10.5f, 10), H = s.H - .06f, Ease = 11, Shift = 1, Core = true };

            // The roads that leave it, in its own coordinates: no house may stand on one.
            var near = new List<(Road road, float2 shift)> { (street, 0) };
            foreach (var (to, _) in Neighbours(id))
            {
                bool own = to is East or North;
                int2 from = own ? id : Beside(id, to);
                near.Add((RoadOf(from, own ? to : to - 2), (float2)(from - id) * Region));
            }
            bool Fits(Pad pad, float room)
            {
                if (Crowded(town.Homes, pad) || town.Core.Outside(pad.At) < 9.5f) return false;
                foreach (var (road, shift) in near)
                {
                    var moved = pad;
                    moved.At -= shift;
                    if (!Clear(road, moved, room)) return false;
                }
                return true;
            }

            var (count, gap, lean) = s.Kind switch
            {
                PlaceKind.Town => (dice.NextInt(9, 14), new float2(4.6f, 6.5f), 4f),
                PlaceKind.Village => (dice.NextInt(5, 10), new float2(6.5f, 11), 13f),
                PlaceKind.Farm => (dice.NextInt(1, 3), new float2(9, 14), 15f),
                PlaceKind.Pasture => (dice.NextInt(2, 5), new float2(6.5f, 11), 14f),
                _ => (dice.NextInt(0, 3), new float2(9, 13), 10f)
            };
            bool deep = s.Kind is PlaceKind.Town or PlaceKind.Village; // a second row behind the first
            for (int tries = 0; town.Homes.Count < count && tries < 160; tries++)
            {
                // The middle fills up first.
                float along = math.pow(dice.NextFloat(), 1.5f) * (s.Long - 8) * (dice.NextBool() ? 1 : -1);
                int i = math.clamp((int)math.round((along + s.Long) / Space), 0, n - 1);
                bool behind = deep && tries > 30 && dice.NextFloat() < .4f;
                var home = Home(street, i, dice.NextBool() ? 1 : -1, dice.NextFloat(gap.x, gap.y) + (behind ? dice.NextFloat(15, 20) : 0), dice.NextFloat(-lean, lean));
                if (Fits(home, .2f)) town.Homes.Add((home, s.Kind == PlaceKind.Pasture ? PropKind.House_D : (PropKind)((int)PropKind.House_A + dice.NextInt(0, 3))));
            }
            return town;
        }

        // --- looking around -------------------------------------------------------------------------------------------

        public static int2 RegionAt(double x, double z) => new((int)math.floor(x / Region), (int)math.floor(z / Region));

        /// Every road within reach metres of a box, in the coordinates of the region given, with how far its own points are
        /// away from those.
        public IEnumerable<(Road road, float2 shift)> RoadsNear(int2 region, float2 low, float2 high, float reach)
        {
            for (int j = -2; j <= 2; j++)
                for (int i = -2; i <= 2; i++)
                {
                    int2 id = region + new int2(i, j);
                    float2 shift = new float2(i, j) * Region;
                    bool Near(Road r) => math.all(r.Low + shift < high + reach) && math.all(r.High + shift > low - reach);
                    // A road stays within its region and the next one, give or take a bend.
                    if (math.any(shift - 400 > high + reach) || math.any(shift + 2 * Region + 400 < low - reach)) continue;
                    if (Linked(id, East) && RoadOf(id, East) is var e && Near(e)) yield return (e, shift);
                    if (Linked(id, North) && RoadOf(id, North) is var n && Near(n)) yield return (n, shift);
                    if (TownOf(id) is var t && Near(t.Street)) yield return (t.Street, shift);
                }
        }

        /// What one square of ground is made from, in metres from its corner.
        public sealed class Plan
        {
            public readonly List<Seg> Segs = new();
            public readonly List<Pad> Pads = new();
            public readonly List<Hole> Holes = new();
            public readonly List<Hump> Humps = new();
            public readonly List<float2> Ways = new();
            public readonly List<Stand> Stands = new();
            public List<float2> Pastures;
            /// Metres to the nearest road, 0 if one crosses it.
            public float ToRoad = 999;
        }

        /// The square number x, z of this many metres; a region has a whole number of them.
        public Plan PlanOf(int x, int z, int wide)
        {
            const float reach = 150, far = 420;
            int per = Region / wide;
            int2 region = new((int)math.floor(x / (float)per), (int)math.floor(z / (float)per));
            float2 corner = (new float2(x, z) - (float2)region * per) * wide;
            var plan = new Plan { Pastures = new List<float2>() };
            foreach (var m in PasturesNear(region)) plan.Pastures.Add(m - corner);
            float Out(float2 p) => math.length(math.max(math.max(-p, p - wide), 0));
            void House(Pad pad, PropKind kind, float2 move)
            {
                pad.At += move;
                if (Out(pad.At) > 95) return;
                plan.Pads.Add(pad);
                if (!pad.Core && Inside(pad.At)) plan.Stands.Add(new Stand { At = pad.At, Y = pad.H, Yaw = Yaw(pad.Front), Scale = 1, Kind = kind, OnPad = true });
            }
            bool Inside(float2 p) => math.all(p >= 0) && math.all(p < wide);

            int number = 0;
            foreach (var (road, shift) in RoadsNear(region, corner, corner + wide, far))
            {
                float2 move = shift - corner;
                number++;
                for (int i = 0; i < road.P.Length; i++)
                {
                    float2 p = road.P[i] + move;
                    float away = Out(p);
                    if (i % 12 == 0 && away < far) plan.Ways.Add(p);
                    if (away > reach) continue;
                    plan.ToRoad = math.min(plan.ToRoad, math.max(0, away - road.Half));
                    if (i + 1 < road.P.Length) plan.Segs.Add(new Seg { A = p, B = road.P[i + 1] + move, Ha = road.H[i], Hb = road.H[i + 1], Half = road.Half, Rough = road.Rough, Road = number, Main = road.Main });
                }
                foreach (var h in road.Holes) if (Out(h.At + move) < 4) plan.Holes.Add(new Hole { At = h.At + move, R = h.R, Depth = h.Depth, Wet = h.Wet });
                foreach (var h in road.Humps) if (Out(h.At + move) < 9) plan.Humps.Add(new Hump { At = h.At + move, Along = h.Along, Rise = h.Rise });
                foreach (var s in road.Stands)
                {
                    var moved = s;
                    moved.At += move;
                    if (Inside(moved.At)) plan.Stands.Add(moved);
                }
                foreach (var (pad, kind) in road.Homes) House(pad, kind, move);
                if (road.Axis >= 0) continue;
                var town = TownOf(road.From);
                House(town.Core, default, move);
                foreach (var (pad, kind) in town.Homes) House(pad, kind, move);
            }
            return plan;
        }

        public static float Step(float a, float b, float x)
        {
            float t = math.saturate((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }

        // --- hills ------------------------------------------------------------------------------------------------------

        /// Height of the country before roads and buildings, counted from the corner of a region.
        public readonly struct Hills
        {
            readonly HillNoise noise;
            readonly List<float2> pastures;

            /// Good for this region and the next one to each side.
            public Hills(Country c, int2 id)
            {
                noise = new HillNoise(c.Seed, (double)id.x * Region, (double)id.y * Region);
                pastures = new List<float2>(c.PasturesNear(id));
            }

            public float At(float2 p)
            {
                float h = noise.At(p);
                foreach (var m in pastures) h += Rise(math.distance(p, m));
                return h;
            }
        }

        /// Pastures lie high.
        public static float Rise(float away) => 24 * (1 - Step(70, 420, away));

        /// Middles of the pastures near a point, for the same sum elsewhere.
        public IEnumerable<float2> PasturesNear(int2 region)
        {
            for (int j = -1; j <= 2; j++)
                for (int i = -1; i <= 2; i++)
                    if (KindOf(region + new int2(i, j)) == PlaceKind.Pasture) yield return MiddleOf(region + new int2(i, j)) + new float2(i, j) * Region;
        }
    }

    /// Names for endless places, put together the way Turkish ones are, with their endings.
    public static class Names
    {
        static readonly string[] Heads =
        {
            "Kara", "Ak", "Yeşil", "Sarı", "Kızıl", "Gök", "Taş", "Çam", "Elma", "Ceviz", "Kavak", "Söğüt", "Bağ", "Koca", "Yeni", "Eski",
            "Çay", "Güzel", "Ulu", "Kuş", "Demir", "Gül", "İnce", "Keçi", "Arı", "Boz", "Derin", "Dut"
        };
        static readonly string[] Tails = { "köy", "pınar", "dere", "tepe", "ova", "hisar", "kaya", "çayır", "ören", "yurt", "ağaç", "bel", "yazı", "oluk", "su" };

        public static int Count => Heads.Length * Tails.Length;

        /// Places near each other never share a name.
        public static string Of(int first, int2 id, PlaceKind kind)
        {
            int n = Count;
            long k = ((long)first + 73L * id.x + 151L * id.y) % n;
            k = (k + n) % n * 187 % n; // 187 shares no factor with Count, so nothing comes twice
            string name = Heads[k / Tails.Length] + Tails[k % Tails.Length];
            return kind switch { PlaceKind.Station => name + " Petrol", PlaceKind.Farm => name + " Çiftlik", PlaceKind.Pasture => name + " Yayla", _ => name };
        }

        const string Vowels = "aıoueiöü", Back = "aıou", Hard = "fstkçşhp";

        static bool IsBack(string word)
        {
            if (word.EndsWith("Petrol")) return false; // a soft l
            for (int i = word.Length - 1; i >= 0; i--)
                if (Vowels.IndexOf(word[i]) >= 0) return Back.IndexOf(word[i]) >= 0;
            return false;
        }

        /// "Karapınar'a", "Akdere'ye"
        public static string To(string name) => name + "'" + (Vowels.IndexOf(name[^1]) >= 0 ? "y" : "") + (IsBack(name) ? "a" : "e");

        /// "Karapınar'da", "Aktaş'ta"
        public static string At(string name) => name + "'" + (Hard.IndexOf(name[^1]) >= 0 ? "t" : "d") + (IsBack(name) ? "a" : "e");
    }
}
