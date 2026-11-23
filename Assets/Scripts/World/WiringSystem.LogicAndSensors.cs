using System;
using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using UnityEngine;

namespace TerrariaMod.World
{
    /// <summary>
    /// Logic Gates (420), Logic Gate Lamps &amp; Faulty Lamps (419), Infinite Loop Smoke Fuse (LogicGatePass &amp; _GatesDone),
    /// Logic Sensors (423) all 7 modes with 15-tick liquid debounce &amp; 82x162px PlayerAbove box,
    /// Pressure Plate entity filter matrix (135 styles 0..7, WeightedPressurePlate 428 dual-edge, ProjectilePressurePad 442),
    /// Traps (137), Geyser (443), Statues (105), and LandMine (210).
    /// </summary>
    public static partial class WiringSystem
    {
        // Logic Gate queues & loop overload protection (vanilla _LampsToCheck, _GatesCurrent, _GatesNext, _GatesDone)
        private static readonly Queue<(int x, int y)> _LampsToCheck = new Queue<(int x, int y)>(64);
        private static Queue<(int x, int y)> _GatesCurrent = new Queue<(int x, int y)>(64);
        private static Queue<(int x, int y)> _GatesNext = new Queue<(int x, int y)>(64);
        private static readonly HashSet<long> _GatesDone = new HashSet<long>();
        private static readonly System.Random s_wiringRng = new System.Random();
        private static bool _inLogicGatePass;

        // Logic Sensor state tracking (TELogicSensor: 7 modes + 15-tick liquid exit debounce)
        private struct LogicSensorState
        {
            public bool Initialized;
            public bool On;
            public int LiquidCountedData; // 15 ticks (0.25s) off-delay counter for modes 3..6 (Water/Lava/Honey/AnyLiquid)
        }

        private static readonly Dictionary<long, LogicSensorState> SensorStates = new Dictionary<long, LogicSensorState>();
        private static float _sensorTickAccum;

        // Pressure plate & Weighted Pressure Plate (428) edge tracking
        private static readonly Dictionary<int, HashSet<long>> EntityActivePlates = new Dictionary<int, HashSet<long>>();
        private static readonly HashSet<long> PlayerWeightedPlatesCurrent = new HashSet<long>();
        private static readonly HashSet<long> PlayerWeightedPlatesPrevious = new HashSet<long>();
        private static readonly List<long> WeightedPlateScratch = new List<long>();
        internal static bool AllowDirectWeightedPlateHit;

        private static void ClearLogicAndSensorState()
        {
            _LampsToCheck.Clear();
            _GatesCurrent.Clear();
            _GatesNext.Clear();
            _GatesDone.Clear();
            SensorStates.Clear();
            _sensorTickAccum = 0f;
            EntityActivePlates.Clear();
            PlayerWeightedPlatesCurrent.Clear();
            PlayerWeightedPlatesPrevious.Clear();
            BlockPlayerTeleportationForOneIteration = false;
        }

        // =====================================================================
        // 1. LOGIC GATE LAMPS (419), 6 LOGIC GATES (420), FAULTY LAMP & LOOP FUSE
        // =====================================================================

        private static void TriggerLogicGateLamp(WorldMap world, int x, int y, Action<int, int> onTileChanged)
        {
            SkipWire(x, y);
            int idx = world.Index(x, y);
            short fx = world.FrameX[idx];
            short fy = world.FrameY[idx];

            // Faulty lamp check: vanilla checks frameY == 36 (style 2) or frameX == 36 depending on tile framing
            bool isFaulty = fy == 36 || fx == 36;
            if (!isFaulty)
            {
                world.FrameX[idx] = (short)(fx == 0 ? 18 : 0);
                world.MarkTileAndNeighborsDirty(x, y);
                onTileChanged?.Invoke(x, y);
            }

            _LampsToCheck.Enqueue((x, y));
        }

