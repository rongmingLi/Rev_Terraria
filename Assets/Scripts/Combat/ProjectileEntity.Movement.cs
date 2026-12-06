using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class ProjectileEntity
    {
        private bool StepSimulation(float dt)
        {
            if (_isBobber || IsFishingBobber(_projId, _aiStyle))
                return StepFishingBobberSimulation(dt);

            Vector3 cur = transform.position;
            if (IsThrownExplosive(_projId)) return StepThrownExplosive(cur, dt);
            if (!UpdateProjectileLiquid(cur, dt, out float liquidTravel)) return false;

            if (TryStepExpandedWeaponAI(dt, cur, out bool expandedResult))
                return expandedResult;

            if (_aiStyle == 3) // Boomerang
            {
                if (!_returning && _elapsed >= 0.45f) _returning = true;
                if (_returning && _player != null)
                {
                    Vector2 toP = _player.Center - (Vector2)cur;
                    if (toP.magnitude < 1.1f) { Destroy(gameObject); return false; }
                    float spd = Mathf.Max(18f, _vel.magnitude);
                    _vel = Vector2.MoveTowards(_vel, toP.normalized * spd, 65f * dt);
                }
                transform.Rotate(0f, 0f, 720f * dt);
            }
            else if (_aiStyle == 8) // Bouncing magic bolt
            {
                if (_projId == ProjectileID.BallofFire || _projId == ProjectileID.CursedFlameFriendly)
                    _vel.y = Mathf.Max(-22f, _vel.y - 14f * dt);
                transform.Rotate(0f, 0f, 480f * dt);
            }
            else if (_aiStyle == 9) // Mouse-guided Magic Missile
            {
                if (_camera == null) _camera = Camera.main;
                if (TerrariaInput.GetMouseButton(0) && _camera != null)
                {
                    Vector2 mousePos = TerrariaInput.MousePosition;
                    Vector3 mp = _camera.ScreenToWorldPoint(new Vector3(mousePos.x, mousePos.y, -_camera.transform.position.z));
                    Vector2 toM = (Vector2)mp - (Vector2)cur;
                    if (toM.sqrMagnitude > 0.25f)
                        _vel = Vector2.MoveTowards(_vel, toM.normalized * 18f, 55f * dt);
                }
                UpdateRotation();
            }
            else if (_aiStyle == 15) // Flail
            {
                if (!_returning && (_elapsed > 0.45f || (_player != null && Vector2.Distance(cur, _player.Center) > 12f)))
                    _returning = true;
                if (_returning && _player != null)
                {
                    Vector2 toP = _player.Center - (Vector2)cur;
                    if (toP.magnitude < 1.2f) { Destroy(gameObject); return false; }
                    _vel = toP.normalized * 24f;
                }
                else
                {
                    _vel.y = Mathf.Max(-24f, _vel.y - 26f * dt);
                }
                transform.Rotate(0f, 0f, 540f * dt);
            }
            else if (_aiStyle == 161) // Rapier stab (AI_161_RapierStabs)
            {
                return StepRapierStabAI(dt);
            }
            else if (_aiStyle == 165) // Whip arc swing (AI_165_Whip)
            {
                return StepWhipAI(dt);
            }
            else if (_aiStyle == 99) // Yoyo
            {
                if (_player == null) { Destroy(gameObject); return false; }
                if (!TerrariaInput.GetMouseButton(0) || _elapsed > 6f) _returning = true;
                if (_returning)
                {
                    Vector2 toP = _player.Center - (Vector2)cur;
                    if (toP.magnitude < 1.1f) { Destroy(gameObject); return false; }
                    _vel = toP.normalized * 26f;
                }
                else
                {
                    if (_camera == null) _camera = Camera.main;
                    if (_camera != null)
                    {
                        Vector2 mousePos = TerrariaInput.MousePosition;
                        Vector3 mp = _camera.ScreenToWorldPoint(new Vector3(mousePos.x, mousePos.y, -_camera.transform.position.z));
                        Vector2 target = mp;
                        Vector2 offset = target - _player.Center;
                        if (offset.magnitude > 14f) target = _player.Center + offset.normalized * 14f;
                        Vector2 delta = target - (Vector2)cur;
                        _vel = Vector2.ClampMagnitude(delta * 10f, 22f);
                    }
                }
                transform.Rotate(0f, 0f, 900f * dt);
            }
            else if (IsMinion || IsSentry || _aiStyle == 26 || _aiStyle == 62 || _aiStyle == 66 || _aiStyle == 67 || _aiStyle == 121 || _aiStyle == 130 || _aiStyle == 134 || _aiStyle == 137 || _aiStyle == 138 || _aiStyle == 53 || _aiStyle == 123)
            {
                return StepSummonOrSentryAI(dt);
            }
            else
            {
                if (_usesGravity)
                {
                    float projGrav = 0f;
                    if (_aiStyle == 1)
                    {
                        // Vanilla arrows fly straight for 15 ticks (0.25s) before 0.1 px/tick^2 gravity kicks in
                        if (_elapsed >= TerrariaPhysics.ArrowGravityDelaySec)
                            projGrav = TerrariaPhysics.ArrowGravity;
                    }
                    else if (_aiStyle == 2)
                    {
                        if (_elapsed >= TerrariaPhysics.ArrowGravityDelaySec)
                            projGrav = TerrariaPhysics.ThrownGravity;
                    }
                    else if (_aiStyle == 16)
                    {
                        projGrav = TerrariaPhysics.ExplosiveGravity;
                    }
                    else if (_aiStyle == 15)
                    {
                        projGrav = TerrariaPhysics.FlailGravity;
                    }
                    else
                    {
                        projGrav = TerrariaPhysics.ArrowGravity;
                    }

                    if (projGrav > 0f)
                    {
                        // Vanilla Shimmer Arrow (1006): inverted gravity floats upward toward the sky!
                        if (_projId == 1006)
                            _vel.y = Mathf.Min(TerrariaPhysics.ProjectileMaxFallSpeed, _vel.y + projGrav * dt);
                        else
                            _vel.y = Mathf.Max(-TerrariaPhysics.ProjectileMaxFallSpeed, _vel.y - projGrav * dt);
                    }
                }
                UpdateRotation();
            }

            Vector3 next = transform.position + (Vector3)(_vel * (dt * liquidTravel));
            bool isTrapDart = _projId == ProjectileID.PoisonDart;
            if (!isTrapDart && !CheckHitsAt(next))
                return false;

            // Solid tile collision
            if (_tileCollide)
            {
                int tx = WorldMap.WorldToTileX(next.x);
                int ty = WorldMap.WorldToTileY(next.y);
                if (!_world.InBounds(tx, ty))
                {
                    Destroy(gameObject);
                    return false;
                }
                if (TileRules.IsSolid(_world, tx, ty) && (!_friendly || !DungeonHabitat.TryBreakCrackedBrick(_world, tx, ty)))
                {
                    if (_aiStyle == 3 || _aiStyle == 15)
                    {
                        _returning = true;
                        _vel = -_vel * 0.6f;
                        return true;
                    }
                    if (_aiStyle == 99)
                    {
                        _vel = -_vel * 0.4f;
                        return true;
                    }
                    if (HandleExpandedWeaponTileCollision(cur, next, tx, ty, out bool expandedCol))
                        return expandedCol;
                    if (_bouncesLeft > 0)
                    {
                        _bouncesLeft--;
                        int curTx = WorldMap.WorldToTileX(cur.x);
                        int curTy = WorldMap.WorldToTileY(cur.y);
                        if (curTx != tx && TileRules.IsSolid(_world, tx, curTy)) _vel.x = -_vel.x;
                        if (curTy != ty && TileRules.IsSolid(_world, curTx, ty)) _vel.y = -_vel.y;
                        // Chlorophyte Arrow (225) & Crystal Dart (477) smart-bounce toward nearest enemy!
                        if (_projId == 225 || _projId == 477)
                        {
                            var near = FindNearestEnemy(cur, 26f);
                            if (near != null && CanHitLine(cur, near.Center))
                                _vel = (near.Center - (Vector2)cur).normalized * Mathf.Max(14f, _vel.magnitude);
                        }
                        DustManager.SpawnColorBurst(cur, new Color(0.55f, 0.85f, 1f, 0.9f), 5, 3.5f);
                        return true;
                    }

                    // Terraria 1.4+: arrows/bullets/rockets shatter on solid impact without dropping ammo items back into the world
                    OnRangedProjectileTerminatedAt(cur);
                    Destroy(gameObject);
                    return false;
                }
            }

            if (isTrapDart && !CheckHitsAt(next))
                return false;
            transform.position = next;
            return true;
        }
    }
}
