using System.Text;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.Player;
using UnityEngine;
using UnityEngine.UI;

namespace TerrariaMod.UI
{
    public partial class GameHUD
    {
        private static readonly Color SlateCard = new Color(0.11f, 0.15f, 0.22f, 0.96f);
        private static readonly Color SlateDivider = new Color(0.24f, 0.31f, 0.42f, 0.85f);
        private static readonly Color PositiveGreen = new Color(0.50f, 0.94f, 0.53f, 1f);
        private static readonly Color WarningRed = new Color(0.96f, 0.49f, 0.49f, 1f);

        private GameObject _reforgePanel;
        private Image _reforgeSlotBg;
        private Image _reforgeSlotIcon;
        private Text _reforgeTitleText;
        private Text _reforgeItemTitleText;
        private Text _reforgeStatsText;
        private Text _reforgeCostText;
        private Text _reforgeCoinsText;
        private Button _reforgeActionBtn;
        private InventorySlot _reforgeSlot;

        private void BuildReforgePanel(Transform canvasRoot)
        {
            _reforgePanel = CreatePanel("GoblinReforgePanel", canvasRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 32f), new Vector2(448f, 288f), SlateDark);

            _reforgeTitleText = CreateText("ReforgeTitle", _reforgePanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -12f), new Vector2(280f, 24f), 15, AmberSelect, TextAnchor.MiddleLeft);
            _reforgeTitleText.fontStyle = FontStyle.Bold;
            _reforgeTitleText.text = "哥布林重铸工坊";

