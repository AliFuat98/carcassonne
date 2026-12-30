using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Yol
{
    public struct InputFrame
    {
        public Vector2 Move, Look;
        public bool Interact, Jump, Sprint, Handbrake, Recover;
        /// Hold: E is down. Use: left mouse button. Slot: 1-6, or 0 for no change. Scroll: -1 or 1.
        public bool Hold, Use, Drop, DropBag;
        public int Slot, Scroll;
    }

    /// One place that reads devices. Look is in degrees for this frame.
    public static class GameInput
    {
        public static float Sensitivity = .09f;

        /// Lets the automated playtest feed input through the same path as a real player.
        public static Func<InputFrame> Override;

        public static InputFrame Read()
        {
            if (Override != null) return Override();
            var f = new InputFrame();
            if (Cursor.lockState != CursorLockMode.Locked) return f;
            var k = Keyboard.current;
            var m = Mouse.current;
            if (k != null)
            {
                f.Move = new Vector2(Axis(k.dKey, k.rightArrowKey) - Axis(k.aKey, k.leftArrowKey),
                                     Axis(k.wKey, k.upArrowKey) - Axis(k.sKey, k.downArrowKey));
                f.Interact = k.eKey.wasPressedThisFrame;
                f.Jump = k.spaceKey.wasPressedThisFrame;
                f.Handbrake = k.spaceKey.isPressed;
                f.Sprint = k.leftShiftKey.isPressed;
                f.Recover = k.rKey.wasPressedThisFrame;
                f.Hold = k.eKey.isPressed;
                f.Drop = k.gKey.wasPressedThisFrame;
                f.DropBag = k.bKey.wasPressedThisFrame;
                for (int i = 0; i < Inventory.MaxSlots; i++)
                    if (k[Key.Digit1 + i].wasPressedThisFrame) f.Slot = i + 1;
            }
            if (m != null)
            {
                f.Look = m.delta.ReadValue() * Sensitivity;
                f.Use = m.leftButton.wasPressedThisFrame;
                float wheel = m.scroll.ReadValue().y;
                f.Scroll = wheel > 0 ? -1 : wheel < 0 ? 1 : 0;
            }
            return f;
        }

        static float Axis(UnityEngine.InputSystem.Controls.KeyControl a, UnityEngine.InputSystem.Controls.KeyControl b)
            => a.isPressed || b.isPressed ? 1 : 0;
    }
}
