using System;
using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.Player;
using UnityEngine;

namespace TerrariaMod.World
{
    /// <summary>
    /// Vanilla-aligned 4-color wire BFS pulse propagation, actuators, timers, pumps,
    /// teleporters, and biome Pylon teleportation (Terraria.Wiring & TeleportPylonsSystem).
    /// </summary>
    public static class WiringSystem
    {
        private struct TimerEntry
        {
            public int X;
            public int Y;
            public float Interval;
            public float Accum;
        }

        private static readonly List<TimerEntry> ActiveTimers = new List<TimerEntry>();
        private static readonly HashSet<long> WireSkip = new HashSet<long>();
        private static readonly HashSet<long> VisitedWire = new HashSet<long>();
        private static readonly HashSet<long> ToggledActuators = new HashSet<long>();
        private static readonly Queue<(int x, int y)> Queue = new Queue<(int x, int y)>(256);

        private static readonly List<(int x, int y)> InletPumps = new List<(int x, int y)>(8);
        private static readonly List<(int x, int y)> OutletPumps = new List<(int x, int y)>(8);
        private static readonly List<(int x, int y)> Teleporters = new List<(int x, int y)>(4);
        private static long _lastTeleportTicksUtc;

        public static void ClearTimers()
        {
            ActiveTimers.Clear();
            _lastTeleportTicksUtc = 0;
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
            }
            else if (t == TileID.Timers)
            {
                int idx = world.Index(tx, ty);
                bool turnOn = world.FrameY[idx] == 0;
                world.FrameY[idx] = (short)(turnOn ? 18 : 0);
                world.MarkTileAndNeighborsDirty(tx, ty);
                int style = world.FrameX[idx] / 18;
                float interval = style == 1 ? 3f : (style == 2 ? 5f : 1f);
                SetTimerActive(tx, ty, turnOn, interval);
                SoundManager.PlayMenuTick();
                return;
            }
            else if (t == TileID.PressurePlates || t == TileID.WeightedPressurePlate)
            {
                // Pressure plates fire directly from their tile coordinate
            }

            SoundManager.PlayMenuTick();
            TripWire(world, ox, oy, w, h, player, onTileChanged);
        }

        public static void UpdateTimers(WorldMap world, float dt, PlayerController2D player = null, Action<int, int> onTileChanged = null)
        {
            if (world == null || ActiveTimers.Count == 0) return;
            for (int i = ActiveTimers.Count - 1; i >= 0; i--)
            {
                var e = ActiveTimers[i];
                if (!world.InBounds(e.X, e.Y) || !world.IsActive(e.X, e.Y) ||
                    world.GetTileType(e.X, e.Y) != TileID.Timers || world.FrameY[world.Index(e.X, e.Y)] == 0)
                {
                    ActiveTimers.RemoveAt(i);
                    continue;
                }
                e.Accum += dt;
                if (e.Accum >= e.Interval)
                {
                    e.Accum -= e.Interval;
                    ActiveTimers[i] = e;
                    TripWire(world, e.X, e.Y, 1, 1, player, onTileChanged);
                }
                else
                {
                    ActiveTimers[i] = e;
                }
            }
        }

        private static void SetTimerActive(int x, int y, bool active, float interval)
        {
            for (int i = ActiveTimers.Count - 1; i >= 0; i--)
            {
                if (ActiveTimers[i].X == x && ActiveTimers[i].Y == y)
                {
                    if (!active) ActiveTimers.RemoveAt(i);
                    return;
                }
            }
            if (active)
                ActiveTimers.Add(new TimerEntry { X = x, Y = y, Interval = interval, Accum = 0f });
        }

