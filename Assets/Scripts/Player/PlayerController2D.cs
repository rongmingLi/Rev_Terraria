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
    public class PlayerController2D : MonoBehaviour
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
        private float _walkAnimTime;
        private float _swingTimer;
        private float _swingDuration = 0.28f;
        private float _immuneTimer;
        private float _regenDelayTimer;
        private float _regenAccum;

        public event Action<string> Died;
        public bool IsSwinging => _swingTimer > 0f;
        public float SwingProgress => _swingDuration > 0f ? Mathf.Clamp01(1f - (_swingTimer / _swingDuration)) : 0f;

        // Virtual touch inputs driven by GameHUD on mobile or Touch toggle
        private float _virtualMoveX;
        private bool _virtualJumpHeld;
        private bool _virtualJumpPressed;
        private bool _virtualDownHeld;
        private int _swingUseStyle = 1;
        private float _swingAimAngleDeg;
        private bool _swingIsBow;

        private Transform _visualRoot;
        private Transform _riderRoot;
        private Transform _bobRoot;
        private SpriteRenderer _backHandSr;
        private SpriteRenderer _backSleeveSr;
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
        private SpriteRenderer _heldItemSr;
        private SpriteRenderer _armorHeadSr;
        private SpriteRenderer _armorLegsSr;
        private SpriteRenderer _minecartSr;
        private Transform _heldPivot;

        private readonly List<Sprite> _headFrames = new List<Sprite>();
        private readonly List<Sprite> _eyeWhiteFrames = new List<Sprite>();
        private readonly List<Sprite> _eyeIrisFrames = new List<Sprite>();
        private readonly List<Sprite> _legFrames = new List<Sprite>();
        private readonly List<Sprite> _shoeFrames = new List<Sprite>();
        private readonly List<Sprite> _minecartFrames = new List<Sprite>();
        private readonly Dictionary<int, List<Sprite>> _armorHeadCache = new Dictionary<int, List<Sprite>>();
        private readonly Dictionary<int, List<Sprite>> _armorLegsCache = new Dictionary<int, List<Sprite>>();

        private Sprite[,] _frontArmSkinGrid;
        private Sprite[,] _frontSleeveGrid;
        private Sprite[,] _frontHandGrid;
        private Sprite[,] _backHandGrid;
        private Sprite[,] _backSleeveGrid;
        private Sprite _underTorsoSprite;
        private Sprite _torsoSprite;
        private Sprite _hairSprite;

        public bool IsGrounded => _isGrounded;
        public int Facing => _facing;
        public int GravDir { get; private set; } = 1;
        public bool IsDead { get; private set; }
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

        private float _breathAccum;
        private float _drownTickTimer;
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

        private void EnterMinecartAt(int tx, int ty, float worldX)
        {
            DismountMountOnly();
            IsInMinecart = true;
            IsOnTrack = true;
            IsOnWrongGround = false;
            _minecartJumpTimer = 0f;
            _minecartWrongGroundTimer = 0f;
            MinecartSystem.ComputeTrackSurfaceY(_world, tx, ty, worldX, out float trackY, out float slopeDeg, out _, out _);
            _minecartSlopeDeg = slopeDeg;
            transform.position = new Vector3(worldX, trackY, -0.1f);
            _velocity.y = 0f;
            _jumpHoldTicks = 0;
            GravDir = 1;
            _isGrounded = true;
            ResetFallStart(trackY);
            AddBuff(BuffID.Minecart, 3600f);
            SoundManager.PlayMenu(true);
        }

        public bool TryMountMinecartAt(int tx, int ty)
        {
            if (_world == null || !MinecartSystem.IsTrack(_world, tx, ty))
                return false;

            float worldX = Mathf.Abs(transform.position.x - (tx + 0.5f)) <= 0.6f
                ? Mathf.Clamp(transform.position.x, tx + 0.15f, tx + 0.85f)
                : tx + 0.5f;
            EnterMinecartAt(tx, ty, worldX);
            return true;
        }

        public void DismountMinecart()
        {
            if (!IsInMinecart) return;
            IsInMinecart = false;
            IsOnTrack = false;
            IsOnWrongGround = false;
            _minecartJumpTimer = 0f;
            _minecartWrongGroundTimer = 0f;
            _minecartSlopeDeg = 0f;
            _minecartExitCooldown = 0.45f;
            for (int i = MaxBuffs - 1; i >= 0; i--)
            {
                if (BuffType[i] == BuffID.Minecart)
                    RemoveBuffAt(i);
            }
        }

        public bool ToggleMinecart()
        {
            if (IsInMinecart)
            {
                DismountMinecart();
                return true;
            }
            if (_world == null) return false;

            // 1:1 QuickMinecartSnap: check immediate player hitbox region first, then QuickMinecart reach region
            int ptx = WorldMap.WorldToTileX(Center.x);
            int pty = WorldMap.WorldToTileY(transform.position.y + 0.5f);
            if (TryMountNearestTrackInRange(ptx, pty, 1, 1))
                return true;
            return TryMountNearestTrackInRange(ptx, pty, 5, 4);
        }

        private bool TryMountNearestTrackInRange(int centerTx, int centerTy, int rangeX, int rangeY)
        {
            int bestX = -1, bestY = -1;
            float bestDistSq = float.MaxValue;
            Vector2 pc = Center;
            for (int dx = -rangeX; dx <= rangeX; dx++)
            {
                for (int dy = -rangeY; dy <= rangeY; dy++)
                {
                    int x = centerTx + dx;
                    int y = centerTy + dy;
                    if (!MinecartSystem.IsTrack(_world, x, y)) continue;
                    float distSq = Vector2.SqrMagnitude(new Vector2(x + 0.5f, y + 0.5f) - pc);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestX = x;
                        bestY = y;
                    }
                }
            }
            if (bestX < 0) return false;
            return TryMountMinecartAt(bestX, bestY);
        }

        public void Initialize(WorldMap world, InventoryModel inventory, GameContentCatalog catalog)
        {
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
            if (_inventory != null)
                _inventory.Changed -= RefreshHeldItemSprite;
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

        public void TriggerSwing(float duration = 0.25f, int useStyle = 1, float aimAngleDeg = 0f, bool isBow = false)
        {
            _swingDuration = Mathf.Max(0.08f, duration);
            _swingTimer = _swingDuration;
            _swingUseStyle = useStyle > 0 ? useStyle : 1;
            _swingAimAngleDeg = aimAngleDeg;
            _swingIsBow = isBow;
        }

        public void TeleportToSpawn()
        {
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
            _jumpHoldTicks = 0;
            GravDir = 1;
            ResetFallStart(sy);
        }

        private void ResetFallStart(float worldY)
        {
            _fallStartTileY = -worldY;
            _hasFallStart = true;
        }

        private bool IsHoldingUmbrella() =>
            _inventory != null && _inventory.SelectedSlot.itemId == ItemID.Umbrella;

        private bool HasFallDamageImmunity() =>
            _hasNoFallDamage ||
            _equippedWing != null ||
            _hasUmbrellaHat ||
            IsHoldingUmbrella() ||
            HasBuff(BuffID.Featherfall) ||
            HasBuff(BuffID.Shimmer) ||
            IsWet ||
            IsInHoney ||
            IsInShimmer;

        private void ResolveLandingFallDamage(float landWorldY)
        {
            if (!_hasFallStart)
            {
                ResetFallStart(landWorldY);
                return;
            }
            float curTileY = -landWorldY;
            float fallTiles = GravDir > 0 ? (curTileY - _fallStartTileY) : (_fallStartTileY - curTileY);
            float mountMult = ActiveMount != null ? ActiveMount.fallDamage : 1f;
            bool isStoned = HasBuff(BuffID.Stoned);
            int dmg = TerrariaPhysics.ComputeFallDamage(fallTiles, _extraFallTiles, HasFallDamageImmunity(), mountMult, isStoned);
            ResetFallStart(landWorldY);

            if (dmg > 0)
            {
                var fallReason = isStoned ? PlayerDeathReason.ByPetrified() : PlayerDeathReason.ByFall();
                HurtPlayer(dmg, 0f, 0f, fallReason);
                DustManager.SpawnColorBurst(new Vector2(transform.position.x, landWorldY), new Color(0.85f, 0.78f, 0.68f, 0.85f), 8, 4f);
            }
        }

        public void BindSaveData(PlayerSaveData save) => _saveData = save;

        public int GetDefense()
        {
            int def = _prefixDefenseBonus + ActiveArmorSet.BonusDefense;
            if (_inventory != null)
            {
                for (int i = 0; i < InventoryModel.EquipSlotCount; i++)
                {
                    var eq = _inventory.GetEquipSlot(i);
                    if (eq.IsEmpty) continue;
                    var itemDef = _inventory.GetItemDef(eq.itemId);
                    if (itemDef != null)
                        def += itemDef.defense;
                }
            }
            if (HasBuff(BuffID.Ironskin)) def += 8;
            if (HasBuff(BuffID.WellFed3)) def += 4;
            else if (HasBuff(BuffID.WellFed2)) def += 3;
            else if (HasBuff(BuffID.WellFed)) def += 2;
            return def;
        }

        public float GetDamageMultiplier(bool isBow = false)
        {
            float mult = 1f + _prefixDamageBonus + ActiveArmorSet.BonusDamageMult;
            if (HasBuff(BuffID.Wrath)) mult += 0.10f;
            if (HasBuff(BuffID.WellFed3)) mult += 0.10f;
            else if (HasBuff(BuffID.WellFed2)) mult += 0.075f;
            else if (HasBuff(BuffID.WellFed)) mult += 0.05f;
            if (isBow && HasBuff(BuffID.Archery)) mult *= 1.10f;
            return mult;
        }

        public int GetBonusCrit()
        {
            int c = _prefixCritBonus + ActiveArmorSet.BonusCrit;
            if (HasBuff(BuffID.Rage)) c += 10;
            if (HasBuff(BuffID.WellFed3)) c += 4;
            else if (HasBuff(BuffID.WellFed2)) c += 3;
            else if (HasBuff(BuffID.WellFed)) c += 2;
            return c;
        }

        public float GetMeleeSpeedMultiplier()
        {
            float mult = 1f + _prefixMeleeSpeedBonus + _accessoryMeleeSpeedBonus + ActiveArmorSet.BonusMeleeSpeed;
            if (HasBuff(BuffID.WellFed3)) mult += 0.10f;
            else if (HasBuff(BuffID.WellFed2)) mult += 0.075f;
            else if (HasBuff(BuffID.WellFed)) mult += 0.05f;
            return mult;
        }

        public float GetManaCostMultiplier()
        {
            float m = ActiveArmorSet.ManaCostMult > 0f ? ActiveArmorSet.ManaCostMult : 1f;
            if (_hasManaFlower) m *= 0.92f;
            return m;
        }

        public float GetMiningSpeedMultiplier()
        {
            return ActiveArmorSet.MiningSpeedMult > 0f ? ActiveArmorSet.MiningSpeedMult : 1f;
        }

        public int GetEffectiveMaxMana()
        {
            int baseMax = _saveData != null ? _saveData.StatManaMax : 20;
            return baseMax + _prefixManaBonus;
        }

        public static MountDefinition FindMountByBuff(int buffType)
        {
            if (buffType <= 0 || !GameDataRegistry.IsInitialized) return null;
            var all = GameDataRegistry.Mounts.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].buff == buffType)
                    return all[i];
            }
            return null;
        }

        public bool ToggleMount(int mountId)
        {
            if (mountId < 0 || !GameDataRegistry.IsInitialized) return false;
            var def = GameDataRegistry.Mounts.GetById(mountId);
            if (def == null) return false;

            if (ActiveMountId == mountId)
            {
                Dismount();
                return true;
            }

            Dismount();
            ActiveMountId = mountId;
            _mountFlightTimer = def.flightTimeMax / 60f;
            if (def.buff > 0)
                AddBuff(def.buff, 3600f);
            DustManager.SpawnColorBurst(Center, new Color(0.85f, 0.92f, 1f, 0.9f), 10, 4.5f);
            return true;
        }

        private void DismountMountOnly()
        {
            if (ActiveMountId < 0) return;
            var prev = ActiveMount;
            ActiveMountId = -1;
            _mountFlightTimer = 0f;
            if (prev != null && prev.buff > 0)
            {
                for (int i = MaxBuffs - 1; i >= 0; i--)
                {
                    if (BuffType[i] == prev.buff)
                        RemoveBuffAt(i);
                }
            }
        }

        public void Dismount()
        {
            DismountMountOnly();
            DismountMinecart();
        }

        public bool HasBuff(int buffType)
        {
            if (buffType <= 0) return false;
            for (int i = 0; i < MaxBuffs; i++)
                if (BuffType[i] == buffType && BuffTime[i] > 0f) return true;
            return false;
        }

        public void AddBuff(int buffType, float seconds)
        {
            if (buffType <= 0 || seconds <= 0f) return;
            for (int i = 0; i < MaxBuffs; i++)
            {
                if (BuffType[i] == buffType)
                {
                    if (seconds > BuffTime[i]) BuffTime[i] = seconds;
                    return;
                }
            }
            for (int i = 0; i < MaxBuffs; i++)
            {
                if (BuffType[i] <= 0)
                {
                    BuffType[i] = buffType;
                    BuffTime[i] = seconds;
                    return;
                }
            }
        }

        public static bool IsDebuff(int buffType)
        {
            if (buffType <= 0) return false;
            if (GameDataRegistry.IsInitialized)
            {
                var def = GameDataRegistry.Buffs.GetById(buffType);
                if (def != null) return def.isDebuff;
            }
            return buffType == BuffID.PotionSickness ||
                   buffType == BuffID.ManaSickness ||
                   buffType == BuffID.OnFire ||
                   buffType == BuffID.Poisoned ||
                   buffType == BuffID.OnFire3;
        }

        public static bool IsBuffNoTimeDisplay(int buffType)
        {
            if (buffType == BuffID.Campfire) return true;
            if (GameDataRegistry.IsInitialized)
            {
                var def = GameDataRegistry.Buffs.GetById(buffType);
                if (def != null) return def.noTimeDisplay || def.vanityPet || def.lightPet;
            }
            return false;
        }

        public void ClearBuff(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= MaxBuffs) return;
            int bt = BuffType[slotIndex];
            if (bt <= 0 || IsDebuff(bt) || bt == BuffID.Campfire) return;
            if (bt == BuffID.Minecart && IsInMinecart)
            {
                DismountMinecart();
                return;
            }
            if (ActiveMount != null && ActiveMount.buff == bt)
            {
                Dismount();
                return;
            }
            RemoveBuffAt(slotIndex);
        }

        private void RemoveBuffAt(int slotIndex)
        {
            for (int i = slotIndex; i < MaxBuffs - 1; i++)
            {
                BuffType[i] = BuffType[i + 1];
                BuffTime[i] = BuffTime[i + 1];
            }
            BuffType[MaxBuffs - 1] = 0;
            BuffTime[MaxBuffs - 1] = 0f;
        }

        private void UpdateBuffs(float dt)
        {
            _campfireScanTimer -= dt;
            if (_campfireScanTimer <= 0f && _world != null)
            {
                _campfireScanTimer = 0.5f;
                int ptx = WorldMap.WorldToTileX(Center.x);
                int pty = WorldMap.WorldToTileY(Center.y);
                int minX = Mathf.Max(0, ptx - 40);
                int maxX = Mathf.Min(_world.Width - 1, ptx + 40);
                int minY = Mathf.Max(0, pty - 30);
                int maxY = Mathf.Min(_world.Height - 1, pty + 30);
                bool nearCampfire = false;
                for (int x = minX; x <= maxX && !nearCampfire; x++)
                {
                    for (int y = minY; y <= maxY; y++)
                    {
                        if (_world.IsActive(x, y) && _world.GetTileType(x, y) == TileID.Campfire)
                        {
                            nearCampfire = true;
                            break;
                        }
                    }
                }
                if (nearCampfire)
                    AddBuff(BuffID.Campfire, 2.0f);
            }

            if (PotionDelay > 0f)
                AddBuff(BuffID.PotionSickness, PotionDelay);

            for (int i = MaxBuffs - 1; i >= 0; i--)
            {
                if (BuffType[i] <= 0) continue;
                BuffTime[i] -= dt;
                if (BuffTime[i] <= 0f)
                    RemoveBuffAt(i);
            }
        }

        public bool HurtPlayer(int rawDamage, float knockbackX, float knockbackY, PlayerDeathReason? deathReason = null)
        {
            if (IsDead || _immuneTimer > 0f || rawDamage <= 0) return false;

            int defense = GetDefense();
            int dmg = Mathf.Max(1, rawDamage - Mathf.CeilToInt(defense * 0.5f));
            _immuneTimer = 0.67f; // 40 vanilla ticks
            _regenDelayTimer = 5f;
            if (!_hasKnockbackShield && !ActiveArmorSet.KnockbackImmune &&
                (Mathf.Abs(knockbackX) > 0.001f || Mathf.Abs(knockbackY) > 0.001f))
            {
                _velocity = new Vector2(knockbackX, knockbackY);
                _isGrounded = false;
                _jumpHoldTicks = 0;
            }
            SoundManager.PlayPlayerHit();
            PopupTextManager.SpawnCombatPlayerHurt(dmg, Center);

            if (_saveData != null)
            {
                _saveData.StatLife = Mathf.Max(0, _saveData.StatLife - dmg);
                if (_saveData.StatLife <= 0)
                    HandleDeath(deathReason ?? PlayerDeathReason.Generic());
            }
            return true;
        }

        private void HandleDeath(PlayerDeathReason reason)
        {
            if (_saveData == null || IsDead) return;
            IsDead = true;
            bool bossAlive = EnemyEntity.ActiveBoss != null && EnemyEntity.ActiveBoss.IsAlive;
            RespawnTimer = bossAlive ? 10f : 5f;

            string playerName = !string.IsNullOrWhiteSpace(_saveData.Name) ? _saveData.Name : "玩家";
            LastDeathMessage = VanillaLocalization.FormatDeathMessage(playerName, reason);

            SoundManager.PlayPlayerKilled();
            DustManager.SpawnColorBurst(Center, new Color(0.82f, 0.14f, 0.14f, 1f), 20, 7.5f);
            ReleaseGrapple();
            Dismount();
            for (int i = MaxBuffs - 1; i >= 0; i--)
                if (BuffType[i] > 0) RemoveBuffAt(i);
            _velocity = Vector2.zero;
            _jumpHoldTicks = 0;
            GravDir = 1;
            if (_visualRoot != null)
                _visualRoot.gameObject.SetActive(false);

            Died?.Invoke(LastDeathMessage);
        }

        private void CompleteRespawn()
        {
            IsDead = false;
            RespawnTimer = 0f;
            if (_saveData != null)
                _saveData.StatLife = Mathf.Max(100, _saveData.StatLifeMax);
            Breath = BreathMax;
            _immuneTimer = 1.0f;
            TeleportToSpawn();
            if (_visualRoot != null)
                _visualRoot.gameObject.SetActive(true);
        }

        public bool TryHealLife(int amount, bool applyPotionDelay)
        {
            if (IsDead || _saveData == null || amount <= 0 || _saveData.StatLife >= _saveData.StatLifeMax) return false;
            if (applyPotionDelay && PotionDelay > 0f) return false;

            int before = _saveData.StatLife;
            _saveData.StatLife = Mathf.Min(_saveData.StatLifeMax, _saveData.StatLife + amount);
            int healed = _saveData.StatLife - before;
            if (healed > 0)
                PopupTextManager.SpawnCombatHeal(healed, Center);
            if (applyPotionDelay)
            {
                PotionDelay = 60f;
                AddBuff(BuffID.PotionSickness, 60f);
            }
            SoundManager.PlayMenu(true);
            DustManager.SpawnTileDust(WorldMap.WorldToTileX(Center.x), WorldMap.WorldToTileY(Center.y), TileID.Heart, 6);
            return true;
        }

        public bool TryHealMana(int amount)
        {
            if (IsDead || _saveData == null || amount <= 0 || _saveData.StatMana >= _saveData.StatManaMax) return false;
            int before = _saveData.StatMana;
            _saveData.StatMana = Mathf.Min(_saveData.StatManaMax, _saveData.StatMana + amount);
            int gained = _saveData.StatMana - before;
            if (gained > 0)
                PopupTextManager.SpawnCombatMana(gained, Center);
            SoundManager.PlayMenu(true);
            return true;
        }

        public bool TryUseLifeCrystal()
        {
            if (_saveData == null || _saveData.StatLifeMax >= 400) return false;
            _saveData.StatLifeMax = Mathf.Min(400, _saveData.StatLifeMax + 20);
            _saveData.StatLife = Mathf.Min(_saveData.StatLifeMax, _saveData.StatLife + 20);
            SoundManager.PlayMenu(true);
            DustManager.SpawnTileDust(WorldMap.WorldToTileX(Center.x), WorldMap.WorldToTileY(Center.y), TileID.Heart, 10);
            return true;
        }

        public bool TryUseManaCrystal()
        {
            if (_saveData == null || _saveData.StatManaMax >= 200) return false;
            _saveData.StatManaMax = Mathf.Min(200, _saveData.StatManaMax + 20);
            _saveData.StatMana = Mathf.Min(_saveData.StatManaMax, _saveData.StatMana + 20);
            SoundManager.PlayMenu(true);
            return true;
        }

        public void RecallToSpawn()
        {
            DustManager.SpawnTileDust(WorldMap.WorldToTileX(Center.x), WorldMap.WorldToTileY(Center.y), TileID.Sapphire, 10);
            TeleportToSpawn();
            SoundManager.PlayMenu(true);
            DustManager.SpawnTileDust(WorldMap.WorldToTileX(Center.x), WorldMap.WorldToTileY(Center.y), TileID.Sapphire, 10);
        }

        private void Update()
        {
            if (_world == null) return;

            float dt = Mathf.Min(Time.deltaTime, 0.04f);
            if (IsDead)
            {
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
            if (dotDps > 0f && _saveData != null)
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
            else if (_saveData != null && _saveData.StatLife < _saveData.StatLifeMax)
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
            RefreshAccessoryEffects();
            UpdateLiquidState(dt);
            UpdateGrapple(dt);

            // Latch one-shot edges so no input is dropped at high frame rates (120Hz+)
            _pendingSpaceDown |= TerrariaInput.GetKeyDown(Key.Space) || _virtualJumpPressed;
            _virtualJumpPressed = false;
            _pendingUpDown |= TerrariaInput.GetKeyDown(Key.W) || TerrariaInput.GetKeyDown(Key.UpArrow);
            _pendingLeftDown |= TerrariaInput.GetKeyDown(Key.A) || TerrariaInput.GetKeyDown(Key.LeftArrow);
            _pendingRightDown |= TerrariaInput.GetKeyDown(Key.D) || TerrariaInput.GetKeyDown(Key.RightArrow);

            // Fixed 60 Hz physics accumulator matching vanilla Terraria's tick-based jump & gravity integration
            _physicsAccum = Mathf.Min(_physicsAccum + dt, TerrariaPhysics.FixedTickDt * 4f);
            while (_physicsAccum >= TerrariaPhysics.FixedTickDt)
            {
                _physicsAccum -= TerrariaPhysics.FixedTickDt;
                UpdateMovement(TerrariaPhysics.FixedTickDt);
                _pendingSpaceDown = false;
                _pendingUpDown = false;
                _pendingLeftDown = false;
                _pendingRightDown = false;
            }
            CollectNearbyDrops(dt);
        }

        private void UpdateLiquidState(float dt)
        {
            Vector2 pos = transform.position;
            float pLeft = pos.x - HalfWidth + 0.08f;
            float pRight = pos.x + HalfWidth - 0.08f;
            float pBottom = pos.y + 0.05f;
            float pTop = pos.y + Height - 0.05f;
            float headBottom = pos.y + Height - 0.45f;

            int minX = Mathf.Max(0, WorldMap.WorldToTileX(pLeft));
            int maxX = Mathf.Min(_world.Width - 1, WorldMap.WorldToTileX(pRight));
            int minY = Mathf.Max(0, WorldMap.WorldToTileY(pTop));
            int maxY = Mathf.Min(_world.Height - 1, WorldMap.WorldToTileY(pBottom));

            bool wet = false;
            bool lava = false;
            bool honey = false;
            bool shimmer = false;
            bool submerged = false;

            for (int ty = minY; ty <= maxY; ty++)
            {
                for (int tx = minX; tx <= maxX; tx++)
                {
                    int idx = _world.Index(tx, ty);
                    byte amt = _world.Liquid[idx];
                    if (amt < 16) continue;

                    float tileBottom = -(ty + 1);
                    float liqTop = tileBottom + (amt / 255f);
                    if (pBottom < liqTop && pTop > tileBottom)
                    {
                        wet = true;
                        byte lType = _world.LiquidType[idx];
                        if (lType == 1) lava = true;
                        else if (lType == 2) honey = true;
                        else if (lType == 3) shimmer = true;
                        if (headBottom < liqTop && pTop > tileBottom)
                            submerged = true;
                    }
                }
            }

            if (wet != IsWet)
            {
                int splashX = WorldMap.WorldToTileX(pos.x);
                int splashY = WorldMap.WorldToTileY(pos.y + 0.5f);
                DustManager.SpawnTileDust(splashX, splashY, TileID.WaterCandle, 6);
                SoundManager.PlaySplash(wet);
                if (wet)
                {
                    _velocity.y *= honey ? 0.25f : 0.45f;
                    ResetFallStart(pos.y);
                }
            }

            if (_shimmerExitCooldown > 0f)
                _shimmerExitCooldown = Mathf.Max(0f, _shimmerExitCooldown - dt);

            IsWet = wet;
            IsInLava = lava;
            IsInHoney = honey;
            IsInShimmer = shimmer;
            IsSubmerged = submerged;
            if (wet || honey || shimmer)
                ResetFallStart(pos.y);
            if (honey)
                AddBuff(BuffID.Honey, 30f);
            if (shimmer && submerged && _shimmerExitCooldown <= 0f && !HasBuff(BuffID.Shimmer))
            {
                AddBuff(BuffID.Shimmer, 5.5f);
                DustManager.SpawnColorBurst(Center, new Color(0.84f, 0.58f, 1.0f), 10);
            }

            if (_lavaCooldown > 0f)
                _lavaCooldown = Mathf.Max(0f, _lavaCooldown - dt);
            if (lava && _lavaCooldown <= 0f && !HasBuff(BuffID.ObsidianSkin))
            {
                _lavaCooldown = 0.5f;
                HurtPlayer(25, -_facing * 4f, 6f, PlayerDeathReason.ByLava());
            }

            if (submerged && !lava && !HasBuff(BuffID.Gills))
            {
                float drainRate = _hasDivingHelmet ? 7.5f : 15f;
                _breathAccum += dt * drainRate;
                if (_breathAccum >= 1f)
                {
                    int loss = (int)_breathAccum;
                    _breathAccum -= loss;
                    Breath = Mathf.Max(0, Breath - loss);
                }

                if (Breath <= 0)
                {
                    _drownTickTimer += dt;
                    if (_drownTickTimer >= 0.35f)
                    {
                        _drownTickTimer = 0f;
                        HurtPlayer(2, 0f, 0f, PlayerDeathReason.ByDrown());
                    }
                }
            }
            else
            {
                _drownTickTimer = 0f;
                if (Breath < BreathMax)
                {
                    _breathAccum += dt * 120f;
                    if (_breathAccum >= 1f)
                    {
                        int gain = (int)_breathAccum;
                        _breathAccum -= gain;
                        Breath = Mathf.Min(BreathMax, Breath + gain);
                    }
                }
                else
                {
                    _breathAccum = 0f;
                }
            }
        }

        private void RefreshAccessoryEffects()
        {
            _extraJumpCountMax = 0;
            _hasSprintBoots = false;
            _hasRocketBoots = false;
            _hasFlipper = false;
            _hasDivingHelmet = false;
            _hasFrogLeg = false;
            _hasBalloon = false;
            _hasNoFallDamage = false;
            _hasGravityGlobe = false;
            _hasUmbrellaHat = false;
            _extraFallTiles = 0;
            _hasKnockbackShield = false;
            _hasDashAccessory = false;
            _hasRegenBand = false;
            _hasManaRegenBand = false;
            _hasManaFlower = false;
            _accessoryMeleeSpeedBonus = 0f;
            _equippedWing = null;
            _prefixDefenseBonus = 0;
            _prefixCritBonus = 0;
            _prefixManaBonus = 0;
            _prefixDamageBonus = 0f;
            _prefixMoveSpeedBonus = 0f;
            _prefixMeleeSpeedBonus = 0f;
            if (_inventory == null) return;

            int headId = _inventory.GetEquipSlot(0).itemId;
            int bodyId = _inventory.GetEquipSlot(1).itemId;
            int legId = _inventory.GetEquipSlot(2).itemId;
            ActiveArmorSet = ArmorSetBonusResolver.Evaluate(headId, bodyId, legId);

            for (int i = 0; i < InventoryModel.EquipSlotCount; i++)
            {
                var eq = _inventory.GetEquipSlot(i);
                if (eq.IsEmpty) continue;
                int id = eq.itemId;
                var idef = _inventory.GetItemDef(id);

                if (id == ItemID.CloudinaBottle || id == ItemID.BlizzardinaBottle || id == ItemID.SandstorminaBottle ||
                    id == ItemID.TsunamiInABottle || id == ItemID.FartinaJar)
                    _extraJumpCountMax++;
                else if (id == ItemID.CloudinaBalloon || id == ItemID.BlizzardinaBalloon || id == ItemID.SandstorminaBalloon ||
                         id == ItemID.FartInABalloon || id == ItemID.SharkronBalloon)
                {
                    _extraJumpCountMax++;
                    _hasBalloon = true;
                }
                else if (id == ItemID.BundleofBalloons)
                {
                    _extraJumpCountMax += 3;
                    _hasBalloon = true;
                }
                else if (id == ItemID.BlueHorseshoeBalloon || id == ItemID.WhiteHorseshoeBalloon || id == ItemID.YellowHorseshoeBalloon ||
                         id == ItemID.BalloonHorseshoeFart || id == ItemID.BalloonHorseshoeSharkron)
                {
                    _extraJumpCountMax++;
                    _hasBalloon = true;
                    _hasNoFallDamage = true;
                }
                else if (id == ItemID.BalloonHorseshoeHoney)
                {
                    _hasBalloon = true;
                    _hasNoFallDamage = true;
                }
                else if (id == ItemID.ShinyRedBalloon || id == ItemID.HoneyBalloon || id == ItemID.BalloonPufferfish)
                    _hasBalloon = true;
                else if (id == ItemID.LuckyHorseshoe || id == ItemID.ObsidianHorseshoe)
                    _hasNoFallDamage = true;
                else if (id == ItemID.GravityGlobe)
                    _hasGravityGlobe = true;
                else if (id == ItemID.UmbrellaHat)
                    _hasUmbrellaHat = true;
                else if (id == ItemID.HermesBoots || id == ItemID.FlurryBoots || id == ItemID.SailfishBoots)
                    _hasSprintBoots = true;
                else if (id == ItemID.RocketBoots)
                    _hasRocketBoots = true;
                else if (id == ItemID.SpectreBoots || id == ItemID.LightningBoots || id == ItemID.FrostsparkBoots || id == ItemID.TerrasparkBoots)
                {
                    _hasSprintBoots = true;
                    _hasRocketBoots = true;
                }
                else if (id == ItemID.Flipper)
                    _hasFlipper = true;
                else if (id == ItemID.DivingHelmet)
                    _hasDivingHelmet = true;
                else if (id == ItemID.FrogLeg)
                {
                    _hasFrogLeg = true;
                    _extraFallTiles += TerrariaPhysics.PlayerFrogLegExtraFall;
                }
                else if (id == ItemID.FeralClaws || id == ItemID.MechanicalGlove || id == ItemID.FireGauntlet)
                    _accessoryMeleeSpeedBonus += 0.12f;
                else if (id == ItemID.BandofRegeneration)
                    _hasRegenBand = true;
                else if (id == ItemID.ManaRegenerationBand)
                    _hasManaRegenBand = true;
                else if (id == ItemID.ManaFlower)
                    _hasManaFlower = true;
                else if (id == ItemID.EoCShield || id == ItemID.Tabi || id == ItemID.MasterNinjaGear)
                    _hasDashAccessory = true;
                else if (id == ItemID.CobaltShield || id == ItemID.ObsidianShield || id == ItemID.AnkhShield)
                    _hasKnockbackShield = true;

                if (idef != null)
                {
                    if (idef.shieldSlot > 0 && id != ItemID.EoCShield)
                        _hasKnockbackShield = true;
                    if (idef.wingSlot > 0 && GameDataRegistry.IsInitialized)
                    {
                        var wdef = GameDataRegistry.Wings.GetById(idef.wingSlot);
                        if (wdef != null) _equippedWing = wdef;
                    }
                }

                var pref = PrefixUtility.GetPrefix(eq.prefix);
                if (pref != null && pref.category == "Accessory")
                {
                    _prefixDefenseBonus += pref.defenseBonus;
                    _prefixCritBonus += pref.critBonus;
                    _prefixManaBonus += pref.manaBonus;
                    _prefixDamageBonus += pref.damageBonus;
                    _prefixMoveSpeedBonus += pref.moveSpeedBonus;
                    _prefixMeleeSpeedBonus += pref.meleeSpeedBonus;
                }
            }
        }

        public bool HasAnyGrapple() => TryFindQuickGrappleItem(out _);

        public bool TryFindQuickGrappleItem(out int itemId)
        {
            itemId = 0;
            if (_inventory == null) return false;
            // 1:1 QuickGrapple_GetItemToUse: equip slots first, then main inventory
            for (int i = 0; i < InventoryModel.EquipSlotCount; i++)
            {
                int id = _inventory.GetEquipSlot(i).itemId;
                if (IsGrappleItem(id)) { itemId = id; return true; }
            }
            for (int i = 0; i < InventoryModel.MainSlotCount; i++)
            {
                int id = _inventory.GetSlot(i).itemId;
                if (IsGrappleItem(id)) { itemId = id; return true; }
            }
            return false;
        }

        public static bool IsGrappleItem(int id)
        {
            switch (id)
            {
                case ItemID.GrapplingHook:
                case ItemID.IvyWhip:
                case ItemID.DualHook:
                case ItemID.WebSlinger:
                case ItemID.AmethystHook:
                case ItemID.TopazHook:
                case ItemID.SapphireHook:
                case ItemID.EmeraldHook:
                case ItemID.RubyHook:
                case ItemID.DiamondHook:
                case ItemID.BatHook:
                case ItemID.SpookyHook:
                case ItemID.CandyCaneHook:
                case ItemID.ChristmasHook:
                case ItemID.FishHook:
                case ItemID.SlimeHook:
                case ItemID.AntiGravityHook:
                case ItemID.TendonHook:
                case ItemID.ThornHook:
                case ItemID.IlluminantHook:
                case ItemID.WormHook:
                case ItemID.LunarHook:
                case ItemID.StaticHook:
                case ItemID.AmberHook:
                case ItemID.SquirrelHook:
                case ItemID.QueenSlimeHook:
                    return true;
                default:
                    return false;
            }
        }

        private static void GetGrappleProfile(
            int itemId, out float rangeTiles, out float shootSpeed, out float pullSpeed, out float retractSpeed, out int projId)
        {
            // 1:1 vanilla AI_007_GrapplingHooks & GrapplePullSpeed constants (px / 16 = tiles, px/tick * 3.75 = tiles/s)
            switch (itemId)
            {
                case ItemID.AmethystHook:    rangeTiles = 18.75f; shootSpeed = 37.5f;  pullSpeed = 43f;   retractSpeed = 46f; projId = 230; break;
                case ItemID.SquirrelHook:    rangeTiles = 18.75f; shootSpeed = 43.1f;  pullSpeed = 43f;   retractSpeed = 46f; projId = 865; break;
                case ItemID.SlimeHook:       rangeTiles = 18.75f; shootSpeed = 45f;    pullSpeed = 45f;   retractSpeed = 48f; projId = 396; break;
                case ItemID.TopazHook:       rangeTiles = 20.625f;shootSpeed = 41.25f; pullSpeed = 46f;   retractSpeed = 50f; projId = 231; break;
                case ItemID.WebSlinger:      rangeTiles = 22.6f;  shootSpeed = 45f;    pullSpeed = 45f;   retractSpeed = 52f; projId = 256; break;
                case ItemID.SapphireHook:    rangeTiles = 22.5f;  shootSpeed = 45f;    pullSpeed = 48f;   retractSpeed = 52f; projId = 232; break;
                case ItemID.AmberHook:       rangeTiles = 23.75f; shootSpeed = 47f;    pullSpeed = 48f;   retractSpeed = 52f; projId = 735; break;
                case ItemID.EmeraldHook:     rangeTiles = 24.375f;shootSpeed = 48.75f; pullSpeed = 50f;   retractSpeed = 54f; projId = 233; break;
                case ItemID.FishHook:        rangeTiles = 25f;    shootSpeed = 52.5f;  pullSpeed = 50f;   retractSpeed = 56f; projId = 372; break;
                case ItemID.IvyWhip:         rangeTiles = 25f;    shootSpeed = 48.75f; pullSpeed = 49f;   retractSpeed = 55f; projId = 32;  break;
                case ItemID.RubyHook:        rangeTiles = 26.25f; shootSpeed = 52.5f;  pullSpeed = 52f;   retractSpeed = 56f; projId = 234; break;
                case ItemID.DiamondHook:     rangeTiles = 28.125f;shootSpeed = 56.25f; pullSpeed = 54f;   retractSpeed = 58f; projId = 235; break;
                case ItemID.DualHook:        rangeTiles = 27.5f;  shootSpeed = 52.5f;  pullSpeed = 54f;   retractSpeed = 60f; projId = 73;  break;
                case ItemID.TendonHook:
                case ItemID.ThornHook:
                case ItemID.IlluminantHook:
                case ItemID.WormHook:        rangeTiles = 30f;    shootSpeed = 58f;    pullSpeed = 56f;   retractSpeed = 62f; projId = 486; break;
                case ItemID.BatHook:         rangeTiles = 31.25f; shootSpeed = 60f;    pullSpeed = 58f;   retractSpeed = 64f; projId = 315; break;
                case ItemID.CandyCaneHook:   rangeTiles = 25f;    shootSpeed = 56.25f; pullSpeed = 56f;   retractSpeed = 60f; projId = 331; break;
                case ItemID.ChristmasHook:   rangeTiles = 31.25f; shootSpeed = 60f;    pullSpeed = 58f;   retractSpeed = 64f; projId = 332; break;
                case ItemID.SpookyHook:      rangeTiles = 34.375f;shootSpeed = 60f;    pullSpeed = 58f;   retractSpeed = 64f; projId = 322; break;
                case ItemID.QueenSlimeHook:  rangeTiles = 30f;    shootSpeed = 62f;    pullSpeed = 60f;   retractSpeed = 64f; projId = 898; break;
                case ItemID.AntiGravityHook: rangeTiles = 31.25f; shootSpeed = 60f;    pullSpeed = 60f;   retractSpeed = 64f; projId = 446; break;
                case ItemID.StaticHook:      rangeTiles = 37.5f;  shootSpeed = 60f;    pullSpeed = 56f;   retractSpeed = 64f; projId = 652; break;
                case ItemID.LunarHook:       rangeTiles = 34.375f;shootSpeed = 67.5f;  pullSpeed = 64f;   retractSpeed = 68f; projId = 646; break;
                default:                     rangeTiles = 18.75f; shootSpeed = 43.125f;pullSpeed = 41.25f;retractSpeed = 45f; projId = 13;  break;
            }
        }

        public void FireGrapple(Vector2 targetWorld, int explicitItemId = 0)
        {
            int itemId = explicitItemId;
            if (itemId <= 0 || !IsGrappleItem(itemId))
            {
                if (!TryFindQuickGrappleItem(out itemId))
                    return;
            }

            // 1:1 QuickGrapple: dismount non-minecart mounts on grapple fire; shooting while in minecart is allowed
            if (IsMounted)
                DismountMountOnly();

            if (_grappleState != 0)
                ReleaseGrapple();

            GetGrappleProfile(itemId, out _grappleMaxRange, out float shootSpeed, out _grapplePullSpeed, out _grappleRetractSpeed, out _grappleProjId);

            Vector2 dir = targetWorld - Center;
            if (dir.sqrMagnitude < 0.04f) dir = new Vector2(_facing, 0.5f);
            dir.Normalize();

            _grappleDir = dir;
            _grapplePos = Center;
            _grappleVel = dir * shootSpeed;
            _grappleState = 1;
            _grappleLatchedTileX = int.MinValue;
            _grappleLatchedTileY = int.MinValue;
            if (Mathf.Abs(dir.x) > 0.1f)
                _facing = dir.x > 0f ? 1 : -1;
            EnsureGrappleRenderers();
            UpdateGrappleHookSprite();
            SoundManager.PlaySwing();
        }

        public void ReleaseGrapple()
        {
            _grappleState = 0;
            _grappleLatchedTileX = int.MinValue;
            _grappleLatchedTileY = int.MinValue;
            for (int i = 0; i < _grappleChainLinks.Count; i++)
            {
                if (_grappleChainLinks[i] != null)
                    _grappleChainLinks[i].enabled = false;
            }
            if (_grappleHookSr != null)
                _grappleHookSr.enabled = false;
        }

        private bool CanTileBeLatchedOnTo(int tx, int ty)
        {
            if (_world == null || !_world.InBounds(tx, ty) || !_world.IsActive(tx, ty))
                return false;
            return MinecartSystem.IsTrack(_world, tx, ty) || TileRules.IsSolid(_world, tx, ty);
        }

        private Texture2D LoadProjectileTexture(string key)
        {
            Texture2D tex = _catalog != null ? _catalog.GetPlayerTexture(key) : null;
#if UNITY_EDITOR
            if (tex == null)
                tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Projectile/{key}.png");
#endif
            return tex;
        }

        private void EnsureGrappleRenderers()
        {
            if (_grappleChainRoot == null)
            {
                var go = new GameObject("GrappleChainRoot");
                go.transform.SetParent(transform, false);
                _grappleChainRoot = go.transform;
            }

            if (_grappleChainSprite == null)
            {
                Texture2D chainTex = LoadProjectileTexture("Chain");
                if (chainTex != null)
                    _grappleChainSprite = Sprite.Create(chainTex, new Rect(0, 0, chainTex.width, chainTex.height), new Vector2(0.5f, 0.5f), 16f);
            }

            if (_grappleHookSr == null)
            {
                var hookGo = new GameObject("GrappleHookHead");
                hookGo.transform.SetParent(transform, false);
                _grappleHookSr = hookGo.AddComponent<SpriteRenderer>();
                _grappleHookSr.sortingOrder = 25;
                UpdateGrappleHookSprite();
            }
        }

        private void UpdateGrappleHookSprite()
        {
            if (_grappleHookSr == null) return;
            Texture2D tex = LoadProjectileTexture($"Projectile_{_grappleProjId}") ?? LoadProjectileTexture("Projectile_13");
            if (tex != null)
            {
                _grappleHookSr.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 16f);
            }
        }

        private SpriteRenderer GetOrCreateChainLink(int index)
        {
            while (_grappleChainLinks.Count <= index)
            {
                var linkGo = new GameObject($"ChainLink_{_grappleChainLinks.Count}");
                linkGo.transform.SetParent(_grappleChainRoot, false);
                var sr = linkGo.AddComponent<SpriteRenderer>();
                sr.sortingOrder = 12;
                sr.sprite = _grappleChainSprite;
                sr.enabled = false;
                _grappleChainLinks.Add(sr);
            }
            var link = _grappleChainLinks[index];
            if (link.sprite == null && _grappleChainSprite != null)
                link.sprite = _grappleChainSprite;
            return link;
        }

        private void UpdateGrapple(float dt)
        {
            if (_grappleState == 0) return;

            if (_grappleState == 1)
            {
                // Sub-step ray scan so high-speed hook cannot tunnel past 1-tile tracks or walls
                Vector2 delta = _grappleVel * dt;
                float moveLen = delta.magnitude;
                int steps = Mathf.Max(1, Mathf.CeilToInt(moveLen / 0.2f));
                Vector2 step = delta / steps;
                bool latched = false;

                for (int s = 0; s < steps; s++)
                {
                    _grapplePos += step;
                    int tx = WorldMap.WorldToTileX(_grapplePos.x);
                    int ty = WorldMap.WorldToTileY(_grapplePos.y);
                    if (CanTileBeLatchedOnTo(tx, ty))
                    {
                        _grappleState = 2;
                        _grappleLatchedTileX = tx;
                        _grappleLatchedTileY = ty;
                        if (MinecartSystem.IsTrack(_world, tx, ty))
                        {
                            MinecartSystem.ComputeTrackSurfaceY(_world, tx, ty, _grapplePos.x, out float trackY, out _, out _, out _);
                            _grapplePos = new Vector2(Mathf.Clamp(_grapplePos.x, tx + 0.1f, tx + 0.9f), trackY);
                        }
                        SoundManager.PlayDig(true);
                        latched = true;
                        break;
                    }
                    if (Vector2.Distance(Center, _grapplePos) >= _grappleMaxRange)
                    {
                        _grapplePos = Center + (_grapplePos - Center).normalized * _grappleMaxRange;
                        _grappleState = 3; // 1:1 Retract back to player
                        break;
                    }
                }

                if (!latched && _grappleState == 1 && Vector2.Distance(Center, _grapplePos) >= _grappleMaxRange)
                    _grappleState = 3;
            }
            else if (_grappleState == 2)
            {
                if (!CanTileBeLatchedOnTo(_grappleLatchedTileX, _grappleLatchedTileY) ||
                    Vector2.Distance(Center, _grapplePos) > _grappleMaxRange + 6f)
                {
                    _grappleState = 3;
                }
            }
            else if (_grappleState == 3)
            {
                Vector2 toPlayer = Center - _grapplePos;
                float dist = toPlayer.magnitude;
                float stepDist = _grappleRetractSpeed * dt;
                if (dist <= stepDist + 0.95f)
                {
                    ReleaseGrapple();
                    return;
                }
                _grapplePos += (toPlayer / dist) * stepDist;
                _grappleDir = (_grapplePos - Center).normalized;
            }

            EnsureGrappleRenderers();
            Vector2 c = Center;
            Vector2 span = _grapplePos - c;
            float spanLen = span.magnitude;
            int linkCount = 0;
            if (spanLen > 0.15f && _grappleChainSprite != null)
            {
                Vector2 dir = span / spanLen;
                float chainAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
                Quaternion rot = Quaternion.Euler(0f, 0f, chainAngle);
                const float linkSpacing = 0.625f; // 10px per chain link (Chain.png is 12x12)
                for (float d = 0.35f; d < spanLen - 0.15f; d += linkSpacing)
                {
                    Vector2 pos = c + dir * d;
                    var sr = GetOrCreateChainLink(linkCount++);
                    sr.enabled = true;
                    sr.transform.position = new Vector3(pos.x, pos.y, -0.08f);
                    sr.transform.rotation = rot;
                }
            }
            for (int i = linkCount; i < _grappleChainLinks.Count; i++)
            {
                if (_grappleChainLinks[i] != null)
                    _grappleChainLinks[i].enabled = false;
            }

            if (_grappleHookSr != null)
            {
                _grappleHookSr.enabled = _grappleHookSr.sprite != null;
                _grappleHookSr.transform.position = new Vector3(_grapplePos.x, _grapplePos.y, -0.09f);
                float angleDeg = Mathf.Atan2(_grappleDir.y, _grappleDir.x) * Mathf.Rad2Deg - 90f;
                _grappleHookSr.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            }
        }

        private void LateUpdate()
        {
            if (_world == null) return;
            UpdateVisuals(Mathf.Min(Time.deltaTime, 0.04f));
        }

        private void UpdateMovement(float dt)
        {
            float inputX = TerrariaInput.HorizontalAxisRaw();
            if (Mathf.Abs(_virtualMoveX) > 0.05f) inputX = _virtualMoveX;

            if (_swingTimer <= 0f && Mathf.Abs(inputX) > 0.05f)
                _facing = inputX > 0 ? 1 : -1;

            bool spaceDown = _pendingSpaceDown;
            bool upDown = _pendingUpDown;
            bool leftJustPressed = _pendingLeftDown;
            bool rightJustPressed = _pendingRightDown;

            if (_gravFlipCooldown > 0f)
                _gravFlipCooldown = Mathf.Max(0f, _gravFlipCooldown - dt);

            bool canControlGrav = HasBuff(BuffID.Gravitation) || _hasGravityGlobe;
            if ((!canControlGrav || IsInMinecart) && GravDir < 0)
            {
                GravDir = 1;
                _jumpHoldTicks = 0;
                ResetFallStart(transform.position.y);
            }
            if (canControlGrav && !IsInMinecart && _gravFlipCooldown <= 0f && upDown)
            {
                GravDir = -GravDir;
                _gravFlipCooldown = 0.2f;
                _jumpHoldTicks = 0;
                _isGrounded = false;
                ResetFallStart(transform.position.y);
                SoundManager.PlayJump(true);
                DustManager.SpawnColorBurst(Center, new Color(0.68f, 0.42f, 0.98f, 0.9f), 8, 4.5f);
            }

            bool upHeld = TerrariaInput.GetKey(Key.W) || TerrariaInput.GetKey(Key.UpArrow);
            bool downHeld = TerrariaInput.GetKey(Key.S) || TerrariaInput.GetKey(Key.DownArrow) || _virtualDownHeld;
            // When gravitation control is active, W/Up flips gravity and Space jumps (1:1 vanilla)
            bool jumpPressed = canControlGrav ? spaceDown : (spaceDown || upDown);
            bool jumpHeld = canControlGrav
                ? (TerrariaInput.GetKey(Key.Space) || _virtualJumpHeld)
                : (TerrariaInput.GetKey(Key.Space) || upHeld || _virtualJumpHeld);

            if (_grappleState == 2)
            {
                // 1:1 Player.GrappleMovement: Jump (Space) detaches with jump velocity; W/Up does NOT cancel pull
                if (spaceDown)
                {
                    ReleaseGrapple();
                    _velocity.y = GravDir * jumpVelocity;
                    _jumpHoldTicks = TerrariaPhysics.PlayerDefaultJumpTicks / 2;
                    _isGrounded = false;
                    ResetFallStart(transform.position.y);
                }
                else
                {
                    Vector2 toHook = _grapplePos - Center;
                    float dist = toHook.magnitude;

                    // 1:1 GrappleMovement -> MinecartTrack check: mount automatically once player hitbox reaches latched track
                    if (MinecartSystem.IsTrack(_world, _grappleLatchedTileX, _grappleLatchedTileY) &&
                        Mathf.Abs(Center.x - _grapplePos.x) <= 1.25f &&
                        Mathf.Abs(Center.y - _grapplePos.y) <= 1.65f)
                    {
                        int mtx = _grappleLatchedTileX;
                        int mty = _grappleLatchedTileY;
                        float mx = _grapplePos.x;
                        ReleaseGrapple();
                        EnterMinecartAt(mtx, mty, mx);
                        return;
                    }

                    Vector2 pull = dist > 0.35f ? (toHook / dist) * _grapplePullSpeed : Vector2.zero;
                    Vector2 step = pull * dt;
                    if (step.magnitude > dist) step = toHook;

                    Vector3 feet = transform.position;
                    Vector2 tryX = new Vector2(feet.x + step.x, feet.y);
                    if (!OverlapsSolid(tryX))
                        feet.x = tryX.x;
                    Vector2 tryY = new Vector2(feet.x, feet.y + step.y);
                    if (!OverlapsSolid(tryY))
                        feet.y = tryY.y;

                    transform.position = new Vector3(feet.x, feet.y, -0.1f);
                    _velocity = pull;
                    _jumpHoldTicks = 0;
                    _isGrounded = OverlapsSolid(new Vector2(feet.x, feet.y - 0.06f * GravDir));
                    ResetFallStart(feet.y);
                    return;
                }
            }

            var mount = ActiveMount;
            var wing = (mount == null || mount.canUseWings) ? _equippedWing : null;
            if (_isGrounded)
            {
                _extraJumpsRemaining = (mount == null || !mount.blockExtraJumps) ? _extraJumpCountMax : 0;
                if (mount != null)
                    _mountFlightTimer = mount.flightTimeMax / 60f;
                _wingFlightTimer = wing != null ? (wing.flyTime / 60f) : 0f;
                _rocketBootFlightTimer = _hasRocketBoots ? 0.7f : 0f;
            }

            // Double-tap A/D dash for Shield of Cthulhu / Tabi / Master Ninja Gear
            if (_dashCooldown > 0f) _dashCooldown = Mathf.Max(0f, _dashCooldown - dt);
            if (_dashActiveTimer > 0f) _dashActiveTimer = Mathf.Max(0f, _dashActiveTimer - dt);
            if (_hasDashAccessory && _dashCooldown <= 0f)
            {
                if (leftJustPressed)
                {
                    if (Time.time - _lastLeftTapTime < 0.25f)
                    {
                        _dashActiveTimer = 0.22f; _dashCooldown = 0.55f;
                        _velocity.x = -24f;
                        DustManager.SpawnColorBurst(Center, new Color(0.9f, 0.95f, 1f, 0.9f), 8, 5f);
                    }
                    _lastLeftTapTime = Time.time;
                }
                if (rightJustPressed)
                {
                    if (Time.time - _lastRightTapTime < 0.25f)
                    {
                        _dashActiveTimer = 0.22f; _dashCooldown = 0.55f;
                        _velocity.x = 24f;
                        DustManager.SpawnColorBurst(Center, new Color(0.9f, 0.95f, 1f, 0.9f), 8, 5f);
                    }
                    _lastRightTapTime = Time.time;
                }
            }

            // 1:1 Vanilla gravity, liquid viscosity, space low-gravity, Featherfall, Umbrella & Stoned modifiers
            float wellFedSpeed = HasBuff(BuffID.WellFed3) ? 1.40f : (HasBuff(BuffID.WellFed2) ? 1.30f : (HasBuff(BuffID.WellFed) ? 1.20f : 1f));
            float liquidSpeedMult = IsInHoney ? 0.35f : (IsWet ? 0.55f : 1f);
            float speedMult = liquidSpeedMult * (_hasSprintBoots ? 1.42f : 1f) * (HasBuff(BuffID.Swiftness) ? 1.25f : 1f) * wellFedSpeed * (1f + _prefixMoveSpeedBonus + ActiveArmorSet.BonusMoveSpeed);

            float spaceGravMult = TerrariaPhysics.ComputeSpaceGravityMultiplier(-transform.position.y, _world.Height);
            float gravMult = IsInHoney
                ? TerrariaPhysics.PlayerHoneyGravityMult
                : (IsWet ? TerrariaPhysics.PlayerWaterGravityMult : 1f);
            float fallCap = IsInHoney
                ? TerrariaPhysics.PlayerHoneyMaxFall
                : (IsWet ? TerrariaPhysics.PlayerWaterMaxFall : maxFallSpeed);

            gravMult *= spaceGravMult;

            if (HasBuff(BuffID.Featherfall))
            {
                if (!downHeld)
                {
                    bool slowHold = (!canControlGrav && upHeld) || (jumpHeld && _velocity.y * GravDir < 0f);
                    if (slowHold)
                    {
                        gravMult *= TerrariaPhysics.PlayerFeatherfallUpMult;
                        fallCap = Mathf.Min(fallCap, TerrariaPhysics.PlayerSlowGlideMaxFall);
                    }
                    else
                    {
                        gravMult *= TerrariaPhysics.PlayerFeatherfallNeutralMult;
                        fallCap = Mathf.Min(fallCap, TerrariaPhysics.PlayerFeatherfallNeutralMaxFall);
                    }
                }
            }

            if ((_hasUmbrellaHat || IsHoldingUmbrella()) && !downHeld)
                fallCap = Mathf.Min(fallCap, TerrariaPhysics.PlayerSlowGlideMaxFall);

            if (mount != null && mount.fallDamage < 1f && mount.jumpHeight >= 20)
                fallCap = Mathf.Max(fallCap, maxFallSpeed * 2f);

            if (HasBuff(BuffID.Stoned))
            {
                gravMult *= 2f;
                fallCap *= 2f;
            }

            float effMoveSpeed = moveSpeed * speedMult;
            float effAccel = (_isGrounded ? acceleration : acceleration * 0.72f) * (IsInHoney ? 0.5f : (IsWet ? 0.7f : 1f));
            float effJumpVel = (_hasBalloon ? TerrariaPhysics.PlayerBalloonJumpSpeed : jumpVelocity)
                               + (_hasFrogLeg ? TerrariaPhysics.PlayerFrogLegJumpBoost : 0f);
            int effJumpTicks = _hasBalloon ? TerrariaPhysics.PlayerBalloonJumpTicks : TerrariaPhysics.PlayerDefaultJumpTicks;
            if (IsInHoney)
            {
                effJumpVel *= 0.65f;
                effJumpTicks = Mathf.Max(1, Mathf.RoundToInt(effJumpTicks * 0.7f));
            }
            else if (IsWet)
            {
                effJumpVel *= 0.85f;
            }

            if (mount != null)
            {
                float mountRun = mount.dashSpeed > 0f ? mount.dashSpeed : (mount.runSpeed > 0f ? mount.runSpeed : 6f);
                effMoveSpeed = Mathf.Max(effMoveSpeed, mountRun * 2.4f * (IsWet ? 0.65f : 1f));
                if (mount.acceleration > 0f)
                    effAccel = Mathf.Max(effAccel, mount.acceleration * 180f);
                if (mount.jumpSpeed > 0f)
                    effJumpVel = Mathf.Max(effJumpVel, mount.jumpSpeed * TerrariaPhysics.VelocityScale);
                if (mount.jumpHeight > 0)
                    effJumpTicks = Mathf.Max(effJumpTicks, mount.jumpHeight);
            }
            else if (wing != null && !_isGrounded && wing.accRunSpeedOverride > 0f)
            {
                effMoveSpeed = Mathf.Max(effMoveSpeed, wing.accRunSpeedOverride * 2.5f);
                effAccel *= Mathf.Max(1f, wing.accRunAccelerationMult);
            }

            bool wingHovering = wing != null && wing.hasDownHoverStats && !_isGrounded && jumpHeld && downHeld && _wingFlightTimer > 0f;
            if (wingHovering)
            {
                float hoverSpd = wing.downHoverSpeedOverride > 0f ? wing.downHoverSpeedOverride * 2.5f : effMoveSpeed * 1.4f;
                effMoveSpeed = Mathf.Max(effMoveSpeed, hoverSpd);
                effAccel *= Mathf.Max(1f, wing.downHoverAccelerationMult * 0.35f);
            }

            if (!IsInMinecart && _dashActiveTimer <= 0f)
            {
                float targetVx = inputX * effMoveSpeed;
                _velocity.x = Mathf.MoveTowards(_velocity.x, targetVx, effAccel * dt);
            }

            Vector2 curFeetPos = transform.position;
            if (_minecartExitCooldown > 0f)
                _minecartExitCooldown = Mathf.Max(0f, _minecartExitCooldown - dt);

            if (GravDir > 0 && downHeld && _isGrounded && IsStandingOnPlatform(curFeetPos))
                _dropThroughTimer = 0.18f;
            else if (_dropThroughTimer > 0f)
                _dropThroughTimer -= dt;

            bool wantsJump = jumpPressed || (((mount != null && mount.constantJump) || _hasFrogLeg) && jumpHeld && _isGrounded);
            bool usingWingOrRocket = false;
            bool holdingVanillaJump = false;

            if (!IsInMinecart)
            {
                if (!jumpHeld)
                    _jumpHoldTicks = 0;

                if (mount != null && mount.usesHover)
                {
                    float inputY = (jumpHeld ? 1f : 0f) - (downHeld ? 1f : 0f);
                    _velocity.y = Mathf.MoveTowards(_velocity.y, inputY * effMoveSpeed * 0.85f, effAccel * dt);
                    _isGrounded = false;
                    _jumpHoldTicks = 0;
                    ResetFallStart(curFeetPos.y);
                }
                else if (wingHovering)
                {
                    _wingFlightTimer = Mathf.Max(0f, _wingFlightTimer - dt * 0.5f);
                    _velocity.y = Mathf.MoveTowards(_velocity.y, 0f, gravity * 1.6f * dt);
                    _jumpHoldTicks = 0;
                    usingWingOrRocket = true;
                    ResetFallStart(curFeetPos.y);
                }
                else if (mount != null && mount.flightTimeMax > 0 && jumpHeld && !_isGrounded && _mountFlightTimer > 0f && _jumpHoldTicks <= 0)
                {
                    _mountFlightTimer = Mathf.Max(0f, _mountFlightTimer - dt);
                    _velocity.y = Mathf.MoveTowards(_velocity.y, GravDir * effJumpVel * 0.82f, gravity * 1.15f * dt);
                    usingWingOrRocket = true;
                    ResetFallStart(curFeetPos.y);
                }
                else if (wantsJump && _isGrounded)
                {
                    _velocity.y = GravDir * effJumpVel;
                    _jumpHoldTicks = Mathf.Max(0, effJumpTicks - 1);
                    _isGrounded = false;
                    holdingVanillaJump = true;
                    ResetFallStart(curFeetPos.y);
                    SoundManager.PlayJump(false);
                }
                else if (jumpPressed && _hasFlipper && (IsWet || IsInHoney))
                {
                    _velocity.y = GravDir * effJumpVel * 0.72f;
                    _jumpHoldTicks = Mathf.Max(0, Mathf.RoundToInt(effJumpTicks * 0.45f) - 1);
                    _isGrounded = false;
                    holdingVanillaJump = true;
                    ResetFallStart(curFeetPos.y);
                    SoundManager.PlayJump(false);
                }
                else if (jumpPressed && !_isGrounded && _extraJumpsRemaining > 0)
                {
                    _extraJumpsRemaining--;
                    _velocity.y = GravDir * effJumpVel;
                    _jumpHoldTicks = Mathf.Max(0, Mathf.RoundToInt(effJumpTicks * 0.75f) - 1);
                    holdingVanillaJump = true;
                    ResetFallStart(curFeetPos.y);
                    SoundManager.PlayJump(true);
                    DustManager.SpawnColorBurst(transform.position, new Color(0.95f, 0.97f, 1f, 0.9f), 8, 4f);
                }
                else if (jumpHeld && _jumpHoldTicks > 0 && !_isGrounded)
                {
                    // 1:1 Vanilla Player.JumpMovement: sustain constant upward velocity for jumpHeight ticks without gravity
                    _velocity.y = GravDir * effJumpVel;
                    _jumpHoldTicks--;
                    holdingVanillaJump = true;
                }
                else if (wing != null && jumpHeld && !_isGrounded)
                {
                    if (_wingFlightTimer > 0f)
                    {
                        _wingFlightTimer = Mathf.Max(0f, _wingFlightTimer - dt);
                        _velocity.y = Mathf.MoveTowards(_velocity.y, GravDir * 18.5f, gravity * 1.35f * dt);
                        usingWingOrRocket = true;
                        ResetFallStart(curFeetPos.y);
                    }
                    else if (_velocity.y * GravDir < -TerrariaPhysics.PlayerSlowGlideMaxFall)
                    {
                        // Vanilla wing slow-fall glide when flight time is exhausted
                        _velocity.y = -GravDir * TerrariaPhysics.PlayerSlowGlideMaxFall;
                        usingWingOrRocket = true;
                        ResetFallStart(curFeetPos.y);
                    }
                }
                else if (_hasRocketBoots && jumpHeld && !_isGrounded && _rocketBootFlightTimer > 0f)
                {
                    _rocketBootFlightTimer = Mathf.Max(0f, _rocketBootFlightTimer - dt);
                    _velocity.y = Mathf.MoveTowards(_velocity.y, GravDir * 17.5f, gravity * 1.25f * dt);
                    usingWingOrRocket = true;
                    ResetFallStart(curFeetPos.y);
                }

                if ((mount == null || !mount.usesHover) && !usingWingOrRocket && !holdingVanillaJump)
                {
                    float effGrav = gravity * gravMult;
                    if (GravDir > 0)
                        _velocity.y = Mathf.Max(-fallCap, _velocity.y - effGrav * dt);
                    else
                        _velocity.y = Mathf.Min(fallCap, _velocity.y + effGrav * dt);
                }
            }

            Vector2 pos = transform.position;
            bool wasGrounded = _isGrounded;

            // Shimmer phasing: fall straight through solid tiles until open air pocket, with anti-burial safeguard
            if (HasBuff(BuffID.Shimmer))
            {
                _velocity.x = 0f;
                _velocity.y = -8.5f;
                _jumpHoldTicks = 0;
                GravDir = 1;
                pos.y = Mathf.Clamp(pos.y + _velocity.y * dt, -(_world.Height - 4f), -2f);
                transform.position = new Vector3(pos.x, pos.y, -0.1f);
                ResetFallStart(pos.y);

                bool hitBottom = pos.y <= -(_world.Height - 5f);
                bool expiring = false;
                for (int i = 0; i < MaxBuffs; i++)
                    if (BuffType[i] == BuffID.Shimmer && BuffTime[i] <= 0.12f) expiring = true;

                if ((!IsInShimmer && !OverlapsSolid(pos)) || hitBottom || expiring)
                {
                    if (OverlapsSolid(pos))
                    {
                        int curTx = WorldMap.WorldToTileX(pos.x);
                        int curTy = WorldMap.WorldToTileY(pos.y);
                        bool rescued = false;
                        for (int ry = curTy; ry >= 4; ry--)
                        {
                            Vector2 cand = new Vector2(pos.x, -ry);
                            if (!OverlapsSolid(cand))
                            {
                                transform.position = new Vector3(cand.x, cand.y, -0.1f);
                                ResetFallStart(cand.y);
                                rescued = true;
                                break;
                            }
                        }
                        if (!rescued)
                            TeleportToSpawn();
                    }
                    for (int i = MaxBuffs - 1; i >= 0; i--)
                        if (BuffType[i] == BuffID.Shimmer) RemoveBuffAt(i);
                    _shimmerExitCooldown = 1.25f;
                    _velocity.y = 0f;
                }
                return;
            }

            // 1:1 Vanilla Minecart TrackCollision, bumpers, slope tracking & off-track auto-dismount
            // Note: Vanilla Player.Update never auto-mounts by walking/standing onto rails; mounting requires QuickMount (R), TileInteractionsUse (Right-Click / E), or Grapple (F).
            bool spaceJumpPressed = spaceDown;

            if (IsInMinecart)
            {
                float cartInputX = TerrariaInput.HorizontalAxisRaw();
                if (Mathf.Abs(_virtualMoveX) > 0.05f) cartInputX = _virtualMoveX;

                MinecartSystem.StepMinecart(
                    _world,
                    ref pos,
                    ref _velocity,
                    cartInputX,
                    upHeld,
                    downHeld,
                    spaceJumpPressed,
                    wasGrounded,
                    IsOnTrack,
                    dt,
                    ref _minecartJumpTimer,
                    ref _minecartWrongGroundTimer,
                    out MinecartStepResult mcRes);

                IsOnTrack = mcRes.OnTrack;
                IsOnWrongGround = mcRes.OnWrongGround;
                _minecartSlopeDeg = mcRes.SlopeDeg;

                if (mcRes.HitBouncyBumper)
                {
                    if (Mathf.Abs(_velocity.x) > 0.1f) SetFacing(_velocity.x > 0f ? 1 : -1);
                    SoundManager.PlayDig(true);
                    DustManager.SpawnColorBurst(pos + new Vector2(0f, 0.2f), new Color(1f, 0.55f, 0.85f, 0.9f), 6, 3.5f);
                }
                else if (mcRes.HitBumper)
                {
                    SoundManager.PlayDig(false);
                }

                if (mcRes.Jumped)
                {
                    _isGrounded = false;
                    wasGrounded = false;
                    ResetFallStart(pos.y);
                    SoundManager.PlayJump(false);
                }

                if (IsOnTrack)
                {
                    _isGrounded = true;
                    wasGrounded = true;
                    ResetFallStart(pos.y);
                    if (Mathf.Abs(_velocity.x) > 0.1f) SetFacing(_velocity.x > 0f ? 1 : -1);
                    if (Mathf.Abs(_velocity.x) > 8f && UnityEngine.Random.value < 0.25f)
                        DustManager.SpawnColorBurst(pos + new Vector2(-_facing * 0.4f, 0.15f), new Color(1f, 0.78f, 0.28f, 0.9f), 1, 2.5f);
                }
                else
                {
                    _velocity.y = Mathf.Max(-fallCap, _velocity.y - gravity * gravMult * dt);
                }
            }

            // Anti-trap/anti-sink safeguard: if feet ever overlap a solid tile (actuated close, lag, slope corner), pop upward/clear
            if (OverlapsSolid(pos))
                ResolveTileOverlap(ref pos);

            // Horizontal move + vanilla slope climb + 1-tile Terraria auto-step
            float targetX = pos.x + _velocity.x * dt;
            if (!OverlapsSolid(new Vector2(targetX, pos.y)))
            {
                pos.x = targetX;
                if (GravDir > 0 && wasGrounded && _velocity.y <= 0f)
                {
                    float maxStick = Mathf.Max(0.2f, Mathf.Abs(_velocity.x * dt) * 1.25f + 0.08f);
                    if (TryFindFloorInRange(pos.x, pos.y + 0.02f, pos.y - maxStick, out float stickY) &&
                        !OverlapsSolid(new Vector2(pos.x, stickY)))
                    {
                        pos.y = stickY;
                    }
                }
            }
            else if (GravDir > 0 &&
                     TryFindSlopeOrStepY(targetX, pos.y, wasGrounded ? 1.05f : 0.55f, out float climbY) &&
                     !OverlapsSolid(new Vector2(targetX, climbY)))
            {
                pos.x = targetX;
                pos.y = climbY;
            }
            else
            {
                _velocity.x = 0f;
            }

            // Swept vertical move (respects GravDir=+1 floor landing and GravDir=-1 inverted ceiling landing)
            float targetY = pos.y + _velocity.y * dt;
            float xL = pos.x - HalfWidth + 0.04f;
            float xR = pos.x + HalfWidth - 0.04f;
            int minX = WorldMap.WorldToTileX(xL);
            int maxX = WorldMap.WorldToTileX(xR);

            bool movingDown = _velocity.y < 0f || (_velocity.y == 0f && GravDir > 0);
            if (movingDown)
            {
                bool hitFloor = false;
                float bestFloorY = float.NegativeInfinity;
                int startTy = WorldMap.WorldToTileY(pos.y + 0.5f);
                int endTy = WorldMap.WorldToTileY(targetY - 0.02f);

                for (int ty = startTy; ty <= endTy; ty++)
                {
                    for (int tx = minX; tx <= maxX; tx++)
                    {
                        if (TileRules.IsSolid(_world, tx, ty))
                        {
                            GetTileVerticalBounds(tx, ty, xL, xR, out float floorY, out float ceilY);
                            if ((floorY <= pos.y + 0.15f && floorY >= targetY - 0.02f && floorY > bestFloorY) ||
                                (pos.y < floorY && pos.y + Height > ceilY && floorY - pos.y <= 0.65f && floorY > bestFloorY))
                            {
                                bestFloorY = floorY;
                                hitFloor = true;
                            }
                        }
                        else if (GravDir > 0 && _dropThroughTimer <= 0f && pos.y >= -ty - 0.12f && TileRules.IsSolidTop(_world, tx, ty))
                        {
                            float platY = -ty;
                            if (platY <= pos.y + 0.15f && platY >= targetY - 0.02f && platY > bestFloorY)
                            {
                                bestFloorY = platY;
                                hitFloor = true;
                            }
                        }
                    }
                }

                if (hitFloor)
                {
                    pos.y = bestFloorY;
                    _velocity.y = 0f;
                    if (GravDir > 0)
                    {
                        _isGrounded = true;
                        if (!wasGrounded)
                            ResolveLandingFallDamage(pos.y);
                        else
                            ResetFallStart(pos.y);
                    }
                    else
                    {
                        // Under inverted gravity, hitting floor acts as bumping head
                        _jumpHoldTicks = 0;
                        _isGrounded = false;
                    }
                }
                else
                {
                    pos.y = targetY;
                    _isGrounded = false;
                }
            }
            else
            {
                bool hitCeil = false;
                float bestCeilY = float.PositiveInfinity;
                int startTy = WorldMap.WorldToTileY(pos.y + Height - 0.02f);
                int endTy = WorldMap.WorldToTileY(targetY + Height + (GravDir < 0 ? 0.04f : 0.02f));

                for (int ty = startTy; ty >= endTy; ty--)
                {
                    for (int tx = minX; tx <= maxX; tx++)
                    {
                        if (TileRules.IsSolid(_world, tx, ty))
                        {
                            GetTileVerticalBounds(tx, ty, xL, xR, out float floorY, out float ceilY);
                            bool ceilContact = GravDir < 0
                                ? (ceilY >= pos.y + Height - 0.15f && targetY + Height >= ceilY - 0.02f && ceilY < bestCeilY)
                                : (pos.y < floorY - 0.01f && targetY + Height > ceilY + 0.005f && ceilY < bestCeilY);
                            if (ceilContact)
                            {
                                bestCeilY = ceilY;
                                hitCeil = true;
                            }
                        }
                    }
                }

                if (hitCeil)
                {
                    pos.y = Mathf.Min(pos.y, bestCeilY - Height);
                    _velocity.y = 0f;
                    if (GravDir < 0)
                    {
                        _isGrounded = true;
                        if (!wasGrounded)
                            ResolveLandingFallDamage(pos.y);
                        else
                            ResetFallStart(pos.y);
                    }
                    else
                    {
                        _jumpHoldTicks = 0;
                        _isGrounded = false;
                    }
                }
                else
                {
                    pos.y = targetY;
                    _isGrounded = false;
                }
            }

            // Track highest apex (in gravity-opposite direction) while airborne for accurate vanilla fallStart
            if (!_isGrounded)
            {
                if (!_hasFallStart)
                {
                    ResetFallStart(pos.y);
                }
                else
                {
                    float curTileY = -pos.y;
                    if (GravDir > 0 && curTileY < _fallStartTileY)
                        _fallStartTileY = curTileY;
                    else if (GravDir < 0 && curTileY > _fallStartTileY)
                        _fallStartTileY = curTileY;
                }
            }

            if (IsInMinecart)
            {
                if (IsOnTrack && !(_minecartJumpTimer > 0f && _velocity.y > 0f))
                {
                    int newTx = WorldMap.WorldToTileX(pos.x);
                    int baseTy = WorldMap.WorldToTileY(pos.y + 0.5f);
                    bool stillOnTrack = false;
                    int[] dyOrder = upHeld ? new[] { -1, 0, 1 } : (downHeld ? new[] { 1, 0, -1 } : new[] { 0, -1, 1 });
                    for (int k = 0; k < dyOrder.Length; k++)
                    {
                        int nty = baseTy + dyOrder[k];
                        if (!MinecartSystem.IsTrack(_world, newTx, nty)) continue;
                        MinecartSystem.ComputeTrackSurfaceY(_world, newTx, nty, pos.x, out float newTrackY, out float newSlopeDeg, out _, out _);
                        if (Mathf.Abs(pos.y - newTrackY) <= 0.85f)
                        {
                            pos.y = newTrackY;
                            _velocity.y = 0f;
                            _isGrounded = true;
                            ResetFallStart(pos.y);
                            _minecartSlopeDeg = newSlopeDeg;
                            stillOnTrack = true;
                            break;
                        }
                    }
                    IsOnTrack = stillOnTrack;
                    if (!stillOnTrack) _minecartSlopeDeg = 0f;
                }

                MinecartSystem.EvaluatePostCollision(
                    IsOnTrack,
                    _isGrounded,
                    leftJustPressed,
                    rightJustPressed,
                    dt,
                    ref _velocity,
                    ref _minecartWrongGroundTimer,
                    out bool shouldDismountCart,
                    out bool isWrongGround);

                IsOnWrongGround = isWrongGround;
                if (shouldDismountCart)
                    DismountMinecart();
            }

            // Auto-restore gravity when hitting top world sky ceiling under inverted gravity
            if (GravDir < 0 && pos.y >= -2.5f)
            {
                GravDir = 1;
                _velocity.y = 0f;
                _jumpHoldTicks = 0;
                ResetFallStart(pos.y);
            }

            pos.x = Mathf.Clamp(pos.x, 1f, _world.Width - 1f);
            pos.y = Mathf.Clamp(pos.y, -(_world.Height - 2f), -1f);
            transform.position = new Vector3(pos.x, pos.y, -0.1f);

            int ftx = WorldMap.WorldToTileX(pos.x);
            int fty = WorldMap.WorldToTileY(pos.y + 0.12f);
            if (_world.InBounds(ftx, fty) && _world.IsActive(ftx, fty))
            {
                ushort ft = _world.GetTileType(ftx, fty);
                if (ft == TileID.PressurePlates || ft == TileID.WeightedPressurePlate)
                {
                    if (ftx != _lastPlateX || fty != _lastPlateY)
                    {
                        _lastPlateX = ftx;
                        _lastPlateY = fty;
                        WiringSystem.HitSwitch(_world, ftx, fty, this);
                    }
                }
                else
                {
                    _lastPlateX = int.MinValue;
                    _lastPlateY = int.MinValue;
                }
            }
            else
            {
                _lastPlateX = int.MinValue;
                _lastPlateY = int.MinValue;
            }
        }

        private void GetTileVerticalBounds(int tx, int ty, float xL, float xR, out float floorY, out float ceilY)
        {
            if (_world.IsHalfBrick(tx, ty))
            {
                floorY = -ty - 0.5f;
                ceilY = -(ty + 1f);
                return;
            }

            byte slope = _world.GetSlope(tx, ty);
            if (slope == 0)
            {
                floorY = -ty;
                ceilY = -(ty + 1f);
                return;
            }

            float u0 = Mathf.Clamp01(Mathf.Max(tx, xL) - tx);
            float u1 = Mathf.Clamp01(Mathf.Min(tx + 1f, xR) - tx);
            switch (slope)
            {
                case 1: // ◣: high at left (u=0 -> -ty), low at right (u=1 -> -ty-1)
                    floorY = -ty - u0;
                    ceilY = -(ty + 1f);
                    break;
                case 2: // ◢: low at left (u=0 -> -ty-1), high at right (u=1 -> -ty)
                    floorY = -ty - (1f - u1);
                    ceilY = -(ty + 1f);
                    break;
                case 3: // ◤: flat top, bottom rises from -ty-1 (u=0) to -ty (u=1)
                    floorY = -ty;
                    ceilY = -(ty + 1f) + u0;
                    break;
                default: // 4 ◥: flat top, bottom falls from -ty (u=0) to -ty-1 (u=1)
                    floorY = -ty;
                    ceilY = -(ty + 1f) + (1f - u1);
                    break;
            }
        }

        private bool TryFindSlopeOrStepY(float targetX, float curY, float maxClimb, out float climbY)
        {
            climbY = curY;
            float xL = targetX - HalfWidth + 0.04f;
            float xR = targetX + HalfWidth - 0.04f;
            int minX = WorldMap.WorldToTileX(xL);
            int maxX = WorldMap.WorldToTileX(xR);
            int minY = WorldMap.WorldToTileY(curY + Height - 0.02f);
            int maxY = WorldMap.WorldToTileY(curY + 0.01f);

            float needed = curY;
            bool found = false;
            for (int tx = minX; tx <= maxX; tx++)
            {
                for (int ty = minY; ty <= maxY; ty++)
                {
                    if (!TileRules.IsSolid(_world, tx, ty)) continue;
                    GetTileVerticalBounds(tx, ty, xL, xR, out float floorY, out float ceilY);
                    if (curY < floorY - 0.005f && curY + Height > ceilY + 0.01f)
                    {
                        if (floorY - curY > maxClimb) return false;
                        if (floorY > needed)
                        {
                            needed = floorY;
                            found = true;
                        }
                    }
                }
            }
            if (!found) return false;
            climbY = needed;
            return true;
        }

        private bool TryFindFloorInRange(float x, float maxY, float minY, out float bestFloorY)
        {
            bestFloorY = float.NegativeInfinity;
            float xL = x - HalfWidth + 0.04f;
            float xR = x + HalfWidth - 0.04f;
            int tx0 = WorldMap.WorldToTileX(xL);
            int tx1 = WorldMap.WorldToTileX(xR);
            int ty0 = WorldMap.WorldToTileY(maxY + 0.5f);
            int ty1 = WorldMap.WorldToTileY(minY - 0.05f);

            bool found = false;
            for (int ty = ty0; ty <= ty1; ty++)
            {
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    if (TileRules.IsSolid(_world, tx, ty))
                    {
                        GetTileVerticalBounds(tx, ty, xL, xR, out float floorY, out _);
                        if (floorY <= maxY && floorY >= minY && floorY > bestFloorY)
                        {
                            bestFloorY = floorY;
                            found = true;
                        }
                    }
                    else if (_dropThroughTimer <= 0f && TileRules.IsSolidTop(_world, tx, ty))
                    {
                        float platY = -ty;
                        if (platY <= maxY && platY >= minY && platY > bestFloorY)
                        {
                            bestFloorY = platY;
                            found = true;
                        }
                    }
                }
            }
            return found;
        }

        private bool IsStandingOnPlatform(Vector2 feetPos)
        {
            if (_world == null) return false;
            float xL = feetPos.x - HalfWidth + 0.04f;
            float xR = feetPos.x + HalfWidth - 0.04f;
            int minX = WorldMap.WorldToTileX(xL);
            int maxX = WorldMap.WorldToTileX(xR);
            int ty = WorldMap.WorldToTileY(feetPos.y - 0.08f);
            for (int tx = minX; tx <= maxX; tx++)
            {
                if (!TileRules.IsSolid(_world, tx, ty) && TileRules.IsSolidTop(_world, tx, ty))
                    return true;
            }
            return false;
        }

        private void ResolveTileOverlap(ref Vector2 pos)
        {
            for (float lift = 0.1f; lift <= 2.2f; lift += 0.2f)
            {
                Vector2 upCand = new Vector2(pos.x, pos.y + lift);
                if (!OverlapsSolid(upCand))
                {
                    pos = upCand;
                    if (_velocity.y < 0f) _velocity.y = 0f;
                    return;
                }
            }
            for (float dx = 0.25f; dx <= 1.25f; dx += 0.25f)
            {
                Vector2 rightCand = new Vector2(pos.x + dx, pos.y);
                if (!OverlapsSolid(rightCand)) { pos = rightCand; return; }
                Vector2 leftCand = new Vector2(pos.x - dx, pos.y);
                if (!OverlapsSolid(leftCand)) { pos = leftCand; return; }
            }
        }

        private bool OverlapsSolid(Vector2 feetPos)
        {
            float xL = feetPos.x - HalfWidth + 0.04f;
            float xR = feetPos.x + HalfWidth - 0.04f;
            int minX = WorldMap.WorldToTileX(xL);
            int maxX = WorldMap.WorldToTileX(xR);
            int minY = WorldMap.WorldToTileY(feetPos.y + Height - 0.02f);
            int maxY = WorldMap.WorldToTileY(feetPos.y + 0.02f);

            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    if (!TileRules.IsSolid(_world, x, y)) continue;
                    GetTileVerticalBounds(x, y, xL, xR, out float floorY, out float ceilY);
                    if (feetPos.y < floorY - 0.01f && (feetPos.y + Height) > ceilY + 0.01f)
                        return true;
                }
            }
            return false;
        }

        private void CollectNearbyDrops(float dt)
        {
            if (_inventory == null) return;
            Vector2 center = Center;
            for (int i = WorldItemDrop.ActiveDrops.Count - 1; i >= 0; i--)
            {
                WorldItemDrop drop = WorldItemDrop.ActiveDrops[i];
                if (drop == null || !drop.CanBePickedUp) continue;

                if (!_inventory.CanAcceptAny(drop.ItemId))
                    continue;

                float dist = Vector2.Distance(center, drop.transform.position);
                if (dist < 1.15f)
                {
                    int left = _inventory.AddItem(drop.ItemId, drop.Stack);
                    if (left < drop.Stack)
                    {
                        int picked = drop.Stack - left;
                        bool isCoin = drop.ItemId == ItemID.CopperCoin || drop.ItemId == ItemID.SilverCoin ||
                                      drop.ItemId == ItemID.GoldCoin || drop.ItemId == ItemID.PlatinumCoin;
                        if (isCoin) SoundManager.PlayCoin();
                        else SoundManager.PlayGrab();
                        TerrariaMod.UI.PopupTextManager.SpawnPickup(drop.ItemId, picked, Center);
                    }
                    if (left <= 0)
                        Destroy(drop.gameObject);
                    else if (left < drop.Stack)
                        drop.SetStack(left);
                }
                else if (dist < 6.0f)
                {
                    drop.PullToward(center, dt);
                }
            }
        }

        private void BuildCharacterVisuals()
        {
            if (_visualRoot != null) return;

            _visualRoot = new GameObject("Visuals").transform;
            _visualRoot.SetParent(transform, false);
            _visualRoot.localPosition = Vector3.zero;

            _riderRoot = new GameObject("RiderRoot").transform;
            _riderRoot.SetParent(_visualRoot, false);
            _riderRoot.localPosition = Vector3.zero;

            _bobRoot = new GameObject("BobRoot").transform;
            _bobRoot.SetParent(_riderRoot, false);
            _bobRoot.localPosition = Vector3.zero;

            // Render order: legs/shoes (10..12) sit inside minecart (13); torso/head/arms (14..24) remain visible above cart rim
            _backHandSr = CreateLayerRenderer("BackHand", _bobRoot, 8);
            _backSleeveSr = CreateLayerRenderer("BackSleeve", _bobRoot, 9);
            _legsSr = CreateLayerRenderer("Legs", _riderRoot, 10);
            _shoesSr = CreateLayerRenderer("Shoes", _riderRoot, 11);
            _armorLegsSr = CreateLayerRenderer("ArmorLegs", _riderRoot, 12);
            _minecartSr = CreateLayerRenderer("MinecartMount", _visualRoot, 13);
            _minecartSr.enabled = false;
            _underTorsoSr = CreateLayerRenderer("UnderTorso", _bobRoot, 14);
            _torsoSr = CreateLayerRenderer("Torso", _bobRoot, 15);
            _headSr = CreateLayerRenderer("Head", _riderRoot, 16);
            _eyeWhiteSr = CreateLayerRenderer("EyeWhite", _riderRoot, 17);
            _eyeIrisSr = CreateLayerRenderer("EyeIris", _riderRoot, 18);
            _hairSr = CreateLayerRenderer("Hair", _bobRoot, 19);

            _heldPivot = new GameObject("HeldItemPivot").transform;
            _heldPivot.SetParent(_bobRoot, false);
            _heldPivot.localPosition = new Vector3(0.35f, 1.55f, -0.05f);

            var heldGo = new GameObject("HeldItem");
            heldGo.transform.SetParent(_heldPivot, false);
            heldGo.transform.localPosition = new Vector3(0.45f, 0.45f, 0f);
            _heldItemSr = heldGo.AddComponent<SpriteRenderer>();
            _heldItemSr.sortingOrder = 20;

            _frontArmSkinSr = CreateLayerRenderer("FrontArmSkin", _bobRoot, 21);
            _frontSleeveSr = CreateLayerRenderer("FrontSleeve", _bobRoot, 22);
            _frontHandSr = CreateLayerRenderer("FrontHand", _bobRoot, 23);
            _armorHeadSr = CreateLayerRenderer("ArmorHead", _riderRoot, 24);
            _armorLegsSr.enabled = false;
            _armorHeadSr.enabled = false;

            if (_catalog != null)
            {
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_0"), _headFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_1"), _eyeWhiteFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_2"), _eyeIrisFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_10"), _legFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_12"), _shoeFrames);
                SliceMinecartFrames(LoadExtraPlayerTexture("Mount_Minecart"), _minecartFrames);

                _underTorsoSprite = SliceCell(_catalog.GetPlayerTexture("Player_0_6"), 0, 0);
                _torsoSprite = SliceCell(_catalog.GetPlayerTexture("Player_0_3"), 0, 0);
                _hairSprite = SliceCell(_catalog.GetPlayerTexture("Player_Hair_1"), 0, 0);

                _frontArmSkinGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_7"), 9, 4);
                _frontSleeveGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_4"), 9, 4);
                _frontHandGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_5"), 9, 4);
                _backSleeveGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_8"), 9, 4);
                _backHandGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_9"), 9, 4);
            }

            Color skinCol = new Color(1f, 0.82f, 0.69f, 1f);
            Color shirtCol = new Color(0.76f, 0.45f, 0.33f, 1f);
            Color underCol = new Color(0.61f, 0.33f, 0.25f, 1f);
            Color pantsCol = new Color(0.25f, 0.37f, 0.65f, 1f);
            Color shoeCol = new Color(0.30f, 0.22f, 0.18f, 1f);
            Color hairCol = new Color(0.71f, 0.37f, 0.18f, 1f);
            Color eyeCol = new Color(0.20f, 0.30f, 0.52f, 1f);

            _backHandSr.color = skinCol;
            _backSleeveSr.color = underCol;
            _legsSr.color = pantsCol;
            _shoesSr.color = shoeCol;
            _underTorsoSr.color = underCol;
            _torsoSr.color = shirtCol;
            _headSr.color = skinCol;
            _eyeWhiteSr.color = Color.white;
            _eyeIrisSr.color = eyeCol;
            _hairSr.color = hairCol;
            _frontArmSkinSr.color = skinCol;
            _frontSleeveSr.color = shirtCol;
            _frontHandSr.color = skinCol;

            _underTorsoSr.sprite = _underTorsoSprite;
            _torsoSr.sprite = _torsoSprite;
            _hairSr.sprite = _hairSprite;
        }

        private SpriteRenderer CreateLayerRenderer(string layerName, Transform parent, int order)
        {
            var go = new GameObject(layerName);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = order;
            return sr;
        }

        private static void SliceVerticalFrames(Texture2D tex, List<Sprite> dst)
        {
            dst.Clear();
            if (tex == null) return;
            int rows = (tex.height + 55) / 56;
            for (int r = 0; r < rows; r++)
                dst.Add(SliceCell(tex, 0, r));
        }

        private static Sprite[,] SliceSheetGrid(Texture2D tex, int cols, int rows)
        {
            var grid = new Sprite[cols, rows];
            if (tex == null) return grid;
            for (int c = 0; c < cols; c++)
                for (int r = 0; r < rows; r++)
                    grid[c, r] = SliceCell(tex, c, r);
            return grid;
        }

        private static Sprite SliceCell(Texture2D tex, int col, int row)
        {
            if (tex == null) return null;
            int x = col * 40;
            int yFromTop = row * 56;
            if (x < 0 || x + 40 > tex.width || yFromTop >= tex.height) return null;
            int h = Mathf.Min(56, tex.height - yFromTop);
            int yFromBot = tex.height - yFromTop - h;
            if (yFromBot < 0 || h <= 0) return null;
            // Align shoe-bottom pixel row (y=54 from cell top) cleanly to local y=0
            float pivotY = Mathf.Clamp01((h - 54f) / h);
            return Sprite.Create(tex, new Rect(x, yFromBot, 40, h), new Vector2(0.5f, pivotY), 16f);
        }

        private void RefreshHeldItemSprite()
        {
            if (_heldItemSr == null || _inventory == null || _catalog == null) return;
            var slot = _inventory.SelectedSlot;
            _heldItemSr.sprite = slot.IsEmpty ? null : _catalog.GetItemSprite(slot.itemId);
            var def = _inventory.GetSelectedItemDef();
            bool smallBlock = def != null && (def.createTile >= 0 || def.createWall > 0) && def.pick <= 0 && def.axe <= 0;
            bool holdFront = def != null && (def.holdStyle == 1 || def.createTile == TileID.Torches);
            float itemScale = (smallBlock && !holdFront) ? 0.65f : (def != null && def.scale > 0.05f ? def.scale : 1f);
            _heldItemSr.transform.localScale = new Vector3(itemScale, itemScale, 1f);

            // Anchor bottom-left handle of the held sprite directly at _heldPivot (player's palm)
            if (_heldItemSr.sprite != null)
            {
                Vector3 ext = _heldItemSr.sprite.bounds.extents;
                if (def != null && def.useStyle == 5 && def.useAmmo > 0)
                    _heldItemSr.transform.localPosition = new Vector3(ext.x * itemScale * 0.4f, 0f, 0f);
                else
                    _heldItemSr.transform.localPosition = new Vector3(ext.x * itemScale * 0.78f, ext.y * itemScale * 0.78f, 0f);
            }
            _heldItemSr.enabled = _heldItemSr.sprite != null && (_swingTimer > 0f || holdFront);
        }

        private void UpdateVisuals(float dt)
        {
            if (_visualRoot == null) return;
            if (IsDead)
            {
                _visualRoot.gameObject.SetActive(false);
                return;
            }
            _visualRoot.gameObject.SetActive(_immuneTimer <= 0f || ((int)(_immuneTimer * 18f) & 1) == 0);
            _visualRoot.localScale = new Vector3(_facing, GravDir, 1f);
            _visualRoot.localPosition = new Vector3(0f, GravDir < 0 ? Height : 0f, 0f);

            int bodyRow = 0;
            int frontArmCol = 2, frontArmRow = 0;
            int backArmCol = 2, backArmRow = 0;

            if (IsInMinecart)
            {
                bodyRow = 0;
                frontArmCol = 2; frontArmRow = 0;
                backArmCol = 2; backArmRow = 0;
            }
            else if (!_isGrounded)
            {
                bodyRow = 5;
                frontArmCol = 2; frontArmRow = 1;
                backArmCol = 2; backArmRow = 1;
            }
            else if (Mathf.Abs(_velocity.x) > 0.35f)
            {
                _walkAnimTime += dt * Mathf.Abs(_velocity.x) * 1.45f;
                int walkStep = (int)_walkAnimTime % 14;
                bodyRow = 6 + walkStep;

                // Alternate swinging arm frames smoothly across forward/back stride phases
                if (bodyRow >= 7 && bodyRow <= 9)
                {
                    frontArmCol = 7;
                    backArmCol = 8;
                }
                else if (bodyRow >= 14 && bodyRow <= 16)
                {
                    frontArmCol = 8;
                    backArmCol = 7;
                }
            }
            else
            {
                _walkAnimTime = 0f;
                bodyRow = 0;
            }

            // Rows 7..9 and 14..16 shift head 2px higher inside Player_0_0..0_2; sync torso/hair/arms
            bool bobUp = (bodyRow >= 7 && bodyRow <= 9) || (bodyRow >= 14 && bodyRow <= 16);
            _bobRoot.localPosition = new Vector3(0f, bobUp ? (2f / 16f) : 0f, 0f);

            if (_swingTimer > 0f)
            {
                _swingTimer = Mathf.Max(0f, _swingTimer - dt);
                float t = 1f - (_swingTimer / _swingDuration);
                UpdateSwingPose(t, out frontArmCol, out frontArmRow);
                _heldItemSr.enabled = _heldItemSr.sprite != null;
            }
            else
            {
                var def = _inventory != null ? _inventory.GetSelectedItemDef() : null;
                bool holdFront = def != null && (def.holdStyle == 1 || def.createTile == TileID.Torches);
                if (holdFront && _heldItemSr.sprite != null)
                {
                    frontArmCol = 5;
                    frontArmRow = 0;
                    _heldPivot.localPosition = new Vector3(0.56f, 1.38f, -0.05f);
                    _heldPivot.localRotation = Quaternion.Euler(0f, 0f, -15f);
                    _heldItemSr.enabled = true;
                }
                else
                {
                    _heldPivot.localRotation = Quaternion.identity;
                    _heldItemSr.enabled = false;
                }
            }

            SetListFrame(_headSr, _headFrames, bodyRow);
            SetListFrame(_eyeWhiteSr, _eyeWhiteFrames, bodyRow);
            SetListFrame(_eyeIrisSr, _eyeIrisFrames, bodyRow);
            SetListFrame(_legsSr, _legFrames, bodyRow);
            SetListFrame(_shoesSr, _shoeFrames, bodyRow);

            SetGridFrame(_frontArmSkinSr, _frontArmSkinGrid, frontArmCol, frontArmRow);
            SetGridFrame(_frontSleeveSr, _frontSleeveGrid, frontArmCol, frontArmRow);
            SetGridFrame(_frontHandSr, _frontHandGrid, frontArmCol, frontArmRow);
            SetGridFrame(_backSleeveSr, _backSleeveGrid, backArmCol, backArmRow);
            SetGridFrame(_backHandSr, _backHandGrid, backArmCol, backArmRow);

            UpdateArmorDyeAndMinecartVisuals(bodyRow);
        }

        private Texture2D LoadExtraPlayerTexture(string key)
        {
            Texture2D tex = _catalog != null ? _catalog.GetPlayerTexture(key) : null;
#if UNITY_EDITOR
            if (tex == null)
                tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Player/{key}.png");
#endif
            return tex;
        }

        private static void SliceMinecartFrames(Texture2D tex, List<Sprite> dst)
        {
            dst.Clear();
            if (tex == null) return;
            int rows = Math.Max(1, tex.height / 34);
            for (int r = 0; r < rows; r++)
            {
                int yBot = tex.height - (r + 1) * 34;
                if (yBot < 0) break;
                // Wheel bottom pixels end 3px from frame bottom in 50x34 Mount_Minecart cells
                dst.Add(Sprite.Create(tex, new Rect(0, yBot, Mathf.Min(50, tex.width), 34), new Vector2(0.5f, 3f / 34f), 16f));
            }
        }

        private List<Sprite> GetOrLoadArmorHeadFrames(int headSlot)
        {
            if (headSlot <= 0) return null;
            if (!_armorHeadCache.TryGetValue(headSlot, out var list))
            {
                list = new List<Sprite>();
                SliceVerticalFrames(LoadExtraPlayerTexture($"Armor_Head_{headSlot}"), list);
                _armorHeadCache[headSlot] = list;
            }
            return list;
        }

        private List<Sprite> GetOrLoadArmorLegsFrames(int legSlot)
        {
            if (legSlot <= 0) return null;
            if (!_armorLegsCache.TryGetValue(legSlot, out var list))
            {
                list = new List<Sprite>();
                SliceVerticalFrames(LoadExtraPlayerTexture($"Armor_Legs_{legSlot}"), list);
                _armorLegsCache[legSlot] = list;
            }
            return list;
        }

        private static Color GetDyeTint(int dyeItemId)
        {
            if (dyeItemId <= 0) return Color.white;
            switch (dyeItemId)
            {
                case ItemID.RedDye: return new Color(0.95f, 0.24f, 0.26f, 1f);
                case ItemID.OrangeDye: return new Color(0.98f, 0.56f, 0.18f, 1f);
                case ItemID.YellowDye: return new Color(0.98f, 0.88f, 0.24f, 1f);
                case ItemID.LimeDye: return new Color(0.62f, 0.96f, 0.24f, 1f);
                case ItemID.GreenDye: return new Color(0.24f, 0.84f, 0.34f, 1f);
                case ItemID.TealDye: return new Color(0.20f, 0.84f, 0.72f, 1f);
                case ItemID.CyanDye: return new Color(0.24f, 0.88f, 0.98f, 1f);
                case ItemID.SkyBlueDye: return new Color(0.38f, 0.72f, 0.98f, 1f);
                case ItemID.BlueDye: return new Color(0.26f, 0.44f, 0.98f, 1f);
                case ItemID.PurpleDye: return new Color(0.66f, 0.32f, 0.96f, 1f);
                case ItemID.VioletDye: return new Color(0.84f, 0.36f, 0.96f, 1f);
                case ItemID.PinkDye: return new Color(0.98f, 0.45f, 0.76f, 1f);
                case ItemID.BlackDye: return new Color(0.24f, 0.24f, 0.28f, 1f);
                case ItemID.SilverDye: return new Color(0.82f, 0.85f, 0.90f, 1f);
                default: return new Color(0.86f, 0.65f, 0.98f, 1f);
            }
        }

        private void UpdateArmorDyeAndMinecartVisuals(int bodyRow)
        {
            if (_inventory != null)
            {
                int headItemId = _inventory.GetVanitySlot(0).itemId > 0 ? _inventory.GetVanitySlot(0).itemId : _inventory.GetEquipSlot(0).itemId;
                int bodyItemId = _inventory.GetVanitySlot(1).itemId > 0 ? _inventory.GetVanitySlot(1).itemId : _inventory.GetEquipSlot(1).itemId;
                int legsItemId = _inventory.GetVanitySlot(2).itemId > 0 ? _inventory.GetVanitySlot(2).itemId : _inventory.GetEquipSlot(2).itemId;

                var headDef = _inventory.GetItemDef(headItemId);
                var bodyDef = _inventory.GetItemDef(bodyItemId);
                var legsDef = _inventory.GetItemDef(legsItemId);

                Color headDye = GetDyeTint(_inventory.GetDyeSlot(0).itemId);
                Color bodyDye = GetDyeTint(_inventory.GetDyeSlot(1).itemId);
                Color legsDye = GetDyeTint(_inventory.GetDyeSlot(2).itemId);

                var headFrames = (headDef != null && headDef.headSlot > 0) ? GetOrLoadArmorHeadFrames(headDef.headSlot) : null;
                if (_armorHeadSr != null)
                {
                    if (headFrames != null && headFrames.Count > 0)
                    {
                        _armorHeadSr.enabled = true;
                        _armorHeadSr.color = headDye;
                        SetListFrame(_armorHeadSr, headFrames, bodyRow);
                        bool hideHair = headDef.id != ItemID.GoldCrown && headDef.id != ItemID.PlatinumCrown &&
                                        headDef.id != ItemID.Sunglasses && headDef.id != ItemID.Goggles;
                        if (_hairSr != null) _hairSr.enabled = !hideHair;
                    }
                    else
                    {
                        _armorHeadSr.enabled = false;
                        if (_hairSr != null) _hairSr.enabled = true;
                    }
                }
                if (_hairSr != null && _hairSr.enabled)
                    _hairSr.color = new Color(0.71f, 0.37f, 0.18f, 1f) * headDye;

                Color defaultShirt = new Color(0.76f, 0.45f, 0.33f, 1f);
                Color defaultUnder = new Color(0.61f, 0.33f, 0.25f, 1f);
                Color baseBodyTint = (bodyDef != null && bodyDef.bodySlot > 0) ? new Color(0.66f, 0.70f, 0.78f, 1f) : defaultShirt;
                Color baseUnderTint = (bodyDef != null && bodyDef.bodySlot > 0) ? new Color(0.52f, 0.56f, 0.64f, 1f) : defaultUnder;
                if (_torsoSr != null) _torsoSr.color = baseBodyTint * bodyDye;
                if (_frontSleeveSr != null) _frontSleeveSr.color = baseBodyTint * bodyDye;
                if (_underTorsoSr != null) _underTorsoSr.color = baseUnderTint * bodyDye;
                if (_backSleeveSr != null) _backSleeveSr.color = baseUnderTint * bodyDye;

                var legFrames = (legsDef != null && legsDef.legSlot > 0) ? GetOrLoadArmorLegsFrames(legsDef.legSlot) : null;
                if (_armorLegsSr != null)
                {
                    if (legFrames != null && legFrames.Count > 0)
                    {
                        _armorLegsSr.enabled = true;
                        _armorLegsSr.color = legsDye;
                        SetListFrame(_armorLegsSr, legFrames, bodyRow);
                    }
                    else
                    {
                        _armorLegsSr.enabled = false;
                    }
                }
                if (_legsSr != null) _legsSr.color = new Color(0.25f, 0.37f, 0.65f, 1f) * legsDye;
                if (_shoesSr != null) _shoesSr.color = new Color(0.30f, 0.22f, 0.18f, 1f) * legsDye;
            }

            if (_minecartSr != null)
            {
                if (IsInMinecart && _minecartFrames.Count > 0)
                {
                    _minecartSr.enabled = true;
                    int cartFrame = Mathf.Abs(_velocity.x) > 1.5f ? (((int)(Time.time * 12f)) % _minecartFrames.Count) : 0;
                    _minecartSr.sprite = _minecartFrames[cartFrame];
                    _minecartSr.transform.localPosition = new Vector3(0f, -0.02f, -0.02f);
                    _minecartSr.transform.localScale = new Vector3(0.88f, 0.88f, 1f);
                    _minecartSr.transform.localRotation = Quaternion.identity;
                    if (_riderRoot != null)
                        _riderRoot.localPosition = new Vector3(0f, 0.56f, 0f);
                    _visualRoot.localRotation = Quaternion.Euler(0f, 0f, _minecartSlopeDeg);
                }
                else
                {
                    _minecartSr.enabled = false;
                    _minecartSr.transform.localRotation = Quaternion.identity;
                    if (_riderRoot != null)
                        _riderRoot.localPosition = Vector3.zero;
                    _visualRoot.localRotation = Quaternion.identity;
                }
            }
        }

        private void UpdateSwingPose(float t, out int frontArmCol, out int frontArmRow)
        {
            frontArmRow = 0;
            Vector2 handPos;
            float toolAngle;

            if (_swingUseStyle == 5)
            {
                // Shoot / Aim (bows, guns, staves)
                float a = Mathf.Clamp(_swingAimAngleDeg, -80f, 80f);
                if (a > 24f) { frontArmCol = 4; handPos = new Vector2(0.44f, 1.95f); }
                else if (a < -24f) { frontArmCol = 6; handPos = new Vector2(0.44f, 1.05f); }
                else { frontArmCol = 5; handPos = new Vector2(0.56f, 1.38f); }
                toolAngle = _swingIsBow ? a : (a - 45f);
            }
            else if (_swingUseStyle == 3 || _swingUseStyle == 13)
            {
                // Thrust (shortswords / spears)
                frontArmCol = 5;
                float a = Mathf.Clamp(_swingAimAngleDeg, -75f, 75f);
                float thrust = 1f - Mathf.Abs(t * 2f - 1f);
                float rad = a * Mathf.Deg2Rad;
                handPos = new Vector2(0.32f + Mathf.Cos(rad) * (0.35f * thrust), 1.38f + Mathf.Sin(rad) * (0.35f * thrust));
                toolAngle = a - 45f;
            }
            else if (_swingUseStyle == 2 || _swingUseStyle == 4)
            {
                // Drink / Eat / HoldUp
                frontArmCol = 4;
                handPos = new Vector2(0.35f, _swingUseStyle == 4 ? 2.15f : 1.65f);
                toolAngle = _swingUseStyle == 4 ? 0f : 25f;
            }
            else
            {
                // Vanilla useStyle == 1: 3-phase overhead swing (col 3 -> 4 -> 5/6)
                // Held sprite diagonal is +45 deg; +68 -> -95 rotates tip cleanly from ~113 deg back-overhead to ~-50 deg forward-down.
                if (t < 0.33f)
                {
                    frontArmCol = 3;
                    handPos = new Vector2(-0.56f, 2.22f);
                    toolAngle = Mathf.Lerp(72f, 45f, t / 0.33f);
                }
                else if (t < 0.66f)
                {
                    frontArmCol = 4;
                    handPos = new Vector2(0.44f, 2.20f);
                    toolAngle = Mathf.Lerp(45f, -35f, (t - 0.33f) / 0.33f);
                }
                else
                {
                    frontArmCol = t < 0.85f ? 5 : 6;
                    handPos = frontArmCol == 5 ? new Vector2(0.56f, 1.38f) : new Vector2(0.44f, 0.92f);
                    toolAngle = Mathf.Lerp(-35f, -98f, (t - 0.66f) / 0.34f);
                }
            }

            _heldPivot.localPosition = new Vector3(handPos.x, handPos.y, -0.05f);
            _heldPivot.localRotation = Quaternion.Euler(0f, 0f, toolAngle);
        }

        private static void SetListFrame(SpriteRenderer sr, List<Sprite> frames, int index)
        {
            if (sr == null || frames == null || frames.Count == 0) return;
            sr.sprite = frames[Mathf.Clamp(index, 0, frames.Count - 1)];
        }

        private static void SetGridFrame(SpriteRenderer sr, Sprite[,] grid, int col, int row)
        {
            if (sr == null || grid == null) return;
            if (col < 0 || col >= grid.GetLength(0) || row < 0 || row >= grid.GetLength(1)) return;
            sr.sprite = grid[col, row];
        }
    }
}
