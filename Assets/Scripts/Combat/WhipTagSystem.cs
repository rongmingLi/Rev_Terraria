using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.Player;
using UnityEngine;

namespace TerrariaMod.Combat
{
    /// <summary>
    /// Vanilla Terraria v1.4.5.6.4 WhipTagEffect base &amp; 7 polymorphic subclasses
    /// (dump.cs &amp; ARM64 @ 0xa8f800..0xa907f0).
    /// </summary>
    public class WhipTagEffect
    {
        public int PlayerBuffId;
        public int PlayerBuffTime = 180;
        public bool PlayerBuffAppliedManually;
        public int CritChance;
        public int TagDamage;
        public int TagDuration = 240; // 240 ticks = 4.0s

        public virtual bool CanApplyTagToNPC(int npcId)
        {
            return !WhipTagCatalog.IsNpcImmuneToWhips(npcId);
        }

        public virtual void OnRemovedFromPlayer(PlayerController2D player)
        {
            if (!ReferenceEquals(player, null) && player != null && PlayerBuffId > 0)
                player.RemoveBuffByType(PlayerBuffId);
        }

        public virtual void OnTagAppliedToNPC(PlayerController2D player, EnemyEntity enemy)
        {
            AddTheBuff(player);
        }

        protected void AddTheBuff(PlayerController2D player)
        {
            if (!ReferenceEquals(player, null) && player != null && !PlayerBuffAppliedManually && PlayerBuffId > 0)
                player.AddBuff(PlayerBuffId, PlayerBuffTime / 60f);
        }

        public virtual void ModifyTaggedHit(
            PlayerController2D owner,
            ProjectileEntity proj,
            EnemyEntity npc,
            ref int damageDealt,
            ref bool crit)
        {
            if (proj == null) return;
            float mult = proj.SummonTagDamageMultiplier;
            damageDealt += (int)(mult * (TagDamage + proj.BonusTagDamage));
            if (Random.Range(0, 100) < CritChance)
                crit = true;
        }

        public virtual bool CanRunHitEffects(PlayerController2D owner, ProjectileEntity proj, EnemyEntity npc)
        {
            return proj != null && proj.IsSummonOrSentryOrShot;
        }

        public virtual void OnTaggedHit(
            PlayerController2D owner,
            ProjectileEntity proj,
            EnemyEntity npc,
            int hitsRemainingToCalculator)
        {
        }

        public virtual void ModifyProcHit(
            PlayerController2D owner,
            ProjectileEntity proj,
            EnemyEntity npc,
            ref int damageDealt,
            ref bool crit)
        {
        }

        public virtual void OnProcHit(
            PlayerController2D owner,
            ProjectileEntity proj,
            EnemyEntity npc,
            int hitsRemainingToCalculator)
        {
        }
    }

    public sealed class WhipTagEffect_Kaleidoscope : WhipTagEffect
    {
        public override void OnTaggedHit(PlayerController2D owner, ProjectileEntity proj, EnemyEntity npc, int hitsRemaining)
        {
            if (npc != null)
                DustManager.SpawnColorBurst(npc.Center, new Color(0.95f, 0.45f, 1.0f, 1f), 7, 5.5f);
        }
    }

    public sealed class WhipTagEffect_DarkHarvest : WhipTagEffect
    {
        public override void OnTaggedHit(PlayerController2D owner, ProjectileEntity proj, EnemyEntity npc, int hitsRemaining)
        {
            if (npc == null) return;
            // SpawnBlackLightning @ 0xa9040c: arc damage to nearby enemies
            DustManager.SpawnColorBurst(npc.Center, new Color(0.55f, 0.2f, 0.85f, 1f), 9, 6.5f);
            int arcDmg = Mathf.Max(1, proj != null ? proj.CurrentDamage / 2 : 15);
            for (int i = EnemyEntity.ActiveEnemies.Count - 1; i >= 0; i--)
            {
                var other = EnemyEntity.ActiveEnemies[i];
                if (other == null || !other.IsAlive || other == npc) continue;
                if (Vector2.Distance(other.Center, npc.Center) <= 10f)
                {
                    DustManager.SpawnColorBurst(other.Center, new Color(0.48f, 0.15f, 0.78f, 1f), 6, 4.5f);
                    float kbDir = other.Center.x >= npc.Center.x ? 1f : -1f;
                    other.TakeDamage(arcDmg, kbDir, 1f, false);
                }
            }
        }
    }

