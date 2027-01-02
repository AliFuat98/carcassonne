#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Yol
{
    /// The endless country: its places, the ground that comes and goes, the middle of the world that moves along, a track
    /// into the hills, and two players far from each other.
    public partial class AutoTest
    {
        IEnumerator LandTest()
        {
            if (role == "landjoin") { yield return new WaitForSeconds(16); GameSession.Instance.JoinLan("127.0.0.1"); }
            else GameSession.Instance.HostLan();
            yield return Until(() => Me, 15, "in the game");
            yield return new WaitForSeconds(1.5f);
            if (role == "landviews") yield return PlaceViews();
            else if (role == "landflight") yield return Flight();
            else if (role is "landhost" or "landjoin") yield return Apart(role == "landhost");
            else if (role == "landshift") yield return Shifts();
            else if (role == "landsave") yield return FarSave();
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
            foreach (PlaceKind kind in Enum.GetValues(typeof(PlaceKind)))
            {
                string name = kind.ToString();
                yield return Visit(kind);
                var place = Built(kind);
                var t = place.transform;
                yield return Go(t.TransformPoint(new Vector3(2, 0, 9)));
                yield return Until(() => !Land.Instance.DevBusy, 20, $"country around {place.Spot.Name} ({name}) is there");
                yield return new WaitForSeconds(1.5f);
                yield return From("n_" + name, t.TransformPoint(new Vector3(13, 4.5f, 17)), t.TransformPoint(new Vector3(-1, 2.2f, -2)));
                yield return From("n_" + name + "_road", t.TransformPoint(new Vector3(30, 2.4f, 15.5f)), t.TransformPoint(new Vector3(-10, 2, 10)));
                yield return From("n_" + name + "_above", t.TransformPoint(new Vector3(26, 34, 52)), t.TransformPoint(new Vector3(-6, 0, 0)));
                var post = place.GetComponentsInChildren<Signpost>()[0].transform;
                Vector3 off = (t.position - post.position).normalized;
                yield return From("n_" + name + "_sign", post.position + off * 4.5f + Vector3.up * 2, post.position + Vector3.up * 2);
                // nothing stands in the ground or hangs over it
                float low = 0, high = 0;
                foreach (var p in new Vector3[] { new(-9, 0, 9), new(9, 0, 9), new(9, 0, 1.5f), new(-1, 0, 0), new(0, 0, 5) })
                {
                    Vector3 w = t.TransformPoint(p);
                    float d = Physics.RaycastAll(w + Vector3.up * 5, Vector3.down, 12, 1, QueryTriggerInteraction.Ignore).Where(h => h.collider.name.StartsWith("Ground")).Select(h => h.point.y - t.position.y).DefaultIfEmpty(-9).First();
                    (low, high) = (Mathf.Min(low, d), Mathf.Max(high, d));
                }
                bool Solid(float x) => Physics.RaycastAll(t.TransformPoint(new Vector3(x, 14, -6.5f)), Vector3.down, 15, 1, QueryTriggerInteraction.Ignore).Any(h => h.collider.name == name);
                Check(Solid(6) || Solid(-6), $"the buildings of {name} are solid");
                var homes = FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Where(c => c.name.StartsWith("House_")).ToArray();
                Check(homes.All(c => c.Raycast(new Ray(c.bounds.center + Vector3.up * 20, Vector3.down), out _, 30)), $"so are {homes.Length} homes");
                Check(low > -.25f && high < .12f, $"{name} stands on flat ground ({low:0.00} .. {high:0.00} m)");
                Check(Trade.Instance.QuoteOf(place.Number, ItemKind.Eggs).Price > 0 && Freight.Instance.At(place.Number * Freight.PerPlace).Id != 0, "it has prices and notices");
            }
            // from far up: the ground must end in the fog
            var car = Car.transform;
            yield return Visit(PlaceKind.Village);
            yield return Until(() => !Land.Instance.DevBusy, 20, "country is there again");
            yield return From("n_far", car.position + Vector3.up * 60, car.position + Vector3.up * 50 + car.forward * 60);
        }

        /// A long way along the roads, faster than any truck: the country has to be there in time.
        IEnumerator Flight()
        {
            var road = Main;
            var land = Land.Instance;
            int n = road.Length, most = 0;
            yield return Until(() => !land.DevBusy, 20, "the first country is there");
            int before = land.DevForced, missing = 0, frames = 0, moves = Origin.Moves;
            const float speed = 42;
            float gone = 0, whole = Mathf.Min(6000, (n - 8) * 6f), hole = 999, coarse = 0;
            var times = new List<float>();
            var memory = new List<long>();
            float t0 = Time.realtimeSinceStartup, nextLook = 0;
            while (gone < whole && Time.realtimeSinceStartup < t0 + 200)
            {
                int i = (int)(gone / 6);
                Vector3 p = Vector3.Lerp(road.Points[i], road.Points[i + 1], gone / 6 - i);
                Me.DevMove(p + Vector3.up * 1.2f);
                Me.LookAt(Camera.main.transform.position + (road.Points[i + 5] - p).normalized * 5);
                yield return null;
                gone += speed * Time.deltaTime;
                frames++;
                times.Add(Time.unscaledDeltaTime * 1000);
                most = Mathf.Max(most, land.DevOut);
                if (Time.time > nextLook) { nextLook = Time.time + .5f; hole = Mathf.Min(hole, land.DevHole); memory.Add(UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20); if (land.DevBusy) coarse++; }
                if (!Physics.Raycast(Me.transform.position + Vector3.up * .5f, Vector3.down, 5, 1, QueryTriggerInteraction.Ignore)) missing++;
            }
            times.Sort();
            Log($"HANDLING {gone:0} m in {Time.realtimeSinceStartup - t0:0} s at {speed * 3.6f:0} km/h over {road.Ids.Length} places: {frames} frames, middle {times[times.Count / 2]:0.0} ms, 1 in 100 over {times[(int)(times.Count * .99f)]:0.0} ms, 1 in 1000 over {times[(int)(times.Count * .999f)]:0.0} ms, slowest {times[^1]:0.0} ms, at most {most} squares out, memory {memory[0]} -> {memory[^1]} MB, the world moved {Origin.Moves - moves} times");
            Check(gone >= whole, "came to the end");
            Check(missing == 0, $"always ground under the feet ({missing} frames without)");
            Check(land.DevForced == before, $"never had to wait for it ({land.DevForced - before} times)");
            Check(hole > 250, $"unfinished ground never came closer than {hole:0} m");
            Check(most <= 45, $"what lies behind goes away again (at most {most} squares)");
            Check(Me.transform.position.magnitude < 900, $"never far from the middle ({Me.transform.position})");
        }

        /// The middle of the world moves while somebody walks and while the truck drives: nobody may feel it.
        IEnumerator Shifts()
        {
            // on foot across a line where it happens
            var road = Main;
            int i = Enumerable.Range(20, road.Length - 60).First(k => Crosses(road, k));
            yield return Go(road.Points[i - 2]);
            int moves = Origin.Moves;
            float worst = 0, drift = 0;
            var was = WorldPoint.Of(Camera.main.transform.position);
            float end = Time.time + 25;
            int after = 0;
            while (Time.time < end && after < 30)
            {
                Vector3 to = road.Points[road.Clamp(road.Nearest(Me.transform.position) + 2)];
                Me.LookAt(Camera.main.transform.position + Vector3.ProjectOnPlane(to - Me.transform.position, Vector3.up).normalized * 5);
                next.Move = Vector2.up;
                next.Sprint = true;
                yield return new WaitForEndOfFrame();
                var now = WorldPoint.Of(Camera.main.transform.position);
                // the first frames turn the head toward the road
                if (Time.time > end - 24.5f) worst = Mathf.Max(worst, Went(was, now) / Mathf.Max(.001f, Time.deltaTime));
                was = now;
                drift = Mathf.Max(drift, Mathf.Abs(Me.Steps.Offset.magnitude));
                if (Origin.Moves > moves) after++;
                yield return null;
            }
            next.Move = Vector2.zero;
            next.Sprint = false;
            Check(Origin.Moves > moves, "the world moved while walking");
            Check(worst < 9, $"the view never jumped (at most {worst:0.0} m/s)");

            // and at the wheel, a few kilometres
            yield return Go(Car.transform.TransformPoint(DoorSpot(0)));
            yield return GetIn(0, false);
            yield return OnRoad(12);
            moves = Origin.Moves;
            StartCoroutine(Ride(70));
            float steps = 0, top = 0;
            int jumps = 0;
            bool rolling = true;
            StartCoroutine(Lap(22, 72, (_, _) => rolling = false));
            var at = WorldPoint.Of(Camera.main.transform.position);
            float speed = -1;
            while (rolling)
            {
                yield return new WaitForEndOfFrame();
                var now = WorldPoint.Of(Camera.main.transform.position);
                float v = Went(at, now) / Mathf.Max(.0001f, Time.deltaTime);
                at = now;
                if (speed > 5 && Mathf.Abs(v - speed) > 4) jumps++;
                steps = Mathf.Max(steps, speed < 0 ? 0 : Mathf.Abs(v - speed));
                top = Mathf.Max(top, v);
                speed = v;
            }
            Log($"HANDLING the world moved {Origin.Moves - moves} times at the wheel, top {top * 3.6f:0} km/h, biggest change of the view's speed from one frame to the next {steps:0.0} m/s");
            Check(Origin.Moves > moves && jumps == 0, $"no jolt at the wheel ({jumps} jumps)");
            yield return Shot("n_driving");

            // while the truck lands on one wheel after the other, in every single step
            next.Move = Vector2.zero;
            float kick = 0;
            for (int n = 0; n < 4; n++)
            {
                yield return OnRoad(0);
                var rb = CarBody;
                rb.position += Vector3.up * .5f;
                rb.rotation *= Quaternion.Euler(n % 2 == 0 ? 7 : -7, 0, n < 2 ? 9 : -9);
                moves = Origin.Moves;
                for (int k = 0; k < 60; k++)
                {
                    yield return new WaitForFixedUpdate();
                    var v = rb.linearVelocity;
                    Origin.Follow(new Vector3(k % 2 == 0 ? 650 : -650, 0, k % 2 == 0 ? 650 : -650));
                    yield return new WaitForFixedUpdate();
                    kick = Mathf.Max(kick, (rb.linearVelocity - v).magnitude);
                }
                Check(Origin.Moves - moves >= 60, $"the world moved {Origin.Moves - moves} times while the truck fell on its wheels");
            }
            Check(kick < 4, $"and never threw it into the air (at most {kick:0.0} m/s in one step)");
            yield return new WaitForSeconds(1);
            Check(Car.transform.up.y > .9f && Car.Velocity.magnitude < 1, "it stands still on its wheels");

            static bool Crosses(TestRoute r, int k) => Mathf.Max(Mathf.Abs(r.Points[k].x), Mathf.Abs(r.Points[k].z)) < 600 && Mathf.Max(Mathf.Abs(r.Points[k + 1].x), Mathf.Abs(r.Points[k + 1].z)) >= 600;
        }

        /// Two players with different middles of the world. The second one joins when the truck is already far away.
        IEnumerator Apart(bool host)
        {
            var town = SpotOf(PlaceKind.Town);
            if (host)
            {
                yield return Bring(PlaceKind.Town);
                yield return Until(() => Player.All.Count == 2, 40, "friend joined");
                yield return new WaitForSeconds(4);
                // on foot back to the village, and the friend stays
                yield return Visit(PlaceKind.Village);
                yield return new WaitForSeconds(6);
                var pal = Player.All.First(p => p != Me);
                Check(Went(WorldPoint.Of(pal.transform.position), Middle(town)) < 60, $"the friend stands in {town.Name} ({Went(WorldPoint.Of(pal.transform.position), Middle(town)):0} m)");
                yield return new WaitForSeconds(2);
                yield return Go(Car.transform.TransformPoint(DoorSpot(0)));
                yield return GetIn(0, false);
                yield return Until(() => Car.Occupant(1), 30, "friend sits beside me");
                yield return new WaitForSeconds(2);
                // from there along the road to the next place
                yield return Ahead(town, 22, 75);
                next.Handbrake = true;
                yield return new WaitForSeconds(4);
                yield break;
            }
            Check(Places.Country.Seed == SaveGame.TestSeed - 1, "the host's country, not the one behind my title");
            Check(Vector3.Distance(Me.transform.position, Car.transform.position) < 8, $"I appear beside the truck ({Vector3.Distance(Me.transform.position, Car.transform.position):0.0} m)");
            Check(Went(WorldPoint.Of(Car.transform.position), Middle(town)) < 20, "which stands in the town");
            Check(Physics.Raycast(Me.transform.position + Vector3.up, Vector3.down, 3, 1, QueryTriggerInteraction.Ignore), "on firm ground");
            yield return Until(() => Places.All.Count > 4 && Station.Instance.At(Places.NumberOf(town.Id)), 5, "the town is there and has its number");
            yield return Shot("n_join");
            var friend = Player.All.First(p => p != Me);
            yield return Until(() => Went(WorldPoint.Of(friend.transform.position), Middle(SpotOf(PlaceKind.Village))) < 60, 20, "sees the friend in the village, kilometres away");
            yield return Until(() => Vector3.Distance(friend.transform.position, Car.transform.position) < 5, 30, "and back again");
            yield return Go(Car.transform.TransformPoint(DoorSpot(1)));
            yield return GetIn(1, false);
            yield return Until(() => Car.Velocity.magnitude > 8, 30, "off we go");
            int moves = Origin.Moves;
            yield return Ride(62);
            Check(Origin.Moves > moves, $"the world moved {Origin.Moves - moves} times on the way");
            yield return Shot("n_ride");
        }

        /// Saved in a place kilometres from the start, and continued there.
        IEnumerator FarSave()
        {
            foreach (string old in System.IO.Directory.GetFiles(outDir, "yolculuk*")) System.IO.File.Delete(old);
            var far = Places.Country.SpotOf(Main.Ids[^1]);
            yield return Visit(far);
            yield return Place(Middle(far).Local, Country.Yaw(far.Dir), 0);
            yield return new WaitForSeconds(2);
            var at = WorldPoint.Of(Car.transform.position);
            int number = Places.NumberOf(far.Id), price = Trade.Instance.QuoteOf(number, ItemKind.Eggs).Price, count = Places.All.Count;
            string names = string.Join(", ", Places.All.Select(p => p.Name));
            var job = Freight.Instance.At(number * Freight.PerPlace);
            GameSession.Instance.Leave();
            yield return Until(() => !Me && GameSession.Instance && Seen("title"), 8, "back at the title");
            yield return new WaitForSeconds(1.5f);
            SaveGame.TestSeed = 99; // a new journey would be somewhere else
            Check(Went(WorldPoint.Of(Car.transform.position), at) < .5f, "the title shows the truck where it stood");
            yield return Shot("n_far_title");
            float t0 = Time.realtimeSinceStartup;
            GameSession.Instance.HostLan(SaveGame.Read());
            yield return Until(() => Me && Station.Instance.At(number), 15, $"continued in {far.Name}");
            Log($"HANDLING that took {Time.realtimeSinceStartup - t0:0.0} s");
            yield return new WaitForSeconds(2);
            Check(Places.Country.Seed != 99 && Went(WorldPoint.Of(Car.transform.position), at) < .5f, $"same country, same spot, {at.X / 1000:0.0} and {at.Z / 1000:0.0} km from the corner of the world");
            Check(Places.All.Count == count && string.Join(", ", Places.All.Select(p => p.Name)) == names, $"{count} places with their numbers: {names}");
            Check(Trade.Instance.QuoteOf(number, ItemKind.Eggs).Price == price && Freight.Instance.At(number * Freight.PerPlace).Equals(job), "prices and notices are the same");
            Check(Car.transform.position.magnitude < 900 && Vector3.Distance(Me.transform.position, Car.transform.position) < 7, "close to the middle, beside the truck");
            yield return Shot("n_far_again");
        }

        /// Drives on from a place along the first road that leaves it ahead.
        IEnumerator Ahead(Country.Spot spot, float cruise, float seconds)
        {
            int end = Vector3.Dot(Car.transform.forward, new Vector3(spot.Dir.x, 0, spot.Dir.y)) > 0 ? 1 : 0;
            var next = Places.Country.Neighbours(spot.Id).First(n => Country.EndOf(spot.Id, n.to) == end).place;
            Fresh();
            var kept = main;
            main = new TestRoute(spot.Id, next.Id);
            yield return Lap(cruise, seconds, (slide, loose) => Check(loose <= .7f, $"stayed on the road ({loose:0.00})"));
            main = kept;
            yield return Outside("n_ahead", new Vector3(-7, 4, -9), new Vector3(0, 1, 2));
        }

        /// Loaded, from the road up to the pasture.
        IEnumerator HillTrip()
        {
            var hill = Track;
            var goal = Middle(Places.Country.SpotOf(hill.Ids[1]));
            int n = hill.Length;
            bool up = role == "landhill"; // the other one comes from the far side
            int near = hill.Nearest(goal.Local), first = up ? Mathf.Max(3, near - 300) : Mathf.Min(n - 4, near + 300);
            yield return Climb(0);
            yield return OnRoad();
            int by = up ? 1 : -1;
            Vector3 d = hill.Points[first + by] - hill.Points[first];
            yield return Place(hill.Points[first], Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 5);
            var goods = new[] { Cargo.DevLoad(ItemKind.Fridge, new Vector2(-.6f, -.4f)), Cargo.DevLoad(ItemKind.Melons, new Vector2(.65f, -.4f)), Cargo.DevLoad(ItemKind.Eggs, new Vector2(0, -1.7f)) };
            foreach (var g in goods) Cargo.ServerStrap(g);
            float fuel = Car.Fuel, t0 = Time.time, still = 0, off = 0, slow = 99, way = 0;
            var was = WorldPoint.Of(Car.transform.position);
            chauffeur = 10;
            StartCoroutine(Chauffeur(1));
            while (Vector3.Distance(Car.transform.position, goal.Local) > 24 && Time.time < t0 + 210 && still < 6)
            {
                yield return null;
                way += Went(was, was = WorldPoint.Of(Car.transform.position));
                if (Time.time > t0 + 5) slow = Mathf.Min(slow, Car.ForwardSpeed);
                still = Car.ForwardSpeed < 1 && Time.time > t0 + 5 ? still + Time.deltaTime : 0;
                Vector3 o = Car.transform.position - RoadPath.Instance.Nearest(Car.transform.position, out _);
                off = Mathf.Max(off, new Vector2(o.x, o.z).magnitude);
            }
            chauffeur = 0;
            Check(Vector3.Distance(Car.transform.position, goal.Local) < 25, $"reached the pasture after {Time.time - t0:0} s and {way:0} m, slowest {slow * 3.6f:0} km/h");
            Check(off < 6, $"stayed on the track (at most {off:0.0} m from its middle)");
            Check(Me.Bed == Car && goods.All(g => g && g.InBed), "I and the goods are still on the bed");
            Log($"HANDLING track to the pasture at 36 km/h: {string.Join(", ", goods.Select(g => $"{g.Kind} {g.Amount * 100:0}%"))}, fuel {fuel - Car.Fuel:0.0} l, tyres {string.Join(" ", Enumerable.Range(0, 4).Select(i => Car.Damage.Tyre(i).ToString("0.00")))}");
            yield return Until(() => Car.Velocity.magnitude < .3f, 9, "stopped");
            yield return Outside(role, new Vector3(-6.5f, 3.2f, 8), new Vector3(0, 1.2f, -1));
        }
    }
}
#endif
