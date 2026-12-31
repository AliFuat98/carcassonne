using UnityEngine;
using UnityEngine.InputSystem;

namespace Yol
{
    /// Shakes the gamepad with what the local player feels in the car. Silent while playing with the keyboard.
    public class Rumble : MonoBehaviour
    {
        /// The two motors right now, 0..1: a heavy slow one and a light fast one.
        public static float Heavy { get; private set; }
        public static float Fine { get; private set; }

        float sentHeavy, sentFine;

        void Update()
        {
            Heavy = Fine = 0;
            var me = Player.Local;
            if (GameInput.Playing && GameInput.UsingPad && me && me.Ride && !me.Down) Feel(me);
            var pad = Gamepad.current;
            if (pad == null || Mathf.Abs(Heavy - sentHeavy) < .01f && Mathf.Abs(Fine - sentFine) < .01f) return;
            pad.SetMotorSpeeds(sentHeavy = Heavy, sentFine = Fine);
        }

        static void Feel(Player me)
        {
            var fx = me.Ride.Effects;
            bool driving = me.SeatIndex == 0;
            // The driver has the car in their hands, passengers only get the knocks.
            float slide = driving ? fx.Slip : 0;
            float crank = me.Ride.Motor == EngineState.Cranking ? .22f : 0;
            Heavy = Mathf.Max(me.Feel.Trauma, fx.Kick * (driving ? .6f : .3f), slide * .22f, crank);
            Fine = Mathf.Max(me.Feel.Trauma * .7f, slide * .5f, crank * .6f);
            Heavy = Mathf.Clamp01(Heavy) * Options.Rumble;
            Fine = Mathf.Clamp01(Fine) * Options.Rumble;
        }

        void OnDisable() => Stop();
        void OnApplicationFocus(bool focus) { if (!focus) Stop(); }

        void Stop()
        {
            Gamepad.current?.SetMotorSpeeds(0, 0);
            sentHeavy = sentFine = 0;
        }
    }
}