    public sealed class WhipTagEffect_Firecracker : WhipTagEffect
    {
        private const float ProcDamageMultiplier = 1.75f; // +1.75x bonus => 2.75x total (@ 0xa90710)

        public override void ModifyProcHit(PlayerController2D owner, ProjectileEntity proj, EnemyEntity npc, ref int damageDealt, ref bool crit)
        {
            damageDealt += (int)(damageDealt * ProcDamageMultiplier);
        }

        public override void OnProcHit(PlayerController2D owner, ProjectileEntity proj, EnemyEntity npc, int hitsRemaining)
        {
            if (npc != null)
            {
                DustManager.SpawnColorBurst(npc.Center, new Color(1.0f, 0.48f, 0.12f, 1f), 16, 8f);
                SoundManager.PlayNpcHit();
            }
        }
    }

    public sealed class WhipTagEffect_Starcrash : WhipTagEffect
    {
        public override void OnProcHit(PlayerController2D owner, ProjectileEntity proj, EnemyEntity npc, int hitsRemaining)
        {
            if (npc == null || owner == null) return;
            int meteorDmg = Mathf.Max(15, proj != null ? (int)(proj.CurrentDamage * 1.35f) : 25);
            Vector2 spawnPos = npc.Center + new Vector2(Random.Range(-4f, 4f), 14f);
            Vector2 vel = (npc.Center - spawnPos).normalized * 24f;
            owner.SpawnSubProjectile(ProjectileID.MeteorWhipMeteor, spawnPos, vel, meteorDmg, 2.5f);
            DustManager.SpawnColorBurst(npc.Center, new Color(1.0f, 0.6f, 0.2f, 1f), 10, 6f);
        }
    }

    public sealed class WhipTagEffect_ViolentDisplayOfFlower : WhipTagEffect
    {
        public override void OnProcHit(PlayerController2D owner, ProjectileEntity proj, EnemyEntity npc, int hitsRemaining)
        {
            if (npc == null || owner == null) return;
            int petalDmg = Mathf.Max(20, proj != null ? proj.CurrentDamage : 45);
            for (int i = 0; i < 3; i++)
            {
                float ang = (i * 120f + Random.Range(-20f, 20f)) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                owner.SpawnSubProjectile(ProjectileID.FlowerWhipPetal, npc.Center, dir * 12f, petalDmg, 2f);
            }
            DustManager.SpawnColorBurst(npc.Center, new Color(1.0f, 0.55f, 0.82f, 1f), 12, 6f);
        }
    }

    public sealed class WhipTagEffect_Possession : WhipTagEffect
    {
        public override void OnProcHit(PlayerController2D owner, ProjectileEntity proj, EnemyEntity npc, int hitsRemaining)
        {
            if (npc == null || owner == null) return;
            int procDmg = Mathf.Max(40, proj != null ? (int)(proj.CurrentDamage * 1.5f) : 90);
            Vector2 spawnPos = npc.Center + new Vector2(Random.Range(-3f, 3f), 3f);
            Vector2 vel = (npc.Center - spawnPos).normalized * 16f;
            owner.SpawnSubProjectile(ProjectileID.MoonLordWhipProc, spawnPos, vel, procDmg, 3f);
            DustManager.SpawnColorBurst(npc.Center, new Color(0.3f, 0.95f, 0.85f, 1f), 12, 6.5f);
        }
    }

    /// <summary>
    /// Vanilla Terraria v1.4.5.6.4 Player.TagEffectState (RVA 0xa8eac8..0xa8f100).
    /// Enforces STRICT single-slot replacement: switching to a different whip immediately
    /// revokes the old whip's player buff and clears all NPC tag &amp; proc timers.
    /// </summary>
    public sealed class WhipTagEffectState
    {
        private readonly PlayerController2D _owner;
        private WhipTagEffect _effect;
        private readonly Dictionary<int, int> _timeLeftOnNpc = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _procTimeLeftOnNpc = new Dictionary<int, int>();
        private static readonly List<int> TempKeys = new List<int>();

        public int Type { get; private set; }
        public WhipTagEffect ActiveEffect => _effect;

        public WhipTagEffectState(PlayerController2D owner)
        {
            _owner = owner;
        }

        public bool IsNPCTagged(int enemyEntityId) =>
            _timeLeftOnNpc.TryGetValue(enemyEntityId, out int t) && t > 0;

