using System;
using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.Player;
using UnityEngine;

namespace TerrariaMod.World
{
    /// <summary>
    /// Vanilla-aligned 4-color wire BFS pulse propagation, directional WirePipe (424) routing,
    /// PixelBox (445) dual-axis coincidence, 5-tier Timers (144) &amp; CheckMech (999 cap),
    /// 5-layer Actuator DeActive forbidden rules &amp; ReActive without overlap blocking,
    /// Teleporters (235) with 3x3 hitbox, Lihzahrd wall lock, non-boss land NPC support &amp; same-pulse anti-bounce,
    /// and 2x2 Inlet/Outlet Pumps (142/143) with 19-tile cap per color.
    /// </summary>
    public static partial class WiringSystem
    {
        public const int MaxMech = 999; // cmp _numMechs, #0x3E6; b.gt return_false -> max 999 active mechs
        public const int MaxPumpTiles = 19; // cmp _numInPump, #0x12; b.gt exit -> max 19 pump tiles per color

        public static bool Running { get; private set; }
        public static bool IsPlanteraDefeated;
        public static bool BlockPlayerTeleportationForOneIteration;
        internal static EnemyManager TrapProjectileManager { get; set; }

        // Direction encoding (vanilla HitWire w25 = 0..3): 0=Down (0,+1), 1=Up (0,-1), 2=Right (+1,0), 3=Left (-1,0)
        private static readonly int[] DirDx = { 0, 0, 1, -1 };
        private static readonly int[] DirDy = { 1, -1, 0, 0 };

        private struct MechEntry { public int X, Y, RemainingTicks, TimerPeriodTicks; public bool IsTimer; }

        private static readonly List<MechEntry> ActiveMechs = new List<MechEntry>(128);
        private static float _mechTickAccum;
        private static readonly HashSet<long> WireSkip = new HashSet<long>();
        private static readonly Dictionary<long, int> ToProcess = new Dictionary<long, int>();
        private static readonly Queue<(int x, int y, byte dir)> WireQueue = new Queue<(int x, int y, byte dir)>(256);
        private static readonly Dictionary<long, byte> PixelBoxTriggers = new Dictionary<long, byte>();
        private static readonly List<(int x, int y)> InletPumpTiles = new List<(int x, int y)>(MaxPumpTiles);
        private static readonly List<(int x, int y)> OutletPumpTiles = new List<(int x, int y)>(MaxPumpTiles);
        private static readonly Vector2[] ColorTeleporters = new Vector2[8];
        private static readonly Vector2[] CurrentTeleporters = new Vector2[2];
        private static readonly HashSet<int> TeleportedEntitiesThisPass = new HashSet<int>();

        public static void ClearTimers()
        {
            TrapProjectileManager = null;
            ActiveMechs.Clear();
            _mechTickAccum = 0f;
            WireSkip.Clear();
            ToProcess.Clear();
            WireQueue.Clear();
            PixelBoxTriggers.Clear();
            ClearLogicAndSensorState();
        }

        public static bool CheckMech(int x, int y, int cooldownTicks)
        {
            for (int i = 0; i < ActiveMechs.Count; i++)
                if (ActiveMechs[i].X == x && ActiveMechs[i].Y == y) return false;
            if (ActiveMechs.Count >= MaxMech) return false;
            ActiveMechs.Add(new MechEntry { X = x, Y = y, RemainingTicks = Math.Max(1, cooldownTicks) });
            return true;
        }

        public static int GetTimerPeriodTicks(short frameX)
        {
            int style = frameX / 18;
            switch (style)
            {
                case 0: return 60;  // 1s
                case 1: return 180; // 3s
                case 2: return 300; // 5s
                case 3: return 30;  // 0.5s
                case 4: return 15;  // 0.25s
                default: return Math.Max(15, style);
            }
        }

