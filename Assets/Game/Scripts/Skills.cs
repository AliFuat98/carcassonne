using System;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// Branch after branch, PerBranch each: the first opens the second and the third, those open the fourth and the fifth.
    public enum Skill : byte
    {
        HeavyFoot, QuickShift, GentleRide, Thrifty, SteadyHands,
        GoodEye, Bargain, SharpEars, HardSell, FairWord,
        FirmGrip, StrongBack, KnotMaster, Unshaken, TieMoving,
        QuickHands, ThriftyKit, ToughTyres, Patch, EngineEar
    }

    public enum Branch : byte { Driver, Trader, Porter, Fixer }

    /// What a player has become good at. Doing something makes you better at it, and every level of a branch gives a point
    /// to spend there. It belongs to the player, not to the journey: it is kept on their own computer and comes along
    /// into every game.
    [RequireComponent(typeof(Player))]
    public class Skills : NetworkBehaviour
    {
        public const int Branches = 4, PerBranch = 5;

        // What each skill does. The texts below are made from the same numbers.
        public const float Torque = 1.10f, ShiftGap = .35f, Shaking = .8f, FuelUse = .7f, HitLoss = .65f;
        public const float BuyAt = .92f, SellAt = 1.08f, FreightAt = 1.25f;
        public const float SlipBy = .8f, WeightFelt = .5f, StrapWear = .6f, StumbleBy = .4f;
        public const float WorkTime = .7f, KitUse = .5f, TyreWear = .7f, PatchTo = .5f;

        // Experience for what somebody does.
        const float PerMetre = .01f, PerSecondHeld = .25f, PerMetreCarried = .05f, HeldFrom = 4;
        public const float PerLiraSold = .1f, PerLiraFreight = .25f, PerRepair = 8, PerWreck = 10, PerWheel = 8, PerLitre = .15f, PerPatch = 4;
        /// Experience in all from which on a branch has one more level.
        static readonly float[] levels = { 15, 45, 95, 165, 260 };

        public class About { public string Name, Text; }

        public static readonly About[] BranchInfo =
        {
            new() { Name = "Sürücü", Text = "Kamyonu sürdükçe ilerler, kasada mal varken iki kat." },
            new() { Name = "Esnaf", Text = "Mal sattıkça ve emanet teslim ettikçe ilerler." },
            new() { Name = "Hamal", Text = "Yolda yük tuttukça ve mal taşıdıkça ilerler." },
            new() { Name = "Usta", Text = "Tamir ettikçe, teker değiştirdikçe, benzin doldurdukça ilerler." }
        };

        static string Less(float times) => $"%{(1 - times) * 100:0}";
        static string More(float times) => $"%{(times - 1) * 100:0}";

        static readonly About[] info =
        {
            new() { Name = "Ağır ayak", Text = $"Sen sürerken motor {More(Torque)} daha güçlü çeker." },
            new() { Name = "Hızlı vites", Text = "Vites değiştirirken kamyon neredeyse hiç hız kaybetmez." },
            new() { Name = "Yük gözeten", Text = $"Sen sürerken kasadaki yük ve insanlar {Less(Shaking)} daha az savrulur." },
            new() { Name = "Az yakar", Text = $"Sen sürerken kamyon {Less(FuelUse)} daha az benzin yakar." },
            new() { Name = "Usta direksiyon", Text = $"Sen sürerken çarpmalar kamyona ve yüke {Less(HitLoss)} daha az zarar verir." },

            new() { Name = "Göz kararı", Text = "Mala bakınca fiyatın o gün iyi mi kötü mü olduğunu anlarsın." },
            new() { Name = "Pazarlık", Text = $"Aldığın her şey {Less(BuyAt)} daha ucuz." },
            new() { Name = "Kulağı delik", Text = "Panoda öteki yerin fiyatını söylenti olarak değil, tam olarak görürsün." },
            new() { Name = "Sıkı satıcı", Text = $"Sattığın mal {More(SellAt)} daha çok para eder." },
            new() { Name = "Sözü geçer", Text = $"Teslim ettiğin emanetler {More(FreightAt)} daha çok para getirir." },

            new() { Name = "Sağlam tutuş", Text = $"Tuttuğun yük elinden {Less(SlipBy)} daha yavaş kayar." },
            new() { Name = "Kuvvetli sırt", Text = "Taşıdığın mal seni yarı yarıya daha az yavaşlatır." },
            new() { Name = "Düğüm ustası", Text = $"Bağladığın kayışlar {Less(StrapWear)} daha yavaş gevşer." },
            new() { Name = "Sarsılmaz", Text = "Kasada ayaktayken frenlerde ve virajlarda çok daha az savrulursun." },
            new() { Name = "Giderken bağlamak", Text = "Kamyon giderken de yeni kayış bağlayabilirsin." },

            new() { Name = "Eli çabuk", Text = $"Tamir ve teker işleri {Less(WorkTime)} daha kısa sürer." },
            new() { Name = "Tutumlu takım", Text = "Tamir takımı sende iki kat dayanır." },
            new() { Name = "Sağlam lastik", Text = $"Sen kamyondayken lastikler {Less(TyreWear)} daha az yıpranır." },
            new() { Name = "Yama", Text = $"Patlak lastiği sökmeden, tamir takımıyla yamarsın. Yamalı lastik %{PatchTo * 100:0} sağlam olur." },
            new() { Name = "Motor kulağı", Text = "Sen kamyondayken hasarlı motor teklemez." }
        };

        public static About InfoOf(Skill s) => info[(int)s];
        public static Branch BranchOf(Skill s) => (Branch)((int)s / PerBranch);
        public static Skill At(int branch, int node) => (Skill)(branch * PerBranch + node);
        /// What has to be learned before, if anything.
        public static Skill? Before(Skill s) => ((int)s % PerBranch) switch { 0 => null, 1 or 2 => At((int)BranchOf(s), 0), _ => (Skill)((int)s - 2) };

        /// One bit for each. Everybody knows what everybody can do; the experience only its owner.
        readonly NetworkVariable<int> learned = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly float[] experience = new float[Branches];

        Player player;
        Vector3 last;
        bool changed;
        float nextSave;

        void Awake() => player = GetComponent<Player>();

        public bool Has(Skill s) => (learned.Value >> (int)s & 1) != 0;

        /// Shorthand for the effects: with when this player has the skill, 1 when not or when there is nobody.
        public static float By(Player p, Skill s, float with) => p && p.Skills.Has(s) ? with : 1;

        public int Level(int branch)
        {
            int n = 0;
            while (n < levels.Length && experience[branch] >= levels[n]) n++;
            return n;
        }

        /// 0..1 on the way to the next level.
        public float ToNext(int branch)
        {
            int n = Level(branch);
            return n == levels.Length ? 1 : Mathf.InverseLerp(n == 0 ? 0 : levels[n - 1], levels[n], experience[branch]);
        }

        /// Left to spend.
        public int Points(int branch)
        {
            int n = Level(branch);
            for (int i = 0; i < PerBranch; i++)
                if (Has(At(branch, i))) n--;
            return Mathf.Max(0, n);
        }

        public bool AnyPoints
        {
            get
            {
                for (int b = 0; b < Branches; b++)
                    if (Points(b) > 0) return true;
                return false;
            }
        }

        public bool Open(Skill s) => !Has(s) && (Before(s) is not { } b || Has(b));

        public bool Learn(Skill s)
        {
            if (!IsOwner || !Open(s) || Points((int)BranchOf(s)) <= 0) return false;
            learned.Value |= 1 << (int)s;
            Save(false);
            return true;
        }

        // --- getting better ------------------------------------------------------------------------------------

        void Gain(Branch branch, float much)
        {
            int b = (int)branch, before = Level(b);
            if (before == levels.Length) return;
            experience[b] = Mathf.Min(experience[b] + much, levels[^1]);
            changed = true;
            if (Level(b) == before) return;
            Hud.Notify($"{BranchInfo[b].Name} olarak ilerledin. Haritadan yeni bir ustalık seç: {GameInput.Name("Tab", "Görünüm")}");
            Save(false);
        }

        /// For what only the server sees being done.
        public void ServerGain(Branch branch, float much)
        {
            if (much > 0) GainRpc(branch, much);
        }

        [Rpc(SendTo.Owner)]
        void GainRpc(Branch branch, float much) => Gain(branch, much);

        void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            Vector3 now = transform.position, way = now - last;
            last = now;
            float dt = Time.deltaTime;
            if (player.Car && player.SeatIndex == 0)
                Practise(Branch.Driver, Mathf.Abs(player.Car.ForwardSpeed) * dt * PerMetre * (player.Car.Cargo.Count > 0 ? 2 : 1));
            else if (player.Bed)
            {
                if (player.Rider.Holding && player.Bed.Velocity.magnitude > HeldFrom) Practise(Branch.Porter, PerSecondHeld * dt);
            }
            else if (!player.Ride && player.Inventory.Hands is { } h && h && h.Info.Goods)
            {
                way.y = 0;
                if (way.magnitude < 1) Practise(Branch.Porter, way.magnitude * PerMetreCarried); // farther in one frame is no walking
            }
            if (changed && Time.unscaledTime > nextSave) Save(false);
        }

        void Practise(Branch branch, float much)
        {
            if (much > 0) Gain(branch, much);
        }

        // --- keeping it ---------------------------------------------------------------------------------------------

        [Serializable]
        class Data
        {
            public int Version = 1, Learned;
            public float[] Experience;
        }

        const string File = "ustalik";

        public override void OnNetworkSpawn()
        {
            if (!IsOwner) return;
            last = transform.position;
            nextSave = Time.unscaledTime + 30;
            var data = SaveGame.Load<Data>(File);
            if (data?.Experience == null) return;
            for (int i = 0; i < Branches && i < data.Experience.Length; i++) experience[i] = Mathf.Clamp(data.Experience[i], 0, levels[^1]);
            learned.Value = data.Learned & ((1 << Branches * PerBranch) - 1);
        }

        public override void OnNetworkDespawn()
        {
            if (IsOwner && changed) Save(true);
        }

        void OnApplicationQuit()
        {
            if (IsSpawned && IsOwner && changed) Save(true);
        }

        void Save(bool atOnce)
        {
            changed = false;
            nextSave = Time.unscaledTime + 30;
            SaveGame.Keep(File, JsonUtility.ToJson(new Data { Learned = learned.Value, Experience = experience }), atOnce);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hooks, on the owner's computer.
        public void DevGain(Branch branch, float much) => Gain(branch, much);
        public void DevSet(params Skill[] skills)
        {
            int bits = 0;
            foreach (var s in skills) bits |= 1 << (int)s;
            learned.Value = bits;
        }
#endif
    }
}
