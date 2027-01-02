using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;

namespace Yol.EditorTools
{
    /// Looks over the plans of many countries at once, since nobody can drive through all of them: Tools/unity.sh Survey.
    /// Says what is wrong with them, and draws some as maps into Logs.
    public static class CountrySurvey
    {
        const int Seeds = 48, Reach = 3; // places to each side of the first

        public static void Run()
        {
            float steep = 0, tight = 9999, longest = 0, shortest = 99999, touch = 9999, house = 9999;
            string steepAt = "", tightAt = "", touchAt = "", houseAt = "";
            int tightRoads = 0, cut = 0, same = 0, roads = 0, crossings = 0, blocked = 0, homes = 0, steepRoads = 0;
            var counts = new int[5];
            double lengths = 0;
            var far = new int[5];
            var good = new List<string>();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            // one computer core for each country; what they found is added up under the lock
            var adding = new object();
            System.Threading.Tasks.Parallel.For(1, Seeds + 1, seed =>
            {
                var c = new Country(seed);
                var ids = (from j in Enumerable.Range(-Reach, 2 * Reach + 1) from i in Enumerable.Range(-Reach, 2 * Reach + 1) select new int2(i, j)).ToList();
                foreach (var id in ids) c.TownOf(id); // the slow part
                var near = Meetings(c, ids);
                lock (adding) {
                // every place can be reached, without leaving this part by more than one place
                var steps = new Dictionary<int2, int> { [default] = 0 };
                var wait = new Queue<int2>(new[] { default(int2) });
                while (wait.Count > 0)
                {
                    int2 id = wait.Dequeue();
                    foreach (var (_, p) in c.Neighbours(id))
                        if (math.all(math.abs(p.Id) <= Reach + 1) && steps.TryAdd(p.Id, steps[id] + 1)) wait.Enqueue(p.Id);
                }
                cut += ids.Count(id => !steps.ContainsKey(id));
                same += ids.Count - ids.Select(id => c.SpotOf(id).Name).Distinct().Count();
                foreach (var id in ids) counts[(int)c.SpotOf(id).Kind]++;
                var nearest = new int[5];
                for (int k = 0; k < 5; k++) far[k] = math.max(far[k], nearest[k] = steps.Where(s => (int)c.SpotOf(s.Key).Kind == k).Min(s => s.Value));

                var all = new List<(Country.Road r, float2 move)>();
                foreach (var id in ids)
                {
                    float2 move = (float2)id * Country.Region;
                    all.Add((c.TownOf(id).Street, move));
                    foreach (int axis in new[] { Country.East, Country.North })
                        if (c.Linked(id, axis)) all.Add((c.RoadOf(id, axis), move));
                }
                foreach (var (r, _) in all)
                {
                    if (r.Axis < 0) continue;
                    roads++;
                    float length = (r.P.Length - 1) * Country.Space, most = 0, bend = 9999;
                    lengths += length;
                    (longest, shortest) = (math.max(longest, length), math.min(shortest, length));
                    for (int i = 5; i + 5 < r.P.Length; i++)
                    {
                        float slope = math.abs(r.H[i + 5] - r.H[i - 5]) / math.distance(r.P[i + 5], r.P[i - 5]);
                        most = math.max(most, slope);
                        // radius of the circle through three points
                        float2 a = r.P[i - 5], b = r.P[i], d = r.P[i + 5];
                        float area = math.abs((b.x - a.x) * (d.y - a.y) - (b.y - a.y) * (d.x - a.x)) / 2, radius = area < 1e-4f ? 9999 : math.distance(a, b) * math.distance(b, d) * math.distance(a, d) / (4 * area);
                        bend = math.min(bend, radius);
                        if (radius < tight) (tight, tightAt) = (radius, $"{seed}: {r.From} {r.Axis} at {i * 2} of {length:0} m");
                    }
                    if (most > .125f) steepRoads++;
                    if (bend < 30) tightRoads++;
                    if (most > steep) (steep, steepAt) = (most, $"{seed}: {r.From} {r.Axis}");
                }
                foreach (var (least, where) in near)
                {
                    if (least < touch) (touch, touchAt) = (least, $"{seed}: {where}");
                    if (least < 14) crossings++;
                }
                // no house on a road or in another one
                var pads = new List<(Pad pad, float2 at)>();
                foreach (var id in ids)
                {
                    float2 move = (float2)id * Country.Region;
                    var t = c.TownOf(id);
                    pads.Add((t.Core, t.Core.At + move));
                    pads.AddRange(t.Homes.Select(h => (h.pad, h.pad.At + move)));
                }
                foreach (var (r, move) in all) pads.AddRange(r.Homes.Select(h => (h.pad, h.pad.At + move)));
                homes += pads.Count;
                for (int m = 0; m < pads.Count; m++)
                {
                    var (pad, at) = pads[m];
                    foreach (var (r, move) in all)
                    {
                        if (pad.Core && r.Axis < 0) continue; // the yard opens to its own street
                        if (math.any(at < r.Low + move - 30) || math.any(at > r.High + move + 30)) continue;
                        float least = 9999;
                        for (int i = 0; i < r.P.Length; i++)
                        {
                            var moved = pad;
                            moved.At = at;
                            least = math.min(least, moved.Outside(r.P[i] + move) - r.Half);
                        }
                        if (least < house) (house, houseAt) = (least, $"{seed}: at {at} (core {pad.Core}) and road {r.From} {r.Axis}");
                        if (least < .3f) blocked++;
                    }
                    for (int n = m + 1; n < pads.Count; n++) if (math.distance(at, pads[n].at) < 11) blocked++;
                }
                if (nearest[(int)PlaceKind.Station] == 1 && nearest.Max() <= 2) good.Add($"{seed} ({string.Join(" ", nearest)}) {c.SpotOf(default).Name}");
                }
            });
            for (int seed = 1; seed <= 2; seed++) Draw(new Country(seed), seed);
            Debug.Log($"BUILDER survey of {Seeds} countries in {watch.Elapsed.TotalSeconds:0.0} s: {roads} roads of {shortest:0} to {longest:0} m, {lengths / roads:0} on average, {homes} houses, kinds {string.Join(" ", counts)}");
            Debug.Log($"BUILDER survey: {cut} places cut off, {same} names twice, at most {string.Join(" ", far)} roads to each kind");
            Debug.Log($"BUILDER survey: steepest {steep * 100:0}% ({steepAt}), {steepRoads} roads over 12%; tightest bend {tight:0} m ({tightAt}), {tightRoads} roads with one under 30 m");
            Debug.Log($"BUILDER survey: {crossings} roads meet outside the places, least {touch:0} m ({touchAt}); {blocked} houses in the way, least {house:0.0} m ({houseAt})");
            Debug.Log("BUILDER survey: good for playtests: " + string.Join(", ", good));
        }

