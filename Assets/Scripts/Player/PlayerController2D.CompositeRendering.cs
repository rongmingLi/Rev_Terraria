using System.Collections.Generic;
using TerrariaMod.Data;
using UnityEngine;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {
        private readonly Dictionary<int, Sprite[,]> _bodyArmorCache = new Dictionary<int, Sprite[,]>();
        private bool _compositeFrontEnabled;
        private PlayerAnimationState.CompositeArmStretch _compositeFrontStretch;
        private float _compositeFrontRotDeg;

        public void SetCompositeArmFront(bool enabled, PlayerAnimationState.CompositeArmStretch stretch, float armAngleDeg)
        {
            _compositeFrontEnabled = enabled;
            _compositeFrontStretch = stretch;
            _compositeFrontRotDeg = armAngleDeg;
        }

        private Sprite[,] GetBodyArmorGrid(int bodySlot)
        {
            if (bodySlot <= 0) return null;
            if (!_bodyArmorCache.TryGetValue(bodySlot, out var grid))
            {
                // Original UID.Generate hashes the lower-case, relative PNG path (CRC32).
                string name = $"armor/armor_{bodySlot}.png";
                uint hash = 0xffffffff;
                foreach (char c in name)
                {
                    hash ^= c;
                    for (int bit = 0; bit < 8; bit++)
                        hash = (hash >> 1) ^ ((hash & 1) != 0 ? 0xedb88320u : 0u);
                }
                var texture = LoadExtraPlayerTexture($"Player_0x{~hash:x8}");
                grid = texture != null ? SliceSheetGrid(texture, 9, 4) : null;
                _bodyArmorCache[bodySlot] = grid;
            }
            return grid;
        }

        private void ApplyCompositeFrames(int bodyRow, int frontCol, int frontRow, int backCol, int backRow, bool stoned)
        {
            if (stoned && _stonedSprite != null) return;
            ItemDefinition body = null;
            Color dye = Color.white;
            if (_inventory != null)
            {
                int id = _inventory.GetVanitySlot(1).itemId;
                if (id <= 0) id = _inventory.GetEquipSlot(1).itemId;
                body = _inventory.GetItemDef(id);
                dye = GetDyeTint(_inventory.GetDyeSlot(1).itemId);
            }
            var armor = GetBodyArmorGrid(body != null ? body.bodySlot : -1);
            Color shirt = stoned ? new Color(0.54f, 0.56f, 0.59f) : new Color(0.76f, 0.45f, 0.33f) * dye;
            Color under = stoned ? new Color(0.42f, 0.44f, 0.47f) : new Color(0.61f, 0.33f, 0.25f) * dye;
            Color armorColor = stoned ? shirt : dye;
            int torsoCol = bodyRow == 5 ? 1 : 0;
            int shoulderRow = PlayerAnimationState.GetCompositeShoulderRow(armor != null);

            AssignComposite(_torsoSr, _bodySkinGrid, torsoCol, 0, _frontArmSkinSr.color);
            // Native CreateCompositeData (@ 0x1ad2eb0..0x1ad2eec): unarmored undershirt torso collar lives at row 2 (y=112) in Player_0_6.
            AssignComposite(_underTorsoSr, armor == null ? _bodyShirtGrid : null, torsoCol, 2, under);
            AssignComposite(_bodyShirtSr, armor ?? _bodyShirtGrid, torsoCol, 0, armor != null ? armorColor : shirt);

            AssignComposite(_backHandSr, _frontArmSkinGrid, backCol, backRow, _backHandSr.color);
            AssignComposite(_backSleeveSr, armor == null ? _frontSleeveGrid : null, backCol, backRow, under);
            AssignComposite(_backShirtSr, armor ?? _frontHandGrid, backCol, backRow, armor != null ? armorColor : shirt);
            AssignComposite(_backShoulderUnderSr, armor == null ? _bodyUnderGrid : null, 1, shoulderRow, under);
            AssignComposite(_backShoulderShirtSr, armor ?? _bodyShirtGrid, 1, shoulderRow, armor != null ? armorColor : shirt);

            int armCol = frontCol;
            int armRow = frontRow;
            float armRotDeg = 0f;
            bool useCompositeFront = _compositeFrontEnabled && !stoned;
            if (useCompositeFront)
            {
                PlayerAnimationState.CreateCompositeArmData(
                    true, _compositeFrontStretch, _compositeFrontRotDeg, 1, true,
                    out armCol, out armRow, out double effDeg);
                armRotDeg = (float)effDeg;
            }

            AssignComposite(_frontArmSkinSr, _frontArmSkinGrid, armCol, armRow, _frontArmSkinSr.color);
            AssignComposite(_frontSleeveSr, armor == null ? _frontSleeveGrid : null, armCol, armRow, under);
            AssignComposite(_frontHandSr, armor ?? _frontHandGrid, armCol, armRow, armor != null ? armorColor : shirt);
            AssignComposite(_frontArmPatchSr, null, 0, 0, shirt);
            if (_frontArmHandSkinSr != null)
            {
                _frontArmHandSkinSr.enabled = true;
                AssignComposite(_frontArmHandSkinSr, _armHandGrid, armCol, armRow, _frontArmSkinSr.color);
            }
            UpdateFrontArmSwingPivot(useCompositeFront, armRotDeg);
            AssignComposite(_frontShoulderSkinSr, _frontArmSkinGrid, 0, shoulderRow, _frontArmSkinSr.color);
            AssignComposite(_frontShoulderUnderSr, armor == null ? _bodyUnderGrid : null, 0, shoulderRow, under);
            AssignComposite(_frontShoulderShirtSr, armor ?? _bodyShirtGrid, 0, shoulderRow, armor != null ? armorColor : shirt);
            AssignComposite(_frontShoulderPatchSr, null, 0, 0, shirt);

            // Native CreateCompositeData (@ 0x1ad2b80..0x1ad2f84) compShoulderOverFrontArm:
            int shoulderOrder = PlayerAnimationState.ShouldCompositeShoulderCoverFrontArm(bodyRow, frontCol) ? 39 : 31;
            _frontShoulderSkinSr.sortingOrder = shoulderOrder;
            _frontShoulderUnderSr.sortingOrder = shoulderOrder + 1;
            _frontShoulderShirtSr.sortingOrder = shoulderOrder + 2;
            _frontShoulderPatchSr.sortingOrder = shoulderOrder + 3;
            SetListFrame(_hairSr, _hairFrames, Mathf.Max(0, bodyRow - 6));
        }

        private void UpdateFrontArmSwingPivot(bool useCompositeArm, float armAngleDeg = 0f)
        {
            if (_frontArmPivot == null) return;
            if (!useCompositeArm)
            {
                _frontArmPivot.localPosition = Vector3.zero;
                _frontArmPivot.localRotation = Quaternion.identity;
                SetArmLayerOffset(Vector3.zero);
                return;
            }

            Vector2 shoulder = new Vector2(-0.34f, 1.625f);
            _frontArmPivot.localPosition = new Vector3(shoulder.x, shoulder.y, 0f);
            _frontArmPivot.localRotation = Quaternion.Euler(0f, 0f, armAngleDeg);
            SetArmLayerOffset(new Vector3(-shoulder.x, -shoulder.y, 0f));
        }

        private void SetArmLayerOffset(Vector3 offset)
        {
            if (_frontArmSkinSr != null) _frontArmSkinSr.transform.localPosition = offset;
            if (_frontSleeveSr != null) _frontSleeveSr.transform.localPosition = offset;
            if (_frontHandSr != null) _frontHandSr.transform.localPosition = offset;
            if (_frontArmPatchSr != null) _frontArmPatchSr.transform.localPosition = offset;
            if (_frontArmHandSkinSr != null) _frontArmHandSkinSr.transform.localPosition = offset;
        }

        private static void AssignComposite(SpriteRenderer renderer, Sprite[,] grid, int col, int row, Color color)
        {
            if (renderer == null) return;
            renderer.sprite = grid != null && col >= 0 && row >= 0 && col < grid.GetLength(0) && row < grid.GetLength(1)
                ? grid[col, row] : null;
            renderer.color = color;
        }
    }
}
