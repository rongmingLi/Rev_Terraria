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

        private void ToggleTouchControls()
        {
            _touchManualOverride = true;
            _touchVisible = !_touchVisible;
            if (_touchPanel != null) _touchPanel.SetActive(_touchVisible);
            if (_touchVisible)
                TerrariaInput.SetActiveMode(ActiveInputMode.Touch);
            UpdateTouchBagActionBar();
        }

        private void BuildTouchControls(Transform canvasRoot)
        {
            _touchPanel = new GameObject("TouchControls");
            _touchPanel.transform.SetParent(canvasRoot, false);
            var rt = _touchPanel.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            _touchPanel.SetActive(_touchVisible);

            // Touch Inventory Action Bar (shown when bag is open in Touch mode — replaces desktop right-click/Alt/Shift)
            _touchBagBarPanel = CreatePanel("TouchBagActionBar", canvasRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(520f, 52f), new Color(0.11f, 0.14f, 0.21f, 0.92f));
            _touchBagBarTitle = CreateText("TouchSelTitle", _touchBagBarPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -6f), new Vector2(130f, 40f), 12, AmberSelect, TextAnchor.MiddleLeft);
            _touchBagBarTitle.text = "点击槽位操作";

            CreateActionButton("TouchEquipBtn", _touchBagBarPanel.transform, new Vector2(146f, -8f), new Vector2(68f, 36f), "装备", () =>
            {
                if (_inventory == null || _touchSelectedBagSlot < 0) return;
                if (_inventory.TryAutoEquipFromMainSlot(_touchSelectedBagSlot, out _))
                {
                    SoundManager.PlayMenu(true);
                    RefreshSlots();
                    RefreshEquipSlots();
                    UpdateTouchBagActionBar();
                }
                else ShowToast("该物品无法直接装备", 1.2f);
            });

            CreateActionButton("TouchSplitBtn", _touchBagBarPanel.transform, new Vector2(220f, -8f), new Vector2(68f, 36f), "拆半", () =>
            {
                if (_inventory == null || _touchSelectedBagSlot < 0) return;
                var slot = _inventory.GetSlot(_touchSelectedBagSlot);
                if (slot.IsEmpty || slot.stack <= 1) { ShowToast("数量不足无法拆分", 1.2f); return; }
                int half = slot.stack / 2;
                for (int i = InventoryModel.HotbarCount; i < InventoryModel.MainSlotCount; i++)
                {
                    if (_inventory.GetSlot(i).IsEmpty)
                    {
                        slot.stack -= half;
                        _inventory.SetSlot(_touchSelectedBagSlot, slot);
                        _inventory.SetSlot(i, new InventorySlot { itemId = slot.itemId, stack = half, prefix = slot.prefix });
                        SoundManager.PlayMenu(true);
                        RefreshSlots();
                        UpdateTouchBagActionBar();
                        return;
                    }
                }
                ShowToast("背包没有空位", 1.2f);
            });

            CreateActionButton("TouchFavBtn", _touchBagBarPanel.transform, new Vector2(294f, -8f), new Vector2(68f, 36f), "收藏", () =>
            {
                if (_inventory == null || _touchSelectedBagSlot < 0) return;
                _inventory.ToggleFavorite(_touchSelectedBagSlot);
                SoundManager.PlayMenu(true);
                RefreshSlots();
                UpdateTouchBagActionBar();
            });

            CreateActionButton("TouchQuickMoveBtn", _touchBagBarPanel.transform, new Vector2(368f, -8f), new Vector2(68f, 36f), "快移", () =>
            {
                if (_inventory == null || _touchSelectedBagSlot < 0) return;
                var cur = _inventory.GetSlot(_touchSelectedBagSlot);
                if (cur.IsEmpty || cur.favorited) { ShowToast(cur.favorited ? "已收藏物品无法快移" : "空槽位", 1.2f); return; }
                if (_openChest != null)
                {
                    for (int c = 0; c < WorldChest.MaxSlots; c++)
                    {
                        if (_openChest.Items[c].IsEmpty)
                        {
                            _openChest.Items[c] = cur;
                            _inventory.SetSlot(_touchSelectedBagSlot, default);
                            SoundManager.PlayMenu(true);
                            RefreshSlots();
                            RefreshChestSlots();
                            UpdateTouchBagActionBar();
                            return;
                        }
                    }
                    ShowToast("宝箱已满", 1.2f);
                }
                else
                {
                    _inventory.SetTrashSlot(cur);
                    _inventory.SetSlot(_touchSelectedBagSlot, default);
                    SoundManager.PlayMenu(false);
                    RefreshSlots();
                    UpdateTouchBagActionBar();
                }
            });

            CreateActionButton("TouchDropBtn", _touchBagBarPanel.transform, new Vector2(442f, -8f), new Vector2(68f, 36f), "丢弃", () =>
            {
                if (_inventory == null || _touchSelectedBagSlot < 0) return;
                var cur = _inventory.GetSlot(_touchSelectedBagSlot);
                if (cur.IsEmpty) return;
                if (cur.favorited) { ShowToast("已收藏的物品无法丢弃", 1.2f); return; }
                var inter = _bootstrap != null ? _bootstrap.ActiveInteraction : null;
                if (inter == null) return;
                inter.DropItemFromHand(cur.itemId, cur.stack);
                _inventory.SetSlot(_touchSelectedBagSlot, default);
                RefreshSlots();
                UpdateTouchBagActionBar();
            });

            _touchBagBarPanel.SetActive(false);
        }

        private void UpdateTouchBagActionBar()
        {
            if (_touchBagBarPanel == null) return;
            bool show = _bagOpen && (_touchVisible || TerrariaInput.IsUsingTouch);
            _touchBagBarPanel.SetActive(show);
            if (!show || _touchBagBarTitle == null || _inventory == null) return;

            if (_touchSelectedBagSlot >= 0 && _touchSelectedBagSlot < InventoryModel.TotalSlotCount)
            {
                var s = _inventory.GetSlot(_touchSelectedBagSlot);
                var def = !s.IsEmpty ? _inventory.GetItemDef(s.itemId) : null;
                _touchBagBarTitle.text = def != null ? $"{PrefixUtility.FormatItemName(def, s.prefix)} ×{s.stack}" : "空槽位";
            }
            else
            {
                _touchBagBarTitle.text = "点击槽位操作";
            }
        }
    }
}
