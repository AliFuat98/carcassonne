using System;
using Unity.Mathematics;
using UnityEngine;

namespace Yol
{
    /// The buildings of a place where people trade, with everything that hangs on them. One prefab for each PlaceKind;
    /// Station puts them up and takes them down again. Homes around it belong to the ground.
    public class Settlement : MonoBehaviour
    {
        [Serializable]
        public class Goods
        {
            public ItemKind Kind;
            public Transform At;
            // server
            [NonSerialized] public Item Item;
            [NonSerialized] public float Empty;
        }

        public Goods[] Stock;
        /// Where goods are handed in.
        public Interactable Depot;
        /// Notices on the board, and where the freight from them waits.
        public Interactable[] Jobs;
        public Transform[] Loads;
        public Board Board;
        public Signpost Post;

        public Country.Spot Spot { get; private set; }
        /// Its number in Places, -1 while nobody plays.
        public int Number { get; private set; } = -1;

        /// Stands on its own ground, its signposts at both ends of the street.
        public void Raise(Country country, Country.Spot spot)
        {
            Spot = spot;
            name = spot.Kind.ToString();
            var core = country.TownOf(spot.Id).Core;
            transform.SetPositionAndRotation(Local(core.At, core.H), Quaternion.Euler(0, Country.Yaw(core.Front), 0));
            for (int end = 0; end < 2; end++)
            {
                float2 away = spot.Dir * (end == 0 ? -1 : 1), right = new(away.y, -away.x);
                var post = Instantiate(Post, transform);
                // where the road forks it stands between the two, else beside the road
                int roads = 0;
                foreach (var (to, _) in country.Neighbours(spot.Id)) if (Country.EndOf(spot.Id, to) == end) roads++;
                float2 at = spot.At + away * (spot.Long + (roads > 1 ? 40 : 0)) + right * (roads > 1 ? 0 : spot.Half + 1.5f);
                post.transform.SetPositionAndRotation(Local(at, spot.H - .15f), Quaternion.identity);
                post.Clear();
                post.Point(spot.Name, -away);
                foreach (var (to, place) in country.Neighbours(spot.Id))
                    if (Country.EndOf(spot.Id, to) == end) post.Point(place.Name, math.normalize(away + 1.2f * (float2)(Country.Beside(0, to))));
            }
            Bind(-1);
        }

        Vector3 Local(float2 at, float h) => new WorldPoint { X = (double)Spot.Id.x * Country.Region + at.x, Y = h, Z = (double)Spot.Id.y * Country.Region + at.y }.Local;

        public void Bind(int number)
        {
            Number = number;
            Depot.Index = number;
            Board.Place = number;
            for (int i = 0; i < Jobs.Length; i++) Jobs[i].Index = number * Freight.PerPlace + i;
        }
    }
}
