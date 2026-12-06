using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.UI;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {
        // Ordered vanilla extra-jump slots (Sandstorm -> Blizzard -> Fart -> Tsunami -> Cloud)
        private bool _hasJumpSandstorm, _canJumpSandstorm;
        private bool _hasJumpBlizzard, _canJumpBlizzard;
        private bool _hasJumpFart, _canJumpFart;
        private bool _hasJumpTsunami, _canJumpTsunami;
        private bool _hasJumpCloud, _canJumpCloud;

        // Mobility & defensive accessories
        private bool _hasEoCShield;
        private bool _hasTabiDash;
        private bool _hasNinjaDodge;
        private bool _dashIsShieldRam;
        private int _dashDir = 1;
        private bool _dashHitEnemy;

        private bool _hasWaterWalking;
        private bool _hasLavaWalking;
        private bool _hasLavaCharm;
        private bool _hasObsidianRose;
        private bool _hasFireBlockImmune;
        private bool _hasAnkhImmunity;
        private bool _hasSandBoots;
        private bool _hasExtendedRocketBoots;
        private bool _hasMerfolkShell;
        private bool _hasShimmerCloak;
        private bool _hasFloatingTube;
        private bool _hasUnderwaterLight;

        // Combat & sustain accessories
        private bool _hasMeleeAutoReuse;
        private bool _hasTitanKnockback;
        private bool _hasMagmaStone;
        private bool _hasPhilosophersStone;
        private bool _hasNaturesGift;
        private bool _hasMagicCuffs;
        private bool _hasCrossNecklace;
        private bool _hasStarVeil;
        private bool _hasHoneycomb;
        private bool _hasMagiluminescence;
        private bool _hasAncientChisel;
        private bool _hasSunStone;
        private bool _hasMoonStone;
        private bool _hasCelestialStone;
        private bool _hasMagicQuiver;
        private bool _hasMoltenQuiver;
        private bool _hasRifleScope;
        private float _accessoryMoveSpeedBonus;
        private float _accessoryDamageBonus;
        private float _accessoryRangedDamageBonus;
        private float _accessoryArrowDamageBonus;
        private int _accessoryCritBonus;
        private int _accessoryRangedCritBonus;
        private int _accessoryArmorPen;
        private int _accessoryManaBonus;

        public float LavaImmuneMax { get; private set; }
        public float LavaImmuneRemaining { get; private set; }
        public bool HasMeleeAutoReuseGlove => _hasMeleeAutoReuse;
        public bool HasMagmaStone => _hasMagmaStone;
        public bool HasMagiluminescence => _hasMagiluminescence;
        public bool HasUnderwaterLight => _hasUnderwaterLight && (IsWet || IsInHoney);
        public bool HasMagicQuiver => _hasMagicQuiver;
        public bool HasMoltenQuiver => _hasMoltenQuiver;
        public bool HasRifleScope => _hasRifleScope;

        private void ResetExpandedAccessories()
        {
            _hasJumpSandstorm = _hasJumpBlizzard = _hasJumpFart = _hasJumpTsunami = _hasJumpCloud = false;
            _hasEoCShield = _hasTabiDash = _hasNinjaDodge = false;
            _hasWaterWalking = _hasLavaWalking = _hasLavaCharm = _hasObsidianRose = false;
            _hasMerfolkShell = _hasShimmerCloak = _hasFloatingTube = _hasUnderwaterLight = false;
            _hasFireBlockImmune = _hasAnkhImmunity = _hasSandBoots = _hasExtendedRocketBoots = false;
            _hasMeleeAutoReuse = _hasTitanKnockback = _hasMagmaStone = false;
            _hasPhilosophersStone = _hasNaturesGift = _hasMagicCuffs = false;
            _hasCrossNecklace = _hasStarVeil = _hasHoneycomb = _hasMagiluminescence = false;
            _hasAncientChisel = _hasSunStone = _hasMoonStone = _hasCelestialStone = false;
            _hasMagicQuiver = _hasMoltenQuiver = _hasRifleScope = false;
            _accessoryMoveSpeedBonus = 0f;
            _accessoryDamageBonus = 0f;
            _accessoryRangedDamageBonus = 0f;
            _accessoryArrowDamageBonus = 0f;
            _accessoryCritBonus = 0;
            _accessoryRangedCritBonus = 0;
            _accessoryArmorPen = 0;
            _accessoryManaBonus = 0;
            LavaImmuneMax = 0f;
        }

        private void EvaluateExpandedAccessory(int id)
        {
            switch (id)
            {
                // Multi-jump bottles & balloons
                case ItemID.CloudinaBottle:
                case ItemID.CloudinaBalloon:
                case ItemID.BlueHorseshoeBalloon:
                    _hasJumpCloud = true;
                    break;
                case ItemID.BlizzardinaBottle:
                case ItemID.BlizzardinaBalloon:
                case ItemID.WhiteHorseshoeBalloon:
                    _hasJumpBlizzard = true;
                    break;
                case ItemID.SandstorminaBottle:
                case ItemID.SandstorminaBalloon:
                case ItemID.YellowHorseshoeBalloon:
                    _hasJumpSandstorm = true;
                    break;
                case ItemID.TsunamiInABottle:
                case ItemID.SharkronBalloon:
                case ItemID.BalloonHorseshoeSharkron:
                    _hasJumpTsunami = true;
                    break;
                case ItemID.FartinaJar:
                case ItemID.FartInABalloon:
                case ItemID.BalloonHorseshoeFart:
                    _hasJumpFart = true;
                    break;
                case ItemID.BundleofBalloons:
                    _hasJumpSandstorm = true;
                    _hasJumpBlizzard = true;
                    _hasJumpCloud = true;
                    break;

                // Dash & Dodge
                case ItemID.EoCShield:
                    _hasEoCShield = true;
                    _hasDashAccessory = true;
                    break;
                case ItemID.Tabi:
                    _hasTabiDash = true;
                    _hasDashAccessory = true;
                    break;
                case ItemID.MasterNinjaGear:
                    _hasTabiDash = true;
                    _hasNinjaDodge = true;
                    _hasDashAccessory = true;
                    break;

                // Boots, Water/Lava Walking & Move Speed
                case ItemID.Aglet:
                    _accessoryMoveSpeedBonus += 0.05f;
                    break;
                case ItemID.AnkletoftheWind:
                    _accessoryMoveSpeedBonus += 0.10f;
                    break;
                case ItemID.LightningBoots:
                case ItemID.FrostsparkBoots:
                    _accessoryMoveSpeedBonus += 0.08f;
                    _hasExtendedRocketBoots = true;
                    break;
                case ItemID.TerrasparkBoots:
                    _accessoryMoveSpeedBonus += 0.08f;
                    _hasExtendedRocketBoots = true;
                    goto case ItemID.LavaWaders;
                case ItemID.LavaWaders:
                    _hasWaterWalking = true;
                    _hasLavaWalking = true;
                    _hasLavaCharm = true;
                    _hasObsidianRose = true;
                    _hasFireBlockImmune = true;
                    LavaImmuneMax += 7f;
                    break;
                case ItemID.AmphibianBoots:
                    _hasSprintBoots = true;
                    _hasFrogLeg = true;
                    _extraFallTiles += TerrariaPhysics.PlayerFrogLegExtraFall;
                    break;
                case ItemID.SandBoots:
                    _hasSprintBoots = true;
                    _hasSandBoots = true;
                    break;
                case ItemID.WaterWalkingBoots:
                    _hasWaterWalking = true;
                    break;
                case ItemID.ObsidianWaterWalkingBoots:
                    _hasWaterWalking = true;
                    _hasFireBlockImmune = true;
                    break;
                case ItemID.LavaCharm:
                    _hasLavaCharm = true;
                    LavaImmuneMax += 7f;
                    break;
                case ItemID.MoltenCharm:
                    _hasLavaCharm = _hasFireBlockImmune = true;
                    LavaImmuneMax += 7f;
                    break;
                case ItemID.NeptunesShell:
                case ItemID.MoonShell:
                    _hasMerfolkShell = true;
                    break;
                case ItemID.ShimmerCloak:
                    _hasShimmerCloak = true;
                    break;
                case ItemID.FloatingTube:
                    _hasFloatingTube = true;
                    break;
                case ItemID.JellyfishNecklace:
                case ItemID.JellyfishDivingGear:
                case ItemID.ArcticDivingGear:
                    _hasUnderwaterLight = true;
                    break;
                case ItemID.ObsidianRose:
                    _hasObsidianRose = true;
                    break;
                case ItemID.ObsidianSkull:
                case ItemID.ObsidianShield:
                case ItemID.ObsidianHorseshoe:
                    _hasFireBlockImmune = true;
                    break;
                case ItemID.AnkhShield:
                    _hasFireBlockImmune = true;
                    _hasAnkhImmunity = true;
                    break;
                case ItemID.Magiluminescence:
                    _hasMagiluminescence = true;
                    _accessoryMoveSpeedBonus += 0.15f;
                    break;

                // Melee Gloves, Necklaces, Magic & Sustain
                case ItemID.FeralClaws:
                    _hasMeleeAutoReuse = true;
                    break;
                case ItemID.TitanGlove:
                    _hasTitanKnockback = true;
                    break;
                case ItemID.PowerGlove:
                    _hasMeleeAutoReuse = true;
                    _hasTitanKnockback = true;
                    _accessoryMeleeSpeedBonus += 0.12f;
                    break;
                case ItemID.MechanicalGlove:
                    _hasMeleeAutoReuse = true;
                    _hasTitanKnockback = true;
                    _accessoryDamageBonus += 0.12f;
                    break;
                case ItemID.FireGauntlet:
                    _hasMeleeAutoReuse = true;
                    _hasTitanKnockback = true;
                    _hasMagmaStone = true;
                    _accessoryDamageBonus += 0.12f;
                    break;
                case ItemID.MagmaStone:
                    _hasMagmaStone = true;
                    break;
                case ItemID.SharkToothNecklace:
                    _accessoryArmorPen += 5;
                    break;
                case ItemID.StingerNecklace:
                    _accessoryArmorPen += 5;
                    _hasHoneycomb = true;
                    break;
                case ItemID.PhilosophersStone:
                    _hasPhilosophersStone = true;
                    break;
                case ItemID.CharmofMyths:
                    _hasRegenBand = true;
                    _hasPhilosophersStone = true;
                    break;
                case ItemID.NaturesGift:
                    _hasNaturesGift = true;
                    break;
                case ItemID.MagicCuffs:
                case ItemID.CelestialCuffs:
                    _hasMagicCuffs = true;
                    _accessoryManaBonus += 20;
                    break;
                case ItemID.CrossNecklace:
                    _hasCrossNecklace = true;
                    break;
                case ItemID.StarVeil:
                    _hasCrossNecklace = true;
                    _hasStarVeil = true;
                    break;
                case ItemID.AncientChisel:
                    _hasAncientChisel = true;
                    break;
                case ItemID.SunStone:
                    _hasSunStone = true;
                    break;
                case ItemID.MoonStone:
                    _hasMoonStone = true;
                    break;
                case ItemID.CelestialStone:
                case ItemID.CelestialShell:
                    if (id == ItemID.CelestialShell) _hasMerfolkShell = true;
                    _hasCelestialStone = true;
                    _accessoryDamageBonus += 0.10f;
                    _accessoryCritBonus += 2;
                    break;
                // Ranged Accessories: Emblems, Quivers & Scopes
                case ItemID.RangerEmblem:
                    _accessoryRangedDamageBonus += 0.15f;
                    break;
                case ItemID.WarriorEmblem:
                case ItemID.SorcererEmblem:
                    _accessoryDamageBonus += 0.15f;
                    break;
                case ItemID.AvengerEmblem:
                    _accessoryDamageBonus += 0.12f;
                    break;
                case ItemID.DestroyerEmblem:
                    _accessoryDamageBonus += 0.10f;
                    _accessoryCritBonus += 8;
                    break;
                case ItemID.EyeoftheGolem:
                    _accessoryCritBonus += 10;
                    break;
                case ItemID.MagicQuiver:
                case ItemID.StalkersQuiver:
                    _hasMagicQuiver = true;
                    _accessoryArrowDamageBonus += 0.10f;
                    break;
                case ItemID.MoltenQuiver:
                    _hasMagicQuiver = true;
                    _hasMoltenQuiver = true;
                    _accessoryArrowDamageBonus += 0.10f;
                    break;
                case ItemID.RifleScope:
                    _hasRifleScope = true;
                    break;
                case ItemID.SniperScope:
                case ItemID.ReconScope:
                    _hasRifleScope = true;
                    _accessoryRangedDamageBonus += 0.10f;
                    _accessoryRangedCritBonus += 10;
                    break;
            }
        }

        private void ResetOrderedExtraJumps(bool canUse)
        {
            _canJumpSandstorm = canUse && _hasJumpSandstorm;
            _canJumpBlizzard = canUse && _hasJumpBlizzard;
            _canJumpFart = canUse && _hasJumpFart;
            _canJumpTsunami = canUse && _hasJumpTsunami;
            _canJumpCloud = canUse && _hasJumpCloud;
        }

        private bool HasAnyOrderedExtraJump()
        {
            return _canJumpSandstorm || _canJumpBlizzard || _canJumpFart || _canJumpTsunami || _canJumpCloud;
        }

        private bool TryConsumeOrderedExtraJump(float effJumpVel, int effJumpTicks)
        {
            float mult = 1f;
            int holdTicks = Mathf.RoundToInt(effJumpTicks * 0.75f);
            Color dustColor = new Color(0.95f, 0.97f, 1f, 0.9f);

            if (_canJumpSandstorm)
            {
                _canJumpSandstorm = false;
                holdTicks = Mathf.RoundToInt(effJumpTicks * 1.45f);
                dustColor = new Color(0.92f, 0.80f, 0.45f, 0.9f);
            }
            else if (_canJumpBlizzard)
            {
                _canJumpBlizzard = false;
                holdTicks = Mathf.RoundToInt(effJumpTicks * 1.15f);
                dustColor = new Color(0.75f, 0.92f, 1f, 0.95f);
            }
            else if (_canJumpFart)
            {
                _canJumpFart = false;
                mult = 1.12f;
                holdTicks = Mathf.RoundToInt(effJumpTicks * 1.2f);
                dustColor = new Color(0.45f, 0.85f, 0.35f, 0.9f);
            }
            else if (_canJumpTsunami)
            {
                _canJumpTsunami = false;
                holdTicks = Mathf.RoundToInt(effJumpTicks * 0.95f);
                dustColor = new Color(0.28f, 0.68f, 0.98f, 0.9f);
            }
            else if (_canJumpCloud)
            {
                _canJumpCloud = false;
            }
            else if (_extraJumpsRemaining > 0)
            {
                _extraJumpsRemaining--;
            }
            else
            {
                return false;
            }

            _velocity.y = GravDir * effJumpVel * mult;
            _jumpHoldTicks = Mathf.Max(0, holdTicks - 1);
            ResetFallStart(transform.position.y);
            SoundManager.PlayJump(true);
            DustManager.SpawnColorBurst(transform.position, dustColor, 8, 4.5f);
            return true;
        }

        private void TriggerDirectionalDash(int dir)
        {
            _dashDir = dir >= 0 ? 1 : -1;
            _facing = _dashDir;
            _dashActiveTimer = _hasTabiDash ? 0.26f : 0.22f;
            _dashCooldown = _hasTabiDash ? 0.48f : 0.55f;
            _dashIsShieldRam = _hasEoCShield && !_hasTabiDash;
            _dashHitEnemy = false;
            _velocity.x = _dashDir * (_hasTabiDash ? 28f : 24f);
            Color burst = _dashIsShieldRam ? new Color(0.95f, 0.35f, 0.35f, 0.9f) : new Color(0.9f, 0.95f, 1f, 0.9f);
            DustManager.SpawnColorBurst(Center, burst, 10, 5.5f);
        }

        private void StepShieldOfCthulhuDashRam()
        {
            if (_dashActiveTimer <= 0f || !_dashIsShieldRam || _dashHitEnemy) return;
            Vector2 pc = Center;
            for (int i = EnemyEntity.ActiveEnemies.Count - 1; i >= 0; i--)
            {
                var enemy = EnemyEntity.ActiveEnemies[i];
                if (enemy == null || !enemy.IsAlive) continue;
                Vector2 ec = enemy.Center;
                if (Mathf.Abs(pc.x - ec.x) <= HalfWidth + enemy.HalfWidth + 0.35f &&
                    Mathf.Abs(pc.y - ec.y) <= Height * 0.5f + enemy.Height * 0.5f + 0.2f)
                {
                    _dashHitEnemy = true;
                    _dashActiveTimer = 0f;
                    _immuneTimer = Mathf.Max(_immuneTimer, 0.35f);
                    int ramDmg = Mathf.Max(1, Mathf.RoundToInt(30f * GetDamageMultiplier()));
                    enemy.TakeDamage(ramDmg, _dashDir, 9f, false, GetArmorPenetration(0));
                    _velocity.x = -_dashDir * 9.5f;
                    _velocity.y = 4.5f;
                    _isGrounded = false;
                    SoundManager.PlayPlayerHit();
                    DustManager.SpawnColorBurst(ec, new Color(1f, 0.4f, 0.4f, 0.95f), 10, 6f);
                    break;
                }
            }
        }

        private bool CanWalkOnLiquidTile(int tx, int ty)
        {
            if (_world == null || !_world.InBounds(tx, ty) || IsLavaSharkMount(ActiveMount)) return false;
            int idx = _world.Index(tx, ty);
            if (_world.Liquid[idx] == 0) return false;
            if (_world.InBounds(tx, ty - 1) && _world.Liquid[_world.Index(tx, ty - 1)] > 0) return false;

            byte liqType = _world.LiquidType[idx];
            return liqType switch
            {
                LiquidSim.LiquidShimmer => false,
                LiquidSim.LiquidLava => _hasLavaWalking || HasBuff(BuffID.WaterWalking),
                _ => _hasWaterWalking || HasBuff(BuffID.WaterWalking)
            };
        }

        private float GetExpandedMoveSpeedMultiplier()
        {
            float mult = 1f + _accessoryMoveSpeedBonus;
            if (_hasSandBoots && _world != null && _isGrounded)
            {
                int ftx = WorldMap.WorldToTileX(transform.position.x);
                int fty = WorldMap.WorldToTileY(transform.position.y - 0.1f);
                if (_world.InBounds(ftx, fty) && _world.IsActive(ftx, fty))
                {
                    ushort t = _world.GetTileType(ftx, fty);
                    if (t == TileID.Sand || t == TileID.HardenedSand || t == TileID.Sandstone ||
                        t == TileID.Ebonsand || t == TileID.Crimsand || t == TileID.Pearlsand)
                        mult *= 1.40f;
                }
            }
            return mult;
        }

        private float GetExpandedAccelMultiplier() => _hasMagiluminescence ? 1.5f : 1f;
        private float GetExpandedRocketFuelSeconds() => _hasExtendedRocketBoots ? 1.15f : 0.70f;
        public float GetMeleeKnockBackMultiplier() => _hasTitanKnockback ? 2.0f : 1.0f;
        public float GetPotionCooldownDuration() => _hasPhilosophersStone ? 45f : 60f;

        public int GetArmorPenetration(byte weaponPrefix = 0)
        {
            int pen = _accessoryArmorPen;
            var pref = PrefixUtility.GetPrefix(weaponPrefix);
            if (pref != null) pen += pref.armorPenetrationBonus;
            return pen;
        }

        private bool IsAnkhDebuffBlocked(int buffType)
        {
            if (!_hasAnkhImmunity) return false;
            return buffType == BuffID.Poisoned || buffType == BuffID.Bleeding ||
                   buffType == BuffID.Slow || buffType == BuffID.Confused ||
                   buffType == BuffID.BrokenArmor || buffType == BuffID.Silenced ||
                   buffType == BuffID.Darkness || buffType == BuffID.Frozen ||
                   buffType == BuffID.OnFire;
        }

        private void UpdateLavaImmunity(float dt, bool inLava)
        {
            if (LavaImmuneMax <= 0f)
            {
                LavaImmuneRemaining = 0f;
                return;
            }
            if (inLava)
                LavaImmuneRemaining = Mathf.Max(0f, LavaImmuneRemaining - dt);
            else
                LavaImmuneRemaining = Mathf.Min(LavaImmuneMax, LavaImmuneRemaining + dt * 0.5f);
        }

        private void OnPlayerDamagedAccessoryHooks(int rawDamage)
        {
            if (_hasMagicCuffs && _saveData != null && rawDamage > 0)
            {
                int restore = Mathf.Max(1, rawDamage);
                _saveData.StatMana = Mathf.Min(GetEffectiveMaxMana(), _saveData.StatMana + restore);
                PopupTextManager.SpawnCombatMana(restore, Center);
            }
            if (_hasHoneycomb)
            {
                AddBuff(BuffID.Honey, 5f);
                for (int i = 0; i < 2; i++)
                {
                    Vector2 vel = new Vector2(UnityEngine.Random.Range(-6f, 6f), UnityEngine.Random.Range(4f, 8f));
                    SpawnSubProjectile(ProjectileID.Bee, Center, vel, 14, 0.5f);
                }
            }
            if (_hasStarVeil)
            {
                for (int i = 0; i < 2; i++)
                {
                    Vector2 spawn = new Vector2(Center.x + UnityEngine.Random.Range(-6f, 6f), Center.y + 18f);
                    Vector2 vel = new Vector2(UnityEngine.Random.Range(-3f, 3f), -28f);
                    SpawnSubProjectile(ProjectileID.StarVeilStar, spawn, vel, 35, 2f);
                }
            }
        }
    }
}