        public static void TripWire(WorldMap world, int left, int top, int width, int height, PlayerController2D player = null, Action<int, int> onTileChanged = null)
        {
            if (world == null) return;
            WireSkip.Clear();
            ToggledActuators.Clear();
            InletPumps.Clear();
            OutletPumps.Clear();
            Teleporters.Clear();

            for (int dx = 0; dx < width; dx++)
                for (int dy = 0; dy < height; dy++)
                    WireSkip.Add(Key(left + dx, top + dy));

            for (int color = 1; color <= 4; color++)
            {
                VisitedWire.Clear();
                Queue.Clear();
                for (int dx = 0; dx < width; dx++)
                {
                    for (int dy = 0; dy < height; dy++)
                    {
                        int sx = left + dx, sy = top + dy;
                        if (world.HasWire(sx, sy, color))
                        {
                            long k = Key(sx, sy);
                            if (VisitedWire.Add(k))
                                Queue.Enqueue((sx, sy));
                        }
                    }
                }

                while (Queue.Count > 0)
                {
                    var (x, y) = Queue.Dequeue();
                    if (!WireSkip.Contains(Key(x, y)))
                        TriggerTile(world, x, y, player, onTileChanged);

                    TryEnqueue(world, x + 1, y, color);
                    TryEnqueue(world, x - 1, y, color);
                    TryEnqueue(world, x, y + 1, color);
                    TryEnqueue(world, x, y - 1, color);
                }
            }

            TransferPumpLiquids(world);
            if (player != null && Teleporters.Count >= 2)
                TryTeleportPlayer(world, player);
        }

        private static void TryEnqueue(WorldMap world, int nx, int ny, int color)
        {
            if (!world.InBounds(nx, ny) || !world.HasWire(nx, ny, color)) return;
            if (VisitedWire.Add(Key(nx, ny)))
                Queue.Enqueue((nx, ny));
        }

        private static bool DoesEntityOverlapTile(PlayerController2D player, int x, int y)
        {
            if (player != null)
            {
                Vector3 p = player.transform.position;
                float pLeft = p.x - PlayerController2D.HalfWidth + 0.04f;
                float pRight = p.x + PlayerController2D.HalfWidth - 0.04f;
                float pBot = p.y + 0.02f;
                float pTop = p.y + PlayerController2D.Height - 0.02f;
                if (pRight > x && pLeft < x + 1f && pTop > -(y + 1f) && pBot < -y)
                    return true;
            }
            return false;
        }

        private static void TriggerTile(WorldMap world, int x, int y, PlayerController2D player, Action<int, int> onTileChanged)
        {
            if (!world.IsActive(x, y)) return;

            if (world.HasActuator(x, y) && TileRules.IsSolidForFraming(world.GetTileType(x, y)))
            {
                if (ToggledActuators.Add(Key(x, y)))
                {
                    bool currentlyInActive = world.IsInActive(x, y);
                    // Vanilla Wiring.ReActive: never re-solidify an actuated tile while player overlaps it
                    if (!(currentlyInActive && DoesEntityOverlapTile(player, x, y)))
                    {
                        world.SetInActive(x, y, !currentlyInActive);
                        onTileChanged?.Invoke(x, y);
                    }
                }
            }

            ushort t = world.GetTileType(x, y);
            if (t == TileID.ClosedDoor || t == TileID.OpenDoor)
            {
                ToggleDoorByWire(world, x, y, onTileChanged);
            }
            else if (t == TileID.Torches)
            {
                int idx = world.Index(x, y);
                world.FrameX[idx] = (short)(world.FrameX[idx] >= 66 ? world.FrameX[idx] - 66 : world.FrameX[idx] + 66);
                world.MarkTileAndNeighborsDirty(x, y);
                onTileChanged?.Invoke(x, y);
            }
            else if (t == TileID.InletPump)
            {
                int ox = x - ((world.FrameX[world.Index(x, y)] / 18) % 2);
                int oy = y - ((world.FrameY[world.Index(x, y)] / 18) % 2);
                SkipBox(ox, oy, 2, 2);
                if (InletPumps.Count < 20) InletPumps.Add((ox, oy));
            }
            else if (t == TileID.OutletPump)
            {
                int ox = x - ((world.FrameX[world.Index(x, y)] / 18) % 2);
                int oy = y - ((world.FrameY[world.Index(x, y)] / 18) % 2);
                SkipBox(ox, oy, 2, 2);
                if (OutletPumps.Count < 20) OutletPumps.Add((ox, oy));
            }
            else if (t == TileID.Teleporter)
            {
                int ox = x - ((world.FrameX[world.Index(x, y)] / 18) % 3);
                SkipBox(ox, y, 3, 1);
                if (Teleporters.Count < 4) Teleporters.Add((ox, y));
            }
        }

