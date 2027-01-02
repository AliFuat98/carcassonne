using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// The truck. The server decides doors and who owns the car; whoever sits in the
    /// driver's seat owns the NetworkObject and simulates the physics locally, so steering has no lag.
    [DefaultExecutionOrder(50)]
    [RequireComponent(typeof(CarSync))]
    public class Car : NetworkBehaviour
    {
        public const int Seats = 2, WheelCount = 4;
        /// Place index of everyone standing on the bed.
        public const int BedPlace = Seats;

        [Header("Parts (seats: 0 driver, 1 passenger; wheels: front left, front right, rear left, rear right)")]
        public Transform[] Doors;
        public Transform[] SeatAnchors;
        public Transform[] HandlesOutside;
        public Transform[] HandlesInside;
        public Transform[] WheelMeshes;
        public WheelCollider[] Wheels;
        public Collider[] BodyColliders;
        public Transform SteeringWheel, PedalGas, PedalBrake, PedalClutch;
        /// The clutch pedal itself, hanging from its pivot; PedalClutch is the place on it for the foot.
        public Transform ClutchArm;
        /// On the dash: speed, revs and fuel, and lamps for a nearly empty tank and for whatever stands open.
        public Transform Needle, NeedleRpm, NeedleFuel;
        public GameObject LampFuel, LampGate, LampHatch;
        public GameObject[] LampDoors;
        public Transform FuelCap;
        /// The lid of the tool locker under the bed, and the board at the back of the bed.
        public Transform Hatch, HatchHandle, Gate, GateHandle;
        /// The ignition key, turning about its own x axis.
        public Transform Key;
        /// Goes to the other side at every gear change, forward or back, with the driver's hand on its knob.
        public Transform GearLever, GearKnob;
        /// Brake drums, seen while a wheel is off.
        public GameObject[] Hubs;
        /// Places for spare wheels and in the tool locker, see TrunkSlot.
        public Transform[] TrunkSlots;
        public Vector3 SteeringAxis = Vector3.back;

        [Header("Feel")]
        public Engine Engine = new();
        public float BrakeTorque = 2050;
        [Tooltip("Full pedal travels per second")]
        public float GasRate = 1.8f, BrakeRate = 2.6f;
        public float SteerAngleSlow = 40, SteerAngleFast = 7;
        public float AntiRoll = 24000;
        public float DoorAngle = 62, HatchAngle = -92, GateAngle = 172;
        [Tooltip("How far the jack lifts its corner")]
        public float JackLift = .13f;

        [Header("Grip (x packed dirt, y grass)")]
        public Vector2 GripFront = new(1.00f, .70f);
        public Vector2 GripRear = new(1.08f, .75f);
        public Vector2 GripForward = new(1.25f, .80f);
        [Tooltip("Rolling resistance per wheel, Nm")]
        public Vector2 Rolling = new(40, 330);
        [Tooltip("How much sideways grip full power takes from the rear wheels")]
        public float PowerSlide = .55f;

        [Header("Help in a slide")]
        [Tooltip("Share of the slide angle the front wheels follow by themselves")]
        public float CounterSteer = .5f;
        [Tooltip("Nm per rad/s against a growing slide")]
        public float SpinDamping = 26000;
        [Tooltip("m/s where the help starts to fade and where it is weakest")]
        public Vector2 HelpFades = new(18, 27);

        [Header("Starting")]
        [Tooltip("Seconds on the starter with a healthy and with a wrecked engine")]
        public Vector2 CrankSeconds = new(.9f, 2.6f);
        [Tooltip("How hard the engine rocks the car while it starts, coughs and stops, Nm")]
        public float Shudder = 9000;
        [Tooltip("Speed lost in a crash, m/s, that kills the engine")]
        public float StallsAt = 8;

        [Header("Fuel (litres)")]
        public float Tank = 60;
        public float StartFuel = 35;
        public float LitresPerKm = 5, LitresPerMinuteOfGas = .6f, LitresPerMinuteIdle = .1f;
        [Tooltip("The engine coughs from here on down")]
        public float LastLitres = 1.5f;

        readonly NetworkVariable<byte> doorBits = new();
        readonly NetworkVariable<float> fuel = new();
        float exactFuel;
        public float Fuel => fuel.Value;

        Rigidbody body;
        Vector2 input;
        bool handbrake, reverse;
        float steer, shownSteer, ownRearSpeed;
        EngineState motor;
        float cranked, shudder, keyPose;
        bool gasHeld = true, missed;
        Quaternion keyRest, leverRest, clutchRest;
        const int HatchBit = 1 << Seats, GateBit = 2 << Seats;
        const float WheelRadius = .44f, FlatRadius = .35f, Hang = .05f; // a lifted wheel hangs this much lower
        readonly float[] spin = new float[WheelCount];
        readonly bool[] onGround = new bool[WheelCount];
        readonly Vector3[] contact = new Vector3[WheelCount];
        float[] doorPose = new float[Seats];
        float hatchPose, gatePose;
        Quaternion hatchRest, gateRest;
        int jacked = -1, jackedFrame = -1;
        Quaternion[] doorRest = new Quaternion[Seats], wheelRest = new Quaternion[WheelCount];
        Vector3[] wheelRestPos = new Vector3[WheelCount];
        Quaternion steeringRest, needleRest, rpmRest, fuelRest;
        float shownFuel, dialRise;
        /// What the rev needle shows: the speed of the truck in this gear. A wheel that leaves the ground in a bump
        /// races for a moment, and with it the engine; the needle stays calm.
        public float DialRevs { get; private set; }
        CarSync sync;
        static int groundMask;

        public CarDamage Damage { get; private set; }
        public CarLoad Load { get; private set; }
        public CarEffects Effects { get; private set; }
        public CarCargo Cargo { get; private set; }
        public Trade Trade { get; private set; }
        /// Everything on this car the crosshair can hit.
        public Interactable[] Spots { get; private set; }

        public Vector3 Velocity => body.isKinematic ? sync.Velocity : body.linearVelocity;
        public float ForwardSpeed => Vector3.Dot(Velocity, transform.forward);
        bool Simulating => !IsSpawned || IsOwner;
        /// x steer -1..1 (a little more while countersteering), y throttle 0..1, z brake 0..1.
        /// Drives the steering wheel and feet on every client.
        public Vector3 Controls => Simulating ? new Vector3(shownSteer, Throttle, Brake) : sync.Controls;
        public float Rpm => Simulating ? Engine.Rpm : sync.Rpm;
        public int Gear => Simulating ? Engine.Gear : sync.Gear;
        public EngineState Motor => Simulating ? motor : sync.Motor;

        /// The engine skips a beat right now: almost no fuel left, or badly damaged. Everyone reads this from the
        /// shared clock, so the jerk and the cough come together.
        public bool Missing
        {
            get
            {
                if (!IsSpawned || Motor != EngineState.Running) return false;
                float rough = Damage.Roughness;
                if (rough > 0 && Aboard(Skill.EngineEar)) rough = 0;
                if (Fuel < LastLitres) rough = Mathf.Max(rough, Mathf.Lerp(.48f, .34f, Fuel / LastLitres));
                return rough > 0 && Mathf.PerlinNoise((float)(NetworkManager.ServerTime.Time % 4096) * 2.6f, 3) < rough;
            }
        }

        /// Speed of the rear tyres' tread: above ForwardSpeed in a wheelspin, 0 with the handbrake on.
        public float RearSpeed => Simulating ? ownRearSpeed : sync.RearSpeed;
        /// Sideways speed of the rear axle.
        public float RearSlide => Vector3.Dot(Velocity, transform.right) + Vector3.Dot(Spin, transform.up) * wheelRestPos[2].z;
        public Vector3 Spin => body.isKinematic ? sync.Spin : body.angularVelocity;
        public float SteeringWheelAngle { get; private set; }
        /// Degrees the steering wheel turns to each side, at speed and while parking. No more than arms can follow without
        /// blocking the view, for the hands never let go of it.
        const float WheelTurnFast = 28, WheelTurn = 46;
        float smoothSteer;
        /// 0 the driver's right hand is on the steering wheel, 1 on the gear knob.
        public float ShiftHand { get; private set; }
        /// Degrees the gear lever is away from its rest, forward is positive.
        public float LeverAngle { get; private set; }
        const float ReachKnob = .2f, MoveLever = .2f, LeaveKnob = .26f, LeverSwing = 11; // seconds, degrees
        /// 0 the driver's left foot rests on the floor, 1 it holds the clutch down. On the way there it first finds the pedal.
        public float Clutch { get; private set; }
        /// How far the pedal is down, 0..1.
        public float ClutchDown => Mathf.InverseLerp(FootFinds, 1, Clutch);
        public const float FootFinds = .4f;
        const float StepOnClutch = .17f, LetClutchUp = .38f, ClutchSwing = -22; // seconds, degrees
        int shownGear;
        float stroke = 1; // of the lever, from one side to the other
        int leverSide = -1;
        float gasFor;
        bool slowed;

        float Throttle { get; set; }
        float Brake { get; set; }

        /// Where a wheel touches the ground, as this client sees it.
        public bool Touches(int wheel, out Vector3 point)
        {
            point = contact[wheel];
            return onGround[wheel];
        }

        public bool IsDoorOpen(int i) => (doorBits.Value & (1 << i)) != 0;
        public bool TrunkOpen => (doorBits.Value & HatchBit) != 0;
        public bool GateOpen => (doorBits.Value & GateBit) != 0;

        /// The jack under this car, if any. Its Index is the wheel it lifts.
        public Item Jack
        {
            get
            {
                foreach (var it in Item.All)
                    if (it.Place.Where == ItemWhere.UnderCar && it.Place.Holder == NetworkObjectId) return it;
                return null;
            }
        }

        public int JackedWheel
        {
            get
            {
                if (jackedFrame == Time.frameCount) return jacked;
                jackedFrame = Time.frameCount;
                var jack = IsSpawned ? Jack : null;
                return jacked = jack ? jack.Place.Index : -1;
            }
        }

        /// Where a wheel sits on a level parked car, in the car's space.
        public Vector3 WheelRest(int i) => wheelRestPos[i];
        /// Under the axle beside a wheel, where the jack goes.
        public Vector3 JackPoint(int wheel) => transform.TransformPoint(new Vector3(Mathf.Sign(wheelRestPos[wheel].x) * .62f, .47f, wheelRestPos[wheel].z + (wheel < 2 ? -.62f : .62f)));
        /// Same for a body panel, doors shut.
        public Vector3 PanelRest(Transform panel) => panel == Gate ? Gate.localPosition : Vector3.zero;

        // --- luggage: 0-1 spare wheels behind the cab, 2-3 jerrycans in the locker, the rest there for small things ---

        public static bool Fits(ItemKind kind, int slot) => kind switch
        {
            ItemKind.Wheel => slot < 2,
            ItemKind.Jerrycan => slot is 2 or 3,
            ItemKind.Bag => false,
            _ => slot > 3
        };

        /// -1 when there is no room for it.
        public int FreeTrunkSlot(ItemKind kind)
        {
            for (int i = 0; i < TrunkSlots.Length; i++)
                if (Fits(kind, i) && !Item.At(ItemWhere.OnCar, NetworkObjectId, i)) return i;
            return -1;
        }

        public Transform TrunkSlot(int i) => TrunkSlots[i];
        /// Things in the locker are out of reach while it is shut; the spare wheels never are.
        public bool InReach(int slot) => slot < 2 || TrunkOpen;

        public Player Occupant(int seat)
        {
            foreach (var p in Player.All)
                if (p.IsIn(this, seat)) return p;
            return null;
        }

        Player driver;
        int driverFrame = -1;

        /// Whoever sits behind the wheel.
        public Player Driver
        {
            get
            {
                if (driverFrame != Time.frameCount) (driverFrame, driver) = (Time.frameCount, IsSpawned ? Occupant(0) : null);
                return driver;
            }
        }

        /// Somebody in the cab or on the bed can do this.
        public bool Aboard(Skill s)
        {
            foreach (var p in Player.All)
                if (p.Ride == this && p.Skills.Has(s)) return true;
            return false;
        }

        void Awake()
        {
            groundMask = LayerMask.GetMask("Default");
            body = GetComponent<Rigidbody>();
            sync = GetComponent<CarSync>();
            Damage = GetComponent<CarDamage>();
            Effects = GetComponent<CarEffects>();
            Load = GetComponent<CarLoad>();
            Cargo = GetComponent<CarCargo>();
            Trade = GetComponent<Trade>();
            keyRest = Key.localRotation;
            leverRest = GearLever.localRotation;
            clutchRest = ClutchArm.localRotation;
            Spots = GetComponentsInChildren<Interactable>(true);
            hatchRest = Hatch.localRotation;
            gateRest = Gate.localRotation;
            // Fixed values: swinging door triggers must not shift the balance.
            body.automaticCenterOfMass = false;
            body.centerOfMass = new Vector3(0, .66f, .45f);
            body.automaticInertiaTensor = false;
            body.inertiaTensor = new Vector3(10500, 11500, 2300);
            body.inertiaTensorRotation = Quaternion.identity;
            body.isKinematic = true;
            Load.Begin();
            for (int i = 0; i < Seats; i++) doorRest[i] = Doors[i].localRotation;
            for (int i = 0; i < WheelCount; i++)
            {
                wheelRest[i] = WheelMeshes[i].localRotation;
                wheelRestPos[i] = WheelMeshes[i].localPosition;
                Wheels[i].ConfigureVehicleSubsteps(6, 12, 15);
            }
            steeringRest = SteeringWheel.localRotation;
            needleRest = Needle.localRotation;
            rpmRest = NeedleRpm.localRotation;
            fuelRest = NeedleFuel.localRotation;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                fuel.Value = exactFuel = StartFuel;
                doorBits.Value = 0;
            }
            ApplyAuthority();
        }

        protected override void OnOwnershipChanged(ulong previous, ulong current) => ApplyAuthority();

        void ApplyAuthority()
        {
            bool simulate = IsOwner;
            if (simulate != body.isKinematic) return;
            body.isKinematic = !simulate;
            body.interpolation = simulate ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            input = Vector2.zero;
            motor = EngineState.Off;
            gasHeld = true;
            if (!simulate) return;
            reverse = false;
            Engine.Match(RoadRpm(sync.Velocity.magnitude), sync.Rpm);
            // Keep rolling when the driver changes at speed.
            body.linearVelocity = sync.Velocity;
            body.angularVelocity = sync.Spin;
        }

        // --- server --------------------------------------------------------------------

        public void ServerToggleDoor(int i) => doorBits.Value ^= (byte)(1 << i);
        public void ServerToggleTrunk() => doorBits.Value ^= HatchBit;
        public void ServerToggleGate() => doorBits.Value ^= GateBit;

        public void ServerSetDriver(ulong clientId)
        {
            if (OwnerClientId != clientId) NetworkObject.ChangeOwnership(clientId);
        }

        public void ServerSetFuel(float litres) => fuel.Value = exactFuel = Mathf.Clamp(litres, 0, Tank);

        /// Takes what fits in the tank and returns how much that was.
        public float ServerRefuel(float litres)
        {
            litres = Mathf.Min(litres, Tank - exactFuel);
            fuel.Value = exactFuel += litres;
            return litres;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer || exactFuel <= 0 || Motor != EngineState.Running) return;
            exactFuel = Mathf.Max(0, exactFuel - Time.deltaTime * (Mathf.Abs(ForwardSpeed) / 1000 * LitresPerKm + (Controls.y * LitresPerMinuteOfGas + LitresPerMinuteIdle) / 60) * Skills.By(Driver, Skill.Thrifty, Skills.FuelUse));
            if (exactFuel <= 0 || fuel.Value - exactFuel > .05f) fuel.Value = exactFuel;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hook: driven by the test, with nobody at the wheel.
        public bool DevDriven;

        /// Playtest hook, server only.
        public void DevFuel(float litres) => ServerSetFuel(litres);
