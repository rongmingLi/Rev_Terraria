using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace TerrariaMod.Player
{
    public partial class PlayerInteraction
    {

        private void TryMineTile(ItemDefinition tool, int tx, int ty)
        {
            if (!TileRules.CanKillTile(_world, tx, ty)) return;
            ushort type = _world.GetTileType(tx, ty);
            if (type == TileID.PlanteraBulb)
            {
                if (tool.pick > 0) TryActivateJungleBulb(tx, ty);
                return;
            }
            if (tool.pick > 0 && DungeonHabitat.TryBreakCrackedBrick(_world, tx, ty))
            {
                SoundManager.PlayDig(true);
                _worldCtrl.NotifyLightingChangedAround(tx, ty);
                return;
            }

            // Data-driven tool requirement (Tiles.json axe / hammer / pick)
            bool isTree = TileRules.IsAxeTile(type);
            bool isHammerTarget = TileRules.IsHammerTile(type);
            int power = isHammerTarget ? tool.hammer : (isTree ? tool.axe * 5 : tool.pick);
            if (power < TileRules.GetRequiredPickPower(type) || power <= 0)
                return;

            int maxDamage = TileRules.GetTileMaxDamage(type);
            int totalDamage = AddHitTileDamage(tx, ty, power, maxDamage);
            bool metallic = type == TileID.Stone || type == TileID.Iron || type == TileID.Copper || type == TileID.Silver || type == TileID.Gold || type == TileID.Containers || type == TileID.Anvils || type == TileID.Furnaces;
            SoundManager.PlayDig(metallic);
            DustManager.SpawnTileDust(tx, ty, type, totalDamage >= maxDamage ? 10 : 4);
            if (totalDamage < maxDamage)
                return;

            ClearHitTileAt(tx, ty);
            KillTileInternal(tx, ty, isTree, type);
            _worldCtrl.NotifyLightingChangedAround(tx, ty);
        }

        internal bool BreakTileFromExplosion(WorldMap world, int tx, int ty)
        {
            if (_world != world || _worldCtrl == null || !TileRules.CanKillTile(world, tx, ty)) return false;
            ushort type = world.GetTileType(tx, ty);
            if (type == TileID.PlanteraBulb)
            {
                TryActivateJungleBulb(tx, ty);
                return true;
            }
            ClearHitTileAt(tx, ty);
            DustManager.SpawnTileDust(tx, ty, type, TileRules.IsSolid(world, tx, ty) ? 5 : 3);
            KillTileInternal(tx, ty, TileRules.IsAxeTile(type), type, fromExplosion: true);
            return true;
        }

        private void KillTileInternal(int tx, int ty, bool isTree, ushort type, bool fromExplosion = false)
        {
            if (isTree && WorldEvolution.IsVerticalTreeTile(type))
            {
                FellTreeFrom(tx, ty, type);
                return;
            }

            if (TileRules.GetMultiTileSize(type, out int mw, out int mh, out _, out _) ||
                (type == TileID.SmallPiles && _world.FrameY[_world.Index(tx, ty)] >= 18))
            {
                if (type == TileID.SmallPiles) { mw = 2; mh = 1; }
                int idx = _world.Index(tx, ty);
                int mDropId = fromExplosion
                    ? TileRules.GetExplosionDropItemForTile(type, _world.FrameX[idx], _world.FrameY[idx])
                    : TileRules.GetDropItemForTile(type, _world.FrameX[idx], _world.FrameY[idx]);
                int dx = (_world.FrameX[idx] / 18) % mw;
                int dy = type is TileID.Chairs or TileID.Toilets
                    ? (_world.FrameY[idx] % 40) / 18
                    : (_world.FrameY[idx] / 18) % mh;
                int startX = tx - dx;
                int startY = ty - dy;
                short originFx = _world.InBounds(startX, startY) ? _world.FrameX[_world.Index(startX, startY)] : (short)0;
                short originFy = _world.InBounds(startX, startY) ? _world.FrameY[_world.Index(startX, startY)] : (short)0;
                for (int iy = 0; iy < mh; iy++)
                {
                    for (int ix = 0; ix < mw; ix++)
                    {
                        int gx = startX + ix;
                        int gy = startY + iy;
                        if (_world.InBounds(gx, gy) && _world.IsActive(gx, gy) && _world.GetTileType(gx, gy) == type)
                        {
                            _world.ClearTile(gx, gy);
                            TileFraming.FrameNeighborhood(_world, gx, gy);
                        }
                    }
                }
                for (int ix = 0; ix < mw; ix++)
                    CheckTileSurvivalCascade(startX + ix, startY);

                if (type == TileID.Containers || type == TileID.Containers2)
                    _world.RemoveChest(startX, startY);
                if (type == TileID.Pots)
                {
                    Vector2 pos = new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty));
                    int roll = Random.Range(0, 4);
                    if (DungeonHabitat.IsUnsafeWall(_world.GetWallType(startX, startY)) && Random.Range(0, 40) == 0)
                        _worldCtrl.SpawnDrop(ItemID.GoldenKey, 1, pos);
                    else if (roll == 0) _worldCtrl.SpawnDrop(ItemID.Torch, Random.Range(3, 8), pos);
                    else if (roll == 1) _worldCtrl.SpawnDrop(ItemID.WoodenArrow, Random.Range(6, 15), pos);
                    else if (roll == 2) _worldCtrl.SpawnDrop(ItemID.LesserHealingPotion, 1, pos);
                    else _worldCtrl.SpawnDrop(ItemID.SilverCoin, Random.Range(1, 4), pos);
                }
                else if (type == TileID.LargePiles2 && originFx == 17 * 54 && originFy == 0)
                {
                    // Vanilla Enchanted Sword Shrine (style 17): 2% Terragrim, 98% Enchanted Sword
                    Vector2 pos = new Vector2(WorldMap.TileToWorldX(startX + 1), WorldMap.TileToWorldY(startY + 1));
                    int swordDrop = Random.Range(0, 50) == 0 ? ItemID.Terragrim : ItemID.EnchantedSword;
                    _worldCtrl.SpawnDrop(swordDrop, 1, pos);
                }
                else if (mDropId > 0 && type != TileID.LargePiles && type != TileID.LargePiles2 && type != TileID.SmallPiles)
                {
                    _worldCtrl.SpawnDrop(mDropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
                }
                return;
            }

            // The pickaxe can strip grass before removing its base tile. Explosions remove the whole tile.
            if (!fromExplosion && type is TileID.Grass or TileID.CorruptGrass or TileID.CrimsonGrass or TileID.HallowedGrass)
            {
                _world.SetTile(tx, ty, TileID.Dirt, active: true);
                TileFraming.FrameNeighborhood(_world, tx, ty);
                CheckTileSurvivalCascade(tx, ty);
                return;
            }
            if (!fromExplosion && type is TileID.JungleGrass or TileID.MushroomGrass)
            {
                _world.SetTile(tx, ty, TileID.Mud, active: true);
                TileFraming.FrameNeighborhood(_world, tx, ty);
                CheckTileSurvivalCascade(tx, ty);
                return;
            }

            if (type == TileID.RollingCactus)
            {
                float pushDir = WorldMap.TileToWorldX(tx) >= _player.Center.x ? 1f : -1f;
                TryTriggerRollingCactus(tx, ty, pushDir);
                return;
            }
            if (type == TileID.AntlionLarva)
            {
                TryTriggerAntlionLarva(tx, ty);
                return;
            }

            int index = _world.Index(tx, ty);
            int dropId = fromExplosion
                ? TileRules.GetExplosionDropItemForTile(type, _world.FrameX[index], _world.FrameY[index])
                : TileRules.GetDropItemForTile(type, _world.FrameX[index], _world.FrameY[index]);
            _world.ClearTile(tx, ty);
            TileFraming.FrameNeighborhood(_world, tx, ty);

            if (type == TileID.Hive)
            {
                // KillTile_GetItemDrops (0x1894c5c): honey replaces the item drop.
                if (Random.Range(0, 3) == 0)
                {
                    _world.SetLiquid(tx, ty, 255, LiquidSim.LiquidHoney);
                    dropId = 0;
                }
                else if (_enemyMgr != null && Random.Range(0, 2) == 0)
                {
                    int bees = Random.Range(0, 3) == 0 ? 2 : 1;
                    Vector2 position = new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty));
                    for (int n = 0; n < bees; n++)
                        _enemyMgr.SpawnNpcById(Random.Range(0, 2) == 0 ? NPCID.Bee : NPCID.BeeSmall, position);
                }
            }
            else if ((type == TileID.Hellstone && ty > _world.Height - 200) ||
                     (type == TileID.CrispyHoneyBlock && _world.GameMode is 1 or 2 && Random.Range(0, 2) == 0))
            {
                _world.SetLiquid(tx, ty, 128, LiquidSim.LiquidLava);
            }

            if (dropId > 0)
                _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
            if (type == TileID.MushroomPlants && Random.value < 0.025f)
                _worldCtrl.SpawnDrop(ItemID.MushroomGrassSeeds, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));

            CheckTileSurvivalCascade(tx, ty);
        }

        internal void TryCollapseFallingTilesAbove(int tx, int emptyY)
        {
            if (_world == null || !_world.InBounds(tx, emptyY)) return;
            if (_world.IsActive(tx, emptyY) && TileRules.IsSolid(_world, tx, emptyY)) return;

            int delayStep = 0;
            int minCollapsedY = int.MaxValue;
            int maxCollapsedY = int.MinValue;
            for (int y = emptyY - 1; y >= 2; y--)
            {
                if (!_world.IsActive(tx, y)) break;
                ushort t = _world.GetTileType(tx, y);
                if (!TileRules.IsFallingTile(t)) break;

                // Vanilla protection: do not drop sand supporting chests, altars, trees, or cacti
                if (!TileRules.CanKillTile(_world, tx, y)) break;
                if (_world.InBounds(tx, y - 1) && _world.IsActive(tx, y - 1) && _world.GetTileType(tx, y - 1) == TileID.Cactus)
                    break;

                _world.ClearTile(tx, y);
                TileFraming.FrameNeighborhood(_world, tx, y);
                if (y < minCollapsedY) minCollapsedY = y;
                if (y > maxCollapsedY) maxCollapsedY = y;

                int projId = TileRules.GetFallingProjectileId(t);
                Vector2 spawnPos = new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(y));
                if (WiringSystem.TrapProjectileManager != null)
                {
                    WiringSystem.TrapProjectileManager.SpawnHostileProjectile(
                        projId, spawnPos, new Vector2(0f, -1.5f - Mathf.Min(delayStep * 0.15f, 3f)), 15);
                }
                else
                {
                    // Fallback if no projectile manager: settle straight down cleanly
                    int landY = emptyY;
                    while (landY + 1 < _world.Height - 2 && !TileRules.IsSolid(_world, tx, landY + 1)) landY++;
                    _world.SetTile(tx, landY, t, active: true);
                    TileFraming.FrameNeighborhood(_world, tx, landY);
                    if (landY > maxCollapsedY) maxCollapsedY = landY;
                }
                delayStep++;
            }

            if (delayStep > 0)
                _worldCtrl?.NotifyLightingChangedRange(tx, tx, minCollapsedY, maxCollapsedY);
        }

        internal bool TryTriggerRollingCactus(int tx, int ty, float pushDir)
        {
            if (_world == null || !_world.InBounds(tx, ty) || !_world.IsActive(tx, ty) ||
                _world.GetTileType(tx, ty) != TileID.RollingCactus)
                return false;

            int idx = _world.Index(tx, ty);
            int ox = tx - ((_world.FrameX[idx] / 18) % 2);
            int oy = ty - ((_world.FrameY[idx] / 18) % 2);
            for (int dx = 0; dx < 2; dx++)
            {
                for (int dy = 0; dy < 2; dy++)
                {
                    int bx = ox + dx, by = oy + dy;
                    if (_world.InBounds(bx, by) && _world.IsActive(bx, by) && _world.GetTileType(bx, by) == TileID.RollingCactus)
                    {
                        _world.ClearTile(bx, by);
                        TileFraming.FrameNeighborhood(_world, bx, by);
                    }
                }
            }

            Vector2 spawnPos = new Vector2(WorldMap.TileToWorldX(ox) + 0.5f, WorldMap.TileToWorldY(oy) - 0.5f);
            DustManager.SpawnTileDust(ox, oy, TileID.Cactus, 10);
            if (WiringSystem.TrapProjectileManager != null)
            {
                int dmg = GameDifficultyLevel.FromWorldGameMode(_world.GameMode) switch
                {
                    GameDifficultyLevel.Master => 105,
                    GameDifficultyLevel.Expert => 70,
                    _ => 35
                };
                float dir = Mathf.Abs(pushDir) < 0.01f ? (Random.value < 0.5f ? -1f : 1f) : Mathf.Sign(pushDir);
                WiringSystem.TrapProjectileManager.SpawnHostileProjectile(
                    ProjectileID.RollingCactus, spawnPos, new Vector2(dir * 9.5f, 3.5f), dmg);
            }
            return true;
        }

        internal bool TryTriggerAntlionLarva(int tx, int ty)
        {
            if (_world == null || !_world.InBounds(tx, ty) || !_world.IsActive(tx, ty) ||
                _world.GetTileType(tx, ty) != TileID.AntlionLarva)
                return false;

            int idx = _world.Index(tx, ty);
            int ox = tx - ((_world.FrameX[idx] / 18) % 2);
            int oy = ty - ((_world.FrameY[idx] / 18) % 2);
            for (int dx = 0; dx < 2; dx++)
            {
                for (int dy = 0; dy < 2; dy++)
                {
                    int bx = ox + dx, by = oy + dy;
                    if (_world.InBounds(bx, by) && _world.IsActive(bx, by) && _world.GetTileType(bx, by) == TileID.AntlionLarva)
                    {
                        _world.ClearTile(bx, by);
                        TileFraming.FrameNeighborhood(_world, bx, by);
                    }
                }
            }

            Vector2 spawnPos = new Vector2(WorldMap.TileToWorldX(ox) + 0.5f, WorldMap.TileToWorldY(oy + 1));
            DustManager.SpawnTileDust(ox, oy, TileID.HardenedSand, 8);
            WiringSystem.TrapProjectileManager?.SpawnNpcById(NPCID.LarvaeAntlion, spawnPos);
            return true;
        }

        private void CascadeCutHangingVinesBelow(int tx, int startY)
        {
            if (_world == null) return;
            for (int y = startY + 1; y < _world.Height - 2; y++)
            {
                if (!_world.InBounds(tx, y) || !_world.IsActive(tx, y)) break;
                ushort vt = _world.GetTileType(tx, y);
                if (!TileFraming.IsVineTile(vt)) break;

                int vIdx = _world.Index(tx, y);
                int dropId = TileRules.GetDropItemForTile(vt, _world.FrameX[vIdx], _world.FrameY[vIdx]);
                _world.ClearTile(tx, y);
                TileFraming.FrameNeighborhood(_world, tx, y);
                DustManager.SpawnTileDust(tx, y, vt, 4);
                if (dropId > 0 && _worldCtrl != null)
                    _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(y)));
            }
        }

        private void CheckTileSurvivalCascade(int tx, int ty)
        {
            // Check prop directly above (plants, saplings, bottles, etc.)
            if (_world.InBounds(tx, ty - 1) && _world.IsActive(tx, ty - 1))
            {
                ushort above = _world.GetTileType(tx, ty - 1);
                bool supported = TileRules.IsShelfProp(above)
                    ? TileRules.SupportsShelfProp(_world, tx, ty)
                    : TileRules.IsSolid(_world, tx, ty);
                if (TileRules.IsGroundAnchoredProp(above) && !supported)
                {
                    int aboveIdx = _world.Index(tx, ty - 1);
                    int dropId = TileRules.GetDropItemForTile(above, _world.FrameX[aboveIdx], _world.FrameY[aboveIdx]);
                    _world.ClearTile(tx, ty - 1);
                    TileFraming.FrameNeighborhood(_world, tx, ty - 1);
                    if (dropId > 0)
                        _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty - 1)));
                    if (above == TileID.MushroomPlants && Random.value < 0.025f)
                        _worldCtrl.SpawnDrop(ItemID.MushroomGrassSeeds, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty - 1)));
                }
                else if (above == TileID.RollingCactus && !TileRules.IsSolid(_world, tx, ty))
                {
                    float pushDir = _player != null && WorldMap.TileToWorldX(tx) >= _player.Center.x ? 1f : -1f;
                    TryTriggerRollingCactus(tx, ty - 1, pushDir);
                }
                else if (above == TileID.AntlionLarva && !TileRules.IsSolid(_world, tx, ty))
                {
                    TryTriggerAntlionLarva(tx, ty - 1);
                }
            }

            // Falling gravity blocks (Sand / Ebonsand / Crimsand / Pearlsand / Silt / Slush) collapse into falling projectiles
            if (!_world.IsActive(tx, ty) || !TileRules.IsSolid(_world, tx, ty))
                TryCollapseFallingTilesAbove(tx, ty);

            // Hanging vines below lose support whenever the block/vine above is cleared
            if (!_world.IsActive(tx, ty) || !TileRules.IsSolid(_world, tx, ty))
                CascadeCutHangingVinesBelow(tx, ty);

            // Check adjacent torches that may have lost their wall/block anchor
            CheckTorchAnchor(tx, ty - 1);
            CheckTorchAnchor(tx - 1, ty);
            CheckTorchAnchor(tx + 1, ty);
        }

        private void CheckTorchAnchor(int tx, int ty)
        {
            if (!_world.InBounds(tx, ty) || !_world.IsActive(tx, ty)) return;
            if (_world.GetTileType(tx, ty) != TileID.Torches) return;
            if (_world.GetWallType(tx, ty) > 0) return;

            bool anchored =
                TileRules.IsSolid(_world, tx, ty + 1) ||
                TileRules.IsSolid(_world, tx - 1, ty) ||
                TileRules.IsSolid(_world, tx + 1, ty);
            if (!anchored)
            {
                _world.ClearTile(tx, ty);
                TileFraming.FrameNeighborhood(_world, tx, ty);
                _worldCtrl.SpawnDrop(ItemID.Torch, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
            }
        }

        private int AddHitTileDamage(int tx, int ty, int power, int maxDamage)
        {
            for (int i = 0; i < _hitTiles.Count; i++)
            {
                if (_hitTiles[i].X == tx && _hitTiles[i].Y == ty)
                {
                    var e = _hitTiles[i];
                    e.Damage += power;
                    e.Ttl = 1.5f;
                    UpdateCrackVisual(ref e, maxDamage);
                    _hitTiles[i] = e;
                    return e.Damage;
                }
            }

            var created = new HitTileEntry
            {
                X = tx,
                Y = ty,
                Damage = power,
                Ttl = 1.5f,
                Variant = Random.Range(0, 6),
                Overlay = null
            };
            if (created.Damage < maxDamage)
                UpdateCrackVisual(ref created, maxDamage);
            _hitTiles.Add(created);
            return created.Damage;
        }

        private void ClearHitTileAt(int tx, int ty)
        {
            for (int i = _hitTiles.Count - 1; i >= 0; i--)
            {
                if (_hitTiles[i].X == tx && _hitTiles[i].Y == ty)
                {
                    RecycleCrackOverlay(_hitTiles[i].Overlay);
                    _hitTiles.RemoveAt(i);
                }
            }
        }

        private void PruneHitTiles(float dt)
        {
            for (int i = _hitTiles.Count - 1; i >= 0; i--)
            {
                var e = _hitTiles[i];
                e.Ttl -= dt;
                if (e.Ttl <= 0f || !_world.IsActive(e.X, e.Y))
                {
                    RecycleCrackOverlay(e.Overlay);
                    _hitTiles.RemoveAt(i);
                }
                else
                {
                    _hitTiles[i] = e;
                }
            }
        }

        private void ClearAllHitTiles()
        {
            for (int i = 0; i < _hitTiles.Count; i++)
                RecycleCrackOverlay(_hitTiles[i].Overlay);
            _hitTiles.Clear();
        }

        private void EnsureCrackSprites()
        {
            if (_crackSprites != null || _catalog == null) return;
            Texture2D tex = _catalog.GetPlayerTexture("TileCracks");
            if (tex == null) return;

            _crackSprites = new Sprite[6, 4];
            for (int col = 0; col < 6; col++)
            {
                for (int row = 0; row < 4; row++)
                {
                    int px = col * 18;
                    int pyFromBot = tex.height - row * 18 - 16;
                    if (px + 16 <= tex.width && pyFromBot >= 0)
                        _crackSprites[col, row] = _crackSpriteCache.GetOrCreate(tex, new Rect(px, pyFromBot, 16, 16), new Vector2(0.5f, 0.5f), 16f);
                }
            }
        }

        private void UpdateCrackVisual(ref HitTileEntry entry, int maxDamage)
        {
            if (_crackSprites == null) return;
            float ratio = Mathf.Clamp01(entry.Damage / (float)Mathf.Max(1, maxDamage));
            int stage = Mathf.Clamp((int)(ratio * 4f), 0, 3);
            if (entry.Overlay == null)
            {
                if (_crackRoot == null)
                {
                    var rootGo = new GameObject("TileCrackOverlays");
                    if (_worldCtrl != null)
                        rootGo.transform.SetParent(_worldCtrl.transform, false);
                    _crackRoot = rootGo.transform;
                }
                entry.Overlay = _crackPool.Count > 0 ? _crackPool.Pop() : CreateCrackRenderer();
                entry.Overlay.transform.position = new Vector3(WorldMap.TileToWorldX(entry.X), WorldMap.TileToWorldY(entry.Y), -0.04f);
                entry.Overlay.gameObject.SetActive(true);
            }
            entry.Overlay.sprite = _crackSprites[entry.Variant % 6, stage];
        }

        private SpriteRenderer CreateCrackRenderer()
        {
            var go = new GameObject("CrackOverlay");
            go.transform.SetParent(_crackRoot, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 3;
            return sr;
        }

        private void RecycleCrackOverlay(SpriteRenderer sr)
        {
            if (sr == null) return;
            sr.gameObject.SetActive(false);
            _crackPool.Push(sr);
        }

        private void FellTreeFrom(int tx, int ty, ushort treeType)
        {
            ushort treeSoil = treeType == TileID.Trees ? WorldEvolution.GetTreeSoil(_world, tx, ty) : (ushort)0;
            bool isMushroomGiantTree = treeType == TileID.Trees && treeSoil == TileID.MushroomGrass;
            int dropId = isMushroomGiantTree ? ItemID.GlowingMushroom : TileRules.GetDropItemForTile(treeType);
            int seedDropId = isMushroomGiantTree ? ItemID.MushroomGrassSeeds : ItemID.Acorn;

            // Direct chop on a side root: remove only this root and re-frame the center trunk/stump
            if (WorldEvolution.IsStandard22Tree(treeType) &&
                WorldEvolution.IsTreeSideRoot(_world, tx, ty, treeType, out int rootTrunkDx))
            {
                _world.ClearTile(tx, ty);
                TileFraming.FrameNeighborhood(_world, tx, ty);
                if (dropId > 0)
                    _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
                WorldEvolution.UpdateTreeBaseFrame(_world, tx + rootTrunkDx, ty);
                return;
            }

            // Direct chop on a side branch: remove only this branch and restore closed trunk bark
            if (WorldEvolution.IsStandard22Tree(treeType) &&
                WorldEvolution.IsTreeSideBranch(_world, tx, ty, treeType, out int branchTrunkDx))
            {
                bool isLeafy = _world.FrameY[_world.Index(tx, ty)] >= 198;
                _world.ClearTile(tx, ty);
                TileFraming.FrameNeighborhood(_world, tx, ty);
                if (isLeafy && Random.value < 0.25f)
                    _worldCtrl.SpawnDrop(seedDropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
                else if (dropId > 0)
                    _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
                WorldEvolution.UpdateTreeTrunkSocketFrame(_world, tx + branchTrunkDx, ty);
                return;
            }

            for (int y = ty; y >= 0; y--)
            {
                if (!_world.IsActive(tx, y) || _world.GetTileType(tx, y) != treeType)
                    break;

                bool isCanopySentinel = _world.FrameY[_world.Index(tx, y)] >= 198;
                _world.ClearTile(tx, y);
                TileFraming.FrameNeighborhood(_world, tx, y);

                if (dropId > 0 && !isCanopySentinel)
                    _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(y)));
                else if (isCanopySentinel && Random.value < 0.25f)
                    _worldCtrl.SpawnDrop(seedDropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(y)));

                // Clear only side branches/roots attached to this trunk column
                ClearAttachedTreeSidePart(tx - 1, y, side: -1, treeType);
                ClearAttachedTreeSidePart(tx + 1, y, side: +1, treeType);
            }

            // 1:1 vanilla CheckTree stump-top framing (supports tall stumps and 1-tile rooted stumps)
            int stumpY = ty + 1;
            if (stumpY < _world.Height && _world.IsActive(tx, stumpY) && _world.GetTileType(tx, stumpY) == treeType)
            {
                if (WorldEvolution.IsStandard22Tree(treeType))
                {
                    bool hasTrunkBelow = stumpY + 1 < _world.Height &&
                                         _world.IsActive(tx, stumpY + 1) &&
                                         _world.GetTileType(tx, stumpY + 1) == treeType;
                    if (hasTrunkBelow)
                    {
                        if (WorldEvolution.IsTreeSideBranch(_world, tx - 1, stumpY, treeType, out int lDx) && lDx == 1)
                        {
                            _world.ClearTile(tx - 1, stumpY);
                            TileFraming.FrameNeighborhood(_world, tx - 1, stumpY);
                        }
                        if (WorldEvolution.IsTreeSideBranch(_world, tx + 1, stumpY, treeType, out int rDx) && rDx == -1)
                        {
                            _world.ClearTile(tx + 1, stumpY);
                            TileFraming.FrameNeighborhood(_world, tx + 1, stumpY);
                        }
                    }

                    int idx = _world.Index(tx, stumpY);
                    short currentFy = _world.FrameY[idx];
                    int variant = currentFy >= 0 ? (currentFy % 66) : ((Mathf.Abs(tx * 7 + stumpY * 13) % 3) * 22);
                    if (variant != 0 && variant != 22 && variant != 44)
                        variant = 22;
                    WorldEvolution.UpdateTreeBaseFrame(_world, tx, stumpY, variant);
                }
                else
                {
                    _world.MarkTileAndNeighborsDirty(tx, stumpY);
                }
            }
        }

        private void ClearAttachedTreeSidePart(int bx, int by, int side, ushort treeType)
        {
            if (!_world.InBounds(bx, by) || !_world.IsActive(bx, by) || _world.GetTileType(bx, by) != treeType)
                return;

            int expectedTrunkDx = -side;
            bool isSideBranch = WorldEvolution.IsStandard22Tree(treeType) &&
                                WorldEvolution.IsTreeSideBranch(_world, bx, by, treeType, out int bDx) &&
                                bDx == expectedTrunkDx;
            bool isSideRoot = WorldEvolution.IsStandard22Tree(treeType) &&
                              WorldEvolution.IsTreeSideRoot(_world, bx, by, treeType, out int rDx) &&
                              rDx == expectedTrunkDx;

            if (isSideBranch || isSideRoot)
            {
                _world.ClearTile(bx, by);
                TileFraming.FrameNeighborhood(_world, bx, by);
            }
        }

        private void TryMineWall(ItemDefinition tool, int tx, int ty, int effUseTicks = 0)
        {
            ushort wall = _world.GetWallType(tx, ty);
            if (wall == 0 || tool.hammer <= 0) return;
            if (!HasOpenWallEdge(tx, ty)) return;

            // Native TryHittingWall (@ 0x13fc7a4..0x13fc7b4): background walls break at 2x rate (useTime / 2) for non-channeled hammers.
            if (!tool.channel && effUseTicks > 0)
                _useCooldown = PlayerAnimationState.ComputeHammerWallHitTicks(effUseTicks) / 60f;

            _world.SetWall(tx, ty, 0);
            TileFraming.FrameNeighborhood(_world, tx, ty);
            SoundManager.PlayDig(false);
            DustManager.SpawnColorBurst(new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)), new Color(0.55f, 0.48f, 0.42f, 0.9f), 6, 3.5f);

            int dropId = TileRules.GetDropItemForWall(wall);
            if (dropId > 0)
                _worldCtrl.SpawnDrop(dropId, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
        }

        private bool HasOpenWallEdge(int tx, int ty)
        {
            return IsWallEmptyOrOut(tx - 1, ty) ||
                   IsWallEmptyOrOut(tx + 1, ty) ||
                   IsWallEmptyOrOut(tx, ty - 1) ||
                   IsWallEmptyOrOut(tx, ty + 1);
        }

        private bool IsWallEmptyOrOut(int tx, int ty) => !_world.InBounds(tx, ty) || _world.GetWallType(tx, ty) == 0;
    }
}
