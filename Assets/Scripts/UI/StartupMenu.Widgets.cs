using System;
using UnityEngine;
using UnityEngine.UI;

namespace TerrariaMod.UI
{
    public partial class StartupMenu
    {
        private RectTransform Rect(string name, Transform parent, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private Text Label(Transform parent, string value, float x, float y, float width, float height, int size, Color color)
        {
            var text = Rect("Label", parent, x, y, width, height).gameObject.AddComponent<Text>();
            text.text = value;
            text.font = _font;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            return text;
        }

        private UnityEngine.UI.Button Button(Transform parent, string value, float x, float y, float width, Action action)
        {
            var rect = Rect("Button", parent, x, y, width, 48);
            var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = Color.white;
            var button = rect.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = new Color(0.22f, 0.31f, 0.56f);
            colors.highlightedColor = new Color(0.34f, 0.43f, 0.70f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color(0.48f, 0.43f, 0.25f);
            button.colors = colors;
            Label(rect, value, 0, 0, width - 16, 44, 21, Color.white);
            button.onClick.AddListener(() => action());
            return button;
        }

        private InputField Field(Transform parent, string caption, string value, float y, float x = 110, float width = 510)
        {
            Label(parent, caption, x - width / 2 - 110, y, 210, 40, 19, Color.white);
            var rect = Rect("Input", parent, x, y, width, 44);
            var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = new Color(0.07f, 0.11f, 0.24f);
            var field = rect.gameObject.AddComponent<InputField>();
            var text = Label(rect, "", 0, 0, width - 22, 40, 21, Color.white);
            text.alignment = TextAnchor.MiddleLeft;
            field.textComponent = text;
            field.targetGraphic = image;
            field.characterLimit = 80;
            field.text = value;
            return field;
        }

        private void Choice(Transform parent, string caption, string[] values, int selected, float y, Action<int> change,
            float labelX = -325, float labelWidth = 140, float buttonX = 100, float buttonWidth = 550)
        {
            var lbl = Label(parent, caption, labelX, y, labelWidth, 42, 20, Color.white);
            lbl.alignment = TextAnchor.MiddleRight;
            int index = Math.Clamp(selected, 0, values.Length - 1);
            var button = Button(parent, values[index] + "  ›", buttonX, y, buttonWidth, () => { });
            var label = button.GetComponentInChildren<Text>();
            button.onClick.AddListener(() =>
            {
                index = (index + 1) % values.Length;
                label.text = values[index] + "  ›";
                change(index);
            });
        }

        private UnityEngine.UI.Image Box(Transform parent, string name, float x, float y, float width, float height, Color bg, Color border)
        {
            var outer = Rect(name, parent, x, y, width, height).gameObject.AddComponent<UnityEngine.UI.Image>();
            outer.color = border;
            var inner = Rect("Inner", outer.transform, 0, 0, width - 4, height - 4).gameObject.AddComponent<UnityEngine.UI.Image>();
            inner.color = bg;
            inner.raycastTarget = false;
            return outer;
        }

        private UnityEngine.UI.Button SmallButton(Transform parent, string value, float x, float y, float width, float height,
            Color bg, Color border, Action action, int fontSize = 15, Color? textColor = null)
        {
            var outer = Box(parent, "Btn_" + value, x, y, width, height, bg, border);
            var button = outer.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = outer;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.18f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f);
            button.colors = colors;
            Label(outer.transform, value, 0, 0, width - 8, height - 4, fontSize, textColor ?? Color.white);
            button.onClick.AddListener(() => action());
            return button;
        }

        private void TabButton(Transform parent, string value, bool active, float x, float y, float width, Action action)
        {
            Color bg = active ? new Color(0.24f, 0.34f, 0.62f) : new Color(0.13f, 0.19f, 0.38f);
            Color border = active ? new Color(0.95f, 0.80f, 0.35f) : new Color(0.08f, 0.12f, 0.24f);
            SmallButton(parent, value, x, y, width, 38, bg, border, action, 17, active ? Accent : new Color(0.82f, 0.86f, 0.96f));
        }

        private void OnDestroy()
        {
            if (_preview != null) Destroy(_preview.gameObject);
            if (_font != null) Destroy(_font);
        }
    }
}
