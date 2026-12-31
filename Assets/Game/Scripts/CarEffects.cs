using UnityEngine;

namespace Yol
{
    /// Engine and tyre sounds, dust behind the rear wheels. Every client makes its own from the synced car.
    [DefaultExecutionOrder(60)] // after the car has placed its wheels
    [RequireComponent(typeof(Car))]
    public class CarEffects : MonoBehaviour
    {
        [Header("Engine loops, low to high")]
        public AudioSource[] EngineLoops;
        [Tooltip("Rpm each loop was recorded at")]
        public float[] LoopRpm;
        public AudioLowPassFilter Muffler;
        [Range(0, 1)] public float EngineVolume = .4f;
        [Tooltip("How much of the rev range is heard: lower keeps full gas from whining")]
        [Range(.4f, 1)] public float RevRange = .7f;

        [Header("Tyres")]
        public AudioSource Roll, Skid;
        public AudioLowPassFilter RollTone;
        [Range(0, 1)] public float RollVolume = .3f, SkidVolume = .3f;

        [Header("Hits")]
        public AudioSource Hits;
        public AudioClip BumpClip, CrashClip, SplashClip;
        [Range(0, 1)] public float BumpVolume = .5f, CrashVolume = .9f, SplashVolume = .45f;

        [Header("Starting and stopping")]
        public AudioSource Starter;
        public AudioClip CoughClip;
        [Range(0, 1)] public float StarterVolume = .32f, CoughVolume = .4f;
        public Transform Exhaust;

        [Header("Dust and water")]
        public ParticleSystem Dust, Water;

        Car car;
        float load, slip, loose, revs;
        readonly float[] due = new float[2];
        readonly bool[] wet = new bool[Car.WheelCount];
        float climb, nextBump, nextSplash, nextCough;
        EngineState was;
        bool missed;

        /// 0..1 how much the rear tyres are sliding.
        public float Slip => slip;
        /// 0..1 the last thump of the suspension, fading quickly.
        public float Kick { get; private set; }
        /// How often the engine has coughed.
        public int Coughs { get; private set; }

        /// How often the suspension has thumped.
        public int Thumps { get; private set; }

        void Awake() => car = GetComponent<Car>();

        void Update()
        {
            float dt = Time.deltaTime, speed = Mathf.Abs(car.ForwardSpeed);
            load = Mathf.Lerp(load, car.Controls.y, 1 - Mathf.Exp(-4 * dt));

            bool onLeft = car.Touches(2, out var left), onRight = car.Touches(3, out var right), grounded = onLeft || onRight;
            float spin = Mathf.Abs(car.RearSpeed - car.ForwardSpeed), slide = Mathf.Abs(car.RearSlide);
            // Small slips are just tyres doing their work.
            float wanted = grounded ? Mathf.Clamp01(Mathf.InverseLerp(1.8f, 8, slide) + Mathf.InverseLerp(2.2f, 10, spin)) : 0;
            slip = Mathf.Lerp(slip, wanted, 1 - Mathf.Exp(-7 * dt));
            if (RoadPath.Instance) loose = Mathf.Lerp(loose, RoadPath.Instance.Looseness(transform.position), 1 - Mathf.Exp(-8 * dt));

            bool inside = Player.Local && Player.Local.Car == car;
            Ignition(dt);
            EngineSound(inside, dt);
            Roll.volume = grounded ? RollVolume * Mathf.Pow(Mathf.InverseLerp(.5f, 24, speed), .7f) : 0;
            Roll.pitch = Mathf.Lerp(.75f, 1.25f, speed / 28) * Mathf.Lerp(1, .85f, loose);
            RollTone.cutoffFrequency = Mathf.Lerp(inside ? 900 : 2000, inside ? 400 : 900, loose); // grass is softer still
            Skid.volume = SkidVolume * slip * Mathf.Lerp(1, .55f, loose);
            Skid.pitch = Mathf.Lerp(.85f, 1.15f, slip);

            Bumps(dt, speed);
            Puddles(speed);
            if (onLeft) Puff(0, left, speed, dt);
            if (onRight) Puff(1, right, speed, dt);
        }

