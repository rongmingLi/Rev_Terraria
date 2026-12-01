using System;
using System.Linq;
using TerrariaMod.SaveIO;
using UnityEngine;
using UnityEngine.UI;

namespace TerrariaMod.UI
{
    public partial class StartupMenu
    {
        private void ShowCharacter()
        {
            Page("创建角色");
            _name = Field(_page, "名称", _draft.Name ?? "", 200);
            _name.characterLimit = 20;
            _name.onValueChanged.AddListener(value => _draft.Name = value);
            var previewImage = Rect("CharacterPreview", _page, -285, 30, 220, 300).gameObject.AddComponent<RawImage>();
            previewImage.raycastTarget = false;
            _preview = new GameObject("CharacterPreviewRig").AddComponent<StartupCharacterPreview>();
            _preview.Initialize(_catalog, _draft, previewImage);

            var hairs = _catalog.playerTextures.Select(e => e.key)
                .Where(key => key != null && key.StartsWith("Player_Hair_", StringComparison.Ordinal))
                .Select(key => int.TryParse(key.Substring(12), out int id) ? id - 1 : -1)
                .Where(id => id >= 0).Distinct().OrderBy(id => id).ToArray();
            var styles = _catalog.playerTextures.Select(e => e.key)
                .Where(key => key != null && key.StartsWith("Player_", StringComparison.Ordinal) && key.EndsWith("_0", StringComparison.Ordinal))
                .Select(key => byte.TryParse(key.Split('_')[1], out byte id) ? (int)id : -1)
                .Where(id => id >= 0).Distinct().OrderBy(id => id).ToArray();
            if (hairs.Length == 0) hairs = new[] { 0 };
            if (styles.Length == 0) styles = new[] { 0 };
            Button(_page, "‹ 发型", -340, -160, 110, () => ChangeHair(-1));
            Button(_page, "发型 ›", -210, -160, 110, () => ChangeHair(1));
            var style = Button(_page, $"服装样式 {_draft.SkinVariant + 1} ›", -275, -215, 240, () => { });
            style.onClick.AddListener(() =>
            {
                int index = (Array.IndexOf(styles, (int)_draft.SkinVariant) + 1) % styles.Length;
                _draft.SkinVariant = (byte)styles[index];
                style.GetComponentInChildren<Text>().text = $"服装样式 {_draft.SkinVariant + 1} ›";
                _preview.Refresh(_draft);
            });
            Button(_page, "随机发型", -285, 142, 180, () =>
            {
                _draft.Hair = hairs[UnityEngine.Random.Range(0, hairs.Length)];
                _preview.Refresh(_draft);
            });
            string[] parts = { "头发", "眼睛", "皮肤", "上衣", "内衣", "裤子", "鞋子" };
            for (int i = 0; i < parts.Length; i++)
            {
                int part = i;
                byte[] colors = _draft.AppearanceColors;
                string hex = $"{colors[i * 3]:X2}{colors[i * 3 + 1]:X2}{colors[i * 3 + 2]:X2}";
                var input = Field(_page, parts[i], hex, 140 - i * 43, 170, 230);
                input.characterLimit = 6;
                var swatch = Rect("Color", _page, 325, 140 - i * 43, 34, 34).gameObject.AddComponent<UnityEngine.UI.Image>();
                ColorUtility.TryParseHtmlString("#" + hex, out Color initial);
                swatch.color = initial;
                string[] palette = { "B55E2E", "FFD1B0", "F3E8CE", "2A2037", "38528B", "BD7061", "6E9F67", "CFC9E6", "444444", "FAFAFA" };
                int paletteIndex = 0;
                var colorButton = swatch.gameObject.AddComponent<UnityEngine.UI.Button>();
                colorButton.targetGraphic = swatch;
                colorButton.onClick.AddListener(() =>
                {
                    input.text = palette[paletteIndex++ % palette.Length];
                    input.onEndEdit.Invoke(input.text);
                });
                input.onEndEdit.AddListener(value =>
                {
                    if (!ColorUtility.TryParseHtmlString("#" + value, out Color color))
                    {
                        _message.text = "颜色请输入六位十六进制值，例如 FFCC88";
                        return;
                    }
                    Color32 rgb = color;
                    _draft.AppearanceColors[part * 3] = rgb.r;
                    _draft.AppearanceColors[part * 3 + 1] = rgb.g;
                    _draft.AppearanceColors[part * 3 + 2] = rgb.b;
                    swatch.color = color;
                    _preview.Refresh(_draft);
                    _message.text = "";
                });
            }
            var difficulty = Button(_page, "角色难度 · " + PlayerModes[_draft.Difficulty], 170, -185, 390, () => { });
            difficulty.onClick.AddListener(() =>
            {
                _draft.Difficulty = (byte)((_draft.Difficulty + 1) % 4);
                difficulty.GetComponentInChildren<Text>().text = "角色难度 · " + PlayerModes[_draft.Difficulty];
                _message.text = new[] { "死亡掉落钱币", "死亡掉落物品", "死亡后角色无法继续使用", "只能进入旅行世界" }[_draft.Difficulty];
            });
            Button(_page, "返回", -200, -278, 300, ShowPlayers);
            Button(_page, "创建", 200, -278, 300, () => Run(() =>
            {
                _draft.Name = _name.text;
                _library.CreatePlayer(_draft);
                ShowPlayers();
            }));

            void ChangeHair(int direction)
            {
                int index = (Array.IndexOf(hairs, _draft.Hair) + direction + hairs.Length) % hairs.Length;
                _draft.Hair = hairs[index];
                _preview.Refresh(_draft);
            }
        }
    }
}