        /// How close any two roads come to each other outside the places. They may only meet in those they share.
        static List<(float least, string where)> Meetings(Country c, List<int2> ids)
        {
            var found = new List<(float, string)>();
            var all = new List<(Country.Road r, float2 move)>();
            foreach (var id in ids)
            {
                all.Add((c.TownOf(id).Street, (float2)id * Country.Region));
                for (int axis = 0; axis < 2; axis++) if (c.Linked(id, axis)) all.Add((c.RoadOf(id, axis), (float2)id * Country.Region));
            }
            for (int m = 0; m < all.Count; m++)
                for (int n = m + 1; n < all.Count; n++)
                {
                    var ((a, ma), (b, mb)) = (all[m], all[n]);
                    if (math.any(a.Low + ma > b.High + mb + 30) || math.any(b.Low + mb > a.High + ma + 30)) continue;
                    float least = 9999;
                    for (int i = 0; i < a.P.Length; i += 3)
                    {
                        float2 p = a.P[i] + ma;
                        if (math.any(p < b.Low + mb - 30) || math.any(p > b.High + mb + 30)) continue;
                        if (math.distance(a.P[0] + ma, p) < 75 || math.distance(a.P[^1] + ma, p) < 75) continue;
                        b.Nearest(p - mb, out float away);
                        least = math.min(least, away);
                    }
                    found.Add((least, $"{a.From} {a.Axis} and {b.From} {b.Axis}"));
                }
            return found;
        }

        static void Draw(Country c, int seed)
        {
            const int size = 1400, wide = 4 * Country.Region;
            var t = new Texture2D(size, size);
            var hills = new Dictionary<int2, Country.Hills>();
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float2 p = new float2(x, y) / size * wide - wide / 2 + Country.Region / 2;
                    int2 id = Country.RegionAt(p.x, p.y);
                    if (!hills.TryGetValue(id, out var h)) hills[id] = h = new Country.Hills(c, id);
                    t.SetPixel(x, y, Color.Lerp(Palette.Tone(Palette.Moss, -2), Palette.Tone(Palette.Cream, 2), (h.At(p - (float2)id * Country.Region) + 30) / 90));
                }
            void Dot(float2 p, int r, Color col)
            {
                int2 at = (int2)((p - Country.Region / 2 + wide / 2) / wide * size);
                for (int j = -r; j <= r; j++) for (int i = -r; i <= r; i++) if (math.all(at + new int2(i, j) >= 0) && math.all(at + new int2(i, j) < size)) t.SetPixel(at.x + i, at.y + j, col);
            }
            for (int j = -2; j <= 2; j++)
                for (int i = -2; i <= 2; i++)
                {
                    int2 id = new(i, j);
                    float2 move = (float2)id * Country.Region;
                    for (int axis = 0; axis < 2; axis++)
                        if (c.Linked(id, axis)) foreach (var p in c.RoadOf(id, axis).P) Dot(p + move, 1, c.RoadOf(id, axis).Main ? Palette.Tone(Palette.Ink, 0) : Palette.Tone(Palette.Terra, 0));
                    var town = c.TownOf(id);
                    foreach (var p in town.Street.P) Dot(p + move, 2, Palette.Ink);
                    foreach (var (pad, _) in town.Homes) Dot(pad.At + move, 1, Color.white);
                    Dot(town.Core.At + move, 4, new[] { Color.white, Color.red, Color.blue, Color.yellow, Color.magenta }[(int)town.Spot.Kind]);
                }
            File.WriteAllBytes($"Logs/country_{seed}.png", t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }
    }
}
