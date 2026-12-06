using System;
using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.SaveIO;
using TerrariaMod.UI;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {

        private void ResetFallStart(float worldY)
        {
            _fallStartTileY = -worldY;
            _hasFallStart = true;
        }

        private bool IsHoldingUmbrella() =>
            _inventory != null && _inventory.SelectedSlot.itemId == ItemID.Umbrella;

        private bool HasFallDamageImmunity() =>
            IsInvincible ||
            _hasNoFallDamage ||
            _equippedWing != null ||
            _hasUmbrellaHat ||
            IsHoldingUmbrella() ||
            HasBuff(BuffID.Featherfall) ||
            HasBuff(BuffID.Shimmer) ||
            IsWet ||
            IsInHoney ||
            IsInShimmer;

        private void ResolveLandingFallDamage(float landWorldY)
        {
            if (!_hasFallStart)
            {
                ResetFallStart(landWorldY);
                return;
            }
            float curTileY = -landWorldY;
            float fallTiles = GravDir > 0 ? (curTileY - _fallStartTileY) : (_fallStartTileY - curTileY);
            float mountMult = ActiveMount != null
                ? (IsSlimeMount(ActiveMount) ? Mathf.Min(ActiveMount.fallDamage, 0.5f) : ActiveMount.fallDamage)
                : 1f;
            bool isStoned = HasBuff(BuffID.Stoned);
            int dmg = TerrariaPhysics.ComputeFallDamage(fallTiles, _extraFallTiles, HasFallDamageImmunity(), mountMult, isStoned);
            ResetFallStart(landWorldY);

            if (dmg > 0)
            {
                var fallReason = isStoned ? PlayerDeathReason.ByPetrified() : PlayerDeathReason.ByFall();
                HurtPlayer(dmg, 0f, 0f, fallReason);
                DustManager.SpawnColorBurst(new Vector2(transform.position.x, landWorldY), new Color(0.85f, 0.78f, 0.68f, 0.85f), 8, 4f);
            }
        }

        private float _underwaterBubbleTimer;
        private float _swimBubbleTimer;
        private float _liquidRippleTimer;
        private Vector2? _lastLiquidSurface;

        private bool IsMerfolkSwimming => _hasMerfolkShell && IsWet && !IsInLava && !IsInShimmer;

        private bool IsLavaSharkSwimming => IsLavaSharkMount(ActiveMount) && IsWet && !IsInShimmer;

        internal bool CanSeeThroughLava => !IsDead && IsInLava && IsLavaSharkMount(ActiveMount);

        private bool CanSwimInLiquid => _hasFlipper || HasBuff(BuffID.Flipper) || IsMerfolkSwimming || IsLavaSharkSwimming;

        private float LiquidTravelScale =>
            IsLavaSharkSwimming ? 1.15f :
            IsInShimmer ? 0.375f : IsInHoney ? 0.25f : IsWet && !IsMerfolkSwimming ? 0.5f : 1f;

        private void UpdateLiquidState(float dt)
        {
            Vector2 pos = transform.position;
            float pLeft = pos.x - HalfWidth + 0.08f;
            float pRight = pos.x + HalfWidth - 0.08f;
            float pBottom = pos.y + 0.05f;
            float pTop = pos.y + Height - 0.05f;
            float mouthLeft = pos.x - 5f / 16f;
            float mouthRight = pos.x + 5f / 16f;
            float mouthBottom = GravDir > 0 ? pos.y + Height - 10f / 16f : pos.y - 2f / 16f;
            float mouthTop = mouthBottom + 12f / 16f;

            // Lava uses the full player rectangle. Surface walking lifts its lower edge by six pixels.
            bool waterWalking = GravDir > 0 && !IsLavaSharkMount(ActiveMount) &&
                (_hasWaterWalking || HasBuff(BuffID.WaterWalking));
            bool phasing = HasBuff(BuffID.Shimmer);
            float lavaBottom = pos.y + (waterWalking ? 6f / 16f : 0f);
            float lavaTop = pos.y + Height;
            float lavaLeft = pos.x - HalfWidth;
            float lavaRight = pos.x + HalfWidth;

            int minX = Mathf.Max(0, WorldMap.WorldToTileX(lavaLeft));
            int maxX = Mathf.Min(_world.Width - 1, Mathf.CeilToInt(lavaRight) - 1);
            int minY = Mathf.Max(0, WorldMap.WorldToTileY(Mathf.Max(lavaTop, mouthTop)));
            int maxY = Mathf.Min(_world.Height - 1, WorldMap.WorldToTileY(Mathf.Min(Mathf.Min(pBottom, mouthBottom), lavaBottom)));

            bool wet = false;
            bool lava = false;
            bool honey = false;
            bool shimmer = false;
            bool submerged = false;
            float highestLiquidTop = float.NegativeInfinity;
            Vector2? exposedSurface = null;

            for (int ty = minY; ty <= maxY; ty++)
            {
                for (int tx = minX; tx <= maxX; tx++)
                {
                    int idx = _world.Index(tx, ty);
                    byte amt = _world.Liquid[idx];
                    if (amt == 0) continue;

                    float tileBottom = -(ty + 1);
                    float liqTop = tileBottom + amt / 256f;
                    byte kind = _world.LiquidType[idx];
                    bool lavaContact = kind == LiquidSim.LiquidLava && !phasing && lavaBottom < liqTop && lavaTop > tileBottom;
                    bool wetContact = pBottom < liqTop && pTop > tileBottom && pLeft < tx + 1f && pRight > tx;
                    lava |= lavaContact;
                    if (wetContact)
                    {
                        wet = true;
                        if (liqTop > highestLiquidTop) highestLiquidTop = liqTop;
                        honey |= kind == LiquidSim.LiquidHoney;
                        shimmer |= kind == LiquidSim.LiquidShimmer;
                    }
                    if ((wetContact || lavaContact) && (ty == 0 || (_world.Liquid[_world.Index(tx, ty - 1)] == 0 &&
                        (amt < 253 || !TileRules.IsFullSolidBlockForLiquidMerge(_world, tx, ty - 1)))))
                    {
                        float surfaceX = Mathf.Clamp(pos.x, tx + 0.0625f, tx + 0.9375f);
                        var surface = new Vector2(surfaceX, TerrariaChunkRenderer.GetExposedLiquidHeight(_world, tx, ty, amt, kind));
                        if (!exposedSurface.HasValue || surface.y > exposedSurface.Value.y)
                            exposedSurface = surface;
                    }
                    if (mouthBottom < liqTop && mouthTop > tileBottom && mouthLeft < tx + 1 && mouthRight > tx)
                        submerged = true;
                }
            }

            byte activeLiquidType = lava ? LiquidSim.LiquidLava :
                honey ? LiquidSim.LiquidHoney :
                shimmer ? LiquidSim.LiquidShimmer : LiquidSim.LiquidWater;

            bool touchingLiquid = wet || lava;
            bool wasTouchingLiquid = IsWet || IsInLava;
            float entrySpeed = _velocity.magnitude;
            if (wet && !IsWet && !(_hasMerfolkShell && !lava && !honey && !shimmer) && !IsLavaSharkMount(ActiveMount))
                _velocity *= shimmer ? 0.375f : honey ? 0.25f : 0.5f;

            if (touchingLiquid != wasTouchingLiquid)
            {
                byte splashType = touchingLiquid ? activeLiquidType : IsInLava ? LiquidSim.LiquidLava :
                    IsInHoney ? LiquidSim.LiquidHoney : IsInShimmer ? LiquidSim.LiquidShimmer : LiquidSim.LiquidWater;
                var splash = splashType == LiquidSim.LiquidLava ? new Color(1f, 0.4f, 0.12f) :
                    splashType == LiquidSim.LiquidHoney ? new Color(1f, 0.67f, 0.15f) :
                    splashType == LiquidSim.LiquidShimmer ? new Color(0.84f, 0.58f, 1f) : new Color(0.36f, 0.65f, 1f);
                Vector2? boundary = touchingLiquid ? exposedSurface : _lastLiquidSurface;
                if (!boundary.HasValue && touchingLiquid && TryFindWaterSurfaceAbove(pos.x, pTop, 3, out float foundSurface))
                    boundary = new Vector2(pos.x, foundSurface);
                Vector2 splashPosition = boundary ?? new Vector2(pos.x, pos.y + 0.5f);
                float surfY = splashPosition.y;
                // Vanilla WaterShaderData: entry/exit ripple strength = 3 * (0.05 * sqrt(velPx)), 0.3x in honey/lava.
                float entryVelPx = entrySpeed / TerrariaPhysics.VelocityScale;
                float entryBase = 0.05f * Mathf.Sqrt(Mathf.Max(0.4f, entryVelPx));
                if (splashType == LiquidSim.LiquidHoney || splashType == LiquidSim.LiquidLava) entryBase *= 0.3f;
                float entryStrength = Mathf.Clamp(entryBase * 3.0f * 2.2f, 0.14f, 0.58f);
                DustManager.SpawnColorBurst(splashPosition, splash, touchingLiquid ? 10 : 5);
                WaterWaveField.QueueRipple(splashPosition + Vector2.down * 0.15f, radius: 1.35f,
                    strength: touchingLiquid ? entryStrength : -entryStrength * 0.75f);
                if (boundary.HasValue)
                {
                    float amplitude = Mathf.Clamp(entryBase * 2.5f, 0.12f, 0.25f);
                    TerrariaChunkRenderer.EmitWaterRippleImpulse(splashPosition.x, surfY,
                        amplitude: touchingLiquid ? amplitude : -amplitude * 0.6f, maxRadius: 4.2f, duration: 0.85f);
                }
                if (touchingLiquid && splashType != LiquidSim.LiquidLava)
                {
                    // Diving into water releases a lively cluster of entry bubbles.
                    for (int b = 0; b < 4; b++)
                        DustManager.SpawnBubble(new Vector2(pos.x + UnityEngine.Random.Range(-0.42f, 0.42f), Mathf.Min(surfY - 0.12f, pos.y + 0.45f + b * 0.16f)),
                            maxLife: UnityEngine.Random.Range(0.95f, 1.45f), scaleMult: UnityEngine.Random.Range(0.65f, 1.05f), liquidType: splashType);
                }
                SoundManager.PlayLiquidSplash(splashType, big: touchingLiquid);
            }

            if (exposedSurface.HasValue || !touchingLiquid)
                _lastLiquidSurface = exposedSurface;

            if (_shimmerExitCooldown > 0f)
                _shimmerExitCooldown = Mathf.Max(0f, _shimmerExitCooldown - dt);

            IsWet = wet;
            IsInLava = lava;
            IsInHoney = honey;
            IsInShimmer = shimmer;
            IsSubmerged = submerged;

            UpdateUnderwaterBubblesAndRipples(dt, pos, pBottom, pTop, activeLiquidType, wet, submerged,
                highestLiquidTop, exposedSurface);

            if (IsMerfolkSwimming) AddBuff(BuffID.Merfolk, 3 * TerrariaPhysics.FixedTickDt);
            if (wet || honey || shimmer)
                ResetFallStart(pos.y);
            if (honey)
                AddBuff(BuffID.Honey, 30f);
            if (IsInvincible) return;
            if (shimmer && submerged && !_hasShimmerCloak && _shimmerExitCooldown <= 0f && !HasBuff(BuffID.Shimmer))
            {
                AddBuff(BuffID.Shimmer, 5.5f);
                DustManager.SpawnColorBurst(Center, new Color(0.84f, 0.58f, 1.0f), 10);
            }

            if (HasBuff(BuffID.ObsidianSkin) || IsLavaSharkMount(ActiveMount))
                lava = false;
            bool lavaProtected = LavaImmuneRemaining > 0f;
            UpdateLavaImmunity(dt, lava);
            _lavaCooldown = Mathf.Max(0f, _lavaCooldown - dt);
            if (lava && !lavaProtected && _lavaCooldown <= 0f)
            {
                bool ashWood = ActiveArmorSet.BenefitKey == "AshWood";
                int damage = _world.RemixWorld ? 200 : 80;
                int burnTicks = _world.RemixWorld ? 630 : 420;
                if (ashWood)
                {
                    damage = _world.RemixWorld ? 72 : 40;
                    burnTicks -= 210;
                }
                if (_hasObsidianRose)
                {
                    damage -= 45;
                    burnTicks -= 210;
                }
                if (damage > 0 && HurtPlayer(damage, 0f, 0f, PlayerDeathReason.ByLava()) && burnTicks > 0)
                    AddBuff(BuffID.OnFire, burnTicks * TerrariaPhysics.FixedTickDt);
            }

            if (IsInLava || shimmer) return;
            bool usingReed = _inventory != null && _inventory.SelectedSlot.itemId == ItemID.BreathingReed && !IsSwinging;
            bool reedInAir = usingReed && IsBreathingReedAboveLiquid(GravDir > 0 ? mouthTop : mouthBottom);
            if (!submerged || reedInAir || HasBuff(BuffID.Gills) || HasBuff(BuffID.Merfolk) || IsMerfolkSwimming)
            {
                _breathTicks = 0;
                Breath = Mathf.Min(BreathMax, Breath + 3);
                return;
            }

            int interval = usingReed ? 14 : 7;
            if (_hasDivingHelmet) interval *= 6;
            if (++_breathTicks < interval) return;
            _breathTicks = 0;
            Breath = Mathf.Max(0, Breath - 1);
            if (Breath % 3 == 0)
            {
                float mouthY = GravDir > 0 ? pos.y + Height * 0.72f : pos.y + Height * 0.28f;
                DustManager.SpawnBubble(new Vector2(pos.x + _facing * 0.20f, mouthY), liquidType: activeLiquidType);
            }
            if (Breath == 0 && _saveData != null)
            {
                _saveData.StatLife = Mathf.Max(0, _saveData.StatLife - 2);
                _regenDelayTimer = 5f;
                if (_saveData.StatLife == 0) HandleDeath(PlayerDeathReason.ByDrown());
            }
        }

        private void UpdateUnderwaterBubblesAndRipples(
            float dt, Vector2 pos, float pBottom, float pTop,
            byte liquidType, bool wet, bool submerged, float highestLiquidTop, Vector2? exposedSurface)
        {
            if (!wet)
            {
                _underwaterBubbleTimer = 0.08f;
                _swimBubbleTimer = 0.06f;
                _liquidRippleTimer = 0.04f;
                return;
            }

            // 1. Ambient mouth bubbles whenever submerged in water/honey/shimmer (even with Gills/Merfolk/Invincible).
            if (submerged && liquidType != LiquidSim.LiquidLava)
            {
                _underwaterBubbleTimer -= dt;
                if (_underwaterBubbleTimer <= 0f)
                {
                    _underwaterBubbleTimer = UnityEngine.Random.Range(0.28f, 0.52f);
                    float mouthY = GravDir > 0 ? pos.y + Height * 0.72f : pos.y + Height * 0.28f;
                    Vector2 mouthPos = new Vector2(pos.x + _facing * 0.20f, mouthY);
                    DustManager.SpawnBubble(mouthPos, UnityEngine.Random.Range(1.1f, 1.7f), UnityEngine.Random.Range(0.75f, 1.12f), liquidType);
                    if (UnityEngine.Random.value < 0.45f)
                        DustManager.SpawnBubble(mouthPos + new Vector2(UnityEngine.Random.Range(-0.14f, 0.14f), -0.08f),
                            UnityEngine.Random.Range(0.9f, 1.4f), UnityEngine.Random.Range(0.48f, 0.72f), liquidType);
                }
            }

            float speed = _velocity.magnitude;
            float horizSpeed = Mathf.Abs(_velocity.x);

            // 2. Vanilla WaterShaderData.DrawWaves parity:
            //    num1 = 0.05 * sqrt(velPxPerTick), * 0.3 in honey/lava; wake strength = 0.5 * num1; ZERO when stationary!
            float velPx = speed / TerrariaPhysics.VelocityScale;
            if (velPx > 0.18f)
            {
                _liquidRippleTimer -= dt;
                if (_liquidRippleTimer <= 0f)
                {
                    _liquidRippleTimer = Mathf.Clamp(0.16f - velPx * 0.012f, 0.09f, 0.16f);
                    float num1 = 0.05f * Mathf.Sqrt(velPx);
                    if (liquidType == LiquidSim.LiquidHoney || liquidType == LiquidSim.LiquidLava)
                        num1 *= 0.3f;

                    float bodyY = Mathf.Clamp(submerged ? pos.y + Height * 0.45f : pos.y + 0.42f,
                        pBottom + 0.15f, highestLiquidTop - 0.08f);

                    // Vanilla continuous wake: subtle localized refraction behind moving body (no frequent bright rings).
                    float wakeStrength = Mathf.Clamp(0.5f * num1 * 2.8f, 0.05f, 0.24f);
                    WaterWaveField.QueueDirectionalWake(
                        new Vector2(pos.x, bodyY),
                        _velocity,
                        radius: 1.05f,
                        strength: wakeStrength);

                    if (exposedSurface is Vector2 surface)
                    {
                        TerrariaChunkRenderer.EmitWaterRippleImpulse(
                            surface.x, surface.y,
                            amplitude: Mathf.Clamp(num1 * 0.65f, 0.025f, 0.09f),
                            maxRadius: 2.8f,
                            duration: 0.55f);

                        if (horizSpeed > 2.2f && UnityEngine.Random.value < 0.22f)
                        {
                            Color dropletCol = liquidType == LiquidSim.LiquidLava ? new Color(1f, 0.45f, 0.14f) :
                                liquidType == LiquidSim.LiquidHoney ? new Color(1f, 0.72f, 0.18f) :
                                liquidType == LiquidSim.LiquidShimmer ? new Color(0.86f, 0.60f, 1f) : new Color(0.45f, 0.78f, 1f);
                            DustManager.SpawnColorBurst(surface, dropletCol, 2, 2.2f);
                        }
                    }
                    else if (TryFindWaterSurfaceAbove(pos.x, pTop, 3, out float aboveSurfY))
                    {
                        TerrariaChunkRenderer.EmitWaterRippleImpulse(
                            pos.x, aboveSurfY,
                            amplitude: Mathf.Clamp(num1 * 0.35f, 0.015f, 0.05f),
                            maxRadius: 2.2f,
                            duration: 0.48f);
                    }
                }
            }

            // 3. Trailing swim/walk bubbles when moving through water/honey/shimmer.
            if (liquidType != LiquidSim.LiquidLava && speed > 1.25f)
            {
                _swimBubbleTimer -= dt;
                if (_swimBubbleTimer <= 0f)
                {
                    _swimBubbleTimer = Mathf.Clamp(0.20f - speed * 0.011f, 0.08f, 0.18f);
                    float trailX = pos.x - (horizSpeed > 0.4f ? Mathf.Sign(_velocity.x) * 0.25f : 0f) + UnityEngine.Random.Range(-0.22f, 0.22f);
                    float maxBubbleY = highestLiquidTop - 0.15f;
                    float bubbleY = Mathf.Min(maxBubbleY, pos.y + UnityEngine.Random.Range(0.22f, submerged ? Height * 0.68f : 0.65f));
                    if (bubbleY > pBottom)
                        DustManager.SpawnBubble(new Vector2(trailX, bubbleY), UnityEngine.Random.Range(0.85f, 1.35f), UnityEngine.Random.Range(0.45f, 0.80f), liquidType);
                }
            }
        }

        private bool TryFindWaterSurfaceAbove(float worldX, float startWorldY, int maxTiles, out float surfaceY)
        {
            surfaceY = 0f;
            int tx = WorldMap.WorldToTileX(worldX);
            int startTy = WorldMap.WorldToTileY(startWorldY);
            for (int step = 0; step <= maxTiles; step++)
            {
                int ty = startTy - step;
                if (!_world.InBounds(tx, ty)) return false;
                if (TileRules.IsSolid(_world, tx, ty)) return false;
                int index = _world.Index(tx, ty);
                byte amt = _world.Liquid[index];
                if (amt == 0) return false;
                bool aboveEmpty = ty <= 0 || _world.Liquid[_world.Index(tx, ty - 1)] == 0;
                if (aboveEmpty)
                {
                    surfaceY = TerrariaChunkRenderer.GetExposedLiquidHeight(_world, tx, ty, amt, _world.LiquidType[index]);
                    return true;
                }
            }
            return false;
        }

        private bool IsBreathingReedAboveLiquid(float mouthEdgeY)
        {
            int tx = WorldMap.WorldToTileX(transform.position.x);
            int startTy = WorldMap.WorldToTileY(mouthEdgeY);
            int stepDir = GravDir > 0 ? -1 : 1;
            for (int step = 1; step <= 3; step++)
            {
                int ty = startTy + step * stepDir;
                if (!_world.InBounds(tx, ty) || TileRules.IsSolid(_world, tx, ty))
                    return false;
                if (_world.Liquid[_world.Index(tx, ty)] == 0)
                    return true;
            }
            return false;
        }

        private bool TryFindSlopeOrStepY(float targetX, float curY, float maxClimb, out float climbY)
        {
            climbY = curY;
            float xL = targetX - HalfWidth + 0.04f;
            float xR = targetX + HalfWidth - 0.04f;
            int minX = WorldMap.WorldToTileX(xL);
            int maxX = WorldMap.WorldToTileX(xR);
            int minY = WorldMap.WorldToTileY(curY + Height - 0.02f);
            int maxY = WorldMap.WorldToTileY(curY + 0.01f);

            float needed = curY;
            bool found = false;
            for (int tx = minX; tx <= maxX; tx++)
            {
                for (int ty = minY; ty <= maxY; ty++)
                {
                    if (!TileRules.IsSolid(_world, tx, ty)) continue;
                    TerrariaPhysics.GetTileVerticalBounds(_world, tx, ty, xL, xR, out float floorY, out float ceilY);
                    if (curY < floorY - 0.005f && curY + Height > ceilY + 0.01f)
                    {
                        if (floorY - curY > maxClimb) return false;
                        if (floorY > needed)
                        {
                            needed = floorY;
                            found = true;
                        }
                    }
                }
            }
            if (!found) return false;
            climbY = needed;
            return true;
        }

        private bool TryFindFloorInRange(float x, float maxY, float minY, out float bestFloorY)
        {
            bestFloorY = float.NegativeInfinity;
            float xL = x - HalfWidth + 0.04f;
            float xR = x + HalfWidth - 0.04f;
            int tx0 = WorldMap.WorldToTileX(xL);
            int tx1 = WorldMap.WorldToTileX(xR);
            int ty0 = WorldMap.WorldToTileY(maxY + 0.5f);
            int ty1 = WorldMap.WorldToTileY(minY - 0.05f);

            bool found = false;
            for (int ty = ty0; ty <= ty1; ty++)
            {
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    if (TileRules.IsSolid(_world, tx, ty))
                    {
                        TerrariaPhysics.GetTileVerticalBounds(_world, tx, ty, xL, xR, out float floorY, out _);
                        if (floorY <= maxY && floorY >= minY && floorY > bestFloorY)
                        {
                            bestFloorY = floorY;
                            found = true;
                        }
                    }
                    else if (_dropThroughTimer <= 0f && TileRules.IsSolidTop(_world, tx, ty))
                    {
                        float platY = -ty;
                        if (platY <= maxY && platY >= minY && platY > bestFloorY)
                        {
                            bestFloorY = platY;
                            found = true;
                        }
                    }
                }
            }
            return found;
        }

        private bool IsStandingOnPlatform(Vector2 feetPos)
        {
            if (_world == null) return false;
            float xL = feetPos.x - HalfWidth + 0.04f;
            float xR = feetPos.x + HalfWidth - 0.04f;
            int minX = WorldMap.WorldToTileX(xL);
            int maxX = WorldMap.WorldToTileX(xR);
            int ty = WorldMap.WorldToTileY(feetPos.y - 0.08f);
            for (int tx = minX; tx <= maxX; tx++)
            {
                if (!TileRules.IsSolid(_world, tx, ty) && TileRules.IsSolidTop(_world, tx, ty))
                    return true;
            }
            return false;
        }

        private void ResolveTileOverlap(ref Vector2 pos)
        {
            for (float lift = 0.1f; lift <= 2.2f; lift += 0.2f)
            {
                Vector2 upCand = new Vector2(pos.x, pos.y + lift);
                if (!OverlapsSolid(upCand))
                {
                    pos = upCand;
                    if (_velocity.y < 0f) _velocity.y = 0f;
                    return;
                }
            }
            for (float dx = 0.25f; dx <= 1.25f; dx += 0.25f)
            {
                Vector2 rightCand = new Vector2(pos.x + dx, pos.y);
                if (!OverlapsSolid(rightCand)) { pos = rightCand; return; }
                Vector2 leftCand = new Vector2(pos.x - dx, pos.y);
                if (!OverlapsSolid(leftCand)) { pos = leftCand; return; }
            }
        }

        private bool OverlapsSolid(Vector2 feetPos)
        {
            float xL = feetPos.x - HalfWidth + 0.04f;
            float xR = feetPos.x + HalfWidth - 0.04f;
            int minX = WorldMap.WorldToTileX(xL);
            int maxX = WorldMap.WorldToTileX(xR);
            int minY = WorldMap.WorldToTileY(feetPos.y + Height - 0.02f);
            int maxY = WorldMap.WorldToTileY(feetPos.y + 0.02f);

            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    if (!TileRules.IsSolid(_world, x, y)) continue;
                    TerrariaPhysics.GetTileVerticalBounds(_world, x, y, xL, xR, out float floorY, out float ceilY);
                    if (feetPos.y < floorY - 0.01f && (feetPos.y + Height) > ceilY + 0.01f)
                        return true;
                }
            }
            return false;
        }
    }
}