        /// Starter, first puff, coughs, and the shudder when it stops.
        void Ignition(float dt)
        {
            var now = car.Motor;
            Starter.volume = Mathf.MoveTowards(Starter.volume, now == EngineState.Cranking ? StarterVolume : 0, dt * 5);
            Starter.pitch = Mathf.Lerp(.86f, 1, car.Damage.Engine);
            if (now != was)
            {
                var driver = car.IsSpawned ? car.Occupant(0) : null;
                if (now == EngineState.Cranking && driver) driver.Body.Reach(car.Key, 1);
                else if (now == EngineState.Running && was == EngineState.Cranking) Cough(.55f, 9);
                else if (now == EngineState.Off) Cough(car.Fuel <= 0 || Mathf.Abs(car.ForwardSpeed) > 1 ? 1 : .35f, 4);
                was = now;
            }
            bool miss = car.Missing;
            if (miss && !missed && Time.time > nextCough) Cough(Random.Range(.35f, .7f), 3);
            missed = miss;
        }

        void Cough(float strength, int puffs)
        {
            nextCough = Time.time + .35f;
            Coughs++;
            Hits.PlayOneShot(CoughClip, CoughVolume * strength);
            for (; puffs > 0; puffs--)
            {
                Color c = Palette.Tone(Palette.Taupe, Random.Range(0, 3));
                c.a = .55f;
                Dust.Emit(new ParticleSystem.EmitParams
                {
                    position = Exhaust.position + Random.insideUnitSphere * .05f,
                    velocity = car.Velocity * .4f - transform.forward * Random.Range(.6f, 2) + Vector3.up * Random.Range(.1f, .5f) + Random.insideUnitSphere * .2f,
                    startSize = Random.Range(.25f, .6f),
                    startLifetime = Random.Range(.6f, 1.5f),
                    startColor = c,
                    rotation = Random.Range(0, 360)
                }, 1);
            }
        }

        /// The suspension thumps when the ground kicks the car upwards.
        void Bumps(float dt, float speed)
        {
            Kick = Mathf.MoveTowards(Kick, 0, dt * 5);
            float up = Vector3.Dot(car.Velocity, transform.up), kick = up - climb;
            climb = Mathf.Lerp(climb, up, 1 - Mathf.Exp(-12 * dt));
            if (kick < .22f || speed < 2 || Time.time < nextBump) return;
            nextBump = Time.time + .18f;
            Thumps++;
            float strength = Mathf.InverseLerp(.22f, 1.2f, kick);
            Kick = Mathf.Max(Kick, .25f + .75f * strength);
            Hits.PlayOneShot(BumpClip, BumpVolume * Mathf.Lerp(.15f, 1, strength));
        }

        void Puddles(float speed)
        {
            if (!RoadPath.Instance) return;
            for (int i = 0; i < Car.WheelCount; i++)
            {
                bool now = car.Touches(i, out var at) && RoadPath.Instance.InPuddle(at);
                bool entered = now && !wet[i];
                wet[i] = now;
                if (!now || speed < 1.5f) continue;
                float strength = Mathf.InverseLerp(1.5f, 15, speed);
                if (entered && Time.time >= nextSplash)
                {
                    nextSplash = Time.time + .12f;
                    Hits.PlayOneShot(SplashClip, SplashVolume * Mathf.Lerp(.25f, 1, strength));
                }
                float side = i % 2 == 0 ? -1 : 1;
                for (int n = Mathf.CeilToInt((entered ? 26 : 110 * Time.deltaTime) * strength); n > 0; n--)
                    Water.Emit(new ParticleSystem.EmitParams
                    {
                        position = at + transform.right * (side * Random.Range(.05f, .3f)) + Vector3.up * .1f,
                        velocity = car.Velocity * Random.Range(.2f, .5f) + transform.right * (side * Random.Range(.8f, 3) * (.4f + strength)) + Vector3.up * (Random.Range(1, 3.2f) * (.4f + strength)),
                        startSize = Random.Range(.08f, .30f),
                        startLifetime = Random.Range(.4f, .8f),
                        startColor = Palette.Tone(Palette.Sage, Random.Range(1, 4))
                    }, 1);
            }
        }

