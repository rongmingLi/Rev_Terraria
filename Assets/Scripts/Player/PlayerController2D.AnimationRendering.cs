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

            // The bank hides sprite overhang underwater. In lava, its outline seal must also cover the character.
            int sortOrder = IsInLava ? LavaCharacterSortOrder : IsSubmerged ? SubmergedCharacterSortOrder : CharacterSortOrder;
            if (_characterSortingGroup.sortingOrder != sortOrder)
                _characterSortingGroup.sortingOrder = sortOrder;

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

                if (_channelToolKeepAlive > 0f)
                    _channelToolKeepAlive = Mathf.Max(0f, _channelToolKeepAlive - dt);

                if (_swingTimer > 0f)
                {
                    if (_swingJustStarted)
                    {
                        // Render exact t = 0f (itemAnimation == itemAnimationMax) on the start frame
                        _swingJustStarted = false;
                    }
                    else
                    {
                        _swingTimer -= dt;
                        if (_swingTimer <= 0f)
                        {
                            if (_autoContinueSwingThisFrame && _swingDuration > 0f)
                            {
                                // Wrap phase seamlessly and signal PlayerInteraction to fire native per-swing hooks (sound/turn)
                                _swingTimer = (_swingTimer % _swingDuration) + _swingDuration;
                                _swingWrappedThisFrame = true;
                            }
                            else
                            {
                                _swingTimer = 0f;
                                RefreshHeldItemSprite();
                            }
                        }
                    }
                }
                _autoContinueSwingThisFrame = false;

                if (_channelToolKeepAlive > 0f)
                {
                    float localAim = Mathf.Clamp((float)PlayerAnimationState.LocalAimAngle(_swingAimAngleDeg, GravDir), -80f, 80f);
                    bodyRow = PlayerAnimationState.ItemBodyFrame(5, 0.5, bodyRow, localAim);
                    PlayerAnimationState.CompositeFrame(bodyRow, out frontArmCol, out frontArmRow, out backArmRow);
                    backArmCol = frontArmCol;
                    SetCompositeArmFront(true, PlayerAnimationState.CompositeArmStretch.ThreeQuarters, localAim + 90f);
                    _heldPivot.localRotation = Quaternion.identity;
                    _heldItemSr.enabled = false;
                }
                else if (IsSwinging)
                {
                    float t = Mathf.Clamp01(1f - (_swingTimer / _swingDuration));
                    float localAim = (float)PlayerAnimationState.LocalAimAngle(_swingAimAngleDeg, GravDir);
                    float bodyAim = (_swingUseStyle == 5 && !_swingIsBow) ? Mathf.Clamp(localAim, -80f, 80f) : localAim;
                    bodyRow = PlayerAnimationState.ItemBodyFrame(_swingUseStyle, t, bodyRow, bodyAim);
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
            SetListFrame(_legSkinSr, _legSkinFrames, legRow);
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
            if (ShouldHideHeldItem(heldDefinition)) _heldItemSr.enabled = false;
        }

        private void UpdateSwingPose(float t, int bodyRow, float localAim)
        {
            Vector2 handPos;
            float toolAngle;

            if (_swingUseStyle == 5)
            {
                // 1:1 Shoot / Aim (bows, repeaters, guns, launchers, staves) with vanilla composite arm & full [-90..+90] barrel aim
                var def = _inventory?.GetActiveUseItemDef();
                bool isBow = def?.UsesBowPose == true;
                bool isStaff = def?.UsesStaffPose == true;
                var stretch = isBow
                    ? PlayerAnimationState.CompositeArmStretch.Full
                    : PlayerAnimationState.CompositeArmStretch.ThreeQuarters;
                float clampedArmAim = Mathf.Clamp(localAim, -85f, 85f);
                SetCompositeArmFront(true, stretch, clampedArmAim + 90f);

                if (!isStaff)
                {
                    // Native ItemCheck_ApplyUseStyle (@ 0x13e4db0): itemLocation sits at player MountedCenter + slight aim offset
                    float rad = localAim * Mathf.Deg2Rad;
                    float forwardTiles = isBow ? 0.08f : 0.22f;
                    handPos = new Vector2(-2f / 16f + Mathf.Cos(rad) * forwardTiles, Height * 0.5f + Mathf.Sin(rad) * forwardTiles);
                    toolAngle = localAim;
                }
                else
                {
                    Vector2 shoulder = new Vector2(-0.34f, 1.625f);
                    float rad = clampedArmAim * Mathf.Deg2Rad;
                    handPos = shoulder + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * 0.62f;
                    toolAngle = localAim - 45f;
                }
            }
            else if (_swingUseStyle == 13)
            {
                // Rapier (ItemCheck_ApplyUseStyle @ 0x13e5640..0x13e5720): forward stretch 0..0.33 None, 0.33..0.66 ThreeQuarters, >0.66 Full
                float a = Mathf.Clamp(localAim, -75f, 75f);
                var stretch = t > 0.66f
                    ? PlayerAnimationState.CompositeArmStretch.Full
                    : (t > 0.33f
                        ? PlayerAnimationState.CompositeArmStretch.ThreeQuarters
                        : PlayerAnimationState.CompositeArmStretch.None);
                SetCompositeArmFront(true, stretch, a + 90f);

                float rad = a * Mathf.Deg2Rad;
                Vector2 shoulder = new Vector2(-0.34f, 1.625f);
                handPos = shoulder + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * (0.58f + 0.25f * t);
                toolAngle = a - 45f;
            }
            else if (_swingUseStyle == 3)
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
                // 1:1 Vanilla ItemCheck_ApplyUseStyle (@ 0x13e640c..0x13e77a0) via PlayerItemPose.Swing:
                // Width/height-bucketed grip location relative to feet & (-2.05..+1.45 rad XNA CW => +117.46..-83.08 deg Unity CCW).
                var def = _inventory?.GetActiveUseItemDef();
                int itemId = def != null ? def.id : _swingItemId;
                double texW = _heldItemSr != null && _heldItemSr.sprite != null ? _heldItemSr.sprite.rect.width : 32.0;
                double texH = _heldItemSr != null && _heldItemSr.sprite != null ? _heldItemSr.sprite.rect.height : 32.0;
                bool betterGrip = PlayerItemPose.IsBetterMeleeItemLocation(itemId);
                PlayerItemPose pose = PlayerItemPose.Swing(t, texW, texH, betterGrip, itemId);
                handPos = new Vector2((float)(pose.X / 16.0), (float)(pose.Y / 16.0));

                SetCompositeArmFront(false, PlayerAnimationState.CompositeArmStretch.Full, 0f);
                toolAngle = (float)(pose.Rotation * Mathf.Rad2Deg);
            }

            _heldPivot.localPosition = new Vector3(handPos.x, handPos.y, -0.05f);
            _heldPivot.localRotation = Quaternion.Euler(0f, 0f, toolAngle);
        }

    }
}
