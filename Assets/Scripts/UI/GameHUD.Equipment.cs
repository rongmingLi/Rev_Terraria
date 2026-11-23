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

        private void OnEquipSlotClicked(int equipIdx, int column = 0)
        {
            if (_inventory == null) return;
            var current = _inventory.GetEquipGridSlot(column, equipIdx);

            if (!_inventory.HasMouseItem)
            {
                if (current.IsEmpty) return;
                _inventory.SetMouseItem(current);
                _inventory.SetEquipGridSlot(column, equipIdx, default);
                SoundManager.PlayGrab();
                RefreshSlots();
                RefreshEquipSlots();
                return;
            }

            var mouse = _inventory.MouseItem;
            var def = _inventory.GetItemDef(mouse.itemId);
            if (!_inventory.CanEquipAtColumn(column, equipIdx, def) ||
                (equipIdx >= 3 && column != 2 && _inventory.HasEquippedItemInColumn(column, mouse.itemId, equipIdx)))
            {
                ShowToast("类型不匹配或不可重复穿戴同类饰品", 1.5f);
                return;
            }

            _inventory.SetEquipGridSlot(column, equipIdx, mouse);
            _inventory.SetMouseItem(current);
            SoundManager.PlayGrab();
            RefreshSlots();
            RefreshEquipSlots();
        }

        private void RefreshEquipSlots()
        {
            if (_inventory == null) return;
            for (int col = 0; col < EquipColumns; col++)
            {
                for (int i = 0; i < InventoryModel.EquipSlotCount; i++)
                {
                    int flat = col * InventoryModel.EquipSlotCount + i;
                    if (_equipSlotBg[flat] == null) continue;
                    var slot = _inventory.GetEquipGridSlot(col, i);
                    if (_spBackEquip != null) _equipSlotBg[flat].sprite = _spBackEquip;
                    bool isSel = _swapSourceIsEquip && _swapEquipColumn == col && _swapSourceIndex == i;
                    Color baseCol = col == 0 ? Color.white : (col == 1 ? new Color(0.86f, 0.90f, 0.98f, 0.92f) : new Color(0.92f, 0.86f, 0.96f, 0.90f));
                    _equipSlotBg[flat].color = isSel ? SwapSelect : (_spBackEquip != null ? baseCol : SlateSlot);
                    if (slot.IsEmpty)
                    {
                        Sprite wm = col == 0 ? _spEquipWatermarks[Mathf.Min(i, 3)] : null;
                        _equipSlotIcon[flat].sprite = wm;
                        _equipSlotIcon[flat].color = new Color(1f, 1f, 1f, 0.42f);
                        _equipSlotIcon[flat].enabled = wm != null;
                    }
                    else
                    {
                        Sprite sp = _catalog != null ? _catalog.GetItemSprite(slot.itemId) : null;
                        _equipSlotIcon[flat].sprite = sp;
                        _equipSlotIcon[flat].color = Color.white;
                        _equipSlotIcon[flat].enabled = sp != null;
                    }
                }
            }
            if (_equipHeaderText != null)
            {
                int def = _player != null ? _player.GetDefense() : 0;
                _equipHeaderText.text = def.ToString();
            }
            UpdateMouseCarriedFeedback();
        }

        private void BuildEquipPanel(Transform canvasRoot)
        {
            // Vanilla vertical 3-column layout: [Dye | Vanity | Equip] x 8 rows on right edge
            _equipPanel = CreatePanel("EquipPanel", canvasRoot, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-56f, -298f), new Vector2(148f, 384f), Color.clear);
            _equipPanelRt = _equipPanel.GetComponent<RectTransform>();
            if (_spIconShield != null)
            {
                var shGo = new GameObject("DefenseShieldIcon", typeof(RectTransform), typeof(Image));
                shGo.transform.SetParent(_equipPanel.transform, false);
                var shRt = shGo.GetComponent<RectTransform>();
                shRt.anchorMin = new Vector2(0f, 1f);
                shRt.anchorMax = new Vector2(0f, 1f);
                shRt.pivot = new Vector2(0f, 1f);
                shRt.anchoredPosition = new Vector2(8f, -4f);
                shRt.sizeDelta = new Vector2(22f, 22f);
                var shImg = shGo.GetComponent<Image>();
                shImg.sprite = _spIconShield;
                shImg.preserveAspect = true;
                shImg.raycastTarget = false;
            }
            _equipHeaderText = CreateText("EquipHeader", _equipPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(34f, -5f), new Vector2(106f, 20f), 13, TextPrimary, TextAnchor.MiddleLeft);
            _equipHeaderText.text = "0";

            for (int row = 0; row < InventoryModel.EquipSlotCount; row++)
            {
                for (int col = 0; col < EquipColumns; col++)
                {
                    int flat = col * InventoryModel.EquipSlotCount + row;
                    int eqIdx = row;
                    int eqCol = col;
                    float xPos = 8f + (EquipColumns - 1 - col) * 44f; // Dye (col 2) left, Vanity (col 1) mid, Equip (col 0) right
                    float yPos = -32f - row * 44f;
                    var slotGo = CreatePanel($"EquipSlot_{col}_{row}", _equipPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(xPos, yPos), new Vector2(40f, 40f), SlateSlot);
                    _equipSlotBg[flat] = slotGo.GetComponent<Image>();
                    if (_spBackEquip != null) { _equipSlotBg[flat].sprite = _spBackEquip; _equipSlotBg[flat].type = Image.Type.Simple; _equipSlotBg[flat].color = Color.white; }

                    var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                    iconGo.transform.SetParent(slotGo.transform, false);
                    var iconRt = iconGo.GetComponent<RectTransform>();
                    iconRt.anchorMin = new Vector2(0.15f, 0.15f);
                    iconRt.anchorMax = new Vector2(0.85f, 0.85f);
                    iconRt.offsetMin = Vector2.zero;
                    iconRt.offsetMax = Vector2.zero;
                    var iconImg = iconGo.GetComponent<Image>();
                    iconImg.preserveAspect = true;
                    iconImg.raycastTarget = false;
                    iconImg.enabled = false;
                    _equipSlotIcon[flat] = iconImg;

                    var btn = slotGo.AddComponent<Button>();
                    btn.targetGraphic = _equipSlotBg[flat];
                    btn.onClick.AddListener(() => OnEquipSlotClicked(eqIdx, eqCol));

                    var eqTrig = slotGo.GetComponent<EventTrigger>() ?? slotGo.AddComponent<EventTrigger>();
                    var eqRight = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
                    eqRight.callback.AddListener(ev =>
                    {
                        if (ev is PointerEventData ped && ped.button == PointerEventData.InputButton.Right &&
                            _inventory != null && _inventory.TryUnequipToMainSlot(eqIdx, eqCol))
                        {
                            SoundManager.PlayMenu(false);
                            RefreshSlots();
                            RefreshEquipSlots();
                        }
                    });
                    eqTrig.triggers.Add(eqRight);

                    BindTooltipEvents(slotGo, () =>
                    {
                        var slot = _inventory != null ? _inventory.GetEquipGridSlot(eqCol, eqIdx) : default(InventorySlot);
                        return slot.IsEmpty ? null : (_inventory.GetItemDef(slot.itemId), slot.stack, false, slot.prefix);
                    });
                }
            }
            _equipPanel.SetActive(false);
        }
    }
}
