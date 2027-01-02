using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Yol
{
    /// Somebody's goods to be taken somewhere for a fee.
    [Serializable]
    public struct Job : INetworkSerializeByMemcpy, IEquatable<Job>
    {
        /// 0 means there is no notice.
        public ushort Id;
        /// Number of the place.
        public ushort To;
        public byte Count, Arrived;
        public bool Taken;
        public ItemKind Kind;
        /// Lira for each piece that arrives whole.
        public ushort Fee;

        /// "Benzinliğe 3 yumurta"
        public string Text => $"{Places.All[To].To} {Count} {ItemInfo.Of(Kind).Short.ToLower(ItemInfo.Turkish)}";

        public bool Equals(Job o) => Id == o.Id && To == o.To && Count == o.Count && Arrived == o.Arrived && Taken == o.Taken && Kind == o.Kind && Fee == o.Fee;
    }

    /// The notices on the boards. The goods belong to someone else: they cost nothing, bring a small fee, and what gets
    /// lost only costs that fee. So a crew without money can always start again.
    public class Freight : NetworkBehaviour
    {
        public const int PerPlace = 3, SpotsPerPlace = 4;

        public static Freight Instance { get; private set; }

        [Tooltip("Fee for one piece as a share of ItemInfo.Price")]
        public float FeeShare = .25f;
        [Tooltip("Seconds until an empty place on the board gets a new notice, and until one nobody wants is replaced")]
        public float NewSeconds = 25, OldSeconds = 300;

        /// Place after place, PerPlace each.
        NetworkList<Job> jobs;
        readonly List<float> age = new();
        float next;

        void Awake()
        {
            Instance = this;
            jobs = new NetworkList<Job>();
        }

        // --- everyone -----------------------------------------------------------------------------------------------

        public int Slots => jobs.Count;
        public Job At(int slot) => slot < jobs.Count ? jobs[slot] : default;
        public static int From(int slot) => slot / PerPlace;

        public bool Find(ushort id, out Job job, out int slot)
        {
            job = default;
            for (slot = 0; id != 0 && slot < jobs.Count; slot++)
                if ((job = jobs[slot]).Id == id) return true;
            return false;
        }

        public static int Pay(Job job, Item it, Player who = null) => it.Info.Worth(it.Amount, job.Fee * Skills.By(who, Skill.FairWord, Skills.FreightAt));

        /// The places on the ground where freight waits to be loaded.
        static IEnumerable<Transform> FreeSpots(int place)
        {
            if (Station.Instance.At(place) is not { } there || !there) yield break;
            foreach (var spot in there.Loads)
                if (!Item.All.Any(it => it.Place.Where == ItemWhere.Ground && (it.transform.position - spot.position).sqrMagnitude < .35f)) yield return spot;
        }

        public bool RoomFor(int slot) => FreeSpots(From(slot)).Count() >= At(slot).Count;

        // --- server ----------------------------------------------------------------------------------------------------

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            jobs.Clear();
            age.Clear();
            ServerGrow();
        }

        /// Boards for the places that have become known, and the first notices where one has opened.
        public void ServerGrow()
        {
            while (jobs.Count < Places.All.Count * PerPlace)
            {
                jobs.Add(default);
                age.Add(NewSeconds);
            }
            for (int i = 0; i < jobs.Count; i++)
                if (jobs[i].Id == 0 && age[i] >= NewSeconds && Places.Instance.IsOpen(From(i))) Write(i);
        }

        void Update()
        {
            if (!IsSpawned || !IsServer || Time.time < next) return;
            next = Time.time + 1;
            ServerGrow();
            for (int i = 0; i < jobs.Count; i++)
            {
                if (!Places.Instance.IsOpen(From(i))) continue;
                age[i]++;
                if (!jobs[i].Taken && age[i] >= (jobs[i].Id == 0 ? NewSeconds : OldSeconds)) Write(i);
            }
        }

        /// A new notice, for goods the others on this board are not about.
        void Write(int slot)
        {
            int from = From(slot), first = from * PerPlace;
            var kinds = Enumerable.Range(0, Trade.Kinds).Select(Trade.Good).ToList();
            var others = kinds.Where(k => !Enumerable.Range(first, PerPlace).Any(i => i != slot && jobs[i].Id != 0 && jobs[i].Kind == k)).ToList();
            if (others.Count > 0) kinds = others;
            var kind = kinds[Random.Range(0, kinds.Count)];
            var beside = Places.Beside(from).ToList(); // one road away
            if (beside.Count == 0) return;
            ushort id = 1, to = (ushort)beside[Random.Range(0, beside.Count)];
            while (Find(id, out _, out _)) id++;
            var (a, b) = (Places.All[from].Spot, Places.All[to].Spot);
            float way = (float)Unity.Mathematics.math.length(new Unity.Mathematics.double2(a.X - b.X, a.Z - b.Z));
            jobs[slot] = new Job
            {
                Id = id, Kind = kind, To = to,
                Count = (byte)(ItemInfo.Of(kind).OnBack ? Random.Range(1, 3) : Random.Range(2, SpotsPerPlace + 1)),
                Fee = (ushort)Mathf.RoundToInt(ItemInfo.Of(kind).Price * FeeShare * Random.Range(.9f, 1.25f) * Mathf.Clamp(way / 600, .8f, 1.5f))
            };
            age[slot] = 0;
        }

        /// The id tells whether it is still the notice the player was reading.
        public void ServerTake(int slot, ushort id)
        {
            var job = At(slot);
            if (id == 0 || job.Id != id || job.Taken || !RoomFor(slot)) return;
            foreach (var spot in FreeSpots(From(slot)).Take(job.Count).ToList())
                Item.ServerSpawn(Station.Instance.ItemPrefab, job.Kind, spot.position, spot.rotation, new Deed { Seller = Deed.Nobody, Origin = (ushort)From(slot), Job = id });
            job.Taken = true;
            jobs[slot] = job;
            TellRpc($"İş alındı: {job.Text}. Mallar yükleme yerinde.");
        }

        /// Give it up: the owner fetches the goods, wherever they are.
        public void ServerGiveUp(int slot, ushort id)
        {
            var job = At(slot);
            if (id == 0 || job.Id != id || !job.Taken) return;
            foreach (var it in Item.All.Where(i => i.Deed.Job == id).ToList()) it.NetworkObject.Despawn();
            Clear(slot);
            TellRpc("İşten vazgeçildi, sahibi malını geri aldı.");
        }

        public bool ServerArrived(Item it, int place, Player who, out int pay, out bool done)
        {
            pay = 0;
            done = false;
            if (!Find(it.Deed.Job, out var job, out int slot) || job.To != place) return false;
            pay = Pay(job, it, who);
            job.Arrived++;
            done = job.Arrived >= job.Count;
            if (done) Clear(slot);
            else jobs[slot] = job;
            return true;
        }

        void Clear(int slot)
        {
            jobs[slot] = default;
            age[slot] = 0;
        }

        [Rpc(SendTo.Everyone)]
        void TellRpc(string text) => Hud.Notify(text);

        // --- saving --------------------------------------------------------------------------------------------------------

        public Job[] ServerState => Enumerable.Range(0, jobs.Count).Select(i => jobs[i]).ToArray();

        /// Returns false when the save does not fit these boards; then freight in it has no owner.
        public bool ServerRestore(Job[] saved)
        {
            if (saved == null || saved.Length > jobs.Count) return false;
            for (int i = 0; i < saved.Length; i++) (jobs[i], age[i]) = (saved[i], 0);
            return true;
        }
    }
}
