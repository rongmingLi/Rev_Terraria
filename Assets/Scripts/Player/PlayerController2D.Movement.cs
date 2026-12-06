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

        private static bool IsSlimeMount(MountDefinition mount)
        {
            if (mount == null) return false;
            return mount.id == 3 || mount.id == 43 || mount.id == 50 ||
                   (!string.IsNullOrEmpty(mount.internalName) &&
                    mount.internalName.IndexOf("Slime", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool IsLavaSharkMount(MountDefinition mount) => mount != null && mount.id == 49;

        private void UpdateMovement(float dt)
        {
            bool isStoned = HasBuff(BuffID.Stoned);
            float inputX = isStoned ? 0f : TerrariaInput.HorizontalAxisRaw();
            if (!isStoned && Mathf.Abs(_virtualMoveX) > 0.05f) inputX = _virtualMoveX;

            var activeUseDef = _inventory != null ? _inventory.GetActiveUseItemDef() : null;
            bool allowUseTurn = _channelToolKeepAlive <= 0f && activeUseDef != null && activeUseDef.useTurn && !activeUseDef.channel;
            if (!isStoned && (_swingTimer <= 0f || allowUseTurn) && Mathf.Abs(inputX) > 0.05f)
                _facing = inputX > 0 ? 1 : -1;

            bool spaceDown = !isStoned && _pendingSpaceDown;
            bool upDown = !isStoned && _pendingUpDown;
            bool leftJustPressed = !isStoned && _pendingLeftDown;
            bool rightJustPressed = !isStoned && _pendingRightDown;

            if (isStoned)
            {
                if (_grappleState != 0) ReleaseGrapple();
                _jumpHoldTicks = 0;
            }

            if (_gravFlipCooldown > 0f)
                _gravFlipCooldown = Mathf.Max(0f, _gravFlipCooldown - dt);

            bool canControlGrav = !isStoned && (HasBuff(BuffID.Gravitation) || _hasGravityGlobe);
            if ((!canControlGrav || IsInMinecart) && GravDir < 0)
            {
                GravDir = 1;
                _jumpHoldTicks = 0;
                ResetFallStart(transform.position.y);
            }
            if (canControlGrav && !IsInMinecart && _gravFlipCooldown <= 0f && upDown)
            {
                GravDir = -GravDir;
                _gravFlipCooldown = 0.2f;
                _jumpHoldTicks = 0;
                _isGrounded = false;
                ResetFallStart(transform.position.y);
                SoundManager.PlayJump(true);
                DustManager.SpawnColorBurst(Center, new Color(0.68f, 0.42f, 0.98f, 0.9f), 8, 4.5f);
            }

            bool upHeld = !isStoned && TerrariaInput.GetAction(InputActionId.Up);
            bool downHeld = !isStoned && (TerrariaInput.GetAction(InputActionId.Down) || _virtualDownHeld);
            // 1:1 Vanilla Terraria: Space (or Gamepad LT/A, Touch Jump) jumps; W/Up only controls gravitation flip & featherfall
            bool jumpPressed = spaceDown;
            bool jumpHeld = !isStoned && (TerrariaInput.GetAction(InputActionId.Jump) || _virtualJumpHeld);

            if (TryUpdateSpecialPoseMovement(dt, inputX, upHeld, downHeld, jumpPressed)) return;

            if (_grappleState == 2)
            {
                // 1:1 Player.GrappleMovement: Jump (Space) detaches with jump velocity; W/Up does NOT cancel pull
                if (spaceDown)
                {
                    ReleaseGrapple();
                    _velocity.y = GravDir * jumpVelocity;
                    _jumpHoldTicks = TerrariaPhysics.PlayerDefaultJumpTicks / 2;
                    _isGrounded = false;
                    ResetFallStart(transform.position.y);
                }
                else
                {
                    Vector2 toHook = _grapplePos - Center;
                    float dist = toHook.magnitude;

                    // 1:1 GrappleMovement -> MinecartTrack check: mount automatically once player hitbox reaches latched track
                    if (MinecartSystem.IsTrack(_world, _grappleLatchedTileX, _grappleLatchedTileY) &&
                        Mathf.Abs(Center.x - _grapplePos.x) <= 1.25f &&
                        Mathf.Abs(Center.y - _grapplePos.y) <= 1.65f)
                    {
                        int mtx = _grappleLatchedTileX;
                        int mty = _grappleLatchedTileY;
                        float mx = _grapplePos.x;
                        ReleaseGrapple();
                        EnterMinecartAt(mtx, mty, mx);
                        return;
                    }

                    Vector2 pull = dist > 0.35f ? (toHook / dist) * _grapplePullSpeed : Vector2.zero;
                    Vector2 step = pull * dt;
                    if (step.magnitude > dist) step = toHook;

                    Vector3 feet = transform.position;
                    Vector2 tryX = new Vector2(feet.x + step.x, feet.y);
                    if (!OverlapsSolid(tryX))
                        feet.x = tryX.x;
                    Vector2 tryY = new Vector2(feet.x, feet.y + step.y);
                    if (!OverlapsSolid(tryY))
                        feet.y = tryY.y;

                    transform.position = new Vector3(feet.x, feet.y, -0.1f);
                    _velocity = pull;
                    _jumpHoldTicks = 0;
                    _isGrounded = OverlapsSolid(new Vector2(feet.x, feet.y - 0.06f * GravDir));
                    ResetFallStart(feet.y);
                    return;
                }
            }

            var mount = ActiveMount;
            var wing = (mount == null || mount.canUseWings) ? _equippedWing : null;
            if (_isGrounded)
            {
                bool canExtra = mount == null || !mount.blockExtraJumps;
                _extraJumpsRemaining = canExtra ? _extraJumpCountMax : 0;
                ResetOrderedExtraJumps(canExtra);
                if (mount != null)
                    _mountFlightTimer = mount.flightTimeMax / 60f;
                _wingFlightTimer = wing != null ? (wing.flyTime / 60f) : 0f;
                _rocketBootFlightTimer = _hasRocketBoots ? GetExpandedRocketFuelSeconds() : 0f;
            }

            // Double-tap A/D dash for Shield of Cthulhu / Tabi / Master Ninja Gear
            if (_dashCooldown > 0f) _dashCooldown = Mathf.Max(0f, _dashCooldown - dt);
            if (_dashActiveTimer > 0f)
            {
                _dashActiveTimer = Mathf.Max(0f, _dashActiveTimer - dt);
                StepShieldOfCthulhuDashRam();
            }
            if (_hasDashAccessory && _dashCooldown <= 0f)
            {
                if (leftJustPressed)
                {
                    if (Time.time - _lastLeftTapTime < 0.25f)
                        TriggerDirectionalDash(-1);
                    _lastLeftTapTime = Time.time;
                }
                if (rightJustPressed)
                {
                    if (Time.time - _lastRightTapTime < 0.25f)
                        TriggerDirectionalDash(1);
                    _lastRightTapTime = Time.time;
                }
            }

            // 1:1 Vanilla gravity, liquid viscosity, space low-gravity, Featherfall, Umbrella & Stoned modifiers
            float wellFedSpeed = HasBuff(BuffID.WellFed3) ? 1.40f : (HasBuff(BuffID.WellFed2) ? 1.30f : (HasBuff(BuffID.WellFed) ? 1.20f : 1f));
            float speedMult = (_hasSprintBoots ? 1.42f : 1f) * (HasBuff(BuffID.Swiftness) ? 1.25f : 1f) * wellFedSpeed * (1f + _prefixMoveSpeedBonus + ActiveArmorSet.BonusMoveSpeed) * GetExpandedMoveSpeedMultiplier();

            float spaceGravMult = TerrariaPhysics.ComputeSpaceGravityMultiplier(-transform.position.y, _world.Height);
            bool waterSlow = IsWet && !IsMerfolkSwimming && !IsLavaSharkSwimming;
            float gravMult = IsInHoney && !IsLavaSharkSwimming
                ? TerrariaPhysics.PlayerHoneyGravityMult
                : (IsInShimmer
                    ? TerrariaPhysics.PlayerShimmerGravityMult
                    : (waterSlow ? TerrariaPhysics.PlayerWaterGravityMult : 1f));
            float fallCap = IsInHoney && !IsLavaSharkSwimming
                ? TerrariaPhysics.PlayerHoneyMaxFall
                : (IsInShimmer
                    ? TerrariaPhysics.PlayerShimmerMaxFall
                    : (waterSlow ? TerrariaPhysics.PlayerWaterMaxFall : maxFallSpeed));

            gravMult *= spaceGravMult;

            if (HasBuff(BuffID.Featherfall))
            {
                if (!downHeld)
                {
                    bool slowHold = (!canControlGrav && upHeld) || (jumpHeld && _velocity.y * GravDir < 0f);
                    if (slowHold)
                    {
                        gravMult *= TerrariaPhysics.PlayerFeatherfallUpMult;
                        fallCap = Mathf.Min(fallCap, TerrariaPhysics.PlayerSlowGlideMaxFall);
                    }
                    else
                    {
                        gravMult *= TerrariaPhysics.PlayerFeatherfallNeutralMult;
                        fallCap = Mathf.Min(fallCap, TerrariaPhysics.PlayerFeatherfallNeutralMaxFall);
                    }
                }
            }

            if ((_hasUmbrellaHat || IsHoldingUmbrella()) && !downHeld)
                fallCap = Mathf.Min(fallCap, TerrariaPhysics.PlayerSlowGlideMaxFall);

            bool isSlimeMount = IsSlimeMount(mount);
            if (isSlimeMount || (mount != null && mount.fallDamage < 1f && mount.jumpHeight >= 20))
            {
                fallCap = Mathf.Max(fallCap, maxFallSpeed * 2f);
                // Vanilla Slime Mount doubles downward fall acceleration as well as terminal velocity
                if (_velocity.y * GravDir <= 0f)
                    gravMult *= 2f;
            }

            if (HasBuff(BuffID.Stoned))
            {
                gravMult *= 2f;
                fallCap *= 2f;
            }

            float effMoveSpeed = moveSpeed * speedMult;
            float effAccel = (_isGrounded ? acceleration : acceleration * 0.72f) * GetExpandedAccelMultiplier();
            float effJumpVel = (_hasBalloon ? TerrariaPhysics.PlayerBalloonJumpSpeed : jumpVelocity)
                               + (_hasFrogLeg ? TerrariaPhysics.PlayerFrogLegJumpBoost : 0f);
            int effJumpTicks = _hasBalloon ? TerrariaPhysics.PlayerBalloonJumpTicks : TerrariaPhysics.PlayerDefaultJumpTicks;
            if (mount != null)
            {
                float mountRun = mount.dashSpeed > 0f ? mount.dashSpeed : (mount.runSpeed > 0f ? mount.runSpeed : 6f);
                effMoveSpeed = Mathf.Max(effMoveSpeed, mountRun * 2.4f * (IsWet ? 0.65f : 1f));
                if (mount.acceleration > 0f)
                    effAccel = Mathf.Max(effAccel, mount.acceleration * 180f);
                if (mount.jumpSpeed > 0f)
                    effJumpVel = Mathf.Max(effJumpVel, mount.jumpSpeed * TerrariaPhysics.VelocityScale);
                if (mount.jumpHeight > 0)
                    effJumpTicks = Mathf.Max(effJumpTicks, mount.jumpHeight);
            }
            else if (wing != null && !_isGrounded && wing.accRunSpeedOverride > 0f)
            {
                effMoveSpeed = Mathf.Max(effMoveSpeed, wing.accRunSpeedOverride * 2.5f);
                effAccel *= Mathf.Max(1f, wing.accRunAccelerationMult);
            }

            bool wingHovering = wing != null && wing.hasDownHoverStats && !_isGrounded && jumpHeld && downHeld && _wingFlightTimer > 0f;
            if (wingHovering)
            {
                float hoverSpd = wing.downHoverSpeedOverride > 0f ? wing.downHoverSpeedOverride * 2.5f : effMoveSpeed * 1.4f;
                effMoveSpeed = Mathf.Max(effMoveSpeed, hoverSpd);
                effAccel *= Mathf.Max(1f, wing.downHoverAccelerationMult * 0.35f);
            }

            if (!IsInMinecart && _dashActiveTimer <= 0f)
            {
                float targetVx = inputX * effMoveSpeed;
                _velocity.x = Mathf.MoveTowards(_velocity.x, targetVx, effAccel * dt);
            }

            Vector2 curFeetPos = transform.position;
            if (_minecartExitCooldown > 0f)
                _minecartExitCooldown = Mathf.Max(0f, _minecartExitCooldown - dt);

            if (GravDir > 0 && downHeld && _isGrounded && IsStandingOnPlatform(curFeetPos))
                _dropThroughTimer = 0.18f;
            else if (_dropThroughTimer > 0f)
                _dropThroughTimer -= dt;

            bool wantsJump = jumpPressed || (((mount != null && mount.constantJump) || _hasFrogLeg) && jumpHeld && _isGrounded);
            bool usingWingOrRocket = false;
            bool holdingVanillaJump = false;

            _isWingFlying = false;
            _isWingGliding = false;
            if (!IsInMinecart)
            {
                if (!jumpHeld)
                    _jumpHoldTicks = 0;

                if (mount != null && mount.usesHover)
                {
                    float inputY = (jumpHeld ? 1f : 0f) - (downHeld ? 1f : 0f);
                    _velocity.y = Mathf.MoveTowards(_velocity.y, inputY * effMoveSpeed * 0.85f, effAccel * dt);
                    _isGrounded = false;
                    _jumpHoldTicks = 0;
                    ResetFallStart(curFeetPos.y);
                }
                else if (wingHovering)
                {
                    _wingFlightTimer = Mathf.Max(0f, _wingFlightTimer - dt * 0.5f);
                    _velocity.y = Mathf.MoveTowards(_velocity.y, 0f, gravity * 1.6f * dt);
                    _jumpHoldTicks = 0;
                    usingWingOrRocket = true;
                    _isWingFlying = true;
                    ResetFallStart(curFeetPos.y);
                }
                else if (mount != null && mount.flightTimeMax > 0 && jumpHeld && !_isGrounded && _mountFlightTimer > 0f && _jumpHoldTicks <= 0)
                {
                    _mountFlightTimer = Mathf.Max(0f, _mountFlightTimer - dt);
                    _velocity.y = Mathf.MoveTowards(_velocity.y, GravDir * effJumpVel * 0.82f, gravity * 1.15f * dt);
                    usingWingOrRocket = true;
                    ResetFallStart(curFeetPos.y);
                }
                else if (wantsJump && _isGrounded)
                {
                    _velocity.y = GravDir * effJumpVel;
                    _jumpHoldTicks = Mathf.Max(0, effJumpTicks - 1);
                    _isGrounded = false;
                    holdingVanillaJump = true;
                    ResetFallStart(curFeetPos.y);
                    SoundManager.PlayJump(false);
                }
                else if (jumpPressed && CanSwimInLiquid && IsWet)
                {
                    _animationState.BeginSwim();
                    _velocity.y = GravDir * effJumpVel * 0.72f;
                    _jumpHoldTicks = Mathf.Max(0, Mathf.RoundToInt(effJumpTicks * 0.45f) - 1);
                    _isGrounded = false;
                    holdingVanillaJump = true;
                    ResetFallStart(curFeetPos.y);
                    SoundManager.PlayJump(false);
                }
                else if (jumpPressed && !_isGrounded && (HasAnyOrderedExtraJump() || _extraJumpsRemaining > 0))
                {
                    if (TryConsumeOrderedExtraJump(effJumpVel, effJumpTicks))
                        holdingVanillaJump = true;
                }
                else if (jumpHeld && _jumpHoldTicks > 0 && !_isGrounded)
                {
                    // 1:1 Vanilla Player.JumpMovement: sustain constant upward velocity for jumpHeight ticks without gravity
                    _velocity.y = GravDir * effJumpVel;
                    _jumpHoldTicks--;
                    holdingVanillaJump = true;
                }
                else if (wing != null && jumpHeld && !_isGrounded)
                {
                    if (_wingFlightTimer > 0f)
                    {
                        _wingFlightTimer = Mathf.Max(0f, _wingFlightTimer - dt);
                        _velocity.y = Mathf.MoveTowards(_velocity.y, GravDir * 18.5f, gravity * 1.35f * dt);
                        usingWingOrRocket = true;
                        _isWingFlying = true;
                        ResetFallStart(curFeetPos.y);
                    }
                    else if (_velocity.y * GravDir < -TerrariaPhysics.PlayerSlowGlideMaxFall)
                    {
                        // Vanilla wing slow-fall glide when flight time is exhausted
                        _velocity.y = -GravDir * TerrariaPhysics.PlayerSlowGlideMaxFall;
                        usingWingOrRocket = true;
                        _isWingGliding = true;
                        ResetFallStart(curFeetPos.y);
                    }
                    else
                    {
                        _isWingGliding = true;
                    }
                }
                else if (_hasRocketBoots && jumpHeld && !_isGrounded && _rocketBootFlightTimer > 0f)
                {
                    _rocketBootFlightTimer = Mathf.Max(0f, _rocketBootFlightTimer - dt);
                    _velocity.y = Mathf.MoveTowards(_velocity.y, GravDir * 17.5f, gravity * 1.25f * dt);
                    usingWingOrRocket = true;
                    ResetFallStart(curFeetPos.y);
                }

                if (IsLavaSharkSwimming)
                {
                    float swimY = (jumpHeld ? 1f : 0f) - (downHeld ? 1f : 0f);
                    // Vanilla Lava Shark vertical swim cap ~6 px/tick = 22.5 tiles/s.
                    _velocity.y = Mathf.MoveTowards(_velocity.y, swimY * (6f * TerrariaPhysics.VelocityScale), gravity * 1.15f * dt);
                    _isGrounded = false;
                    ResetFallStart(curFeetPos.y);
                }
                else if (isSlimeMount && (IsWet || IsInHoney) && !IsInShimmer && !downHeld)
                {
                    // Vanilla Slime Mount rapidly accelerates upward in liquid (~8.5 px/tick = 31.875 tiles/s) to breach the surface.
                    _velocity.y = Mathf.MoveTowards(_velocity.y, GravDir * (8.5f * TerrariaPhysics.VelocityScale), gravity * 1.65f * dt);
                    _isGrounded = false;
                    ResetFallStart(curFeetPos.y);
                }
                else if (_hasFloatingTube && IsWet && !IsInShimmer && !CanSwimInLiquid && !downHeld &&
                    mount == null && !usingWingOrRocket && !holdingVanillaJump)
                {
                    // Vanilla Inner Tube buoyancy: ~4.5 px/tick = 16.875 tiles/s upward cap, 0.35 px/tick^2 accel.
                    _velocity.y = Mathf.MoveTowards(_velocity.y, GravDir * (4.5f * TerrariaPhysics.VelocityScale), 0.35f * TerrariaPhysics.AccelScale * dt);
                    _isGrounded = false;
                }
                else if ((mount == null || !mount.usesHover) && !usingWingOrRocket && !holdingVanillaJump)
                {
                    float effGrav = gravity * gravMult;
                    if (GravDir > 0)
                        _velocity.y = Mathf.Max(-fallCap, _velocity.y - effGrav * dt);
                    else
                        _velocity.y = Mathf.Min(fallCap, _velocity.y + effGrav * dt);
                }
            }

            Vector2 pos = transform.position;
            bool wasGrounded = _isGrounded;

            // Shimmer phasing: vanilla velocity.Y = 2.0 px/tick (7.5 tiles/s) straight through solid tiles
            if (HasBuff(BuffID.Shimmer))
            {
                _velocity.x = 0f;
                _velocity.y = -2.0f * TerrariaPhysics.VelocityScale;
                _jumpHoldTicks = 0;
                GravDir = 1;
                pos.y = Mathf.Clamp(pos.y + _velocity.y * dt, -(_world.Height - 4f), -2f);
                transform.position = new Vector3(pos.x, pos.y, -0.1f);
                ResetFallStart(pos.y);

                bool hitBottom = pos.y <= -(_world.Height - 5f);
                bool expiring = false;
                for (int i = 0; i < MaxBuffs; i++)
                    if (BuffType[i] == BuffID.Shimmer && BuffTime[i] <= 0.12f) expiring = true;

                if ((!IsInShimmer && !OverlapsSolid(pos)) || hitBottom || expiring)
                {
                    if (OverlapsSolid(pos))
                    {
                        int curTx = WorldMap.WorldToTileX(pos.x);
                        int curTy = WorldMap.WorldToTileY(pos.y);
                        bool rescued = false;
                        for (int ry = curTy; ry >= 4; ry--)
                        {
                            Vector2 cand = new Vector2(pos.x, -ry);
                            if (!OverlapsSolid(cand))
                            {
                                transform.position = new Vector3(cand.x, cand.y, -0.1f);
                                ResetFallStart(cand.y);
                                rescued = true;
                                break;
                            }
                        }
                        if (!rescued)
                            TeleportToSpawn();
                    }
                    for (int i = MaxBuffs - 1; i >= 0; i--)
                        if (BuffType[i] == BuffID.Shimmer) RemoveBuffAt(i);
                    _shimmerExitCooldown = 1.25f;
                    _velocity.y = 0f;
                }
                return;
            }

            // 1:1 Vanilla Minecart TrackCollision, bumpers, slope tracking & off-track auto-dismount
            // Note: Vanilla Player.Update never auto-mounts by walking/standing onto rails; mounting requires QuickMount (R), TileInteractionsUse (Right-Click / E), or Grapple (F).
            bool spaceJumpPressed = spaceDown;

            if (IsInMinecart)
            {
                float cartInputX = TerrariaInput.HorizontalAxisRaw();
                if (Mathf.Abs(_virtualMoveX) > 0.05f) cartInputX = _virtualMoveX;

                MinecartSystem.StepMinecart(
                    _world,
                    ref pos,
                    ref _velocity,
                    cartInputX,
                    upHeld,
                    downHeld,
                    spaceJumpPressed,
                    wasGrounded,
                    IsOnTrack,
                    dt,
                    ref _minecartJumpTimer,
                    ref _minecartWrongGroundTimer,
                    out MinecartStepResult mcRes);

                IsOnTrack = mcRes.OnTrack;
                IsOnWrongGround = mcRes.OnWrongGround;
                _minecartSlopeDeg = mcRes.SlopeDeg;

                if (mcRes.HitBouncyBumper)
                {
                    if (Mathf.Abs(_velocity.x) > 0.1f) SetFacing(_velocity.x > 0f ? 1 : -1);
                    SoundManager.PlayDig(true);
                    DustManager.SpawnColorBurst(pos + new Vector2(0f, 0.2f), new Color(1f, 0.55f, 0.85f, 0.9f), 6, 3.5f);
                }
                else if (mcRes.HitBumper)
                {
                    SoundManager.PlayDig(false);
                }

                if (mcRes.Jumped)
                {
                    _isGrounded = false;
                    wasGrounded = false;
                    ResetFallStart(pos.y);
                    SoundManager.PlayJump(false);
                }

                if (IsOnTrack)
                {
                    _isGrounded = true;
                    wasGrounded = true;
                    ResetFallStart(pos.y);
                    if (Mathf.Abs(_velocity.x) > 0.1f) SetFacing(_velocity.x > 0f ? 1 : -1);
                    if (Mathf.Abs(_velocity.x) > 8f && UnityEngine.Random.value < 0.25f)
                        DustManager.SpawnColorBurst(pos + new Vector2(-_facing * 0.4f, 0.15f), new Color(1f, 0.78f, 0.28f, 0.9f), 1, 2.5f);
                }
                else
                {
                    _velocity.y = Mathf.Max(-fallCap, _velocity.y - gravity * gravMult * dt);
                }
            }

            // Anti-trap/anti-sink safeguard: if feet ever overlap a solid tile (actuated close, lag, slope corner), pop upward/clear
            if (OverlapsSolid(pos))
                ResolveTileOverlap(ref pos);

            // Horizontal move + vanilla slope climb + 1-tile Terraria auto-step
            float travelDt = dt * LiquidTravelScale;
            float targetX = pos.x + _velocity.x * travelDt;
            if (!OverlapsSolid(new Vector2(targetX, pos.y)))
            {
                pos.x = targetX;
                if (GravDir > 0 && wasGrounded && _velocity.y <= 0f)
                {
                    float maxStick = Mathf.Max(0.2f, Mathf.Abs(_velocity.x * travelDt) * 1.25f + 0.08f);
                    if (TryFindFloorInRange(pos.x, pos.y + 0.02f, pos.y - maxStick, out float stickY) &&
                        !OverlapsSolid(new Vector2(pos.x, stickY)))
                    {
                        pos.y = stickY;
                    }
                }
            }
            else if (GravDir > 0 && wasGrounded &&
                     TryFindSlopeOrStepY(targetX, pos.y, 1.05f, out float climbY) &&
                     !OverlapsSolid(new Vector2(targetX, climbY)))
            {
                pos.x = targetX;
                pos.y = climbY;
            }
            else
            {
                _velocity.x = 0f;
            }

            // Swept vertical move (respects GravDir=+1 floor landing and GravDir=-1 inverted ceiling landing)
            float targetY = pos.y + _velocity.y * travelDt;
            float xL = pos.x - HalfWidth + 0.04f;
            float xR = pos.x + HalfWidth - 0.04f;
            int minX = WorldMap.WorldToTileX(xL);
            int maxX = WorldMap.WorldToTileX(xR);

            bool movingDown = _velocity.y < 0f || (_velocity.y == 0f && GravDir > 0);
            if (movingDown)
            {
                bool hitFloor = false;
                float bestFloorY = float.NegativeInfinity;
                int startTy = WorldMap.WorldToTileY(pos.y + 0.5f);
                int endTy = WorldMap.WorldToTileY(targetY - 0.02f);

                for (int ty = startTy; ty <= endTy; ty++)
                {
                    for (int tx = minX; tx <= maxX; tx++)
                    {
                        if (TileRules.IsSolid(_world, tx, ty))
                        {
                            TerrariaPhysics.GetTileVerticalBounds(_world, tx, ty, xL, xR, out float floorY, out float ceilY);
                            if ((floorY <= pos.y + 0.15f && floorY >= targetY - 0.02f && floorY > bestFloorY) ||
                                (pos.y < floorY && pos.y + Height > ceilY && floorY - pos.y <= 0.65f && floorY > bestFloorY))
                            {
                                bestFloorY = floorY;
                                hitFloor = true;
                            }
                        }
                        else if (GravDir > 0 && !downHeld && CanWalkOnLiquidTile(tx, ty))
                        {
                            float liqY = -(ty + 1) + _world.Liquid[_world.Index(tx, ty)] / 256f;
                            float stepAllow = wasGrounded ? 0.60f : 0.15f;
                            if (liqY <= pos.y + stepAllow && liqY >= targetY - 0.02f && liqY > bestFloorY)
                            {
                                bestFloorY = liqY;
                                hitFloor = true;
                            }
                        }
                        else if (GravDir > 0 && _dropThroughTimer <= 0f && pos.y >= -ty - 0.12f && TileRules.IsSolidTop(_world, tx, ty))
                        {
                            float platY = -ty;
                            if (platY <= pos.y + 0.15f && platY >= targetY - 0.02f && platY > bestFloorY)
                            {
                                bestFloorY = platY;
                                hitFloor = true;
                            }
                        }
                    }
                }

                if (hitFloor)
                {
                    pos.y = bestFloorY;
                    _velocity.y = 0f;
                    if (GravDir > 0)
                    {
                        _isGrounded = true;
                        if (!wasGrounded)
                            ResolveLandingFallDamage(pos.y);
                        else
                            ResetFallStart(pos.y);
                    }
                    else
                    {
                        // Under inverted gravity, hitting floor acts as bumping head
                        _jumpHoldTicks = 0;
                        _isGrounded = false;
                    }
                }
                else
                {
                    pos.y = targetY;
                    _isGrounded = false;
                }
            }
            else
            {
                bool hitCeil = false;
                float bestCeilY = float.PositiveInfinity;
                int startTy = WorldMap.WorldToTileY(pos.y + Height - 0.02f);
                int endTy = WorldMap.WorldToTileY(targetY + Height + (GravDir < 0 ? 0.04f : 0.02f));

                for (int ty = startTy; ty >= endTy; ty--)
                {
                    for (int tx = minX; tx <= maxX; tx++)
                    {
                        if (TileRules.IsSolid(_world, tx, ty))
                        {
                            TerrariaPhysics.GetTileVerticalBounds(_world, tx, ty, xL, xR, out float floorY, out float ceilY);
                            bool ceilContact = GravDir < 0
                                ? (ceilY >= pos.y + Height - 0.15f && targetY + Height >= ceilY - 0.02f && ceilY < bestCeilY)
                                : (pos.y < floorY - 0.01f && targetY + Height > ceilY + 0.005f && ceilY < bestCeilY);
                            if (ceilContact)
                            {
                                bestCeilY = ceilY;
                                hitCeil = true;
                            }
                        }
                    }
                }

                if (hitCeil)
                {
                    pos.y = Mathf.Min(pos.y, bestCeilY - Height);
                    _velocity.y = 0f;
                    if (GravDir < 0)
                    {
                        _isGrounded = true;
                        if (!wasGrounded)
                            ResolveLandingFallDamage(pos.y);
                        else
                            ResetFallStart(pos.y);
                    }
                    else
                    {
                        _jumpHoldTicks = 0;
                        _isGrounded = false;
                    }
                }
                else
                {
                    pos.y = targetY;
                    _isGrounded = false;
                }
            }

            // Track highest apex (in gravity-opposite direction) while airborne for accurate vanilla fallStart
            if (!_isGrounded)
            {
                if (!_hasFallStart)
                {
                    ResetFallStart(pos.y);
                }
                else
                {
                    float curTileY = -pos.y;
                    if (GravDir > 0 && curTileY < _fallStartTileY)
                        _fallStartTileY = curTileY;
                    else if (GravDir < 0 && curTileY > _fallStartTileY)
                        _fallStartTileY = curTileY;
                }
            }

            if (IsInMinecart)
            {
                if (IsOnTrack && !(_minecartJumpTimer > 0f && _velocity.y > 0f))
                {
                    int newTx = WorldMap.WorldToTileX(pos.x);
                    int baseTy = WorldMap.WorldToTileY(pos.y + 0.5f);
                    bool stillOnTrack = false;
                    int[] dyOrder = upHeld ? new[] { -1, 0, 1 } : (downHeld ? new[] { 1, 0, -1 } : new[] { 0, -1, 1 });
                    for (int k = 0; k < dyOrder.Length; k++)
                    {
                        int nty = baseTy + dyOrder[k];
                        if (!MinecartSystem.IsTrack(_world, newTx, nty)) continue;
                        MinecartSystem.ComputeTrackSurfaceY(_world, newTx, nty, pos.x, out float newTrackY, out float newSlopeDeg, out _, out _);
                        if (Mathf.Abs(pos.y - newTrackY) <= 0.85f)
                        {
                            pos.y = newTrackY;
                            _velocity.y = 0f;
                            _isGrounded = true;
                            ResetFallStart(pos.y);
                            _minecartSlopeDeg = newSlopeDeg;
                            stillOnTrack = true;
                            break;
                        }
                    }
                    IsOnTrack = stillOnTrack;
                    if (!stillOnTrack) _minecartSlopeDeg = 0f;
                }

                MinecartSystem.EvaluatePostCollision(
                    IsOnTrack,
                    _isGrounded,
                    leftJustPressed,
                    rightJustPressed,
                    dt,
                    ref _velocity,
                    ref _minecartWrongGroundTimer,
                    out bool shouldDismountCart,
                    out bool isWrongGround);

                IsOnWrongGround = isWrongGround;
                if (shouldDismountCart)
                    DismountMinecart();
            }

            // Auto-restore gravity when hitting top world sky ceiling under inverted gravity
            if (GravDir < 0 && pos.y >= -2.5f)
            {
                GravDir = 1;
                _velocity.y = 0f;
                _jumpHoldTicks = 0;
                ResetFallStart(pos.y);
            }

            pos.x = Mathf.Clamp(pos.x, 1f, _world.Width - 1f);
            pos.y = Mathf.Clamp(pos.y, -(_world.Height - 2f), -1f);
            transform.position = new Vector3(pos.x, pos.y, -0.1f);

            int ftx = WorldMap.WorldToTileX(pos.x);
            int fty = WorldMap.WorldToTileY(pos.y + 0.12f);
            if (_world.InBounds(ftx, fty) && _world.IsActive(ftx, fty))
            {
                ushort ft = _world.GetTileType(ftx, fty);
                if (ft == TileID.PressurePlates || ft == TileID.WeightedPressurePlate)
                {
                    if (ftx != _lastPlateX || fty != _lastPlateY)
                    {
                        _lastPlateX = ftx;
                        _lastPlateY = fty;
                        WiringSystem.HitSwitch(_world, ftx, fty, this);
                    }
                }
                else
                {
                    _lastPlateX = int.MinValue;
                    _lastPlateY = int.MinValue;
                }
            }
            else
            {
                _lastPlateX = int.MinValue;
                _lastPlateY = int.MinValue;
            }
        }
    }
}
