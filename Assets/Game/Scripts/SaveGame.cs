using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Yol
{
    /// The journey, kept on the computer of whoever hosts it: money, prices, jobs, the truck and everything that belongs
    /// to the crew. What players carry lies beside the truck next time, since anybody may join then.
    public static class SaveGame
    {
        /// 1: money was a number, not a thing. 2: before the big map. 3: before every journey had a country of its own.
        const int Version = 4;

        [Serializable]
        public class Thing
        {
            public ItemKind Kind;
            public float Amount;
            public ItemWhere Where;
            /// Slot, place in the locker or wheel. Bag: which thing it is in, else -1.
            public int Index, Bag = -1;
            /// It was in somebody's hands or pockets.
            public bool Carried;
            public WorldPoint At;
            public Quaternion Turn;
            public BedPose Bed;
            public Deed Deed;
        }

        [Serializable]
        public class Data
        {
            public int Version, Money, Debt;
            /// Minutes played, and when it was saved.
            public float Minutes;
            public long When;
            /// The country, and the places in it that have a number.
            public int Seed;
            public PlaceRef[] Places;
            public WorldPoint At;
            public Quaternion Turn;
            public float Fuel, Engine, Pull;
            public Vector2 Dents;
            public Vector4 Tyres;
            public Thing[] Things;
            public float[] Levels, Pushes;
            public Job[] Jobs;
        }

        /// Playtests keep their hands off the player's journey.
        public static bool On = true;
        public static string Folder;

        const string Journey = "yolculuk";
        static string PathOf(string end, string name = Journey) => Path.Combine(Folder ?? Application.persistentDataPath, name + end);
        static readonly object writing = new();
        static float minutes, since;

        /// The journey being continued, until the station has put everything back.
        static Data pending;

        // --- file -----------------------------------------------------------------------------------------------

        /// The last journey, or null.
        public static Data Read() => Load<Data>(Journey, d => d.Version is >= 1 and <= Version && d.Things != null);

        /// What was kept under this name, or null.
        public static T Load<T>(string name, Func<T, bool> good = null) where T : class
        {
            if (!On) return null;
            foreach (string end in new[] { ".json", ".bak" }) // the second when a crash cut the first one short
                try
                {
                    if (!File.Exists(PathOf(end, name))) continue;
                    var data = JsonUtility.FromJson<T>(File.ReadAllText(PathOf(end, name)));
                    if (data != null && (good == null || good(data))) return data;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { Debug.LogWarning($"{name}{end} is unreadable: {e.Message}"); }
            return null;
        }

        /// atOnce: the game is about to close, so wait until it is on the disk.
        public static void Keep(string name, string json, bool atOnce)
        {
            if (!On) return;
            Folder ??= Application.persistentDataPath; // other threads must not ask Unity
            if (atOnce) Store(name, json);
            else Task.Run(() => Store(name, json));
        }

        static void Store(string name, string json)
        {
            lock (writing)
                try
                {
                    string to = PathOf(".json", name), draft = PathOf(".tmp", name);
                    File.WriteAllText(draft, json);
                    if (File.Exists(to)) File.Replace(draft, to, PathOf(".bak", name));
                    else File.Move(draft, to);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Debug.LogWarning("Could not save: " + e.Message); }
        }

        /// A new journey begins: the old one is put aside, not deleted.
        public static void PutAside()
        {
            if (!On) return;
            lock (writing)
                try
                {
                    if (File.Exists(PathOf(".json"))) File.Copy(PathOf(".json"), PathOf("_eski.json"), true);
                    File.Delete(PathOf(".json"));
                    File.Delete(PathOf(".bak"));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Debug.LogWarning("Could not put the old save aside: " + e.Message); }
        }

        // --- server: saving ----------------------------------------------------------------------------------------

        /// atOnce: the game is about to close, so wait until it is on the disk.
        public static void Write(bool atOnce)
        {
            var car = GameSession.Cars.Length > 0 ? GameSession.Cars[0] : null;
            if (!On || !car || !car.IsSpawned || !car.IsServer || !Station.Instance.Opened) return;
            Keep(Journey, JsonUtility.ToJson(Capture(car)), atOnce);
        }

        static Data Capture(Car car)
        {
            var damage = car.Damage;
            var (level, push) = Trade.Instance.ServerState;
            var items = Item.All.Where(i => i.IsSpawned && !i.ForSale).ToList();
            return new Data
            {
                Version = Version, Debt = Trade.Instance.Debt, Minutes = minutes + (Time.unscaledTime - since) / 60, When = DateTime.Now.Ticks,
                Seed = Places.Country.Seed, Places = Places.Instance.ServerState,
                At = WorldPoint.Of(car.transform.position), Turn = car.transform.rotation, Fuel = car.Fuel, Engine = damage.Engine, Pull = damage.Pull, Dents = damage.Dents, Tyres = damage.Tyres,
                Levels = level, Pushes = push, Jobs = Freight.Instance.ServerState,
                Things = items.Select(i => new Thing
                {
                    Kind = i.Kind, Amount = i.Amount, Where = i.Place.Where, Index = i.Place.Index, Deed = i.Deed, Bed = i.Bed,
                    Bag = i.Place.Where == ItemWhere.InBag ? items.FindIndex(b => b.NetworkObjectId == i.Place.Holder) : -1,
                    Carried = i.Place.Where is ItemWhere.Slot or ItemWhere.Hands or ItemWhere.Worn,
                    At = WorldPoint.Of(i.transform.position), Turn = i.transform.rotation
                }).ToArray()
            };
        }

        // --- server: continuing ---------------------------------------------------------------------------------------

        /// Playtests travel through a country they know.
        public static int? TestSeed;
        static long? prepared;

        /// A country nobody has seen yet.
        static int NewSeed() => TestSeed ?? Guid.NewGuid().GetHashCode();

        /// The scene is fresh: nothing stands anywhere yet.
        public static void Forget() => prepared = null;

        /// The country of this journey, or a new one for null, with the truck and the places to stand beside it. The title
        /// already shows it, so most of the time it is there when the game begins.
        public static void Prepare(Data data)
        {
            long which = data?.When ?? 0;
            if (prepared == which) return;
            prepared = which;
            bool known = data is { Version: >= 4 };
            Station.Instance.Clear();
            Land.Instance.Begin(known ? data.Seed : NewSeed());
            var car = GameSession.Cars[0];
            WorldPoint at;
            Quaternion turn;
            if (known)
            {
                Origin.Follow(data.At.Local);
                (at, turn) = Parking(data);
            }
            else
            {
                // in the yard of the first village, its nose along the street
                var spot = Places.Country.SpotOf(default);
                var yard = Places.Country.TownOf(default).Core;
                var p = yard.At + yard.Front * 5.2f - yard.X * .5f;
                at = new WorldPoint { X = p.x, Y = yard.H + .06f, Z = p.y };
                turn = Quaternion.Euler(0, Country.Yaw(yard.X), 0);
                Origin.Follow(at.Local);
            }
            Land.Instance.Hold(at.Local, 20);
            car.transform.SetPositionAndRotation(at.Local, turn);
            Physics.SyncTransforms();
            GameSession.Instance.PlaceSpawns();
        }

        /// Before the game is hosted: the truck and the spawn points have to be in place when the first player arrives.
        public static void Begin(Data data)
        {
            pending = data;
            minutes = data?.Minutes ?? 0;
            since = Time.unscaledTime;
            Places.Saved = data is { Version: >= 4 } ? data.Places : null;
            Prepare(data);
            if (data == null || data.Version >= 4) return;
            // The old places are gone: everything starts again in a new village.
            foreach (var t in data.Things)
            {
                t.Carried |= t.Where == ItemWhere.Ground;
                (t.Deed.Seller, t.Deed.Origin) = (Deed.Nobody, Deed.Nobody);
            }
            (data.Levels, data.Pushes, data.Jobs) = (null, null, null);
        }

        /// Where the truck stood. On its side or lost somewhere it is put back on the road.
        static (WorldPoint, Quaternion) Parking(Data data)
        {
            Vector3 stood = data.At.Local, near = RoadPath.Instance.Nearest(stood, out var along);
            if ((stood - near).magnitude < 150 && (data.Turn * Vector3.up).y > .85f) return (WorldPoint.Of(stood + Vector3.up * .05f), data.Turn);
            if (Vector3.Dot(along, data.Turn * Vector3.forward) < 0) along = -along;
            return (WorldPoint.Of(near + Vector3.up * .5f), Quaternion.LookRotation(along));
        }

        /// Free places to stand beside and behind the truck, the best first.
        public static IEnumerable<Vector3> Around(Car car)
        {
            int ground = LayerMask.GetMask("Default");
            foreach (float side in new[] { 2.6f, 3.4f })
                foreach (float z in new[] { 1.6f, -2.4f, -.4f })
                    foreach (int s in new[] { -1, 1 })
                        if (Stand(car.transform.TransformPoint(new Vector3(s * side, 0, z)), ground, out var p)) yield return p;
            foreach (float x in new[] { -.8f, .8f, 0 })
                if (Stand(car.transform.TransformPoint(new Vector3(x, 0, -5.5f)), ground, out var p)) yield return p;
        }

        static bool Stand(Vector3 at, int ground, out Vector3 point)
        {
            point = default;
            if (!Physics.Raycast(at + Vector3.up * 1.6f, Vector3.down, out var hit, 4, ground, QueryTriggerInteraction.Ignore)) return false;
            point = hit.point;
            return !Physics.CheckCapsule(point + Vector3.up * .5f, point + Vector3.up * 1.4f, .3f, ground, QueryTriggerInteraction.Ignore);
        }

        /// Once the truck is in the game: everything back to its place. False for a new journey.
        public static bool ServerRestore()
        {
            if (pending is not { } data) return false;
            pending = null;
            var car = GameSession.Cars[0];
            car.ServerSetFuel(data.Fuel);
            car.Damage.ServerRestore(data.Engine, data.Pull, data.Dents, data.Tyres);
            Trade.Instance.ServerRestore(data.Debt + Mathf.Max(0, -data.Money), data.Levels, data.Pushes);
            bool jobs = Freight.Instance.ServerRestore(data.Jobs);
            int beside = 0;
            if (data.Money > 0)
            {
                var (at, turn) = Beside(car, beside++);
                Item.ServerSpawn(Station.Instance.ItemPrefab, ItemKind.Cash, at, turn, null, data.Money);
            }
            var items = new Item[data.Things.Length];
            for (int i = 0; i < items.Length; i++)
            {
                var t = data.Things[i];
                if (!Enum.IsDefined(typeof(ItemKind), t.Kind) || t.Deed.Job != 0 && !jobs) continue;
                var (at, turn) = t.Carried ? Beside(car, beside++) : (t.At.Local, t.Turn);
                // Saved while it was still falling.
                if (t.Where == ItemWhere.Ground && Physics.Raycast(at + Vector3.up * .3f, Vector3.down, out var hit, 8, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore) && hit.distance > .6f) at = hit.point;
                items[i] = Item.ServerSpawn(Station.Instance.ItemPrefab, t.Kind, at, turn, t.Deed, t.Amount);
            }
            for (int i = 0; i < items.Length; i++)
            {
                var t = data.Things[i];
                if (!items[i]) continue;
                if (t.Where is ItemWhere.OnCar or ItemWhere.UnderCar) items[i].ServerPut(t.Where, car.NetworkObjectId, t.Index);
                else if (t.Where == ItemWhere.Bed) car.Cargo.ServerRestore(items[i], t.Bed);
                else if (t.Where == ItemWhere.InBag && t.Bag >= 0 && t.Bag < items.Length && items[t.Bag]) items[i].ServerPut(t.Where, items[t.Bag].NetworkObjectId, t.Index);
            }
            return true;
        }

        /// In rows behind the truck, like the things a new journey starts with.
        public static (Vector3, Quaternion) Beside(Car car, int i)
        {
            Vector3 p = car.transform.TransformPoint(new Vector3(-.9f + i % 4 * .6f, 0, -6.3f - i / 4 * .6f));
            if (Physics.Raycast(p + Vector3.up * 1.6f, Vector3.down, out var hit, 6, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore)) p = hit.point;
            return (p, Quaternion.Euler(0, car.transform.eulerAngles.y + 180, 0));
        }
    }
}
