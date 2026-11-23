using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace TerrariaMod.Core
{
    public enum ActiveInputMode
    {
        KeyboardMouse = 0,
        Gamepad = 1,
        Touch = 2
    }

    public enum GamepadGlyphScheme
    {
        Xbox = 0,
        PlayStation = 1,
        Switch = 2,
        Generic = 3
    }

    public enum InputActionId
    {
        Jump = 0,
        Up = 1,
        Down = 2,
        Left = 3,
        Right = 4,
        UseItem = 5,
        Interact = 6,
        Grapple = 7,
        SmartCursor = 8,
        AutoSelect = 9,
        LockOn = 10,
        QuickHeal = 11,
        QuickMana = 12,
        QuickBuff = 13,
        QuickMount = 14,
        Inventory = 15,
        Throw = 16,
        HotbarPrev = 17,
        HotbarNext = 18,
        MapFull = 19,
        MapStyle = 20,
        ViewZoomIn = 21,
        ViewZoomOut = 22,
        ToggleHud = 23,
        UiConfirm = 24,
        UiCancel = 25,
        UiSplit = 26,
        UiQuickAction = 27,
        UiTabPrev = 28,
        UiTabNext = 29,
        DebugToggleDayNight = 30,
        DebugBuildArena = 31,
        DebugToggleSpawn = 32,
        DebugClearEnemies = 33,
        DebugApplyStoned = 34,
        Count = 35
    }

    /// <summary>
    /// Unified cross-platform input layer over Unity Input System (Keyboard+Mouse / Gamepad / Touch).
    /// Provides vanilla-aligned PC bindings, gamepad mappings, virtual touch injection hooks,
    /// and automatic runtime device hot-switching.
    /// </summary>
    public static class TerrariaInput
    {
        private const int ActionCount = (int)InputActionId.Count;

        private static readonly Key[] HotbarDigitKeys =
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5,
            Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0
        };

        private static ActiveInputMode _activeMode = Application.isMobilePlatform
            ? ActiveInputMode.Touch
            : ActiveInputMode.KeyboardMouse;

        private static GamepadGlyphScheme _glyphScheme = GamepadGlyphScheme.Xbox;
        private static int _lastTickFrame = -1;
        private static Vector2 _lastMousePos;
        private static bool _hasLastMousePos;
        private static bool _forceAutoSwingOverride;
        private static bool _hasForceAutoSwingOverride;

        // Per-action virtual/touch states
        private static readonly bool[] _virtualHeld = new bool[ActionCount];
        private static readonly bool[] _virtualPrevHeld = new bool[ActionCount];
        private static readonly bool[] _virtualPulse = new bool[ActionCount];
        private static readonly bool[] _virtualPulseLatched = new bool[ActionCount];

        // Virtual analog axes (Touch dual-sticks / UI overrides)
        private static Vector2 _virtualMoveAxis;
        private static Vector2 _virtualAimAxis;
        private static bool _virtualAimActive;
        private static float _pendingZoomDelta;

        // Edge tracking for gamepad analog sticks & triggers
        private static bool _prevGpLeft;
        private static bool _prevGpRight;
        private static bool _prevGpUp;
        private static bool _prevGpDown;
        private static bool _prevGpRt;
        private static bool _prevGpLt;

        public static event Action<ActiveInputMode> ActiveModeChanged;

        public static ActiveInputMode ActiveMode => _activeMode;
        public static GamepadGlyphScheme GlyphScheme => _glyphScheme;
        public static bool IsUsingGamepad => _activeMode == ActiveInputMode.Gamepad;
        public static bool IsUsingTouch => _activeMode == ActiveInputMode.Touch;

        /// <summary>
        /// Vanilla Mobile/Controller accessibility toggle: allows holding UseItem to auto-swing
        /// non-autoReuse weapons. Defaults to true in Touch mode, false in KeyboardMouse mode.
        /// </summary>
        public static bool ForceAutoSwing
        {
            get => _hasForceAutoSwingOverride ? _forceAutoSwingOverride : (_activeMode == ActiveInputMode.Touch);
            set
            {
                _hasForceAutoSwingOverride = true;
                _forceAutoSwingOverride = value;
            }
        }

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
                if (Mathf.Abs(y) >= 30f)
                    y /= 120f;
                return y;
            }
        }

        public static Vector2 VirtualAimAxis => _virtualAimAxis;
        public static bool HasVirtualAim => _virtualAimActive;

        public static void SetActiveMode(ActiveInputMode mode)
        {
            if (_activeMode == mode) return;
            _activeMode = mode;
            ActiveModeChanged?.Invoke(mode);
        }

        public static void NotifyTouchActivity()
        {
            SetActiveMode(ActiveInputMode.Touch);
        }

        public static void SetVirtualMove(Vector2 axis)
        {
            _virtualMoveAxis = Vector2.ClampMagnitude(axis, 1f);
            if (_virtualMoveAxis.sqrMagnitude > 0.04f)
                NotifyTouchActivity();
        }

        public static void SetVirtualAim(Vector2 axis, bool active)
        {
            _virtualAimAxis = Vector2.ClampMagnitude(axis, 1f);
            _virtualAimActive = active;
            if (active)
                NotifyTouchActivity();
        }

        public static void SetVirtualActionHeld(InputActionId action, bool held)
        {
            int idx = (int)action;
            if (idx < 0 || idx >= ActionCount) return;
            _virtualHeld[idx] = held;
            if (held)
                NotifyTouchActivity();
        }

        public static void TriggerVirtualAction(InputActionId action)
        {
            int idx = (int)action;
            if (idx < 0 || idx >= ActionCount) return;
            _virtualPulse[idx] = true;
            NotifyTouchActivity();
        }

        public static void AddZoomDelta(float delta)
        {
            _pendingZoomDelta += delta;
        }

        public static float ConsumeZoomDelta()
        {
            float d = _pendingZoomDelta;
            _pendingZoomDelta = 0f;
            return d;
        }

        public static void ResetVirtualInputs()
        {
            _virtualMoveAxis = Vector2.zero;
            _virtualAimAxis = Vector2.zero;
            _virtualAimActive = false;
            _pendingZoomDelta = 0f;
            Array.Clear(_virtualHeld, 0, ActionCount);
            Array.Clear(_virtualPrevHeld, 0, ActionCount);
            Array.Clear(_virtualPulse, 0, ActionCount);
            Array.Clear(_virtualPulseLatched, 0, ActionCount);
        }

        /// <summary>
        /// Advances per-frame input state, virtual edges, and device auto-switching.
        /// Safe to call multiple times per frame (executes once per Time.frameCount).
        /// </summary>
        public static void Tick()
        {
            int frame = Time.frameCount;
            if (frame == _lastTickFrame) return;
            _lastTickFrame = frame;

            for (int i = 0; i < ActionCount; i++)
            {
                _virtualPulseLatched[i] = _virtualPulse[i] || (_virtualHeld[i] && !_virtualPrevHeld[i]);
                _virtualPrevHeld[i] = _virtualHeld[i];
                _virtualPulse[i] = false;
            }

            DetectActiveInputDevice();
            UpdateGamepadEdgeCache();
        }

        private static void EnsureTicked()
        {
            if (_lastTickFrame != Time.frameCount)
                Tick();
        }

        private static void DetectActiveInputDevice()
        {
            var ts = Touchscreen.current;
            if (ts != null && ts.primaryTouch.press.wasPressedThisFrame)
            {
                SetActiveMode(ActiveInputMode.Touch);
                return;
            }

            var gp = Gamepad.current;
            if (gp != null)
            {
                UpdateGlyphScheme(gp);
                bool gpActivity =
                    gp.leftStick.ReadValue().sqrMagnitude > 0.09f ||
                    gp.rightStick.ReadValue().sqrMagnitude > 0.09f ||
                    gp.leftTrigger.ReadValue() > 0.25f ||
                    gp.rightTrigger.ReadValue() > 0.25f ||
                    gp.buttonSouth.wasPressedThisFrame ||
                    gp.buttonEast.wasPressedThisFrame ||
                    gp.buttonWest.wasPressedThisFrame ||
                    gp.buttonNorth.wasPressedThisFrame ||
                    gp.leftShoulder.wasPressedThisFrame ||
                    gp.rightShoulder.wasPressedThisFrame ||
                    gp.startButton.wasPressedThisFrame ||
                    gp.selectButton.wasPressedThisFrame ||
                    gp.dpad.ReadValue().sqrMagnitude > 0.25f;
                if (gpActivity)
                {
                    SetActiveMode(ActiveInputMode.Gamepad);
                    return;
                }
            }

            var kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame)
            {
                SetActiveMode(ActiveInputMode.KeyboardMouse);
                return;
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 mPos = mouse.position.ReadValue();
                bool mouseClicked = mouse.leftButton.wasPressedThisFrame ||
                                    mouse.rightButton.wasPressedThisFrame ||
                                    mouse.middleButton.wasPressedThisFrame ||
                                    Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f;
                bool mouseMoved = _hasLastMousePos && (mPos - _lastMousePos).sqrMagnitude > 144f; // >12px
                _lastMousePos = mPos;
                _hasLastMousePos = true;

                if (mouseClicked || (mouseMoved && _activeMode == ActiveInputMode.Gamepad))
                    SetActiveMode(ActiveInputMode.KeyboardMouse);
            }
        }

        private static void UpdateGlyphScheme(Gamepad gp)
        {
            string desc = $"{gp.name} {gp.displayName}";
            if (desc.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) >= 0 ||
                desc.IndexOf("DualShock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                desc.IndexOf("PlayStation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                desc.IndexOf("PS4", StringComparison.OrdinalIgnoreCase) >= 0 ||
                desc.IndexOf("PS5", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _glyphScheme = GamepadGlyphScheme.PlayStation;
            }
            else if (desc.IndexOf("Switch", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     desc.IndexOf("Pro Controller", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     desc.IndexOf("Joy-Con", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     desc.IndexOf("Nintendo", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _glyphScheme = GamepadGlyphScheme.Switch;
            }
            else if (desc.IndexOf("Xbox", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     desc.IndexOf("XInput", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _glyphScheme = GamepadGlyphScheme.Xbox;
            }
            else
            {
                _glyphScheme = GamepadGlyphScheme.Generic;
            }
        }

        private static void UpdateGamepadEdgeCache()
        {
            var gp = Gamepad.current;
            if (gp == null)
            {
                _prevGpLeft = _prevGpRight = _prevGpUp = _prevGpDown = _prevGpRt = _prevGpLt = false;
                return;
            }
            // Note: edge cache stores PREVIOUS frame's state; updated at Tick before current frame reads?
            // Actually store last-ticked values into _gpCurr* and shift previous so Down works reliably all frame!
            _prevGpLeft = _currGpLeft;
            _prevGpRight = _currGpRight;
            _prevGpUp = _currGpUp;
            _prevGpDown = _currGpDown;
            _prevGpRt = _currGpRt;
            _prevGpLt = _currGpLt;

            Vector2 ls = gp.leftStick.ReadValue();
            _currGpLeft = ls.x < -0.35f;
            _currGpRight = ls.x > 0.35f;
            _currGpUp = ls.y > 0.55f;
            _currGpDown = ls.y < -0.55f;
            _currGpRt = gp.rightTrigger.ReadValue() > 0.35f;
            _currGpLt = gp.leftTrigger.ReadValue() > 0.35f;
        }

        private static bool _currGpLeft;
        private static bool _currGpRight;
        private static bool _currGpUp;
        private static bool _currGpDown;
        private static bool _currGpRt;
        private static bool _currGpLt;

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

        public static bool GetKeyUp(Key key)
        {
            var kb = Keyboard.current;
            return kb != null && kb[key].wasReleasedThisFrame;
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

        public static bool GetMouseButtonUp(int button)
        {
            var control = GetMouseButtonControl(button);
            return control != null && control.wasReleasedThisFrame;
        }

        public static float MoveAxisX
        {
            get
            {
                EnsureTicked();
                if (Mathf.Abs(_virtualMoveAxis.x) > 0.08f)
                    return Mathf.Clamp(_virtualMoveAxis.x, -1f, 1f);

                bool left = GetKey(Key.A) || GetKey(Key.LeftArrow);
                bool right = GetKey(Key.D) || GetKey(Key.RightArrow);
                if (left != right)
                    return right ? 1f : -1f;

                var gp = Gamepad.current;
                if (gp != null)
                {
                    float stickX = gp.leftStick.x.ReadValue();
                    if (Mathf.Abs(stickX) > 0.2f)
                        return Mathf.Clamp(stickX, -1f, 1f);
                }

                return 0f;
            }
        }

        public static float MoveAxisY
        {
            get
            {
                EnsureTicked();
                if (Mathf.Abs(_virtualMoveAxis.y) > 0.08f)
                    return Mathf.Clamp(_virtualMoveAxis.y, -1f, 1f);

                bool up = GetKey(Key.W) || GetKey(Key.UpArrow);
                bool down = GetKey(Key.S) || GetKey(Key.DownArrow);
                if (up != down)
                    return up ? 1f : -1f;

                var gp = Gamepad.current;
                if (gp != null)
                {
                    float stickY = gp.leftStick.y.ReadValue();
                    if (Mathf.Abs(stickY) > 0.2f)
                        return Mathf.Clamp(stickY, -1f, 1f);
                }

                return 0f;
            }
        }

        public static Vector2 AimAxis
        {
            get
            {
                EnsureTicked();
                if (_virtualAimActive && _virtualAimAxis.sqrMagnitude > 0.01f)
                    return _virtualAimAxis;

                var gp = Gamepad.current;
                if (gp != null)
                {
                    Vector2 rs = gp.rightStick.ReadValue();
                    if (rs.sqrMagnitude > 0.04f)
                        return rs;
                }
                return Vector2.zero;
            }
        }

        public static float HorizontalAxisRaw()
        {
            float x = MoveAxisX;
            if (Mathf.Abs(x) <= 0.12f) return 0f;
            return x > 0f ? 1f : -1f;
        }

        public static bool GetAction(InputActionId action)
        {
            EnsureTicked();
            int idx = (int)action;
            if (idx >= 0 && idx < ActionCount && _virtualHeld[idx])
                return true;

            var gp = Gamepad.current;
            bool lbHeld = gp != null && gp.leftShoulder.isPressed;

            switch (action)
            {
                case InputActionId.Jump:
                    return GetKey(Key.Space) ||
                           (gp != null && (gp.buttonSouth.isPressed || _currGpLt));
                case InputActionId.Up:
                    return GetKey(Key.W) || GetKey(Key.UpArrow) || _currGpUp;
                case InputActionId.Down:
                    return GetKey(Key.S) || GetKey(Key.DownArrow) || _currGpDown;
                case InputActionId.Left:
                    return GetKey(Key.A) || GetKey(Key.LeftArrow) || _currGpLeft;
                case InputActionId.Right:
                    return GetKey(Key.D) || GetKey(Key.RightArrow) || _currGpRight;
                case InputActionId.UseItem:
                    return GetMouseButton(0) || _currGpRt;
                case InputActionId.Interact:
                    return GetMouseButton(1) || (gp != null && gp.buttonEast.isPressed);
                case InputActionId.Grapple:
                    return GetKey(Key.E) || (gp != null && (gp.buttonWest.isPressed || (lbHeld && _currGpRt)));
                case InputActionId.SmartCursor:
                    return AnyCtrlHeld() || (gp != null && gp.rightStickButton.isPressed);
                case InputActionId.AutoSelect:
                    return AnyShiftHeld() || (gp != null && gp.buttonNorth.isPressed);
                case InputActionId.LockOn:
                    return gp != null && gp.leftStickButton.isPressed;
                case InputActionId.QuickHeal:
                    return GetKey(Key.H) || (gp != null && !lbHeld && gp.dpad.up.isPressed);
                case InputActionId.QuickMana:
                    return GetKey(Key.J) || (gp != null && !lbHeld && gp.dpad.down.isPressed);
                case InputActionId.QuickBuff:
                    return GetKey(Key.B) || (gp != null && !lbHeld && gp.dpad.left.isPressed);
                case InputActionId.QuickMount:
                    return GetKey(Key.R) || (gp != null && !lbHeld && gp.dpad.right.isPressed);
                case InputActionId.Inventory:
                    return GetKey(Key.Escape) || (gp != null && gp.startButton.isPressed);
                case InputActionId.Throw:
                    return GetKey(Key.T);
                case InputActionId.HotbarPrev:
                    return gp != null && gp.leftShoulder.isPressed;
                case InputActionId.HotbarNext:
                    return gp != null && gp.rightShoulder.isPressed;
                case InputActionId.MapFull:
                    return GetKey(Key.M) || (gp != null && gp.selectButton.isPressed);
                case InputActionId.MapStyle:
                    return GetKey(Key.Tab);
                case InputActionId.ViewZoomIn:
                    return GetKey(Key.Equals) || GetKey(Key.NumpadPlus) || (gp != null && lbHeld && gp.dpad.up.isPressed);
                case InputActionId.ViewZoomOut:
                    return GetKey(Key.Minus) || GetKey(Key.NumpadMinus) || (gp != null && lbHeld && gp.dpad.down.isPressed);
                case InputActionId.ToggleHud:
                    return GetKey(Key.F11);
                case InputActionId.UiConfirm:
                    return GetKey(Key.Enter) || (gp != null && gp.buttonSouth.isPressed);
                case InputActionId.UiCancel:
                    return GetKey(Key.Escape) || (gp != null && gp.buttonEast.isPressed);
                case InputActionId.UiSplit:
                    return GetMouseButton(1) || (gp != null && gp.buttonWest.isPressed);
                case InputActionId.UiQuickAction:
                    return gp != null && gp.buttonNorth.isPressed;
                case InputActionId.UiTabPrev:
                    return gp != null && gp.leftShoulder.isPressed;
                case InputActionId.UiTabNext:
                    return gp != null && gp.rightShoulder.isPressed;
                case InputActionId.DebugToggleDayNight:
                    return GetKey(Key.F6);
                case InputActionId.DebugBuildArena:
                    return GetKey(Key.F5);
                case InputActionId.DebugToggleSpawn:
                    return GetKey(Key.F9);
                case InputActionId.DebugClearEnemies:
                    return GetKey(Key.F10);
                case InputActionId.DebugApplyStoned:
                    return GetKey(Key.F12);
                default:
                    return false;
            }
        }

        public static bool GetActionDown(InputActionId action)
        {
            EnsureTicked();
            int idx = (int)action;
            if (idx >= 0 && idx < ActionCount && _virtualPulseLatched[idx])
                return true;

            var gp = Gamepad.current;
            bool lbHeld = gp != null && gp.leftShoulder.isPressed;

            switch (action)
            {
                case InputActionId.Jump:
                    return GetKeyDown(Key.Space) ||
                           (gp != null && (gp.buttonSouth.wasPressedThisFrame || (_currGpLt && !_prevGpLt)));
                case InputActionId.Up:
                    return GetKeyDown(Key.W) || GetKeyDown(Key.UpArrow) || (_currGpUp && !_prevGpUp);
                case InputActionId.Down:
                    return GetKeyDown(Key.S) || GetKeyDown(Key.DownArrow) || (_currGpDown && !_prevGpDown);
                case InputActionId.Left:
                    return GetKeyDown(Key.A) || GetKeyDown(Key.LeftArrow) || (_currGpLeft && !_prevGpLeft);
                case InputActionId.Right:
                    return GetKeyDown(Key.D) || GetKeyDown(Key.RightArrow) || (_currGpRight && !_prevGpRight);
                case InputActionId.UseItem:
                    return GetMouseButtonDown(0) || (_currGpRt && !_prevGpRt);
                case InputActionId.Interact:
                    return GetMouseButtonDown(1) || (gp != null && gp.buttonEast.wasPressedThisFrame);
                case InputActionId.Grapple:
                    return GetKeyDown(Key.E) || (gp != null && gp.buttonWest.wasPressedThisFrame);
                case InputActionId.SmartCursor:
                    return GetKeyDown(Key.LeftCtrl) || GetKeyDown(Key.RightCtrl) ||
                           (gp != null && gp.rightStickButton.wasPressedThisFrame);
                case InputActionId.AutoSelect:
                    return GetKeyDown(Key.LeftShift) || GetKeyDown(Key.RightShift) ||
                           (gp != null && gp.buttonNorth.wasPressedThisFrame);
                case InputActionId.LockOn:
                    return gp != null && gp.leftStickButton.wasPressedThisFrame;
                case InputActionId.QuickHeal:
                    return GetKeyDown(Key.H) || (gp != null && !lbHeld && gp.dpad.up.wasPressedThisFrame);
                case InputActionId.QuickMana:
                    return GetKeyDown(Key.J) || (gp != null && !lbHeld && gp.dpad.down.wasPressedThisFrame);
                case InputActionId.QuickBuff:
                    return GetKeyDown(Key.B) || (gp != null && !lbHeld && gp.dpad.left.wasPressedThisFrame);
                case InputActionId.QuickMount:
                    return GetKeyDown(Key.R) || (gp != null && !lbHeld && gp.dpad.right.wasPressedThisFrame);
                case InputActionId.Inventory:
                    return GetKeyDown(Key.Escape) || (gp != null && gp.startButton.wasPressedThisFrame);
                case InputActionId.Throw:
                    return GetKeyDown(Key.T);
                case InputActionId.HotbarPrev:
                    return gp != null && gp.leftShoulder.wasPressedThisFrame;
                case InputActionId.HotbarNext:
                    return gp != null && gp.rightShoulder.wasPressedThisFrame;
                case InputActionId.MapFull:
                    return GetKeyDown(Key.M) || (gp != null && gp.selectButton.wasPressedThisFrame);
                case InputActionId.MapStyle:
                    return GetKeyDown(Key.Tab);
                case InputActionId.ViewZoomIn:
                    return GetKeyDown(Key.Equals) || GetKeyDown(Key.NumpadPlus) ||
                           (gp != null && lbHeld && gp.dpad.up.wasPressedThisFrame);
                case InputActionId.ViewZoomOut:
                    return GetKeyDown(Key.Minus) || GetKeyDown(Key.NumpadMinus) ||
                           (gp != null && lbHeld && gp.dpad.down.wasPressedThisFrame);
                case InputActionId.ToggleHud:
                    return GetKeyDown(Key.F11);
                case InputActionId.UiConfirm:
                    return GetKeyDown(Key.Enter) || (gp != null && gp.buttonSouth.wasPressedThisFrame);
                case InputActionId.UiCancel:
                    return GetKeyDown(Key.Escape) || (gp != null && gp.buttonEast.wasPressedThisFrame);
                case InputActionId.UiSplit:
                    return GetMouseButtonDown(1) || (gp != null && gp.buttonWest.wasPressedThisFrame);
                case InputActionId.UiQuickAction:
                    return gp != null && gp.buttonNorth.wasPressedThisFrame;
                case InputActionId.UiTabPrev:
                    return gp != null && gp.leftShoulder.wasPressedThisFrame;
                case InputActionId.UiTabNext:
                    return gp != null && gp.rightShoulder.wasPressedThisFrame;
                case InputActionId.DebugToggleDayNight:
                    return GetKeyDown(Key.F6);
                case InputActionId.DebugBuildArena:
                    return GetKeyDown(Key.F5);
                case InputActionId.DebugToggleSpawn:
                    return GetKeyDown(Key.F9);
                case InputActionId.DebugClearEnemies:
                    return GetKeyDown(Key.F10);
                case InputActionId.DebugApplyStoned:
                    return GetKeyDown(Key.F12);
                default:
                    return false;
            }
        }

        public static string GetPromptLabel(InputActionId action)
        {
            if (_activeMode == ActiveInputMode.Touch)
            {
                return action switch
                {
                    InputActionId.Jump => "跳跃",
                    InputActionId.UseItem => "使用",
                    InputActionId.Interact => "交互",
                    InputActionId.Grapple => "抓钩",
                    InputActionId.SmartCursor => "智能光标",
                    InputActionId.AutoSelect => "自动选择",
                    InputActionId.LockOn => "锁定",
                    InputActionId.Inventory => "背包",
                    InputActionId.MapFull => "全图",
                    _ => action.ToString()
                };
            }

            if (_activeMode == ActiveInputMode.Gamepad)
            {
                bool ps = _glyphScheme == GamepadGlyphScheme.PlayStation;
                bool sw = _glyphScheme == GamepadGlyphScheme.Switch;
                return action switch
                {
                    InputActionId.Jump => ps ? "L2 / ✕" : (sw ? "ZL / B" : "LT / A"),
                    InputActionId.UseItem => ps ? "R2" : (sw ? "ZR" : "RT"),
                    InputActionId.Interact => ps ? "○" : (sw ? "A" : "B"),
                    InputActionId.Grapple => ps ? "□" : (sw ? "Y" : "X"),
                    InputActionId.AutoSelect => ps ? "△" : (sw ? "X" : "Y"),
                    InputActionId.SmartCursor => "R3",
                    InputActionId.LockOn => "L3",
                    InputActionId.HotbarPrev => ps ? "L1" : (sw ? "L" : "LB"),
                    InputActionId.HotbarNext => ps ? "R1" : (sw ? "R" : "RB"),
                    InputActionId.Inventory => ps ? "Options" : (sw ? "+" : "Menu"),
                    InputActionId.MapFull => ps ? "Touchpad" : (sw ? "-" : "View"),
                    InputActionId.QuickHeal => "↑",
                    InputActionId.QuickMana => "↓",
                    InputActionId.QuickBuff => "←",
                    InputActionId.QuickMount => "→",
                    _ => action.ToString()
                };
            }

            return action switch
            {
                InputActionId.Jump => "Space",
                InputActionId.UseItem => "左键",
                InputActionId.Interact => "右键",
                InputActionId.Grapple => "E",
                InputActionId.Throw => "T",
                InputActionId.SmartCursor => "Ctrl",
                InputActionId.AutoSelect => "Shift",
                InputActionId.QuickHeal => "H",
                InputActionId.QuickMana => "J",
                InputActionId.QuickBuff => "B",
                InputActionId.QuickMount => "R",
                InputActionId.Inventory => "Esc",
                InputActionId.MapFull => "M",
                InputActionId.MapStyle => "Tab",
                InputActionId.ViewZoomIn => "+",
                InputActionId.ViewZoomOut => "-",
                InputActionId.ToggleHud => "F11",
                _ => action.ToString()
            };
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
