using System;
using UnityEngine;

namespace Yol
{
    /// The local player's head in a moving car: leans against braking and corners, bobs over bumps, shakes in a crash.
    /// Everything scales with Options.Motion; at zero the camera sits still in the car.
    [Serializable]
    public class CameraFeel
    {
        [Tooltip("Metres the head moves per m/s2, sideways, up and forward")]
        public Vector3 Sway = new(.006f, .012f, .007f);
        [Tooltip("Degrees per m/s2: nod while braking, tilt in corners")]
        public float Nod = .22f, Tilt = .28f;
        [Tooltip("Wider view at speed, degrees")]
        public float WiderView = 9;
        [Tooltip("Degrees at the hardest crash")]
        public float Shake = 3.5f;

        const float Stiffness = 90, Damping = 11, Most = 10, Evening = 14;

        Vector3 head, speed, slow;
        float trauma, wide;
        Car car;

        /// Metres and degrees the camera is away from its rest pose right now.
        public Vector3 Offset => head;
        public float Trauma => trauma;

        public void Hit(float strength) => trauma = Mathf.Clamp01(trauma + strength);

        /// Extra view angle for the camera.
        public float Fov(Car now, float dt)
        {
            float want = now ? WiderView * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(9, 27, Mathf.Abs(now.ForwardSpeed))) : 0;
            wide = Mathf.Lerp(wide, want, 1 - Mathf.Exp(-2.5f * dt));
            return wide * Options.Motion;
        }

        /// Moves the camera pose of someone in the cab or on the bed.
        public void Apply(Car now, float dt, ref Vector3 position, ref Quaternion rotation)
        {
            if (now != car)
            {
                car = now;
                head = speed = Vector3.zero;
                trauma = 0;
                if (car) slow = car.Velocity;
            }
            if (!car || dt <= 0) return;

            Vector3 v = car.Velocity;
            Transform c = car.transform;
            // Acceleration in the car's directions. Physics steps and network packets arrive in bursts, so it is
            // read from how far the speed runs ahead of its own average.
            slow = Vector3.Lerp(slow, v, 1 - Mathf.Exp(-Evening * dt));
            Vector3 push = Vector3.ClampMagnitude(c.InverseTransformDirection(v - slow) * Evening, Most);

            // The head is a weight on a spring. Small fixed steps keep it stable at any frame rate.
            for (float left = Mathf.Min(dt, .1f); left > 0; left -= .008f)
            {
                float h = Mathf.Min(left, .008f);
                speed += (Stiffness * (-push - head) - Damping * speed) * h;
                head += speed * h;
            }
            trauma = Mathf.MoveTowards(trauma, 0, dt * 1.5f);

            float m = Options.Motion;
            float shake = trauma * trauma * Shake, t = Time.time * 19;
            Vector3 jitter = new Vector3(Mathf.PerlinNoise(t, 0) - .5f, Mathf.PerlinNoise(0, t) - .5f, Mathf.PerlinNoise(t, t) - .5f) * (2 * shake);
            position += c.rotation * (Vector3.Scale(head, Sway) * m);
            // Lean around the car's axes, not the view's, so looking sideways feels right too.
            Quaternion lean = c.rotation * Quaternion.Euler((head.z * Nod + jitter.x) * m, jitter.y * m, (-head.x * Tilt + jitter.z) * m) * Quaternion.Inverse(c.rotation);
            rotation = lean * rotation;
        }
    }
}
