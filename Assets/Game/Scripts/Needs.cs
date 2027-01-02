using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace Yol
{
    /// Hunger, thirst and toilet, and what happens when they are ignored. Runs on the server.
    public class Needs : NetworkBehaviour
    {
        [Header("Minutes from full to empty (toilet: empty to full)")]
        public float FoodMinutes = 15;
        public float WaterMinutes = 10, BladderMinutes = 18;
        [Header("Fainting")]
        public float RescueSeconds = 90;
        /// Used when nobody is left standing to help.
        public float AloneSeconds = 8;
        public ParticleSystem Stink;

        public const float Low = 25, Urgent = 80;

        /// x food, y water, z bladder; 0..100
        readonly NetworkVariable<Vector3> levels = new(new Vector3(85, 85, 10));
        readonly NetworkVariable<bool> down = new(), smelly = new();
        readonly NetworkVariable<double> wakeAt = new();

        Player player;
        Vector3 exact = new(85, 85, 10);

        public float Food => levels.Value.x;
        public float Water => levels.Value.y;
        public float Bladder => levels.Value.z;
        public bool Down => IsSpawned && down.Value;
        public bool Smelly => smelly.Value;
        public float SecondsLeft => Mathf.Max(0, (float)(wakeAt.Value - NetworkManager.ServerTime.Time));

        public bool Wants(ItemInfo i) => i.Food > 0 && Food < 96 || i.Water > 0 && i.Food == 0 && Water < 96;

        void Awake() => player = GetComponent<Player>();

        public override void OnNetworkSpawn()
        {
            if (!IsOwner) return;
            levels.OnValueChanged += (a, b) =>
            {
                if (a.x >= Low && b.x < Low) Hud.Notify("Karnın guruldadı. Bir şeyler ye.");
                if (a.y >= Low && b.y < Low) Hud.Notify("Boğazın kurudu. Su iç.");
                if (a.z < Urgent && b.z >= Urgent) Hud.Notify("Çok sıkıştın! Tuvalet ya da çalı bul.");
            };
            smelly.OnValueChanged += (_, on) => Hud.Notify(on ? "Kötü kokuyorsun. Çeşmede yıkan." : "Tertemiz oldun.");
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (Stink && Stink.isEmitting != smelly.Value) { if (smelly.Value) Stink.Play(); else Stink.Stop(); }
            if (!IsServer) return;
            if (down.Value)
            {
                double now = NetworkManager.ServerTime.Time;
                if (!Player.All.Any(p => !p.Down)) wakeAt.Value = System.Math.Min(wakeAt.Value, now + AloneSeconds);
                if (now >= wakeAt.Value) ServerDie();
                return;
            }
            float effort = !player.Ride && player.Speed > 3.5f ? 1.8f : 1, t = Time.deltaTime / 60 * 100;
            exact -= new Vector3(t / FoodMinutes * effort, t / WaterMinutes * effort, -t / BladderMinutes);
            ServerChanged(.25f);
        }

        void ServerChanged(float step = 0)
        {
            for (int i = 0; i < 3; i++) exact[i] = Mathf.Clamp(exact[i], 0, 100);
            if (exact.z >= 100)
            {
                exact.z = 0;
                smelly.Value = true;
            }
            bool faint = exact.x <= 0 || exact.y <= 0;
            Vector3 d = exact - levels.Value;
            if (faint || Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z)) >= step) levels.Value = exact;
            if (!faint || down.Value) return;
            wakeAt.Value = NetworkManager.ServerTime.Time + RescueSeconds;
            down.Value = true;
        }

        public void ServerConsume(ItemInfo i)
        {
            exact += new Vector3(i.Food, i.Water, i.Water * .35f + i.Food * .12f);
            ServerChanged();
        }

        public void ServerDrink()
        {
            exact += new Vector3(0, 30, 10);
            ServerChanged();
        }

        public void ServerRelieve(bool clean)
        {
            exact.z = 0;
            if (!clean) smelly.Value = true;
            ServerChanged();
        }

        public void ServerWash() => smelly.Value = false;

        public void ServerRevive()
        {
            exact = new Vector3(Mathf.Max(exact.x, 45), Mathf.Max(exact.y, 45), exact.z);
            down.Value = false;
            ServerChanged();
        }

        /// Nobody came in time: wake up beside the truck with empty hands.
        void ServerDie()
        {
            player.Inventory.ServerDropAll();
            player.ServerLeaveSeat();
            exact = new Vector3(70, 70, 0);
            smelly.Value = false;
            down.Value = false;
            ServerChanged();
            player.WakeRpc(WorldPoint.Of(GameSession.BesideTruck(player.Slot)));
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hook, server only.
        public void DevSet(float food, float water, float bladder)
        {
            exact = new Vector3(food, water, bladder);
            ServerChanged();
        }
#endif
    }
}
