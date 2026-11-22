using System;
using UnityEngine;

namespace TerrariaMod.World
{
    /// <summary>
    /// 1:1 Vanilla Terraria v1.4.5.6.4 gravity, jump, liquid, space, and fall-damage constants
    /// converted from vanilla 60 Hz pixel-per-tick units (16 px = 1 tile) into Unity tile units.
    /// Velocity: 1 px/tick = 60 / 16 = 3.75 tiles/s.
    /// Acceleration: 1 px/tick^2 = 3600 / 16 = 225.0 tiles/s^2.
    /// </summary>
    public static class TerrariaPhysics
    {
        public const float TicksPerSecond = 60f;
        public const float FixedTickDt = 1f / TicksPerSecond;
        public const float PixelsPerTile = 16f;
        public const float VelocityScale = TicksPerSecond / PixelsPerTile; // 3.75 tiles/s per (px/tick)
        public const float AccelScale = (TicksPerSecond * TicksPerSecond) / PixelsPerTile; // 225.0 tiles/s^2 per (px/tick^2)

        // Player vanilla defaults (Player.defaultGravity = 0.4f, maxFallSpeed = 10f, jumpSpeed = 5.01f, jumpHeight = 15)
        public const float PlayerDefaultGravity = 0.4f * AccelScale;        // 90.0 tiles/s^2
        public const float PlayerMaxFallSpeed = 10.0f * VelocityScale;      // 37.5 tiles/s
        public const float PlayerJumpSpeed = 5.01f * VelocityScale;         // 18.7875 tiles/s
        public const int PlayerDefaultJumpTicks = 15;                       // 15 ticks (0.25 s)
        public const float PlayerDefaultJumpDuration = PlayerDefaultJumpTicks / TicksPerSecond;
        public const float PlayerBalloonJumpSpeed = 6.51f * VelocityScale;  // 24.4125 tiles/s
        public const int PlayerBalloonJumpTicks = 20;                       // 20 ticks (0.3333 s)
        public const float PlayerBalloonJumpDuration = PlayerBalloonJumpTicks / TicksPerSecond;
        public const float PlayerFrogLegJumpBoost = 1.6f * VelocityScale;   // +6.0 tiles/s
        public const int PlayerFrogLegExtraFall = 15;

        // Player liquid & special fall caps
        public const float PlayerWaterGravityMult = 0.5f;                   // 0.2 px/tick^2 = 45.0 tiles/s^2
        public const float PlayerWaterMaxFall = 5.0f * VelocityScale;       // 18.75 tiles/s
        public const float PlayerHoneyGravityMult = 0.25f;                  // 0.1 px/tick^2 = 22.5 tiles/s^2
        public const float PlayerHoneyMaxFall = 3.0f * VelocityScale;       // 11.25 tiles/s
        public const float PlayerFeatherfallNeutralMult = 1f / 3f;          // 30.0 tiles/s^2
        public const float PlayerFeatherfallNeutralMaxFall = (10f / 3f) * VelocityScale; // 12.5 tiles/s
        public const float PlayerFeatherfallUpMult = 0.1f;                  // 9.0 tiles/s^2
        public const float PlayerSlowGlideMaxFall = 2.0f * VelocityScale;   // 7.5 tiles/s (Featherfall+Up / Umbrella)

        // Player fall damage
        public const int PlayerFallDamageThreshold = 25;
        public const int PlayerFallDamagePerTile = 10;

        // Non-player entity vanilla gravity constants
        public const float NpcDefaultGravity = 0.3f * AccelScale;           // 67.5 tiles/s^2
        public const float NpcMaxFallSpeed = 10.0f * VelocityScale;         // 37.5 tiles/s
        public const float ItemDefaultGravity = 0.1f * AccelScale;          // 22.5 tiles/s^2
        public const float ItemMaxFallSpeed = 7.0f * VelocityScale;         // 26.25 tiles/s

        // Projectile vanilla gravity constants
        public const float ArrowGravity = 0.1f * AccelScale;                // 22.5 tiles/s^2
        public const float ArrowGravityDelaySec = 15f / TicksPerSecond;     // 0.25 s (15 ticks)
        public const float ThrownGravity = 0.4f * AccelScale;               // 90.0 tiles/s^2
        public const float ExplosiveGravity = 0.2f * AccelScale;            // 45.0 tiles/s^2
        public const float FlailGravity = 0.3f * AccelScale;                // 67.5 tiles/s^2
        public const float ProjectileMaxFallSpeed = 16.0f * VelocityScale;  // 60.0 tiles/s

        /// <summary>
        /// Vanilla space low-gravity multiplier: linearly ramps from 1.0 at the lower space boundary
        /// down to 0.25 near the top of the world (matching Terraria's 0.4 -> 0.1 px/tick^2 curve).
        /// </summary>
        public static float ComputeSpaceGravityMultiplier(float tileY, int worldHeight)
        {
            if (worldHeight <= 0) return 1f;
            float spaceBottomY = Math.Max(70f, worldHeight * 0.16f);
            float spaceTopY = Math.Max(20f, worldHeight * 0.06f);
            if (tileY >= spaceBottomY) return 1f;
            if (tileY <= spaceTopY) return 0.25f;
            float t = (tileY - spaceTopY) / Math.Max(1f, spaceBottomY - spaceTopY);
            return 0.25f + 0.75f * Mathf.Clamp01(t);
        }

        /// <summary>
        /// Vanilla fall damage formula: 10 damage per tile fallen beyond (25 + extraFall).
        /// </summary>
        public static int ComputeFallDamage(float fallTiles, int extraFall, bool immune, float mountFallDamageMult = 1f, bool isStoned = false)
        {
            if (immune && !isStoned) return 0;
            int safeTiles = PlayerFallDamageThreshold + Math.Max(0, extraFall);
            if (isStoned) safeTiles = Math.Max(0, safeTiles - 15);

            int excess = (int)Math.Floor(fallTiles) - safeTiles;
            if (excess <= 0) return 0;

            float raw = excess * PlayerFallDamagePerTile;
            if (isStoned)
                raw = (raw + 20f) * 1.5f;
            else
                raw *= Math.Max(0f, mountFallDamageMult);

            return Math.Max(0, (int)Math.Round(raw));
        }

        /// <summary>
        /// Returns liquid gravity multiplier for a tile coordinate (1.0 air, 0.5 water/lava/shimmer, 0.25 honey).
        /// </summary>
        public static float SampleLiquidGravityMultiplier(WorldMap world, int tx, int ty, out float maxFallScale)
        {
            maxFallScale = 1f;
            if (world == null || !world.InBounds(tx, ty)) return 1f;
            int idx = world.Index(tx, ty);
            if (world.Liquid[idx] < 32) return 1f;
            if (world.LiquidType[idx] == 2)
            {
                maxFallScale = 0.3f;
                return PlayerHoneyGravityMult;
            }
            maxFallScale = 0.5f;
            return PlayerWaterGravityMult;
        }
    }
}
