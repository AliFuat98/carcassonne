using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// What is broken on the car. The server keeps the state, the driver's physics follows it, everyone sees it.
    /// Hits come from CarCrash; the driver's computer also reports hard knocks on the wheels.
    [RequireComponent(typeof(Car))]
    public class CarDamage : NetworkBehaviour
    {
        [Header("Crashes")]
        [Tooltip("Speed lost in a hit, m/s: from here things break, and from here it is as bad as it gets")]
        public Vector2 Hit = new(3, 14);
        [Tooltip("Share of the engine, of a tyre near the hit, and of the steering lost in the hardest crash")]
        public float EngineLoss = .5f, TyreLoss = 1.4f, PullGain = .8f;

        [Header("Knocks on a wheel")]
        [Tooltip("Force on the tyre, N: from here it wears, and from here it is as bad as it gets")]
        public Vector2 Knock = new(38000, 95000);
        public float KnockLoss = .2f;

        [Header("How it drives")]
        [Tooltip("Power left with a wrecked engine")]
        public float WeakestEngine = .56f;
        public float FlatGrip = .55f, FlatDrag = 1150;
        [Tooltip("Degrees the car steers by itself at worst")]
        public float PullDegrees = 3;

        [Header("Looks")]
        public ParticleSystem Smoke;
        public MeshFilter[] Panels;
        public AudioClip BurstClip;
        [Range(0, 1)] public float BurstVolume = .8f, FlapVolume = .22f;

        /// The engine smokes and stutters below this.
        public const float Smoking = .5f;
        public static readonly string[] WheelNames = { "Sol ön", "Sağ ön", "Sol arka", "Sağ arka" };

        /// Per wheel: 1 new, 0 flat, -1 not on the car.
        readonly NetworkVariable<Vector4> tyres = new(Vector4.one);
        readonly NetworkVariable<float> engine = new(1);
        /// -1..1, the side the bent steering pulls to.
        readonly NetworkVariable<float> pull = new();
        /// 0..1 crumpled front and back.
        readonly NetworkVariable<Vector2> dents = new();

        Car car;
        CarEffects effects;
        readonly float[] nextKnock = new float[Car.WheelCount];
        readonly float[] flapped = new float[Car.WheelCount];
        float smokeDue;
        Mesh[] smooth, bent;
        Matrix4x4[] toCar;

        public float Engine => engine.Value;
        public float Pull => pull.Value;
        public Vector2 Dents => dents.Value;
        /// All four, for saving; see Tyre and Mounted.
        public Vector4 Tyres => tyres.Value;
        public float Tyre(int i) => Mathf.Max(0, tyres.Value[i]);
        public bool Mounted(int i) => tyres.Value[i] >= 0;
        public bool Flat(int i) => Mounted(i) && tyres.Value[i] <= 0;
        /// There is something for the toolbox to do.
        public bool NeedsTools => engine.Value < .98f || Mathf.Abs(pull.Value) > .02f || dents.Value.sqrMagnitude > .001f;

        /// Share of the engine's power that is left.
        public float Power => Mathf.Lerp(WeakestEngine, 1, engine.Value);
        /// How often a sick engine misses a beat, see Car.Missing.
        public float Roughness => engine.Value < Smoking ? .30f + (Smoking - engine.Value) * .3f : 0;

        public float Grip(int i) => Flat(i) ? FlatGrip : 1;

        void Awake()
        {
            car = GetComponent<Car>();
            effects = GetComponent<CarEffects>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                // The car is a scene object: a second game must not start with the first one's wreck.
                tyres.Value = Vector4.one;
                engine.Value = 1;
                pull.Value = 0;
                dents.Value = Vector2.zero;
            }
            dents.OnValueChanged += Crumple;
            Crumple(default, dents.Value);
        }

        public override void OnNetworkDespawn() => dents.OnValueChanged -= Crumple;

        // --- server ---------------------------------------------------------------------------------------

        /// A crash that cost this much speed, at a point in the car's space.
        public void ServerHit(float lost, Vector3 at)
        {
            float bad = Mathf.InverseLerp(Hit.x, Hit.y, lost) * Skills.By(car.Driver, Skill.SteadyHands, Skills.HitLoss);
            if (bad <= 0) return;
            if (at.z > 1.8f)
            {
                float before = engine.Value;
                engine.Value = Mathf.Max(0, before - bad * EngineLoss);
                if (before >= Smoking && engine.Value < Smoking) TellRpc("Motor ağır hasarlı. Tamir takımıyla kaputun başına geç.");
                float side = Mathf.Abs(at.x) > .25f ? Mathf.Sign(at.x) : Random.value < .5f ? -1 : 1;
                pull.Value = Mathf.Clamp(pull.Value + side * bad * PullGain, -1, 1);
                dents.Value = new Vector2(Mathf.Min(1, dents.Value.x + bad * .7f), dents.Value.y);
            }
            else if (at.z < -2.6f) dents.Value = new Vector2(dents.Value.x, Mathf.Min(1, dents.Value.y + bad * .7f));
            for (int i = 0; i < Car.WheelCount; i++)
            {
                Vector3 d = car.WheelRest(i) - at;
                d.y = 0;
                if (d.magnitude < 1.25f && bad > .25f) ServerWear(i, bad * TyreLoss * (1 - d.magnitude * .5f));
            }
        }

        void ServerWear(int i, float loss)
        {
            if (!Mounted(i) || Flat(i)) return;
            if (car.Aboard(Skill.ToughTyres)) loss *= Skills.TyreWear;
            var t = tyres.Value;
            t[i] = Mathf.Max(0, t[i] - loss);
            tyres.Value = t;
            if (t[i] <= 0) BurstRpc(i);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void KnockRpc(int i, float loss)
        {
            if (i >= 0 && i < Car.WheelCount) ServerWear(i, Mathf.Clamp(loss, 0, KnockLoss));
        }

        /// Returns how good the tyre still was.
        public float ServerTakeWheel(int i)
        {
            var t = tyres.Value;
            float was = Mathf.Max(0, t[i]);
            t[i] = -1;
            tyres.Value = t;
            return was;
        }

        public void ServerFitWheel(int i, float health)
        {
            var t = tyres.Value;
            t[i] = Mathf.Clamp01(health);
            tyres.Value = t;
        }

        public void ServerRestore(float newEngine, float newPull, Vector2 newDents, Vector4 newTyres) => (engine.Value, pull.Value, dents.Value, tyres.Value) = (newEngine, newPull, newDents, newTyres);

        public void ServerRepair()
        {
            engine.Value = 1;
            pull.Value = 0;
            dents.Value = Vector2.zero;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hook, server only.
        public void DevWear(int wheel, float loss) => ServerWear(wheel, loss);
        /// Hardest knock so far and how many wore the tyres, on the driver's computer.
        public float DevHardest;
        public int DevKnocks;
#endif

        // --- the driver's computer ----------------------------------------------------------------------------

        void FixedUpdate()
        {
            if (!IsSpawned || !IsOwner || car.JackedWheel >= 0) return;
            for (int i = 0; i < Car.WheelCount; i++)
            {
                if (!car.Wheels[i].GetGroundHit(out var hit)) continue;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (car.Velocity.sqrMagnitude > 4) DevHardest = Mathf.Max(DevHardest, hit.force);
#endif
                if (hit.force < Knock.x || Time.time < nextKnock[i] || car.Velocity.sqrMagnitude < 9) continue;
                nextKnock[i] = Time.time + .35f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                DevKnocks++;
#endif
                KnockRpc(i, Mathf.Lerp(.02f, 1, Mathf.InverseLerp(Knock.x, Knock.y, hit.force)) * KnockLoss);
            }
        }

        // --- everyone ----------------------------------------------------------------------------------------------

        [Rpc(SendTo.Everyone)]
        void BurstRpc(int i)
        {
            effects.Hits.PlayOneShot(BurstClip, BurstVolume);
            effects.Puffs(transform.TransformPoint(car.WheelRest(i)), 9);
            var me = Player.Local;
            if (!me || me.Ride != car) return;
            me.Feel.Hit(.3f);
            Hud.Notify($"{WheelNames[i]} lastik patladı! Durun, dolaptaki krikoyla yedeği takın.");
        }

        [Rpc(SendTo.Everyone)]
        void TellRpc(string text)
        {
            if (Player.Local && Player.Local.Ride == car) Hud.Notify(text);
        }

        void Update()
        {
            if (!IsSpawned) return;
            // A flat tyre slaps the ground once a turn.
            float turn = Mathf.Abs(car.ForwardSpeed) * Time.deltaTime / 2.4f;
            for (int i = 0; i < Car.WheelCount; i++)
            {
                if (!Flat(i) || !car.Touches(i, out _)) continue;
                flapped[i] += turn;
                if (flapped[i] < 1) continue;
                flapped[i] = 0;
                effects.Hits.PlayOneShot(effects.BumpClip, FlapVolume);
            }
            if (engine.Value >= Smoking || car.Rpm < 135) return;
            float sick = 1 - engine.Value / Smoking;
            smokeDue += Mathf.Lerp(5, 24, sick) * Time.deltaTime;
            for (; smokeDue >= 1; smokeDue--)
            {
                Color c = Palette.Tone(Random.value < sick ? Palette.Taupe : Palette.Stone, Random.value < .5f ? 0 : 1);
                c.a = Mathf.Lerp(.5f, .9f, sick);
                Smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = transform.TransformPoint(new Vector3(Random.Range(-.4f, .4f), 1.6f, Random.Range(2.0f, 3.0f))),
                    velocity = car.Velocity * .25f + Vector3.up * Random.Range(.8f, 1.5f) + Random.insideUnitSphere * .25f,
                    startSize = Random.Range(.7f, 1.4f),
                    startLifetime = Random.Range(1, 2.2f),
                    startColor = c,
                    rotation = Random.Range(0, 360)
                }, 1);
            }
        }

        /// Pushes the ends of the body in. The shape follows from the two numbers alone, so late joiners see the same.
        void Crumple(Vector2 _, Vector2 now)
        {
            if (smooth == null)
            {
                if (now == Vector2.zero) return;
                int n = Panels.Length;
                (smooth, bent, toCar) = (new Mesh[n], new Mesh[n], new Matrix4x4[n]);
                for (int i = 0; i < n; i++)
                {
                    smooth[i] = Panels[i].sharedMesh;
                    bent[i] = Instantiate(smooth[i]);
                    toCar[i] = Matrix4x4.Translate(car.PanelRest(Panels[i].transform));
                    Panels[i].sharedMesh = bent[i];
                }
            }
            for (int i = 0; i < smooth.Length; i++)
            {
                var v = smooth[i].vertices;
                var back = toCar[i].inverse;
                for (int k = 0; k < v.Length; k++) v[k] = back.MultiplyPoint3x4(Dent(toCar[i].MultiplyPoint3x4(v[k]), now));
                bent[i].vertices = v;
                bent[i].RecalculateBounds();
            }
        }

        static Vector3 Dent(Vector3 p, Vector2 amount)
        {
            float end = Mathf.Sign(p.z), much = p.z > 0 ? amount.x : amount.y;
            float k = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(p.z > 0 ? 2.3f : 3.0f, 3.5f, Mathf.Abs(p.z))) * much;
            if (k <= 0) return p;
            float lump = Mathf.PerlinNoise(p.x * 1.6f + 5.3f, p.y * 2.1f + 1.7f);
            float top = Mathf.InverseLerp(1.1f, 1.55f, p.y); // the bonnet folds up a little in the middle
            float y = (Mathf.PerlinNoise(p.x * 2.3f + 9.1f, 4.2f) - .6f) * .30f + top * .10f * Mathf.Cos(Mathf.Clamp(p.x * 1.9f, -1.5f, 1.5f));
            return p + new Vector3(-p.x * .07f * k, y * k, -end * k * (.03f + .40f * lump));
        }

        public override void OnDestroy()
        {
            if (bent != null) foreach (var m in bent) Destroy(m);
            base.OnDestroy();
        }
    }
}