        /// strength 0..1, on every client.
        public void Crash(float strength, Vector3 at)
        {
            Hits.PlayOneShot(CrashClip, CrashVolume * Mathf.Lerp(.2f, 1, strength));
            Puffs(at, Mathf.RoundToInt(Mathf.Lerp(4, 22, strength)), strength);
        }

        public void Puffs(Vector3 at, int count, float strength = .5f)
        {
            for (int n = count; n > 0; n--)
            {
                Color c = Palette.Tone(Palette.Sand, Random.value < .5f ? 1 : 2);
                c.a = .7f;
                Dust.Emit(new ParticleSystem.EmitParams
                {
                    position = at + Random.insideUnitSphere * .35f,
                    velocity = Random.insideUnitSphere * Mathf.Lerp(1, 3.5f, strength) + Vector3.up * .6f,
                    startSize = Random.Range(.5f, 1.2f),
                    startLifetime = Random.Range(.6f, 1.4f),
                    startColor = c,
                    rotation = Random.Range(0, 360)
                }, 1);
            }
        }

        void EngineSound(bool inside, float dt)
        {
            revs = Mathf.Lerp(revs, car.Rpm, 1 - Mathf.Exp(-9 * dt)); // a flywheel: no jumps at gear changes
            float idle = car.Engine.Idle, rpm = revs < idle ? revs : idle + (revs - idle) * RevRange;
            float volume = EngineVolume * Mathf.InverseLerp(150, 700, revs) * Mathf.Lerp(.55f, 1, load);
            for (int i = 0; i < EngineLoops.Length; i++)
            {
                // Neighbouring loops hand over at equal power.
                float w = 1;
                if (i > 0 && rpm < LoopRpm[i]) w = Mathf.InverseLerp(LoopRpm[i - 1], LoopRpm[i], rpm);
                else if (i < LoopRpm.Length - 1 && rpm > LoopRpm[i]) w = Mathf.InverseLerp(LoopRpm[i + 1], LoopRpm[i], rpm);
                EngineLoops[i].volume = volume * Mathf.Sin(w * Mathf.PI / 2);
                EngineLoops[i].pitch = Mathf.Clamp(rpm / LoopRpm[i], .3f, 2);
            }
            Muffler.cutoffFrequency = inside ? Mathf.Lerp(450, 900, load) : Mathf.Lerp(1100, 2400, load);
        }

        void Puff(int i, Vector3 at, float speed, float dt)
        {
            float rolling = Mathf.InverseLerp(4, 22, speed) * 34 * Mathf.Lerp(1, .12f, loose);
            due[i] += (rolling + slip * 42 * Mathf.Lerp(1, .6f, loose)) * dt;
            float side = i == 0 ? -1 : 1;
            for (; due[i] >= 1; due[i]--)
            {
                // Dust stays behind; a spinning wheel throws it back.
                Vector3 back = -transform.forward * Mathf.Clamp(car.RearSpeed - car.ForwardSpeed, 0, 5) * .35f;
                Color c = Random.value < loose
                    ? (Random.value < .5f ? Palette.Tone(Palette.Gold, 1) : Palette.Sand)
                    : Palette.Tone(Palette.Sand, Random.value < .5f ? 2 : 3);
                c.a = Mathf.Lerp(.5f, .75f, slip);
                Dust.Emit(new ParticleSystem.EmitParams
                {
                    position = at + transform.right * (side * Random.Range(0, .14f)) - transform.forward * .28f + Vector3.up * .15f,
                    velocity = back + car.Velocity * .08f + transform.right * (side * Random.Range(.1f, .7f)) + Vector3.up * Random.Range(.3f, .9f),
                    startSize = Random.Range(.8f, 1.5f) * Mathf.Lerp(1, 1.6f, Mathf.Max(slip, speed / 30)),
                    startLifetime = Random.Range(.9f, 2.1f),
                    startColor = c,
                    rotation = Random.Range(0, 360)
                }, 1);
            }
        }
    }
}