        /// <summary>
        /// Vanilla Wiring.LogicGatePass (RVA 0x16F51D8):
        /// Non-recursive wave loop advancing _LampsToCheck -> CheckLogicGate -> _GatesNext -> _GatesCurrent.
        /// If a gate already fired in _GatesDone during the same pass, CheckLogicGate aborts it and spawns smoke!
        /// </summary>
        private static void LogicGatePass(WorldMap world, PlayerController2D player, Action<int, int> onTileChanged)
        {
            // Non-recursive entry guard: if an outer LogicGatePass is already running, return immediately so _GatesDone is preserved across waves!
            if (_inLogicGatePass || _GatesCurrent.Count != 0)
                return;

            _inLogicGatePass = true;
            try
            {
                _GatesDone.Clear();

                while (_LampsToCheck.Count > 0)
                {
                    while (_LampsToCheck.Count > 0)
                    {
                        var (lx, ly) = _LampsToCheck.Dequeue();
                        CheckLogicGate(world, lx, ly, onTileChanged);
                    }

                    while (_GatesNext.Count > 0)
                    {
                        var swap = _GatesCurrent;
                        _GatesCurrent = _GatesNext;
                        _GatesNext = swap;

                        while (_GatesCurrent.Count > 0)
                        {
                            var (gx, gy) = _GatesCurrent.Dequeue();
                            long gKey = Key(gx, gy);
                            if (_GatesDone.Contains(gKey))
                                continue;

                            _GatesDone.Add(gKey);
                            TripWire(world, gx, gy, 1, 1, player, onTileChanged);
                        }
                    }
                }
            }
            finally
            {
                _GatesDone.Clear();
                _inLogicGatePass = false;
                BlockPlayerTeleportationForOneIteration = false;
            }
        }

        /// <summary>
        /// Vanilla Wiring.CheckLogicGate (RVA 0x16F886C):
        /// - Walks down from triggered lamp (lampX, lampY) along TileID.LogicGateLamp (419) to find TileID.LogicGate (420)
        /// - Walks UP from (gateY - 1) counting normal lamps (totalNormalLamps, onLamps); truncates immediately at first Faulty Lamp
        /// - Faulty Lamp mode: triggers with probability onLamps / totalNormalLamps (silent return on roll failure, NO smoke)
        /// - Normal 6-gate mode: AND(0), OR(1), NAND(2)/XOR(2), NOR(3)/NAND(3), XOR(4), XNOR(5); fires ONLY on state transition
        /// - Loop overload protection: if gate is already in _GatesDone, aborts enqueue and spawns PoofOfSmoke via DustManager.SpawnColorBurst.
        /// </summary>
        private static void CheckLogicGate(WorldMap world, int lampX, int lampY, Action<int, int> onTileChanged)
        {
            if (!world.InBounds(lampX, lampY) || !world.IsActive(lampX, lampY))
                return;

            int trigIdx = world.Index(lampX, lampY);
            bool triggeredByFaulty = world.FrameY[trigIdx] == 36 || world.FrameX[trigIdx] == 36;

            // 1. Scan downward to find the LogicGate (420) directly below the lamp column
            int gateY = lampY + 1;
            while (gateY < world.Height - 2 && world.IsActive(lampX, gateY))
            {
                ushort t = world.GetTileType(lampX, gateY);
                if (t == TileID.LogicGate)
                    break;
                if (t != TileID.LogicGateLamp)
                    return;
                gateY++;
            }

            if (!world.InBounds(lampX, gateY) || !world.IsActive(lampX, gateY) || world.GetTileType(lampX, gateY) != TileID.LogicGate)
                return;

            // 2. Scan UPWARD from gateY - 1, truncating immediately upon hitting the first Faulty Lamp!
            int totalNormalLamps = 0;
            int onLamps = 0;
            bool hasFaulty = false;

            for (int y = gateY - 1; y >= 2; y--)
            {
                if (!world.IsActive(lampX, y) || world.GetTileType(lampX, y) != TileID.LogicGateLamp)
                    break;

                int lIdx = world.Index(lampX, y);
                short lfx = world.FrameX[lIdx];
                short lfy = world.FrameY[lIdx];
                if (lfy == 36 || lfx == 36)
                {
                    hasFaulty = true;
                    break; // Truncate! Any lamps above the first faulty lamp are ignored
                }

                totalNormalLamps++;
                if (lfx == 18 || lfy == 18)
                    onLamps++;
            }

            int gateIdx = world.Index(lampX, gateY);
            short gateFx = world.FrameX[gateIdx];
            short gateFy = world.FrameY[gateIdx];
            long gateKey = Key(lampX, gateY);

            // 3. Faulty lamp random transducer mode
            if (hasFaulty)
            {
                if (gateFx != 36)
                {
                    world.FrameX[gateIdx] = 36;
                    world.MarkTileAndNeighborsDirty(lampX, gateY);
                    onTileChanged?.Invoke(lampX, gateY);
                }

                // Only attempt random output when the directly pulsed lamp itself was the faulty lamp
                if (!triggeredByFaulty || totalNormalLamps <= 0)
                    return;

                bool success = s_wiringRng.NextDouble() < ((double)onLamps / totalNormalLamps);
                if (!success)
                    return; // Silent return on failed roll — NEVER emit smoke here!

                if (_GatesDone.Contains(gateKey))
                {
                    SpawnGateOverloadSmoke(lampX, gateY);
                    return;
                }

                SkipWire(lampX, gateY);
                _GatesNext.Enqueue((lampX, gateY));
                return;
            }

            // 4. Standard 6-type boolean logic gate evaluation
            if (totalNormalLamps <= 0)
                return;

            int gateType = gateFy / 18;
            bool newOn = EvaluateLogicGate(gateType, onLamps, totalNormalLamps);
            bool wasFaultyAppearance = gateFx == 36;
            bool oldOn = gateFx == 18;

            if (newOn == oldOn && !wasFaultyAppearance)
                return;

            world.FrameX[gateIdx] = (short)(newOn ? 18 : 0);
            world.MarkTileAndNeighborsDirty(lampX, gateY);
            onTileChanged?.Invoke(lampX, gateY);

            if (newOn != oldOn)
            {
                if (_GatesDone.Contains(gateKey))
                {
                    // Infinite loop overload fuse: abort gate and spawn PoofOfSmoke!
                    SpawnGateOverloadSmoke(lampX, gateY);
                    return;
                }

                SkipWire(lampX, gateY);
                _GatesNext.Enqueue((lampX, gateY));
            }
        }

