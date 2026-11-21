using System;
using TerrariaMod.ID;
using UnityEngine;

namespace TerrariaMod.World
{
    public struct MinecartStepResult
    {
        public bool OnTrack;
        public bool OnWrongGround;
        public bool ShouldDismount;
        public bool Jumped;
        public bool HitBumper;
        public bool HitBouncyBumper;
        public float SlopeDeg;
        public int TrackTileX;
        public int TrackTileY;
    }

    /// <summary>
    /// 1:1 vanilla-aligned Minecart physics, track framing, endpoint bumpers, and off-track dismount logic
    /// matching Terraria.Minecart & Terraria.Player track/wrong-ground behavior.
    /// </summary>
    public static class MinecartSystem
    {
        public const byte EndpointBumper = 0; // RegularBumperDecoration: stops cart at track end
        public const byte EndpointBouncy = 1; // BouncyBumperDecoration: bounces cart back
        public const byte EndpointOpen = 2;   // OpenEnd: rolls off into midair / onto adjacent terrain

        public static bool IsTrack(WorldMap world, int tx, int ty)
        {
            return world != null && world.InBounds(tx, ty) && world.IsActive(tx, ty) &&
                   world.GetTileType(tx, ty) == TileID.MinecartTrack;
        }

        public static bool FindNeighborTrackOffsetY(
            WorldMap world, int tx, int ty, int dirX, bool preferUp, bool preferDown, out int dyOut)
        {
            int nx = tx + dirX;
            if (preferUp)
            {
                if (IsTrack(world, nx, ty - 1)) { dyOut = -1; return true; }
                if (IsTrack(world, nx, ty)) { dyOut = 0; return true; }
                if (IsTrack(world, nx, ty + 1)) { dyOut = 1; return true; }
            }
            else if (preferDown)
            {
                if (IsTrack(world, nx, ty + 1)) { dyOut = 1; return true; }
                if (IsTrack(world, nx, ty)) { dyOut = 0; return true; }
                if (IsTrack(world, nx, ty - 1)) { dyOut = -1; return true; }
            }
            else
            {
                if (IsTrack(world, nx, ty)) { dyOut = 0; return true; }
                if (IsTrack(world, nx, ty - 1)) { dyOut = -1; return true; }
                if (IsTrack(world, nx, ty + 1)) { dyOut = 1; return true; }
            }
            dyOut = 0;
            return false;
        }

        public static void FrameTrack(WorldMap world, int x, int y)
        {
            if (!IsTrack(world, x, y)) return;

            bool hasL = FindNeighborTrackOffsetY(world, x, y, -1, false, false, out int dyL);
            bool hasR = FindNeighborTrackOffsetY(world, x, y, +1, false, false, out int dyR);
            int idx = world.Index(x, y);

            short fx = 0;
            short fy = 0;

            if (!hasL && !hasR)
            {
                fx = 0; fy = 0; // isolated flat segment
            }
            else if (hasL && hasR)
            {
                if (dyL == 1 && dyR == -1) { fx = 18; fy = 54; }      // '/' continuous ascending slope
                else if (dyL == -1 && dyR == 1) { fx = 0; fy = 54; }  // '\' continuous descending slope
                else if (dyL == 0 && dyR == -1) { fx = 0; fy = 18; }  // flat-left to up-right
                else if (dyL == -1 && dyR == 0) { fx = 18; fy = 18; } // up-left to flat-right
                else if (dyL == 0 && dyR == 1) { fx = 18; fy = 36; }  // flat-left to down-right
                else if (dyL == 1 && dyR == 0) { fx = 0; fy = 36; }   // down-left to flat-right
                else { fx = 18; fy = 0; }                             // flat continuous middle
            }
            else if (!hasL && hasR)
            {
                if (dyR == -1) { fx = 18; fy = 54; } // bottom-left end connecting up-right
                else if (dyR == 1) { fx = 90; fy = 0; } // top-left end dropping down-right
                else { fx = 36; fy = 0; } // left flat end
            }
            else // hasL && !hasR
            {
                if (dyL == 1) { fx = 72; fy = 0; } // top-right end dropping down-left
                else if (dyL == -1) { fx = 0; fy = 54; } // bottom-right end connecting up-left
                else { fx = 54; fy = 0; } // right flat end
            }

            world.FrameX[idx] = fx;
            world.FrameY[idx] = fy;
        }

        public static bool PoundTrack(WorldMap world, int x, int y)
        {
            if (!IsTrack(world, x, y)) return false;
            byte cur = world.GetSlope(x, y);
            byte next = (byte)((cur + 1) % 3); // 0:Bumper -> 1:Bouncy -> 2:Open -> 0
            world.SetTileShape(x, y, false, next);
            FrameTrack(world, x, y);
            return true;
        }

        public static void ComputeTrackSurfaceY(
            WorldMap world, int tx, int ty, float worldX,
            out float surfaceY, out float slopeDeg, out bool hasLeft, out bool hasRight)
        {
            hasLeft = FindNeighborTrackOffsetY(world, tx, ty, -1, false, false, out int dyL);
            hasRight = FindNeighborTrackOffsetY(world, tx, ty, +1, false, false, out int dyR);

            float centerY = -ty - 0.1f;
            float yL = centerY;
            float yR = centerY;
            if (hasLeft)
                yL = dyL > 0 ? centerY - 0.5f : (dyL < 0 ? centerY + 0.5f : centerY);
            if (hasRight)
                yR = dyR > 0 ? centerY - 0.5f : (dyR < 0 ? centerY + 0.5f : centerY);

            float u = Mathf.Clamp01(worldX - tx);
            surfaceY = Mathf.Lerp(yL, yR, u);
            slopeDeg = Mathf.Atan2(yR - yL, 1f) * Mathf.Rad2Deg;
        }

