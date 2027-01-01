using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;

namespace Yol
{
    public struct InputFrame
    {
        public Vector2 Move, Look;
        /// Engine: turn the key.
        public bool Interact, Jump, Sprint, Handbrake, Recover, Engine;
        /// Hold: E is down. Use: left mouse button. Slot: 1-6, or 0 for no change. Scroll: -1 or 1.
        public bool Hold, Use, Drop, DropBag;
        /// The jump key is still down: jumps higher.
        public bool JumpHold;
        public int Slot, Scroll;
    }

    /// One place that reads devices. Look is in degrees for this frame. Keyboard and gamepad work side by side.
    public static class GameInput
    {
        public static float Sensitivity = .09f;
        /// Degrees per second with the right stick all the way over.
        public static Vector2 StickLook = new(190, 125);

        /// Lets the automated playtest feed input through the same path as a real player.
        public static Func<InputFrame> Override;

        /// False in menus.
        public static bool Playing => Override != null || Cursor.lockState == CursorLockMode.Locked;

        /// The last thing touched was a gamepad, so the screen names its buttons.
        public static bool UsingPad { get; private set; }

        static bool padSprint;

        public static InputFrame Read(bool driving)
        {
            if (Override != null) return Override();
            var f = new InputFrame();
            if (!Playing) return f;
            var k = Keyboard.current;
            var m = Mouse.current;
            if (k != null)
            {
                f.Move = new Vector2(Axis(k.dKey, k.rightArrowKey) - Axis(k.aKey, k.leftArrowKey),
                                     Axis(k.wKey, k.upArrowKey) - Axis(k.sKey, k.downArrowKey));
                f.Interact = k.eKey.wasPressedThisFrame;
                f.Jump = k.spaceKey.wasPressedThisFrame;
                f.Handbrake = f.JumpHold = k.spaceKey.isPressed;
                f.Sprint = k.leftShiftKey.isPressed;
                f.Recover = k.rKey.wasPressedThisFrame;
                f.Engine = k.fKey.wasPressedThisFrame;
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
            AddPad(ref f, driving);
            return f;
        }

        /// On top of what the keyboard says. The triggers are the pedals.
        public static void AddPad(ref InputFrame f, bool driving)
        {
            var g = Gamepad.current;
            if (g == null) return;
            Vector2 left = g.leftStick.ReadValue(), right = g.rightStick.ReadValue();
            if (driving)
            {
                // Finer around the middle, so small corrections stay small.
                left.x = Mathf.Sign(left.x) * Mathf.Pow(Mathf.Abs(left.x), 1.5f);
                left.y = Pedal(g.rightTrigger.ReadValue()) - Pedal(g.leftTrigger.ReadValue());
            }
            f.Move = new Vector2(Mathf.Clamp(f.Move.x + left.x, -1, 1), Mathf.Clamp(f.Move.y + left.y, -1, 1));
            f.Look += Vector2.Scale(right, StickLook) * (Mathf.Pow(right.magnitude, .8f) * Time.unscaledDeltaTime);
            // One click runs until the stick is let go.
            padSprint = left.magnitude > .5f && (padSprint || g.leftStickButton.wasPressedThisFrame);
            f.Sprint |= padSprint && !driving;
            f.Interact |= g.buttonWest.wasPressedThisFrame;
            f.Hold |= g.buttonWest.isPressed;
            f.Use |= g.buttonEast.wasPressedThisFrame;
            f.Jump |= g.buttonSouth.wasPressedThisFrame;
            f.Handbrake |= g.buttonSouth.isPressed;
            f.JumpHold |= g.buttonSouth.isPressed;
            f.Engine |= g.buttonNorth.wasPressedThisFrame;
            f.Recover |= g.dpad.up.wasPressedThisFrame;
            f.Drop |= g.dpad.down.wasPressedThisFrame;
            f.DropBag |= g.dpad.left.wasPressedThisFrame;
            if (g.rightShoulder.wasPressedThisFrame) f.Scroll = 1;
            else if (g.leftShoulder.wasPressedThisFrame) f.Scroll = -1;
        }

        static float Pedal(float trigger) => Mathf.InverseLerp(.06f, .96f, trigger);

        /// Notices which device is in use. Once a frame, menus included.
        public static void Watch()
        {
            var g = Gamepad.current;
            var k = Keyboard.current;
            var m = Mouse.current;
            if (g == null) UsingPad = false;
            else if (g.leftStick.ReadValue().sqrMagnitude > .1f || g.rightStick.ReadValue().sqrMagnitude > .1f || g.leftTrigger.isPressed || g.rightTrigger.isPressed
                || g.buttonSouth.isPressed || g.buttonEast.isPressed || g.buttonWest.isPressed || g.buttonNorth.isPressed || g.dpad.ReadValue() != Vector2.zero
                || g.startButton.isPressed || g.leftShoulder.isPressed || g.rightShoulder.isPressed) UsingPad = true;
            // Presses, not held buttons: one that went down before switching windows can stay down forever.
            else if (k != null && k.anyKey.wasPressedThisFrame || m != null && (m.leftButton.wasPressedThisFrame || m.delta.ReadValue().sqrMagnitude > 25)) UsingPad = false;
        }

        public static bool MenuPressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame
            || Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame;
        /// The page with the skills.
        public static bool BookPressed => Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame
            || Gamepad.current != null && Gamepad.current.selectButton.wasPressedThisFrame;
        public static bool BackPressed => Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame;

        /// What to press, in the words of the device in use. pad is the name on an Xbox controller.
        public static string Name(string keyboard, string pad)
        {
            if (!UsingPad) return keyboard;
            if (Gamepad.current is not DualShockGamepad) return pad;
            return pad switch { "A" => "Çarpı", "B" => "Daire", "X" => "Kare", "Y" => "Üçgen", "RT" => "R2", "LT" => "L2", "RB" => "R1", "LB" => "L1", _ => pad };
        }

        static float Axis(UnityEngine.InputSystem.Controls.KeyControl a, UnityEngine.InputSystem.Controls.KeyControl b)
            => a.isPressed || b.isPressed ? 1 : 0;
    }
}
