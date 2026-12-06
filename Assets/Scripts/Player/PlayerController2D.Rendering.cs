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
using UnityEngine.Rendering;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {
        private const int CharacterSortOrder = 16;
        private const int SubmergedCharacterSortOrder = -1;
        private const int LavaCharacterSortOrder = -3;
        private SortingGroup _characterSortingGroup;

        private void BuildCharacterVisuals()
        {
            if (_visualRoot != null) return;

            _visualRoot = new GameObject("Visuals").transform;
            _visualRoot.SetParent(transform, false);
            _visualRoot.localPosition = Vector3.zero;

            // Keep enemies behind the whole character, while preserving body-part order inside it.
            _characterSortingGroup = _visualRoot.gameObject.AddComponent<SortingGroup>();
            _characterSortingGroup.sortingOrder = CharacterSortOrder;

            _riderRoot = new GameObject("RiderRoot").transform;
            _riderRoot.SetParent(_visualRoot, false);
            _riderRoot.localPosition = Vector3.zero;

            _bobRoot = new GameObject("BobRoot").transform;
            _bobRoot.SetParent(_riderRoot, false);
            _bobRoot.localPosition = Vector3.zero;

            // Render order: wings (7) behind body; legs/shoes (11..14) sit inside minecart/mount (15); head/helmet (24..29) sit behind HeldItem (30) & FrontArm (35..38)
            _wingsSr = CreateLayerRenderer("Wings", _bobRoot, 7);
            _wingsSr.enabled = false;
            _backHandSr = CreateLayerRenderer("BackHand", _bobRoot, 8);
            _backSleeveSr = CreateLayerRenderer("BackSleeve", _bobRoot, 9);
            _backShirtSr = CreateLayerRenderer("BackShirt", _bobRoot, 10);
            _legSkinSr = CreateLayerRenderer("LegSkin", _riderRoot, 11);
            _legsSr = CreateLayerRenderer("Legs", _riderRoot, 12);
            _shoesSr = CreateLayerRenderer("Shoes", _riderRoot, 13);
            _armorLegsSr = CreateLayerRenderer("ArmorLegs", _riderRoot, 14);
            _minecartSr = CreateLayerRenderer("MinecartMount", _visualRoot, 15);
            _minecartSr.enabled = false;
            _mountSr = CreateLayerRenderer("Mount", _visualRoot, 15);
            _mountSr.enabled = false;
            _backShoulderUnderSr = CreateLayerRenderer("BackShoulderUnder", _bobRoot, 16);
            _backShoulderShirtSr = CreateLayerRenderer("BackShoulderShirt", _bobRoot, 17);
            _underTorsoSr = CreateLayerRenderer("UnderTorso", _bobRoot, 19);
            _bodyShirtSr = CreateLayerRenderer("BodyShirt", _bobRoot, 20);
            _torsoSr = CreateLayerRenderer("Torso", _bobRoot, 18);
            _headSr = CreateLayerRenderer("Head", _riderRoot, 24);
            _eyeWhiteSr = CreateLayerRenderer("EyeWhite", _riderRoot, 25);
            _eyeIrisSr = CreateLayerRenderer("EyeIris", _riderRoot, 26);
            _hairSr = CreateLayerRenderer("Hair", _riderRoot, 27);

            _heldPivot = new GameObject("HeldItemPivot").transform;
            _heldPivot.SetParent(_bobRoot, false);
            _heldPivot.localPosition = new Vector3(0.35f, 1.55f, -0.05f);

            var heldGo = new GameObject("HeldItem");
            heldGo.transform.SetParent(_heldPivot, false);
            heldGo.transform.localPosition = new Vector3(0.45f, 0.45f, 0f);
            _heldItemSr = heldGo.AddComponent<SpriteRenderer>();
            _heldItemSr.sortingOrder = 30;

            _frontArmPivot = new GameObject("FrontArmPivot").transform;
            _frontArmPivot.SetParent(_bobRoot, false);
            _frontArmPivot.localPosition = Vector3.zero;

            _frontArmSkinSr = CreateLayerRenderer("FrontArmSkin", _frontArmPivot, 35);
            _frontSleeveSr = CreateLayerRenderer("FrontSleeve", _frontArmPivot, 36);
            _frontHandSr = CreateLayerRenderer("FrontShirt", _frontArmPivot, 37);
            _frontArmPatchSr = CreateLayerRenderer("FrontArmPatch", _frontArmPivot, 37);
            _frontArmHandSkinSr = CreateLayerRenderer("FrontArmHandSkin", _frontArmPivot, 38);
            _frontShoulderSkinSr = CreateLayerRenderer("FrontShoulderSkin", _bobRoot, 23);
            _frontShoulderUnderSr = CreateLayerRenderer("FrontShoulderUnder", _bobRoot, 23);
            _frontShoulderShirtSr = CreateLayerRenderer("FrontShoulderShirt", _bobRoot, 23);
            _frontShoulderPatchSr = CreateLayerRenderer("FrontShoulderPatch", _bobRoot, 23);
            // Native DrawPlayer_21_Head draws helmets before DrawPlayer_27_HeldItem (30) and DrawPlayer_28_ArmOverItemComposite (35..38)
            _armorHeadSr = CreateLayerRenderer("ArmorHead", _riderRoot, 29);
            _stonedSr = CreateLayerRenderer("StonedStatue", _riderRoot, 46);
            _armorLegsSr.enabled = false;
            _armorHeadSr.enabled = false;
            _stonedSr.enabled = false;

            if (_catalog != null)
            {
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_0"), _headFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_1"), _eyeWhiteFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_2"), _eyeIrisFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_10"), _legSkinFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_11"), _legFrames);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_0_12"), _shoeFrames);
                SliceMinecartFrames(LoadExtraPlayerTexture("Mount_Minecart"), _minecartFrames);
                _stonedSprite = SliceWholeBottomAnchored(LoadStandaloneExtraTexture("Extra_37"));

                _bodySkinGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_3"), 9, 4);
                _bodyUnderGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_4"), 9, 4);
                _handsGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_5"), 9, 4);
                _bodyShirtGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_6"), 9, 4);
                SliceVerticalFrames(_catalog.GetPlayerTexture("Player_Hair_1"), _hairFrames);
                _frontArmSkinGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_7"), 9, 4);
                _frontSleeveGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_8"), 9, 4);
                _armHandGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_9"), 9, 4);
                _frontHandGrid = SliceSheetGrid(_catalog.GetPlayerTexture("Player_0_13"), 9, 4);
                _backSleeveGrid = _frontSleeveGrid;
                _backHandGrid = _frontArmSkinGrid;
            }

            Color skinCol = AppearanceColor(2);
            Color shirtCol = AppearanceColor(3);
            Color underCol = AppearanceColor(4);
            Color pantsCol = AppearanceColor(5);
            Color shoeCol = AppearanceColor(6);
            Color hairCol = AppearanceColor(0);
            Color eyeCol = AppearanceColor(1);

            _backHandSr.color = skinCol;
            _backSleeveSr.color = underCol;
            _legSkinSr.color = skinCol;
            _legsSr.color = pantsCol;
            _shoesSr.color = shoeCol;
            _underTorsoSr.color = underCol;
            _torsoSr.color = skinCol;
            _bodyShirtSr.color = shirtCol;
            _headSr.color = skinCol;
            _eyeWhiteSr.color = Color.white;
            _eyeIrisSr.color = eyeCol;
            _hairSr.color = hairCol;
            _frontArmSkinSr.color = skinCol;
            _frontSleeveSr.color = underCol;
            _frontHandSr.color = shirtCol;
            _frontArmHandSkinSr.color = skinCol;

            SetGridFrame(_underTorsoSr, _bodyUnderGrid, 0, 0);
            SetGridFrame(_torsoSr, _bodySkinGrid, 0, 0);
            SetListFrame(_hairSr, _hairFrames, 0);
            BuildExpressionVisuals();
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
            var slot = IsSwinging ? _inventory.GetActiveUseSlot() : _inventory.SelectedSlot;
            _heldItemSr.sprite = slot.IsEmpty ? null : _catalog.GetItemSprite(slot.itemId);
            var def = _inventory.GetItemDef(slot.itemId);
            bool smallBlock = def != null && (def.createTile >= 0 || def.createWall > 0) && def.pick <= 0 && def.axe <= 0;
            bool holdFront = def != null && (def.holdStyle == 1 || def.createTile == TileID.Torches);
            bool holdUp = def != null && (def.holdStyle == 2 || def.id == ItemID.Umbrella);
            float itemScale = (smallBlock && !holdFront && !holdUp)
                ? 0.65f
                : Mathf.Max(0.25f, PrefixUtility.GetEffectiveScale(def, slot.prefix));
            if (!smallBlock && (def == null || def.scale <= 0.05f))
            {
                var pref = PrefixUtility.GetPrefix(slot.prefix);
                itemScale = pref != null && pref.scaleMult > 0f ? pref.scaleMult : 1f;
            }
            _heldItemSr.transform.localScale = new Vector3(itemScale, itemScale, 1f);

            // The child offset defines where the sprite sits relative to its rotation pivot.
            if (_heldItemSr.sprite != null)
            {
                Bounds bounds = _heldItemSr.sprite.bounds;
                int effStyle = def != null ? def.useStyle : 0;
                bool isSwingStyle1 = !holdFront && !holdUp && (effStyle == 1 ||
                    (effStyle == 0 && def != null && (def.pick > 0 || def.axe > 0 || def.hammer > 0 || def.damage > 0)));
                if (holdUp)
                    _heldItemSr.transform.localPosition = new Vector3(0.06f, bounds.extents.y * itemScale * 0.78f, 0f);
                else if (def != null && def.useStyle == 5 && !def.UsesStaffPose)
                {
                    // Native DrawPlayer_27_HeldItem (@ 0x1af3e74..0x1af4190):
                    // Non-staff useStyle 5 weapons (bows, repeaters, guns, launchers) anchor at left-edge vertical center (0, height*0.5)
                    // with a forward holdout offset (~8px for vertical bows, ~2px for horizontal repeaters/firearms).
                    float holdoutPx = def.UsesBowPose ? 7f : 2f;
                    _heldItemSr.transform.localPosition = itemScale * new Vector3(
                        (holdoutPx / 16f) - bounds.min.x, -bounds.center.y, 0f);
                }
                else if (isSwingStyle1 && (def == null || (def.heldGrip.x == 0f && def.heldGrip.y == 0f)))
                {
                    // Native DrawPlayer_27_HeldItem (@ 0x1af2678..0x1af2860): exact bottom-left pixel (0, height) + per-item adjust.
                    PlayerItemPose.GetSwingOriginAdjustPx(def != null ? def.id : 0, out double adjX, out double adjY);
                    _heldItemSr.transform.localPosition = -itemScale * new Vector3(
                        bounds.min.x + (float)(adjX / 16.0),
                        bounds.min.y + (float)(adjY / 16.0), 0f);
                }
                else
                {
                    Vector2 grip = HeldItemGripPoint(def, holdFront);
                    _heldItemSr.transform.localPosition = -itemScale * new Vector3(
                        Mathf.Lerp(bounds.min.x, bounds.max.x, grip.x),
                        Mathf.Lerp(bounds.min.y, bounds.max.y, grip.y), 0f);
                }
            }
            _heldItemSr.enabled = _heldItemSr.sprite != null && !ShouldHideHeldItem(def) &&
                (_swingTimer > 0f || holdFront || holdUp);
        }

        private bool ShouldHideHeldItem(ItemDefinition definition)
        {
            // The active slot can change before the use animation finishes.
            return definition?.noUseGraphic == true ||
                (IsSwinging && _inventory?.GetItemDef(_swingItemId)?.noUseGraphic == true);
        }

        private static Vector2 HeldItemGripPoint(ItemDefinition def, bool holdFront)
        {
            if (def != null)
            {
                if (def.heldGrip.x != 0f || def.heldGrip.y != 0f)
                    return new Vector2(def.heldGrip.x, def.heldGrip.y);
                if (def.UsesStaffPose) return new Vector2(0.38f, 0.38f);
                if (def.UsesFirearmPose) return new Vector2(0.28f, 0.36f);
                if (!holdFront && (def.useStyle == 1 || def.useStyle == 3 || def.useStyle == 13 ||
                    (def.useStyle == 0 && (def.damage > 0 || def.pick > 0 || def.axe > 0 || def.hammer > 0))))
                    return new Vector2(0.08f, 0.08f);
            }
            return new Vector2(0.11f, 0.11f);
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

        private Texture2D LoadStandaloneExtraTexture(string key)
        {
            Texture2D tex = _catalog != null ? _catalog.GetPlayerTexture(key) : null;
#if UNITY_EDITOR
            if (tex == null)
                tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Standalone/{key}.png");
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

        private List<Sprite> GetOrLoadWingsFrames(int wingSlot)
        {
            if (wingSlot <= 0) return null;
            if (!_wingsCache.TryGetValue(wingSlot, out var list))
            {
                list = new List<Sprite>();
                SliceWingsFrames(LoadExtraPlayerTexture($"Wings_{wingSlot}"), list, wingSlot);
                _wingsCache[wingSlot] = list;
            }
            return list;
        }

        private List<Sprite> GetOrLoadMountFrames(MountDefinition mount)
        {
            if (mount == null) return null;
            string key = IsSlimeMount(mount)
                ? "Mount_Slime"
                : (!string.IsNullOrEmpty(mount.internalName) ? $"Mount_{mount.internalName}" : null);
            if (string.IsNullOrEmpty(key)) return null;

            if (!_mountFrameCache.TryGetValue(key, out var list))
            {
                list = new List<Sprite>();
                var tex = LoadExtraPlayerTexture(key);
                int frames = mount.totalFrames > 0 ? mount.totalFrames : 4;
                float pivotY = tex != null ? (3f / Mathf.Max(1f, tex.height / (float)frames)) : 0.06f;
                SliceMountFrames(tex, frames, pivotY, list);
                _mountFrameCache[key] = list;
            }
            return list;
        }

        private void UpdateArmorDyeAndMinecartVisuals(int bodyRow, int legRow, float dt, bool isStoned)
        {
            Color skinCol = AppearanceColor(2);
            Color eyeCol = AppearanceColor(1);
            Color eyeWhiteCol = Color.white;
            Color heldCol = Color.white;

            if (_inventory != null)
            {
                int headItemId = _inventory.GetVanitySlot(0).itemId > 0 ? _inventory.GetVanitySlot(0).itemId : _inventory.GetEquipSlot(0).itemId;
                int legsItemId = _inventory.GetVanitySlot(2).itemId > 0 ? _inventory.GetVanitySlot(2).itemId : _inventory.GetEquipSlot(2).itemId;

                var headDef = _inventory.GetItemDef(headItemId);
                var legsDef = _inventory.GetItemDef(legsItemId);

                Color headDye = GetDyeTint(_inventory.GetDyeSlot(0).itemId);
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
                    _hairSr.color = AppearanceColor(0) * headDye;

                var legFrames = (legsDef != null && legsDef.legSlot > 0) ? GetOrLoadArmorLegsFrames(legsDef.legSlot) : null;
                if (_armorLegsSr != null)
                {
                    if (legFrames != null && legFrames.Count > 0)
                    {
                        _armorLegsSr.enabled = true;
                        _armorLegsSr.color = legsDye;
                        SetListFrame(_armorLegsSr, legFrames, legRow);
                    }
                    else
                    {
                        _armorLegsSr.enabled = false;
                    }
                }
                if (_legsSr != null) _legsSr.color = AppearanceColor(5) * legsDye;
                if (_shoesSr != null) _shoesSr.color = AppearanceColor(6) * legsDye;

                // Back Wings layer (Vanity accessories 3..7 take visual precedence over Equip accessories 3..7)
                if (_wingsSr != null)
                {
                    int wingSlot = 0;
                    int wingDyeItemId = 0;
                    for (int i = 3; i < InventoryModel.EquipSlotCount; i++)
                    {
                        var vDef = _inventory.GetItemDef(_inventory.GetVanitySlot(i).itemId);
                        if (vDef != null && vDef.wingSlot > 0)
                        {
                            wingSlot = vDef.wingSlot;
                            wingDyeItemId = _inventory.GetDyeSlot(i).itemId;
                            break;
                        }
                    }
                    if (wingSlot <= 0)
                    {
                        for (int i = 3; i < InventoryModel.EquipSlotCount; i++)
                        {
                            var eDef = _inventory.GetItemDef(_inventory.GetEquipSlot(i).itemId);
                            if (eDef != null && eDef.wingSlot > 0)
                            {
                                wingSlot = eDef.wingSlot;
                                wingDyeItemId = _inventory.GetDyeSlot(i).itemId;
                                break;
                            }
                        }
                    }
                    if (wingSlot <= 0 && _equippedWing != null)
                        wingSlot = _equippedWing.wingSlot;

                    var wingFrames = wingSlot > 0 ? GetOrLoadWingsFrames(wingSlot) : null;
                    if (wingFrames != null && wingFrames.Count > 0 && !IsInMinecart)
                    {
                        _wingsSr.enabled = true;
                        _visibleWingSlot = wingSlot;
                        int wingFrame = _animationState.WingFrame;
                        SetListFrame(_wingsSr, wingFrames, wingFrame);
                        _wingsSr.transform.localPosition = new Vector3(-0.34f, 1.50f, 0.02f);
                        _wingsSr.color = GetDyeTint(wingDyeItemId);
                    }
                    else
                    {
                        _wingsSr.enabled = false;
                        _visibleWingSlot = 0;
                    }
                }
            }

            if (_headSr != null) _headSr.color = skinCol;
            if (_legSkinSr != null) _legSkinSr.color = skinCol;
            if (_backHandSr != null) _backHandSr.color = skinCol;
            if (_frontArmSkinSr != null) _frontArmSkinSr.color = skinCol;
            if (_frontArmHandSkinSr != null) _frontArmHandSkinSr.color = skinCol;

            if (_eyeWhiteSr != null) _eyeWhiteSr.color = eyeWhiteCol;
            if (_eyeIrisSr != null) _eyeIrisSr.color = eyeCol;
            if (_heldItemSr != null) _heldItemSr.color = heldCol;

            var activeMount = ActiveMount;
            if (IsInMinecart && _minecartSr != null && _minecartFrames.Count > 0)
            {
                _minecartSr.enabled = true;
                if (_mountSr != null) _mountSr.enabled = false;
                int cartFrame = (!isStoned && Mathf.Abs(_velocity.x) > 1.5f) ? (((int)(Time.time * 12f)) % _minecartFrames.Count) : 0;
                _minecartSr.sprite = _minecartFrames[cartFrame];
                _minecartSr.transform.localPosition = new Vector3(0f, -0.02f, -0.02f);
                _minecartSr.transform.localScale = new Vector3(0.88f, 0.88f, 1f);
                _minecartSr.transform.localRotation = Quaternion.identity;
                if (_riderRoot != null)
                    _riderRoot.localPosition = new Vector3(0f, 0.56f, 0f);
                _visualRoot.localRotation = Quaternion.Euler(0f, 0f, _minecartSlopeDeg);
            }
            else if (IsMounted && activeMount != null && _mountSr != null)
            {
                if (_minecartSr != null) _minecartSr.enabled = false;
                var mountFrames = GetOrLoadMountFrames(activeMount);
                if (mountFrames != null && mountFrames.Count > 0)
                {
                    _mountSr.enabled = true;
                    int frameIdx = 0;
                    if (!isStoned)
                    {
                        if (!_isGrounded)
                        {
                            frameIdx = mountFrames.Count > 2 ? (_velocity.y * GravDir > 0f ? 2 : mountFrames.Count - 1) : 0;
                        }
                        else if (Mathf.Abs(_velocity.x) > 0.35f)
                        {
                            _mountAnimTime += dt * (4.5f + Mathf.Abs(_velocity.x) * 0.65f);
                            frameIdx = (int)_mountAnimTime % mountFrames.Count;
                        }
                        else
                        {
                            _mountAnimTime = 0f;
                            frameIdx = 0;
                        }
                    }
                    SetListFrame(_mountSr, mountFrames, frameIdx);
                    _mountSr.transform.localPosition = new Vector3(0f, -0.04f, -0.02f);
                    _mountSr.transform.localScale = Vector3.one;
                    _mountSr.color = Color.white;
                }
                else
                {
                    _mountSr.enabled = false;
                }
                float liftY = activeMount.heightBoost > 0 ? (activeMount.heightBoost / 16f) : 1.0f;
                if (_riderRoot != null)
                    _riderRoot.localPosition = new Vector3(0f, liftY, 0f);
                _visualRoot.localRotation = Quaternion.identity;
            }
            else
            {
                if (_minecartSr != null)
                {
                    _minecartSr.enabled = false;
                    _minecartSr.transform.localRotation = Quaternion.identity;
                }
                if (_mountSr != null)
                    _mountSr.enabled = false;
                if (_riderRoot != null)
                    _riderRoot.localPosition = Vector3.zero;
                _visualRoot.localRotation = Quaternion.identity;
            }

            // Vanilla BuffID.Stoned: render official Extra_37 petrified stone statue over player (with gray-stone fallback)
            bool showStatue = isStoned && _stonedSr != null && _stonedSprite != null;
            if (_stonedSr != null)
            {
                _stonedSr.enabled = showStatue;
                if (showStatue)
                {
                    _stonedSr.sprite = _stonedSprite;
                    _stonedSr.transform.localPosition = new Vector3(0f, 0f, -0.04f);
                    _stonedSr.color = Color.white;
                }
            }
            SetBodyLayersVisible(!showStatue);

            if (isStoned && !showStatue)
            {
                Color stoneLight = new Color(0.68f, 0.70f, 0.73f, 1f);
                Color stoneMid = new Color(0.54f, 0.56f, 0.59f, 1f);
                Color stoneDark = new Color(0.42f, 0.44f, 0.47f, 1f);
                if (_headSr != null) _headSr.color = stoneLight;
                if (_backHandSr != null) _backHandSr.color = stoneMid;
                if (_frontArmSkinSr != null) _frontArmSkinSr.color = stoneLight;
                if (_frontHandSr != null) _frontHandSr.color = stoneLight;
                if (_eyeWhiteSr != null) _eyeWhiteSr.color = stoneLight;
                if (_eyeIrisSr != null) _eyeIrisSr.color = stoneDark;
                if (_hairSr != null) _hairSr.color = stoneDark;
                if (_torsoSr != null) _torsoSr.color = stoneMid;
                if (_frontSleeveSr != null) _frontSleeveSr.color = stoneMid;
                if (_underTorsoSr != null) _underTorsoSr.color = stoneDark;
                if (_backSleeveSr != null) _backSleeveSr.color = stoneDark;
                if (_legsSr != null) _legsSr.color = stoneDark;
                if (_shoesSr != null) _shoesSr.color = stoneDark;
                if (_armorHeadSr != null) _armorHeadSr.color = stoneMid;
                if (_armorLegsSr != null) _armorLegsSr.color = stoneMid;
                if (_wingsSr != null) _wingsSr.color = stoneMid;
                if (_heldItemSr != null) _heldItemSr.color = stoneMid;
                if (_mountSr != null && _mountSr.enabled) _mountSr.color = stoneMid;
            }
        }

        private void SetBodyLayersVisible(bool visible)
        {
            if (_headSr != null) _headSr.enabled = visible;
            if (_eyeWhiteSr != null) _eyeWhiteSr.enabled = visible;
            if (_eyeIrisSr != null) _eyeIrisSr.enabled = visible;
            if (_torsoSr != null) _torsoSr.enabled = visible;
            if (_underTorsoSr != null) _underTorsoSr.enabled = visible;
            if (_legsSr != null) _legsSr.enabled = visible;
            if (_shoesSr != null) _shoesSr.enabled = visible;
            if (_frontArmSkinSr != null) _frontArmSkinSr.enabled = visible;
            if (_frontSleeveSr != null) _frontSleeveSr.enabled = visible;
            if (_frontHandSr != null) _frontHandSr.enabled = visible;
            if (_backSleeveSr != null) _backSleeveSr.enabled = visible;
            if (_backHandSr != null) _backHandSr.enabled = visible;
            if (_bodyShirtSr != null) _bodyShirtSr.enabled = visible;
            if (_backShirtSr != null) _backShirtSr.enabled = visible;
            if (_backShoulderUnderSr != null) _backShoulderUnderSr.enabled = visible;
            if (_backShoulderShirtSr != null) _backShoulderShirtSr.enabled = visible;
            if (_frontShoulderSkinSr != null) _frontShoulderSkinSr.enabled = visible;
            if (_frontShoulderUnderSr != null) _frontShoulderUnderSr.enabled = visible;
            if (_frontShoulderShirtSr != null) _frontShoulderShirtSr.enabled = visible;
            if (_frontShoulderPatchSr != null) _frontShoulderPatchSr.enabled = visible;
            if (_frontArmPatchSr != null) _frontArmPatchSr.enabled = visible;
            if (!visible)
            {
                if (_hairSr != null) _hairSr.enabled = false;
                if (_armorHeadSr != null) _armorHeadSr.enabled = false;
                if (_armorLegsSr != null) _armorLegsSr.enabled = false;
                if (_wingsSr != null) _wingsSr.enabled = false;
                if (_heldItemSr != null) _heldItemSr.enabled = false;
            }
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