        public static void HitSwitch(WorldMap world, int tx, int ty, PlayerController2D player = null, Action<int, int> onTileChanged = null)
        {
            if (world == null || !world.InBounds(tx, ty)) return;
            ushort t = world.GetTileType(tx, ty);
            int w = 1, h = 1;
            int ox = tx, oy = ty;

            if (t == TileID.Switches)
            {
                int idx = world.Index(tx, ty);
                world.FrameY[idx] = (short)(world.FrameY[idx] == 0 ? 18 : 0);
                world.MarkTileAndNeighborsDirty(tx, ty);
                onTileChanged?.Invoke(tx, ty);
            }
            else if (t == TileID.PressurePlates)
            {
                int idx = world.Index(tx, ty);
                int style = world.FrameY[idx] / 18;
                // Style 7 (Orange Pressure Plate): shatters and self-destructs immediately via ClearTile on trigger
                if (style == 7)
                {
                    SoundManager.PlayDig(false);
                    DustManager.SpawnTileDust(tx, ty, TileID.PressurePlates, 6);
                    world.ClearTile(tx, ty);
                    TileFraming.FrameNeighborhood(world, tx, ty);
                    onTileChanged?.Invoke(tx, ty);
                    TripWire(world, tx, ty, 1, 1, player, onTileChanged);
                    return;
                }
                // If triggered directly by player feet check, verify style allows player (objType=5)
                if (player != null && !CanEntityTriggerPressurePlateStyle(style, 5))
                    return;
            }
            else if (t == TileID.WeightedPressurePlate)
            {
                // WeightedPressurePlate (428) dual-edge is driven by UpdatePressurePlates; ignore duplicate direct call on same step-in frame
                if (player != null && !AllowDirectWeightedPlateHit)
                    return;
            }
            else if (t == TileID.Lever)
            {
                w = 2; h = 2;
                int idx = world.Index(tx, ty);
                ox = tx - ((world.FrameX[idx] / 18) % 2);
                oy = ty - ((world.FrameY[idx] / 18) % 2);
                bool turnOn = world.FrameX[world.Index(ox, oy)] < 36;
                for (int dx = 0; dx < 2; dx++)
                {
                    for (int dy = 0; dy < 2; dy++)
                    {
                        int cIdx = world.Index(ox + dx, oy + dy);
                        world.FrameX[cIdx] = (short)((turnOn ? 36 : 0) + dx * 18);
                        world.MarkTileAndNeighborsDirty(ox + dx, oy + dy);
                    }
                }
                onTileChanged?.Invoke(ox, oy);
            }
            else if (t == TileID.Timers)
            {
                int idx = world.Index(tx, ty);
                bool turnOn = world.FrameY[idx] == 0;
                world.FrameY[idx] = (short)(turnOn ? 18 : 0);
                world.MarkTileAndNeighborsDirty(tx, ty);
                onTileChanged?.Invoke(tx, ty);
                SetTimerActive(tx, ty, turnOn, GetTimerPeriodTicks(world.FrameX[idx]));
                SoundManager.PlayMenuTick();
                return;
            }
            else if (t == TileID.LandMine)
            {
                ExplodeLandMine(world, tx, ty, player, onTileChanged);
                return;
            }

            SoundManager.PlayMenuTick();
            TripWire(world, ox, oy, w, h, player, onTileChanged);
        }

        private static void SetTimerActive(int x, int y, bool active, int periodTicks)
        {
            for (int i = ActiveMechs.Count - 1; i >= 0; i--)
            {
                if (ActiveMechs[i].X == x && ActiveMechs[i].Y == y)
                {
                    if (!active) ActiveMechs.RemoveAt(i);
                    return;
                }
            }
            if (active && ActiveMechs.Count < MaxMech)
                ActiveMechs.Add(new MechEntry { X = x, Y = y, RemainingTicks = 18000, IsTimer = true, TimerPeriodTicks = Math.Max(1, periodTicks) });
        }

        public static void UpdateTimers(WorldMap world, float dt, PlayerController2D player = null, Action<int, int> onTileChanged = null)
        {
            if (world == null || ActiveMechs.Count == 0) return;
            _mechTickAccum = Mathf.Min(_mechTickAccum + dt, TerrariaPhysics.FixedTickDt * 6f);
            while (_mechTickAccum >= TerrariaPhysics.FixedTickDt)
            {
                _mechTickAccum -= TerrariaPhysics.FixedTickDt;
                StepMechTicks(world, player, onTileChanged);
            }
        }

