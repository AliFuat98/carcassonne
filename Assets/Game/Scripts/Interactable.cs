using UnityEngine;

namespace Yol
{
    public enum InteractKind : byte { Door, Seat, Doorway, FuelCap, Item, Player, Pump, Tap, Toilet, Bush, Tailgate, Trunk, Wheel, Hood }

    /// Trigger volume the crosshair can hit. Index is the shared door, seat and wheel number:
    /// 0 driver, 1 front right, 2 rear left, 3 rear right. Only the reference that fits the kind is set.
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
