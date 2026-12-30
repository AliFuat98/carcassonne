using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Yol
{
    public enum ItemWhere : byte { Ground, Slot, Hands, Worn, InBag, OnCar, UnderCar }

    /// Where an item is. Holder is the NetworkObjectId of the player, bag or car that has it. Index is the
    /// slot; in a car's luggage space the place there, and for a jack under a car the wheel it lifts.
    public struct ItemPlace : INetworkSerializable, IEquatable<ItemPlace>
    {
        public ItemWhere Where;
        public byte Index;
        public bool Settled;
        public ulong Holder;
        public Vector3 Position, Velocity;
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
            && Position == o.Position && Velocity == o.Velocity && Rotation == o.Rotation;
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
        public Collider[] Solids;
        public SphereCollider Trigger;
        public Rigidbody Body;
        /// The jack while it holds up a car, and how tall that model is.
        public GameObject RaisedJack;
        const float RaisedHeight = .46f;

        const float MaxFall = 8;

        readonly NetworkVariable<ItemKind> kind = new();
        readonly NetworkVariable<float> amount = new();
        readonly NetworkVariable<ItemPlace> place = new();

        ItemKind startKind;
        ItemPlace startPlace;
        float age, still;

        public ItemKind Kind => kind.Value;
        public ItemInfo Info => ItemInfo.Of(kind.Value);
        public float Amount => amount.Value;
        public ItemPlace Place => place.Value;
        public bool Visible => Models[(int)Kind].activeSelf;
        public string Name => Kind == ItemKind.Wheel && Amount <= 0 ? "Patlak teker" : Info.Name;

        /// The car this lies in or stands under.
        public Car Car
        {
            get
            {
                if (place.Value.Where is ItemWhere.OnCar or ItemWhere.UnderCar)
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

        public static Item ServerSpawn(Item prefab, ItemKind kind, Vector3 position, Quaternion rotation)
        {
            var it = Instantiate(prefab, position, rotation);
            it.startKind = kind;
            it.startPlace = new ItemPlace { Settled = true, Position = position, Rotation = rotation };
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
            place.Value = new ItemPlace { Position = position, Rotation = rotation, Velocity = velocity };
        }

        public void ServerSetAmount(float value) => amount.Value = Mathf.Clamp(value, 0, Info.Full);

        void FixedUpdate()
        {
            var p = place.Value;
            if (!IsSpawned || !IsServer || p.Where != ItemWhere.Ground || p.Settled) return;
            age += Time.fixedDeltaTime;
            still = Body.linearVelocity.sqrMagnitude < .004f ? still + Time.fixedDeltaTime : 0;
            bool lost = transform.position.y < -40;
            if (!lost && age < MaxFall && (age < .3f || still < .25f)) return;
            Vector3 at = transform.position;
            // Still rolling after all this time, or fell out of the world: put it on the ground.
            if ((lost || still < .25f) && Physics.Raycast(new Vector3(at.x, lost ? 200 : at.y + 1, at.z), Vector3.down, out var hit, 400, 1, QueryTriggerInteraction.Ignore))
                at = hit.point;
            place.Value = new ItemPlace { Settled = true, Position = at, Rotation = transform.rotation };
        }

        // --- everyone ---------------------------------------------------------------------------------

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                kind.Value = startKind;
                amount.Value = ItemInfo.Of(startKind).Full;
                place.Value = startPlace;
            }
            for (int i = 0; i < Models.Length; i++) Models[i].SetActive(i == (int)Kind);
            Trigger.radius = Kind switch { ItemKind.Wheel => .30f, ItemKind.Bag => .27f, ItemKind.Jerrycan => .22f, _ => .13f };
            Trigger.transform.localPosition = Vector3.up * (Kind == ItemKind.Wheel ? .34f : Kind is ItemKind.Bag or ItemKind.Jerrycan ? .22f : .07f);
            place.OnValueChanged += Moved;
            All.Add(this);
            var p = place.Value;
            transform.SetPositionAndRotation(p.Position, p.Rotation);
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
                transform.SetPositionAndRotation(now.Position, now.Rotation);
                Body.position = now.Position;
                Body.rotation = now.Rotation;
            }
            Apply(now);
        }

        void Apply(ItemPlace p)
        {
            bool ground = p.Where == ItemWhere.Ground, falling = ground && !p.Settled;
            age = still = 0;
            Trigger.enabled = ground || p.Where is ItemWhere.OnCar or ItemWhere.UnderCar;
            if (Kind == ItemKind.Jack) Trigger.transform.localPosition = Vector3.up * (p.Where == ItemWhere.UnderCar ? .24f : .07f);
            for (int i = 0; i < Solids.Length; i++) Solids[i].enabled = falling && i == (int)Kind;
            Body.isKinematic = !falling;
            Body.interpolation = falling ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            if (!falling) return;
            Body.linearVelocity = p.Velocity;
            Body.angularVelocity = Vector3.Cross(Vector3.up, p.Velocity) * .8f;
        }

        void LateUpdate()
        {
            if (!IsSpawned) return;
            var p = place.Value;
            bool show = false;
            Vector3 at = default;
            Quaternion turn = default;
            switch (p.Where)
            {
                case ItemWhere.Ground:
                    Show(true);
                    if (!p.Settled) return;
                    float k = 1 - Mathf.Exp(-12 * Time.deltaTime);
                    if ((transform.position - p.Position).sqrMagnitude > 1e-6f || Quaternion.Angle(transform.rotation, p.Rotation) > .1f)
                        transform.SetPositionAndRotation(Vector3.Lerp(transform.position, p.Position, k), Quaternion.Slerp(transform.rotation, p.Rotation, k));
                    return;
                case ItemWhere.OnCar:
                    if (Car is not { } trunk) break;
                    show = true;
                    var slot = trunk.TrunkSlot(p.Index);
                    (at, turn) = (slot.position, slot.rotation);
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

        void Show(bool on)
        {
            var m = Models[(int)Kind];
            bool raised = on && place.Value.Where == ItemWhere.UnderCar;
            if (RaisedJack.activeSelf != raised) RaisedJack.SetActive(raised);
            on &= !raised;
            if (m.activeSelf != on) m.SetActive(on);
        }
    }
}
