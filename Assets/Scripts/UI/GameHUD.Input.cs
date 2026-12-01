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

        private void HandleHotkeys()
        {
            if (_inventory == null) return;

            if (TerrariaInput.GetActionDown(InputActionId.ToggleHud))
            {
                ToggleHudVisibility();
            }

            for (int i = 0; i < 10; i++)
            {
                if (TerrariaInput.GetHotbarDigitDown(i))
                    _inventory.SelectedIndex = i;
            }

            bool modalOpen = (_minimap != null && _minimap.IsFullMapOpen) ||
                             (_shopPanel != null && _shopPanel.activeSelf) ||
                             (_optionsMenuPanel != null && _optionsMenuPanel.activeSelf);

            // Vanilla PC: raw mouse wheel cycles hotbar directly (unless modal/full-map open)
            float scroll = TerrariaInput.MouseScrollDeltaY;
            if (!modalOpen && Mathf.Abs(scroll) > 0.05f)
            {
                _inventory.SelectedIndex += scroll > 0 ? -1 : 1;
            }

            // Gamepad LB / RB hotbar cycle when bag is closed
            if (!_bagOpen && !modalOpen)
            {
                if (TerrariaInput.GetActionDown(InputActionId.HotbarPrev))
                    _inventory.SelectedIndex -= 1;
                if (TerrariaInput.GetActionDown(InputActionId.HotbarNext))
                    _inventory.SelectedIndex += 1;
            }

            // Vanilla Esc / Start layered close priority: FullMap -> Options -> Shop -> NPC -> Chest -> Bag
            if (TerrariaInput.GetActionDown(InputActionId.Inventory))
            {
                HandleLayeredEscapeOrBag();
            }

            if (TerrariaInput.GetActionDown(InputActionId.Throw))
            {
                DropActiveOrHoveredItem();
            }

            // Debug hotkeys isolated to F5/F6/F9/F10/F12 (keeping F7=SpawnEnemy, F8=SummonBoss in EnemyManager conflict-free)
            if (_bootstrap == null || !_bootstrap.IsDevelopmentSession) return;
            if (TerrariaInput.GetActionDown(InputActionId.DebugToggleDayNight))
            {
                _bootstrap?.ToggleDayNight();
            }
            if (TerrariaInput.GetActionDown(InputActionId.DebugBuildArena))
            {
                _bootstrap?.BuildTestWaterPoolNearPlayer();
            }
            if (TerrariaInput.GetActionDown(InputActionId.DebugApplyStoned))
            {
                _bootstrap?.ApplyStonedBuffForTest();
            }
            if (TerrariaInput.GetActionDown(InputActionId.DebugToggleSpawn))
            {
                _bootstrap?.ToggleEnemySpawn();
                RefreshEnemySpawnButtonLabel();
            }
            if (TerrariaInput.GetActionDown(InputActionId.DebugClearEnemies))
            {
                _bootstrap?.ClearAllEnemies();
            }
        }

        private void ToggleHudVisibility()
        {
            _hudVisible = !_hudVisible;
            if (_canvasRoot != null)
            {
                var canvas = _canvasRoot.GetComponent<Canvas>();
                if (canvas != null)
                    canvas.enabled = _hudVisible;
            }
        }

        private void HandleLayeredEscapeOrBag()
        {
            if (_minimap != null && _minimap.IsFullMapOpen)
            {
                _minimap.CloseFullMap();
                SoundManager.PlayMenu(false);
                return;
            }
            if (_optionsMenuPanel != null && _optionsMenuPanel.activeSelf)
            {
                _optionsMenuPanel.SetActive(false);
                SoundManager.PlayMenu(false);
                return;
            }
            if (_shopPanel != null && _shopPanel.activeSelf)
            {
                _shopPanel.SetActive(false);
                SoundManager.PlayMenu(false);
                return;
            }
            if (_npcPanel != null && _npcPanel.activeSelf)
            {
                CloseNpcDialogue();
                SoundManager.PlayMenu(false);
                return;
            }
            if (_openChest != null)
            {
                CloseChest();
                SoundManager.PlayMenu(false);
                return;
            }
            ToggleBag();
        }

        private void BuildGamepadUiOverlays(Transform canvasRoot)
        {
            // Amber focus border drawn cleanly over focused UI slot
            _gamepadFocusGo = new GameObject("GamepadFocusBorder", typeof(RectTransform), typeof(Image), typeof(Outline));
            _gamepadFocusGo.transform.SetParent(canvasRoot, false);
            _gamepadFocusRt = _gamepadFocusGo.GetComponent<RectTransform>();
            _gamepadFocusRt.sizeDelta = new Vector2(54f, 54f);
            var fImg = _gamepadFocusGo.GetComponent<Image>();
            fImg.color = new Color(0.98f, 0.75f, 0.14f, 0.22f);
            fImg.raycastTarget = false;
            var fOut = _gamepadFocusGo.GetComponent<Outline>();
            fOut.effectColor = new Color(0.98f, 0.78f, 0.18f, 0.98f);
            fOut.effectDistance = new Vector2(2.5f, -2.5f);
            _gamepadFocusGo.SetActive(false);

            // Subtle bottom-right Gamepad Prompt Strip (Refactoring UI: neutral slate surface, clear hierarchy)
            _gamepadHintPanel = CreatePanel("GamepadPromptStrip", canvasRoot, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 16f), new Vector2(560f, 32f), new Color(0.11f, 0.14f, 0.20f, 0.86f));
            var hImg = _gamepadHintPanel.GetComponent<Image>();
            hImg.raycastTarget = false;
            _gamepadHintText = CreateText("HintText", _gamepadHintPanel.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 12, new Color(0.92f, 0.94f, 0.98f, 0.96f), TextAnchor.MiddleCenter);
            _gamepadHintText.GetComponent<RectTransform>().offsetMin = new Vector2(12f, 0f);
            _gamepadHintText.GetComponent<RectTransform>().offsetMax = new Vector2(-12f, 0f);
            _gamepadHintText.raycastTarget = false;
            _gamepadHintPanel.SetActive(false);
        }

        private void UpdateGamepadPromptStrip()
        {
            // Auto-sync touch overlay with ActiveInputMode unless user toggled manually on desktop
            if (!_touchManualOverride && _touchPanel != null)
            {
                bool wantTouch = TerrariaInput.ActiveMode == ActiveInputMode.Touch;
                if (_touchVisible != wantTouch)
                {
                    _touchVisible = wantTouch;
                    _touchPanel.SetActive(_touchVisible);
                    UpdateTouchBagActionBar();
                }
            }

            if (_gamepadHintPanel == null || _gamepadHintText == null) return;
            bool show = TerrariaInput.IsUsingGamepad;
            if (_gamepadHintPanel.activeSelf != show)
                _gamepadHintPanel.SetActive(show);
            if (!show) return;

            string pConfirm = TerrariaInput.GetPromptLabel(InputActionId.Jump); // A/✕/B
            string pInteract = TerrariaInput.GetPromptLabel(InputActionId.Interact);
            string pUse = TerrariaInput.GetPromptLabel(InputActionId.UseItem);
            string pGrapple = TerrariaInput.GetPromptLabel(InputActionId.Grapple);
            string pPrev = TerrariaInput.GetPromptLabel(InputActionId.HotbarPrev);
            string pNext = TerrariaInput.GetPromptLabel(InputActionId.HotbarNext);
            string pBag = TerrariaInput.GetPromptLabel(InputActionId.Inventory);

            if (_bagOpen || (_shopPanel != null && _shopPanel.activeSelf))
            {
                string confirmBtn = TerrariaInput.GlyphScheme == GamepadGlyphScheme.PlayStation ? "✕" : (TerrariaInput.GlyphScheme == GamepadGlyphScheme.Switch ? "B" : "A");
                string splitBtn = TerrariaInput.GlyphScheme == GamepadGlyphScheme.PlayStation ? "□" : (TerrariaInput.GlyphScheme == GamepadGlyphScheme.Switch ? "Y" : "X");
                string quickBtn = TerrariaInput.GlyphScheme == GamepadGlyphScheme.PlayStation ? "△" : (TerrariaInput.GlyphScheme == GamepadGlyphScheme.Switch ? "X" : "Y");
                _gamepadHintText.text = $"{confirmBtn} 拾取/操作  ·  {splitBtn} 拆分/装备  ·  {quickBtn} 快移/收藏  ·  {pPrev}/{pNext} 切区域  ·  {pInteract} 返回";
            }
            else if (_minimap != null && _minimap.IsFullMapOpen)
            {
                _gamepadHintText.text = $"左摇杆 平移地图  ·  LT/RT 缩放  ·  {pInteract} 关闭全图";
            }
            else
            {
                _gamepadHintText.text = $"{pUse} 使用  ·  {pConfirm} 跳跃  ·  {pInteract} 交互  ·  {pGrapple} 抓钩  ·  {pPrev}/{pNext} 快捷栏  ·  L3 锁敌  ·  R3 智能光标  ·  {pBag} 背包";
            }
        }

        private void UpdateGamepadUiNavigation(float dt)
        {
            bool shopOpen = _shopPanel != null && _shopPanel.activeSelf;
            bool uiActive = TerrariaInput.IsUsingGamepad && (_bagOpen || _openChest != null || shopOpen);

            if (!uiActive)
            {
                if (_gamepadFocusGo != null && _gamepadFocusGo.activeSelf)
                    _gamepadFocusGo.SetActive(false);
                _resourceTooltip?.SetVirtualCursorScreenPosition(null);
                _gpLastNavDir = Vector2Int.zero;
                _gpNavRepeatTimer = 0f;
                return;
            }

            if (TerrariaInput.GetActionDown(InputActionId.UiCancel))
            {
                HandleLayeredEscapeOrBag();
                return;
            }

            // Ensure current region is open
            if (shopOpen)
                _gpFocusRegion = UiFocusRegion.Shop;
            else if (!IsFocusRegionAvailable(_gpFocusRegion))
                _gpFocusRegion = UiFocusRegion.Bag;

            // LB / RB cycles open UI regions
            if (!shopOpen)
            {
                if (TerrariaInput.GetActionDown(InputActionId.UiTabNext))
                    CycleGamepadFocusRegion(1);
                else if (TerrariaInput.GetActionDown(InputActionId.UiTabPrev))
                    CycleGamepadFocusRegion(-1);
            }

            // Directional navigation via Left Stick or D-Pad with 0.28s initial / 0.10s repeat delay
            Vector2Int navDir = ReadGamepadUiNavDirection();
            if (navDir != Vector2Int.zero)
            {
                if (navDir != _gpLastNavDir)
                {
                    StepGamepadFocus(navDir.x, navDir.y);
                    _gpLastNavDir = navDir;
                    _gpNavRepeatTimer = 0.28f;
                }
                else
                {
                    _gpNavRepeatTimer -= dt;
                    if (_gpNavRepeatTimer <= 0f)
                    {
                        StepGamepadFocus(navDir.x, navDir.y);
                        _gpNavRepeatTimer = 0.10f;
                    }
                }
            }
            else
            {
                _gpLastNavDir = Vector2Int.zero;
                _gpNavRepeatTimer = 0f;
            }

            ClampGamepadFocusCoords();
            SyncGamepadFocusVisualAndTooltip();

            if (TerrariaInput.GetActionDown(InputActionId.UiConfirm))
                ExecuteGamepadFocusAction(0);
            else if (TerrariaInput.GetActionDown(InputActionId.UiSplit))
                ExecuteGamepadFocusAction(1);
            else if (TerrariaInput.GetActionDown(InputActionId.UiQuickAction))
                ExecuteGamepadFocusAction(2);
        }

        private static Vector2Int ReadGamepadUiNavDirection()
        {
            var gp = Gamepad.current;
            if (gp == null) return Vector2Int.zero;
            Vector2 v = gp.dpad.ReadValue();
            if (v.sqrMagnitude < 0.25f)
                v = gp.leftStick.ReadValue();
            if (v.sqrMagnitude < 0.25f)
                return Vector2Int.zero;
            if (Mathf.Abs(v.x) >= Mathf.Abs(v.y))
                return new Vector2Int(v.x > 0f ? 1 : -1, 0);
            return new Vector2Int(0, v.y > 0f ? -1 : 1); // row 0 is top
        }

        private bool IsFocusRegionAvailable(UiFocusRegion region)
        {
            switch (region)
            {
                case UiFocusRegion.Bag: return _bagOpen;
                case UiFocusRegion.Chest: return _openChest != null;
                case UiFocusRegion.Crafting: return _bagOpen && _openChest == null;
                case UiFocusRegion.Equip: return _bagOpen;
                case UiFocusRegion.Shop: return _shopPanel != null && _shopPanel.activeSelf;
                default: return false;
            }
        }

        private void CycleGamepadFocusRegion(int dir)
        {
            UiFocusRegion[] order = { UiFocusRegion.Bag, UiFocusRegion.Chest, UiFocusRegion.Crafting, UiFocusRegion.Equip };
            int startIdx = Array.IndexOf(order, _gpFocusRegion);
            if (startIdx < 0) startIdx = 0;
            for (int step = 1; step <= order.Length; step++)
            {
                int idx = ((startIdx + step * dir) % order.Length + order.Length) % order.Length;
                if (IsFocusRegionAvailable(order[idx]))
                {
                    _gpFocusRegion = order[idx];
                    _gpFocusCol = 0;
                    _gpFocusRow = 0;
                    SoundManager.PlayMenu(true);
                    return;
                }
            }
        }

        private void GetRegionGridDims(UiFocusRegion region, out int cols, out int rows)
        {
            switch (region)
            {
                case UiFocusRegion.Bag: cols = 12; rows = 5; break; // 0..9 main/hotbar, 10=coins(rows 1..4), 11=ammo(rows 1..4)
                case UiFocusRegion.Chest: cols = 10; rows = 4; break;
                case UiFocusRegion.Crafting: cols = 6; rows = 3; break;
                case UiFocusRegion.Equip: cols = 3; rows = 8; break;
                case UiFocusRegion.Shop: cols = 7; rows = 2; break;
                default: cols = 10; rows = 5; break;
            }
        }

        private void StepGamepadFocus(int dx, int dy)
        {
            GetRegionGridDims(_gpFocusRegion, out int cols, out int rows);
            _gpFocusCol = ((_gpFocusCol + dx) % cols + cols) % cols;
            _gpFocusRow = ((_gpFocusRow + dy) % rows + rows) % rows;
            if (_gpFocusRegion == UiFocusRegion.Bag && _gpFocusCol >= 10 && _gpFocusRow == 0)
                _gpFocusRow = 1;
            SoundManager.PlayMenu(true);
        }

        private void ClampGamepadFocusCoords()
        {
            GetRegionGridDims(_gpFocusRegion, out int cols, out int rows);
            _gpFocusCol = Mathf.Clamp(_gpFocusCol, 0, cols - 1);
            _gpFocusRow = Mathf.Clamp(_gpFocusRow, 0, rows - 1);
            if (_gpFocusRegion == UiFocusRegion.Bag && _gpFocusCol >= 10 && _gpFocusRow == 0)
                _gpFocusRow = 1;
        }

        private int ResolveFocusedBagSlotIndex()
        {
            if (_gpFocusCol < 10)
                return _gpFocusRow * 10 + _gpFocusCol; // row 0 = hotbar 0..9, rows 1..4 = bag 10..49
            int specRow = Mathf.Clamp(_gpFocusRow - 1, 0, 3);
            return _gpFocusCol == 10 ? InventoryModel.CoinSlotStart + specRow : InventoryModel.AmmoSlotStart + specRow;
        }

        private void SyncGamepadFocusVisualAndTooltip()
        {
            RectTransform targetRt = null;
            InventorySlot? tipSlot = null;

            switch (_gpFocusRegion)
            {
                case UiFocusRegion.Bag:
                {
                    int idx = ResolveFocusedBagSlotIndex();
                    if (idx >= 0 && idx < _slotBg.Length && _slotBg[idx] != null)
                        targetRt = _slotBg[idx].rectTransform;
                    if (_inventory != null) tipSlot = _inventory.GetSlot(idx);
                    break;
                }
                case UiFocusRegion.Chest:
                {
                    int idx = _gpFocusRow * 10 + _gpFocusCol;
                    if (idx >= 0 && idx < _chestSlotBg.Length && _chestSlotBg[idx] != null)
                        targetRt = _chestSlotBg[idx].rectTransform;
                    if (_openChest != null && idx < WorldChest.MaxSlots) tipSlot = _openChest.Items[idx];
                    break;
                }
                case UiFocusRegion.Crafting:
                {
                    int idx = _gpFocusRow * 6 + _gpFocusCol;
                    if (idx >= 0 && idx < _craftBg.Length && _craftBg[idx] != null)
                        targetRt = _craftBg[idx].rectTransform;
                    int absIdx = _recipePage * CraftPageSize + idx;
                    if (_recipeDb != null && absIdx >= 0 && absIdx < _availableRecipes.Count)
                    {
                        var r = _recipeDb.AllRecipes[_availableRecipes[absIdx]];
                        if (r != null)
                            tipSlot = new InventorySlot { itemId = r.result, stack = r.stack };
                    }
                    break;
                }
                case UiFocusRegion.Equip:
                {
                    int flat = _gpFocusCol * InventoryModel.EquipSlotCount + _gpFocusRow;
                    if (flat >= 0 && flat < _equipSlotBg.Length && _equipSlotBg[flat] != null)
                        targetRt = _equipSlotBg[flat].rectTransform;
                    if (_inventory != null) tipSlot = _inventory.GetEquipGridSlot(_gpFocusCol, _gpFocusRow);
                    break;
                }
                case UiFocusRegion.Shop:
                {
                    int idx = _gpFocusRow * 7 + _gpFocusCol;
                    if (idx >= 0 && idx < _shopSlotBg.Length && _shopSlotBg[idx] != null)
                        targetRt = _shopSlotBg[idx].rectTransform;
                    int absIdx = _shopPage * ShopPageSize + idx;
                    if (absIdx >= 0 && absIdx < _currentShopStock.Count)
                        tipSlot = new InventorySlot { itemId = _currentShopStock[absIdx].ItemId, stack = 1 };
                    break;
                }
            }

            if (_gamepadFocusGo != null && _gamepadFocusRt != null && targetRt != null)
            {
                _gamepadFocusGo.SetActive(true);
                _gamepadFocusRt.position = targetRt.position;
                _gamepadFocusRt.sizeDelta = targetRt.rect.size + new Vector2(6f, 6f);
                _gamepadFocusRt.SetAsLastSibling();
                _resourceTooltip?.SetVirtualCursorScreenPosition(targetRt.position);
            }
            else if (_gamepadFocusGo != null)
            {
                _gamepadFocusGo.SetActive(false);
            }

            if (_resourceTooltip != null && _inventory != null)
            {
                if (tipSlot.HasValue && !tipSlot.Value.IsEmpty)
                {
                    var def = _inventory.GetItemDef(tipSlot.Value.itemId);
                    if (def != null)
                        _resourceTooltip.ShowItemTooltip(def, tipSlot.Value.stack, tipSlot.Value.favorited, tipSlot.Value.prefix);
                    else
                        _resourceTooltip.HideTooltip();
                }
                else
                {
                    _resourceTooltip.HideTooltip();
                }
            }
        }

        private void ExecuteGamepadFocusAction(int actionKind)
        {
            if (_inventory == null) return;
            switch (_gpFocusRegion)
            {
                case UiFocusRegion.Bag:
                {
                    int idx = ResolveFocusedBagSlotIndex();
                    if (actionKind == 0) OnSlotClicked(idx);
                    else if (actionKind == 1) OnSlotRightClicked(idx);
                    else
                    {
                        // Y: Quick move to open chest, otherwise toggle favorite
                        var cur = _inventory.GetSlot(idx);
                        if (cur.IsEmpty) return;
                        if (_openChest != null && !cur.favorited)
                        {
                            for (int c = 0; c < WorldChest.MaxSlots; c++)
                            {
                                if (_openChest.Items[c].IsEmpty)
                                {
                                    _openChest.Items[c] = cur;
                                    _inventory.SetSlot(idx, default);
                                    SoundManager.PlayMenu(true);
                                    RefreshSlots();
                                    RefreshChestSlots();
                                    return;
                                }
                            }
                            ShowToast("宝箱已满", 1.2f);
                        }
                        else
                        {
                            _inventory.ToggleFavorite(idx);
                            TriggerSlotPulse(idx);
                            SoundManager.PlayMenu(true);
                            RefreshSlots();
                        }
                    }
                    break;
                }
                case UiFocusRegion.Chest:
                {
                    int idx = _gpFocusRow * 10 + _gpFocusCol;
                    if (actionKind == 0) OnChestSlotClicked(idx);
                    else if (actionKind == 1) TryTakeOneIntoMouse(idx, isChest: true);
                    else if (_openChest != null)
                    {
                        var cCur = _openChest.Items[idx];
                        if (cCur.IsEmpty) return;
                        int rem = _inventory.AddItem(cCur.itemId, cCur.stack, cCur.prefix);
                        if (rem < cCur.stack)
                        {
                            if (rem <= 0) _openChest.Items[idx].Clear();
                            else { cCur.stack = rem; _openChest.Items[idx] = cCur; }
                            SoundManager.PlayMenu(true);
                            RefreshSlots();
                            RefreshChestSlots();
                        }
                    }
                    break;
                }
                case UiFocusRegion.Crafting:
                {
                    int idx = _gpFocusRow * 6 + _gpFocusCol;
                    OnCraftSlotClicked(idx);
                    if (actionKind == 0 || actionKind == 2)
                        CraftSelectedRecipe();
                    break;
                }
                case UiFocusRegion.Equip:
                {
                    if (actionKind == 0) OnEquipSlotClicked(_gpFocusRow, _gpFocusCol);
                    else if (actionKind == 1 || actionKind == 2)
                    {
                        if (_inventory.TryUnequipToMainSlot(_gpFocusRow, _gpFocusCol))
                        {
                            SoundManager.PlayMenu(false);
                            RefreshSlots();
                            RefreshEquipSlots();
                        }
                    }
                    break;
                }
                case UiFocusRegion.Shop:
                {
                    int absIdx = _shopPage * ShopPageSize + (_gpFocusRow * 7 + _gpFocusCol);
                    SelectShopItem(absIdx);
                    if (actionKind == 0 || actionKind == 2)
                        BuySelectedShopItem();
                    break;
                }
            }
        }
    }
}
