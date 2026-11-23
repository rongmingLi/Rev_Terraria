using System;
using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TerrariaMod.UI
{
    public partial class GameHUD
    {

        private void BuildCraftingPanel(Transform canvasRoot)
        {
            _craftingPanel = CreatePanel("CraftingPanel", canvasRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -384f), new Vector2(564f, 232f), Color.clear);

            if (_spIconCrafting != null)
            {
                var chIconGo = new GameObject("CraftHammerIcon", typeof(RectTransform), typeof(Image));
                chIconGo.transform.SetParent(_craftingPanel.transform, false);
                var chRt = chIconGo.GetComponent<RectTransform>();
                chRt.anchorMin = new Vector2(0f, 1f);
                chRt.anchorMax = new Vector2(0f, 1f);
                chRt.pivot = new Vector2(0f, 1f);
                chRt.anchoredPosition = new Vector2(8f, -4f);
                chRt.sizeDelta = new Vector2(24f, 24f);
                var chImg = chIconGo.GetComponent<Image>();
                chImg.sprite = _spIconCrafting;
                chImg.preserveAspect = true;
                chImg.raycastTarget = false;
            }

            var header = CreateText("CraftHeader", _craftingPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(_spIconCrafting != null ? 36f : 8f, -5f), new Vector2(170f, 24f), 13, AmberSelect, TextAnchor.MiddleLeft);
            header.text = "制作";
            var hdOutline = header.gameObject.AddComponent<Outline>();
            hdOutline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            hdOutline.effectDistance = new Vector2(1.2f, -1.2f);

            CreateActionButton("PrevPageBtn", _craftingPanel.transform, new Vector2(204f, -4f), new Vector2(28f, 26f), _spRecLeft != null ? string.Empty : "<", () => ChangeRecipePage(-1), _spRecLeft);
            _craftPageText = CreateText("CraftPageText", _craftingPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(234f, -5f), new Vector2(48f, 24f), 11, TextPrimary, TextAnchor.MiddleCenter);
            var pgOutline = _craftPageText.gameObject.AddComponent<Outline>();
            pgOutline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            pgOutline.effectDistance = new Vector2(1f, -1f);
            CreateActionButton("NextPageBtn", _craftingPanel.transform, new Vector2(284f, -4f), new Vector2(28f, 26f), _spRecRight != null ? string.Empty : ">", () => ChangeRecipePage(1), _spRecRight);

            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 6; col++)
                {
                    int slotIdx = row * 6 + col;
                    Vector2 pos = new Vector2(8f + col * 52f, -34f - row * 52f);
                    var slotGo = CreatePanel($"CraftSlot_{slotIdx}", _craftingPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, new Vector2(48f, 48f), SlateSlot);
                    _craftBg[slotIdx] = slotGo.GetComponent<Image>();
                    if (_spBackCraft != null)
                    {
                        _craftBg[slotIdx].sprite = _spBackCraft;
                        _craftBg[slotIdx].type = Image.Type.Simple;
                        _craftBg[slotIdx].color = Color.white;
                    }

                    var btn = slotGo.AddComponent<Button>();
                    btn.navigation = new Navigation { mode = Navigation.Mode.None };
                    btn.targetGraphic = _craftBg[slotIdx];
                    int captured = slotIdx;
                    btn.onClick.AddListener(() => OnCraftSlotClicked(captured));

                    var iconGo = new GameObject("Icon");
                    iconGo.transform.SetParent(slotGo.transform, false);
                    var iconRt = iconGo.AddComponent<RectTransform>();
                    iconRt.anchorMin = new Vector2(0.15f, 0.15f);
                    iconRt.anchorMax = new Vector2(0.85f, 0.85f);
                    iconRt.offsetMin = Vector2.zero;
                    iconRt.offsetMax = Vector2.zero;
                    var icon = iconGo.AddComponent<Image>();
                    icon.preserveAspect = true;
                    icon.raycastTarget = false;
                    icon.enabled = false;
                    _craftIcon[slotIdx] = icon;

                    var countTxt = CreateText("Count", slotGo.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(4f, 2f), new Vector2(-8f, 18f), 12, TextPrimary, TextAnchor.LowerRight);
                    countTxt.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
                    countTxt.GetComponent<RectTransform>().offsetMax = new Vector2(-4f, 20f);
                    countTxt.raycastTarget = false;
                    _craftCount[slotIdx] = countTxt;

                    BindTooltipEvents(slotGo, () =>
                    {
                        int availIdx = _recipePage * CraftPageSize + captured;
                        if (_recipeDb == null || availIdx < 0 || availIdx >= _availableRecipes.Count) return null;
                        var rec = _recipeDb.AllRecipes[_availableRecipes[availIdx]];
                        return _itemDb != null && _itemDb.TryGet(rec.result, out var def) ? (def, rec.stack, false) : null;
                    });
                }
            }

            // Right-side recipe detail card (with 9-sliced original Terraria PanelBackground)
            var detailCard = CreatePanel("CraftDetailCard", _craftingPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(324f, -4f), new Vector2(228f, 222f), new Color(0.11f, 0.15f, 0.22f, 0.96f));
            var resIconBg = CreatePanel("ResultIconBg", detailCard.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, -10f), new Vector2(48f, 48f), SlateSlot);
            _craftResultBg = resIconBg.GetComponent<Image>();
            if (_spBackSelected != null)
            {
                _craftResultBg.sprite = _spBackSelected;
                _craftResultBg.type = Image.Type.Simple;
                _craftResultBg.color = Color.white;
            }
            var resBtn = resIconBg.AddComponent<Button>();
            resBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            resBtn.targetGraphic = _craftResultBg;
            resBtn.onClick.AddListener(CraftSelectedRecipe);

            var resIconGo = new GameObject("Icon");
            resIconGo.transform.SetParent(resIconBg.transform, false);
            var resIconRt = resIconGo.AddComponent<RectTransform>();
            resIconRt.anchorMin = new Vector2(0.14f, 0.14f);
            resIconRt.anchorMax = new Vector2(0.86f, 0.86f);
            resIconRt.offsetMin = Vector2.zero;
            resIconRt.offsetMax = Vector2.zero;
            _craftResultIcon = resIconGo.AddComponent<Image>();
            _craftResultIcon.preserveAspect = true;
            _craftResultIcon.raycastTarget = false;
            _craftResultIcon.enabled = false;

            BindTooltipEvents(resIconBg, () =>
            {
                if (_recipeDb == null || _selectedAvailableIndex < 0 || _selectedAvailableIndex >= _availableRecipes.Count) return null;
                var rec = _recipeDb.AllRecipes[_availableRecipes[_selectedAvailableIndex]];
                return _itemDb != null && _itemDb.TryGet(rec.result, out var def) ? (def, rec.stack, false) : null;
            });

            _craftTitleText = CreateText("ResultTitle", detailCard.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, -10f), new Vector2(156f, 24f), 13, TextPrimary, TextAnchor.MiddleLeft);
            _craftStationText = CreateText("StationText", detailCard.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, -34f), new Vector2(156f, 20f), 11, AmberSelect, TextAnchor.MiddleLeft);

            // Visual Ingredient Slots (up to 4 slots with Inventory_Back.png + ingredient item icon + required count)
            for (int k = 0; k < MaxCraftIngredientSlots; k++)
            {
                int ingIdx = k;
                var ingGo = CreatePanel($"IngSlot_{k}", detailCard.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f + k * 46f, -64f), new Vector2(42f, 42f), SlateSlot);
                _craftIngSlots[k] = ingGo;
                _craftIngBg[k] = ingGo.GetComponent<Image>();
                if (_spBackDefault != null)
                {
                    _craftIngBg[k].sprite = _spBackDefault;
                    _craftIngBg[k].type = Image.Type.Simple;
                    _craftIngBg[k].color = Color.white;
                }

                var iIconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iIconGo.transform.SetParent(ingGo.transform, false);
                var iIconRt = iIconGo.GetComponent<RectTransform>();
                iIconRt.anchorMin = new Vector2(0.15f, 0.15f);
                iIconRt.anchorMax = new Vector2(0.85f, 0.85f);
                iIconRt.offsetMin = Vector2.zero;
                iIconRt.offsetMax = Vector2.zero;
                var iIcon = iIconGo.GetComponent<Image>();
                iIcon.preserveAspect = true;
                iIcon.raycastTarget = false;
                _craftIngIcon[k] = iIcon;

                var iCnt = CreateText("Count", ingGo.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(2f, 2f), new Vector2(-4f, 16f), 11, TextPrimary, TextAnchor.LowerRight);
                iCnt.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
                iCnt.GetComponent<RectTransform>().offsetMax = new Vector2(-3f, 18f);
                iCnt.raycastTarget = false;
                _craftIngCount[k] = iCnt;

                BindTooltipEvents(ingGo, () =>
                {
                    if (_recipeDb == null || _selectedAvailableIndex < 0 || _selectedAvailableIndex >= _availableRecipes.Count) return null;
                    var rec = _recipeDb.AllRecipes[_availableRecipes[_selectedAvailableIndex]];
                    if (ingIdx >= rec.ingredients.Count) return null;
                    var ing = rec.ingredients[ingIdx];
                    return _itemDb != null && _itemDb.TryGet(ing.id, out var def) ? (def, ing.stack, false) : null;
                });
            }

            _craftIngredientsText = CreateText("IngredientsText", detailCard.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, -110f), new Vector2(208f, 62f), 11, TextPrimary, TextAnchor.UpperLeft);

            var craftBtnGo = CreatePanel("CraftBtn", detailCard.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, -176f), new Vector2(208f, 36f), AmberSelect);
            _craftBtnBg = craftBtnGo.GetComponent<Image>();
            if (_spGoldBtnBg != null)
            {
                _craftBtnBg.sprite = _spGoldBtnBg;
                _craftBtnBg.type = Image.Type.Sliced;
                _craftBtnBg.color = Color.white;
            }
            var craftBtn = craftBtnGo.AddComponent<Button>();
            craftBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            craftBtn.targetGraphic = _craftBtnBg;
            craftBtn.onClick.AddListener(CraftSelectedRecipe);
            if (_spIconCraftingSel != null)
            {
                var cbIconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                cbIconGo.transform.SetParent(craftBtnGo.transform, false);
                var cbRt = cbIconGo.GetComponent<RectTransform>();
                cbRt.anchorMin = new Vector2(0.5f, 0.5f);
                cbRt.anchorMax = new Vector2(0.5f, 0.5f);
                cbRt.pivot = new Vector2(0.5f, 0.5f);
                cbRt.anchoredPosition = new Vector2(-28f, 0f);
                cbRt.sizeDelta = new Vector2(22f, 22f);
                var cbImg = cbIconGo.GetComponent<Image>();
                cbImg.sprite = _spIconCraftingSel;
                cbImg.preserveAspect = true;
                cbImg.raycastTarget = false;
            }
            var craftBtnLabel = CreateText("Label", craftBtnGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 14, TextPrimary, TextAnchor.MiddleCenter);
            var cbrt = craftBtnLabel.GetComponent<RectTransform>();
            cbrt.offsetMin = new Vector2(_spIconCraftingSel != null ? 18f : 0f, 0f);
            cbrt.offsetMax = Vector2.zero;
            craftBtnLabel.text = "合成";
            craftBtnLabel.raycastTarget = false;
            var cbOutline = craftBtnLabel.gameObject.AddComponent<Outline>();
            cbOutline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            cbOutline.effectDistance = new Vector2(1.2f, -1.2f);

            _craftingPanel.SetActive(false);
        }

        private void ChangeRecipePage(int delta)
        {
            int totalPages = Mathf.Max(1, (_availableRecipes.Count + CraftPageSize - 1) / CraftPageSize);
            _recipePage = Mathf.Clamp(_recipePage + delta, 0, totalPages - 1);
            RefreshCrafting(forceEnvScan: false);
        }

        private void OnCraftSlotClicked(int slotIdx)
        {
            int availIdx = _recipePage * CraftPageSize + slotIdx;
            if (availIdx < 0 || availIdx >= _availableRecipes.Count) return;

            if (_selectedAvailableIndex == availIdx)
            {
                CraftSelectedRecipe();
            }
            else
            {
                _selectedAvailableIndex = availIdx;
                RefreshCrafting(forceEnvScan: false);
            }
        }

        private void CraftSelectedRecipe()
        {
            if (_recipeDb == null || _inventory == null) return;
            if (_selectedAvailableIndex < 0 || _selectedAvailableIndex >= _availableRecipes.Count) return;

            int recipeIdx = _availableRecipes[_selectedAvailableIndex];
            if (_recipeDb.CraftRecipe(recipeIdx, _inventory, _adjTiles, _nearWater, _nearHoney, _nearLava))
            {
                SoundManager.PlayGrab();
                var rec = _recipeDb.AllRecipes[recipeIdx];
                ItemDefinition def = null;
                _itemDb?.TryGet(rec.result, out def);
                string name = def != null && !string.IsNullOrEmpty(def.nameZh) ? def.nameZh : $"物品#{rec.result}";
                ShowToast($"已合成 {name} ×{rec.stack}", 1.5f);
            }
            else
            {
                ShowToast("背包已满或材料不足", 1.5f);
            }
        }

        private void RefreshCrafting(bool forceEnvScan)
        {
            if (_recipeDb == null || _inventory == null || _craftingPanel == null) return;

            if (forceEnvScan && _world != null && _player != null)
            {
                _lastEnvTx = WorldMap.WorldToTileX(_player.Center.x);
                _lastEnvTy = WorldMap.WorldToTileY(_player.Center.y);
                RecipeDatabase.UpdateCraftingEnvironment(_world, _player.Center, _adjTiles, out _nearWater, out _nearHoney, out _nearLava);
            }

            _recipeDb.FindRecipes(_inventory, _adjTiles, _nearWater, _nearHoney, _nearLava, _availableRecipes);
            _inventory.PopulateCounts(_invCounts);

            int totalPages = Mathf.Max(1, (_availableRecipes.Count + CraftPageSize - 1) / CraftPageSize);
            _recipePage = Mathf.Clamp(_recipePage, 0, totalPages - 1);
            if (_craftPageText != null)
                _craftPageText.text = $"{_recipePage + 1}/{totalPages}";

            if (_availableRecipes.Count == 0)
                _selectedAvailableIndex = -1;
            else if (_selectedAvailableIndex < 0 || _selectedAvailableIndex >= _availableRecipes.Count)
                _selectedAvailableIndex = 0;

            int start = _recipePage * CraftPageSize;
            Sprite defaultCraftSlotSp = _spBackCraft != null ? _spBackCraft : _spBackDefault;
            for (int i = 0; i < CraftPageSize; i++)
            {
                int availIdx = start + i;
                bool isSel = availIdx == _selectedAvailableIndex && availIdx < _availableRecipes.Count;
                Sprite slotSp = isSel && _spBackSelected != null ? _spBackSelected : defaultCraftSlotSp;
                if (availIdx < _availableRecipes.Count)
                {
                    var rec = _recipeDb.AllRecipes[_availableRecipes[availIdx]];
                    Sprite sp = _catalog != null ? _catalog.GetItemSprite(rec.result) : null;
                    _craftIcon[i].sprite = sp;
                    _craftIcon[i].enabled = sp != null;
                    _craftCount[i].text = rec.stack > 1 ? rec.stack.ToString() : string.Empty;
                    if (slotSp != null)
                    {
                        _craftBg[i].sprite = slotSp;
                        _craftBg[i].type = Image.Type.Simple;
                        _craftBg[i].color = Color.white;
                    }
                    else
                    {
                        _craftBg[i].color = isSel ? AmberSelect : SlateSlot;
                    }
                }
                else
                {
                    _craftIcon[i].enabled = false;
                    _craftCount[i].text = string.Empty;
                    if (defaultCraftSlotSp != null)
                    {
                        _craftBg[i].sprite = defaultCraftSlotSp;
                        _craftBg[i].type = Image.Type.Simple;
                        _craftBg[i].color = new Color(1f, 1f, 1f, 0.45f);
                    }
                    else
                    {
                        _craftBg[i].color = SlateSlot;
                    }
                }
            }

            if (_selectedAvailableIndex >= 0 && _selectedAvailableIndex < _availableRecipes.Count)
            {
                var rec = _recipeDb.AllRecipes[_availableRecipes[_selectedAvailableIndex]];
                ItemDefinition def = null;
                _itemDb?.TryGet(rec.result, out def);
                string name = def != null && !string.IsNullOrEmpty(def.nameZh) ? def.nameZh : (def != null ? def.internalName : $"#{rec.result}");
                Sprite sp = _catalog != null ? _catalog.GetItemSprite(rec.result) : null;
                _craftResultIcon.sprite = sp;
                _craftResultIcon.enabled = sp != null;
                _craftTitleText.text = rec.stack > 1 ? $"{name} ×{rec.stack}" : name;
                _craftStationText.text = $"需求: {RecipeDatabase.FormatRequirements(rec)}";

                for (int k = 0; k < MaxCraftIngredientSlots; k++)
                {
                    if (_craftIngSlots[k] == null) continue;
                    if (k < rec.ingredients.Count)
                    {
                        var ing = rec.ingredients[k];
                        _craftIngSlots[k].SetActive(true);
                        Sprite ingSp = _catalog != null ? _catalog.GetItemSprite(ing.id) : null;
                        _craftIngIcon[k].sprite = ingSp;
                        _craftIngIcon[k].enabled = ingSp != null;
                        _craftIngCount[k].text = ing.stack.ToString();
                    }
                    else
                    {
                        _craftIngSlots[k].SetActive(false);
                    }
                }

                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < rec.ingredients.Count; i++)
                {
                    var ing = rec.ingredients[i];
                    ItemDefinition ingDef = null;
                    _itemDb?.TryGet(ing.id, out ingDef);
                    string ingName = ingDef != null && !string.IsNullOrEmpty(ingDef.nameZh) ? ingDef.nameZh : $"#{ing.id}";
                    if (rec.groups != null && rec.groups.Contains("Wood") && ing.id == ItemID.Wood) ingName = "任意木材";
                    else if (rec.groups != null && rec.groups.Contains("IronBar") && (ing.id == ItemID.IronBar || ing.id == ItemID.LeadBar)) ingName = "铁锭/铅锭";
                    else if (rec.groups != null && rec.groups.Contains("Sand") && ing.id == ItemID.SandBlock) ingName = "任意沙块";
                    int have = _recipeDb.GetAvailableIngredientCount(rec, ing, _invCounts);
                    sb.AppendLine($"{ingName}: {have}/{ing.stack}");
                }
                _craftIngredientsText.text = sb.ToString();
                if (_craftBtnBg != null)
                {
                    if (_spGoldBtnBg != null)
                    {
                        _craftBtnBg.sprite = _spGoldBtnBg;
                        _craftBtnBg.type = Image.Type.Sliced;
                        _craftBtnBg.color = Color.white;
                    }
                    else
                    {
                        _craftBtnBg.color = AmberSelect;
                    }
                }
            }
            else
            {
                _craftResultIcon.enabled = false;
                _craftTitleText.text = "暂无可合成配方";
                _craftStationText.text = "收集木材/矿石或靠近工作台";
                _craftIngredientsText.text = string.Empty;
                for (int k = 0; k < MaxCraftIngredientSlots; k++)
                {
                    if (_craftIngSlots[k] != null)
                        _craftIngSlots[k].SetActive(false);
                }
                if (_craftBtnBg != null)
                {
                    _craftBtnBg.color = _spGoldBtnBg != null ? new Color(0.6f, 0.6f, 0.6f, 0.7f) : SlateButton;
                }
            }
        }
    }
}
