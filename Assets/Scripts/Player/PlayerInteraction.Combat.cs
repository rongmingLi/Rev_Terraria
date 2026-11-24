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
            bool useAmmoDuringSwing = def.useAmmo > 0;
            _useCooldown = useAmmoDuringSwing ? useSec : Mathf.Max(useSec, animSec);
            _hitEnemiesThisSwing.Clear();
            Vector2 aimDir = ((Vector2)wp - _player.Center).normalized;
            if (aimDir.sqrMagnitude < 0.01f) aimDir = new Vector2(_player.Facing, 0f);
            bool isBowPose = def.useStyle == 5 && def.UsesBowPose;
            float aimDeg = ComputeAimAngleDeg(wp);
            if (isBowPose)
            {
                if (aimDir.x != 0f) _player.SetFacing(aimDir.x > 0f ? 1 : -1);
                aimDeg = Mathf.Atan2(aimDir.y, Mathf.Abs(aimDir.x)) * Mathf.Rad2Deg;
            }
            _player.TriggerSwing(animSec, def.useStyle, aimDeg, isBowPose, continueCurrent: useAmmoDuringSwing);

            int baseManaCost = PrefixUtility.GetEffectiveMana(def, prefix);
            int manaCost = baseManaCost > 0 ? Mathf.Max(1, Mathf.RoundToInt(baseManaCost * _player.GetManaCostMultiplier())) : 0;
            if (def.id == ItemID.SpaceGun && _player.ActiveArmorSet.BenefitKey == "Meteor")
                manaCost = 0;
            if (manaCost > 0 && _player.SaveData != null)
            {
                if (_player.SaveData.StatMana < manaCost && _player.HasManaFlower)
                    TryQuickMana();
                if (_player.SaveData.StatMana < manaCost)
                    return;
                _player.SaveData.StatMana -= manaCost;
            }

            int critChance = PrefixUtility.GetEffectiveCrit(def, prefix) + _player.GetBonusCrit();
            float totalKb = PrefixUtility.GetEffectiveKnockBack(def, prefix);
            if (def.melee) totalKb *= _player.GetMeleeKnockBackMultiplier();
            int armorPen = _player.GetArmorPenetration(prefix);

            // 17.1.3 Minion Staff: FreeUpPetsAndMinions -> apply buff -> SpawnMinionOnCursor with originalDamage
            if (isMinionStaff)
            {
                SoundManager.Play("Item_44", 0.6f, 0.06f);
                _player.FreeUpPetsAndMinions(def);
                int baseSummonDmg = Mathf.Max(1, PrefixUtility.GetEffectiveDamage(def, prefix));
                _player.SpawnMinionOnCursor(def, wp, baseSummonDmg, totalKb, _enemyMgr);
                return;
            }

            // 17.1.4 & 17.4.5 Sentry Staff: FindSentryRestingSpot -> spawn sentry with originalDamage -> UpdateMaxTurrets FIFO
            if (isSentryStaff)
            {
                SoundManager.Play("Item_44", 0.6f, 0.06f);
                Vector2 sentryPos = _player.FindSentryRestingSpot(wp, def.id);
                int baseSentryDmg = Mathf.Max(1, PrefixUtility.GetEffectiveDamage(def, prefix));
                int dynSentryDmg = Mathf.Max(1, (int)(baseSentryDmg * _player.GetSummonDamageMultiplier() + 5e-6f));
                var projGo = new GameObject($"Sentry_{resolvedSummonProj}");
                var proj = projGo.AddComponent<ProjectileEntity>();
                Sprite projSp = _enemyMgr != null ? _enemyMgr.GetProjectileSprite(resolvedSummonProj) : null;
                proj.SourceItemId = def.id;
                proj.InitializeFromDef(resolvedSummonProj, _world, _worldCtrl, _player, projSp, sentryPos, Vector2.zero, dynSentryDmg, totalKb, 0, 0, forceFriendly: true);
                proj.OriginalDamage = baseSentryDmg;
                proj.IsSentry = true;
                _player.UpdateMaxTurrets();
                return;
            }

            // 17.2.2 Whip: DefaultToWhip + tagDamageBonus from prefix + SummonDamageMultiplier
            if (isWhipWeapon)
            {
                SoundManager.Play("Item_152", 0.55f, 0.06f);
                int baseWhipDmg = PrefixUtility.GetEffectiveDamage(def, prefix);
                int totalWhipDmg = Mathf.Max(1, (int)(baseWhipDmg * _player.GetSummonDamageMultiplier() + 5e-6f));
                var pref = PrefixUtility.GetPrefix(prefix);
                var projGo = new GameObject($"Whip_{resolvedSummonProj}");
                var proj = projGo.AddComponent<ProjectileEntity>();
                Sprite projSp = _enemyMgr != null ? _enemyMgr.GetProjectileSprite(resolvedSummonProj) : null;
                proj.SourceItemId = def.id;
                proj.BonusTagDamage = pref != null ? pref.tagDamageBonus : 0;
                proj.InitializeFromDef(resolvedSummonProj, _world, _worldCtrl, _player, projSp, _player.Center, aimDir, totalWhipDmg, totalKb, 0, 0, forceFriendly: true);
                proj.RemainingLifeSec = animSec;
                return;
            }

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
                    float ammoTotalKb = totalKb + (ammoDef != null ? ammoDef.knockBack : 0f);
                    int projId = (ammoDef != null && ammoDef.shoot > 0) ? ammoDef.shoot : (def.shoot > 0 ? def.shoot : ProjectileID.WoodenArrowFriendly);

                    var projGo = new GameObject($"Projectile_{projId}");
                    var proj = projGo.AddComponent<ProjectileEntity>();
                    proj.BonusArmorPenetration = armorPen - _player.GetArmorPenetration(0);
                    Sprite projSp = _enemyMgr != null ? _enemyMgr.GetProjectileSprite(projId) : null;
                    proj.InitializeFromDef(projId, _world, _worldCtrl, _player, projSp, _player.Center + aimDir * 0.8f, aimDir * speed, totalDmg, ammoTotalKb, critChance, ammoDef != null ? ammoDef.id : 0, forceFriendly: true);
                }
            }
            else if (def.shoot > 0)
            {
                SoundManager.PlaySwing();
                float baseShootSpd = PrefixUtility.GetEffectiveShootSpeed(def, prefix);
                float speed = (baseShootSpd > 0f ? baseShootSpd : 9f) * 2.8f;
                int totalDmg = Mathf.Max(1, Mathf.RoundToInt(PrefixUtility.GetEffectiveDamage(def, prefix) * _player.GetDamageMultiplier()));

                var projGo = new GameObject($"Projectile_{def.shoot}");
                var proj = projGo.AddComponent<ProjectileEntity>();
                proj.BonusArmorPenetration = armorPen - _player.GetArmorPenetration(0);
                proj.TargetWorldPos = wp;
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
