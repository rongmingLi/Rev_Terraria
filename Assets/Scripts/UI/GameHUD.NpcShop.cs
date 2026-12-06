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

        private void BuildNpcPanel(Transform canvasRoot)
        {
            _npcPanel = CreatePanel("NpcDialoguePanel", canvasRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(560f, 184f), SlateDark);

            var portGo = CreatePanel("NpcPortraitBg", _npcPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -16f), new Vector2(64f, 64f), SlateSlot);
            var portBgImg = portGo.GetComponent<Image>();
            if (_spBackDefault != null) { portBgImg.sprite = _spBackDefault; portBgImg.type = Image.Type.Simple; portBgImg.color = Color.white; }
            var portIconGo = new GameObject("Portrait", typeof(RectTransform), typeof(Image));
            portIconGo.transform.SetParent(portGo.transform, false);
            var portRt = portIconGo.GetComponent<RectTransform>();
            portRt.anchorMin = new Vector2(0.08f, 0.08f);
            portRt.anchorMax = new Vector2(0.92f, 0.92f);
            portRt.offsetMin = Vector2.zero;
            portRt.offsetMax = Vector2.zero;
            _npcPortraitImg = portIconGo.GetComponent<Image>();
            _npcPortraitImg.preserveAspect = true;
            _npcPortraitImg.raycastTarget = false;

            _npcTitleText = CreateText("NpcTitle", _npcPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(88f, -16f), new Vector2(456f, 24f), 14, AmberSelect, TextAnchor.MiddleLeft);
            _npcTitleText.fontStyle = FontStyle.Bold;
            _npcTitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _npcTitleText.verticalOverflow = VerticalWrapMode.Truncate;

            _npcBodyText = CreateText("NpcBody", _npcPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(88f, -44f), new Vector2(456f, 80f), 13, TextPrimary, TextAnchor.UpperLeft);
            _npcBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _npcBodyText.verticalOverflow = VerticalWrapMode.Truncate;
            _npcBodyText.resizeTextForBestFit = true;
            _npcBodyText.resizeTextMinSize = 10;
            _npcBodyText.resizeTextMaxSize = 13;

            CreateActionButton("NpcNextBtn", _npcPanel.transform, new Vector2(16f, -136f), new Vector2(72f, 32f), "对话", () =>
            {
                if (_activeNpc != null && _npcBodyText != null)
                    _npcBodyText.text = _activeNpc.NextDialogueTip();
            });
            CreateActionButton("NpcCheckHouseBtn", _npcPanel.transform, new Vector2(96f, -136f), new Vector2(88f, 32f), "房屋检测", CheckCurrentHousing, _spIconHousing);
            CreateActionButton("NpcHappinessBtn", _npcPanel.transform, new Vector2(192f, -136f), new Vector2(72f, 32f), "快乐度", ShowNpcHappiness);
            CreateActionButton("NpcSpecialBtn", _npcPanel.transform, new Vector2(272f, -136f), new Vector2(96f, 32f), "功能", OnNpcSpecialAction);
            _npcSpecialBtn = _npcPanel.transform.Find("NpcSpecialBtn").gameObject;
            _npcSpecialBtnText = _npcSpecialBtn.GetComponentInChildren<Text>();
            CreateActionButton("NpcShopBtn", _npcPanel.transform, new Vector2(376f, -136f), new Vector2(88f, 32f), "打开商店", OpenMerchantShop, _spIconShop);
            _npcShopBtn = _npcPanel.transform.Find("NpcShopBtn").gameObject;
            CreateActionButton("NpcCloseBtn", _npcPanel.transform, new Vector2(472f, -136f), new Vector2(72f, 32f), "关闭", CloseNpcDialogue);
            _npcPanel.SetActive(false);

            BuildShopPanel(canvasRoot);
            BuildReforgePanel(canvasRoot);
        }

        private void BuildShopPanel(Transform canvasRoot)
        {
            _shopPanel = CreatePanel("MerchantShopPanel", canvasRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(480f, 336f), SlateDark);
            _shopTitleText = CreateText("ShopTitle", _shopPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -12f), new Vector2(180f, 24f), 15, AmberSelect, TextAnchor.MiddleLeft);
            _shopTitleText.text = "商人商店";
            _shopCoinsText = CreateText("ShopCoins", _shopPanel.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -12f), new Vector2(264f, 24f), 13, TextPrimary, TextAnchor.MiddleRight);

            for (int i = 0; i < ShopPageSize; i++)
            {
                int col = i % 7;
                int row = i / 7;
                int idx = i;
                var slotGo = CreatePanel($"ShopSlot_{i}", _shopPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f + col * 64f, -48f - row * 64f), new Vector2(56f, 56f), SlateSlot);
                _shopSlotGo[i] = slotGo;
                _shopSlotBg[i] = slotGo.GetComponent<Image>();
                if (_spBackShop != null) { _shopSlotBg[i].sprite = _spBackShop; _shopSlotBg[i].type = Image.Type.Simple; _shopSlotBg[i].color = Color.white; }

                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(slotGo.transform, false);
                var iconRt = iconGo.GetComponent<RectTransform>();
                iconRt.anchorMin = new Vector2(0.16f, 0.22f);
                iconRt.anchorMax = new Vector2(0.84f, 0.88f);
                iconRt.offsetMin = Vector2.zero;
                iconRt.offsetMax = Vector2.zero;
                var iconImg = iconGo.GetComponent<Image>();
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
                _shopSlotIcon[i] = iconImg;

                var priceLbl = CreateText("Price", slotGo.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(2f, 2f), new Vector2(52f, 14f), 9, AmberSelect, TextAnchor.LowerCenter);
                priceLbl.raycastTarget = false;
                _shopSlotPrice[i] = priceLbl;

                var btn = slotGo.AddComponent<Button>();
                btn.targetGraphic = _shopSlotBg[i];
                btn.onClick.AddListener(() => SelectShopItem(_shopPage * ShopPageSize + idx));

                BindTooltipEvents(slotGo, () =>
                {
                    int absIdx = _shopPage * ShopPageSize + idx;
                    if (absIdx < 0 || absIdx >= _currentShopStock.Count) return null;
                    var def = _inventory != null ? _inventory.GetItemDef(_currentShopStock[absIdx].ItemId) : null;
                    return def != null ? (def, 1, false) : null;
                });
            }

            _shopInfoText = CreateText("ShopInfo", _shopPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -184f), new Vector2(448f, 72f), 13, TextPrimary, TextAnchor.UpperLeft);
            _shopInfoText.verticalOverflow = VerticalWrapMode.Truncate;
            _shopInfoText.text = "点击上方商品查看详情并购买";

            CreateActionButton("BuyBtn", _shopPanel.transform, new Vector2(16f, -284f), new Vector2(104f, 34f), "购买 1 件", BuySelectedShopItem, _spIconShop);
            CreateActionButton("SellBtn", _shopPanel.transform, new Vector2(124f, -284f), new Vector2(88f, 34f), "出售选中", SellSelectedInventoryItem);
            CreateActionButton("ShopPrevBtn", _shopPanel.transform, new Vector2(216f, -284f), new Vector2(56f, 34f), "上页", () => ChangeShopPage(-1));
            _shopPageText = CreateText("ShopPage", _shopPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(276f, -284f), new Vector2(48f, 34f), 12, TextMuted, TextAnchor.MiddleCenter);
            CreateActionButton("ShopNextBtn", _shopPanel.transform, new Vector2(328f, -284f), new Vector2(56f, 34f), "下页", () => ChangeShopPage(1));
            CreateActionButton("CloseShopBtn", _shopPanel.transform, new Vector2(392f, -284f), new Vector2(72f, 34f), "关闭", () => _shopPanel.SetActive(false));
            _shopPanel.SetActive(false);
        }

        private void ChangeShopPage(int delta)
        {
            int maxPage = Mathf.Max(0, (_currentShopStock.Count - 1) / ShopPageSize);
            _shopPage = Mathf.Clamp(_shopPage + delta, 0, maxPage);
            RefreshShopView();
        }

        private void OpenMerchantShop()
        {
            if (_shopPanel == null || _activeNpc == null) return;
            if (_reforgePanel != null && _reforgePanel.activeSelf) CloseReforgePanel();
            _currentShopStock = _activeNpc.GetShopStock(_inventory, _bootstrap?.ActiveMetrics);
            _shopPage = 0;
            _selectedShopIdx = _currentShopStock.Count > 0 ? 0 : -1;
            var happy = _activeNpc.GetHappinessReport();
            int pct = Mathf.RoundToInt(happy.PriceMultiplier * 100f);
            if (_shopTitleText != null)
                _shopTitleText.text = $"{_activeNpc.RoleTitle}商店 ({_currentShopStock.Count}) · {pct}%";
            RefreshShopView();
            _shopPanel.SetActive(true);
        }

        private void SelectShopItem(int idx)
        {
            if (idx < 0 || idx >= _currentShopStock.Count) return;
            _selectedShopIdx = idx;
            RefreshShopView();
        }

        private void RefreshShopView()
        {
            if (_shopCoinsText != null && _inventory != null)
                _shopCoinsText.text = $"拥有钱币：{InventoryModel.FormatCoins(_inventory.GetTotalCopper())}";

            int totalPages = Mathf.Max(1, (_currentShopStock.Count + ShopPageSize - 1) / ShopPageSize);
            if (_shopPageText != null)
                _shopPageText.text = $"{_shopPage + 1}/{totalPages}";

            int start = _shopPage * ShopPageSize;
            for (int i = 0; i < ShopPageSize; i++)
            {
                int absIdx = start + i;
                bool hasItem = absIdx < _currentShopStock.Count;
                if (_shopSlotGo[i] != null && _shopSlotGo[i].activeSelf != hasItem)
                    _shopSlotGo[i].SetActive(hasItem);
                if (!hasItem) continue;

                var entry = _currentShopStock[absIdx];
                if (_shopSlotIcon[i] != null)
                {
                    Sprite sp = _catalog != null ? _catalog.GetItemSprite(entry.ItemId) : null;
                    _shopSlotIcon[i].sprite = sp;
                    _shopSlotIcon[i].enabled = sp != null;
                }
                if (_shopSlotPrice[i] != null)
                    _shopSlotPrice[i].text = InventoryModel.FormatCoins(entry.PriceCopper);

                if (_shopSlotBg[i] != null)
                {
                    bool sel = absIdx == _selectedShopIdx;
                    Sprite sp = sel && _spBackSelected != null ? _spBackSelected : _spBackShop;
                    if (sp != null)
                    {
                        _shopSlotBg[i].sprite = sp;
                        _shopSlotBg[i].type = Image.Type.Simple;
                        _shopSlotBg[i].color = Color.white;
                    }
                    else
                    {
                        _shopSlotBg[i].color = sel ? AmberSelect : SlateSlot;
                    }
                }
            }

            if (_shopInfoText != null && _selectedShopIdx >= 0 && _selectedShopIdx < _currentShopStock.Count)
            {
                var entry = _currentShopStock[_selectedShopIdx];
                var def = _inventory != null ? _inventory.GetItemDef(entry.ItemId) : null;
                string name = def != null && !string.IsNullOrEmpty(def.nameZh) ? def.nameZh : (def != null ? def.internalName : $"#{entry.ItemId}");
                string tip = def != null && !string.IsNullOrEmpty(def.tooltipZh) ? $"\n{def.tooltipZh}" : string.Empty;
                _shopInfoText.text = $"{name}   价格：{InventoryModel.FormatCoins(entry.PriceCopper)}{tip}";
            }
        }

        private void BuySelectedShopItem()
        {
            if (_inventory == null) return;
            if (_selectedShopIdx < 0 || _selectedShopIdx >= _currentShopStock.Count) return;
            var entry = _currentShopStock[_selectedShopIdx];

            var available = _activeNpc?.GetShopStock(_inventory, _bootstrap?.ActiveMetrics);
            switch (_inventory.BuyShopItem(entry, available))
            {
                case ShopPurchaseResult.OfferChanged:
                    OpenMerchantShop();
                    return;
                case ShopPurchaseResult.InsufficientCoins:
                    ShowToast("钱币不足！", 1.5f);
                    return;
                case ShopPurchaseResult.InventoryFull:
                    ShowToast("背包已满！", 1.5f);
                    return;
            }
            SoundManager.PlayMenu(true);
            RefreshShopView();
            RefreshSlots();
        }

        private void SellSelectedInventoryItem()
        {
            if (_inventory == null) return;
            int idx = _inventory.SelectedIndex;
            var slot = _inventory.GetSlot(idx);
            if (slot.IsEmpty)
            {
                ShowToast("请先选中快捷栏要出售的物品（或 Shift+左键背包格）", 1.8f);
                return;
            }
            SellSlotToNpcShop(idx, slot);
        }

        private void SellSlotToNpcShop(int slotIndex, InventorySlot cur)
        {
            if (_inventory == null || cur.IsEmpty) return;
            if (cur.favorited)
            {
                ShowToast("已收藏的物品无法出售", 1.4f);
                return;
            }
            var def = _inventory.GetItemDef(cur.itemId);
            float happyMult = Mathf.Max(0.75f, GetActiveNpcHappinessMultiplier());
            long baseSell = def != null ? System.Math.Max(1L, def.value / 5) : 1L;
            long sell = System.Math.Max(1L, (long)System.Math.Round((baseSell / happyMult) * cur.stack));
            _inventory.SetSlot(slotIndex, default);
            _inventory.AddCoins(sell);
            SoundManager.PlayMenu(true);
            ShowToast($"已出售，获得 {InventoryModel.FormatCoins(sell)}", 1.6f);
            RefreshSlots();
            RefreshShopView();
        }

        private void ShowNpcHappiness()
        {
            if (_activeNpc == null || _npcBodyText == null) return;
            var rep = _activeNpc.GetHappinessReport();
            int pct = Mathf.RoundToInt(rep.PriceMultiplier * 100f);
            string pylonNote = rep.PylonItemId > 0 ? " · 已解锁该群系晶塔购买！" : string.Empty;
            _npcBodyText.text = $"{rep.DialogueText}\n[当前群系：{rep.PrimaryBiome} · 价格系数：{pct}%{pylonNote}]";
        }

        private void OnNpcSpecialAction()
        {
            if (_activeNpc == null || _inventory == null || _player == null) return;

            if (_activeNpc.IsDungeonEncounterNpc)
            {
                if (_bootstrap.TryDungeonNpcAction(_activeNpc)) CloseNpcDialogue();
                else _npcBodyText.text = _activeNpc.NextDialogueTip();
                return;
            }

            if (_activeNpc.CanQueryRecipes)
            {
                var def = _inventory.GetSelectedItemDef();
                if (def == null)
                {
                    _npcBodyText.text = "请先在快捷栏选中一件材料，我就能帮你查询它能合成的所有配方！";
                    return;
                }
                var recipes = _recipeDb != null ? _recipeDb.AllRecipes : null;
                var results = new List<string>();
                if (recipes != null)
                {
                    for (int i = 0; i < recipes.Count && results.Count < 8; i++)
                    {
                        var r = recipes[i];
                        bool uses = false;
                        for (int k = 0; k < r.ingredients.Count; k++)
                            if (r.ingredients[k].id == def.id) { uses = true; break; }
                        if (!uses) continue;
                        var resDef = _inventory.GetItemDef(r.result);
                        string rName = resDef != null && !string.IsNullOrEmpty(resDef.nameZh) ? resDef.nameZh : $"#{r.result}";
                        results.Add($"{rName}({RecipeDatabase.FormatRequirements(r)})");
                    }
                }
                string itemTitle = !string.IsNullOrEmpty(def.nameZh) ? def.nameZh : def.internalName;
                _npcBodyText.text = results.Count > 0
                    ? $"「{itemTitle}」可合成：{string.Join("、", results)}"
                    : $"「{itemTitle}」目前没有可合成的配方。";
            }
            else if (_activeNpc.CanReforge)
            {
                OpenReforgePanel();
            }
            else if (_activeNpc.CanAnglerQuest)
            {
                if (TownNpcManager.TryTurnInAnglerQuest(_inventory, out string questSummary))
                {
                    SoundManager.PlayMenu(true);
                    RefreshSlots();
                    _npcBodyText.text = questSummary;
                }
                else
                {
                    _npcBodyText.text = TownNpcManager.GetAnglerQuestStatusText(_inventory);
                }
            }
            else if (_activeNpc.CanHeal)
            {
                var save = _player.SaveData;
                if (save == null) return;
                int missingHp = Mathf.Max(0, save.StatLifeMax - save.StatLife);
                float happyMult = GetActiveNpcHappinessMultiplier();
                long cost = System.Math.Max(1L, (long)System.Math.Round(missingHp * 75.0 * happyMult));
                if (missingHp <= 0)
                {
                    _npcBodyText.text = "你看起来非常健康，不需要治疗！";
                    return;
                }
                if (!_inventory.TrySpendCopper(cost))
                {
                    _npcBodyText.text = $"本次治疗需要 {InventoryModel.FormatCoins(cost)}，钱币不足！";
                    return;
                }
                save.StatLife = save.StatLifeMax;
                for (int i = PlayerController2D.MaxBuffs - 1; i >= 0; i--)
                    if (PlayerController2D.IsDebuff(_player.BuffType[i])) _player.BuffTime[i] = 0f;
                SoundManager.PlayMenu(true);
                _npcBodyText.text = $"治疗完成（花费 {InventoryModel.FormatCoins(cost)}）！你的生命已完全恢复。";
            }
        }

        private Sprite ResolveNpcHeadSprite(int npcId)
        {
            int headIdx = TownNpcEntity.GetHeadIconIndex(npcId);
            if (_npcHeadCache.TryGetValue(headIdx, out var cached) && cached != null)
                return cached;
            Sprite sp = _spriteAssets.LoadSpriteAsset(_catalog, $"NPC_Head_{headIdx}", $"Assets/Sprites/MiniMap/NPC_Head_{headIdx}.png");
            if (sp == null)
                sp = npcId == NPCID.Merchant ? _spPortraitMerchant : _spPortraitGuide;
            _npcHeadCache[headIdx] = sp;
            return sp;
        }

        private void OpenNpcDialogue(TownNpcEntity npc)
        {
            if (npc == null || _npcPanel == null) return;
            if (npc.NpcId == NPCID.BoundMechanic && _bootstrap.TryDungeonNpcAction(npc))
            {
                CloseNpcDialogue();
                return;
            }
            if (_npcPanel.activeSelf && _activeNpc == npc)
            {
                CloseNpcDialogue();
                return;
            }
            _activeNpc = npc;
            _npcPanel.transform.Find("NpcCheckHouseBtn").gameObject.SetActive(!npc.IsDungeonEncounterNpc);
            _npcPanel.transform.Find("NpcHappinessBtn").gameObject.SetActive(!npc.IsDungeonEncounterNpc);
            if (_npcShopBtn != null)
                _npcShopBtn.SetActive(npc.HasShop);
            if (_npcSpecialBtn != null)
            {
                bool hasSpecial = npc.CanQueryRecipes || npc.CanReforge || npc.CanHeal || npc.CanAnglerQuest ||
                    npc.CanBreakDungeonCurse || npc.NpcId == NPCID.BoundMechanic;
                _npcSpecialBtn.SetActive(hasSpecial);
                if (_npcSpecialBtnText != null && hasSpecial)
                    _npcSpecialBtnText.text = npc.NpcId == NPCID.BoundMechanic ? "解救"
                        : npc.CanBreakDungeonCurse ? "诅咒" : npc.CanQueryRecipes ? "查材料配方"
                        : (npc.CanReforge ? "重铸工坊"
                        : (npc.CanAnglerQuest ? "钓鱼任务" : "治疗回满"));
            }
            if (_npcPortraitImg != null)
            {
                Sprite port = ResolveNpcHeadSprite(npc.NpcId);
                _npcPortraitImg.sprite = port;
                _npcPortraitImg.enabled = port != null;
            }
            RefreshNpcHeader();
            _npcBodyText.text = npc.CanAnglerQuest
                ? TownNpcManager.GetAnglerQuestStatusText(_inventory)
                : npc.NextDialogueTip();
            _npcPanel.SetActive(true);
        }

        private void CloseNpcDialogue()
        {
            CloseReforgePanel();
            if (_npcPanel != null)
                _npcPanel.SetActive(false);
            if (_shopPanel != null)
                _shopPanel.SetActive(false);
        }

        private void RefreshNpcHeader()
        {
            if (_activeNpc == null || _npcTitleText == null) return;
            if (_activeNpc.IsDungeonEncounterNpc)
            {
                _npcTitleText.text = _activeNpc.RoleTitle;
                return;
            }
            string homeInfo = _activeNpc.HasHome
                ? $"已入住房屋 ({_activeNpc.HomeX}, {_activeNpc.HomeY})"
                : "暂未分配房屋";
            _npcTitleText.text = $"{_activeNpc.RoleTitle} · {_activeNpc.NpcName}   [{homeInfo}]";
        }

        private void CheckCurrentHousing()
        {
            if (_world == null || _player == null || _npcBodyText == null) return;
            int tx = WorldMap.WorldToTileX(_player.Center.x);
            int ty = WorldMap.WorldToTileY(_player.Center.y);
            var res = WorldRoomChecker.CheckRoom(_world, tx, ty);
            if (res.IsValid && _activeNpc != null)
            {
                _activeNpc.AssignHome(res.HomeX, res.HomeY);
                RefreshNpcHeader();
                _npcBodyText.text = $"{res.Reason}\n已将此房屋分配给{_activeNpc.RoleTitle}{_activeNpc.NpcName}（夜晚会自动回屋）。";
                AddVanillaMessage(res.Reason, VanillaChatColors.StatusInfo, 6f);
            }
            else
            {
                _npcBodyText.text = res.Reason;
                AddVanillaMessage(res.Reason, VanillaChatColors.StatusInfo, 6f);
            }
        }
    }
}
