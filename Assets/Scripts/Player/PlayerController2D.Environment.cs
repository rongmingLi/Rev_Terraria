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

        private void UpdateLiquidState(float dt)
        {
            Vector2 pos = transform.position;
            float pLeft = pos.x - HalfWidth + 0.08f;
            float pRight = pos.x + HalfWidth - 0.08f;
            float pBottom = pos.y + 0.05f;
            float pTop = pos.y + Height - 0.05f;
            float headBottom = pos.y + Height - 0.45f;

            int minX = Mathf.Max(0, WorldMap.WorldToTileX(pLeft));
            int maxX = Mathf.Min(_world.Width - 1, WorldMap.WorldToTileX(pRight));
            int minY = Mathf.Max(0, WorldMap.WorldToTileY(pTop));
            int maxY = Mathf.Min(_world.Height - 1, WorldMap.WorldToTileY(pBottom));

            bool wet = false;
            bool lava = false;
            bool honey = false;
            bool shimmer = false;
            bool submerged = false;

            for (int ty = minY; ty <= maxY; ty++)
            {
                for (int tx = minX; tx <= maxX; tx++)
                {
                    int idx = _world.Index(tx, ty);
                    byte amt = _world.Liquid[idx];
                    if (amt < 16) continue;

                    float tileBottom = -(ty + 1);
                    float liqTop = tileBottom + (amt / 255f);
                    if (pBottom < liqTop && pTop > tileBottom)
                    {
                        wet = true;
                        byte lType = _world.LiquidType[idx];
                        if (lType == 1) lava = true;
                        else if (lType == 2) honey = true;
                        else if (lType == 3) shimmer = true;
                        if (headBottom < liqTop && pTop > tileBottom)
                            submerged = true;
                    }
                }
            }

            if (wet != IsWet)
            {
                int splashX = WorldMap.WorldToTileX(pos.x);
                int splashY = WorldMap.WorldToTileY(pos.y + 0.5f);
                DustManager.SpawnTileDust(splashX, splashY, TileID.WaterCandle, 6);
                SoundManager.PlaySplash(wet);
                if (wet)
                {
                    _velocity.y *= honey ? 0.25f : 0.45f;
                    ResetFallStart(pos.y);
                }
            }

            if (_shimmerExitCooldown > 0f)
                _shimmerExitCooldown = Mathf.Max(0f, _shimmerExitCooldown - dt);

            IsWet = wet;
            IsInLava = lava;
            IsInHoney = honey;
            IsInShimmer = shimmer;
            IsSubmerged = submerged;
            if (wet || honey || shimmer)
                ResetFallStart(pos.y);
            if (honey)
                AddBuff(BuffID.Honey, 30f);
            if (IsInvincible) return;
            if (shimmer && submerged && _shimmerExitCooldown <= 0f && !HasBuff(BuffID.Shimmer))
            {
                AddBuff(BuffID.Shimmer, 5.5f);
                DustManager.SpawnColorBurst(Center, new Color(0.84f, 0.58f, 1.0f), 10);
            }

            UpdateLavaImmunity(dt, lava);
            if (_lavaCooldown > 0f)
                _lavaCooldown = Mathf.Max(0f, _lavaCooldown - dt);
            if (lava && _lavaCooldown <= 0f && !HasBuff(BuffID.ObsidianSkin) && LavaImmuneRemaining <= 0f)
            {
                _lavaCooldown = 0.5f;
                int lavaDmg = _hasObsidianRose ? 15 : 25;
                HurtPlayer(lavaDmg, -_facing * 4f, 6f, PlayerDeathReason.ByLava());
            }

            if (submerged && !lava && !HasBuff(BuffID.Gills))
            {
                float drainRate = _hasDivingHelmet ? 7.5f : 15f;
                _breathAccum += dt * drainRate;
                if (_breathAccum >= 1f)
                {
                    int loss = (int)_breathAccum;
                    _breathAccum -= loss;
                    Breath = Mathf.Max(0, Breath - loss);
                }

                if (Breath <= 0)
                {
                    _drownTickTimer += dt;
                    if (_drownTickTimer >= 0.35f)
                    {
                        _drownTickTimer = 0f;
                        HurtPlayer(2, 0f, 0f, PlayerDeathReason.ByDrown());
                    }
                }
            }
            else
            {
                _drownTickTimer = 0f;
                if (Breath < BreathMax)
                {
                    _breathAccum += dt * 120f;
                    if (_breathAccum >= 1f)
                    {
                        int gain = (int)_breathAccum;
                        _breathAccum -= gain;
                        Breath = Mathf.Min(BreathMax, Breath + gain);
                    }
                }
                else
                {
                    _breathAccum = 0f;
                }
            }
        }

        private void GetTileVerticalBounds(int tx, int ty, float xL, float xR, out float floorY, out float ceilY)
        {
            if (_world.IsHalfBrick(tx, ty))
            {
                floorY = -ty - 0.5f;
                ceilY = -(ty + 1f);
                return;
            }

            byte slope = _world.GetSlope(tx, ty);
            if (slope == 0)
            {
                floorY = -ty;
                ceilY = -(ty + 1f);
                return;
            }

            float u0 = Mathf.Clamp01(Mathf.Max(tx, xL) - tx);
            float u1 = Mathf.Clamp01(Mathf.Min(tx + 1f, xR) - tx);
            switch (slope)
            {
                case 1: // ◣: high at left (u=0 -> -ty), low at right (u=1 -> -ty-1)
                    floorY = -ty - u0;
                    ceilY = -(ty + 1f);
                    break;
                case 2: // ◢: low at left (u=0 -> -ty-1), high at right (u=1 -> -ty)
                    floorY = -ty - (1f - u1);
                    ceilY = -(ty + 1f);
                    break;
                case 3: // ◤: flat top, bottom rises from -ty-1 (u=0) to -ty (u=1)
                    floorY = -ty;
                    ceilY = -(ty + 1f) + u0;
                    break;
                default: // 4 ◥: flat top, bottom falls from -ty (u=0) to -ty-1 (u=1)
                    floorY = -ty;
                    ceilY = -(ty + 1f) + (1f - u1);
                    break;
            }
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
                    GetTileVerticalBounds(tx, ty, xL, xR, out float floorY, out float ceilY);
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
                        GetTileVerticalBounds(tx, ty, xL, xR, out float floorY, out _);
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
                    GetTileVerticalBounds(x, y, xL, xR, out float floorY, out float ceilY);
                    if (feetPos.y < floorY - 0.01f && (feetPos.y + Height) > ceilY + 0.01f)
                        return true;
                }
            }
            return false;
        }
    }
}
