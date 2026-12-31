using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// Collisions. Only the driver's computer simulates them, so it tells everyone else how hard it was.
    [RequireComponent(typeof(Car))]
    public class CarCrash : NetworkBehaviour
    {
        [Tooltip("Speed lost in the hit, m/s: from here you hear it, and from here it is as bad as it gets")]
        public float Light = .6f, Heavy = 9;
        [Tooltip("Speed lost in the hit, m/s, that knocks things out of the passengers' hands")]
        public float DropsThings = 5;
        const float Pause = .25f;
        const int Steps = 3; // the body gives way over a few physics steps

        /// Speed lost in the last hit, m/s, and how many there were.
        public float Last { get; private set; }
        public int Count { get; private set; }

        Car car;
        Rigidbody body;
        CarEffects effects;
        float nextHit;
        Vector3 before, spot;
        int measuring;

        void Awake()
        {
            car = GetComponent<Car>();
            body = GetComponent<Rigidbody>();
            effects = GetComponent<CarEffects>();
        }

        // Runs before the physics step, so until something is hit this is the speed the car came with.
        void FixedUpdate()
        {
            if (body.isKinematic) { measuring = 0; return; }
            if (measuring > 0 && --measuring == 0)
            {
                float lost = (before - body.linearVelocity).magnitude;
                if (lost >= Light) HitRpc(lost, spot, before);
            }
            if (measuring == 0) before = body.linearVelocity;
        }

        void OnCollisionEnter(Collision c)
        {
            if (!IsSpawned || !IsOwner || body.isKinematic || measuring > 0 || Time.time < nextHit) return;
            nextHit = Time.time + Pause;
            measuring = Steps;
            spot = transform.InverseTransformPoint(c.GetContact(0).point);
        }

        /// Something falls out of the open luggage space.
        void ServerSpill()
        {
            for (int i = car.TrunkSlots.Length - 1; i >= 0; i--)
            {
                var it = Item.At(ItemWhere.OnCar, NetworkObjectId, i);
                if (!it) continue;
                it.ServerDrop(transform.TransformPoint(new Vector3(0, .9f, -2.5f)), transform.rotation, car.Velocity * .5f - transform.forward * 1.5f + Vector3.up);
                return;
            }
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Owner)]
        void HitRpc(float lost, Vector3 at, Vector3 speed)
        {
            Last = lost;
            Count++;
            float strength = Mathf.InverseLerp(Light, Heavy, lost);
            effects.Crash(strength, transform.TransformPoint(at));
            var me = Player.Local;
            if (me && me.Car == car) me.Feel.Hit(Mathf.Lerp(.25f, 1, strength));
            if (IsServer) car.Damage.ServerHit(lost, at);
            if (lost > car.StallsAt) car.Stall();
            if (lost < DropsThings) return;
            if (IsServer && car.TrunkOpen) ServerSpill();
            foreach (var p in Player.All)
            {
                // The driver's things are put away while driving.
                if (p.Car != car || p.SeatIndex == 0 || !p.Inventory.Held) continue;
                if (p == me) Hud.Notify("Çarpmanın etkisiyle elindeki fırladı.");
                if (IsServer) p.Inventory.ServerFling(Vector3.ClampMagnitude(speed, 14));
            }
        }
    }
}
