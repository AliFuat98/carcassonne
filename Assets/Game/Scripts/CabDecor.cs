using System;
using UnityEngine;

namespace Yol
{
    /// Prayer beads, scent, tulle and the nodding dog in the cab. Each is a small pendulum that feels what the truck
    /// does. Only for the eye, so every computer swings its own.
    [DefaultExecutionOrder(60)] // after Car
    public class CabDecor : MonoBehaviour
    {
        [Serializable]
        public class Swing
        {
            public Transform Part;
            [Tooltip("Swings per second")]
            public float Hz = 1.5f;
            [Tooltip("1 stops without swinging back")]
            public float Damping = .1f;
            [Tooltip("Share of the pull it follows: less stays calmer")]
            public float Gain = 1;
            [Tooltip("Degrees to either side, toward the windscreen and toward the seats")]
            public float Side = 26, Ahead = 18, Back = 26;
            [Tooltip("Dangles from the end of this one, which moves first. Below 0: from the cab itself")]
            public int From = -1;
            [Tooltip("Hangs along its whole width: swings forward and back only")]
            public bool Hinge;
            [Tooltip("Stands on a spring instead of hanging")]
            public bool Nods;

            /// Degrees away from rest: x to the truck's right, y toward the windscreen.
            public Vector2 Angle { get; internal set; }
            internal Vector2 Speed;
            internal Vector3 At, Slow;
            internal bool Known;
            internal Quaternion Rest;
            /// Where it is tied to the part it dangles from, in that part's space.
            internal Vector3 Tied;
        }

        public Swing[] Parts;
        /// Not drawn from further away than anybody could make them out.
        public Renderer[] Small;
        const float Seen = 25, Step = .01f;

        Car car;
        bool drawn = true;

        void Awake()
        {
            car = GetComponent<Car>();
            foreach (var s in Parts)
            {
                s.Rest = Quaternion.Inverse(transform.rotation) * s.Part.rotation;
                s.At = transform.InverseTransformPoint(s.Part.position);
                if (s.From >= 0) s.Tied = Parts[s.From].Part.InverseTransformPoint(s.Part.position);
            }
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, .1f);
            if (dt <= 0) return;
            var cam = Camera.main;
            bool near = cam && (cam.transform.position - transform.position).sqrMagnitude < Seen * Seen;
            if (near != drawn)
            {
                drawn = near;
                foreach (var r in Small) r.enabled = near;
                foreach (var s in Parts) s.Known = false;
            }
            if (!near) return;

            // The road and the engine never let anything hang quite still.
            bool runs = car.Motor == EngineState.Running;
            float shake = Mathf.Clamp01(Mathf.Abs(car.ForwardSpeed) / 12) * 5 + (runs ? .7f : 0);
            for (int i = 0; i < Parts.Length; i++) Move(Parts[i], i, shake, dt);
        }

        void Move(Swing s, int index, float shake, float dt)
        {
            if (s.From >= 0)
            {
                // The end of a string goes where the string goes, a little behind it.
                Spring(s, Parts[s.From].Angle, dt);
                s.Part.SetPositionAndRotation(Parts[s.From].Part.TransformPoint(s.Tied), transform.rotation * Hang(s.Angle) * s.Rest);
                return;
            }
            Vector3 pull = CarCargo.Pull(car, s.At, ref s.Slow, ref s.Known, dt);
            float t = Time.time * s.Hz * 1.7f;
            var to = new Vector2(Mathf.PerlinNoise(t, index * 7) - .5f, Mathf.PerlinNoise(index * 7, t) - .5f) * shake;
            to += s.Nods
                // The heavier the head gets in a bump, the further it drops onto its chest.
                ? new Vector2(pull.x * 2.2f, pull.z * 2.2f + (pull.y + Physics.gravity.magnitude) * 1.6f)
                : new Vector2(Mathf.Atan2(pull.x, Mathf.Max(4, -pull.y)), Mathf.Atan2(pull.z, Mathf.Max(4, -pull.y))) * (Mathf.Rad2Deg * s.Gain);
            if (s.Hinge) to.x = 0;

            Spring(s, to, dt);
            // What stands moves its upper end that way.
            s.Part.rotation = transform.rotation * Hang(s.Nods ? -s.Angle : s.Angle) * s.Rest;
        }

        /// Turns something so that its lower end moves to the right (x) and toward the windscreen (y).
        static Quaternion Hang(Vector2 angle) => Quaternion.Euler(-angle.y, 0, angle.x);

        static void Spring(Swing s, Vector2 to, float dt)
        {
            float w = s.Hz * 2 * Mathf.PI;
            Vector2 a = s.Angle;
            for (float left = dt; left > 0; left -= Step)
            {
                float h = Mathf.Min(left, Step);
                s.Speed += ((to - a) * (w * w) - s.Speed * (2 * s.Damping * w)) * h;
                a += s.Speed * h;
            }
            // Never far enough to go through the mirror, the windscreen or the roof.
            float far = new Vector2(a.x / s.Side, a.y / (a.y > 0 ? s.Ahead : s.Back)).magnitude;
            if (far > 1)
            {
                a /= far;
                Vector2 outward = a.normalized;
                s.Speed -= outward * Mathf.Max(0, Vector2.Dot(s.Speed, outward));
            }
            s.Angle = a;
        }
    }
}