        public static bool EvaluateLogicGate(int gateStyle, int onLamps, int totalLamps)
        {
            switch (gateStyle)
            {
                case 0: return onLamps == totalLamps && totalLamps > 0; // AND
                case 1: return onLamps > 0;                             // OR
                case 2: return onLamps == 1;                            // XOR (on == 1)
                case 3: return onLamps != totalLamps;                   // NAND
                case 4: return onLamps == 0;                            // NOR
                case 5: return onLamps != 1;                            // XNOR (on != 1)
                default: return false;
            }
        }

        private static void SpawnGateOverloadSmoke(int gateX, int gateY)
        {
            Vector2 worldPos = new Vector2(WorldMap.TileToWorldX(gateX), WorldMap.TileToWorldY(gateY));
            DustManager.SpawnColorBurst(worldPos, new Color(0.72f, 0.72f, 0.75f, 0.9f), 12, 4.5f);
            SoundManager.PlayMenuTick();
        }

        // =====================================================================
        // 2. LOGIC SENSORS (TileID.LogicSensor = 423) ALL 7 MODES
        // =====================================================================

        public static void UpdateLogicSensors(
            WorldMap world, int minX, int maxX, int minY, int maxY, float dt,
            PlayerController2D player = null, Action<int, int> onTileChanged = null)
        {
            if (world == null) return;
            _sensorTickAccum = Mathf.Min(_sensorTickAccum + dt, TerrariaPhysics.FixedTickDt * 4f);
            if (_sensorTickAccum < TerrariaPhysics.FixedTickDt) return;

            int ticksToRun = 0;
            while (_sensorTickAccum >= TerrariaPhysics.FixedTickDt)
            {
                _sensorTickAccum -= TerrariaPhysics.FixedTickDt;
                ticksToRun++;
            }

            minX = Math.Max(2, minX);
            maxX = Math.Min(world.Width - 3, maxX);
            minY = Math.Max(2, minY);
            maxY = Math.Min(world.Height - 3, maxY);

            for (int tick = 0; tick < ticksToRun; tick++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    int col = x * world.Height;
                    for (int y = minY; y <= maxY; y++)
                    {
                        int idx = col + y;
                        if ((world.Flags[idx] & 1) != 0 && world.TileType[idx] == TileID.LogicSensor)
                            StepSingleLogicSensor(world, x, y, idx, player, onTileChanged);
                    }
                }
            }
        }