        private static void StepMechTicks(WorldMap world, PlayerController2D player, Action<int, int> onTileChanged)
        {
            for (int i = ActiveMechs.Count - 1; i >= 0; i--)
            {
                var e = ActiveMechs[i];
                if (e.IsTimer)
                {
                    if (!world.InBounds(e.X, e.Y) || !world.IsActive(e.X, e.Y) ||
                        world.GetTileType(e.X, e.Y) != TileID.Timers || world.FrameY[world.Index(e.X, e.Y)] == 0)
                    {
                        ActiveMechs.RemoveAt(i);
                        continue;
                    }
                    int period = GetTimerPeriodTicks(world.FrameX[world.Index(e.X, e.Y)]);
                    e.TimerPeriodTicks = period;
                    e.RemainingTicks--;
                    if (e.RemainingTicks % period == 0)
                    {
                        e.RemainingTicks = 18000;
                        ActiveMechs[i] = e;
                        TripWire(world, e.X, e.Y, 1, 1, player, onTileChanged);
                    }
                    else if (e.RemainingTicks <= 0) ActiveMechs.RemoveAt(i);
                    else ActiveMechs[i] = e;
                }
                else
                {
                    e.RemainingTicks--;
                    if (e.RemainingTicks <= 0) ActiveMechs.RemoveAt(i);
                    else ActiveMechs[i] = e;
                }
            }
        }

        public static void TripWire(WorldMap world, int left, int top, int width, int height, PlayerController2D player = null, Action<int, int> onTileChanged = null)
        {
            if (world == null) return;
            Running = true;
            for (int i = 0; i < 8; i++) ColorTeleporters[i] = new Vector2(-1f, -1f);

            for (int color = 1; color <= 4; color++)
            {
                CurrentTeleporters[0] = new Vector2(-1f, -1f);
                CurrentTeleporters[1] = new Vector2(-1f, -1f);
                InletPumpTiles.Clear();
                OutletPumpTiles.Clear();
                HitWire(world, left, top, width, height, color, player, onTileChanged);
                if (InletPumpTiles.Count > 0 && OutletPumpTiles.Count > 0)
                    XferWater(world);
                int baseSlot = (color - 1) * 2;
                ColorTeleporters[baseSlot] = CurrentTeleporters[0];
                ColorTeleporters[baseSlot + 1] = CurrentTeleporters[1];
            }
            Running = false;

            TeleportedEntitiesThisPass.Clear();
            for (int color = 0; color < 4; color++)
            {
                Vector2 pad0 = ColorTeleporters[color * 2];
                Vector2 pad1 = ColorTeleporters[color * 2 + 1];
                if (pad0.x >= 0f && pad1.x >= 0f)
                    ExecuteTeleportPair(world, pad0, pad1, player);
            }
            TeleportedEntitiesThisPass.Clear();

            PixelBoxPass(world, onTileChanged);
            LogicGatePass(world, player, onTileChanged);
        }

        private static void HitWire(WorldMap world, int left, int top, int width, int height, int wireColor, PlayerController2D player, Action<int, int> onTileChanged)
        {
            WireQueue.Clear();
            WireSkip.Clear();
            ToProcess.Clear();

            // Seed initial trigger box: mark SkipWire so source trigger doesn't self-toggle on same color
            for (int i = left; i < left + width; i++)
            {
                for (int j = top; j < top + height; j++)
                {
                    if (!world.InBounds(i, j)) continue;
                    long k = Key(i, j);
                    WireSkip.Add(k);
                    if (world.HasWire(i, j, wireColor))
                    {
                        ToProcess[k] = 4;
                        WireQueue.Enqueue((i, j, 0));
                    }
                }
            }

            while (WireQueue.Count > 0)
            {
                var (x, y, inDir) = WireQueue.Dequeue();
                long curKey = Key(x, y);

                if (ToProcess.TryGetValue(curKey, out int rem))
                {
                    rem--;
                    if (rem <= 0) ToProcess.Remove(curKey);
                    else ToProcess[curKey] = rem;
                }

                if (!WireSkip.Contains(curKey))
                    HitWireSingle(world, x, y, wireColor, player, onTileChanged);

                // Determine outgoing directions (Junction Box / WirePipe 424 & PixelBox 445 routing)
                ushort curType = world.IsActive(x, y) ? world.GetTileType(x, y) : (ushort)0;
                int forcedOutDir = -1;

                if (curType == TileID.WirePipe)
                {
                    int pipeStyle = (world.FrameX[world.Index(x, y)] / 18) % 3;
                    forcedOutDir = RouteJunctionBox(pipeStyle, inDir);
                }
                else if (curType == TileID.PixelBox)
                {
                    forcedOutDir = inDir; // straight-through only
                    PixelBoxTriggers.TryGetValue(curKey, out byte mask);
                    // Horizontal (inDir >= 2: Right/Left) sets bit 0 (| 1); Vertical (inDir < 2: Down/Up) sets bit 1 (| 2)
                    mask |= (byte)(inDir >= 2 ? 1 : 2);
                    PixelBoxTriggers[curKey] = mask;
                }

                for (byte d = 0; d < 4; d++)
                {
                    if (forcedOutDir >= 0 && d != forcedOutDir)
                        continue;

                    int nx = x + DirDx[d];
                    int ny = y + DirDy[d];
                    if (nx < 2 || nx >= world.Width - 2 || ny < 2 || ny >= world.Height - 2)
                        continue;
                    if (!world.HasWire(nx, ny, wireColor))
                        continue;

                    ushort nType = world.IsActive(nx, ny) ? world.GetTileType(nx, ny) : (ushort)0;
                    bool isPassThroughBox = nType == TileID.WirePipe || nType == TileID.PixelBox;
                    long nKey = Key(nx, ny);

                    if (isPassThroughBox)
                    {
                        // WirePipe (424) and PixelBox (445) are not blocked by _toProcess so orthogonal axes can both traverse
                        // Avoid infinite bounce straight back to the immediate previous cell unless redirected
                        if (d == OppositeDir(inDir) && curType != TileID.WirePipe)
                            continue;
                        WireQueue.Enqueue((nx, ny, d));
                    }
                    else if (!ToProcess.ContainsKey(nKey))
                    {
                        ToProcess[nKey] = 3;
                        WireQueue.Enqueue((nx, ny, d));
                    }
                }
            }

            WireSkip.Clear();
            ToProcess.Clear();
        }

