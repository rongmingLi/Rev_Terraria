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

        public void DropItemFromHand(int itemId, int stack)
        {
            if (_player == null || _worldCtrl == null || itemId <= 0 || stack <= 0) return;
            float dir = _player.Facing >= 0 ? 1f : -1f;
            Vector2 origin = _player.Center + new Vector2(dir * 0.6f, 0.25f);
            _worldCtrl.ThrowDrop(itemId, stack, origin, new Vector2(dir * 6.8f, 4.2f), 1.0f);
            SoundManager.PlayGrab();
        }

        private bool TryInteractTownNpc(bool pointerValid, Vector3 screen)
        {
            if (TownNpcEntity.ActiveTownNpcs.Count == 0) return false;
            Vector2 pc = _player.Center;
            Vector3 wp = pointerValid
                ? _camera.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -_camera.transform.position.z))
                : Vector3.zero;

            for (int i = 0; i < TownNpcEntity.ActiveTownNpcs.Count; i++)
            {
                var npc = TownNpcEntity.ActiveTownNpcs[i];
                if (npc == null) continue;
                float distToPlayer = Vector2.Distance(npc.Center, pc);
                if (distToPlayer > 5.5f) continue;

                if (pointerValid)
                {
                    if (Mathf.Abs(wp.x - npc.Center.x) <= 1.2f && Mathf.Abs(wp.y - npc.Center.y) <= 1.8f)
                    {
                        TownNpcInteracted?.Invoke(npc);
                        return true;
                    }
                }
                else
                {
                    TownNpcInteracted?.Invoke(npc);
                    return true;
                }
            }
            return false;
        }

        private bool TryInteractNearby()
        {
            Vector2 pc = _player.Center;
            int ptx = WorldMap.WorldToTileX(pc.x);
            int pty = WorldMap.WorldToTileY(pc.y);

            int bestX = -1, bestY = -1;
            float bestDist = float.MaxValue;
            int minX = Mathf.Max(0, ptx - 2);
            int maxX = Mathf.Min(_world.Width - 1, ptx + 2);
            int minY = Mathf.Max(0, pty - 2);
            int maxY = Mathf.Min(_world.Height - 1, pty + 2);

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (!_world.IsActive(x, y)) continue;
                    ushort t = _world.GetTileType(x, y);
                    if (t != TileID.ClosedDoor && t != TileID.OpenDoor &&
                        t != TileID.Containers && t != TileID.Containers2 &&
                        t != TileID.Switches && t != TileID.Lever &&
                        t != TileID.Timers && t != TileID.TeleportationPylon &&
                        t != TileID.MinecartTrack && t != TileID.BewitchingTable && t != TileID.LihzahrdAltar &&
                        t != TileID.Extractinator && t != TileID.ChlorophyteExtractinator &&
                        !PlayerController2D.IsRestFurniture(t))
                        continue;

                    float d = Vector2.SqrMagnitude(new Vector2(WorldMap.TileToWorldX(x), WorldMap.TileToWorldY(y)) - pc);
                    if (d < bestDist) { bestDist = d; bestX = x; bestY = y; }
                }
            }

            if (bestX < 0) return false;
            return _player.TryInteractFurniture(bestX, bestY) || TryOpenChest(bestX, bestY) ||
                TryToggleDoor(bestX, bestY) || TryTriggerWireOrPylon(bestX, bestY) || TryInteractMinecartTrack(bestX, bestY);
        }

        private bool TryInteractMinecartTrack(int tx, int ty)
        {
            if (_player == null || !MinecartSystem.IsTrack(_world, tx, ty))
                return false;
            if (_player.IsInMinecart)
            {
                _player.DismountMinecart();
                return true;
            }
            return _player.TryMountMinecartAt(tx, ty);
        }

        private bool TryUseWiringTool(ItemDefinition def, int tx, int ty)
        {
            if (def == null || !_world.InBounds(tx, ty)) return false;
            int wireColor = 0;
            if (def.id == ItemID.Wrench || def.id == ItemID.MulticolorWrench || def.id == ItemID.WireKite) wireColor = 1;
            else if (def.id == ItemID.BlueWrench) wireColor = 2;
            else if (def.id == ItemID.GreenWrench) wireColor = 3;
            else if (def.id == ItemID.YellowWrench) wireColor = 4;

            if (wireColor > 0)
            {
                if (!_world.HasWire(tx, ty, wireColor) && _inventory.ConsumeItem(ItemID.Wire, 1))
                {
                    _world.SetWire(tx, ty, wireColor, true);
                    SoundManager.PlayDig(true);
                    return true;
                }
                return false;
            }
            if (def.id == ItemID.WireCutter)
            {
                for (int c = 1; c <= 4; c++)
                {
                    if (_world.HasWire(tx, ty, c))
                    {
                        _world.SetWire(tx, ty, c, false);
                        _worldCtrl.SpawnDrop(ItemID.Wire, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
                        SoundManager.PlayDig(true);
                        return true;
                    }
                }
                if (_world.HasActuator(tx, ty))
                {
                    _world.SetActuator(tx, ty, false);
                    _worldCtrl.SpawnDrop(ItemID.Actuator, 1, new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty)));
                    SoundManager.PlayDig(true);
                    return true;
                }
                return false;
            }
            if (def.id == ItemID.Actuator)
            {
                if (_world.IsActive(tx, ty) && TileRules.IsSolidForFraming(_world.GetTileType(tx, ty)) && !_world.HasActuator(tx, ty))
                {
                    _world.SetActuator(tx, ty, true);
                    _inventory.ConsumeSelected(1);
                    SoundManager.PlayDig(true);
                    return true;
                }
                return false;
            }
            return false;
        }

        private bool TryTriggerWireOrPylon(int tx, int ty)
        {
            if (!_world.InBounds(tx, ty) || !_world.IsActive(tx, ty)) return false;
            ushort t = _world.GetTileType(tx, ty);
            if (t == TileID.LihzahrdAltar) return TryActivateTempleAltar(tx, ty);
            if (t == TileID.Extractinator || t == TileID.ChlorophyteExtractinator) return TryUseExtractinator(tx, ty);
            if (t == TileID.Switches || t == TileID.Lever || t == TileID.Timers)
            {
                WiringSystem.HitSwitch(_world, tx, ty, _player, _worldCtrl.NotifyLightingChangedAround);
                return true;
            }
            if (t == TileID.TeleportationPylon)
            {
                if (Time.unscaledTime - _lastPylonTeleportTime < 0.45f) return true;
                if ((EnemyEntity.ActiveBoss != null && EnemyEntity.ActiveBoss.IsAlive) ||
                    (WorldEventManager.Instance != null && WorldEventManager.Instance.IsGoblinArmy))
                {
                    ActionToast?.Invoke(VanillaLocalization.GetPylonCannotUseDanger());
                    return true;
                }
                var pylons = WiringSystem.FindPylons(_world);
                if (pylons.Count < 2)
                {
                    ActionToast?.Invoke("需要至少两座晶塔才可互相传送");
                    return true;
                }
                int curIdx = -1;
                float best = float.MaxValue;
                for (int i = 0; i < pylons.Count; i++)
                {
                    float d = Vector2.SqrMagnitude(new Vector2(pylons[i].x - tx, pylons[i].y - ty));
                    if (d < best) { best = d; curIdx = i; }
                }
                int nextIdx = (curIdx + 1) % pylons.Count;
                var dst = pylons[nextIdx];
                _lastPylonTeleportTime = Time.unscaledTime;
                _player.transform.position = new Vector3(dst.x + 1.5f, -(dst.y + 3) + 0.1f, -0.1f);
                DustManager.SpawnColorBurst(_player.Center, new Color(0.45f, 0.9f, 1f), 14);
                SoundManager.Play("Item_6", 0.7f, 0.04f);
                return true;
            }
            return false;
        }

        private bool TryUseExtractinator(int tx, int ty)
        {
            if (_inventory == null || _worldCtrl == null) return false;
            var slot = _inventory.SelectedSlot;
            if (slot.IsEmpty || (slot.itemId != ItemID.SiltBlock && slot.itemId != ItemID.SlushBlock && slot.itemId != ItemID.DesertFossil))
            {
                ActionToast?.Invoke("手持泥沙、雪泥或沙漠化石右键提炼机即可提炼");
                return true;
            }

            int inputId = slot.itemId;
            if (!_inventory.ConsumeSelected(1)) return true;

            Vector2 dropPos = new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty - 1));
            DustManager.SpawnTileDust(tx, ty, inputId == ItemID.DesertFossil ? TileID.DesertFossil : (inputId == ItemID.SlushBlock ? TileID.Slush : TileID.Silt), 6);
            SoundManager.PlayDig(true);

            int outItem;
            int outStack = 1;
            if (inputId == ItemID.DesertFossil)
            {
                float r = Random.value;
                if (r < 0.0006f) outItem = ItemID.AmberMosquito;
                else if (r < 0.11f) { outItem = ItemID.FossilOre; outStack = Random.Range(1, 3); }
                else if (r < 0.145f) { outItem = ItemID.Amber; outStack = Random.Range(1, 3); }
                else if (r < 0.21f) outItem = RollExtractinatorGem();
                else if (r < 0.44f) { outItem = RollExtractinatorOre(); outStack = Random.Range(1, 4); }
                else RollExtractinatorCoins(out outItem, out outStack);
            }
            else
            {
                float r = Random.value;
                if (r < 0.0002f) outItem = ItemID.AmberMosquito;
                else if (r < 0.035f) outItem = ItemID.Amber;
                else if (r < 0.105f) outItem = RollExtractinatorGem();
                else if (r < 0.36f) { outItem = RollExtractinatorOre(); outStack = Random.Range(1, 5); }
                else RollExtractinatorCoins(out outItem, out outStack);
            }

            _worldCtrl.SpawnDrop(outItem, outStack, dropPos);
            return true;
        }

        private static int RollExtractinatorGem()
        {
            short[] gems = { ItemID.Amethyst, ItemID.Topaz, ItemID.Sapphire, ItemID.Emerald, ItemID.Ruby, ItemID.Diamond };
            return gems[Random.Range(0, gems.Length)];
        }

        private static int RollExtractinatorOre()
        {
            short[] ores =
            {
                ItemID.CopperOre, ItemID.TinOre, ItemID.IronOre, ItemID.LeadOre,
                ItemID.SilverOre, ItemID.TungstenOre, ItemID.GoldOre, ItemID.PlatinumOre
            };
            return ores[Random.Range(0, ores.Length)];
        }

        private static void RollExtractinatorCoins(out int coinId, out int stack)
        {
            float r = Random.value;
            if (r < 0.015f) { coinId = ItemID.GoldCoin; stack = 1; }
            else if (r < 0.22f) { coinId = ItemID.SilverCoin; stack = Random.Range(1, 12); }
            else { coinId = ItemID.CopperCoin; stack = Random.Range(5, 45); }
        }

        private bool TryOpenChest(int tx, int ty)
        {
            if (!_world.InBounds(tx, ty) || !_world.IsActive(tx, ty)) return false;
            ushort type = _world.GetTileType(tx, ty);
            if (type != TileID.Containers && type != TileID.Containers2) return false;

            int idx = _world.Index(tx, ty);
            int dx = (_world.FrameX[idx] / 18) % 2;
            int dy = (_world.FrameY[idx] / 18) % 2;
            int x = tx - dx;
            int y = ty - dy;
            int style = _world.FrameX[idx] / 36;
            if (!TryUnlockDungeonChest(x, y, type, style)) return true;
            // Vanilla Dead Man's Chest (TileID.Containers2, style 4) triggers all connected wires when opened!
            if (type == TileID.Containers2 && style == 4)
                WiringSystem.TripWire(_world, x, y, 2, 2, _player, _worldCtrl.NotifyLightingChangedAround);
            var chest = _world.GetOrCreateChest(x, y);
            SoundManager.PlayMenu(true);
            ChestOpened?.Invoke(chest);
            return true;
        }

        private bool TryToggleDoor(int tx, int ty)
        {
            if (!_world.InBounds(tx, ty) || !_world.IsActive(tx, ty)) return false;
            ushort type = _world.GetTileType(tx, ty);
            if (type != TileID.ClosedDoor && type != TileID.OpenDoor) return false;

            int idx = _world.Index(tx, ty);
            int dy = (_world.FrameY[idx] / 18) % 3;
            int style = _world.FrameY[idx] / 54;
            int topY = ty - dy;
            if (!_world.InBounds(tx, topY) || !_world.InBounds(tx, topY + 2)) return false;

            if (type == TileID.ClosedDoor)
            {
                // Vanilla WorldGen.OpenDoor: prefer swinging away from the player,
                // and automatically fall back to the opposite side if the far side is blocked.
                int preferredDir = _player.Center.x < tx + 0.5f ? 1 : -1;
                int dir = 0;
                if (CanDoorSwingTo(tx, topY, preferredDir))
                    dir = preferredDir;
                else if (CanDoorSwingTo(tx, topY, -preferredDir))
                    dir = -preferredDir;
                else
                    return false;

                int swingX = tx + dir;

                if (TempleDoor.IsLocked(_world, tx, ty))
                {
                    if (!TempleDoor.TryUnlock(_world, tx, topY, _inventory))
                    {
                        ActionToast?.Invoke("需要神庙钥匙");
                        return true;
                    }
                    style = TempleDoor.UnlockedStyle;
                }

                int leftX = dir > 0 ? tx : swingX;
                short baseFx = (short)(dir > 0 ? 0 : 36);
                for (int r = 0; r < 3; r++)
                {
                    short fy = (short)(style * 54 + r * 18);
                    _world.SetTile(leftX, topY + r, TileID.OpenDoor, active: true, frameX: baseFx, frameY: fy);
                    _world.SetTile(leftX + 1, topY + r, TileID.OpenDoor, active: true, frameX: (short)(baseFx + 18), frameY: fy);
                    _world.MarkTileAndNeighborsDirty(leftX, topY + r);
                    _world.MarkTileAndNeighborsDirty(leftX + 1, topY + r);
                }
                _worldCtrl.NotifyLightingChangedAround(tx, ty);
                SoundManager.PlayDoor(true);
                return true;
            }
            else
            {
                short fx = _world.FrameX[idx];
                int dx = (fx / 18) % 2;
                int leftX = tx - dx;
                int hingeX = fx < 36 ? leftX : leftX + 1;
                int swingX = fx < 36 ? leftX + 1 : leftX;

                // Do not close door onto the player
                for (int r = 0; r < 3; r++)
                {
                    if (OverlapsPlayer(hingeX, topY + r))
                        return false;
                }

                for (int r = 0; r < 3; r++)
                {
                    short fy = (short)(style * 54 + r * 18);
                    _world.ClearTile(swingX, topY + r);
                    _world.SetTile(hingeX, topY + r, TileID.ClosedDoor, active: true, frameX: 0, frameY: fy);
                    _world.MarkTileAndNeighborsDirty(swingX, topY + r);
                    _world.MarkTileAndNeighborsDirty(hingeX, topY + r);
                }
                _worldCtrl.NotifyLightingChangedAround(hingeX, ty);
                SoundManager.PlayDoor(false);
                return true;
            }
        }

        private bool CanDoorSwingTo(int tx, int topY, int dir)
        {
            int swingX = tx + dir;
            if (!_world.InBounds(swingX, topY) || !_world.InBounds(swingX, topY + 2))
                return false;
            for (int r = 0; r < 3; r++)
            {
                if (_world.IsActive(swingX, topY + r) && !TileRules.IsCuttablePlant(_world.GetTileType(swingX, topY + r)))
                    return false;
            }
            return true;
        }
    }
}