        private static void StepSingleLogicSensor(
            WorldMap world, int x, int y, int idx, PlayerController2D player, Action<int, int> onTileChanged)
        {
            int style = Mathf.Clamp(world.FrameY[idx] / 18, 0, 6);
            long key = Key(x, y);
            SensorStates.TryGetValue(key, out LogicSensorState state);

            bool rawState = EvaluateSensorRawState(world, x, y, idx, style, player);
            if (!state.Initialized)
            {
                state.Initialized = true;
                state.On = rawState;
                state.LiquidCountedData = 0;
                world.FrameX[idx] = (short)(rawState ? 18 : 0);
                SensorStates[key] = state;
                return;
            }

            bool effectiveState = rawState;
            // Modes 3..6 (Water, Lava, Honey, AnyLiquid): 15-tick (0.25s) leave debounce
            if (style >= 3 && style <= 6)
            {
                if (rawState)
                {
                    state.LiquidCountedData = 0;
                    effectiveState = true;
                }
                else if (state.On)
                {
                    if (state.LiquidCountedData == 0) state.LiquidCountedData = 15;
                    state.LiquidCountedData--;
                    effectiveState = state.LiquidCountedData > 0;
                }
            }

            if (effectiveState != state.On)
            {
                state.On = effectiveState;
                SensorStates[key] = state;
                world.FrameX[idx] = (short)(effectiveState ? 18 : 0);
                world.MarkTileAndNeighborsDirty(x, y);
                onTileChanged?.Invoke(x, y);

                if (style == 0 || style == 1 ? effectiveState : true)
                {
                    if (style == 2) BlockPlayerTeleportationForOneIteration = true;
                    SoundManager.PlayMenuTick();
                    TripWire(world, x, y, 1, 1, player, onTileChanged);
                }
            }
            else
            {
                SensorStates[key] = state;
            }
        }

        private static bool EvaluateSensorRawState(WorldMap world, int x, int y, int idx, int style, PlayerController2D player)
        {
            switch (style)
            {
                case 0: // Day
                    return world.DayTime;
                case 1: // Night
                    return !world.DayTime;
                case 2: // PlayerAbove: Rectangle(x*16 - 33, y*16 - 161, 82, 162) -> 5.125 x 10.125 tiles
                {
                    if (player == null || player.IsDead)
                        return false;
                    // In tile units (16 px = 1 tile):
                    // X in [x - 33/16, x + 49/16] = [x - 2.0625f, x + 3.0625f] (width = 82/16 = 5.125)
                    // Tile Y in [y - 161/16, y + 1/16] => Unity Y in [-(y + 0.0625f), -(y - 10.0625f)] (height = 162/16 = 10.125)
                    float rectMinX = x - (33f / 16f);
                    float rectMaxX = rectMinX + (82f / 16f);
                    float rectMinY = -(y + (1f / 16f));
                    float rectMaxY = rectMinY + (162f / 16f);

                    Vector3 pPos = player.transform.position;
                    float pMinX = pPos.x - PlayerController2D.HalfWidth;
                    float pMaxX = pPos.x + PlayerController2D.HalfWidth;
                    float pMinY = pPos.y;
                    float pMaxY = pPos.y + PlayerController2D.Height;

                    return pMaxX > rectMinX && pMinX < rectMaxX && pMaxY > rectMinY && pMinY < rectMaxY;
                }
                case 3: // Water (explicitly excludes Shimmer!)
                    return world.Liquid[idx] > 0 && world.LiquidType[idx] == LiquidSim.LiquidWater;
                case 4: // Lava
                    return world.Liquid[idx] > 0 && world.LiquidType[idx] == LiquidSim.LiquidLava;
                case 5: // Honey
                    return world.Liquid[idx] > 0 && world.LiquidType[idx] == LiquidSim.LiquidHoney;
                case 6: // Any Liquid (Water / Lava / Honey / Shimmer)
                    return world.Liquid[idx] > 0;
                default:
                    return false;
            }
        }

        // =====================================================================
        // 3. PRESSURE PLATE ENTITY FILTER MATRIX (135, 428, 442)
        // =====================================================================

