using System;
using UnityEngine;

namespace Yol
{
    /// The roads and the trodden yards, written by the world builder. Knows where the ground is firm.
    public class RoadPath : MonoBehaviour
    {
        [Serializable]
        public class Road
        {
            public Vector3[] points;
            /// It comes back to where it began.
            public bool closed;
            /// Half the width of the firm part.
            public float half;
        }

        /// Flat trodden ground around a building: its middle, how it is turned, half its width and depth.
        [Serializable]
        public class Yard { public float x, y, z, yaw, w, d; }

        public static RoadPath Instance { get; private set; }

        /// The first is the main road, once around the country.
        public Road[] Roads;
        public Yard[] Yards = Array.Empty<Yard>();
        /// x, y, z middle of the water, w its radius.
        public Vector4[] Puddles = Array.Empty<Vector4>();
        /// Where the first bad stretch of the main road begins.
        public int Rough;

        public Vector3[] Points => Roads[0].points;

        const float Shoulder = 1.6f; // from firm ground to grass, as painted in ArtSource/world.py

        void Awake() => Instance = this;

        /// Nearest point of the main road.
        public int Nearest(Vector3 p) => Nearest(Points, p);

        static int Nearest(Vector3[] points, Vector3 p)
        {
            int best = 0;
            for (int i = 1; i < points.Length; i++)
                if ((points[i] - p).sqrMagnitude < (points[best] - p).sqrMagnitude) best = i;
            return best;
        }

        /// Nearest point of any road, and which way it goes there.
        public Vector3 Nearest(Vector3 p, out Vector3 along)
        {
            Vector3 best = Vector3.positiveInfinity;
            along = Vector3.forward;
            foreach (var road in Roads)
            {
                int i = Nearest(road.points, p), n = road.points.Length;
                if ((road.points[i] - p).sqrMagnitude >= (best - p).sqrMagnitude) continue;
                best = road.points[i];
                along = i + 1 < n ? road.points[i + 1] - best : road.closed ? road.points[0] - best : best - road.points[i - 1];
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
            float loose = 1;
            foreach (var road in Roads) loose = Mathf.Min(loose, Mathf.InverseLerp(0, Shoulder, Distance(road, p) - road.half));
            if (InPuddle(p)) loose = Mathf.Max(loose, .6f); // mud
            if (loose == 0) return 0;
            foreach (var yard in Yards)
            {
                float x = p.x - yard.x, z = p.z - yard.z;
                if (x * x + z * z > 400) continue;
                Vector3 l = Quaternion.Euler(0, -yard.yaw, 0) * new Vector3(x, 0, z);
                loose = Mathf.Min(loose, Mathf.InverseLerp(.8f, 2.6f, Mathf.Max(Mathf.Abs(l.x) - yard.w, Mathf.Abs(l.z) - yard.d)));
            }
            return loose;
        }

        public bool InPuddle(Vector3 p)
        {
            foreach (var w in Puddles)
                if ((new Vector2(p.x - w.x, p.z - w.z)).sqrMagnitude < w.w * w.w && Mathf.Abs(p.y - w.y) < .5f) return true;
            return false;
        }

        /// Metres from the middle of the road, seen from above.
        static float Distance(Road road, Vector3 p)
        {
            var q = new Vector2(p.x, p.z);
            float best = float.MaxValue;
            int n = road.points.Length;
            for (int i = road.closed ? 0 : 1; i < n; i++)
            {
                Vector3 from = road.points[i > 0 ? i - 1 : n - 1], to = road.points[i];
                Vector2 a = new(from.x, from.z), ab = new Vector2(to.x, to.z) - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, (a + ab * t - q).sqrMagnitude);
            }
            return Mathf.Sqrt(best);
        }
    }
}
