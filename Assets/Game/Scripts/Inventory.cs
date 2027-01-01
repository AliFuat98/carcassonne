using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    /// What a player carries: two pockets, four more slots while wearing a bag, and one big thing in both hands.
    /// The owner asks, the server checks and moves the items.
    public class Inventory : NetworkBehaviour
    {
        public const int Pockets = 2, BagSlots = 4, MaxSlots = Pockets + BagSlots;
        public const float FillTime = 3.5f, PourTime = 4;
        const float ServerReach = 3.6f;

        readonly NetworkVariable<byte> selected = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        Player player;
        static readonly Collider[] near = new Collider[32];

        public Item Bag => Item.At(ItemWhere.Worn, NetworkObjectId);
        public Item Hands => Item.At(ItemWhere.Hands, NetworkObjectId);
        /// The jerrycan, while carrying it.
        public Item Can => Hands is { } h && h && h.Kind == ItemKind.Jerrycan ? h : null;
        /// Whose pockets these are.
        public Player Owner => player;
        /// How much of the walking speed is left with what is in both hands.
        public float CarrySpeed => Hands ? 1 - Hands.Info.Weight / 140 * Skills.By(player, Skill.StrongBack, Skills.WeightFelt) : 1;
        public int SlotCount => Bag ? MaxSlots : Pockets;
        public int Selected => Mathf.Min(selected.Value, SlotCount - 1);
        public Item Held => IsSpawned ? Hands ? Hands : Slot(Selected) : null;

        /// What the left mouse button does right now, or null.
        public string UseText { get; private set; }

        void Awake() => player = GetComponent<Player>();

        public Item Slot(int i)
        {
            if (i < Pockets) return Item.At(ItemWhere.Slot, NetworkObjectId, i);
            var bag = Bag;
            return bag ? Item.At(ItemWhere.InBag, bag.NetworkObjectId, i - Pockets) : null;
        }

        public int FreeSlot()
        {
            if (!Slot(Selected)) return Selected;
            for (int i = 0; i < SlotCount; i++)
                if (!Slot(i)) return i;
            return -1;
        }

        public Item Find(ItemKind kind)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                var it = Slot(i);
                if (it && it.Kind == kind) return it;
            }
            return null;
        }

        /// Lira in the pockets and the bag.
        public int Money
        {
            get
            {
                float sum = 0;
                for (int i = 0; i < SlotCount; i++)
                    if (Slot(i) is { } it && it && it.Kind == ItemKind.Cash) sum += it.Amount;
                return Mathf.RoundToInt(sum);
            }
        }

        /// Money goes onto the money that is already there.
        public bool HasRoom(ItemKind small) => FreeSlot() >= 0 || small == ItemKind.Cash && Find(small);

        // --- owner ---------------------------------------------------------------------------------------

        public void OwnerUpdate(InputFrame f, Player friend)
        {
            UseText = null;
            if (player.Down) return;
            int slot = f.Slot > 0 ? f.Slot - 1 : f.Scroll != 0 ? (Selected + f.Scroll + SlotCount) % SlotCount : Selected;
            if (slot < SlotCount && slot != selected.Value) selected.Value = (byte)slot;
            if (f.Drop && Held) DropRpc();
            if (f.DropBag && Bag) DropBagRpc();
            var it = Held;
            if (!it) return;
            var info = it.Info;
            bool feed = friend && info.Edible && friend.Needs.Wants(info), give = friend && !info.Edible && (it == Hands ? !friend.Inventory.Hands && friend.CanCarry(it.Kind) : friend.Inventory.HasRoom(it.Kind));
            if (info.Edible && it.Amount <= 0) UseText = null;
            else if (feed) UseText = info.Water > info.Food ? "arkadaşına içir" : "arkadaşına yedir";
            else if (give) UseText = "arkadaşına ver";
            else if (info.Edible && player.Needs.Wants(info)) UseText = info.Use;
            if (f.Use && UseText != null) UseRpc(feed || give ? friend : player);
        }

        // --- server --------------------------------------------------------------------------------------------

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void TakeRpc(NetworkBehaviourReference reference)
        {
            if (player.Down || player.Car || !reference.TryGet(out Item it)) return;
            if (!Close(it.transform.position))
            {
                Debug.Log($"{name} is too far from {it.Kind}: {Vector3.Distance(transform.position, it.transform.position):0.0} m");
                return;
            }
            if (Hands) return;
            switch (it.Place.Where)
            {
                case ItemWhere.Ground: break;
                case ItemWhere.OnCar when it.Car && it.Car.InReach(it.Place.Index): break;
                case ItemWhere.Bed when it.Car && (player.Bed == it.Car || !player.Bed && it.Car.GateOpen): break;
                case ItemWhere.UnderCar when it.Car && it.Car.Damage.Mounted(it.Place.Index): break;
                default: return;
            }
            if (!it.ForSale) { ServerGive(it); return; }
            // Asked first: taking one makes the next dearer.
            int price = Trade.Instance.PriceOf(it, player);
            if (Trade.Instance.CanBuy(it, this) && ServerGive(it)) Trade.Instance.ServerBought(it, price, this);
        }

        /// Takes this much out of the pockets, or all there is. Returns how much it was.
        public int ServerPay(int lira)
        {
            int left = lira;
            for (int i = 0; i < SlotCount && left > 0; i++)
            {
                var it = Slot(i);
                if (!it || it.Kind != ItemKind.Cash) continue;
                int part = Mathf.Min(left, Mathf.RoundToInt(it.Amount));
                left -= part;
                it.ServerSetAmount(it.Amount - part);
                if (it.Amount < .5f) ServerRemove(it);
            }
            return lira - left;
        }

        /// Puts money into the hand. With nowhere to keep it, it stays on the table.
        public void ServerEarn(int lira, Vector3 table)
        {
            if (lira <= 0) return;
            if (!HasRoom(ItemKind.Cash) && Physics.Raycast(table + Vector3.up * .6f, Vector3.down, out var top, 3, 1, QueryTriggerInteraction.Ignore)) table = top.point;
            var it = Item.ServerSpawn(Station.Instance.ItemPrefab, ItemKind.Cash, table, transform.rotation, null, lira);
            if (ServerGive(it)) return;
            FullRpc();
        }

        [Rpc(SendTo.Owner)]
        void FullRpc() => Hud.Notify("Ceplerin dolu, paran tezgâhta duruyor.");

        /// Shows its owner what they just got.
        [Rpc(SendTo.Owner)]
        void ShowRpc(byte slot) => selected.Value = slot;

        bool ServerGive(Item it)
        {
            switch (it.Kind)
            {
                case ItemKind.Bag:
                    if (Bag) return false;
                    it.ServerPut(ItemWhere.Worn, NetworkObjectId);
                    return true;
                case ItemKind.Jerrycan or ItemKind.Wheel or ItemKind.Melons or ItemKind.Eggs or ItemKind.Fridge:
                    if (Hands || !player.CanCarry(it.Kind)) return false;
                    it.ServerPut(ItemWhere.Hands, NetworkObjectId);
                    return true;
            }
            for (int k = 0; it.Kind == ItemKind.Cash && k < SlotCount; k++)
            {
                var more = Slot(k);
                if (!more || more == it || more.Kind != ItemKind.Cash) continue;
                more.ServerSetAmount(more.Amount + it.Amount);
                ServerRemove(it);
                ShowRpc((byte)k);
                return true;
            }
            int i = FreeSlot();
            if (i < 0) return false;
            if (it.Kind == ItemKind.Cash) ShowRpc((byte)i);
            if (i < Pockets) it.ServerPut(ItemWhere.Slot, NetworkObjectId, i);
            else it.ServerPut(ItemWhere.InBag, Bag.NetworkObjectId, i - Pockets);
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void DropRpc()
        {
            if (Held && !player.Down) ServerThrow(Held);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void DropBagRpc()
        {
            if (Bag && !player.Down) ServerThrow(Bag);
        }

        void ServerThrow(Item it)
        {
            if (player.Car)
            {
                // Out of the window, with the speed of the car.
                Transform c = player.Car.transform;
                float side = player.SeatIndex % 2 == 0 ? -1 : 1;
                Vector3 from = player.Car.SeatAnchors[player.SeatIndex].position + c.right * (side * .85f) + c.up * .5f;
                it.ServerDrop(from, c.rotation, player.Car.Velocity + c.right * (side * 1.4f) + Vector3.up);
                return;
            }
            if (player.Bed)
            {
                // Goods go down on the bed. Anything else flies over the side.
                Transform b = player.Bed.transform;
                Vector3 feet = player.Rider.Feet;
                if (it.Info.Goods)
                {
                    if (player.Bed.Cargo.FindSpot(it, new Vector2(feet.x, feet.z + .5f), 0, 5, CarCargo.Front, out var spot)) player.Bed.Cargo.ServerPlace(it, spot, 0);
                    return;
                }
                float to = Vector3.Dot(player.Aim * Vector3.forward, b.right) < 0 ? -1 : 1;
                it.ServerDrop(b.TransformPoint(new Vector3(to * 1.45f, CarCargo.Floor + 1.1f, feet.z)), b.rotation, player.Bed.Velocity + b.right * (to * 1.6f) + Vector3.up);
                return;
            }
            Quaternion aim = player.Aim;
            if (it.Info.Goods)
            {
                // Set down, not thrown.
                Vector3 ahead = Vector3.ProjectOnPlane(aim * Vector3.forward, Vector3.up).normalized, chest = transform.position + Vector3.up * .5f;
                float clear = Physics.Raycast(chest, ahead, out var wall, 1.1f, 1, QueryTriggerInteraction.Ignore) ? Mathf.Max(0, wall.distance - .4f) : .75f;
                it.ServerDrop(transform.position + ahead * clear + Vector3.up * .12f, Quaternion.LookRotation(ahead), Vector3.zero);
                return;
            }
            Vector3 eye = transform.position + Vector3.up * 1.3f, dir = aim * Vector3.forward;
            float room = Physics.Raycast(eye, dir, out var hit, .8f, 1, QueryTriggerInteraction.Ignore) ? hit.distance - .25f : .55f;
            it.ServerDrop(eye + dir * Mathf.Max(0, room), Quaternion.Euler(0, aim.eulerAngles.y, 0), dir * 2.4f + Vector3.up * .8f);
        }

        /// A crash: what was in the hands flies on through the windscreen.
        public void ServerFling(Vector3 speed)
        {
            Transform c = player.Ride.transform;
            Vector3 from = player.Bed ? player.transform.position + c.up * 1.2f + c.right * (Mathf.Sign(player.Rider.Feet.x) * 1.3f) : player.Car.SeatAnchors[player.SeatIndex].position + c.up * .75f + c.forward * .5f;
            if (Held.Info.Goods) Held.ServerHurt(Held.Info.Fall + .2f);
            Held.ServerDrop(from, c.rotation, speed * .7f + Vector3.up * 2.2f);
        }

        /// Everything falls beside the player. A bag keeps its contents.
        public void ServerDropAll()
        {
            int n = 0;
            foreach (var it in Item.All.ToArray())
            {
                if (it.Place.Holder != NetworkObjectId || it.Place.Where is not (ItemWhere.Slot or ItemWhere.Hands or ItemWhere.Worn)) continue;
                if (player.Ride) { ServerThrow(it); continue; }
                Vector3 side = Quaternion.Euler(0, 70 * n++, 0) * Vector3.forward;
                it.ServerDrop(transform.position + Vector3.up * .5f + side * .45f, Quaternion.LookRotation(side), side * .6f);
            }
        }

        public override void OnNetworkDespawn()
        {
            // A friend who leaves must not take the only first aid kit along.
            if (IsServer && !NetworkManager.ShutdownInProgress) ServerDropAll();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void UseRpc(NetworkBehaviourReference reference)
        {
            var it = Held;
            if (player.Down || !it || !reference.TryGet(out Player target) || target.Down) return;
            if (target != player && !Close(target.transform.position + Vector3.up)) return;
            var info = it.Info;
            if (info.Edible)
            {
                if (it.Amount <= 0 || !target.Needs.Wants(info)) return;
                target.Needs.ServerConsume(info);
                it.ServerSetAmount(it.Amount - 1);
                ConsumeRpc(target == player);
                if (it.Amount <= 0 && it.Kind != ItemKind.Canteen) ServerRemove(it);
            }
            else if (target != player) target.Inventory.ServerGive(it);
        }

        static void ServerRemove(Item it) => it.NetworkObject.Despawn();

        [Rpc(SendTo.Everyone)]
        void ConsumeRpc(bool self)
        {
            if (self) player.Body.Consume();
        }

        /// The timed jobs around the world. The owner has already held the key long enough.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void WorkRpc(InteractKind kind, int index)
        {
            if (player.Down || player.Ride || !NearA(kind, index, out var spot)) return;
            var can = Can;
            switch (kind)
            {
                case InteractKind.Pump:
                    if (!can) break;
                    Trade.Instance.ServerSpend(Trade.Instance.FuelCost(can.Info.Full - can.Amount), this, spot.transform.position);
                    can.ServerSetAmount(can.Info.Full);
                    break;
                case InteractKind.FuelCap:
                    if (!can || spot.Car.Velocity.magnitude > 1) break;
                    float poured = spot.Car.ServerRefuel(can.Amount);
                    can.ServerSetAmount(can.Amount - poured);
                    player.Skills.ServerGain(Branch.Fixer, poured * Skills.PerLitre);
                    break;
                case InteractKind.Trunk:
                    if (!Held || !spot.Car.TrunkOpen && Held.Kind != ItemKind.Wheel) break;
                    int free = spot.Car.FreeTrunkSlot(Held.Kind);
                    if (free >= 0) Held.ServerPut(ItemWhere.OnCar, spot.Car.NetworkObjectId, free);
                    break;
                case InteractKind.Wheel:
                    ServerWheelJob(spot.Car, index);
                    break;
                case InteractKind.Hood:
                    var tools = Find(ItemKind.Tools);
                    if (!tools || !spot.Car.Damage.NeedsTools) break;
                    player.Skills.ServerGain(Branch.Fixer, Skills.PerRepair + Skills.PerWreck * (1 - spot.Car.Damage.Engine));
                    spot.Car.Damage.ServerRepair();
                    ServerWearKit(tools);
                    break;
                case InteractKind.Tap:
                    var bottle = Held;
                    if (player.Needs.Smelly) player.Needs.ServerWash();
                    else if (bottle && bottle.Kind == ItemKind.Canteen && bottle.Amount < bottle.Info.Full) bottle.ServerSetAmount(bottle.Info.Full);
                    else player.Needs.ServerDrink();
                    break;
                case InteractKind.Toilet:
                    player.Needs.ServerRelieve(true);
                    break;
                case InteractKind.Bush:
                    var paper = Find(ItemKind.Paper);
                    player.Needs.ServerRelieve(paper);
                    if (!paper) break;
                    paper.ServerSetAmount(paper.Amount - 1);
                    if (paper.Amount <= 0) ServerRemove(paper);
                    break;
            }
        }

        void ServerWearKit(Item tools)
        {
            tools.ServerSetAmount(tools.Amount - Skills.By(player, Skill.ThriftyKit, Skills.KitUse));
            if (tools.Amount <= .01f) ServerRemove(tools);
        }

        /// This flat tyre can be patched where it is. Whoever takes the jack into the hand wants to change it.
        public bool CanPatch(Car car, int wheel) => player.Skills.Has(Skill.Patch) && car.JackedWheel < 0 && car.Damage.Flat(wheel) && !Hands && Find(ItemKind.Tools) && !(Held && Held.Kind == ItemKind.Jack);

        /// The next step of changing a wheel: jack under the car, old wheel off, new wheel on.
        void ServerWheelJob(Car car, int i)
        {
            if (car.Velocity.magnitude > .5f) return;
            if (CanPatch(car, i))
            {
                car.Damage.ServerFitWheel(i, Skills.PatchTo);
                player.Skills.ServerGain(Branch.Fixer, Skills.PerPatch);
                ServerWearKit(Find(ItemKind.Tools));
            }
            else if (!car.Jack)
            {
                var jack = Find(ItemKind.Jack);
                if (jack && !Hands) jack.ServerPut(ItemWhere.UnderCar, car.NetworkObjectId, i);
            }
            else if (car.Jack.Place.Index != i) return;
            else if (car.Damage.Mounted(i))
            {
                if (Hands) return;
                var off = Item.ServerSpawn(Station.Instance.ItemPrefab, ItemKind.Wheel, car.WheelMeshes[i].position, car.transform.rotation);
                if (car.Damage.Tyre(i) < .35f) player.Skills.ServerGain(Branch.Fixer, Skills.PerWheel);
                off.ServerSetAmount(car.Damage.ServerTakeWheel(i) * off.Info.Full);
                off.ServerPut(ItemWhere.Hands, NetworkObjectId);
            }
            else if (Hands && Hands.Kind == ItemKind.Wheel)
            {
                car.Damage.ServerFitWheel(i, Hands.Amount / Hands.Info.Full);
                ServerRemove(Hands);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void ReviveRpc(NetworkBehaviourReference reference)
        {
            var kit = Find(ItemKind.FirstAid);
            if (player.Down || !kit || !reference.TryGet(out Player friend) || !friend.Down || !Close(friend.transform.position + Vector3.up * .5f)) return;
            friend.Needs.ServerRevive();
            ServerRemove(kit);
        }

        bool Close(Vector3 p) => Vector3.Distance(transform.position + Vector3.up, p) < ServerReach;

        bool NearA(InteractKind kind, int index, out Interactable spot)
        {
            int n = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up, 2.8f, near, LayerMask.GetMask("Interact"), QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
                if (near[i].TryGetComponent(out spot) && spot.Kind == kind && spot.Index == index) return true;
            spot = null;
            return false;
        }

        // --- where carried things are drawn ------------------------------------------------------------------------

        /// False when the item is out of sight.
        public bool PoseOf(Item it, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            bool driving = player.SeatIndex == 0;
            if (it.Place.Where == ItemWhere.Worn)
            {
                // Out of sight while something bigger is on the back.
                if (driving || Hands && Hands.Info.OnBack) return false;
                player.Body.BagPose(player.Car, out position, out rotation);
                return true;
            }
            if (it != Held) return false;
            // While choosing its place on the bed, its owner sees it there instead of right in front of the eyes.
            if (player.IsOwner && player.Placing && !it.Info.OnBack) return false;
            if (it.Info.OnBack) player.Body.BackPose(it.Info, out position, out rotation);
            else if (it.Place.Where == ItemWhere.Hands) player.Body.CarryPose(it.Info, out position, out rotation);
            // The driver needs both hands, so the item only appears while eating or drinking.
            else if (driving && !player.Body.Consuming || player.Down) return false;
            else player.Body.GripPose(it.Info, out position, out rotation);
            return true;
        }
    }
}