#endif

        // --- driving (owner) -------------------------------------------------------------

        public void Drive(Vector2 move, bool brake, bool key = false)
        {
            input = move;
            handbrake = brake;
            // Stepping on the gas starts the engine too, so nobody gets stuck looking for the key.
            bool gas = Mathf.Abs(move.y) > .1f, stepped = gas && !gasHeld && (move.y > 0 || Mathf.Abs(ForwardSpeed) < 1);
            gasHeld = gas;
            if (motor == EngineState.Off && (key || stepped))
            {
                motor = EngineState.Cranking;
                cranked = 0;
            }
            else if (motor == EngineState.Running && key) Stall();
        }

        /// The engine stops: key, crash or empty tank. On the driver's computer.
        public void Stall()
        {
            if (!Simulating || motor != EngineState.Running) return;
            motor = EngineState.Off;
            shudder = 1;
        }

        void Ignite(bool driven, float dt)
        {
            if (!driven)
            {
                Stall();
                motor = EngineState.Off;
                gasHeld = true;
            }
            else if (motor == EngineState.Cranking)
            {
                shudder = .8f;
                cranked += dt;
                if (cranked >= Mathf.Lerp(CrankSeconds.y, CrankSeconds.x, Damage.Engine))
                {
                    motor = Fuel > 0 ? EngineState.Running : EngineState.Off;
                    shudder = 1;
                    if (Fuel > 0) Engine.Catch();
                }
            }
            else if (Fuel <= 0) Stall();

            bool miss = Missing;
            if (miss && !missed) shudder = Mathf.Max(shudder, .7f);
            missed = miss;
            if (shudder <= 0) return;
            body.AddTorque(transform.forward * (Shudder * shudder * Mathf.Sin(Time.fixedTime * 6.5f * 2 * Mathf.PI)));
            shudder = Mathf.MoveTowards(shudder, 0, dt * 2);
        }

        public void Recover()
        {
            if (body.linearVelocity.magnitude > 3 || JackedWheel >= 0) return;
            body.position += Vector3.up * 1.4f;
            body.rotation = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsOwner) return;
            Land.Instance.Hold(transform.position);
            bool driven = Occupant(0);
