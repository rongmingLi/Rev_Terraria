using TerrariaMod.Core;
using TerrariaMod.ID;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class EnemyEntity
    {
        internal bool IsDungeonRitualParticipant { get; set; }
        internal bool IsLunarEventPillar { get; set; }
        internal int LunarSectorIndex { get; set; } = -1;

        private void UpdateDungeonRitualParticipant(float dt)
        {
            if (_npcId != NPCID.CultistArcherBlue || _manager?.DungeonRitualAngered != true)
                return;

            Vector2 target = _player.Center - Center;
            if (_sr != null) _sr.flipX = target.x > 0f;
            if ((_aiTimer -= dt) > 0f || target.sqrMagnitude > 32f * 32f ||
                !HasLineOfSight(Center, _player.Center)) return;
            _aiTimer = 1.4f;
            _manager.SpawnHostileProjectile(ProjectileID.WoodenArrowHostile, Center, target.normalized * 22f, _damage);
        }

        private void UpdateDungeonRitualBoss(float dt)
        {
            Vector2 delta = _player.Center - Center;
            float side = (_bossState & 1) == 0 ? -1f : 1f;
            Vector2 destination = _player.Center + new Vector2(side * 11f, 9f);
            _vel = Vector2.MoveTowards(_vel, Vector2.ClampMagnitude((destination - Center) * 2f, 17f), 36f * dt);
            transform.position += (Vector3)(_vel * dt);
            if (_sr != null) _sr.flipX = delta.x > 0f;

            if ((_bossSummonTimer -= dt) > 0f || _player.IsDead) return;
            int spell = (_bossState / 2) % 3;
            int projectile = spell switch
            {
                0 => ProjectileID.CultistBossFireBall,
                1 => ProjectileID.CultistBossIceMist,
                _ => ProjectileID.CultistBossLightningOrb
            };
            _bossState++;
            bool enraged = _hp * 2 < _maxHp;
            _bossSummonTimer = enraged ? 1.15f : 1.8f;
            int damage = GameDifficultyService.GetAttackDamage_ForProjectiles(55f, 40f, _difficulty);
            _manager?.SpawnHostileProjectile(projectile, Center, delta.normalized * 15f, damage);
            if (enraged && spell == 0)
            {
                Vector2 followUp = Quaternion.Euler(0f, 0f, side * 14f) * delta.normalized;
                _manager?.SpawnHostileProjectile(projectile, Center, followUp * 17f, damage);
            }
        }

        private void UpdateTempleGuardian(float dt)
        {
            bool enraged = _hp * 2 < _maxHp;
            Vector2 target = _player.Center - Center;
            _facing = target.x >= 0f ? 1 : -1;
            if (_sr != null) _sr.flipX = _facing > 0;
            ApplyNpcGravity(dt);
            _aiTimer -= dt;
            if (_grounded && _aiTimer <= 0f)
            {
                _aiTimer = enraged ? 1f : 1.6f;
                _vel.x = Mathf.Clamp(target.x * 1.5f, -9f, 9f);
                _vel.y = enraged ? 17f : 13f;
                _grounded = false;
            }
            MoveWithTiles(dt, autoStep: false);
            if (_grounded) _vel.x = 0f;

            if ((_bossSummonTimer -= dt) > 0f || _player.IsDead) return;
            _bossSummonTimer = enraged ? 0.9f : 1.7f;
            Vector2 origin = Center + Vector2.up;
            int projectile = enraged ? ProjectileID.HeatRay : ProjectileID.Fireball;
            _manager?.SpawnHostileProjectile(projectile, origin, (_player.Center - origin).normalized * 15f,
                GameDifficultyService.GetAttackDamage_ForProjectiles(65f, 45f, _difficulty));
        }
    }
}