        public bool CanProcOnNPC(int enemyEntityId) =>
            _procTimeLeftOnNpc.TryGetValue(enemyEntityId, out int t) && t > 0;

        public void Clear()
        {
            _timeLeftOnNpc.Clear();
            _procTimeLeftOnNpc.Clear();
        }

        public void ClearProcOnNPC(int enemyEntityId)
        {
            _procTimeLeftOnNpc.Remove(enemyEntityId);
        }

        public void EnableProcOnNPC(int enemyEntityId)
        {
            if (_effect != null)
                _procTimeLeftOnNpc[enemyEntityId] = _effect.TagDuration;
        }

        public void ResetActiveEffect()
        {
            Type = 0;
            _effect = null;
        }

        /// <summary>
        /// Single-slot replacement (RVA 0xa8ec5c):
        /// If switching whip itemType, immediately invokes OnRemovedFromPlayer (revoking old whip speed buff)
        /// and clears all TimeLeftOnNPC / ProcTimeLeftOnNPC.
        /// </summary>
        public bool TrySetActiveEffect(int itemType)
        {
            if (Type == itemType && _effect != null)
                return true;

            if (_effect != null)
                _effect.OnRemovedFromPlayer(_owner);

            Clear();
            int prevType = Type;
            Type = itemType;
            _effect = WhipTagCatalog.GetTagEffectByItemId(itemType);
            if (_effect == null)
            {
                ResetActiveEffect();
                return false;
            }
            return Type != prevType || _effect != null;
        }

        public void TryApplyTagToNPC(int itemType, EnemyEntity enemy)
        {
            if (enemy == null || !enemy.IsAlive) return;
            var candidate = WhipTagCatalog.GetTagEffectByItemId(itemType);
            if (candidate == null || !candidate.CanApplyTagToNPC(enemy.NpcId))
                return;

            TrySetActiveEffect(itemType);
            if (_effect == null) return;

            _timeLeftOnNpc[enemy.EntityId] = _effect.TagDuration;
            if (WhipTagCatalog.DoesWhipEnableProcOnHit(itemType))
                EnableProcOnNPC(enemy.EntityId);

            _effect.OnTagAppliedToNPC(_owner, enemy);
        }

        /// <summary>
        /// Advances 60 Hz tick countdowns on TimeLeftOnNPC and ProcTimeLeftOnNPC (RVA 0xa8eac8).
        /// </summary>
        public void UpdateTick()
        {
            if (_effect == null) return;
            DecrementMap(_timeLeftOnNpc);
            DecrementMap(_procTimeLeftOnNpc);
        }

        private static void DecrementMap(Dictionary<int, int> map)
        {
            if (map.Count == 0) return;
            TempKeys.Clear();
            foreach (var k in map.Keys) TempKeys.Add(k);
            for (int i = 0; i < TempKeys.Count; i++)
            {
                int k = TempKeys[i];
                int next = map[k] - 1;
                if (next <= 0) map.Remove(k);
                else map[k] = next;
            }
        }

        public void ModifyHit(
            ProjectileEntity proj,
            EnemyEntity npc,
            ref int damageDealt,
            ref bool crit)
        {
            if (_effect == null || npc == null || proj == null) return;
            if (!_effect.CanRunHitEffects(_owner, proj, npc)) return;

            if (IsNPCTagged(npc.EntityId))
                _effect.ModifyTaggedHit(_owner, proj, npc, ref damageDealt, ref crit);
            if (CanProcOnNPC(npc.EntityId))
                _effect.ModifyProcHit(_owner, proj, npc, ref damageDealt, ref crit);
        }

        public void OnHit(ProjectileEntity proj, EnemyEntity npc, int hitsRemaining = 1)
        {
            if (_effect == null || npc == null || proj == null) return;
            if (!_effect.CanRunHitEffects(_owner, proj, npc)) return;

            if (IsNPCTagged(npc.EntityId))
                _effect.OnTaggedHit(_owner, proj, npc, hitsRemaining);
            if (CanProcOnNPC(npc.EntityId))
            {
                ClearProcOnNPC(npc.EntityId);
                _effect.OnProcHit(_owner, proj, npc, hitsRemaining);
            }
        }
    }

