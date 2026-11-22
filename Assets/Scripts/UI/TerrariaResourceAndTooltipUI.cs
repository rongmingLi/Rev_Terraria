using System;
using System.Text;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.Player;
using UnityEngine;
using UnityEngine.UI;

namespace TerrariaMod.UI
{
    /// <summary>
    /// Vanilla-aligned top-right Heart / Mana Star / Breath Bubble resource bars,
    /// Mouse-carried item cursor icon (DrawInterface_38_MouseCarriedObject),
    /// and Mouse-over Item Tooltip card (DrawInterface_33_MouseText).
    /// </summary>
    public class TerrariaResourceAndTooltipUI : MonoBehaviour
    {
        private const int MaxHearts = 20;
        private const int MaxManaStars = 20;
        private const int MaxBubbles = 10;

        public int ActiveHeartRows { get; private set; } = 1;
        public int ActiveManaColumns { get; private set; } = 1;

        private GameBootstrap _bootstrap;
        private PlayerController2D _player;
        private GameContentCatalog _catalog;

        private Sprite _heartSprite;
        private Sprite _goldHeartSprite;
        private Sprite _manaSprite;
        private Sprite _bubbleSprite;

        private readonly Image[] _heartImgs = new Image[MaxHearts];
        private readonly Image[] _manaImgs = new Image[MaxManaStars];
        private readonly Image[] _bubbleImgs = new Image[MaxBubbles];
        private GameObject _bubbleRoot;
        private Text _lifeHeaderText;
        private Text _manaHeaderText;

        private GameObject _tooltipPanel;
        private RectTransform _tooltipRt;
        private Text _tooltipTitle;
        private Text _tooltipBody;

        private GameObject _carriedRoot;
        private RectTransform _carriedRt;
        private Image _carriedIcon;
        private Text _carriedCount;
        private Vector2? _virtualCursorOverride;

        public void SetVirtualCursorScreenPosition(Vector2? screenPos)
        {
            _virtualCursorOverride = screenPos;
        }

        private Vector2 GetEffectiveCursorScreenPos()
        {
            if (_virtualCursorOverride.HasValue)
                return _virtualCursorOverride.Value;
            return TerrariaInput.MousePosition;
        }

        private readonly StringBuilder _sb = new StringBuilder(256);

        public static Sprite LoadSpriteAsset(GameContentCatalog catalog, string key, string editorAssetPath)
        {
#if UNITY_EDITOR
            var sp = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(editorAssetPath);
            if (sp != null) return sp;
#endif
            Texture2D tex = LoadTextureAsset(catalog, key, editorAssetPath);
            if (tex == null) return null;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 16f);
        }

        public static Sprite LoadSlicedSpriteAsset(GameContentCatalog catalog, string key, string editorAssetPath, Vector4 border)
        {
            Texture2D tex = LoadTextureAsset(catalog, key, editorAssetPath);
            if (tex == null) return null;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        }

        public static Sprite LoadSubSpriteAsset(GameContentCatalog catalog, string key, string editorAssetPath, int x, int yFromTop, int w, int h)
        {
            Texture2D tex = LoadTextureAsset(catalog, key, editorAssetPath);
            if (tex == null) return null;
            int y = Mathf.Clamp(tex.height - (yFromTop + h), 0, Mathf.Max(0, tex.height - h));
            return Sprite.Create(tex, new Rect(x, y, w, h), new Vector2(0.5f, 0.5f), 16f);
        }

        private static Texture2D LoadTextureAsset(GameContentCatalog catalog, string key, string editorAssetPath)
        {
            Texture2D tex = catalog != null ? catalog.GetPlayerTexture(key) : null;
#if UNITY_EDITOR
            if (tex == null)
                tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(editorAssetPath);
#endif
            return tex;
        }