        private static void ToggleDoorByWire(WorldMap world, int tx, int ty, Action<int, int> onTileChanged)
        {
            ushort type = world.GetTileType(tx, ty);
            int topY = ty;
            while (topY > 0 && world.IsActive(tx, topY - 1) && world.GetTileType(tx, topY - 1) == type)
                topY--;
            SkipBox(tx, topY, 1, 3);

            if (type == TileID.ClosedDoor)
            {
                if (!world.InBounds(tx + 1, topY + 2)) return;
                for (int dy = 0; dy < 3; dy++)
                {
                    if (world.IsActive(tx + 1, topY + dy)) return;
                    world.SetTile(tx, topY + dy, TileID.OpenDoor, active: true, frameX: 0, frameY: (short)(dy * 18));
                    world.SetTile(tx + 1, topY + dy, TileID.OpenDoor, active: true, frameX: 18, frameY: (short)(dy * 18));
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
                    world.SetTile(anchorX, topY + dy, TileID.ClosedDoor, active: true, frameX: 0, frameY: (short)(dy * 18));
                }
                SoundManager.PlayDoor(false);
            }
            onTileChanged?.Invoke(tx, topY);
        }

        private static void TransferPumpLiquids(WorldMap world)
        {
            if (InletPumps.Count == 0 || OutletPumps.Count == 0) return;
            for (int i = 0; i < InletPumps.Count; i++)
            {
                var (ix, iy) = InletPumps[i];
                for (int dx = 0; dx < 2; dx++)
                {
                    for (int dy = 0; dy < 2; dy++)
                    {
                        int inIdx = world.Index(ix + dx, iy + dy);
                        byte amt = world.Liquid[inIdx];
                        if (amt == 0) continue;
                        byte lType = world.LiquidType[inIdx];
                        for (int o = 0; o < OutletPumps.Count && amt > 0; o++)
                        {
                            var (ox, oy) = OutletPumps[o];
                            int outIdx = world.Index(ox + dx, oy + dy);
                            if (world.Liquid[outIdx] > 0 && world.LiquidType[outIdx] != lType) continue;
                            int room = 255 - world.Liquid[outIdx];
                            int move = Math.Min(amt, room);
                            if (move <= 0) continue;
                            world.Liquid[inIdx] -= (byte)move;
                            if (world.Liquid[inIdx] == 0) world.LiquidType[inIdx] = 0;
                            world.Liquid[outIdx] += (byte)move;
                            world.LiquidType[outIdx] = lType;
                            amt -= (byte)move;
                            world.MarkTileAndNeighborsDirty(ix + dx, iy + dy);
                            world.MarkTileAndNeighborsDirty(ox + dx, oy + dy);
                        }
                    }
                }
            }
        }

        private static void TryTeleportPlayer(WorldMap world, PlayerController2D player)
        {
            long nowTicks = DateTime.UtcNow.Ticks;
            if (nowTicks - _lastTeleportTicksUtc < TimeSpan.FromSeconds(0.45).Ticks)
                return;

            int ptx = WorldMap.WorldToTileX(player.Center.x);
            int pty = WorldMap.WorldToTileY(player.transform.position.y + 0.1f);
            int fromIdx = -1;
            for (int i = 0; i < Teleporters.Count; i++)
            {
                var (tx, ty) = Teleporters[i];
                if (ptx >= tx - 1 && ptx <= tx + 3 && Math.Abs(pty - ty) <= 3)
                {
                    fromIdx = i;
                    break;
                }
            }
            if (fromIdx < 0) return;
            int toIdx = (fromIdx == 0) ? 1 : 0;
            var (dstX, dstY) = Teleporters[toIdx];
            _lastTeleportTicksUtc = nowTicks;
            player.transform.position = new Vector3(dstX + 1.5f, -dstY + 0.1f, -0.1f);
            DustManager.SpawnColorBurst(player.Center, new Color(0.75f, 0.45f, 1f), 14);
            SoundManager.Play("Item_6", 0.7f, 0.04f);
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

        private static void SkipBox(int x0, int y0, int w, int h)
        {
            for (int dx = 0; dx < w; dx++)
                for (int dy = 0; dy < h; dy++)
                    WireSkip.Add(Key(x0 + dx, y0 + dy));
        }

        private static long Key(int x, int y) => ((long)x << 24) | (uint)y;
    }
}
