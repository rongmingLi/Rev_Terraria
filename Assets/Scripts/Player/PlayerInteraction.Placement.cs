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

        private bool TryResolveMultiTilePlacement(ushort tileId, int placeStyle, int mw, int mh, int ox, int oy, int tx, int ty, out int startX, out int startY)
        {
            startX = tx - ox;
            if (tileId == TileID.ClosedDoor)
                return TryResolveDoorPlacement(tx, ty, out startY, placeStyle);

            if (TileRules.IsSolid(_world, tx, ty) || TileRules.IsSolidTop(_world, tx, ty))
            {
                startY = ty - mh;
                if (CanPlaceMultiTileAt(startX, startY, mw, mh, tileId, placeStyle)) return true;
            }

            int baseStartY = ty - oy;
            int[] offsets = { 0, -1, 1 };
            for (int i = 0; i < offsets.Length; i++)
            {
                startY = baseStartY + offsets[i];
                if (CanPlaceMultiTileAt(startX, startY, mw, mh, tileId, placeStyle))
                    return true;
            }
            startY = baseStartY;
            return false;
        }

        private bool TryResolveDoorPlacement(int tx, int ty, out int startY, int placeStyle = 0)
        {
            int[] candStarts = { ty - 1, ty - 2, ty, ty - 3 };
            int fallbackStart = -1;
            for (int i = 0; i < candStarts.Length; i++)
            {
                int sy = candStarts[i];
                if (!CanPlaceMultiTileAt(tx, sy, 1, 3, TileID.ClosedDoor, placeStyle)) continue;
                bool hasTopFrame = _world.InBounds(tx, sy - 1) && TileRules.IsSolid(_world, tx, sy - 1);
                if (hasTopFrame)
                {
                    startY = sy;
                    return true;
                }
                if (fallbackStart < 0)
                    fallbackStart = sy;
            }
            startY = fallbackStart;
            return fallbackStart >= 0;
        }

        private bool IsBlockedByLiquid(ushort tileId, int placeStyle, int mw, int tx, int ty)
        {
            int idx = _world.Index(tx, ty);
            if (_world.Liquid[idx] == 0) return false;
            byte liqType = _world.LiquidType[idx];
            TileRules.GetPlacementBaseFrame(tileId, placeStyle, mw, out int baseFx, out int baseFy);
            if (liqType == LiquidSim.LiquidLava)
                return TileRules.IsLavaDeathTile(tileId, (short)baseFy, (short)baseFx);
            return TileRules.IsWaterDeathTile(tileId, (short)baseFy);
        }

        private bool CanPlaceMultiTileAt(int startX, int startY, int mw, int mh, ushort tileId = 0, int placeStyle = 0)
        {
            for (int iy = 0; iy < mh; iy++)
            {
                for (int ix = 0; ix < mw; ix++)
                {
                    int gx = startX + ix;
                    int gy = startY + iy;
                    if (!_world.InBounds(gx, gy)) return false;
                    if (_world.IsActive(gx, gy) && !TileRules.IsCuttablePlant(_world.GetTileType(gx, gy)))
                        return false;
                    if (tileId != 0 && IsBlockedByLiquid(tileId, placeStyle, mw, gx, gy))
                        return false;
                }
            }

            int groundY = startY + mh;
            for (int ix = 0; ix < mw; ix++)
            {
                int gx = startX + ix;
                if (!_world.InBounds(gx, groundY) || (!TileRules.IsSolid(_world, gx, groundY) && !TileRules.IsSolidTop(_world, gx, groundY)))
                    return false;
            }
            return true;
        }

        private void TryPlace(ItemDefinition item, int tx, int ty)
        {
            if (item.createTile >= 0)
            {
                ushort tileId = (ushort)item.createTile;
                if (TileRules.GetMultiTileSize(tileId, out int mw, out int mh, out int ox, out int oy))
                {
                    if (!TryResolveMultiTilePlacement(tileId, item.placeStyle, mw, mh, ox, oy, tx, ty, out int startX, out int startY))
                        return;
                    if (!_inventory.ConsumeSelected(1)) return;

                    TileRules.GetPlacementBaseFrame(tileId, item.placeStyle, mw, out int baseFx, out int baseFy);
                    for (int iy = 0; iy < mh; iy++)
                    {
                        for (int ix = 0; ix < mw; ix++)
                        {
                            int gx = startX + ix;
                            int gy = startY + iy;
                            short fx = (short)(baseFx + ix * 18);
                            short fy = (short)(baseFy + iy * 18);
                            _world.SetTile(gx, gy, tileId, active: true, frameX: fx, frameY: fy);
                            _world.MarkTileAndNeighborsDirty(gx, gy);
                        }
                    }
                    if (tileId == TileID.Containers || tileId == TileID.Containers2)
                        _world.GetOrCreateChest(startX, startY);
                    _worldCtrl.NotifyLightingChangedAround(tx, ty);
                    return;
                }

                bool canReplacePlant = _world.IsActive(tx, ty) && TileRules.IsCuttablePlant(_world.GetTileType(tx, ty));
                if (_world.IsActive(tx, ty) && !canReplacePlant) return;
                if (IsBlockedByLiquid(tileId, item.placeStyle, 1, tx, ty))
                    return;
                if (TileRules.IsShelfProp(tileId) && !TileRules.SupportsShelfProp(_world, tx, ty + 1))
                    return;
                if (tileId == TileID.MinecartTrack ? !HasMinecartTrackAnchor(tx, ty) : !HasAnchorNeighbor(tx, ty)) return;

                // Prevent placing solid block right inside player hitbox
                if (!TileRules.IsSolid(_world, tx, ty) && TileRules.IsSolidForFraming(tileId) && tileId != TileID.Platforms && OverlapsPlayer(tx, ty))
                    return;

                if (!_inventory.ConsumeSelected(1)) return;

                TileRules.GetPlacementBaseFrame(tileId, item.placeStyle, 1, out int initFx, out int initFy);
                _world.SetTile(tx, ty, tileId, active: true, frameX: (short)initFx, frameY: (short)initFy);
                TileFraming.FrameNeighborhood(_world, tx, ty);
                _worldCtrl.NotifyLightingChangedAround(tx, ty);
                if (TileRules.IsFallingTile(tileId) && _world.InBounds(tx, ty + 1) && !TileRules.IsSolid(_world, tx, ty + 1))
                    TryCollapseFallingTilesAbove(tx, ty + 1);
            }
            else if (item.createWall > 0)
            {
                if (_world.GetWallType(tx, ty) == item.createWall) return;
                if (!HasAnchorNeighbor(tx, ty)) return;
                if (!_inventory.ConsumeSelected(1)) return;

                _world.SetWall(tx, ty, (ushort)item.createWall);
                TileFraming.FrameNeighborhood(_world, tx, ty);
                _worldCtrl.NotifyLightingChangedAround(tx, ty);
            }
        }

        private bool HasAnchorNeighbor(int tx, int ty)
        {
            return _world.IsActive(tx - 1, ty) || _world.IsActive(tx + 1, ty) ||
                   _world.IsActive(tx, ty - 1) || _world.IsActive(tx, ty + 1) ||
                   _world.GetWallType(tx, ty) > 0 ||
                   _world.GetWallType(tx - 1, ty) > 0 || _world.GetWallType(tx + 1, ty) > 0 ||
                   _world.GetWallType(tx, ty - 1) > 0 || _world.GetWallType(tx, ty + 1) > 0;
        }

        private bool HasMinecartTrackAnchor(int tx, int ty)
        {
            if (HasAnchorNeighbor(tx, ty)) return true;
            return MinecartSystem.IsTrack(_world, tx - 1, ty - 1) ||
                   MinecartSystem.IsTrack(_world, tx + 1, ty - 1) ||
                   MinecartSystem.IsTrack(_world, tx - 1, ty + 1) ||
                   MinecartSystem.IsTrack(_world, tx + 1, ty + 1);
        }

        private bool OverlapsPlayer(int tx, int ty)
        {
            Vector3 p = _player.transform.position;
            float pLeft = p.x - PlayerController2D.HalfWidth + 0.05f;
            float pRight = p.x + PlayerController2D.HalfWidth - 0.05f;
            float pBottom = p.y + 0.05f;
            float pTop = p.y + PlayerController2D.Height - 0.05f;

            float tLeft = tx;
            float tRight = tx + 1f;
            float tBottom = -ty - 1f;
            float tTop = -ty;

            return pLeft < tRight && pRight > tLeft && pBottom < tTop && pTop > tBottom;
        }
    }
}
