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

        public void OpenChest(WorldChest chest)
        {
            if (chest == null) return;
            if (_openChest == chest)
            {
                CloseChest();
                return;
            }
            _openChest = chest;
            _swapSourceIndex = -1;
            _swapSourceIsChest = false;
            _swapSourceIsEquip = false;
            _swapEquipColumn = 0;
            _isDraggingSlot = false;
            _bagOpen = true;
            if (_bagPanel != null) _bagPanel.SetActive(true);
            if (_craftingPanel != null) _craftingPanel.SetActive(false);
            if (_equipPanel != null) _equipPanel.SetActive(true);
            if (_settingsBtnGo != null) _settingsBtnGo.SetActive(true);
            if (_chestPanel != null) _chestPanel.SetActive(true);
            RefreshSlots();
            RefreshEquipSlots();
            RefreshChestSlots();
        }

        public void CloseChest()
        {
            if (_openChest == null) return;
            _openChest = null;
            if (_swapSourceIsChest) _swapSourceIndex = -1;
            _swapSourceIsChest = false;
            _isDraggingSlot = false;
            _resourceTooltip?.HideTooltip();
            if (_chestPanel != null) _chestPanel.SetActive(false);
            if (_craftingPanel != null) _craftingPanel.SetActive(_bagOpen);
            RefreshSlots();
        }

        private void BuildChestPanel(Transform canvasRoot)
        {
            // Place Chest UI cleanly below BagPanel (x=16, y=-376) so it never overlaps right-side Equip/Vanity/Dye columns
            _chestPanel = CreatePanel("ChestPanel", canvasRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -376f), new Vector2(544f, 296f), SlateDark);
            _chestHeaderLabel = CreateText("ChestHeader", _chestPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -8f), new Vector2(200f, 24f), 13, AmberSelect, TextAnchor.MiddleLeft);
            _chestHeaderLabel.text = "宝箱 (40格)";

            CreateActionButton("LootAllBtn", _chestPanel.transform, new Vector2(8f, -254f), new Vector2(96f, 32f), "全部拿取", () =>
            {
                if (_openChest != null && _inventory != null)
                {
                    _openChest.TakeAllTo(_inventory);
                    RefreshSlots();
                    RefreshChestSlots();
                }
            }, _spIconLootAll);
            CreateActionButton("DepositAllBtn", _chestPanel.transform, new Vector2(110f, -254f), new Vector2(96f, 32f), "全部存入", () =>
            {
                if (_openChest != null && _inventory != null)
                {
                    _openChest.DepositAllFrom(_inventory, _itemDb);
                    RefreshSlots();
                    RefreshChestSlots();
                }
            }, _spIconDepositAll);
            CreateActionButton("QuickStackBtn", _chestPanel.transform, new Vector2(212f, -254f), new Vector2(96f, 32f), "快速堆叠", () =>
            {
                if (_openChest != null && _inventory != null)
                {
                    _openChest.QuickStackFrom(_inventory, _itemDb);
                    RefreshSlots();
                    RefreshChestSlots();
                }
            }, _spIconQuickStack);
            CreateActionButton("RestockBtn", _chestPanel.transform, new Vector2(314f, -254f), new Vector2(88f, 32f), "补货", () =>
            {
                if (_openChest != null && _inventory != null)
                {
                    _openChest.RestockTo(_inventory, _itemDb);
                    RefreshSlots();
                    RefreshChestSlots();
                }
            });
            CreateActionButton("SortChestBtn", _chestPanel.transform, new Vector2(408f, -254f), new Vector2(72f, 32f), "整理", () =>
            {
                if (_openChest != null)
                {
                    _openChest.Sort(_itemDb);
                    RefreshChestSlots();
                }
            }, _spIconSortChest);
            CreateActionButton("CloseChestBtn", _chestPanel.transform, new Vector2(460f, -6f), new Vector2(76f, 30f), "关闭", CloseChest);

            for (int row = 0; row < 4; row++)
            {
                for (int col = 0; col < 10; col++)
                {
                    int idx = row * 10 + col;
                    Vector2 pos = new Vector2(8f + col * 52f, -42f - row * 52f);
                    var slotGo = CreatePanel($"ChestSlot_{idx}", _chestPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, new Vector2(48f, 48f), SlateSlot);
                    var bg = slotGo.GetComponent<Image>();
                    _chestSlotBg[idx] = bg;

                    var btn = slotGo.AddComponent<Button>();
                    btn.navigation = new Navigation { mode = Navigation.Mode.None };
                    btn.targetGraphic = bg;
                    int captured = idx;
                    btn.onClick.AddListener(() => OnChestSlotClicked(captured));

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
                    _chestSlotIcon[idx] = icon;

                    var countTxt = CreateText("Count", slotGo.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(4f, 2f), new Vector2(-8f, 18f), 12, TextPrimary, TextAnchor.LowerRight);
                    countTxt.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
                    countTxt.GetComponent<RectTransform>().offsetMax = new Vector2(-4f, 20f);
                    countTxt.raycastTarget = false;
                    _chestSlotCount[idx] = countTxt;

                    BindTooltipEvents(slotGo, () =>
                    {
                        if (_openChest == null) return null;
                        var cSlot = _openChest.Items[captured];
                        return cSlot.IsEmpty ? null : (_inventory?.GetItemDef(cSlot.itemId), cSlot.stack, false, cSlot.prefix);
                    }, () =>
                    {
                        if (TryTakeOneIntoMouse(captured, isChest: true))
                        {
                            _rightSplitIndex = captured;
                            _rightSplitIsChest = true;
                            _rightSplitHoldTimer = 0f;
                            _rightSplitCooldown = 0.28f;
                        }
                    });

                    BindSlotDragDrop(slotGo,
                        onBeginDrag: () =>
                        {
                            if (_openChest == null || _inventory == null || _openChest.Items[captured].IsEmpty || _inventory.HasMouseItem) return;
                            _inventory.SetMouseItem(_openChest.Items[captured]);
                            _openChest.Items[captured].Clear();
                            _isDraggingSlot = true;
                            RefreshChestSlots();
                            RefreshSlots();
                        },
                        onDrop: () =>
                        {
                            if (_inventory != null && _inventory.HasMouseItem) OnChestSlotClicked(captured);
                            _isDraggingSlot = false;
                        });
                }
            }

            _chestPanel.SetActive(false);
        }

        private void OnChestSlotClicked(int index)
        {
            if (_openChest == null || _inventory == null) return;

            if (TerrariaInput.AnyShiftHeld())
            {
                var cCur = _openChest.Items[index];
                if (cCur.IsEmpty) return;
                int rem = _inventory.AddItem(cCur.itemId, cCur.stack, cCur.prefix);
                if (rem < cCur.stack)
                {
                    if (rem <= 0) _openChest.Items[index].Clear();
                    else { cCur.stack = rem; _openChest.Items[index] = cCur; }
                    SoundManager.PlayMenu(true);
                    RefreshSlots();
                    RefreshChestSlots();
                }
                else
                {
                    ShowToast("背包已满", 1.2f);
                }
                return;
            }

            var target = _openChest.Items[index];
            if (!_inventory.HasMouseItem)
            {
                if (target.IsEmpty) return;
                _inventory.SetMouseItem(target);
                _openChest.Items[index].Clear();
                SoundManager.PlayGrab();
                RefreshSlots();
                RefreshChestSlots();
                return;
            }

            var mouse = _inventory.MouseItem;
            if (target.IsEmpty)
            {
                _openChest.Items[index] = mouse;
                _inventory.ClearMouseItem();
            }
            else if (target.itemId == mouse.itemId && target.prefix == mouse.prefix)
            {
                var def = _inventory.GetItemDef(target.itemId);
                int maxStack = def != null && def.maxStack > 0 ? def.maxStack : 9999;
                if (target.stack < maxStack)
                {
                    int add = Mathf.Min(maxStack - target.stack, mouse.stack);
                    target.stack += add;
                    mouse.stack -= add;
                    _openChest.Items[index] = target;
                    _inventory.SetMouseItem(mouse.stack > 0 ? mouse : default);
                }
                else
                {
                    _openChest.Items[index] = mouse;
                    _inventory.SetMouseItem(target);
                }
            }
            else
            {
                _openChest.Items[index] = mouse;
                _inventory.SetMouseItem(target);
            }

            SoundManager.PlayGrab();
            RefreshSlots();
            RefreshChestSlots();
        }

        private void RefreshChestSlots()
        {
            if (_openChest == null) return;
            if (_chestHeaderLabel != null)
                _chestHeaderLabel.text = string.IsNullOrEmpty(_openChest.Name) ? "宝箱 (40格)" : $"{_openChest.Name} (40格)";

            for (int i = 0; i < WorldChest.MaxSlots; i++)
            {
                if (_chestSlotBg[i] == null) continue;
                var slot = _openChest.Items[i];
                bool isSwapSel = _swapSourceIsChest && _swapSourceIndex == i;
                if (_spBackChest != null)
                {
                    _chestSlotBg[i].sprite = _spBackChest;
                    _chestSlotBg[i].type = Image.Type.Simple;
                    _chestSlotBg[i].color = isSwapSel ? SwapSelect : Color.white;
                }
                else
                {
                    _chestSlotBg[i].color = isSwapSel ? SwapSelect : SlateSlot;
                }

                if (slot.IsEmpty)
                {
                    _chestSlotIcon[i].enabled = false;
                    _chestSlotCount[i].text = string.Empty;
                }
                else
                {
                    Sprite sp = _catalog != null ? _catalog.GetItemSprite(slot.itemId) : null;
                    _chestSlotIcon[i].sprite = sp;
                    _chestSlotIcon[i].enabled = sp != null;
                    _chestSlotCount[i].text = slot.stack > 1 ? slot.stack.ToString() : string.Empty;
                }
            }
        }
    }
}