            _reforgeCoinsText = CreateText("ReforgeCoins", _reforgePanel.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -12f), new Vector2(180f, 24f), 12, TextPrimary, TextAnchor.MiddleRight);

            // Functional Unit 1: Left Reforge Slot Card (8px grid)
            var slotCard = CreatePanel("ReforgeSlotCard", _reforgePanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -48f), new Vector2(96f, 168f), SlateCard);
            var slotLbl = CreateText("SlotHint", slotCard.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -12f), new Vector2(-16f, 20f), 11, TextMuted, TextAnchor.MiddleCenter);
            slotLbl.text = "重铸槽位";

            var slotGo = CreatePanel("ReforgeSlot", slotCard.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(56f, 56f), SlateSlot);
            _reforgeSlotBg = slotGo.GetComponent<Image>();
            if (_spBackDefault != null) { _reforgeSlotBg.sprite = _spBackDefault; _reforgeSlotBg.type = Image.Type.Simple; _reforgeSlotBg.color = Color.white; }

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(slotGo.transform, false);
            var iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0.14f, 0.14f);
            iconRt.anchorMax = new Vector2(0.86f, 0.86f);
            iconRt.offsetMin = Vector2.zero;
            iconRt.offsetMax = Vector2.zero;
            _reforgeSlotIcon = iconGo.GetComponent<Image>();
            _reforgeSlotIcon.preserveAspect = true;
            _reforgeSlotIcon.raycastTarget = false;
            _reforgeSlotIcon.enabled = false;

            var slotBtn = slotGo.AddComponent<Button>();
            slotBtn.targetGraphic = _reforgeSlotBg;
            slotBtn.onClick.AddListener(OnReforgeSlotClicked);

            BindTooltipEvents(slotGo, () =>
            {
                if (_reforgeSlot.IsEmpty || _inventory == null) return null;
                var def = _inventory.GetItemDef(_reforgeSlot.itemId);
                return def != null ? (def, _reforgeSlot.stack, _reforgeSlot.favorited) : null;
            });

            var putTip = CreateText("PutHint", slotCard.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(8f, 12f), new Vector2(-16f, 44f), 10, TextMuted, TextAnchor.MiddleCenter);
            putTip.horizontalOverflow = HorizontalWrapMode.Wrap;
            putTip.text = "点击放入手持\n或鼠标抓取物品";

            // Functional Unit 2: Right Stats Preview Card
            var infoCard = CreatePanel("ReforgeInfoCard", _reforgePanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(120f, -48f), new Vector2(312f, 168f), SlateCard);
            _reforgeItemTitleText = CreateText("ReforgeItemTitle", infoCard.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -12f), new Vector2(-24f, 24f), 14, TextPrimary, TextAnchor.MiddleLeft);
            _reforgeItemTitleText.fontStyle = FontStyle.Bold;

            var div = CreatePanel("Divider", infoCard.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -40f), new Vector2(-24f, 2f), SlateDivider);
            div.GetComponent<Image>().raycastTarget = false;

            _reforgeStatsText = CreateText("ReforgeStats", infoCard.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -48f), new Vector2(-24f, 108f), 12, TextMuted, TextAnchor.UpperLeft);
            _reforgeStatsText.supportRichText = true;
            _reforgeStatsText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _reforgeStatsText.verticalOverflow = VerticalWrapMode.Truncate;

            // Functional Unit 3: Bottom Cost + Execute + Close Bar (8px grid)
            _reforgeCostText = CreateText("ReforgeCost", _reforgePanel.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 24f), new Vector2(216f, 36f), 13, TextPrimary, TextAnchor.MiddleLeft);
            _reforgeCostText.fontStyle = FontStyle.Bold;

            CreateActionButton("ReforgeExecBtn", _reforgePanel.transform, new Vector2(240f, -232f), new Vector2(104f, 36f), "立即重铸", ExecuteReforge);
            var execTr = _reforgePanel.transform.Find("ReforgeExecBtn");
            _reforgeActionBtn = execTr != null ? execTr.GetComponent<Button>() : null;

            CreateActionButton("ReforgeCloseBtn", _reforgePanel.transform, new Vector2(352f, -232f), new Vector2(80f, 36f), "关闭", CloseReforgePanel);
            _reforgePanel.SetActive(false);
        }

        private void OpenReforgePanel()
        {
            if (_reforgePanel == null) return;
            if (_shopPanel != null) _shopPanel.SetActive(false);
            if (!_bagOpen) ToggleBag();
            RefreshReforgeView();
            _reforgePanel.SetActive(true);
        }

        private void CloseReforgePanel()
        {
            ReturnReforgeSlotToInventory();
            if (_reforgePanel != null)
                _reforgePanel.SetActive(false);
        }

        private void ReturnReforgeSlotToInventory()
        {
            if (_reforgeSlot.IsEmpty) return;
            if (_inventory != null)
            {
                int rem = _inventory.AddItem(_reforgeSlot.itemId, _reforgeSlot.stack, _reforgeSlot.prefix);
                if (rem > 0 && _bootstrap != null && _bootstrap.ActiveInteraction != null)
                    _bootstrap.ActiveInteraction.DropItemFromHand(_reforgeSlot.itemId, rem);
            }
            _reforgeSlot.Clear();
            RefreshSlots();
        }

        private void OnReforgeSlotClicked()
        {
            if (_inventory == null) return;

            if (_inventory.HasMouseItem)
            {
                var held = _inventory.MouseItem;
                var def = _inventory.GetItemDef(held.itemId);
                if (!PrefixUtility.CanHavePrefix(def))
                {
                    ShowToast("该物品无法重铸词缀", 1.5f);
                    return;
                }
                var prev = _reforgeSlot;
                _reforgeSlot = held;
                if (prev.IsEmpty) _inventory.ClearMouseItem();
                else _inventory.SetMouseItem(prev);
                SoundManager.PlayMenu(true);
                RefreshReforgeView();
                RefreshSlots();
                return;
            }

            if (!_reforgeSlot.IsEmpty)
            {
                ReturnReforgeSlotToInventory();
                SoundManager.PlayMenu(false);
                RefreshReforgeView();
                return;
            }

            // Quick-insert currently selected hotbar item if eligible
            var sel = _inventory.SelectedSlot;
            var selDef = _inventory.GetSelectedItemDef();
            if (!sel.IsEmpty && PrefixUtility.CanHavePrefix(selDef))
            {
                _reforgeSlot = sel;
                _inventory.SetSlot(_inventory.SelectedIndex, default);
                SoundManager.PlayMenu(true);
                RefreshReforgeView();
                RefreshSlots();
            }
            else
            {
                ShowToast("请先抓取或选中武器、工具或饰品", 1.6f);
            }
        }

        private float GetActiveNpcHappinessMultiplier()
        {
            if (_activeNpc == null) return 1f;
            return _activeNpc.GetHappinessReport().PriceMultiplier;
        }

        private void RefreshReforgeView()
        {
            if (_reforgeCoinsText != null && _inventory != null)
                _reforgeCoinsText.text = $"拥有：{InventoryModel.FormatCoins(_inventory.GetTotalCopper())}";

            float happyMult = GetActiveNpcHappinessMultiplier();
            if (_reforgeTitleText != null)
                _reforgeTitleText.text = $"哥布林重铸工坊 (物价 {Mathf.RoundToInt(happyMult * 100f)}%)";

            if (_reforgeSlot.IsEmpty || _inventory == null)
            {
                if (_reforgeSlotIcon != null) { _reforgeSlotIcon.sprite = null; _reforgeSlotIcon.enabled = false; }
                if (_reforgeItemTitleText != null) _reforgeItemTitleText.text = "尚未放入装备";
                if (_reforgeStatsText != null) _reforgeStatsText.text = "请点击左侧重铸槽放入武器、工具或饰品。\n支持近战、远程、魔法、召唤杖、鞭及饰品词缀重铸。";
                if (_reforgeCostText != null)
                {
                    _reforgeCostText.color = TextMuted;
                    _reforgeCostText.text = "花费：—";
                }
                if (_reforgeActionBtn != null) _reforgeActionBtn.interactable = false;
                return;
            }

            var def = _inventory.GetItemDef(_reforgeSlot.itemId);
            if (_reforgeSlotIcon != null)
            {
                Sprite sp = _catalog != null ? _catalog.GetItemSprite(_reforgeSlot.itemId) : null;
                _reforgeSlotIcon.sprite = sp;
                _reforgeSlotIcon.enabled = sp != null;
            }
            if (_reforgeItemTitleText != null)
                _reforgeItemTitleText.text = PrefixUtility.FormatItemName(def, _reforgeSlot.prefix);

            if (_reforgeStatsText != null)
            {
                if (_reforgeSlot.prefix == 0)
                {
                    _reforgeStatsText.text = "当前暂无词缀加成。\n点击右侧「立即重铸」即可赋予新词缀。";
                }
                else
                {
                    var sb = new StringBuilder();
                    PrefixUtility.AppendPrefixTooltipLines(sb, _reforgeSlot.prefix);
                    _reforgeStatsText.text = sb.Length > 0 ? sb.ToString() : "当前词缀无额外属性修正。";
                }
            }

            long cost = PrefixUtility.GetReforgeCost(def, _reforgeSlot.prefix, happyMult);
            bool canAfford = _inventory.GetTotalCopper() >= cost;
            if (_reforgeCostText != null)
            {
                _reforgeCostText.color = canAfford ? AmberSelect : WarningRed;
                _reforgeCostText.text = $"花费：{InventoryModel.FormatCoins(cost)}";
            }
            if (_reforgeActionBtn != null) _reforgeActionBtn.interactable = canAfford;
        }

        private void ExecuteReforge()
        {
            if (_inventory == null || _reforgeSlot.IsEmpty) return;
            var def = _inventory.GetItemDef(_reforgeSlot.itemId);
            if (!PrefixUtility.CanHavePrefix(def)) return;

            float happyMult = GetActiveNpcHappinessMultiplier();
            long cost = PrefixUtility.GetReforgeCost(def, _reforgeSlot.prefix, happyMult);
            if (!_inventory.TrySpendCopper(cost))
            {
                ShowToast("钱币不足，无法重铸！", 1.5f);
                RefreshReforgeView();
                return;
            }

            byte newPrefix = PrefixUtility.RollReforgePrefix(def, _reforgeSlot.prefix);
            _reforgeSlot.prefix = newPrefix;
            SoundManager.PlayMenu(true);
            RefreshReforgeView();
            if (_npcBodyText != null && _activeNpc != null && _activeNpc.CanReforge)
                _npcBodyText.text = $"叮叮当当！重铸完成（花费 {InventoryModel.FormatCoins(cost)}）：{PrefixUtility.FormatItemName(def, newPrefix)}";
        }
    }
}
