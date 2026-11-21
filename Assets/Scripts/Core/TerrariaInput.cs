using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace TerrariaMod.Core
{
    /// <summary>
    /// Null-safe wrapper over Unity Input System (Keyboard / Mouse / Gamepad),
    /// replacing legacy Input Manager calls across gameplay and UI scripts.
    /// </summary>
    public static class TerrariaInput
    {
        private static readonly Key[] HotbarDigitKeys =
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5,
            Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0
        };

        public static Vector2 MousePosition
        {
            get
            {
                var mouse = Mouse.current;
                return mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            }
        }

        public static float MouseScrollDeltaY
        {
            get
            {
                var mouse = Mouse.current;
                if (mouse == null) return 0f;

                float y = mouse.scroll.ReadValue().y;
                // Input System reports 120 per wheel notch on some platforms; normalize to match legacy ~1.0 scale.
                if (Mathf.Abs(y) >= 30f)
                    y /= 120f;
                return y;
            }
        }

        public static bool GetKey(Key key)
        {
            var kb = Keyboard.current;
            return kb != null && kb[key].isPressed;
        }

        public static bool GetKeyDown(Key key)
        {
            var kb = Keyboard.current;
            return kb != null && kb[key].wasPressedThisFrame;
        }

        public static bool GetHotbarDigitDown(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= HotbarDigitKeys.Length)
                return false;
            return GetKeyDown(HotbarDigitKeys[slotIndex]);
        }

        public static bool GetMouseButton(int button)
        {
            var control = GetMouseButtonControl(button);
            return control != null && control.isPressed;
        }

        public static bool GetMouseButtonDown(int button)
        {
            var control = GetMouseButtonControl(button);
            return control != null && control.wasPressedThisFrame;
        }

        public static float HorizontalAxisRaw()
        {
            bool left = GetKey(Key.A) || GetKey(Key.LeftArrow);
            bool right = GetKey(Key.D) || GetKey(Key.RightArrow);
            if (left != right)
                return right ? 1f : -1f;

            var gp = Gamepad.current;
            if (gp != null)
            {
                float stickX = gp.leftStick.x.ReadValue();
                if (Mathf.Abs(stickX) > 0.2f)
                    return stickX > 0f ? 1f : -1f;

                float dpadX = gp.dpad.x.ReadValue();
                if (Mathf.Abs(dpadX) > 0.2f)
                    return dpadX > 0f ? 1f : -1f;
            }

            return 0f;
        }

        public static bool AnyShiftHeld() => GetKey(Key.LeftShift) || GetKey(Key.RightShift);
        public static bool AnyCtrlHeld() => GetKey(Key.LeftCtrl) || GetKey(Key.RightCtrl);
        public static bool AnyAltHeld() => GetKey(Key.LeftAlt) || GetKey(Key.RightAlt);

        private static ButtonControl GetMouseButtonControl(int button)
        {
            var mouse = Mouse.current;
            if (mouse == null) return null;

            return button switch
            {
                0 => mouse.leftButton,
                1 => mouse.rightButton,
                2 => mouse.middleButton,
                _ => null
            };
        }
    }
}
