using System;
using UnityEngine;

namespace Yol
{
    /// The local player's head on foot: down with every step and over to the foot it falls on, a dip on landing, a slight
    /// lean into a sidestep. Small and slow enough to stay calm. Scales with Options.Motion.
    [Serializable]
    public class WalkFeel
    {
        [Tooltip("Metres the view goes to the side and up and down, walking and running")]
        public Vector2 Walk = new(.012f, .015f), Run = new(.019f, .027f);
        [Tooltip("Degrees the view tips over the foot, walking and running")]
        public Vector2 Tip = new(.28f, .5f);
        [Tooltip("Degrees of lean per m/s to the side")]
        public float Lean = .22f;
        [Tooltip("Metres down per m/s on landing, and the most")]
        public float Dip = .013f, MostDip = .09f;
        [Tooltip("Wider view while running, degrees")]
        public float WiderView = 3;

        const float Slow = 2.3f, Fast = 5.2f, DipBack = 11;

        float weight, run, lean, dip, sink, wide, at;

        /// Metres the view is away from where it would be without steps.
        public Vector2 Offset { get; private set; }

        /// strides counts footfalls, sideways is m/s to the right, landed the m/s the feet hit the ground with.
        public void Step(float strides, float speed, float sideways, float landed, float dt)
        {
            at = strides;
            weight = Mathf.Lerp(weight, Mathf.Clamp01(speed / Slow), 1 - Mathf.Exp(-8 * dt));
            run = Mathf.Lerp(run, Mathf.InverseLerp(Slow + .6f, Fast, speed), 1 - Mathf.Exp(-6 * dt));
            lean = Mathf.Lerp(lean, -sideways * Lean, 1 - Mathf.Exp(-7 * dt));
            // The knees give way and straighten again, without swinging past.
            if (landed > 1.5f) sink += Mathf.Min(landed * Dip, MostDip) * DipBack * 2.7f; // 2.7: how far a push of 1 carries
            for (float left = Mathf.Min(dt, .1f); left > 0; left -= .008f)
            {
                float h = Mathf.Min(left, .008f);
                sink += (-DipBack * DipBack * dip - 2 * DipBack * sink) * h;
                dip += sink * h;
            }
            Vector2 size = Vector2.Lerp(Walk, Run, run) * weight;
            // Lowest when a foot comes down, which is at every whole number.
            Offset = new Vector2(Mathf.Sin(strides * Mathf.PI) * size.x, -Mathf.Cos(strides * 2 * Mathf.PI) * size.y - dip) * Options.Motion;
        }

        public void Apply(ref Vector3 position, ref Quaternion rotation)
        {
            Quaternion level = Quaternion.Euler(0, rotation.eulerAngles.y, 0);
            position += level * new Vector3(Offset.x, Offset.y, 0);
            float tip = -Mathf.Sin(at * Mathf.PI) * Mathf.Lerp(Tip.x, Tip.y, run) * weight + lean;
            rotation *= Quaternion.Euler(0, 0, tip * Options.Motion);
        }

        public float Fov(bool running, float dt)
        {
            wide = Mathf.Lerp(wide, running ? WiderView : 0, 1 - Mathf.Exp(-5 * dt));
            return wide * Options.Motion;
        }
    }
}