        private static byte OppositeDir(byte dir) => (byte)(dir ^ 1);

        public static int RouteJunctionBox(int style, byte inDir)
        {
            // dir: 0=Down, 1=Up, 2=Right, 3=Left; style 0(+), 1(/), 2(\)
            if (style == 1) return inDir == 0 ? 3 : (inDir == 1 ? 2 : (inDir == 2 ? 1 : 0));
            if (style == 2) return inDir == 0 ? 2 : (inDir == 1 ? 3 : (inDir == 2 ? 0 : 1));
            return inDir;
        }

        private static void PixelBoxPass(WorldMap world, Action<int, int> onTileChanged)
        {
            if (PixelBoxTriggers.Count == 0) return;
            foreach (var kv in PixelBoxTriggers)
            {
                if (kv.Value != 3) continue; // Both horizontal (1) & vertical (2) pulsed in same TripWire
                UnpackKey(kv.Key, out int x, out int y);
                if (!world.InBounds(x, y) || !world.IsActive(x, y) || world.GetTileType(x, y) != TileID.PixelBox) continue;
                int idx = world.Index(x, y);
                world.FrameX[idx] = (short)(world.FrameX[idx] == 18 ? 0 : 18);
                world.MarkTileAndNeighborsDirty(x, y);
                onTileChanged?.Invoke(x, y);
            }
            PixelBoxTriggers.Clear();
        }

