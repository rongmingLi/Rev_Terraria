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

        private void BuildCharacterVisuals()
        {
            if (_visualRoot != null) return;

            _visualRoot = new GameObject("Visuals").transform;
            _visualRoot.SetParent(transform, false);
            _visualRoot.localPosition = Vector3.zero;

            _riderRoot = new GameObject("RiderRoot").transform;
            _riderRoot.SetParent(_visualRoot, false);
            _riderRoot.localPosition = Vector3.zero;

            _bobRoot = new GameObject("BobRoot").transform;
            _bobRoot.SetParent(_riderRoot, false);
            _bobRoot.localPosition = Vector3.zero;

            // Render order: legs/shoes (10..12) sit inside minecart (13); torso/head/arms (14..24) remain visible above cart rim
            _backHandSr = CreateLayerRenderer("BackHand", _bobRoot, 8);
            _backSleeveSr = CreateLayerRenderer("BackSleeve", _bobRoot, 9);
            _legsSr = CreateLayerRenderer("Legs", _riderRoot, 10);
            _shoesSr = CreateLayerRenderer("Shoes", _riderRoot, 11);
            _armorLegsSr = CreateLayerRenderer("ArmorLegs", _riderRoot, 12);
            _minecartSr = CreateLayerRenderer("MinecartMount", _visualRoot, 13);
            _minecartSr.enabled = false;
            _underTorsoSr = CreateLayerRenderer("UnderTorso", _bobRoot, 14);
            _torsoSr = CreateLayerRenderer("Torso", _bobRoot, 15);
            _headSr = CreateLayerRenderer("Head", _riderRoot, 16);
            _eyeWhiteSr = CreateLayerRenderer("EyeWhite", _riderRoot, 17);
            _eyeIrisSr = CreateLayerRenderer("EyeIris", _riderRoot, 18);
            _hairSr = CreateLayerRenderer("Hair", _bobRoot, 19);

            _heldPivot = new GameObject("HeldItemPivot").transform;
            _heldPivot.SetParent(_bobRoot, false);
            _heldPivot.localPosition = new Vector3(0.35f, 1.55f, -0.05f);

            var heldGo = new GameObject("HeldItem");
            heldGo.transform.SetParent(_heldPivot, false);
            heldGo.transform.localPosition = new Vector3(0.45f, 0.45f, 0f);
            _heldItemSr = heldGo.AddComponent<SpriteRenderer>();
            _heldItemSr.sortingOrder = 20;

            _frontArmSkinSr = CreateLayerRenderer("FrontArmSkin", _bobRoot, 21);
            _frontSleeveSr = CreateLayerRenderer("FrontSleeve", _bobRoot, 22);
            _frontHandSr = CreateLayerRenderer("FrontHand", _bobRoot, 23);
            _armorHeadSr = CreateLayerRenderer("ArmorHead", _riderRoot, 24);
            _armorLegsSr.enabled = false;
            _armorHeadSr.enabled = false;

            if (_catalog != null)
            {
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_0"), _headFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_1"), _eyeWhiteFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_2"), _eyeIrisFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_10"), _legFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_12"), _shoeFrames);
                SliceMinecartFrames(LoadExtraPlayerTexture("Mount_Minecart"), _minecartFrames);

                _underTorsoSprite = SliceCell(_catalog.GetPlayerTexture("Player_0_6"), 0, 0);
                _torsoSprite = SliceCell(_catalog.GetPlayerTexture("Player_0_3"), 0, 0);
                _hairSprite = SliceCell(_catalog.GetPlayerTexture("Player_Hair_1"), 0, 0);

                _frontArmSkinGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_7"), 9, 4);
                _frontSleeveGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_4"), 9, 4);
                _frontHandGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_5"), 9, 4);
                _backSleeveGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_8"), 9, 4);
                _backHandGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_9"), 9, 4);
            }

            Color skinCol = new Color(1f, 0.82f, 0.69f, 1f);
            Color shirtCol = new Color(0.76f, 0.45f, 0.33f, 1f);
            Color underCol = new Color(0.61f, 0.33f, 0.25f, 1f);
            Color pantsCol = new Color(0.25f, 0.37f, 0.65f, 1f);
            Color shoeCol = new Color(0.30f, 0.22f, 0.18f, 1f);
            Color hairCol = new Color(0.71f, 0.37f, 0.18f, 1f);
            Color eyeCol = new Color(0.20f, 0.30f, 0.52f, 1f);

            _backHandSr.color = skinCol;
            _backSleeveSr.color = underCol;
            _legsSr.color = pantsCol;
            _shoesSr.color = shoeCol;
            _underTorsoSr.color = underCol;
            _torsoSr.color = shirtCol;
            _headSr.color = skinCol;
            _eyeWhiteSr.color = Color.white;
            _eyeIrisSr.color = eyeCol;
            _hairSr.color = hairCol;
            _frontArmSkinSr.color = skinCol;
            _frontSleeveSr.color = shirtCol;
            _frontHandSr.color = skinCol;

            _underTorsoSr.sprite = _underTorsoSprite;
            _torsoSr.sprite = _torsoSprite;
            _hairSr.sprite = _hairSprite;
        }

        private SpriteRenderer CreateLayerRenderer(string layerName, Transform parent, int order)
        {
            var go = new GameObject(layerName);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = order;
            return sr;
        }


        private void RefreshHeldItemSprite()
        {
            if (_heldItemSr == null || _inventory == null || _catalog == null) return;
            var slot = _inventory.SelectedSlot;
            _heldItemSr.sprite = slot.IsEmpty ? null : _catalog.GetItemSprite(slot.itemId);
            var def = _inventory.GetSelectedItemDef();
            bool smallBlock = def != null && (def.createTile >= 0 || def.createWall > 0) && def.pick <= 0 && def.axe <= 0;
            bool holdFront = def != null && (def.holdStyle == 1 || def.createTile == TileID.Torches);
            float itemScale = (smallBlock && !holdFront) ? 0.65f : (def != null && def.scale > 0.05f ? def.scale : 1f);
            _heldItemSr.transform.localScale = new Vector3(itemScale, itemScale, 1f);

            // Anchor bottom-left handle of the held sprite directly at _heldPivot (player's palm)
            if (_heldItemSr.sprite != null)
            {
                Vector3 ext = _heldItemSr.sprite.bounds.extents;
                if (def != null && def.useStyle == 5 && def.useAmmo > 0)
                    _heldItemSr.transform.localPosition = new Vector3(ext.x * itemScale * 0.4f, 0f, 0f);
                else
                    _heldItemSr.transform.localPosition = new Vector3(ext.x * itemScale * 0.78f, ext.y * itemScale * 0.78f, 0f);
            }
            _heldItemSr.enabled = _heldItemSr.sprite != null && (_swingTimer > 0f || holdFront);
        }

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

            int bodyRow = 0;
            int frontArmCol = 2, frontArmRow = 0;
            int backArmCol = 2, backArmRow = 0;

            if (IsInMinecart)
            {
                bodyRow = 0;
                frontArmCol = 2; frontArmRow = 0;
                backArmCol = 2; backArmRow = 0;
            }
            else if (!_isGrounded)
            {
                bodyRow = 5;
                frontArmCol = 2; frontArmRow = 1;
                backArmCol = 2; backArmRow = 1;
            }
            else if (Mathf.Abs(_velocity.x) > 0.35f)
            {
                _walkAnimTime += dt * Mathf.Abs(_velocity.x) * 1.45f;
                int walkStep = (int)_walkAnimTime % 14;
                bodyRow = 6 + walkStep;

                // Alternate swinging arm frames smoothly across forward/back stride phases
                if (bodyRow >= 7 && bodyRow <= 9)
                {
                    frontArmCol = 7;
                    backArmCol = 8;
                }
                else if (bodyRow >= 14 && bodyRow <= 16)
                {
                    frontArmCol = 8;
                    backArmCol = 7;
                }
            }
            else
            {
                _walkAnimTime = 0f;
                bodyRow = 0;
            }

            // Rows 7..9 and 14..16 shift head 2px higher inside Player_0_0..0_2; sync torso/hair/arms
            bool bobUp = (bodyRow >= 7 && bodyRow <= 9) || (bodyRow >= 14 && bodyRow <= 16);
            _bobRoot.localPosition = new Vector3(0f, bobUp ? (2f / 16f) : 0f, 0f);

            if (_swingTimer > 0f)
            {
                _swingTimer = Mathf.Max(0f, _swingTimer - dt);
                float t = 1f - (_swingTimer / _swingDuration);
                UpdateSwingPose(t, out frontArmCol, out frontArmRow);
                _heldItemSr.enabled = _heldItemSr.sprite != null;
            }
            else
            {
                var def = _inventory != null ? _inventory.GetSelectedItemDef() : null;
                bool holdFront = def != null && (def.holdStyle == 1 || def.createTile == TileID.Torches);
                if (holdFront && _heldItemSr.sprite != null)
                {
                    frontArmCol = 5;
                    frontArmRow = 0;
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

            SetListFrame(_headSr, _headFrames, bodyRow);
            SetListFrame(_eyeWhiteSr, _eyeWhiteFrames, bodyRow);
            SetListFrame(_eyeIrisSr, _eyeIrisFrames, bodyRow);
            SetListFrame(_legsSr, _legFrames, bodyRow);
            SetListFrame(_shoesSr, _shoeFrames, bodyRow);

            SetGridFrame(_frontArmSkinSr, _frontArmSkinGrid, frontArmCol, frontArmRow);
            SetGridFrame(_frontSleeveSr, _frontSleeveGrid, frontArmCol, frontArmRow);
            SetGridFrame(_frontHandSr, _frontHandGrid, frontArmCol, frontArmRow);
            SetGridFrame(_backSleeveSr, _backSleeveGrid, backArmCol, backArmRow);
            SetGridFrame(_backHandSr, _backHandGrid, backArmCol, backArmRow);

            UpdateArmorDyeAndMinecartVisuals(bodyRow);
        }

        private Texture2D LoadExtraPlayerTexture(string key)
        {
            Texture2D tex = _catalog != null ? _catalog.GetPlayerTexture(key) : null;
#if UNITY_EDITOR
            if (tex == null)
                tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Player/{key}.png");
#endif
            return tex;
        }

        private List<Sprite> GetOrLoadArmorHeadFrames(int headSlot)
        {
            if (headSlot <= 0) return null;
            if (!_armorHeadCache.TryGetValue(headSlot, out var list))
            {
                list = new List<Sprite>();
                SliceVerticalFrames(LoadExtraPlayerTexture($"Armor_Head_{headSlot}"), list);
                _armorHeadCache[headSlot] = list;
            }
            return list;
        }

        private List<Sprite> GetOrLoadArmorLegsFrames(int legSlot)
        {
            if (legSlot <= 0) return null;
            if (!_armorLegsCache.TryGetValue(legSlot, out var list))
            {
                list = new List<Sprite>();
                SliceVerticalFrames(LoadExtraPlayerTexture($"Armor_Legs_{legSlot}"), list);
                _armorLegsCache[legSlot] = list;
            }
            return list;
        }

        private static Color GetDyeTint(int dyeItemId)
        {
            if (dyeItemId <= 0) return Color.white;
            switch (dyeItemId)
            {
                case ItemID.RedDye: return new Color(0.95f, 0.24f, 0.26f, 1f);
                case ItemID.OrangeDye: return new Color(0.98f, 0.56f, 0.18f, 1f);
                case ItemID.YellowDye: return new Color(0.98f, 0.88f, 0.24f, 1f);
                case ItemID.LimeDye: return new Color(0.62f, 0.96f, 0.24f, 1f);
                case ItemID.GreenDye: return new Color(0.24f, 0.84f, 0.34f, 1f);
                case ItemID.TealDye: return new Color(0.20f, 0.84f, 0.72f, 1f);
                case ItemID.CyanDye: return new Color(0.24f, 0.88f, 0.98f, 1f);
                case ItemID.SkyBlueDye: return new Color(0.38f, 0.72f, 0.98f, 1f);
                case ItemID.BlueDye: return new Color(0.26f, 0.44f, 0.98f, 1f);
                case ItemID.PurpleDye: return new Color(0.66f, 0.32f, 0.96f, 1f);
                case ItemID.VioletDye: return new Color(0.84f, 0.36f, 0.96f, 1f);
                case ItemID.PinkDye: return new Color(0.98f, 0.45f, 0.76f, 1f);
                case ItemID.BlackDye: return new Color(0.24f, 0.24f, 0.28f, 1f);
                case ItemID.SilverDye: return new Color(0.82f, 0.85f, 0.90f, 1f);
                default: return new Color(0.86f, 0.65f, 0.98f, 1f);
            }
        }

        private void UpdateArmorDyeAndMinecartVisuals(int bodyRow)
        {
            if (_inventory != null)
            {
                int headItemId = _inventory.GetVanitySlot(0).itemId > 0 ? _inventory.GetVanitySlot(0).itemId : _inventory.GetEquipSlot(0).itemId;
                int bodyItemId = _inventory.GetVanitySlot(1).itemId > 0 ? _inventory.GetVanitySlot(1).itemId : _inventory.GetEquipSlot(1).itemId;
                int legsItemId = _inventory.GetVanitySlot(2).itemId > 0 ? _inventory.GetVanitySlot(2).itemId : _inventory.GetEquipSlot(2).itemId;

                var headDef = _inventory.GetItemDef(headItemId);
                var bodyDef = _inventory.GetItemDef(bodyItemId);
                var legsDef = _inventory.GetItemDef(legsItemId);

                Color headDye = GetDyeTint(_inventory.GetDyeSlot(0).itemId);
                Color bodyDye = GetDyeTint(_inventory.GetDyeSlot(1).itemId);
                Color legsDye = GetDyeTint(_inventory.GetDyeSlot(2).itemId);

                var headFrames = (headDef != null && headDef.headSlot > 0) ? GetOrLoadArmorHeadFrames(headDef.headSlot) : null;
                if (_armorHeadSr != null)
                {
                    if (headFrames != null && headFrames.Count > 0)
                    {
                        _armorHeadSr.enabled = true;
                        _armorHeadSr.color = headDye;
                        SetListFrame(_armorHeadSr, headFrames, bodyRow);
                        bool hideHair = headDef.id != ItemID.GoldCrown && headDef.id != ItemID.PlatinumCrown &&
                                        headDef.id != ItemID.Sunglasses && headDef.id != ItemID.Goggles;
                        if (_hairSr != null) _hairSr.enabled = !hideHair;
                    }
                    else
                    {
                        _armorHeadSr.enabled = false;
                        if (_hairSr != null) _hairSr.enabled = true;
                    }
                }
                if (_hairSr != null && _hairSr.enabled)
                    _hairSr.color = new Color(0.71f, 0.37f, 0.18f, 1f) * headDye;

                Color defaultShirt = new Color(0.76f, 0.45f, 0.33f, 1f);
                Color defaultUnder = new Color(0.61f, 0.33f, 0.25f, 1f);
                Color baseBodyTint = (bodyDef != null && bodyDef.bodySlot > 0) ? new Color(0.66f, 0.70f, 0.78f, 1f) : defaultShirt;
                Color baseUnderTint = (bodyDef != null && bodyDef.bodySlot > 0) ? new Color(0.52f, 0.56f, 0.64f, 1f) : defaultUnder;
                if (_torsoSr != null) _torsoSr.color = baseBodyTint * bodyDye;
                if (_frontSleeveSr != null) _frontSleeveSr.color = baseBodyTint * bodyDye;
                if (_underTorsoSr != null) _underTorsoSr.color = baseUnderTint * bodyDye;
                if (_backSleeveSr != null) _backSleeveSr.color = baseUnderTint * bodyDye;

                var legFrames = (legsDef != null && legsDef.legSlot > 0) ? GetOrLoadArmorLegsFrames(legsDef.legSlot) : null;
                if (_armorLegsSr != null)
                {
                    if (legFrames != null && legFrames.Count > 0)
                    {
                        _armorLegsSr.enabled = true;
                        _armorLegsSr.color = legsDye;
                        SetListFrame(_armorLegsSr, legFrames, bodyRow);
                    }
                    else
                    {
                        _armorLegsSr.enabled = false;
                    }
                }
                if (_legsSr != null) _legsSr.color = new Color(0.25f, 0.37f, 0.65f, 1f) * legsDye;
                if (_shoesSr != null) _shoesSr.color = new Color(0.30f, 0.22f, 0.18f, 1f) * legsDye;
            }

            if (_minecartSr != null)
            {
                if (IsInMinecart && _minecartFrames.Count > 0)
                {
                    _minecartSr.enabled = true;
                    int cartFrame = Mathf.Abs(_velocity.x) > 1.5f ? (((int)(Time.time * 12f)) % _minecartFrames.Count) : 0;
                    _minecartSr.sprite = _minecartFrames[cartFrame];
                    _minecartSr.transform.localPosition = new Vector3(0f, -0.02f, -0.02f);
                    _minecartSr.transform.localScale = new Vector3(0.88f, 0.88f, 1f);
                    _minecartSr.transform.localRotation = Quaternion.identity;
                    if (_riderRoot != null)
                        _riderRoot.localPosition = new Vector3(0f, 0.56f, 0f);
                    _visualRoot.localRotation = Quaternion.Euler(0f, 0f, _minecartSlopeDeg);
                }
                else
                {
                    _minecartSr.enabled = false;
                    _minecartSr.transform.localRotation = Quaternion.identity;
                    if (_riderRoot != null)
                        _riderRoot.localPosition = Vector3.zero;
                    _visualRoot.localRotation = Quaternion.identity;
                }
            }
        }

        private void UpdateSwingPose(float t, out int frontArmCol, out int frontArmRow)
        {
            frontArmRow = 0;
            Vector2 handPos;
            float toolAngle;

            if (_swingUseStyle == 5)
            {
                // Shoot / Aim (bows, guns, staves)
                float a = Mathf.Clamp(_swingAimAngleDeg, -80f, 80f);
                if (a > 24f) { frontArmCol = 4; handPos = new Vector2(0.44f, 1.95f); }
                else if (a < -24f) { frontArmCol = 6; handPos = new Vector2(0.44f, 1.05f); }
                else { frontArmCol = 5; handPos = new Vector2(0.56f, 1.38f); }
                toolAngle = _swingIsBow ? a : (a - 45f);
            }
            else if (_swingUseStyle == 3 || _swingUseStyle == 13)
            {
                // Thrust (shortswords / spears)
                frontArmCol = 5;
                float a = Mathf.Clamp(_swingAimAngleDeg, -75f, 75f);
                float thrust = 1f - Mathf.Abs(t * 2f - 1f);
                float rad = a * Mathf.Deg2Rad;
                handPos = new Vector2(0.32f + Mathf.Cos(rad) * (0.35f * thrust), 1.38f + Mathf.Sin(rad) * (0.35f * thrust));
                toolAngle = a - 45f;
            }
            else if (_swingUseStyle == 2 || _swingUseStyle == 4)
            {
                // Drink / Eat / HoldUp
                frontArmCol = 4;
                handPos = new Vector2(0.35f, _swingUseStyle == 4 ? 2.15f : 1.65f);
                toolAngle = _swingUseStyle == 4 ? 0f : 25f;
            }
            else
            {
                // Vanilla useStyle == 1: 3-phase overhead swing (col 3 -> 4 -> 5/6)
                // Held sprite diagonal is +45 deg; +68 -> -95 rotates tip cleanly from ~113 deg back-overhead to ~-50 deg forward-down.
                if (t < 0.33f)
                {
                    frontArmCol = 3;
                    handPos = new Vector2(-0.56f, 2.22f);
                    toolAngle = Mathf.Lerp(72f, 45f, t / 0.33f);
                }
                else if (t < 0.66f)
                {
                    frontArmCol = 4;
                    handPos = new Vector2(0.44f, 2.20f);
                    toolAngle = Mathf.Lerp(45f, -35f, (t - 0.33f) / 0.33f);
                }
                else
                {
                    frontArmCol = t < 0.85f ? 5 : 6;
                    handPos = frontArmCol == 5 ? new Vector2(0.56f, 1.38f) : new Vector2(0.44f, 0.92f);
                    toolAngle = Mathf.Lerp(-35f, -98f, (t - 0.66f) / 0.34f);
                }
            }

            _heldPivot.localPosition = new Vector3(handPos.x, handPos.y, -0.05f);
            _heldPivot.localRotation = Quaternion.Euler(0f, 0f, toolAngle);
        }

        private static void SetListFrame(SpriteRenderer sr, List<Sprite> frames, int index)
        {
            if (sr == null || frames == null || frames.Count == 0) return;
            sr.sprite = frames[Mathf.Clamp(index, 0, frames.Count - 1)];
        }

        private static void SetGridFrame(SpriteRenderer sr, Sprite[,] grid, int col, int row)
        {
            if (sr == null || grid == null) return;
            if (col < 0 || col >= grid.GetLength(0) || row < 0 || row >= grid.GetLength(1)) return;
            sr.sprite = grid[col, row];
        }
    }
}
