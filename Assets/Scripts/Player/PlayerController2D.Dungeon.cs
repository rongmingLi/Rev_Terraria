using TerrariaMod.Combat;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {
        private float _dungeonSpikeCooldown;

        internal bool TryHitClothier(Rect hitbox, int damage)
        {
            if (_inventory?.HasEquippedItemInColumn(0, ItemID.ClothierVoodooDoll) != true) return false;
            for (int i = TownNpcEntity.ActiveTownNpcs.Count - 1; i >= 0; i--)
            {
                var npc = TownNpcEntity.ActiveTownNpcs[i];
                if (npc == null || npc.NpcId != NPCID.Clothier) continue;
                Vector3 feet = npc.transform.position;
                var npcBounds = new Rect(feet.x - TownNpcEntity.HalfWidth, feet.y,
                    TownNpcEntity.HalfWidth * 2f, TownNpcEntity.Height);
                if (!npcBounds.Overlaps(hitbox) || !npc.TryHurtClothier(damage)) continue;
                return true;
            }
            return false;
        }

        private void UpdateDungeonTileContact(Vector2 previousVelocity)
        {
            if (_world == null || IsDead) return;

            Vector2 feet = transform.position;
            int left = WorldMap.WorldToTileX(feet.x - HalfWidth + 0.04f);
            int right = WorldMap.WorldToTileX(feet.x + HalfWidth - 0.04f);
            int below = WorldMap.WorldToTileY(feet.y - 0.07f);
            int above = WorldMap.WorldToTileY(feet.y + Height + 0.07f);

            if (GravDir > 0 && _isGrounded)
                TryBreakCrackedFloor(left, right, below, previousVelocity);

            if (IsInvincible || _dungeonSpikeCooldown > 0f) return;
            for (int x = left; x <= right; x++)
            {
                if (TryTouchSpikes(x, below) || TryTouchSpikes(x, above)) return;
            }

            int sideLeft = WorldMap.WorldToTileX(feet.x - HalfWidth - 0.04f);
            int sideRight = WorldMap.WorldToTileX(feet.x + HalfWidth + 0.04f);
            int top = WorldMap.WorldToTileY(feet.y + Height - 0.08f);
            int bottom = WorldMap.WorldToTileY(feet.y + 0.08f);
            for (int y = top; y <= bottom; y++)
            {
                if (TryTouchSpikes(sideLeft, y) || TryTouchSpikes(sideRight, y)) return;
            }
        }

        private void TryBreakCrackedFloor(int left, int right, int y, Vector2 previousVelocity)
        {
            bool onCrackedBrick = false;
            for (int x = left; x <= right; x++)
                onCrackedBrick |= DungeonHabitat.IsCrackedBrick(_world, x, y);
            if (!onCrackedBrick) return;

            float speed = Mathf.Max(Mathf.Abs(previousVelocity.x), -previousVelocity.y, Mathf.Abs(_velocity.x));
            if (speed <= Random.Range(7.5f, 45f)) return;

            for (int depth = 0; depth < 2; depth++)
            for (int x = left - 1; x <= right + 1; x++)
            {
                if (_world.InBounds(x, y + depth - 1) && !_world.IsActive(x, y + depth - 1))
                    DungeonHabitat.TryBreakCrackedBrick(_world, x, y + depth);
            }
        }

        private bool TryTouchSpikes(int x, int y)
        {
            if (!_world.InBounds(x, y) || !_world.IsActive(x, y) || _world.GetTileType(x, y) != TileID.Spikes)
                return false;

            float seconds = _world.GameMode switch
            {
                1 => Random.Range(20f, 40f),
                2 => Random.Range(25f, 50f),
                _ => Random.Range(10f, 20f)
            };
            TryAddBuff(BuffID.Bleeding, seconds);
            HurtPlayer(60, Center.x < WorldMap.TileToWorldX(x) ? -5f : 5f, 6f * GravDir, fromDungeonSpikes: true);
            return true;
        }
    }
}
