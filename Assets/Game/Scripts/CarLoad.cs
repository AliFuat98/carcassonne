using UnityEngine;

namespace Yol
{
    /// What people and things in the car weigh, and where. The mass and grip in the car's prefab are tuned for a
    /// driver alone with the starting luggage; everything here is the difference from that.
    [RequireComponent(typeof(Car))]
    public class CarLoad : MonoBehaviour
    {
        [Tooltip("One person with clothes and boots, kg")]
        public float Person = 85;
        [Tooltip("Tyres hold less per kilo when loaded: 0 not at all, 1 a full car corners like an empty one with much worse tyres")]
        [Range(0, 1)] public float Sensitivity = .3f;
        /// Where the fuel sits, and what a litre weighs.
        public Vector3 TankAt = new(0, .45f, -1.55f);
        const float LitreOfFuel = .75f, Interval = .25f;

        Car car;
        Rigidbody body;
        float tuned, mass, next;
        Vector3 tunedCentre, tunedInertia, centre;
        Vector3 moment, inertia; // while weighing

        /// Kilos more than a driver with the starting luggage.
        public float Extra => mass - tuned;
        /// Share of the tyres' grip that is left under this load.
        public float Grip => Mathf.Pow(tuned / body.mass, Sensitivity);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hook: this many imaginary friends in the free seats.
        public int DevFriends;
#endif

        /// Called by the car once its own balance is set.
        public void Begin()
        {
            car = GetComponent<Car>();
            body = GetComponent<Rigidbody>();
            tuned = mass = body.mass;
            tunedCentre = centre = body.centerOfMass;
            tunedInertia = body.inertiaTensor;
        }

        void Add(float kg, Vector3 at)
        {
            mass += kg;
            moment += kg * at;
            Vector3 r = at - tunedCentre;
            inertia += kg * new Vector3(r.y * r.y + r.z * r.z, r.x * r.x + r.z * r.z, r.x * r.x + r.y * r.y);
        }

        Vector3 Seat(int i) => car.SeatAnchors[i].localPosition + new Vector3(0, .15f, .05f);

        void Weigh()
        {
            mass = tuned;
            moment = tuned * tunedCentre;
            inertia = tunedInertia;
            // out goes what the tuning already contains
            Add(-Person, Seat(0));
            Add(-car.StartFuel * LitreOfFuel, TankAt);
            foreach (var (kind, slot) in Station.Luggage) Add(-ItemInfo.Of(kind).WeightOf(ItemInfo.Of(kind).Full), car.TrunkSlots[slot].localPosition);
            // in comes what is really there
            Add(car.Fuel * LitreOfFuel, TankAt);
            foreach (var p in Player.All)
                if (p.Car == car) Add(Person, Seat(p.SeatIndex));
            foreach (var it in Item.All)
                if (Find(it, out var at)) Add(it.Info.WeightOf(it.Amount), at);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            for (int i = 1; i <= DevFriends; i++) Add(Person, Seat(i));
#endif
            centre = moment / mass;
        }

        /// False when an item is not in this car.
        bool Find(Item it, out Vector3 at)
        {
            at = default;
            var place = it.Place;
            if (place.Where == ItemWhere.InBag)
            {
                foreach (var bag in Item.All)
                    if (bag.NetworkObjectId == place.Holder) return bag != it && Find(bag, out at);
                return false;
            }
            if (place.Where == ItemWhere.OnCar)
            {
                if (place.Holder != car.NetworkObjectId || place.Index >= car.TrunkSlots.Length) return false;
                at = car.TrunkSlots[place.Index].localPosition;
                return true;
            }
            if (place.Where is not (ItemWhere.Slot or ItemWhere.Hands or ItemWhere.Worn)) return false;
            var p = Player.ById(place.Holder);
            if (!p || p.Car != car) return false;
            at = Seat(p.SeatIndex);
            return true;
        }

        void FixedUpdate()
        {
            if (!car || !car.IsSpawned) return;
            if (Time.time >= next)
            {
                next = Time.time + Interval;
                Weigh();
            }
            // Someone sitting down is not a hammer blow.
            float dt = Time.fixedDeltaTime;
            if (Mathf.Abs(body.mass - mass) < .01f && (body.centerOfMass - centre).sqrMagnitude < 1e-8f) return;
            body.mass = Mathf.MoveTowards(body.mass, mass, 300 * dt);
            body.centerOfMass = Vector3.MoveTowards(body.centerOfMass, centre, .15f * dt);
            body.inertiaTensor = Vector3.MoveTowards(body.inertiaTensor, inertia, 1500 * dt);
        }
    }
}
