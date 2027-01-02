using System;
using Unity.Mathematics;
using UnityEngine;

namespace Yol
{
    /// Answers where the ground is firm, where the water stands and where the nearest road is. Reads the plan of the country.
    public class RoadPath : MonoBehaviour
    {
        public static RoadPath Instance { get; private set; }

        const float Shoulder = 1.6f; // from firm ground to grass, as painted in LandJobs.cs

        void Awake() => Instance = this;

        static (int2 region, float2 at) Where(Vector3 p)
        {
            var w = WorldPoint.Of(p);
            int2 region = Country.RegionAt(w.X, w.Z);
            return (region, new float2((float)(w.X - (double)region.x * Country.Region), (float)(w.Z - (double)region.y * Country.Region)));
        }

        static Vector3 Local(int2 region, float2 at, float h) => new WorldPoint { X = (double)region.x * Country.Region + at.x, Y = h, Z = (double)region.y * Country.Region + at.y }.Local;

        /// Nearest point of any road, and which way it goes there.
        public Vector3 Nearest(Vector3 p, out Vector3 along)
        {
            var (region, at) = Where(p);
            float least = float.MaxValue;
            Vector3 best = p;
            along = Vector3.forward;
            foreach (var (road, shift) in Places.Country.RoadsNear(region, at, at, Country.Region))
            {
                int i = road.Nearest(at - shift, out float away);
                if (away >= least) continue;
                least = away;
                best = Local(region, road.P[i] + shift, road.H[i]);
                float2 d = road.Along(i);
                along = new Vector3(d.x, 0, d.y);
            }
            return best;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hook: pretend the ground is the same everywhere.
        public float? DevLooseness;
#endif

        /// 0 on packed dirt, 1 on grass, in between on the soft shoulder.
        public float Looseness(Vector3 p)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DevLooseness is { } same) return same;
#endif
            if (Places.Country == null) return 0;
            var (region, at) = Where(p);
            float loose = 1;
            foreach (var (road, shift) in Places.Country.RoadsNear(region, at, at, 12))
            {
                float2 q = at - shift;
                int i = road.Nearest(q, out _);
                float d = math.min(Beside(road, i, q), Beside(road, i - 1, q));
                loose = Mathf.Min(loose, Mathf.InverseLerp(0, Shoulder, d - road.Half));
                foreach (var h in road.Holes)
                    if (h.Wet && math.distance(h.At, q) < h.R * .85f) return Mathf.Max(loose, .6f); // mud
            }
            if (loose == 0) return 0;
            for (int j = -1; j <= 1; j++)
                for (int k = -1; k <= 1; k++)
                {
                    int2 id = region + new int2(k, j);
                    float2 q = at - new float2(k, j) * Country.Region;
                    if (math.distancesq(Places.Country.SpotOf(id).At, q) > 200 * 200) continue;
                    var town = Places.Country.TownOf(id);
                    loose = Mathf.Min(loose, Yard(town.Core, q));
                    foreach (var (pad, _) in town.Homes) loose = Mathf.Min(loose, Yard(pad, q));
                }
            return loose;
        }

        static float Yard(Pad pad, float2 p) => Mathf.InverseLerp(.8f, 2.6f, pad.Outside(p));

        static float Beside(Country.Road road, int i, float2 p)
        {
            if (i < 0 || i + 1 >= road.P.Length) return float.MaxValue;
            float2 a = road.P[i], ab = road.P[i + 1] - a;
            return math.distance(p, a + ab * math.saturate(math.dot(p - a, ab) / math.lengthsq(ab)));
        }

        public bool InPuddle(Vector3 p)
        {
            var (region, at) = Where(p);
            foreach (var (road, shift) in Places.Country.RoadsNear(region, at, at, 12))
                foreach (var h in road.Holes)
                    if (h.Wet && math.distance(h.At, at - shift) < h.R * .85f) return true;
            return false;
        }
    }
}
