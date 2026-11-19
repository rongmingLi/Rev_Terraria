using System;
using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.SaveIO;
using TerrariaMod.World;
using UnityEngine;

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
        public float jumpVelocity = 16.2f;
        public float gravity = 42f;
        public float maxFallSpeed = 26f;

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
        private Transform _heldPivot;

        private readonly List<Sprite> _headFrames = new List<Sprite>();
        private readonly List<Sprite> _eyeWhiteFrames = new List<Sprite>();
        private readonly List<Sprite> _eyeIrisFrames = new List<Sprite>();
        private readonly List<Sprite> _legFrames = new List<Sprite>();
        private readonly List<Sprite> _shoeFrames = new List<Sprite>();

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
        public bool IsWet { get; private set; }
        public bool IsInLava { get; private set; }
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
        private float _manaRegenAccum;

        private int _extraJumpCountMax;
        private int _extraJumpsRemaining;
        private bool _hasSprintBoots;
        private bool _hasRocketBoots;
        private bool _hasFlipper;
        private bool _hasDivingHelmet;
        private bool _hasFrogLeg;
        private bool _hasBalloon;
        private bool _hasKnockbackShield;
        private bool _hasDashAccessory;
        private bool _hasRegenBand;
        private bool _hasManaRegenBand;
        private bool _hasManaFlower;
        private float _accessoryMeleeSpeedBonus;
        private float _rocketBootFlightTimer;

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

        private int _grappleState; // 0:Idle, 1:Extending, 2:Latched
        private Vector2 _grapplePos;
        private Vector2 _grappleVel;
        private LineRenderer _grappleLine;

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

        public void Dismount()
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

        public bool HurtPlayer(int rawDamage, float knockbackX, float knockbackY)
        {
            if (_immuneTimer > 0f || rawDamage <= 0) return false;

            int defense = GetDefense();
            int dmg = Mathf.Max(1, rawDamage - Mathf.CeilToInt(defense * 0.5f));
            _immuneTimer = 0.67f; // 40 vanilla ticks
            _regenDelayTimer = 5f;
            if (!_hasKnockbackShield && !ActiveArmorSet.KnockbackImmune)
            {
                _velocity = new Vector2(knockbackX, knockbackY);
                _isGrounded = false;
            }
            SoundManager.PlayPlayerHit();

            if (_saveData != null)
            {
                _saveData.StatLife = Mathf.Max(0, _saveData.StatLife - dmg);
                if (_saveData.StatLife <= 0)
                    HandleDeath("你被击败了，已在出生点复活");
            }
            return true;
        }

        private void HandleDeath(string message = "你因持续伤害倒下，已在出生点复活")
        {
            if (_saveData == null) return;
            Dismount();
            for (int i = MaxBuffs - 1; i >= 0; i--)
                if (BuffType[i] > 0) RemoveBuffAt(i);
            _saveData.StatLife = Mathf.Max(100, _saveData.StatLifeMax);
            _velocity = Vector2.zero;
            TeleportToSpawn();
            Died?.Invoke(message);
        }

        public bool TryHealLife(int amount, bool applyPotionDelay)
        {
            if (_saveData == null || amount <= 0 || _saveData.StatLife >= _saveData.StatLifeMax) return false;
            if (applyPotionDelay && PotionDelay > 0f) return false;

            _saveData.StatLife = Mathf.Min(_saveData.StatLifeMax, _saveData.StatLife + amount);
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
            if (_saveData == null || amount <= 0 || _saveData.StatMana >= _saveData.StatManaMax) return false;
            _saveData.StatMana = Mathf.Min(_saveData.StatManaMax, _saveData.StatMana + amount);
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
                        HandleDeath();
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
            UpdateMovement(dt);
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
                        if (_world.LiquidType[idx] == 1)
                            lava = true;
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
                if (wet)
                    _velocity.y *= 0.45f;
            }

            IsWet = wet;
            IsInLava = lava;
            IsSubmerged = submerged;

            if (_lavaCooldown > 0f)
                _lavaCooldown = Mathf.Max(0f, _lavaCooldown - dt);
            if (lava && _lavaCooldown <= 0f && !HasBuff(BuffID.ObsidianSkin))
            {
                _lavaCooldown = 0.5f;
                HurtPlayer(25, -_facing * 4f, 6f);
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
                        HurtPlayer(2, 0f, 0f);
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
                else if (id == ItemID.ShinyRedBalloon)
                    _hasBalloon = true;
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
                    _hasFrogLeg = true;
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

        public bool HasAnyGrapple()
        {
            if (_inventory == null) return false;
            for (int i = 0; i < InventoryModel.MainSlotCount; i++)
            {
                int id = _inventory.GetSlot(i).itemId;
                if (IsGrappleItem(id)) return true;
            }
            for (int i = 0; i < InventoryModel.EquipSlotCount; i++)
            {
                if (IsGrappleItem(_inventory.GetEquipSlot(i).itemId)) return true;
            }
            return false;
        }

        private static bool IsGrappleItem(int id)
        {
            return id == ItemID.GrapplingHook || id == ItemID.Hook ||
                   id == ItemID.AmethystHook || id == ItemID.TopazHook ||
                   id == ItemID.SapphireHook || id == ItemID.EmeraldHook ||
                   id == ItemID.RubyHook || id == ItemID.DiamondHook ||
                   id == ItemID.SlimeHook;
        }

        public void FireGrapple(Vector2 targetWorld)
        {
            if (_grappleState != 0)
            {
                ReleaseGrapple();
                return;
            }
            if (!HasAnyGrapple()) return;

            Vector2 dir = targetWorld - Center;
            if (dir.sqrMagnitude < 0.04f) dir = new Vector2(_facing, 0.5f);
            dir.Normalize();

            _grapplePos = Center;
            _grappleVel = dir * 28f;
            _grappleState = 1;
            SoundManager.PlaySwing();
        }

        public void ReleaseGrapple()
        {
            _grappleState = 0;
            if (_grappleLine != null)
                _grappleLine.enabled = false;
        }

        private void UpdateGrapple(float dt)
        {
            if (_grappleState == 0) return;

            if (_grappleState == 1)
            {
                _grapplePos += _grappleVel * dt;
                int tx = WorldMap.WorldToTileX(_grapplePos.x);
                int ty = WorldMap.WorldToTileY(_grapplePos.y);
                if (TileRules.IsSolid(_world, tx, ty))
                {
                    _grappleState = 2;
                    SoundManager.PlayDig(true);
                }
                else if (Vector2.Distance(Center, _grapplePos) > 18f)
                {
                    ReleaseGrapple();
                    return;
                }
            }
            else if (_grappleState == 2)
            {
                int tx = WorldMap.WorldToTileX(_grapplePos.x);
                int ty = WorldMap.WorldToTileY(_grapplePos.y);
                if (!TileRules.IsSolid(_world, tx, ty) || Vector2.Distance(Center, _grapplePos) > 22f)
                {
                    ReleaseGrapple();
                    return;
                }
            }

            if (_grappleLine == null)
            {
                var go = new GameObject("GrappleChain");
                go.transform.SetParent(transform, false);
                _grappleLine = go.AddComponent<LineRenderer>();
                _grappleLine.positionCount = 2;
                _grappleLine.useWorldSpace = true;
                _grappleLine.startWidth = 0.09f;
                _grappleLine.endWidth = 0.09f;
                _grappleLine.material = new Material(Shader.Find("Sprites/Default"));
                _grappleLine.startColor = new Color(0.62f, 0.66f, 0.72f, 1f);
                _grappleLine.endColor = new Color(0.78f, 0.82f, 0.88f, 1f);
                _grappleLine.sortingOrder = 16;
            }
            _grappleLine.enabled = true;
            _grappleLine.SetPosition(0, new Vector3(Center.x, Center.y, -0.06f));
            _grappleLine.SetPosition(1, new Vector3(_grapplePos.x, _grapplePos.y, -0.06f));
        }

        private void LateUpdate()
        {
            if (_world == null) return;
            UpdateVisuals(Mathf.Min(Time.deltaTime, 0.04f));
        }

        private void UpdateMovement(float dt)
        {
            float inputX = Input.GetAxisRaw("Horizontal");
            bool leftHeld = Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow);
            bool rightHeld = Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow);
            if (leftHeld != rightHeld)
                inputX = rightHeld ? 1f : -1f;
            if (Mathf.Abs(_virtualMoveX) > 0.05f) inputX = _virtualMoveX;

            if (_swingTimer <= 0f && Mathf.Abs(inputX) > 0.05f)
                _facing = inputX > 0 ? 1 : -1;

            bool jumpPressed = Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow) || _virtualJumpPressed;
            bool jumpHeld = Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) || _virtualJumpHeld;
            _virtualJumpPressed = false;

            if (_grappleState == 2)
            {
                if (jumpPressed)
                {
                    ReleaseGrapple();
                    _velocity.y = jumpVelocity;
                    _isGrounded = false;
                }
                else
                {
                    Vector2 toHook = _grapplePos - Center;
                    float dist = toHook.magnitude;
                    Vector2 pull = dist > 0.75f ? toHook.normalized * 19f : Vector2.zero;
                    Vector2 nextFeet = (Vector2)transform.position + pull * dt;
                    if (!OverlapsSolid(nextFeet))
                        transform.position = new Vector3(nextFeet.x, nextFeet.y, -0.1f);
                    _velocity = pull;
                    _isGrounded = false;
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
                if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow))
                {
                    if (Time.time - _lastLeftTapTime < 0.25f)
                    {
                        _dashActiveTimer = 0.22f; _dashCooldown = 0.55f;
                        _velocity.x = -24f;
                        DustManager.SpawnColorBurst(Center, new Color(0.9f, 0.95f, 1f, 0.9f), 8, 5f);
                    }
                    _lastLeftTapTime = Time.time;
                }
                if (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow))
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

            float wellFedSpeed = HasBuff(BuffID.WellFed3) ? 1.40f : (HasBuff(BuffID.WellFed2) ? 1.30f : (HasBuff(BuffID.WellFed) ? 1.20f : 1f));
            float speedMult = (IsWet ? 0.55f : 1f) * (_hasSprintBoots ? 1.42f : 1f) * (HasBuff(BuffID.Swiftness) ? 1.25f : 1f) * wellFedSpeed * (1f + _prefixMoveSpeedBonus + ActiveArmorSet.BonusMoveSpeed);
            float gravMult = IsWet ? 0.48f : (HasBuff(BuffID.Featherfall) ? 0.35f : 1f);
            float fallCap = IsWet ? 8.5f : (HasBuff(BuffID.Featherfall) ? 9.5f : maxFallSpeed);
            float jumpMult = (IsWet ? 0.65f : 1f) * (_hasBalloon ? 1.25f : 1f) * (_hasFrogLeg ? 1.32f : 1f);

            float effMoveSpeed = moveSpeed * speedMult;
            float effAccel = (_isGrounded ? acceleration : acceleration * 0.72f) * (IsWet ? 0.7f : 1f);
            float effJumpVel = jumpVelocity * jumpMult;

            if (mount != null)
            {
                float mountRun = mount.dashSpeed > 0f ? mount.dashSpeed : (mount.runSpeed > 0f ? mount.runSpeed : 6f);
                effMoveSpeed = Mathf.Max(effMoveSpeed, mountRun * 2.4f * (IsWet ? 0.65f : 1f));
                if (mount.acceleration > 0f)
                    effAccel = Mathf.Max(effAccel, mount.acceleration * 180f);
                if (mount.jumpSpeed > 0f)
                    effJumpVel = Mathf.Max(effJumpVel, mount.jumpSpeed * 2.5f * jumpMult);
            }
            else if (wing != null && !_isGrounded && wing.accRunSpeedOverride > 0f)
            {
                effMoveSpeed = Mathf.Max(effMoveSpeed, wing.accRunSpeedOverride * 2.5f);
                effAccel *= Mathf.Max(1f, wing.accRunAccelerationMult);
            }

            bool downHeld = Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) || _virtualDownHeld;
            bool wingHovering = wing != null && wing.hasDownHoverStats && !_isGrounded && jumpHeld && downHeld && _wingFlightTimer > 0f;
            if (wingHovering)
            {
                float hoverSpd = wing.downHoverSpeedOverride > 0f ? wing.downHoverSpeedOverride * 2.5f : effMoveSpeed * 1.4f;
                effMoveSpeed = Mathf.Max(effMoveSpeed, hoverSpd);
                effAccel *= Mathf.Max(1f, wing.downHoverAccelerationMult * 0.35f);
            }

            if (_dashActiveTimer <= 0f)
            {
                float targetVx = inputX * effMoveSpeed;
                _velocity.x = Mathf.MoveTowards(_velocity.x, targetVx, effAccel * dt);
            }

            if (downHeld && _isGrounded)
                _dropThroughTimer = 0.18f;
            else if (_dropThroughTimer > 0f)
                _dropThroughTimer -= dt;

            bool wantsJump = jumpPressed || (((mount != null && mount.constantJump) || _hasFrogLeg) && jumpHeld && _isGrounded);
            bool usingWingOrRocket = false;

            if (mount != null && mount.usesHover)
            {
                float inputY = (jumpHeld ? 1f : 0f) - (downHeld ? 1f : 0f);
                _velocity.y = Mathf.MoveTowards(_velocity.y, inputY * effMoveSpeed * 0.85f, effAccel * dt);
                _isGrounded = false;
            }
            else if (wingHovering)
            {
                _wingFlightTimer = Mathf.Max(0f, _wingFlightTimer - dt * 0.5f);
                _velocity.y = Mathf.MoveTowards(_velocity.y, 0f, gravity * 2.5f * dt);
                usingWingOrRocket = true;
            }
            else if (mount != null && mount.flightTimeMax > 0 && jumpHeld && !_isGrounded && _mountFlightTimer > 0f)
            {
                _mountFlightTimer = Mathf.Max(0f, _mountFlightTimer - dt);
                _velocity.y = Mathf.MoveTowards(_velocity.y, effJumpVel * 0.75f, gravity * 1.4f * dt);
                usingWingOrRocket = true;
            }
            else if (wantsJump && _isGrounded)
            {
                _velocity.y = effJumpVel;
                _isGrounded = false;
            }
            else if (jumpPressed && _hasFlipper && IsWet)
            {
                _velocity.y = effJumpVel * 0.68f;
                _isGrounded = false;
            }
            else if (jumpPressed && !_isGrounded && _extraJumpsRemaining > 0)
            {
                _extraJumpsRemaining--;
                _velocity.y = effJumpVel;
                DustManager.SpawnColorBurst(transform.position, new Color(0.95f, 0.97f, 1f, 0.9f), 8, 4f);
            }
            else if (wing != null && jumpHeld && !_isGrounded)
            {
                if (_wingFlightTimer > 0f)
                {
                    _wingFlightTimer = Mathf.Max(0f, _wingFlightTimer - dt);
                    _velocity.y = Mathf.MoveTowards(_velocity.y, 14.5f, gravity * 1.85f * dt);
                    usingWingOrRocket = true;
                }
                else if (_velocity.y < -4.2f)
                {
                    // Vanilla wing slow-fall glide when flight time is exhausted
                    _velocity.y = -4.2f;
                    usingWingOrRocket = true;
                }
            }
            else if (_hasRocketBoots && jumpHeld && !_isGrounded && _rocketBootFlightTimer > 0f)
            {
                _rocketBootFlightTimer = Mathf.Max(0f, _rocketBootFlightTimer - dt);
                _velocity.y = Mathf.MoveTowards(_velocity.y, 13.5f, gravity * 1.65f * dt);
                usingWingOrRocket = true;
            }

            if ((mount == null || !mount.usesHover) && !usingWingOrRocket)
            {
                if (!jumpHeld && _velocity.y > 4f)
                    _velocity.y -= gravity * gravMult * 0.9f * dt;

                _velocity.y = Mathf.Max(-fallCap, _velocity.y - gravity * gravMult * dt);
            }

            Vector2 pos = transform.position;

            // Horizontal move + 1-tile Terraria auto-step
            float targetX = pos.x + _velocity.x * dt;
            if (!OverlapsSolid(new Vector2(targetX, pos.y)))
            {
                pos.x = targetX;
            }
            else if (_isGrounded && !OverlapsSolid(new Vector2(targetX, pos.y + 1.05f)))
            {
                // Auto-step smoothly up a 1-block ledge without jumping
                pos.x = targetX;
                pos.y = Mathf.Ceil(pos.y + 0.01f);
            }
            else
            {
                _velocity.x = 0f;
            }

            // Swept vertical move (prevents 1-frame ground skin oscillation/jitter)
            float targetY = pos.y + _velocity.y * dt;
            int minX = WorldMap.WorldToTileX(pos.x - HalfWidth + 0.04f);
            int maxX = WorldMap.WorldToTileX(pos.x + HalfWidth - 0.04f);

            if (_velocity.y <= 0f)
            {
                bool hitFloor = false;
                int startTy = WorldMap.WorldToTileY(pos.y - 0.002f);
                int endTy = WorldMap.WorldToTileY(targetY - 0.002f);

                for (int ty = startTy; ty <= endTy; ty++)
                {
                    for (int tx = minX; tx <= maxX; tx++)
                    {
                        bool solid = TileRules.IsSolid(_world, tx, ty);
                        bool platform = !solid && _dropThroughTimer <= 0f && pos.y >= -ty - 0.12f && TileRules.IsSolidTop(_world, tx, ty);
                        if (solid || platform)
                        {
                            pos.y = -ty;
                            _velocity.y = 0f;
                            _isGrounded = true;
                            hitFloor = true;
                            break;
                        }
                    }
                    if (hitFloor) break;
                }

                if (!hitFloor)
                {
                    pos.y = targetY;
                    _isGrounded = false;
                }
            }
            else
            {
                bool hitCeil = false;
                int startTy = WorldMap.WorldToTileY(pos.y + Height - 0.002f);
                int endTy = WorldMap.WorldToTileY(targetY + Height + 0.002f);

                for (int ty = startTy; ty >= endTy; ty--)
                {
                    for (int tx = minX; tx <= maxX; tx++)
                    {
                        if (TileRules.IsSolid(_world, tx, ty))
                        {
                            pos.y = -(ty + 1) - Height;
                            _velocity.y = 0f;
                            hitCeil = true;
                            break;
                        }
                    }
                    if (hitCeil) break;
                }

                if (!hitCeil)
                    pos.y = targetY;
                _isGrounded = false;
            }

            pos.x = Mathf.Clamp(pos.x, 1f, _world.Width - 1f);
            pos.y = Mathf.Clamp(pos.y, -(_world.Height - 2f), -1f);
            transform.position = new Vector3(pos.x, pos.y, -0.1f);
        }

        private bool OverlapsSolid(Vector2 feetPos)
        {
            int minX = WorldMap.WorldToTileX(feetPos.x - HalfWidth + 0.04f);
            int maxX = WorldMap.WorldToTileX(feetPos.x + HalfWidth - 0.04f);
            int minY = WorldMap.WorldToTileY(feetPos.y + Height - 0.02f);
            int maxY = WorldMap.WorldToTileY(feetPos.y + 0.02f);

            for (int x = minX; x <= maxX; x++)
                for (int y = minY; y <= maxY; y++)
                    if (TileRules.IsSolid(_world, x, y))
                        return true;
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
                        SoundManager.PlayGrab();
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

            _bobRoot = new GameObject("BobRoot").transform;
            _bobRoot.SetParent(_visualRoot, false);
            _bobRoot.localPosition = Vector3.zero;

            // Render order matches vanilla Terraria PlayerDrawLayers
            _backHandSr = CreateLayerRenderer("BackHand", _bobRoot, 8);
            _backSleeveSr = CreateLayerRenderer("BackSleeve", _bobRoot, 9);
            _legsSr = CreateLayerRenderer("Legs", _visualRoot, 10);
            _shoesSr = CreateLayerRenderer("Shoes", _visualRoot, 11);
            _underTorsoSr = CreateLayerRenderer("UnderTorso", _bobRoot, 12);
            _torsoSr = CreateLayerRenderer("Torso", _bobRoot, 13);
            _headSr = CreateLayerRenderer("Head", _visualRoot, 14);
            _eyeWhiteSr = CreateLayerRenderer("EyeWhite", _visualRoot, 15);
            _eyeIrisSr = CreateLayerRenderer("EyeIris", _visualRoot, 16);
            _hairSr = CreateLayerRenderer("Hair", _bobRoot, 17);

            _heldPivot = new GameObject("HeldItemPivot").transform;
            _heldPivot.SetParent(_bobRoot, false);
            _heldPivot.localPosition = new Vector3(0.35f, 1.55f, -0.05f);

            var heldGo = new GameObject("HeldItem");
            heldGo.transform.SetParent(_heldPivot, false);
            heldGo.transform.localPosition = new Vector3(0.45f, 0.45f, 0f);
            _heldItemSr = heldGo.AddComponent<SpriteRenderer>();
            _heldItemSr.sortingOrder = 18;

            _frontArmSkinSr = CreateLayerRenderer("FrontArmSkin", _bobRoot, 19);
            _frontSleeveSr = CreateLayerRenderer("FrontSleeve", _bobRoot, 20);
            _frontHandSr = CreateLayerRenderer("FrontHand", _bobRoot, 21);

            if (_catalog != null)
            {
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_0"), _headFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_1"), _eyeWhiteFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_2"), _eyeIrisFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_10"), _legFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_12"), _shoeFrames);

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
            _visualRoot.gameObject.SetActive(_immuneTimer <= 0f || ((int)(_immuneTimer * 18f) & 1) == 0);
            _visualRoot.localScale = new Vector3(_facing, 1f, 1f);

            int bodyRow = 0;
            int frontArmCol = 2, frontArmRow = 0;
            int backArmCol = 2, backArmRow = 0;

            if (!_isGrounded)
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
