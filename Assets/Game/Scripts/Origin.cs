using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Yol
{
    /// A point in the country that means the same on every computer and in every save, however far from the start it is.
    /// Everything that is sent or stored is one of these; only what is drawn and simulated uses Unity's own coordinates.
    [Serializable]
    public struct WorldPoint : INetworkSerializeByMemcpy, IEquatable<WorldPoint>
    {
        public double X, Z;
        public float Y;

        public static WorldPoint Of(Vector3 local) => new() { X = local.x + Origin.X, Y = local.y, Z = local.z + Origin.Z };
        public Vector3 Local => new((float)(X - Origin.X), Y, (float)(Z - Origin.Z));

        public bool Equals(WorldPoint o) => X == o.X && Y == o.Y && Z == o.Z;
    }

    /// Where Unity's 0, 0, 0 lies in the country. Far from it numbers get coarse and everything would tremble, so now and
    /// then the whole scene is moved back to the middle at once. Every computer does that for itself.
    public static class Origin
    {
        /// It moves by whole steps of this many metres, which the tiles of the ground's texture fit into.
        public const double Step = 400;
        /// Metres from the middle where it is time.
        public const float Far = 600;

        public static double X { get; private set; }
        public static double Z { get; private set; }
        /// How often it happened, for whoever keeps points in Unity's coordinates.
        public static int Moves { get; private set; }

        /// Everything has just been moved by this much. For points that scripts remember.
        public static event Action<Vector3> Moved;

        public static void Reset() => (X, Z) = (0, 0);

        /// Call it from FixedUpdate, before the physics step: then a moving body keeps its motion to the millimetre.
        public static void Follow(Vector3 eye)
        {
            if (Mathf.Abs(eye.x) < Far && Mathf.Abs(eye.z) < Far) return;
            double x = Math.Round(eye.x / Step) * Step, z = Math.Round(eye.z / Step) * Step;
            X += x;
            Z += z;
            var by = new Vector3((float)-x, 0, (float)-z);
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                var t = root.transform;
                if (!root.TryGetComponent(out Rigidbody body)) { t.position += by; continue; }
                // Otherwise it would glide across the whole distance within one physics step.
                var smooth = body.interpolation;
                body.interpolation = RigidbodyInterpolation.None;
                Vector3 to = body.position + by;
                Quaternion turn = body.rotation;
                t.SetPositionAndRotation(to, turn);
                body.position = to;
                body.rotation = turn;
                body.interpolation = smooth;
            }
            foreach (var puffs in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None)) Shift(puffs, by);
            Physics.SyncTransforms();
            Moves++;
            Moved?.Invoke(by);
        }

        static ParticleSystem.Particle[] some = new ParticleSystem.Particle[256];

        static void Shift(ParticleSystem puffs, Vector3 by)
        {
            if (puffs.main.simulationSpace != ParticleSystemSimulationSpace.World || puffs.particleCount == 0) return;
            if (some.Length < puffs.particleCount) some = new ParticleSystem.Particle[puffs.particleCount * 2];
            int n = puffs.GetParticles(some);
            for (int i = 0; i < n; i++) some[i].position += by;
            puffs.SetParticles(some, n);
        }
    }
}
