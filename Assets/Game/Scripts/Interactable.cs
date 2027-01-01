using UnityEngine;

namespace Yol
{
    public enum InteractKind : byte { Door, Seat, Doorway, FuelCap, Item, Player, Pump, Tap, Toilet, Bush, Hatch, Trunk, Wheel, Hood, Gate, Bed, Depot, Job }

    /// Trigger volume the crosshair can hit. Index is the number of the door, seat, wheel, depot or notice;
    /// for the trunk 0 is the tool locker, 1 the spare wheels. Only the reference that fits the kind is set.
    public class Interactable : MonoBehaviour
    {
        public InteractKind Kind;
        public int Index;
        public Car Car;
        public Item Item;
        public Player Player;

        Collider shape;
        public Collider Shape => shape ? shape : shape = GetComponent<Collider>();
    }
}
