using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// Streams the car from whoever simulates it to everyone else.
    /// NetworkTransform samples the rendered pose on network ticks, which left about 10% speed wobble per
    /// frame for passengers. Here each packet carries the driver's physics time and velocity, so
    /// passengers replay the exact motion on a curve, a tenth of a second behind.
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(Rigidbody))]
    public class CarSync : NetworkBehaviour
    {
        struct State : INetworkSerializeByMemcpy
        {
            public double Time;
            public WorldPoint Position;
            public Vector3 Velocity, Spin;
            public Quaternion Rotation;
            public Vector3 Controls;
            public float Rpm, RearSpeed;
            public EngineState Motor;
            public sbyte Gear;
        }

        const int StepsPerPacket = 2;      // 25 packets per second at the default 50 Hz physics
        const double Delay = .1, MaxExtrapolation = .15;

        public Vector3 Velocity { get; private set; }
        public Vector3 Spin { get; private set; }
        /// The driver's pedals, engine and rear wheels; see the same names in Car.
        public Vector3 Controls { get; private set; }
        public float Rpm { get; private set; }
        public float RearSpeed { get; private set; }
        public EngineState Motor { get; private set; }
        /// 0 until the first word from the driver.
        public int Gear { get; private set; }

        readonly List<State> buffer = new();
        Rigidbody body;
        Car car;
        int step;
        double clockOffset;
        Vector3 errorPosition;
        Quaternion errorRotation = Quaternion.identity;
        bool restart = true;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            car = GetComponent<Car>();
        }

        protected override void OnOwnershipChanged(ulong previous, ulong current)
        {
            // Each driver has their own clock.
            buffer.Clear();
            restart = true;
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsOwner || ++step % StepsPerPacket != 0) return;
            StateRpc(new State
            {
                Time = Time.fixedTimeAsDouble, Position = WorldPoint.Of(body.position), Rotation = body.rotation,
                Velocity = body.linearVelocity, Spin = body.angularVelocity,
                Controls = car.Controls, Rpm = car.Rpm, RearSpeed = car.RearSpeed, Motor = car.Motor, Gear = (sbyte)car.Gear
            });
        }

        [Rpc(SendTo.NotMe, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Owner)]
        void StateRpc(State s, RpcParams rpc = default)
        {
            if (IsOwner || rpc.Receive.SenderClientId != OwnerClientId) return;
            if (buffer.Count > 0 && s.Time <= buffer[^1].Time) return;
            double offset = Time.timeAsDouble - s.Time;
            if (buffer.Count == 0 || System.Math.Abs(offset - clockOffset) > .25) clockOffset = offset;
            else clockOffset += (offset - clockOffset) * .03;
            buffer.Add(s);
            if (buffer.Count > 32) buffer.RemoveAt(0);
        }

        void Update()
        {
            if (!IsSpawned || IsOwner || buffer.Count == 0) return;
            double t = Time.timeAsDouble - clockOffset - Delay;
            while (buffer.Count > 2 && buffer[1].Time <= t) buffer.RemoveAt(0);

            State a = buffer[0];
            Vector3 p;
            Quaternion r;
            if (buffer.Count == 1 || t <= a.Time)
            {
                float ahead = Mathf.Clamp((float)(t - a.Time), 0, (float)MaxExtrapolation);
                (p, r) = Predict(a, ahead);
            }
            else if (t >= buffer[1].Time)
            {
                a = buffer[1];
                (p, r) = Predict(a, (float)System.Math.Min(t - a.Time, MaxExtrapolation));
            }
            else
            {
                State b = buffer[1];
                float h = (float)(b.Time - a.Time), u = (float)((t - a.Time) / h), u2 = u * u, u3 = u2 * u;
                p = (2 * u3 - 3 * u2 + 1) * a.Position.Local + (u3 - 2 * u2 + u) * h * a.Velocity + (3 * u2 - 2 * u3) * b.Position.Local + (u3 - u2) * h * b.Velocity;
                r = Quaternion.Slerp(a.Rotation, b.Rotation, u);
                Velocity = Vector3.Lerp(a.Velocity, b.Velocity, u);
                Spin = Vector3.Lerp(a.Spin, b.Spin, u);
                Controls = Vector3.Lerp(a.Controls, b.Controls, u);
                Rpm = Mathf.Lerp(a.Rpm, b.Rpm, u);
                RearSpeed = Mathf.Lerp(a.RearSpeed, b.RearSpeed, u);
                Motor = a.Motor;
                Gear = a.Gear;
            }

            if (restart)
            {
                // Absorb the small jump between the old and new driver's timelines.
                restart = false;
                errorPosition = transform.position - p;
                errorRotation = transform.rotation * Quaternion.Inverse(r);
                if (errorPosition.sqrMagnitude > 16) { errorPosition = Vector3.zero; errorRotation = Quaternion.identity; }
            }
            float k = Mathf.Exp(-7 * Time.deltaTime);
            errorPosition *= k;
            errorRotation = Quaternion.Slerp(Quaternion.identity, errorRotation, k);
            transform.SetPositionAndRotation(p + errorPosition, errorRotation * r);
        }

        (Vector3, Quaternion) Predict(State s, float dt)
        {
            Velocity = s.Velocity;
            Spin = s.Spin;
            Controls = s.Controls;
            Rpm = s.Rpm;
            RearSpeed = s.RearSpeed;
            Motor = s.Motor;
            Gear = s.Gear;
            return (s.Position.Local + s.Velocity * dt, Quaternion.Euler(s.Spin * (Mathf.Rad2Deg * dt)) * s.Rotation);
        }
    }
}
