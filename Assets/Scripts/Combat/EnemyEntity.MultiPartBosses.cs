using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    /// <summary>
    /// Multi-part & shared-pool Boss state machines (Terraria v1.4.5.6.4):
    /// - 19.4 Worm Bosses: Eater of Worlds (13/14/15 segment splitting + Expert Vile Spit) & The Destroyer (134/135/136 shared HP + DeathLaser + 4% Probe)
    /// - 19.5.1 Brain of Cthulhu (266) + 20 Creepers (267) shield + Expert/Master 4-quadrant mirror illusions
    /// - 19.5.2 Skeletron (35/36) & Skeletron Prime (127..131): Expert +25*aliveHands defense, Prime spin 2x dmg/def, Dawn 9999/9999 Dungeon Guardian enrage
    /// - 19.5.4 Wall of Flesh (113/114/115/116): shared HP with independent eye/mouth defense, progressive speed table, Tethered Hungry -> Hungry II, Horrified/TheTongue & 3000px / 38-tile border execution.
    /// </summary>
    public partial class EnemyEntity
    {
        private SpriteRenderer[] _brainCloneRenderers;

        private void HandleEntityDeath()
        {
            // Tethered Hungry (115) transforms into detached flying TheHungryII (116) upon death (HitEffect @ RVA 0x11E5918)
            if (_npcId == NPCID.TheHungry && _manager != null)
            {
                _manager.SpawnNpcById(NPCID.TheHungryII, Center);
                Destroy(gameObject);
                return;
            }

            // Eater of Worlds (13/14/15) segment splitting on death (0x1292000..0x12921E0)
            if (_npcId == NPCID.EaterofWorldsHead || _npcId == NPCID.EaterofWorldsBody || _npcId == NPCID.EaterofWorldsTail)
            {
                HandleEaterOfWorldsSegmentDeath();
                return;
            }

            bool encounterEnded = true;
            if (_npcId == NPCID.Retinazer || _npcId == NPCID.Spazmatism)
            {
                int partnerId = _npcId == NPCID.Retinazer ? NPCID.Spazmatism : NPCID.Retinazer;
                encounterEnded = !ActiveEnemies.Exists(npc => npc != null && npc._world == _world &&
                    npc._npcId == partnerId && npc.IsAlive);
            }
            DropLoot(broadcastBossDefeat: encounterEnded);
            // Keep the surviving twin in combat. Despawn still cleans up the encounter as a pair.
            if (encounterEnded) DestroyLinkedParts();
            Destroy(gameObject);
        }

        private void DestroyLinkedParts()
        {
            for (int i = CompanionParts.Count - 1; i >= 0; i--)
            {
                var part = CompanionParts[i];
                if (part != null && part != this)
                {
                    part._hp = 0;
                    Destroy(part.gameObject);
                }
            }
            CompanionParts.Clear();

            var child = ChildPart;
            int guard = 0;
            while (child != null && child != this && guard++ < 250)
            {
                var next = child.ChildPart;
                child._hp = 0;
                Destroy(child.gameObject);
                child = next;
            }
        }

        /// <summary>
        /// Section 19.4.2: Eater of Worlds segment splitting & TransformToSegment(13/15).
        /// </summary>
        private void HandleEaterOfWorldsSegmentDeath()
        {
            var prev = ParentPart;
            var next = ChildPart;
            ParentPart = null;
            ChildPart = null;

            if (prev != null && prev.IsAlive)
            {
                prev.ChildPart = null;
                if (prev._npcId == NPCID.EaterofWorldsBody)
                {
                    if (prev.ParentPart != null && prev.ParentPart.IsAlive)
                        prev.TransformToSegment(NPCID.EaterofWorldsTail);
                    else
                        prev.TransformToSegment(NPCID.EaterofWorldsHead);
                }
            }

            if (next != null && next.IsAlive)
            {
                next.ParentPart = null;
                if (next._npcId == NPCID.EaterofWorldsBody || next._npcId == NPCID.EaterofWorldsTail)
                    next.TransformToSegment(NPCID.EaterofWorldsHead);
            }

            bool anyRemainingEow = false;
            for (int i = 0; i < ActiveEnemies.Count; i++)
            {
                var e = ActiveEnemies[i];
                if (e != null && e != this && e.IsAlive &&
                    (e._npcId == NPCID.EaterofWorldsHead || e._npcId == NPCID.EaterofWorldsBody || e._npcId == NPCID.EaterofWorldsTail))
                {
                    anyRemainingEow = true;
                    break;
                }
            }

            DropLoot(broadcastBossDefeat: !anyRemainingEow);
            Destroy(gameObject);
        }

        public void TransformToSegment(int newNpcId)
        {
            if (!IsAlive || _npcId == newNpcId) return;
            int currentHp = _hp;
            _npcId = newNpcId;

            var def = GameDataRegistry.IsInitialized ? GameDataRegistry.NPCs.GetById(newNpcId) : null;
            int rawHp = def != null ? Mathf.Max(1, def.lifeMax) : 150;
            int rawDmg = def != null ? Mathf.Max(0, def.damage) : (newNpcId == NPCID.EaterofWorldsHead ? 22 : 11);
            int rawDef = def != null ? def.defense : (newNpcId == NPCID.EaterofWorldsHead ? 2 : 8);
            float rawKb = def != null ? def.knockBackResist : 0f;
            float rawVal = def != null ? def.value : _coinValue;

            NpcScaledStats scaled = GameDifficultyService.ScaleStats(
                newNpcId, rawHp, rawDmg, rawDef, rawKb, rawVal, _difficulty, _scaledPlayerCount);

            _defDamage = _damage = scaled.Damage;
            _defDefense = _defense = scaled.Defense;
            _defMaxHp = _maxHp = scaled.MaxHp;
            _hp = Mathf.Clamp(currentHp, 1, _maxHp);
            _isBoss = newNpcId == NPCID.EaterofWorldsHead;
            if (_isBoss && !ActiveBosses.Contains(this))
                ActiveBosses.Add(this);

            if (_manager != null)
            {
                _frames = _manager.GetNpcFrames(newNpcId);
                if (_sr != null && _frames != null && _frames.Length > 0)
                    _sr.sprite = _frames[0];
            }
        }

        private int _lastWormChainSolvedFrame = -1;

        private void SolveWormChainFromHead(bool isDestroyer)
        {
            int frame = Time.frameCount;
            _lastWormChainSolvedFrame = frame;
            EnemyEntity prev = this;
            EnemyEntity seg = ChildPart;
            int guard = 0;
            while (seg != null && guard++ < 200)
            {
                if (!seg.IsAlive) break;
                PullSegmentTowardLeader(seg, prev, isDestroyer);
                seg._lastWormChainSolvedFrame = frame;
                prev = seg;
                seg = seg.ChildPart;
            }
        }

        private static void PullSegmentTowardLeader(EnemyEntity seg, EnemyEntity leader, bool isDestroyer)
        {
            Vector2 leaderCenter = leader.Center;
            Vector2 myCenter = seg.Center;
            Vector2 delta = leaderCenter - myCenter;
            float dist = delta.magnitude;
            float widthTiles = Mathf.Max(0.85f, seg._halfW * 2f);
            float segDist = isDestroyer ? (widthTiles * 0.8f) : (widthTiles * 0.90f);

            if (dist > 0.0001f)
            {
                Vector2 dir = delta / dist;
                Vector2 targetCenter = leaderCenter - dir * segDist;
                Vector2 offset = targetCenter - myCenter;
                seg.transform.position += new Vector3(offset.x, offset.y, 0f);
                float rotDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
                seg.transform.rotation = Quaternion.Euler(0f, 0f, rotDeg);
            }
        }

        /// <summary>
        /// Section 19.4: Multi-segment Worm Boss AI (AI_006_Worms @ 0x128F764 & AI_037_Destroyer @ 0x1299A88).
        /// </summary>
        private void UpdateWormAI(float dt)
        {
            float ticks = dt * 60f;
            bool isEow = _npcId == NPCID.EaterofWorldsHead || _npcId == NPCID.EaterofWorldsBody || _npcId == NPCID.EaterofWorldsTail;
            bool isDestroyer = _npcId == NPCID.TheDestroyer || _npcId == NPCID.TheDestroyerBody || _npcId == NPCID.TheDestroyerTail;
            bool isHead = _npcId == NPCID.EaterofWorldsHead || _npcId == NPCID.TheDestroyer || _npcId == NPCID.DevourerHead || ParentPart == null;

            // Adjacency health & split check for Eater of Worlds body/tail (0x1292000..0x12921E0)
            if (isEow && !isHead)
            {
                if (ParentPart == null || !ParentPart.IsAlive)
                {
                    TransformToSegment(NPCID.EaterofWorldsHead);
                    isHead = true;
                }
                else if (_npcId == NPCID.EaterofWorldsBody && (ChildPart == null || !ChildPart.IsAlive))
                {
                    TransformToSegment(NPCID.EaterofWorldsTail);
                }
            }

            // Shared HP pool check for Destroyer body/tail
            if (isDestroyer && !isHead)
            {
                if (RealLifeHost == null || !RealLifeHost.IsAlive || ParentPart == null || !ParentPart.IsAlive)
                {
                    Destroy(gameObject);
                    return;
                }
                _hp = RealLifeHost._hp;
                _maxHp = RealLifeHost._maxHp;
            }

            if (isHead)
            {
                int tx = WorldMap.WorldToTileX(Center.x);
                int ty = WorldMap.WorldToTileY(Center.y);
                bool inGround = _world.InBounds(tx, ty) && (TileRules.IsSolid(_world, tx, ty) || _world.GetWallType(tx, ty) > 0);

                Vector2 toPlayer = _player.Center - Center;
                float maxSpd = isDestroyer ? 20f : (_isBoss ? 16.5f : 12f);

                // Non-boss outdoor worms (e.g., Devourer) should not burrow through Dungeon or Lihzahrd Temple bricks/walls
                bool retreatFromRestricted = false;
                if (!_isBoss)
                {
                    int ptx = WorldMap.WorldToTileX(_player.Center.x);
                    int pty = WorldMap.WorldToTileY(_player.Center.y);
                    ushort playerWall = _world.InBounds(ptx, pty) ? _world.GetWallType(ptx, pty) : (ushort)0;
                    bool playerInRestricted = DungeonHabitat.IsUnsafeWall(playerWall) || playerWall == WallID.LihzahrdBrickUnsafe;

                    Vector2 probePos = Center + (_vel.sqrMagnitude > 0.25f ? _vel.normalized * 1.5f : toPlayer.normalized * 1.5f);
                    int ntx = WorldMap.WorldToTileX(probePos.x);
                    int nty = WorldMap.WorldToTileY(probePos.y);
                    ushort probeTile = _world.InBounds(ntx, nty) ? _world.GetTileType(ntx, nty) : (ushort)0;
                    ushort probeWall = _world.InBounds(ntx, nty) ? _world.GetWallType(ntx, nty) : (ushort)0;
                    bool headingIntoRestricted =
                        DungeonHabitat.IsDungeonBrick(probeTile) ||
                        DungeonHabitat.IsUnsafeWall(probeWall) ||
                        probeTile == TileID.LihzahrdBrick ||
                        probeWall == WallID.LihzahrdBrickUnsafe;
                    retreatFromRestricted = playerInRestricted || headingIntoRestricted;
                }

                if (retreatFromRestricted)
                {
                    float awayX = toPlayer.x >= 0f ? -1f : 1f;
                    Vector2 retreatDir = new Vector2(awayX * 0.85f, -0.55f).normalized;
                    _vel = Vector2.MoveTowards(_vel, retreatDir * maxSpd, 22f * dt);
                }
                else if (inGround || toPlayer.magnitude > 22f)
                {
                    Vector2 desired = toPlayer.normalized * maxSpd;
                    _vel = Vector2.MoveTowards(_vel, desired, (_isBoss ? 25f : 18f) * dt);
                }
                else
                {
                    _vel.y = Mathf.Max(-maxSpd, _vel.y - 20f * dt);
                    _vel.x = Mathf.MoveTowards(_vel.x, Mathf.Sign(toPlayer.x) * maxSpd * 0.75f, 10f * dt);
                }

                transform.position += (Vector3)(_vel * dt);
                if (_vel.sqrMagnitude > 0.1f)
                {
                    float ang = Mathf.Atan2(_vel.y, _vel.x) * Mathf.Rad2Deg - 90f;
                    transform.rotation = Quaternion.Euler(0f, 0f, ang);
                }

                // Solve entire worm chain strictly Head -> Body[0] -> ... -> Tail in the same frame (zero 1-frame lag)
                SolveWormChainFromHead(isDestroyer);

                // Expert EoW Head Vile Spit (0x12904A0..0x1290658)
                if (IsExpertMode && _npcId == NPCID.EaterofWorldsHead && !inGround && _manager != null)
                {
                    _localAI[0] += ticks;
                    float threshold = Mathf.Lerp(45f, 150f, _hp / (float)Mathf.Max(1, _maxHp));
                    if (_localAI[0] >= threshold && HasLineOfSight(Center, _player.Center))
                    {
                        _localAI[0] = 0f;
                        SpawnEowVileSpit();
                    }
                }
                return;
            }

            // Fallback joint pull only if our head hasn't solved this chain yet this frame
            if (_lastWormChainSolvedFrame != Time.frameCount && ParentPart != null && ParentPart.IsAlive)
                PullSegmentTowardLeader(this, ParentPart, isDestroyer);

            // Expert EoW Body Vile Spit (NPCID.VileSpitEaterOfWorlds = 666)
            if (IsExpertMode && _npcId == NPCID.EaterofWorldsBody && _manager != null)
            {
                int tx = WorldMap.WorldToTileX(Center.x);
                int ty = WorldMap.WorldToTileY(Center.y);
                if (_world.InBounds(tx, ty) && !TileRules.IsSolid(_world, tx, ty) && UnityEngine.Random.Range(0, 750) == 0)
                {
                    if (HasLineOfSight(Center, _player.Center))
                        SpawnEowVileSpit();
                }
            }

            // Destroyer Body DeathLaser (only when PartFlag == 0 / red light intact @ 0x129A030..0x129A3EC)
            if (_npcId == NPCID.TheDestroyerBody && PartFlag == 0 && _manager != null)
            {
                _localAI[0] += ticks + UnityEngine.Random.Range(0f, 2.5f);
                if (_localAI[0] >= 420f)
                {
                    _localAI[0] = 0f;
                    if (Vector2.Distance(Center, _player.Center) < 42f && HasLineOfSight(Center, _player.Center))
                    {
                        Vector2 dir = (_player.Center - Center).normalized;
                        int laserDmg = GameDifficultyService.GetAttackDamage_ForProjectiles(22f, 18f, _difficulty);
                        _manager.SpawnHostileProjectile(ProjectileID.DeathLaser, Center, dir * 14f, laserDmg);
                    }
                }
            }
        }

        private void SpawnEowVileSpit()
        {
            if (_manager == null) return;
            var spit = _manager.SpawnNpcById(NPCID.VileSpitEaterOfWorlds, Center, new Color(0.45f, 0.85f, 0.22f, 0.95f));
            if (spit != null)
            {
                Vector2 dir = (_player.Center - Center).normalized;
                spit._vel = dir * 13.5f;
                spit._timeLeft = 180;
            }
        }

        private void UpdateVileSpitNpcAI(float dt)
        {
            transform.position += (Vector3)(_vel * dt);
            _timeLeft -= Mathf.Max(1, Mathf.RoundToInt(dt * 60f));
            int tx = WorldMap.WorldToTileX(Center.x);
            int ty = WorldMap.WorldToTileY(Center.y);
            if (_timeLeft <= 0 || TileRules.IsSolid(_world, tx, ty))
            {
                DustManager.SpawnColorBurst(Center, new Color(0.45f, 0.85f, 0.22f, 0.9f), 6, 4f);
                Destroy(gameObject);
            }
        }

        /// <summary>
        /// Section 19.5.1: Brain of Cthulhu (AI_054 @ RVA 0x124CEA0) + 20 Creepers (267) + Expert 4-quadrant mirror illusions.
        /// </summary>
        private void UpdateBrainOfCthulhuAI(float dt)
        {
            float ticks = dt * 60f;

            // Phase 1 (ai[0] >= 0): Invulnerable until all 20 Creepers are killed
            if (_ai[0] >= 0f)
            {
                DontTakeDamage = true;
                int aliveCreepers = 0;
                for (int i = CompanionParts.Count - 1; i >= 0; i--)
                {
                    var c = CompanionParts[i];
                    if (c == null || !c.IsAlive) CompanionParts.RemoveAt(i);
                    else if (c._npcId == NPCID.Creeper) aliveCreepers++;
                }

                if (aliveCreepers == 0)
                {
                    // Enter Phase 2 (0x124D700)
                    _ai[0] = -1f;
                    _ai[1] = 0f;
                    _bossPhase = 2;
                    DontTakeDamage = false;
                    DustManager.SpawnColorBurst(Center, new Color(0.85f, 0.22f, 0.30f, 1f), 20, 8f);
                    SoundManager.PlayBossRoar();
                }
                else
                {
                    _ai[1] += ticks;
                    if (_ai[1] >= 220f)
                    {
                        _ai[1] = 0f;
                        float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                        transform.position = new Vector3(
                            _player.Center.x + Mathf.Cos(ang) * 14f,
                            _player.Center.y + Mathf.Sin(ang) * 9f,
                            -0.08f);
                        DustManager.SpawnColorBurst(Center, new Color(0.85f, 0.25f, 0.35f, 0.9f), 14, 6f);
                    }
                    Vector2 dir = (_player.Center - Center).normalized;
                    _vel = Vector2.MoveTowards(_vel, dir * 5.5f, 12f * dt);
                    transform.position += (Vector3)(_vel * dt);
                }
            }
            // Phase 2 (ai[0] < 0): Vulnerable, knockback-enabled, teleport fade & Expert 4-quadrant mirror clones
            else
            {
                DontTakeDamage = false;
                Vector2 desired = (_player.Center - Center).normalized * 12.5f;
                if (_knockbackTimer <= 0f)
                    _vel = (_vel * 50f + desired) / 51f;
                transform.position += (Vector3)(_vel * dt);

                _ai[1] += ticks;
                float tpPeriod = Mathf.Lerp(95f, 180f, _hp / (float)Mathf.Max(1, _maxHp));
                if (_ai[0] == -1f && _ai[1] >= tpPeriod)
                {
                    _ai[0] = -2f; // Fade out
                    _ai[2] = 0f;
                }
                else if (_ai[0] == -2f)
                {
                    _ai[2] += (IsExpertMode ? 25f : 15f) * ticks;
                    if (_ai[2] >= 255f)
                    {
                        float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                        float dist = UnityEngine.Random.Range(8f, 13f);
                        transform.position = new Vector3(
                            _player.Center.x + Mathf.Cos(ang) * dist,
                            _player.Center.y + Mathf.Sin(ang) * dist,
                            -0.08f);
                        _ai[0] = -3f; // Fade in
                    }
                }
                else if (_ai[0] == -3f)
                {
                    _ai[2] -= (IsExpertMode ? 25f : 15f) * ticks;
                    if (_ai[2] <= 0f)
                    {
                        _ai[2] = 0f;
                        _ai[0] = -1f;
                        _ai[1] = 0f;
                    }
                }

                float alpha = 1f - Mathf.Clamp01(_ai[2] / 255f);
                if (_sr != null && _hitFlashTimer <= 0f)
                    _sr.color = new Color(_baseTint.r, _baseTint.g, _baseTint.b, alpha);

                UpdateBrainMirrorClones(alpha);
            }

            _animTimer += dt * (_bossPhase == 1 ? 6f : 10f);
            if (_frames != null && _frames.Length > 0)
            {
                int half = Mathf.Max(1, _frames.Length / 2);
                int baseIdx = (_bossPhase == 2 && _frames.Length >= 8) ? 4 : 0;
                _sr.sprite = _frames[baseIdx + (((int)_animTimer) % half)];
            }
        }

        private void UpdateBrainMirrorClones(float baseAlpha)
        {
            if (!IsExpertMode || _hp >= _maxHp || _sr == null)
            {
                CleanupBrainCloneRenderers();
                return;
            }

            if (_brainCloneRenderers == null)
            {
                _brainCloneRenderers = new SpriteRenderer[3];
                for (int i = 0; i < 3; i++)
                {
                    var go = new GameObject($"BrainMirrorClone_{i + 1}");
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sortingOrder = _sr.sortingOrder - 1;
                    _brainCloneRenderers[i] = sr;
                }
            }

            // Main.DrawNPCDirect @ RVA 0xF85D70..0xF86260 exact opacity formula
            float t = 1.0f - (_hp / (float)Mathf.Max(1, _maxHp));
            if (IsExpertMode) t *= 2.0f; // >= 1.0 when <= 50% HP!
            t = t * t;
            float alphaMult = Mathf.Clamp01(t) * baseAlpha;

            Vector2 pc = _player.Center;
            Vector2 bc = Center;
            float dx = bc.x - pc.x;
            float dy = bc.y - pc.y;

            // 3 mirror quadrants around player center: (-dx, +dy), (+dx, -dy), (-dx, -dy)
            Vector2[] offsets =
            {
                new Vector2(-dx, dy),
                new Vector2(dx, -dy),
                new Vector2(-dx, -dy)
            };

            for (int i = 0; i < 3; i++)
            {
                var cloneSr = _brainCloneRenderers[i];
                if (cloneSr == null) continue;
                cloneSr.sprite = _sr.sprite;
                cloneSr.flipX = _sr.flipX;
                cloneSr.transform.localScale = transform.localScale;
                cloneSr.transform.position = new Vector3(pc.x + offsets[i].x, pc.y + offsets[i].y - _height * 0.5f, -0.07f);
                cloneSr.color = new Color(_baseTint.r, _baseTint.g, _baseTint.b, alphaMult);
            }
        }

        private void CleanupBrainCloneRenderers()
        {
            if (_brainCloneRenderers == null) return;
            for (int i = 0; i < _brainCloneRenderers.Length; i++)
            {
                if (_brainCloneRenderers[i] != null)
                    Destroy(_brainCloneRenderers[i].gameObject);
            }
            _brainCloneRenderers = null;
        }

        private void UpdateCreeperAI(float dt)
        {
            if (ParentPart == null || !ParentPart.IsAlive)
            {
                Destroy(gameObject);
                return;
            }

            float ticks = dt * 60f;
            _ai[1] += ticks;
            if (_ai[1] >= 120f + _ai[0] * 15f)
            {
                _ai[1] = 0f;
                Vector2 toTarget = (_player.Center - Center).normalized;
                _vel = toTarget * 14.5f;
            }
            else
            {
                float orbitAng = Time.time * 1.8f + _ai[0];
                Vector2 anchor = ParentPart.Center + new Vector2(Mathf.Cos(orbitAng) * 5.5f, Mathf.Sin(orbitAng) * 4.5f);
                _vel = Vector2.MoveTowards(_vel, (anchor - Center) * 3.5f, 22f * dt);
            }
            transform.position += (Vector3)(_vel * dt);
        }

        /// <summary>
        /// Section 19.5.2: Skeletron (AI_011 @ 0x1222B2C) & Skeletron Prime (AI_032 @ 0x1237BA0).
        /// </summary>
        private void UpdateSkeletronAI(float dt)
        {
            float ticks = dt * 60f;
            bool isPrime = _npcId == NPCID.SkeletronPrime;

            // Count alive hands
            int aliveHands = 0;
            for (int i = CompanionParts.Count - 1; i >= 0; i--)
            {
                var h = CompanionParts[i];
                if (h == null || !h.IsAlive) CompanionParts.RemoveAt(i);
                else if (h._npcId == NPCID.SkeletronHand) aliveHands++;
            }

            // State 2: Dawn Dungeon Guardian Enrage (damage = 9999, defense = 9999 @ 0x1223030 & 0x123812C)
            if (_npcId == NPCID.DungeonGuardian || _isDungeonGuardianEnraged || _ai[1] == 2f)
            {
                _ai[1] = 2f;
                _damage = 9999;
                _defense = 9999;
                Vector2 dir = (_player.Center - Center).normalized;
                _vel = dir * 30.0f;
                transform.position += (Vector3)(_vel * dt);
                transform.Rotate(0f, 0f, 720f * dt);
                return;
            }

            // Recompute base & Expert hand defense each frame (0x12230CC..0x1223168)
            _damage = _defDamage;
            _defense = _defDefense;
            if (!isPrime && IsExpertMode)
                _defense += 25 * aliveHands; // +50 with 2 hands (60), +25 with 1 hand (35), +0 with 0 hands (10)

            _ai[2] += ticks;
            if (_ai[1] == 0f)
            {
                // Hover above player (600 ticks)
                transform.rotation = Quaternion.identity;
                Vector2 target = _player.Center + new Vector2(0f, 8.5f);
                Vector2 delta = target - Center;
                _vel = Vector2.MoveTowards(_vel, delta.sqrMagnitude > 0.2f ? delta.normalized * 11f : Vector2.zero, 22f * dt);

                // Expert Skeletron homing skulls when <2 hands or <75% HP
                if (!isPrime && IsExpertMode && (aliveHands < 2 || _hp < _maxHp * 0.75f) && _manager != null)
                {
                    _localAI[0] += ticks;
                    float skullCd = aliveHands == 0 ? 40f : 80f;
                    if (_localAI[0] >= skullCd)
                    {
                        _localAI[0] = 0f;
                        Vector2 dir = (_player.Center - Center).normalized;
                        int skullDmg = GameDifficultyService.GetAttackDamage_ForProjectiles(30f, 26f, _difficulty);
                        _manager.SpawnHostileProjectile(ProjectileID.Skull, Center, dir * 13f, skullDmg);
                    }
                }

                if (_ai[2] >= 360f)
                {
                    _ai[1] = 1f;
                    _ai[2] = 0f;
                    SoundManager.PlayBossRoar();
                }
            }
            else if (_ai[1] == 1f)
            {
                // Spin chase state (400 ticks): Skeletron defense -10; Skeletron Prime damage & defense doubled (0x1238264)
                if (isPrime)
                {
                    _damage = _defDamage * 2;
                    _defense = _defDefense * 2;
                }
                else
                {
                    _defense -= 10;
                }

                Vector2 dir = (_player.Center - Center).normalized;
                float spinSpd = isPrime ? 15.5f : (IsExpertMode ? 14.5f : 12.5f);
                _vel = Vector2.MoveTowards(_vel, dir * spinSpd, 26f * dt);
                transform.Rotate(0f, 0f, 540f * dt);

                if (_ai[2] >= 260f)
                {
                    _ai[1] = 0f;
                    _ai[2] = 0f;
                }
            }

            transform.position += (Vector3)(_vel * dt);
        }

        private void UpdateSkeletronHandAI(float dt)
        {
            if (ParentPart == null || !ParentPart.IsAlive)
            {
                Destroy(gameObject);
                return;
            }

            float ticks = dt * 60f;
            float side = Mathf.Approximately(ArmSide, 0f) ? 1f : Mathf.Sign(ArmSide);
            bool isUpperArm = _npcId == NPCID.PrimeCannon || _npcId == NPCID.PrimeLaser;
            Vector2 homeOffset = new Vector2(side * -7.5f, isUpperArm ? 3.5f : -3.5f);
            Vector2 homePos = ParentPart.Center + homeOffset;

            _ai[2] += ticks;
            if (_npcId == NPCID.PrimeLaser && _manager != null)
            {
                _vel = Vector2.MoveTowards(_vel, (homePos - Center) * 4f, 25f * dt);
                if (_ai[2] >= 95f)
                {
                    _ai[2] = 0f;
                    Vector2 dir = (_player.Center - Center).normalized;
                    int pDmg = GameDifficultyService.GetAttackDamage_ForProjectiles(25f, 22f, _difficulty);
                    _manager.SpawnHostileProjectile(ProjectileID.DeathLaser, Center, dir * 15f, pDmg);
                }
            }
            else if (_npcId == NPCID.PrimeCannon && _manager != null)
            {
                _vel = Vector2.MoveTowards(_vel, (homePos - Center) * 4f, 25f * dt);
                if (_ai[2] >= 120f)
                {
                    _ai[2] = 0f;
                    Vector2 dir = (_player.Center - Center + new Vector2(0f, 3f)).normalized;
                    int pDmg = GameDifficultyService.GetAttackDamage_ForProjectiles(40f, 35f, _difficulty);
                    _manager.SpawnHostileProjectile(ProjectileID.BombSkeletronPrime, Center, dir * 13f, pDmg);
                }
            }
            else
            {
                // Melee slapping / sawing arm (36, 129, 130)
                if (_ai[1] == 0f)
                {
                    Vector2 sway = new Vector2(Mathf.Sin(Time.time * 2.5f + side) * 1.5f, Mathf.Cos(Time.time * 2f) * 1.2f);
                    _vel = Vector2.MoveTowards(_vel, (homePos + sway - Center) * 4.5f, 28f * dt);
                    if (_ai[2] >= 140f)
                    {
                        _ai[1] = 1f;
                        _ai[2] = 0f;
                        _vel = (_player.Center - Center).normalized * 22f;
                    }
                }
                else
                {
                    _vel *= Mathf.Pow(0.95f, ticks);
                    if (_ai[2] >= 48f)
                    {
                        _ai[1] = 0f;
                        _ai[2] = 0f;
                    }
                }
            }

            transform.position += (Vector3)(_vel * dt);
            Vector2 toShoulder = ParentPart.Center - Center;
            float ang = Mathf.Atan2(toShoulder.y, toShoulder.x) * Mathf.Rad2Deg + 90f;
            transform.rotation = Quaternion.Euler(0f, 0f, ang);
        }

        /// <summary>
        /// Section 19.5.4: Wall of Flesh (AI_027 @ 0x1230378, AI_028 @ 0x1232048, AI_029 @ 0x1232A3C, Player.WOFTongue @ 0x137C51C).
        /// </summary>
        private void UpdateWallOfFleshAI(float dt)
        {
            WofMouthInstance = this;
            float hpRatio = Mathf.Clamp01(_hp / (float)Mathf.Max(1, _maxHp));

            // Empirical progressive speed table (AI_027 @ 0x12312A4..0x1231504)
            float speed = 1.5f;
            if (hpRatio < 0.75f) speed = 1.75f;
            if (hpRatio < 0.50f) speed += 0.4f;
            if (hpRatio < 0.25f) speed += 0.5f;
            if (hpRatio < 0.10f) speed += 0.6f;
            if (IsExpertMode)
            {
                if (hpRatio < 0.66f) speed += 0.3f;
                if (hpRatio < 0.33f) speed += 0.3f;
                if (hpRatio < 0.05f) speed += 0.6f;
                if (hpRatio < 0.035f) speed += 0.6f;
                if (hpRatio < 0.025f) speed += 0.6f;
                speed = speed * 1.35f + 0.35f;
            }

            if (_facing == 0) _facing = _player.Center.x >= Center.x ? 1 : -1;
            float worldTileSpd = speed * 2.4f;
            _vel = new Vector2(_facing * worldTileSpd, (_player.Center.y - Center.y) * 2.2f);
            transform.position += (Vector3)(_vel * dt);

            // Apply BuffID.Horrified (37) and evaluate TheTongue (38) & execution thresholds (0x137C51C..0x137CB80)
            if (!_player.IsDead)
            {
                _player.AddBuff(BuffID.Horrified, 2.0f);

                float distTiles = Vector2.Distance(_player.Center, Center);
                bool reachedWorldEdge = transform.position.x < 38f || transform.position.x > (_world.Width - 38f);
                // 3000px = 187.5 tiles escape redline OR 38-tile (608px) world border execution
                if (distTiles > 187.5f || reachedWorldEdge)
                {
                    _player.AddBuff(BuffID.TheTongue, 2.0f);
                    _player.HurtPlayer(9999, 0f, 0f, PlayerDeathReason.ByNpc(DisplayName));
                    if (reachedWorldEdge)
                    {
                        DespawnBossPart(cascade: true);
                        return;
                    }
                }
                else
                {
                    // Pull player with TheTongue if behind wall or above underworld
                    bool behindWall = (_player.Center.x - Center.x) * _facing < -3.5f;
                    bool leftUnderworld = WorldMap.WorldToTileY(_player.Center.y) < (_world.Height - 230);
                    if (!_player.IsInvincible && (behindWall || leftUnderworld))
                    {
                        _player.AddBuff(BuffID.TheTongue, 1.5f);
                        Vector2 pullTarget = Center + new Vector2(_facing * 6f, 0f);
                        Vector2 pullStep = Vector2.MoveTowards(_player.transform.position, pullTarget, 32f * dt);
                        _player.transform.position = new Vector3(pullStep.x, pullStep.y, _player.transform.position.z);
                        int tongueDmg = GameDifficultyService.GetAttackDamage_ScaledByDifficulty(50f, _difficulty);
                        _player.HurtPlayer(tongueDmg, _facing * 8f, 4f, PlayerDeathReason.ByNpc(DisplayName));
                    }
                }
            }
            else
            {
                // Target dead: despawn after 180 ticks (3 seconds)
                _localAI[1] += dt;
                if (_localAI[1] >= 3.0f)
                    DespawnBossPart(cascade: true);
            }
        }

        private void UpdateWallOfFleshEyeAI(float dt)
        {
            EnemyEntity mouth = RealLifeHost != null ? RealLifeHost : ParentPart;
            if (mouth == null || !mouth.IsAlive)
            {
                Destroy(gameObject);
                return;
            }

            _hp = mouth._hp;
            _maxHp = mouth._maxHp;
            float hpRatio = Mathf.Clamp01(_hp / (float)Mathf.Max(1, _maxHp));

            Vector2 anchor = mouth.Center + new Vector2(0f, ArmSide * 5.5f);
            transform.position = new Vector3(anchor.x, anchor.y - _height * 0.5f, -0.08f);

            // Eye laser cooldown shortens at <50%, <25%, <10% HP (0x1232508..0x1232678)
            _aiTimer -= dt;
            if (_aiTimer <= 0f && _manager != null)
            {
                float cd = 1.6f;
                if (hpRatio < 0.50f) cd = 1.15f;
                if (hpRatio < 0.25f) cd = 0.78f;
                if (hpRatio < 0.10f) cd = 0.45f;
                _aiTimer = cd;

                Vector2 dir = (_player.Center - Center).normalized;
                int laserDmg = GameDifficultyService.GetAttackDamage_ForProjectiles(22f, 18f, _difficulty);
                _manager.SpawnHostileProjectile(ProjectileID.EyeLaser, Center, dir * 15.5f, laserDmg);
            }
        }

        private void UpdateTheHungryAI(float dt)
        {
            EnemyEntity mouth = ParentPart != null ? ParentPart : WofMouthInstance;
            if (mouth == null || !mouth.IsAlive)
            {
                Destroy(gameObject);
                return;
            }

            float wofHpRatio = Mathf.Clamp01(mouth._hp / (float)Mathf.Max(1, mouth._maxHp));
            // Scale Hungry damage, defense & tether length as WOF loses <75% / <50% / <25% HP (AI_029 @ 0x1232A3C)
            float maxTetherTiles = 14f;
            if (wofHpRatio < 0.75f)
            {
                _damage = GameDifficultyService.GetAttackDamage_ScaledByDifficulty(45f, _difficulty);
                _defense = _defDefense + 6;
                maxTetherTiles = 18.75f; // 300px
            }
            if (wofHpRatio < 0.50f)
            {
                _damage = GameDifficultyService.GetAttackDamage_ScaledByDifficulty(60f, _difficulty);
                _defense = _defDefense + 12;
                maxTetherTiles = 31.25f; // 500px
            }
            if (wofHpRatio < 0.25f)
            {
                _damage = GameDifficultyService.GetAttackDamage_ScaledByDifficulty(75f, _difficulty);
                _defense = _defDefense + 18;
                maxTetherTiles = 43.75f; // 700px
            }

            Vector2 anchor = mouth.Center + new Vector2(mouth._facing * 1.5f, ArmSide);
            Vector2 toPlayer = (_player.Center - Center).normalized;
            _vel = Vector2.MoveTowards(_vel, toPlayer * 9.5f, 18f * dt);
            Vector2 nextCenter = Center + _vel * dt;

            Vector2 fromAnchor = nextCenter - anchor;
            if (fromAnchor.magnitude > maxTetherTiles)
                nextCenter = anchor + fromAnchor.normalized * maxTetherTiles;

            transform.position = new Vector3(nextCenter.x, nextCenter.y - _height * 0.5f, -0.08f);
        }
    }
}