#if DEVELOPMENT_BUILD
            driven |= DevDriven;
#endif
            if (!driven) { input = Vector2.zero; handbrake = true; }

            float dt = Time.fixedDeltaTime;
            Ignite(driven, dt);
            float speed = ForwardSpeed;
            float gas = input.y;
            if (gas < 0 && speed < 1) reverse = true;
            else if (gas > 0 && speed > -1 || gas == 0 && speed > 1) reverse = false;
            bool braking = gas < 0 && !reverse || gas > 0 && reverse;
            bool running = motor == EngineState.Running, lifted = JackedWheel >= 0;
            Throttle = Pedal(Throttle, braking || !running ? 0 : Mathf.Abs(gas), GasRate, dt);
            Brake = Pedal(Brake, braking ? Mathf.Abs(gas) : 0, BrakeRate, dt);

            float wheelRpm = (Mathf.Abs(Wheels[2].rpm) + Mathf.Abs(Wheels[3].rpm)) / 2;
            Engine.ShiftGap = Skills.By(Driver, Skill.QuickShift, Skills.ShiftGap);
            // A sick engine is weak at speed, but at a crawl it still gets a full truck up every hill.
            float sick = Mathf.Lerp(1, Damage.Power * (missed ? .3f : 1), Mathf.InverseLerp(1, 5, Mathf.Abs(speed)));
            float torque = Skills.By(Driver, Skill.HeavyFoot, Skills.Torque) * Engine.Step(Throttle, reverse, motor, RoadRpm(Mathf.Abs(speed)), wheelRpm, dt) / 2 * sick;
            if (lifted) torque = 0;
            float engineDrag = Engine.Drag(Throttle) / 2, loaded = Load.Grip;

            float help = 1 - .75f * Mathf.InverseLerp(HelpFades.x, HelpFades.y, Mathf.Abs(speed));
            float slide = SlideAngle();
            ResistSpin(slide, help);
            Steer(speed, slide, help, dt);

            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                var w = Wheels[i];
                bool grounded = w.GetGroundHit(out var hit);
                float loose = grounded && RoadPath.Instance ? RoadPath.Instance.Looseness(hit.point) : 0;
                float forward = Mathf.Lerp(GripForward.x, GripForward.y, loose) * Damage.Grip(i) * loaded;
                w.radius = Mathf.MoveTowards(w.radius, i == JackedWheel ? WheelRadius + JackLift : Damage.Flat(i) ? FlatRadius : WheelRadius, dt * .12f);

                // Any brakeTorque at all locks a WheelCollider, so it only holds the car still. Slowing down is
                // torque against the motion, and the brakes stop short of what the tyre can take.
                float grip = grounded ? hit.force * forward * w.radius : 0;
                float slow = Mathf.Min(Brake * BrakeTorque * (front ? 1 : .7f), grip * .85f)
                    + Mathf.Lerp(Rolling.x, Rolling.y, loose) + (Damage.Flat(i) ? Damage.FlatDrag : 0) + (front ? 0 : engineDrag);
                bool locked = handbrake && (!front || !driven) || lifted;
                w.motorTorque = locked ? 0 : (front ? 0 : torque) - slow * Mathf.Clamp(speed * 2, -1, 1);
                w.brakeTorque = locked || Throttle == 0 && Mathf.Abs(speed) < .3f ? BrakeTorque * 2 : 0;

                float side = Mathf.Lerp(front ? GripFront.x : GripRear.x, front ? GripFront.y : GripRear.y, loose) * Damage.Grip(i) * loaded;
                if (!front && driven)
                {
                    float used = grounded ? Mathf.Clamp01(Mathf.Abs(torque) / Mathf.Max(1, grip)) : 0;
                    side *= handbrake ? .55f : 1 - PowerSlide * used;
                }
                SetGrip(w, forward, side);
            }
            ownRearSpeed = (Wheels[2].rpm * Wheels[2].radius + Wheels[3].rpm * Wheels[3].radius) / 2 * Mathf.PI / 30;
            // What the wheels touched in the last step still lies where the world was before it moved.
            if (moves == Origin.Moves)
            {
                StabiliseAxle(0, 1);
                StabiliseAxle(2, 3);
            }
            moves = Origin.Moves;
        }

        int moves;

        float RoadRpm(float speed) => speed / WheelRadius * 30 / Mathf.PI;

        /// A key is all or nothing, a foot is not. Letting go is quicker than pressing.
        static float Pedal(float now, float wanted, float rate, float dt) => Mathf.MoveTowards(now, wanted, (wanted > now ? rate : 6) * dt);

        /// Degrees between where the car points and where it goes, positive when it slides to its right.
        float SlideAngle()
        {
            Vector3 v = transform.InverseTransformDirection(body.linearVelocity);
            return v.z > 3 ? Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg : 0;
        }

        void ResistSpin(float slide, float help)
        {
            float yaw = Vector3.Dot(body.angularVelocity, transform.up);
            if (handbrake || yaw * slide >= 0) return;
            body.AddTorque(transform.up * (-yaw * SpinDamping * help * Mathf.InverseLerp(6, 22, Mathf.Abs(slide))));
        }

        void Steer(float speed, float slide, float help, float dt)
        {
            float rate = Mathf.Abs(input.x) > .05f ? 2.2f : 3.6f;
            steer = Mathf.MoveTowards(steer, input.x, rate * dt);
            float max = MaxSteer(speed);
            float counter = Mathf.Sign(slide) * Mathf.Max(0, Mathf.Abs(slide) - 4) * CounterSteer * help * (handbrake ? .3f : 1);
            shownSteer = Mathf.Clamp(steer + counter / max, -1.25f, 1.25f);
            // Bent steering pulls to one side as soon as the car rolls.
            float bent = Damage.Pull * Damage.PullDegrees * Mathf.Clamp(speed / 4, -1, 1);
            Wheels[0].steerAngle = Wheels[1].steerAngle = shownSteer * max + bent;
        }

        float MaxSteer(float speed) => Mathf.Lerp(SteerAngleSlow, SteerAngleFast, Mathf.InverseLerp(2, 26, Mathf.Abs(speed)));

        static void SetGrip(WheelCollider w, float forward, float side)
        {
            var f = w.forwardFriction;
            f.stiffness = forward;
            w.forwardFriction = f;
            var s = w.sidewaysFriction;
            s.stiffness = side;
            w.sidewaysFriction = s;
        }

        void StabiliseAxle(int l, int r)
        {
            float a = Travel(l, out bool gl), b = Travel(r, out bool gr);
            float force = (a - b) * AntiRoll;
            if (gl) body.AddForceAtPosition(transform.up * -force, Wheels[l].transform.position);
            if (gr) body.AddForceAtPosition(transform.up * force, Wheels[r].transform.position);
        }

        float Travel(int i, out bool grounded)
        {
            var w = Wheels[i];
            grounded = w.GetGroundHit(out var hit);
            // Just after the truck was put somewhere else the touched point is far away.
            return grounded ? Mathf.Clamp01((-w.transform.InverseTransformPoint(hit.point).y - w.radius) / w.suspensionDistance) : 1;
        }

        // --- visuals (everyone) -------------------------------------------------------------

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            Vector3 ctl = Controls;
            float speed = ForwardSpeed;

            for (int i = 0; i < Seats; i++)
            {
                doorPose[i] = Mathf.MoveTowards(doorPose[i], IsSpawned && IsDoorOpen(i) ? 1 : 0, dt * 2.6f);
                float a = Mathf.SmoothStep(0, 1, doorPose[i]) * DoorAngle * (i % 2 == 0 ? 1 : -1);
                Doors[i].localRotation = Quaternion.Euler(0, a, 0) * doorRest[i];
            }

            hatchPose = Mathf.MoveTowards(hatchPose, IsSpawned && TrunkOpen ? 1 : 0, dt * 1.9f);
            Hatch.localRotation = Quaternion.Euler(0, 0, Mathf.SmoothStep(0, 1, hatchPose) * HatchAngle) * hatchRest;
            gatePose = Mathf.MoveTowards(gatePose, IsSpawned && GateOpen ? 1 : 0, dt * 1.7f);
            Gate.localRotation = Quaternion.Euler(-gatePose * gatePose * GateAngle, 0, 0) * gateRest; // falls open

            float maxSteer = MaxSteer(speed);
            smoothSteer = Mathf.Lerp(smoothSteer, ctl.x, 1 - Mathf.Exp(-14 * dt));
            SteeringWheelAngle = Mathf.Clamp(smoothSteer, -1.1f, 1.1f) * Mathf.Lerp(WheelTurnFast, WheelTurn, Mathf.InverseLerp(SteerAngleFast, SteerAngleSlow, maxSteer));
            SteeringWheel.localRotation = Quaternion.AngleAxis(SteeringWheelAngle, SteeringAxis) * steeringRest;
            ShiftGear(dt);
            keyPose = Mathf.MoveTowards(keyPose, Motor == EngineState.Cranking ? 85 : Motor == EngineState.Running ? 50 : 0, dt * 260);
            Key.localRotation = Quaternion.Euler(keyPose, 0, 0) * keyRest;
            Dash(speed, dt);

            for (int i = 0; i < 4; i++)
            {
                bool inAir = i == JackedWheel, on = !IsSpawned || Damage.Mounted(i);
                if (WheelMeshes[i].gameObject.activeSelf != on) WheelMeshes[i].gameObject.SetActive(on);
                if (Hubs[i].activeSelf == on) Hubs[i].SetActive(!on);
                float r = IsSpawned && Damage.Flat(i) && !inAir ? FlatRadius : WheelRadius, drop = .3f + (inAir ? Hang : .10f);
                spin[i] = Mathf.Repeat(spin[i] + (i < 2 ? speed : RearSpeed) / r * Mathf.Rad2Deg * dt, 360);
                Vector3 top = transform.TransformPoint(wheelRestPos[i] + Vector3.up * .3f);
                onGround[i] = Physics.Raycast(top, -transform.up, out var hit, drop + r, groundMask, QueryTriggerInteraction.Ignore);
                if (onGround[i])
                {
                    contact[i] = hit.point;
                    drop = Mathf.Max(hit.distance - r, .3f - .10f);
                }
                WheelMeshes[i].localPosition = Vector3.Lerp(WheelMeshes[i].localPosition,
                    wheelRestPos[i] + Vector3.up * (.3f - drop), 1 - Mathf.Exp(-30 * dt));
                WheelMeshes[i].localRotation = Quaternion.Euler(0, i < 2 ? smoothSteer * maxSteer : 0, 0)
                    * Quaternion.Euler(spin[i], 0, 0) * wheelRest[i];
                Hubs[i].transform.SetLocalPositionAndRotation(WheelMeshes[i].localPosition, WheelMeshes[i].localRotation);
            }
        }

        /// Highest numbers on the dials, km/h and revs per minute.
        const float DialSpeed = 120, DialRpm = 6000;
        /// Share of the tank from which on the fuel lamp shines.
        public const float LowFuel = .15f;

        void Dash(float speed, float dt)
        {
            Needle.localRotation = Quaternion.Euler(0, 0, 135 - 270 * Mathf.Clamp01(Mathf.Abs(speed) * 3.6f / DialSpeed)) * needleRest;
            float road = Engine.RoadRevs(Gear, RoadRpm(Mathf.Abs(speed))), slip = Engine.Idle + 850; // below that the clutch slips
            float revs = Motor == EngineState.Running ? Mathf.Lerp(Mathf.Min(Rpm, slip), road, Mathf.InverseLerp(slip * .7f, slip, road)) : Rpm;
            DialRevs = Mathf.SmoothDamp(DialRevs, revs, ref dialRise, .15f, Mathf.Infinity, dt);
            NeedleRpm.localRotation = Quaternion.Euler(0, 0, 135 - 270 * Mathf.Clamp01(DialRevs / DialRpm)) * rpmRest;
            float full = IsSpawned ? Mathf.Clamp01(Fuel / Tank) : 0;
            shownFuel = Mathf.Lerp(shownFuel, full, 1 - Mathf.Exp(-3 * dt));
            NeedleFuel.localRotation = Quaternion.Euler(0, 0, 60 - 120 * shownFuel) * fuelRest;
            // It blinks once the engine starts to cough.
            Light(LampFuel, IsSpawned && full < LowFuel && (Fuel > LastLitres || Mathf.Repeat(Time.time, .8f) < .5f));
            for (int i = 0; i < Seats; i++) Light(LampDoors[i], IsSpawned && IsDoorOpen(i));
            Light(LampGate, IsSpawned && GateOpen);
            Light(LampHatch, IsSpawned && TrunkOpen);
        }

        static void Light(GameObject lamp, bool on)
        {
            if (lamp.activeSelf != on) lamp.SetActive(on);
        }

        /// A gear change to look at: the hand goes to the knob, throws the lever to the other side, where it stays, and returns.
        /// While the truck slows down it does so once, however many gears the box goes through.
        void ShiftGear(float dt)
        {
            int gear = Gear;
            // A dab at the gas, or the pedal still coming up, does not end the slowing down.
            gasFor = Controls.y > .2f ? gasFor + dt : 0;
            if (gasFor > .5f) slowed = false;
            if (gear != shownGear)
            {
                bool down = gear > 0 && gear < shownGear;
                if (shownGear != 0 && Motor == EngineState.Running && stroke >= 1 && !(down && slowed)) (stroke, leverSide) = (0, -leverSide);
                slowed |= down;
                shownGear = gear;
            }
            bool busy = stroke < 1;
            if (busy && ShiftHand >= 1) stroke = Mathf.Min(1, stroke + dt / MoveLever);
            ShiftHand = Mathf.MoveTowards(ShiftHand, busy ? 1 : 0, dt / (busy ? ReachKnob : LeaveKnob));
            LeverAngle = Mathf.SmoothStep(-leverSide, leverSide, stroke) * LeverSwing;
            GearLever.localRotation = Quaternion.Euler(LeverAngle, 0, 0) * leverRest;
            // Down before the lever moves, and up again once it is in; also while the starter turns.
            bool press = busy || Motor == EngineState.Cranking;
            Clutch = Mathf.MoveTowards(Clutch, press ? 1 : 0, dt / (press ? StepOnClutch : LetClutchUp));
            ClutchArm.localRotation = Quaternion.Euler(Mathf.SmoothStep(0, ClutchSwing, ClutchDown), 0, 0) * clutchRest;
        }

        // --- helpers -----------------------------------------------------------------------------

        /// Free standing spot beside a seat's door, falling back to other sides of the car.
        public Vector3 ExitPoint(int seat)
        {
            float side = seat % 2 == 0 ? -1 : 1, z = SeatAnchors[seat].localPosition.z - .1f; // clear of the open door
            Vector3[] spots = { new(side * 1.75f, 0, z), new(-side * 1.75f, 0, z), new(0, 0, -4.5f), new(0, 0, 4.2f) };
            foreach (var s in spots)
                if (Stand(s, out var p) && !Physics.CheckCapsule(p + Vector3.up * .5f, p + Vector3.up * 1.4f, .27f, groundMask, QueryTriggerInteraction.Ignore))
                    return p;
            return transform.position + Vector3.up * 2.2f;
        }

        /// On the ground behind the bed.
        public Vector3 ClimbDownPoint(float x)
        {
            foreach (float z in new[] { -4.35f, -5f })
                if (Stand(new Vector3(x, 0, z), out var p) && !Physics.CheckCapsule(p + Vector3.up * .5f, p + Vector3.up * 1.4f, .27f, groundMask, QueryTriggerInteraction.Ignore)) return p;
            return ExitPoint(1);
        }

        bool Stand(Vector3 local, out Vector3 p)
        {
            Vector3 from = transform.TransformPoint(local) + Vector3.up * 2f;
            bool ok = Physics.Raycast(from, Vector3.down, out var hit, 6, groundMask, QueryTriggerInteraction.Ignore);
            p = ok ? hit.point + Vector3.up * .05f : from;
            return ok;
        }
    }
}
