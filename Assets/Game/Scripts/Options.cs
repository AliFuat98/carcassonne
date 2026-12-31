using UnityEngine;

namespace Yol
{
    /// This player's own settings, remembered between games.
    public static class Options
    {
        static float volume = 1, motion = 1, rumble = 1;

        /// 0..1
        public static float Volume
        {
            get => volume;
            set { AudioListener.volume = volume = Mathf.Clamp01(value); PlayerPrefs.SetFloat("yol.volume", volume); }
        }

        /// How much the camera moves with the car, 0..1. Zero keeps it fixed to the seat.
        public static float Motion
        {
            get => motion;
            set { motion = Mathf.Clamp01(value); PlayerPrefs.SetFloat("yol.motion", motion); }
        }

        /// How hard the gamepad shakes, 0..1.
        public static float Rumble
        {
            get => rumble;
            set { rumble = Mathf.Clamp01(value); PlayerPrefs.SetFloat("yol.rumble", rumble); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Load()
        {
            AudioListener.volume = volume = PlayerPrefs.GetFloat("yol.volume", 1);
            motion = PlayerPrefs.GetFloat("yol.motion", 1);
            rumble = PlayerPrefs.GetFloat("yol.rumble", 1);
        }

#if DEVELOPMENT_BUILD
        /// Playtests run with everything on and leave the player's settings alone.
        public static void DevDefaults() => AudioListener.volume = volume = motion = rumble = 1;
#endif
    }
}