        public void Initialize(GameBootstrap bootstrap, PlayerController2D player, GameContentCatalog catalog, Transform canvasRoot, Color panelBg, Font font)
        {
            _bootstrap = bootstrap;
            _player = player;
            _catalog = catalog;

            _heartSprite = LoadSpriteAsset(_catalog, "Heart", "Assets/Sprites/UI/Heart.png");
            _goldHeartSprite = LoadSpriteAsset(_catalog, "Heart2", "Assets/Sprites/UI/Heart2.png");
            _manaSprite = LoadSpriteAsset(_catalog, "Mana", "Assets/Sprites/UI/Mana.png");
            _bubbleSprite = LoadSpriteAsset(_catalog, "Bubble", "Assets/Sprites/Standalone/Bubble.png");

            var oldRes = canvasRoot.Find("ResourceBarsRoot");
            if (oldRes != null) Destroy(oldRes.gameObject);
            var oldTip = canvasRoot.Find("ItemTooltipPanel");
            if (oldTip != null) Destroy(oldTip.gameObject);
            var oldCar = canvasRoot.Find("MouseCarriedItem");
            if (oldCar != null) Destroy(oldCar.gameObject);

            BuildResourceBars(canvasRoot, font);
            BuildTooltipCard(canvasRoot, panelBg, font);
            BuildCarriedCursorWidget(canvasRoot, font);
        }

        private void Update()
        {
            UpdateResourceBars();
            UpdateTooltipPosition();
            UpdateCarriedPosition();
        }

        public void SetMouseCarriedItem(Sprite icon, int stack)
        {
            if (_carriedRoot == null) return;
            bool show = icon != null && stack > 0;
            if (_carriedRoot.activeSelf != show)
                _carriedRoot.SetActive(show);
            if (show)
            {
                _carriedIcon.sprite = icon;
                _carriedCount.text = stack > 1 ? stack.ToString() : string.Empty;
                UpdateCarriedPosition();
            }
        }

        public void ShowItemTooltip(ItemDefinition def, int stack, bool favorited = false, byte prefix = 0)
        {
            if (def == null || _tooltipPanel == null)
            {
                HideTooltip();
                return;
            }

            string title = PrefixUtility.FormatItemName(def, prefix);
            if (stack > 1) title = $"{title} ({stack})";
            if (favorited) title = $"★ {title}";
            _tooltipTitle.text = title;
            _tooltipTitle.color = GetRarityColor(def.rare);

            _sb.Length = 0;
            if (favorited) _sb.Append("已标记为收藏（免疫快捷存入与整理）\n");
            int effDmg = PrefixUtility.GetEffectiveDamage(def, prefix);
            float effKb = PrefixUtility.GetEffectiveKnockBack(def, prefix);
            if (effDmg > 0) _sb.Append($"伤害：{effDmg}  ");
            if (effDmg > 0) _sb.Append($"暴击：{PrefixUtility.GetEffectiveCrit(def, prefix)}%  ");
            if (effKb > 0f) _sb.Append($"击退：{effKb:0.#}  ");
            if (def.mana > 0) _sb.Append($"魔力：{PrefixUtility.GetEffectiveMana(def, prefix)}  ");
            if (def.pick > 0) _sb.Append($"镐力：{def.pick}%  ");
            if (def.axe > 0) _sb.Append($"斧力：{def.axe * 5}%  ");
            if (def.hammer > 0) _sb.Append($"锤力：{def.hammer}%  ");
            if (def.defense > 0) _sb.Append($"防御：{def.defense}  ");
            if (def.healLife > 0) _sb.Append($"恢复生命：+{def.healLife}  ");
            if (def.healMana > 0) _sb.Append($"恢复魔力：+{def.healMana}  ");
            if (def.accessory) _sb.Append("可装备饰品（右键穿戴）  ");
            if (def.material) _sb.Append("材料  ");

            if (!string.IsNullOrEmpty(def.tooltipZh))
            {
                string resolvedTip = ExpandTooltipPlaceholders(def.tooltipZh);
                if (!string.IsNullOrEmpty(resolvedTip))
                {
                    if (_sb.Length > 0 && _sb[_sb.Length - 1] != '\n') _sb.Append('\n');
                    _sb.Append(resolvedTip);
                }
            }

            PrefixUtility.AppendPrefixTooltipLines(_sb, prefix);

            if ((def.headSlot >= 0 || def.bodySlot >= 0 || def.legSlot >= 0) && _player != null && _player.ActiveArmorSet.HasActiveSet)
            {
                if (_sb.Length > 0 && _sb[_sb.Length - 1] != '\n') _sb.Append('\n');
                _sb.Append($"<color=#7DD3FC>套装奖励：{_player.ActiveArmorSet.DescriptionZh}</color>");
            }

            if (def.value > 0)
            {
                if (_sb.Length > 0 && _sb[_sb.Length - 1] != '\n') _sb.Append('\n');
                _sb.Append($"售价：{InventoryModel.FormatCoins(Mathf.Max(1, def.value / 5))}");
            }

            _tooltipBody.supportRichText = true;
            _tooltipBody.text = _sb.ToString().TrimEnd();
            _tooltipPanel.SetActive(true);
            UpdateTooltipPosition();
        }

