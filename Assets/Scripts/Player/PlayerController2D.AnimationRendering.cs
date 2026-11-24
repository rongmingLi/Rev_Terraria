using TerrariaMod.ID;
using UnityEngine;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {
        private void UpdateVisuals(float dt)
        {
            if (_visualRoot == null) return;
            if (IsDead)
            {
                _visualRoot.gameObject.SetActive(false);
                return;
            }
            _visualRoot.gameObject.SetActive(_immuneTimer <= 0f || ((int)(_immuneTimer * 18f) & 1) == 0);
            _visualRoot.localScale = new Vector3(_facing, GravDir, 1f);
            _visualRoot.localPosition = new Vector3(0f, GravDir < 0 ? Height : 0f, 0f);

            bool isStoned = HasBuff(BuffID.Stoned);
            int bodyRow = 0;
            int legRow = 0;
            int frontArmCol = 2, frontArmRow = 0;
            int backArmCol = 2, backArmRow = 2;

            if (isStoned)
            {
                // Vanilla BuffID.Stoned: freeze character pose in place as a stone statue
                bodyRow = _stonedFrozenBodyRow;
                legRow = _stonedFrozenLegRow;
                frontArmCol = _stonedFrozenFrontArmCol;
                frontArmRow = _stonedFrozenFrontArmRow;
                backArmCol = _stonedFrozenBackArmCol;
                backArmRow = _stonedFrozenBackArmRow;
                _bobRoot.localPosition = new Vector3(0f, ((bodyRow >= 7 && bodyRow <= 9) || (bodyRow >= 14 && bodyRow <= 16)) ? (2f / 16f) : 0f, 0f);
            }
            else
            {
                _compositeFrontEnabled = false;
                bodyRow = _animationState.BodyFrame;
                legRow = _animationState.LegFrame;
                OverrideSpecialPoseFrames(ref bodyRow, ref legRow);
                PlayerAnimationState.CompositeFrame(bodyRow, out frontArmCol, out frontArmRow, out backArmRow);
                backArmCol = frontArmCol;

                if (_swingTimer > 0f)
                {
                    _swingTimer -= dt;
                    if (_swingTimer <= 0f)
                    {
                        if (_autoContinueSwingThisFrame && _swingDuration > 0f)
                        {
                            // Wrap phase seamlessly so continuous tool/weapon swings never drop a frame
                            _swingTimer = (_swingTimer % _swingDuration) + _swingDuration;
                        }
                        else
                        {
                            _swingTimer = 0f;
                            RefreshHeldItemSprite();
                        }
                    }
                }
                _autoContinueSwingThisFrame = false;

                if (IsSwinging)
                {
                    float t = 1f - (_swingTimer / _swingDuration);
                    float localAim = (float)PlayerAnimationState.LocalAimAngle(_swingAimAngleDeg, GravDir);
                    if (_swingUseStyle == 5 && !_swingIsBow)
                        localAim = Mathf.Clamp(localAim, -80f, 80f);
                    bodyRow = PlayerAnimationState.ItemBodyFrame(_swingUseStyle, t, bodyRow, localAim);
                    PlayerAnimationState.CompositeFrame(bodyRow, out frontArmCol, out frontArmRow, out backArmRow);
                    backArmCol = frontArmCol;
                    UpdateSwingPose(t, bodyRow, localAim);
                    _heldItemSr.enabled = _heldItemSr.sprite != null;
                }
                else
                {
                    var def = _inventory != null ? _inventory.GetSelectedItemDef() : null;
                    bool holdFront = def != null && (def.holdStyle == 1 || def.createTile == TileID.Torches);
                    bool holdUp = def != null && (def.holdStyle == 2 || def.id == ItemID.Umbrella);
                    if (holdUp && _heldItemSr.sprite != null)
                    {
                        // Vanilla ItemHoldStyleID.HoldUp (Umbrella): arm raised overhead via composite arm
                        bodyRow = 2;
                        PlayerAnimationState.CompositeFrame(bodyRow, out frontArmCol, out frontArmRow, out backArmRow);
                        backArmCol = frontArmCol;
                        SetCompositeArmFront(true, PlayerAnimationState.CompositeArmStretch.Full, 180f);
                        _heldPivot.localPosition = new Vector3(0.06f, 2.35f, -0.05f);
                        _heldPivot.localRotation = Quaternion.identity;
                        _heldItemSr.enabled = true;
                    }
                    else if (holdFront && _heldItemSr.sprite != null)
                    {
                        bodyRow = 3;
                        PlayerAnimationState.CompositeFrame(bodyRow, out frontArmCol, out frontArmRow, out backArmRow);
                        backArmCol = frontArmCol;
                        _heldPivot.localPosition = new Vector3(0.56f, 1.38f, -0.05f);
                        _heldPivot.localRotation = Quaternion.Euler(0f, 0f, -15f);
                        _heldItemSr.enabled = true;
                    }
                    else
                    {
                        _heldPivot.localRotation = Quaternion.identity;
                        _heldItemSr.enabled = false;
                    }
                }

                // Torso sheets have no gait rows; head and hair already encode their vertical shift.
                bool bobUp = (bodyRow >= 7 && bodyRow <= 9) || (bodyRow >= 14 && bodyRow <= 16);
                _bobRoot.localPosition = new Vector3(0f, bobUp ? (2f / 16f) : 0f, 0f);
                _stonedFrozenBodyRow = bodyRow;
                _stonedFrozenLegRow = legRow;
                _stonedFrozenFrontArmCol = frontArmCol;
                _stonedFrozenFrontArmRow = frontArmRow;
                _stonedFrozenBackArmCol = backArmCol;
                _stonedFrozenBackArmRow = backArmRow;
            }
            _wasStonedLastFrame = isStoned;

            SetListFrame(_headSr, _headFrames, bodyRow);
            SetListFrame(_eyeWhiteSr, _eyeWhiteFrames, bodyRow);
            SetListFrame(_eyeIrisSr, _eyeIrisFrames, bodyRow);
            SetListFrame(_legsSr, _legFrames, legRow);
            SetListFrame(_shoesSr, _shoeFrames, legRow);

            SetGridFrame(_frontArmSkinSr, _frontArmSkinGrid, frontArmCol, frontArmRow);
            SetGridFrame(_frontSleeveSr, _frontSleeveGrid, frontArmCol, frontArmRow);
            SetGridFrame(_frontHandSr, _frontHandGrid, frontArmCol, frontArmRow);
            SetGridFrame(_backSleeveSr, _backSleeveGrid, backArmCol, backArmRow);
            SetGridFrame(_backHandSr, _backHandGrid, backArmCol, backArmRow);

            UpdateArmorDyeAndMinecartVisuals(bodyRow, legRow, dt, isStoned);
            ApplyCompositeFrames(bodyRow, frontArmCol, frontArmRow, backArmCol, backArmRow, isStoned);
            ApplyExpressionVisuals(bodyRow, legRow);
            ApplySpecialPoseVisuals();
            var heldDefinition = IsSwinging ? _inventory?.GetActiveUseItemDef() : _inventory?.GetSelectedItemDef();
            if (heldDefinition != null && heldDefinition.noUseGraphic) _heldItemSr.enabled = false;
        }

        private void UpdateSwingPose(float t, int bodyRow, float localAim)
        {
            Vector2 handPos;
            float toolAngle;

            if (_swingUseStyle == 5)
            {
                // Shoot / Aim (bows, guns, staves) with vanilla composite arm rotation
                var def = _inventory?.GetActiveUseItemDef();
                bool isBow = def?.UsesBowPose == true;
                var stretch = isBow
                    ? PlayerAnimationState.CompositeArmStretch.Full
                    : PlayerAnimationState.CompositeArmStretch.ThreeQuarters;
                float clampedAim = Mathf.Clamp(localAim, -80f, 80f);
                SetCompositeArmFront(true, stretch, clampedAim + 90f);

                Vector2 shoulder = new Vector2(-0.34f, 1.625f);
                float rad = clampedAim * Mathf.Deg2Rad;
                float armLen = isBow ? 0.72f : 0.62f;
                handPos = isBow
                    ? new Vector2(-2f / 16f, Height * 0.5f)
                    : shoulder + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * armLen;
                toolAngle = _swingIsBow || (def?.UsesFirearmPose ?? false) ? localAim : localAim - 45f;
            }
            else if (_swingUseStyle == 3 || _swingUseStyle == 13)
            {
                // Thrust (shortswords / spears) with vanilla composite stretch progression
                float a = Mathf.Clamp(localAim, -75f, 75f);
                float thrust = 1f - Mathf.Abs(t * 2f - 1f);
                var stretch = thrust > 0.66f
                    ? PlayerAnimationState.CompositeArmStretch.Full
                    : (thrust > 0.33f
                        ? PlayerAnimationState.CompositeArmStretch.ThreeQuarters
                        : PlayerAnimationState.CompositeArmStretch.Quarter);
                SetCompositeArmFront(true, stretch, a + 90f);

                float rad = a * Mathf.Deg2Rad;
                Vector2 shoulder = new Vector2(-0.34f, 1.625f);
                handPos = shoulder + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (0.58f + 0.25f * thrust);
                toolAngle = a - 45f;
            }
            else if (_swingUseStyle == 2 || _swingUseStyle == 4)
            {
                // Drink / Eat / HoldUp
                handPos = new Vector2(0.35f, _swingUseStyle == 4 ? 2.15f : 1.65f);
                toolAngle = _swingUseStyle == 4 ? 0f : 25f;
            }
            else
            {
                // Vanilla useStyle 1: hand grips each of the 3 native arm frames (1 -> 2 -> 3)
                // while tool rotation sweeps at a uniform angular velocity across the full swing.
                // Vanilla useStyle 1 poses & sweep matching PlayerItemPose.Swing:
                // Position tracks the native 3 arm frames (Y=2.00 at start/mid, 1.38 at follow-through)
                // and angle sweeps (remaining - 0.5) * 3.5 + 0.3 rad (+117.5 deg -> -83.1 deg total angle).
                int swingFrame = _swingUseStyle == 1 ? bodyRow : PlayerAnimationState.SwingBodyFrame(t);
                if (swingFrame == 1)
                    handPos = new Vector2(-0.44f, 2.00f);
                else if (swingFrame == 2)
                    handPos = new Vector2(0.25f, 2.00f);
                else
                    handPos = new Vector2(0.44f, 1.38f);

                // Vanilla first-rendered-frame angle (~109 deg total = 19 deg behind upright, collinear with raised forearm)
                // sweeping a clean 180-deg semicircle down to -71 deg total.
                SetCompositeArmFront(false, PlayerAnimationState.CompositeArmStretch.Full, 0f);
                toolAngle = Mathf.Lerp(64f, -116f, t);
            }

            _heldPivot.localPosition = new Vector3(handPos.x, handPos.y, -0.05f);
            _heldPivot.localRotation = Quaternion.Euler(0f, 0f, toolAngle);
        }

    }
}
