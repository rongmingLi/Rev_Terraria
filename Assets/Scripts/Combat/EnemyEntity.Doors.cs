using System;
using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.World;

namespace TerrariaMod.Combat
{
    public partial class EnemyEntity
    {
        private void TryOpenBlockingDoor(int dirX)
        {
            if (_world == null) return;
            int tx = WorldMap.WorldToTileX(Center.x + dirX * (_halfW + 0.55f)), ty = WorldMap.WorldToTileY(Center.y);
            if (!_world.InBounds(tx, ty) || !_world.IsActive(tx, ty) || _world.GetTileType(tx, ty) != TileID.ClosedDoor) return;
            if (TempleDoor.IsLocked(_world, tx, ty)) return;
            int topY = ty;
            while (topY > 0 && _world.IsActive(tx, topY - 1) && _world.GetTileType(tx, topY - 1) == TileID.ClosedDoor) topY--;
            int openDir = dirX >= 0 ? 1 : -1, doorSideX = tx + openDir;
            if (!_world.InBounds(doorSideX, topY + 2)) return;
            for (int dy = 0; dy < 3; dy++) if (_world.IsActive(doorSideX, topY + dy)) return;
            int leftX = Math.Min(tx, doorSideX);
            int styleFrame = _world.FrameY[_world.Index(tx, topY)] / TempleDoor.StyleHeight * TempleDoor.StyleHeight;
            for (int dy = 0; dy < 3; dy++)
            {
                _world.SetTile(leftX, topY + dy, TileID.OpenDoor, active: true, frameX: (short)(openDir > 0 ? 0 : 36), frameY: (short)(styleFrame + dy * 18));
                _world.SetTile(leftX + 1, topY + dy, TileID.OpenDoor, active: true, frameX: (short)(openDir > 0 ? 18 : 54), frameY: (short)(styleFrame + dy * 18));
            }
            SoundManager.PlayDoor(true);
        }
    }
}
