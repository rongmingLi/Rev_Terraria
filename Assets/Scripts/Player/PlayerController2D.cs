using System;
using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.SaveIO;
using TerrariaMod.UI;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TerrariaMod.Player
{
    /// <summary>
    /// Terraria-tuned 2D character controller using swept AABB tile collision
    /// (supports 1-tile auto-step, one-way platform drop-through, keyboard + mobile virtual input).
    /// </summary>
    public partial class PlayerController2D : MonoBehaviour
    {
        // Hitbox size in world tile units (20px x 42px @ 16 PPU)
        public const float HalfWidth = 0.625f;
        public const float Height = 2.625f;

        public float moveSpeed = 11.5f;
        public float acceleration = 55f;
        public float jumpVelocity = TerrariaPhysics.PlayerJumpSpeed;
        public float gravity = TerrariaPhysics.PlayerDefaultGravity;
        public float maxFallSpeed = TerrariaPhysics.PlayerMaxFallSpeed;

        private WorldMap _world;
        private InventoryModel _inventory;
        private GameContentCatalog _catalog;
        private PlayerSaveData _saveData;

        private Vector2 _velocity;
        private bool _isGrounded;
        private int _facing = 1;
        private float _dropThroughTimer;
        private readonly PlayerAnimationState _animationState = new PlayerAnimationState();
        private float _swingTimer;
        private int _swingItemId;
        private float _swingDuration = 0.28f;
        private float _immuneTimer;
        private float _regenDelayTimer;
        private float _regenAccum;

        public event Action<string> Died;
        public bool IsSwinging => _swingTimer > 0f;
        public bool IsSwingingItem(int itemId) => IsSwinging && _swingItemId == itemId;
        public float SwingProgress => _swingDuration > 0f ? Mathf.Clamp01(1f - (_swingTimer / _swingDuration)) : 0f;

        // Virtual touch inputs driven by GameHUD on mobile or Touch toggle
        private float _virtualMoveX;
        private bool _virtualJumpHeld;
        private bool _virtualJumpPressed;
        private bool _virtualDownHeld;
        private int _swingUseStyle = 1;
        private float _swingAimAngleDeg;
        private bool _swingIsBow;
        private bool _autoContinueSwingThisFrame;
        private bool _swingJustStarted;
        private bool _swingWrappedThisFrame;
        private int _channelToolItemId;
        private float _channelToolKeepAlive;

        public void RequestContinuousToolSwing() => _autoContinueSwingThisFrame = true;

        public bool ConsumeSwingWrappedThisFrame()
        {
            bool wrapped = _swingWrappedThisFrame;
            _swingWrappedThisFrame = false;
            return wrapped;
        }

        public void RequestChannelTool(int itemId, float aimAngleDeg)
        {
            if (IsSleeping) ExitFurnitureAndRopePose();
            _channelToolItemId = itemId;
            _channelToolKeepAlive = 0.08f;
            _swingAimAngleDeg = aimAngleDeg;
            _swingUseStyle = 5;
            _swingIsBow = false;
        }

        public bool IsChannelingTool(int itemId) =>
            !IsDead && !IsStoned && _channelToolKeepAlive > 0f && (itemId <= 0 || _channelToolItemId == itemId);

        private Transform _visualRoot;
        private Transform _riderRoot;
        private Transform _bobRoot;
        private Transform _frontArmPivot;
        private SpriteRenderer _backHandSr;
        private SpriteRenderer _backSleeveSr;
        private SpriteRenderer _legSkinSr;
        private SpriteRenderer _legsSr;
        private SpriteRenderer _shoesSr;
        private SpriteRenderer _underTorsoSr;
        private SpriteRenderer _torsoSr;
        private SpriteRenderer _headSr;
        private SpriteRenderer _eyeWhiteSr;
        private SpriteRenderer _eyeIrisSr;
        private SpriteRenderer _hairSr;
        private SpriteRenderer _frontArmSkinSr;
        private SpriteRenderer _frontSleeveSr;
        private SpriteRenderer _frontHandSr;
        private SpriteRenderer _frontArmHandSkinSr;
        private SpriteRenderer _heldItemSr;
        private SpriteRenderer _armorHeadSr;
        private SpriteRenderer _armorLegsSr;
        private SpriteRenderer _wingsSr;
        private SpriteRenderer _minecartSr;
        private SpriteRenderer _mountSr;
        private SpriteRenderer _stonedSr;
        private Sprite _stonedSprite;
        private Transform _heldPivot;

        private readonly List<Sprite> _headFrames = new List<Sprite>();
        private readonly List<Sprite> _eyeWhiteFrames = new List<Sprite>();
        private readonly List<Sprite> _eyeIrisFrames = new List<Sprite>();
        private readonly List<Sprite> _legSkinFrames = new List<Sprite>();
        private readonly List<Sprite> _legFrames = new List<Sprite>();
        private readonly List<Sprite> _shoeFrames = new List<Sprite>();
        private readonly List<Sprite> _minecartFrames = new List<Sprite>();
        private readonly Dictionary<int, List<Sprite>> _armorHeadCache = new Dictionary<int, List<Sprite>>();
        private readonly Dictionary<int, List<Sprite>> _armorLegsCache = new Dictionary<int, List<Sprite>>();
        private readonly Dictionary<int, List<Sprite>> _wingsCache = new Dictionary<int, List<Sprite>>();
        private readonly Dictionary<string, List<Sprite>> _mountFrameCache = new Dictionary<string, List<Sprite>>();
        private int _visibleWingSlot;
        private float _mountAnimTime;
        private bool _isWingFlying;
        private bool _isWingGliding;
        private bool _wasStonedLastFrame;
        private int _stonedFrozenBodyRow;
        private int _stonedFrozenLegRow;
        private int _stonedFrozenFrontArmCol = 2;
        private int _stonedFrozenFrontArmRow;
        private int _stonedFrozenBackArmCol = 2;
        private int _stonedFrozenBackArmRow = 2;

        private Sprite[,] _frontArmSkinGrid;
        private Sprite[,] _frontSleeveGrid;
        private Sprite[,] _frontHandGrid;
        private Sprite[,] _handsGrid;
        private Sprite[,] _armHandGrid;
        private Sprite[,] _backHandGrid;
        private Sprite[,] _backSleeveGrid;
        private readonly List<Sprite> _hairFrames = new List<Sprite>();
        private Sprite[,] _bodySkinGrid;
        private Sprite[,] _bodyUnderGrid;
        private Sprite[,] _bodyShirtGrid;
        private SpriteRenderer _bodyShirtSr;
        private SpriteRenderer _backShirtSr;
        private SpriteRenderer _backShoulderUnderSr;
        private SpriteRenderer _backShoulderShirtSr;
        private SpriteRenderer _frontShoulderSkinSr;
        private SpriteRenderer _frontShoulderUnderSr;
        private SpriteRenderer _frontShoulderShirtSr;
        private SpriteRenderer _frontShoulderPatchSr;
        private SpriteRenderer _frontArmPatchSr;

        public bool IsGrounded => _isGrounded;
        public int Facing => _facing;
        public int GravDir { get; private set; } = 1;
        public bool IsDead { get; private set; }
        public bool IsStoned => HasBuff(BuffID.Stoned);
        public float RespawnTimer { get; private set; }
        public string LastDeathMessage { get; private set; } = string.Empty;
        public bool IsWet { get; private set; }
        public bool IsInLava { get; private set; }
        public bool IsInHoney { get; private set; }
        public bool IsSubmerged { get; private set; }
        public const int BreathMax = 200;
        public int Breath { get; private set; } = BreathMax;
        public float PotionDelay { get; private set; }
        public const int MaxBuffs = 22;
        public readonly int[] BuffType = new int[MaxBuffs];
        public readonly float[] BuffTime = new float[MaxBuffs];
        private float _campfireScanTimer;
        public PlayerSaveData SaveData => _saveData;
        public Vector2 Center => new Vector2(transform.position.x, transform.position.y + Height * 0.5f);

        private int _breathTicks;
        private float _lavaCooldown;
        private float _shimmerExitCooldown;
        private float _manaRegenAccum;

        private int _extraJumpCountMax;
        private int _extraJumpsRemaining;
        private bool _hasSprintBoots;
        private bool _hasRocketBoots;
        private bool _hasFlipper;
        private bool _hasDivingHelmet;
        private bool _hasFrogLeg;
        private bool _hasBalloon;
        private bool _hasNoFallDamage;
        private bool _hasGravityGlobe;
        private bool _hasUmbrellaHat;
        private int _extraFallTiles;
        private bool _hasKnockbackShield;
        private bool _hasDashAccessory;
        private bool _hasRegenBand;
        private bool _hasManaRegenBand;
        private bool _hasManaFlower;
        private float _accessoryMeleeSpeedBonus;
        private float _rocketBootFlightTimer;

        // 1:1 vanilla 60 Hz jump-hold window (integer tick counter = Player.jump), gravity inversion & fall-damage tracking
        private int _jumpHoldTicks;
        private float _physicsAccum;
        private float _gravFlipCooldown;
        private float _fallStartTileY;
        private bool _hasFallStart;
        private bool _pendingSpaceDown;
        private bool _pendingUpDown;
        private bool _pendingLeftDown;
        private bool _pendingRightDown;

        private WingDefinition _equippedWing;
        private float _wingFlightTimer;

        private float _dashCooldown;
        private float _dashActiveTimer;
        private float _lastLeftTapTime = -10f;
        private float _lastRightTapTime = -10f;

        public ArmorSetBonusStats ActiveArmorSet { get; private set; }
        public WingDefinition EquippedWing => _equippedWing;
        public bool HasManaFlower => _hasManaFlower;

        private int _prefixDefenseBonus;
        private int _prefixCritBonus;
        private int _prefixManaBonus;
        private float _prefixDamageBonus;
        private float _prefixMoveSpeedBonus;
        private float _prefixMeleeSpeedBonus;
        private float _debuffDotAccum;

        public int ActiveMountId { get; private set; } = -1;
        public MountDefinition ActiveMount => ActiveMountId >= 0 && GameDataRegistry.IsInitialized
            ? GameDataRegistry.Mounts.GetById(ActiveMountId) : null;
        public bool IsMounted => ActiveMountId >= 0 && ActiveMount != null;
        private float _mountFlightTimer;

        private int _grappleState; // 0:Idle, 1:Extending, 2:Latched, 3:Retracting
        private Vector2 _grapplePos;
        private Vector2 _grappleDir;
        private Vector2 _grappleVel;
        private float _grappleMaxRange = 18.75f;
        private float _grapplePullSpeed = 41.25f;
        private float _grappleRetractSpeed = 45f;
        private int _grappleLatchedTileX;
        private int _grappleLatchedTileY;
        private int _grappleProjId = 13;
        private Transform _grappleChainRoot;
        private Sprite _grappleChainSprite;
        private readonly List<SpriteRenderer> _grappleChainLinks = new List<SpriteRenderer>();
        private SpriteRenderer _grappleHookSr;
        public bool IsInShimmer { get; private set; }
        public bool IsInMinecart { get; private set; }
        public bool IsOnTrack { get; private set; }
        public bool IsOnWrongGround { get; private set; }
        private float _minecartExitCooldown;
        private float _minecartJumpTimer;
        private float _minecartWrongGroundTimer;
        private float _minecartSlopeDeg;
        private int _lastPlateX = int.MinValue;
        private int _lastPlateY = int.MinValue;

        public void Initialize(WorldMap world, InventoryModel inventory, GameContentCatalog catalog)
        {
            ClearDeathVisuals();
            _eyeState.Reset();
            if (_inventory != null)
                _inventory.Changed -= RefreshHeldItemSprite;

            _world = world;
            _inventory = inventory;
            _catalog = catalog;
            if (_inventory != null)
                _inventory.Changed += RefreshHeldItemSprite;

            BuildCharacterVisuals();
            RefreshHeldItemSprite();
            TeleportToSpawn();
        }

        private void OnDestroy()
        {
            ClearDeathVisuals();
            if (_inventory != null)
                _inventory.Changed -= RefreshHeldItemSprite;
            _runtimeSprites.Dispose();
        }

        public void SetVirtualMove(float moveX) => _virtualMoveX = Mathf.Clamp(moveX, -1f, 1f);
        public void SetVirtualJump(bool held)
        {
            if (held && !_virtualJumpHeld) _virtualJumpPressed = true;
            _virtualJumpHeld = held;
        }
        public void SetVirtualDown(bool held) => _virtualDownHeld = held;

        public void SetFacing(int dir)
        {
            if (dir != 0)
                _facing = dir > 0 ? 1 : -1;
        }

        public void TriggerSwing(float duration = 0.25f, int useStyle = 1, float aimAngleDeg = 0f, bool isBow = false,
            bool continueCurrent = false)
        {
            if (IsSleeping) ExitFurnitureAndRopePose();
            int itemId = _inventory?.GetActiveUseSlot().itemId ?? 0;
            int style = useStyle > 0 ? useStyle : 1;
            if (!continueCurrent || !IsSwingingItem(itemId) || _swingUseStyle != style)
            {
                _swingDuration = Mathf.Max(TerrariaPhysics.FixedTickDt, duration);
                _swingTimer = _swingDuration;
                _swingItemId = itemId;
                _swingUseStyle = style;
                _swingJustStarted = true;
                _swingWrappedThisFrame = false;
            }
            _swingAimAngleDeg = aimAngleDeg;
            _swingIsBow = isBow;
            RefreshHeldItemSprite();
        }

        public void TeleportToSpawn()
        {
            ExitFurnitureAndRopePose();
            ClearDeathVisuals();
            _eyeState.Reset();
            if (_world == null) return;
            float sx = WorldMap.TileToWorldX(_world.SpawnX);
            // Place feet safely on top of SpawnY tile
            float sy = -_world.SpawnY + 0.1f;
            // Lift out if spawn tile itself happens to be solid
            for (int step = 0; step < 30; step++)
            {
                if (!OverlapsSolid(new Vector2(sx, sy + step)))
                {
                    sy += step;
                    break;
                }
            }
            transform.position = new Vector3(sx, sy, -0.1f);
            _velocity = Vector2.zero;
            _animationState.Reset();
            _jumpHoldTicks = 0;
            GravDir = 1;
            ResetFallStart(sy);
        }

        public void TeleportToTile(int tileX, int groundTileY)
        {
            ExitFurnitureAndRopePose();
            ClearDeathVisuals();
            _eyeState.Reset();
            if (_world == null) return;
            int tx = Mathf.Clamp(tileX, 4, _world.Width - 5);
            int gy = Mathf.Clamp(groundTileY, 6, _world.Height - 5);
            float sx = WorldMap.TileToWorldX(tx);
            float sy = -gy + 0.1f;
            for (int step = 0; step < 12; step++)
            {
                if (!OverlapsSolid(new Vector2(sx, sy + step)))
                {
                    sy += step;
                    break;
                }
            }
            transform.position = new Vector3(sx, sy, -0.1f);
            _velocity = Vector2.zero;
            _animationState.Reset();
            _jumpHoldTicks = 0;
            GravDir = 1;
            ResetFallStart(sy);
        }

        public void BindSaveData(PlayerSaveData save)
        {
            _saveData = save;
            ApplySavedAppearance();
        }

        private void Update()
        {
            if (_world == null) return;

            float dt = Mathf.Min(Time.deltaTime, 0.04f);
            if (IsDead)
            {
                TickDeathVisuals(Time.deltaTime);
                RespawnTimer -= dt;
                if (RespawnTimer <= 0f)
                    CompleteRespawn();
                return;
            }
            if (_immuneTimer > 0f)
                _immuneTimer = Mathf.Max(0f, _immuneTimer - dt);
            if (PotionDelay > 0f)
                PotionDelay = Mathf.Max(0f, PotionDelay - dt);

            int effectiveMaxMana = GetEffectiveMaxMana();
            if (_saveData != null && _saveData.StatMana < effectiveMaxMana)
            {
                float manaRate = (HasBuff(BuffID.ManaRegeneration) ? 14f : 4f) + (_hasManaRegenBand ? 3.5f : 0f);
                _manaRegenAccum += dt * manaRate;
                if (_manaRegenAccum >= 1f)
                {
                    int addM = (int)_manaRegenAccum;
                    _manaRegenAccum -= addM;
                    _saveData.StatMana = Mathf.Min(effectiveMaxMana, _saveData.StatMana + addM);
                }
            }

            // Debuff damage-over-time (OnFire / Poisoned / CursedInferno / OnFire3)
            float dotDps = 0f;
            if (HasBuff(BuffID.OnFire) && !ActiveArmorSet.FireImmune) dotDps += 4f;
            if (HasBuff(BuffID.OnFire3) && !ActiveArmorSet.FireImmune) dotDps += 15f;
            if (HasBuff(BuffID.Poisoned)) dotDps += 2f;
            if (HasBuff(BuffID.CursedInferno)) dotDps += 24f;
            if (!IsInvincible && dotDps > 0f && _saveData != null)
            {
                _debuffDotAccum += dt * dotDps;
                if (_debuffDotAccum >= 1f)
                {
                    int loss = (int)_debuffDotAccum;
                    _debuffDotAccum -= loss;
                    _saveData.StatLife = Mathf.Max(0, _saveData.StatLife - loss);
                    _regenDelayTimer = 3f;
                    if (_saveData.StatLife <= 0)
                    {
                        bool burnActive = (HasBuff(BuffID.OnFire) || HasBuff(BuffID.OnFire3) || HasBuff(BuffID.CursedInferno)) && !ActiveArmorSet.FireImmune;
                        HandleDeath(burnActive ? PlayerDeathReason.ByBurn() : PlayerDeathReason.ByPoison());
                        return;
                    }
                }
            }
            else if (_saveData != null && _saveData.StatLife < _saveData.StatLifeMax && !HasBuff(BuffID.Bleeding))
            {
                if (_regenDelayTimer > 0f)
                {
                    _regenDelayTimer -= dt;
                }
                else
                {
                    float regenRate = 0.5f + ActiveArmorSet.BonusLifeRegen + (_hasRegenBand ? 1.0f : 0f);
                    if (HasBuff(BuffID.Campfire)) regenRate += 0.5f;
                    if (HasBuff(BuffID.Regeneration)) regenRate += 1.0f;
                    if (HasBuff(BuffID.Honey)) regenRate += 1.0f;
                    if (HasBuff(BuffID.WellFed3) || HasBuff(BuffID.WellFed2) || HasBuff(BuffID.WellFed)) regenRate += 0.5f;
                    _regenAccum += dt * regenRate;
                    if (_regenAccum >= 1f)
                    {
                        int add = (int)_regenAccum;
                        _regenAccum -= add;
                        _saveData.StatLife = Mathf.Min(_saveData.StatLifeMax, _saveData.StatLife + add);
                    }
                }
            }

            UpdateBuffs(dt);
            _dungeonSpikeCooldown = Mathf.Max(0f, _dungeonSpikeCooldown - dt);
            RefreshAccessoryEffects();
            BeginFrameSummonResetAndTick(dt);
            UpdateGrapple(dt);

            // Latch one-shot edges so no input is dropped at high frame rates (120Hz+)
            _pendingSpaceDown |= TerrariaInput.GetActionDown(InputActionId.Jump) || _virtualJumpPressed;
            _virtualJumpPressed = false;
            _pendingUpDown |= TerrariaInput.GetActionDown(InputActionId.Up);
            _pendingLeftDown |= TerrariaInput.GetActionDown(InputActionId.Left);
            _pendingRightDown |= TerrariaInput.GetActionDown(InputActionId.Right);

            // Fixed 60 Hz physics accumulator matching vanilla Terraria's tick-based jump & gravity integration
            _physicsAccum = Mathf.Min(_physicsAccum + dt, TerrariaPhysics.FixedTickDt * 4f);
            while (_physicsAccum >= TerrariaPhysics.FixedTickDt)
            {
                _physicsAccum -= TerrariaPhysics.FixedTickDt;
                UpdateLiquidState(TerrariaPhysics.FixedTickDt);
                if (IsDead) return;
                Vector2 velocityBeforeMovement = _velocity;
                UpdateMovement(TerrariaPhysics.FixedTickDt);
                UpdateDungeonTileContact(velocityBeforeMovement);
                if (IsDead) return;
                TickExpressionState(IsSleeping);
                if (!IsStoned)
                {
                    _animationState.Tick(_velocity.x, !_isGrounded, IsWet, IsInMinecart || IsMounted);
                    _animationState.TickWings(_visibleWingSlot, !_isWingGliding && (_isWingFlying || _jumpHoldTicks > 0),
                        !_isGrounded);
                }
                _pendingSpaceDown = false;
                _pendingUpDown = false;
                _pendingLeftDown = false;
                _pendingRightDown = false;
            }
            CollectNearbyDrops();
        }

        private void LateUpdate()
        {
            if (_world == null) return;
            UpdateVisuals(Time.deltaTime);
        }

        private void CollectNearbyDrops()
        {
            if (_inventory == null) return;
            const float grabRange = 42f / TerrariaPhysics.PixelsPerTile;
            Vector2 center = Center;
            Vector2 contactExtent = new Vector2(HalfWidth, Height * 0.5f) + Vector2.one * WorldItemDrop.HalfSize;
            for (int i = WorldItemDrop.ActiveDrops.Count - 1; i >= 0; i--)
            {
                WorldItemDrop drop = WorldItemDrop.ActiveDrops[i];
                if (drop == null || !drop.IsInWorld(_world) || !drop.CanBePickedUp) continue;

                if (!_inventory.CanAcceptAny(drop.ItemId))
                    continue;

                Vector2 offset = (Vector2)drop.transform.position - center;
                float dx = Mathf.Abs(offset.x);
                float dy = Mathf.Abs(offset.y);
                if (dx < contactExtent.x && dy < contactExtent.y)
                {
                    int left = _inventory.AddItem(drop.ItemId, drop.Stack, drop.Prefix);
                    if (left < drop.Stack)
                    {
                        int picked = drop.Stack - left;
                        bool isCoin = drop.ItemId == ItemID.CopperCoin || drop.ItemId == ItemID.SilverCoin ||
                                      drop.ItemId == ItemID.GoldCoin || drop.ItemId == ItemID.PlatinumCoin;
                        if (isCoin) SoundManager.PlayCoin();
                        else SoundManager.PlayGrab();
                        TerrariaMod.UI.PopupTextManager.SpawnPickup(drop.ItemId, picked, Center);
                    }
                    drop.SetStack(left);
                    if (left <= 0)
                        Destroy(drop.gameObject);
                }
                else if (dx < contactExtent.x + grabRange && dy < contactExtent.y + grabRange)
                {
                    drop.PullToward(center, _velocity.x);
                }
            }
        }
    }
}
