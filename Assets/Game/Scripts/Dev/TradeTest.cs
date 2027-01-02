#if DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Yol
{
    /// Money.
    ///   trade: prices and the board, buying, giving back, selling, the slate, how far prices wander.
    ///   freight: a job from the notice to the last piece. journey: saving, leaving, continuing, starting again.
    ///   deal and dealjoin: two players at the same stall and the same notice.
    public partial class AutoTest
    {
        static Trade Market => Trade.Instance;
        static Board BoardOf(int place) => Station.Instance.At(place).Board;
        /// Number of the nearest petrol station; the village where everything starts is 0.
        static int Pumps => Places.NumberOf(SpotOf(PlaceKind.Station).Id);
        /// What the crew has, less what it owes.
        static int Purse => Player.All.Sum(p => p.Inventory.Money) - Market.Debt;
        static Vector3 Desk(int place) => Station.Instance.Depot(place).transform.position;
        static Vector3 Notice(int i) => Station.Instance.Notice(i).transform.position;

        IEnumerator TradeTest()
        {
            if (role == "dealjoin") { yield return new WaitForSeconds(2); GameSession.Instance.JoinLan("127.0.0.1"); }
            else GameSession.Instance.HostLan();
            yield return Until(() => Me && Item.All.Count > 10 && Freight.Instance.Slots > 0, 20, "in the game");
            yield return new WaitForSeconds(1.2f);
            if (role == "trade") yield return MarketSteps();
            else if (role == "freight") yield return FreightSteps();
            else if (role == "journey") yield return JourneySteps();
            else yield return DealSteps(role == "deal");
        }

        IEnumerator AtDesk(int place)
        {
            yield return Visit(place);
            var desk = Station.Instance.Depot(place).transform;
            yield return Go(desk.position + desk.forward * 1.3f);
        }

        IEnumerator AtBoard(int place)
        {
            yield return Visit(place);
            var b = BoardOf(place).transform;
            yield return Go(b.position + b.forward * 1.5f);
        }

        /// Goods straight into the hands, as if bought for this much.
        Item Given(ItemKind kind, ushort origin, int paid)
        {
            var it = Item.ServerSpawn(Station.Instance.ItemPrefab, kind, Me.transform.position, Quaternion.identity, new Deed { Seller = Deed.Nobody, Origin = origin, Paid = (ushort)paid });
            it.ServerPut(ItemWhere.Hands, Me.NetworkObjectId);
            return it;
        }

        /// Stands before something on a shelf or pallet and looks at it.
        IEnumerator Before(Item it)
        {
            Vector3 to = Vector3.ProjectOnPlane(Car.transform.position - it.transform.position, Vector3.up).normalized;
            yield return Go(it.transform.position + to * 1.1f);
        }

        IEnumerator MarketSteps()
        {
            var wad = Item.All.Single(i => i.Kind == ItemKind.Cash);
            Check(wad.Amount == 100 && Purse == 0, $"100 lira lie beside the truck ({wad.Amount})");
            yield return Grab(ItemKind.Cash, -Car.transform.forward * 1.1f);
            Check(Me.Inventory.Money == 100 && Me.Inventory.Held == wad, $"picked up, in the hand ({Me.Inventory.Money})");
            yield return new WaitForSeconds(.5f);
            yield return Shot("m_cash");
            Transform mine = Me.transform;
            yield return From("m_cash_out", mine.position + mine.forward * 1.3f + mine.right * .7f + Vector3.up * 1.5f, mine.position + Vector3.up * 1.05f);
            // thrown down and picked up; a second wad joins the first
            next.Drop = true;
            yield return Until(() => Purse == 0 && wad.Place.Where == ItemWhere.Ground && wad.Place.Settled, 6, "thrown away");
            yield return new WaitForSeconds(.3f);
            Me.LookAt(wad.transform.position);
            yield return Shot("m_cash_ground");
            yield return Before(wad);
            yield return Use(() => wad.transform.position + Vector3.up * .04f, "Parayı al");
            yield return Until(() => Me.Inventory.Money == 100, 1, "and back in the pocket");
            Me.Inventory.ServerEarn(40, Me.transform.position);
            Check(Me.Inventory.Money == 140 && Item.All.Count(i => i.Kind == ItemKind.Cash) == 1, "more money makes one thicker wad");
            foreach (int sum in new[] { 9, 1250 })
            {
                Market.DevMoney(sum);
                yield return new WaitForSeconds(.4f);
                yield return Shot("m_cash" + sum);
            }
            for (int place = 0; place < Places.All.Count; place++)
                Log($"HANDLING prices {Places.All[place].Name}: " + string.Join(", ", Enumerable.Range(0, Trade.Kinds).Select(Trade.Good).Select(k => $"{k} {Market.QuoteOf(place, k).Price}{(Trade.Sells(place, k) ? " to buy" : "")}")));

            // the boards, from where one stands to read them
            for (int place = 0, count = Places.All.Count; place < count; place++)
            {
                yield return AtBoard(place);
                var b = BoardOf(place);
                Me.LookAt(b.transform.position + Vector3.down * .55f);
                yield return new WaitForSeconds(.8f);
                yield return Shot("m_board" + place);
                yield return From("m_place" + place, b.transform.position + b.transform.forward * 7 + b.transform.right * 3.5f, b.transform.position + Vector3.down * .8f);
                Check(b.Goods.text.Contains("Karpuz") && b.Heard.text.StartsWith("EN İYİ YER") && b.Heard.text.Contains(Places.All[Market.Best(place, ItemKind.Eggs, false).place].Short), $"board {place} is written on");
                string price = Market.SellPrice(place, ItemKind.Fridge).ToString();
                Check(b.Sell.text.Contains(price), $"it says {price} for a fridge");
            }

            // too dear, then bought
            yield return AtDesk(0);
            var melons = Nearest(ItemKind.Melons);
            int ask = Market.PriceOf(melons);
            Market.DevMoney(5);
            yield return Before(melons);
            yield return Look(() => melons.Trigger.bounds.center, $"Karpuz kasası {ask} lira, üstündeki para yetmiyor", false);
            next.Interact = true;
            yield return new WaitForSeconds(.4f);
            Check(!Me.Inventory.Hands && Purse == 5, "nothing without money");
            Market.DevMoney(100);
            yield return Look(() => melons.Trigger.bounds.center, $"{melons.Info.Take}, {ask} lira", true);
            yield return null;
            yield return Shot("m_buy");
            next.Interact = true;
            yield return Until(() => Me.Inventory.Hands == melons, 1, "bought the melons");
            Check(Purse == 100 - ask && !melons.ForSale && melons.Deed.Paid == ask, $"paid {ask} ({Purse} left)");
            Check(Market.QuoteOf(0, ItemKind.Melons).Price >= ask, $"the next one costs {Market.QuoteOf(0, ItemKind.Melons).Price}");

            // given back at the same stall for less
            int back = Market.Offer(melons, 0), had = Purse;
            Check(back < ask, $"gives back {back} of {ask}");
            yield return AtDesk(0);
            yield return Look(() => Desk(0), $"Geri ver: Karpuz kasası, %100 sağlam, {back} lira ({ask} liraya aldın)", true);
            next.Interact = true;
            yield return Until(() => Purse == had + back && !Me.Inventory.Hands, 2, "money back");

            // sold elsewhere, again and again: the price gives way
            yield return AtDesk(Pumps);
            string row = "";
            for (int i = 0; i < 6; i++)
            {
                var it = Given(ItemKind.Eggs, 0, 33);
                yield return Until(() => Me.Inventory.Hands == it, 1, "eggs in the hands");
                int pay = Market.Offer(it, Pumps), before = Purse;
                yield return Look(() => Desk(Pumps), $"Sat: Yumurta kolisi, %100 sağlam, {pay} lira (33 liraya aldın)", true);
                if (i == 0) yield return Shot("m_sell");
                next.Interact = true;
                yield return Until(() => Purse == before + pay && !Me.Inventory.Hands && Me.Inventory.Held && Me.Inventory.Held.Kind == ItemKind.Cash, 2, $"sold for {pay}, the money is in the hand");
                if (i == 0) { yield return new WaitForSeconds(.2f); yield return Shot("m_sold"); }
                row += $" {pay}";
            }
            Log("HANDLING six eggs one after another:" + row);
            Check(Market.QuoteOf(Pumps, ItemKind.Eggs).Price < int.Parse(row.Trim().Split(' ')[0]) * .7f, "selling many at once spoils the price");

            // small things and fuel on the slate
            Market.DevMoney(1);
            var st = Built(PlaceKind.Station).transform;
            yield return Go(st.TransformPoint(new Vector3(3.9f, 0, -7.4f)));
            var apple = Item.All.Where(i => i.Kind == ItemKind.Apple && i.ForSale).OrderBy(i => (i.transform.position - Me.transform.position).sqrMagnitude).First();
            yield return Look(() => apple.transform.position + Vector3.up * .05f, "Elmayı al, 2 lira (veresiye)", true);
            next.Interact = true;
            yield return Until(() => Me.Inventory.Find(ItemKind.Apple) && Market.Debt == 1 && Me.Inventory.Money == 0 && !Me.Inventory.Find(ItemKind.Cash), 1, "an apple, half of it on the slate");
            yield return AtBoard(Pumps);
            Me.LookAt(BoardOf(Pumps).transform.position + Vector3.down * .55f);
            yield return new WaitForSeconds(.8f);
            Check(BoardOf(Pumps).Goods.text.Contains("Veresiye borcu: 1 lira"), "the board says what is owed");
            yield return Shot("m_debt");
            var fridge = Nearest(ItemKind.Fridge);
            yield return Go(fridge.transform.position + st.right * 1.5f);
            yield return Look(() => fridge.Trigger.bounds.center, $"Buzdolabı {Market.PriceOf(fridge)} lira, üstündeki para yetmiyor", false);
            // the next sale pays it, and full pockets leave the money on the table
            while (Me.Inventory.FreeSlot() >= 0) Item.ServerSpawn(Station.Instance.ItemPrefab, ItemKind.Can, Me.transform.position, Quaternion.identity).ServerPut(ItemWhere.Slot, Me.NetworkObjectId, Me.Inventory.FreeSlot());
            yield return AtDesk(Pumps);
            var last = Given(ItemKind.Eggs, 0, 33);
            yield return Until(() => Me.Inventory.Hands == last, 1, "eggs in the hands");
            int gets = Market.Offer(last, Pumps);
            yield return Use(() => Desk(Pumps), $"Sat: Yumurta kolisi, %100 sağlam, {gets} lira, 1 lirası borca (33 liraya aldın)");
            yield return Until(() => Market.Debt == 0 && Item.All.Any(i => i.Kind == ItemKind.Cash && i.Place.Where == ItemWhere.Ground), 2, "slate is clean, pockets are full");
            var left = Item.All.First(i => i.Kind == ItemKind.Cash);
            yield return new WaitForSeconds(.4f);
            Me.LookAt(left.transform.position);
            yield return null;
            yield return Shot("m_table");
            Check(left.Amount == gets - 1 && Vector3.Distance(left.transform.position, Desk(Pumps)) < .9f, $"{left.Amount} lira on the table");

            // a long time in one go, with the six sales forgotten
            var (levels, pushes) = Market.ServerState;
            Market.ServerRestore(0, levels, new float[pushes.Length]);
            int n = Trade.Kinds;
            var low = Enumerable.Repeat(9999, n).ToArray();
            var high = new int[n];
            var worst = Enumerable.Repeat(9f, n).ToArray();
            var good = new int[n];
            var most = new float[n];
            var top = Enumerable.Range(0, n).Select(_ => new int[Places.All.Count]).ToArray();
            for (int t = 0; t < 400; t++)
            {
                Market.ServerChange();
                for (int k = 0; k < n; k++)
                {
                    var kind = Trade.Good(k);
                    int from = Trade.Sells(0, kind) ? 0 : Pumps; // the two that sell next to where the journey begins
                    int buy = Market.QuoteOf(from, kind).Price, sell = Market.SellPrice(Pumps - from, kind);
                    var best = Market.Best(from, kind, true);
                    top[k][best.place]++;
                    most[k] = Mathf.Max(most[k], best.price / (float)buy);
                    (low[k], high[k], worst[k]) = (Mathf.Min(low[k], sell), Mathf.Max(high[k], sell), Mathf.Min(worst[k], sell / (float)buy));
                    if (sell > buy * 1.4f) good[k]++;
                }
                if (t % 100 == 0) yield return null;
            }
            for (int k = 0; k < n; k++) Log($"HANDLING {Trade.Good(k)} sells for {low[k]}-{high[k]}, at worst {worst[k]:0.00} times the cost, worth the short trip {good[k] / 4}% of the time; the best place pays up to {most[k]:0.0} times the cost and is {string.Join(", ", top[k].Select((c, i) => (c, i)).Where(p => p.c > 0).Select(p => $"{Places.All[p.i].Name} {p.c / 4}%"))}");
            yield return AtBoard(0);
            Me.LookAt(BoardOf(0).transform.position + Vector3.down * .55f);
            yield return new WaitForSeconds(.8f);
            yield return Shot("m_moved");
            Check(worst.All(w => w > .7f) && good.All(g => g is > 100 and < 396), "the short trip pays most of the time, not always");
            Check(top.All(t => t.Count(c => c > 20) >= 2 && t.Max() < 360), "the best place is not always the same");
        }

        IEnumerator FreightSteps()
        {
            var freight = Freight.Instance;
            Check(Enumerable.Range(0, 3 * Places.All.Count).Where(i => Places.Instance.IsOpen(i / 3)).All(i => freight.At(i).Id != 0 && freight.At(i).To != i / 3 && freight.At(i).To < Places.All.Count), "three notices on every board, all of them to somewhere else");
            Log("HANDLING notices: " + string.Join("; ", Enumerable.Range(0, 3 * Places.All.Count).Where(i => freight.At(i).Id != 0).Select(i => $"{Places.All[i / 3].Name}: {freight.At(i).Text} {freight.At(i).Fee}")));
            Check(Enumerable.Range(0, 3).Select(i => freight.At(i).Kind).Distinct().Count() == 3, "about different goods");
            Market.DevMoney(0);
            yield return AtBoard(0);
            string Ask(Job j) => $"İşi al: {Places.All[j.To].To} {j.Count} {j.Info().Name.ToLower(ItemInfo.Turkish)}, {j.Count * j.Fee} lira";

            // taken and given up again
            var first = freight.At(1);
            yield return Look(() => Notice(1), Ask(first), true);
            yield return Shot("j_notice");
            next.Interact = true;
            yield return Until(() => freight.At(1).Taken, 1, "took it without a lira");
            Item[] Mine(Job j) => Item.All.Where(i => i.Deed.Job == j.Id).ToArray();
            Check(Mine(first).Length == first.Count, $"{first.Count} {first.Kind} wait");
            yield return new WaitForSeconds(.6f);
            var pad = Station.Instance.At(0).Loads[0].position;
            yield return From("j_waiting", pad + BoardOf(0).transform.forward * 3.4f + Vector3.up * 1.9f, pad + Vector3.up * .5f);
            yield return Hold(() => Notice(1), "İşten vazgeç, malı sahibine bırak", () => !freight.At(1).Taken);
            Check(Mine(first).Length == 0 && freight.At(1).Id == 0 && Purse == 0, "goods fetched, nothing to pay");
            yield return new WaitForSeconds(.6f);
            yield return Shot("j_gone");

            // the whole of another one: one piece gets damaged on the way
            int slot = Enumerable.Range(0, 3).First(i => freight.At(i).Id != 0 && !freight.At(i).Info().OnBack);
            var job = freight.At(slot);
            yield return Look(() => Notice(slot), Ask(job), true);
            next.Interact = true;
            yield return Until(() => freight.At(slot).Taken, 1, "took another");
            var pieces = Mine(job);
            pieces[0].ServerSetAmount(.6f);
            int earned = 0, left = pieces.Length;
            foreach (var it in pieces)
            {
                yield return Visit(0);
                yield return Before(it);
                yield return Use(() => it.Trigger.bounds.center, $"{it.Info.Take} (emanet, {Places.All[job.To].To} gidecek)");
                yield return Until(() => Me.Inventory.Hands == it, 1, "picked it up for nothing");
                if (it == pieces[0])
                {
                    yield return AtDesk(0);
                    yield return Look(() => Desk(0), $"Bu emanet {Places.All[job.To].To} gidecek", false);
                }
                yield return AtDesk(job.To);
                int pay = Freight.Pay(job, it);
                yield return Look(() => Desk(job.To), $"Emaneti teslim et: {it.Name}, %{it.Amount * 100:0} sağlam, {pay} lira", true);
                next.Interact = true;
                left--;
                yield return Until(() => Purse == earned + pay && (left == 0 ? freight.At(slot).Id != job.Id : freight.At(slot).Arrived == job.Count - left), 2, $"fee {pay} lira, {left} to go");
                earned += pay;
                if (left == 0) { yield return new WaitForSeconds(.2f); yield return Shot("j_done"); }
            }
            Check(earned < job.Count * job.Fee && earned > job.Count * job.Fee / 2, $"{earned} of {job.Count * job.Fee} lira for one damaged piece");
            yield return Until(() => freight.At(1).Id != 0 && freight.At(slot).Id != 0, 40, "new notices after a while");
        }

        static IEnumerator Press(string name)
        {
            var button = FindFirstObjectByType<UIDocument>().rootVisualElement.Q<Button>(name);
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = button;
                button.SendEvent(e);
            }
            yield return null;
            yield return null;
        }

        static string Caption(string name) => FindFirstObjectByType<UIDocument>().rootVisualElement.Q<TextElement>(name).text;
        static bool Seen(string name) => !FindFirstObjectByType<UIDocument>().rootVisualElement.Q(name).ClassListContains("hidden");

        IEnumerator JourneySteps()
        {
            foreach (var old in Directory.GetFiles(outDir, "yolculuk*")) File.Delete(old);
            // a crew in the middle of something
            Item.All.Single(i => i.Kind == ItemKind.Cash).NetworkObject.Despawn();
            Market.DevMoney(237);
            yield return Grab(ItemKind.Bag, -Car.transform.forward * 1.1f);
            yield return Grab(ItemKind.Canteen, -Car.transform.forward * 1.1f);
            yield return Grab(ItemKind.Sandwich, -Car.transform.forward * 1.1f);
            yield return Grab(ItemKind.FirstAid, -Car.transform.forward * 1.1f);
            Check(Me.Inventory.Slot(2), "something is in the bag");
            var freight = Freight.Instance;
            int slot = Enumerable.Range(0, 3).First(i => !freight.At(i).Info().OnBack);
            freight.ServerTake(slot, freight.At(slot).Id);
            var job = freight.At(slot);
            var piece = Item.All.First(i => i.Deed.Job == job.Id);
            Market.ServerChange();
            yield return OnRoad();
            Cargo.ServerPlace(piece, new Vector2(.6f, -.5f), 1);
            var tied = Cargo.DevLoad(ItemKind.Eggs, new Vector2(-.6f, -.5f));
            tied.ServerSetDeed(new Deed { Seller = Deed.Nobody, Origin = 0, Paid = 31 });
            Cargo.ServerStrap(tied);
            var fallen = Cargo.DevLoad(ItemKind.Fridge, new Vector2(0, -2.4f));
            fallen.ServerSetAmount(.7f);
            var lost = Item.ServerSpawn(Station.Instance.ItemPrefab, ItemKind.Melons, Car.transform.TransformPoint(new Vector3(-4.5f, .2f, 1)), Quaternion.identity);
            Car.DevFuel(17);
            Car.Damage.ServerRestore(.6f, .3f, new Vector2(.4f, 0), new Vector4(1, .5f, 1, 0));
            yield return new WaitForSeconds(1.5f);
            int count = Item.All.Count(i => !i.ForSale), price = Market.QuoteOf(Pumps, ItemKind.Eggs).Price;
            string took = "";
            for (int i = 0; i < 5; i++)
            {
                yield return new WaitForSeconds(.2f);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                SaveGame.Write(false);
                took += $" {watch.Elapsed.TotalMilliseconds:0.0}";
            }
            Log($"HANDLING saving holds the game up for{took} ms with {count} things");
            var at = WorldPoint.Of(Car.transform.position);
            float lostY = lost.transform.position.y;

            // out through the menu
            FindFirstObjectByType<Hud>().SetPaused(true);
            yield return new WaitForSeconds(.3f);
            yield return Shot("s_pause");
            Check(Caption("leave") == "Kaydet ve çık" && Caption("jobs").Contains(Places.All[job.To].To), "pause menu tells about saving and jobs");
            yield return Press("leave");
            yield return Until(() => !Me && GameSession.Instance && GameSession.Instance.Playing == false && Seen("title"), 8, "back at the title");
            yield return new WaitForSeconds(1);
            Check(File.Exists(Path.Combine(outDir, "yolculuk.json")), "journey is on the disk");
            Check(Seen("carryOn") && Caption("host") == "Yeni yolculuk" && Caption("saved").Contains("dakika yolculuk"), $"can be continued ({Caption("saved")})");
            yield return Shot("s_title");

            yield return Press("carryOn");
            yield return Until(() => Me && Item.All.Count > 10, 10, "continued");
            yield return new WaitForSeconds(1.5f);
            var kept = Item.All.Single(i => i.Kind == ItemKind.Cash);
            Check(kept.Amount == 237 && Vector3.Distance(kept.transform.position, Car.transform.position) < 9 && Market.QuoteOf(Pumps, ItemKind.Eggs).Price == price, $"money behind the truck and prices ({kept.Amount}, {Market.QuoteOf(Pumps, ItemKind.Eggs).Price} for {price})");
            Check(Went(WorldPoint.Of(Car.transform.position), at) < .3f, $"truck stands where it stood (off by {Went(WorldPoint.Of(Car.transform.position), at):0.00} m)");
            Check(Mathf.Abs(Car.Fuel - 17) < .1f && Mathf.Abs(Car.Damage.Engine - .6f) < .01f && Car.Damage.Flat(3) && Mathf.Abs(Car.Damage.Tyre(1) - .5f) < .01f, "fuel and damage");
            Check(Item.All.Count(i => !i.ForSale) == count, $"nothing lost or doubled ({Item.All.Count(i => !i.ForSale)} for {count})");
            Check(freight != Freight.Instance && Freight.Instance.At(slot).Equals(job), "the job goes on");
            var eggs = Loaded.FirstOrDefault(i => i.Bed.Strap > 90);
            Check(Loaded.Length == 3 && eggs && eggs.Deed.Paid == 31 && Vector2.Distance(eggs.Bed.At, new Vector2(-.6f, -.5f)) < .05f, $"goods on the bed, tied down ({Loaded.Length})");
            Check(Loaded.Any(i => i.Deed.Job == job.Id && i.Bed.Turn == 1) && Loaded.Any(i => i.Kind == ItemKind.Fridge && Mathf.Abs(i.Amount - .7f) < .01f), "freight and the damaged fridge too");
            Check(Item.All.Count(i => i.Place.Where == ItemWhere.OnCar) == Station.Luggage.Length, "locker is full");
            var bag = Item.All.First(i => i.Kind == ItemKind.Bag && !i.ForSale);
            Check(Vector3.Distance(bag.transform.position, Car.transform.position) < 9 && Item.All.Count(i => i.Place.Where == ItemWhere.InBag && i.Place.Holder == bag.NetworkObjectId) == 2, "the bag lies behind the truck with its contents");
            Check(Item.All.Any(i => i.Kind == ItemKind.Melons && !i.ForSale && !i.InBed && i.Deed.Job == 0 && Mathf.Abs(i.transform.position.y - lostY) < .5f), "what lay beside the road still does");
            Check(Vector3.Distance(Me.transform.position, Car.transform.position) < 7, "I stand beside the truck");
            yield return Shot("s_again");
            yield return Outside("s_again_out", new Vector3(4.6f, 3.4f, -7.4f), new Vector3(0, 1.1f, -2.4f));
            yield return GetIn(0, false);

            // turned over in the ditch: next time it stands on the road again
            next.Move = Vector2.zero;
            var body = Car.GetComponent<Rigidbody>();
            body.position += Vector3.up * 3.4f; // clear of the ground, or it is thrown back onto its wheels
            body.rotation = Car.transform.rotation * Quaternion.Euler(0, 0, 175);
            string ups = "";
            for (int i = 0; i < 10; i++) { yield return new WaitForSeconds(.25f); ups += $" {Car.transform.up.y:0.00}"; }
            float up = Car.transform.up.y;
            Log($"turned over at {Car.transform.position}:{ups}");
            GameSession.Instance.Leave();
            yield return Until(() => !Me && Seen("title"), 8, "left again");
            yield return new WaitForSeconds(1);
            // the newest file was cut short: the one before it helps out
            string file = Path.Combine(outDir, "yolculuk.json"), whole = File.ReadAllText(file);
            File.WriteAllText(file, whole.Substring(0, whole.Length / 2));
            Check(SaveGame.Read() is { } spare && spare.Things.Any(t => t.Kind == ItemKind.Cash && t.Amount == 237), "a broken file does not cost the journey");
            File.WriteAllText(file, whole);
            GameSession.Instance.HostLan(SaveGame.Read());
            yield return Until(() => Me && Item.All.Count > 10, 10, "continued after the ditch");
            yield return new WaitForSeconds(1.5f);
            Check(up < .85f && Car.transform.up.y > .9f && Vector3.Distance(Car.transform.position, RoadPath.Instance.Nearest(Car.transform.position, out _)) < 6, $"overturned truck (up {up:0.00}) is back on its wheels on the road");
            GameSession.Instance.Leave();
            yield return Until(() => !Me && Seen("title"), 8, "left once more");
            yield return new WaitForSeconds(1);
            // a save from when money was only a number
            var older = SaveGame.Read();
            older.Version = 1;
            older.Money = 55;
            older.At = default; // on the small map there was before, with two places
            older.Jobs = older.Jobs.Take(6).ToArray();
            (older.Levels, older.Pushes) = (older.Levels.Take(6).ToArray(), older.Pushes.Take(6).ToArray());
            older.Things = older.Things.Where(t => t.Kind != ItemKind.Cash).ToArray();
            GameSession.Instance.HostLan(older);
            yield return Until(() => Me && Item.All.Count > 10, 10, "continued again");
            yield return new WaitForSeconds(1.5f);
            Check(Item.All.Single(i => i.Kind == ItemKind.Cash).Amount == 55, "an older save brings its money along");
            Check(Car.transform.up.y > .9f && Vector3.Distance(Car.transform.position, Built(PlaceKind.Village).transform.position) < 40, "from the old small map it goes on in the village");
            GameSession.Instance.Leave();
            yield return Until(() => !Me && Seen("title"), 8, "left once more");
            yield return new WaitForSeconds(.5f);

            // a new one asks first
            yield return Press("host");
            Check(!GameSession.Instance.Connecting && !Me && Caption("host") == "Eski yolculuk silinsin mi?", $"asks before it starts anew ({Caption("host")})");
            yield return Shot("s_sure");
            yield return Press("host");
            yield return Until(() => Me && Item.All.Count > 10, 10, "new journey");
            yield return new WaitForSeconds(.5f);
            Check(Item.All.Single(i => i.Kind == ItemKind.Cash).Amount == 100 && Loaded.Length == 0 && Car.Fuel > 34, "starts from the beginning");
            Check(File.Exists(Path.Combine(outDir, "yolculuk_eski.json")), "the old one is put aside");
        }

        IEnumerator DealSteps(bool host)
        {
            yield return Until(() => Player.All.Count == 2, 25, "two players");
            yield return new WaitForSeconds(1);
            var freight = Freight.Instance;
            // both have money of their own
            if (host) foreach (var p in Player.All) Market.DevMoney(100, p);
            yield return Until(() => Player.All.All(p => p.Inventory.Money == 100), 3, "both have 100 lira");
            // both reach for the same crate at the same moment
            var crate = Item.All.Where(i => i.Kind == ItemKind.Melons && i.ForSale).OrderBy(i => i.NetworkObjectId).First();
            int ask = Market.PriceOf(crate);
            yield return Go(crate.transform.position + BoardOf(0).transform.forward * 1.1f + BoardOf(0).transform.right * (host ? -.4f : .4f));
            yield return Look(() => crate.Trigger.bounds.center, $"{crate.Info.Take}, {ask} lira", true);
            // the server's clock is the starting signal
            double Now() => Me.NetworkManager.ServerTime.Time;
            double go = System.Math.Ceiling(Now() / 5) * 5 + 5;
            while (Now() < go) { Me.LookAt(crate.Trigger.bounds.center); yield return null; }
            next.Interact = true;
            yield return new WaitForSeconds(1);
            Check(Purse == 200 - ask && Player.All.Count(p => p.Inventory.Hands == crate && p.Inventory.Money == 100 - ask) == 1, $"one of us has it and paid for it ({Purse} left together)");

            // and for the same notice
            yield return Go(BoardOf(0).transform.position + BoardOf(0).transform.forward * 1.5f + BoardOf(0).transform.right * (host ? -.4f : .4f));
            var job = freight.At(1);
            yield return Until(() => { Me.LookAt(Notice(1)); return Me.Target && Me.Target.Kind == InteractKind.Job && Me.Target.Index == 1 && Me.PromptUsable; }, 3, "reads the notice");
            go = System.Math.Ceiling(Now() / 5) * 5 + 5;
            while (Now() < go) { Me.LookAt(Notice(1)); yield return null; }
            next.Interact = true;
            yield return new WaitForSeconds(1);
            Check(freight.At(1).Taken && freight.At(1).Id == job.Id && Item.All.Count(i => i.Deed.Job == job.Id) == job.Count, $"taken once, {job.Count} pieces");
            yield return Shot(host ? "d_host" : "d_join");
            string board = BoardOf(0).Sell.text;
            Check(Enumerable.Range(0, Trade.Kinds).All(k => board.Contains(Market.SellPrice(0, Trade.Good(k)).ToString())), "the board shows the prices here too");
            if (host) { yield return Until(() => Player.All.Count == 1, 60, "friend is done"); yield break; }

            // the guest sells on his own
            if (Me.Inventory.Hands) { next.Drop = true; yield return Until(() => !Me.Inventory.Hands, 2, "set it down"); }
            var eggs = Item.All.Where(i => i.Kind == ItemKind.Eggs && i.ForSale).OrderBy(i => i.NetworkObjectId).First();
            yield return Go(eggs.transform.position + BoardOf(0).transform.forward * 1.1f);
            int had = Me.Inventory.Money, cost = Market.PriceOf(eggs);
            yield return Use(() => eggs.Trigger.bounds.center, $"{eggs.Info.Take}, {cost} lira");
            yield return Until(() => Me.Inventory.Hands == eggs && Me.Inventory.Money == had - cost, 2, $"guest bought eggs for {cost}");
            yield return AtDesk(Pumps);
            int pay = Market.Offer(eggs, Pumps);
            yield return Use(() => Desk(Pumps), $"Sat: Yumurta kolisi, %100 sağlam, {pay} lira ({cost} liraya aldın)");
            yield return Until(() => Me.Inventory.Money == had - cost + pay && Me.Inventory.Held && Me.Inventory.Held.Kind == ItemKind.Cash, 2, $"and sold them for {pay}");
        }
    }

    static class JobTests
    {
        public static ItemInfo Info(this Job job) => ItemInfo.Of(job.Kind);
    }
}
#endif