    /// <summary>
    /// Static registry of all 19 vanilla UniqueTagEffects (0x1a794c0..0x1a79db0) and
    /// all 18 whip multihit penalty multipliers (0x14f4748..0x14f69c4).
    /// </summary>
    public static class WhipTagCatalog
    {
        private static readonly Dictionary<int, WhipTagEffect> UniqueTagEffects = new Dictionary<int, WhipTagEffect>
        {
            { ItemID.SlimeWhip, new WhipTagEffect { TagDamage = 3 } },
            { ItemID.CobWhip, new WhipTagEffect { TagDamage = 3, PlayerBuffId = BuffID.CobWhipPlayerBuff, PlayerBuffTime = 180, PlayerBuffAppliedManually = true } },
            { ItemID.BlandWhip, new WhipTagEffect { TagDamage = 4 } },
            { ItemID.CorruptWhip, new WhipTagEffect { TagDamage = 5 } },
            { ItemID.CrimsonWhip, new WhipTagEffect { TagDamage = 5 } },
            { ItemID.MeteorWhip, new WhipTagEffect_Starcrash { TagDamage = 2 } },
            { ItemID.ThornWhip, new WhipTagEffect { TagDamage = 6, PlayerBuffId = BuffID.ThornWhipPlayerBuff, PlayerBuffTime = 180 } },
            { ItemID.BoneWhip, new WhipTagEffect { TagDamage = 7 } },
            { ItemID.CoolWhip, new WhipTagEffect { TagDamage = 6, PlayerBuffId = BuffID.CoolWhipPlayerBuff, PlayerBuffTime = 180, PlayerBuffAppliedManually = true } },
            { ItemID.SwordWhip, new WhipTagEffect { TagDamage = 9, PlayerBuffId = BuffID.SwordWhipPlayerBuff, PlayerBuffTime = 180 } },
            { ItemID.FlowerWhip, new WhipTagEffect_ViolentDisplayOfFlower { TagDamage = 9 } },
            { ItemID.ScytheWhip, new WhipTagEffect_DarkHarvest { TagDamage = 15, PlayerBuffId = BuffID.ScytheWhipPlayerBuff, PlayerBuffTime = 180 } },
            { ItemID.MaceWhip, new WhipTagEffect { TagDamage = 8, CritChance = 10 } },
            { ItemID.EelWhip, new WhipTagEffect { TagDamage = 12, CritChance = 5 } },
            { ItemID.ConstellationWhip, new WhipTagEffect { TagDamage = 0 } },
            { ItemID.RainbowWhip, new WhipTagEffect_Kaleidoscope { TagDamage = 20, CritChance = 10 } },
            { ItemID.MoonLordWhip, new WhipTagEffect_Possession { TagDamage = 25, CritChance = 10 } },
            { ItemID.FireWhip, new WhipTagEffect_Firecracker { TagDamage = 0 } },
            { 6143, new WhipTagEffect { TagDamage = 4 } } // FoxparksTagEffect
        };

        private static readonly Dictionary<int, int> WhipProjToItemId = new Dictionary<int, int>
        {
            { ProjectileID.BlandWhip, ItemID.BlandWhip },
            { ProjectileID.SwordWhip, ItemID.SwordWhip },
            { ProjectileID.MaceWhip, ItemID.MaceWhip },
            { ProjectileID.ScytheWhip, ItemID.ScytheWhip },
            { ProjectileID.CoolWhip, ItemID.CoolWhip },
            { ProjectileID.FireWhip, ItemID.FireWhip },
            { ProjectileID.ThornWhip, ItemID.ThornWhip },
            { ProjectileID.RainbowWhip, ItemID.RainbowWhip },
            { ProjectileID.BoneWhip, ItemID.BoneWhip },
            { ProjectileID.CobWhip, ItemID.CobWhip },
            { ProjectileID.CorruptWhip, ItemID.CorruptWhip },
            { ProjectileID.CrimsonWhip, ItemID.CrimsonWhip },
            { ProjectileID.MeteorWhip, ItemID.MeteorWhip },
            { ProjectileID.FlowerWhip, ItemID.FlowerWhip },
            { ProjectileID.EelWhip, ItemID.EelWhip },
            { ProjectileID.ConstellationWhip, ItemID.ConstellationWhip },
            { ProjectileID.MoonLordWhip, ItemID.MoonLordWhip },
            { ProjectileID.SlimeWhip, ItemID.SlimeWhip }
        };

