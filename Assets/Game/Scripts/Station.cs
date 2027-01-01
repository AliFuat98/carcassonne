using System;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// Puts goods on the shelves of every place and beside the truck, and refills the shelves later. Server only.
    public class Station : MonoBehaviour
    {
        [Serializable]
        public class Goods
        {
            public ItemKind Kind;
            public Transform At;
            /// Starting equipment: not replaced when taken.
            public bool Once;
            /// The place that sells it, see Trade.Places. 255 for what is there for free.
            public byte Depot = Deed.Nobody;
            [NonSerialized] public Item Item;
            [NonSerialized] public float Empty;
        }

        public static Station Instance { get; private set; }

        /// In the trunk at the start, with its place there: what gets you out of trouble once.
        public static readonly (ItemKind kind, int slot)[] Luggage = { (ItemKind.Wheel, 0), (ItemKind.Jerrycan, 2), (ItemKind.Jack, 4), (ItemKind.Tools, 5) };

        public Item ItemPrefab;
        public Goods[] Stock;
        public Transform Rest;
        public float RestockSeconds = 90, GoodsSeconds = 45;
        /// Where goods are handed in, in the order of Trade.Places.
        public Interactable[] Depots;
        /// Notices on the boards, and where the freight from them waits: Freight.PerPlace and SpotsPerPlace for each place.
        public Interactable[] Jobs;
        public Transform[] LoadSpots;

        /// Everything is out, also what a saved journey brought along.
        public bool Opened { get; private set; }

        void Awake() => Instance = this;

        public Vector3 RestPoint(int slot) => Rest.position + Rest.right * (slot * .9f);

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (!nm || !nm.IsServer || GameSession.Cars.Length == 0 || !GameSession.Cars[0].IsSpawned) return;
            if (!Opened)
            {
                Opened = true;
                bool old = SaveGame.ServerRestore();
                foreach (var g in Stock)
                    if (!g.Once || !old) Put(g);
                var car = GameSession.Cars[0];
                if (!old)
                    foreach (var (kind, slot) in Luggage)
                        Item.ServerSpawn(ItemPrefab, kind, car.TrunkSlots[slot].position, car.TrunkSlots[slot].rotation).ServerPut(ItemWhere.OnCar, car.NetworkObjectId, slot);
                SaveGame.Write(false); // the first time is slow, and nobody notices it now
                return;
            }
            foreach (var g in Stock)
            {
                if (g.Once || g.Item && g.Item.Untouched) continue;
                g.Empty += Time.deltaTime;
                // Things nobody uses must not pile up over a long game.
                bool goods = ItemInfo.Of(g.Kind).Goods;
                if (g.Empty < (goods ? GoodsSeconds : RestockSeconds) || Item.All.Count(i => i.Kind == g.Kind) >= Stock.Count(s => s.Kind == g.Kind) + (goods ? 16 : 6)) continue;
                Put(g);
            }
        }

        void Put(Goods g)
        {
            g.Empty = 0;
            g.Item = Item.ServerSpawn(ItemPrefab, g.Kind, g.At.position, g.At.rotation, new Deed { Seller = g.Depot, Origin = g.Depot }, g.Kind == ItemKind.Cash ? Trade.Instance.StartMoney : null);
        }
    }
}
