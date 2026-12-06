using System;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.Player;
using UnityEngine;

namespace TerrariaMod.World
{
    public static partial class WiringSystem
    {
        // =====================================================================
        // 4. TRAPS (137), GEYSER (443), STATUES (105), LANDMINE (210)
        // =====================================================================

        private static void TryReleaseBoulderAbove(WorldMap world, int i, int j, Action<int, int> onTileChanged)
        {
            if (world == null || !world.InBounds(i, j - 1) || !world.IsActive(i, j - 1) ||
                world.GetTileType(i, j - 1) != TileID.Boulder)
                return;

            int idx = world.Index(i, j - 1);
            int ox = i - ((world.FrameX[idx] / 18) % 2);
            int oy = (j - 1) - ((world.FrameY[idx] / 18) % 2);
            // Release the 2x2 boulder once either supporting block below it is no longer solid
            if (TileRules.IsSolid(world, ox, oy + 2) && TileRules.IsSolid(world, ox + 1, oy + 2))
                return;

            for (int dx = 0; dx < 2; dx++)
                for (int dy = 0; dy < 2; dy++)
                {
                    int bx = ox + dx, by = oy + dy;
                    if (world.InBounds(bx, by) && world.IsActive(bx, by) && world.GetTileType(bx, by) == TileID.Boulder)
                    {
                        world.ClearTile(bx, by);
                        TileFraming.FrameNeighborhood(world, bx, by);
                        onTileChanged?.Invoke(bx, by);
                    }
                }

            Vector2 spawnPos = new Vector2(WorldMap.TileToWorldX(ox) + 0.5f, WorldMap.TileToWorldY(oy) - 0.5f);
            DustManager.SpawnTileDust(ox, oy, TileID.Stone, 10);
            if (TrapProjectileManager != null)
            {
                int damage = GameDifficultyLevel.FromWorldGameMode(world.GameMode) switch
                {
                    GameDifficultyLevel.Master => 210,
                    GameDifficultyLevel.Expert => 140,
                    _ => 70
                };
                TrapProjectileManager.SpawnHostileProjectile(ProjectileID.Boulder, spawnPos, new Vector2(0f, -2f), damage);
            }
        }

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

            if (style == 0 && TrapProjectileManager != null)
            {
                int damage = GameDifficultyLevel.FromWorldGameMode(world.GameMode) switch
                {
                    GameDifficultyLevel.Master => 120,
                    GameDifficultyLevel.Expert => 80,
                    _ => 40
                };
                TrapProjectileManager.SpawnHostileProjectile(ProjectileID.PoisonDart, spawnPos, Vector2.right * (dir * 45f), damage);
                return;
            }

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
            if (style == 17)
                TryDropBombFromStatue(world, center);
        }

        private static void TryDropBombFromStatue(WorldMap world, Vector2 center)
        {
            var worldController = UnityEngine.Object.FindAnyObjectByType<TerrariaWorldController>();
            if (worldController == null || worldController.World != world) return;
            int nearbyBombs = 0;
            foreach (var item in WorldItemDrop.ActiveDrops)
                if (item != null && item.ItemId == ItemID.Bomb && Vector2.Distance(center, item.transform.position) <= 18.75f)
                    nearbyBombs += item.Stack;
            if (nearbyBombs < 3) worldController.SpawnDrop(ItemID.Bomb, 1, center);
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
            TileFraming.FrameNeighborhood(world, cx, cy);

            Vector2 center = new Vector2(WorldMap.TileToWorldX(cx), WorldMap.TileToWorldY(cy));
            DustManager.SpawnExplosion(center, 16.25f, new Color(1f, 0.55f, 0.15f), new Color(0.42f, 0.42f, 0.42f));
            var worldController = UnityEngine.Object.FindAnyObjectByType<TerrariaWorldController>();
            ProjectileEntity.BlastTerrain(world, center, 10f, player, worldController != null && worldController.World == world ? worldController : null);
            onTileChanged?.Invoke(cx, cy);
            const float damageExtent = 8.125f;
            if (player != null && Mathf.Abs(player.Center.x - center.x) < damageExtent + PlayerController2D.HalfWidth &&
                Mathf.Abs(player.Center.y - center.y) < damageExtent + PlayerController2D.Height * 0.5f)
                player.HurtPlayer(500, player.Center.x >= center.x ? 10f : -10f, 7f, PlayerDeathReason.ByProjectile("炸药"));
            for (int i = EnemyEntity.ActiveEnemies.Count - 1; i >= 0; i--)
            {
                var enemy = EnemyEntity.ActiveEnemies[i];
                if (enemy != null && enemy.IsAlive && Mathf.Abs(enemy.Center.x - center.x) < damageExtent + enemy.HalfWidth &&
                    Mathf.Abs(enemy.Center.y - center.y) < damageExtent + enemy.Height * 0.5f)
                    enemy.TakeDamage(500, enemy.Center.x >= center.x ? 1f : -1f, 10f, false);
            }
            SoundManager.Play("Item_14", 0.75f, 0.06f);
        }
    }
}
