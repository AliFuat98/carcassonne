using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// Shared car state. The server decides doors and who owns the car; whoever sits in the
    /// driver's seat owns the NetworkObject and simulates the physics locally, so steering has no lag.
    [DefaultExecutionOrder(50)]
    [RequireComponent(typeof(CarSync))]
    public class Car : NetworkBehaviour
    {
        public const int Seats = 4;

        [Header("Parts (index 0 driver, 1 front right, 2 rear left, 3 rear right)")]
        public Transform[] Doors;
        public Transform[] SeatAnchors;
        public Transform[] HandlesOutside;
        public Transform[] HandlesInside;
        public Transform[] WheelMeshes;
        public WheelCollider[] Wheels;
        public Collider[] BodyColliders;
        public Transform SteeringWheel, Needle, PedalGas, PedalBrake;
        public Vector3 SteeringAxis = Vector3.back;

        [Header("Feel")]
        public float WheelTorque = 480;
        public float BrakeTorque = 1000;
        public float TopSpeed = 30;
        public float ReverseSpeed = 9;
        public float SteerAngleSlow = 34, SteerAngleFast = 8;
        public float AntiRoll = 9000;
        public float DoorAngle = 62;

        readonly NetworkVariable<byte> doorBits = new();
        /// x steer -1..1, y throttle 0..1, z brake 0..1. Drives the steering wheel and feet on every client.
        readonly NetworkVariable<Vector3> controls = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        Rigidbody body;
        Vector2 input;
        bool handbrake;
        float steer, spin;
        float[] doorPose = new float[Seats];
        Quaternion[] doorRest = new Quaternion[Seats], wheelRest = new Quaternion[Seats];
        Vector3[] wheelRestPos = new Vector3[Seats];
        Quaternion steeringRest, needleRest;
        CarSync sync;
        static int groundMask;

        public Vector3 Velocity => body.isKinematic ? sync.Velocity : body.linearVelocity;
        public float ForwardSpeed => Vector3.Dot(Velocity, transform.forward);
        public Vector3 Controls => IsSpawned && !IsOwner ? controls.Value : new Vector3(steer, Throttle, Brake);
        public float SteeringWheelAngle { get; private set; }

        float Throttle { get; set; }
        float Brake { get; set; }

        public bool IsDoorOpen(int i) => (doorBits.Value & (1 << i)) != 0;

        public Player Occupant(int seat)
        {
            foreach (var p in Player.All)
                if (p.IsIn(this, seat)) return p;
            return null;
        }

        void Awake()
        {
            groundMask = LayerMask.GetMask("Default");
            body = GetComponent<Rigidbody>();
            sync = GetComponent<CarSync>();
            // Fixed values: swinging door triggers must not shift the balance.
            body.automaticCenterOfMass = false;
            body.centerOfMass = new Vector3(0, .42f, .02f);
            body.automaticInertiaTensor = false;
            body.inertiaTensor = new Vector3(1900, 2100, 750);
            body.inertiaTensorRotation = Quaternion.identity;
            body.isKinematic = true;
            for (int i = 0; i < Seats; i++)
            {
                doorRest[i] = Doors[i].localRotation;
                wheelRest[i] = WheelMeshes[i].localRotation;
                wheelRestPos[i] = WheelMeshes[i].localPosition;
                Wheels[i].ConfigureVehicleSubsteps(6, 12, 15);
            }
            steeringRest = SteeringWheel.localRotation;
            needleRest = Needle.localRotation;
        }

        public override void OnNetworkSpawn() => ApplyAuthority();

        protected override void OnOwnershipChanged(ulong previous, ulong current) => ApplyAuthority();

        void ApplyAuthority()
        {
            bool simulate = IsOwner;
            if (simulate != body.isKinematic) return;
            body.isKinematic = !simulate;
            body.interpolation = simulate ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            input = Vector2.zero;
            if (!simulate) return;
            // Keep rolling when the driver changes at speed.
            body.linearVelocity = sync.Velocity;
            body.angularVelocity = sync.Spin;
        }

        // --- server --------------------------------------------------------------------

        public void ServerToggleDoor(int i) => doorBits.Value ^= (byte)(1 << i);

        public void ServerSetDriver(ulong clientId)
        {
            if (OwnerClientId != clientId) NetworkObject.ChangeOwnership(clientId);
        }

        // --- driving (owner) -------------------------------------------------------------

        public void Drive(Vector2 move, bool brake)
        {
            input = move;
            handbrake = brake;
        }

        public void Recover()
        {
            if (body.linearVelocity.magnitude > 3) return;
            body.position += Vector3.up * 1.1f;
            body.rotation = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsOwner) return;
            bool driven = Occupant(0);
            if (!driven) { input = Vector2.zero; handbrake = true; }

            float speed = ForwardSpeed;
            float gas = input.y;
            bool reversing = gas < 0 && speed < 1.0f;
            bool braking = gas < 0 && !reversing || gas > 0 && speed < -1.0f;
            Throttle = braking ? 0 : Mathf.Abs(gas);
            Brake = braking || handbrake ? 1 : 0;

            float limit = reversing ? ReverseSpeed : TopSpeed;
            float fade = Mathf.Clamp01(1 - Mathf.Pow(Mathf.Abs(speed) / limit, 2));
            float torque = braking ? 0 : Mathf.Clamp(gas, -1, 1) * WheelTorque * fade;

            float maxSteer = Mathf.Lerp(SteerAngleSlow, SteerAngleFast, Mathf.InverseLerp(2, 26, Mathf.Abs(speed)));
            float rate = Mathf.Abs(input.x) > .05f ? 2.2f : 3.6f;
            steer = Mathf.MoveTowards(steer, input.x, rate * Time.fixedDeltaTime);

            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                var w = Wheels[i];
                w.steerAngle = front ? steer * maxSteer : 0;
                w.motorTorque = torque;
                float drag = gas == 0 ? 45 : 0;
                w.brakeTorque = braking ? BrakeTorque * (front ? 1 : .7f) : drag;
                if (handbrake && !front) w.brakeTorque = BrakeTorque * 2;
                var side = w.sidewaysFriction;
                side.stiffness = front ? 1.75f : handbrake && driven ? 1.0f : 1.85f;
                w.sidewaysFriction = side;
            }
            StabiliseAxle(0, 1);
            StabiliseAxle(2, 3);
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
            return grounded ? (-w.transform.InverseTransformPoint(hit.point).y - w.radius) / w.suspensionDistance : 1;
        }

        // --- visuals (everyone) -------------------------------------------------------------

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            if (IsSpawned && IsOwner)
            {
                var c = new Vector3(Mathf.Round(steer * 50) / 50, Throttle, Brake);
                if (controls.Value != c) controls.Value = c;
            }
            Vector3 ctl = Controls;
            float speed = ForwardSpeed;

            for (int i = 0; i < Seats; i++)
            {
                doorPose[i] = Mathf.MoveTowards(doorPose[i], IsSpawned && IsDoorOpen(i) ? 1 : 0, dt * 2.6f);
                float a = Mathf.SmoothStep(0, 1, doorPose[i]) * DoorAngle * (i % 2 == 0 ? 1 : -1);
                Doors[i].localRotation = Quaternion.Euler(0, a, 0) * doorRest[i];
            }

            float smoothSteer = Mathf.Lerp(SteeringWheelAngle, ctl.x * 110, 1 - Mathf.Exp(-14 * dt));
            SteeringWheelAngle = smoothSteer;
            SteeringWheel.localRotation = Quaternion.AngleAxis(smoothSteer, SteeringAxis) * steeringRest;
            float kmh = Mathf.Abs(speed) * 3.6f;
            Needle.localRotation = Quaternion.Euler(0, 0, 135 - 270 * Mathf.Clamp01(kmh / 120)) * needleRest;

            float maxSteer = Mathf.Lerp(SteerAngleSlow, SteerAngleFast, Mathf.InverseLerp(2, 26, Mathf.Abs(speed)));
            spin = Mathf.Repeat(spin + speed / Wheels[0].radius * Mathf.Rad2Deg * dt, 360);
            for (int i = 0; i < 4; i++)
            {
                Vector3 top = transform.TransformPoint(wheelRestPos[i] + Vector3.up * .3f);
                float r = Wheels[i].radius, drop = .3f + .10f;
                if (Physics.Raycast(top, -transform.up, out var hit, drop + r, groundMask, QueryTriggerInteraction.Ignore))
                    drop = Mathf.Max(hit.distance - r, .3f - .10f);
                WheelMeshes[i].localPosition = Vector3.Lerp(WheelMeshes[i].localPosition,
                    wheelRestPos[i] + Vector3.up * (.3f - drop), 1 - Mathf.Exp(-30 * dt));
                WheelMeshes[i].localRotation = Quaternion.Euler(0, i < 2 ? smoothSteer / 110 * maxSteer : 0, 0)
                    * Quaternion.Euler(spin, 0, 0) * wheelRest[i];
            }
        }

        // --- helpers -----------------------------------------------------------------------------

        /// Free standing spot beside a seat's door, falling back to other sides of the car.
        public Vector3 ExitPoint(int seat)
        {
            float side = seat % 2 == 0 ? -1 : 1, z = SeatAnchors[seat].localPosition.z;
            Vector3[] spots = { new(side * 1.5f, 0, z - .1f), new(-side * 1.5f, 0, z - .1f), new(0, 0, -3f), new(0, 0, 3f) };
            foreach (var s in spots)
                if (Stand(s, out var p) && !Physics.CheckCapsule(p + Vector3.up * .5f, p + Vector3.up * 1.4f, .27f, groundMask, QueryTriggerInteraction.Ignore))
                    return p;
            return transform.position + Vector3.up * 2.2f;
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