        public static void UpdatePressurePlates(WorldMap world, PlayerController2D player, Action<int, int> onTileChanged = null)
        {
            if (world == null) return;

            UpdatePlayerWeightedPressurePlates(world, player, onTileChanged);

            if (player != null && !player.IsDead && !player.IsInShimmer)
            {
                Vector3 p = player.transform.position;
                CheckEntityStandardPlates(world, player.GetHashCode(), 5,
                    p.x - PlayerController2D.HalfWidth + 0.06f, p.x + PlayerController2D.HalfWidth - 0.06f,
                    p.y - 0.02f, p.y + 0.35f, player, onTileChanged);
            }

            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e == null || !e.IsAlive || e.MaxHp < 2) continue;
                Vector3 ep = e.transform.position;
                CheckEntityStandardPlates(world, e.GetHashCode(), 2,
                    ep.x - e.HalfWidth + 0.06f, ep.x + e.HalfWidth - 0.06f,
                    ep.y - 0.02f, ep.y + 0.35f, player, onTileChanged);
            }

            for (int i = 0; i < TownNpcEntity.ActiveTownNpcs.Count; i++)
            {
                var npc = TownNpcEntity.ActiveTownNpcs[i];
                if (npc == null) continue;
                Vector3 np = npc.transform.position;
                CheckEntityStandardPlates(world, npc.GetHashCode(), 2,
                    np.x - TownNpcEntity.HalfWidth + 0.06f, np.x + TownNpcEntity.HalfWidth - 0.06f,
                    np.y - 0.02f, np.y + 0.35f, player, onTileChanged);
            }

            for (int i = 0; i < ProjectileEntity.ActiveProjectiles.Count; i++)
            {
                var proj = ProjectileEntity.ActiveProjectiles[i];
                if (proj != null)
                    CheckProjectilePressurePlates(world, proj.GetHashCode(), proj.transform.position, player, onTileChanged);
            }
        }

        private static void UpdatePlayerWeightedPressurePlates(WorldMap world, PlayerController2D player, Action<int, int> onTileChanged)
        {
            PlayerWeightedPlatesCurrent.Clear();

            if (player != null && !player.IsDead && !player.IsInShimmer)
            {
                Vector3 pPos = player.transform.position;
                float pMinX = pPos.x - PlayerController2D.HalfWidth + (1f / 16f);
                float pMaxX = pPos.x + PlayerController2D.HalfWidth - (1f / 16f);
                float pMinY = pPos.y + (1f / 16f);
                float pMaxY = pPos.y + PlayerController2D.Height - (1f / 16f);

                int tx0 = Math.Max(1, WorldMap.WorldToTileX(pMinX));
                int tx1 = Math.Min(world.Width - 2, WorldMap.WorldToTileX(pMaxX));
                int ty0 = Math.Max(1, WorldMap.WorldToTileY(pMaxY));
                int ty1 = Math.Min(world.Height - 2, WorldMap.WorldToTileY(pMinY - 0.15f));

                for (int tx = tx0; tx <= tx1; tx++)
                {
                    for (int ty = ty0; ty <= ty1; ty++)
                    {
                        if (!world.IsActive(tx, ty) || world.GetTileType(tx, ty) != TileID.WeightedPressurePlate) continue;
                        float plateMinY = -(ty + 1f);
                        if (pMaxX > tx && pMinX < tx + 1f && pMaxY > plateMinY && pMinY < plateMinY + (10f / 16f))
                            PlayerWeightedPlatesCurrent.Add(Key(tx, ty));
                    }
                }
            }

            FireWeightedPlateDelta(world, PlayerWeightedPlatesCurrent, PlayerWeightedPlatesPrevious, player, onTileChanged);
            FireWeightedPlateDelta(world, PlayerWeightedPlatesPrevious, PlayerWeightedPlatesCurrent, player, onTileChanged);

            PlayerWeightedPlatesPrevious.Clear();
            foreach (long k in PlayerWeightedPlatesCurrent)
                PlayerWeightedPlatesPrevious.Add(k);
        }

        private static void FireWeightedPlateDelta(
            WorldMap world, HashSet<long> source, HashSet<long> exclude, PlayerController2D player, Action<int, int> onTileChanged)
        {
            WeightedPlateScratch.Clear();
            foreach (long k in source)
                if (!exclude.Contains(k)) WeightedPlateScratch.Add(k);

            for (int i = 0; i < WeightedPlateScratch.Count; i++)
            {
                UnpackKey(WeightedPlateScratch[i], out int tx, out int ty);
                if (world.InBounds(tx, ty) && world.IsActive(tx, ty) && world.GetTileType(tx, ty) == TileID.WeightedPressurePlate)
                {
                    AllowDirectWeightedPlateHit = true;
                    HitSwitch(world, tx, ty, player, onTileChanged);
                    AllowDirectWeightedPlateHit = false;
                }
            }
        }

        private static void CheckEntityStandardPlates(
            WorldMap world,
            int entityId,
            int objType,
            float minX,
            float maxX,
            float minY,
            float maxY,
            PlayerController2D player,
            Action<int, int> onTileChanged)
        {
            if (!EntityActivePlates.TryGetValue(entityId, out var prevSet))
            {
                prevSet = new HashSet<long>();
                EntityActivePlates[entityId] = prevSet;
            }

            int tx0 = Math.Max(1, WorldMap.WorldToTileX(minX));
            int tx1 = Math.Min(world.Width - 2, WorldMap.WorldToTileX(maxX));
            int ty0 = Math.Max(1, WorldMap.WorldToTileY(maxY));
            int ty1 = Math.Min(world.Height - 2, WorldMap.WorldToTileY(minY));

            WeightedPlateScratch.Clear();
            for (int tx = tx0; tx <= tx1; tx++)
            {
                for (int ty = ty0; ty <= ty1; ty++)
                {
                    if (!world.IsActive(tx, ty)) continue;
                    ushort t = world.GetTileType(tx, ty);
                    if (t != TileID.PressurePlates && t != TileID.GeyserTrap && t != TileID.LandMine)
                        continue;

                    // Bottom 4px of tile: [-(ty+1), -(ty+1) + 0.3f]
                    float plateMinY = -(ty + 1f);
                    float plateMaxY = plateMinY + 0.35f;
                    if (maxY < plateMinY || minY > plateMaxY)
                        continue;

                    long k = Key(tx, ty);
                    WeightedPlateScratch.Add(k);
                    if (prevSet.Contains(k))
                        continue;

                    if (t == TileID.PressurePlates)
                    {
                        int style = world.FrameY[world.Index(tx, ty)] / 18;
                        if (!CanEntityTriggerPressurePlateStyle(style, objType))
                            continue;

                        // Style 7 (Orange Pressure Plate): player-only & shatters immediately via ClearTile on trigger!
                        if (style == 7)
                        {
                            SoundManager.PlayDig(false);
                            DustManager.SpawnTileDust(tx, ty, TileID.PressurePlates, 6);
                            world.ClearTile(tx, ty);
                            TileFraming.FrameNeighborhood(world, tx, ty);
                            onTileChanged?.Invoke(tx, ty);
                            TripWire(world, tx, ty, 1, 1, player, onTileChanged);
                        }
                        else
                        {
                            HitSwitch(world, tx, ty, player, onTileChanged);
                        }
                    }
                    else if (t == TileID.GeyserTrap)
                    {
                        if (objType == 5)
                            TriggerGeyserTrap(world, tx, ty, player);
                    }
                    else if (t == TileID.LandMine)
                    {
                        ExplodeLandMine(world, tx, ty, player, onTileChanged);
                    }
                }
            }

            prevSet.Clear();
            for (int i = 0; i < WeightedPlateScratch.Count; i++)
                prevSet.Add(WeightedPlateScratch[i]);
        }

        private static void CheckProjectilePressurePlates(
            WorldMap world,
            int projInstanceId,
            Vector3 projPos,
            PlayerController2D player,
            Action<int, int> onTileChanged)
        {
            if (!EntityActivePlates.TryGetValue(projInstanceId, out var prevSet))
            {
                prevSet = new HashSet<long>();
                EntityActivePlates[projInstanceId] = prevSet;
            }

            int tx = WorldMap.WorldToTileX(projPos.x);
            int ty = WorldMap.WorldToTileY(projPos.y);
            if (!world.InBounds(tx, ty) || !world.IsActive(tx, ty))
            {
                prevSet.Clear();
                return;
            }

            ushort t = world.GetTileType(tx, ty);
            long k = Key(tx, ty);
            if (prevSet.Contains(k))
                return;

            if (t == TileID.ProjectilePressurePad)
            {
                prevSet.Add(k);
                HitSwitch(world, tx, ty, player, onTileChanged);
            }
            else if (t == TileID.PressurePlates)
            {
                int style = world.FrameY[world.Index(tx, ty)] / 18;
                // Style 0 (Red), 1 (Green), 5 (Yellow heavy), 6 (Cyan projectile)
                if (CanEntityTriggerPressurePlateStyle(style, 4) || CanEntityTriggerPressurePlateStyle(style, 3))
                {
                    prevSet.Add(k);
                    HitSwitch(world, tx, ty, player, onTileChanged);
                }
            }
            else if (t == TileID.LandMine)
            {
                prevSet.Add(k);
                ExplodeLandMine(world, tx, ty, player, onTileChanged);
            }
        }

        /// <summary>
        /// Pressure plate (TileID.PressurePlates = 135) style 0..7 entity filter matrix:
        /// objType: 5=Player, 2=NPC/Enemy, 3=HeavyProjectile, 4=Projectile
        /// - Style 0 (Red), 1 (Green): Player(5) + NPC/Enemy(2) + HeavyProj(3) + Proj(4)
        /// - Style 2 (Gray), 3 (Brown), 4 (Blue): Player(5) only
        /// - Style 5 (Yellow): NPC/Enemy(2) + HeavyProj(3) only
        /// - Style 6 (Cyan/Teal): Projectile(4/3) only
        /// - Style 7 (Orange): Player(5) only (and shatters via ClearTile on trigger).
        /// </summary>
        public static bool CanEntityTriggerPressurePlateStyle(int style, int objType)
        {
            switch (style)
            {
                case 0: // Red
                case 1: // Green
                    return objType == 5 || objType == 2 || objType == 3 || objType == 4;
                case 2: // Gray
                case 3: // Brown
                case 4: // Blue
                    return objType == 5;
                case 5: // Yellow (NPCs/Enemies + Heavy Projectiles)
                    return objType == 2 || objType == 3;
                case 6: // Cyan (Projectiles)
                    return objType == 4 || objType == 3;
                case 7: // Orange (Player only + shatters on trigger)
                    return objType == 5;
                default:
                    return objType == 5;
            }
        }

        // =====================================================================
        // 4. TRAPS (137), GEYSER (443), STATUES (105), LANDMINE (210)
        // =====================================================================

        private static void TriggerTrapTile(WorldMap world, int x, int y, PlayerController2D player)
        {
            int idx = world.Index(x, y);
            int style = world.FrameY[idx] / 18;
            // Cooldown table (ch20.5.3): Dart/SuperDart/Flame/VenomDart (0,1,2,5) = 200; SpikyBall (3) = 300; Spear (4) = 90
            int cooldown = style == 3 ? 300 : (style == 4 ? 90 : 200);
            if (!CheckMech(x, y, cooldown))
                return;

            int dir = (world.FrameX[idx] / 18) == 0 ? -1 : 1;
            Vector2 spawnPos = new Vector2(WorldMap.TileToWorldX(x) + dir * 0.75f, WorldMap.TileToWorldY(y));
            Color col = style == 2 ? new Color(1f, 0.55f, 0.15f) : new Color(0.55f, 0.95f, 0.35f);
            DustManager.SpawnColorBurst(spawnPos, col, 8, 5f);
            SoundManager.PlayBow();

            if (player != null && !player.IsDead)
            {
                Vector2 pc = player.Center;
                float dx = (pc.x - spawnPos.x) * dir;
                if (dx >= -0.5f && dx <= 16f && Mathf.Abs(pc.y - spawnPos.y) <= 1.6f)
                {
                    int dmg = style == 1 ? 40 : (style == 2 ? 45 : (style == 3 ? 40 : (style == 4 ? 60 : 20)));
                    player.HurtPlayer(dmg, dir * 5f, 4f, PlayerDeathReason.ByProjectile("机关"));
                }
            }
        }

        private static void TriggerGeyserTrap(WorldMap world, int x, int y, PlayerController2D player)
        {
            if (!CheckMech(x, y, 200))
                return;

            Vector2 geyserPos = new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y) + 1.5f);
            DustManager.SpawnColorBurst(geyserPos, new Color(1f, 0.45f, 0.12f), 16, 8f);
            SoundManager.PlaySplash(true);

            if (player != null && !player.IsDead)
            {
                Vector2 pc = player.Center;
                if (Mathf.Abs(pc.x - geyserPos.x) <= 1.8f && pc.y >= geyserPos.y - 2f && pc.y <= geyserPos.y + 10f)
                    player.HurtPlayer(40, 0f, 9f, PlayerDeathReason.ByProjectile("热喷泉"));
            }
        }

        private static void TriggerStatueTile(WorldMap world, int x, int y)
        {
            int idx = world.Index(x, y);
            int ox = x - ((world.FrameX[idx] / 18) % 2);
            int oy = y - ((world.FrameY[idx] / 18) % 3);
            SkipBox(ox, oy, 2, 3);

            int style = world.FrameX[idx] / 36;
            // Heart/Star statues: 600 ticks (10s); Enemy/Critter statues: 30 ticks (0.5s); King/Queen/Bomb: 300 ticks (5s)
            int cooldown = (style == 4 || style == 6) ? 600 : 300;
            if (!CheckMech(ox, oy, cooldown))
                return;

            Vector2 center = new Vector2(WorldMap.TileToWorldX(ox) + 0.5f, WorldMap.TileToWorldY(oy));
            DustManager.SpawnColorBurst(center, new Color(0.8f, 0.85f, 1f), 8, 4f);
        }

        private static void ExplodeLandMine(
            WorldMap world,
            int x,
            int y,
            PlayerController2D player,
            Action<int, int> onTileChanged)
        {
            if (!world.InBounds(x, y) || !world.IsActive(x, y)) return;
            world.ClearTile(x, y);
            TileFraming.FrameNeighborhood(world, x, y);
            onTileChanged?.Invoke(x, y);

            Vector2 center = new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y));
            DustManager.SpawnColorBurst(center, new Color(1f, 0.55f, 0.15f, 1f), 20, 8f);
            SoundManager.PlayNpcKilled();

            if (player != null && !player.IsDead && Vector2.Distance(player.Center, center) <= 4.5f)
            {
                float dir = player.Center.x >= center.x ? 1f : -1f;
                player.HurtPlayer(125, dir * 8f, 7f, PlayerDeathReason.ByProjectile("地雷"));
            }
            for (int i = EnemyEntity.ActiveEnemies.Count - 1; i >= 0; i--)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (e != null && e.IsAlive && Vector2.Distance(e.Center, center) <= 4.5f)
                    e.TakeDamage(125, e.Center.x >= center.x ? 1f : -1f, 8f, false);
            }
        }

        private static void ExplodeDetonatorCharge(
            WorldMap world,
            int cx,
            int cy,
            PlayerController2D player,
            Action<int, int> onTileChanged)
        {
            if (!world.InBounds(cx, cy) || !world.IsActive(cx, cy)) return;
            world.ClearTile(cx, cy);

            const int blastRadius = 6;
            for (int y = cy - blastRadius; y <= cy + blastRadius; y++)
            {
                for (int x = cx - blastRadius; x <= cx + blastRadius; x++)
                {
                    if (!world.InBounds(x, y) || !world.IsActive(x, y)) continue;
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > blastRadius * blastRadius) continue;
                    ushort t = world.GetTileType(x, y);
                    if (TileRules.GetRequiredPickPower(t) >= 65) continue;
                    if (!TileRules.CanKillTile(world, x, y)) continue;
                    world.ClearTile(x, y);
                    TileFraming.FrameNeighborhood(world, x, y);
                }
            }

            onTileChanged?.Invoke(cx, cy);
            Vector2 center = new Vector2(WorldMap.TileToWorldX(cx), WorldMap.TileToWorldY(cy));
            DustManager.SpawnColorBurst(center, new Color(1f, 0.55f, 0.15f, 1f), 24, 10f);
            SoundManager.PlayNpcKilled();
        }
    }
}
