using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// Money of the whole crew, and what they get for goods. Sits on the truck.
    public class Trade : NetworkBehaviour
    {
        public static Trade Instance { get; private set; }
        /// In the order of their depots.
        public static readonly string[] Places = { "Köy", "Benzinlik" };

        public AudioClip Cash;

        readonly NetworkVariable<int> money = new();
        public int Money => money.Value;

        void Awake() => Instance = this;

        public override void OnNetworkSpawn()
        {
            if (IsServer) money.Value = 0;
        }

        /// Handed in at a depot: pays by how whole it still is.
        public void ServerDeliver(Item it, int depot, Player who)
        {
            if (!it.Info.Goods || it.Origin == depot) return;
            int pay = it.Info.Worth(it.Amount);
            money.Value += pay;
            PaidRpc(it.Kind, it.Amount, pay, depot);
            it.NetworkObject.Despawn();
        }

        [Rpc(SendTo.Everyone)]
        void PaidRpc(ItemKind kind, float whole, int pay, int depot)
        {
            Hud.Notify($"{ItemInfo.Of(kind).Name}: %{whole * 100:0} sağlam, +{pay} lira");
            foreach (var spot in Station.Instance.Depots)
                if (spot && spot.Index == depot && Cash) AudioSource.PlayClipAtPoint(Cash, spot.transform.position, .7f);
        }
    }
}
