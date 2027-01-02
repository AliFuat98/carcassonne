using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// Puts up the trading places that the players come near, takes down those behind them, and keeps their shelves full.
    public class Station : MonoBehaviour
    {
        public static Station Instance { get; private set; }

        /// In the trunk at the start, with its place there: what gets you out of trouble once.
        public static readonly (ItemKind kind, int slot)[] Luggage = { (ItemKind.Wheel, 0), (ItemKind.Jerrycan, 2), (ItemKind.Jack, 4), (ItemKind.Tools, 5) };
        /// What the four friends start with, behind the truck.
        static readonly ItemKind[] Bundle = { ItemKind.Bag, ItemKind.Cash, ItemKind.Canteen, ItemKind.Canteen, ItemKind.Apple, ItemKind.Apple, ItemKind.Sandwich, ItemKind.FirstAid, ItemKind.Paper };

        public Item ItemPrefab;
        /// One for each PlaceKind.
        public Settlement[] Kinds;
        public float RestockSeconds = 90, GoodsSeconds = 45;

        /// Everything is out, also what a saved journey brought along.
        public bool Opened { get; private set; }

        readonly Dictionary<int2, Settlement> built = new();
        readonly List<int2> gone = new();
        float nextLook;

        void Awake() => Instance = this;

        public IEnumerable<Settlement> Built => built.Values;

        /// The buildings of a place, or null while nobody is near it.
        public Settlement At(int number) => number >= 0 && number < Places.All.Count && built.TryGetValue(Places.All[number].Spot.Id, out var s) ? s : null;
        public Interactable Depot(int place) => At(place) is { } s ? s.Depot : null;
        public Interactable Notice(int slot) => slot >= 0 && At(slot / Freight.PerPlace) is { } s ? s.Jobs[slot % Freight.PerPlace] : null;

        /// This kind of place has them on its shelves.
        public bool Sells(PlaceKind place, ItemKind kind) => Kinds[(int)place].Stock.Any(g => g.Kind == kind);

        // --- buildings --------------------------------------------------------------------------------------------

        static WorldPoint Middle(Country.Spot s) => new() { X = s.X, Y = s.H, Z = s.Z };

        /// The buildings near this point have to be there at once.
        public void Hold(WorldPoint at, float room)
        {
            foreach (var spot in Around(at))
                if (!built.ContainsKey(spot.Id) && math.length(new double2(spot.X - at.X, spot.Z - at.Z)) < room + 130) Raise(spot);
        }

        static IEnumerable<Country.Spot> Around(WorldPoint at)
        {
            int2 region = Country.RegionAt(at.X, at.Z);
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++) yield return Places.Country.SpotOf(region + new int2(i, j));
        }

        void Raise(Country.Spot spot)
        {
            var s = Instantiate(Kinds[(int)spot.Kind], transform);
            s.Raise(Places.Country, spot);
            built[spot.Id] = s;
        }

        /// Another country begins.
        public void Clear()
        {
            foreach (var s in built.Values) Destroy(s.gameObject);
            built.Clear();
        }

        void Look()
        {
            if (Land.Instance.Country == null) return;
            void Need(Vector3 local)
            {
                foreach (var spot in Around(WorldPoint.Of(local)))
                    if (!built.ContainsKey(spot.Id) && Land.Instance.Away(Middle(spot)) < 0) { Raise(spot); return; }
            }
            Need(Land.Instance.Eye.position);
            foreach (var p in Player.All) if (p) Need(p.transform.position);
            foreach (var car in GameSession.Cars) if (car) Need(car.transform.position);
            gone.Clear();
            foreach (var (id, s) in built)
            {
                if (Land.Instance.Away(Middle(s.Spot)) > 130) gone.Add(id);
                else if (s.Number < 0 && Places.NumberOf(id) is >= 0 and var n && Places.Instance.IsOpen(n)) s.Bind(n);
            }
            foreach (var id in gone)
            {
                var s = built[id];
                built.Remove(id);
                // What nobody took goes with its shelf.
                foreach (var g in s.Stock) if (g.Item && g.Item.IsSpawned && g.Item.Untouched && g.Item.ForSale) g.Item.NetworkObject.Despawn();
                Destroy(s.gameObject);
            }
        }

        // --- goods (server) -----------------------------------------------------------------------------------------

        void Update()
        {
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + .25f;
                Look();
            }
            var nm = NetworkManager.Singleton;
            if (!nm || !nm.IsServer || GameSession.Cars.Length == 0 || !GameSession.Cars[0].IsSpawned) return;
            if (!Opened)
            {
                Opened = true;
                var car = GameSession.Cars[0];
                if (!SaveGame.ServerRestore())
                {
                    foreach (var (kind, slot) in Luggage)
                        Item.ServerSpawn(ItemPrefab, kind, car.TrunkSlots[slot].position, car.TrunkSlots[slot].rotation).ServerPut(ItemWhere.OnCar, car.NetworkObjectId, slot);
                    for (int i = 0; i < Bundle.Length; i++)
                    {
                        var (at, turn) = SaveGame.Beside(car, i);
                        Item.ServerSpawn(ItemPrefab, Bundle[i], at, turn, null, Bundle[i] == ItemKind.Cash ? Trade.Instance.StartMoney : null);
                    }
                }
                SaveGame.Write(false); // the first time is slow, and nobody notices it now
            }
            foreach (var s in built.Values)
            {
                if (s.Number < 0) continue;
                foreach (var g in s.Stock)
                {
                    if (g.Item && g.Item.Untouched) continue;
                    bool goods = ItemInfo.Of(g.Kind).Goods, first = g.Item is null && g.Empty == 0;
                    g.Empty += Time.deltaTime;
                    // Things nobody uses must not pile up over a long game.
                    if (!first && (g.Empty < (goods ? GoodsSeconds : RestockSeconds) || Near(s, g.Kind) >= s.Stock.Count(o => o.Kind == g.Kind) + (goods ? 16 : 6))) continue;
                    g.Empty = 0;
                    g.Item = Item.ServerSpawn(ItemPrefab, g.Kind, g.At.position, g.At.rotation, new Deed { Seller = (ushort)s.Number, Origin = (ushort)s.Number });
                }
            }
        }

        static int Near(Settlement s, ItemKind kind) => Item.All.Count(i => i.Kind == kind && (i.transform.position - s.transform.position).sqrMagnitude < 120 * 120);
    }
}
