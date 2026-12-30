using System;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// Puts goods on the station's shelves and beside the car, and refills the shelves later. Server only.
    public class Station : MonoBehaviour
    {
        [Serializable]
        public class Goods
        {
            public ItemKind Kind;
            public Transform At;
            /// Starting equipment: not replaced when taken.
            public bool Once;
            [NonSerialized] public Item Item;
            [NonSerialized] public float Empty;
        }

        public static Station Instance { get; private set; }

        public Item ItemPrefab;
        public Goods[] Stock;
        public Transform Rest;
        public float RestockSeconds = 90;

        bool opened;

        void Awake() => Instance = this;

        public Vector3 RestPoint(int slot) => Rest.position + Rest.right * (slot * .9f);

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (!nm || !nm.IsServer || GameSession.Cars.Length == 0 || !GameSession.Cars[0].IsSpawned) return;
            if (!opened)
            {
                opened = true;
                foreach (var g in Stock) Put(g);
                var car = GameSession.Cars[0];
                // The luggage: what gets you out of trouble once.
                foreach (var kind in new[] { ItemKind.Wheel, ItemKind.Jerrycan, ItemKind.Jack, ItemKind.Tools })
                {
                    int slot = car.FreeTrunkSlot(kind);
                    Item.ServerSpawn(ItemPrefab, kind, car.TrunkSlot(slot).position, car.TrunkSlot(slot).rotation).ServerPut(ItemWhere.OnCar, car.NetworkObjectId, slot);
                }
                return;
            }
            foreach (var g in Stock)
            {
                if (g.Once || g.Item && g.Item.Untouched) continue;
                g.Empty += Time.deltaTime;
                // Things nobody uses must not pile up over a long game.
                if (g.Empty < RestockSeconds || Item.All.Count(i => i.Kind == g.Kind) >= Stock.Count(s => s.Kind == g.Kind) + 6) continue;
                Put(g);
            }
        }

        void Put(Goods g)
        {
            g.Empty = 0;
            g.Item = Item.ServerSpawn(ItemPrefab, g.Kind, g.At.position, g.At.rotation);
        }
    }
}