        public static WhipTagEffect GetTagEffectByItemId(int itemId) =>
            UniqueTagEffects.TryGetValue(itemId, out var eff) ? eff : null;

        public static int GetWhipItemIdFromProjId(int projId) =>
            WhipProjToItemId.TryGetValue(projId, out int itemId) ? itemId : 0;

        public static bool IsWhipProjectile(int projId) => WhipProjToItemId.ContainsKey(projId);

        public static bool IsWhipItem(int itemId) =>
            itemId != 6143 && UniqueTagEffects.ContainsKey(itemId);

        public static bool DoesWhipEnableProcOnHit(int itemId)
        {
            return itemId == ItemID.FireWhip ||
                   itemId == ItemID.MeteorWhip ||
                   itemId == ItemID.FlowerWhip ||
                   itemId == ItemID.MoonLordWhip;
        }

        public static bool IsNpcImmuneToWhips(int npcId)
        {
            return false;
        }

        /// <summary>
        /// Vanilla 18-whip multihit damage decay factor (RVA 0x14f4748..0x14f69c4).
        /// </summary>
        public static double GetWhipMultihitPenalty(int projId)
        {
            switch (projId)
            {
                case ProjectileID.CobWhip:
                case ProjectileID.SlimeWhip:
                    return 0.40;
                case ProjectileID.BlandWhip:
                    return 0.50;
                case ProjectileID.ThornWhip:
                case ProjectileID.CorruptWhip:
                case ProjectileID.CrimsonWhip:
                    return 0.60;
                case ProjectileID.FireWhip:
                    return 0.66;
                case ProjectileID.CoolWhip:
                case ProjectileID.MeteorWhip:
                    return 0.70;
                case ProjectileID.SwordWhip:
                case ProjectileID.RainbowWhip:
                    return 0.80;
                case ProjectileID.FlowerWhip:
                    return 0.85;
                case ProjectileID.ScytheWhip:
                case ProjectileID.BoneWhip:
                case ProjectileID.ConstellationWhip:
                    return 0.90;
                case ProjectileID.MaceWhip:
                case ProjectileID.EelWhip:
                case ProjectileID.MoonLordWhip:
                    return 0.95;
                default:
                    return 0.75;
            }
        }

        /// <summary>
        /// Vanilla Projectile.GetWhipSettings (RVA 0x14ead28) segment count &amp; rangeMultiplier.
        /// </summary>
        public static void GetWhipSettings(int projId, out int segments, out float rangeMultiplier)
        {
            segments = 20;
            rangeMultiplier = 1.0f;
            switch (projId)
            {
                case ProjectileID.SlimeWhip: segments = 12; rangeMultiplier = 0.75f; break;
                case ProjectileID.CobWhip: segments = 12; rangeMultiplier = 0.75f; break;
                case ProjectileID.BlandWhip: segments = 14; rangeMultiplier = 0.85f; break;
                case ProjectileID.CorruptWhip:
                case ProjectileID.CrimsonWhip: segments = 16; rangeMultiplier = 0.95f; break;
                case ProjectileID.ThornWhip: segments = 18; rangeMultiplier = 1.0f; break;
                case ProjectileID.MeteorWhip: segments = 18; rangeMultiplier = 1.05f; break;
                case ProjectileID.BoneWhip: segments = 20; rangeMultiplier = 1.10f; break;
                case ProjectileID.FireWhip: segments = 20; rangeMultiplier = 1.12f; break;
                case ProjectileID.CoolWhip: segments = 20; rangeMultiplier = 1.15f; break;
                case ProjectileID.SwordWhip: segments = 22; rangeMultiplier = 1.25f; break;
                case ProjectileID.FlowerWhip: segments = 22; rangeMultiplier = 1.30f; break;
                case ProjectileID.ScytheWhip: segments = 24; rangeMultiplier = 1.40f; break;
                case ProjectileID.MaceWhip: segments = 26; rangeMultiplier = 1.50f; break;
                case ProjectileID.EelWhip: segments = 24; rangeMultiplier = 1.45f; break;
                case ProjectileID.ConstellationWhip: segments = 24; rangeMultiplier = 1.45f; break;
                case ProjectileID.RainbowWhip: segments = 26; rangeMultiplier = 1.55f; break;
                case ProjectileID.MoonLordWhip: segments = 28; rangeMultiplier = 1.65f; break;
            }
        }
    }
}
