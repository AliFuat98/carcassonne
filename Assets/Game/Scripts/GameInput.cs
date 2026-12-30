using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Yol
{
    public struct InputFrame
    {
        public Vector2 Move, Look;
        public bool Interact, Jump, Sprint, Handbrake, Recover;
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
            }
            if (m != null) f.Look = m.delta.ReadValue() * Sensitivity;
            return f;
        }

        static float Axis(UnityEngine.InputSystem.Controls.KeyControl a, UnityEngine.InputSystem.Controls.KeyControl b)
            => a.isPressed || b.isPressed ? 1 : 0;
    }
}
