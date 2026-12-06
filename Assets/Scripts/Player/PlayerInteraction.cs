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
    public partial class PlayerInteraction : MonoBehaviour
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
        private bool _hitClothierThisSwing;
        private Sprite[,] _crackSprites;
        private readonly RuntimeSpriteCache _crackSpriteCache = new RuntimeSpriteCache();
        private Transform _crackRoot;
        private float _useCooldown;
        private int _burstShotsRemaining;
        private float _burstShotInterval;
        private float _burstShotTimer;
        private int _burstWeaponItemId;
        private byte _burstWeaponPrefix;
        private int _channeledRangedVolleyCount;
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

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
                _isPrimaryPressed = false;
        }

        private void OnDisable()
        {
            _isPrimaryPressed = false;
        }

        private void OnDestroy()
        {
            _crackSpriteCache.Dispose();
            _crackSprites = null;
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

            if (_player != null && (_player.IsDead || _player.IsStoned))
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
                if (IsHoverInRange && (_player.TryInteractFurniture(HoveredTileX, HoveredTileY) ||
                    TryOpenChest(HoveredTileX, HoveredTileY) ||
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
                if (TryUseSummonOrSentryAltFunction(pointerValid, screen))
                    return;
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

            TickBurstRangedShots(Time.deltaTime, pointerValid, screen);

            if (_isPrimaryPressed && !overUI)
            {
                var holdDef = _inventory != null ? _inventory.GetActiveUseItemDef() : null;
                if (holdDef != null && RangedCombatRules.IsChanneledRangedWeapon(holdDef))
                {
                    Vector3 wpAim = (_lockOn != null && _lockOn.Enabled)
                        ? (Vector3)_lockOn.PredictedPosition
                        : (pointerValid
                            ? _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z))
                            : (Vector3)(_player.Center + new Vector2(_player.Facing * 4f, 0f)));
                    if (Mathf.Abs(wpAim.x - _player.Center.x) > 0.1f)
                        _player.SetFacing(wpAim.x > _player.Center.x ? 1 : -1);
                    _player.RequestChannelTool(holdDef.id, ComputeAimAngleDeg(wpAim));
                    EnsureHeldChannelToolProjectile(holdDef, wpAim);
                }
                else if (holdDef != null && (holdDef.pick > 0 || holdDef.axe > 0 || holdDef.hammer > 0 || holdDef.id == ItemID.WireKite))
                {
                    Vector3 wpAim = pointerValid
                        ? _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z))
                        : (Vector3)(_player.Center + new Vector2(_player.Facing * 3f, 0f));
                    float aimDeg = ComputeAimAngleDeg(wpAim);

                    if (holdDef.channel && holdDef.shoot > 0)
                    {
                        // 1:1 Vanilla AI_020 / channel tools (Drills, Chainsaws, Jackhammers, WireKite):
                        // Hide static item sprite, continuously track cursor direction, and keep a single held projectile alive.
                        if (Mathf.Abs(wpAim.x - _player.Center.x) > 0.1f)
                            _player.SetFacing(wpAim.x > _player.Center.x ? 1 : -1);
                        _player.RequestChannelTool(holdDef.id, aimDeg);
                        EnsureHeldChannelToolProjectile(holdDef, wpAim);
                    }
                    else
                    {
                        _player.RequestContinuousToolSwing();
                        bool wrappedCycle = _player.ConsumeSwingWrappedThisFrame();
                        bool startingFresh = !_player.IsSwingingItem(holdDef.id);
                        if (startingFresh || wrappedCycle)
                        {
                            byte toolPrefix = _inventory.GetActiveUseSlot().prefix;
                            int rawAnim = holdDef.useAnimation > 0 ? holdDef.useAnimation : holdDef.useTime;
                            int effAnimTicks = PrefixUtility.GetEffectiveUseTime(rawAnim, toolPrefix);
                            float meleeSpd = Mathf.Max(0.25f, _player.GetMeleeSpeedMultiplier());
                            int animTicks = PlayerAnimationState.ComputeSwingAnimationTicks(effAnimTicks, meleeSpd);
                            float animSec = animTicks / 60f;
                            int toolStyle = holdDef.useStyle > 0 ? holdDef.useStyle : 1;
                            _hitEnemiesThisSwing.Clear();
                            _hitClothierThisSwing = false;
                            // Native ItemCheck_StartActualUse (@ 0x13df8d0) & useTurn: face cursor at swing start unless walking with useTurn
                            float moveX = TerrariaInput.HorizontalAxisRaw();
                            if (startingFresh || !holdDef.useTurn || Mathf.Abs(moveX) <= 0.05f)
                            {
                                if (Mathf.Abs(wpAim.x - _player.Center.x) > 0.25f)
                                    _player.SetFacing(wpAim.x > _player.Center.x ? 1 : -1);
                            }
                            if (startingFresh)
                                _player.TriggerSwing(animSec, toolStyle, aimDeg);
                            SoundManager.PlaySwing();
                        }
                    }
                }
            }
            else
            {
                _channeledRangedVolleyCount = 0;
                _player.ConsumeSwingWrappedThisFrame();
            }

            if (_isPrimaryPressed && !overUI && _useCooldown <= 0f)
            {
                var def = _inventory != null ? _inventory.GetActiveUseItemDef() : null;
                if (def == null)
                    return;

                bool allowContinuousHold = CanItemHoldReuse(def);
                if (_primaryConsumedThisPress && !allowContinuousHold)
                    return;

                if (IsLiquidTool(def.id))
                {
                    if (IsHoverInRange)
                    {
                        _primaryConsumedThisPress = true;
                        PerformActionAt(HoveredTileX, HoveredTileY);
                    }
                    return;
                }

                if (PlayerController2D.IsGrappleItem(def.id))
                {
                    if (_primaryConsumedThisPress)
                        return;
                    Vector3 gWp = pointerValid
                        ? _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z))
                        : (Vector3)(_player.Center + new Vector2(_player.Facing * 6f, 4f));
                    float grappleAnimation = GetItemSeconds(def.useAnimation, 0.22f);
                    _useCooldown = GetItemSeconds(def.useTime, grappleAnimation);
                    _primaryConsumedThisPress = true;
                    _player.TriggerSwing(grappleAnimation, 5, ComputeAimAngleDeg(gWp), true);
                    _player.FireGrapple(gWp, def.id);
                    return;
                }
                if (PlayerController2D.IsFishingPoleOrChumItem(def))
                {
                    if (_primaryConsumedThisPress)
                        return;
                    Vector3 fWp = pointerValid
                        ? _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z))
                        : (Vector3)(_player.Center + new Vector2(_player.Facing * 6f, 2f));
                    if (_player.TryUseFishingPoleOrChum(def, fWp, _worldCtrl, _enemyMgr))
                    {
                        _useCooldown = GetItemSeconds(def.useTime > 0 ? def.useTime : def.useAnimation, 0.25f);
                        _primaryConsumedThisPress = true;
                    }
                    return;
                }
                bool isChanneledTool = def.channel && (def.pick > 0 || def.axe > 0 || def.hammer > 0 || def.id == ItemID.WireKite);
                bool isPetOrMount = def.mountType >= 0 || (def.buffType > 0 && def.damage <= 0 && !def.summon && !def.sentry);
                bool canAttack = def.ammo <= 0 || def.useStyle > 0;
                bool isWeapon = canAttack && !isPetOrMount && !isChanneledTool && (def.useAmmo > 0 || def.shoot > 0 || (def.damage > 0 && def.pick <= 0 && def.axe <= 0 && def.hammer <= 0));
                bool isConsumableOrUtility = !isWeapon && def.pick <= 0 && def.axe <= 0 && def.hammer <= 0 &&
                                             def.createTile < 0 && def.createWall <= 0 &&
                                             (def.healLife > 0 || def.healMana > 0 || def.buffType > 0 || def.mountType >= 0 || IsUtilityUseItem(def));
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

        public void PerformActionAt(int tx, int ty)
        {
            if (!_world.InBounds(tx, ty)) return;
            var def = _inventory.GetActiveUseItemDef();
            if (def == null) return;

            byte prefix = _inventory.GetActiveUseSlot().prefix;
            int rawUse = def.useTime > 0 ? def.useTime : def.useAnimation;
            int rawAnim = def.useAnimation > 0 ? def.useAnimation : def.useTime;
            int effUseTicks = PrefixUtility.GetEffectiveUseTime(rawUse, prefix);
            int effAnimTicks = PrefixUtility.GetEffectiveUseTime(rawAnim, prefix);
            bool isTool = def.pick > 0 || def.axe > 0 || def.hammer > 0;
            float meleeSpd = Mathf.Max(0.25f, _player.GetMeleeSpeedMultiplier());

            // 1:1 Vanilla decoupling of itemAnimation (meleeSpeed) vs toolTime/itemTime (pickSpeed for pick >= 1 only, raw useTime for axes/hammers/drills)
            int hitTicks;
            if (def.channel)
                hitTicks = Mathf.Max(1, effUseTicks);
            else if (def.pick > 0)
                hitTicks = PlayerAnimationState.ComputePickaxeHitTicks(effUseTicks, _player.GetPickSpeedFactor());
            else
                hitTicks = Mathf.Max(1, effUseTicks);

            float useSec = hitTicks / 60f;
            float animSec = PlayerAnimationState.ComputeSwingAnimationTicks(effAnimTicks, meleeSpd) / 60f;
            _useCooldown = useSec;
            int effectiveStyle = def.useStyle > 0 ? def.useStyle : (isTool ? 1 : 0);
            if (!def.channel && !_player.IsSwingingItem(def.id))
            {
                float dx = WorldMap.TileToWorldX(tx) - _player.Center.x;
                if (Mathf.Abs(dx) > 0.25f)
                    _player.SetFacing(dx > 0f ? 1 : -1);
                _hitEnemiesThisSwing.Clear();
                _hitClothierThisSwing = false;
                Vector2 targetWorld = new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty));
                _player.TriggerSwing(animSec, effectiveStyle, ComputeAimAngleDeg(targetWorld));
                if (effectiveStyle == 1)
                    SoundManager.PlaySwing();
            }

            if (TryUseLiquidTool(def.id, tx, ty) || TryUseWiringTool(def, tx, ty))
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
                        TryMineWall(def, tx, ty, effUseTicks);
                }
                else
                {
                    TryMineWall(def, tx, ty, effUseTicks);
                }
            }
        }

        private void EnsureHeldChannelToolProjectile(ItemDefinition def, Vector3 aimWorldPos)
        {
            if (def == null || def.shoot <= 0 || _player == null) return;
            for (int i = ProjectileEntity.ActiveProjectiles.Count - 1; i >= 0; i--)
            {
                var active = ProjectileEntity.ActiveProjectiles[i];
                if (active != null && active.Owner == _player && active.SourceItemId == def.id && active.IsHeldChannelTool)
                {
                    active.TargetWorldPos = aimWorldPos;
                    return;
                }
            }

            byte prefix = _inventory != null ? _inventory.GetActiveUseSlot().prefix : (byte)0;
            int totalDmg = Mathf.Max(1, Mathf.RoundToInt(PrefixUtility.GetEffectiveDamage(def, prefix) * _player.GetDamageMultiplier(isMagic: def.magic)));
            float totalKb = PrefixUtility.GetEffectiveKnockBack(def, prefix) * _player.GetMeleeKnockBackMultiplier();
            int critChance = PrefixUtility.GetEffectiveCrit(def, prefix) + _player.GetBonusCrit(def);
            Vector2 aimDir = ((Vector2)aimWorldPos - _player.Center).normalized;
            if (aimDir.sqrMagnitude < 0.01f) aimDir = new Vector2(_player.Facing, 0f);

            var projGo = new GameObject($"HeldToolProj_{def.shoot}");
            var proj = projGo.AddComponent<ProjectileEntity>();
            proj.SourceItemId = def.id;
            proj.TargetWorldPos = aimWorldPos;
            proj.BonusArmorPenetration = _player.GetArmorPenetration(prefix) - _player.GetArmorPenetration(0);
            Sprite projSp = _enemyMgr != null ? _enemyMgr.GetProjectileSprite(def.shoot) : null;
            if ((projSp == null || def.shoot == 445) && _catalog != null)
            {
                var itemSp = _catalog.GetItemSprite(def.id);
                if (itemSp != null) projSp = itemSp;
            }
            proj.InitializeFromDef(def.shoot, _world, _worldCtrl, _player, projSp, _player.Center + aimDir * 1.1f, aimDir, totalDmg, totalKb, critChance, 0, forceFriendly: true);
        }
    }
}