        private static void HitWireSingle(WorldMap world, int x, int y, int wireColor, PlayerController2D player, Action<int, int> onTileChanged)
        {
            if (!world.InBounds(x, y)) return;

            if (world.HasActuator(x, y))
                ActuateForced(world, x, y, onTileChanged);

            if (!world.IsActive(x, y)) return;

            ushort t = world.GetTileType(x, y);
            int idx = world.Index(x, y);

            if (t == TileID.LogicGateLamp)
            {
                TriggerLogicGateLamp(world, x, y, onTileChanged);
                return;
            }
            if (t == TileID.Timers)
            {
                // Pulse hitting a Timer toggles it via HitSwitch (won't self-turn-off on same color due to WireSkip)
                SkipWire(x, y);
                HitSwitch(world, x, y, player, onTileChanged);
                return;
            }
            if (t == TileID.WireBulb)
            {
                SkipWire(x, y);
                int bit = 1 << (wireColor - 1);
                int curMask = (world.FrameX[idx] / 18) & 0x0F;
                curMask ^= bit;
                world.FrameX[idx] = (short)(curMask * 18);
                world.MarkTileAndNeighborsDirty(x, y);
                onTileChanged?.Invoke(x, y);
                return;
            }
            if (t == TileID.ActiveStoneBlock)
            {
                SkipWire(x, y);
                world.SetTile(x, y, TileID.InactiveStoneBlock, active: true);
                TileFraming.FrameNeighborhood(world, x, y);
                onTileChanged?.Invoke(x, y);
                return;
            }
            if (t == TileID.InactiveStoneBlock)
            {
                SkipWire(x, y);
                world.SetTile(x, y, TileID.ActiveStoneBlock, active: true);
                TileFraming.FrameNeighborhood(world, x, y);
                onTileChanged?.Invoke(x, y);
                return;
            }
            if (t == TileID.ClosedDoor || t == TileID.OpenDoor)
            {
                ToggleDoorByWire(world, x, y, onTileChanged);
            }
            else if (t == TileID.Torches)
            {
                SkipWire(x, y);
                world.FrameX[idx] = (short)(world.FrameX[idx] >= 66 ? world.FrameX[idx] - 66 : world.FrameX[idx] + 66);
                world.MarkTileAndNeighborsDirty(x, y);
                onTileChanged?.Invoke(x, y);
            }
            else if (t == TileID.HangingLanterns)
            {
                int top = y - (world.FrameY[idx] / 18) % 2;
                SkipBox(x, top, 1, 2);
                for (int dy = 0; dy < 2; dy++)
                {
                    if (!world.IsActive(x, top + dy) || world.GetTileType(x, top + dy) != TileID.HangingLanterns) continue;
                    int part = world.Index(x, top + dy);
                    world.FrameX[part] = (short)(world.FrameX[part] == 0 ? 18 : 0);
                    world.MarkTileAndNeighborsDirty(x, top + dy);
                }
                onTileChanged?.Invoke(x, top);
            }
            else if (t == TileID.InletPump)
            {
                int ox = x - ((world.FrameX[idx] / 18) % 2);
                int oy = y - ((world.FrameY[idx] / 18) % 2);
                SkipBox(ox, oy, 2, 2);
                EnqueuePump2x2(InletPumpTiles, ox, oy);
            }
            else if (t == TileID.OutletPump)
            {
                int ox = x - ((world.FrameX[idx] / 18) % 2);
                int oy = y - ((world.FrameY[idx] / 18) % 2);
                SkipBox(ox, oy, 2, 2);
                EnqueuePump2x2(OutletPumpTiles, ox, oy);
            }
            else if (t == TileID.Teleporter)
            {
                // Lihzahrd Temple wall lock before Plantera is defeated (WallID.LihzahrdBrickUnsafe = 87)
                if (world.GetWallType(x, y) == WallID.LihzahrdBrickUnsafe &&
                    y > world.SurfaceLayer &&
                    !IsPlanteraDefeated)
                {
                    return;
                }
                int ox = x - ((world.FrameX[idx] / 18) % 3);
                SkipBox(ox, y, 3, 1);
                float targetY = y + (world.IsHalfBrick(ox, y) ? 0.5f : 0f);
                if (CurrentTeleporters[0].x == -1f)
                    CurrentTeleporters[0] = new Vector2(ox, targetY);
                else
                    CurrentTeleporters[1] = new Vector2(ox, targetY);
            }
            else if (t == TileID.Traps) TriggerTrapTile(world, x, y, player);
            else if (t == TileID.GeyserTrap) TriggerGeyserTrap(world, x, y, player);
            else if (t == TileID.LandMine) ExplodeLandMine(world, x, y, player, onTileChanged);
            else if (t == TileID.Explosives) ExplodeDetonatorCharge(world, x, y, player, onTileChanged);
            else if (t == TileID.Statues) TriggerStatueTile(world, x, y);
        }

        public static bool Actuate(WorldMap world, int i, int j, Action<int, int> onTileChanged = null)
        {
            if (world == null || !world.InBounds(i, j) || !world.HasActuator(i, j)) return false;
            ActuateForced(world, i, j, onTileChanged);
            return true;
        }

        public static void ActuateForced(WorldMap world, int i, int j, Action<int, int> onTileChanged = null)
        {
            if (world == null || !world.InBounds(i, j)) return;
            if (world.IsInActive(i, j)) ReActive(world, i, j, onTileChanged);
            else DeActive(world, i, j, onTileChanged);
        }

