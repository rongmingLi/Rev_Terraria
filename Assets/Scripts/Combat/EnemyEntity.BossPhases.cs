using System;
using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    /// <summary>
    /// Single-body & phase-driven Boss state machines (Terraria v1.4.5.6.4):
    /// - 19.2 Eye of Cthulhu (AI_004 @ RVA 0x121A5E8) & The Twins (AI_030 / AI_031)
    /// - 19.3 King Slime (AI_015_KingSlime @ RVA 0x1294DC0)
    /// - 19.5.3 Queen Bee (AI_043 @ RVA 0x1242850)
    /// </summary>
    public partial class EnemyEntity
    {
        private float _kingSlimeTeleportScale = 1.0f;
        private int _queenBeeLastPhase = -1;

        private void InitializeBossSpecificState()
        {
            Array.Clear(_ai, 0, _ai.Length);
            Array.Clear(_localAI, 0, _localAI.Length);
            _kingSlimeTeleportScale = 1.0f;
            _isDungeonGuardianEnraged = false;
            _enrageLevel = 0;

            if (_isBoss)
            {
                _bossPhase = 1;
                _bossState = 0;
                _bossSummonTimer = 1.2f;
                if (!ActiveBosses.Contains(this)) ActiveBosses.Add(this);
                if (_activeBossPrimary == null || !_activeBossPrimary.IsAlive) _activeBossPrimary = this;
            }

            if (_npcId == NPCID.KingSlime)
            {
                _ai[0] = -120f; _ai[1] = 0f; _ai[2] = 0f; _ai[3] = _maxHp;
            }
            else if (_npcId == NPCID.BrainofCthulhu)
            {
                _ai[0] = 0f;
                DontTakeDamage = true;
            }
            else if (_npcId == NPCID.QueenBee)
            {
                _ai[0] = 0f; _ai[1] = 0f; _queenBeeLastPhase = 0;
            }
            else if (_npcId == NPCID.WallofFlesh)
            {
                WofMouthInstance = this;
                _facing = _player != null && _player.Center.x >= transform.position.x ? 1 : -1;
            }
        }

        private bool DispatchBossOrPartAI(float dt)
        {
            if (IsDungeonRitualParticipant) { UpdateDungeonRitualParticipant(dt); return true; }
            if (_npcId == NPCID.CultistBoss) { UpdateDungeonRitualBoss(dt); return true; }
            if (_npcId == NPCID.Golem) { UpdateTempleGuardian(dt); return true; }
            if (_npcId == NPCID.VileSpit || _npcId == NPCID.VileSpitEaterOfWorlds) { UpdateVileSpitNpcAI(dt); return true; }
            if (_npcId == NPCID.Creeper) { UpdateCreeperAI(dt); return true; }
            if (_npcId == NPCID.SkeletronHand || _npcId == NPCID.PrimeCannon ||
                _npcId == NPCID.PrimeSaw || _npcId == NPCID.PrimeVice || _npcId == NPCID.PrimeLaser)
            {
                UpdateSkeletronHandAI(dt); return true;
            }
            if (_npcId == NPCID.WallofFleshEye) { UpdateWallOfFleshEyeAI(dt); return true; }
            if (_npcId == NPCID.TheHungry) { UpdateTheHungryAI(dt); return true; }

            switch (_aiStyle)
            {
                case 4: case 30: case 31: UpdateEyeOfCthulhuAI(dt); return true;
                case 15: UpdateKingSlimeAI(dt); return true;
                case 6: case 37: UpdateWormAI(dt); return true;
                case 11: case 32: UpdateSkeletronAI(dt); return true;
                case 27: case 28: UpdateWallOfFleshAI(dt); return true;
                case 43: UpdateQueenBeeAI(dt); return true;
                case 51: UpdateFlyerAI(dt); return true;
                case 54: UpdateBrainOfCthulhuAI(dt); return true;
                default:
                    if (_isBoss) { UpdateQueenBeeAI(dt); return true; }
                    return false;
            }
        }

        /// <summary>
        /// Section 19.2: Eye of Cthulhu (AI_004 @ RVA 0x121A5E8) & Twins (Retinazer 125 / Spazmatism 126).
        /// </summary>
        private void UpdateEyeOfCthulhuAI(float dt)
        {
            float ticks = dt * 60f;
            Vector2 toPlayer = _player.Center - Center;
            bool isTwins = _npcId == NPCID.Retinazer || _npcId == NPCID.Spazmatism;
            float phase2Ratio = isTwins ? 0.40f : (IsExpertMode ? 0.65f : 0.50f);

            // State 0: Phase 1 (Hover & summon Servants / shoot lasers + 3 slow dashes)
            if (_ai[0] == 0f)
            {
                if (_hp < _maxHp * phase2Ratio)
                {
                    _ai[0] = 1f; _ai[1] = 0f; _ai[2] = 0f; _ai[3] = 0f;
                    _vel *= 0.5f;
                    return;
                }

                if (_ai[1] == 0f)
                {
                    Vector2 target = _player.Center + new Vector2(isTwins ? (_npcId == NPCID.Retinazer ? -12f : 12f) : 0f, 10.5f);
                    Vector2 delta = target - Center;
                    _vel = Vector2.MoveTowards(_vel, delta.sqrMagnitude > 0.2f ? delta.normalized * 11f : Vector2.zero, 24f * dt);

                    _ai[2] += ticks;
                    _bossSummonTimer -= dt;
                    if (_bossSummonTimer <= 0f && _manager != null)
                    {
                        if (_npcId == NPCID.EyeofCthulhu)
                        {
                            _bossSummonTimer = 1.25f;
                            _manager.SpawnServantAt(Center + new Vector2(0f, -1.2f));
                        }
                        else
                        {
                            _bossSummonTimer = _npcId == NPCID.Retinazer ? 0.95f : 1.15f;
                            int projId = _npcId == NPCID.Retinazer ? ProjectileID.EyeLaser : ProjectileID.CursedFlameHostile;
                            int pDmg = GameDifficultyService.GetAttackDamage_ForProjectiles(20f, 18f, _difficulty);
                            _manager.SpawnHostileProjectile(projId, Center, toPlayer.normalized * 15f, pDmg);
                        }
                    }

                    if (_ai[2] >= 240f) { _ai[1] = 1f; _ai[2] = 0f; _ai[3] = 0f; }
                }
                else
                {
                    if (_ai[2] == 0f)
                    {
                        _vel = (toPlayer.sqrMagnitude > 0.05f ? toPlayer.normalized : Vector2.down) * 14.5f;
                        SoundManager.PlaySwing();
                    }
                    _ai[2] += ticks;
                    if (_ai[2] >= 45f) _vel *= Mathf.Pow(0.96f, ticks);
                    if (_ai[2] >= 85f)
                    {
                        _ai[2] = 0f;
                        _ai[3] += 1f;
                        if (_ai[3] >= 3f) { _ai[1] = 0f; _ai[3] = 0f; }
                    }
                }
            }
            // State 1: Transformation 1st half (100 ticks accelerating spin @ 0x121AE24..0x121B350)
            else if (_ai[0] == 1f)
            {
                _vel *= Mathf.Pow(0.92f, ticks);
                _ai[1] += ticks;
                _ai[2] = Mathf.Min(0.5f, _ai[2] + 0.005f * ticks);
                transform.Rotate(0f, 0f, _ai[2] * Mathf.Rad2Deg * ticks);

                if (IsExpertMode && _npcId == NPCID.EyeofCthulhu && _manager != null)
                {
                    if (Mathf.FloorToInt(_ai[1]) / 20 > Mathf.FloorToInt(_ai[1] - ticks) / 20)
                        _manager.SpawnServantAt(Center);
                }
                if (_ai[1] >= 100f) { _ai[0] = 2f; _ai[1] = 0f; }
            }
            // State 2: Transformation 2nd half (100 ticks decelerating spin @ 0x121B350..0x121B82C)
            else if (_ai[0] == 2f)
            {
                _vel *= Mathf.Pow(0.92f, ticks);
                _ai[1] += ticks;
                _ai[2] = Mathf.Max(0f, _ai[2] - 0.005f * ticks);
                transform.Rotate(0f, 0f, _ai[2] * Mathf.Rad2Deg * ticks);

                if (_ai[1] >= 100f)
                {
                    _ai[0] = 3f; _ai[1] = 0f; _ai[2] = 0f; _ai[3] = 0f;
                    _bossPhase = 2;
                    DustManager.SpawnColorBurst(Center, new Color(0.85f, 0.16f, 0.16f, 1f), 20, 9f);
                    SoundManager.PlayBossRoar();
                }
            }
            // State 3: Phase 2 (0x121B830..0x121D480)
            else
            {
                bool expertLowHp12 = IsExpertMode && _hp < _maxHp * 0.12f;
                bool expertLowHp04 = IsExpertMode && _hp < _maxHp * 0.04f;

                if (_npcId == NPCID.EyeofCthulhu)
                {
                    _defense = expertLowHp04 ? -30 : (expertLowHp12 ? -15 : 0);
                    float baseVal = GameDifficultyService.GetAttackDamage_LerpBetweenFinalValues(
                        23f, expertLowHp04 ? 20f : 18f, _difficulty);
                    _damage = GameDifficultyService.GetAttackDamage_CappedAtMaster(baseVal, _difficulty);
                }
                else
                {
                    _defense = _defDefense + 10;
                    _damage = Mathf.RoundToInt(_defDamage * 1.25f);
                }

                if (_ai[1] == 0f)
                {
                    if (expertLowHp12 && _npcId == NPCID.EyeofCthulhu) { _ai[1] = 5f; _ai[2] = 0f; return; }

                    Vector2 target = _player.Center + new Vector2(0f, 8.5f);
                    Vector2 delta = target - Center;
                    _vel = Vector2.MoveTowards(_vel, delta.sqrMagnitude > 0.2f ? delta.normalized * 14f : Vector2.zero, 28f * dt);
                    _ai[2] += ticks;

                    if (isTwins && _manager != null)
                    {
                        _bossSummonTimer -= dt;
                        if (_bossSummonTimer <= 0f)
                        {
                            _bossSummonTimer = _npcId == NPCID.Retinazer ? 0.38f : 0.22f;
                            int projId = _npcId == NPCID.Retinazer ? ProjectileID.DeathLaser : ProjectileID.EyeFire;
                            int pDmg = GameDifficultyService.GetAttackDamage_ForProjectiles(25f, 22f, _difficulty);
                            _manager.SpawnHostileProjectile(projId, Center, toPlayer.normalized * (_npcId == NPCID.Retinazer ? 18f : 11f), pDmg);
                        }
                    }
                    if (_ai[2] >= (IsExpertMode ? 100f : 140f)) { _ai[1] = 1f; _ai[2] = 0f; _ai[3] = 0f; }
                }
                else if (_ai[1] == 1f || _ai[1] == 2f)
                {
                    if (_ai[1] == 1f)
                    {
                        float mult = IsExpertMode ? (1.0f + 0.15f * Mathf.Clamp(_ai[3], 0f, 2f)) : 1.0f;
                        _vel = (toPlayer.sqrMagnitude > 0.05f ? toPlayer.normalized : Vector2.down) * (17.0f * mult);
                        _ai[1] = 2f; _ai[2] = 0f;
                        SoundManager.PlayBossRoar();
                    }
                    else
                    {
                        _ai[2] += ticks;
                        float decelStart = IsExpertMode ? 50f : 40f;
                        float endTick = IsExpertMode ? 90f : 130f;
                        if (_ai[2] >= decelStart)
                            _vel *= Mathf.Pow(IsExpertMode ? (0.97f * 0.98f) : 0.97f, ticks);

                        if (_ai[2] >= endTick)
                        {
                            _ai[3] += 1f; _ai[2] = 0f;
                            if (_ai[3] >= 3f)
                            {
                                if (IsExpertMode && _hp < _maxHp * 0.50f && _npcId == NPCID.EyeofCthulhu)
                                {
                                    _ai[1] = 3f; _ai[3] = UnityEngine.Random.Range(1, 4);
                                }
                                else { _ai[1] = 0f; _ai[3] = 0f; }
                            }
                            else _ai[1] = 1f;
                        }
                    }
                }
                else if (_ai[1] == 3f)
                {
                    float rawSpd = (_ai[2] == -1f && !expertLowHp04) ? 26.0f : 20.0f;
                    float lead = Mathf.Clamp(5f, 5f, 15f) * (expertLowHp04 ? 2f : 1f) * 0.05f;
                    Vector2 jitter = new Vector2(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-1f, 1f)) * (expertLowHp04 ? 1.8f : 0.8f);
                    Vector2 dashDir = (_player.Center + toPlayer.normalized * lead + jitter - Center).normalized;
                    if (dashDir.sqrMagnitude < 0.01f) dashDir = Vector2.down;

                    _vel = dashDir * (rawSpd * 1.35f);
                    _ai[1] = 4f; _ai[2] = 0f;
                    SoundManager.PlayBossRoar();
                }
                else if (_ai[1] == 4f)
                {
                    float dashTicks = expertLowHp04 ? 10.0f : 20.0f;
                    float prev = _ai[2];
                    _ai[2] += ticks;
                    if (prev < dashTicks && _ai[2] >= dashTicks && toPlayer.magnitude < 12.5f) _ai[2] -= 1f;
                    if (_ai[2] > dashTicks) _vel *= Mathf.Pow(0.95f, ticks);

                    if (_ai[2] >= dashTicks + 13f)
                    {
                        _ai[3] += 1f; _ai[2] = 0f;
                        _ai[1] = _ai[3] < 5f ? 3f : 0f;
                        if (_ai[1] == 0f) _ai[3] = 0f;
                    }
                }
                else if (_ai[1] == 5f)
                {
                    Vector2 target = _player.Center + new Vector2(0f, -7.5f);
                    _vel = Vector2.MoveTowards(_vel, (target - Center).normalized * 15f, 32f * dt);
                    _ai[2] += ticks;
                    if (_ai[2] >= 70f)
                    {
                        _ai[1] = 3f; _ai[2] = -1f; _ai[3] = UnityEngine.Random.Range(-3, 1);
                    }
                }
            }

            transform.position += new Vector3(_vel.x * dt, _vel.y * dt, 0f);
            if (_ai[0] != 1f && _ai[0] != 2f)
            {
                Vector2 look = (_vel.sqrMagnitude > 2.5f && _ai[1] >= 1f) ? _vel : toPlayer;
                if (look.sqrMagnitude > 0.05f)
                    transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(look.y, look.x) * Mathf.Rad2Deg + 90f);
            }

            _animTimer += dt * (_bossPhase == 1 ? 7f : 12f);
            if (_frames != null && _frames.Length >= 6)
                _sr.sprite = _frames[(_bossPhase == 1 ? 0 : 3) + (((int)_animTimer) % 3)];
        }

        /// <summary>
        /// Section 19.3: King Slime (AI_015_KingSlime @ RVA 0x1294DC0).
        /// </summary>
        private void UpdateKingSlimeAI(float dt)
        {
            float ticks = dt * 60f;
            float hpRatio = Mathf.Clamp01(_hp / (float)Mathf.Max(1, _maxHp));

            if (_ai[3] <= 0f) _ai[3] = _maxHp;
            int fivePct = Mathf.Max(1, (int)(_maxHp * 0.05f));
            while (_ai[3] > _hp + fivePct)
            {
                _ai[3] -= fivePct;
                if (_manager != null)
                {
                    int count = UnityEngine.Random.Range(1, 4);
                    for (int i = 0; i < count; i++)
                    {
                        int spawnType = (IsExpertMode && UnityEngine.Random.Range(0, 4) == 0) ? NPCID.SlimeSpiked : NPCID.BlueSlime;
                        var minion = _manager.SpawnNpcById(spawnType, Center + new Vector2(UnityEngine.Random.Range(-1.5f, 1.5f), 0.5f));
                        if (minion != null)
                            minion._vel = new Vector2(UnityEngine.Random.Range(-15, 16) * 0.25f, UnityEngine.Random.Range(2f, 8f));
                    }
                }
            }

            if (_ai[1] == 5f)
            {
                _vel = Vector2.zero;
                _ai[0] += ticks;
                _kingSlimeTeleportScale = 0.5f + 0.5f * Mathf.Clamp01((60f - _ai[0]) / 60f);
                UpdateKingSlimeBottomAnchoredScale(hpRatio);

                if (_ai[0] >= 60f)
                {
                    DustManager.SpawnColorBurst(Center, new Color(0.28f, 0.56f, 0.98f, 0.9f), 20, 7f);
                    transform.position = new Vector3(_localAI[1], _localAI[2], -0.08f);
                    DontTakeDamage = true;
                    _ai[1] = 6f; _ai[0] = 0f;
                    DustManager.SpawnColorBurst(Center, new Color(0.28f, 0.56f, 0.98f, 0.9f), 20, 7f);
                }
                return;
            }
            if (_ai[1] == 6f)
            {
                _vel = Vector2.zero;
                _ai[0] += ticks;
                _kingSlimeTeleportScale = 0.5f + 0.5f * Mathf.Clamp01(_ai[0] / 30f);
                UpdateKingSlimeBottomAnchoredScale(hpRatio);

                if (_ai[0] >= 30f)
                {
                    DontTakeDamage = false;
                    _kingSlimeTeleportScale = 1.0f;
                    UpdateKingSlimeBottomAnchoredScale(hpRatio);
                    _ai[0] = -90f; _ai[1] = 0f;
                }
                return;
            }

            _kingSlimeTeleportScale = 1.0f;
            UpdateKingSlimeBottomAnchoredScale(hpRatio);

            float distToPlayer = Vector2.Distance(Center, _player.Center);
            bool obstructed = !HasLineOfSight(Center, _player.Center) ||
                              Mathf.Abs((transform.position.y + _height) - _player.transform.position.y) > 10f;
            if (obstructed) { _ai[2] += ticks; _localAI[0] += ticks; }
            else _localAI[0] = Mathf.Max(0f, _localAI[0] - ticks);

            if ((_ai[2] >= 300f || distToPlayer > 125f) && _grounded)
            {
                Vector2 spot = FindKingSlimeTeleportSpot(_localAI[0] >= 360f || distToPlayer > 125f);
                _localAI[1] = spot.x; _localAI[2] = spot.y;
                _ai[0] = 0f; _ai[1] = 5f; _ai[2] = 0f;
                return;
            }

            ApplyNpcGravity(dt);
            if (_grounded)
            {
                _vel.x *= Mathf.Pow(0.8f, ticks);
                if (Mathf.Abs(_vel.x) < 0.1f) _vel.x = 0f;

                float chargeStep = 2f + (hpRatio < 0.80f ? 1f : 0f) + (hpRatio < 0.60f ? 1f : 0f) +
                                   (hpRatio < 0.40f ? 2f : 0f) + (hpRatio < 0.20f ? 3f : 0f) + (hpRatio < 0.10f ? 4f : 0f);
                _ai[0] += chargeStep * ticks;
                if (_ai[0] >= 0f)
                {
                    _facing = _player.Center.x >= transform.position.x ? 1 : -1;
                    int jumpIdx = Mathf.RoundToInt(_ai[1]) % 4;
                    if (jumpIdx == 0 || jumpIdx == 1) { _vel.y = 18.5f; _vel.x += 8.5f * _facing; _ai[0] = -120f; _ai[1] = jumpIdx + 1f; }
                    else if (jumpIdx == 2) { _vel.y = 14.0f; _vel.x += 10.0f * _facing; _ai[0] = -120f; _ai[1] = 3f; }
                    else { _vel.y = 28.5f; _vel.x += 7.8f * _facing; _ai[0] = -200f; _ai[1] = 0f; }
                    _grounded = false;
                }
            }
            else
            {
                int desiredDir = _player.Center.x >= transform.position.x ? 1 : -1;
                if (_vel.x * desiredDir < 0f) _vel.x *= Mathf.Pow(0.93f, ticks);
                if (Mathf.Abs(_vel.x) < 7.5f) _vel.x += 0.25f * desiredDir * ticks;
            }

            MoveWithTiles(dt, autoStep: false);
            _animTimer += dt * (_grounded ? 5f : 9f);
            if (_frames != null && _frames.Length > 0) _sr.sprite = _frames[((int)_animTimer) % _frames.Length];
        }

        private void UpdateKingSlimeBottomAnchoredScale(float hpRatio)
        {
            _scale = (hpRatio * 0.5f + 0.75f) * _kingSlimeTeleportScale;
            _halfW = (98f / 32f) * _scale;
            _height = (92f / 16f) * _scale;
            transform.localScale = Vector3.one * _scale;
        }

        private Vector2 FindKingSlimeTeleportSpot(bool antiCheese)
        {
            Vector2 playerFeet = new Vector2(_player.Center.x, _player.transform.position.y);
            if (antiCheese || _world == null) return playerFeet;
            int ptx = WorldMap.WorldToTileX(_player.Center.x), pty = WorldMap.WorldToTileY(_player.Center.y);
            if (TrySampleRingTeleportSpot(ptx, pty, 7, 10, out Vector2 outerSpot)) return outerSpot;
            if (TrySampleRingTeleportSpot(ptx, pty, 2, 6, out Vector2 innerSpot)) return innerSpot;
            return playerFeet;
        }

        private bool TrySampleRingTeleportSpot(int ptx, int pty, int minR, int maxR, out Vector2 result)
        {
            Vector2 chosen = Vector2.zero;
            int count = 0, minR2 = minR * minR, maxR2 = maxR * maxR;
            for (int dx = -maxR; dx <= maxR; dx++)
            {
                for (int dy = -maxR; dy <= maxR; dy++)
                {
                    int d2 = dx * dx + dy * dy;
                    if (d2 < minR2 || d2 > maxR2) continue;
                    int tx = ptx + dx, ty = pty + dy;
                    if (!_world.InBounds(tx, ty) || !_world.InBounds(tx, ty - 3)) continue;
                    if (TileRules.IsSolid(_world, tx, ty) && !TileRules.IsSolid(_world, tx, ty - 1) &&
                        !TileRules.IsSolid(_world, tx, ty - 2) && !TileRules.IsSolid(_world, tx, ty - 3))
                    {
                        count++;
                        if (UnityEngine.Random.Range(0, count) == 0) chosen = new Vector2(tx + 0.5f, -ty);
                    }
                }
            }
            result = chosen;
            return count > 0;
        }

        /// <summary>
        /// Section 19.5.3: Queen Bee (AI_043 @ RVA 0x1242850).
        /// </summary>
        private void UpdateQueenBeeAI(float dt)
        {
            float ticks = dt * 60f;
            float hpRatio = Mathf.Clamp01(_hp / (float)Mathf.Max(1, _maxHp));

            if (_npcId == NPCID.QueenBee)
            {
                if (IsExpertMode) _defense = _defDefense + (int)((1.0f - hpRatio) * 20.0f);
                int tx = WorldMap.WorldToTileX(Center.x), ty = WorldMap.WorldToTileY(Center.y);
                int rage = (ty < _world.SurfaceLayer) ? 1 : 0;
                string env = EnemyManager.EvaluateEnvironment(_world, tx, ty);
                if (string.IsNullOrEmpty(env) || !env.StartsWith("丛林")) rage += 1;
                _enrageLevel = rage;
            }
            else _enrageLevel = 0;

            float rageF = _enrageLevel;
            if (_ai[0] < 0f)
            {
                int nextPhase = _queenBeeLastPhase;
                int[] choices = { 0, 2, 3 };
                for (int attempt = 0; attempt < 6 && nextPhase == _queenBeeLastPhase; attempt++)
                    nextPhase = choices[UnityEngine.Random.Range(0, choices.Length)];
                _queenBeeLastPhase = nextPhase;
                _ai[0] = nextPhase; _ai[1] = 0f; _ai[2] = 0f; _ai[3] = 0f;
            }

            if (_ai[0] == 0f)
            {
                int maxRounds = 2 + _enrageLevel + (IsExpertMode ? ((hpRatio < 0.5f ? 1 : 0) + (hpRatio < 0.333f ? 1 : 0) + (hpRatio < 0.2f ? 1 : 0)) : 0);
                int maxDashes = maxRounds * 2;
                float dashSpd = 18.0f + rageF * 3.5f + (IsExpertMode ? (1f - hpRatio) * 4.5f : 0f);
                float accelY = (0.15f + 0.5f * rageF) * 60f;

                if (_ai[1] == 0f)
                {
                    Vector2 alignTarget = _player.Center + new Vector2((_ai[2] % 2 == 0) ? -11f : 11f, 0f);
                    _vel.x = Mathf.MoveTowards(_vel.x, (alignTarget.x - Center.x) * 3f, 35f * dt);
                    _vel.y = Mathf.MoveTowards(_vel.y, (alignTarget.y - Center.y) * 5f, accelY * dt);
                    _ai[3] += ticks;
                    if (Mathf.Abs(Center.y - _player.Center.y) < 1.8f || _ai[3] >= Mathf.Max(18f, 45f - 10f * rageF))
                    {
                        _facing = _player.Center.x >= Center.x ? 1 : -1;
                        _vel = new Vector2(_facing * dashSpd, (_player.Center.y - Center.y) * 0.6f);
                        _ai[1] = 1f; _ai[3] = 0f;
                        SoundManager.PlayBossRoar();
                    }
                }
                else
                {
                    _ai[3] += ticks;
                    _vel.y = Mathf.MoveTowards(_vel.y, (_player.Center.y - Center.y) * 2.5f, accelY * 0.35f * dt);
                    if (_ai[3] >= Mathf.Max(22f, 44f - 6f * rageF))
                    {
                        _ai[2] += 1f; _ai[1] = 0f; _ai[3] = 0f;
                        if (_ai[2] >= maxDashes) _ai[0] = -1f;
                    }
                }
            }
            else if (_ai[0] == 2f)
            {
                Vector2 target = _player.Center + new Vector2(0f, 7.5f);
                _vel = Vector2.MoveTowards(_vel, (target - Center) * 2.8f, 28f * dt);
                _ai[1] += ticks; _ai[2] += ticks;
                float spawnInterval = Mathf.Max(16f, 40f - 8f * rageF - (IsExpertMode ? (1f - hpRatio) * 10f : 0f));
                if (_ai[2] >= spawnInterval && _manager != null)
                {
                    _ai[2] = 0f;
                    _manager.SpawnNpcById(_npcId == NPCID.QueenBee ? NPCID.Bee : NPCID.ServantofCthulhu, Center + new Vector2(0f, -0.8f));
                }
                if (_ai[1] >= 160f) _ai[0] = -1f;
            }
            else
            {
                Vector2 target = _player.Center + new Vector2(Mathf.Sin(Time.time * 3f) * 7f, 8.0f);
                _vel = Vector2.MoveTowards(_vel, (target - Center) * 3.2f, (28f + 12f * rageF) * dt);
                _ai[1] += ticks; _ai[2] += ticks;
                float fireCooldown = Mathf.Max(8f, (IsExpertMode ? 32f : 44f) - 13f * rageF - (1f - hpRatio) * 10f);
                if (_ai[2] >= fireCooldown && _manager != null)
                {
                    _ai[2] = 0f;
                    float projSpd = (IsExpertMode ? 16f : 13f) + rageF * 2.5f;
                    int projId = _npcId == NPCID.QueenBee ? ProjectileID.QueenBeeStinger : ProjectileID.EyeLaser;
                    int pDmg = GameDifficultyService.GetAttackDamage_ForProjectiles(22f, 18f, _difficulty);
                    _manager.SpawnHostileProjectile(projId, Center, (_player.Center - Center).normalized * projSpd, pDmg);
                }
                if (_ai[1] >= 200f) _ai[0] = -1f;
            }

            transform.position += (Vector3)(_vel * dt);
            if (_sr != null) _sr.flipX = _vel.x > 0f;
            _animTimer += dt * (10f + 2f * rageF);
            if (_frames != null && _frames.Length > 0) _sr.sprite = _frames[((int)_animTimer) % _frames.Length];
        }
    }
}
