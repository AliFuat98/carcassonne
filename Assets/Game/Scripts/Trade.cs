using System;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// A settlement that trades, with the endings its name takes.
    /// Usual: what melons, eggs and fridges usually cost there, as a share of ItemInfo.Price. Where they come from it is low.
    public class Place { public string Name, To, At; public float[] Usual; }

    /// What one kind of goods costs in one place. Where they come from it is what you pay, elsewhere what you get.
    public struct Quote : INetworkSerializeByMemcpy, IEquatable<Quote>
    {
        /// Heard: what people in the other places say it is, a little old and rounded.
        public ushort Price, Heard;
        /// Which way it went at the last change, -1..1.
        public sbyte Trend;

        public bool Equals(Quote o) => Price == o.Price && Heard == o.Heard && Trend == o.Trend;
    }

    /// The prices in every place, and what the crew owes. Money itself is a thing somebody carries: ItemKind.Cash.
    /// Sits on the truck. Only the server changes it.
    public class Trade : NetworkBehaviour
    {
        public static Trade Instance { get; private set; }
        /// In the order of their depots.
        public static readonly Place[] Places =
        {
            new() { Name = "Köy", To = "Köye", At = "Köyde", Usual = new[] { .58f, .52f, 1 } },
            new() { Name = "Benzinlik", To = "Benzinliğe", At = "Benzinlikte", Usual = new[] { .95f, 1, .60f } },
            new() { Name = "Kasaba", To = "Kasabaya", At = "Kasabada", Usual = new[] { 1.18f, 1.16f, .50f } },
            new() { Name = "Çiftlik", To = "Çiftliğe", At = "Çiftlikte", Usual = new[] { .46f, .58f, 1.12f } },
            // up a steep, rough track: pays well for everything and sells nothing
            new() { Name = "Yayla", To = "Yaylaya", At = "Yaylada", Usual = new[] { 1.12f, 1.10f, 1.16f } }
        };
        /// How many kinds of goods there are; the first is ItemKind.Melons.
        public const int Kinds = (int)ItemKind.Fridge - (int)ItemKind.Melons + 1;

        [Header("Money")]
        public int StartMoney = 100;
        [Tooltip("Lira for a litre at the pump")]
        public float FuelPrice = 1;
        [Header("Prices")]
        [Tooltip("Share of its price the source gives back for goods it sold you")]
        [Range(0, 1)] public float Return = .8f;
        [Tooltip("Share the price falls with each one sold, and rises with each one bought")]
        public float Glut = .09f, Demand = .05f;
        [Tooltip("Seconds until most of that is forgotten")]
        public float Forget = 160;
        [Tooltip("Seconds between changes of the prices, how far one goes, and how far they get in all")]
        public float ChangeSeconds = 80;
        public float Change = .16f;
        public Vector2 Range = new(.75f, 1.35f);
        public AudioClip Cash;

        readonly NetworkVariable<int> debt = new();
        NetworkList<Quote> quotes;

        /// On the slate: what somebody bought without enough cash. The next sale pays it back.
        public int Debt => debt.Value;

        // server: how the price of each quote stands to its usual one, and the push from what was bought and sold
        float[] level, push;
        float nextChange, nextLook;

        void Awake()
        {
            Instance = this;
            quotes = new NetworkList<Quote>();
        }

        /// The kinds of goods, counted from 0.
        public static ItemKind Good(int i) => (ItemKind)((int)ItemKind.Melons + i);
        static int At(int place, ItemKind kind) => place * Kinds + (int)kind - (int)ItemKind.Melons;

        // --- what things cost (everyone) -----------------------------------------------------------------------

        /// These goods come from here.
        public static bool Sells(int place, ItemKind kind)
        {
            foreach (var g in Station.Instance.Stock)
                if (g.Kind == kind && g.Depot == place) return true;
            return false;
        }

        public Quote QuoteOf(int place, ItemKind kind) => At(place, kind) < quotes.Count ? quotes[At(place, kind)] : default;

        /// What a perfect one brings in this place.
        public int SellPrice(int place, ItemKind kind) => Mathf.RoundToInt(QuoteOf(place, kind).Price * (Sells(place, kind) ? Return : 1));

        /// What something on a shelf costs, for this buyer.
        public int PriceOf(Item it, Player who = null) => Mathf.RoundToInt((it.Info.Goods ? QuoteOf(it.Deed.Seller, it.Kind).Price : it.Info.Cost) * Skills.By(who, Skill.Bargain, Skills.BuyAt));

        static float Usual(int place, ItemKind kind) => ItemInfo.Of(kind).Price * Places[place].Usual[(int)kind - (int)ItemKind.Melons];

        /// How today's price stands to the usual one here, 1 is the same.
        public float Compared(int place, ItemKind kind) => QuoteOf(place, kind).Price / Usual(place, kind);

        /// The other place that is said to pay most for it. sure: with today's price instead of what people say.
        public (int place, int price) Best(int here, ItemKind kind, bool sure)
        {
            (int place, int price) best = (here, 0);
            for (int i = 0; i < Places.Length; i++)
            {
                var q = QuoteOf(i, kind);
                int price = Mathf.RoundToInt((sure ? q.Price : q.Heard) * (Sells(i, kind) ? Return : 1));
                if (i != here && price > best.price) best = (i, price);
            }
            return best;
        }

        /// Food, tools and fuel go on the slate, so nobody is ever stranded. Goods need cash.
        public bool CanBuy(Item it, Inventory buyer) => !it.Info.Goods || buyer.Money >= PriceOf(it, buyer.Owner);

        public int FuelCost(float litres) => Mathf.CeilToInt(litres * FuelPrice - .01f);

        /// What this player gets for the crew's own goods here.
        public int Offer(Item it, int place, Player who = null)
        {
            float price = QuoteOf(place, it.Kind).Price;
            // Given back: never more than was paid, so waiting beside the stall earns nothing.
            if (Sells(place, it.Kind)) price = Mathf.Min(price, it.Deed.Paid) * Return;
            else price *= Skills.By(who, Skill.HardSell, Skills.SellAt);
            return it.Info.Worth(it.Amount, price);
        }

        // --- server ---------------------------------------------------------------------------------------------

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            debt.Value = 0;
            level = Enumerable.Range(0, Places.Length * Kinds).Select(_ => UnityEngine.Random.Range(.88f, 1.15f)).ToArray();
            push = new float[level.Length];
            quotes.Clear();
            for (int i = 0; i < level.Length; i++) quotes.Add(default);
            Publish(true);
            nextChange = Time.time + ChangeSeconds;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            float keep = Mathf.Exp(-Time.deltaTime / Forget);
            for (int i = 0; i < push.Length; i++) push[i] *= keep;
            if (Time.time >= nextChange)
            {
                nextChange = Time.time + ChangeSeconds;
                ServerChange();
            }
            else if (Time.time >= nextLook) Publish(false);
        }

        /// Prices wander, but are drawn back to the usual.
        public void ServerChange()
        {
            for (int i = 0; i < level.Length; i++)
                level[i] = Mathf.Clamp(Mathf.Lerp(level[i], 1, .25f) + UnityEngine.Random.Range(-Change, Change), Range.x, Range.y);
            Publish(true);
        }

        void Publish(bool changed)
        {
            nextLook = Time.time + 1;
            for (int place = 0; place < Places.Length; place++)
                for (int k = 0; k < Kinds; k++)
                {
                    var kind = Good(k);
                    int i = At(place, kind);
                    var was = quotes[i];
                    var now = was;
                    now.Price = (ushort)Mathf.Max(1, Mathf.RoundToInt(Usual(place, kind) * level[i] * Mathf.Exp(push[i])));
                    if (changed)
                    {
                        now.Heard = (ushort)(Mathf.RoundToInt((was.Price > 0 ? was.Price : now.Price) / 5f) * 5);
                        float moved = was.Price > 0 ? now.Price / (float)was.Price - 1 : 0;
                        now.Trend = (sbyte)(moved > .03f ? 1 : moved < -.03f ? -1 : 0);
                    }
                    if (!now.Equals(was)) quotes[i] = now;
                }
        }

        /// Out of the buyer's pockets; what is missing goes on the slate.
        public void ServerSpend(int lira, Inventory buyer, Vector3 at)
        {
            if (lira <= 0) return;
            debt.Value += lira - buyer.ServerPay(lira);
            CashRpc(at, .4f);
        }

        /// Somebody took this from a shelf, at the price asked before it was taken.
        public void ServerBought(Item it, int price, Inventory buyer)
        {
            int seller = it.Deed.Seller;
            ServerSpend(price, buyer, it.transform.position);
            if (it.Info.Goods) Push(seller, it.Kind, 1 + Demand);
            it.ServerSetDeed(new Deed { Seller = Deed.Nobody, Origin = it.Deed.Origin, Paid = (ushort)price });
        }

        void Push(int place, ItemKind kind, float times)
        {
            int i = At(place, kind);
            push[i] = Mathf.Clamp(push[i] + Mathf.Log(times), -1.4f, .7f);
            Publish(false);
        }

        /// Put on the table of a depot: sold, given back, or freight that has arrived. The money goes into the seller's hand.
        public void ServerHandIn(Item it, int place, Inventory seller)
        {
            if (!it.Info.Goods) return;
            var deed = it.Deed;
            int pay;
            bool done = false;
            if (deed.Job != 0)
            {
                if (!Freight.Instance.ServerArrived(it, place, seller.Owner, out pay, out done)) return;
                seller.Owner.Skills.ServerGain(Branch.Trader, pay * Skills.PerLiraFreight);
            }
            else
            {
                pay = Offer(it, place, seller.Owner);
                if (!Sells(place, it.Kind))
                {
                    Push(place, it.Kind, 1 - Glut);
                    seller.Owner.Skills.ServerGain(Branch.Trader, pay * Skills.PerLiraSold);
                }
            }
            it.NetworkObject.Despawn();
            int owed = Mathf.Min(debt.Value, pay);
            if (owed > 0) debt.Value -= owed;
            var desk = Station.Instance.Depots[place].transform;
            Vector3 table = desk.position - desk.right * .27f + desk.forward * .1f; // beside the shopkeeper's book
            seller.ServerEarn(pay - owed, table);
            CashRpc(table, .7f);
            if (done) DoneRpc();
        }

        // --- everyone -----------------------------------------------------------------------------------------------

        [Rpc(SendTo.Everyone)]
        void DoneRpc() => Hud.Notify("İş bitti, emanetlerin hepsi yerine ulaştı.");

        [Rpc(SendTo.Everyone)]
        void CashRpc(Vector3 at, float volume)
        {
            if (Cash) AudioSource.PlayClipAtPoint(Cash, at, volume);
        }

        // --- saving --------------------------------------------------------------------------------------------------

        public (float[] level, float[] push) ServerState => (level, push);

        public void ServerRestore(int owed, float[] levels, float[] pushes)
        {
            debt.Value = owed;
            // A save from before there were more goods or places keeps the fresh prices.
            if (levels != null && pushes != null && levels.Length == level.Length && pushes.Length == push.Length) (level, push) = (levels, pushes);
            for (int i = 0; i < quotes.Count; i++) quotes[i] = default;
            Publish(true);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hook, server only: exactly this much in the pockets, nothing on the slate.
        public void DevMoney(int lira, Player who = null)
        {
            debt.Value = 0;
            var bag = (who ? who : Player.Local).Inventory;
            bag.ServerPay(bag.Money);
            bag.ServerEarn(lira, bag.transform.position);
        }
#endif
    }
}
