using UnityEngine;

namespace Yol
{
    /// Centre line of the dirt road loop, written by the world builder. Knows where the ground is firm.
    public class RoadPath : MonoBehaviour
    {
        public static RoadPath Instance { get; private set; }

        public Vector3[] Points;
        /// Middles of the trodden yards of the station and the village, 21 x 20 m.
        public Transform[] Yards = System.Array.Empty<Transform>();

        /// x, y, z middle of the water, w its radius.
        public Vector4[] Puddles = System.Array.Empty<Vector4>();

        // Same edges as the painted road in ArtSource/world.py.
        const float FirmHalfWidth = 3.4f, GrassFrom = 5.0f;

        void Awake() => Instance = this;

        public int Nearest(Vector3 p)
        {
            int best = 0;
            for (int i = 1; i < Points.Length; i++)
                if ((Points[i] - p).sqrMagnitude < (Points[best] - p).sqrMagnitude) best = i;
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
            float road = Mathf.InverseLerp(FirmHalfWidth, GrassFrom, Distance(p));
            if (InPuddle(p)) road = Mathf.Max(road, .6f); // mud
            if (road == 0) return road;
            foreach (var yard in Yards)
            {
                Vector3 l = yard.InverseTransformPoint(p);
                float outside = Mathf.Max(Mathf.Abs(l.x) - 10.5f, Mathf.Abs(l.z) - 11);
                road = Mathf.Min(road, Mathf.InverseLerp(.8f, 2.6f, outside));
            }
            return road;
        }

        public bool InPuddle(Vector3 p)
        {
            foreach (var w in Puddles)
                if ((new Vector2(p.x - w.x, p.z - w.z)).sqrMagnitude < w.w * w.w && Mathf.Abs(p.y - w.y) < .5f) return true;
            return false;
        }

        /// Metres from the centre line, seen from above.
        float Distance(Vector3 p)
        {
            var q = new Vector2(p.x, p.z);
            float best = float.MaxValue;
            Vector3 last = Points[^1];
            foreach (var point in Points)
            {
                Vector2 a = new(last.x, last.z), ab = new Vector2(point.x, point.z) - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, (a + ab * t - q).sqrMagnitude);
                last = point;
            }
            return Mathf.Sqrt(best);
        }
    }
}