        public void ShowBuffTooltip(int buffType, float remainingSeconds)
        {
            if (buffType <= 0 || _tooltipPanel == null)
            {
                HideTooltip();
                return;
            }

            var def = GameDataRegistry.IsInitialized ? GameDataRegistry.Buffs.GetById(buffType) : null;
            string name = def != null && !string.IsNullOrEmpty(def.nameZh)
                ? def.nameZh
                : (def != null && !string.IsNullOrEmpty(def.nameEn) ? def.nameEn : $"状态 #{buffType}");
            string desc = def != null && !string.IsNullOrEmpty(def.descriptionZh)
                ? def.descriptionZh
                : (def != null ? def.descriptionEn : string.Empty);

            bool isDebuff = PlayerController2D.IsDebuff(buffType);
            _tooltipTitle.text = name;
            _tooltipTitle.color = isDebuff ? new Color(1f, 0.48f, 0.48f, 1f) : new Color(0.68f, 0.88f, 1f, 1f);

            _sb.Length = 0;
            if (!string.IsNullOrEmpty(desc))
                _sb.Append(desc);

            if (!PlayerController2D.IsBuffNoTimeDisplay(buffType) && remainingSeconds > 0f)
            {
                int ceilSec = Mathf.CeilToInt(remainingSeconds);
                string tStr = ceilSec >= 60 ? $"{ceilSec / 60} 分 {ceilSec % 60} 秒" : $"{ceilSec} 秒";
                if (_sb.Length > 0) _sb.Append('\n');
                _sb.Append($"剩余时间：{tStr}");
            }
            if (!isDebuff && buffType != TerrariaMod.ID.BuffID.Campfire)
            {
                if (_sb.Length > 0) _sb.Append('\n');
                _sb.Append("<color=#94A3B8>右键点击图标可取消</color>");
            }

            _tooltipBody.supportRichText = true;
            _tooltipBody.text = _sb.ToString().TrimEnd();
            _tooltipPanel.SetActive(true);
            UpdateTooltipPosition();
        }

        public void HideTooltip()
        {
            if (_tooltipPanel != null && _tooltipPanel.activeSelf)
                _tooltipPanel.SetActive(false);
        }

