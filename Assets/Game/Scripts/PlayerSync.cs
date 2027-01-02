using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// Where somebody on foot is, from their own computer to the others. Netcode's NetworkTransform sends Unity's
    /// coordinates, and those mean something else on every computer here (see Origin.cs).
    [DefaultExecutionOrder(-40)]
    public class PlayerSync : NetworkBehaviour
    {
        struct State : INetworkSerializeByMemcpy
        {
            public double Time;
            public WorldPoint At;
            public float Yaw;
            /// Counts the jumps from one place to another, which nobody should see as a flight.
            public byte Jumps;
        }

        const double Delay = .1;
        const float Still = .5f; // seconds between packets of someone who stands still, in case the last one got lost

        readonly List<State> buffer = new();
        double clockOffset;
        State sent;
        float nextStill;
        byte jumps;
        int step;

        public void Jump() => jumps++;

        void FixedUpdate()
        {
            if (!IsSpawned || !IsOwner || ++step % 2 != 0) return;
            var now = new State { Time = Time.fixedTimeAsDouble, At = WorldPoint.Of(transform.position), Yaw = transform.eulerAngles.y, Jumps = jumps };
            bool same = now.At.Equals(sent.At) && now.Yaw == sent.Yaw && now.Jumps == sent.Jumps;
            if (same && Time.time < nextStill) return;
            nextStill = Time.time + Still;
            sent = now;
            StateRpc(now);
        }

        [Rpc(SendTo.NotMe, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Owner)]
        void StateRpc(State s)
        {
            if (IsOwner || buffer.Count > 0 && s.Time <= buffer[^1].Time) return;
            double offset = Time.timeAsDouble - s.Time;
            if (buffer.Count == 0 || System.Math.Abs(offset - clockOffset) > .25) clockOffset = offset;
            else clockOffset += (offset - clockOffset) * .03;
            // After a pause the last packet is old: the way to the new one starts just before it.
            if (buffer.Count > 0 && s.Time - buffer[^1].Time > .12)
            {
                var rest = buffer[^1];
                rest.Time = s.Time - .04;
                buffer.Add(rest);
            }
            buffer.Add(s);
            if (buffer.Count > 32) buffer.RemoveAt(0);
        }

        void Update()
        {
            if (!IsSpawned || IsOwner || buffer.Count == 0) return;
            double t = Time.timeAsDouble - clockOffset - Delay;
            while (buffer.Count > 2 && buffer[1].Time <= t) buffer.RemoveAt(0);
            State a = buffer[0], b = buffer.Count > 1 ? buffer[1] : a;
            float u = b.Time > a.Time ? Mathf.Clamp01((float)((t - a.Time) / (b.Time - a.Time))) : 1;
            if (a.Jumps != b.Jumps) u = u < 1 ? 0 : 1;
            transform.SetPositionAndRotation(Vector3.Lerp(a.At.Local, b.At.Local, u), Quaternion.Euler(0, Mathf.LerpAngle(a.Yaw, b.Yaw, u), 0));
        }
    }
}
