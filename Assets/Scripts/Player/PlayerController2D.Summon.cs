using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {
        // 17.1.1 Core Summon & Sentry Fields (dump.cs offsets +0x2f8..+0xd44)
        public int MaxMinions { get; private set; } = 1;
        public int NumMinions { get; private set; }
        public float SlotsMinions { get; private set; }
        public int MaxTurrets { get; private set; } = 1;
        public int MaxTurretsOld { get; private set; } = 1;

        public float SummonDamageBonus { get; private set; }
        public float SummonerWeaponSpeedBonus { get; private set; }
        public float WhipRangeMultiplier { get; private set; } = 1f;
        public bool CoolWhipBuff => HasBuff(BuffID.CoolWhipPlayerBuff);
        public bool CobWhipBuff => HasBuff(BuffID.CobWhipPlayerBuff);
        public bool HasApprenticeSetBonus { get; private set; }

        // 17.2.1 Target lock-on & rest point
        public int MinionAttackTargetEnemyId { get; set; } = -1;
        public Vector2 MinionRestTargetPoint { get; set; }
        public bool HasMinionAttackTargetNPC => MinionAttackTargetEnemyId >= 0 && GetMinionAttackTargetEnemy() != null;

        // 17.2.3 Single-slot Whip Tag state machine (Player +0x748)
        private WhipTagEffectState _tagEffectState;
        public WhipTagEffectState TagEffectState => _tagEffectState ?? (_tagEffectState = new WhipTagEffectState(this));

        private float _tagTickAccum;
        private EnemyManager _cachedEnemyMgr;
        private TerrariaWorldController _cachedWorldCtrl;

        // BuffID.Sets.TimeLeftDoesNotDecrease (+0x28): minion & pet buffs never count down
        private static readonly HashSet<int> PersistentSummonAndPetBuffs = new HashSet<int>
        {
            BuffID.BabySlime, BuffID.HornetMinion, BuffID.ImpMinion, BuffID.Pygmies,
            BuffID.Ravens, BuffID.SpiderMinion, BuffID.TwinEyesMinion, BuffID.PirateMinion,
            BuffID.SharknadoMinion, BuffID.UFOMinion, BuffID.DeadlySphere, BuffID.StardustMinion,
            BuffID.StardustGuardianMinion, BuffID.StardustDragonMinion, BuffID.BatOfLight,
            BuffID.VampireFrog, BuffID.BabyBird, BuffID.StormTiger, BuffID.Smolstar,
            BuffID.EmpressBlade, BuffID.FlinxMinion, BuffID.AbigailMinion,
            BuffID.DeadCellsMushroomBoiMinion, BuffID.PalworldMinionCattiva, BuffID.PalworldMinionFoxsparks,
            BuffID.ShadowOrb, BuffID.CrimsonHeart, BuffID.MagicLantern, BuffID.FairyBlue,
            BuffID.FairyRed, BuffID.FairyGreen, BuffID.Wisp, BuffID.SuspiciousTentacle,
            BuffID.PetBunny, BuffID.BabyPenguin, BuffID.PetTurtle, BuffID.BabyEater,
            BuffID.BabySkeletronHead, BuffID.BabyHornet, BuffID.TikiSpirit, BuffID.PetLizard,
            BuffID.PetParrot, BuffID.BabyTruffle, BuffID.PetSapling, BuffID.BabyDinosaur,
            BuffID.EyeballSpring, BuffID.BabySnowman, BuffID.PetSpider, BuffID.Squashling,
            BuffID.BlackCat, BuffID.CursedSapling, BuffID.Rudolph, BuffID.Puppy,
            BuffID.BabyGrinch, BuffID.ZephyrFish, BuffID.MiniMinotaur, BuffID.BabyFaceMonster,
            BuffID.CompanionCube
        };

        // ProjectileID.Sets.MinionSacrificable (+0x120) & TurretFeature (+0x110)
        private static readonly HashSet<int> MinionProjectileSet = new HashSet<int>
        {
            ProjectileID.BabySlime, ProjectileID.Hornet, ProjectileID.FlyingImp,
            ProjectileID.Pygmy, ProjectileID.Pygmy2, ProjectileID.Pygmy3, ProjectileID.Pygmy4,
            ProjectileID.Raven, ProjectileID.Retanimini, ProjectileID.Spazmamini,
            ProjectileID.VenomSpider, ProjectileID.JumperSpider, ProjectileID.DangerousSpider,
            ProjectileID.OneEyedPirate, ProjectileID.SoulscourgePirate, ProjectileID.PirateCaptain,
            ProjectileID.Tempest, ProjectileID.UFOMinion, ProjectileID.DeadlySphere,
            ProjectileID.StardustCellMinion, ProjectileID.StardustGuardian,
            ProjectileID.StardustDragon1, ProjectileID.StardustDragon2, ProjectileID.StardustDragon3, ProjectileID.StardustDragon4,
            ProjectileID.BatOfLight, ProjectileID.VampireFrog, ProjectileID.BabyBird,
            ProjectileID.StormTigerGem, ProjectileID.StormTigerTier1, ProjectileID.StormTigerTier2, ProjectileID.StormTigerTier3,
            ProjectileID.Smolstar, ProjectileID.EmpressBlade, ProjectileID.FlinxMinion,
            ProjectileID.AbigailMinion, ProjectileID.AbigailCounter,
            ProjectileID.DeadCellsMushroomBoiMinion, ProjectileID.PalworldMinionCattiva, ProjectileID.PalworldMinionFoxsparks
        };

        private static readonly HashSet<int> SentryProjectileSet = new HashSet<int>
        {
            ProjectileID.FrostHydra, ProjectileID.SpiderHiver, ProjectileID.MoonlordTurret,
            ProjectileID.RainbowCrystal, ProjectileID.HoundiusShootius, ProjectileID.DeadCellsBarnacle,
            ProjectileID.DD2FlameBurstTowerT1, ProjectileID.DD2FlameBurstTowerT2, ProjectileID.DD2FlameBurstTowerT3,
            ProjectileID.DD2BallistraTowerT1, ProjectileID.DD2BallistraTowerT2, ProjectileID.DD2BallistraTowerT3,
            ProjectileID.DD2LightningAuraT1, ProjectileID.DD2LightningAuraT2, ProjectileID.DD2LightningAuraT3,
            ProjectileID.DD2ExplosiveTrapT1, ProjectileID.DD2ExplosiveTrapT2, ProjectileID.DD2ExplosiveTrapT3
        };

        public static bool IsMinionProjectile(int projId) => MinionProjectileSet.Contains(projId);
        public static bool IsSentryProjectile(int projId) => SentryProjectileSet.Contains(projId);

        public static bool IsTimeLeftDoesNotDecreaseBuff(int buffType)
        {
            if (buffType <= 0) return false;
            if (buffType == BuffID.Bewitched) return true;
            if (PersistentSummonAndPetBuffs.Contains(buffType)) return true;
            if (GameDataRegistry.IsInitialized)
            {
                var def = GameDataRegistry.Buffs.GetById(buffType);
                if (def != null && (def.vanityPet || def.lightPet)) return true;
            }
            return false;
        }

        public static int GetBuffIdForMinionProj(int projId)
        {
            switch (projId)
            {
                case ProjectileID.BabySlime: return BuffID.BabySlime;
                case ProjectileID.Hornet: return BuffID.HornetMinion;
                case ProjectileID.FlyingImp: return BuffID.ImpMinion;
                case ProjectileID.Pygmy:
                case ProjectileID.Pygmy2:
                case ProjectileID.Pygmy3:
                case ProjectileID.Pygmy4: return BuffID.Pygmies;
                case ProjectileID.Raven: return BuffID.Ravens;
                case ProjectileID.Retanimini:
                case ProjectileID.Spazmamini: return BuffID.TwinEyesMinion;
                case ProjectileID.VenomSpider:
                case ProjectileID.JumperSpider:
                case ProjectileID.DangerousSpider: return BuffID.SpiderMinion;
                case ProjectileID.OneEyedPirate:
                case ProjectileID.SoulscourgePirate:
                case ProjectileID.PirateCaptain: return BuffID.PirateMinion;
                case ProjectileID.Tempest: return BuffID.SharknadoMinion;
                case ProjectileID.UFOMinion: return BuffID.UFOMinion;
                case ProjectileID.DeadlySphere: return BuffID.DeadlySphere;
                case ProjectileID.StardustCellMinion: return BuffID.StardustMinion;
                case ProjectileID.StardustGuardian: return BuffID.StardustGuardianMinion;
                case ProjectileID.StardustDragon1:
                case ProjectileID.StardustDragon2:
                case ProjectileID.StardustDragon3:
                case ProjectileID.StardustDragon4: return BuffID.StardustDragonMinion;
                case ProjectileID.BatOfLight: return BuffID.BatOfLight;
                case ProjectileID.VampireFrog: return BuffID.VampireFrog;
                case ProjectileID.BabyBird: return BuffID.BabyBird;
                case ProjectileID.StormTigerGem:
                case ProjectileID.StormTigerTier1:
                case ProjectileID.StormTigerTier2:
                case ProjectileID.StormTigerTier3: return BuffID.StormTiger;
                case ProjectileID.Smolstar: return BuffID.Smolstar;
                case ProjectileID.EmpressBlade: return BuffID.EmpressBlade;
                case ProjectileID.FlinxMinion: return BuffID.FlinxMinion;
                case ProjectileID.AbigailMinion:
                case ProjectileID.AbigailCounter: return BuffID.AbigailMinion;
                case ProjectileID.DeadCellsMushroomBoiMinion: return BuffID.DeadCellsMushroomBoiMinion;
                case ProjectileID.PalworldMinionCattiva: return BuffID.PalworldMinionCattiva;
                case ProjectileID.PalworldMinionFoxsparks: return BuffID.PalworldMinionFoxsparks;
                default: return 0;
            }
        }

        public static float GetPerEntityMinionSlots(int projId)
        {
            if (projId == ProjectileID.StardustDragon1 || projId == ProjectileID.StardustDragon3 ||
                projId == ProjectileID.StardustDragon4 || projId == ProjectileID.StardustGuardian ||
                projId == ProjectileID.StormTigerGem || projId == ProjectileID.AbigailCounter)
                return 0f;
            if (projId == ProjectileID.Retanimini || projId == ProjectileID.Spazmamini)
                return 0.5f;
            if (projId == ProjectileID.VenomSpider || projId == ProjectileID.JumperSpider || projId == ProjectileID.DangerousSpider)
                return 0.75f;
            return 1.0f;
        }

        public static float GetStaffMinionSlotsRequired(int itemId)
        {
            // Fractional & paired minion staves (Spider Staff = 0.75f, Optic Staff = 0.5f + 0.5f twin pair)
            if (itemId == ItemID.SpiderStaff)
                return 0.75f;
            if (itemId == ItemID.OpticStaff)
                return GetPerEntityMinionSlots(ProjectileID.Retanimini) + GetPerEntityMinionSlots(ProjectileID.Spazmamini);

            if (GameDataRegistry.IsInitialized && GameDataRegistry.Items != null &&
                GameDataRegistry.Items.TryGet(itemId, out var def) && def != null && def.shoot > 0)
            {
                int projId = ResolveSummonProjectileId(def);
                float perProj = GetPerEntityMinionSlots(projId);
                if (perProj > 0f)
                    return perProj;
            }
            return 1.0f;
        }

        public static bool IsMinionSacrificable(int projId)
        {
            if (projId == ProjectileID.StardustGuardian ||
                projId == ProjectileID.StardustDragon1 ||
                projId == ProjectileID.StardustDragon4)
                return false;
            return IsMinionProjectile(projId);
        }

        /// <summary>
        /// 17.1.2 Per-frame reset of NumMinions and SlotsMinions, TagEffectState tick, and target validation.
        /// Called at the start of PlayerController2D.Update.
        /// </summary>
        public void BeginFrameSummonResetAndTick(float dt)
        {
            NumMinions = 0;
            SlotsMinions = 0f;

            _tagTickAccum += dt * 60f;
            int ticks = Mathf.FloorToInt(_tagTickAccum);
            if (ticks > 0)
            {
                _tagTickAccum -= ticks;
                for (int i = 0; i < ticks; i++)
                    TagEffectState.UpdateTick();
            }

            UpdateMinionTarget();
            if (MaxTurrets != MaxTurretsOld)
            {
                UpdateMaxTurrets();
                MaxTurretsOld = MaxTurrets;
            }
        }

        /// <summary>
        /// 17.1.2 Called by each active minion in ProjectileEntity.Update:
        /// Assigns contiguous MinionPos (0, 1, 2...) and checks SlotsMinions + MinionSlots &lt;= MaxMinions.
        /// </summary>
        public bool TryAllocateMinionSlot(ProjectileEntity proj)
        {
            if (proj == null) return false;
            proj.MinionPos = NumMinions;
            if (SlotsMinions + proj.MinionSlots <= MaxMinions + 0.0001f)
            {
                NumMinions++;
                SlotsMinions += proj.MinionSlots;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 17.2.1 Player.UpdateMinionTarget (@ 0x141928c):
        /// Clears MinionRestTargetPoint if > 1000 px (62.5 tiles) and resets MinionAttackTargetEnemyId to -1
        /// if target died or distance > 3000 px (187.5 tiles).
        /// </summary>
        public void UpdateMinionTarget()
        {
            if (MinionRestTargetPoint != Vector2.zero && Vector2.Distance(MinionRestTargetPoint, Center) > 62.5f)
                MinionRestTargetPoint = Vector2.zero;

            if (MinionAttackTargetEnemyId < 0) return;
            EnemyEntity target = GetMinionAttackTargetEnemy();
            if (target == null || !target.IsAlive || Vector2.Distance(target.Center, Center) > 187.5f)
                MinionAttackTargetEnemyId = -1;
        }

        public EnemyEntity GetMinionAttackTargetEnemy()
        {
            if (MinionAttackTargetEnemyId < 0) return null;
            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e != null && e.IsAlive && e.EntityId == MinionAttackTargetEnemyId)
                    return e;
            }
            return null;
        }

        /// <summary>
        /// 17.2.1 Player.MinionNPCTargetAim (@ 0x1402a00):
        /// Selects alive enemy closest to mouseWorldPos (no max cursor radius cap).
        /// Toggles off (-1) if same target is clicked and doNotDisableIfTheSame == false.
        /// </summary>
        public bool MinionNPCTargetAim(Vector2 mouseWorldPos, bool doNotDisableIfTheSame = false)
        {
            int bestId = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e == null || !e.IsAlive) continue;
                float d = Vector2.Distance(e.Center, mouseWorldPos);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestId = e.EntityId;
                }
            }

            if (bestId < 0) return false;
            if (MinionAttackTargetEnemyId == bestId && !doNotDisableIfTheSame)
                MinionAttackTargetEnemyId = -1;
            else
                MinionAttackTargetEnemyId = bestId;
            SoundManager.PlayMenuTick();
            return true;
        }

        /// <summary>
        /// 17.1.3 Player.FreeUpPetsAndMinions (@ 0x13decbc):
        /// Frees minion slots in ascending MinionSlots order before spawning a new minion.
        /// </summary>
        public void FreeUpPetsAndMinions(ItemDefinition sItem)
        {
            if (sItem == null || sItem.shoot <= 0) return;
            int shootProj = ResolveSummonProjectileId(sItem);

            // 1. Palworld Cattiva (1093) special case
            if (shootProj == ProjectileID.PalworldMinionCattiva)
                DestroyOwnedProjectilesOfType(shootProj);

            // 2. Non-sacrificable single-instance replacement
            if (!IsMinionSacrificable(shootProj) && shootProj != ProjectileID.StardustDragon1)
            {
                DestroyOwnedProjectilesOfType(shootProj);
                return;
            }

            // 3. Sacrificable minion slot eviction sorted by MinionSlots ascending
            var ownedMinions = new List<ProjectileEntity>();
            float totalSlots = 0f;
            ProjectileEntity dragonTailPrev = null;
            for (int i = 0; i < ProjectileEntity.ActiveProjectiles.Count; i++)
            {
                var p = ProjectileEntity.ActiveProjectiles[i];
                if (p == null || p.IsMinionKilled || p.Owner != this || !p.IsMinion) continue;
                totalSlots += p.MinionSlots;
                if (p.ProjId == ProjectileID.StardustGuardian ||
                    p.ProjId == ProjectileID.StardustDragon1 ||
                    p.ProjId == ProjectileID.StardustDragon4)
                    continue;
                if (p.ProjId == ProjectileID.StardustDragon3)
                    dragonTailPrev = p;
                ownedMinions.Add(p);
            }

            ownedMinions.Sort((a, b) =>
            {
                int cmp = a.MinionSlots.CompareTo(b.MinionSlots);
                return cmp != 0 ? cmp : a.ProjUuid.CompareTo(b.ProjUuid);
            });
            if (dragonTailPrev != null && ownedMinions.Remove(dragonTailPrev))
                ownedMinions.Add(dragonTailPrev);

            float neededSlots = GetStaffMinionSlotsRequired(sItem.id);
            float freedSlots = 0f;
            for (int i = 0; i < ownedMinions.Count; i++)
            {
                if (totalSlots - freedSlots <= MaxMinions - neededSlots + 0.0001f)
                    break;
                var victim = ownedMinions[i];
                if (victim == null || victim.IsMinionKilled) continue;
                freedSlots += victim.MinionSlots;
                // Twin Eyes (387 / 388) paired 0.5 + 0.5 sacrifice
                if (victim.ProjId == ProjectileID.Retanimini || victim.ProjId == ProjectileID.Spazmamini)
                {
                    int pairType = victim.ProjId == ProjectileID.Retanimini ? ProjectileID.Spazmamini : ProjectileID.Retanimini;
                    for (int j = i + 1; j < ownedMinions.Count; j++)
                    {
                        if (ownedMinions[j] != null && !ownedMinions[j].IsMinionKilled && ownedMinions[j].ProjId == pairType)
                        {
                            freedSlots += ownedMinions[j].MinionSlots;
                            ownedMinions[j].KillMinionWithChainStitch();
                            ownedMinions[j] = null;
                            break;
                        }
                    }
                }
                victim.KillMinionWithChainStitch();
            }
        }

        /// <summary>
        /// 17.1.4 Player.UpdateMaxTurrets (@ 0x1405f18):
        /// Strictly evicts oldest sentry (smallest RemainingLifeSec) in FIFO order when count &gt; MaxTurrets.
        /// </summary>
        public void UpdateMaxTurrets()
        {
            var sentries = new List<ProjectileEntity>();
            for (int i = 0; i < ProjectileEntity.ActiveProjectiles.Count; i++)
            {
                var p = ProjectileEntity.ActiveProjectiles[i];
                if (p != null && p.Owner == this && p.WipableTurret)
                    sentries.Add(p);
            }

            int safety = 0;
            while (sentries.Count > MaxTurrets && safety++ < 999)
            {
                int oldestIdx = 0;
                float minLife = sentries[0].RemainingLifeSec;
                for (int i = 1; i < sentries.Count; i++)
                {
                    if (sentries[i].RemainingLifeSec < minLife)
                    {
                        minLife = sentries[i].RemainingLifeSec;
                        oldestIdx = i;
                    }
                }
                var oldest = sentries[oldestIdx];
                sentries.RemoveAt(oldestIdx);
                if (oldest != null)
                {
                    oldest.gameObject.SetActive(false);
                    Destroy(oldest.gameObject);
                }
            }
        }

        /// <summary>
        /// 17.1.4 Player.ItemCheck_TurretAltFeatureUse (@ 0x13e9088): right-click dismisses all active sentries.
        /// </summary>
        public int DismissAllSentries()
        {
            int killed = 0;
            for (int i = ProjectileEntity.ActiveProjectiles.Count - 1; i >= 0; i--)
            {
                var p = ProjectileEntity.ActiveProjectiles[i];
                if (p != null && p.Owner == this && p.IsSentry)
                {
                    p.gameObject.SetActive(false);
                    Destroy(p.gameObject);
                    killed++;
                }
            }
            return killed;
        }

        /// <summary>
        /// 17.4.5 Player.FindSentryRestingSpot (@ 0x1403ffc) &amp; PickSentryLandingSpot (@ 0x14014a0):
        /// Scans downward from cursor tile with 3-tile width (tx-1, tx, tx+1) to snap sentry onto solid ground.
        /// </summary>
        public Vector2 FindSentryRestingSpot(Vector2 mouseWorldPos, int itemId)
        {
            if (_world == null) return mouseWorldPos;
            // Floating sentries (Lunar Portal 3569, Rainbow Crystal 3571, Barnacle 5463) spawn directly at cursor
            if (itemId == ItemID.MoonlordTurretStaff || itemId == ItemID.RainbowCrystalStaff || itemId == 5463)
                return mouseWorldPos;

            int tx = Mathf.Clamp(WorldMap.WorldToTileX(mouseWorldPos.x), 2, _world.Width - 3);
            int startTy = Mathf.Clamp(WorldMap.WorldToTileY(mouseWorldPos.y), 2, _world.Height - 11);
            float worldX = WorldMap.TileToWorldX(tx);

            for (int ty = startTy; ty < _world.Height - 10; ty++)
            {
                bool solidRow = TileRules.IsSolid(_world, tx - 1, ty) ||
                                TileRules.IsSolid(_world, tx, ty) ||
                                TileRules.IsSolid(_world, tx + 1, ty) ||
                                TileRules.IsSolidTop(_world, tx, ty);
                if (solidRow)
                {
                    // Place resting on top of tile ty (pushYUp = 27px = 1.6875 tiles from tile bottom)
                    return new Vector2(worldX, -ty + 0.65f);
                }
            }
            return mouseWorldPos;
        }

        public static int ResolveSummonProjectileId(ItemDefinition def)
        {
            if (def == null) return 0;
            switch (def.id)
            {
                case ItemID.QueenSpiderStaff: return ProjectileID.SpiderHiver;
                case 3818: return ProjectileID.DD2FlameBurstTowerT1;
                case 3819: return ProjectileID.DD2FlameBurstTowerT2;
                case 3820: return ProjectileID.DD2FlameBurstTowerT3;
                case 3824: return ProjectileID.DD2BallistraTowerT1;
                case 3825: return ProjectileID.DD2BallistraTowerT2;
                case 3826: return ProjectileID.DD2BallistraTowerT3;
                case 3829: return ProjectileID.DD2LightningAuraT1;
                case 3830: return ProjectileID.DD2LightningAuraT2;
                case 3831: return ProjectileID.DD2LightningAuraT3;
                case 3832: return ProjectileID.DD2ExplosiveTrapT1;
                case 3833: return ProjectileID.DD2ExplosiveTrapT2;
                case 3834: return ProjectileID.DD2ExplosiveTrapT3;
                default: return def.shoot;
            }
        }

        /// <summary>
        /// 17.1.3 Player.SpawnMinionOnCursor (@ 0x1401a58) &amp; Stardust Dragon chain growth (@ 0x15371b0).
        /// </summary>
        public ProjectileEntity SpawnMinionOnCursor(ItemDefinition sItem, Vector2 cursorWorldPos, int baseDamage, float knockBack, EnemyManager enemyMgr = null)
        {
            if (sItem == null) return null;
            if (enemyMgr != null) _cachedEnemyMgr = enemyMgr;
            int projId = ResolveSummonProjectileId(sItem);
            int buffId = sItem.buffType > 0 ? sItem.buffType : GetBuffIdForMinionProj(projId);
            if (buffId > 0)
                AddBuff(buffId, 3600f);

            // Stardust Dragon (625..628): if already summoned, insert a new body pair before tail & bump scale +0.01f
            if (projId == ProjectileID.StardustDragon1)
                return SpawnOrGrowStardustDragon(cursorWorldPos, baseDamage, knockBack, buffId, sItem.id);

            // Optic Staff (2535): spawns both Retanimini (387) & Spazmamini (388) at 0.5 slots each
            if (sItem.id == ItemID.OpticStaff || projId == ProjectileID.Retanimini)
            {
                var r = SpawnRawSummonProjectile(ProjectileID.Retanimini, cursorWorldPos + new Vector2(-0.6f, 0.5f), baseDamage, knockBack, buffId, sItem.id);
                var s = SpawnRawSummonProjectile(ProjectileID.Spazmamini, cursorWorldPos + new Vector2(0.6f, -0.5f), baseDamage, knockBack, buffId, sItem.id);
                if (r != null) r.MinionSlots = 0.5f;
                if (s != null) s.MinionSlots = 0.5f;
                return r;
            }

            return SpawnRawSummonProjectile(projId, cursorWorldPos, baseDamage, knockBack, buffId, sItem.id);
        }

        private ProjectileEntity SpawnOrGrowStardustDragon(Vector2 pos, int baseDamage, float kb, int buffId, int itemId)
        {
            ProjectileEntity head = null;
            ProjectileEntity tail = null;
            for (int i = 0; i < ProjectileEntity.ActiveProjectiles.Count; i++)
            {
                var p = ProjectileEntity.ActiveProjectiles[i];
                if (p == null || p.Owner != this) continue;
                if (p.ProjId == ProjectileID.StardustDragon1) head = p;
                else if (p.ProjId == ProjectileID.StardustDragon4) tail = p;
            }

            if (head == null || tail == null)
            {
                DestroyOwnedProjectilesOfType(ProjectileID.StardustDragon1);
                DestroyOwnedProjectilesOfType(ProjectileID.StardustDragon2);
                DestroyOwnedProjectilesOfType(ProjectileID.StardustDragon3);
                DestroyOwnedProjectilesOfType(ProjectileID.StardustDragon4);

                head = SpawnRawSummonProjectile(ProjectileID.StardustDragon1, pos, baseDamage, kb, buffId, itemId);
                var b1 = SpawnRawSummonProjectile(ProjectileID.StardustDragon2, pos, baseDamage, kb, buffId, itemId);
                var b2 = SpawnRawSummonProjectile(ProjectileID.StardustDragon3, pos, baseDamage, kb, buffId, itemId);
                tail = SpawnRawSummonProjectile(ProjectileID.StardustDragon4, pos, baseDamage, kb, buffId, itemId);

                head.MinionSlots = 0f;
                b1.MinionSlots = 1f; b1.Ai0 = head.ProjUuid;
                b2.MinionSlots = 0f; b2.Ai0 = b1.ProjUuid;
                tail.MinionSlots = 0f; tail.Ai0 = b2.ProjUuid;
                return head;
            }

            // Grow existing dragon: insert body pair (626 -> 627) right before tail and bump scale +0.01f (@ 0x15371b0)
            int prevBeforeTailUuid = Mathf.RoundToInt(tail.Ai0);
            var nb1 = SpawnRawSummonProjectile(ProjectileID.StardustDragon2, tail.Center, baseDamage, kb, buffId, itemId);
            var nb2 = SpawnRawSummonProjectile(ProjectileID.StardustDragon3, tail.Center, baseDamage, kb, buffId, itemId);
            nb1.MinionSlots = 1f; nb1.Ai0 = prevBeforeTailUuid;
            nb2.MinionSlots = 0f; nb2.Ai0 = nb1.ProjUuid;
            tail.Ai0 = nb2.ProjUuid;

            head.ScaleMultiplier = Mathf.Min(1.5f, head.ScaleMultiplier + 0.01f);
            head.transform.localScale = Vector3.one * head.ScaleMultiplier;
            return head;
        }

        private ProjectileEntity SpawnRawSummonProjectile(int projId, Vector2 pos, int baseDamage, float kb, int buffId, int itemId)
        {
            var go = new GameObject($"SummonProj_{projId}");
            var proj = go.AddComponent<ProjectileEntity>();
            Sprite sp = _cachedEnemyMgr != null ? _cachedEnemyMgr.GetProjectileSprite(projId) : null;
            int dynDmg = Mathf.Max(1, (int)(baseDamage * GetSummonDamageMultiplier() + 5e-6f));
            proj.SourceItemId = itemId;
            proj.AssociatedBuffId = buffId;
            proj.InitializeFromDef(projId, _world, null, this, sp, pos, Vector2.zero, dynDmg, kb, 0, 0, forceFriendly: true);
            proj.OriginalDamage = baseDamage;
            return proj;
        }

        public ProjectileEntity SpawnSubProjectile(int projId, Vector2 pos, Vector2 vel, int damage, float kb)
        {
            if (_world == null) return null;
            if (_cachedWorldCtrl == null) _cachedWorldCtrl = FindAnyObjectByType<TerrariaWorldController>();
            var go = new GameObject($"SubProj_{projId}");
            var proj = go.AddComponent<ProjectileEntity>();
            Sprite[] frames = _cachedEnemyMgr != null ? _cachedEnemyMgr.GetProjectileFrames(projId) : null;
            Sprite sp = (frames != null && frames.Length > 0) ? frames[0] : (_cachedEnemyMgr != null ? _cachedEnemyMgr.GetProjectileSprite(projId) : null);
            proj.SetSpriteFrames(frames);
            proj.InitializeFromDef(projId, _world, _cachedWorldCtrl, this, sp, pos, vel, damage, kb, 0, 0, forceFriendly: true);
            return proj;
        }

        public int CountOwnedProjectiles(int projId)
        {
            int count = 0;
            for (int i = 0; i < ProjectileEntity.ActiveProjectiles.Count; i++)
            {
                var p = ProjectileEntity.ActiveProjectiles[i];
                if (p != null && p.Owner == this && p.ProjId == projId)
                    count++;
            }
            return count;
        }

        public void DestroyOwnedProjectilesOfType(int projId)
        {
            for (int i = ProjectileEntity.ActiveProjectiles.Count - 1; i >= 0; i--)
            {
                var p = ProjectileEntity.ActiveProjectiles[i];
                if (p != null && p.Owner == this && p.ProjId == projId)
                {
                    p.KillMinionWithChainStitch();
                }
            }
        }

        public void DestroyMinionsForBuff(int buffType)
        {
            if (buffType <= 0) return;
            for (int i = ProjectileEntity.ActiveProjectiles.Count - 1; i >= 0; i--)
            {
                var p = ProjectileEntity.ActiveProjectiles[i];
                if (p != null && p.Owner == this && p.IsMinion && p.AssociatedBuffId == buffType)
                {
                    p.KillMinionWithChainStitch();
                }
            }
        }
    }
}
