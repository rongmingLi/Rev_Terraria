using TerrariaMod.SaveIO;
using UnityEngine;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {
        private static readonly PlayerSummary DefaultAppearance = new PlayerSummary();

        private Color AppearanceColor(int index)
        {
            byte[] colors = _saveData?.AppearanceColors ?? DefaultAppearance.AppearanceColors;
            int offset = index * 3;
            return new Color32(colors[offset], colors[offset + 1], colors[offset + 2], 255);
        }

        private void ApplySavedAppearance()
        {
            if (_catalog == null || _saveData == null) return;
            string prefix = $"Player_{_saveData.SkinVariant}_";
            Texture2D Texture(int part) => _catalog.GetPlayerTexture(prefix + part) ?? _catalog.GetPlayerTexture("Player_0_" + part);
            SliceVerticalFrames(Texture(0), _headFrames);
            SliceVerticalFrames(Texture(1), _eyeWhiteFrames);
            SliceVerticalFrames(Texture(2), _eyeIrisFrames);
            SliceVerticalFrames(Texture(10), _legSkinFrames);
            SliceVerticalFrames(Texture(11), _legFrames);
            SliceVerticalFrames(Texture(12), _shoeFrames);
            SliceVerticalFrames(_catalog.GetPlayerTexture($"Player_Hair_{_saveData.Hair + 1}") ??
                _catalog.GetPlayerTexture("Player_Hair_1"), _hairFrames);
            _bodySkinGrid = SliceSheetGrid(Texture(3), 9, 4);
            _bodyUnderGrid = SliceSheetGrid(Texture(4), 9, 4);
            _handsGrid = SliceSheetGrid(Texture(5), 9, 4);
            _bodyShirtGrid = SliceSheetGrid(Texture(6), 9, 4);
            _frontArmSkinGrid = SliceSheetGrid(Texture(7), 9, 4);
            _frontSleeveGrid = SliceSheetGrid(Texture(8), 9, 4);
            _armHandGrid = SliceSheetGrid(Texture(9), 9, 4);
            _frontHandGrid = SliceSheetGrid(Texture(13), 9, 4);
            _backSleeveGrid = _frontSleeveGrid;
            _backHandGrid = _frontArmSkinGrid;
            UpdateVisuals(0f);
        }
    }
}
