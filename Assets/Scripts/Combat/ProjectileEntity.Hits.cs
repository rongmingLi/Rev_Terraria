using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class ProjectileEntity
    {
        private bool CheckHitsAt(Vector3 pos)
        {
            if (_friendly)
            {
                if (!CheckFriendlyHitsWithThreeTierImmunity(pos))
                    return false;
            }

            if (_hostile && _player != null)
            {
                Vector2 pc = _player.Center;
                if (Mathf.Abs(pos.x - pc.x) <= PlayerController2D.HalfWidth + _hitRadius &&
                    Mathf.Abs(pos.y - pc.y) <= PlayerController2D.Height * 0.5f + _hitRadius)
                {
                    float kbDir = _vel.x >= 0f ? 1f : -1f;
                    string projName = null;
                    if (GameDataRegistry.IsInitialized)
                    {
                        var pdef = GameDataRegistry.Projectiles.GetById(_projId);
                        if (pdef != null)
                            projName = !string.IsNullOrEmpty(pdef.nameZh) ? pdef.nameZh : pdef.internalName;
                    }
                    bool hurt = _player.HurtPlayer(_damage, kbDir * 6f, 5f, PlayerDeathReason.ByProjectile(projName));
                    if (hurt && _projId == ProjectileID.PoisonDart)
                        _player.TryAddBuff(BuffID.Poisoned, GameDifficultyLevel.FromWorldGameMode(_world.GameMode) switch
                        {
                            GameDifficultyLevel.Master => 25f,
                            GameDifficultyLevel.Expert => 20f,
                            _ => 10f
                        });
                    if (_penetrate > 0)
                    {
                        _penetrate--;
                        if (_penetrate <= 0)
                        {
                            Destroy(gameObject);
                            return false;
                        }
                    }
                }
            }
            return true;
        }

        private void TickHitCooldowns(float dt)
        {
            if (_hitTimers.Count == 0) return;
            TempKeys.Clear();
            foreach (var k in _hitTimers.Keys) TempKeys.Add(k);
            for (int i = 0; i < TempKeys.Count; i++)
            {
                int k = TempKeys[i];
                float rem = _hitTimers[k] - dt;
                if (rem <= 0f) _hitTimers.Remove(k);
                else _hitTimers[k] = rem;
            }
        }
    }
}
