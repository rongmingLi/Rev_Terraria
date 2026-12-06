using System;
using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.UI;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class EnemyEntity
    {
        public void ApplyDebuff(int buffId, float durationSec)
        {
            if (!IsAlive || durationSec <= 0f || IsDungeonHazard || IsLunarEventPillar || _npcId == NPCID.CultistTablet) return;
            EnemyEntity host = (RealLifeHost != null && RealLifeHost != this) ? RealLifeHost : this;
            switch (buffId)
            {
                case BuffID.OnFire: host._onFireTimer = Mathf.Max(host._onFireTimer, durationSec); break;
                case BuffID.Frostburn: host._frostburnTimer = Mathf.Max(host._frostburnTimer, durationSec); break;
                case BuffID.Poisoned: host._poisonedTimer = Mathf.Max(host._poisonedTimer, durationSec); break;
                case BuffID.CursedInferno: host._cursedInfernoTimer = Mathf.Max(host._cursedInfernoTimer, durationSec); break;
                case BuffID.Ichor: host._ichorTimer = Mathf.Max(host._ichorTimer, durationSec); break;
                case BuffID.Venom: host._venomTimer = Mathf.Max(host._venomTimer, durationSec); break;
                case BuffID.ShadowFlame: host._shadowFlameTimer = Mathf.Max(host._shadowFlameTimer, durationSec); break;
                case BuffID.BetsysCurse: host._betsysCurseTimer = Mathf.Max(host._betsysCurseTimer, durationSec); break;
                case BuffID.Confused: if (!host._isBoss) host._confusedTimer = Mathf.Max(host._confusedTimer, durationSec); break;
                case BuffID.Midas: host._midasTimer = Mathf.Max(host._midasTimer, durationSec); break;
            }
        }

        private void UpdateEnemyDebuffs(float dt)
        {
            if (_onFireTimer > 0f) _onFireTimer = Mathf.Max(0f, _onFireTimer - dt);
            if (_frostburnTimer > 0f) _frostburnTimer = Mathf.Max(0f, _frostburnTimer - dt);
            if (_poisonedTimer > 0f) _poisonedTimer = Mathf.Max(0f, _poisonedTimer - dt);
            if (_cursedInfernoTimer > 0f) _cursedInfernoTimer = Mathf.Max(0f, _cursedInfernoTimer - dt);
            if (_ichorTimer > 0f) _ichorTimer = Mathf.Max(0f, _ichorTimer - dt);
            if (_venomTimer > 0f) _venomTimer = Mathf.Max(0f, _venomTimer - dt);
            if (_shadowFlameTimer > 0f) _shadowFlameTimer = Mathf.Max(0f, _shadowFlameTimer - dt);
            if (_betsysCurseTimer > 0f) _betsysCurseTimer = Mathf.Max(0f, _betsysCurseTimer - dt);
            if (_confusedTimer > 0f) _confusedTimer = Mathf.Max(0f, _confusedTimer - dt);
            if (_midasTimer > 0f) _midasTimer = Mathf.Max(0f, _midasTimer - dt);

            if (_sr != null && _hitFlashTimer <= 0f)
            {
                if (_ichorTimer > 0f) _sr.color = new Color(1f, 0.92f, 0.35f, _baseTint.a);
                else if (_venomTimer > 0f) _sr.color = new Color(0.78f, 0.42f, 1f, _baseTint.a);
                else if (_cursedInfernoTimer > 0f) _sr.color = new Color(0.62f, 1f, 0.38f, _baseTint.a);
                else if (_frostburnTimer > 0f) _sr.color = new Color(0.55f, 0.92f, 1f, _baseTint.a);
                else _sr.color = _baseTint;
            }

            if (RealLifeHost != null && RealLifeHost != this) return;

            int dps = 0;
            if (_onFireTimer > 0f) dps += 4;
            if (_frostburnTimer > 0f) dps += 8;
            if (_poisonedTimer > 0f) dps += 6;
            if (_cursedInfernoTimer > 0f) dps += 24;
            if (_venomTimer > 0f) dps += 30;
            if (_shadowFlameTimer > 0f) dps += 15;
            if (dps <= 0) return;

            _debuffTickAccum += dt;
            if (_debuffTickAccum >= 0.5f)
            {
                int tickDmg = Mathf.Max(1, Mathf.RoundToInt(dps * 0.5f));
                _debuffTickAccum -= 0.5f;
                _hp -= tickDmg;
                for (int i = 0; i < CompanionParts.Count; i++)
                {
                    var part = CompanionParts[i];
                    if (part != null && part.RealLifeHost == this) part._hp = _hp;
                }
                SpawnDamagePopup(tickDmg, false);
                Color dc = _cursedInfernoTimer > 0f ? new Color(0.45f, 1f, 0.25f, 0.9f)
                         : (_frostburnTimer > 0f ? new Color(0.35f, 0.9f, 1f, 0.9f)
                         : (_venomTimer > 0f || _shadowFlameTimer > 0f ? new Color(0.72f, 0.3f, 1f, 0.9f)
                         : new Color(1f, 0.55f, 0.15f, 0.9f)));
                DustManager.SpawnColorBurst(Center, dc, 3, 2.5f);
                if (_hp <= 0)
                {
                    SoundManager.PlayNpcKilled();
                    HandleEntityDeath();
                }
            }
        }

        public bool TakeDamage(int rawDamage, float kbDirX, float knockBack, bool isCrit, int armorPenetration = 0)
        {
            return ApplyHitDamage(rawDamage, kbDirX, knockBack, isCrit, armorPenetration, environmental: false);
        }

        private bool ApplyHitDamage(int rawDamage, float kbDirX, float knockBack, bool isCrit,
            int armorPenetration, bool environmental)
        {
            if (!IsAlive || (!environmental && _immuneTimer > 0f) || DontTakeDamage || IsDungeonHazard) return false;

            EnemyEntity pool = (RealLifeHost != null && RealLifeHost != this) ? RealLifeHost : this;
            int debuffDefReduction = (pool._ichorTimer > 0f ? 15 : 0) + (pool._betsysCurseTimer > 0f ? 40 : 0);
            int effDef = Mathf.Max(0, _defense - debuffDefReduction - Mathf.Max(0, armorPenetration));
            int dmg = Mathf.Max(1, rawDamage - Mathf.CeilToInt(effDef * 0.5f));
            pool._hp -= dmg;
            _hp = pool._hp;
            _maxHp = pool._maxHp;

            for (int i = 0; i < pool.CompanionParts.Count; i++)
            {
                var part = pool.CompanionParts[i];
                if (part != null && part.RealLifeHost == pool) { part._hp = pool._hp; part._maxHp = pool._maxHp; }
            }

            if (!environmental) _immuneTimer = 0.18f;
            _hitFlashTimer = 0.16f;
            if (!environmental && (!IsBoss || _npcId == NPCID.BrainofCthulhu) && _knockBackResist > 0.01f)
            {
                float kbScale = Mathf.Clamp(_knockBackResist, 0.1f, 1.5f);
                _knockbackTimer = 0.25f;
                _vel.x = kbDirX * Mathf.Clamp(knockBack * 1.8f * kbScale, 2f, 12f);
                _vel.y = Mathf.Clamp(knockBack * 1.4f * kbScale, 3f, 10f);
                _grounded = false;
            }

            if (!environmental && _npcId == NPCID.TheDestroyerBody && pool._hp > 0 && PartFlag == 0 && UnityEngine.Random.Range(0, 25) == 0)
            {
                PartFlag = 1;
                _baseTint = new Color(0.68f, 0.68f, 0.72f, 1f);
                _manager?.SpawnNpcById(NPCID.Probe, Center);
            }

            SpawnDamagePopup(dmg, isCrit);
            Color bloodCol = (_kind == EnemyKind.GreenSlime || _kind == EnemyKind.BlueSlime || _npcId == NPCID.KingSlime)
                ? _baseTint : new Color(0.82f, 0.14f, 0.14f, 1f);
            DustManager.SpawnColorBurst(Center, bloodCol, pool._hp > 0 ? 7 : 18, pool._hp > 0 ? 5f : 7.5f);
            if (pool._hp > 0)
            {
                if (IsDungeonRitualParticipant && _npcId != NPCID.CultistTablet)
                    _manager?.OnRitualCultistDamaged(this);
                SoundManager.PlayNpcHit();
            }
            else { SoundManager.PlayNpcKilled(); pool.HandleEntityDeath(); }
            return true;
        }

        private void DropLoot(bool broadcastBossDefeat = true)
        {
            if (_isBoss && broadcastBossDefeat)
            {
                LastEndedBossName = DisplayName;
                LastEndedBossDefeated = true;
            }
            WorldEventManager.Instance?.OnEnemyKilled(_npcId, DisplayName, _manager);
            if (LunarSectorIndex >= 0) WorldEventManager.Instance?.OnLunarEnemyDefeated(this, _worldCtrl);
            if (IsDungeonRitualParticipant) _manager?.OnRitualCultistKilled(this);
            _manager?.OnDungeonLoot(_npcId, _maxHp, _coinValue, _defDamage, Center);
            bool awakensDungeon = _isBoss && broadcastBossDefeat && _npcId == NPCID.Plantera && _world?.DownedPlantera == false;
            TownNpcManager.NotifyNpcDefeated(_world, _npcId, _isBoss && broadcastBossDefeat);
            if (awakensDungeon) WorldEventManager.Instance?.AnnounceDungeonAwakened();
            if (_isBoss && broadcastBossDefeat && _npcId == NPCID.CultistBoss)
                WorldEventManager.Instance?.BeginLunarEvent(_world, _manager);
            if (_worldCtrl != null)
            {
                float coinVal = _midasTimer > 0f ? _coinValue * 1.3f : _coinValue;
                NpcDropResolver.ResolveAndSpawnDrops(_npcId, _aiStyle, _isBoss && broadcastBossDefeat, coinVal, Center, _worldCtrl, IsExpertMode, IsMasterMode);
            }
        }

        private void SpawnDamagePopup(int dmg, bool isCrit) =>
            PopupTextManager.SpawnCombatDamage(dmg, isCrit, new Vector2(Center.x, Center.y + _height * 0.5f));
    }
}
