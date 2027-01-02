using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace Yol
{
    /// Smooth noise in 0..1 in up to four octaves, counted from one corner. The corner's own place is worked out in doubles,
    /// so it stays as fine a thousand kilometres away as it is at the start.
    public struct Noise
    {
        int4 cellX, cellZ;
        float4 fracX, fracZ, scale;
        int octaves, seed;
        float whole;

        public Noise(int country, int use, double wave, int octaves, double x, double z)
        {
            this = default;
            (this.octaves, seed) = (octaves, unchecked(country * 7919 + use));
            float a = 1;
            for (int o = 0; o < octaves; o++, a *= .5f)
            {
                double s = (1 << o) / wave, u = x * s + 13.7 * o, v = z * s - 7.1 * o, fu = System.Math.Floor(u), fv = System.Math.Floor(v);
                // wraps after four thousand million waves
                (cellX[o], cellZ[o]) = (unchecked((int)(long)fu), unchecked((int)(long)fv));
                (fracX[o], fracZ[o], scale[o]) = ((float)(u - fu), (float)(v - fv), (float)s);
                whole += a;
            }
        }

        public float At(float2 p)
        {
            float sum = 0, a = 1;
            for (int o = 0; o < octaves; o++, a *= .5f)
            {
                float2 q = p * scale[o] + new float2(fracX[o], fracZ[o]), cell = math.floor(q), f = q - cell;
                f = f * f * f * (f * (f * 6 - 15) + 10);
                int x = unchecked(cellX[o] + (int)cell.x), z = unchecked(cellZ[o] + (int)cell.y);
                int4 n = unchecked(new int4(x, x + 1, x, x + 1) * 374761393 + new int4(z, z, z + 1, z + 1) * 668265263 + (seed + o) * 1442695041);
                uint4 h = (uint4)n;
                h = (h ^ h >> 13) * 1274126177u;
                float4 v = (float4)((h ^ h >> 16) & 0xFFFF) / 65535f;
                sum += a * math.lerp(math.lerp(v.x, v.y, f.x), math.lerp(v.z, v.w, f.x), f.y);
            }
            return sum / whole;
        }
    }

    /// The rolling country, without what is added for roads, pastures and mountains.
    public struct HillNoise
    {
        Noise wide, big, mid, small;

        public HillNoise(int seed, double x, double z)
        {
            wide = new Noise(seed, 2, 2600, 2, x, z);
            big = new Noise(seed, 5, 430, 2, x, z);
            mid = new Noise(seed, 3, 120, 3, x, z);
            small = new Noise(seed, 9, 26, 2, x, z);
        }

        public float At(float2 p) => 30 + 46 * (wide.At(p) - .5f) + 34 * (big.At(p) - .5f) + 11 * (mid.At(p) - .5f) + 1.6f * (small.At(p) - .5f);
    }

    /// A piece of a road between two of its points.
    public struct Seg
    {
        public float2 A, B;
        public float Ha, Hb, Half, Rough;
        public int Road;
        public bool Main;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Thing { public float3 At; public float Yaw, Scale; public int Kind; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Tuft { public float3 At; public float Scale; public int Tone; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Corner
    {
        public float3 At;
        public sbyte Nx, Ny, Nz, Nw;

        public Corner(float3 at, float3 normal)
        {
            At = at;
            var n = (int3)math.round(normal * 127);
            (Nx, Ny, Nz, Nw) = ((sbyte)n.x, (sbyte)n.y, (sbyte)n.z, 0);
        }
    }

    /// Everything one tile of ground is made from, in metres from its corner. Worked out on a grid first (GridJob); the
    /// other jobs then look it up there and only measure exactly where a road is near.
    public struct Field
    {
        public const int Roads = 3; // how many are remembered at each point of the grid: as many as meet at a fork
        const float None = 999;

        /// Cells along one side, and metres of one.
        public int N;
        public float Cell;

        [ReadOnly] public NativeArray<Seg> Segs;
        [ReadOnly] public NativeArray<Pad> Pads;
        [ReadOnly] public NativeArray<Hole> Holes;
        [ReadOnly] public NativeArray<Hump> Humps;
        /// Points of the roads far around: mountains keep away from them. And the middles of the high pastures.
        [ReadOnly] public NativeArray<float2> Ways, Pastures;

        // One more point than cells, and one beyond that on every side.
        // Written by GridJob alone; the jobs that only read them come after it, several at a time.
        [NativeDisableContainerSafetyRestriction] public NativeArray<float> H, Gx, Gz, Edge, Built, Lot;
        [NativeDisableContainerSafetyRestriction] public NativeArray<int3> Close;

        public HillNoise Hills;
        public Noise Range, Peaks, Fine, Broad, Slow;

        public int Row => N + 3;
        int Index(int i, int j) => (j + 1) * Row + i + 1;

        // --- the grid -------------------------------------------------------------------------------------------

        public void Fill()
        {
            const float coarse = 12.5f;
            int every = (int)math.round(coarse / Cell), m = (int)math.round(N * Cell / coarse) + 3;
            // Free of mountains: 0 beside a road, 1 far from all.
            var free = new NativeArray<float>(m * m, Allocator.Temp);
            for (int j = 0; j < m; j++)
                for (int i = 0; i < m; i++)
                {
                    float2 p = new float2(i - 1, j - 1) * coarse;
                    float d = float.MaxValue;
                    for (int k = 0; k < Ways.Length; k++) d = math.min(d, math.distancesq(Ways[k], p));
                    free[j * m + i] = Country.Step(70, 400, math.sqrt(d));
                }
            for (int j = -1; j <= N + 1; j++)
                for (int i = -1; i <= N + 1; i++)
                {
                    float2 p = new float2(i, j) * Cell, q = p / coarse + 1;
                    int2 c = math.clamp((int2)math.floor(q), 0, m - 2);
                    q -= c;
                    float open = math.lerp(math.lerp(free[c.y * m + c.x], free[c.y * m + c.x + 1], q.x), math.lerp(free[(c.y + 1) * m + c.x], free[(c.y + 1) * m + c.x + 1], q.x), q.y);
                    int at = Index(i, j);
                    H[at] = Height(p, open, out var close, out float edge);
                    (Close[at], Edge[at]) = (close, edge);
                    float lot = None, built = None;
                    for (int k = 0; k < Pads.Length; k++)
                    {
                        float away = Pads[k].Outside(p);
                        built = math.min(built, away);
                        if (Pads[k].Core) lot = math.min(lot, away);
                    }
                    (Built[at], Lot[at]) = (built, lot);
                }
            for (int j = 0; j <= N; j++)
                for (int i = 0; i <= N; i++)
                {
                    int at = Index(i, j);
                    (Gx[at], Gz[at]) = ((H[at + 1] - H[at - 1]) / (2 * Cell), (H[at + Row] - H[at - Row]) / (2 * Cell));
                }
        }

        float Height(float2 p, float open, out int3 close, out float edge)
        {
            float h = Hills.At(p);
            for (int k = 0; k < Pastures.Length; k++) h += Country.Rise(math.distance(p, Pastures[k]));
            float natural = h;
            if (open > 0) h += open * Country.Step(.40f, .62f, Range.At(p)) * (22 + 105 * Peaks.At(p));

            // The nearest piece of each road. They come road after road.
            close = -1;
            float3 least = None;
            edge = None;
            float sum = 0, weights = 0, most = 0;
            for (int k = 0; k < Segs.Length;)
            {
                int road = Segs[k].Road, best = k;
                float d = float.MaxValue;
                for (; k < Segs.Length && Segs[k].Road == road; k++)
                {
                    float away = math.distancesq(p, (Segs[k].A + Segs[k].B) / 2);
                    if (away < d) (d, best) = (away, k);
                }
                float s = None, rise = 0;
                for (int i = math.max(0, best - 1); i <= math.min(Segs.Length - 1, best + 1); i++)
                {
                    if (Segs[i].Road != road) continue;
                    float away = Away(Segs[i], p, out float t);
                    if (away < s) (s, rise) = (away, math.lerp(Segs[i].Ha, Segs[i].Hb, t));
                }
                float e = s - Segs[best].Half;
                edge = math.min(edge, e);
                if (e < least.x) (least, close) = (new float3(e, least.xy), new int3(best, close.xy));
                else if (e < least.y) (least.yz, close.yz) = (new float2(e, least.y), new int2(best, close.y));
                else if (e < least.z) (least.z, close.z) = (e, best);
                float w = 1 - Country.Step(1.4f, 14 + 2.2f * math.abs(natural - rise), e);
                if (w <= 0) continue;
                float near = 1 / math.max(e + .3f, .3f); // the nearer of two roads decides
                near *= near * near * w;
                sum += rise * near;
                weights += near;
                most = math.max(most, w);
            }
            if (weights > 0) h = math.lerp(h, sum / weights - .06f, most);
            for (int k = 0; k < Pads.Length; k++)
            {
                float far = Pads[k].Outside(p);
                if (far > Pads[k].Ease + 60) continue;
                h = math.lerp(h, Pads[k].H, (1 - Country.Step(0, Pads[k].Ease + 1.8f * math.abs(h - Pads[k].H), far)) * Country.Step(.2f, 3.2f, edge));
            }
            return h;
        }

        static float Away(in Seg s, float2 p, out float t)
        {
            float2 ab = s.B - s.A;
            t = math.saturate(math.dot(p - s.A, ab) / math.max(math.lengthsq(ab), 1e-6f));
            return math.distance(p, s.A + ab * t);
        }

        // --- looking up ------------------------------------------------------------------------------------------------

        float Between(NativeArray<float> g, float2 p)
        {
            p = math.clamp(p / Cell, 0, N);
            int2 c = math.min((int2)p, N - 1);
            p -= c;
            int at = Index(c.x, c.y);
            return math.lerp(math.lerp(g[at], g[at + 1], p.x), math.lerp(g[at + Row], g[at + Row + 1], p.x), p.y);
        }

        public float2 Slope(float2 p) => new(Between(Gx, p), Between(Gz, p));

        /// Height of the surface as it is cut into triangles, without the road's own shape.
        public float Ground(float2 p)
        {
            p = math.clamp(p / Cell, 0, N);
            int2 c = math.min((int2)p, N - 1);
            p -= c;
            int at = Index(c.x, c.y);
            float h00 = H[at], h10 = H[at + 1], h01 = H[at + Row], h11 = H[at + Row + 1];
            return p.x >= p.y ? h00 + (h10 - h00) * p.x + (h11 - h10) * p.y : h00 + (h11 - h01) * p.x + (h01 - h00) * p.y;
        }

        /// The road one is on or beside: metres to its edge, below 0 on it. seg: a piece of it or -1, middle: metres to its middle.
        public float ToRoad(float2 p, out int seg, out float middle)
        {
            (seg, middle) = (-1, None);
            float about = Between(Edge, p);
            if (about > 9 + Cell) return about;
            int2 c = math.clamp((int2)math.round(p / Cell), 0, N);
            int3 close = Close[Index(c.x, c.y)];
            int reach = (int)math.ceil(Cell * .71f / Country.Space) + 2;
            float edge = None;
            for (int k = 0; k < Roads; k++)
            {
                if (close[k] < 0) break;
                int road = Segs[close[k]].Road;
                for (int i = math.max(0, close[k] - reach); i <= math.min(Segs.Length - 1, close[k] + reach); i++)
                {
                    if (Segs[i].Road != road) continue;
                    float d = Away(Segs[i], p, out _), e = d - Segs[i].Half;
                    if (e < edge) (edge, seg, middle) = (e, i, d);
                }
            }
            return edge;
        }

        /// Metres to the nearest building's ground.
        public float ToBuilt(float2 p)
        {
            float about = Between(Built, p);
            if (about > 6 + Cell) return about;
            float d = None;
            for (int k = 0; k < Pads.Length; k++) d = math.min(d, Pads[k].Outside(p));
            return d;
        }

        /// Depth of holes and puddles, metres. wet: distance to the nearest puddle in its radii.
        public float Pits(float2 p, out float wet)
        {
            float h = 0;
            wet = 9;
            for (int k = 0; k < Holes.Length; k++)
            {
                var o = Holes[k];
                float q = math.distancesq(p, o.At) / (o.R * o.R);
                if (q > 9) continue;
                q = math.sqrt(q);
                h = math.max(h, o.Depth * (1 - Country.Step(.30f, 1, q)));
                if (o.Wet) wet = math.min(wet, q);
            }
            return h;
        }

        /// Metres to the nearest line that wheels follow: two lanes on a main road, one on a track.
        public static float Ruts(bool main, float middle) => main ? math.min(math.abs(middle - 1.35f), math.abs(middle - 3.05f)) : math.abs(middle - .86f);

        /// Height of the road's own shape above the smooth ground.
        public float Surface(float2 p)
        {
            float edge = ToRoad(p, out int seg, out float middle);
            float mask = 1 - Country.Step(-.4f, .5f, edge);
            if (mask <= 0 || seg < 0) return 0;
            float calm = Country.Step(2, 8, Between(Lot, p)), h = .095f * (Fine.At(p) - .5f) + .13f * (Broad.At(p) - .5f);
            float rut = Ruts(Segs[seg].Main, middle) / .30f;
            h = (h - .035f * math.exp(-rut * rut) * (.5f + Slow.At(p))) * Segs[seg].Rough;
            for (int k = 0; k < Humps.Length; k++)
            {
                float2 d = p - Humps[k].At, t = Humps[k].Along;
                float along = math.dot(d, t);
                if (math.abs(along) < 4 && math.abs(d.y * t.x - d.x * t.y) < 7) h += Humps[k].Rise * math.exp(-along * along / (.62f * .62f));
            }
            return (h - Pits(p, out _)) * mask * calm;
        }
    }

    [BurstCompile(FloatMode = FloatMode.Strict)]
    public struct GridJob : IJob
    {
        public Field Field;
        public void Execute() => Field.Fill();
    }

    /// The surface in triangles: cells under a road are cut eight times finer. Then a skirt that hides the gap to a
    /// neighbour which shows less detail, then the simple version with its own skirt.
    [BurstCompile(FloatMode = FloatMode.Strict)]
    public struct MeshJob : IJob
    {
        const int Fine = 8;
        const float Skirt = 8;

        [ReadOnly] public Field Field;
        /// A tile that is only seen from far away has neither a fine road nor a simple version.
        public bool Far;
        public NativeList<Corner> Corners;
        public NativeList<int> Faces;
        /// How many indices the surface, its skirt and the simple version have.
        public NativeArray<int> Counts;

        NativeArray<int> known, low;
        int side;
        float unit;

        public void Execute()
        {
            int cut = Far ? 1 : Fine, n = Field.N;
            side = n * cut + 1;
            unit = Field.Cell / cut;
            known = new NativeArray<int>(side * side, Allocator.Temp);
            low = new NativeArray<int>(4 * side, Allocator.Temp);
            for (int i = 0; i < known.Length; i++) known[i] = -1;
            for (int i = 0; i < low.Length; i++) low[i] = -1;
            float split = .5f + Field.Cell * .71f + .05f;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    bool road = !Far && Field.ToRoad((new float2(i, j) + .5f) * Field.Cell, out _, out _) < split;
                    if (!road) { Quad(i * cut, j * cut, cut); continue; }
                    for (int b = 0; b < cut; b++)
                        for (int a = 0; a < cut; a++) Quad(i * cut + a, j * cut + b, 1);
                }
            Counts[0] = Faces.Length;
            Rim(1);
            Counts[1] = Faces.Length - Counts[0];
            if (Far) return;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++) Quad(i * cut, j * cut, cut);
            Rim(cut);
            Counts[2] = Faces.Length - Counts[0] - Counts[1];
        }

        void Quad(int i, int j, int s)
        {
            int a = Point(i, j), b = Point(i + s, j), c = Point(i + s, j + s), d = Point(i, j + s);
            Face(a, c, b);
            Face(a, d, c);
        }

        void Face(int a, int b, int c)
        {
            Faces.Add(a);
            Faces.Add(b);
            Faces.Add(c);
        }

        int Point(int i, int j)
        {
            int k = j * side + i;
            if (known[k] >= 0) return known[k];
            float2 p = new float2(i, j) * unit, g = Field.Slope(p);
            float h = Field.Ground(p);
            if (!Far && Field.ToRoad(p, out _, out _) < .8f)
            {
                const float e = .12f;
                h += Field.Surface(p);
                g += new float2(Field.Surface(p + new float2(e, 0)) - Field.Surface(p - new float2(e, 0)), Field.Surface(p + new float2(0, e)) - Field.Surface(p - new float2(0, e))) / (2 * e);
            }
            Corners.Add(new Corner(new float3(p.x, h, p.y), math.normalize(new float3(-g.x, 1, -g.y))));
            return known[k] = Corners.Length - 1;
        }

        int Below(int which, int k, int top)
        {
            if (low[which * side + k] >= 0) return low[which * side + k];
            var c = Corners[top];
            c.At.y -= Skirt;
            Corners.Add(c);
            return low[which * side + k] = Corners.Length - 1;
        }

        void Rim(int every)
        {
            for (int which = 0; which < 4; which++)
            {
                int last = -1;
                for (int k = 0; k < side; k += every)
                {
                    int at = which switch { 0 => k, 1 => k * side + side - 1, 2 => (side - 1) * side + k, _ => k * side };
                    if (known[at] < 0) continue;
                    if (last >= 0)
                    {
                        int from = which switch { 0 => last, 1 => last * side + side - 1, 2 => (side - 1) * side + last, _ => last * side };
                        int a = known[from], b = known[at], c = Below(which, k, b), d = Below(which, last, a);
                        if (which is 0 or 1) { Face(a, b, c); Face(a, c, d); }
                        else { Face(b, a, d); Face(b, d, c); }
                    }
                    last = k;
                }
            }
        }
    }

    /// What grows and lies around, and the tufts of grass.
    [BurstCompile(FloatMode = FloatMode.Strict)]
    public struct ScatterJob : IJob
    {
        [ReadOnly] public Field Field;
        [ReadOnly] public NativeArray<Stand> Stands;
        public Noise Woods, Thick, Grass;
        public Random Dice;
        public float Wide;
        public NativeList<Thing> Things;
        public NativeList<Tuft> Tufts;

        public void Execute()
        {
            var taken = new NativeList<float3>(400, Allocator.Temp);
            for (int i = 0; i < Stands.Length; i++)
            {
                var s = Stands[i];
                Things.Add(new Thing { At = new float3(s.At.x, s.OnPad ? s.Y : Field.Ground(s.At) - (s.Kind == PropKind.Sign ? .05f : 0), s.At.y), Yaw = s.Yaw, Scale = s.Scale, Kind = (int)s.Kind });
                if (s.Kind != PropKind.Puddle) taken.Add(new float3(s.At, s.OnPad ? 6 : 1.4f));
            }
            Strew(taken, 260, new int4(0, 1, 0, 2), 2, 5, 3.5f, 1);
            Strew(taken, 32, new int4(2, 3, 4, 5), 2.6f, 4, 3.5f, 0);
            Strew(taken, 6, new int4(8), 2.2f, 6, 1.5f, 0);
            Strew(taken, 26, new int4(6, 7, 7, 7), .8f, 1.6f, 1.5f, 0);
            Strew(taken, 64, new int4(9, 10, 9, 10), .8f, 1.6f, 1.5f, .8f);

            for (int i = 0; i < 6500; i++)
            {
                float2 p = Dice.NextFloat2(Wide);
                float luck = Dice.NextFloat(), scale = Dice.NextFloat(.7f, 1.35f);
                int tone = Dice.NextInt(0, 5);
                float edge = Field.ToRoad(p, out _, out _);
                if (edge < .4f || edge > 80 || luck > Country.Step(.40f, .62f, Grass.At(p)) * (edge < 40 ? 1 : .4f) || Field.ToBuilt(p) < .8f) continue;
                Tufts.Add(new Tuft { At = new float3(p.x, Field.Ground(p) - .03f, p.y), Scale = scale, Tone = tone });
            }
        }

        /// wood: how much they keep to the woods.
        void Strew(NativeList<float3> taken, int tries, int4 kinds, float rad, float gap, float clear, float wood)
        {
            for (int i = 0; i < tries; i++)
            {
                float2 p = Dice.NextFloat2(1.5f, Wide - 1.5f);
                float yaw = Dice.NextFloat(360), scale = Dice.NextFloat(.8f, 1.25f);
                int kind = kinds[Dice.NextInt(0, 4)];
                if (wood > 0 && Woods.At(p) < math.lerp(0, Edge(Thick.At(p)), wood)) continue;
                if (Field.ToRoad(p, out _, out _) < gap || Field.ToBuilt(p) < clear) continue;
                bool room = true;
                for (int k = 0; k < taken.Length && room; k++) room = math.distancesq(taken[k].xy, p) > (taken[k].z + rad) * (taken[k].z + rad);
                if (!room) continue;
                taken.Add(new float3(p, rad));
                Things.Add(new Thing { At = new float3(p.x, Field.Ground(p) - .08f, p.y), Yaw = yaw, Scale = scale, Kind = kind });
            }
        }

        /// Above this it is a wood. Some parts of the country have more of it than others.
        public static float Edge(float thick) => math.lerp(.70f, .38f, math.saturate((thick - .25f) * 2));
    }

    /// The colours of the palette that the ground is painted with, in sRGB.
    public struct Paints
    {
        public float3 Grass, GrassDry, GrassGold, GrassMoss, GrassOlive, GrassSand, Earth, EarthRed, Rock, RockLight, Shoulder, Road, Crown, Trodden, RoadPale, Worn, WornMore, Ochre, Umber, Dark, Wood;

        public static Paints Mix()
        {
            static float3 C(Color c, int tone = 0) { c = Palette.Tone(c, tone); return new float3(c.r, c.g, c.b) * 255; }
            return new Paints
            {
                Grass = C(Palette.Moss, -1), GrassDry = C(Palette.Olive, 1), GrassGold = C(Palette.Gold), GrassMoss = C(Palette.Moss), GrassOlive = C(Palette.Olive), GrassSand = C(Palette.Sand),
                Earth = C(Palette.Ochre), EarthRed = C(Palette.Terra, -1), Rock = C(Palette.Taupe), RockLight = C(Palette.Stone),
                Shoulder = C(Palette.Gold, 1), Road = C(Palette.Sand), Crown = C(Palette.Moss, -1), Trodden = C(Palette.Gold, 1), RoadPale = C(Palette.Sand, 1),
                Worn = C(Palette.Sand, 2), WornMore = C(Palette.Gold), Ochre = C(Palette.Ochre), Umber = C(Palette.Umber),
                Dark = C(Palette.Ink) * .55f, Wood = (C(Palette.Teal, -1) + C(Palette.Olive, -1)) / 2
            };
        }
    }

    /// One row of the ground's picture: the colour, bare earth in alpha.
    [BurstCompile(FloatMode = FloatMode.Fast)]
    public struct PaintJob : IJobParallelFor
    {
        [ReadOnly] public Field Field;
        public Paints C;
        public Noise Jitter, Big, Mid, Woods, Thick;
        public int Size;
        public float Wide;
        /// Seen from far away the woods are part of the ground.
        public bool Far;
        [NativeDisableParallelForRestriction] public NativeArray<Color32> Picture;

        static void Lay(ref float3 c, float mask, float3 with) => c += (with - c) * mask;

        public void Execute(int row)
        {
            for (int i = 0; i < Size; i++)
            {
                float2 p = new float2(i + .5f, row + .5f) / Size * Wide;
                float jitter = Jitter.At(p) - .5f, big = Big.At(p) + jitter * .16f, mid = Mid.At(p) + jitter * .20f;
                float3 c = C.Grass;
                Lay(ref c, Country.Step(.50f, .56f, big), C.GrassDry);
                Lay(ref c, Country.Step(.40f, .34f, big), C.GrassGold);
                Lay(ref c, Country.Step(.62f, .66f, mid) * .75f, C.GrassMoss);
                Lay(ref c, Country.Step(.36f, .32f, mid) * .65f, C.GrassOlive);
                Lay(ref c, Country.Step(.71f, .73f, mid) * .7f, C.GrassSand);
                // exposed earth and rock on slopes
                float steep = math.length(Field.Slope(p)) + jitter * .25f + (big - .5f) * .5f;
                if (steep > .4f)
                {
                    Lay(ref c, Country.Step(.48f, .58f, steep), C.Earth);
                    Lay(ref c, Country.Step(.62f, .72f, steep), C.EarthRed);
                    Lay(ref c, Country.Step(.80f, .90f, steep), C.Rock);
                    Lay(ref c, Country.Step(1, 1.10f, steep), C.RockLight);
                }
                // road: soft shoulder, packed dirt, the lines wheels follow, a grassy crown on the tracks
                float edge = Field.ToRoad(p, out int seg, out float middle), e = edge + jitter * 1.9f;
                bool main = seg >= 0 && Field.Segs[seg].Main;
                if (e < 1.3f)
                {
                    Lay(ref c, Country.Step(1.3f, .3f, e) * .85f, C.Shoulder);
                    Lay(ref c, Country.Step(.1f, -.4f, e), C.Road);
                    if (edge < 0) Lay(ref c, Country.Step(.42f, .10f, Field.Ruts(main, middle) + jitter * .5f) * .85f, C.Shoulder);
                    if (!main) Lay(ref c, Country.Step(.50f, .22f, middle + jitter * 1.1f) * .6f, C.Crown);
                }
                // trodden earth around the buildings and across to the road
                float o = Field.ToBuilt(p) + jitter * 3, off = Country.Step(-.5f, 0, edge);
                Lay(ref c, Country.Step(2.6f, 1.6f, o) * .9f * off, C.Trodden);
                Lay(ref c, Country.Step(1.4f, .6f, o) * off, C.Road);
                if (e < 0) Lay(ref c, Country.Step(.66f, .69f, mid) * Country.Step(-.2f, -1, e) * .5f, C.RoadPale);
                // holes: worn darker earth. puddles: a damp rim around the water
                if (edge < .5f && !Far)
                {
                    float hole = Field.Pits(p, out float wet) + jitter * .05f;
                    Lay(ref c, Country.Step(.004f, .02f, hole) * .7f, C.Worn);
                    Lay(ref c, Country.Step(.03f, .055f, hole) * .9f, C.WornMore);
                    Lay(ref c, Country.Step(.075f, .12f, hole) * .85f, C.Ochre);
                    Lay(ref c, Country.Step(1.45f, 1.05f, wet + jitter * .5f) * .9f, C.Ochre);
                    Lay(ref c, Country.Step(1.10f, .95f, wet + jitter * .3f) * .8f, C.Umber);
                }
                if (Far)
                {
                    float wood = ScatterJob.Edge(Thick.At(p));
                    Lay(ref c, Country.Step(wood, wood + .07f, Woods.At(p) + jitter * .1f) * .62f * Country.Step(4, 9, edge) * Country.Step(3, 8, o), C.Wood);
                }
                // bare earth and road take the gritty tile of the texture sheet, the rest the grassy one
                float bare = math.max(math.max(Country.Step(.9f, .2f, e), Country.Step(.48f, .58f, steep)), Country.Step(2, 1.2f, o));
                var rgb = (int3)math.round(math.clamp(c, 0, 255));
                Picture[row * Size + i] = new Color32((byte)rgb.x, (byte)rgb.y, (byte)rgb.z, (byte)math.round(bare * 255));
            }
        }
    }

    /// Soft shade under what stands on the ground, then the smaller versions of the picture.
    [BurstCompile(FloatMode = FloatMode.Fast)]
    public struct ShadeJob : IJob
    {
        [ReadOnly] public NativeList<Thing> Things;
        public float3 Dark;
        public int Size;
        public float Wide;
        public NativeArray<Color32> Picture;

        public void Execute()
        {
            float texel = Wide / Size;
            for (int k = 0; k < Things.Length; k++)
            {
                var t = Things[k];
                var (r, strength) = (PropKind)t.Kind switch
                {
                    PropKind.Pine_A or PropKind.Pine_B => (1.9f, .34f),
                    PropKind.Broad_A or PropKind.Broad_B or PropKind.Broad_C => (1.9f, .30f),
                    PropKind.Poplar => (1.3f, .30f),
                    PropKind.Rock_A or PropKind.Rock_B => (1f, .40f),
                    PropKind.Rock_C => (2.1f, .40f),
                    PropKind.Bush_A or PropKind.Bush_B => (1f, .36f),
                    _ => (0f, 0f)
                };
                if (r == 0) continue;
                r *= t.Scale;
                int2 lo = math.max(0, (int2)math.floor((t.At.xz - r) / texel)), hi = math.min(Size - 1, (int2)math.ceil((t.At.xz + r) / texel));
                for (int j = lo.y; j <= hi.y; j++)
                    for (int i = lo.x; i <= hi.x; i++)
                    {
                        float q = math.distance((new float2(i, j) + .5f) * texel, t.At.xz) / r, m = (1 - Country.Step(.25f, 1, q)) * strength;
                        if (m <= 0) continue;
                        var c = Picture[j * Size + i];
                        Picture[j * Size + i] = new Color32((byte)math.lerp(c.r, Dark.x, m), (byte)math.lerp(c.g, Dark.y, m), (byte)math.lerp(c.b, Dark.z, m), c.a);
                    }
            }
            int from = 0;
            for (int s = Size; s > 1; s /= 2)
            {
                int to = from + s * s, h = s / 2;
                for (int j = 0; j < h; j++)
                    for (int i = 0; i < h; i++)
                    {
                        int a = from + 2 * j * s + 2 * i;
                        Color32 x = Picture[a], y = Picture[a + 1], z = Picture[a + s], w = Picture[a + s + 1];
                        Picture[to + j * h + i] = new Color32((byte)((x.r + y.r + z.r + w.r + 2) / 4), (byte)((x.g + y.g + z.g + w.g + 2) / 4), (byte)((x.b + y.b + z.b + w.b + 2) / 4), (byte)((x.a + y.a + z.a + w.a + 2) / 4));
                    }
                from = to;
            }
        }
    }

    [BurstCompile]
    public struct BakeJob : IJob
    {
        public EntityId Mesh;
        public void Execute() => Physics.BakeMesh(Mesh, false);
    }
}
