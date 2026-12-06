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

        public void FireGrappleAlongDirection(Vector2 dir)
        {
            if (_player == null || dir.sqrMagnitude < 0.04f) return;
            Vector2 target = _player.Center + dir.normalized * 12f;
            _player.FireGrapple(target);
        }

        /// <summary>
        /// 17.1.4 &amp; 17.2.1 Right-click altFunctionUse for Minion Staffs (MinionNPCTargetAim @ 0x13e91f0)
        /// and Sentry Staffs (ItemCheck_TurretAltFeatureUse @ 0x13e9088).
        /// </summary>
        private bool TryUseSummonOrSentryAltFunction(bool pointerValid, Vector3 screen)
        {
            if (_inventory == null || _player == null) return false;
            var def = _inventory.GetActiveUseItemDef();
            if (def == null) return false;

            int projId = PlayerController2D.ResolveSummonProjectileId(def);
            if (WhipTagCatalog.IsWhipItem(def.id) || WhipTagCatalog.IsWhipProjectile(projId))
                return false;

            if (def.sentry || PlayerController2D.IsSentryProjectile(projId))
            {
                int dismissed = _player.DismissAllSentries();
                if (dismissed > 0)
                {
                    SoundManager.PlayMenuTick();
                    ActionToast?.Invoke($"已解散全部哨兵 ({dismissed})");
                }
                return true;
            }

            if (def.summon || PlayerController2D.IsMinionProjectile(projId))
            {
                Vector3 wp = pointerValid && _camera != null
                    ? _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z))
                    : (Vector3)_player.Center;
                if (_player.MinionNPCTargetAim(wp, doNotDisableIfTheSame: false))
                {
                    var target = _player.GetMinionAttackTargetEnemy();
                    ActionToast?.Invoke(target != null ? $"召唤物锁定：{target.DisplayName}" : "已取消召唤物锁定");
                }
                return true;
            }
            return false;
        }

        private static bool IsItemWorldUsable(ItemDefinition def)
        {
            if (def == null) return false;
            if (PlayerController2D.IsGrappleItem(def.id)) return true;
            if (PlayerController2D.IsFishingPoleOrChumItem(def)) return true;
            if (def.pick > 0 || def.axe > 0 || def.hammer > 0) return true;
            if (def.createTile >= 0 || def.createWall > 0) return true;
            if (def.useAmmo > 0 || def.shoot > 0 || def.damage > 0) return true;
            if (def.healLife > 0 || def.healMana > 0 || def.buffType > 0 || def.mountType >= 0) return true;
            if (IsUtilityUseItem(def) || IsLiquidTool(def.id)) return true;
            return def.id == ItemID.Wrench || def.id == ItemID.BlueWrench || def.id == ItemID.GreenWrench ||
                   def.id == ItemID.YellowWrench || def.id == ItemID.WireCutter;
        }

        private bool CanItemHoldReuse(ItemDefinition def)
        {
            if (def == null) return false;
            if (def.autoReuse || def.channel) return true;
            if (def.pick > 0 || def.axe > 0 || def.hammer > 0) return true;
            if (def.createTile >= 0 || def.createWall > 0) return true;
            if (_player != null && _player.HasMeleeAutoReuseGlove && (def.melee || WhipTagCatalog.IsWhipItem(def.id)))
                return true;
            if (TerrariaInput.ForceAutoSwing && (def.damage > 0 || def.shoot > 0 || def.useAmmo > 0))
                return true;
            return false;
        }

        private static bool IsUtilityUseItem(ItemDefinition def)
        {
            int itemId = def.id;
            return def.lifeIncrease > 0 || def.manaIncreaseOnUse > 0 ||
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
                    ActionToast?.Invoke("克苏鲁之眼只能在夜晚召唤");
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
                    ActionToast?.Invoke("血泪只能在夜晚使用");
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
            if (def.lifeIncrease > 0)
            {
                if (_player.TryUseLifeCrystal(def.lifeIncrease, def.lifeMinimum, def.lifeCap))
                {
                    _inventory.ConsumeSelected(1);
                    _player.TriggerSwing(animSec, def.useStyle > 0 ? def.useStyle : 4);
                }
                return;
            }
            if (def.manaIncreaseOnUse > 0)
            {
                if (_player.TryUseManaCrystal(def.manaIncreaseOnUse, def.manaCap))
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
                if (TryUseHealingItem(def))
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
                    if (!_player.TryAddBuff(def.buffType, sec)) return;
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
            int activeFoodTier = _player.HasBuff(BuffID.WellFed3) ? 3 :
                (_player.HasBuff(BuffID.WellFed2) ? 2 : (_player.HasBuff(BuffID.WellFed) ? 1 : 0));
            ItemDefinition bestFood = null;
            int bestFoodTier = activeFoodTier;
            for (int i = 0; i < InventoryModel.MainSlotCount; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (slot.IsEmpty) continue;
                var def = _inventory.GetItemDef(slot.itemId);
                if (def == null || !def.consumable || def.buffType <= 0) continue;
                if (def.healLife > 0 || def.healMana > 0) continue;
                int tier = PlayerController2D.FoodTier(def.buffType);
                if (tier > 0)
                {
                    if (tier > bestFoodTier || (tier == bestFoodTier && bestFood != null && def.buffTime > bestFood.buffTime))
                    {
                        bestFood = def;
                        bestFoodTier = tier;
                    }
                    continue;
                }
                if (_player.HasBuff(def.buffType)) continue;
                if (PlayerController2D.IsDebuff(def.buffType)) continue;

                float sec = def.buffTime > 0 ? def.buffTime / 60f : 180f;
                if (_player.TryAddBuff(def.buffType, sec)) _inventory.ConsumeItem(def.id, 1);
            }
            if (bestFood != null && _player.TryAddBuff(bestFood.buffType, bestFood.buffTime / 60f))
                _inventory.ConsumeItem(bestFood.id, 1);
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

        private bool TryUseHealingItem(ItemDefinition def)
        {
            if (!_player.TryHealLife(def.healLife, def.potion, def.potionDelayMin, def.potionDelayMax)) return false;
            if (def.buffType > 0 && def.buffTime > 0) _player.AddBuff(def.buffType, def.buffTime / 60f);
            return true;
        }

        private void TryQuickHeal()
        {
            if (_inventory == null || _player == null || _player.SaveData == null) return;
            if (_player.SaveData.StatLife >= _player.SaveData.StatLifeMax) return;

            ItemDefinition best = null;
            for (int i = 0; i < InventoryModel.MainSlotCount; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (slot.IsEmpty) continue;
                var def = _inventory.GetItemDef(slot.itemId);
                if (def == null || def.healLife <= 0) continue;
                if (def.potion && _player.PotionDelay > 0f) continue;

                if (best == null || def.healLife > best.healLife) best = def;
            }

            if (best != null && TryUseHealingItem(best) && best.consumable)
                _inventory.ConsumeItem(best.id, 1);
        }

        private static float GetItemSeconds(int ticks, float fallbackSec)
        {
            return ticks > 0 ? ticks / 60f : fallbackSec;
        }
    }
}
