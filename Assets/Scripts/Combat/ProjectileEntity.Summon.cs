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
        // Vanilla Sentry default lifetime: 36000 ticks = 600s (10 minutes)
        public const float SentryDefaultLifeSec = 600f;
        public const int DefaultGlobalImmuneTicks = 10; // 10 ticks = 0.1667s

        // Global simulation tick counter (60 Hz) for ID-Static and Global NPC immunity
        private static ulong s_simulationTick;
        private static int s_lastTickedFrame = -1;
        private static float s_tickAccum;

        // Three-tier immunity static tables:
        // 1. Global player-enemy immunity: (ownerInstanceId, enemyEntityId) -> remaining ticks
        private static readonly Dictionary<(int ownerId, int enemyId), int> s_globalNpcImmunity =
            new Dictionary<(int ownerId, int enemyId), int>();
        // 3. Per-ID static immunity: (projType, enemyEntityId) -> expiry tick (Main.GameUpdateCount + cd)
        private static readonly Dictionary<(int projId, int enemyId), ulong> s_idStaticImmunityUntilTick =
            new Dictionary<(int projId, int enemyId), ulong>();
        private static readonly List<(int ownerId, int enemyId)> TempGlobalKeys = new List<(int ownerId, int enemyId)>();

        private static int s_nextProjUuid = 1;

        public int ProjId => _projId;
        public int AiStyle => _aiStyle;
        public int ProjUuid { get; private set; }
        public PlayerController2D Owner => _player;
        public int CurrentDamage => _damage;
        public int OriginalDamage { get => _originalDamage; set => _originalDamage = Mathf.Max(1, value); }
        public float RemainingLifeSec { get => _life; set => _life = value; }
        public Vector2 Center => transform.position;

        public bool IsMinion { get; set; }
        public bool IsSentry { get; set; }
        public bool IsMinionShot { get; set; }
        public bool IsSentryShot { get; set; }
        public bool IsWhip { get; set; }
        public bool IsMinionKilled { get; private set; }
        public bool IsSummonOrSentryOrShot => IsMinion || IsSentry || IsMinionShot || IsSentryShot;

        public float MinionSlots { get; set; }
        public int MinionPos { get; set; }
        public int SourceItemId { get; set; }
        public int AssociatedBuffId { get; set; }
        public int BonusTagDamage { get; set; }
        public float SummonTagDamageMultiplier { get; set; } = 1f;
        public float ScaleMultiplier { get; set; } = 1f;

        // AI state registers (ai[0], ai[1])
        public float Ai0;
        public float Ai1;
        private float _localTickAccum;
        private bool _whipCrackPlayed;
        private readonly List<Vector2> _whipControlPoints = new List<Vector2>(32);

        // Three-tier immunity per-instance fields
        public bool UsesLocalImmunity { get; set; }
        public int LocalHitCooldownTicks { get; set; } = 10; // -1: once per lifetime, -2: zero cooldown, >0: ticks
        public bool UsesIdStaticImmunity { get; set; }
        public int IdStaticHitCooldownTicks { get; set; } = 10;
        public bool AppliesImmunityOnSingleHits { get; set; }
        private readonly Dictionary<int, int> _localHitTimers = new Dictionary<int, int>();

        private void InitializeSummonDefaults(ProjectileDefinition def)
        {
            ProjUuid = s_nextProjUuid++;
            ScaleMultiplier = def != null && def.scale > 0f ? def.scale : 1f;
            UsesLocalImmunity = def != null && def.usesLocalNPCImmunity;
            LocalHitCooldownTicks = (def != null && def.localNPCHitCooldown != 0) ? def.localNPCHitCooldown : 10;

            if (WhipTagCatalog.IsWhipProjectile(_projId) || _aiStyle == 165)
            {
                // Projectile.DefaultToWhip @ 0x14e7128
                IsWhip = true;
                _aiStyle = 165;
                _friendly = true;
                _hostile = false;
                _penetrate = -1;
                _maxPenetrate = -1;
                _tileCollide = false;
                _usesGravity = false;
                _extraUpdates = def != null && def.extraUpdates > 0 ? def.extraUpdates : 1;
                UsesLocalImmunity = true;
                LocalHitCooldownTicks = -1; // Once per swing per NPC
                if (SourceItemId <= 0)
                    SourceItemId = WhipTagCatalog.GetWhipItemIdFromProjId(_projId);
                return;
            }

            IsMinion = (def != null && def.minion) || PlayerController2D.IsMinionProjectile(_projId);
            IsSentry = (def != null && def.sentry) || PlayerController2D.IsSentryProjectile(_projId);
            IsMinionShot = IsKnownMinionShot(_projId);
            IsSentryShot = IsKnownSentryShot(_projId);

            if (IsMinion)
            {
                _friendly = true;
                _hostile = false;
                _penetrate = -1;
                _maxPenetrate = -1;
                _usesGravity = false;
                _life = 3600f;
                _maxLife = 3600f;
                MinionSlots = GetDefaultMinionSlots(_projId);
                if (AssociatedBuffId <= 0)
                    AssociatedBuffId = PlayerController2D.GetBuffIdForMinionProj(_projId);

                if (_projId >= ProjectileID.StardustDragon1 && _projId <= ProjectileID.StardustDragon4)
                {
                    _aiStyle = 121;
                    _tileCollide = false;
                    UsesLocalImmunity = true;
                    LocalHitCooldownTicks = 7;
                }
                else if (_projId == ProjectileID.Hornet || _projId == ProjectileID.FlyingImp ||
                         _projId == ProjectileID.Tempest || _projId == ProjectileID.UFOMinion ||
                         _projId == ProjectileID.StardustCellMinion || _projId == ProjectileID.Retanimini ||
                         _projId == ProjectileID.Spazmamini)
                {
                    _aiStyle = 62;
                    _tileCollide = false;
                }
                else if (_aiStyle <= 0 || _aiStyle == 1)
                {
                    _aiStyle = 26;
                }

                // ID-static immunity for non-local contact minions so they don't block player's main weapon
                if (!UsesLocalImmunity)
                {
                    UsesIdStaticImmunity = true;
                    IdStaticHitCooldownTicks = 10;
                }
            }
            else if (IsSentry)
            {
                _friendly = true;
                _hostile = false;
                _penetrate = -1;
                _maxPenetrate = -1;
                _tileCollide = false;
                _usesGravity = false;
                _life = SentryDefaultLifeSec;
                _maxLife = SentryDefaultLifeSec;
                if (_projId == ProjectileID.DD2LightningAuraT1 ||
                    _projId == ProjectileID.DD2LightningAuraT2 ||
                    _projId == ProjectileID.DD2LightningAuraT3)
                {
                    _aiStyle = 137;
                    UsesIdStaticImmunity = true;
                    IdStaticHitCooldownTicks = 12;
                    SummonTagDamageMultiplier = 0.5f; // Lightning Aura 50% tag damage multiplier
                }
                else if (_projId >= ProjectileID.DD2FlameBurstTowerT1 && _projId <= ProjectileID.DD2FlameBurstTowerT3)
                {
                    _aiStyle = 130;
                }
                else if (_aiStyle <= 0)
                {
                    _aiStyle = 53;
                }
            }
        }

        private static float GetDefaultMinionSlots(int projId)
        {
            if (projId == ProjectileID.StardustDragon1 || projId == ProjectileID.StardustDragon3 ||
                projId == ProjectileID.StardustDragon4 || projId == ProjectileID.StardustGuardian ||
                projId == ProjectileID.StormTigerGem || projId == ProjectileID.AbigailCounter)
                return 0f;
            if (projId == ProjectileID.Retanimini || projId == ProjectileID.Spazmamini)
                return 0.5f;
            if (projId == ProjectileID.VenomSpider || projId == ProjectileID.JumperSpider || projId == ProjectileID.DangerousSpider)
                return 0.75f;
            return 1f;
        }

        private static bool IsKnownMinionShot(int projId)
        {
            return projId == ProjectileID.HornetStinger ||
                   projId == ProjectileID.ImpFireball ||
                   projId == ProjectileID.MiniRetinaLaser ||
                   projId == ProjectileID.PygmySpear ||
                   projId == ProjectileID.MiniSharkron ||
                   projId == ProjectileID.UFOLaser ||
                   projId == ProjectileID.StardustCellMinionShot ||
                   projId == ProjectileID.CoolWhipProj ||
                   projId == ProjectileID.ScytheWhipProj ||
                   projId == ProjectileID.MeteorWhipMeteor ||
                   projId == ProjectileID.FlowerWhipPetal ||
                   projId == ProjectileID.MoonLordWhipProc;
        }

        private static bool IsKnownSentryShot(int projId)
        {
            return projId == ProjectileID.FrostBlastFriendly ||
                   projId == ProjectileID.SpiderEgg ||
                   projId == ProjectileID.DD2FlameBurstTowerT1Shot ||
                   projId == ProjectileID.DD2FlameBurstTowerT2Shot ||
                   projId == ProjectileID.DD2FlameBurstTowerT3Shot ||
                   projId == ProjectileID.DD2BallistraProj ||
                   projId == ProjectileID.MoonlordTurretLaser ||
                   projId == ProjectileID.RainbowCrystalExplosion ||
                   projId == ProjectileID.HoundiusShootiusFireball ||
                   projId == ProjectileID.DeadCellsBarnacleShot;
        }

        public bool WipableTurret => IsSentry && !TurretShouldPersist();

        public bool TurretShouldPersist()
        {
            // Projectile.TurretShouldPersist @ 0x14e6f14 (only during ongoing DD2Event for DD2 sentries)
            return false;
        }

        private static void AdvanceGlobalTickIfNeeded(float dt)
        {
            if (s_lastTickedFrame == Time.frameCount) return;
            s_lastTickedFrame = Time.frameCount;
            s_tickAccum += dt * 60f;
            int ticks = Mathf.FloorToInt(s_tickAccum);
            if (ticks <= 0) return;
            s_tickAccum -= ticks;
            s_simulationTick += (ulong)ticks;

            if (s_globalNpcImmunity.Count > 0)
            {
                TempGlobalKeys.Clear();
                foreach (var k in s_globalNpcImmunity.Keys) TempGlobalKeys.Add(k);
                for (int i = 0; i < TempGlobalKeys.Count; i++)
                {
                    var k = TempGlobalKeys[i];
                    int rem = s_globalNpcImmunity[k] - ticks;
                    if (rem <= 0) s_globalNpcImmunity.Remove(k);
                    else s_globalNpcImmunity[k] = rem;
                }
            }
        }

        private bool PreUpdateSummonAndSlots(float dt)
        {
            if (IsMinionKilled)
                return false;
            AdvanceGlobalTickIfNeeded(dt);

            if ((IsMinion || IsSentry) && _player != null)
            {
                // 17.3.1 Real-time dynamic summon damage recalculation (@ 0x1501848):
                // this.damage = (int)((float)this.originalDamage * owner.minionDamage + 5e-6f);
                _damage = Mathf.Max(1, (int)(_originalDamage * _player.GetSummonDamageMultiplier() + 5e-6f));
            }

            if (IsMinion)
            {
                if (_player == null || _player.IsDead)
                {
                    Destroy(gameObject);
                    return false;
                }

                // 17.1.5 Minion heartbeat keep-alive vs buff removal self-destruct (2 ticks = 0.0333s)
                if (AssociatedBuffId > 0)
                {
                    if (_player.HasBuff(AssociatedBuffId))
                        _life = 2f / 60f;
                    else if (_life > 2f / 60f)
                        _life = 2f / 60f;
                }

                // 17.1.2 Per-frame slot compaction & over-cap culling (@ 0x1501848..0x1501a28)
                if (_projId != ProjectileID.StardustDragon1 && _projId != ProjectileID.StardustDragon4)
                {
                    if (!_player.TryAllocateMinionSlot(this))
                    {
                        KillMinionWithChainStitch();
                        return false;
                    }
                }

                // 17.1.2 World border teleport protection (@ 0x1503414)
                if (_world != null)
                {
                    int tx = WorldMap.WorldToTileX(transform.position.x);
                    int ty = WorldMap.WorldToTileY(transform.position.y);
                    if (!_world.InBounds(tx, ty))
                        transform.position = new Vector3(_player.Center.x, _player.Center.y, -0.15f);
                }
            }
            return true;
        }

        public void KillMinionWithChainStitch()
        {
            if (IsMinionKilled) return;
            IsMinionKilled = true;
            // Stitch Stardust Dragon segments if a body piece (626/627) is culled (@ 0x1501950)
            if (_projId == ProjectileID.StardustDragon2 || _projId == ProjectileID.StardustDragon3)
            {
                for (int i = 0; i < ActiveProjectiles.Count; i++)
                {
                    var p = ActiveProjectiles[i];
                    if (p != null && p != this && p.Owner == _player && Mathf.RoundToInt(p.Ai0) == ProjUuid)
                        p.Ai0 = Ai0;
                }
            }
            ActiveProjectiles.Remove(this);
            if (gameObject != null)
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
            }
        }

        private void TickThreeTierImmunity(float dt)
        {
            _localTickAccum += dt * 60f;
            int ticks = Mathf.FloorToInt(_localTickAccum);
            if (ticks <= 0) return;
            _localTickAccum -= ticks;

            // 17.3.2 DecrementLocalImmuneTimeCounters (@ 0x15034f0 -> 0x8606a4):
            // Positive values decrement by 1 per tick; -1 (whips) is skipped and NEVER resets to 0.
            if (_localHitTimers.Count == 0) return;
            TempKeys.Clear();
            foreach (var k in _localHitTimers.Keys) TempKeys.Add(k);
            for (int i = 0; i < TempKeys.Count; i++)
            {
                int k = TempKeys[i];
                int cur = _localHitTimers[k];
                if (cur < 0) continue; // -1 persists forever for the projectile's lifetime
                int next = cur - ticks;
                if (next <= 0) _localHitTimers.Remove(k);
                else _localHitTimers[k] = next;
            }
        }

        private ProjectileEntity ResolveLocalImmunityHolder()
        {
            // 17.3.2 FindStardustDragonHeadOfOwner (@ 0x14f1724): all dragon segments share head's localNPCImmunity
            if (_projId >= ProjectileID.StardustDragon2 && _projId <= ProjectileID.StardustDragon4 && _player != null)
            {
                for (int i = 0; i < ActiveProjectiles.Count; i++)
                {
                    var p = ActiveProjectiles[i];
                    if (p != null && p.Owner == _player && p.ProjId == ProjectileID.StardustDragon1)
                        return p;
                }
            }
            return this;
        }

        /// <summary>
        /// 17.3.2 Three-tier immunity admission &amp; post-hit write pipeline (RVA 0x14f14f4..0x14f7b30).
        /// </summary>
        private bool CheckFriendlyHitsWithThreeTierImmunity(Vector3 pos)
        {
            int ownerId = _player != null ? _player.GetHashCode() : 0;
            var localHolder = ResolveLocalImmunityHolder();

            for (int i = EnemyEntity.ActiveEnemies.Count - 1; i >= 0; i--)
            {
                var enemy = EnemyEntity.ActiveEnemies[i];
                if (enemy == null || !enemy.IsAlive) continue;

                // 1. Global gate: only checked if maxPenetrate != 1 AND neither local nor ID-static immunity overrides
                if (_maxPenetrate != 1 && !UsesLocalImmunity && !UsesIdStaticImmunity)
                {
                    if (s_globalNpcImmunity.TryGetValue((ownerId, enemy.EntityId), out int gRem) && gRem > 0)
                        continue;
                }

                // 2. Collision check (whip multi-segment vs standard hitbox)
                if (!IsCollidingWithEnemy(pos, enemy))
                    continue;

                // 3. Local immunity check
                if (UsesLocalImmunity)
                {
                    bool localBlocked = localHolder._localHitTimers.TryGetValue(enemy.EntityId, out int lRem) && lRem != 0;
                    if (localBlocked)
                    {
                        if (!UsesIdStaticImmunity)
                            continue;
                        if (s_idStaticImmunityUntilTick.TryGetValue((_projId, enemy.EntityId), out ulong until) &&
                            until > s_simulationTick)
                            continue;
                    }
                }
                // 4. ID-Static immunity check
                else if (UsesIdStaticImmunity)
                {
                    if (s_idStaticImmunityUntilTick.TryGetValue((_projId, enemy.EntityId), out ulong until) &&
                        until > s_simulationTick)
                        continue;
                }
                else if (_hitTimers.ContainsKey(enemy.EntityId))
                {
                    continue;
                }

                if (_aiStyle == 16 || RangedCombatRules.IsRocketStyleExplosive(_projId))
                {
                    Explode();
                    Destroy(gameObject);
                    return false;
                }

                // Calculate base + growth scaling damage (17.3.1 Stardust Dragon +23%/seg, Storm Tiger +40%/tier)
                int effectiveDmg = ComputeEffectiveHitDamage();
                bool isCrit = !IsSummonOrSentryOrShot && !IsWhip && (Random.value < (_critChance * 0.01f));

                // 17.2.3 Whip Tag ModifyHit hook for minions/sentries & their shots (@ 0x14f2d30)
                if (_player != null && IsSummonOrSentryOrShot)
                {
                    _player.TagEffectState.ModifyHit(this, enemy, ref effectiveDmg, ref isCrit);
                }

                int finalDmg = Mathf.Max(1, Mathf.RoundToInt(effectiveDmg * Random.Range(0.85f, 1.15f))) * (isCrit ? 2 : 1);
                float kbDir = _vel.x >= 0f ? 1f : -1f;
                if (IsWhip && _player != null)
                    kbDir = enemy.Center.x >= _player.Center.x ? 1f : -1f;

                // Clear EnemyEntity's internal immune timer when local/static immunity is active so hits are never swallowed
                enemy.TakeDamage(finalDmg, kbDir, _knockBack, isCrit, GetEffectiveArmorPenetration());
                OnFriendlyProjectileHitEnemy(enemy, pos);

                // Post-hit Whip Tag OnHit & Whip lock-on / tag application / multihit decay
                if (_player != null)
                {
                    if (IsSummonOrSentryOrShot)
                    {
                        _player.TagEffectState.OnHit(this, enemy, _penetrate);
                    }
                    if (IsWhip)
                    {
                        // 17.2.1 Whip hit unconditionally sets MinionAttackTargetNPC (@ 0x14f7368)
                        _player.MinionAttackTargetEnemyId = enemy.EntityId;
                        int whipItemId = SourceItemId > 0 ? SourceItemId : WhipTagCatalog.GetWhipItemIdFromProjId(_projId);
                        if (whipItemId > 0)
                            _player.TagEffectState.TryApplyTagToNPC(whipItemId, enemy);
                        if (_projId == ProjectileID.CoolWhip)
                            _player.AddBuff(BuffID.CoolWhipPlayerBuff, 3f);
                        else if (_projId == ProjectileID.CobWhip)
                            _player.AddBuff(BuffID.CobWhipPlayerBuff, 3f);

                        // 17.2.2 In-place multihit damage decay (@ 0x14f4748..0x14f69c4)
                        double mult = WhipTagCatalog.GetWhipMultihitPenalty(_projId);
                        _damage = Mathf.Max(1, (int)((double)_damage * mult));
                    }
                }

                // 17.3.2 Post-hit immunity write order: ID-Static -> Local (both explicitly zero Global) -> Global (10 ticks)
                if (UsesIdStaticImmunity)
                {
                    if (_penetrate != 1 || AppliesImmunityOnSingleHits)
                        s_globalNpcImmunity[(ownerId, enemy.EntityId)] = 0;
                    s_idStaticImmunityUntilTick[(_projId, enemy.EntityId)] =
                        s_simulationTick + (ulong)Mathf.Max(1, IdStaticHitCooldownTicks);
                }
                else if (UsesLocalImmunity && LocalHitCooldownTicks != -2)
                {
                    s_globalNpcImmunity[(ownerId, enemy.EntityId)] = 0;
                    localHolder._localHitTimers[enemy.EntityId] = LocalHitCooldownTicks;
                }
                else
                {
                    if (_penetrate != 1 || AppliesImmunityOnSingleHits)
                        s_globalNpcImmunity[(ownerId, enemy.EntityId)] = DefaultGlobalImmuneTicks;
                    _hitTimers[enemy.EntityId] = _hitCooldownSec;
                }

                if (_aiStyle == 3)
                    _returning = true;

                if (_penetrate > 0)
                {
                    // Nail Gun (514) pins onto the struck enemy and detonates after 1.0s!
                    if (_projId == 514)
                    {
                        PinNailToEnemy(enemy);
                        return true;
                    }
                    // Crystal Dart (477) ricochets toward another nearby enemy on hit!
                    if (_projId == 477 && _penetrate > 1)
                    {
                        SteerRicochetTowardNextEnemy(enemy);
                    }
                    _penetrate--;
                    if (_penetrate <= 0)
                    {
                        OnRangedProjectileTerminatedAt(pos);
                        Destroy(gameObject);
                        return false;
                    }
                }
            }
            float r = Mathf.Max(0.05f, _hitRadius);
            if (_player != null && _player.TryHitClothier(new Rect(pos.x - r, pos.y - r, r * 2f, r * 2f), _damage) &&
                _penetrate > 0 && --_penetrate == 0)
            {
                OnRangedProjectileTerminatedAt(pos);
                Destroy(gameObject);
                return false;
            }
            return true;
        }

        private bool IsCollidingWithEnemy(Vector3 pos, EnemyEntity enemy)
        {
            Vector2 ec = enemy.Center;
            float rx = enemy.HalfWidth + _hitRadius;
            float ry = enemy.Height * 0.5f + _hitRadius;

            if (IsWhip && _whipControlPoints.Count > 1)
            {
                for (int i = 0; i < _whipControlPoints.Count; i++)
                {
                    Vector2 pt = _whipControlPoints[i];
                    if (Mathf.Abs(pt.x - ec.x) <= rx && Mathf.Abs(pt.y - ec.y) <= ry)
                        return true;
                }
                return false;
            }
            return Mathf.Abs(pos.x - ec.x) <= rx && Mathf.Abs(pos.y - ec.y) <= ry;
        }

        private int ComputeEffectiveHitDamage()
        {
            int dmg = _damage;
            // 17.3.1 Stardust Dragon growth formula (@ 0x14f2860..0x14f28fc): +23% per segment
            if (_projId >= ProjectileID.StardustDragon1 && _projId <= ProjectileID.StardustDragon4)
            {
                float scaleBonus = Mathf.Clamp((ScaleMultiplier - 1.0f) * 100.0f, 0.0f, 50.0f);
                dmg = Mathf.FloorToInt(dmg * (1.0f + scaleBonus * 0.23f));
            }
            // 17.3.1 Storm Tiger growth formula (@ 0x14f2924..0x14f29ac): +40% per extra tier
            else if (_projId >= ProjectileID.StormTigerAttack && _projId <= ProjectileID.StormTigerTier3 && _player != null)
            {
                int ownedCount = _player.CountOwnedProjectiles(ProjectileID.StormTigerGem);
                dmg = Mathf.FloorToInt(dmg * (1.0f + Mathf.Max(0, ownedCount - 1) * 0.40f));
            }
            return Mathf.Max(1, dmg);
        }

        // =====================================================================
        // 17.4 Four Core Minion & Sentry AI Paradigms
        // =====================================================================

        /// <summary>
        /// 17.4.1 Universal Minion Target Acquisition (Minion_FindTargetInRange @ 0x15471f0 &amp; IsInRangeOfMeOrMyOwner @ 0x1559064).
        /// </summary>
        public EnemyEntity Minion_FindTargetInRange(float maxRangeTiles, bool requireLineOfSight)
        {
            if (_player == null) return null;
            Vector2 myPos = transform.position;
            Vector2 ownerPos = _player.Center;

            // 1. Locked target absolute priority
            EnemyEntity locked = _player.GetMinionAttackTargetEnemy();
            if (locked != null && locked.IsAlive)
            {
                float dMe = Vector2.Distance(locked.Center, myPos);
                float dOwner = Vector2.Distance(locked.Center, ownerPos);
                if (requireLineOfSight && !CanHitLine(myPos, locked.Center))
                    dMe = float.PositiveInfinity;
                if (Mathf.Min(dMe, dOwner) <= maxRangeTiles)
                    return locked;
            }

            // 2. Nearest valid target within dual-circle range
            EnemyEntity best = null;
            float bestDist = maxRangeTiles;
            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var npc = EnemyEntity.ActiveEnemies[i];
                if (npc == null || !npc.IsAlive) continue;
                float dMe = Vector2.Distance(npc.Center, myPos);
                float dOwner = Vector2.Distance(npc.Center, ownerPos);
                if (requireLineOfSight && !CanHitLine(myPos, npc.Center) && !CanHitLine(ownerPos, npc.Center))
                    continue;
                float effDist = Mathf.Min(dMe, dOwner);
                if (effDist < bestDist)
                {
                    bestDist = effDist;
                    best = npc;
                }
            }
            return best;
        }

        public bool CanHitLine(Vector2 start, Vector2 end)
        {
            if (_world == null) return true;
            Vector2 delta = end - start;
            float dist = delta.magnitude;
            if (dist < 0.5f) return true;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dist * 2f), 2, 160);
            for (int i = 1; i < steps; i++)
            {
                Vector2 p = Vector2.Lerp(start, end, i / (float)steps);
                int tx = WorldMap.WorldToTileX(p.x);
                int ty = WorldMap.WorldToTileY(p.y);
                if (_world.InBounds(tx, ty) && TileRules.IsSolid(_world, tx, ty))
                    return false;
            }
            return true;
        }

        private void ApplyMinionAntiOverlapForce(float accelTilesPerSec2, float radiusTiles = 1.1f)
        {
            Vector2 myPos = transform.position;
            for (int i = 0; i < ActiveProjectiles.Count; i++)
            {
                var other = ActiveProjectiles[i];
                if (other == null || other == this || !other.IsMinion || other.Owner != _player) continue;
                Vector2 diff = myPos - (Vector2)other.transform.position;
                float dist = diff.magnitude;
                if (dist < radiusTiles)
                {
                    Vector2 pushDir = dist > 0.001f ? diff / dist : new Vector2(MinionPos % 2 == 0 ? 1f : -1f, 0.5f).normalized;
                    _vel += pushDir * (accelTilesPerSec2 * Time.deltaTime);
                }
            }
        }

        private bool StepSummonOrSentryAI(float dt)
        {
            if (_player == null)
            {
                Destroy(gameObject);
                return false;
            }

            if (_aiStyle == 121 || (_projId >= ProjectileID.StardustDragon1 && _projId <= ProjectileID.StardustDragon4))
                return StepAI_121_StardustDragon(dt);
            if (IsSentry || _aiStyle == 130 || _aiStyle == 134 || _aiStyle == 137 || _aiStyle == 138 || _aiStyle == 53 || _aiStyle == 123)
                return StepSentryAI(dt);
            if (_aiStyle == 62)
                return StepAI_062_FlyingShooterMinion(dt);
            return StepAI_026_GroundAirHybridMinion(dt);
        }

        // 17.4.2 Paradigm 1: Ground/Flight Hybrid Minion (AI_026 @ 0x147b258)
        private bool StepAI_026_GroundAirHybridMinion(float dt)
        {
            Vector2 cur = transform.position;
            Vector2 ownerCenter = _player.Center;
            float distToOwner = Vector2.Distance(cur, ownerCenter);

            // Teleport back if > 125 tiles (2000 px)
            if (distToOwner > 125f)
            {
                transform.position = new Vector3(ownerCenter.x, ownerCenter.y + 1f, -0.15f);
                _vel = Vector2.zero;
                Ai0 = 0f;
                return true;
            }

            // Switch to flying return state (ai[0] = 1) if > 32 tiles or stuck behind wall
            if (distToOwner > 32f)
                Ai0 = 1f;
            else if (Ai0 == 1f && distToOwner < 6f && CanHitLine(cur, ownerCenter))
                Ai0 = 0f;

            ApplyMinionAntiOverlapForce(11.25f, 1.0f); // 0.05 px/tick^2 = 11.25 tiles/s^2

            if (Ai0 == 1f)
            {
                _tileCollide = false;
                Vector2 toOwner = (ownerCenter + new Vector2(0f, 1.5f)) - cur;
                _vel = Vector2.MoveTowards(_vel, toOwner.normalized * 36f, 95f * dt);
                return true;
            }

            EnemyEntity target = Minion_FindTargetInRange(35f, requireLineOfSight: true);
            // Queue formation offset behind player using MinionPos (@ 0x147b79c)
            float queueOffsetX = -_player.Facing * (1.8f + MinionPos * 1.35f);
            Vector2 goalPos = target != null ? target.Center : new Vector2(ownerCenter.x + queueOffsetX, ownerCenter.y);

            _tileCollide = false; // Handled manually below so minion never self-destructs on tiles
            float dx = goalPos.x - cur.x;
            float desiredVx = Mathf.Abs(dx) > 0.45f ? Mathf.Sign(dx) * (target != null ? 15f : 11.5f) : 0f;
            _vel.x = Mathf.MoveTowards(_vel.x, desiredVx, 48f * dt);
            _vel.y = Mathf.Max(-32f, _vel.y - 58f * dt);

            int tx = WorldMap.WorldToTileX(cur.x);
            int footTy = WorldMap.WorldToTileY(cur.y - _hitRadius);
            bool grounded = _world != null && _world.InBounds(tx, footTy) &&
                            (TileRules.IsSolid(_world, tx, footTy) || TileRules.IsSolidTop(_world, tx, footTy));

            if (grounded && _vel.y <= 0f)
            {
                _vel.y = 0f;
                int aheadTx = WorldMap.WorldToTileX(cur.x + Mathf.Sign(_vel.x) * (_hitRadius + 0.35f));
                int bodyTy = WorldMap.WorldToTileY(cur.y + 0.2f);
                bool obstacleAhead = Mathf.Abs(_vel.x) > 0.5f && _world.InBounds(aheadTx, bodyTy) && TileRules.IsSolid(_world, aheadTx, bodyTy);
                bool targetHigher = target != null && (target.Center.y - cur.y) > 1.8f;
                if (obstacleAhead || targetHigher || (target != null && Mathf.Abs(dx) < 3.5f))
                    _vel.y = 21.5f; // Jump (-6..-10 px/tick)
            }
            return true;
        }

        // 17.4.3 Paradigm 2: Ranged Flying Shooter Minion (AI_062 @ 0x1595e14)
        private bool StepAI_062_FlyingShooterMinion(float dt)
        {
            _tileCollide = false;
            Vector2 cur = transform.position;
            Vector2 ownerCenter = _player.Center;
            float distToOwner = Vector2.Distance(cur, ownerCenter);

            if (distToOwner > 125f)
            {
                transform.position = new Vector3(ownerCenter.x, ownerCenter.y + 2f, -0.15f);
                _vel = Vector2.zero;
                return true;
            }
            if (distToOwner > 50f) Ai0 = 1f;
            else if (Ai0 == 1f && distToOwner < 10f) Ai0 = 0f;

            ApplyMinionAntiOverlapForce(11.25f, 1.25f); // 0.05 px/tick^2

            if (Ai0 == 1f)
            {
                Vector2 toOwner = (ownerCenter + new Vector2(0f, 2.5f)) - cur;
                _vel = Vector2.MoveTowards(_vel, toOwner.normalized * 56.25f, 120f * dt); // 15 px/tick = 56.25 tiles/s
                return true;
            }

            EnemyEntity target = Minion_FindTargetInRange(50f, requireLineOfSight: true); // 800 px = 50 tiles
            float hoverAngle = (MinionPos * 1.15f) + Time.time * 2.2f;
            Vector2 hoverOffset = new Vector2(Mathf.Cos(hoverAngle) * (2.2f + MinionPos * 0.45f), 2.8f + Mathf.Sin(hoverAngle) * 0.75f);
            Vector2 desiredPos = target != null
                ? target.Center + (cur - target.Center).normalized * 7.5f
                : ownerCenter + hoverOffset;

            Vector2 delta = desiredPos - cur;
            float maxSpd = target != null ? 24f : (distToOwner > 18.75f ? 32f : 16f);
            _vel = Vector2.MoveTowards(_vel, delta.sqrMagnitude > 0.15f ? delta.normalized * maxSpd : Vector2.zero, 55f * dt);

            // Ranged firing cooldown (ai[1])
            if (Ai1 > 0f) Ai1 -= dt * 60f;
            if (target != null && Ai1 <= 0f && Vector2.Distance(cur, target.Center) <= 31.25f) // 500 px = 31.25 tiles
            {
                int shotProjId = GetMinionShotProjId(_projId, out float shotSpd, out float cooldownTicks);
                Ai1 = cooldownTicks;
                Vector2 dir = (target.Center - cur).normalized;
                var shot = _player.SpawnSubProjectile(shotProjId, cur + dir * 0.6f, dir * shotSpd, _damage, _knockBack);
                if (shot != null)
                {
                    shot.IsMinionShot = true;
                    shot.RemainingLifeSec = 5f; // 300 ticks
                }
            }
            return true;
        }

        private static int GetMinionShotProjId(int minionProjId, out float speedTilesPerSec, out float cooldownTicks)
        {
            switch (minionProjId)
            {
                case ProjectileID.Hornet:
                    speedTilesPerSec = 32f; cooldownTicks = 50f; return ProjectileID.HornetStinger;
                case ProjectileID.FlyingImp:
                    speedTilesPerSec = 36f; cooldownTicks = 54f; return ProjectileID.ImpFireball;
                case ProjectileID.Tempest:
                    speedTilesPerSec = 42f; cooldownTicks = 40f; return ProjectileID.MiniSharkron;
                case ProjectileID.UFOMinion:
                    speedTilesPerSec = 52f; cooldownTicks = 32f; return ProjectileID.UFOLaser;
                case ProjectileID.StardustCellMinion:
                    speedTilesPerSec = 48f; cooldownTicks = 36f; return ProjectileID.StardustCellMinionShot;
                case ProjectileID.Retanimini:
                    speedTilesPerSec = 45f; cooldownTicks = 38f; return ProjectileID.MiniRetinaLaser;
                default:
                    speedTilesPerSec = 34f; cooldownTicks = 48f; return ProjectileID.HornetStinger;
            }
        }

        public static ProjectileEntity FindProjectileByUuid(int uuid)
        {
            if (uuid <= 0) return null;
            for (int i = 0; i < ActiveProjectiles.Count; i++)
            {
                var p = ActiveProjectiles[i];
                if (p != null && p.ProjUuid == uuid)
                    return p;
            }
            return null;
        }
    }
}
