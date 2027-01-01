using System;
using UnityEngine;

namespace Yol
{
    /// Cranking: the starter turns it, it does not run yet.
    public enum EngineState : byte { Off, Cranking, Running }

    /// Engine and automatic gearbox. Turns the gas pedal into torque on the driven axle.
    [Serializable]
    public class Engine
    {
        [Tooltip("Peak torque at the crankshaft, Nm")]
        public float Torque = 252;
        public float Idle = 570, Redline = 3350;
        public float[] Gears = { 3.4f, 2.0f, 1.35f, 1.0f };
        public float ReverseGear = 3.4f, FinalDrive = 5.6f;
        [Tooltip("No drive for this long while the gear changes")]
        public float ShiftSeconds = .3f;
        [Tooltip("Slowing torque with the foot off the gas, Nm at the crankshaft")]
        public float Braking = 21;

        /// Share of ShiftSeconds this driver needs.
        public float ShiftGap { get; set; } = 1;

        /// -1 reverse, 1 and up forward.
        public int Gear { get; private set; } = 1;
        public float Rpm { get; private set; }

        const float ShiftPause = .7f; // between two gear changes
        const float StarterRpm = 153;
        float sinceShift = 10, demand, flare;

        float Ratio(int gear) => (gear < 0 ? ReverseGear : Gears[gear - 1]) * FinalDrive;

        /// Revs the road asks for in a gear, whatever the wheels do at the moment.
        public float RoadRevs(int gear, float roadRpm) => gear == 0 ? 0 : roadRpm * Ratio(gear);

        /// Slowing torque on the driven axle.
        public float Drag(float throttle) => Braking * Ratio(Gear) * (1 - throttle);

        /// The moment it starts running: the revs jump up and settle.
        public void Catch() => flare = 1;

        /// Continues at speed when another player takes the wheel.
        public void Match(float roadRpm, float rpm)
        {
            Gear = 1;
            while (Gear < Gears.Length && roadRpm * Ratio(Gear) > Redline * .7f) Gear++;
            Rpm = rpm;
            demand = 0;
            sinceShift = 10;
        }

        /// roadRpm: wheel speed the car's motion asks for. wheelRpm: what the driven wheels really do.
        /// Returns torque on the driven axle, negative in reverse.
        public float Step(float throttle, bool reverse, EngineState state, float roadRpm, float wheelRpm, float dt)
        {
            bool running = state == EngineState.Running;
            sinceShift += dt;
            flare = Mathf.MoveTowards(flare, 0, dt * 1.4f);
            // Shifts follow the average pedal position, so tapping W does not hunt between gears.
            demand = Mathf.Lerp(demand, throttle, 1 - Mathf.Exp(-2 * dt));
            if (reverse != Gear < 0)
            {
                Gear = reverse ? -1 : 1;
                sinceShift = 0;
            }
            else if (Gear > 0 && sinceShift > ShiftPause)
            {
                float now = roadRpm * Ratio(Gear);
                int to = Gear;
                if (Gear < Gears.Length && now > Mathf.Lerp(1600, 2700, demand)) to++;
                else if (Gear > 1 && now < Mathf.Lerp(850, 1450, demand)) to--;
                if (to != Gear) { Gear = to; sinceShift = 0; }
            }

            float ratio = Ratio(Gear);
            bool shifting = sinceShift < ShiftSeconds * ShiftGap;
            // Below idle speed the clutch slips and lets the engine rev up a little.
            float wheels = (shifting ? roadRpm : wheelRpm) * ratio;
            float target = running ? Mathf.Max(wheels, Idle + flare * 600 + (shifting ? 0 : throttle * 730)) : state == EngineState.Cranking ? StarterRpm : 0;
            Rpm = Mathf.Lerp(Rpm, Mathf.Min(target, Redline * 1.06f), 1 - Mathf.Exp(-(running ? 14 : 3) * dt));

            if (!running || shifting) return 0;
            return throttle * Torque * Curve(wheels / Redline) * ratio * (Gear < 0 ? -1 : 1);
        }

        /// Share of the peak torque over the rev range: pulls from low down, best in the middle, cut at the redline.
        static float Curve(float x)
        {
            float pull = x < .55f ? Mathf.Lerp(.75f, 1, x / .55f) : Mathf.Lerp(1, .78f, (x - .55f) / .45f);
            return pull * Mathf.InverseLerp(1.05f, .97f, x);
        }
    }
}
