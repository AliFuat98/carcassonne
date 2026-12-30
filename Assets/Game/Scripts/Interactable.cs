using UnityEngine;

namespace Yol
{
    public enum InteractKind { Door, Seat, Doorway }

    /// Trigger volume the crosshair can hit. Index is the shared door/seat number:
    /// 0 driver, 1 front right, 2 rear left, 3 rear right.
    public class Interactable : MonoBehaviour
    {
        public InteractKind Kind;
        public int Index;
        public Car Car;
    }
}
