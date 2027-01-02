#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;

namespace Yol
{
    /// A way through the country for the playtests: along the roads and streets from one place to the next, in points of 6 m.
    public class TestRoute
    {
        public readonly int2[] Ids;
        public int Length => way.Length;
        /// Point where the first rough stretch begins.
        public readonly int Rough;
        readonly WorldPoint[] way, pools;
        Vector3[] points, puddles;
        int moves = -1;

        /// In Unity's coordinates as they are now.
        public Vector3[] Points { get { Refresh(); return points; } }
        public Vector3[] Puddles { get { Refresh(); return puddles; } }

        void Refresh()
        {
            if (moves == Origin.Moves) return;
            moves = Origin.Moves;
            (points, puddles) = (way.Select(w => w.Local).ToArray(), pools.Select(w => w.Local).ToArray());
        }

        public TestRoute(params int2[] ids)
        {
            Ids = ids;
            var c = Places.Country;
            var all = new List<WorldPoint>();
            var wet = new List<WorldPoint>();
            int rough = -1;
            WorldPoint In(int2 region, float2 p, float h) => new() { X = (double)region.x * Country.Region + p.x, Y = h, Z = (double)region.y * Country.Region + p.y };
            static int To(int2 from, int2 to) => Enumerable.Range(0, 4).First(t => Country.Beside(from, t).Equals(to));
            void Add(Country.Road r, bool back)
            {
                int first = all.Count;
                for (int i = 0; i < r.P.Length; i += 3) { int k = back ? r.P.Length - 1 - i : i; all.Add(In(r.From, r.P[k], r.H[k])); }
                var at = r.Holes.Select(h => (h.Wet, i: r.Nearest(h.At, out _))).Select(h => (h.Wet, i: first + (back ? r.P.Length - 1 - h.i : h.i) / 3)).ToArray();
                if (rough < 0 && at.Any(h => !h.Wet)) rough = at.Where(h => !h.Wet).Min(h => h.i) - 1;
                foreach (var h in r.Holes) if (h.Wet) wet.Add(In(r.From, h.At, r.H[r.Nearest(h.At, out _)]));
            }
            for (int k = 0; k < ids.Length; k++)
            {
                int left = k + 1 < ids.Length ? Country.EndOf(ids[k], To(ids[k], ids[k + 1])) : -1, came = k > 0 ? Country.EndOf(ids[k], To(ids[k], ids[k - 1])) : -1;
                if (left < 0) left = 1 - came;
                if (came < 0) came = 1 - left;
                if (came != left) Add(c.TownOf(ids[k]).Street, left == 0);
                if (k + 1 == ids.Length) break;
                int to = To(ids[k], ids[k + 1]);
                bool own = to is Country.East or Country.North;
                Add(c.RoadOf(own ? ids[k] : ids[k + 1], own ? to : to - 2), !own);
            }
            (way, pools, Rough) = (all.ToArray(), wet.ToArray(), math.max(rough, 0));
        }

        public int Nearest(Vector3 p)
        {
            var all = Points;
            int best = 0;
            for (int i = 1; i < all.Length; i++) if ((all[i] - p).sqrMagnitude < (all[best] - p).sqrMagnitude) best = i;
            return best;
        }

        public int Clamp(int i) => Mathf.Clamp(i, 0, way.Length - 1);
    }

    public partial class AutoTest
    {
        /// A country with everything the playtests need close to the start: Tools/unity.sh Survey looks for them.
        const int Seed = 2;

        static Country made;
        static TestRoute main, track;

        static void Fresh()
        {
            if (made == Places.Country) return;
            made = Places.Country;
            (main, track) = (null, null);
        }

        /// From the first village to the nearest petrol station, and on through the places behind it.
        static TestRoute Main { get { Fresh(); return main ??= new TestRoute(Onward(WayTo(PlaceKind.Station), 7)); } }

