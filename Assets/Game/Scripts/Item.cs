using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    public enum ItemWhere : byte { Ground, Slot, Hands, Worn, InBag, OnCar, UnderCar, Bed }

    /// Where an item is. Holder is the NetworkObjectId of the player, bag or car that has it. Index is the
    /// slot; in a car's luggage space the place there, and for a jack under a car the wheel it lifts.
    public struct ItemPlace : INetworkSerializable, IEquatable<ItemPlace>
    {
        public ItemWhere Where;
        public byte Index;
        public bool Settled;
        public ulong Holder;
        public WorldPoint Position;
        public Vector3 Velocity;
        public Quaternion Rotation;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Where);
            if (Where != ItemWhere.Ground)
            {
                s.SerializeValue(ref Index);
                s.SerializeValue(ref Holder);
                return;
            }
            s.SerializeValue(ref Settled);
            s.SerializeValue(ref Position);
            s.SerializeValue(ref Velocity);
            s.SerializeValue(ref Rotation);
        }

        public bool Equals(ItemPlace o) => Where == o.Where && Index == o.Index && Settled == o.Settled && Holder == o.Holder
            && Position.Equals(o.Position) && Velocity == o.Velocity && Rotation == o.Rotation;
    }

    /// Whose it is. Small things only ever have a seller.
    [Serializable]
    public struct Deed : INetworkSerializeByMemcpy, IEquatable<Deed>
    {
        public const ushort Nobody = ushort.MaxValue;
        /// The place on whose shelf it still lies, or Nobody.
        public ushort Seller;
        /// The place goods come from.
        public ushort Origin;
        /// Freight: the job it belongs to, else 0.
        public ushort Job;
        /// What the crew gave for it, lira.
        public ushort Paid;

        public static Deed None => new() { Seller = Nobody, Origin = Nobody };

        public bool Equals(Deed o) => Seller == o.Seller && Origin == o.Origin && Job == o.Job && Paid == o.Paid;
    }

    /// Where goods stand on the truck's bed, in the truck's own space. Small enough to send at every step.
    [Serializable]
    public struct BedPose : INetworkSerializeByMemcpy, IEquatable<BedPose>
    {
        public short X, Z;              // millimetres
        public byte Y;                  // centimetres above the floor
        public sbyte LeanX, LeanZ;      // -100..100, at 100 it goes
        /// Quarter turns.
        public byte Turn;
        /// 0 upright, else it lies on its side: 1 to the right, 2 to the left, 3 to the front, 4 to the back.
        public byte Fallen;
        /// How tight its strap is, 0 none..100.
        public byte Strap;

        public Vector2 At => new(X / 1000f, Z / 1000f);
        public Vector2 Lean => new(LeanX / 100f, LeanZ / 100f);

        public bool Equals(BedPose o) => X == o.X && Z == o.Z && Y == o.Y && LeanX == o.LeanX && LeanZ == o.LeanZ && Turn == o.Turn && Fallen == o.Fallen && Strap == o.Strap;

        /// Half the room it takes on the floor, along the truck's x and z.
        public static Vector2 Half(ItemInfo info, int turn, int fallen)
        {
            var s = info.Size;
            var h = turn % 2 == 0 ? new Vector2(s.x, s.z) / 2 : new Vector2(s.z, s.x) / 2;
            if (fallen is 1 or 2) h.x = s.y / 2;
            if (fallen is 3 or 4) h.y = s.y / 2;
            return h;
        }

        public static float Tall(ItemInfo info, int turn, int fallen) => fallen == 0 ? info.Size.y : 2 * (fallen <= 2 ? Half(info, turn, 0).x : Half(info, turn, 0).y);

        public Vector2 HalfOf(ItemInfo info) => Half(info, Turn, Fallen);
        public float TallOf(ItemInfo info) => Tall(info, Turn, Fallen);

        /// Position and rotation of the model in the truck's space.
        public (Vector3, Quaternion) Local(ItemInfo info)
        {
            Quaternion turn = Quaternion.Euler(0, 90 * Turn, 0);
            Vector3 p = new(At.x, CarCargo.Floor + Y / 100f, At.y);
            if (Fallen == 0)
            {
                float most = info.Tips < 90 ? 13 : 7;
                return (p, Quaternion.Euler(Lean.y * most, 0, -Lean.x * most) * turn);
            }
            Vector3 to = Fallen switch { 1 => Vector3.right, 2 => Vector3.left, 3 => Vector3.forward, _ => Vector3.back };
            return (p - to * info.Size.y / 2 + Vector3.up * (TallOf(info) / 2), Quaternion.FromToRotation(Vector3.up, to) * turn);
        }
    }

    /// Anything that can be carried. The server alone decides where it is, so two players can never hold
    /// the same item. Everything else (slots, bags) is read from that. A thrown item falls on every computer
    /// by itself; when it stops on the server, everyone moves their copy to that exact spot.
    [DefaultExecutionOrder(110)]
    public class Item : NetworkBehaviour
    {
        public static readonly List<Item> All = new();

        [Header("One per ItemKind")]
        public GameObject[] Models;
        /// The first of the goods is ItemKind.Melons. How each looks when it is worth little, and tied down.
        public GameObject[] Broken, Straps;
        /// The label on freight, for each of the goods.
        public GameObject[] Tags;
        /// Straps over the shoulders of whoever carries the fridge.
        public GameObject Sling;
        public Collider[] Solids;
        public SphereCollider Trigger;
        public Rigidbody Body;
        /// The jack while it holds up a car, and how tall that model is.
        public GameObject RaisedJack;
        const float RaisedHeight = .46f;
        /// The number of lira, on the band around the notes.
        public TextMesh Sum;
        const float WadHeight = .022f, SumReadable = 7;

        const float MaxFall = 8;

        readonly NetworkVariable<ItemKind> kind = new();
        readonly NetworkVariable<float> amount = new();
        readonly NetworkVariable<ItemPlace> place = new();
        readonly NetworkVariable<BedPose> bed = new();
        readonly NetworkVariable<Deed> deed = new(Deed.None);

        ItemKind startKind;
        ItemPlace startPlace;
        Deed startDeed = Deed.None;
        float? startAmount;
        float age, still;
        bool wasInBed;

        public ItemKind Kind => kind.Value;
        public ItemInfo Info => ItemInfo.Of(kind.Value);
        public float Amount => amount.Value;
        public ItemPlace Place => place.Value;
        public bool Visible => Models[(int)Kind].activeSelf || Info.Goods && Broken[(int)Kind - (int)ItemKind.Melons].activeSelf;
        public BedPose Bed => bed.Value;
        public bool InBed => IsSpawned && place.Value.Where == ItemWhere.Bed;
        public Deed Deed => deed.Value;
        /// Still on a shelf: whoever takes it pays for it.
        public bool ForSale => IsSpawned && deed.Value.Seller != Deed.Nobody;
        /// Goods below this look and count as broken.
        public const float BrokenBelow = .5f;
        public string Name => Kind == ItemKind.Wheel && Amount <= 0 ? "Patlak teker" : Info.Name;

        /// The car this lies in or stands under.
        public Car Car
        {
            get
            {
                if (place.Value.Where is ItemWhere.OnCar or ItemWhere.UnderCar or ItemWhere.Bed)
                    foreach (var car in GameSession.Cars)
                        if (car && car.NetworkObjectId == place.Value.Holder) return car;
                return null;
            }
        }

        /// Server only: still lying where the station put it.
        public bool Untouched { get; private set; } = true;

        public static Item At(ItemWhere where, ulong holder, int index = 0)
        {
            foreach (var it in All)
            {
                var p = it.place.Value;
                if (p.Where == where && p.Holder == holder && p.Index == index) return it;
            }
            return null;
        }

        // --- server ---------------------------------------------------------------------------------

        public static Item ServerSpawn(Item prefab, ItemKind kind, Vector3 position, Quaternion rotation, Deed? deed = null, float? amount = null)
        {
            var it = Instantiate(prefab, position, rotation);
            it.startAmount = amount;
            it.startDeed = deed ?? Deed.None;
            it.startKind = kind;
            it.startPlace = new ItemPlace { Settled = true, Position = WorldPoint.Of(position), Rotation = rotation };
            it.NetworkObject.Spawn(true);
            return it;
        }

        public void ServerPut(ItemWhere where, ulong holder, int index = 0)
        {
            Untouched = false;
            place.Value = new ItemPlace { Where = where, Holder = holder, Index = (byte)index };
        }

        public void ServerDrop(Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            Untouched = false;
            place.Value = new ItemPlace { Position = WorldPoint.Of(position), Rotation = rotation, Velocity = velocity };
        }

        /// On the truck's bed; CarCargo moves it from here on.
        public void ServerPutInBed(Car car, BedPose pose)
        {
            Untouched = false;
            bed.Value = pose;
            place.Value = new ItemPlace { Where = ItemWhere.Bed, Holder = car.NetworkObjectId };
        }

        public void ServerSetBed(BedPose pose)
        {
            if (!bed.Value.Equals(pose)) bed.Value = pose;
        }

        /// A knock that cost goods this share of their worth.
        public void ServerHurt(float loss)
        {
            if (loss > 0) ServerSetAmount(Amount - loss);
        }

        public void ServerSetDeed(Deed value) => deed.Value = value;

        public void ServerSetAmount(float value) => amount.Value = Mathf.Clamp(value, 0, Info.Full);

        void FixedUpdate()
        {
            var p = place.Value;
            if (!IsSpawned || !IsServer || p.Where != ItemWhere.Ground || p.Settled) return;
            Land.Instance.Hold(transform.position, 2);
            age += Time.fixedDeltaTime;
            still = Body.linearVelocity.sqrMagnitude < .004f ? still + Time.fixedDeltaTime : 0;
            bool lost = transform.position.y < -40;
            if (!lost && age < MaxFall && (age < .3f || still < .25f)) return;
            Vector3 at = transform.position;
            // Still rolling after all this time, or fell out of the world: put it on the ground.
            if ((lost || still < .25f) && Physics.Raycast(new Vector3(at.x, lost ? 400 : at.y + 1, at.z), Vector3.down, out var hit, 800, 1, QueryTriggerInteraction.Ignore))
                at = hit.point;
            place.Value = new ItemPlace { Settled = true, Position = WorldPoint.Of(at), Rotation = transform.rotation };
        }

        // --- everyone ---------------------------------------------------------------------------------

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                kind.Value = startKind;
                amount.Value = startAmount ?? ItemInfo.Of(startKind).Full;
                place.Value = startPlace;
                deed.Value = startDeed;
            }
            for (int i = 0; i < Models.Length; i++) Models[i].SetActive(i == (int)Kind);
            Trigger.radius = Kind switch { ItemKind.Wheel => .40f, ItemKind.Bag => .27f, ItemKind.Jerrycan => .22f, ItemKind.Melons or ItemKind.Eggs => .33f, ItemKind.Fridge => .52f, _ => .13f };
            Trigger.transform.localPosition = Vector3.up * (Kind == ItemKind.Wheel ? .44f : Kind == ItemKind.Fridge ? .85f : Kind is ItemKind.Bag or ItemKind.Jerrycan or ItemKind.Melons ? .22f : Kind == ItemKind.Eggs ? .15f : .07f);
            place.OnValueChanged += Moved;
            All.Add(this);
            var p = place.Value;
            transform.SetPositionAndRotation(p.Position.Local, p.Rotation);
            Apply(p);
        }

        public override void OnNetworkDespawn() => All.Remove(this);

        void Moved(ItemPlace old, ItemPlace now)
        {
            if (now.Where == ItemWhere.Ground && (old.Where != ItemWhere.Ground || !now.Settled))
            {
                // Both: an interpolated body would otherwise pull the item back to where it was last seen,
                // which for something hidden in a car is where its owner got in.
                Body.interpolation = RigidbodyInterpolation.None;
                transform.SetPositionAndRotation(now.Position.Local, now.Rotation);
                Body.position = now.Position.Local;
                Body.rotation = now.Rotation;
            }
            Apply(now);
        }

        void Apply(ItemPlace p)
        {
            bool ground = p.Where == ItemWhere.Ground, falling = ground && !p.Settled;
            age = still = 0;
            Trigger.enabled = ground || p.Where is ItemWhere.OnCar or ItemWhere.UnderCar or ItemWhere.Bed;
            if (Kind == ItemKind.Jack) Trigger.transform.localPosition = Vector3.up * (p.Where == ItemWhere.UnderCar ? .24f : .07f);
            for (int i = 0; i < Solids.Length; i++) Solids[i].enabled = falling && i == (int)Kind;
            Body.isKinematic = !falling;
            Body.interpolation = falling ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            if (!falling) return;
            Body.linearVelocity = p.Velocity;
            Body.angularVelocity = Vector3.Cross(Vector3.up, p.Velocity) * (Info.Goods ? .25f : .8f);
        }

        void LateUpdate()
        {
            if (!IsSpawned) return;
            var p = place.Value;
            bool show = false, inBed = p.Where == ItemWhere.Bed;
            bool settledBefore = wasInBed;
            wasInBed = inBed;
            Vector3 at = default;
            Quaternion turn = default;
            switch (p.Where)
            {
                case ItemWhere.Ground:
                    Show(true);
                    if (!p.Settled) return;
                    float k = 1 - Mathf.Exp(-12 * Time.deltaTime);
                    Vector3 lies = p.Position.Local;
                    if ((transform.position - lies).sqrMagnitude > 9) k = 1;
                    if ((transform.position - lies).sqrMagnitude > 1e-6f || Quaternion.Angle(transform.rotation, p.Rotation) > .1f)
                        transform.SetPositionAndRotation(Vector3.Lerp(transform.position, lies, k), Quaternion.Slerp(transform.rotation, p.Rotation, k));
                    return;
                case ItemWhere.OnCar:
                    if (Car is not { } trunk) break;
                    show = true;
                    var slot = trunk.TrunkSlot(p.Index);
                    (at, turn) = (slot.position, slot.rotation);
                    break;
                case ItemWhere.Bed:
                    if (Car is not { } truck) break;
                    show = true;
                    var (goal, face) = bed.Value.Local(Info);
                    // Smoothed in the truck's space, so nothing trembles at speed.
                    if (settledBefore)
                    {
                        float k2 = 1 - Mathf.Exp(-22 * Time.deltaTime);
                        goal = Vector3.Lerp(bedAt, goal, k2);
                        face = Quaternion.Slerp(bedTurn, face, k2);
                    }
                    (bedAt, bedTurn) = (goal, face);
                    (at, turn) = (truck.transform.TransformPoint(goal), truck.transform.rotation * face);
                    break;
                case ItemWhere.UnderCar:
                    if (Car is not { } lifted) break;
                    show = true;
                    // On the ground, as tall as the gap to the sill.
                    Vector3 sill = lifted.JackPoint(p.Index);
                    float gap = Physics.Raycast(sill, Vector3.down, out var floor, .9f, 1, QueryTriggerInteraction.Ignore) ? floor.distance : RaisedHeight;
                    (at, turn) = (sill + Vector3.down * gap, Quaternion.Euler(0, lifted.transform.eulerAngles.y, 0));
                    RaisedJack.transform.localScale = new Vector3(1, gap / RaisedHeight, 1);
                    break;
                case ItemWhere.Slot or ItemWhere.Hands or ItemWhere.Worn:
                    var player = Player.ById(p.Holder);
                    show = player && player.Inventory.PoseOf(this, out at, out turn);
                    break;
                case ItemWhere.InBag:
                    // Held from the bag: the wearer's selected slot can be inside it.
                    foreach (var o in Player.All)
                        if (o.Inventory.Held == this) show = o.Inventory.PoseOf(this, out at, out turn);
                    break;
            }
            Show(show);
            if (show) transform.SetPositionAndRotation(at, turn);
        }

        Vector3 bedAt;
        Quaternion bedTurn;

        void Show(bool on)
        {
            var m = Models[(int)Kind];
            bool worn = on && Info.OnBack && place.Value.Where == ItemWhere.Hands;
            if (Sling.activeSelf != worn) Sling.SetActive(worn);
            if (Info.Goods)
            {
                int i = (int)Kind - (int)ItemKind.Melons;
                bool broken = on && Amount < BrokenBelow, tied = on && InBed && bed.Value.Strap > 0;
                if (Broken[i].activeSelf != broken) Broken[i].SetActive(broken);
                if (Straps[i].activeSelf != tied) Straps[i].SetActive(tied);
                bool freight = on && deed.Value.Job != 0;
                if (Tags[i].activeSelf != freight) Tags[i].SetActive(freight);
                on &= !broken;
            }
            bool raised = on && place.Value.Where == ItemWhere.UnderCar;
            if (RaisedJack.activeSelf != raised) RaisedJack.SetActive(raised);
            on &= !raised;
            if (m.activeSelf != on) m.SetActive(on);
            if (Kind == ItemKind.Cash) ShowSum(on);
        }

        float shownSum = -1;

        /// The more money, the thicker the wad.
        void ShowSum(bool on)
        {
            var cam = Camera.main;
            on &= cam && (cam.transform.position - transform.position).sqrMagnitude < SumReadable * SumReadable;
            if (Sum.gameObject.activeSelf != on) Sum.gameObject.SetActive(on);
            if (shownSum == Amount) return;
            shownSum = Amount;
            float thick = Mathf.Clamp(Mathf.Sqrt(Amount / 150), .35f, 2.4f);
            Models[(int)Kind].transform.localScale = new Vector3(1, thick, 1);
            Sum.transform.localPosition = Vector3.up * (WadHeight * thick + .0008f);
            Sum.text = $"{Amount:0}";
            Sum.GetComponent<Renderer>().sharedMaterial = Board.Ink;
        }
    }
}
