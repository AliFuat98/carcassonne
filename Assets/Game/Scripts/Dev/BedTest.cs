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
    ///   hands: the driver's grip on the wheel and on the gear lever, seen from close by.
    ///   porter: a fridge on the back, and choosing where it goes.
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
            else if (role == "hands") yield return HandsTest();
            else if (role == "porter") yield return PorterTest();
            else if (role.StartsWith("bedtrip")) yield return Trip(role == "bedtriptied");
            else if (role.StartsWith("bedride")) yield return BedSpeeds(new[] { 10f, 14f, 18f }[role[^1] - '1']);
            else yield return Haul(role == "haul");
        }

        /// The test drives while its player stands on the bed. Runs until chauffeur is 0.
        float chauffeur;

        /// which: number of the road, 0 is the main one.
        IEnumerator Chauffeur(int which = 0)
        {
            var road = RoadPath.Instance.Roads[which];
            int n = road.points.Length;
            int Nearest(Vector3 p) => Enumerable.Range(0, n).OrderBy(i => (road.points[i] - p).sqrMagnitude).First();
            // where the road ends it goes on aiming at the last point
            int Step(int i, int by) => road.closed ? (i + by + n) % n : Mathf.Clamp(i + by, 0, n - 1);
            int start = Nearest(Car.transform.position);
            int dir = Vector3.Dot(road.points[Step(start, 1)] - road.points[Step(start, -1)], Car.transform.forward) > 0 ? 1 : -1;
            Car.DevDriven = true;
            Car.Drive(Vector2.zero, false);
            yield return new WaitForFixedUpdate();
            yield return null;
            while (chauffeur > 0)
            {
                int i = Nearest(Car.transform.position);
                Vector3 t = Car.transform.InverseTransformPoint(road.points[Step(i, dir * (Car.ForwardSpeed > 15 ? 3 : 2))]);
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
            Trade.Instance.DevMoney(500);
            foreach (var kind in new[] { ItemKind.Melons, ItemKind.Eggs, ItemKind.Melons })
            {
                var it = Nearest(kind);
                Check(it, "the village has " + kind);
                if (!it) continue;
                Vector3 away = Vector3.ProjectOnPlane(Car.transform.position - it.transform.position, Vector3.up).normalized;
                yield return Go(it.transform.position + away * 1.1f);
                yield return Use(() => it.Trigger.bounds.center, $"{it.Info.Take}, {Trade.Instance.PriceOf(it)} lira");
                yield return Until(() => Me.Inventory.Hands == it, 1, "carrying " + kind);
                yield return new WaitForSeconds(.6f);
                if (carried.Count < 2)
                {
                    yield return Shot("b_carry_" + kind);
                    Transform b = Me.transform;
                    yield return From("b_carry_out_" + kind, b.position + b.forward * 1.9f + b.right * 1.2f + Vector3.up * 1.5f, b.position + Vector3.up * .9f);
                }
                yield return Go(Car.transform.TransformPoint(new Vector3(carried.Count * .7f - .7f, 0, -4.7f)));
                var goal = new Vector2(carried.Count * .7f - .7f, -2.2f - .4f * carried.Count);
                yield return Until(() => { Me.LookAt(Floor(goal)); return Me.Prompt == "Kasaya yükle"; }, 3, "can load it");
                if (carried.Count == 1) yield return Shot("b_load");
                Me.LookAt(Floor(goal));
                next.Interact = true;
                yield return Until(() => it.InBed && Cargo.Has(it), 1, kind + " is on the bed");
                Check(Vector2.Distance(it.Bed.At, goal) < .15f, $"it stands where I pointed ({it.Bed.At} for {goal})");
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
            yield return PutDown(one, new Vector2(.6f, -.5f), 1, "b_choose");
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
            int money = Me.Inventory.Money;
            var home = Station.Instance.Depots[0].transform;
            yield return Go(home.position + (Car.transform.position - home.position).normalized * .2f + home.forward * 1.3f);
            yield return Look(() => home.position, $"Geri ver: {melons.Name}, %{melons.Amount * 100:0} sağlam, {Trade.Instance.Offer(melons, 0)} lira", true);
            yield return Shot("b_depot_home");
            var there = Station.Instance.Depots[1].transform;
            yield return Go(there.position + there.forward * 1.3f);
            int pay = Trade.Instance.Offer(melons, 1);
            yield return Look(() => there.position, $"Sat: {melons.Name}, %{melons.Amount * 100:0} sağlam, {pay} lira", true);
            yield return Shot("b_depot");
            yield return From("b_depot_out", there.position + there.forward * 5 + there.right * 2 + Vector3.up * 1.4f, there.position);
            next.Interact = true;
            yield return Until(() => Me.Inventory.Money == money + pay && !Me.Inventory.Hands, 2, $"paid {pay} lira");
            yield return Shot("b_paid");
        }

        Vector3 Floor(Vector2 at) => Car.transform.TransformPoint(new Vector3(at.x, CarCargo.Floor, at.y));

        /// On the bed, with goods in the hands: turns them, points at a place and lets go.
        IEnumerator PutDown(Item it, Vector2 goal, int turns, string shot)
        {
            yield return Until(() => { Me.LookAt(Floor(goal)); return Me.Prompt == "Buraya koy"; }, 3, $"can put it down ({Me.Prompt})");
            byte before = Me.PutTurn;
            for (int i = 0; i < turns; i++) { next.Recover = true; yield return null; yield return null; }
            Check(Me.PutTurn == ((before + turns) & 3), "turned it");
            for (int i = 0; i < 12; i++) { Me.LookAt(Floor(goal)); yield return null; }
            if (shot != null) yield return Shot(shot);
            byte turn = Me.PutTurn;
            next.Interact = true;
            yield return Until(() => it.InBed, 1, "put down");
            Check(Vector2.Distance(it.Bed.At, goal) < .12f && it.Bed.Turn == turn, $"exactly where I pointed ({it.Bed.At} for {goal})");
        }

        /// A fridge from the ground onto the back, onto the bed and down again.
        IEnumerator PorterTest()
        {
            Car.ServerToggleGate();
            yield return Go(Car.transform.TransformPoint(new Vector3(3, 0, -6.5f)));
            var fridge = Item.ServerSpawn(Station.Instance.ItemPrefab, ItemKind.Fridge, Me.transform.position + Me.transform.forward * 1.3f, Me.transform.rotation);
            yield return new WaitForSeconds(.4f);
            yield return Use(() => fridge.Trigger.bounds.center, fridge.Info.Take);
            yield return Until(() => Me.Inventory.Hands == fridge, 1, "fridge on the back");
            yield return new WaitForSeconds(.9f);
            Transform b = Me.transform;
            Me.LookAt(b.position + b.forward * 6 + Vector3.up * 1.2f);
            yield return Shot("p_view");
            Me.LookAt(b.position + b.forward * .6f);
            yield return null;
            yield return Shot("p_view_down");
            yield return From("p_front", b.position + b.forward * 2.3f + b.right * 1.3f + Vector3.up * 1.5f, b.position + Vector3.up * .95f);
            yield return From("p_side", b.position + b.right * 3 + Vector3.up * 1.2f, b.position + Vector3.up * .95f);
            yield return From("p_back", b.position - b.forward * 2.4f + b.right * 1.6f + Vector3.up * 1.7f, b.position + Vector3.up * .95f);
            Me.LookAt(Camera.main.transform.position + b.right * 5);
            next.Move = Vector2.up;
            yield return new WaitForSeconds(.6f);
            shotCamera = () => (b.position + b.right * 2.8f + b.forward + Vector3.up * 1.3f, b.position + Vector3.up * .95f);
            Me.Body.SetOwnerView(false);
            yield return Shot("p_walk");
            shotCamera = null;
            Me.Body.SetOwnerView(true);
            next.Move = Vector2.zero;

            // from the ground: first where it is free, then where nothing fits any more
            yield return Go(Car.transform.TransformPoint(new Vector3(0, 0, -4.7f)));
            var goal = new Vector2(-.5f, -2.6f);
            yield return Until(() => { Me.LookAt(Floor(goal)); return Me.Prompt == "Kasaya yükle"; }, 3, "can load the fridge");
            for (int i = 0; i < 12; i++) { Me.LookAt(Floor(goal)); yield return null; }
            yield return Shot("p_load");
            yield return Outside("p_load_out", new Vector3(3.2f, 3.0f, -6.4f), new Vector3(0, 1.4f, -3.2f));
            next.Interact = true;
            yield return Until(() => fridge.InBed, 1, "loaded");
            Check(Vector2.Distance(fridge.Bed.At, goal) < .12f, $"where I pointed ({fridge.Bed.At} for {goal})");
            var row = new[] { new Vector2(.55f, -2.0f), new Vector2(.55f, -2.8f), new Vector2(-.5f, -1.8f), new Vector2(.1f, -3.25f) }.Select(p => Cargo.DevLoad(ItemKind.Fridge, p)).ToArray();
            yield return new WaitForSeconds(.5f);
            var eggs = Item.ServerSpawn(Station.Instance.ItemPrefab, ItemKind.Fridge, Me.transform.position, Me.transform.rotation);
            eggs.ServerPut(ItemWhere.Hands, Me.NetworkObjectId);
            yield return Look(() => Floor(new Vector2(.1f, -3.3f)), "Burada yer yok", false);
            for (int i = 0; i < 12; i++) yield return null;
            yield return Shot("p_full");
            yield return Outside("p_full_out", new Vector3(3.2f, 3.4f, -6.4f), new Vector3(0, 1.4f, -3.2f));
            next.Interact = true;
            yield return new WaitForSeconds(.4f);
            Check(Me.Inventory.Hands == eggs, "nothing happens on a full bed");
            foreach (var it in row) it.NetworkObject.Despawn();
            eggs.NetworkObject.Despawn();

            // up on the bed: lift it, move it flush into a corner, turned
            yield return Climb(.5f);
            yield return Tread(.5f, -1.2f);
            yield return Until(() => { Me.LookAt(fridge.Trigger.bounds.center); return Me.Target && Me.Target.Item == fridge; }, 3, "sees the fridge");
            next.Use = true;
            yield return Until(() => Me.Inventory.Hands == fridge, 1, "lifted it from the bed");
            yield return new WaitForSeconds(.8f);
            yield return PutDown(fridge, new Vector2(-.35f, -.6f), 1, "p_bed");
            yield return Outside("p_bed_out", new Vector3(3.2f, 3.4f, -4.4f), new Vector3(0, 1.6f, -1.2f));
            var mate = Cargo.DevLoad(ItemKind.Eggs, new Vector2(.6f, -2.4f));
            yield return new WaitForSeconds(.3f);
            yield return Until(() => { Me.LookAt(mate.Trigger.bounds.center); return Me.Target && Me.Target.Item == mate; }, 3, "sees the eggs");
            next.Use = true;
            yield return Until(() => Me.Inventory.Hands == mate, 1, "lifted the eggs");
            // at the foot of the fridge: they stand flush against it
            yield return Until(() => { Me.LookAt(Car.transform.TransformPoint(new Vector3(-.2f, 1.5f, -.97f))); return Me.Prompt == "Buraya koy"; }, 3, "place beside the fridge");
            for (int i = 0; i < 12; i++) yield return null;
            yield return Shot("p_flush");
            next.Interact = true;
            yield return Until(() => mate.InBed, 1, "put down");
            Vector2 room = mate.Bed.HalfOf(mate.Info) + fridge.Bed.HalfOf(fridge.Info), off = mate.Bed.At - fridge.Bed.At;
            float gap = Mathf.Max(Mathf.Abs(off.x) - room.x, Mathf.Abs(off.y) - room.y);
            Check(gap is > -.01f and < .02f, $"flush against the fridge (gap {gap * 100:0.0} cm)");
        }

        static Transform Bone(Player p, string name) => p.Body.GetComponentsInChildren<Transform>(true).First(t => t.name == name && !t.GetComponent<Renderer>());

        IEnumerator HandsTest()
        {
            yield return GetIn(0, false);
            yield return OnRoad();
            next.Handbrake = true;
            Transform wheel = Car.SteeringWheel;
            var hands = new[] { Bone(Me, "Hand_L"), Bone(Me, "Hand_R") };
            var at = new Vector3[2];
            yield return new WaitForSeconds(.6f);
            for (int i = 0; i < 2; i++) at[i] = wheel.InverseTransformPoint(hands[i].position);
            float slip = 0, turned = 0;
            foreach (float steer in new[] { 0f, -1f, 1f, -1f, .5f, 0f })
            {
                for (float end = Time.time + 1.1f; Time.time < end;)
                {
                    next.Move = new Vector2(steer, 0);
                    next.Handbrake = true;
                    yield return null;
                    // measured after everybody has moved
                    yield return new WaitForEndOfFrame();
                    for (int i = 0; i < 2; i++) slip = Mathf.Max(slip, Vector3.Distance(wheel.InverseTransformPoint(hands[i].position), at[i]) * wheel.lossyScale.x);
                    turned = Mathf.Max(turned, Mathf.Abs(Car.SteeringWheelAngle));
                }
                string n = steer < 0 ? "left" : steer > .9f ? "right" : steer > 0 ? "half" : "straight";
                yield return LookSide(0, 18);
                yield return Shot("g_" + n);
                yield return Outside("g_" + n + "_out", new Vector3(.10f, 2.02f, .85f), new Vector3(-.40f, 1.55f, 1.0f));
            }
            Check(turned > 44, $"steering wheel turned {turned:0} degrees");
            Check(slip < .012f, $"hands keep their place on the rim (off by {slip * 100:0.0} cm at most)");

            // pulling away through the gears: at each change hand and lever go together
            next.Handbrake = false;
            int shifts = 0, gear = Car.Gear, frame = 0, photographed = 0;
            string topAt = "";
            float top = 0, rests = 99, forward = 0, back = 0, apart = 0, wheelHand = 0, dials = 0;
            var decor = Car.GetComponent<CabDecor>();
            var swung = new float[decor.Parts.Length];
            Transform beads = decor.Parts[0].Part, tassel = decor.Parts[1].Part;
            Vector3 tied = beads.InverseTransformPoint(tassel.position);
            float loose = 0;
            bool was = false;
            StartCoroutine(Lap(15, 17, (_, _) => { }));
            var times = new System.Collections.Generic.List<float>();
            for (float end = Time.time + 17; Time.time < end; frame++)
            {
                yield return new WaitForEndOfFrame();
                if (Car.Gear != gear) { gear = Car.Gear; shifts++; times.Add(Time.time); }
                dials = Mathf.Max(dials, DialsOff());
                loose = Mathf.Max(loose, (beads.TransformPoint(tied) - tassel.position).magnitude);
                if (times.Count > 0 && Time.time - times[^1] > 1.2f) { Shake(0, Car.Rpm); Shake(1, Car.DialRevs); }
                else shakes[0].n = shakes[1].n = 0;
                for (int i = 0; i < swung.Length; i++) swung[i] = Mathf.Max(swung[i], decor.Parts[i].Angle.magnitude);
                bool on = Car.ShiftHand >= 1;
                if (Car.DialRevs > top) (top, topAt) = (Car.DialRevs, $"gear {Car.Gear}, {Car.ForwardSpeed * 3.6f:0} km/h, wheels {Car.RearSpeed * 3.6f:0}");
                if (Car.ShiftHand <= 0) rests = Mathf.Min(rests, Mathf.Abs(Car.LeverAngle));
                if (on)
                {
                    apart = Mathf.Max(apart, Mathf.Abs(Vector3.Distance(hands[1].position, Car.GearKnob.position) - .10f));
                    (forward, back) = (Mathf.Max(forward, Car.LeverAngle), Mathf.Min(back, Car.LeverAngle));
                    wheelHand = Mathf.Max(wheelHand, Vector3.Distance(wheel.InverseTransformPoint(hands[0].position), at[0]) * wheel.lossyScale.x);
                    if (photographed == 0 && Car.LeverAngle > 8) { photographed++; yield return Shot("g_shift1"); yield return LookSide(26, 24); }
                    else if (photographed == 1 && Car.LeverAngle < -8) { photographed++; yield return Shot("g_shift2"); }
                    else if (photographed == 2 && Car.LeverAngle > 7) { photographed++; yield return Outside("g_shift_out", new Vector3(.45f, 2.15f, 1.15f), new Vector3(-.30f, 1.5f, .75f)); }
                }
                if (on && !was) moves++;
                was = on;
            }
            Check(shifts >= 3 && moves == shifts, $"{shifts} gear changes, the hand moved the lever {moves} times");
            Check(forward > 9 && back < -9, $"lever went forward {forward:0} and back {-back:0} degrees");
            Check(rests > 10.5f, $"and stays where it was thrown ({rests:0.0} degrees at least)");
            Log($"HANDLING revs jump by {shakes[0].most:0} rpm at most, the needle by {shakes[1].most:0} rpm ({shakes[1].most * 270 / 6000:0.0} degrees); average {shakes[0].sum / shakes[0].all:0} and {shakes[1].sum / shakes[1].all:0}");
            Check(shakes[1].most * 270 / 6000 < 1.5f, "rev needle does not tremble with the truck");
            Check(top is > 2500 and < 3200, $"changes gear just before 3 on the dial (at most {top:0} rpm in {topAt})");
            Check(apart < .03f && wheelHand < .012f, $"right hand on the knob (off by {apart * 100:0.0} cm), left one on the rim ({wheelHand * 100:0.0} cm)");
            Check(Car.ShiftHand < .01f || times.Count > 0 && Time.time - times[^1] < 1, "right hand is back on the wheel");
            Check(swung.Min() > .8f, $"decor swings on the way ({string.Join(", ", decor.Parts.Select((p, i) => $"{p.Part.name} {swung[i]:0}°"))})");
            Check(loose < .002f, $"the tassel stays on the end of the beads (off by {loose * 1000:0.0} mm)");
            Check(dials < 2.5f, $"needles show speed, revs and fuel (off by {dials:0.0} degrees at most)");

            // one long braking from top gear: the box goes down through the gears, the hand goes over once
            StartCoroutine(Lap(19, 25, (_, _) => { }));
            yield return Until(() => Car.Gear == 4, 16, "in top gear");
            yield return Until(() => Car.ShiftHand <= 0, 2, "hand back on the wheel");
            yield return new WaitForSeconds(.8f);
            lapStop = Time.time;
            yield return null;
            yield return null;
            StartCoroutine(Lap(-3, 12, (_, _) => { }));
            int before = moves, downs = 0;
            string through = $"{Car.Gear}";
            bool backing = false;
            int braked = 0;
            gear = Car.Gear;
            was = false;
            bool dashed = false;
            Array.Clear(swung, 0, swung.Length);
            for (float end = Time.time + 12; Time.time < end && !(backing && Car.ShiftHand <= 0 && Car.ForwardSpeed < -.5f);)
            {
                yield return new WaitForEndOfFrame();
                if (Car.Gear != gear) through += $" {Car.Gear} ({Car.ForwardSpeed * 3.6f:0} km/h)";
                if (Car.Gear < gear && Car.Gear > 0) downs++;
                if (Car.Gear < 0 && !backing) { backing = true; braked = moves - before; next.Move = Vector2.down; }
                gear = Car.Gear;
                bool on = Car.ShiftHand >= 1;
                if (on && !was) moves++;
                was = on;
                for (int i = 0; i < swung.Length; i++) swung[i] = Mathf.Max(swung[i], decor.Parts[i].Angle.magnitude);
                if (!dashed && Car.ForwardSpeed < 9) { dashed = true; yield return Shot("g_brake"); }
            }
            lapStop = Time.time;
            yield return null;
            yield return null;
            next.Move = Vector2.zero;
            next.Handbrake = true;
            Check(downs >= 2 && braked == 1, $"braking through {downs} gears moved the hand {braked} time(s): {through}");
            Check(backing && moves - before == 2, $"and once more into reverse ({moves - before} in all)");
            Log($"HANDLING decor while braking: {string.Join(", ", decor.Parts.Select((p, i) => $"{p.Part.name} {swung[i]:0}°"))}");

            // the dash: lamps for all that stands open, and for the tank
            var lamps = new[] { Car.LampDoors[0], Car.LampDoors[1], Car.LampGate, Car.LampHatch, Car.LampFuel };
            Check(lamps.All(l => !l.activeSelf), "no lamp shines without a reason");
            yield return LookSide(0, 27);
            yield return Shot("g_dash");
            float litres = Car.Fuel;
            Car.ServerToggleDoor(0);
            Car.ServerToggleDoor(1);
            Car.ServerToggleGate();
            Car.ServerToggleTrunk();
            Car.DevFuel(6);
            yield return new WaitForSeconds(1.6f);
            Check(lamps.All(l => l.activeSelf), "lamps shine for doors, gate, locker and the low tank");
            yield return Shot("g_dash_open");
            Car.ServerToggleDoor(1);
            Car.ServerToggleGate();
            yield return new WaitForSeconds(.3f);
            Check(lamps[0].activeSelf && !lamps[1].activeSelf && !lamps[2].activeSelf && lamps[3].activeSelf, "each lamp goes out by itself");
            Car.ServerToggleDoor(0);
            Car.ServerToggleTrunk();
            Car.DevFuel(litres);
            yield return Outside("g_beads", new Vector3(.16f, 2.36f, 1.05f), new Vector3(0, 2.20f, 1.39f));
            foreach (var (name, yaw, down) in new[] { ("mirror", 24f, -16f), ("dog", 24f, 16f), ("front", 12f, 4f), ("side", -35f, 5f) })
            {
                yield return LookSide(yaw, down);
                yield return Shot("g_cab_" + name);
            }
        }

        int moves;

        /// Back and forth of a value: how much it turns around, not how far it travels.
        (float last, float peak, int way, int n, float most, float sum, int all)[] shakes = new (float, float, int, int, float, float, int)[2];

        void Shake(int i, float v)
        {
            ref var s = ref shakes[i];
            if (s.n++ == 0) (s.last, s.peak, s.way) = (v, v, 0);
            int way = v > s.last ? 1 : v < s.last ? -1 : s.way;
            if (way != s.way)
            {
                float jump = Mathf.Abs(s.last - s.peak);
                if (s.n > 3 && s.way != 0) { s.most = Mathf.Max(s.most, Mathf.Min(jump, lastJump[i])); s.sum += jump; s.all++; lastJump[i] = jump; }
                (s.peak, s.way) = (s.last, way);
            }
            s.last = v;
        }

        readonly float[] lastJump = new float[2];

        /// How far the needles are from what they should show, in degrees.
        float DialsOff()
        {
            static float Off(Transform needle, float angle) => Mathf.Abs(Mathf.DeltaAngle(needle.localEulerAngles.z, angle));
            return Mathf.Max(Off(Car.Needle, 135 - 270 * Mathf.Abs(Car.ForwardSpeed) * 3.6f / 120), Mathf.Max(Off(Car.NeedleRpm, 135 - 270 * Car.DialRevs / 6000), Off(Car.NeedleFuel, 60 - 120 * Car.Fuel / Car.Tank)));
        }

        /// A friend's computer shows the driver changing gear too.
        IEnumerator SeesShifts(float seconds)
        {
            int n = 0;
            float lever = 0;
            bool was = false;
            for (float end = Time.time + seconds; Time.time < end;)
            {
                yield return null;
                bool on = Car.ShiftHand >= 1;
                if (on && !was) n++;
                was = on;
                lever = Mathf.Max(lever, Mathf.Abs(Car.LeverAngle));
            }
            Check(n > 0 && lever > 8, $"sees the driver change gear {n} times (gear {Car.Gear})");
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
            StartCoroutine(SeesShifts(12));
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
            yield return PutDown(mine, new Vector2(.5f, -.9f), 0, null);
        }
    }
}
#endif
