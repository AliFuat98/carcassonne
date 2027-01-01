#if DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Yol
{
    /// The big map: the places on it, the pieces that come and go, the track into the hills.
    public partial class AutoTest
    {
        IEnumerator LandTest()
        {
            GameSession.Instance.HostLan();
            yield return Until(() => Me, 10, "hosting");
            yield return new WaitForSeconds(1.5f);
            if (role == "landviews") yield return PlaceViews();
            else if (role == "landflight") yield return Flight();
            else yield return HillTrip();
        }

        IEnumerator PlaceViews()
        {
            yield return new WaitForSeconds(1);
            yield return Shot("n_start");
            Me.Needs.DevSet(70, 30, 70);
            yield return new WaitForSeconds(1.2f);
            yield return Shot("n_needs");
            Me.Needs.DevSet(90, 90, 10);
            foreach (string name in new[] { "Village", "Station", "Town", "Farm", "Pasture" })
            {
                var t = GameObject.Find(name).transform;
                yield return Go(t.TransformPoint(new Vector3(2, 0, 9)));
                yield return Until(() => !Land.Instance.DevBusy, 10, $"country around {name} is there");
                yield return new WaitForSeconds(1.5f);
                yield return From("n_" + name, t.TransformPoint(new Vector3(13, 4.5f, 17)), t.TransformPoint(new Vector3(-1, 2.2f, -2)));
                yield return From("n_" + name + "_road", t.TransformPoint(new Vector3(30, 2.4f, 15.5f)), t.TransformPoint(new Vector3(-10, 2, 10)));
                yield return From("n_" + name + "_above", t.TransformPoint(new Vector3(26, 34, 52)), t.TransformPoint(new Vector3(-6, 0, 0)));
                // nothing stands in the ground or hangs over it
                float low = 0, high = 0;
                foreach (var p in new Vector3[] { new(-9, 0, 9), new(9, 0, 9), new(9, 0, 1.5f), new(-1, 0, 0), new(0, 0, 5) })
                {
                    Vector3 w = t.TransformPoint(p);
                    float off = Physics.RaycastAll(w + Vector3.up * 5, Vector3.down, 12, 1, QueryTriggerInteraction.Ignore).Where(h => h.collider.name.StartsWith("Ground")).Select(h => h.point.y - t.position.y).DefaultIfEmpty(-9).First();
                    (low, high) = (Mathf.Min(low, off), Mathf.Max(high, off));
                }
                Check(Physics.RaycastAll(t.TransformPoint(new Vector3(6, 14, -6.5f)), Vector3.down, 15, 1, QueryTriggerInteraction.Ignore).Any(h => h.collider.name == name) || Physics.RaycastAll(t.TransformPoint(new Vector3(-6, 14, -6.5f)), Vector3.down, 15, 1, QueryTriggerInteraction.Ignore).Any(h => h.collider.name == name), $"the buildings of {name} are solid");
                var homes = FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Where(c => c.name.StartsWith("House_")).ToArray();
                Check(homes.All(c => c.Raycast(new Ray(c.bounds.center + Vector3.up * 20, Vector3.down), out _, 30)), $"so are {homes.Length} homes");
                Check(low > -.25f && high < .12f, $"{name} stands on flat ground ({low:0.00} .. {high:0.00} m)");
            }
            foreach (int i in Enumerable.Range(0, 5)) Check(Station.Instance.Depots[i] && Enumerable.Range(0, Freight.SpotsPerPlace).All(k => Station.Instance.LoadSpots[i * Freight.SpotsPerPlace + k]), $"{Trade.Places[i].Name} has a depot and places for freight");
        }

        /// Once around the main road, faster than any truck: the country has to be there in time.
        IEnumerator Flight()
        {
            var road = RoadPath.Instance;
            var land = Land.Instance;
            int n = road.Points.Length, start = road.Nearest(Me.transform.position), most = 0;
            yield return Until(() => !land.DevBusy, 10, "the first country is there");
            int before = land.DevForced, missing = 0, frames = 0;
            const float speed = 42;
            float gone = 0, whole = n * 6f;
            var times = new List<float>();
            float t0 = Time.realtimeSinceStartup;
            while (gone < whole)
            {
                float at = start + gone / whole * n;
                int i = (int)at;
                Vector3 p = Vector3.Lerp(road.Points[i % n], road.Points[(i + 1) % n], at - i);
                Me.DevMove(p + Vector3.up * 1.2f);
                Me.LookAt(Camera.main.transform.position + (road.Points[(i + 5) % n] - p).normalized * 5);
                yield return null;
                gone += speed * Time.deltaTime;
                frames++;
                times.Add(Time.unscaledDeltaTime * 1000);
                most = Mathf.Max(most, land.DevOut);
                if (!Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, 4, 1, QueryTriggerInteraction.Ignore)) missing++;
            }
            times.Sort();
            Log($"HANDLING once around in {Time.realtimeSinceStartup - t0:0} s at {speed * 3.6f:0} km/h: {frames} frames, middle {times[times.Count / 2]:0.0} ms, 1 in 100 over {times[(int)(times.Count * .99f)]:0.0} ms, 1 in 1000 over {times[(int)(times.Count * .999f)]:0.0} ms, slowest {times[^1]:0.0} ms, at most {most} pieces out");
            Check(missing == 0, $"always ground under the feet ({missing} frames without)");
            Check(land.DevForced == before, $"never had to wait for it ({land.DevForced - before} times)");
            Check(most <= 36, $"what lies behind goes away again ({most} of 64 pieces at most)");
        }

        /// Loaded, from the main road up to the pasture.
        IEnumerator HillTrip()
        {
            var hill = RoadPath.Instance.Roads[1];
            var goal = GameObject.Find("Pasture").transform.position;
            int n = hill.points.Length, last = Enumerable.Range(0, n).OrderBy(i => (hill.points[i] - goal).sqrMagnitude).First();
            bool up = role == "landhill"; // the other one comes from the far side
            int first = up ? 3 : n - 4;
            yield return Climb(0);
            Vector3 d = hill.points[first + (up ? 1 : -1)] - hill.points[first];
            yield return Place(hill.points[first], Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 5);
            var goods = new[] { Cargo.DevLoad(ItemKind.Fridge, new Vector2(-.6f, -.4f)), Cargo.DevLoad(ItemKind.Melons, new Vector2(.65f, -.4f)), Cargo.DevLoad(ItemKind.Eggs, new Vector2(0, -1.7f)) };
            foreach (var g in goods) Cargo.ServerStrap(g);
            float fuel = Car.Fuel, t0 = Time.time, still = 0, off = 0, slow = 99, way = 0;
            Vector3 was = Car.transform.position;
            chauffeur = 10;
            StartCoroutine(Chauffeur(1));
            while (Vector3.Distance(Car.transform.position, goal) > 24 && Time.time < t0 + 110 && still < 6)
            {
                yield return null;
                way += Vector3.Distance(was, was = Car.transform.position);
                if (Time.time > t0 + 5) slow = Mathf.Min(slow, Car.ForwardSpeed);
                still = Car.ForwardSpeed < 1 && Time.time > t0 + 5 ? still + Time.deltaTime : 0;
                Vector3 o = Car.transform.position - RoadPath.Instance.Nearest(Car.transform.position, out _);
                off = Mathf.Max(off, new Vector2(o.x, o.z).magnitude);
            }
            chauffeur = 0;
            Check(Vector3.Distance(Car.transform.position, goal) < 25, $"reached the pasture after {Time.time - t0:0} s and {way:0} m, slowest {slow * 3.6f:0} km/h");
            Check(off < 6, $"stayed on the track (at most {off:0.0} m from its middle)");
            Log($"HANDLING track to the pasture at 36 km/h: {string.Join(", ", goods.Select(g => $"{g.Kind} {g.Amount * 100:0}%"))}, fuel {fuel - Car.Fuel:0.0} l, tyres {string.Join(" ", Enumerable.Range(0, 4).Select(i => Car.Damage.Tyre(i).ToString("0.00")))}");
            yield return Until(() => Car.Velocity.magnitude < .3f, 9, "stopped");
            yield return Outside(role, new Vector3(-6.5f, 3.2f, 8), new Vector3(0, 1.2f, -1));
        }
    }
}
#endif
