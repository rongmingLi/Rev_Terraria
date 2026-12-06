using System;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.Fishing;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.UI;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class ProjectileEntity
    {
        // Vanilla AI_061_FishingBobber constants (1 tile = 16 px, 60 Hz tick rate)
        private const float BobberAutoReelDistTiles = 56.25f; // 900 px
        private const float BobberKillDistTiles = 187.5f;     // 3000 px
        private const float BobberCheckThreshold = 660f;
        private const float VanillaTicksPerSec = 60f;

        private bool _isBobber;
        private int _poleItemType;
        private EnemyManager _bobberEnemyMgr;

        // Vanilla Projectile.ai[0..1] & localAI[0..2]
        private float _bobberAi0;      // 0: cast/float/bite, 1: reel in, 2: snap/enemy spawn first tick -> 3: reel empty
        private float _bobberAi1;      // 0: waiting, <0: bite window countdown, >0: caught ItemID in flight
        private float _bobberLocalAi0; // reel acceleration timer (0..100)
        private float _bobberLocalAi1; // waiting: bite accumulator (0..660); biting: rolled item (>0) or -npcId (<0)
        private float _bobberLocalAi2; // waiting/biting: baitItemType used; shimmer: first-sound flag

        private float _bobberTickAccum;
        private bool _bobberWet;
        private bool _bobberLavaWet;
        private bool _bobberHoneyWet;
        private bool _bobberShimmerWet;
        private bool _bobberSplashPlayedOnReel;
        private LineRenderer _fishingLineRenderer;
        private GameObject _sonarPopupGo;
        private TextMesh _sonarPopupMesh;
        private float _sonarPopupTimer;

        private static readonly System.Random BobberRng = new System.Random();

        public float BobberAi0 => _bobberAi0;
        public float BobberAi1 => _bobberAi1;
        public float BobberLocalAi1 => _bobberLocalAi1;
        public float BobberLocalAi2 => _bobberLocalAi2;
        public EnemyManager BobberEnemyMgr => _bobberEnemyMgr;

        /// <summary>
        /// Returns true if a projectile is a fishing bobber (`aiStyle == 61` or vanilla bobber ProjectileIDs).
        /// </summary>
        public static bool IsFishingBobber(int projId, int aiStyle)
        {
            if (aiStyle == 61) return true;
            return (projId >= 360 && projId <= 366) ||
                   projId == 381 || projId == 382 ||
                   projId == 760 || projId == 775 ||
                   (projId >= 986 && projId <= 993);
        }

        public bool IsPlayerFishingBobber(PlayerController2D owner) =>
            _isBobber && owner != null && _player == owner;

        public void InitializeFishingBobber(
            int projId,
            int poleItemType,
            WorldMap world,
            TerrariaWorldController worldCtrl,
            PlayerController2D player,
            EnemyManager enemyMgr,
            Sprite sprite,
            Vector2 startPos,
            Vector2 velocity)
        {
            InitializeFromDef(
                projId,
                world,
                worldCtrl,
                player,
                sprite,
                startPos,
                velocity,
                damage: 0,
                knockBack: 0f,
                critChance: 0,
                dropItemId: 0,
                forceFriendly: false,
                forceHostile: false);

            _isBobber = true;
            _aiStyle = 61;
            _poleItemType = poleItemType;
            _bobberEnemyMgr = enemyMgr;
            _friendly = false;
            _hostile = false;
            _penetrate = -1;
            _tileCollide = false;
            _usesGravity = false;
            _extraUpdates = 0;
            _life = 3600f;
            _maxLife = 3600f;

            _bobberAi0 = 0f;
            _bobberAi1 = 0f;
            _bobberLocalAi0 = 0f;
            _bobberLocalAi1 = 0f;
            _bobberLocalAi2 = 0f;
            _bobberTickAccum = 0f;
            _bobberWet = false;
            _bobberLavaWet = false;
            _bobberHoneyWet = false;
            _bobberShimmerWet = false;
            _bobberSplashPlayedOnReel = false;

            EnsureFishingLineRenderer();
        }

        public void BeginBobberRetract()
        {
            if (_bobberAi0 == 0f)
            {
                _bobberAi0 = 1f;
                if (_bobberWet && _vel.y > -6.25f)
                    _vel.y = 6.25f; // -10 px/tick upward in Unity +Y
            }
        }

        public void TriggerBobberSnapOrEnemyExit()
        {
            _bobberAi0 = 2f;
            _bobberAi1 = 0f;
            _bobberLocalAi1 = 0f;
            ClearSonarPopup();
        }

        public void AttachCaughtItemForDelivery(int itemId)
        {
            _bobberAi1 = itemId;
            _bobberLocalAi1 = 0f;
            ClearSonarPopup();
        }

        /// <summary>
        /// 1:1 Vanilla `Projectile.AI_061_FishingBobber` (RVA 0x156F0E4) full state machine:
        /// - Distance &gt; 900 px (56.25 tiles) auto-reel;
        /// - Shimmer (`LiquidType == 3`) applies `BuffID.Shimmer` to player and immediately snaps line &amp; destroys bobber;
        /// - Liquid surface buoyancy damping &amp; splash dust particles;
        /// - `localAI[1]` 60 Hz accumulation `I(Next(300)&lt;L)*Next(1,3) + L/30 + Next(1,3) + 60*I(Next(60)==0)` -&gt; `FishingCheck` at &gt; 660;
        /// - Lava empty-roll refund (`+240` for 2 lava gear sources, `+480` for 3 sources);
        /// - Sonar Potion `PopupText` preview (colored by item rarity), bobber sink/jerk window, timeout reset, and catch delivery on player contact.
        /// </summary>
        private bool StepFishingBobberSimulation(float dt)
        {
            if (!_isBobber && !IsFishingBobber(_projId, _aiStyle))
                return false;

            _isBobber = true;
            _life = 60f; // Keep alive while valid
            TickSonarPopup(dt);

            if (!ValidateBobberKeepAlive())
            {
                KillFishingBobber(deliverCatch: false);
                return false;
            }

            Vector2 cur = transform.position;
            float distToPlayer = Vector2.Distance(cur, _player.Center);

            // Distance > 3000 px (187.5 tiles) emergency kill, or > 900 px (56.25 tiles) auto-reel
            if (distToPlayer > BobberKillDistTiles)
            {
                KillFishingBobber(deliverCatch: false);
                return false;
            }
            if (_bobberAi0 < 1f && distToPlayer > BobberAutoReelDistTiles)
            {
                _bobberAi0 = 1f;
            }

            // State ai[0] >= 1: Reeling back to player
            if (_bobberAi0 >= 1f)
            {
                if (Mathf.Approximately(_bobberAi0, 2f))
                {
                    _bobberAi0 = 3f;
                    SoundManager.PlayUseSound(17); // SoundID.Item17 line snap / enemy emerge
                    DoBobberSplash(cur);
                }

                if (!_bobberSplashPlayedOnReel && _bobberWet)
                {
                    _bobberSplashPlayedOnReel = true;
                    DoBobberSplash(cur);
                }

                _tileCollide = false;
                _bobberTickAccum += dt * VanillaTicksPerSec;
                while (_bobberTickAccum >= 1f)
                {
                    _bobberTickAccum -= 1f;
                    if (_bobberLocalAi0 < 100f)
                        _bobberLocalAi0 += 1f;
                }

                Vector2 toPlayer = _player.Center - cur;
                float dist = toPlayer.magnitude;
                float minPullPx = 11f + _bobberLocalAi0 * 0.12f;
                float pullSpeedTiles = Mathf.Max(minPullPx, dist * 16f / 10f) * 3.75f; // px/tick -> tiles/sec
                if (dist > 0.01f)
                    _vel = Vector2.Lerp(_vel, (toPlayer / dist) * pullSpeedTiles, Mathf.Clamp01(dt * 14f));

                cur += _vel * dt;
                transform.position = new Vector3(cur.x, cur.y, -0.15f);
                UpdateRotation();
                UpdateFishingLineVisual();

                // Hitbox contact with player -> deliver catch & destroy bobber
                if (Mathf.Abs(cur.x - _player.Center.x) <= PlayerController2D.HalfWidth + 0.65f &&
                    Mathf.Abs(cur.y - _player.Center.y) <= PlayerController2D.Height * 0.5f + 0.65f)
                {
                    KillFishingBobber(deliverCatch: true);
                    return false;
                }
                return true;
            }

            // State ai[0] == 0: Cast flight / Liquid surface float / Bite window
            transform.rotation = Quaternion.identity;
            SampleBobberLiquid(cur, out bool nowWet, out bool nowLava, out bool nowHoney, out bool nowShimmer, out float waterSurfaceY);

            // Shimmer (`LiquidType == 3`): apply BuffID.Shimmer to player and immediately snap line & destroy
            if (nowWet && nowShimmer)
            {
                _player.AddBuff(BuffID.Shimmer, 1.0f);
                SoundManager.PlaySplash(true);
                DustManager.SpawnColorBurst(_player.Center, new Color(0.86f, 0.62f, 1.0f, 1f), 14, 6f);
                DoBobberSplash(cur);
                KillFishingBobber(deliverCatch: false);
                return false;
            }

            if (nowWet && !_bobberWet)
                DoBobberSplash(cur);

            _bobberWet = nowWet;
            _bobberLavaWet = nowLava;
            _bobberHoneyWet = nowHoney;
            _bobberShimmerWet = nowShimmer;

            _bobberTickAccum += dt * VanillaTicksPerSec;
            while (_bobberTickAccum >= 1f)
            {
                _bobberTickAccum -= 1f;
                StepBobberFixedTick(ref cur, waterSurfaceY);
            }

            transform.position = new Vector3(cur.x, cur.y, -0.15f);
            UpdateFishingLineVisual();
            return true;
        }

        private void StepBobberFixedTick(ref Vector2 cur, float waterSurfaceY)
        {
            //Convert velocity between Unity tiles/sec and vanilla px/tick (1 px/tick = 3.75 tiles/sec, +Y is up)
            float vxPx = _vel.x / 3.75f;
            float vyPxDown = -_vel.y / 3.75f; // Vanilla +Y is down

            if (_bobberWet)
            {
                vxPx *= 0.9f;
                if (vyPxDown > 0f)
                    vyPxDown *= 0.5f;

                float bobberCenterTileY = -cur.y;
                float surfaceTileY = -waterSurfaceY;
                if (bobberCenterTileY > surfaceTileY)
                {
                    vyPxDown = Mathf.Max(vyPxDown - 0.1f, -8f);
                    if (bobberCenterTileY + vyPxDown / 16f <= surfaceTileY)
                        vyPxDown = 0f;
                }
                else
                {
                    cur.y = waterSurfaceY;
                    vyPxDown = 0f;
                }
            }
            else
            {
                if (Mathf.Approximately(vyPxDown, 0f))
                    vxPx *= 0.95f;
                vxPx *= 0.98f;
                vyPxDown = Mathf.Min(vyPxDown + 0.2f, 15.9f);
            }

            // Swept tile collision while in air/water
            Vector2 stepTiles = new Vector2(vxPx / 16f, -vyPxDown / 16f);
            Vector2 nextPos = cur + stepTiles;
            int tx = WorldMap.WorldToTileX(nextPos.x);
            int ty = WorldMap.WorldToTileY(nextPos.y);
            if (_world != null && _world.InBounds(tx, ty))
            {
                int curTx = WorldMap.WorldToTileX(cur.x);
                int curTy = WorldMap.WorldToTileY(cur.y);
                if (curTx != tx && TileRules.IsSolid(_world, tx, curTy))
                {
                    vxPx = -vxPx * 0.4f;
                    nextPos.x = cur.x;
                }
                if (curTy != ty && TileRules.IsSolid(_world, curTx, ty))
                {
                    vyPxDown = 0f;
                    vxPx *= 0.85f;
                    nextPos.y = cur.y;
                }
            }
            cur = nextPos;
            _vel = new Vector2(vxPx * 3.75f, -vyPxDown * 3.75f);

            // Check stationary floating condition: wet && vyPxDown in [-0.01, +0.01]
            bool stationaryOnSurface = _bobberWet && Mathf.Abs(vyPxDown) <= 0.01f;

            if (_bobberAi1 == 0f)
            {
                // Waiting for bite: accumulate localAI[1] at 60 Hz
                if (stationaryOnSurface && _player != null)
                {
                    int L = _player.GetFishingConditions().FinalFishingLevel;
                    if (L == 0 && HasTruffleWormBait())
                        L = 90; // Allow Truffle Worm (FinalFishingLevel == 0) to progress to FishingCheck

                    int delta = 0;
                    if (BobberRng.Next(300) < L)
                        delta += BobberRng.Next(1, 3);
                    delta += L / 30;
                    delta += BobberRng.Next(1, 3);
                    if (BobberRng.Next(60) == 0)
                        delta += 60;

                    _bobberLocalAi1 += delta;
                    if (_bobberLocalAi1 > BobberCheckThreshold)
                    {
                        _bobberLocalAi1 = 0f;
                        FishingCheck(cur);
                    }
                }
            }
            else if (_bobberAi1 < 0f)
            {
                // Active bite window: bobber sinks & jerks, countdown increments by Next(1, 5) per tick
                if (Mathf.Abs(vyPxDown) <= 0.01f)
                {
                    float jerkDownPx = BobberRng.Next(100, 500) * 0.015f;
                    float jerkSidePx = BobberRng.Next(-100, 101) * 0.015f;
                    _vel = new Vector2(jerkSidePx * 3.75f, -jerkDownPx * 3.75f);
                    cur.y -= 0.18f;
                    DoBobberSplash(cur, count: 8);
                }

                _bobberAi1 += BobberRng.Next(1, 5);
                if (_bobberAi1 >= 0f)
                {
                    // Bite window timed out without player pulling: reset
                    _bobberAi1 = 0f;
                    _bobberLocalAi1 = 0f;
                    _bobberLocalAi2 = 0f;
                    ClearSonarPopup();
                }
            }
        }

        /// <summary>
        /// 1:1 Vanilla `Projectile.FishingCheck` (RVA 0x1514264) &amp; `TryBuildFishingContext` (RVA 0x1514360).
        /// </summary>
        private void FishingCheck(Vector2 bobberPos)
        {
            if (_world == null || _player == null) return;

            // Submerged anti-exploit check: if player is wet and bobber is above player center, abort
            if (_player.IsWet && bobberPos.y > _player.Center.y + 0.25f)
                return;

            int btx = WorldMap.WorldToTileX(bobberPos.x);
            int bty = WorldMap.WorldToTileY(bobberPos.y);
            if (!_world.InBounds(btx, bty)) return;

            // Find liquid surface row at bobber X
            if (_world.Liquid[_world.Index(btx, bty)] == 0 && bty + 1 < _world.Height && _world.Liquid[_world.Index(btx, bty + 1)] > 0)
                bty++;
            while (bty > 10 && _world.Liquid[_world.Index(btx, bty - 1)] > 0 && !TileRules.IsSolid(_world, btx, bty - 1))
                bty--;

            var fisher = new FishingAttempt
            {
                playerFishingConditions = _player.GetFishingConditions(),
                X = btx,
                Y = bty,
                bobberType = _projId
            };

            var pond = FishingSystem.ScanFishingPond(_world, btx, bty);
            if (pond.NotEnoughWater || pond.Shimmer)
                return;

            fisher.inLava = pond.Lava;
            fisher.inHoney = pond.Honey;
            fisher.waterTilesCount = pond.NumWaters;
            fisher.waterNeededToFish = pond.WaterNeededToFish;
            fisher.waterQuality = pond.WaterQuality;
            fisher.atmo = pond.Atmo;
            fisher.chumsInWater = Mathf.Max(pond.ChumCount, _player.ChumBucketsInWater);

            // Truffle Worm (2673) Ocean Duke Fishron branch short-circuits normal fishingLevel check
            if (fisher.playerFishingConditions.BaitItemType == 2673)
            {
                FishingSystem.RollEnemySpawns(ref fisher, _world, fisher.playerFishingConditions.PoleItemType, BobberRng);
                if (fisher.rolledEnemySpawn == NPCID.DukeFishron)
                {
                    _bobberAi1 = BobberRng.Next(-180, -60) - 100;
                    _bobberLocalAi1 = -NPCID.DukeFishron;
                    _bobberLocalAi2 = 2673f;
                    if (_player.SonarPotion)
                        ShowSonarPopup("猪龙鱼公爵", new Color(0.71f, 0.16f, 1.0f, 1f), bobberPos);
                    DoBobberSplash(bobberPos);
                }
                return;
            }

            fisher.fishingLevel = fisher.playerFishingConditions.FinalFishingLevel;
            if (fisher.fishingLevel == 0)
                return;

            bool poleCanLava = FishingSystem.CanPoleFishInLava(fisher.playerFishingConditions.PoleItemType);
            bool baitIsLava = FishingSystem.IsLavaBait(fisher.playerFishingConditions.BaitItemType);
            bool accCanLava = _player.AccLavaFishing;
            fisher.CanFishInLava = poleCanLava || baitIsLava || accCanLava;
            if (fisher.inLava && !fisher.CanFishInLava)
                return;

            // Chum Bucket bonus (+11 / +17 / +20)
            if (fisher.chumsInWater == 1) fisher.fishingLevel += 11;
            else if (fisher.chumsInWater == 2) fisher.fishingLevel += 17;
            else if (fisher.chumsInWater >= 3) fisher.fishingLevel += 20;

            // Pond area penalty
            if (fisher.waterQuality < 1.0f)
                fisher.fishingLevel = (int)(fisher.fishingLevel * fisher.waterQuality);

            // Player luck multiplier
            float u = (float)BobberRng.NextDouble();
            if (_player.Luck > 0f && u < _player.Luck)
                fisher.fishingLevel = (int)(fisher.fishingLevel * (1.1f + 0.3f * (float)BobberRng.NextDouble()));
            else if (_player.Luck < 0f && u < -_player.Luck)
                fisher.fishingLevel = (int)(fisher.fishingLevel * (0.9f - 0.3f * (float)BobberRng.NextDouble()));

            if (fisher.fishingLevel <= 0)
                return;

            fisher.heightLevel = FishingSystem.ComputeDepthHeightLevel(_world, bty, FishingSystem.SharedContext.RemixWorld, BobberRng);

            // Secondary bite gate: Next(100) <= (fishingLevel + 75) / 2
            int catchChance = (fisher.fishingLevel + 75) / 2;
            if (BobberRng.Next(100) > catchChance)
                return;

            ProbeForQuestFish(ref fisher);
            FishingSystem.RollDropLevels(ref fisher, _player.CratePotion, BobberRng);
            FishingSystem.PrepareFishingContext(FishingSystem.SharedContext, _world, _player, ref fisher);
            FishingSystem.RollEnemySpawns(ref fisher, _world, fisher.playerFishingConditions.PoleItemType, BobberRng);

            FishingSystem.SharedContext.Fisher = fisher;
            if (fisher.rolledEnemySpawn <= 0)
                fisher.rolledItemDrop = FishDropDatabase.TryGetItemDropType(FishingSystem.SharedContext);

            SetFishingCheckResults(ref fisher, poleCanLava, baitIsLava, accCanLava, bobberPos);
        }

        private void ProbeForQuestFish(ref FishingAttempt fisher)
        {
            int qFish = FishingSystem.CurrentAnglerQuestFish;
            if (qFish <= 0 || FishingSystem.AnglerQuestFinished)
            {
                fisher.questFish = -1;
                return;
            }
            fisher.questFish = qFish;
        }

        /// <summary>
        /// 1:1 Vanilla `Projectile.SetFishingCheckResults` (RVA 0x1514FB4):
        /// Applies lava empty-roll refund (`+240` for 2 lava gear sources, `+480` for 3 sources),
        /// initializes bite countdown `ai[1]`, and spawns Sonar Potion `PopupText` preview.
        /// </summary>
        private void SetFishingCheckResults(
            ref FishingAttempt fisher,
            bool poleCanLava,
            bool baitIsLava,
            bool accCanLava,
            Vector2 bobberPos)
        {
            if (fisher.rolledItemDrop == 0 && fisher.rolledEnemySpawn == 0)
            {
                if (fisher.inLava)
                {
                    int lavaSources = (poleCanLava ? 1 : 0) + (baitIsLava ? 1 : 0) + (accCanLava ? 1 : 0);
                    if (lavaSources == 2)
                        _bobberLocalAi1 += 240f;
                    else if (lavaSources >= 3)
                        _bobberLocalAi1 += 480f;
                }
                return;
            }

            _bobberAi1 = BobberRng.Next(-240, -90) - fisher.fishingLevel;
            _bobberLocalAi2 = fisher.playerFishingConditions.BaitItemType;

            if (fisher.rolledEnemySpawn > 0)
            {
                _bobberLocalAi1 = -fisher.rolledEnemySpawn;
                if (_player != null && _player.SonarPotion)
                {
                    string enemyName = GetNpcDisplayName(fisher.rolledEnemySpawn);
                    ShowSonarPopup(enemyName, new Color(1.0f, 0.22f, 0.22f, 1f), bobberPos);
                }
            }
            else
            {
                _bobberLocalAi1 = fisher.rolledItemDrop;
                if (_player != null && _player.SonarPotion)
                {
                    GetItemDisplayNameAndColor(fisher.rolledItemDrop, out string itemName, out Color rareColor);
                    ShowSonarPopup(itemName, rareColor, bobberPos);
                }
            }

            DoBobberSplash(bobberPos);
        }

        private bool ValidateBobberKeepAlive()
        {
            if (_world == null || _player == null || _player.IsDead || _player.IsStoned || _player.HasBuff(BuffID.Shimmer))
                return false;

            _player.Fishing_GetBestFishingPole(out int polePower, out _);
            return polePower > 0;
        }

        private bool HasTruffleWormBait()
        {
            if (_player == null) return false;
            _player.Fishing_GetBait(out _, out int baitId);
            return baitId == 2673;
        }

        private void SampleBobberLiquid(
            Vector2 pos,
            out bool wet,
            out bool lava,
            out bool honey,
            out bool shimmer,
            out float waterSurfaceY)
        {
            wet = false;
            lava = false;
            honey = false;
            shimmer = false;
            waterSurfaceY = pos.y;
            if (_world == null) return;

            int tx = WorldMap.WorldToTileX(pos.x);
            int ty = WorldMap.WorldToTileY(pos.y);
            if (!_world.InBounds(tx, ty)) return;

            for (int checkY = Mathf.Max(0, ty - 1); checkY <= Mathf.Min(_world.Height - 1, ty + 1); checkY++)
            {
                int idx = _world.Index(tx, checkY);
                byte liq = _world.Liquid[idx];
                if (liq <= 0) continue;

                float tileBottomY = -(checkY + 1);
                float surfaceY = tileBottomY + (liq / 255f);
                if (pos.y <= surfaceY + 0.15f && pos.y >= tileBottomY - 0.35f)
                {
                    wet = true;
                    byte lType = _world.LiquidType[idx];
                    if (lType == 1) lava = true;
                    else if (lType == 2) honey = true;
                    else if (lType == 3) shimmer = true;

                    int topY = checkY;
                    while (topY > 0 && _world.Liquid[_world.Index(tx, topY - 1)] > 0 && !TileRules.IsSolid(_world, tx, topY - 1))
                        topY--;
                    byte topLiq = _world.Liquid[_world.Index(tx, topY)];
                    waterSurfaceY = -(topY + 1) + (topLiq / 255f);
                    return;
                }
            }
        }

        private void DoBobberSplash(Vector2 pos, int count = 16)
        {
            byte liqType = _bobberLavaWet ? LiquidSim.LiquidLava :
                _bobberHoneyWet ? LiquidSim.LiquidHoney :
                _bobberShimmerWet ? LiquidSim.LiquidShimmer : LiquidSim.LiquidWater;
            Color col = _bobberLavaWet
                ? new Color(1.0f, 0.45f, 0.12f, 0.9f)
                : (_bobberHoneyWet
                    ? new Color(0.98f, 0.76f, 0.15f, 0.9f)
                    : (_bobberShimmerWet
                        ? new Color(0.86f, 0.62f, 1.0f, 0.9f)
                        : new Color(0.35f, 0.68f, 0.98f, 0.85f)));
            DustManager.SpawnColorBurst(pos, col, count, 6.5f);
            WaterWaveField.QueueRipple(pos, radius: 1.05f, strength: 0.32f);
            TerrariaChunkRenderer.EmitWaterRippleImpulse(pos.x, pos.y, amplitude: 0.07f, maxRadius: 2.4f, duration: 0.50f);
            SoundManager.PlayLiquidSplash(liqType, big: false);
        }

        private void ShowSonarPopup(string label, Color color, Vector2 bobberPos)
        {
            ClearSonarPopup();
            _sonarPopupGo = new GameObject("SonarPopupText");
            _sonarPopupMesh = _sonarPopupGo.AddComponent<TextMesh>();
            _sonarPopupMesh.fontSize = 26;
            _sonarPopupMesh.characterSize = 0.085f;
            _sonarPopupMesh.anchor = TextAnchor.MiddleCenter;
            _sonarPopupMesh.alignment = TextAlignment.Center;
            _sonarPopupMesh.fontStyle = FontStyle.Bold;
            _sonarPopupMesh.color = color;
            _sonarPopupMesh.text = label;
            var mr = _sonarPopupGo.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = 46;
            _sonarPopupGo.transform.position = new Vector3(bobberPos.x, bobberPos.y + 1.15f, -0.45f);
            _sonarPopupTimer = 4.0f;
            SoundManager.PlayMenuTick();
        }

        private void TickSonarPopup(float dt)
        {
            if (_sonarPopupGo == null) return;
            _sonarPopupTimer -= dt;
            if (_sonarPopupTimer <= 0f || _bobberAi1 >= 0f)
            {
                ClearSonarPopup();
                return;
            }
            Vector3 p = transform.position;
            _sonarPopupGo.transform.position = new Vector3(p.x, p.y + 1.15f, -0.45f);
        }

        private void ClearSonarPopup()
        {
            if (_sonarPopupGo != null)
            {
                Destroy(_sonarPopupGo);
                _sonarPopupGo = null;
                _sonarPopupMesh = null;
            }
        }

        private static string GetNpcDisplayName(int npcId)
        {
            if (GameDataRegistry.IsInitialized)
            {
                var def = GameDataRegistry.NPCs.GetById(npcId);
                if (def != null)
                    return !string.IsNullOrEmpty(def.nameZh) ? def.nameZh : def.internalName;
            }
            return $"NPC #{npcId}";
        }

        private static void GetItemDisplayNameAndColor(int itemId, out string name, out Color color)
        {
            name = $"Item #{itemId}";
            int rare = 0;
            if (GameDataRegistry.IsInitialized && GameDataRegistry.Items != null && GameDataRegistry.Items.TryGet(itemId, out var def) && def != null)
            {
                name = !string.IsNullOrEmpty(def.nameZh) ? def.nameZh : (!string.IsNullOrEmpty(def.nameEn) ? def.nameEn : def.internalName);
                rare = def.rare;
            }
            switch (rare)
            {
                case -1: color = new Color(0.55f, 0.55f, 0.58f); break;
                case 1: color = new Color(0.59f, 0.59f, 1.00f); break;
                case 2: color = new Color(0.59f, 1.00f, 0.59f); break;
                case 3: color = new Color(1.00f, 0.78f, 0.59f); break;
                case 4: color = new Color(1.00f, 0.59f, 0.59f); break;
                case 5: color = new Color(1.00f, 0.59f, 1.00f); break;
                case 6: color = new Color(0.82f, 0.63f, 1.00f); break;
                case 7: color = new Color(0.59f, 1.00f, 0.04f); break;
                case 8: color = new Color(1.00f, 1.00f, 0.04f); break;
                default: color = Color.white; break;
            }
        }

        private void EnsureFishingLineRenderer()
        {
            if (_fishingLineRenderer != null) return;
            _fishingLineRenderer = gameObject.AddComponent<LineRenderer>();
            _fishingLineRenderer.positionCount = 12;
            _fishingLineRenderer.startWidth = 0.045f;
            _fishingLineRenderer.endWidth = 0.035f;
            _fishingLineRenderer.useWorldSpace = true;
            _fishingLineRenderer.sortingOrder = 14;
            Shader sh = Shader.Find("Sprites/Default");
            if (sh != null)
                _fishingLineRenderer.material = new Material(sh);
            Color lineCol = _poleItemType == 2422
                ? new Color(0.98f, 0.42f, 0.12f, 0.85f)
                : new Color(0.85f, 0.88f, 0.92f, 0.75f);
            _fishingLineRenderer.startColor = lineCol;
            _fishingLineRenderer.endColor = lineCol;
        }

        private void UpdateFishingLineVisual()
        {
            if (_fishingLineRenderer == null || _player == null) return;
            Vector2 start = _player.Center + new Vector2(_player.Facing * 0.45f, 0.25f);
            Vector2 end = transform.position;
            int count = _fishingLineRenderer.positionCount;
            float sag = _bobberAi0 >= 1f ? 0.08f : Mathf.Clamp(Vector2.Distance(start, end) * 0.06f, 0.1f, 1.2f);
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                Vector2 pt = Vector2.Lerp(start, end, t);
                pt.y -= Mathf.Sin(t * Mathf.PI) * sag;
                _fishingLineRenderer.SetPosition(i, new Vector3(pt.x, pt.y, -0.14f));
            }
        }

        private void KillFishingBobber(bool deliverCatch)
        {
            ClearSonarPopup();
            if (deliverCatch && _player != null && _bobberAi1 > 0f && _bobberAi1 < 6147f)
            {
                int caughtItemId = Mathf.RoundToInt(_bobberAi1);
                _player.GiveFishedItemToPlayer(caughtItemId, _worldCtrl);
            }
            Destroy(gameObject);
        }
    }
}
