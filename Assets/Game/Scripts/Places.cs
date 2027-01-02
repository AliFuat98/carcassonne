using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// A place the crew has come near or heard of, with the endings its name takes.
    public sealed class Place
    {
        public readonly Country.Spot Spot;
        public readonly string Name, To, At;
        /// What melons, eggs and fridges usually cost here, as a share of ItemInfo.Price. Where they come from it is low.
        public readonly float[] Usual;

        static readonly float[][] Kinds =
        {
            new[] { .58f, .52f, 1 },        // village
            new[] { .95f, 1, .60f },        // petrol station
            new[] { 1.18f, 1.16f, .50f },   // town
            new[] { .46f, .58f, 1.12f },    // farm
            new[] { 1.12f, 1.10f, 1.16f }   // up a rough track: pays well for everything and sells nothing
        };

        public PlaceKind Kind => Spot.Kind;
        /// For where there is little room.
        public string Short => Name.Split(' ')[0];
        public WorldPoint Middle => new() { X = Spot.X, Y = Spot.H, Z = Spot.Z };

        public Place(Country.Spot spot)
        {
            (Spot, Name, To, At) = (spot, spot.Name, Names.To(spot.Name), Names.At(spot.Name));
            Usual = Kinds[(int)spot.Kind];
        }
    }

    [Serializable]
    public struct PlaceRef : INetworkSerializeByMemcpy, IEquatable<PlaceRef>
    {
        public int X, Z;
        /// Somebody has been near: it trades and has notices. The others are only known by name and price.
        public bool Open;

        public int2 Id => new(X, Z);
        public bool Equals(PlaceRef o) => X == o.X && Z == o.Z && Open == o.Open;
    }

    /// Which country this is, and the places in it that matter so far. They get a number when the crew first comes near
    /// them or their neighbours; prices, notices and deeds count with it. Sits on the truck. Only the server changes it.
    public class Places : NetworkBehaviour
    {
        public static Places Instance { get; private set; }
        /// By number.
        public static readonly List<Place> All = new();

        const float Close = 1000; // metres from which a place opens, long before anyone can see it

        readonly NetworkVariable<int> seed = new();
        NetworkList<PlaceRef> known;
        static readonly Dictionary<int2, int> numbers = new();
        /// Places of the journey being continued, in the order of their numbers.
        public static PlaceRef[] Saved;
        float next;

        public static Country Country => Land.Instance.Country;

        void Awake()
        {
            Instance = this;
            known = new NetworkList<PlaceRef>();
            All.Clear();
            numbers.Clear();
        }

        public static int NumberOf(int2 id) => numbers.TryGetValue(id, out int n) ? n : -1;
        public bool IsOpen(int place) => place >= 0 && place < known.Count && known[place].Open;
        /// For the save.
        public PlaceRef[] ServerState
        {
            get
            {
                var all = new PlaceRef[known.Count];
                for (int i = 0; i < all.Length; i++) all[i] = known[i];
                return all;
            }
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                seed.Value = Country.Seed;
                known.Clear();
                foreach (var p in Saved ?? Array.Empty<PlaceRef>()) known.Add(p);
                Saved = null;
            }
            else Land.Instance.Begin(seed.Value);
            All.Clear();
            numbers.Clear();
            Learn();
            if (IsServer) Visit();
        }

        /// The names of those that are new in the list.
        void Learn()
        {
            for (int i = All.Count; i < known.Count; i++)
            {
                All.Add(new Place(Country.SpotOf(known[i].Id)));
                numbers[known[i].Id] = i;
            }
        }

        void Update()
        {
            if (!IsSpawned) return;
            Learn();
            if (!IsServer || Time.time < next) return;
            next = Time.time + .5f;
            Visit();
        }

        void Visit()
        {
            foreach (var car in GameSession.Cars) if (car) Visit(car.transform.position);
            foreach (var p in Player.All) if (p) Visit(p.transform.position);
        }

        void Visit(Vector3 local)
        {
            var at = WorldPoint.Of(local);
            int2 region = Country.RegionAt(at.X, at.Z);
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int2 id = region + new int2(i, j);
                    int n = NumberOf(id);
                    if (IsOpen(n)) continue;
                    var spot = Country.SpotOf(id);
                    if (math.length(new double2(spot.X - at.X, spot.Z - at.Z)) < Close) ServerOpen(id);
                }
        }

        public int ServerOpen(int2 id)
        {
            int n = Number(id);
            if (known[n].Open) return n;
            foreach (var (_, beside) in Country.Neighbours(id)) Number(beside.Id);
            known[n] = new PlaceRef { X = id.x, Z = id.y, Open = true };
            if (Trade.Instance.IsSpawned) Trade.Instance.ServerGrow();
            if (Freight.Instance.IsSpawned) Freight.Instance.ServerGrow();
            return n;
        }

        int Number(int2 id)
        {
            if (numbers.TryGetValue(id, out int n)) return n;
            known.Add(new PlaceRef { X = id.x, Z = id.y });
            Learn();
            return numbers[id];
        }

        /// Numbers of the places one road away, as far as they are known.
        public static IEnumerable<int> Beside(int place)
        {
            foreach (var (_, p) in Country.Neighbours(All[place].Spot.Id))
                if (numbers.TryGetValue(p.Id, out int n)) yield return n;
        }
    }
}
