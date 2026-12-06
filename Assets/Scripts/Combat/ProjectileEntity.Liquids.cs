using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public partial class ProjectileEntity
    {
        private bool _ignoreLiquid;
        private Vector2 _liquidCollisionSize;
        private int _previousLiquidContacts;

        private void InitializeProjectileLiquid(ProjectileDefinition definition)
        {
            _ignoreLiquid = definition?.ignoreWater == true;
            _liquidCollisionSize = new Vector2(
                definition != null && definition.width > 0 ? definition.width / 16f : 0.6f,
                definition != null && definition.height > 0 ? definition.height / 16f : 0.6f);
            _previousLiquidContacts = 0;
        }

        private static bool IsLiquidBomb(int projId) =>
            projId is ProjectileID.WetBomb or ProjectileID.LavaBomb or ProjectileID.HoneyBomb or ProjectileID.DryBomb;

        private bool UpdateProjectileLiquid(Vector2 center, float dt, out float travelScale)
        {
            travelScale = 1f;
            if (_ignoreLiquid || IsHeldChannelTool || _aiStyle is 19 or 161 or 165) return true;
            int contacts = TerrariaPhysics.GetLiquidContacts(_world, center, _liquidCollisionSize);
            bool enteredLiquid = _previousLiquidContacts == 0 && contacts != 0;
            _previousLiquidContacts = contacts;
            if (contacts == 0) return true;
            bool lava = (contacts & (1 << LiquidSim.LiquidLava)) != 0;
            bool shimmer = (contacts & (1 << LiquidSim.LiquidShimmer)) != 0;
            if (!lava)
            {
                // Water-perishable projectile set from the 1.4.5.6.4 defaults.
                if (_projId is ProjectileID.Flames or ProjectileID.BallofFire or ProjectileID.FlamesTrap or
                    ProjectileID.Flamelash or ProjectileID.PalworldMinionFoxsparksFireball or
                    ProjectileID.PalworldMinionFoxsparksFlames)
                {
                    Destroy(gameObject);
                    return false;
                }
                if (_projId == ProjectileID.FireArrow)
                {
                    _projId = ProjectileID.WoodenArrowFriendly;
                    var dryFrames = _worldCtrl?.Enemies?.GetProjectileFrames(_projId);
                    if (dryFrames?.Length > 0)
                    {
                        _frames = dryFrames;
                        if (_sr != null) _sr.sprite = dryFrames[0];
                    }
                }
            }

            if (enteredLiquid)
            {
                byte liqType = shimmer ? LiquidSim.LiquidShimmer :
                    lava ? LiquidSim.LiquidLava :
                    (contacts & (1 << LiquidSim.LiquidHoney)) != 0 ? LiquidSim.LiquidHoney : LiquidSim.LiquidWater;
                Color splash = shimmer ? new Color(0.84f, 0.58f, 1f) :
                    lava ? new Color(1f, 0.44f, 0.12f) :
                    liqType == LiquidSim.LiquidHoney ? new Color(0.95f, 0.68f, 0.22f) :
                    new Color(0.46f, 0.72f, 1f);
                DustManager.SpawnColorBurst(center, splash, 4, 2f);
                WaterWaveField.QueueRipple(center, radius: 0.95f, strength: 0.28f);
                TerrariaChunkRenderer.EmitWaterRippleImpulse(center.x, center.y, amplitude: 0.06f, maxRadius: 2.2f, duration: 0.48f);
                SoundManager.PlayLiquidSplash(liqType, big: false);
            }
            else if (_vel.sqrMagnitude > 6f && Time.frameCount % 6 == 0)
            {
                WaterWaveField.QueueDirectionalWake(center, _vel, radius: 0.75f, strength: 0.10f);
            }

            travelScale = shimmer ? 0.375f : (contacts & (1 << LiquidSim.LiquidHoney)) != 0 ? 0.25f : 0.5f;
            if (shimmer && _tileCollide && _aiStyle is not (7 or 13 or 15 or 99))
            {
                if (_vel.y < -16f * TerrariaPhysics.VelocityScale)
                    _vel.y *= Mathf.Pow(0.9f, dt * TerrariaPhysics.TicksPerSecond);
                if (_vel.y < 11f * TerrariaPhysics.VelocityScale)
                    _vel.y += 0.5f * TerrariaPhysics.AccelScale * dt;
                _vel.x = Mathf.Clamp(_vel.x * Mathf.Pow(1.1f, dt * TerrariaPhysics.TicksPerSecond),
                    -14f * TerrariaPhysics.VelocityScale, 14f * TerrariaPhysics.VelocityScale);
            }
            return true;
        }

        private void ApplyRocketLiquidEffect(int cx, int cy)
        {
            // Liquid Rockets & Liquid Bombs: Wet (water), Lava, Honey, Dry (evaporate)!
            if (RangedCombatRules.TryGetRocketLiquidEffect(_projId, out byte liqType, out bool evaporate))
            {
                float radius = _projId == ProjectileID.DryBomb ? 3.5f : 3f;
                int extent = Mathf.CeilToInt(radius);
                for (int y = cy - extent; y <= cy + extent; y++)
                {
                    for (int x = cx - extent; x <= cx + extent; x++)
                    {
                        if (!_world.InBounds(x, y)) continue;
                        if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > radius * radius) continue;
                        if (evaporate)
                            _world.SetLiquid(x, y, 0, 0);
                        else if (IsLiquidBomb(_projId))
                            LiquidSim.PourBombLiquid(_world, x, y, liqType);
                        else if (!TileRules.IsSolidForLiquid(_world, x, y))
                            _world.SetLiquid(x, y, 255, liqType);
                    }
                }
                _worldCtrl?.NotifyLightingChangedAround(cx, cy);
            }
        }
    }
}
