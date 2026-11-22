using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace TerrariaMod.Player
{
    public enum InteractionToolMode
    {
        Auto = 0,
        Mine = 1,
        Place = 2
    }

    /// <summary>
    /// Tile cursor selection, progressive pickaxe/axe/hammer mining, block/wall placement,
    /// and world item drop spawning.
    /// </summary>
    public class PlayerInteraction : MonoBehaviour
    {
        public int tileReachX = 5;
        public int tileReachY = 4;
        public InteractionToolMode touchModeOverride = InteractionToolMode.Auto;

        private struct HitTileEntry
        {
            public int X;
            public int Y;
            public int Damage;
            public float Ttl;
            public int Variant;
            public SpriteRenderer Overlay;
        }

        private WorldMap _world;
        private TerrariaWorldController _worldCtrl;
        private InventoryModel _inventory;
        private PlayerController2D _player;
        private Camera _camera;
        private GameContentCatalog _catalog;
        private EnemyManager _enemyMgr;

        private LineRenderer _cursorBox;
        private LineRenderer _gamepadCrosshairH;
        private LineRenderer _gamepadCrosshairV;
        private LockOnHelper _lockOn;
        private Vector2 _virtualCursorScreenPos;
        private bool _virtualCursorInitialized;
        private readonly List<HitTileEntry> _hitTiles = new List<HitTileEntry>(16);
        private readonly Stack<SpriteRenderer> _crackPool = new Stack<SpriteRenderer>(16);
        private readonly HashSet<int> _hitEnemiesThisSwing = new HashSet<int>();
        private Sprite[,] _crackSprites;
        private Transform _crackRoot;
        private float _useCooldown;
        private float _lastPylonTeleportTime = -10f;
        private bool _isPrimaryPressed;
        private bool _primaryConsumedThisPress;
        private bool _wasFocused;

        public int HoveredTileX { get; private set; }
        public int HoveredTileY { get; private set; }
        public bool IsHoverInRange { get; private set; }
        public bool SmartCursorEnabled { get; private set; }
        public LockOnHelper LockOn => _lockOn;

        public event System.Action<WorldChest> ChestOpened;
        public event System.Action<TownNpcEntity> TownNpcInteracted;
        public event System.Action<string> ActionToast;
        public System.Func<bool> TryDropCarriedItemOverride { get; set; }
        public System.Func<bool> IsWorldInputBlocked { get; set; }

        public void FireGrappleAlongDirection(Vector2 dir)
        {
            if (_player == null || dir.sqrMagnitude < 0.04f) return;
            Vector2 target = _player.Center + dir.normalized * 12f;
            _player.FireGrapple(target);
        }

        public void DropItemFromHand(int itemId, int stack)
        {
            if (_player == null || _worldCtrl == null || itemId <= 0 || stack <= 0) return;
            float dir = _player.Facing >= 0 ? 1f : -1f;
            Vector2 origin = _player.Center + new Vector2(dir * 0.6f, 0.25f);
            _worldCtrl.ThrowDrop(itemId, stack, origin, new Vector2(dir * 6.8f, 4.2f), 1.0f);
            SoundManager.PlayGrab();
        }

        public void SetSmartCursor(bool enabled) => SmartCursorEnabled = enabled;
        public void ToggleSmartCursor() => SmartCursorEnabled = !SmartCursorEnabled;

        public void Initialize(WorldMap world, TerrariaWorldController worldCtrl, InventoryModel inventory, PlayerController2D player, Camera cam, GameContentCatalog catalog = null, EnemyManager enemyMgr = null)
        {
            _world = world;
            _worldCtrl = worldCtrl;
            _inventory = inventory;
            _player = player;
            _camera = cam;
            _catalog = catalog;
            _enemyMgr = enemyMgr;
            _isPrimaryPressed = false;
            _wasFocused = Application.isFocused;
            _virtualCursorInitialized = false;
            if (_lockOn == null)
                _lockOn = GetComponent<LockOnHelper>() ?? gameObject.AddComponent<LockOnHelper>();
            _lockOn.ClearLock();
            ClearAllHitTiles();
            EnsureCrackSprites();
            BuildCursorIndicator();
            BuildGamepadCrosshair();
        }

        private void BuildGamepadCrosshair()
        {
            if (_gamepadCrosshairH != null) return;
            Shader shader = Shader.Find("Sprites/Default");
            Material mat = shader != null ? new Material(shader) : null;

            _gamepadCrosshairH = CreateCrosshairLine("GamepadCrosshairH", mat);
            _gamepadCrosshairV = CreateCrosshairLine("GamepadCrosshairV", mat);
        }

        private LineRenderer CreateCrosshairLine(string name, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.widthMultiplier = 0.08f;
            lr.sortingOrder = 46;
            if (mat != null) lr.sharedMaterial = mat;
            Color col = new Color(0.98f, 0.88f, 0.35f, 0.92f);
            lr.startColor = col;
            lr.endColor = col;
            lr.enabled = false;
            return lr;
        }

        private void UpdateGamepadCrosshairVisual(bool show, Vector3 worldPos)
        {
            if (_gamepadCrosshairH == null || _gamepadCrosshairV == null) return;
            _gamepadCrosshairH.enabled = show;
            _gamepadCrosshairV.enabled = show;
            if (!show) return;
            const float arm = 0.38f;
            float z = -0.35f;
            _gamepadCrosshairH.SetPosition(0, new Vector3(worldPos.x - arm, worldPos.y, z));
            _gamepadCrosshairH.SetPosition(1, new Vector3(worldPos.x + arm, worldPos.y, z));
            _gamepadCrosshairV.SetPosition(0, new Vector3(worldPos.x, worldPos.y - arm, z));
            _gamepadCrosshairV.SetPosition(1, new Vector3(worldPos.x, worldPos.y + arm, z));
        }

        private void ResolveEffectivePointer(bool focused, out bool pointerValid, out Vector3 screenPos, out Vector3 aimWorldPos)
        {
            var mode = TerrariaInput.ActiveMode;
            if (mode == ActiveInputMode.KeyboardMouse)
            {
                screenPos = TerrariaInput.MousePosition;
                pointerValid = focused && IsPointerInGameView(screenPos);
                aimWorldPos = pointerValid
                    ? _camera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -_camera.transform.position.z))
                    : (Vector3)(_player.Center + new Vector2(_player.Facing * 4f, 0f));
                UpdateGamepadCrosshairVisual(false, aimWorldPos);
                return;
            }

            pointerValid = focused;
            Vector2 aimAxis = TerrariaInput.AimAxis;
            if (!_virtualCursorInitialized)
            {
                _virtualCursorScreenPos = _camera.WorldToScreenPoint(new Vector3(_player.Center.x + _player.Facing * 3.5f, _player.Center.y, 0f));
                _virtualCursorInitialized = true;
            }

            bool radialMode = SmartCursorEnabled || TerrariaInput.HasVirtualAim;
            if (radialMode)
            {
                Vector2 dir = aimAxis.sqrMagnitude > 0.04f ? aimAxis.normalized : new Vector2(_player.Facing, 0f);
                float dist = TerrariaInput.HasVirtualAim ? Mathf.Lerp(2.2f, 5.2f, Mathf.Clamp01(aimAxis.magnitude)) : 4.2f;
                aimWorldPos = new Vector3(_player.Center.x + dir.x * dist, _player.Center.y + dir.y * dist, 0f);
                screenPos = _camera.WorldToScreenPoint(aimWorldPos);
                _virtualCursorScreenPos = screenPos;
                bool showReticle = (mode == ActiveInputMode.Gamepad && aimAxis.sqrMagnitude > 0.04f) ||
                                   (mode == ActiveInputMode.Touch && TerrariaInput.HasVirtualAim);
                UpdateGamepadCrosshairVisual(showReticle && !SmartCursorEnabled, aimWorldPos);
            }
            else
            {
                if (aimAxis.sqrMagnitude > 0.04f)
                {
                    _virtualCursorScreenPos += aimAxis * (720f * Time.deltaTime);
                    _virtualCursorScreenPos.x = Mathf.Clamp(_virtualCursorScreenPos.x, 8f, Mathf.Max(8f, Screen.width - 8f));
                    _virtualCursorScreenPos.y = Mathf.Clamp(_virtualCursorScreenPos.y, 8f, Mathf.Max(8f, Screen.height - 8f));
                }
                screenPos = _virtualCursorScreenPos;
                aimWorldPos = _camera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -_camera.transform.position.z));
                UpdateGamepadCrosshairVisual(mode == ActiveInputMode.Gamepad, aimWorldPos);
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
                _isPrimaryPressed = false;
        }

        private void OnDisable()
        {
            _isPrimaryPressed = false;
        }

        private static bool IsPointerInGameView(Vector3 screenPos)
        {
            return screenPos.x >= 0f && screenPos.x <= Screen.width &&
                   screenPos.y >= 0f && screenPos.y <= Screen.height;
        }

        private void Update()
        {
            if (_world == null || _player == null || _camera == null) return;

            if (_useCooldown > 0f)
                _useCooldown -= Time.deltaTime;

            PruneHitTiles(Time.deltaTime);

            bool focused = Application.isFocused;
            bool justGainedFocus = focused && !_wasFocused;
            _wasFocused = focused;

            bool worldBlocked = IsWorldInputBlocked != null && IsWorldInputBlocked();
            ResolveEffectivePointer(focused && !worldBlocked, out bool pointerValid, out Vector3 screen, out Vector3 aimWorldPos);
            bool overUI = worldBlocked || (TerrariaInput.ActiveMode == ActiveInputMode.KeyboardMouse &&
                          EventSystem.current != null && EventSystem.current.IsPointerOverGameObject());

            if (_lockOn != null)
            {
                if (!worldBlocked && TerrariaInput.GetActionDown(InputActionId.LockOn))
                {
                    _lockOn.Toggle(_player, _camera, aimWorldPos);
                    if (_lockOn.Enabled && _lockOn.AimedTarget != null)
                        ActionToast?.Invoke($"已锁定目标：{_lockOn.AimedTarget.DisplayName}");
                }
                if (_lockOn.Enabled && !worldBlocked)
                {
                    Vector2 aimAxis = TerrariaInput.AimAxis;
                    if (Mathf.Abs(aimAxis.x) > 0.72f)
                        _lockOn.CycleTarget(_player, _camera, aimWorldPos, aimAxis.x > 0f ? 1 : -1);
                }
                _lockOn.Step(_player, _camera, aimWorldPos, Time.deltaTime);
            }

            if (worldBlocked)
            {
                _isPrimaryPressed = false;
                _primaryConsumedThisPress = false;
                _inventory?.EndAutoSelect();
                if (_cursorBox != null) _cursorBox.enabled = false;
                UpdateGamepadCrosshairVisual(false, aimWorldPos);
                return;
            }

            bool useHeld = TerrariaInput.GetAction(InputActionId.UseItem);
            bool useDown = TerrariaInput.GetActionDown(InputActionId.UseItem);

            if (!pointerValid || !useHeld)
            {
                _isPrimaryPressed = false;
                _primaryConsumedThisPress = false;
            }
            else if (!justGainedFocus && useDown && !overUI)
            {
                // Vanilla Main.mouseItem: clicking in world uses usable carried items; non-usable materials drop into world.
                if (_inventory != null && _inventory.HasMouseItem)
                {
                    var carriedDef = _inventory.GetActiveUseItemDef();
                    if (!IsItemWorldUsable(carriedDef) && TryDropCarriedItemOverride != null && TryDropCarriedItemOverride())
                    {
                        _isPrimaryPressed = false;
                        _primaryConsumedThisPress = false;
                        return;
                    }
                }
                // Require an explicit press inside an already-focused Game View so focus clicks or OS mouse0 latch cannot mine.
                _isPrimaryPressed = true;
                _primaryConsumedThisPress = false;
            }

            if (_player != null && _player.IsDead)
            {
                _isPrimaryPressed = false;
                _primaryConsumedThisPress = false;
                _inventory?.EndAutoSelect();
                return;
            }

            if (TerrariaInput.GetActionDown(InputActionId.SmartCursor))
                ToggleSmartCursor();

            // Vanilla AutoSelect (Shift hold / Gamepad Y / Touch AutoSelect): auto-select Torch/Pickaxe/Axe for target tile
            bool wantAutoSelect = TerrariaInput.GetAction(InputActionId.AutoSelect) && !overUI && _inventory != null && !_inventory.HasMouseItem;
            if (wantAutoSelect && pointerValid)
                UpdateAutoSelect(screen);
            else
                _inventory?.EndAutoSelect();

            UpdateCursor(pointerValid, screen);

            if (!overUI && TerrariaInput.GetActionDown(InputActionId.Interact))
            {
                if (IsHoverInRange && (TryOpenChest(HoveredTileX, HoveredTileY) ||
                    TryToggleDoor(HoveredTileX, HoveredTileY) ||
                    TryTriggerWireOrPylon(HoveredTileX, HoveredTileY) ||
                    TryInteractMinecartTrack(HoveredTileX, HoveredTileY) ||
                    TryInteractTownNpc(pointerValid, screen)))
                    return;
                if (TerrariaInput.ActiveMode != ActiveInputMode.KeyboardMouse)
                {
                    if (TryInteractNearby()) return;
                    if (TryInteractTownNpc(false, screen)) return;
                }
            }

            if (TerrariaInput.GetActionDown(InputActionId.QuickHeal))
                TryQuickHeal();
            if (TerrariaInput.GetActionDown(InputActionId.QuickMana))
                TryQuickMana();
            if (TerrariaInput.GetActionDown(InputActionId.QuickBuff))
                TryQuickBuff();
            if (TerrariaInput.GetActionDown(InputActionId.QuickMount))
                TryQuickMount();

            if (TerrariaInput.GetActionDown(InputActionId.Grapple))
            {
                Vector3 gWp = (_lockOn != null && _lockOn.Enabled)
                    ? (Vector3)_lockOn.PredictedPosition
                    : (pointerValid
                        ? _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z))
                        : (Vector3)(_player.Center + new Vector2(_player.Facing * 6f, 4f)));
                _player.FireGrapple(gWp);
            }

            if (_player.IsSwinging)
                CheckMeleeHits();

            if (_isPrimaryPressed && !overUI && _useCooldown <= 0f)
            {
                var def = _inventory != null ? _inventory.GetActiveUseItemDef() : null;
                if (def == null)
                    return;

                bool allowContinuousHold = CanItemHoldReuse(def);
                if (_primaryConsumedThisPress && !allowContinuousHold)
                    return;

                if (PlayerController2D.IsGrappleItem(def.id))
                {
                    if (_primaryConsumedThisPress)
                        return;
                    Vector3 gWp = pointerValid
                        ? _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z))
                        : (Vector3)(_player.Center + new Vector2(_player.Facing * 6f, 4f));
                    _useCooldown = 0.22f;
                    _primaryConsumedThisPress = true;
                    _player.TriggerSwing(0.22f, 5, ComputeAimAngleDeg(gWp), true);
                    _player.FireGrapple(gWp, def.id);
                    return;
                }
                bool isWeapon = def.useAmmo > 0 || def.shoot > 0 || (def.damage > 0 && def.pick <= 0 && def.axe <= 0 && def.hammer <= 0);
                bool isConsumableOrUtility = !isWeapon && def.pick <= 0 && def.axe <= 0 && def.hammer <= 0 &&
                                             def.createTile < 0 && def.createWall <= 0 &&
                                             (def.healLife > 0 || def.healMana > 0 || def.buffType > 0 || def.mountType >= 0 || IsUtilityUseItem(def.id));
                if (isWeapon)
                {
                    _primaryConsumedThisPress = true;
                    PerformWeaponAttack(def, pointerValid, screen);
                }
                else if (isConsumableOrUtility)
                {
                    _primaryConsumedThisPress = true;
                    TryUseConsumableItem(def);
                }
                else if (IsHoverInRange)
                {
                    _primaryConsumedThisPress = true;
                    PerformActionAt(HoveredTileX, HoveredTileY);
                }
            }
        }

        private static bool IsItemWorldUsable(ItemDefinition def)
        {
            if (def == null) return false;
            if (PlayerController2D.IsGrappleItem(def.id)) return true;
            if (def.pick > 0 || def.axe > 0 || def.hammer > 0) return true;
            if (def.createTile >= 0 || def.createWall > 0) return true;
            if (def.useAmmo > 0 || def.shoot > 0 || def.damage > 0) return true;
            if (def.healLife > 0 || def.healMana > 0 || def.buffType > 0 || def.mountType >= 0) return true;
            if (IsUtilityUseItem(def.id)) return true;
            return def.id == ItemID.Wrench || def.id == ItemID.BlueWrench || def.id == ItemID.GreenWrench ||
                   def.id == ItemID.YellowWrench || def.id == ItemID.WireCutter;
        }

        private static bool CanItemHoldReuse(ItemDefinition def)
        {
            if (def == null) return false;
            if (def.autoReuse || def.channel) return true;
            if (def.pick > 0 || def.axe > 0 || def.hammer > 0) return true;
            if (def.createTile >= 0 || def.createWall > 0) return true;
            if (TerrariaInput.ForceAutoSwing && (def.damage > 0 || def.shoot > 0 || def.useAmmo > 0))
                return true;
            return false;
        }

        /// <summary>
        /// Vanilla Player.SmartSelectLookup (Shift AutoSelect):
        /// picks best Axe for hovered tree, best Pickaxe for hovered mineable block,
        /// or Torch/Glowstick when pointing at open/dark space.
        /// </summary>
        private void UpdateAutoSelect(Vector3 screen)
        {
            if (_inventory == null || _world == null || _camera == null || _player == null) return;
            Vector3 wp = _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z));
            int tx = WorldMap.WorldToTileX(wp.x);
            int ty = WorldMap.WorldToTileY(wp.y);
            int ptx = WorldMap.WorldToTileX(_player.Center.x);
            int pty = WorldMap.WorldToTileY(_player.Center.y);
            bool inReach = _world.InBounds(tx, ty) &&
                           Mathf.Abs(tx - ptx) <= tileReachX + 2 &&
                           Mathf.Abs(ty - pty) <= tileReachY + 2;

            bool targetActive = inReach && _world.IsActive(tx, ty);
            ushort tileType = targetActive ? _world.GetTileType(tx, ty) : (ushort)0;
            bool needAxe = targetActive && TileRules.IsAxeTile(tileType);
            bool needPick = targetActive && !needAxe && TileRules.CanKillTile(_world, tx, ty) && TileRules.IsSolid(_world, tx, ty);

            int bestIdx = -1;
            int bestScore = 0;

            if (needAxe)
            {
                for (int i = 0; i < InventoryModel.MainSlotCount; i++)
                {
                    var s = _inventory.GetSlot(i);
                    if (s.IsEmpty) continue;
                    var d = _inventory.GetItemDef(s.itemId);
                    if (d != null && d.axe > bestScore) { bestScore = d.axe; bestIdx = i; }
                }
            }
            else if (needPick)
            {
                int req = TileRules.GetRequiredPickPower(tileType);
                for (int i = 0; i < InventoryModel.MainSlotCount; i++)
                {
                    var s = _inventory.GetSlot(i);
                    if (s.IsEmpty) continue;
                    var d = _inventory.GetItemDef(s.itemId);
                    if (d != null && d.pick >= req && d.pick > bestScore) { bestScore = d.pick; bestIdx = i; }
                }
            }
            else
            {
                // Open space or out of reach -> prefer Torches (if dry), fallback to Glowsticks
                for (int i = 0; i < InventoryModel.MainSlotCount; i++)
                {
                    var s = _inventory.GetSlot(i);
                    if (s.IsEmpty) continue;
                    var d = _inventory.GetItemDef(s.itemId);
                    if (d == null) continue;
                    if (d.createTile == TileID.Torches)
                    {
                        bestIdx = i;
                        break;
                    }
                    if (bestIdx < 0 && !string.IsNullOrEmpty(d.internalName) &&
                        d.internalName.IndexOf("Glowstick", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        bestIdx = i;
                    }
                }
            }

            if (bestIdx >= 0)
                _inventory.BeginAutoSelect(bestIdx);
            else
                _inventory.EndAutoSelect();
        }

        private static bool IsUtilityUseItem(int itemId)
        {
            return itemId == ItemID.LifeCrystal ||
                   itemId == ItemID.ManaCrystal ||
                   itemId == ItemID.MagicMirror ||
                   itemId == ItemID.IceMirror ||
                   itemId == ItemID.RecallPotion ||
                   itemId == ItemID.SuspiciousLookingEye ||
                   itemId == ItemID.SlimeCrown ||
                   itemId == ItemID.BloodMoonStarter ||
                   itemId == ItemID.GoblinBattleStandard ||
                   itemId == ItemID.WormFood ||
                   itemId == ItemID.BloodySpine ||
                   itemId == ItemID.Abeemination ||
                   itemId == ItemID.MechanicalEye ||
                   itemId == ItemID.MechanicalWorm ||
                   itemId == ItemID.MechanicalSkull;
        }

        private static int GetBossIdForSummonItem(int itemId)
        {
            switch (itemId)
            {
                case ItemID.SuspiciousLookingEye: return NPCID.EyeofCthulhu;
                case ItemID.SlimeCrown: return NPCID.KingSlime;
                case ItemID.WormFood: return NPCID.EaterofWorldsHead;
                case ItemID.BloodySpine: return NPCID.BrainofCthulhu;
                case ItemID.Abeemination: return NPCID.QueenBee;
                case ItemID.MechanicalEye: return NPCID.Retinazer;
                case ItemID.MechanicalWorm: return NPCID.TheDestroyer;
                case ItemID.MechanicalSkull: return NPCID.SkeletronPrime;
                default: return 0;
            }
        }

        private void TryUseConsumableItem(ItemDefinition def)
        {
            float animSec = GetItemSeconds(def.useAnimation > 0 ? def.useAnimation : def.useTime, 0.3f);
            _useCooldown = animSec;

            int bossId = GetBossIdForSummonItem(def.id);
            if (bossId > 0)
            {
                if (_enemyMgr != null && _enemyMgr.TrySummonBoss(bossId))
                {
                    _inventory.ConsumeSelected(1);
                    _player.TriggerSwing(animSec, 4);
                }
                else if (bossId == NPCID.EyeofCthulhu && _world != null && _world.DayTime)
                {
                    ActionToast?.Invoke("克苏鲁之眼只能在夜晚召唤（按 F6 键切夜）");
                }
                else if (EnemyEntity.ActiveBoss != null && EnemyEntity.ActiveBoss.IsAlive)
                {
                    ActionToast?.Invoke("当前已有存活 Boss，请先击败或清怪后再召唤");
                }
                return;
            }
            if (def.id == ItemID.BloodMoonStarter)
            {
                if (WorldEventManager.Instance != null && WorldEventManager.Instance.StartBloodMoon(_world))
                {
                    _inventory.ConsumeSelected(1);
                    _player.TriggerSwing(animSec, 4);
                }
                else if (_world != null && _world.DayTime)
                {
                    ActionToast?.Invoke("血泪只能在夜晚使用（按 F6 键切夜）");
                }
                return;
            }
            if (def.id == ItemID.GoblinBattleStandard)
            {
                if (WorldEventManager.Instance != null && WorldEventManager.Instance.StartGoblinArmy())
                {
                    _inventory.ConsumeSelected(1);
                    _player.TriggerSwing(animSec, 4);
                }
                return;
            }
            if (def.id == ItemID.LifeCrystal)
            {
                if (_player.TryUseLifeCrystal())
                {
                    _inventory.ConsumeSelected(1);
                    _player.TriggerSwing(animSec, def.useStyle > 0 ? def.useStyle : 4);
                }
                return;
            }
            if (def.id == ItemID.ManaCrystal)
            {
                if (_player.TryUseManaCrystal())
                {
                    _inventory.ConsumeSelected(1);
                    _player.TriggerSwing(animSec, def.useStyle > 0 ? def.useStyle : 4);
                }
                return;
            }
            if (def.id == ItemID.MagicMirror || def.id == ItemID.IceMirror)
            {
                _player.RecallToSpawn();
                _player.TriggerSwing(animSec, 4);
                return;
            }
            if (def.id == ItemID.RecallPotion)
            {
                if (_inventory.ConsumeSelected(1))
                {
                    _player.RecallToSpawn();
                    _player.TriggerSwing(animSec, 2);
                }
                return;
            }
            if (def.healLife > 0)
            {
                if (_player.TryHealLife(def.healLife, def.potion))
                {
                    if (def.consumable) _inventory.ConsumeSelected(1);
                    _player.TriggerSwing(animSec, def.useStyle > 0 ? def.useStyle : 2);
                }
                return;
            }
            if (def.healMana > 0)
            {
                if (_player.TryHealMana(def.healMana))
                {
                    if (def.consumable) _inventory.ConsumeSelected(1);
                    _player.TriggerSwing(animSec, def.useStyle > 0 ? def.useStyle : 2);
                }
                return;
            }
            if (def.mountType >= 0)
            {
                _player.ToggleMount(def.mountType);
                _player.TriggerSwing(animSec, def.useStyle > 0 ? def.useStyle : 4);
                return;
            }
            if (def.buffType > 0)
            {
                var mount = PlayerController2D.FindMountByBuff(def.buffType);
                if (mount != null)
                {
                    _player.ToggleMount(mount.id);
                    _player.TriggerSwing(animSec, def.useStyle > 0 ? def.useStyle : 4);
                    return;
                }
                if (def.consumable)
                {
                    float sec = def.buffTime > 0 ? def.buffTime / 60f : 180f;
                    _player.AddBuff(def.buffType, sec);
                    _inventory.ConsumeSelected(1);
                    _player.TriggerSwing(animSec, def.useStyle > 0 ? def.useStyle : 2);
                    return;
                }
                // Non-consumable pet / light pet item
                _player.AddBuff(def.buffType, 3600f);
                _player.TriggerSwing(animSec, def.useStyle > 0 ? def.useStyle : 4);
            }
        }

        private void TryQuickMana()
        {
            if (_inventory == null || _player == null || _player.SaveData == null) return;
            if (_player.SaveData.StatMana >= _player.GetEffectiveMaxMana()) return;

            for (int i = 0; i < InventoryModel.MainSlotCount; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (slot.IsEmpty) continue;
                var def = _inventory.GetItemDef(slot.itemId);
                if (def == null || def.healMana <= 0) continue;
                if (_player.TryHealMana(def.healMana))
                {
                    if (def.consumable) _inventory.ConsumeItem(def.id, 1);
                    return;
                }
            }
        }

        private void TryQuickBuff()
        {
            if (_inventory == null || _player == null) return;
            for (int i = 0; i < InventoryModel.MainSlotCount; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (slot.IsEmpty) continue;
                var def = _inventory.GetItemDef(slot.itemId);
                if (def == null || !def.consumable || def.buffType <= 0) continue;
                if (def.healLife > 0 || def.healMana > 0) continue;
                if (_player.HasBuff(def.buffType)) continue;
                if (PlayerController2D.IsDebuff(def.buffType)) continue;

                float sec = def.buffTime > 0 ? def.buffTime / 60f : 180f;
                _player.AddBuff(def.buffType, sec);
                _inventory.ConsumeItem(def.id, 1);
            }
        }

        private void TryQuickMount()
        {
            if (_player == null) return;
            if (_player.ToggleMinecart())
                return;
            if (_player.IsMounted)
            {
                _player.Dismount();
                return;
            }
            if (_inventory == null) return;
            for (int i = 0; i < InventoryModel.MainSlotCount; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (slot.IsEmpty) continue;
                var def = _inventory.GetItemDef(slot.itemId);
                if (def == null) continue;
                if (def.mountType >= 0)
                {
                    _player.ToggleMount(def.mountType);
                    return;
                }
                if (def.buffType > 0)
                {
                    var mount = PlayerController2D.FindMountByBuff(def.buffType);
                    if (mount != null)
                    {
                        _player.ToggleMount(mount.id);
                        return;
                    }
                }
            }
        }

        private void TryQuickHeal()
        {
            if (_inventory == null || _player == null || _player.SaveData == null) return;
            if (_player.SaveData.StatLife >= _player.SaveData.StatLifeMax) return;

            int bestItemId = 0;
            int bestHeal = 0;
            bool bestPotion = false;
            for (int i = 0; i < InventoryModel.MainSlotCount; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (slot.IsEmpty) continue;
                var def = _inventory.GetItemDef(slot.itemId);
                if (def == null || def.healLife <= 0) continue;
                if (def.potion && _player.PotionDelay > 0f) continue;

                if (def.healLife > bestHeal)
                {
                    bestHeal = def.healLife;
                    bestItemId = def.id;
                    bestPotion = def.potion;
                }
            }

            if (bestItemId > 0 && _player.TryHealLife(bestHeal, bestPotion))
                _inventory.ConsumeItem(bestItemId, 1);
        }

        private void PerformWeaponAttack(ItemDefinition def, bool pointerValid, Vector3 screen)
        {
            Vector3 wp = (_lockOn != null && _lockOn.Enabled)
                ? (Vector3)_lockOn.PredictedPosition
                : (pointerValid
                    ? _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z))
                    : new Vector3(_player.Center.x + _player.Facing * 4f, _player.Center.y, 0f));

            float dx = wp.x - _player.Center.x;
            if (Mathf.Abs(dx) > 0.1f)
                _player.SetFacing(dx > 0f ? 1 : -1);

            var selSlot = _inventory != null ? _inventory.GetActiveUseSlot() : default(InventorySlot);
            byte prefix = selSlot.prefix;
            int rawAnim = def.useAnimation > 0 ? def.useAnimation : def.useTime;
            int rawUse = def.useTime > 0 ? def.useTime : def.useAnimation;
            int effAnimTicks = PrefixUtility.GetEffectiveUseTime(rawAnim, prefix);
            int effUseTicks = PrefixUtility.GetEffectiveUseTime(rawUse, prefix);
            float meleeSpdMult = (def.melee && def.useAmmo <= 0) ? _player.GetMeleeSpeedMultiplier() : 1f;
            float animSec = GetItemSeconds(effAnimTicks, 0.28f) / Mathf.Max(0.25f, meleeSpdMult);
            float useSec = GetItemSeconds(effUseTicks, animSec) / Mathf.Max(0.25f, meleeSpdMult);
            _useCooldown = def.useAmmo > 0 ? useSec : animSec;
            _hitEnemiesThisSwing.Clear();
            float aimDeg = ComputeAimAngleDeg(wp);
            _player.TriggerSwing(animSec, def.useStyle, aimDeg, def.useAmmo > 0);

            int baseManaCost = PrefixUtility.GetEffectiveMana(def, prefix);
            int manaCost = baseManaCost > 0 ? Mathf.Max(1, Mathf.RoundToInt(baseManaCost * _player.GetManaCostMultiplier())) : 0;
            if (manaCost > 0 && _player.SaveData != null)
            {
                if (_player.SaveData.StatMana < manaCost && _player.HasManaFlower)
                    TryQuickMana();
                if (_player.SaveData.StatMana < manaCost)
                    return;
                _player.SaveData.StatMana -= manaCost;
            }

            Vector2 aimDir = ((Vector2)wp - _player.Center).normalized;
            if (aimDir.sqrMagnitude < 0.01f) aimDir = new Vector2(_player.Facing, 0f);
            int critChance = PrefixUtility.GetEffectiveCrit(def, prefix) + _player.GetBonusCrit();

            if (def.useAmmo > 0)
            {
                if (_inventory.FindAndConsumeAmmo(def.useAmmo, def, out var ammoDef))
                {
                    SoundManager.PlayBow();
                    bool isBow = def.useAmmo == ItemID.WoodenArrow;
                    float baseShootSpd = PrefixUtility.GetEffectiveShootSpeed(def, prefix);
                    float speed = (baseShootSpd > 0f ? baseShootSpd : 6.5f) * 3.2f * (isBow && _player.HasBuff(BuffID.Archery) ? 1.2f : 1f);
                    int baseWeaponDmg = PrefixUtility.GetEffectiveDamage(def, prefix);
                    int totalDmg = Mathf.Max(1, Mathf.RoundToInt((baseWeaponDmg + (ammoDef != null ? ammoDef.damage : 0)) * _player.GetDamageMultiplier(isBow)));
                    float totalKb = PrefixUtility.GetEffectiveKnockBack(def, prefix) + (ammoDef != null ? ammoDef.knockBack : 0f);
                    int projId = (ammoDef != null && ammoDef.shoot > 0) ? ammoDef.shoot : (def.shoot > 0 ? def.shoot : ProjectileID.WoodenArrowFriendly);

                    var projGo = new GameObject($"Projectile_{projId}");
                    var proj = projGo.AddComponent<ProjectileEntity>();
                    Sprite projSp = _enemyMgr != null ? _enemyMgr.GetProjectileSprite(projId) : null;
                    proj.InitializeFromDef(projId, _world, _worldCtrl, _player, projSp, _player.Center + aimDir * 0.8f, aimDir * speed, totalDmg, totalKb, critChance, ammoDef != null ? ammoDef.id : 0, forceFriendly: true);
                }
            }
            else if (def.shoot > 0)
            {
                SoundManager.PlaySwing();
                float baseShootSpd = PrefixUtility.GetEffectiveShootSpeed(def, prefix);
                float speed = (baseShootSpd > 0f ? baseShootSpd : 9f) * 2.8f;
                int totalDmg = Mathf.Max(1, Mathf.RoundToInt(PrefixUtility.GetEffectiveDamage(def, prefix) * _player.GetDamageMultiplier()));
                float totalKb = PrefixUtility.GetEffectiveKnockBack(def, prefix);

                var projGo = new GameObject($"Projectile_{def.shoot}");
                var proj = projGo.AddComponent<ProjectileEntity>();
                Sprite projSp = _enemyMgr != null ? _enemyMgr.GetProjectileSprite(def.shoot) : null;
                proj.InitializeFromDef(def.shoot, _world, _worldCtrl, _player, projSp, _player.Center + aimDir * 0.8f, aimDir * speed, totalDmg, totalKb, critChance, 0, forceFriendly: true);
                if (def.consumable)
                    _inventory.ConsumeSelected(1);
            }
            else
            {
                SoundManager.PlaySwing();
            }
        }

        private void CheckMeleeHits()
        {
            var def = _inventory != null ? _inventory.GetActiveUseItemDef() : null;
            if (def == null || def.damage <= 0 || def.noMelee || def.useAmmo > 0) return;
            byte prefix = _inventory.GetActiveUseSlot().prefix;

            float range = 2.8f * Mathf.Max(0.85f, PrefixUtility.GetEffectiveScale(def, prefix));
            float t = _player.SwingProgress;
            float cx = _player.Center.x;
            float feetY = _player.transform.position.y;
            int f = _player.Facing;

            // Vanilla ItemCheck_GetMeleeHitbox: thrust (shortsword) vs 3-phase swing arc
            float xA, xB, minY, maxY;
            if (def.useStyle == 3 || def.useStyle == 13)
            {
                float thrustExt = (1f - Mathf.Abs(t * 2f - 1f)) * (range * 0.72f);
                xA = cx;
                xB = cx + f * (0.6f + thrustExt);
                minY = feetY + 0.65f;
                maxY = feetY + PlayerController2D.Height - 0.35f;
            }
            else if (t < 0.33f)
            {
                xA = cx - f * (range * 0.45f);
                xB = cx + f * (range * 0.45f);
                minY = feetY + 0.8f;
                maxY = feetY + PlayerController2D.Height + 1.25f;
            }
            else if (t < 0.66f)
            {
                xA = cx - f * 0.35f;
                xB = cx + f * range;
                minY = feetY + 0.4f;
                maxY = feetY + PlayerController2D.Height + 1.15f;
            }
            else
            {
                xA = cx - f * 0.35f;
                xB = cx + f * range;
                minY = feetY - 0.25f;
                maxY = feetY + PlayerController2D.Height + 0.4f;
            }

            float minX = Mathf.Min(xA, xB);
            float maxX = Mathf.Max(xA, xB);

            // Cut tall grass / plants inside melee swing arc (vanilla CutTiles)
            if (_world != null)
            {
                int tMinX = WorldMap.WorldToTileX(minX);
                int tMaxX = WorldMap.WorldToTileX(maxX);
                int tMinY = WorldMap.WorldToTileY(maxY);
                int tMaxY = WorldMap.WorldToTileY(minY);
                for (int ty = tMinY; ty <= tMaxY; ty++)
                {
                    for (int tx = tMinX; tx <= tMaxX; tx++)
                    {
                        if (_world.InBounds(tx, ty) && _world.IsActive(tx, ty) && TileRules.IsCuttablePlant(_world.GetTileType(tx, ty)))
                        {
                            ushort pType = _world.GetTileType(tx, ty);
                            _world.ClearTile(tx, ty);
                            TileFraming.FrameNeighborhood(_world, tx, ty);
                            DustManager.SpawnTileDust(tx, ty, pType, 5);
                        }
                    }
                }
            }

            for (int i = EnemyEntity.ActiveEnemies.Count - 1; i >= 0; i--)
            {
                var enemy = EnemyEntity.ActiveEnemies[i];
                if (enemy == null || !enemy.IsAlive) continue;
                if (_hitEnemiesThisSwing.Contains(enemy.EntityId)) continue;

                Vector2 ec = enemy.Center;
                float eMinX = ec.x - enemy.HalfWidth;
                float eMaxX = ec.x + enemy.HalfWidth;
                float eMinY = enemy.transform.position.y;
                float eMaxY = enemy.transform.position.y + enemy.Height;

                if (eMaxX >= minX && eMinX <= maxX && eMaxY >= minY && eMinY <= maxY)
                {
                    _hitEnemiesThisSwing.Add(enemy.EntityId);
                    int critChance = PrefixUtility.GetEffectiveCrit(def, prefix) + _player.GetBonusCrit();
                    bool isCrit = Random.value < Mathf.Clamp01(critChance * 0.01f);
                    int effBaseDmg = PrefixUtility.GetEffectiveDamage(def, prefix);
                    float dmgWithMult = effBaseDmg * _player.GetDamageMultiplier();
                    int finalDmg = Mathf.Max(1, Mathf.RoundToInt(dmgWithMult * Random.Range(0.85f, 1.15f))) * (isCrit ? 2 : 1);
                    float kbDir = ec.x >= _player.Center.x ? 1f : -1f;
                    enemy.TakeDamage(finalDmg, kbDir, PrefixUtility.GetEffectiveKnockBack(def, prefix), isCrit);
                }
            }
        }

        private void UpdateCursor(bool pointerValid, Vector3 screen)
        {
            if (!pointerValid)
            {
                IsHoverInRange = false;
                if (_cursorBox != null)
                    _cursorBox.enabled = false;
                return;
            }

            Vector3 wp = _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z));

            int rawX = WorldMap.WorldToTileX(wp.x);
            int rawY = WorldMap.WorldToTileY(wp.y);

            Vector2 pc = _player.Center;
            int ptx = WorldMap.WorldToTileX(pc.x);
            int pty = WorldMap.WorldToTileY(pc.y);

            var def = _inventory != null ? _inventory.GetActiveUseItemDef() : null;
            int boost = def != null ? def.tileBoost : 0;
            int rx = Mathf.Max(1, tileReachX + boost);
            int ry = Mathf.Max(1, tileReachY + boost);

            bool showSmartBox = false;
            if (SmartCursorEnabled && def != null && TryFindSmartCursorTarget(def, wp, pc, ptx, pty, rx, ry, out int smartX, out int smartY))
            {
                HoveredTileX = smartX;
                HoveredTileY = smartY;
                IsHoverInRange = true;
                showSmartBox = true;
            }
            else
            {
                HoveredTileX = rawX;
                HoveredTileY = rawY;
                IsHoverInRange =
                    _world.InBounds(rawX, rawY) &&
                    Mathf.Abs(rawX - ptx) <= rx &&
                    Mathf.Abs(rawY - pty) <= ry;
            }

            if (_cursorBox != null)
            {
                _cursorBox.enabled = showSmartBox;
                if (showSmartBox)
                {
                    float x0 = HoveredTileX;
                    float y0 = -HoveredTileY - 1f;
                    _cursorBox.SetPosition(0, new Vector3(x0, y0, -0.3f));
                    _cursorBox.SetPosition(1, new Vector3(x0 + 1f, y0, -0.3f));
                    _cursorBox.SetPosition(2, new Vector3(x0 + 1f, y0 + 1f, -0.3f));
                    _cursorBox.SetPosition(3, new Vector3(x0, y0 + 1f, -0.3f));

                    Color col = new Color(1f, 0.85f, 0.25f, 0.95f);
                    _cursorBox.startColor = col;
                    _cursorBox.endColor = col;
                }
            }
        }

        private bool TryFindSmartCursorTarget(
            ItemDefinition def, Vector3 wp, Vector2 playerCenter,
            int ptx, int pty, int rx, int ry,
            out int bestX, out int bestY)
        {
            bestX = 0;
            bestY = 0;

            bool wantPlace = touchModeOverride == InteractionToolMode.Place ||
                             (touchModeOverride == InteractionToolMode.Auto && (def.createTile >= 0 || def.createWall > 0) && def.pick <= 0 && def.axe <= 0 && def.hammer <= 0);

            Vector2 dir = ((Vector2)wp - playerCenter);
            float dirLen = dir.magnitude;
            if (dirLen < 0.05f) dir = new Vector2(_player.Facing, 0f);
            else dir /= dirLen;

            int minX = Mathf.Max(0, ptx - rx);
            int maxX = Mathf.Min(_world.Width - 1, ptx + rx);
            int minY = Mathf.Max(0, pty - ry);
            int maxY = Mathf.Min(_world.Height - 1, pty + ry);

            float bestScore = float.MaxValue;
            bool found = false;

            if (!wantPlace && def.pick > 0)
            {
                bool horizontalTunnel = Mathf.Abs(dir.x) > 0.6f && Mathf.Abs(dir.y) < 0.55f;
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        if (!_world.IsActive(x, y)) continue;
                        ushort t = _world.GetTileType(x, y);
                        if (t == TileID.Trees || t == TileID.PalmTree) continue;
                        if (def.pick < TileRules.GetRequiredPickPower(t) || !TileRules.CanKillTile(_world, x, y)) continue;

                        float score = ScoreAlongRay(x, y, playerCenter, wp, dir);
                        if (score >= 1e6f) continue;
                        if (IsOreTile(t)) score -= 1.25f;
                        if (horizontalTunnel && y >= pty - 1 && y <= pty + 1) score -= 0.75f;
                        if (score < bestScore) { bestScore = score; bestX = x; bestY = y; found = true; }
                    }
                }
                return found;
            }

            if (!wantPlace && def.axe > 0)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        if (!_world.IsActive(x, y)) continue;
                        ushort t = _world.GetTileType(x, y);
                        if (t != TileID.Trees && t != TileID.PalmTree) continue;
                        if (!TileRules.CanKillTile(_world, x, y)) continue;

                        float score = Vector2.SqrMagnitude(new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y)) - (Vector2)wp);
                        if (score < bestScore) { bestScore = score; bestX = x; bestY = y; found = true; }
                    }
                }
                return found;
            }

            if (!wantPlace && def.hammer > 0)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        if (_world.GetWallType(x, y) == 0 || !HasOpenWallEdge(x, y)) continue;
                        float score = Vector2.SqrMagnitude(new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y)) - (Vector2)wp);
                        if (score < bestScore) { bestScore = score; bestX = x; bestY = y; found = true; }
                    }
                }
                return found;
            }

            if (wantPlace && def.createTile >= 0)
            {
                ushort tileId = (ushort)def.createTile;
                if (tileId == TileID.ClosedDoor)
                {
                    for (int y = minY; y <= maxY; y++)
                    {
                        for (int x = minX; x <= maxX; x++)
                        {
                            if (!TryResolveDoorPlacement(x, y, out int doorStartY)) continue;
                            float score = Vector2.SqrMagnitude(new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(doorStartY + 1)) - (Vector2)wp);
                            if (score < bestScore) { bestScore = score; bestX = x; bestY = doorStartY + 1; found = true; }
                        }
                    }
                    return found;
                }

                if (TileRules.GetMultiTileSize(tileId, out _, out _, out _, out _))
                    return false;

                bool isTorch = tileId == TileID.Torches;
                bool isSolid = TileRules.IsSolidForFraming(tileId) && tileId != TileID.Platforms;
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        bool canReplace = _world.IsActive(x, y) && TileRules.IsCuttablePlant(_world.GetTileType(x, y));
                        if (_world.IsActive(x, y) && !canReplace) continue;
                        if (isTorch && !TileRules.IsWaterSafeTorchStyle(def.placeStyle) && _world.Liquid[_world.Index(x, y)] >= 32) continue;
                        if (isTorch ? !HasTorchAnchor(x, y) : (tileId == TileID.MinecartTrack ? !HasMinecartTrackAnchor(x, y) : !HasAnchorNeighbor(x, y))) continue;
                        if (isSolid && OverlapsPlayer(x, y)) continue;
                        if (isTorch && HasNearbyTorch(x, y, 5)) continue;

                        float score = Vector2.SqrMagnitude(new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y)) - (Vector2)wp);
                        if (score < bestScore) { bestScore = score; bestX = x; bestY = y; found = true; }
                    }
                }
                return found;
            }

            if (wantPlace && def.createWall > 0)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        if (_world.GetWallType(x, y) == def.createWall || !HasAnchorNeighbor(x, y)) continue;
                        float score = Vector2.SqrMagnitude(new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y)) - (Vector2)wp);
                        if (score < bestScore) { bestScore = score; bestX = x; bestY = y; found = true; }
                    }
                }
                return found;
            }

            return false;
        }

        private static float ScoreAlongRay(int tx, int ty, Vector2 origin, Vector3 wp, Vector2 dir)
        {
            Vector2 center = new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty));
            Vector2 rel = center - origin;
            float proj = Vector2.Dot(rel, dir);
            if (proj < -0.25f) return 1e6f;
            float perp = Mathf.Abs(rel.x * dir.y - rel.y * dir.x);
            float mouseDist = Vector2.Distance(center, wp);
            return perp * 1.8f + proj * 0.45f + mouseDist * 0.35f;
        }

        private static bool IsOreTile(ushort t)
        {
            return t == TileID.Copper || t == TileID.Iron || t == TileID.Silver || t == TileID.Gold ||
                   t == TileID.Demonite || t == TileID.Crimtane || t == TileID.Meteorite;
        }

        private bool HasTorchAnchor(int tx, int ty)
        {
            return _world.GetWallType(tx, ty) > 0 ||
                   TileRules.IsSolid(_world, tx, ty + 1) ||
                   TileRules.IsSolid(_world, tx - 1, ty) ||
                   TileRules.IsSolid(_world, tx + 1, ty);
        }

        private bool HasNearbyTorch(int tx, int ty, int radius)
        {
            int x0 = Mathf.Max(0, tx - radius);
            int x1 = Mathf.Min(_world.Width - 1, tx + radius);
            int y0 = Mathf.Max(0, ty - radius);
            int y1 = Mathf.Min(_world.Height - 1, ty + radius);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (_world.IsActive(x, y) && _world.GetTileType(x, y) == TileID.Torches)
                        return true;
            return false;
        }

        public void PerformActionAt(int tx, int ty)
        {
            if (!_world.InBounds(tx, ty)) return;
            var def = _inventory.GetActiveUseItemDef();
            if (def == null) return;

            float dx = WorldMap.TileToWorldX(tx) - _player.Center.x;
            if (Mathf.Abs(dx) > 0.25f)
                _player.SetFacing(dx > 0f ? 1 : -1);

            float useSec = GetItemSeconds(def.useTime > 0 ? def.useTime : def.useAnimation, 0.25f);
            float animSec = GetItemSeconds(def.useAnimation > 0 ? def.useAnimation : def.useTime, useSec);
            _useCooldown = useSec;
            if (!_player.IsSwinging)
            {
                _hitEnemiesThisSwing.Clear();
                Vector2 targetWorld = new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty));
                _player.TriggerSwing(animSec, def.useStyle, ComputeAimAngleDeg(targetWorld));
            }

            if (TryUseWiringTool(def, tx, ty))
                return;

            bool wantPlace = touchModeOverride == InteractionToolMode.Place ||
                             (touchModeOverride == InteractionToolMode.Auto && (def.createTile >= 0 || def.createWall > 0) && def.pick <= 0 && def.axe <= 0 && def.hammer <= 0);

            if (wantPlace)
            {
                TryPlace(def, tx, ty);
                return;
            }

            if (def.pick > 0 || def.axe > 0)
            {
                TryMineTile(def, tx, ty);
            }
            else if (def.hammer > 0)
            {
                if (_world.IsActive(tx, ty))
                {
                    ushort ht = _world.GetTileType(tx, ty);
                    if (TileRules.IsHammerTile(ht))
                        TryMineTile(def, tx, ty);
                    else if (ht == TileID.MinecartTrack)
                    {
                        if (MinecartSystem.PoundTrack(_world, tx, ty))
                        {
                            _worldCtrl.NotifyLightingChangedAround(tx, ty);
                            SoundManager.PlayDig(true);
                            DustManager.SpawnTileDust(tx, ty, ht, 4);
                        }
                    }
                    else if (TileRules.IsSolid(_world, tx, ty))
                    {
                        _world.CycleTileShape(tx, ty);
                        SoundManager.PlayDig(true);
                        DustManager.SpawnTileDust(tx, ty, ht, 4);
                    }
                    else
                        TryMineWall(def, tx, ty);
                }
                else
                {
                    TryMineWall(def, tx, ty);
                }
            }
        }

        private void TryMineTile(ItemDefinition tool, int tx, int ty)
        {
            if (!TileRules.CanKillTile(_world, tx, ty)) return;
            ushort type = _world.GetTileType(tx, ty);

            // Data-driven tool requirement (Tiles.json axe / hammer / pick)
            bool isTree = TileRules.IsAxeTile(type);
            bool isHammerTarget = TileRules.IsHammerTile(type);
            int power = isHammerTarget ? tool.hammer : (isTree ? tool.axe * 5 : tool.pick);
            if (power < TileRules.GetRequiredPickPower(type) || power <= 0)
                return;

            // Apply Mining Armor set speed bonus
            if (_player != null)
                _useCooldown /= Mathf.Max(1f, _player.GetMiningSpeedMultiplier());

            int maxDamage = TileRules.GetTileMaxDamage(type);
            int totalDamage = AddHitTileDamage(tx, ty, power, maxDamage);
            bool metallic = type == TileID.Stone || type == TileID.Iron || type == TileID.Copper || type == TileID.Silver || type == TileID.Gold || type == TileID.Containers || type == TileID.Anvils || type == TileID.Furnaces;
            SoundManager.PlayDig(metallic);
            DustManager.SpawnTileDust(tx, ty, type, totalDamage >= maxDamage ? 10 : 4);
            if (totalDamage < maxDamage)
                return;

            ClearHitTileAt(tx, ty);
            KillTileInternal(tx, ty, isTree, type);
            _worldCtrl.NotifyLightingChangedAround(tx, ty);
        }

        private void KillTileInternal(int tx, int ty, bool isTree, ushort type)
        {
            if (isTree)
            {
                FellTreeFrom(tx, ty, type);
                return;
            }

            if (TileRules.GetMultiTileSize(type, out int mw, out int mh, out _, out _) ||
                (type == TileID.SmallPiles && _world.FrameY[_world.Index(tx, ty)] >= 18))
            {
                if (type == TileID.SmallPiles) { mw = 2; mh = 1; }
                int idx = _world.Index(tx, ty);
                int dx = (_world.FrameX[idx] / 18) % mw;
                int dy = (_world.FrameY[idx] / 18) % mh;
                int startX = tx - dx;
                int startY = ty - dy;
                for (int iy = 0; iy < mh; iy++)
                {
                    for (int ix = 0; ix < mw; ix++)
                    {
                        int gx = startX + ix;
                        int gy = startY + iy;
                        if (_world.InBounds(gx, gy) && _world.IsActive(gx, gy) && _world.GetTileType(gx, gy) == type)
                        {
                            _world.ClearTile(gx, gy);
                            TileFraming.FrameNeighborhood(_world, gx, gy);
                        }
                    }
                }
                int mDropId = TileRules.GetDropItemForTile(type);
                if (type == TileID.Containers || type == TileID.Containers2)
                    _world.RemoveChest(startX, startY);
                if (type == TileID.Pots)
                {
                    Vector2 pos = new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty));
                    int roll = Random.Range(0, 4);
                    if (roll == 0) _worldCtrl.SpawnDrop(ItemID.Torch, Random.Range(3, 8), pos);
                    else if (roll == 1) _worldCtrl.SpawnDrop(ItemID.WoodenArrow, Random.Range(6, 15), pos);
                    else if (roll == 2) _worldCtrl.SpawnDrop(ItemID.LesserHealingPotion, 1, pos);
                    else _worldCtrl.SpawnDrop(ItemID.SilverCoin, Random.Range(1, 4), pos);
                }
                else if (mDropId > 0 && type != TileID.LargePiles && type != TileID.LargePiles2 && type != TileID.SmallPiles)
                {
                    _worldCtrl.SpawnDrop(mDropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
                }
                return;
            }

            // Vanilla WorldGen.KillTile: grass turns to dirt/mud on first break before clearing
            if (type == TileID.Grass || type == TileID.CorruptGrass || type == TileID.CrimsonGrass || type == TileID.HallowedGrass)
            {
                _world.SetTile(tx, ty, TileID.Dirt, active: true);
                TileFraming.FrameNeighborhood(_world, tx, ty);
                CheckTileSurvivalCascade(tx, ty);
                return;
            }
            if (type == TileID.JungleGrass || type == TileID.MushroomGrass)
            {
                _world.SetTile(tx, ty, TileID.Mud, active: true);
                TileFraming.FrameNeighborhood(_world, tx, ty);
                CheckTileSurvivalCascade(tx, ty);
                return;
            }

            _world.ClearTile(tx, ty);
            TileFraming.FrameNeighborhood(_world, tx, ty);

            int dropId = TileRules.GetDropItemForTile(type);
            if (dropId > 0)
                _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));

            CheckTileSurvivalCascade(tx, ty);
        }

        private void CheckTileSurvivalCascade(int tx, int ty)
        {
            // Check prop directly above (plants, saplings, bottles, etc.)
            if (_world.InBounds(tx, ty - 1) && _world.IsActive(tx, ty - 1))
            {
                ushort above = _world.GetTileType(tx, ty - 1);
                if (TileRules.IsGroundAnchoredProp(above) && !TileRules.IsSolid(_world, tx, ty))
                {
                    _world.ClearTile(tx, ty - 1);
                    TileFraming.FrameNeighborhood(_world, tx, ty - 1);
                    int dropId = TileRules.GetDropItemForTile(above);
                    if (dropId > 0)
                        _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty - 1)));
                }
            }

            // Check adjacent torches that may have lost their wall/block anchor
            CheckTorchAnchor(tx, ty - 1);
            CheckTorchAnchor(tx - 1, ty);
            CheckTorchAnchor(tx + 1, ty);
        }

        private void CheckTorchAnchor(int tx, int ty)
        {
            if (!_world.InBounds(tx, ty) || !_world.IsActive(tx, ty)) return;
            if (_world.GetTileType(tx, ty) != TileID.Torches) return;
            if (_world.GetWallType(tx, ty) > 0) return;

            bool anchored =
                TileRules.IsSolid(_world, tx, ty + 1) ||
                TileRules.IsSolid(_world, tx - 1, ty) ||
                TileRules.IsSolid(_world, tx + 1, ty);
            if (!anchored)
            {
                _world.ClearTile(tx, ty);
                TileFraming.FrameNeighborhood(_world, tx, ty);
                _worldCtrl.SpawnDrop(ItemID.Torch, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
            }
        }

        private int AddHitTileDamage(int tx, int ty, int power, int maxDamage)
        {
            for (int i = 0; i < _hitTiles.Count; i++)
            {
                if (_hitTiles[i].X == tx && _hitTiles[i].Y == ty)
                {
                    var e = _hitTiles[i];
                    e.Damage += power;
                    e.Ttl = 1.5f;
                    UpdateCrackVisual(ref e, maxDamage);
                    _hitTiles[i] = e;
                    return e.Damage;
                }
            }

            var created = new HitTileEntry
            {
                X = tx,
                Y = ty,
                Damage = power,
                Ttl = 1.5f,
                Variant = Random.Range(0, 6),
                Overlay = null
            };
            if (created.Damage < maxDamage)
                UpdateCrackVisual(ref created, maxDamage);
            _hitTiles.Add(created);
            return created.Damage;
        }

        private void ClearHitTileAt(int tx, int ty)
        {
            for (int i = _hitTiles.Count - 1; i >= 0; i--)
            {
                if (_hitTiles[i].X == tx && _hitTiles[i].Y == ty)
                {
                    RecycleCrackOverlay(_hitTiles[i].Overlay);
                    _hitTiles.RemoveAt(i);
                }
            }
        }

        private void PruneHitTiles(float dt)
        {
            for (int i = _hitTiles.Count - 1; i >= 0; i--)
            {
                var e = _hitTiles[i];
                e.Ttl -= dt;
                if (e.Ttl <= 0f || !_world.IsActive(e.X, e.Y))
                {
                    RecycleCrackOverlay(e.Overlay);
                    _hitTiles.RemoveAt(i);
                }
                else
                {
                    _hitTiles[i] = e;
                }
            }
        }

        private void ClearAllHitTiles()
        {
            for (int i = 0; i < _hitTiles.Count; i++)
                RecycleCrackOverlay(_hitTiles[i].Overlay);
            _hitTiles.Clear();
        }

        private void EnsureCrackSprites()
        {
            if (_crackSprites != null || _catalog == null) return;
            Texture2D tex = _catalog.GetPlayerTexture("TileCracks");
            if (tex == null) return;

            _crackSprites = new Sprite[6, 4];
            for (int col = 0; col < 6; col++)
            {
                for (int row = 0; row < 4; row++)
                {
                    int px = col * 18;
                    int pyFromBot = tex.height - row * 18 - 16;
                    if (px + 16 <= tex.width && pyFromBot >= 0)
                        _crackSprites[col, row] = Sprite.Create(tex, new Rect(px, pyFromBot, 16, 16), new Vector2(0.5f, 0.5f), 16f);
                }
            }
        }

        private void UpdateCrackVisual(ref HitTileEntry entry, int maxDamage)
        {
            if (_crackSprites == null) return;
            float ratio = Mathf.Clamp01(entry.Damage / (float)Mathf.Max(1, maxDamage));
            int stage = Mathf.Clamp((int)(ratio * 4f), 0, 3);
            if (entry.Overlay == null)
            {
                if (_crackRoot == null)
                {
                    var rootGo = new GameObject("TileCrackOverlays");
                    if (_worldCtrl != null)
                        rootGo.transform.SetParent(_worldCtrl.transform, false);
                    _crackRoot = rootGo.transform;
                }
                entry.Overlay = _crackPool.Count > 0 ? _crackPool.Pop() : CreateCrackRenderer();
                entry.Overlay.transform.position = new Vector3(WorldMap.TileToWorldX(entry.X), WorldMap.TileToWorldY(entry.Y), -0.04f);
                entry.Overlay.gameObject.SetActive(true);
            }
            entry.Overlay.sprite = _crackSprites[entry.Variant % 6, stage];
        }

        private SpriteRenderer CreateCrackRenderer()
        {
            var go = new GameObject("CrackOverlay");
            go.transform.SetParent(_crackRoot, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 3;
            return sr;
        }

        private void RecycleCrackOverlay(SpriteRenderer sr)
        {
            if (sr == null) return;
            sr.gameObject.SetActive(false);
            _crackPool.Push(sr);
        }

        private void FellTreeFrom(int tx, int ty, ushort treeType)
        {
            int dropId = TileRules.GetDropItemForTile(treeType);
            for (int y = ty; y >= 0; y--)
            {
                if (!_world.IsActive(tx, y) || _world.GetTileType(tx, y) != treeType)
                    break;

                bool isCanopySentinel = _world.FrameY[_world.Index(tx, y)] >= 198;
                _world.ClearTile(tx, y);
                TileFraming.FrameNeighborhood(_world, tx, y);

                if (dropId > 0 && !isCanopySentinel)
                    _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(y)));
                else if (isCanopySentinel && Random.value < 0.25f)
                    _worldCtrl.SpawnDrop(ItemID.Acorn, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(y)));

                // Clear attached side branches on (tx - 1, y) and (tx + 1, y)
                ClearTreeBranchIfAttached(tx - 1, y, treeType);
                ClearTreeBranchIfAttached(tx + 1, y, treeType);
            }

            // 1:1 vanilla CheckTree stump-top framing: if chopped mid-trunk, switch the remaining top stump tile to rounded top (FrameX=110)
            int stumpY = ty + 1;
            if (stumpY < _world.Height && _world.IsActive(tx, stumpY) && _world.GetTileType(tx, stumpY) == treeType)
            {
                int idx = _world.Index(tx, stumpY);
                short currentFy = _world.FrameY[idx];
                int variant = currentFy >= 0 ? (currentFy % 66) : ((Mathf.Abs(tx * 7 + stumpY * 13) % 3) * 22);
                if (variant != 0 && variant != 22 && variant != 44)
                    variant = 22;
                _world.FrameX[idx] = 110;
                _world.FrameY[idx] = (short)variant;
                _world.MarkTileAndNeighborsDirty(tx, stumpY);
            }
        }

        private void ClearTreeBranchIfAttached(int bx, int by, ushort treeType)
        {
            if (!_world.InBounds(bx, by) || !_world.IsActive(bx, by) || _world.GetTileType(bx, by) != treeType)
                return;

            // Leafy branches / canopy sentinels (fy >= 198) are never standalone tree trunks
            if (_world.FrameY[_world.Index(bx, by)] >= 198 || !IsSeparateTreeTrunk(bx, by, treeType))
            {
                _world.ClearTile(bx, by);
                TileFraming.FrameNeighborhood(_world, bx, by);
            }
        }

        private bool IsSeparateTreeTrunk(int x, int y, ushort treeType)
        {
            int top = y;
            while (top - 1 >= 0 && _world.IsActive(x, top - 1) && _world.GetTileType(x, top - 1) == treeType && _world.FrameY[_world.Index(x, top - 1)] < 198)
                top--;

            int bot = y;
            while (bot + 1 < _world.Height && _world.IsActive(x, bot + 1) && _world.GetTileType(x, bot + 1) == treeType)
                bot++;

            int height = bot - top + 1;
            return height >= 3 && TileRules.IsSolid(_world, x, bot + 1);
        }

        private void TryMineWall(ItemDefinition tool, int tx, int ty)
        {
            ushort wall = _world.GetWallType(tx, ty);
            if (wall == 0 || tool.hammer <= 0) return;
            if (!HasOpenWallEdge(tx, ty)) return;

            _world.SetWall(tx, ty, 0);
            TileFraming.FrameNeighborhood(_world, tx, ty);

            int dropId = TileRules.GetDropItemForWall(wall);
            if (dropId > 0)
                _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
        }

        private bool HasOpenWallEdge(int tx, int ty)
        {
            return IsWallEmptyOrOut(tx - 1, ty) ||
                   IsWallEmptyOrOut(tx + 1, ty) ||
                   IsWallEmptyOrOut(tx, ty - 1) ||
                   IsWallEmptyOrOut(tx, ty + 1);
        }

        private bool IsWallEmptyOrOut(int tx, int ty) => !_world.InBounds(tx, ty) || _world.GetWallType(tx, ty) == 0;

        private bool TryResolveMultiTilePlacement(ushort tileId, int mw, int mh, int ox, int oy, int tx, int ty, out int startX, out int startY)
        {
            startX = tx - ox;
            if (tileId == TileID.ClosedDoor)
                return TryResolveDoorPlacement(tx, ty, out startY);

            if (TileRules.IsSolid(_world, tx, ty) || TileRules.IsSolidTop(_world, tx, ty))
            {
                startY = ty - mh;
                if (CanPlaceMultiTileAt(startX, startY, mw, mh)) return true;
            }

            int baseStartY = ty - oy;
            int[] offsets = { 0, -1, 1 };
            for (int i = 0; i < offsets.Length; i++)
            {
                startY = baseStartY + offsets[i];
                if (CanPlaceMultiTileAt(startX, startY, mw, mh))
                    return true;
            }
            startY = baseStartY;
            return false;
        }

        private bool TryResolveDoorPlacement(int tx, int ty, out int startY)
        {
            int[] candStarts = { ty - 1, ty - 2, ty, ty - 3 };
            int fallbackStart = -1;
            for (int i = 0; i < candStarts.Length; i++)
            {
                int sy = candStarts[i];
                if (!CanPlaceMultiTileAt(tx, sy, 1, 3)) continue;
                bool hasTopFrame = _world.InBounds(tx, sy - 1) && TileRules.IsSolid(_world, tx, sy - 1);
                if (hasTopFrame)
                {
                    startY = sy;
                    return true;
                }
                if (fallbackStart < 0)
                    fallbackStart = sy;
            }
            startY = fallbackStart;
            return fallbackStart >= 0;
        }

        private bool CanPlaceMultiTileAt(int startX, int startY, int mw, int mh)
        {
            for (int iy = 0; iy < mh; iy++)
            {
                for (int ix = 0; ix < mw; ix++)
                {
                    int gx = startX + ix;
                    int gy = startY + iy;
                    if (!_world.InBounds(gx, gy)) return false;
                    if (_world.IsActive(gx, gy) && !TileRules.IsCuttablePlant(_world.GetTileType(gx, gy)))
                        return false;
                }
            }

            int groundY = startY + mh;
            for (int ix = 0; ix < mw; ix++)
            {
                int gx = startX + ix;
                if (!_world.InBounds(gx, groundY) || (!TileRules.IsSolid(_world, gx, groundY) && !TileRules.IsSolidTop(_world, gx, groundY)))
                    return false;
            }
            return true;
        }

        private void TryPlace(ItemDefinition item, int tx, int ty)
        {
            if (item.createTile >= 0)
            {
                ushort tileId = (ushort)item.createTile;
                if (TileRules.GetMultiTileSize(tileId, out int mw, out int mh, out int ox, out int oy))
                {
                    if (!TryResolveMultiTilePlacement(tileId, mw, mh, ox, oy, tx, ty, out int startX, out int startY))
                        return;
                    if (!_inventory.ConsumeSelected(1)) return;

                    for (int iy = 0; iy < mh; iy++)
                    {
                        for (int ix = 0; ix < mw; ix++)
                        {
                            int gx = startX + ix;
                            int gy = startY + iy;
                            short fx = (short)(item.placeStyle * (mw * 18) + ix * 18);
                            short fy = (short)(iy * 18);
                            _world.SetTile(gx, gy, tileId, active: true, frameX: fx, frameY: fy);
                            _world.MarkTileAndNeighborsDirty(gx, gy);
                        }
                    }
                    if (tileId == TileID.Containers || tileId == TileID.Containers2)
                        _world.GetOrCreateChest(startX, startY);
                    _worldCtrl.NotifyLightingChangedAround(tx, ty);
                    return;
                }

                bool canReplacePlant = _world.IsActive(tx, ty) && TileRules.IsCuttablePlant(_world.GetTileType(tx, ty));
                if (_world.IsActive(tx, ty) && !canReplacePlant) return;
                if (tileId == TileID.Torches && !TileRules.IsWaterSafeTorchStyle(item.placeStyle) && _world.Liquid[_world.Index(tx, ty)] >= 32)
                    return;
                if (tileId == TileID.MinecartTrack ? !HasMinecartTrackAnchor(tx, ty) : !HasAnchorNeighbor(tx, ty)) return;

                // Prevent placing solid block right inside player hitbox
                if (!TileRules.IsSolid(_world, tx, ty) && TileRules.IsSolidForFraming(tileId) && tileId != TileID.Platforms && OverlapsPlayer(tx, ty))
                    return;

                if (!_inventory.ConsumeSelected(1)) return;

                short initFx = tileId == TileID.Platforms ? (short)0 : (short)(item.placeStyle * 18);
                short initFy = tileId == TileID.Platforms ? (short)(item.placeStyle * 18) : (short)0;
                _world.SetTile(tx, ty, tileId, active: true, frameX: initFx, frameY: initFy);
                TileFraming.FrameNeighborhood(_world, tx, ty);
                _worldCtrl.NotifyLightingChangedAround(tx, ty);
            }
            else if (item.createWall > 0)
            {
                if (_world.GetWallType(tx, ty) == item.createWall) return;
                if (!HasAnchorNeighbor(tx, ty)) return;
                if (!_inventory.ConsumeSelected(1)) return;

                _world.SetWall(tx, ty, (ushort)item.createWall);
                TileFraming.FrameNeighborhood(_world, tx, ty);
                _worldCtrl.NotifyLightingChangedAround(tx, ty);
            }
        }

        private bool TryInteractTownNpc(bool pointerValid, Vector3 screen)
        {
            if (TownNpcEntity.ActiveTownNpcs.Count == 0) return false;
            Vector2 pc = _player.Center;
            Vector3 wp = pointerValid
                ? _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z))
                : Vector3.zero;

            for (int i = 0; i < TownNpcEntity.ActiveTownNpcs.Count; i++)
            {
                var npc = TownNpcEntity.ActiveTownNpcs[i];
                if (npc == null) continue;
                float distToPlayer = Vector2.Distance(npc.Center, pc);
                if (distToPlayer > 5.5f) continue;

                if (pointerValid)
                {
                    if (Mathf.Abs(wp.x - npc.Center.x) <= 1.2f && Mathf.Abs(wp.y - npc.Center.y) <= 1.8f)
                    {
                        TownNpcInteracted?.Invoke(npc);
                        return true;
                    }
                }
                else
                {
                    TownNpcInteracted?.Invoke(npc);
                    return true;
                }
            }
            return false;
        }

        private bool TryInteractNearby()
        {
            Vector2 pc = _player.Center;
            int ptx = WorldMap.WorldToTileX(pc.x);
            int pty = WorldMap.WorldToTileY(pc.y);

            int bestX = -1, bestY = -1;
            float bestDist = float.MaxValue;
            int minX = Mathf.Max(0, ptx - 2);
            int maxX = Mathf.Min(_world.Width - 1, ptx + 2);
            int minY = Mathf.Max(0, pty - 2);
            int maxY = Mathf.Min(_world.Height - 1, pty + 2);

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (!_world.IsActive(x, y)) continue;
                    ushort t = _world.GetTileType(x, y);
                    if (t != TileID.ClosedDoor && t != TileID.OpenDoor &&
                        t != TileID.Containers && t != TileID.Containers2 &&
                        t != TileID.Switches && t != TileID.Lever &&
                        t != TileID.Timers && t != TileID.TeleportationPylon &&
                        t != TileID.MinecartTrack)
                        continue;

                    float d = Vector2.SqrMagnitude(new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y)) - pc);
                    if (d < bestDist) { bestDist = d; bestX = x; bestY = y; }
                }
            }

            if (bestX < 0) return false;
            return TryOpenChest(bestX, bestY) || TryToggleDoor(bestX, bestY) || TryTriggerWireOrPylon(bestX, bestY) || TryInteractMinecartTrack(bestX, bestY);
        }

        private bool TryInteractMinecartTrack(int tx, int ty)
        {
            if (_player == null || !MinecartSystem.IsTrack(_world, tx, ty))
                return false;
            if (_player.IsInMinecart)
            {
                _player.DismountMinecart();
                return true;
            }
            return _player.TryMountMinecartAt(tx, ty);
        }

        private bool TryUseWiringTool(ItemDefinition def, int tx, int ty)
        {
            if (def == null || !_world.InBounds(tx, ty)) return false;
            int wireColor = 0;
            if (def.id == ItemID.Wrench || def.id == ItemID.MulticolorWrench || def.id == ItemID.WireKite) wireColor = 1;
            else if (def.id == ItemID.BlueWrench) wireColor = 2;
            else if (def.id == ItemID.GreenWrench) wireColor = 3;
            else if (def.id == ItemID.YellowWrench) wireColor = 4;

            if (wireColor > 0)
            {
                if (!_world.HasWire(tx, ty, wireColor) && _inventory.ConsumeItem(ItemID.Wire, 1))
                {
                    _world.SetWire(tx, ty, wireColor, true);
                    SoundManager.PlayDig(true);
                    return true;
                }
                return false;
            }
            if (def.id == ItemID.WireCutter)
            {
                for (int c = 1; c <= 4; c++)
                {
                    if (_world.HasWire(tx, ty, c))
                    {
                        _world.SetWire(tx, ty, c, false);
                        _worldCtrl.SpawnDrop(ItemID.Wire, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
                        SoundManager.PlayDig(true);
                        return true;
                    }
                }
                if (_world.HasActuator(tx, ty))
                {
                    _world.SetActuator(tx, ty, false);
                    _worldCtrl.SpawnDrop(ItemID.Actuator, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
                    SoundManager.PlayDig(true);
                    return true;
                }
                return false;
            }
            if (def.id == ItemID.Actuator)
            {
                if (_world.IsActive(tx, ty) && TileRules.IsSolidForFraming(_world.GetTileType(tx, ty)) && !_world.HasActuator(tx, ty))
                {
                    _world.SetActuator(tx, ty, true);
                    _inventory.ConsumeSelected(1);
                    SoundManager.PlayDig(true);
                    return true;
                }
                return false;
            }
            return false;
        }

        private bool TryTriggerWireOrPylon(int tx, int ty)
        {
            if (!_world.InBounds(tx, ty) || !_world.IsActive(tx, ty)) return false;
            ushort t = _world.GetTileType(tx, ty);
            if (t == TileID.Switches || t == TileID.Lever || t == TileID.Timers)
            {
                WiringSystem.HitSwitch(_world, tx, ty, _player, _worldCtrl.NotifyLightingChangedAround);
                return true;
            }
            if (t == TileID.TeleportationPylon)
            {
                if (Time.unscaledTime - _lastPylonTeleportTime < 0.45f) return true;
                if ((EnemyEntity.ActiveBoss != null && EnemyEntity.ActiveBoss.IsAlive) ||
                    (WorldEventManager.Instance != null && WorldEventManager.Instance.IsGoblinArmy))
                {
                    ActionToast?.Invoke(VanillaLocalization.GetPylonCannotUseDanger());
                    return true;
                }
                var pylons = WiringSystem.FindPylons(_world);
                if (pylons.Count < 2)
                {
                    ActionToast?.Invoke("需要至少两座晶塔才可互相传送");
                    return true;
                }
                int curIdx = -1;
                float best = float.MaxValue;
                for (int i = 0; i < pylons.Count; i++)
                {
                    float d = Vector2.SqrMagnitude(new Vector2(pylons[i].x - tx, pylons[i].y - ty));
                    if (d < best) { best = d; curIdx = i; }
                }
                int nextIdx = (curIdx + 1) % pylons.Count;
                var dst = pylons[nextIdx];
                _lastPylonTeleportTime = Time.unscaledTime;
                _player.transform.position = new Vector3(dst.x + 1.5f, -(dst.y + 3) + 0.1f, -0.1f);
                DustManager.SpawnColorBurst(_player.Center, new Color(0.45f, 0.9f, 1f), 14);
                SoundManager.Play("Item_6", 0.7f, 0.04f);
                return true;
            }
            return false;
        }

        private bool TryOpenChest(int tx, int ty)
        {
            if (!_world.InBounds(tx, ty) || !_world.IsActive(tx, ty)) return false;
            ushort type = _world.GetTileType(tx, ty);
            if (type != TileID.Containers && type != TileID.Containers2) return false;

            int idx = _world.Index(tx, ty);
            int dx = (_world.FrameX[idx] / 18) % 2;
            int dy = (_world.FrameY[idx] / 18) % 2;
            var chest = _world.GetOrCreateChest(tx - dx, ty - dy);
            SoundManager.PlayMenu(true);
            ChestOpened?.Invoke(chest);
            return true;
        }

        private bool TryToggleDoor(int tx, int ty)
        {
            if (!_world.InBounds(tx, ty) || !_world.IsActive(tx, ty)) return false;
            ushort type = _world.GetTileType(tx, ty);
            if (type != TileID.ClosedDoor && type != TileID.OpenDoor) return false;

            int idx = _world.Index(tx, ty);
            int dy = (_world.FrameY[idx] / 18) % 3;
            int style = _world.FrameY[idx] / 54;
            int topY = ty - dy;
            if (!_world.InBounds(tx, topY) || !_world.InBounds(tx, topY + 2)) return false;

            if (type == TileID.ClosedDoor)
            {
                int dir = _player.Center.x < tx + 0.5f ? 1 : -1;
                int swingX = tx + dir;
                if (!_world.InBounds(swingX, topY) || !_world.InBounds(swingX, topY + 2)) return false;
                for (int r = 0; r < 3; r++)
                {
                    if (_world.IsActive(swingX, topY + r) && !TileRules.IsCuttablePlant(_world.GetTileType(swingX, topY + r)))
                        return false;
                }

                int leftX = dir > 0 ? tx : swingX;
                short baseFx = (short)(dir > 0 ? 0 : 36);
                for (int r = 0; r < 3; r++)
                {
                    short fy = (short)(style * 54 + r * 18);
                    _world.SetTile(leftX, topY + r, TileID.OpenDoor, active: true, frameX: baseFx, frameY: fy);
                    _world.SetTile(leftX + 1, topY + r, TileID.OpenDoor, active: true, frameX: (short)(baseFx + 18), frameY: fy);
                    _world.MarkTileAndNeighborsDirty(leftX, topY + r);
                    _world.MarkTileAndNeighborsDirty(leftX + 1, topY + r);
                }
                _worldCtrl.NotifyLightingChangedAround(tx, ty);
                SoundManager.PlayDoor(true);
                return true;
            }
            else
            {
                short fx = _world.FrameX[idx];
                int dx = (fx / 18) % 2;
                int leftX = tx - dx;
                int hingeX = fx < 36 ? leftX : leftX + 1;
                int swingX = fx < 36 ? leftX + 1 : leftX;

                // Do not close door onto the player
                for (int r = 0; r < 3; r++)
                {
                    if (OverlapsPlayer(hingeX, topY + r))
                        return false;
                }

                for (int r = 0; r < 3; r++)
                {
                    short fy = (short)(style * 54 + r * 18);
                    _world.ClearTile(swingX, topY + r);
                    _world.SetTile(hingeX, topY + r, TileID.ClosedDoor, active: true, frameX: 0, frameY: fy);
                    _world.MarkTileAndNeighborsDirty(swingX, topY + r);
                    _world.MarkTileAndNeighborsDirty(hingeX, topY + r);
                }
                _worldCtrl.NotifyLightingChangedAround(hingeX, ty);
                SoundManager.PlayDoor(false);
                return true;
            }
        }

        private bool HasAnchorNeighbor(int tx, int ty)
        {
            return _world.IsActive(tx - 1, ty) || _world.IsActive(tx + 1, ty) ||
                   _world.IsActive(tx, ty - 1) || _world.IsActive(tx, ty + 1) ||
                   _world.GetWallType(tx, ty) > 0 ||
                   _world.GetWallType(tx - 1, ty) > 0 || _world.GetWallType(tx + 1, ty) > 0 ||
                   _world.GetWallType(tx, ty - 1) > 0 || _world.GetWallType(tx, ty + 1) > 0;
        }

        private bool HasMinecartTrackAnchor(int tx, int ty)
        {
            if (HasAnchorNeighbor(tx, ty)) return true;
            return MinecartSystem.IsTrack(_world, tx - 1, ty - 1) ||
                   MinecartSystem.IsTrack(_world, tx + 1, ty - 1) ||
                   MinecartSystem.IsTrack(_world, tx - 1, ty + 1) ||
                   MinecartSystem.IsTrack(_world, tx + 1, ty + 1);
        }

        private bool OverlapsPlayer(int tx, int ty)
        {
            Vector3 p = _player.transform.position;
            float pLeft = p.x - PlayerController2D.HalfWidth + 0.05f;
            float pRight = p.x + PlayerController2D.HalfWidth - 0.05f;
            float pBottom = p.y + 0.05f;
            float pTop = p.y + PlayerController2D.Height - 0.05f;

            float tLeft = tx;
            float tRight = tx + 1f;
            float tBottom = -ty - 1f;
            float tTop = -ty;

            return pLeft < tRight && pRight > tLeft && pBottom < tTop && pTop > tBottom;
        }

        private static float GetItemSeconds(int ticks, float fallbackSec)
        {
            return ticks > 0 ? Mathf.Clamp(ticks / 60f, 0.08f, 1.2f) : fallbackSec;
        }

        private float ComputeAimAngleDeg(Vector2 targetWorld)
        {
            Vector2 delta = targetWorld - _player.Center;
            float localX = Mathf.Max(0.05f, Mathf.Abs(delta.x));
            return Mathf.Atan2(delta.y, localX) * Mathf.Rad2Deg;
        }

        private void BuildCursorIndicator()
        {
            var go = new GameObject("TileCursorBox");
            go.transform.SetParent(transform, false);
            _cursorBox = go.AddComponent<LineRenderer>();
            _cursorBox.loop = true;
            _cursorBox.positionCount = 4;
            _cursorBox.useWorldSpace = true;
            _cursorBox.startWidth = 0.07f;
            _cursorBox.endWidth = 0.07f;
            _cursorBox.material = new Material(Shader.Find("Sprites/Default"));
            _cursorBox.sortingOrder = 25;
        }
    }
}