        /// <summary>
        /// Vanilla Wiring.DeActive (RVA 0x16F58B8) with all 5 hard forbidden checks:
        /// 1. Pre-Plantera LihzahrdBrick (226) or LihzahrdBrickUnsafe wall (87) below worldSurface
        /// 2. Blacklist (314, 379, 386..389, 476) + tileSolid &amp;&amp; !NotReallySolid
        /// 3. Above tile (i, j-1) in PreventsActuationUnder (chests, altars, trees, doors)
        /// 4. Self or above tile is a non-empty container
        /// 5. !TileRules.CanKillTile(world, i, j)
        /// </summary>
        public static void DeActive(WorldMap world, int i, int j, Action<int, int> onTileChanged = null)
        {
            if (world == null || !world.InBounds(i, j) || !world.IsActive(i, j)) return;
            ushort type = world.GetTileType(i, j);

            if ((type == TileID.LihzahrdBrick || world.GetWallType(i, j) == WallID.LihzahrdBrickUnsafe) &&
                j > world.SurfaceLayer && !IsPlanteraDefeated)
                return;
            if (!TileRules.IsSolidForFraming(type) || TileRules.IsNotReallySolid(type) || TileRules.IsActuatorBlacklisted(type))
                return;
            if (world.InBounds(i, j - 1) && world.IsActive(i, j - 1))
            {
                ushort aboveType = world.GetTileType(i, j - 1);
                if (TileRules.PreventsActuationUnder(aboveType) || TileRules.IsNonEmptyContainerAt(world, i, j - 1))
                    return;
            }
            if (TileRules.IsNonEmptyContainerAt(world, i, j) || !TileRules.CanKillTile(world, i, j))
                return;

            world.SetInActive(i, j, true);
            TileFraming.FrameNeighborhood(world, i, j);
            TryReleaseBoulderAbove(world, i, j, onTileChanged);
            onTileChanged?.Invoke(i, j);
        }

        /// <summary>Vanilla Wiring.ReActive (RVA 0x16F5710): restores actuated tile WITHOUT entity overlap blocking.</summary>
        public static void ReActive(WorldMap world, int i, int j, Action<int, int> onTileChanged = null)
        {
            if (world == null || !world.InBounds(i, j)) return;
            world.SetInActive(i, j, false);
            TileFraming.FrameNeighborhood(world, i, j);
            onTileChanged?.Invoke(i, j);
        }

        private static void EnqueuePump2x2(List<(int x, int y)> pumpList, int ox, int oy)
        {
            for (int dx = 0; dx < 2; dx++)
                for (int dy = 0; dy < 2; dy++)
                    if (pumpList.Count < MaxPumpTiles) pumpList.Add((ox + dx, oy + dy));
        }