        private void UpdateResourceBars()
        {
            if (_bootstrap == null) return;
            var save = _bootstrap.ActivePlayerSave;
            int hp = save != null ? save.StatLife : 100;
            int maxHp = save != null ? Mathf.Max(20, save.StatLifeMax) : 100;
            int mana = save != null ? save.StatMana : 20;
            int maxMana = _player != null ? Mathf.Max(20, _player.GetEffectiveMaxMana()) : (save != null ? Mathf.Max(20, save.StatManaMax) : 20);

            if (_lifeHeaderText != null)
                _lifeHeaderText.text = $"生命: {hp}/{maxHp}";
            if (_manaHeaderText != null)
                _manaHeaderText.text = "魔力";

            float pulse = 1f + Mathf.Sin(Time.time * 5.5f) * 0.08f;
            int activeHearts = Mathf.Clamp(Mathf.CeilToInt(Mathf.Min(maxHp, 400) / 20f), 1, MaxHearts);
            ActiveHeartRows = activeHearts > 10 ? 2 : 1;
            int goldHearts = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(0, maxHp - 400) / 5f), 0, MaxHearts);
            int lastFullOrPartialHeart = Mathf.Clamp((hp - 1) / 20, 0, activeHearts - 1);

            for (int i = 0; i < MaxHearts; i++)
            {
                var img = _heartImgs[i];
                if (img == null) continue;
                bool visible = i < activeHearts && _heartSprite != null;
                img.enabled = visible;
                if (!visible) continue;

                bool isGold = i < goldHearts && _goldHeartSprite != null;
                img.sprite = isGold ? _goldHeartSprite : _heartSprite;
                int heartStart = i * 20;
                float fill = Mathf.Clamp01((hp - heartStart) / 20f);
                float sc = Mathf.Lerp(0.35f, 1f, fill);
                if (i == lastFullOrPartialHeart && hp > 0) sc *= pulse;
                img.rectTransform.localScale = new Vector3(sc, sc, 1f);
                img.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.22f, 1f, fill));
            }

            int activeStars = Mathf.Clamp(Mathf.CeilToInt(maxMana / 20f), 1, MaxManaStars);
            ActiveManaColumns = activeStars > 10 ? 2 : 1;
            int lastStar = Mathf.Clamp((mana - 1) / 20, 0, activeStars - 1);
            for (int i = 0; i < MaxManaStars; i++)
            {
                var img = _manaImgs[i];
                if (img == null) continue;
                bool visible = i < activeStars && _manaSprite != null;
                img.enabled = visible;
                if (!visible) continue;

                img.sprite = _manaSprite;
                int starStart = i * 20;
                float fill = Mathf.Clamp01((mana - starStart) / 20f);
                float sc = Mathf.Lerp(0.35f, 1f, fill);
                if (i == lastStar && mana > 0) sc *= pulse;
                img.rectTransform.localScale = new Vector3(sc, sc, 1f);
                img.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.22f, 1f, fill));
            }

            if (_bubbleRoot != null && _player != null)
            {
                bool showBreath = _player.Breath < PlayerController2D.BreathMax;
                if (_bubbleRoot.activeSelf != showBreath)
                    _bubbleRoot.SetActive(showBreath);
                if (showBreath)
                {
                    float perBubble = PlayerController2D.BreathMax / (float)MaxBubbles;
                    for (int i = 0; i < MaxBubbles; i++)
                    {
                        float fill = Mathf.Clamp01((_player.Breath - i * perBubble) / perBubble);
                        float bScale = Mathf.Lerp(0.4f, 1f, fill);
                        _bubbleImgs[i].rectTransform.localScale = new Vector3(bScale, bScale, 1f);
                        _bubbleImgs[i].color = new Color(1f, 1f, 1f, Mathf.Lerp(0.15f, 0.96f, fill));
                    }
                }
            }
        }

        private void UpdateTooltipPosition()
        {
            if (_tooltipPanel == null || !_tooltipPanel.activeSelf || _tooltipRt == null) return;
            Vector2 m = GetEffectiveCursorScreenPos();
            float x = Mathf.Clamp(m.x + 18f, 16f, Mathf.Max(16f, Screen.width - 280f));
            float y = Mathf.Clamp(m.y - 18f, 120f, Mathf.Max(120f, Screen.height - 24f));
            _tooltipRt.position = new Vector3(x, y, 0f);
        }

        private void UpdateCarriedPosition()
        {
            if (_carriedRoot == null || !_carriedRoot.activeSelf || _carriedRt == null) return;
            Vector2 m = GetEffectiveCursorScreenPos();
            _carriedRt.position = new Vector3(m.x + 14f, m.y - 14f, 0f);
        }

        private void BuildResourceBars(Transform canvasRoot, Font font)
        {
            // Vanilla Top-Right corner: Life/Mana text labels + 2x10 Hearts + right-most vertical Mana Star column
            var root = new GameObject("ResourceBarsRoot", typeof(RectTransform));
            root.transform.SetParent(canvasRoot, false);
            var rRt = root.GetComponent<RectTransform>();
            rRt.anchorMin = new Vector2(1f, 1f);
            rRt.anchorMax = new Vector2(1f, 1f);
            rRt.pivot = new Vector2(1f, 1f);
            rRt.anchoredPosition = new Vector2(-12f, -8f);
            rRt.sizeDelta = new Vector2(288f, 96f);

            var lifeLblGo = new GameObject("LifeHeaderText", typeof(RectTransform), typeof(Text), typeof(Outline));
            lifeLblGo.transform.SetParent(root.transform, false);
            var lRt = lifeLblGo.GetComponent<RectTransform>();
            lRt.anchorMin = new Vector2(1f, 1f);
            lRt.anchorMax = new Vector2(1f, 1f);
            lRt.pivot = new Vector2(1f, 1f);
            lRt.anchoredPosition = new Vector2(-56f, 0f);
            lRt.sizeDelta = new Vector2(238f, 18f);
            _lifeHeaderText = lifeLblGo.GetComponent<Text>();
            _lifeHeaderText.font = font;
            _lifeHeaderText.fontSize = 12;
            _lifeHeaderText.color = new Color(0.95f, 0.96f, 0.98f, 0.95f);
            _lifeHeaderText.alignment = TextAnchor.MiddleCenter;
            _lifeHeaderText.raycastTarget = false;
            lifeLblGo.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);

            var manaLblGo = new GameObject("ManaHeaderText", typeof(RectTransform), typeof(Text), typeof(Outline));
            manaLblGo.transform.SetParent(root.transform, false);
            var mRt = manaLblGo.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(1f, 1f);
            mRt.anchorMax = new Vector2(1f, 1f);
            mRt.pivot = new Vector2(0.5f, 1f);
            mRt.anchoredPosition = new Vector2(-12f, 0f);
            mRt.sizeDelta = new Vector2(40f, 18f);
            _manaHeaderText = manaLblGo.GetComponent<Text>();
            _manaHeaderText.font = font;
            _manaHeaderText.fontSize = 11;
            _manaHeaderText.color = new Color(0.95f, 0.96f, 0.98f, 0.95f);
            _manaHeaderText.alignment = TextAnchor.MiddleCenter;
            _manaHeaderText.raycastTarget = false;
            manaLblGo.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);

            for (int i = 0; i < MaxHearts; i++)
            {
                int row = i / 10;
                int col = i % 10;
                var go = new GameObject($"Heart_{i}", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(root.transform, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(1f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(-64f - (9 - col) * 24f, -26f - row * 24f);
                rt.sizeDelta = new Vector2(22f, 22f);
                var img = go.GetComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;
                _heartImgs[i] = img;
            }

            for (int i = 0; i < MaxManaStars; i++)
            {
                int mCol = i / 10;
                int mRow = i % 10;
                var go = new GameObject($"Mana_{i}", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(root.transform, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(1f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(-12f - mCol * 22f, -26f - mRow * 24f);
                rt.sizeDelta = new Vector2(22f, 24f);
                var img = go.GetComponent<Image>();
                img.sprite = _manaSprite;
                img.preserveAspect = true;
                img.raycastTarget = false;
                _manaImgs[i] = img;
            }

            _bubbleRoot = new GameObject("BreathBubbles", typeof(RectTransform));
            _bubbleRoot.transform.SetParent(root.transform, false);
            var bRt = _bubbleRoot.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(1f, 1f);
            bRt.anchorMax = new Vector2(1f, 1f);
            bRt.pivot = new Vector2(1f, 1f);
            bRt.anchoredPosition = new Vector2(-296f, -18f);
            bRt.sizeDelta = new Vector2(228f, 22f);
            for (int i = 0; i < MaxBubbles; i++)
            {
                var go = new GameObject($"Bubble_{i}", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(_bubbleRoot.transform, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(1f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(-12f - (9 - i) * 22f, -11f);
                rt.sizeDelta = new Vector2(20f, 20f);
                var img = go.GetComponent<Image>();
                img.sprite = _bubbleSprite != null ? _bubbleSprite : _manaSprite;
                img.preserveAspect = true;
                img.raycastTarget = false;
                _bubbleImgs[i] = img;
            }
            _bubbleRoot.SetActive(false);
        }

        private void BuildTooltipCard(Transform canvasRoot, Color panelBg, Font font)
        {
            _tooltipPanel = new GameObject("ItemTooltipPanel", typeof(RectTransform), typeof(Image));
            _tooltipPanel.transform.SetParent(canvasRoot, false);
            _tooltipRt = _tooltipPanel.GetComponent<RectTransform>();
            _tooltipRt.anchorMin = new Vector2(0f, 0f);
            _tooltipRt.anchorMax = new Vector2(0f, 0f);
            _tooltipRt.pivot = new Vector2(0f, 1f);
            _tooltipRt.sizeDelta = new Vector2(272f, 112f);
            var bg = _tooltipPanel.GetComponent<Image>();
            var panelSp = LoadSlicedSpriteAsset(_catalog, "Chat_Back", "Assets/Sprites/UI/Chat_Back.png", new Vector4(8f, 8f, 8f, 8f));
            if (panelSp != null)
            {
                bg.sprite = panelSp;
                bg.type = Image.Type.Sliced;
                bg.color = new Color(0.75f, 0.80f, 0.94f, 0.96f);
            }
            else
            {
                bg.color = panelBg;
            }
            bg.raycastTarget = false;

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text));
            titleGo.transform.SetParent(_tooltipPanel.transform, false);
            var tRt = titleGo.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0f, 1f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.pivot = new Vector2(0f, 1f);
            tRt.anchoredPosition = new Vector2(10f, -8f);
            tRt.sizeDelta = new Vector2(-20f, 22f);
            _tooltipTitle = titleGo.GetComponent<Text>();
            _tooltipTitle.font = font;
            _tooltipTitle.fontSize = 14;
            _tooltipTitle.fontStyle = FontStyle.Bold;
            _tooltipTitle.raycastTarget = false;

            var bodyGo = new GameObject("Body", typeof(RectTransform), typeof(Text));
            bodyGo.transform.SetParent(_tooltipPanel.transform, false);
            var bRt = bodyGo.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0f, 0f);
            bRt.anchorMax = new Vector2(1f, 1f);
            bRt.offsetMin = new Vector2(10f, 8f);
            bRt.offsetMax = new Vector2(-10f, -32f);
            _tooltipBody = bodyGo.GetComponent<Text>();
            _tooltipBody.font = font;
            _tooltipBody.fontSize = 11;
            _tooltipBody.color = new Color(0.86f, 0.90f, 0.96f, 1f);
            _tooltipBody.raycastTarget = false;

            _tooltipPanel.SetActive(false);
        }

        private void BuildCarriedCursorWidget(Transform canvasRoot, Font font)
        {
            _carriedRoot = new GameObject("MouseCarriedItem", typeof(RectTransform));
            _carriedRoot.transform.SetParent(canvasRoot, false);
            _carriedRt = _carriedRoot.GetComponent<RectTransform>();
            _carriedRt.anchorMin = Vector2.zero;
            _carriedRt.anchorMax = Vector2.zero;
            _carriedRt.pivot = new Vector2(0.5f, 0.5f);
            _carriedRt.sizeDelta = new Vector2(38f, 38f);

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(_carriedRoot.transform, false);
            var iRt = iconGo.GetComponent<RectTransform>();
            iRt.anchorMin = Vector2.zero;
            iRt.anchorMax = Vector2.one;
            iRt.offsetMin = Vector2.zero;
            iRt.offsetMax = Vector2.zero;
            _carriedIcon = iconGo.GetComponent<Image>();
            _carriedIcon.preserveAspect = true;
            _carriedIcon.raycastTarget = false;

            var cntGo = new GameObject("Count", typeof(RectTransform), typeof(Text));
            cntGo.transform.SetParent(_carriedRoot.transform, false);
            var cRt = cntGo.GetComponent<RectTransform>();
            cRt.anchorMin = Vector2.zero;
            cRt.anchorMax = Vector2.one;
            cRt.offsetMin = new Vector2(-6f, -4f);
            cRt.offsetMax = new Vector2(4f, 4f);
            _carriedCount = cntGo.GetComponent<Text>();
            _carriedCount.font = font;
            _carriedCount.fontSize = 12;
            _carriedCount.fontStyle = FontStyle.Bold;
            _carriedCount.color = Color.white;
            _carriedCount.alignment = TextAnchor.LowerRight;
            _carriedCount.raycastTarget = false;

            _carriedRoot.SetActive(false);
        }

        private static string ExpandTooltipPlaceholders(string raw)
        {
            if (string.IsNullOrEmpty(raw) || !raw.Contains("{$"))
                return raw;

            string s = raw
                .Replace("{$CommonItemTooltip.Platform}", "可从下方穿过，按住下方向键可下落穿透")
                .Replace("{$CommonItemTooltip.Hook}", "射出抓钩勾住物块移动")
                .Replace("{$CommonItemTooltip.PersonalStorage}", "个人专属跨地图储物空间")
                .Replace("{$CommonItemTooltip.Bed}", "可用于设置重生点并躺下加速时间")
                .Replace("{$CommonItemTooltip.BannerBonus}", "附近玩家对该敌怪伤害提高、所受伤害降低")
                .Replace("{$CommonItemTooltip.BannerBonusReduced}", "略微提升对该敌怪的攻防效果")
                .Replace("{$CommonItemTooltip.FlightAndSlowfall}", "允许飞行和缓慢降落")
                .Replace("{$CommonItemTooltip.RightClickToOpen}", "在背包中右键打开")
                .Replace("{$CommonItemTooltip.MinorStats}", "略微提升所有属性")
                .Replace("{$CommonItemTooltip.MediumStats}", "中等提升所有属性")
                .Replace("{$CommonItemTooltip.MajorStats}", "大幅提升所有属性")
                .Replace("{$CommonItemTooltip.TipsyStats}", "提高近战能力但略微降低防御")
                .Replace("{$CommonItemTooltip.PlaceableOnXmasTree}", "可装饰在圣诞树上")
                .Replace("{$CommonItemTooltip.Kite}", "可在有风的天气放飞风筝")
                .Replace("{$CommonItemTooltip.String}", "增加悠悠球的攻击距离")
                .Replace("{$CommonItemTooltip.Whips}", "鞭类武器（可标记敌怪并指挥召唤物集中攻击）")
                .Replace("{$CommonItemTooltip.CanBeExtractinated}", "可放入提炼机提炼")
                .Replace("{$CommonItemTooltip.LuminiteVariant}", "夜明材质变体")
                .Replace("{$CommonItemTooltip.GolfBall}", "高尔夫球，可用球杆击打")
                .Replace("{$CommonItemTooltip.GolfIron}", "中距离铁杆")
                .Replace("{$CommonItemTooltip.GolfPutter}", "果岭推杆")
                .Replace("{$CommonItemTooltip.GolfWedge}", "高抛挖起杆")
                .Replace("{$CommonItemTooltip.GolfDriver}", "远距离木杆")
                .Replace("{$CommonItemTooltip.PlacementStyle}", "放置后可展示多种外观样式")
                .Replace("{$CommonItemTooltip.Fountain}", "激活后改变附近的水体颜色")
                .Replace("{$CommonItemTooltip.Sentry}", "可召唤哨兵炮台")
                .Replace("{$CommonItemTooltip.TeleportationPylon}", "有两名及以上城镇NPC且处于对应生态时可用于晶塔传送")
                .Replace("{$CommonItemTooltip.SpecialCrafting}", "需要特殊制作站或条件进行合成")
                .Replace("{$CommonItemTooltip.UseableWhenPlaced}", "放置后可交互使用")
                .Replace("{$CommonItemTooltip.PreventFallDamage}", "免疫坠落伤害")
                .Replace("{$CommonItemTooltip.Counterweight}", "悠悠球命中后放出额外配重球")
                .Replace("{$CommonItemTooltip.SuffocateBlock}", "砂砾物块：失去支撑会下落，埋住会窒息")
                .Replace("{$CommonItemTooltip.Sticky}", "具有黏性，可附着在物块表面")
                .Replace("{$CommonItemTooltip.LogicGate}", "电路逻辑门")
                .Replace("{$CommonItemTooltip.PressDownToHover}", "空中按住下方向键与跳跃键可水平悬停")
                .Replace("{$CommonItemTooltip.BurningBlock}", "踩在上方会受到灼烧伤害")
                .Replace("{$CommonItemTooltip.ContactDamageBlock}", "接触会造成尖刺伤害")
                .Replace("{$CommonItemTooltip.WorksWhenWet}", "浸水时仍可正常使用")
                .Replace("{$CommonItemTooltip.EtherianManaCost10}", "消耗 10 点埃特尼亚魔力")
                .Replace("{$CommonItemTooltip.RollerSkate}", "可骑乘矿车或滑行移动")
                .Replace("{$CommonItemTooltip.WireTrigger}", "可通过电线脉冲激活")
                .Replace("{$CommonItemTooltip.PressUpToBooster}", "按住上方向键提升推进速度")
                .Replace("{$CommonItemTooltip.GoodFortune}", "带来幸运加成")
                .Replace("{$CommonItemTooltip.LavaFishing}", "可在岩浆中进行钓鱼")
                .Replace("{$CommonItemTooltip.DevItem}", "开发者专属外观物品")
                .Replace("{$CommonItemTooltip.TerrariaEnthusiasts}", "泰拉瑞亚创意工坊/社区致敬物品")
                .Replace("{$NPCName.None}", "城镇居民");

            int safety = 0;
            while (s.Contains("{$") && safety++ < 12)
            {
                int start = s.IndexOf("{$", StringComparison.Ordinal);
                int end = s.IndexOf('}', start + 2);
                if (end < 0) break;
                string key = s.Substring(start + 2, end - start - 2);
                string replacement = key.StartsWith("PaintingArtist.", StringComparison.Ordinal)
                    ? $"画作作者：{key.Substring("PaintingArtist.".Length)}"
                    : string.Empty;
                s = s.Substring(0, start) + replacement + s.Substring(end + 1);
            }
            return s.Trim();
        }

        private static Color GetRarityColor(int rare)
        {
            switch (rare)
            {
                case -1: return new Color(0.58f, 0.58f, 0.62f, 1f);
                case 1: return new Color(0.58f, 0.68f, 1f, 1f);
                case 2: return new Color(0.55f, 0.96f, 0.58f, 1f);
                case 3: return new Color(1f, 0.72f, 0.45f, 1f);
                case 4: return new Color(1f, 0.52f, 0.52f, 1f);
                case 5: return new Color(1f, 0.55f, 0.92f, 1f);
                case 6: return new Color(0.78f, 0.56f, 1f, 1f);
                default: return Color.white;
            }
        }
    }
}