        public static void StepMinecart(
            WorldMap world,
            ref Vector2 pos,
            ref Vector2 vel,
            float inputX,
            bool upHeld,
            bool downHeld,
            bool jumpPressed,
            bool wasGrounded,
            bool prevOnTrack,
            float dt,
            ref float jumpSuppressTimer,
            ref float wrongGroundTimer,
            out MinecartStepResult res)
        {
            res = default;
            if (world == null) return;

            if (jumpSuppressTimer > 0f)
                jumpSuppressTimer = Mathf.Max(0f, jumpSuppressTimer - dt);

            if (jumpPressed && (wasGrounded || prevOnTrack))
            {
                vel.y = 14f;
                jumpSuppressTimer = 0.18f;
                res.Jumped = true;
                return;
            }

            bool skipSnapForJump = jumpSuppressTimer > 0f && vel.y > 0f;
            if (!skipSnapForJump)
            {
                int rtx = WorldMap.WorldToTileX(pos.x);
                int rty = WorldMap.WorldToTileY(pos.y + 0.5f);
                int[] dyOrder = upHeld ? new[] { -1, 0, 1 } : (downHeld ? new[] { 1, 0, -1 } : new[] { 0, -1, 1 });

                for (int k = 0; k < dyOrder.Length; k++)
                {
                    int trackTy = rty + dyOrder[k];
                    if (!IsTrack(world, rtx, trackTy)) continue;

                    ComputeTrackSurfaceY(world, rtx, trackTy, pos.x, out float trackY, out float slopeDeg, out bool hasL, out bool hasR);
                    float distY = Mathf.Abs(pos.y - trackY);
                    if (distY <= 0.85f && (vel.y <= 0.6f || prevOnTrack || distY <= 0.4f))
                    {
                        res.OnTrack = true;
                        res.SlopeDeg = slopeDeg;
                        res.TrackTileX = rtx;
                        res.TrackTileY = trackTy;
                        wrongGroundTimer = 0f;

                        // Vanilla Minecart horizontal acceleration & slope gravity
                        if (Mathf.Abs(inputX) > 0.05f)
                            vel.x = Mathf.MoveTowards(vel.x, inputX * 26f, 45f * dt);
                        else
                        {
                            if (Mathf.Abs(slopeDeg) > 1f)
                                vel.x -= Mathf.Sin(slopeDeg * Mathf.Deg2Rad) * 14f * dt;
                            vel.x = Mathf.MoveTowards(vel.x, 0f, 10f * dt);
                        }

                        // Endpoint Bumper / Bouncy / OpenEnd handling (vanilla FrameTrack + TrackCollision)
                        byte endMode = world.GetSlope(rtx, trackTy);
                        if (!hasL && pos.x <= rtx + 0.35f && vel.x < 0f)
                        {
                            if (endMode == EndpointBouncy)
                            {
                                pos.x = rtx + 0.35f;
                                vel.x = Mathf.Max(8f, -vel.x * 0.9f);
                                res.HitBouncyBumper = true;
                            }
                            else if (endMode != EndpointOpen)
                            {
                                pos.x = rtx + 0.35f;
                                vel.x = 0f;
                                res.HitBumper = true;
                            }
                        }
                        else if (!hasR && pos.x >= rtx + 0.65f && vel.x > 0f)
                        {
                            if (endMode == EndpointBouncy)
                            {
                                pos.x = rtx + 0.65f;
                                vel.x = -Mathf.Max(8f, vel.x * 0.9f);
                                res.HitBouncyBumper = true;
                            }
                            else if (endMode != EndpointOpen)
                            {
                                pos.x = rtx + 0.65f;
                                vel.x = 0f;
                                res.HitBumper = true;
                            }
                        }

                        pos.y = trackY;
                        vel.y = 0f;
                        break;
                    }
                }
            }

            if (!res.OnTrack)
            {
                if (wasGrounded)
                {
                    // Grounded off-track: zero horizontal cart drive + rapid braking
                    res.OnWrongGround = true;
                    vel.x = Mathf.MoveTowards(vel.x, 0f, 38f * dt);
                }
                else
                {
                    // Airborne off-track (gap jump / open-end launch): gentle air nudge, preserve momentum
                    if (Mathf.Abs(inputX) > 0.1f)
                        vel.x = Mathf.MoveTowards(vel.x, inputX * 14f, 10f * dt);
                }
            }
        }

        /// <summary>
        /// Evaluates post-collision grounded state: if cart has landed or rolled onto non-track ground,
        /// engages OnWrongGround braking and dismounts automatically (vanilla Player.Update onWrongGround + safe settle).
        /// </summary>
        public static void EvaluatePostCollision(
            bool onTrack,
            bool isGroundedAfterCollision,
            bool leftJustPressed,
            bool rightJustPressed,
            float dt,
            ref Vector2 vel,
            ref float wrongGroundTimer,
            out bool shouldDismount,
            out bool isOnWrongGround)
        {
            if (onTrack || !isGroundedAfterCollision)
            {
                wrongGroundTimer = 0f;
                shouldDismount = false;
                isOnWrongGround = false;
                return;
            }

            isOnWrongGround = true;
            vel.x = Mathf.MoveTowards(vel.x, 0f, 38f * dt);
            wrongGroundTimer += dt;
            shouldDismount = leftJustPressed || rightJustPressed ||
                             wrongGroundTimer >= 0.14f || Mathf.Abs(vel.x) <= 2.5f;
        }
    }
}
