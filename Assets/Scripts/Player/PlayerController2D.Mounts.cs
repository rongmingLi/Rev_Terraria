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

        private void EnterMinecartAt(int tx, int ty, float worldX)
        {
            ExitFurnitureAndRopePose();
            DismountMountOnly();
            IsInMinecart = true;
            IsOnTrack = true;
            IsOnWrongGround = false;
            _minecartJumpTimer = 0f;
            _minecartWrongGroundTimer = 0f;
            MinecartSystem.ComputeTrackSurfaceY(_world, tx, ty, worldX, out float trackY, out float slopeDeg, out _, out _);
            _minecartSlopeDeg = slopeDeg;
            transform.position = new Vector3(worldX, trackY, -0.1f);
            _velocity.y = 0f;
            _jumpHoldTicks = 0;
            GravDir = 1;
            _isGrounded = true;
            ResetFallStart(trackY);
            AddBuff(BuffID.Minecart, 3600f);
            SoundManager.PlayMenu(true);
        }

        public bool TryMountMinecartAt(int tx, int ty)
        {
            if (_world == null || !MinecartSystem.IsTrack(_world, tx, ty))
                return false;

            float worldX = Mathf.Abs(transform.position.x - (tx + 0.5f)) <= 0.6f
                ? Mathf.Clamp(transform.position.x, tx + 0.15f, tx + 0.85f)
                : tx + 0.5f;
            EnterMinecartAt(tx, ty, worldX);
            return true;
        }

        public void DismountMinecart()
        {
            if (!IsInMinecart) return;
            IsInMinecart = false;
            IsOnTrack = false;
            IsOnWrongGround = false;
            _minecartJumpTimer = 0f;
            _minecartWrongGroundTimer = 0f;
            _minecartSlopeDeg = 0f;
            _minecartExitCooldown = 0.45f;
            for (int i = MaxBuffs - 1; i >= 0; i--)
            {
                if (BuffType[i] == BuffID.Minecart)
                    RemoveBuffAt(i);
            }
        }

        public bool ToggleMinecart()
        {
            if (IsInMinecart)
            {
                DismountMinecart();
                return true;
            }
            if (_world == null) return false;

            // 1:1 QuickMinecartSnap: check immediate player hitbox region first, then QuickMinecart reach region
            int ptx = WorldMap.WorldToTileX(Center.x);
            int pty = WorldMap.WorldToTileY(transform.position.y + 0.5f);
            if (TryMountNearestTrackInRange(ptx, pty, 1, 1))
                return true;
            return TryMountNearestTrackInRange(ptx, pty, 5, 4);
        }

        private bool TryMountNearestTrackInRange(int centerTx, int centerTy, int rangeX, int rangeY)
        {
            int bestX = -1, bestY = -1;
            float bestDistSq = float.MaxValue;
            Vector2 pc = Center;
            for (int dx = -rangeX; dx <= rangeX; dx++)
            {
                for (int dy = -rangeY; dy <= rangeY; dy++)
                {
                    int x = centerTx + dx;
                    int y = centerTy + dy;
                    if (!MinecartSystem.IsTrack(_world, x, y)) continue;
                    float distSq = Vector2.SqrMagnitude(new Vector2(x + 0.5f, y + 0.5f) - pc);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestX = x;
                        bestY = y;
                    }
                }
            }
            if (bestX < 0) return false;
            return TryMountMinecartAt(bestX, bestY);
        }

        public static MountDefinition FindMountByBuff(int buffType)
        {
            if (buffType <= 0 || !GameDataRegistry.IsInitialized) return null;
            var all = GameDataRegistry.Mounts.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].buff == buffType)
                    return all[i];
            }
            return null;
        }

        public bool ToggleMount(int mountId)
        {
            if (mountId < 0 || !GameDataRegistry.IsInitialized) return false;
            var def = GameDataRegistry.Mounts.GetById(mountId);
            if (def == null) return false;
            ExitFurnitureAndRopePose();

            if (ActiveMountId == mountId)
            {
                Dismount();
                return true;
            }

            Dismount();
            ActiveMountId = mountId;
            _mountFlightTimer = def.flightTimeMax / 60f;
            if (def.buff > 0)
                AddBuff(def.buff, 3600f);
            DustManager.SpawnColorBurst(Center, new Color(0.85f, 0.92f, 1f, 0.9f), 10, 4.5f);
            return true;
        }

        private void DismountMountOnly()
        {
            if (ActiveMountId < 0) return;
            var prev = ActiveMount;
            ActiveMountId = -1;
            _mountFlightTimer = 0f;
            if (prev != null && prev.buff > 0)
            {
                for (int i = MaxBuffs - 1; i >= 0; i--)
                {
                    if (BuffType[i] == prev.buff)
                        RemoveBuffAt(i);
                }
            }
        }

        public void Dismount()
        {
            DismountMountOnly();
            DismountMinecart();
        }
    }
}
