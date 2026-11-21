using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;

namespace TerrariaMod.World
{
    /// <summary>
    /// Builds a dedicated Minecart 1:1 test world ("MinecartTest", 600x240) with 6 isolated track zones:
    /// A: Flat rail + default BumperEnd stops (spawn west)
    /// B: OpenEnd exit -> OnWrongGround braking & auto-dismount (west)
    /// C: Jump gap & ground pit test (far west)
    /// D: +45/-45 continuous slope climb & descent valley (east)
    /// E: W/S fork junction + elevated Grapple-to-track rail (east)
    /// F: BouncyEnd rebound + hammer-pound endpoint cycling (far east)
    /// </summary>
    public static class MinecartTestWorldBuilder
    {
        public static WorldMap Build(ItemDatabase itemDb = null)
        {
            const int w = 600;
            const int h = 240;
            const int groundY = 90;
            int cx = 300;

            var world = new WorldMap(w, h)
            {
                WorldName = "MinecartTest",
                WorldId = 6061,
                SurfaceLayer = groundY,
                RockLayer = 140,
                SpawnX = cx,
                SpawnY = groundY - 1,
                DayTime = true,
                Time = 27000.0,
            };

            // 1. Solid ground terrain across the entire world width
            for (int x = 0; x < w; x++)
            {
                world.SetTile(x, groundY, TileID.Grass, active: true);
                for (int y = groundY + 1; y < 140; y++)
                    world.SetTile(x, y, TileID.Dirt, active: true);
                for (int y = 140; y < h; y++)
                    world.SetTile(x, y, TileID.Stone, active: true);
            }

            // World boundaries
            for (int y = 0; y < h; y++)
            {
                world.SetTile(0, y, TileID.Stone, active: true);
                world.SetTile(w - 1, y, TileID.Stone, active: true);
            }

            // Spawn supply chest right beside player (cx + 1, groundY - 2)
            var chest = new WorldChest
            {
                X = cx + 1,
                Y = groundY - 2,
                Name = "矿车测试补给箱",
            };
            for (int dx = 0; dx < 2; dx++)
                for (int dy = 0; dy < 2; dy++)
                    world.SetTile(cx + 1 + dx, groundY - 2 + dy, TileID.Containers, active: true, frameX: (short)(dx * 18), frameY: (short)(dy * 18));
            chest.AddItem(ItemID.WoodenHammer, 1, 0, itemDb);
            chest.AddItem(ItemID.GrapplingHook, 1, 0, itemDb);
            chest.AddItem(ItemID.MinecartTrack, 200, 0, itemDb);
            chest.AddItem(ItemID.CopperPickaxe, 1, 0, itemDb);
            chest.AddItem(ItemID.Torch, 99, 0, itemDb);
            world.Chests.Add(chest);

            // Helper to lay flat rail + re-frame
            void LayTrack(int x, int y, byte endMode = MinecartSystem.EndpointBumper)
            {
                world.SetTile(x, y, TileID.MinecartTrack, active: true, frameX: 18, frameY: 0);
                world.SetTileShape(x, y, false, endMode);
            }

            // Zone A: Spawn West Flat Rail + Default BumperEnd (cx - 18 .. cx - 2)
            for (int x = cx - 18; x <= cx - 2; x++)
                LayTrack(x, groundY - 1);

            // Zone B: OpenEnd exit -> OnWrongGround braking & auto-dismount (cx - 38 .. cx - 22)
            // Left end (cx - 38) is EndpointOpen (2); cx - 50 .. cx - 39 is flat grass landing zone
            for (int x = cx - 38; x <= cx - 22; x++)
                LayTrack(x, groundY - 1, x == cx - 38 ? MinecartSystem.EndpointOpen : MinecartSystem.EndpointBumper);

            // Zone C: Jump Gap & Ground Pit (cx - 64 .. cx - 44)
            // Right rail (cx - 50 .. cx - 44), 3-tile pit (cx - 53 .. cx - 51), Left rail (cx - 64 .. cx - 54)
            for (int x = cx - 50; x <= cx - 44; x++)
                LayTrack(x, groundY - 1, x == cx - 50 ? MinecartSystem.EndpointOpen : MinecartSystem.EndpointBumper);
            for (int x = cx - 53; x <= cx - 51; x++)
            {
                world.SetTile(x, groundY, 0, active: false);
                world.SetTile(x, groundY + 1, 0, active: false);
                world.SetTile(x, groundY + 2, 0, active: false);
                world.SetTile(x, groundY + 3, TileID.Dirt, active: true);
            }
            for (int x = cx - 64; x <= cx - 54; x++)
                LayTrack(x, groundY - 1, x == cx - 54 ? MinecartSystem.EndpointOpen : MinecartSystem.EndpointBumper);

            // Zone D: +45/-45 Sloped Rollercoaster & Valley (cx + 4 .. cx + 30)
            for (int x = cx + 4; x <= cx + 7; x++)
                LayTrack(x, groundY - 1, x == cx + 4 ? MinecartSystem.EndpointOpen : MinecartSystem.EndpointBumper);
            for (int i = 0; i < 6; i++)
                LayTrack(cx + 8 + i, groundY - 2 - i); // '/' up-right
            for (int x = cx + 14; x <= cx + 17; x++)
                LayTrack(x, groundY - 7);               // flat summit
            for (int i = 0; i < 6; i++)
                LayTrack(cx + 18 + i, groundY - 6 + i); // '\' down-right
            for (int x = cx + 24; x <= cx + 30; x++)
                LayTrack(x, groundY - 1);               // valley flat + BumperEnd at cx + 30

            // Zone E: W/S Fork Junction (cx + 34 .. cx + 52) + Elevated Grapple Rail (cx + 46 .. cx + 56, y = groundY - 8)
            for (int x = cx + 34; x <= cx + 52; x++)
                LayTrack(x, groundY - 1);
            // Upper branch splitting off at cx + 39
            LayTrack(cx + 39, groundY - 2);
            LayTrack(cx + 40, groundY - 3);
            LayTrack(cx + 41, groundY - 4);
            for (int x = cx + 42; x <= cx + 50; x++)
                LayTrack(x, groundY - 4);
            // Elevated grapple-target track
            for (int x = cx + 46; x <= cx + 56; x++)
                LayTrack(x, groundY - 8);

            // Zone F: BouncyEnd & Hammer-Cycle Zone (cx + 58 .. cx + 74)
            for (int x = cx + 58; x <= cx + 74; x++)
                LayTrack(x, groundY - 1, x == cx + 74 ? MinecartSystem.EndpointBouncy : MinecartSystem.EndpointBumper);

            // Torches & background markers across the test track span so every zone is brightly lit
            for (int x = cx - 64; x <= cx + 74; x += 8)
                world.SetTile(x, groundY - 3, TileID.Torches, active: true, frameX: 0, frameY: 0);

            // Re-frame every track tile & torch
            for (int x = cx - 66; x <= cx + 76; x++)
            {
                for (int y = groundY - 10; y <= groundY; y++)
                {
                    if (world.InBounds(x, y) && world.IsActive(x, y))
                        TileFraming.FrameTile(world, x, y);
                }
            }

            return world;
        }

        public static void GrantTestKit(InventoryModel inv)
        {
            if (inv == null) return;
            EnsureHotbarItem(inv, 0, ItemID.CopperPickaxe, 1);
            EnsureHotbarItem(inv, 1, ItemID.WoodenHammer, 1);
            EnsureHotbarItem(inv, 2, ItemID.GrapplingHook, 1);
            EnsureHotbarItem(inv, 3, ItemID.MinecartTrack, 200);
            EnsureHotbarItem(inv, 4, ItemID.Torch, 99);
        }

        private static void EnsureHotbarItem(InventoryModel inv, int slot, int itemId, int stack)
        {
            for (int i = 0; i < InventoryModel.MainSlotCount; i++)
            {
                if (inv.GetSlot(i).itemId == itemId)
                    return;
            }
            if (inv.GetSlot(slot).IsEmpty)
                inv.SetSlot(slot, new InventorySlot { itemId = itemId, stack = stack });
            else
                inv.AddItem(itemId, stack);
        }
    }
}
