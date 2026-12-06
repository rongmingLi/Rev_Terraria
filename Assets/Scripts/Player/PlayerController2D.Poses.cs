using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {
        private enum RestPose { None, Sitting, Sleeping }
        private RestPose _restPose;
        private Vector2Int _restTile;
        private ushort _restTileType;
        private Vector2 _restFeet;
        private Vector2 _sleepDrawOffset;
        private int _restDirection;
        private float _restImmuneTimer;
        private float _sleepElapsed;
        private bool _climbingRope;
        private int _ropeTileX;
        private int _ropeVisualFrame;
        private float _ropeVisualCounter;
        private float _ropeDetachCooldown;

        public bool IsSitting => _restPose == RestPose.Sitting;
        public bool IsSleeping => _restPose == RestPose.Sleeping;
        public bool FullySleeping => IsSleeping && _sleepElapsed >= 2f;
        public bool IsClimbingRope => _climbingRope;

        public static bool IsRestFurniture(ushort tileType) => tileType == TileID.Chairs ||
            tileType == TileID.Toilets || tileType == TileID.Benches || tileType == TileID.Thrones || tileType == TileID.Beds;

        public static bool IsClimbableRope(ushort tileType) => tileType == TileID.Rope ||
            tileType == TileID.SilkRope || tileType == TileID.WebRope || tileType == TileID.VineRope;

        public bool TryInteractFurniture(int tx, int ty)
        {
            if (_world == null || IsDead || IsStoned || !_world.InBounds(tx, ty) || !_world.IsActive(tx, ty)) return false;
            ushort tileType = _world.GetTileType(tx, ty);
            if (tileType == TileID.BewitchingTable)
            {
                if ((Center - new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty))).sqrMagnitude > 25f)
                    return false;
                AddBuff(BuffID.Bewitched, 2f);
                return true;
            }
            if (!IsRestFurniture(tileType)) return false;
            if (!TryResolveFurnitureTarget(_world, tx, ty, out Vector2 feet, out int direction,
                out Vector2Int origin, out Vector2 sleepOffset)) return false;
            // Native helpers reject snapping from outside their local interaction range.
            float reach = tileType == TileID.Beds ? 4f : 2.5f;
            if ((feet - (Vector2)transform.position).sqrMagnitude > reach * reach) return false;
            if (_restPose != RestPose.None && _restTile == origin && _restTileType == tileType)
            {
                ExitFurnitureAndRopePose();
                return true;
            }
            if (GravDir != 1 || OverlapsSolid(feet)) return false;
            ExitFurnitureAndRopePose();
            ReleaseGrapple();
            if (IsInMinecart) DismountMinecart();
            if (IsMounted) DismountMountOnly();
            _restPose = tileType == TileID.Beds ? RestPose.Sleeping : RestPose.Sitting;
            _restTile = origin;
            _restTileType = tileType;
            _restFeet = feet;
            _restDirection = direction;
            _sleepDrawOffset = sleepOffset;
            _restImmuneTimer = _immuneTimer;
            _sleepElapsed = 0f;
            _facing = direction;
            _velocity = Vector2.zero;
            _jumpHoldTicks = 0;
            _isGrounded = true;
            transform.position = new Vector3(feet.x, feet.y, -0.1f);
            _animationState.Reset();
            ResetFallStart(feet.y);
            return true;
        }

        // Native PlayerSittingHelper.GetSittingTargetInfo and PlayerSleepingHelper.GetSleepingTargetInfo.
        // Native coordinates are pixels/Y-down; WorldMap uses tiles/Y-up at the renderer boundary.
        public static bool TryResolveFurnitureTarget(WorldMap world, int tx, int ty, out Vector2 feet,
            out int direction, out Vector2Int origin, out Vector2 sleepOffset)
        {
            feet = Vector2.zero;
            sleepOffset = Vector2.zero;
            origin = default;
            direction = 1;
            if (world == null || !world.InBounds(tx, ty) || !world.IsActive(tx, ty)) return false;
            ushort type = world.GetTileType(tx, ty);
            if (!IsRestFurniture(type)) return false;
            int index = world.Index(tx, ty);
            int fx = world.FrameX[index];
            int fy = world.FrameY[index];
            if (fx < 0 || fy < 0) return false;
            int width, height, left, top;
            if (type == TileID.Chairs || type == TileID.Toilets)
            {
                width = 1; height = 2;
                left = tx;
                top = ty - (fy % 40 == 0 ? 0 : 1);
                direction = fx == 0 ? -1 : 1;
            }
            else if (type == TileID.Beds)
            {
                width = 4; height = 2;
                left = tx - (fx % 72) / 18;
                top = ty - (fy % 36 == 0 ? 0 : 1);
                direction = (fx / 72) % 2 == 0 ? -1 : 1;
                sleepOffset = GetBedDrawOffset(fy / 36);
            }
            else
            {
                width = 3;
                height = type == TileID.Thrones ? 4 : 2;
                left = tx - (fx / 18) % width;
                top = ty - (fy / 18) % height;
                direction = 1;
            }
            for (int x = left; x < left + width; x++)
                for (int y = top; y < top + height; y++)
                    if (!world.InBounds(x, y) || !world.IsActive(x, y) || world.GetTileType(x, y) != type)
                        return false;
            origin = new Vector2Int(left, top);
            float targetX = left + width * 0.5f;
            if (type == TileID.Beds) targetX = left + (direction < 0 ? 1.5f : 2.5f);
            feet = new Vector2(targetX, -(top + height));
            return true;
        }

        private static Vector2 GetBedDrawOffset(int style)
        {
            // Native SetOffsetbyBed: style-specific pixel offsets, converted on application.
            switch (style)
            {
                case 8: return new Vector2(-13, 1);
                case 9: return new Vector2(-7, -3);
                case 10: return new Vector2(-7, 1);
                default: return new Vector2(-9, 1);
            }
        }

        public void ExitFurnitureAndRopePose()
        {
            if (_climbingRope) _ropeDetachCooldown = 0.18f;
            _restPose = RestPose.None;
            _climbingRope = false;
            _sleepElapsed = 0f;
            _ropeVisualCounter = 0f;
        }

        // Call once per movement tick after resolving input, before gravity/grapple integration.
        // True means this method consumed movement for a seated/sleeping/climbing player.
        private bool TryUpdateSpecialPoseMovement(float dt, float horizontal, bool up, bool down, bool jumpPressed)
        {
            _ropeDetachCooldown = Mathf.Max(0f, _ropeDetachCooldown - dt);
            bool incapacitated = IsDead || IsStoned || GravDir != 1 || IsMounted || IsInMinecart || _grappleState == 2;
            if (_restPose != RestPose.None)
            {
                bool hurt = _immuneTimer > _restImmuneTimer + 0.001f;
                bool moved = Mathf.Abs(horizontal) > 0.05f || up || down || jumpPressed;
                bool missing = !_world.IsActive(_restTile.x, _restTile.y) ||
                    _world.GetTileType(_restTile.x, _restTile.y) != _restTileType;
                bool validTarget = TryResolveFurnitureTarget(_world, _restTile.x, _restTile.y, out var feet,
                    out _, out _, out _);
                bool displaced = ((Vector2)transform.position - _restFeet).sqrMagnitude > 0.25f;
                if (incapacitated || hurt || moved || missing || !validTarget || displaced ||
                    OverlapsSolid(feet) || (IsSleeping && _swingTimer > 0f))
                {
                    ExitFurnitureAndRopePose();
                    return false;
                }
                _restImmuneTimer = _immuneTimer;
                _sleepElapsed += dt;
                _facing = _restDirection;
                _velocity = Vector2.zero;
                _jumpHoldTicks = 0;
                _isGrounded = true;
                transform.position = new Vector3(feet.x, feet.y, -0.1f);
                ResetFallStart(feet.y);
                return true;
            }
            if (incapacitated || (_climbingRope && (_immuneTimer > _restImmuneTimer + 0.001f ||
                jumpPressed || Mathf.Abs(horizontal) > 0.05f)))
            {
                bool wasClimbing = _climbingRope;
                ExitFurnitureAndRopePose();
                if (wasClimbing && jumpPressed)
                {
                    _velocity.y = jumpVelocity;
                    _jumpHoldTicks = TerrariaPhysics.PlayerDefaultJumpTicks - 1;
                }
                return false;
            }
            if (!_climbingRope)
            {
                if (_ropeDetachCooldown > 0f || jumpPressed || up == down) return false;
                if (!TryFindRopeNearBody(out int ropeX)) return false;
                float alignedX = ropeX + 0.5f;
                var alignedFeet = new Vector2(alignedX, transform.position.y);
                if (OverlapsSolid(alignedFeet)) return false;
                _ropeTileX = ropeX;
                _climbingRope = true;
                _ropeVisualFrame = 0;
                _restImmuneTimer = _immuneTimer;
                _velocity = Vector2.zero;
                _jumpHoldTicks = 0;
                transform.position = new Vector3(alignedX, alignedFeet.y, -0.1f);
                _animationState.Reset();
            }
            if (!RopeTouchesBody(_ropeTileX, transform.position.y))
            {
                ExitFurnitureAndRopePose();
                return false;
            }
            _restImmuneTimer = _immuneTimer;
            float axis = (up ? 1f : 0f) - (down ? 1f : 0f);
            // Native pulley movement caps at 3 px/tick; keep the collision step in tile units.
            float speed = 3f * TerrariaPhysics.VelocityScale;
            float deltaY = axis * speed * dt;
            var candidate = new Vector2(_ropeTileX + 0.5f, transform.position.y + deltaY);
            if (!OverlapsSolid(candidate) && (axis == 0f || RopeTouchesBody(_ropeTileX, candidate.y)))
            {
                transform.position = new Vector3(candidate.x, candidate.y, -0.1f);
                _velocity = new Vector2(0, axis * speed);
            }
            else
            {
                _velocity = Vector2.zero;
                if (axis < 0 && OverlapsSolid(new Vector2(candidate.x, transform.position.y - 0.06f)))
                {
                    ExitFurnitureAndRopePose();
                    _isGrounded = true;
                    return false;
                }
            }
            _isGrounded = false;
            _jumpHoldTicks = 0;
            ResetFallStart(transform.position.y);
            _ropeVisualCounter += Mathf.Abs(_velocity.y / TerrariaPhysics.VelocityScale) * 0.75f;
            if (_velocity.y == 0f) _ropeVisualCounter += 0.75f;
            if (_ropeVisualCounter > 10f)
            {
                _ropeVisualCounter = 0f;
                _ropeVisualFrame = 1 - _ropeVisualFrame;
            }
            return true;
        }

        private bool TryFindRopeNearBody(out int ropeX)
        {
            int center = WorldMap.WorldToTileX(Center.x);
            for (int dx = 0; dx <= 1; dx++)
                for (int side = -1; side <= 1; side += 2)
                {
                    int x = center + dx * side;
                    if (Mathf.Abs(x + 0.5f - Center.x) > HalfWidth + 0.15f || !RopeTouchesBody(x, transform.position.y)) continue;
                    ropeX = x;
                    return true;
                }
            ropeX = 0;
            return false;
        }

        private bool RopeTouchesBody(int x, float feetY)
        {
            int top = WorldMap.WorldToTileY(feetY + Height - 0.1f);
            int bottom = WorldMap.WorldToTileY(feetY + 0.1f);
            for (int y = top; y <= bottom; y++)
                if (_world.InBounds(x, y) && _world.IsActive(x, y) && IsClimbableRope(_world.GetTileType(x, y))) return true;
            return false;
        }

        // Call after item-use pose selection and before selecting the composite arm rectangles.
        private void OverrideSpecialPoseFrames(ref int bodyFrame, ref int legFrame)
        {
            if (_restPose != RestPose.None)
            {
                legFrame = 0;
                if (IsSleeping || _swingTimer <= 0f) bodyFrame = 0;
            }
            else if (_climbingRope)
            {
                legFrame = 0;
                if (_swingTimer <= 0f) bodyFrame = 2;
            }
        }

        private void ApplySpecialPoseVisuals()
        {
            if (_visualRoot == null || _riderRoot == null) return;

            // Rendering resets mount rotation every frame, so apply furniture poses afterwards.
            if (IsSleeping)
            {
                _visualRoot.localRotation = Quaternion.Euler(0f, 0f, 90f * _facing);
                _visualRoot.localPosition += new Vector3(_sleepDrawOffset.x * _facing / 16f,
                    -_sleepDrawOffset.y / 16f, 0f);
                if (_heldItemSr != null) _heldItemSr.enabled = false;
            }

            SetSeatedLegPose(_legsSr, IsSitting);
            SetSeatedLegPose(_shoesSr, IsSitting);
            SetSeatedLegPose(_armorLegsSr, IsSitting);

            if (_climbingRope && _swingTimer <= 0f)
            {
                int column = _ropeVisualFrame == 0 ? 4 : 6;
                SetGridFrame(_frontArmSkinSr, _frontArmSkinGrid, column, 0);
                SetGridFrame(_frontSleeveSr, _frontSleeveGrid, column, 0);
                SetGridFrame(_frontHandSr, _frontHandGrid, column, 0);
                SetGridFrame(_backHandSr, _backHandGrid, column, 2);
                SetGridFrame(_backSleeveSr, _backSleeveGrid, column, 2);
            }
        }

        private static void SetSeatedLegPose(SpriteRenderer renderer, bool sitting)
        {
            if (renderer == null) return;
            renderer.transform.localRotation = sitting ? Quaternion.Euler(0f, 0f, -90f) : Quaternion.identity;
            renderer.transform.localPosition = sitting ? new Vector3(0f, 0.6f, 0f) : Vector3.zero;
        }
    }
}