        /// <summary>
        /// Vanilla Wiring.XferWater (RVA 0x16F6820):
        /// Transfers min(inLiquid, 255 - outLiquid) between matching liquid types per wire color.
        /// </summary>
        private static void XferWater(WorldMap world)
        {
            for (int i = 0; i < InletPumpTiles.Count; i++)
            {
                var (ix, iy) = InletPumpTiles[i];
                if (!world.InBounds(ix, iy)) continue;
                int inIdx = world.Index(ix, iy);
                byte inLiquid = world.Liquid[inIdx];
                if (inLiquid <= 0) continue;
                byte inType = world.LiquidType[inIdx];

                for (int j = 0; j < OutletPumpTiles.Count; j++)
                {
                    var (ox, oy) = OutletPumpTiles[j];
                    if (!world.InBounds(ox, oy)) continue;
                    int outIdx = world.Index(ox, oy);
                    byte outLiquid = world.Liquid[outIdx];
                    if (outLiquid == 255) continue;
                    if (outLiquid > 0 && world.LiquidType[outIdx] != inType) continue;

                    int transfer = Math.Min((int)inLiquid, 255 - outLiquid);
                    if (transfer <= 0) continue;

                    inLiquid = (byte)(inLiquid - transfer);
                    world.SetLiquid(ix, iy, inLiquid, inType, markTileDirty: false);
                    world.SetLiquid(ox, oy, (byte)(outLiquid + transfer), inType, markTileDirty: false);

                    TileFraming.FrameNeighborhood(world, ox, oy);
                    world.MarkTileAndNeighborsDirty(ox, oy);
                    world.MarkTileAndNeighborsDirty(ix, iy);

                    if (inLiquid == 0)
                    {
                        TileFraming.FrameNeighborhood(world, ix, iy);
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// Vanilla Wiring.Teleport (RVA 0x16F7C70) &amp; TeleporterHitboxIntersects (0x1707060):
        /// - Overlap guard: abort if |dx| &lt; 3 and dy within [-3, 3]
        /// - 3x3 tile hitbox above each teleporter: [tx, tx + 3] x [-(ty), -(ty - 3)] (48x48 px)
        /// - Same-pass anti-bounce set prevents entity from bouncing back in k=1
        /// - Supports Player (unless BlockPlayerTeleportationForOneIteration) + non-Boss land EnemyEntity &amp; TownNpcEntity.
        /// </summary>
        private static void ExecuteTeleportPair(WorldMap world, Vector2 pad0, Vector2 pad1, PlayerController2D player)
        {
            if (Mathf.Abs(pad0.x - pad1.x) < 3f && Mathf.Abs(pad0.y - pad1.y) <= 3f)
                return;

            Vector2[] pads = { pad0, pad1 };
            for (int k = 0; k < 2; k++)
            {
                Vector2 src = pads[k];
                Vector2 dst = pads[1 - k];
                float deltaX = dst.x - src.x;
                float deltaY = -(dst.y - src.y); // Unity Y is -tileY

                // 3x3 tile hotzone above teleporter top surface: X in [src.x, src.x + 3], Unity Y in [-src.y, -src.y + 3]
                float tpMinX = src.x;
                float tpMaxX = src.x + 3f;
                float tpMinY = -src.y;
                float tpMaxY = -src.y + 3f;

                // 1. Player teleportation
                if (player != null && !player.IsDead && !BlockPlayerTeleportationForOneIteration)
                {
                    int pid = player.GetHashCode();
                    if (!TeleportedEntitiesThisPass.Contains(pid))
                    {
                        Vector3 pPos = player.transform.position;
                        float pMinX = pPos.x - PlayerController2D.HalfWidth;
                        float pMaxX = pPos.x + PlayerController2D.HalfWidth;
                        float pMinY = pPos.y;
                        float pMaxY = pPos.y + PlayerController2D.Height;

                        if (TeleporterHitboxIntersects(tpMinX, tpMaxX, tpMinY, tpMaxY, pMinX, pMaxX, pMinY, pMaxY))
                        {
                            TeleportedEntitiesThisPass.Add(pid);
                            player.transform.position = new Vector3(pPos.x + deltaX, pPos.y + deltaY, pPos.z);
                            DustManager.SpawnColorBurst(player.Center, new Color(0.75f, 0.45f, 1f), 14);
                            SoundManager.Play("Item_6", 0.7f, 0.04f);
                        }
                    }
                }

                // 2. Non-boss land Enemies (lifeMax > 5 && !IsBoss)
                for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
                {
                    var enemy = EnemyEntity.ActiveEnemies[i];
                    if (enemy == null || !enemy.IsAlive || enemy.IsBoss || enemy.MaxHp <= 5)
                        continue;
                    int eid = enemy.GetHashCode();
                    if (TeleportedEntitiesThisPass.Contains(eid))
                        continue;

                    Vector3 ePos = enemy.transform.position;
                    float eMinX = ePos.x - enemy.HalfWidth;
                    float eMaxX = ePos.x + enemy.HalfWidth;
                    float eMinY = ePos.y;
                    float eMaxY = ePos.y + enemy.Height;

                    if (TeleporterHitboxIntersects(tpMinX, tpMaxX, tpMinY, tpMaxY, eMinX, eMaxX, eMinY, eMaxY))
                    {
                        TeleportedEntitiesThisPass.Add(eid);
                        enemy.transform.position = new Vector3(ePos.x + deltaX, ePos.y + deltaY, ePos.z);
                        DustManager.SpawnColorBurst(enemy.Center, new Color(0.75f, 0.45f, 1f), 10);
                    }
                }

                // 3. Town NPCs
                for (int i = 0; i < TownNpcEntity.ActiveTownNpcs.Count; i++)
                {
                    var npc = TownNpcEntity.ActiveTownNpcs[i];
                    if (npc == null) continue;
                    int nid = npc.GetHashCode();
                    if (TeleportedEntitiesThisPass.Contains(nid))
                        continue;

                    Vector3 nPos = npc.transform.position;
                    float nMinX = nPos.x - TownNpcEntity.HalfWidth;
                    float nMaxX = nPos.x + TownNpcEntity.HalfWidth;
                    float nMinY = nPos.y;
                    float nMaxY = nPos.y + TownNpcEntity.Height;

                    if (TeleporterHitboxIntersects(tpMinX, tpMaxX, tpMinY, tpMaxY, nMinX, nMaxX, nMinY, nMaxY))
                    {
                        TeleportedEntitiesThisPass.Add(nid);
                        npc.transform.position = new Vector3(nPos.x + deltaX, nPos.y + deltaY, nPos.z);
                        DustManager.SpawnColorBurst(npc.Center, new Color(0.75f, 0.45f, 1f), 10);
                    }
                }
            }
        }

        private static bool TeleporterHitboxIntersects(
            float aMinX, float aMaxX, float aMinY, float aMaxY,
            float bMinX, float bMaxX, float bMinY, float bMaxY)
        {
            // Inclusive boundary check matching vanilla Rectangle.Union Width <= tp.W + ent.W && Height <= tp.H + ent.H
            return aMinX <= bMaxX && aMaxX >= bMinX && aMinY <= bMaxY && aMaxY >= bMinY;
        }

        private static void ToggleDoorByWire(WorldMap world, int tx, int ty, Action<int, int> onTileChanged)
        {
            if (TempleDoor.IsLocked(world, tx, ty)) return;
            ushort type = world.GetTileType(tx, ty);
            int topY = ty;
            while (topY > 0 && world.IsActive(tx, topY - 1) && world.GetTileType(tx, topY - 1) == type)
                topY--;
            int styleFrame = world.FrameY[world.Index(tx, topY)] / TempleDoor.StyleHeight * TempleDoor.StyleHeight;
            SkipBox(tx, topY, 1, 3);

            if (type == TileID.ClosedDoor)
            {
                if (!world.InBounds(tx + 1, topY + 2)) return;
                for (int dy = 0; dy < 3; dy++)
                {
                    if (world.IsActive(tx + 1, topY + dy)) return;
                    world.SetTile(tx, topY + dy, TileID.OpenDoor, active: true, frameX: 0, frameY: (short)(styleFrame + dy * 18));
                    world.SetTile(tx + 1, topY + dy, TileID.OpenDoor, active: true, frameX: 18, frameY: (short)(styleFrame + dy * 18));
                }
                SoundManager.PlayDoor(true);
            }
            else
            {
                int anchorX = tx;
                if (world.FrameX[world.Index(tx, topY)] % 36 == 18 && world.IsActive(tx - 1, topY) && world.GetTileType(tx - 1, topY) == TileID.OpenDoor)
                    anchorX = tx - 1;
                SkipBox(anchorX, topY, 2, 3);
                for (int dy = 0; dy < 3; dy++)
                {
                    world.ClearTile(anchorX + 1, topY + dy);
                    world.SetTile(anchorX, topY + dy, TileID.ClosedDoor, active: true, frameX: 0, frameY: (short)(styleFrame + dy * 18));
                }
                SoundManager.PlayDoor(false);
            }
            onTileChanged?.Invoke(tx, topY);
        }

        public static List<(int x, int y)> FindPylons(WorldMap world)
        {
            var list = new List<(int x, int y)>();
            if (world == null) return list;
            for (int x = 0; x < world.Width; x++)
            {
                int col = x * world.Height;
                for (int y = 0; y < world.Height; y++)
                {
                    int idx = col + y;
                    if ((world.Flags[idx] & 1) != 0 && world.TileType[idx] == TileID.TeleportationPylon &&
                        (world.FrameX[idx] % 54) == 0 && (world.FrameY[idx] % 72) == 0)
                    {
                        list.Add((x, y));
                    }
                }
            }
            return list;
        }

        private static void SkipWire(int x, int y) => WireSkip.Add(Key(x, y));

        private static void SkipBox(int x0, int y0, int w, int h)
        {
            for (int dx = 0; dx < w; dx++)
                for (int dy = 0; dy < h; dy++)
                    WireSkip.Add(Key(x0 + dx, y0 + dy));
        }

        private static long Key(int x, int y) => ((long)x << 24) | (uint)y;

        private static void UnpackKey(long key, out int x, out int y)
        {
            x = (int)(key >> 24);
            y = (int)(key & 0xFFFFFF);
        }
    }
}
