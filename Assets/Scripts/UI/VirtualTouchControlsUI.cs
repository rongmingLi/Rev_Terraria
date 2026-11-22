using System;
using TerrariaMod.Core;
using TerrariaMod.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TerrariaMod.UI
{
    public enum LeftStickJumpMode
    {
        Up = 0,
        DoubleTap = 1,
        SingleTap = 2,
        Disabled = 3
    }

    /// <summary>
    /// Multi-touch isolated virtual analog joystick widget (tracks its own pointerId).
    /// </summary>
    public class VirtualStickWidget : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public RectTransform Knob;
        public float MaxRadius = 46f;
        public Action<Vector2> OnValueChanged;
        public Action<Vector2> OnReleased;

        private RectTransform _rt;
        private int _pointerId = int.MinValue;
        private Vector2 _value;

        public Vector2 Value => _value;
        public bool IsHeld => _pointerId != int.MinValue;

        private void Awake()
        {
            _rt = GetComponent<RectTransform>();
        }

        private void OnDisable()
        {
            ResetStick(invokeRelease: false);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_pointerId != int.MinValue) return;
            _pointerId = eventData.pointerId;
            TerrariaInput.NotifyTouchActivity();
            UpdateFromPointer(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId) return;
            UpdateFromPointer(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId) return;
            ResetStick(invokeRelease: true);
        }

        private void UpdateFromPointer(PointerEventData eventData)
        {
            if (_rt == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rt, eventData.position, eventData.pressEventCamera, out Vector2 localPos))
                return;

            Vector2 clamped = Vector2.ClampMagnitude(localPos, MaxRadius);
            _value = MaxRadius > 0.01f ? clamped / MaxRadius : Vector2.zero;
            if (Knob != null)
                Knob.anchoredPosition = clamped;
            OnValueChanged?.Invoke(_value);
        }

        private void ResetStick(bool invokeRelease)
        {
            Vector2 lastVal = _value;
            _pointerId = int.MinValue;
            _value = Vector2.zero;
            if (Knob != null)
                Knob.anchoredPosition = Vector2.zero;
            OnValueChanged?.Invoke(Vector2.zero);
            if (invokeRelease)
                OnReleased?.Invoke(lastVal);
        }
    }

    /// <summary>
    /// Multi-touch isolated virtual button supporting both Hold and Tap semantics.
    /// </summary>
    public class VirtualTouchButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public Action<bool> OnHoldChanged;
        public Action OnTapped;

        private int _pointerId = int.MinValue;
        private RectTransform _rt;

        public bool IsHeld => _pointerId != int.MinValue;

        private void Awake()
        {
            _rt = GetComponent<RectTransform>();
        }

        private void OnDisable()
        {
            if (_pointerId != int.MinValue)
            {
                _pointerId = int.MinValue;
                if (_rt != null) _rt.localScale = Vector3.one;
                OnHoldChanged?.Invoke(false);
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_pointerId != int.MinValue) return;
            _pointerId = eventData.pointerId;
            TerrariaInput.NotifyTouchActivity();
            if (_rt != null) _rt.localScale = new Vector3(0.92f, 0.92f, 1f);
            OnHoldChanged?.Invoke(true);
            OnTapped?.Invoke();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId) return;
            _pointerId = int.MinValue;
            if (_rt != null) _rt.localScale = Vector3.one;
            OnHoldChanged?.Invoke(false);
        }
    }

    /// <summary>
    /// Vanilla DR Studios Mobile dual-stick virtual controller & multi-touch gesture system:
    /// - Left stick (movement + platform drop + 4 LeftStickJumpMode options)
    /// - Right aim/fire stick with AimAndUse / AimOnly toggle + independent Fire / Jump / Interact / Grapple stick
    /// - Quick action bar (SmartCursor, AutoSelect, LockOn, Heal, Mana, Buff, Mount)
    /// - Two-finger pinch zoom (world camera & full map) + direct screen tap-to-aim/use.
    /// Designed with Refactoring UI discipline (neutral slate translucent surfaces, 4/8px grid, crisp active states).
    /// </summary>
    public class VirtualTouchControlsUI : MonoBehaviour
    {
        private static readonly Color RingBase = new Color(0.11f, 0.14f, 0.21f, 0.52f);
        private static readonly Color KnobBase = new Color(0.86f, 0.90f, 0.96f, 0.72f);
        private static readonly Color BtnSurface = new Color(0.13f, 0.17f, 0.25f, 0.76f);
        private static readonly Color BtnActiveAmber = new Color(0.85f, 0.56f, 0.12f, 0.90f);
        private static readonly Color BtnActiveEmerald = new Color(0.15f, 0.62f, 0.42f, 0.88f);
        private static readonly Color TextLight = new Color(0.95f, 0.97f, 1.0f, 0.96f);

        private PlayerController2D _player;
        private PlayerInteraction _interaction;
        private WorldMinimap _minimap;
        private Camera _camera;
        private Action<string> _toastCallback;

        private VirtualStickWidget _leftStick;
        private VirtualStickWidget _rightStick;
        private VirtualStickWidget _grappleStick;

        private Image _aimModeBg;
        private Text _aimModeText;
        private Image _smartCursorBg;
        private Image _autoSelectBg;
        private Image _lockOnBg;
        private Text _jumpModeText;

        private bool _aimAndUse = true;
        private bool _autoSelectToggle;
        private LeftStickJumpMode _jumpMode = LeftStickJumpMode.Up;

        // Left-stick jump gesture tracking
        private bool _leftStickUpActive;
        private float _lastUpTapTime = -10f;
        private bool _leftStickJumpHeld;
        private bool _jumpBtnHeld;
        private bool _fireBtnHeld;
        private bool _rightStickFiring;

        // Two-finger pinch zoom & direct world touch
        private bool _pinchActive;
        private float _prevPinchDist;
        private bool _worldTouchActive;
        private int _worldTouchId = int.MinValue;

        private static Sprite _circleSprite;
        private static Sprite _ringSprite;

        public bool AimAndUse => _aimAndUse;
        public LeftStickJumpMode JumpMode => _jumpMode;

        public void Initialize(
            Transform parentRoot,
            Font font,
            PlayerController2D player,
            PlayerInteraction interaction,
            WorldMinimap minimap,
            Camera cam,
            Action<string> toastCallback)
        {
            _player = player;
            _interaction = interaction;
            _minimap = minimap;
            _camera = cam;
            _toastCallback = toastCallback;

            EnsureProceduralSprites();
            BuildLayout(parentRoot, font);
        }

        private void OnDisable()
        {
            ReleaseAllVirtualInputs();
        }

        private void ReleaseAllVirtualInputs()
        {
            _leftStickJumpHeld = false;
            _jumpBtnHeld = false;
            _fireBtnHeld = false;
            _rightStickFiring = false;
            _worldTouchActive = false;
            _worldTouchId = int.MinValue;
            _pinchActive = false;
            TerrariaInput.SetVirtualMove(Vector2.zero);
            TerrariaInput.SetVirtualAim(Vector2.zero, false);
            TerrariaInput.SetVirtualActionHeld(InputActionId.Jump, false);
            TerrariaInput.SetVirtualActionHeld(InputActionId.Down, false);
            TerrariaInput.SetVirtualActionHeld(InputActionId.UseItem, false);
            TerrariaInput.SetVirtualActionHeld(InputActionId.AutoSelect, false);
        }

        private void Update()
        {
            // Sync toggle visual highlights
            if (_smartCursorBg != null && _interaction != null)
                _smartCursorBg.color = _interaction.SmartCursorEnabled ? BtnActiveAmber : BtnSurface;
            if (_autoSelectBg != null)
                _autoSelectBg.color = _autoSelectToggle ? BtnActiveEmerald : BtnSurface;
            if (_lockOnBg != null && _interaction != null && _interaction.LockOn != null)
                _lockOnBg.color = _interaction.LockOn.Enabled ? BtnActiveAmber : BtnSurface;

            TerrariaInput.SetVirtualActionHeld(InputActionId.AutoSelect, _autoSelectToggle);
            TerrariaInput.SetVirtualActionHeld(InputActionId.Jump, _jumpBtnHeld || _leftStickJumpHeld);
            TerrariaInput.SetVirtualActionHeld(InputActionId.UseItem, _fireBtnHeld || _rightStickFiring || _worldTouchActive);

            UpdateTouchGestures();
        }

        private void UpdateTouchGestures()
        {
            var ts = Touchscreen.current;
            if (ts == null)
            {
                _pinchActive = false;
                _worldTouchActive = false;
                _worldTouchId = int.MinValue;
                return;
            }

            int activeCount = 0;
            Vector2 p0 = Vector2.zero, p1 = Vector2.zero;
            int id0 = -1;

            var touches = ts.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (!t.press.isPressed) continue;
                int tid = t.touchId.ReadValue();
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(tid))
                    continue;

                Vector2 pos = t.position.ReadValue();
                if (activeCount == 0)
                {
                    p0 = pos;
                    id0 = tid;
                }
                else if (activeCount == 1)
                {
                    p1 = pos;
                }
                activeCount++;
            }

            // 1. Two-finger pinch zoom (world camera or full-screen map)
            if (activeCount >= 2)
            {
                _worldTouchActive = false;
                _worldTouchId = int.MinValue;
                float dist = Vector2.Distance(p0, p1);
                if (!_pinchActive)
                {
                    _pinchActive = true;
                    _prevPinchDist = dist;
                }
                else
                {
                    float delta = (dist - _prevPinchDist) / Mathf.Max(200f, Screen.dpi > 0f ? Screen.dpi : 260f);
                    _prevPinchDist = dist;
                    if (Mathf.Abs(delta) > 0.002f)
                    {
                        if (_minimap != null && _minimap.IsFullMapOpen)
                            _minimap.ZoomFullMap(delta * 2.2f);
                        else
                            TerrariaInput.AddZoomDelta(delta * 10f);
                    }
                }
                return;
            }
            _pinchActive = false;

            // 2. Single-finger direct touch on world: aim towards touch point & use if AimAndUse active
            if (activeCount == 1 && _player != null && _camera != null &&
                (_minimap == null || !_minimap.IsFullMapOpen) &&
                !(_rightStick != null && _rightStick.IsHeld) &&
                !(_grappleStick != null && _grappleStick.IsHeld))
            {
                Vector3 wp = _camera.ScreenToWorldPoint(new Vector3(p0.x, p0.y, -_camera.transform.position.z));
                Vector2 dir = (Vector2)wp - _player.Center;
                if (dir.sqrMagnitude > 0.04f)
                {
                    float mag = Mathf.Clamp01(dir.magnitude / 5f);
                    TerrariaInput.SetVirtualAim(dir.normalized * Mathf.Max(0.45f, mag), true);
                }
                _worldTouchActive = _aimAndUse;
                _worldTouchId = id0;
            }
            else if (_worldTouchActive)
            {
                _worldTouchActive = false;
                _worldTouchId = int.MinValue;
                if (_rightStick == null || !_rightStick.IsHeld)
                    TerrariaInput.SetVirtualAim(Vector2.zero, false);
            }
        }

        private void OnLeftStickChanged(Vector2 v)
        {
            TerrariaInput.SetVirtualMove(v);
            TerrariaInput.SetVirtualActionHeld(InputActionId.Down, v.y < -0.58f);

            bool upNow = v.y > 0.68f;
            switch (_jumpMode)
            {
                case LeftStickJumpMode.Up:
                    _leftStickJumpHeld = upNow;
                    break;
                case LeftStickJumpMode.SingleTap:
                    if (upNow && !_leftStickUpActive)
                        TerrariaInput.TriggerVirtualAction(InputActionId.Jump);
                    _leftStickJumpHeld = upNow;
                    break;
                case LeftStickJumpMode.DoubleTap:
                    if (upNow && !_leftStickUpActive)
                    {
                        if (Time.unscaledTime - _lastUpTapTime <= 0.32f)
                            _leftStickJumpHeld = true;
                        _lastUpTapTime = Time.unscaledTime;
                    }
                    else if (!upNow)
                    {
                        _leftStickJumpHeld = false;
                    }
                    break;
                case LeftStickJumpMode.Disabled:
                default:
                    _leftStickJumpHeld = false;
                    break;
            }
            _leftStickUpActive = upNow;
        }

        private void OnRightStickChanged(Vector2 v)
        {
            bool active = v.sqrMagnitude > 0.04f;
            TerrariaInput.SetVirtualAim(v, active);
            _rightStickFiring = _aimAndUse && v.magnitude > 0.44f;
        }

        private void OnGrappleStickReleased(Vector2 lastDir)
        {
            if (_interaction == null) return;
            if (lastDir.sqrMagnitude > 0.09f)
                _interaction.FireGrappleAlongDirection(lastDir);
            else
                TerrariaInput.TriggerVirtualAction(InputActionId.Grapple);
        }

        private void BuildLayout(Transform parent, Font font)
        {
            // === LEFT SIDE: Move Joystick + LeftStickJumpMode compact pill ===
            _leftStick = CreateJoystick("LeftMoveStick", parent, new Vector2(0f, 0f), new Vector2(96f, 96f), 136f, 56f, 44f, "移动", font);
            _leftStick.OnValueChanged = OnLeftStickChanged;

            var jumpModeBtn = CreatePillButton("LeftJumpModeBtn", parent, new Vector2(0f, 0f), new Vector2(96f, 176f), new Vector2(88f, 28f), "上推跳", font, out _, out _jumpModeText);
            jumpModeBtn.OnTapped = () =>
            {
                _jumpMode = (LeftStickJumpMode)(((int)_jumpMode + 1) % 4);
                string label = _jumpMode switch
                {
                    LeftStickJumpMode.Up => "上推跳",
                    LeftStickJumpMode.DoubleTap => "双击跳",
                    LeftStickJumpMode.SingleTap => "轻推跳",
                    _ => "仅按键"
                };
                if (_jumpModeText != null) _jumpModeText.text = label;
                _toastCallback?.Invoke($"左摇杆跳跃模式：{label}");
            };

            // === RIGHT SIDE: Aim/Fire Stick + Jump / Fire / Interact / Grapple Arc ===
            _rightStick = CreateJoystick("RightAimStick", parent, new Vector2(1f, 0f), new Vector2(-104f, 100f), 136f, 56f, 44f, "瞄准", font);
            _rightStick.OnValueChanged = OnRightStickChanged;

            // Primary Jump button (left-below right stick, natural right-thumb reach)
            var jumpBtn = CreateCircleButton("TouchJumpBtn", parent, new Vector2(1f, 0f), new Vector2(-216f, 76f), 68f, "跳跃", font, out _);
            jumpBtn.OnHoldChanged = held => _jumpBtnHeld = held;

            // Dedicated Fire/Use button (for AimOnly mode or rapid tap)
            var fireBtn = CreateCircleButton("TouchFireBtn", parent, new Vector2(1f, 0f), new Vector2(-204f, 156f), 56f, "使用", font, out _);
            fireBtn.OnHoldChanged = held => _fireBtnHeld = held;

            // Interact button
            var interactBtn = CreateCircleButton("TouchInteractBtn", parent, new Vector2(1f, 0f), new Vector2(-148f, 200f), 52f, "交互", font, out _);
            interactBtn.OnTapped = () => TerrariaInput.TriggerVirtualAction(InputActionId.Interact);

            // Directional Grapple Mini-Stick (drag to aim grapple, release to fire!)
            _grappleStick = CreateJoystick("TouchGrappleStick", parent, new Vector2(1f, 0f), new Vector2(-64f, 204f), 64f, 30f, 22f, "抓钩", font);
            _grappleStick.OnReleased = OnGrappleStickReleased;

            // === TOP-RIGHT OF TOUCH CLUSTER: Mode Toggles & Quick Potions/Mount ===
            var aimModeBtn = CreatePillButton("TouchAimModeBtn", parent, new Vector2(1f, 0f), new Vector2(-288f, 152f), new Vector2(68f, 32f), "瞄+用", font, out _aimModeBg, out _aimModeText);
            _aimModeBg.color = BtnActiveEmerald;
            aimModeBtn.OnTapped = () =>
            {
                _aimAndUse = !_aimAndUse;
                if (_aimModeText != null) _aimModeText.text = _aimAndUse ? "瞄+用" : "仅瞄准";
                if (_aimModeBg != null) _aimModeBg.color = _aimAndUse ? BtnActiveEmerald : BtnSurface;
                _toastCallback?.Invoke(_aimAndUse ? "右摇杆模式：瞄准并使用" : "右摇杆模式：仅瞄准（配合使用键）");
            };

            var smartBtn = CreatePillButton("TouchSmartBtn", parent, new Vector2(1f, 0f), new Vector2(-288f, 112f), new Vector2(68f, 32f), "智能", font, out _smartCursorBg, out _);
            smartBtn.OnTapped = () => TerrariaInput.TriggerVirtualAction(InputActionId.SmartCursor);

            var autoSelBtn = CreatePillButton("TouchAutoSelBtn", parent, new Vector2(1f, 0f), new Vector2(-288f, 72f), new Vector2(68f, 32f), "自选", font, out _autoSelectBg, out _);
            autoSelBtn.OnTapped = () =>
            {
                _autoSelectToggle = !_autoSelectToggle;
                _toastCallback?.Invoke(_autoSelectToggle ? "自动选择：已开启" : "自动选择：已关闭");
            };

            var lockBtn = CreatePillButton("TouchLockOnBtn", parent, new Vector2(1f, 0f), new Vector2(-288f, 32f), new Vector2(68f, 32f), "锁定", font, out _lockOnBg, out _);
            lockBtn.OnTapped = () => TerrariaInput.TriggerVirtualAction(InputActionId.LockOn);

            // Compact Quick-Use Row (Heal / Mana / Buff / Mount) bottom-center-left
            var healBtn = CreatePillButton("TouchHealBtn", parent, new Vector2(0f, 0f), new Vector2(204f, 44f), new Vector2(48f, 34f), "回血", font, out _, out _);
            healBtn.OnTapped = () => TerrariaInput.TriggerVirtualAction(InputActionId.QuickHeal);

            var manaBtn = CreatePillButton("TouchManaBtn", parent, new Vector2(0f, 0f), new Vector2(258f, 44f), new Vector2(48f, 34f), "回蓝", font, out _, out _);
            manaBtn.OnTapped = () => TerrariaInput.TriggerVirtualAction(InputActionId.QuickMana);

            var buffBtn = CreatePillButton("TouchBuffBtn", parent, new Vector2(0f, 0f), new Vector2(312f, 44f), new Vector2(48f, 34f), "增益", font, out _, out _);
            buffBtn.OnTapped = () => TerrariaInput.TriggerVirtualAction(InputActionId.QuickBuff);

            var mountBtn = CreatePillButton("TouchMountBtn", parent, new Vector2(0f, 0f), new Vector2(366f, 44f), new Vector2(48f, 34f), "坐骑", font, out _, out _);
            mountBtn.OnTapped = () => TerrariaInput.TriggerVirtualAction(InputActionId.QuickMount);
        }

        private VirtualStickWidget CreateJoystick(string name, Transform parent, Vector2 anchor, Vector2 pos, float outerSize, float knobSize, float maxRadius, string label, Font font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VirtualStickWidget));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(outerSize, outerSize);

            var bg = go.GetComponent<Image>();
            bg.sprite = _ringSprite;
            bg.color = RingBase;

            var knobGo = new GameObject("Knob", typeof(RectTransform), typeof(Image));
            knobGo.transform.SetParent(go.transform, false);
            var kRt = knobGo.GetComponent<RectTransform>();
            kRt.anchorMin = new Vector2(0.5f, 0.5f);
            kRt.anchorMax = new Vector2(0.5f, 0.5f);
            kRt.pivot = new Vector2(0.5f, 0.5f);
            kRt.sizeDelta = new Vector2(knobSize, knobSize);
            var kImg = knobGo.GetComponent<Image>();
            kImg.sprite = _circleSprite;
            kImg.color = KnobBase;
            kImg.raycastTarget = false;

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lblGo.transform.SetParent(knobGo.transform, false);
            var lRt = lblGo.GetComponent<RectTransform>();
            lRt.anchorMin = Vector2.zero;
            lRt.anchorMax = Vector2.one;
            lRt.offsetMin = Vector2.zero;
            lRt.offsetMax = Vector2.zero;
            var txt = lblGo.GetComponent<Text>();
            txt.font = font;
            txt.fontSize = outerSize > 80f ? 12 : 10;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(0.11f, 0.14f, 0.21f, 0.92f);
            txt.text = label;
            txt.raycastTarget = false;

            var stick = go.GetComponent<VirtualStickWidget>();
            stick.Knob = kRt;
            stick.MaxRadius = maxRadius;
            return stick;
        }

        private VirtualTouchButton CreateCircleButton(string name, Transform parent, Vector2 anchor, Vector2 pos, float size, string label, Font font, out Image bg)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VirtualTouchButton));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(size, size);

            bg = go.GetComponent<Image>();
            bg.sprite = _circleSprite;
            bg.color = BtnSurface;

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lblGo.transform.SetParent(go.transform, false);
            var lRt = lblGo.GetComponent<RectTransform>();
            lRt.anchorMin = Vector2.zero;
            lRt.anchorMax = Vector2.one;
            lRt.offsetMin = Vector2.zero;
            lRt.offsetMax = Vector2.zero;
            var txt = lblGo.GetComponent<Text>();
            txt.font = font;
            txt.fontSize = size >= 64f ? 14 : 12;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = TextLight;
            txt.text = label;
            txt.raycastTarget = false;

            return go.GetComponent<VirtualTouchButton>();
        }

        private VirtualTouchButton CreatePillButton(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, string label, Font font, out Image bg, out Text txt)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VirtualTouchButton));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            bg = go.GetComponent<Image>();
            bg.color = BtnSurface;

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lblGo.transform.SetParent(go.transform, false);
            var lRt = lblGo.GetComponent<RectTransform>();
            lRt.anchorMin = Vector2.zero;
            lRt.anchorMax = Vector2.one;
            lRt.offsetMin = Vector2.zero;
            lRt.offsetMax = Vector2.zero;
            txt = lblGo.GetComponent<Text>();
            txt.font = font;
            txt.fontSize = 11;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = TextLight;
            txt.text = label;
            txt.raycastTarget = false;

            return go.GetComponent<VirtualTouchButton>();
        }

        private static void EnsureProceduralSprites()
        {
            if (_circleSprite != null && _ringSprite != null) return;
            const int sz = 64;
            float half = (sz - 1) * 0.5f;

            var circleTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var ringTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var cPix = new Color32[sz * sz];
            var rPix = new Color32[sz * sz];

            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);

                    float cAlpha = Mathf.Clamp01((1f - d) * 14f);
                    cPix[y * sz + x] = new Color32(255, 255, 255, (byte)(cAlpha * 255f));

                    // Soft filled disc with brighter outer rim for joystick base
                    float innerFill = d <= 0.96f ? 0.65f : 0f;
                    float rim = (d >= 0.86f && d <= 0.99f) ? 1.0f : innerFill;
                    float edge = Mathf.Clamp01((1f - d) * 16f);
                    rPix[y * sz + x] = new Color32(255, 255, 255, (byte)(rim * edge * 255f));
                }
            }

            circleTex.SetPixels32(cPix);
            circleTex.Apply(false, true);
            ringTex.SetPixels32(rPix);
            ringTex.Apply(false, true);

            _circleSprite = Sprite.Create(circleTex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 64f);
            _ringSprite = Sprite.Create(ringTex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 64f);
        }
    }
}