        /// Over the nearest pasture, from the place before it to one behind it.
        static TestRoute Track
        {
            get
            {
                Fresh();
                if (track != null) return track;
                var way = WayTo(PlaceKind.Pasture);
                return track = new TestRoute(Onward(way.Skip(way.Length - 2).ToArray(), 3));
            }
        }

        static TestRoute[] Roads => new[] { Main, Track };

        /// Further along the roads, where it can leaving every place by its other end.
        static int2[] Onward(int2[] way, int count)
        {
            var c = Places.Country;
            var all = way.ToList();
            int End(int2 from, int2 to) => Country.EndOf(from, Enumerable.Range(0, 4).First(t => Country.Beside(from, t).Equals(to)));
            while (all.Count < count)
            {
                int2 at = all[^1], before = all[^2];
                var next = c.Neighbours(at).Where(n => !all.Contains(n.place.Id)).OrderBy(n => Country.EndOf(at, n.to) == End(at, before)).ThenByDescending(n => math.csum(math.abs(n.place.Id))).Select(n => n.place).FirstOrDefault();
                if (next == null) break;
                all.Add(next.Id);
            }
            return all.ToArray();
        }

        /// The places on the shortest way from the first village to one of this kind.
        static int2[] WayTo(PlaceKind kind)
        {
            var c = Places.Country;
            var from = new Dictionary<int2, int2> { [default] = default };
            var wait = new Queue<int2>();
            wait.Enqueue(default);
            while (wait.Count > 0)
            {
                int2 id = wait.Dequeue();
                if (c.SpotOf(id).Kind == kind)
                {
                    var way = new List<int2> { id };
                    while (!id.Equals(default)) way.Insert(0, id = from[id]);
                    return way.ToArray();
                }
                foreach (var (_, p) in c.Neighbours(id)) if (from.TryAdd(p.Id, id)) wait.Enqueue(p.Id);
            }
            throw new Exception("No " + kind);
        }

        /// On a stretch of the main way that goes down gently, so the truck gets through its gears.
        IEnumerator OnDescent()
        {
            var p = Main.Points;
            int best = Enumerable.Range(30, p.Length - 130).OrderBy(i => p[i + 90].y - p[i].y).First();
            Vector3 d = p[best + 1] - p[best];
            yield return Place(p[best], Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 0);
        }

        static Country.Spot SpotOf(PlaceKind kind) => Places.Country.SpotOf(WayTo(kind)[^1]);
        static WorldPoint Middle(Country.Spot s) => new() { X = s.X, Y = s.H, Z = s.Z };
        /// The buildings of the nearest place of this kind, while somebody is near them.
        static Settlement Built(PlaceKind kind) => Station.Instance.Built.FirstOrDefault(s => s.Spot.Id.Equals(SpotOf(kind).Id));

        /// Walks over to a place by magic, and waits until it is there and open.
        IEnumerator Visit(Country.Spot spot)
        {
            Settlement There() => Station.Instance.Built.FirstOrDefault(s => s.Spot.Id.Equals(spot.Id));
            if (!There() || There().Number < 0 || Vector3.Distance(Me.transform.position, There().transform.position) > 300)
            {
                Land.Instance.Hold(Middle(spot).Local, 40);
                yield return Go(Middle(spot).Local);
            }
            yield return Until(() => There() && There().Number >= 0, 5, spot.Name + " is there");
        }

        IEnumerator Visit(PlaceKind kind) => Visit(SpotOf(kind));
        IEnumerator Visit(int place) => Visit(Places.All[place].Spot);

        /// The same with the truck, which then stands on the street.
        IEnumerator Bring(PlaceKind kind)
        {
            var spot = SpotOf(kind);
            if (!Me.Car) yield return Visit(spot);
            yield return Place(Middle(spot).Local, Country.Yaw(spot.Dir), 0);
            yield return Visit(spot);
        }

        /// Metres between two moments, also when the middle of the world moved in between.
        static float Went(WorldPoint a, WorldPoint b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));
    }
}
#endif
