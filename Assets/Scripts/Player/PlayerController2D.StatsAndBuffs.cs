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
    public partial class PlayerController2D
    {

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
            if (HasBuff(BuffID.CatBast)) def += 5;
            if (HasBuff(BuffID.WellFed3)) def += 4;
            else if (HasBuff(BuffID.WellFed2)) def += 3;
            else if (HasBuff(BuffID.WellFed)) def += 2;
            return def;
        }

        public float GetDamageMultiplier(bool isBow = false, bool isMagic = false)
        {
            float mult = 1f + _prefixDamageBonus + _accessoryDamageBonus + ActiveArmorSet.BonusDamageMult;
            if (HasBuff(BuffID.Wrath)) mult += 0.10f;
            if (HasBuff(BuffID.WellFed3)) mult += 0.10f;
            else if (HasBuff(BuffID.WellFed2)) mult += 0.075f;
            else if (HasBuff(BuffID.WellFed)) mult += 0.05f;
            if (isBow)
            {
                mult += _accessoryRangedDamageBonus;
                mult *= (1f + _accessoryArrowDamageBonus);
                // Vanilla Archery buff (BuffID 16): +20% arrow damage (1.20x)
                if (HasBuff(BuffID.Archery)) mult *= 1.20f;
            }
            if (isMagic && GameDataRegistry.IsInitialized)
            {
                var sickness = GameDataRegistry.Buffs.GetById(BuffID.ManaSickness);
                for (int i = 0; sickness != null && i < MaxBuffs; i++)
                    if (BuffType[i] == sickness.id) mult *= 1f - BuffTime[i] * sickness.magicDamagePenaltyPerSecond;
            }
            return mult;
        }

        public float GetRangedDamageMultiplier(bool isArrowWeapon)
        {
            if (isArrowWeapon) return GetDamageMultiplier(isBow: true, isMagic: false);
            return GetDamageMultiplier(isBow: false, isMagic: false) + _accessoryRangedDamageBonus;
        }

        public int GetBonusCrit(ItemDefinition weapon = null)
        {
            int c = _prefixCritBonus + _accessoryCritBonus + ActiveArmorSet.BonusCrit;
            if (weapon != null && (weapon.ranged || weapon.useAmmo > 0))
                c += (ActiveArmorSet.Effects?.rangedCrit ?? 0) + _accessoryRangedCritBonus;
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

        public float GetSummonDamageMultiplier()
        {
            return GetDamageMultiplier(false) + SummonDamageBonus;
        }

        /// <summary>
        /// 17.2.3 Player.CapAttackSpeeds (@ 0x1390d0c):
        /// Whip attack speed combines meleeSpeed + summonerWeaponSpeedBonus, capped at 3.0f.
        /// </summary>
        public float GetWhipAttackSpeedMultiplier()
        {
            float combined = GetMeleeSpeedMultiplier() + SummonerWeaponSpeedBonus;
            return Mathf.Clamp(combined, 0.25f, 3.0f);
        }

        public float GetManaCostMultiplier()
        {
            float m = ActiveArmorSet.ManaCostMult > 0f ? ActiveArmorSet.ManaCostMult : 1f;
            if (_hasManaFlower) m *= 0.92f;
            if (_hasNaturesGift) m *= 0.94f;
            return m;
        }

        /// <summary>
        /// 1:1 Vanilla `Player.pickSpeed` (@ 0x988, `UpdateBuffs` @ 0x134b224, `UpdateEquips` @ 0x1355e10..0x1360ab8):
        /// Inverse duration multiplier clamped to [0.30f, 1.0f] applied ONLY to pickaxes (`sItem.pick >= 1`).
        /// </summary>
        public float GetPickSpeedFactor()
        {
            float pickSpeed = 1.0f;
            if (ActiveArmorSet.BenefitKey == "Mining")
            {
                pickSpeed -= 0.30f;
            }
            else
            {
                if (_inventory != null)
                {
                    int bodyId = _inventory.GetEquipSlot(1).itemId;
                    int legId = _inventory.GetEquipSlot(2).itemId;
                    if (bodyId == ItemID.MiningShirt || bodyId == ItemID.UpgradedMiningBody) pickSpeed -= 0.10f;
                    if (legId == ItemID.MiningPants || legId == ItemID.UpgradedMiningLegs) pickSpeed -= 0.10f;
                }
            }
            if (HasBuff(BuffID.Mining)) pickSpeed -= 0.25f;
            if (HasBuff(BuffID.SugarRush)) pickSpeed -= 0.20f;
            if (HasBuff(BuffID.WellFed3)) pickSpeed -= 0.15f;
            else if (HasBuff(BuffID.WellFed2)) pickSpeed -= 0.10f;
            else if (HasBuff(BuffID.WellFed)) pickSpeed -= 0.05f;

            if (_hasAncientChisel) pickSpeed -= 0.25f;
            bool day = _world == null || _world.DayTime;
            if (_hasCelestialStone || (_hasSunStone && day) || (_hasMoonStone && !day))
                pickSpeed -= 0.15f;

            return Mathf.Clamp(pickSpeed, 0.30f, 1.0f);
        }

        public float GetMiningSpeedMultiplier() => 1f / GetPickSpeedFactor();

        public int GetEffectiveMaxMana()
        {
            int baseMax = _saveData != null ? _saveData.StatManaMax : 20;
            return baseMax + _prefixManaBonus + _accessoryManaBonus + (ActiveArmorSet.Effects?.maxMana ?? 0);
        }

        public bool HasBuff(int buffType)
        {
            if (buffType <= 0) return false;
            for (int i = 0; i < MaxBuffs; i++)
                if (BuffType[i] == buffType && BuffTime[i] > 0f) return true;
            return false;
        }

        public static int FoodTier(int buffType)
        {
            switch (buffType)
            {
                case BuffID.WellFed: return 1;
                case BuffID.WellFed2: return 2;
                case BuffID.WellFed3: return 3;
                default: return 0;
            }
        }

        public void AddBuff(int buffType, float seconds) => TryAddBuff(buffType, seconds);

        public bool TryAddBuff(int buffType, float seconds)
        {
            if (buffType <= 0 || seconds <= 0f || IsAnkhDebuffBlocked(buffType)) return false;
            if (IsInvincible && IsBlockedByInvincibility(buffType)) return false;
            if (ActiveArmorSet.Effects?.coldImmune == true && (buffType == BuffID.Frozen || buffType == BuffID.Chilled)) return false;
            int foodTier = FoodTier(buffType);
            if (foodTier > 0)
            {
                for (int i = MaxBuffs - 1; i >= 0; i--)
                {
                    int activeTier = FoodTier(BuffType[i]);
                    if (activeTier > 0 && activeTier != foodTier) RemoveBuffAt(i);
                }
            }
            for (int i = 0; i < MaxBuffs; i++)
            {
                if (BuffType[i] == buffType)
                {
                    var definition = GameDataRegistry.IsInitialized ? GameDataRegistry.Buffs.GetById(buffType) : null;
                    if (definition != null) seconds = definition.ExtendedDuration(BuffTime[i], seconds);
                    if (seconds <= BuffTime[i]) return false;
                    BuffTime[i] = seconds;
                    return true;
                }
            }
            for (int i = 0; i < MaxBuffs; i++)
            {
                if (BuffType[i] <= 0)
                {
                    BuffType[i] = buffType;
                    BuffTime[i] = seconds;
                    return true;
                }
            }
            return false;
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

        private static bool IsBlockedByInvincibility(int buffType)
        {
            // The catalog also marks some beneficial, non-cancellable effects as debuffs.
            return buffType switch
            {
                BuffID.Campfire or BuffID.HeartLamp or BuffID.PeaceCandle or BuffID.StarInBottle or
                BuffID.Sunflower or BuffID.MonsterBanner or BuffID.CatBast or BuffID.PaladinsShield or
                BuffID.Werewolf or BuffID.Merfolk or BuffID.BrainOfConfusionBuff => false,
                BuffID.Shimmer or BuffID.Stoned => true,
                _ => IsDebuff(buffType)
            };
        }

        public bool IsInvincible { get; private set; }

        public void SetInvincible(bool enabled)
        {
            IsInvincible = enabled;
            if (!enabled) return;

            if (IsDead) CompleteRespawn();
            if (_saveData != null)
                _saveData.StatLife = Mathf.Max(1, _saveData.StatLifeMax);
            for (int i = MaxBuffs - 1; i >= 0; i--)
                if (IsBlockedByInvincibility(BuffType[i]))
                    RemoveBuffAt(i);
            Breath = BreathMax;
            PotionDelay = 0f;
            _breathTicks = 0;
            _lavaCooldown = 0f;
            _debuffDotAccum = 0f;
            _immuneTimer = 0f;
            _dungeonSpikeCooldown = 0f;
        }

        public static bool IsBuffNoTimeDisplay(int buffType)
        {
            if (buffType == BuffID.Campfire || buffType == BuffID.CatBast || IsTimeLeftDoesNotDecreaseBuff(buffType)) return true;
            if (GameDataRegistry.IsInitialized)
            {
                var def = GameDataRegistry.Buffs.GetById(buffType);
                if (def != null) return def.noTimeDisplay || def.vanityPet || def.lightPet;
            }
            return false;
        }

        public void RemoveBuffByType(int buffType)
        {
            if (buffType <= 0) return;
            for (int i = MaxBuffs - 1; i >= 0; i--)
            {
                if (BuffType[i] == buffType)
                    RemoveBuffAt(i);
            }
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
            DestroyMinionsForBuff(bt);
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
                bool nearCatBast = false;
                for (int x = minX; x <= maxX && !(nearCampfire && nearCatBast); x++)
                {
                    for (int y = minY; y <= maxY; y++)
                    {
                        if (!_world.IsActive(x, y)) continue;
                        ushort t = _world.GetTileType(x, y);
                        if (t == TileID.Campfire) nearCampfire = true;
                        else if (t == TileID.CatBast) nearCatBast = true;
                    }
                }
                if (nearCampfire)
                    AddBuff(BuffID.Campfire, 2.0f);
                if (nearCatBast)
                    AddBuff(BuffID.CatBast, 2.0f);
            }

            if (PotionDelay > 0f)
                AddBuff(BuffID.PotionSickness, PotionDelay);

            for (int i = MaxBuffs - 1; i >= 0; i--)
            {
                int bt = BuffType[i];
                if (bt <= 0) continue;
                // 17.1.5 BuffID.Sets.TimeLeftDoesNotDecrease (@ 0x134adbc): summon/pet buffs never decrement
                if (IsTimeLeftDoesNotDecreaseBuff(bt))
                    continue;
                BuffTime[i] -= dt;
                if (BuffTime[i] <= 0f)
                    RemoveBuffAt(i);
            }
        }

        public bool HurtPlayer(int rawDamage, float knockbackX, float knockbackY, PlayerDeathReason? deathReason = null,
            bool fromDungeonSpikes = false)
        {
            bool fromLava = deathReason?.Kind == DeathCauseKind.Lava;
            ref float hitCooldown = ref (fromLava ? ref _lavaCooldown :
                ref (fromDungeonSpikes ? ref _dungeonSpikeCooldown : ref _immuneTimer));
            if (IsInvincible || IsDead || HasBuff(BuffID.Shimmer) || hitCooldown > 0f || rawDamage <= 0) return false;

            if (_hasNinjaDodge && UnityEngine.Random.value < 0.10f)
            {
                hitCooldown = 0.8f;
                DustManager.SpawnColorBurst(Center, new Color(0.25f, 0.25f, 0.35f, 0.9f), 10, 5f);
                return false;
            }

            int defense = GetDefense();
            int dmg = Mathf.Max(1, rawDamage - Mathf.CeilToInt(defense * 0.5f));
            hitCooldown = _hasCrossNecklace ? 1.33f : 0.67f; // 80 vs 40 vanilla ticks
            BlinkOnHurt();
            ExitFurnitureAndRopePose();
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
            OnPlayerDamagedAccessoryHooks(rawDamage);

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
            if (_saveData == null || IsDead || IsInvincible) return;
            IsDead = true;
            bool bossAlive = EnemyEntity.ActiveBoss != null && EnemyEntity.ActiveBoss.IsAlive;
            RespawnTimer = bossAlive ? 10f : 5f;

            string playerName = !string.IsNullOrWhiteSpace(_saveData.Name) ? _saveData.Name : "玩家";
            LastDeathMessage = VanillaLocalization.FormatDeathMessage(playerName, reason);

            SoundManager.PlayPlayerKilled();
            BeginDeathVisuals();
            ExitFurnitureAndRopePose();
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
            ClearDeathVisuals();
            IsDead = false;
            RespawnTimer = 0f;
            if (_saveData != null)
                _saveData.StatLife = Mathf.Max(100, _saveData.StatLifeMax);
            Breath = BreathMax;
            _immuneTimer = 1.0f;
            _lavaCooldown = _immuneTimer;
            _breathTicks = 0;
            TeleportToSpawn();
            if (_visualRoot != null)
                _visualRoot.gameObject.SetActive(true);
        }

        public bool TryHealLife(int amount, bool applyPotionDelay, int delayMin = 0, int delayMax = 0)
        {
            if (IsDead || _saveData == null || amount <= 0 || _saveData.StatLife >= _saveData.StatLifeMax) return false;
            if (applyPotionDelay && PotionDelay > 0f) return false;

            int before = _saveData.StatLife;
            _saveData.StatLife = Mathf.Min(_saveData.StatLifeMax, _saveData.StatLife + amount);
            int healed = _saveData.StatLife - before;
            if (healed > 0)
                PopupTextManager.SpawnCombatHeal(healed, Center);
            if (applyPotionDelay && !IsInvincible)
            {
                int ticks = delayMin > 0 ? delayMin : 3600;
                if (delayMax > ticks) ticks = UnityEngine.Random.Range(ticks, delayMax + 1);
                float potSec = Mathf.FloorToInt(ticks * (GetPotionCooldownDuration() / 60f)) / 60f;
                PotionDelay = potSec;
                AddBuff(BuffID.PotionSickness, potSec);
            }
            SoundManager.PlayMenu(true);
            DustManager.SpawnTileDust(WorldMap.WorldToTileX(Center.x), WorldMap.WorldToTileY(Center.y), TileID.Heart, 6);
            return true;
        }

        public bool TryHealMana(int amount)
        {
            int maxMana = GetEffectiveMaxMana();
            if (IsDead || _saveData == null || amount <= 0 || _saveData.StatMana >= maxMana) return false;
            int before = _saveData.StatMana;
            _saveData.StatMana = Mathf.Min(maxMana, _saveData.StatMana + amount);
            var sickness = GameDataRegistry.IsInitialized ? GameDataRegistry.Buffs.GetById(BuffID.ManaSickness) : null;
            if (sickness != null)
                AddBuff(sickness.id, sickness.manaPotionDurationTicks / 60f);
            int gained = _saveData.StatMana - before;
            if (gained > 0)
                PopupTextManager.SpawnCombatMana(gained, Center);
            SoundManager.PlayMenu(true);
            return true;
        }

        public bool TryUseLifeCrystal(int increase = 20, int minimum = 0, int cap = 400)
        {
            if (IsDead || _saveData == null || increase <= 0 || _saveData.StatLifeMax < minimum || _saveData.StatLifeMax >= cap) return false;
            _saveData.StatLifeMax = Mathf.Min(cap, _saveData.StatLifeMax + increase);
            _saveData.StatLife = Mathf.Min(_saveData.StatLifeMax, _saveData.StatLife + increase);
            SoundManager.PlayMenu(true);
            DustManager.SpawnTileDust(WorldMap.WorldToTileX(Center.x), WorldMap.WorldToTileY(Center.y), TileID.Heart, 10);
            return true;
        }

        public bool TryUseManaCrystal(int increase = 20, int cap = 200)
        {
            if (IsDead || _saveData == null || increase <= 0 || _saveData.StatManaMax >= cap) return false;
            _saveData.StatManaMax = Mathf.Min(cap, _saveData.StatManaMax + increase);
            _saveData.StatMana = Mathf.Min(GetEffectiveMaxMana(), _saveData.StatMana + increase);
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

            // 17.1.1 & 17.2.3 Reset summon & whip stats to vanilla base values
            MaxMinions = 1;
            MaxTurrets = 1;
            SummonDamageBonus = 0f;
            SummonerWeaponSpeedBonus = 0f;
            WhipRangeMultiplier = 1f;
            HasApprenticeSetBonus = false;
            ResetFishingEquipStats();
            ResetExpandedAccessories();

            if (HasBuff(BuffID.Summoning)) MaxMinions += 1;
            if (HasBuff(BuffID.Bewitched)) MaxMinions += 1;
            if (HasBuff(BuffID.WarTable)) MaxTurrets += 1;
            if (HasBuff(BuffID.ThornWhipPlayerBuff)) SummonerWeaponSpeedBonus += 0.12f;
            if (HasBuff(BuffID.SwordWhipPlayerBuff)) SummonerWeaponSpeedBonus += 0.25f;
            if (HasBuff(BuffID.ScytheWhipPlayerBuff)) SummonerWeaponSpeedBonus += 0.35f;

            if (_inventory == null) return;

            int headId = _inventory.GetEquipSlot(0).itemId;
            int bodyId = _inventory.GetEquipSlot(1).itemId;
            int legId = _inventory.GetEquipSlot(2).itemId;
            ActiveArmorSet = ArmorSetBonusResolver.Evaluate(headId, bodyId, legId);
            ApplySummonArmorBonuses(headId, bodyId, legId, ActiveArmorSet.BenefitKey);

            for (int i = 0; i < InventoryModel.EquipSlotCount; i++)
            {
                var eq = _inventory.GetEquipSlot(i);
                if (eq.IsEmpty) continue;
                int id = eq.itemId;
                var idef = _inventory.GetItemDef(id);
                EvaluateFishingEquipItem(id);
                EvaluateExpandedAccessory(id);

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
                else if (id is ItemID.Flipper or ItemID.FrogFlipper or ItemID.FrogGear)
                {
                    _hasFlipper = true;
                    if (id != ItemID.Flipper)
                    {
                        _hasFrogLeg = true;
                        _extraFallTiles += TerrariaPhysics.PlayerFrogLegExtraFall;
                    }
                }
                else if (id is ItemID.DivingHelmet or ItemID.DivingGear or ItemID.JellyfishDivingGear or ItemID.ArcticDivingGear)
                {
                    _hasDivingHelmet = true;
                    if (id != ItemID.DivingHelmet) _hasFlipper = true;
                }
                else if (id is ItemID.FrogLeg or ItemID.FrogWebbing)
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
                else if (id == ItemID.PygmyNecklace)
                    MaxMinions += 1;
                else if (id == ItemID.NecromanticScroll)
                {
                    MaxMinions += 1;
                    SummonDamageBonus += 0.10f;
                }
                else if (id == ItemID.PapyrusScarab)
                {
                    MaxMinions += 1;
                    SummonDamageBonus += 0.15f;
                }
                else if (id == ItemID.HerculesBeetle || id == ItemID.SummonerEmblem)
                    SummonDamageBonus += 0.15f;
                else if (id == ItemID.AvengerEmblem)
                    SummonDamageBonus += 0.12f;
                else if (id == ItemID.ApprenticeScarf || id == ItemID.SquireShield ||
                         id == ItemID.HuntressBuckler || id == ItemID.MonkBelt)
                {
                    MaxTurrets += 1;
                    SummonDamageBonus += 0.10f;
                }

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

        private void ApplySummonArmorBonuses(int headId, int bodyId, int legId, string setKey)
        {
            // Individual armor pieces (+maxMinions / +maxTurrets / +summonDamage / +whipRange)
            if (bodyId == ItemID.FlinxFurCoat) { MaxMinions += 1; SummonDamageBonus += 0.05f; }
            if (headId == ItemID.BeeHeadgear) { MaxMinions += 1; SummonDamageBonus += 0.04f; }
            if (bodyId == ItemID.BeeBreastplate) { MaxMinions += 1; SummonDamageBonus += 0.04f; }
            if (legId == ItemID.BeeGreaves) { SummonDamageBonus += 0.05f; }

            if (headId == ItemID.ObsidianHelm) { SummonDamageBonus += 0.08f; }
            if (bodyId == ItemID.ObsidianShirt) { MaxMinions += 1; }
            if (legId == ItemID.ObsidianPants) { SummonDamageBonus += 0.08f; }

            if (headId == ItemID.SpiderMask) { MaxMinions += 1; SummonDamageBonus += 0.06f; }
            if (bodyId == ItemID.SpiderBreastplate) { MaxMinions += 1; SummonDamageBonus += 0.06f; }
            if (legId == ItemID.SpiderGreaves) { MaxMinions += 1; SummonDamageBonus += 0.06f; }

            if (headId == ItemID.HallowedHood || headId == ItemID.AncientHallowedHood) { MaxMinions += 1; SummonDamageBonus += 0.10f; }
            if (headId == ItemID.TikiMask) { MaxMinions += 1; SummonDamageBonus += 0.10f; WhipRangeMultiplier += 0.10f; }
            if (bodyId == ItemID.TikiShirt) { MaxMinions += 1; SummonDamageBonus += 0.10f; }
            if (legId == ItemID.TikiPants) { MaxMinions += 1; SummonDamageBonus += 0.10f; }

            if (headId == ItemID.SpookyHelmet) { MaxMinions += 1; SummonDamageBonus += 0.11f; }
            if (bodyId == ItemID.SpookyBreastplate) { MaxMinions += 2; SummonDamageBonus += 0.11f; }
            if (legId == ItemID.SpookyLeggings) { MaxMinions += 1; SummonDamageBonus += 0.11f; }

            if (headId == ItemID.StardustHelmet) { MaxMinions += 1; SummonDamageBonus += 0.22f; }
            if (bodyId == ItemID.StardustBreastplate) { MaxMinions += 2; SummonDamageBonus += 0.22f; WhipRangeMultiplier += 0.15f; }
            if (legId == ItemID.StardustLeggings) { MaxMinions += 2; SummonDamageBonus += 0.22f; WhipRangeMultiplier += 0.15f; }

            // Tavernkeep / DD2 Sentry Armor pieces
            if (headId == ItemID.ApprenticeHat || headId == ItemID.SquireGreatHelm ||
                headId == ItemID.HuntressWig || headId == ItemID.MonkBrows)
                MaxTurrets += 1;
            if (headId == ItemID.ApprenticeAltHead || headId == ItemID.SquireAltHead ||
                headId == ItemID.HuntressAltHead || headId == ItemID.MonkAltHead)
                MaxTurrets += 1;
            if (bodyId == ItemID.ApprenticeAltShirt || bodyId == ItemID.SquireAltShirt ||
                bodyId == ItemID.HuntressAltShirt || bodyId == ItemID.MonkAltShirt)
                MaxTurrets += 1;

            MaxTurrets += ActiveArmorSet.Effects?.maxTurrets ?? 0;
            HasApprenticeSetBonus = setKey == "ApprenticeTier2" || setKey == "ApprenticeTier3";

            // Armor Set Bonuses (+maxMinions / +whipRange / +summonerSpeed)
            switch (setKey)
            {
                case "Bee": MaxMinions += 1; break;
                case "ObsidianOutlaw": MaxMinions += 1; WhipRangeMultiplier += 0.30f; SummonerWeaponSpeedBonus += 0.15f; break;
                case "Spider": MaxMinions += 1; break;
                case "Forbidden": MaxMinions += 2; break;
                case "HallowedSummoner": MaxMinions += 2; break;
                case "ChlorophyteSummon": MaxMinions += 2; break;
                case "Tiki": MaxMinions += 1; WhipRangeMultiplier += 0.20f; break;
                case "Spooky": MaxMinions += 1; break;
                case "Stardust": MaxMinions += 1; break;
            }
        }
    }
}
