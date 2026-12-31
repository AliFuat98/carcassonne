#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Yol
{
    /// The bed of the truck: loading, holding, tying down, falling off, handing in.
    ///   bed: one player does every step by hand. bedride1-3: goods loose, held and tied down at three speeds.
    ///   bedtrip and bedtriptied: the whole way from the village to the petrol station.
    ///   haul and hauljoin: the host drives, a friend on another computer holds.
    public partial class AutoTest
    {
        CarCargo Cargo => Car.Cargo;

        IEnumerator BedTest()
        {
            if (role == "hauljoin") { yield return new WaitForSeconds(2); GameSession.Instance.JoinLan("127.0.0.1"); }
            else GameSession.Instance.HostLan();
            yield return Until(() => Me && Item.All.Count > 10, 15, "in the game");
            yield return new WaitForSeconds(1.2f);
            if (role == "bed") yield return BedSteps();
            else if (role.StartsWith("bedtrip")) yield return Trip(role == "bedtriptied");
            else if (role.StartsWith("bedride")) yield return BedSpeeds(new[] { 10f, 14f, 18f }[role[^1] - '1']);
            else yield return Haul(role == "haul");
        }

        /// The test drives while its player stands on the bed. Runs until chauffeur is 0.
        float chauffeur;

        IEnumerator Chauffeur()
        {
            var road = RoadPath.Instance;
            int n = road.Points.Length, start = road.Nearest(Car.transform.position);
            int dir = Vector3.Dot(road.Points[(start + 1) % n] - road.Points[start], Car.transform.forward) > 0 ? 1 : -1;
            Car.DevDriven = true;
            Car.Drive(Vector2.zero, false);
            yield return new WaitForFixedUpdate();
            yield return null;
            while (chauffeur > 0)
            {
                int i = road.Nearest(Car.transform.position);
                Vector3 t = Car.transform.InverseTransformPoint(road.Points[(i + dir * (Car.ForwardSpeed > 15 ? 3 : 2) + n) % n]);
                Car.Drive(new Vector2(Mathf.Clamp(Mathf.Atan2(t.x, t.z) * 2.4f, -1, 1), Mathf.Clamp((chauffeur - Car.ForwardSpeed) * .5f, -1, 1)), false);
                yield return null;
            }
            while (Car.ForwardSpeed > .4f) { Car.Drive(Vector2.down * .3f, false); yield return null; }
            Car.Drive(Vector2.zero, true);
            Car.DevDriven = false;
        }

        /// Holds like a person: sees the lean a quarter of a second late and pushes against it with the mouse.
        IEnumerator HoldOn(Item it, Func<bool> until, float skill = 1)
        {
            var seen = new System.Collections.Generic.Queue<(float t, Vector2 lean)>();
            Vector2 lean = default;
            grips = slips = 0;
            worstLean = 0;
            bool had = false;
            float told = 0, began = Time.time;
            while (!until() && it && it.InBed && Me.Bed)
            {
                if (Me.Rider.Holding != it)
                {
                    if (had) { slips++; had = false; seen.Clear(); lean = default; }
                    next.Hold = false;
                    if (it.Bed.Fallen != 0) break;
                    Me.LookAt(it.Trigger.bounds.center + Vector3.up * .1f);
                    if (Me.Target && Me.Target.Item == it) { next.Interact = next.Hold = true; yield return null; next.Hold = true; }
                    if (Me.Rider.Holding == it) { had = true; grips++; }
                    yield return null;
                    continue;
                }
                if (!had) { had = true; grips++; }
                next.Hold = true;
                if (Me.Rider.Lean.magnitude > .8f && Time.time > told + 1) { told = Time.time; Log($"HANDLING lean {Me.Rider.Lean} after {Time.time - began:0.0} s, pull {Me.Rider.DevForce}, truck {Car.ForwardSpeed * 3.6f:0} km/h, seen {lean}, yaw {Me.ViewYaw:0}, {1 / Time.deltaTime:0} fps"); }
                seen.Enqueue((Time.time, Me.Rider.Lean));
                while (seen.Count > 0 && seen.Peek().t < Time.time - .25f) lean = seen.Dequeue().lean;
                worstLean = Mathf.Max(worstLean, Me.Rider.Lean.magnitude);
                Vector3 push = Quaternion.Euler(0, -Me.ViewYaw, 0) * new Vector3(-lean.x, 0, -lean.y);
                next.Look = new Vector2(push.x, push.z) * (150 * skill * Time.deltaTime);
                yield return null;
            }
            next.Hold = false;
        }

        int grips, slips;
        float worstLean;

        Item[] Loaded => Item.All.Where(i => Cargo.Has(i)).ToArray();

        IEnumerator BedSpeeds(float cruise)
        {
            yield return Go(Car.transform.TransformPoint(new Vector3(0, 0, -4.7f)));
            yield return Climb(0);
            foreach (string how in new[] { "loose", "held", "tied" })
            {
                chauffeur = 0;
                foreach (var it in Loaded) it.NetworkObject.Despawn();
                yield return OnRoad();
                var goods = new[]
                {
                    Cargo.DevLoad(ItemKind.Fridge, new Vector2(0, -1.2f)), Cargo.DevLoad(ItemKind.Eggs, new Vector2(-.7f, -.4f)), Cargo.DevLoad(ItemKind.Eggs, new Vector2(.7f, -2.4f)),
                    Cargo.DevLoad(ItemKind.Melons, new Vector2(.65f, -.4f)), Cargo.DevLoad(ItemKind.Melons, new Vector2(-.6f, -2.6f))
                };
                yield return Tread(0, -1.95f);
                if (how == "tied") for (int i = 0; i < 3; i++) Cargo.ServerStrap(goods[i]);
                chauffeur = cruise;
                StartCoroutine(Chauffeur());
                float t0 = Time.time, tipped = 0, pull = 0, hard = 0, moved = 0;
                Vector3 slow = default, last = Me.Rider.Feet;
                bool known = false;
                if (how == "held") StartCoroutine(HoldOn(goods[0], () => Time.time > t0 + 17));
                while (Time.time < t0 + 17)
                {
                    yield return new WaitForFixedUpdate();
                    Vector3 f = CarCargo.Pull(Car, new Vector3(0, CarCargo.Floor, -1.8f), ref slow, ref known, Time.fixedDeltaTime);
                    float side = new Vector2(f.x, f.z).magnitude;
                    pull = Mathf.Max(pull, side);
                    if (side > 4) hard += Time.fixedDeltaTime;
                    if (tipped == 0 && goods[0] && goods[0].InBed && goods[0].Bed.Fallen != 0) tipped = Time.time - t0;
                    moved += Vector3.Distance(last, Me.Rider.Feet);
                    last = Me.Rider.Feet;
                }
                Log($"HANDLING {how} at {cruise * 3.6f:0} km/h, 17 s: hardest pull {pull:0.0}, {hard:0.0} s above 4; fridge {(tipped > 0 ? $"fell after {tipped:0} s" : "stands")}; whole: {string.Join(", ", goods.Select(g => g ? $"{g.Kind} {g.Amount * 100:0}%{(g.InBed ? "" : " ON THE ROAD")}{(g.Bed.Strap > 0 ? $" strap {g.Bed.Strap}" : "")}" : "gone"))}; worth {goods.Sum(g => g ? g.Info.Worth(g.Amount) : 0)} of 320 lira; " +
                    $"I was carried {moved:0.0} m{(how == "held" ? $"; gripped {grips}, slipped {slips} times, lean at most {worstLean:0.00}" : "")}");
                if (how == "held") { yield return Outside("b_road_held", new Vector3(-3.6f, 3.4f, -5.4f), new Vector3(0, 1.7f, -1.4f)); heldWhole = goods[0].Amount; }
                if (how == "loose") looseWhole = goods[0].Amount;
                Check(Me.Bed == Car, "still on the bed");
                chauffeur = 0;
                yield return Until(() => Car.Velocity.magnitude < .3f, 9, "stopped");
            }
            if (cruise is > 12 and < 16) Check(heldWhole >= looseWhole, $"holding the fridge helps ({heldWhole * 100:0}% against {looseWhole * 100:0}%)");
        }

        IEnumerator Trip(bool tied)
        {
            yield return Climb(0);
            yield return OnRoad();
            var goods = new[] { Cargo.DevLoad(ItemKind.Eggs, new Vector2(-.7f, -.4f)), Cargo.DevLoad(ItemKind.Melons, new Vector2(.65f, -.4f)), Cargo.DevLoad(ItemKind.Eggs, new Vector2(0, -1.2f)) };
            if (tied) foreach (var g in goods) Cargo.ServerStrap(g);
            chauffeur = 14;
            StartCoroutine(Chauffeur());
            float t0 = Time.time, still = 0;
            Vector3 goal = Station.Instance.transform.position;
            while (Vector3.Distance(Car.transform.position, goal) > 24 && Time.time < t0 + 100 && still < 5)
            {
                yield return null;
                still = Car.ForwardSpeed < 1 && Time.time > t0 + 5 ? still + Time.deltaTime : 0;
            }
            Check(Vector3.Distance(Car.transform.position, goal) <= 24, $"reached the petrol station after {Time.time - t0:0} s");
            chauffeur = 0;
            yield return Until(() => Car.Velocity.magnitude < .3f, 9, "stopped");
            Log($"HANDLING whole trip at 50 km/h, {(tied ? "tied" : "loose")}: {string.Join(", ", goods.Select(g => $"{g.Kind} {g.Amount * 100:0}% strap {g.Bed.Strap}"))}, fuel {Car.Fuel:0.0}");
        }

        float heldWhole, looseWhole;

        IEnumerator BedSteps()
        {
            var village = GameObject.Find("Village").transform;
            yield return From("b_village", village.TransformPoint(new Vector3(9, 5, 15)), village.TransformPoint(new Vector3(0, 1, 0)));
            yield return From("b_truck", Car.transform.TransformPoint(new Vector3(5.5f, 2.6f, -7)), Car.transform.TransformPoint(new Vector3(0, 1.2f, -.5f)));

            // tailgate, goods from the stall, onto the bed
            yield return Go(Car.transform.TransformPoint(new Vector3(0, 0, -4.9f)));
            yield return Use(() => Car.GateHandle.position, "Kasa kapağını aç");
            yield return Until(() => Car.GateOpen, 1, "tailgate open");
            yield return new WaitForSeconds(1);
            yield return Shot("b_gate");
            Me.LookAt(Me.transform.position + Vector3.up);
            var carried = new System.Collections.Generic.List<Item>();
            foreach (var kind in new[] { ItemKind.Melons, ItemKind.Eggs, ItemKind.Melons })
            {
                var it = Nearest(kind);
                Check(it, "the village has " + kind);
                if (!it) continue;
                Vector3 away = Vector3.ProjectOnPlane(Car.transform.position - it.transform.position, Vector3.up).normalized;
                yield return Go(it.transform.position + away * 1.1f);
                yield return Use(() => it.Trigger.bounds.center, it.Info.Take);
                yield return Until(() => Me.Inventory.Hands == it, 1, "carrying " + kind);
                yield return new WaitForSeconds(.6f);
                if (carried.Count < 2)
                {
                    yield return Shot("b_carry_" + kind);
                    Transform b = Me.transform;
                    yield return From("b_carry_out_" + kind, b.position + b.forward * 1.9f + b.right * 1.2f + Vector3.up * 1.5f, b.position + Vector3.up * .9f);
                }
                yield return Go(Car.transform.TransformPoint(new Vector3(carried.Count * .7f - .7f, 0, -4.7f)));
                yield return Use(() => Car.transform.TransformPoint(new Vector3(carried.Count * .5f - .5f, 1.9f, -3.7f)), "Kasaya yükle");
                yield return Until(() => it.InBed && Cargo.Has(it), 1, kind + " is on the bed");
                carried.Add(it);
            }
            Check(Cargo.Count == 3, $"three on the bed ({Cargo.Count})");
            yield return From("b_loaded", Car.transform.TransformPoint(new Vector3(1.8f, 2.8f, -6.8f)), Car.transform.TransformPoint(new Vector3(0, 1.2f, -2.4f)));

            // up, lift one and put it down further in, tie it
            yield return Climb(0);
            var one = carried[1];
            yield return new WaitForSeconds(.4f);
            yield return Until(() => { Me.LookAt(one.Trigger.bounds.center); return Me.Target && Me.Target.Item == one; }, 3, "sees the eggs");
            Check(Me.LiftText != null && Me.StrapText == "kayışla bağla", $"can lift and tie ({Me.Prompt}, {Me.LiftText}, {Me.StrapText})");
            yield return Shot("b_eggs");
            next.Use = true;
            yield return Until(() => Me.Inventory.Hands == one, 1, "lifted from the bed");
            yield return Tread(0, -1.2f);
            Me.LookAt(Car.transform.TransformPoint(new Vector3(0, 1.4f, 0)));
            yield return Until(() => Me.Prompt == "Buraya koy", 2, $"can put it down ({Me.Prompt})");
            next.Interact = true;
            yield return Until(() => one.InBed && one.Bed.At.y > -1.1f, 1, "put down in front of the feet");
            yield return Until(() => { Me.LookAt(one.Trigger.bounds.center); return Me.Target && Me.Target.Item == one; }, 3, "sees it there");
            next.Engine = true;
            yield return Until(() => one.Bed.Strap > 90, 1, "tied down");
            Check(Cargo.FreeStraps == 2, "two straps left");
            yield return new WaitForSeconds(.3f);
            yield return Shot("b_strap");

            // the friend's view: fridge in the middle, held on a drive
            foreach (var it in Loaded) it.NetworkObject.Despawn();
            var fridge = Cargo.DevLoad(ItemKind.Fridge, new Vector2(0, -1.0f));
            yield return Tread(0, -1.95f);
            yield return Until(() => { Me.LookAt(fridge.Trigger.bounds.center); return Me.Target && Me.Target.Item == fridge; }, 3, "sees the fridge");
            yield return Shot("b_fridge");
            yield return Tread(0, -2.9f);
            yield return Use(() => Car.transform.TransformPoint(new Vector3(0, 1.4f, CarCargo.Back)), "Kapağı kapat");
            yield return Until(() => !Car.GateOpen, 1, "tailgate closed from the bed");
            yield return Tread(0, -1.95f);
            yield return OnRoad();
            chauffeur = 11;
            StartCoroutine(Chauffeur());
            float t0 = Time.time;
            StartCoroutine(HoldOn(fridge, () => Time.time > t0 + 12));
            yield return new WaitForSeconds(6);
            Check(Me.Rider.Holding == fridge, "holding the fridge");
            yield return Shot("b_hold");
            yield return Outside("b_hold_out", new Vector3(-3.4f, 3.2f, -3.6f), new Vector3(0, 1.8f, -1.4f));
            yield return Outside("b_hold_far", new Vector3(-6, 3.6f, 6), new Vector3(0, 1.4f, -.6f));
            yield return new WaitForSeconds(6);
            Check(fridge.Bed.Fallen == 0 && fridge.Amount > .95f, $"held fridge arrives whole at 40 km/h ({fridge.Amount * 100:0}%)");

            // tips over when nobody holds it, can be stood up again
            chauffeur = 0;
            yield return Until(() => Car.Velocity.magnitude < .3f, 9, "stopped gently");
            yield return new WaitForSeconds(.5f);
            Check(fridge.Bed.Fallen == 0, "still standing after a gentle stop");
            CarCargo.DevPull = Vector3.right * 6;
            for (int i = 0; i < 60 && fridge.Bed.Fallen == 0; i++) yield return new WaitForFixedUpdate();
            CarCargo.DevPull = Vector3.zero;
            Check(fridge.Bed.Fallen != 0 && fridge.Amount < .95f, $"unheld fridge tipped over in a shove ({fridge.Amount * 100:0}%)");
            yield return new WaitForSeconds(1);
            yield return Shot("b_fallen");
            yield return Outside("b_fallen_out", new Vector3(-3.4f, 3.4f, -3.6f), new Vector3(0, 1.4f, -1.2f));
            if (fridge.Bed.Fallen != 0)
            {
                yield return Tread(Me.Rider.Feet.x, -2.6f, .25f);
                yield return Hold(() => fridge.Trigger.bounds.center, $"{fridge.Name} devrik, dikelt", () => fridge.Bed.Fallen == 0);
            }

            // off the back with the tailgate open
            foreach (var it in Loaded) it.NetworkObject.Despawn();
            if (!Car.GateOpen) Car.ServerToggleGate();
            var melons = Cargo.DevLoad(ItemKind.Melons, new Vector2(.5f, -3.2f));
            yield return Tread(-.6f, -.8f, .2f);
            CarCargo.DevPull = Vector3.back * 6;
            for (int i = 0; i < 90 && melons.InBed; i++) yield return new WaitForFixedUpdate();
            CarCargo.DevPull = Vector3.zero;
            yield return Until(() => melons.Place.Where == ItemWhere.Ground && melons.Place.Settled, 12, "melons slid off the open tailgate onto the road");
            Check(melons.Amount is > .1f and < .95f, $"damaged but not gone ({melons.Amount * 100:0}%)");
            yield return From("b_road", melons.transform.position + new Vector3(1.6f, 1.2f, 1.6f), melons.transform.position);
            Car.Drive(Vector2.zero, true);
            yield return new WaitForSeconds(2);

            // walking off the end
            float end = Time.time + 6;
            while (Me.Bed && Time.time < end)
            {
                Vector3 m = Quaternion.Euler(0, -Me.ViewYaw, 0) * Vector3.back;
                next.Move = new Vector2(m.x, m.z);
                yield return null;
            }
            next.Move = Vector2.zero;
            Check(!Me.Bed, "walked off the open end");
            yield return new WaitForSeconds(1);

            // hand in: not where it came from, but in the other place
            yield return Go(melons.transform.position + Vector3.right * 1.1f);
            yield return Use(() => melons.Trigger.bounds.center, melons.Info.Take);
            yield return Until(() => Me.Inventory.Hands == melons, 1, "picked up from the road");
            int money = Trade.Instance.Money;
            var home = Station.Instance.Depots[0].transform;
            yield return Go(home.position + (Car.transform.position - home.position).normalized * .2f + home.forward * 1.3f);
            yield return Look(() => home.position, "Bu mal buranın, Benzinlik alır", false);
            yield return Shot("b_depot_home");
            var there = Station.Instance.Depots[1].transform;
            yield return Go(there.position + there.forward * 1.3f);
            int pay = melons.Info.Worth(melons.Amount);
            yield return Look(() => there.position, $"Teslim et: {melons.Name}, %{melons.Amount * 100:0} sağlam, {pay} lira", true);
            yield return Shot("b_depot");
            yield return From("b_depot_out", there.position + there.forward * 5 + there.right * 2 + Vector3.up * 1.4f, there.position);
            next.Interact = true;
            yield return Until(() => Trade.Instance.Money == money + pay && !Me.Inventory.Hands, 2, $"paid {pay} lira");
            yield return Shot("b_paid");
        }

        /// What the goods feel on this computer: a passenger's copy of the truck must not shake more than the driver's.
        IEnumerator Feel(float seconds)
        {
            Vector3 slow = default;
            bool known = false;
            float most = 0, sum = 0, hard = 0;
            int n = 0;
            for (float end = Time.time + seconds; Time.time < end; n++)
            {
                yield return null;
                Vector3 f = CarCargo.Pull(Car, new Vector3(0, CarCargo.Floor, -1), ref slow, ref known, Time.deltaTime);
                float side = new Vector2(f.x, f.z).magnitude;
                most = Mathf.Max(most, side);
                sum += side;
                if (side > 4) hard += Time.deltaTime;
            }
            Log($"HANDLING pull on the bed ({(Car.IsOwner ? "own physics" : "synced")}): average {sum / n:0.00}, at most {most:0.0}, {hard:0.0} s above 4");
        }

        IEnumerator Haul(bool host)
        {
            yield return Until(() => Player.All.Count == 2, 25, "two players");
            var pal = Player.All.First(p => p != Me);
            if (host)
            {
                yield return GetIn(0, false);
                yield return Until(() => pal.Bed == Car, 30, "friend is on the bed");
                yield return OnRoad();
                var fridge = Cargo.DevLoad(ItemKind.Fridge, new Vector2(0, -1.0f));
                var other = Cargo.DevLoad(ItemKind.Eggs, new Vector2(-.7f, -.4f));
                yield return Until(() => pal.Rider.Holding == fridge, 15, "friend holds the fridge here too");
                float most = 0;
                StartCoroutine(Lap(11, 15, (_, _) => { }));
                StartCoroutine(Feel(14));
                for (float end = Time.time + 15; Time.time < end;) { most = Mathf.Max(most, pal.Rider.Lean.magnitude); yield return null; }
                Check(most > .05f, $"its lean arrives here (at most {most:0.00})");
                Check(fridge.Bed.Fallen == 0 && fridge.Amount > .9f, $"friend kept it standing ({fridge.Amount * 100:0}%), eggs {other.Amount * 100:0}%");
                yield return LookSide(138, 4);
                yield return Shot("h_behind");
                next.Move = Vector2.down * .4f; // gently: a full stop throws the fridge out of anybody's hands
                yield return Until(() => Car.ForwardSpeed < .4f, 12, "stopped");
                (next.Move, next.Handbrake) = (Vector2.zero, true);
                yield return Until(() => Player.All.Count == 1, 40, "friend is done");
                yield return new WaitForSeconds(.5f);
                Check(Loaded.Length >= 1, "goods stay on the bed");
                yield break;
            }
            yield return Climb(0);
            yield return Tread(0, -1.95f);
            yield return Until(() => Loaded.Any(i => i.Kind == ItemKind.Fridge), 20, "goods are here too");
            var mine = Loaded.First(i => i.Kind == ItemKind.Fridge);
            float t0 = Time.time;
            StartCoroutine(HoldOn(mine, () => Time.time > t0 + 18));
            yield return Until(() => Car.Velocity.magnitude > .5f, 10, "truck sets off here too");
            StartCoroutine(Feel(14));
            yield return new WaitForSeconds(4);
            StartCoroutine(Ride(8));
            yield return new WaitForSeconds(4);
            yield return Shot("h_hold");
            yield return Outside("h_out", new Vector3(3.4f, 3.2f, -3.6f), new Vector3(0, 1.8f, -1.4f));
            yield return Until(() => Time.time > t0 + 18, 30, "drive over");
            Log($"HANDLING friend at 40 km/h: gripped {grips}, slipped {slips} times, lean at most {worstLean:0.00}, fridge {mine.Amount * 100:0}%");
            yield return Until(() => Car.Velocity.magnitude < .2f, 15, "truck stopped here too");
            yield return Until(() => { Me.LookAt(mine.Trigger.bounds.center); return Me.Target && Me.Target.Item == mine; }, 3, "sees the fridge");
            next.Engine = true;
            yield return Until(() => mine.Bed.Strap > 90, 2, "tied it down");
            yield return new WaitForSeconds(.3f);
            yield return Shot("h_strap");
            next.Use = true;
            yield return Until(() => Me.Inventory.Hands == mine, 2, "and lifted it");
            yield return Until(() => Me.Prompt == "Buraya koy", 2, "place for it");
            next.Interact = true;
            yield return Until(() => mine.InBed, 2, "and put it down again");
        }
    }
}
#endif
