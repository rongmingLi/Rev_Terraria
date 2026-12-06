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
    public partial class PlayerInteraction
    {
        private void TickBurstRangedShots(float dt, bool pointerValid, Vector3 screen)
        {
            if (_burstShotsRemaining <= 0) return;
            if (_player == null || _player.IsDead || _inventory == null)
            {
                _burstShotsRemaining = 0;
                return;
            }
            var curDef = _inventory.GetActiveUseItemDef();
            if (curDef == null || curDef.id != _burstWeaponItemId)
            {
                _burstShotsRemaining = 0;
                return;
            }

            _burstShotTimer -= dt;
            if (_burstShotTimer <= 0f)
            {
                _burstShotsRemaining--;
                _burstShotTimer += _burstShotInterval;
                Vector3 wp = (_lockOn != null && _lockOn.Enabled)
                    ? (Vector3)_lockOn.PredictedPosition
                    : (pointerValid
                        ? _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z))
                        : new Vector3(_player.Center.x + _player.Facing * 4f, _player.Center.y, 0f));
                FireRangedAmmoSubShot(curDef, _burstWeaponPrefix, wp, isFirstBurstShot: false);
            }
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
            int resolvedSummonProj = PlayerController2D.ResolveSummonProjectileId(def);
            bool isWhipWeapon = WhipTagCatalog.IsWhipItem(def.id) || WhipTagCatalog.IsWhipProjectile(resolvedSummonProj);
            bool isMinionStaff = !isWhipWeapon && PlayerController2D.IsMinionProjectile(resolvedSummonProj);
            bool isSentryStaff = !isWhipWeapon && (def.sentry || PlayerController2D.IsSentryProjectile(resolvedSummonProj));

            float spdMult = isWhipWeapon
                ? _player.GetWhipAttackSpeedMultiplier()
                : ((def.melee && def.useAmmo <= 0) ? _player.GetMeleeSpeedMultiplier() : 1f);
            float actionSpeed = Mathf.Max(0.25f, spdMult);
            float baseAnimSec = GetItemSeconds(effAnimTicks, 0.28f);
            float animSec = baseAnimSec / actionSpeed;
            float useSec = GetItemSeconds(effUseTicks, baseAnimSec) / actionSpeed;

            // Multi-round burst weapons (Clockwork Assault Rifle 434: 12/4=3, Flamethrower 506: 30/6=5, Eventide 4953, Paintball Gun 3350: 24/9)
            bool isBurstRanged = (def.useAmmo > 0 || def.ranged) && !RangedCombatRules.IsChanneledRangedWeapon(def) &&
                                 effAnimTicks > effUseTicks && effUseTicks > 0 && (effAnimTicks / effUseTicks) >= 2;
            _useCooldown = isBurstRanged ? animSec : (def.useAmmo > 0 ? useSec : Mathf.Max(useSec, animSec));
            _hitEnemiesThisSwing.Clear();
            _hitClothierThisSwing = false;

            Vector2 aimDir = ((Vector2)wp - _player.Center).normalized;
            if (aimDir.sqrMagnitude < 0.01f) aimDir = new Vector2(_player.Facing, 0f);
            bool isBowPose = def.useStyle == 5 && def.UsesBowPose;
            float aimDeg = ComputeAimAngleDeg(wp);
            if (isBowPose)
            {
                if (aimDir.x != 0f) _player.SetFacing(aimDir.x > 0f ? 1 : -1);
                aimDeg = Mathf.Atan2(aimDir.y, Mathf.Abs(aimDir.x)) * Mathf.Rad2Deg;
            }

            if (RangedCombatRules.IsChanneledRangedWeapon(def))
            {
                _player.RequestChannelTool(def.id, aimDeg);
                EnsureHeldChannelToolProjectile(def, wp);
            }
            else
            {
                _player.TriggerSwing(animSec, def.useStyle > 0 ? def.useStyle : 1, aimDeg, isBowPose, continueCurrent: def.useAmmo > 0 && !isBurstRanged);
            }

            int baseManaCost = PrefixUtility.GetEffectiveMana(def, prefix);
            int manaCost = baseManaCost > 0 ? Mathf.Max(1, Mathf.RoundToInt(baseManaCost * _player.GetManaCostMultiplier())) : 0;
            if (def.id == ItemID.SpaceGun && _player.ActiveArmorSet.Effects?.freeSpaceGun == true)
                manaCost = 0;
            if (manaCost > 0 && _player.SaveData != null)
            {
                if (_player.SaveData.StatMana < manaCost && _player.HasManaFlower)
                    TryQuickMana();
                if (_player.SaveData.StatMana < manaCost)
                    return;
                _player.SaveData.StatMana -= manaCost;
            }

            int critChance = PrefixUtility.GetEffectiveCrit(def, prefix) + _player.GetBonusCrit(def);
            float totalKb = PrefixUtility.GetEffectiveKnockBack(def, prefix);
            if (def.melee) totalKb *= _player.GetMeleeKnockBackMultiplier();
            int armorPen = _player.GetArmorPenetration(prefix);

            if (isMinionStaff)
            {
                SoundManager.Play("Item_44", 0.6f, 0.06f);
                _player.FreeUpPetsAndMinions(def);
                int baseSummonDmg = Mathf.Max(1, PrefixUtility.GetEffectiveDamage(def, prefix));
                _player.SpawnMinionOnCursor(def, wp, baseSummonDmg, totalKb, _enemyMgr);
                return;
            }

            if (isSentryStaff)
            {
                SoundManager.Play("Item_44", 0.6f, 0.06f);
                Vector2 sentryPos = _player.FindSentryRestingSpot(wp, def.id);
                int baseSentryDmg = Mathf.Max(1, PrefixUtility.GetEffectiveDamage(def, prefix));
                int dynSentryDmg = Mathf.Max(1, (int)(baseSentryDmg * _player.GetSummonDamageMultiplier() + 5e-6f));
                SpawnConfiguredProjectile(resolvedSummonProj, sentryPos, Vector2.zero, dynSentryDmg, totalKb, 0, 0, def.id, 0);
                for (int i = ProjectileEntity.ActiveProjectiles.Count - 1; i >= 0; i--)
                {
                    var p = ProjectileEntity.ActiveProjectiles[i];
                    if (p != null && p.Owner == _player && p.ProjId == resolvedSummonProj)
                    {
                        p.OriginalDamage = baseSentryDmg;
                        p.IsSentry = true;
                        break;
                    }
                }
                _player.UpdateMaxTurrets();
                return;
            }

            if (isWhipWeapon)
            {
                SoundManager.Play("Item_152", 0.55f, 0.06f);
                int baseWhipDmg = PrefixUtility.GetEffectiveDamage(def, prefix);
                int totalWhipDmg = Mathf.Max(1, (int)(baseWhipDmg * _player.GetSummonDamageMultiplier() + 5e-6f));
                var pref = PrefixUtility.GetPrefix(prefix);
                var proj = SpawnConfiguredProjectile(resolvedSummonProj, _player.Center, aimDir, totalWhipDmg, totalKb, 0, 0, def.id, 0);
                if (proj != null)
                {
                    proj.BonusTagDamage = pref != null ? pref.tagDamageBonus : 0;
                    proj.RemainingLifeSec = animSec;
                }
                return;
            }

            if (def.useAmmo > 0)
            {
                if (FireRangedAmmoSubShot(def, prefix, wp, isFirstBurstShot: true) && isBurstRanged)
                {
                    int burstCount = Mathf.Clamp(effAnimTicks / Mathf.Max(1, effUseTicks), 2, 6);
                    _burstShotsRemaining = burstCount - 1;
                    _burstShotInterval = useSec;
                    _burstShotTimer = useSec;
                    _burstWeaponItemId = def.id;
                    _burstWeaponPrefix = prefix;
                }
                return;
            }

            if (def.shoot > 0)
            {
                // Non-ammo ranged/magic/melee projectile weapons (Toxikarp, Paintball Gun, Piranha Gun, Harpoon, Pew-matic Horn, Thrown, Magic)
                if (def.id == 1156) // Piranha Gun: only 1 active mechanical piranha while held
                {
                    for (int i = 0; i < ProjectileEntity.ActiveProjectiles.Count; i++)
                    {
                        var ap = ProjectileEntity.ActiveProjectiles[i];
                        if (ap != null && ap.Owner == _player && ap.ProjId == 190) return;
                    }
                }
                string snd = def.ranged ? RangedCombatRules.GetRangedUseSoundClip(def) : "Item_1";
                SoundManager.Play(snd, 0.55f, 0.06f);

                float baseShootSpd = PrefixUtility.GetEffectiveShootSpeed(def, prefix);
                bool thrownExplosive = ProjectileEntity.IsThrownExplosive(def.shoot);
                float velScale = (def.ranged || def.useStyle == 13 || thrownExplosive) ? TerrariaPhysics.VelocityScale : 2.8f;
                float speed = (baseShootSpd > 0f ? baseShootSpd : 9f) * velScale;
                float dmgMult = def.ranged ? _player.GetRangedDamageMultiplier(false) : _player.GetDamageMultiplier(isMagic: def.magic);
                int totalDmg = Mathf.Max(1, Mathf.RoundToInt(PrefixUtility.GetEffectiveDamage(def, prefix) * dmgMult));

                Vector2 spawnPos = def.useStyle == 13 ? _player.Center : (_player.Center + aimDir * 0.8f);
                var proj = SpawnConfiguredProjectile(def.shoot, spawnPos, aimDir * speed, totalDmg, totalKb, critChance, 0, def.id, armorPen - _player.GetArmorPenetration(0));
                if (proj != null) proj.TargetWorldPos = wp;

                if (isBurstRanged && def.ranged && !def.consumable)
                {
                    int burstCount = Mathf.Clamp(effAnimTicks / Mathf.Max(1, effUseTicks), 2, 4);
                    _burstShotsRemaining = burstCount - 1;
                    _burstShotInterval = useSec;
                    _burstShotTimer = useSec;
                    _burstWeaponItemId = def.id;
                    _burstWeaponPrefix = prefix;
                }
                if (def.consumable)
                    _inventory.ConsumeSelected(1);
            }
            else
            {
                SoundManager.PlaySwing();
            }
        }

        private bool FireRangedAmmoSubShot(ItemDefinition def, byte prefix, Vector3 wp, bool isFirstBurstShot)
        {
            if (def == null || _inventory == null || _player == null) return false;

            Vector2 aimDir = ((Vector2)wp - _player.Center).normalized;
            if (aimDir.sqrMagnitude < 0.01f) aimDir = new Vector2(_player.Facing, 0f);
            if (Mathf.Abs(wp.x - _player.Center.x) > 0.1f)
                _player.SetFacing(wp.x > _player.Center.x ? 1 : -1);

            // Handle Paintball Gun (3350) burst sub-shots (no ammo required)
            if (def.useAmmo <= 0 && def.shoot > 0)
            {
                SoundManager.Play(RangedCombatRules.GetRangedUseSoundClip(def), 0.52f, 0.06f);
                float spd = Mathf.Max(6f, PrefixUtility.GetEffectiveShootSpeed(def, prefix)) * TerrariaPhysics.VelocityScale;
                int dmg = Mathf.Max(1, Mathf.RoundToInt(PrefixUtility.GetEffectiveDamage(def, prefix) * _player.GetRangedDamageMultiplier(false)));
                float kb = PrefixUtility.GetEffectiveKnockBack(def, prefix);
                int crit = PrefixUtility.GetEffectiveCrit(def, prefix) + _player.GetBonusCrit(def);
                int bonusPen = _player.GetArmorPenetration(prefix) - _player.GetArmorPenetration(0);
                Vector2 spreadDir = RotateVec(aimDir, Random.Range(-3.5f, 3.5f));
                SpawnConfiguredProjectile(def.shoot, _player.Center + spreadDir * 0.8f, spreadDir * spd, dmg, kb, crit, 0, def.id, bonusPen);
                return true;
            }

            float armorAmmoSave = Mathf.Max(_player.ActiveArmorSet.AmmoSaveChance, _player.ActiveArmorSet.Effects?.ammoSaveChance ?? 0f);
            bool conserveAmmo = RangedCombatRules.ShouldConserveAmmo(
                def,
                isFirstBurstShot,
                _player.HasMagicQuiver,
                _player.HasBuff(BuffID.AmmoBox),
                _player.HasBuff(BuffID.AmmoReservation),
                armorAmmoSave,
                () => Random.value);

            if (!_inventory.FindAndConsumeAmmo(def.useAmmo, out var ammoDef, conserveAmmo))
                return false;

            if (isFirstBurstShot || def.shoot != 85)
                SoundManager.Play(RangedCombatRules.GetRangedUseSoundClip(def), 0.55f, 0.06f);

            float effShootSpd = PrefixUtility.GetEffectiveShootSpeed(def, prefix);
            int effWeaponDmg = PrefixUtility.GetEffectiveDamage(def, prefix);
            float effKb = PrefixUtility.GetEffectiveKnockBack(def, prefix);
            int critChance = PrefixUtility.GetEffectiveCrit(def, prefix) + _player.GetBonusCrit(def);
            int bonusArmorPen = _player.GetArmorPenetration(prefix) - _player.GetArmorPenetration(0);

            RangedCombatRules.ResolveRangedShot(
                def,
                ammoDef,
                effShootSpd,
                effWeaponDmg,
                effKb,
                _player.GetRangedDamageMultiplier(false),
                _player.GetRangedDamageMultiplier(true),
                _player.HasMagicQuiver,
                _player.HasMoltenQuiver,
                _player.HasBuff(BuffID.Archery),
                out int projId,
                out float speed,
                out int totalDmg,
                out float ammoTotalKb);

            Vector2 muzzle = _player.Center + aimDir * 0.85f;
            _channeledRangedVolleyCount++;

            // 1:1 Vanilla ItemCheck_Shoot multi-shot, sky-rain, shotgun, & endgame channeled patterns
            switch (def.id)
            {
                case 3029: // Daedalus Stormbow: 3..4 arrows raining from above onto cursor
                {
                    int count = (projId == 91 || projId == 4 || projId == 5 || projId == 41) ? 3 : (Random.value < 0.33f ? 4 : 3);
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 skyPos = new Vector2(wp.x + Random.Range(-7.5f, 7.5f), _player.Center.y + Random.Range(34f, 40f));
                        Vector2 toTarget = ((Vector2)wp + new Vector2(Random.Range(-2.2f, 2.2f), 0f) - skyPos).normalized;
                        SpawnConfiguredProjectile(projId, skyPos, toTarget * speed, totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    }
                    break;
                }
                case 4381: // Blood Rain Bow: 1..3 blood arrows raining from sky
                {
                    int count = Random.Range(2, 4);
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 skyPos = new Vector2(wp.x + Random.Range(-4.5f, 4.5f), _player.Center.y + Random.Range(32f, 38f));
                        Vector2 toTarget = ((Vector2)wp + new Vector2(Random.Range(-1.4f, 1.4f), 0f) - skyPos).normalized;
                        SpawnConfiguredProjectile(projId, skyPos, toTarget * speed, totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    }
                    break;
                }
                case 2624: // Tsunami: 5 parallel-fanned arrows
                {
                    Vector2 perp = new Vector2(-aimDir.y, aimDir.x);
                    for (int i = -2; i <= 2; i++)
                    {
                        Vector2 spawn = muzzle + perp * (i * 0.42f);
                        Vector2 dir = RotateVec(aimDir, i * 1.4f);
                        SpawnConfiguredProjectile(projId, spawn, dir * speed, totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    }
                    break;
                }
                case 1229: // Chlorophyte Shotbow: 2..3 arrows
                {
                    int count = Random.Range(2, 4);
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 dir = RotateVec(aimDir, Random.Range(-4.5f, 4.5f));
                        SpawnConfiguredProjectile(projId, muzzle, dir * speed, totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    }
                    break;
                }
                case 3859: // Aerial Bane (DD2BetsyBow): 5-arrow fan
                {
                    for (int i = -2; i <= 2; i++)
                    {
                        Vector2 dir = RotateVec(aimDir, i * 4.5f);
                        SpawnConfiguredProjectile(projId, muzzle, dir * speed, totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    }
                    break;
                }
                case 4953: // Eventide: twilight lance fan
                {
                    Vector2 dir = RotateVec(aimDir, Random.Range(-4f, 4f));
                    SpawnConfiguredProjectile(projId, muzzle, dir * speed, totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    break;
                }
                case 3540: // Phantasm: 4-arrow volley while channeled
                {
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 offset = new Vector2(Random.Range(-0.25f, 0.25f), Random.Range(-0.25f, 0.25f));
                        Vector2 dir = RotateVec(aimDir, Random.Range(-3.2f, 3.2f));
                        var p = SpawnConfiguredProjectile(projId, muzzle + offset, dir * speed, totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                        if (p != null) p.Ai1 = 3540f; // Flag to spawn PhantasmArrow (631) on enemy hit
                    }
                    break;
                }
                case 3854: // Phantom Phoenix: arrows + every 4th volley fires giant firebird (706)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        Vector2 dir = RotateVec(aimDir, (i - 0.5f) * 3f);
                        SpawnConfiguredProjectile(projId, muzzle, dir * speed, totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    }
                    if (_channeledRangedVolleyCount % 4 == 0)
                    {
                        SoundManager.Play("Item_45", 0.6f, 0.05f);
                        SpawnConfiguredProjectile(706, muzzle, aimDir * (14f * TerrariaPhysics.VelocityScale), totalDmg * 2, ammoTotalKb * 1.4f, critChance, 0, def.id, bonusArmorPen);
                    }
                    break;
                }
                case 3475: // Vortex Beater: rapid inaccurate bullets + homing Vortex Rocket (616) every 3rd shot
                {
                    Vector2 dir = RotateVec(aimDir, Random.Range(-6f, 6f));
                    SpawnConfiguredProjectile(projId, muzzle, dir * speed, totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    if (_channeledRangedVolleyCount % 3 == 0)
                    {
                        SoundManager.Play("Item_61", 0.5f, 0.06f);
                        Vector2 rDir = RotateVec(aimDir, Random.Range(-10f, 10f));
                        SpawnConfiguredProjectile(616, muzzle, rDir * (10f * TerrariaPhysics.VelocityScale), Mathf.RoundToInt(totalDmg * 1.4f), ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    }
                    break;
                }
                case 3930: // Celebration Mk2: cycling multi-rocket barrage
                {
                    int count = 2;
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 dir = RotateVec(aimDir, Random.Range(-6.5f, 6.5f));
                        SpawnConfiguredProjectile(projId, muzzle, dir * speed, totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    }
                    break;
                }
                case 534:  // Shotgun (4..5 pellets)
                case 964:  // Boomstick (3..4 pellets)
                case 679:  // Tactical Shotgun (6 pellets)
                case 4703: // Quad-Barrel Shotgun (6..8 wide pellets)
                {
                    int pellets = def.id == 964 ? Random.Range(3, 5) : (def.id == 534 ? Random.Range(4, 6) : (def.id == 679 ? 6 : Random.Range(6, 9)));
                    float spreadDeg = def.id == 4703 ? 22f : (def.id == 679 ? 7f : 11f);
                    for (int i = 0; i < pellets; i++)
                    {
                        Vector2 dir = RotateVec(aimDir, Random.Range(-spreadDeg, spreadDeg));
                        float spdJitter = speed * Random.Range(0.88f, 1.10f);
                        SpawnConfiguredProjectile(projId, muzzle, dir * spdJitter, totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    }
                    break;
                }
                case 3788: // Onyx Blaster: 4 pellets + 1 central explosive Onyx crystal (661)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 dir = RotateVec(aimDir, Random.Range(-8.5f, 8.5f));
                        SpawnConfiguredProjectile(projId, muzzle, dir * (speed * Random.Range(0.9f, 1.08f)), totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    }
                    SpawnConfiguredProjectile(661, muzzle, aimDir * (14f * TerrariaPhysics.VelocityScale), totalDmg * 2, ammoTotalKb * 1.5f, critChance, 0, def.id, bonusArmorPen);
                    break;
                }
                case 2797: // Xenopopper: 4..5 bubbles (444) that pop into projId aimed at wp!
                {
                    int bubbles = Random.Range(4, 6);
                    for (int i = 0; i < bubbles; i++)
                    {
                        Vector2 bDir = RotateVec(aimDir, Random.Range(-25f, 25f));
                        var b = SpawnConfiguredProjectile(444, muzzle, bDir * (7f * TerrariaPhysics.VelocityScale), totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                        if (b != null)
                        {
                            b.TargetWorldPos = wp;
                            b.Ai0 = speed;
                            b.Ai1 = projId;
                        }
                    }
                    break;
                }
                case 2888: // The Bee's Knees: wooden arrow turns into 469, or regular arrows
                default:
                {
                    float inaccuracy = (def.id == 2270) ? 10f : ((def.id == 1929) ? 7.5f : ((def.id == 98) ? 2.5f : ((def.id == 3019 && projId == 485) ? 9f : 0f)));
                    Vector2 dir = inaccuracy > 0f ? RotateVec(aimDir, Random.Range(-inaccuracy, inaccuracy)) : aimDir;
                    var p = SpawnConfiguredProjectile(projId, muzzle, dir * speed, totalDmg, ammoTotalKb, critChance, 0, def.id, bonusArmorPen);
                    if (p != null)
                        p.TargetWorldPos = wp;
                    break;
                }
            }
            return true;
        }

        private ProjectileEntity SpawnConfiguredProjectile(
            int projId,
            Vector2 spawnPos,
            Vector2 velocity,
            int damage,
            float knockBack,
            int critChance,
            int dropItemId,
            int sourceItemId,
            int bonusArmorPen)
        {
            var projGo = new GameObject($"Projectile_{projId}");
            var proj = projGo.AddComponent<ProjectileEntity>();
            proj.SourceItemId = sourceItemId;
            proj.BonusArmorPenetration = bonusArmorPen;
            Sprite[] frames = _enemyMgr != null ? _enemyMgr.GetProjectileFrames(projId) : null;
            Sprite projSp = (frames != null && frames.Length > 0) ? frames[0] : (_enemyMgr != null ? _enemyMgr.GetProjectileSprite(projId) : null);
            proj.SetSpriteFrames(frames);
            proj.InitializeFromDef(projId, _world, _worldCtrl, _player, projSp, spawnPos, velocity, damage, knockBack, critChance, dropItemId, forceFriendly: true);
            return proj;
        }

        private static Vector2 RotateVec(Vector2 v, float degrees)
        {
            float rad = degrees * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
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
            if (!_hitClothierThisSwing)
                _hitClothierThisSwing = _player.TryHitClothier(Rect.MinMaxRect(minX, minY, maxX, maxY),
                    PrefixUtility.GetEffectiveDamage(def, prefix));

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
                        if (!_world.InBounds(tx, ty) || !_world.IsActive(tx, ty)) continue;
                        ushort pType = _world.GetTileType(tx, ty);
                        if (pType == TileID.RollingCactus)
                        {
                            float pushDir = WorldMap.TileToWorldX(tx) >= _player.Center.x ? 1f : -1f;
                            TryTriggerRollingCactus(tx, ty, pushDir);
                            continue;
                        }
                        if (pType == TileID.AntlionLarva)
                        {
                            TryTriggerAntlionLarva(tx, ty);
                            continue;
                        }
                        if (TileRules.IsCuttablePlant(pType) || TileFraming.IsVineTile(pType) || pType == TileID.Cobweb)
                        {
                            int pIdx = _world.Index(tx, ty);
                            int dropId = TileRules.GetDropItemForTile(pType, _world.FrameX[pIdx], _world.FrameY[pIdx]);
                            _world.ClearTile(tx, ty);
                            TileFraming.FrameNeighborhood(_world, tx, ty);
                            DustManager.SpawnTileDust(tx, ty, pType, 5);
                            if (dropId > 0 && _worldCtrl != null)
                                _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
                            if (pType == TileID.MushroomPlants && _worldCtrl != null && Random.value < 0.025f)
                                _worldCtrl.SpawnDrop(ItemID.MushroomGrassSeeds, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
                            if (TileFraming.IsVineTile(pType))
                                CascadeCutHangingVinesBelow(tx, ty);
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
                    int critChance = PrefixUtility.GetEffectiveCrit(def, prefix) + _player.GetBonusCrit(def);
                    bool isCrit = Random.value < Mathf.Clamp01(critChance * 0.01f);
                    int effBaseDmg = PrefixUtility.GetEffectiveDamage(def, prefix);
                    float dmgWithMult = effBaseDmg * _player.GetDamageMultiplier(isMagic: def.magic);
                    int finalDmg = Mathf.Max(1, Mathf.RoundToInt(dmgWithMult * Random.Range(0.85f, 1.15f))) * (isCrit ? 2 : 1);
                    float kbDir = ec.x >= _player.Center.x ? 1f : -1f;
                    float kb = PrefixUtility.GetEffectiveKnockBack(def, prefix) * (def.melee ? _player.GetMeleeKnockBackMultiplier() : 1f);
                    enemy.TakeDamage(finalDmg, kbDir, kb, isCrit, _player.GetArmorPenetration(prefix));
                }
            }
        }

        private float ComputeAimAngleDeg(Vector2 targetWorld)
        {
            Vector2 delta = targetWorld - _player.Center;
            float localX = Mathf.Max(0.05f, Mathf.Abs(delta.x));
            return Mathf.Atan2(delta.y, localX) * Mathf.Rad2Deg;
        }
    }
}
