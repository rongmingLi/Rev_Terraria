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

        private void ReturnMouseItemOrDrop()
        {
            if (_inventory == null || !_inventory.HasMouseItem) return;
            if (!_inventory.ReturnMouseItemToInventory(out var overflow) && !overflow.IsEmpty)
            {
                var inter = _bootstrap != null ? _bootstrap.ActiveInteraction : null;
                inter?.DropItemFromHand(overflow.itemId, overflow.stack);
            }
            UpdateMouseCarriedFeedback();
        }

        public bool TryDropCarriedItemToWorld()
        {
            if (_inventory == null || !_inventory.HasMouseItem) return false;
            var inter = _bootstrap != null ? _bootstrap.ActiveInteraction : null;
            if (inter == null) return false;

            var held = _inventory.MouseItem;
            if (held.favorited)
            {
                ShowToast("已收藏的物品无法丢弃", 1.2f);
                return true;
            }
            inter.DropItemFromHand(held.itemId, held.stack);
            _inventory.ClearMouseItem();
            _isDraggingSlot = false;
            RefreshSlots();
            RefreshEquipSlots();
            RefreshChestSlots();
            return true;
        }

        private void DropActiveOrHoveredItem()
        {
            var inter = _bootstrap != null ? _bootstrap.ActiveInteraction : null;
            if (_inventory == null || inter == null) return;

            if (_inventory.HasMouseItem)
            {
                TryDropCarriedItemToWorld();
                return;
            }

            int targetIdx = (_bagOpen && _hoveredBagSlotIndex >= 0) ? _hoveredBagSlotIndex : _inventory.SelectedIndex;
            var slot = _inventory.GetSlot(targetIdx);
            if (slot.IsEmpty) return;
            if (slot.favorited) { ShowToast("已收藏的物品无法丢弃", 1.2f); return; }
            inter.DropItemFromHand(slot.itemId, slot.stack);
            _inventory.SetSlot(targetIdx, default);
            RefreshSlots();
        }

        private void ToggleBag()
        {
            _bagOpen = !_bagOpen;
            if (!_bagOpen)
            {
                _rightSplitIndex = -1;
                _touchSelectedBagSlot = -1;
                _swapSourceIndex = -1;
                _swapSourceIsChest = false;
                _swapSourceIsEquip = false;
                _swapEquipColumn = 0;
                _isDraggingSlot = false;
                _hoveredBagSlotIndex = -1;
                ReturnMouseItemOrDrop();
                _resourceTooltip?.HideTooltip();
                CloseChest();
                if (_optionsMenuPanel != null) _optionsMenuPanel.SetActive(false);
            }
            if (_bagPanel != null) _bagPanel.SetActive(_bagOpen);
            if (_craftingPanel != null) _craftingPanel.SetActive(_bagOpen && _openChest == null);
            if (_equipPanel != null) _equipPanel.SetActive(_bagOpen);
            if (_settingsBtnGo != null) _settingsBtnGo.SetActive(_bagOpen);
            UpdateTouchBagActionBar();
            SoundManager.PlayMenu(_bagOpen);
            RefreshSlots();
            RefreshEquipSlots();
        }

        private void LoadSlotBackSprites()
        {
            _spBackDefault = _spriteAssets.LoadSpriteAsset(_catalog, "Inventory_Back", "Assets/Sprites/UI/Inventory_Back.png");
            _spBackSelected = _spriteAssets.LoadSpriteAsset(_catalog, "Inventory_Back14", "Assets/Sprites/UI/Inventory_Back14.png");
            _spBackFavorited = _spriteAssets.LoadSpriteAsset(_catalog, "Inventory_Back10", "Assets/Sprites/UI/Inventory_Back10.png");
            _spBackFavoritedSelected = _spriteAssets.LoadSpriteAsset(_catalog, "Inventory_Back17", "Assets/Sprites/UI/Inventory_Back17.png");
            _spBackEquip = _spriteAssets.LoadSpriteAsset(_catalog, "Inventory_Back3", "Assets/Sprites/UI/Inventory_Back3.png");
            _spBackCraft = _spriteAssets.LoadSpriteAsset(_catalog, "Inventory_Back4", "Assets/Sprites/UI/Inventory_Back4.png");
            _spBackChest = _spriteAssets.LoadSpriteAsset(_catalog, "Inventory_Back5", "Assets/Sprites/UI/Inventory_Back5.png");
            _spBackShop = _spriteAssets.LoadSpriteAsset(_catalog, "Inventory_Back6", "Assets/Sprites/UI/Inventory_Back6.png");
            _spBackTrash = _spriteAssets.LoadSpriteAsset(_catalog, "Inventory_Back7", "Assets/Sprites/UI/Inventory_Back7.png");
            _spPanelBg = _spriteAssets.LoadSlicedSpriteAsset(_catalog, "Chat_Back", "Assets/Sprites/UI/Chat_Back.png", new Vector4(8f, 8f, 8f, 8f));
            _spButtonBg = _spriteAssets.LoadSlicedSpriteAsset(_catalog, "Inventory_Back", "Assets/Sprites/UI/Inventory_Back.png", new Vector4(8f, 8f, 8f, 8f));
            _spGoldBtnBg = _spriteAssets.LoadSlicedSpriteAsset(_catalog, "Inventory_Back9", "Assets/Sprites/UI/Inventory_Back9.png", new Vector4(8f, 8f, 8f, 8f));
            _spTrashIcon = _spriteAssets.LoadSpriteAsset(_catalog, "Trash", "Assets/Sprites/Standalone/Trash.png");
            _spIconInventory = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0xffee35bd", "Assets/Sprites/UI/UI_0xffee35bd.png");
            _spIconSortInv = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x7ae39604", "Assets/Sprites/UI/UI_0x7ae39604.png");
            _spIconCrafting = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x495a0dc1", "Assets/Sprites/UI/UI_0x495a0dc1.png");
            _spIconCraftingSel = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x53053df2", "Assets/Sprites/UI/UI_0x53053df2.png");
            _spIconLootAll = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0xb99c0d31", "Assets/Sprites/UI/UI_0xb99c0d31.png");
            _spIconQuickStack = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x0fbe0f5a", "Assets/Sprites/UI/UI_0x0fbe0f5a.png");
            _spIconDepositAll = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x8ce2d91d", "Assets/Sprites/UI/UI_0x8ce2d91d.png");
            _spIconSortChest = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0xdf41ab13", "Assets/Sprites/UI/UI_0xdf41ab13.png");
            _spIconSettings = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x11486bd0", "Assets/Sprites/UI/UI_0x11486bd0.png");
            _spIconHousing = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x33996138", "Assets/Sprites/UI/UI_0x33996138.png");
            _spIconShop = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0xf1c173ae", "Assets/Sprites/UI/UI_0xf1c173ae.png");
            _spIconShield = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x2d636196", "Assets/Sprites/UI/UI_0x2d636196.png");
            _spIconSave = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0xb98f6ae3", "Assets/Sprites/UI/UI_0xb98f6ae3.png");
            _spIconReload = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x1a50b7ce", "Assets/Sprites/UI/UI_0x1a50b7ce.png");
            _spIconReset = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x03e64688", "Assets/Sprites/UI/UI_0x03e64688.png");
            _spIconTouch = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x06cc406f", "Assets/Sprites/UI/UI_0x06cc406f.png");
            _spIconTime = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x21c812e0", "Assets/Sprites/UI/UI_0x21c812e0.png");
            _spIconPool = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0xeb3fce89", "Assets/Sprites/UI/UI_0xeb3fce89.png");
            _spRecLeft = _spriteAssets.LoadSpriteAsset(_catalog, "RecLeft", "Assets/Sprites/Standalone/RecLeft.png");
            _spRecRight = _spriteAssets.LoadSpriteAsset(_catalog, "RecRight", "Assets/Sprites/Standalone/RecRight.png");
            _spPortraitGuide = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0xc6518b7d", "Assets/Sprites/UI/UI_0xc6518b7d.png");
            _spPortraitMerchant = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x381208f5", "Assets/Sprites/UI/UI_0x381208f5.png");
            _spInfoWatch = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x494cb7d6", "Assets/Sprites/UI/UI_0x494cb7d6.png");
            _spInfoDepth = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0x0eeccd06", "Assets/Sprites/UI/UI_0x0eeccd06.png");
            _spInfoCompass = _spriteAssets.LoadSpriteAsset(_catalog, "UI_0xbccc1116", "Assets/Sprites/UI/UI_0xbccc1116.png");

            // Extra_54.png (102x238, 3x7 grid of 34x34 cells, 32x32 icons): 0=Helmet, 6=Breastplate, 12=Greaves, 11=Accessory
            int[] extra54Indices = { 0, 6, 12, 11 };
            for (int k = 0; k < 4; k++)
            {
                int idx = extra54Indices[k];
                int col = idx % 3;
                int row = idx / 3;
                _spEquipWatermarks[k] = _spriteAssets.LoadSubSpriteAsset(
                    _catalog, "Extra_54", "Assets/Sprites/UI/Extra_54.png", col * 34, row * 34, 32, 32);
            }

            for (int i = 0; i < InventoryModel.MainSlotCount; i++)
                _slotScales[i] = 1f;
        }

        private void TriggerSlotPulse(int index)
        {
            if (index >= 0 && index < InventoryModel.MainSlotCount)
                _slotPulse[index] = 0.22f;
        }

        private void UpdateSlotAnimations(float dt)
        {
            if (_inventory == null) return;
            for (int i = 0; i < InventoryModel.TotalSlotCount; i++)
            {
                if (_slotBg[i] == null) continue;
                float target = (i < InventoryModel.HotbarCount && i != _inventory.SelectedIndex && !_bagOpen) ? 0.86f : 1.0f;
                if (_slotPulse[i] > 0f)
                {
                    _slotPulse[i] = Mathf.Max(0f, _slotPulse[i] - dt);
                    target += (_slotPulse[i] / 0.22f) * 0.18f;
                }
                _slotScales[i] = Mathf.Lerp(_slotScales[i] > 0.1f ? _slotScales[i] : target, target, Mathf.Clamp01(dt * 16f));
                _slotBg[i].rectTransform.localScale = new Vector3(_slotScales[i], _slotScales[i], 1f);
            }
        }

        private void OnSlotClicked(int index)
        {
            if (_inventory == null) return;

            bool altHeld = TerrariaInput.AnyAltHeld();
            bool shiftHeld = TerrariaInput.AnyShiftHeld();

            if (altHeld)
            {
                _inventory.ToggleFavorite(index);
                TriggerSlotPulse(index);
                SoundManager.PlayMenu(true);
                RefreshSlots();
                return;
            }

            if (shiftHeld)
            {
                var cur = _inventory.GetSlot(index);
                if (cur.IsEmpty) return;
                if (cur.favorited)
                {
                    ShowToast("已收藏的物品无法被快捷转移或丢入垃圾桶", 1.4f);
                    return;
                }

                if (_openChest != null)
                {
                    for (int c = 0; c < WorldChest.MaxSlots; c++)
                    {
                        if (_openChest.Items[c].IsEmpty)
                        {
                            _openChest.Items[c] = cur;
                            _inventory.SetSlot(index, default);
                            SoundManager.PlayMenu(true);
                            RefreshSlots();
                            RefreshChestSlots();
                            return;
                        }
                    }
                    ShowToast("宝箱已满", 1.2f);
                }
                else if (_shopPanel != null && _shopPanel.activeSelf)
                {
                    SellSlotToNpcShop(index, cur);
                }
                else
                {
                    _inventory.SetTrashSlot(cur);
                    _inventory.SetSlot(index, default);
                    SoundManager.PlayMenu(false);
                    RefreshSlots();
                }
                return;
            }

            if (!_bagOpen && index < InventoryModel.HotbarCount)
            {
                _inventory.SelectedIndex = index;
                TriggerSlotPulse(index);
                return;
            }

            if (_bagOpen && (_touchVisible || TerrariaInput.IsUsingTouch))
            {
                _touchSelectedBagSlot = index;
                UpdateTouchBagActionBar();
            }

            var target = _inventory.GetSlot(index);
            if (!_inventory.HasMouseItem)
            {
                if (target.IsEmpty)
                {
                    if (index < InventoryModel.HotbarCount)
                    {
                        _inventory.SelectedIndex = index;
                        TriggerSlotPulse(index);
                    }
                    return;
                }
                _inventory.SetMouseItem(target);
                _inventory.SetSlot(index, default);
                if (index < InventoryModel.HotbarCount)
                    _inventory.SelectedIndex = index;
                SoundManager.PlayGrab();
                TriggerSlotPulse(index);
                RefreshSlots();
                RefreshEquipSlots();
                RefreshChestSlots();
                return;
            }

            var mouse = _inventory.MouseItem;
            if (!_inventory.CanSlotAccept(index, mouse.itemId))
            {
                ShowToast("钱币/弹药专槽仅限放入对应物品", 1.4f);
                return;
            }

            if (target.IsEmpty)
            {
                _inventory.SetSlot(index, mouse);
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
                    target.favorited = target.favorited || mouse.favorited;
                    mouse.stack -= add;
                    _inventory.SetSlot(index, target);
                    _inventory.SetMouseItem(mouse.stack > 0 ? mouse : default);
                }
                else
                {
                    _inventory.SetSlot(index, mouse);
                    _inventory.SetMouseItem(target);
                }
            }
            else
            {
                _inventory.SetSlot(index, mouse);
                _inventory.SetMouseItem(target);
            }

            SoundManager.PlayGrab();
            TriggerSlotPulse(index);
            RefreshSlots();
            RefreshEquipSlots();
            RefreshChestSlots();
        }

        private void OnSlotRightClicked(int index)
        {
            if (_inventory == null) return;
            var slot = _inventory.GetSlot(index);
            if (slot.IsEmpty) return;

            if (!_inventory.HasMouseItem && _inventory.GetItemDef(slot.itemId)?.openRewards != null)
            {
                var world = _bootstrap?.WorldController;
                if (world != null && _player != null && _inventory.TryOpenContainer(index, world.World,
                    reward => world.SpawnDrop(reward.itemId, reward.stack, _player.Center, reward.prefix)))
                {
                    SoundManager.PlayMenu(true);
                    TriggerSlotPulse(index);
                    RefreshSlots();
                }
                return;
            }

            // Vanilla right-click: auto-equip armor/accessory/vanity/dye when cursor is empty
            if (!_inventory.HasMouseItem && _inventory.TryAutoEquipFromMainSlot(index, out _))
            {
                SoundManager.PlayMenu(true);
                TriggerSlotPulse(index);
                RefreshSlots();
                RefreshEquipSlots();
                return;
            }

            // Vanilla right-click stack split: take 1 onto Main.mouseItem and start hold-to-accelerate
            if (TryTakeOneIntoMouse(index, isChest: false))
            {
                _rightSplitIndex = index;
                _rightSplitIsChest = false;
                _rightSplitHoldTimer = 0f;
                _rightSplitCooldown = 0.28f;
            }
        }

        private bool TryTakeOneIntoMouse(int index, bool isChest)
        {
            if (_inventory == null) return false;
            InventorySlot slot;
            if (isChest)
            {
                if (_openChest == null || index < 0 || index >= WorldChest.MaxSlots) return false;
                slot = _openChest.Items[index];
            }
            else
            {
                slot = _inventory.GetSlot(index);
            }
            if (slot.IsEmpty) return false;

            var def = _inventory.GetItemDef(slot.itemId);
            int maxStack = def != null && def.maxStack > 0 ? def.maxStack : 9999;

            var mouse = _inventory.MouseItem;
            if (!mouse.IsEmpty && (mouse.itemId != slot.itemId || mouse.prefix != slot.prefix || mouse.stack >= maxStack))
                return false;

            if (mouse.IsEmpty)
                mouse = new InventorySlot { itemId = slot.itemId, stack = 1, prefix = slot.prefix };
            else
                mouse.stack += 1;

            slot.stack -= 1;
            if (slot.stack <= 0) slot.Clear();

            if (isChest)
                _openChest.Items[index] = slot;
            else
                _inventory.SetSlot(index, slot);

            _inventory.SetMouseItem(mouse);
            SoundManager.PlayMenu(true);
            if (!isChest) TriggerSlotPulse(index);
            RefreshSlots();
            if (isChest) RefreshChestSlots();
            return true;
        }

        private void UpdateRightClickSplit(float dt)
        {
            if (_rightSplitIndex < 0) return;
            if (!TerrariaInput.GetMouseButton(1) || !_bagOpen)
            {
                _rightSplitIndex = -1;
                return;
            }

            _rightSplitHoldTimer += dt;
            _rightSplitCooldown -= dt;
            if (_rightSplitCooldown <= 0f)
            {
                int batch = _rightSplitHoldTimer > 1.8f ? 5 : (_rightSplitHoldTimer > 1.0f ? 2 : 1);
                bool anyTaken = false;
                for (int i = 0; i < batch; i++)
                {
                    if (!TryTakeOneIntoMouse(_rightSplitIndex, _rightSplitIsChest))
                        break;
                    anyTaken = true;
                }
                if (!anyTaken)
                {
                    _rightSplitIndex = -1;
                    return;
                }
                // Vanilla RefreshStackSplitCooldown ramp: 0.28s -> 0.03s as hold duration grows
                _rightSplitCooldown = Mathf.Lerp(0.18f, 0.03f, Mathf.Clamp01(_rightSplitHoldTimer / 1.4f));
            }
        }

        private void OnTrashSlotClicked()
        {
            if (_inventory == null) return;
            var trash = _inventory.TrashSlot;
            if (_inventory.HasMouseItem)
            {
                var mouse = _inventory.MouseItem;
                if (mouse.favorited)
                {
                    ShowToast("已收藏的物品无法丢入垃圾桶", 1.4f);
                    return;
                }
                _inventory.SetTrashSlot(mouse);
                _inventory.ClearMouseItem();
                _isDraggingSlot = false;
                SoundManager.PlayMenu(false);
                RefreshSlots();
            }
            else if (!trash.IsEmpty)
            {
                _inventory.SetMouseItem(trash);
                _inventory.SetTrashSlot(default);
                SoundManager.PlayGrab();
                RefreshSlots();
            }
        }

        private void RefreshSlots()
        {
            if (_inventory == null) return;

            for (int i = 0; i < InventoryModel.TotalSlotCount; i++)
            {
                if (_slotBg[i] == null) continue;

                var slot = _inventory.GetSlot(i);
                bool isHotbarSel = i == _inventory.SelectedIndex;
                bool isSwapSel = !_swapSourceIsChest && !_swapSourceIsEquip && i == _swapSourceIndex;

                Sprite backSp = (slot.favorited && isHotbarSel && _spBackFavoritedSelected != null)
                    ? _spBackFavoritedSelected
                    : (slot.favorited && _spBackFavorited != null
                        ? _spBackFavorited
                        : (isHotbarSel && _spBackSelected != null ? _spBackSelected : _spBackDefault));
                if (backSp != null)
                {
                    _slotBg[i].sprite = backSp;
                    _slotBg[i].color = isSwapSel ? SwapSelect : Color.white;
                }
                else
                {
                    _slotBg[i].color = isSwapSel ? SwapSelect : (isHotbarSel ? AmberSelect : SlateSlot);
                }

                if (slot.IsEmpty)
                {
                    _slotIcon[i].enabled = false;
                    _slotCount[i].text = string.Empty;
                }
                else
                {
                    Sprite sp = _catalog != null ? _catalog.GetItemSprite(slot.itemId) : null;
                    _slotIcon[i].sprite = sp;
                    _slotIcon[i].enabled = sp != null;
                    if (slot.stack > 1)
                    {
                        _slotCount[i].text = slot.stack.ToString();
                    }
                    else
                    {
                        var itemDef = _inventory.GetItemDef(slot.itemId);
                        if (itemDef != null && itemDef.useAmmo > 0)
                        {
                            int ammoTotal = _inventory.CountCompatibleAmmo(itemDef, out bool hasEndless);
                            _slotCount[i].text = ammoTotal > 0 ? ammoTotal.ToString() : (hasEndless ? "∞" : "0");
                        }
                        else
                        {
                            _slotCount[i].text = string.Empty;
                        }
                    }
                }
            }

            if (_trashSlotBg != null)
            {
                var trash = _inventory.TrashSlot;
                if (_spBackTrash != null)
                {
                    _trashSlotBg.sprite = _spBackTrash;
                    _trashSlotBg.color = Color.white;
                }
                if (trash.IsEmpty)
                {
                    _trashSlotIcon.sprite = _spTrashIcon;
                    _trashSlotIcon.color = new Color(1f, 1f, 1f, 0.55f);
                    _trashSlotIcon.enabled = _spTrashIcon != null;
                    _trashSlotCount.text = string.Empty;
                }
                else
                {
                    Sprite sp = _catalog != null ? _catalog.GetItemSprite(trash.itemId) : null;
                    _trashSlotIcon.sprite = sp;
                    _trashSlotIcon.color = Color.white;
                    _trashSlotIcon.enabled = sp != null;
                    _trashSlotCount.text = trash.stack > 1 ? trash.stack.ToString() : string.Empty;
                }
            }

            UpdateMouseCarriedFeedback();

            if (_selectedLabel != null)
            {
                var selSlot = _inventory.SelectedSlot;
                var def = _inventory.GetSelectedItemDef();
                if (def == null)
                {
                    _selectedLabel.text = string.Empty;
                }
                else
                {
                    _selectedLabel.text = PrefixUtility.FormatItemName(def, selSlot.prefix);
                }
            }

            if (_bagOpen)
                RefreshCrafting(forceEnvScan: true);
            if (_openChest != null)
                RefreshChestSlots();
        }

        private void UpdateMouseCarriedFeedback()
        {
            if (_resourceTooltip == null || _inventory == null) return;
            InventorySlot held = _inventory.MouseItem;
            Sprite sp = (!held.IsEmpty && _catalog != null) ? _catalog.GetItemSprite(held.itemId) : null;
            _resourceTooltip.SetMouseCarriedItem(sp, held.stack);
        }
    }
}
