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

        private void BuildCanvas()
        {
            var canvasGo = new GameObject("GameHUDCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            _canvasRoot = canvasGo.transform;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // Ensure EventSystem exists for clicks/hover checks
            if (EventSystem.current == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<InputSystemUIInputModule>();
            }

            // 1. Top-Left Hotbar (slots 0..9) + Selected Item Label centered above Hotbar (vanilla PC layout)
            _selectedLabel = CreateText("SelectedItemText", canvasGo.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -2f), new Vector2(516f, 18f), 13, TextPrimary, TextAnchor.MiddleCenter);

            var hotbarPanel = CreatePanel("HotbarPanel", canvasGo.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -20f), new Vector2(636f, 64f), Color.clear);
            for (int i = 0; i < InventoryModel.HotbarCount; i++)
                CreateSlotWidget(i, hotbarPanel.transform, new Vector2(8f + i * 52f, -8f), i == 9 ? "0" : (i + 1).ToString());

            // Small vanilla-styled slot toggle button next to slot 0 for mouse/touch inventory toggle (alongside Esc)
            var bagToggleGo = CreatePanel("BagToggleSlot", hotbarPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(532f, -10f), new Vector2(44f, 44f), SlateSlot);
            var bagToggleImg = bagToggleGo.GetComponent<Image>();
            if (_spBackDefault != null) { bagToggleImg.sprite = _spBackDefault; bagToggleImg.type = Image.Type.Simple; bagToggleImg.color = Color.white; }
            var bagToggleBtn = bagToggleGo.AddComponent<Button>();
            bagToggleBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            bagToggleBtn.targetGraphic = bagToggleImg;
            bagToggleBtn.onClick.AddListener(ToggleBag);

            // Vanilla Hotbar Lock toggle next to Bag Toggle
            var lockGo = CreatePanel("HotbarLockSlot", hotbarPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(580f, -14f), new Vector2(36f, 36f), SlateSlot);
            _hotbarLockBg = lockGo.GetComponent<Image>();
            if (_spBackDefault != null) { _hotbarLockBg.sprite = _spBackDefault; _hotbarLockBg.type = Image.Type.Simple; _hotbarLockBg.color = new Color(0.85f, 0.88f, 0.96f, 0.88f); }
            var lockBtn = lockGo.AddComponent<Button>();
            lockBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            lockBtn.targetGraphic = _hotbarLockBg;
            lockBtn.onClick.AddListener(() =>
            {
                if (_inventory == null) return;
                _inventory.HotbarLocked = !_inventory.HotbarLocked;
                if (_hotbarLockText != null)
                    _hotbarLockText.text = _inventory.HotbarLocked ? "锁" : "开";
                if (_hotbarLockBg != null)
                    _hotbarLockBg.color = _inventory.HotbarLocked ? AmberSelect : new Color(0.85f, 0.88f, 0.96f, 0.88f);
                SoundManager.PlayMenu(_inventory.HotbarLocked);
                ShowToast(_inventory.HotbarLocked ? "快捷栏已锁定" : "快捷栏已解锁", 1.2f);
            });
            _hotbarLockText = CreateText("LockLbl", lockGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 11, TextPrimary, TextAnchor.MiddleCenter);
            _hotbarLockText.GetComponent<RectTransform>().offsetMin = Vector2.zero;
            _hotbarLockText.GetComponent<RectTransform>().offsetMax = Vector2.zero;
            _hotbarLockText.text = "开";
            _hotbarLockText.raycastTarget = false;
            if (_spIconInventory != null)
            {
                var btIconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                btIconGo.transform.SetParent(bagToggleGo.transform, false);
                var btIconRt = btIconGo.GetComponent<RectTransform>();
                btIconRt.anchorMin = new Vector2(0.16f, 0.16f);
                btIconRt.anchorMax = new Vector2(0.84f, 0.84f);
                btIconRt.offsetMin = Vector2.zero;
                btIconRt.offsetMax = Vector2.zero;
                var btIcon = btIconGo.GetComponent<Image>();
                btIcon.sprite = _spIconInventory;
                btIcon.preserveAspect = true;
                btIcon.raycastTarget = false;
            }
            else
            {
                var bagToggleLbl = CreateText("Label", bagToggleGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 11, TextPrimary, TextAnchor.MiddleCenter);
                bagToggleLbl.GetComponent<RectTransform>().offsetMin = Vector2.zero;
                bagToggleLbl.GetComponent<RectTransform>().offsetMax = Vector2.zero;
                bagToggleLbl.text = "背包";
                bagToggleLbl.raycastTarget = false;
            }

            // 2. Top-Left Expandable Bag Panel (slots 10..49 + Coins 50..53 + Ammo 54..57 + Sort + Trash slot)
            _bagPanel = CreatePanel("BagPanel", canvasGo.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -92f), new Vector2(648f, 276f), Color.clear);
            for (int row = 0; row < 4; row++)
            {
                for (int col = 0; col < 10; col++)
                {
                    int idx = 10 + row * 10 + col;
                    CreateSlotWidget(idx, _bagPanel.transform, new Vector2(8f + col * 52f, -8f - row * 52f), null);
                }
                // Coins (50..53) and Ammo (54..57) 2x4 column
                CreateSlotWidget(InventoryModel.CoinSlotStart + row, _bagPanel.transform, new Vector2(536f, -8f - row * 52f), "币");
                CreateSlotWidget(InventoryModel.AmmoSlotStart + row, _bagPanel.transform, new Vector2(588f, -8f - row * 52f), "弹");
            }
            CreateActionButton("SortBagBtn", _bagPanel.transform, new Vector2(8f, -220f), new Vector2(104f, 40f), "整理", () =>
            {
                _inventory?.SortMainInventory();
                SoundManager.PlayMenu(true);
                RefreshSlots();
            }, _spIconSortInv);

            var trashGo = CreatePanel("TrashSlot", _bagPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(476f, -220f), new Vector2(48f, 48f), SlateSlot);
            _trashSlotBg = trashGo.GetComponent<Image>();
            if (_spBackTrash != null) { _trashSlotBg.sprite = _spBackTrash; _trashSlotBg.type = Image.Type.Simple; _trashSlotBg.color = Color.white; }
            var trashBtn = trashGo.AddComponent<Button>();
            trashBtn.targetGraphic = _trashSlotBg;
            trashBtn.onClick.AddListener(OnTrashSlotClicked);
            var trashTrig = trashGo.AddComponent<EventTrigger>();
            var trashDrop = new EventTrigger.Entry { eventID = EventTriggerType.Drop };
            trashDrop.callback.AddListener(_ => OnTrashSlotClicked());
            var trashRight = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            trashRight.callback.AddListener(ev =>
            {
                if (ev is PointerEventData ped && ped.button == PointerEventData.InputButton.Right && _inventory != null && !_inventory.TrashSlot.IsEmpty)
                {
                    _inventory.SetTrashSlot(default);
                    SoundManager.PlayMenu(false);
                    RefreshSlots();
                }
            });
            trashTrig.triggers.Add(trashDrop);
            trashTrig.triggers.Add(trashRight);

            var tIconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            tIconGo.transform.SetParent(trashGo.transform, false);
            var tIconRt = tIconGo.GetComponent<RectTransform>();
            tIconRt.anchorMin = new Vector2(0.18f, 0.18f);
            tIconRt.anchorMax = new Vector2(0.82f, 0.82f);
            tIconRt.offsetMin = Vector2.zero;
            tIconRt.offsetMax = Vector2.zero;
            _trashSlotIcon = tIconGo.GetComponent<Image>();
            _trashSlotIcon.preserveAspect = true;
            _trashSlotIcon.raycastTarget = false;
            _trashSlotCount = CreateText("Count", trashGo.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(4f, 2f), new Vector2(-8f, 18f), 12, TextPrimary, TextAnchor.LowerRight);
            _trashSlotCount.raycastTarget = false;
            _bagPanel.SetActive(false);

            // 2b. Crafting Panel (below BagPanel when open)
            BuildCraftingPanel(canvasGo.transform);

            // 2c. Chest Container Panel (right of BagPanel when open)
            BuildChestPanel(canvasGo.transform);

            // 2d. Equipment & Accessory Panel (right side under minimap when bag is open)
            BuildEquipPanel(canvasGo.transform);

            // 3a. Vanilla DrawInterface_28_InfoAccs: Watch (InfoIcon_0) + Compass (InfoIcon_4) + DepthMeter (InfoIcon_3)
            var infoRoot = CreatePanel("InfoAccsRoot", canvasGo.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-56f, -235f), new Vector2(210f, 60f), Color.clear);
            _infoRootRt = infoRoot.GetComponent<RectTransform>();

            if (_spInfoWatch != null)
            {
                var wGo = new GameObject("WatchIcon", typeof(RectTransform), typeof(Image));
                wGo.transform.SetParent(infoRoot.transform, false);
                var wRt = wGo.GetComponent<RectTransform>();
                wRt.anchorMin = new Vector2(1f, 1f);
                wRt.anchorMax = new Vector2(1f, 1f);
                wRt.pivot = new Vector2(1f, 1f);
                wRt.anchoredPosition = new Vector2(-164f, -2f);
                wRt.sizeDelta = new Vector2(14f, 14f);
                var wImg = wGo.GetComponent<Image>();
                wImg.sprite = _spInfoWatch;
                wImg.preserveAspect = true;
                wImg.raycastTarget = false;
            }
            _statusLabel = CreateText("InfoAccsText", infoRoot.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(50f, 0f), new Vector2(160f, 18f), 12, TextPrimary, TextAnchor.MiddleRight);
            _statusLabel.raycastTarget = false;

            if (_spInfoCompass != null)
            {
                var cGo = new GameObject("CompassIcon", typeof(RectTransform), typeof(Image));
                cGo.transform.SetParent(infoRoot.transform, false);
                var cRt = cGo.GetComponent<RectTransform>();
                cRt.anchorMin = new Vector2(1f, 1f);
                cRt.anchorMax = new Vector2(1f, 1f);
                cRt.pivot = new Vector2(1f, 1f);
                cRt.anchoredPosition = new Vector2(-164f, -21f);
                cRt.sizeDelta = new Vector2(14f, 14f);
                var cImg = cGo.GetComponent<Image>();
                cImg.sprite = _spInfoCompass;
                cImg.preserveAspect = true;
                cImg.raycastTarget = false;
            }
            _infoCoordLabel = CreateText("InfoCoordText", infoRoot.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(50f, -19f), new Vector2(160f, 18f), 12, TextPrimary, TextAnchor.MiddleRight);
            _infoCoordLabel.raycastTarget = false;

            if (_spInfoDepth != null)
            {
                var dGo = new GameObject("DepthIcon", typeof(RectTransform), typeof(Image));
                dGo.transform.SetParent(infoRoot.transform, false);
                var dRt = dGo.GetComponent<RectTransform>();
                dRt.anchorMin = new Vector2(1f, 1f);
                dRt.anchorMax = new Vector2(1f, 1f);
                dRt.pivot = new Vector2(1f, 1f);
                dRt.anchoredPosition = new Vector2(-164f, -39f);
                dRt.sizeDelta = new Vector2(14f, 14f);
                var dImg = dGo.GetComponent<Image>();
                dImg.sprite = _spInfoDepth;
                dImg.preserveAspect = true;
                dImg.raycastTarget = false;
            }
            _infoBiomeLabel = CreateText("InfoBiomeText", infoRoot.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(50f, -37f), new Vector2(160f, 18f), 12, TextPrimary, TextAnchor.MiddleRight);
            _infoBiomeLabel.raycastTarget = false;

            // 3a-2. Vanilla Buff / Debuff Bar (Main.DrawInterface_26_Buffs): 11 icons per row x 2 rows
            var buffBarGo = CreatePanel("BuffBarRoot", canvasGo.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -82f), new Vector2(400f, 96f), Color.clear);
            _buffBarRt = buffBarGo.GetComponent<RectTransform>();
            for (int i = 0; i < PlayerController2D.MaxBuffs; i++)
            {
                int col = i % 11;
                int row = i / 11;
                int captured = i;
                var slotGo = new GameObject($"BuffSlot_{i}", typeof(RectTransform), typeof(Image));
                slotGo.transform.SetParent(buffBarGo.transform, false);
                var rt = slotGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(col * 36f, -row * 48f);
                rt.sizeDelta = new Vector2(32f, 32f);
                var img = slotGo.GetComponent<Image>();
                img.preserveAspect = true;
                _buffSlotGo[i] = slotGo;
                _buffSlotIcon[i] = img;

                var timerTxt = CreateText("Time", slotGo.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(-4f, -1f), new Vector2(8f, 14f), 10, TextPrimary, TextAnchor.MiddleCenter);
                timerTxt.raycastTarget = false;
                _buffSlotText[i] = timerTxt;

                // Hover tooltip (Buffs.json) + right-click to cancel non-debuff buffs
                var trig = slotGo.AddComponent<EventTrigger>();
                var bEnter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                bEnter.callback.AddListener(_ =>
                {
                    if (_player != null && _resourceTooltip != null && _player.BuffType[captured] > 0)
                        _resourceTooltip.ShowBuffTooltip(_player.BuffType[captured], _player.BuffTime[captured]);
                });
                var bExit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                bExit.callback.AddListener(_ => _resourceTooltip?.HideTooltip());
                var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
                click.callback.AddListener(ev =>
                {
                    if (ev is PointerEventData ped && ped.button == PointerEventData.InputButton.Right)
                    {
                        _player?.ClearBuff(captured);
                        _resourceTooltip?.HideTooltip();
                    }
                });
                trig.triggers.Add(bEnter);
                trig.triggers.Add(bExit);
                trig.triggers.Add(click);

                slotGo.SetActive(false);
            }

            // 3b. Vanilla DrawInterface_29_SettingsButton: Bottom-right "设置" button (visible when inventory is open)
            _settingsBtnGo = CreatePanel("SettingsButton", canvasGo.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-16f, 16f), new Vector2(104f, 38f), SlateButton);
            var setBtnImg = _settingsBtnGo.GetComponent<Image>();
            if (_spButtonBg != null) { setBtnImg.sprite = _spButtonBg; setBtnImg.type = Image.Type.Sliced; setBtnImg.color = Color.white; }
            var setBtn = _settingsBtnGo.AddComponent<Button>();
            setBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            setBtn.targetGraphic = setBtnImg;
            setBtn.onClick.AddListener(() =>
            {
                if (_optionsMenuPanel != null)
                {
                    bool next = !_optionsMenuPanel.activeSelf;
                    _optionsMenuPanel.SetActive(next);
                    SoundManager.PlayMenu(next);
                }
            });
            if (_spIconSettings != null)
            {
                var sIconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                sIconGo.transform.SetParent(_settingsBtnGo.transform, false);
                var sIconRt = sIconGo.GetComponent<RectTransform>();
                sIconRt.anchorMin = new Vector2(0f, 0.5f);
                sIconRt.anchorMax = new Vector2(0f, 0.5f);
                sIconRt.pivot = new Vector2(0f, 0.5f);
                sIconRt.anchoredPosition = new Vector2(8f, 0f);
                sIconRt.sizeDelta = new Vector2(22f, 22f);
                var sIcon = sIconGo.GetComponent<Image>();
                sIcon.sprite = _spIconSettings;
                sIcon.preserveAspect = true;
                sIcon.raycastTarget = false;
            }
            var setBtnLabel = CreateText("Label", _settingsBtnGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 13, AmberSelect, TextAnchor.MiddleCenter);
            setBtnLabel.GetComponent<RectTransform>().offsetMin = new Vector2(_spIconSettings != null ? 24f : 0f, 0f);
            setBtnLabel.GetComponent<RectTransform>().offsetMax = Vector2.zero;
            setBtnLabel.text = "设置";
            setBtnLabel.raycastTarget = false;
            _settingsBtnGo.SetActive(false);

            // 3c. Vanilla DrawInterface_11_IngameOptionsMenu: Centered Settings Modal
            BuildIngameOptionsMenu(canvasGo.transform);

            // 4. Toast Banner (top-center) & Vanilla-style Bottom-Left Multi-line Chat/Status Feed
            _toastLabel = CreateText("ToastText", canvasGo.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-200f, -16f), new Vector2(400f, 28f), 15, AmberSelect, TextAnchor.MiddleCenter);
            _toastLabel.supportRichText = true;
            _toastLabel.gameObject.SetActive(false);

            for (int i = 0; i < MaxVanillaChatLines; i++)
            {
                var lineLbl = CreateText($"VanillaChatLine_{i}", canvasGo.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 92f + i * 24f), new Vector2(640f, 24f), 15, VanillaChatColors.WorldEvent, TextAnchor.MiddleLeft);
                lineLbl.supportRichText = true;
                lineLbl.fontStyle = FontStyle.Bold;
                var outline = lineLbl.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0f, 0f, 0f, 0.92f);
                outline.effectDistance = new Vector2(1.4f, -1.4f);
                lineLbl.raycastTarget = false;
                lineLbl.gameObject.SetActive(false);
                _chatSlotLabels[i] = lineLbl;
            }

            // 4b. Vanilla Centered Death Overlay ("你被杀死了……" + death reason + respawn countdown)
            _deathOverlayPanel = new GameObject("VanillaDeathOverlay", typeof(RectTransform));
            _deathOverlayPanel.transform.SetParent(canvasGo.transform, false);
            var doRt = _deathOverlayPanel.GetComponent<RectTransform>();
            doRt.anchorMin = new Vector2(0.5f, 0.5f);
            doRt.anchorMax = new Vector2(0.5f, 0.5f);
            doRt.pivot = new Vector2(0.5f, 0.5f);
            doRt.anchoredPosition = new Vector2(0f, 24f);
            doRt.sizeDelta = new Vector2(680f, 170f);

            _deathTitleText = CreateText("DeathTitle", _deathOverlayPanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-340f, 0f), new Vector2(680f, 64f), 46, new Color(0.90f, 0.14f, 0.14f, 1f), TextAnchor.MiddleCenter);
            _deathTitleText.fontStyle = FontStyle.Bold;
            _deathTitleText.raycastTarget = false;
            var dtOut = _deathTitleText.gameObject.AddComponent<Outline>();
            dtOut.effectColor = new Color(0f, 0f, 0f, 0.95f);
            dtOut.effectDistance = new Vector2(2.4f, -2.4f);

            _deathReasonText = CreateText("DeathReason", _deathOverlayPanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-340f, -68f), new Vector2(680f, 32f), 18, new Color(1f, 0.85f, 0.85f, 0.96f), TextAnchor.MiddleCenter);
            _deathReasonText.fontStyle = FontStyle.Bold;
            _deathReasonText.raycastTarget = false;
            var drOut = _deathReasonText.gameObject.AddComponent<Outline>();
            drOut.effectColor = new Color(0f, 0f, 0f, 0.92f);
            drOut.effectDistance = new Vector2(1.5f, -1.5f);

            _deathRespawnText = CreateText("DeathRespawn", _deathOverlayPanel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-120f, -106f), new Vector2(240f, 48f), 32, new Color(0.95f, 0.95f, 0.95f, 0.95f), TextAnchor.MiddleCenter);
            _deathRespawnText.fontStyle = FontStyle.Bold;
            _deathRespawnText.raycastTarget = false;
            var dcOut = _deathRespawnText.gameObject.AddComponent<Outline>();
            dcOut.effectColor = new Color(0f, 0f, 0f, 0.95f);
            dcOut.effectDistance = new Vector2(2.0f, -2.0f);

            _deathOverlayPanel.SetActive(false);

            // 5. Bottom Mobile Virtual Controls
            BuildTouchControls(canvasGo.transform);

            // 6. Town NPC Dialogue & Housing Check Panel
            BuildNpcPanel(canvasGo.transform);

            // 7. Boss Health Bar & Invasion Progress Bar
            BuildBossBar(canvasGo.transform);
            BuildInvasionBar(canvasGo.transform);

            // 8. Gamepad UI Focus Frame & Dynamic Glyph Prompt Strip (Stage 2)
            BuildGamepadUiOverlays(canvasGo.transform);
        }

        private void CreateSlotWidget(int index, Transform parent, Vector2 pos, string keyHint)
        {
            var slotGo = new GameObject($"Slot_{index}");
            slotGo.transform.SetParent(parent, false);
            var rt = slotGo.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(48f, 48f);

            var bg = slotGo.AddComponent<Image>();
            bg.color = SlateSlot;
            _slotBg[index] = bg;

            var btn = slotGo.AddComponent<Button>();
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.targetGraphic = bg;
            int captured = index;
            btn.onClick.AddListener(() => OnSlotClicked(captured));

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
            _slotIcon[index] = icon;

            var countTxt = CreateText("Count", slotGo.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(4f, 2f), new Vector2(-8f, 18f), 12, TextPrimary, TextAnchor.LowerRight);
            countTxt.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            countTxt.GetComponent<RectTransform>().offsetMax = new Vector2(-4f, 20f);
            countTxt.raycastTarget = false;
            _slotCount[index] = countTxt;

            if (!string.IsNullOrEmpty(keyHint))
            {
                var hint = CreateText("Key", slotGo.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -2f), new Vector2(20f, 14f), 10, TextMuted, TextAnchor.UpperLeft);
                hint.text = keyHint;
                hint.raycastTarget = false;
            }

            BindTooltipEvents(slotGo, () =>
            {
                var slot = _inventory != null ? _inventory.GetSlot(captured) : default(InventorySlot);
                return slot.IsEmpty ? null : (_inventory.GetItemDef(slot.itemId), slot.stack, slot.favorited, slot.prefix);
            }, () => OnSlotRightClicked(captured));

            BindSlotDragDrop(slotGo,
                bagSlotIdx: captured,
                onBeginDrag: () =>
                {
                    if (_inventory == null || _inventory.GetSlot(captured).IsEmpty || _inventory.HasMouseItem) return;
                    if (!_bagOpen && _inventory.HotbarLocked && captured < InventoryModel.HotbarCount) return;
                    if (!_bagOpen && captured < InventoryModel.HotbarCount) return;
                    var s = _inventory.GetSlot(captured);
                    _inventory.SetMouseItem(s);
                    _inventory.SetSlot(captured, default);
                    _isDraggingSlot = true;
                    SoundManager.PlayGrab();
                    RefreshSlots();
                },
                onDrop: () =>
                {
                    if (_inventory != null && _inventory.HasMouseItem)
                        OnSlotClicked(captured);
                    _isDraggingSlot = false;
                });
        }

        private void BindSlotDragDrop(GameObject targetGo, Action onBeginDrag, Action onDrop, int bagSlotIdx = -1)
        {
            var trig = targetGo.GetComponent<EventTrigger>() ?? targetGo.AddComponent<EventTrigger>();
            if (bagSlotIdx >= 0)
            {
                var hEnter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                hEnter.callback.AddListener(_ => _hoveredBagSlotIndex = bagSlotIdx);
                var hExit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                hExit.callback.AddListener(_ => { if (_hoveredBagSlotIndex == bagSlotIdx) _hoveredBagSlotIndex = -1; });
                trig.triggers.Add(hEnter);
                trig.triggers.Add(hExit);
            }

            if (onBeginDrag != null)
            {
                var bDrag = new EventTrigger.Entry { eventID = EventTriggerType.BeginDrag };
                bDrag.callback.AddListener(_ => onBeginDrag());
                trig.triggers.Add(bDrag);
            }

            if (onDrop != null)
            {
                var dDrop = new EventTrigger.Entry { eventID = EventTriggerType.Drop };
                dDrop.callback.AddListener(_ => onDrop());
                trig.triggers.Add(dDrop);
            }

            var eDrag = new EventTrigger.Entry { eventID = EventTriggerType.EndDrag };
            eDrag.callback.AddListener(ev =>
            {
                if (!_isDraggingSlot) return;
                _isDraggingSlot = false;
                if (ev is PointerEventData ped && ped.pointerCurrentRaycast.gameObject == null)
                    DropActiveOrHoveredItem();
            });
            trig.triggers.Add(eDrag);
        }

        private void BindTooltipEvents(GameObject targetGo, Func<(ItemDefinition def, int stack, bool favorited)?> getter, Action onRightClick = null)
        {
            BindTooltipEvents(targetGo, () =>
            {
                var v = getter();
                return v.HasValue ? (v.Value.def, v.Value.stack, v.Value.favorited, (byte)0) : ((ItemDefinition, int, bool, byte)?)null;
            }, onRightClick);
        }

        private void BindTooltipEvents(GameObject targetGo, Func<(ItemDefinition def, int stack, bool favorited, byte prefix)?> getter, Action onRightClick = null)
        {
            var trig = targetGo.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ =>
            {
                if (_resourceTooltip == null) return;
                var info = getter();
                if (info.HasValue && info.Value.def != null)
                    _resourceTooltip.ShowItemTooltip(info.Value.def, info.Value.stack, info.Value.favorited, info.Value.prefix);
                else
                    _resourceTooltip.HideTooltip();
            });
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => _resourceTooltip?.HideTooltip());
            trig.triggers.Add(enter);
            trig.triggers.Add(exit);

            if (onRightClick != null)
            {
                var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
                click.callback.AddListener(ev =>
                {
                    if (ev is PointerEventData ped && ped.button == PointerEventData.InputButton.Right)
                        onRightClick();
                });
                trig.triggers.Add(click);
            }
        }

        private GameObject CreatePanel(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            if (color.a > 0.01f && size.x >= 60f && size.y >= 60f && _spPanelBg != null)
            {
                img.sprite = _spPanelBg;
                img.type = Image.Type.Sliced;
                img.color = new Color(0.75f, 0.80f, 0.94f, 0.96f);
            }
            else
            {
                img.color = color;
            }
            return go;
        }

        private Text CreateText(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, int fontSize, Color color, TextAnchor align)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(anchorMin.x, anchorMax.y);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var txt = go.AddComponent<Text>();
            txt.font = _font;
            txt.fontSize = fontSize;
            txt.color = color;
            txt.alignment = align;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;

            var ol = go.AddComponent<Outline>();
            ol.effectColor = new Color(0f, 0f, 0f, 0.85f);
            ol.effectDistance = new Vector2(1f, -1f);
            return txt;
        }

        private void CreateActionButton(string name, Transform parent, Vector2 pos, Vector2 size, string label, UnityAction onClick, Sprite icon = null)
        {
            var go = CreatePanel(name, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, size, SlateButton);
            var bg = go.GetComponent<Image>();
            if (_spButtonBg != null)
            {
                bg.sprite = _spButtonBg;
                bg.type = Image.Type.Sliced;
                bg.color = Color.white;
            }
            var btn = go.AddComponent<Button>();
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.targetGraphic = bg;
            btn.onClick.AddListener(onClick);

            if (icon != null)
            {
                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(go.transform, false);
                var iRt = iconGo.GetComponent<RectTransform>();
                if (string.IsNullOrEmpty(label))
                {
                    iRt.anchorMin = new Vector2(0.18f, 0.18f);
                    iRt.anchorMax = new Vector2(0.82f, 0.82f);
                    iRt.offsetMin = Vector2.zero;
                    iRt.offsetMax = Vector2.zero;
                }
                else
                {
                    iRt.anchorMin = new Vector2(0f, 0.5f);
                    iRt.anchorMax = new Vector2(0f, 0.5f);
                    iRt.pivot = new Vector2(0f, 0.5f);
                    iRt.anchoredPosition = new Vector2(6f, 0f);
                    float s = Mathf.Min(size.y - 8f, 24f);
                    iRt.sizeDelta = new Vector2(s, s);
                }
                var iImg = iconGo.GetComponent<Image>();
                iImg.sprite = icon;
                iImg.preserveAspect = true;
                iImg.raycastTarget = false;
            }

            if (!string.IsNullOrEmpty(label))
            {
                var txt = CreateText("Label", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 12, TextPrimary, TextAnchor.MiddleCenter);
                var rt = txt.GetComponent<RectTransform>();
                rt.offsetMin = new Vector2(icon != null ? 26f : 0f, 0f);
                rt.offsetMax = Vector2.zero;
                txt.text = label;
                txt.raycastTarget = false;
                var ol = txt.gameObject.AddComponent<Outline>();
                ol.effectColor = new Color(0f, 0f, 0f, 0.85f);
                ol.effectDistance = new Vector2(1f, -1f);
            }
        }

        private void CreateHoldButton(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, string label, Action onDown, Action onUp)
        {
            var go = CreatePanel(name, parent, anchor, anchor, pos, size, SlateButton);
            var bg = go.GetComponent<Image>();
            if (_spButtonBg != null)
            {
                bg.sprite = _spButtonBg;
                bg.type = Image.Type.Sliced;
                bg.color = new Color(1f, 1f, 1f, 0.88f);
            }
            var txt = CreateText("Label", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 16, TextPrimary, TextAnchor.MiddleCenter);
            var rt = txt.GetComponent<RectTransform>();
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            txt.text = label;
            txt.raycastTarget = false;

            var trigger = go.AddComponent<EventTrigger>();
            var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            down.callback.AddListener(_ => onDown?.Invoke());
            trigger.triggers.Add(down);

            var up = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
            up.callback.AddListener(_ => onUp?.Invoke());
            trigger.triggers.Add(up);

            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => onUp?.Invoke());
            trigger.triggers.Add(exit);
        }

        private static Font ResolveFont()
        {
            Font dynamic = Font.CreateDynamicFontFromOSFont(
                new[] { "PingFang SC", "Microsoft YaHei", "Noto Sans CJK SC", "Arial Unicode MS", "Arial" }, 16);
            if (dynamic != null) return dynamic;
            return Resources.GetBuiltinResource<Font>("Arial.ttf");
        }
    }
}
