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
    /// <summary>
    /// Runtime-constructed uGUI HUD following an 8px grid:
    /// 10-slot hotbar, 50-slot expandable inventory with click-to-swap,
    /// item stats/Chinese tooltip, HP/Mana readout, Save/Load controls, and mobile touch pad.
    /// </summary>
    public class GameHUD : MonoBehaviour
    {
        private GameBootstrap _bootstrap;
        private InventoryModel _inventory;
        private ItemDatabase _itemDb;
        private RecipeDatabase _recipeDb;
        private GameContentCatalog _catalog;
        private PlayerController2D _player;
        private WorldMap _world;

        private Font _font;
        private bool _built;
        private GameObject _bagPanel;
        private GameObject _craftingPanel;
        private GameObject _chestPanel;
        private GameObject _equipPanel;
        private GameObject _touchPanel;
        private GameObject _settingsBtnGo;
        private GameObject _optionsMenuPanel;
        private bool _bagOpen;
        private bool _touchVisible;
        private bool _hudVisible = true;
        private int _swapSourceIndex = -1;
        private bool _swapSourceIsChest;
        private bool _swapSourceIsEquip;
        private int _swapEquipColumn;
        private int _hoveredBagSlotIndex = -1;
        private bool _isDraggingSlot;
        private int _rightSplitIndex = -1;
        private bool _rightSplitIsChest;
        private float _rightSplitHoldTimer;
        private float _rightSplitCooldown;
        private Image _hotbarLockBg;
        private Text _hotbarLockText;
        private WorldChest _openChest;

        // Stage 2: Gamepad UI Focus Grid Navigation & Dynamic Glyph Prompt Strip
        private enum UiFocusRegion { Bag = 0, Chest = 1, Crafting = 2, Equip = 3, Shop = 4 }
        private UiFocusRegion _gpFocusRegion = UiFocusRegion.Bag;
        private int _gpFocusCol;
        private int _gpFocusRow;
        private Vector2Int _gpLastNavDir;
        private float _gpNavRepeatTimer;
        private RectTransform _gamepadFocusRt;
        private GameObject _gamepadFocusGo;
        private GameObject _gamepadHintPanel;
        private Text _gamepadHintText;
        private bool _touchManualOverride;

        // Stage 3: Dual-Stick Mobile Virtual Controls & Touch Inventory Action Bar
        private VirtualTouchControlsUI _virtualTouchUI;
        private GameObject _touchBagBarPanel;
        private Text _touchBagBarTitle;
        private int _touchSelectedBagSlot = -1;

        public bool IsGamepadOrModalBlockingWorld =>
            (_minimap != null && _minimap.IsFullMapOpen) ||
            (_optionsMenuPanel != null && _optionsMenuPanel.activeSelf) ||
            (_shopPanel != null && _shopPanel.activeSelf) ||
            (_npcPanel != null && _npcPanel.activeSelf) ||
            (TerrariaInput.IsUsingGamepad && (_bagOpen || _openChest != null));

        private const int EquipColumns = 3; // 0:Equip, 1:Vanity, 2:Dye
        private readonly Image[] _equipSlotBg = new Image[EquipColumns * InventoryModel.EquipSlotCount];
        private readonly Image[] _equipSlotIcon = new Image[EquipColumns * InventoryModel.EquipSlotCount];
        private Text _equipHeaderText;

        private readonly Image[] _chestSlotBg = new Image[WorldChest.MaxSlots];
        private readonly Image[] _chestSlotIcon = new Image[WorldChest.MaxSlots];
        private readonly Text[] _chestSlotCount = new Text[WorldChest.MaxSlots];
        private Text _chestHeaderLabel;

        private readonly Image[] _slotBg = new Image[InventoryModel.TotalSlotCount];
        private readonly Image[] _slotIcon = new Image[InventoryModel.TotalSlotCount];
        private readonly Text[] _slotCount = new Text[InventoryModel.TotalSlotCount];
        private readonly float[] _slotScales = new float[InventoryModel.TotalSlotCount];
        private readonly float[] _slotPulse = new float[InventoryModel.TotalSlotCount];

        private Image _trashSlotBg;
        private Image _trashSlotIcon;
        private Text _trashSlotCount;

        private Sprite _spBackDefault;
        private Sprite _spBackSelected;
        private Sprite _spBackFavorited;
        private Sprite _spBackFavoritedSelected;
        private Sprite _spBackEquip;
        private Sprite _spBackCraft;
        private Sprite _spBackChest;
        private Sprite _spBackShop;
        private Sprite _spBackTrash;
        private Sprite _spPanelBg;
        private Sprite _spButtonBg;
        private Sprite _spGoldBtnBg;
        private Sprite _spTrashIcon;
        private Sprite _spIconInventory;
        private Sprite _spIconSortInv;
        private Sprite _spIconCrafting;
        private Sprite _spIconCraftingSel;
        private Sprite _spIconLootAll;
        private Sprite _spIconQuickStack;
        private Sprite _spIconDepositAll;
        private Sprite _spIconSortChest;
        private Sprite _spIconSettings;
        private Sprite _spIconHousing;
        private Sprite _spIconShop;
        private Sprite _spIconShield;
        private Sprite _spIconSave;
        private Sprite _spIconReload;
        private Sprite _spIconReset;
        private Sprite _spIconTouch;
        private Sprite _spIconTime;
        private Sprite _spIconPool;
        private Sprite _spRecLeft;
        private Sprite _spRecRight;
        private Sprite _spPortraitGuide;
        private Sprite _spPortraitMerchant;
        private Sprite _spInfoWatch;
        private Sprite _spInfoCompass;
        private Sprite _spInfoDepth;
        private RectTransform _buffBarRt;
        private Text _toggleSpawnBtnText;
        private readonly GameObject[] _buffSlotGo = new GameObject[PlayerController2D.MaxBuffs];
        private readonly Image[] _buffSlotIcon = new Image[PlayerController2D.MaxBuffs];
        private readonly Text[] _buffSlotText = new Text[PlayerController2D.MaxBuffs];
        private readonly Dictionary<int, Sprite> _buffSpriteCache = new Dictionary<int, Sprite>();
        private readonly Sprite[] _spEquipWatermarks = new Sprite[4];

        // Crafting UI state (6x3 = 18 recipes per page)
        private const int CraftPageSize = 18;
        private const int MaxCraftIngredientSlots = 4;
        private readonly Image[] _craftBg = new Image[CraftPageSize];
        private readonly Image[] _craftIcon = new Image[CraftPageSize];
        private readonly Text[] _craftCount = new Text[CraftPageSize];
        private readonly GameObject[] _craftIngSlots = new GameObject[MaxCraftIngredientSlots];
        private readonly Image[] _craftIngBg = new Image[MaxCraftIngredientSlots];
        private readonly Image[] _craftIngIcon = new Image[MaxCraftIngredientSlots];
        private readonly Text[] _craftIngCount = new Text[MaxCraftIngredientSlots];
        private readonly List<int> _availableRecipes = new List<int>();
        private readonly HashSet<int> _adjTiles = new HashSet<int>();
        private readonly Dictionary<int, int> _invCounts = new Dictionary<int, int>();
        private bool _nearWater, _nearHoney, _nearLava;
        private int _recipePage;
        private int _selectedAvailableIndex = -1;
        private int _lastEnvTx = int.MinValue;
        private int _lastEnvTy = int.MinValue;
        private float _envScanTimer;
        private Image _craftResultBg;
        private Image _craftResultIcon;
        private Text _craftTitleText;
        private Text _craftStationText;
        private Text _craftIngredientsText;
        private Text _craftPageText;
        private Image _craftBtnBg;

        private Text _selectedLabel;
        private RectTransform _infoRootRt;
        private RectTransform _equipPanelRt;
        private Text _statusLabel;
        private Text _infoCoordLabel;
        private Text _infoBiomeLabel;
        private Text _toastLabel;
        private float _toastTimer;

        private const int MaxVanillaChatLines = 8;
        private struct ChatLineEntry
        {
            public string Text;
            public Color BaseColor;
            public float Remaining;
        }
        private readonly List<ChatLineEntry> _chatEntries = new List<ChatLineEntry>(MaxVanillaChatLines);
        private readonly Text[] _chatSlotLabels = new Text[MaxVanillaChatLines];

        private GameObject _deathOverlayPanel;
        private Text _deathTitleText;
        private Text _deathReasonText;
        private Text _deathRespawnText;

        private WorldMinimap _minimap;
        private TerrariaResourceAndTooltipUI _resourceTooltip;
        private Transform _canvasRoot;
        private GameObject _bossBarPanel;
        private Image _bossBarFill;
        private Text _bossBarText;
        private bool _hadActiveBoss;
        private GameObject _invasionBarPanel;
        private Image _invasionBarFill;
        private Text _invasionBarText;

        private GameObject _npcPanel;
        private Image _npcPortraitImg;
        private Text _npcTitleText;
        private Text _npcBodyText;
        private TownNpcEntity _activeNpc;
        private GameObject _npcShopBtn;
        private GameObject _npcSpecialBtn;
        private Text _npcSpecialBtnText;
        private GameObject _shopPanel;
        private Text _shopTitleText;
        private Text _shopCoinsText;
        private Text _shopInfoText;
        private Text _shopPageText;
        private int _selectedShopIdx = -1;
        private int _shopPage;
        private const int ShopPageSize = 14;
        private List<ShopEntry> _currentShopStock = new List<ShopEntry>();
        private readonly GameObject[] _shopSlotGo = new GameObject[ShopPageSize];
        private readonly Image[] _shopSlotBg = new Image[ShopPageSize];
        private readonly Image[] _shopSlotIcon = new Image[ShopPageSize];
        private readonly Text[] _shopSlotPrice = new Text[ShopPageSize];

        private static readonly Color SlateDark = new Color(0.08f, 0.11f, 0.16f, 0.90f);
        private static readonly Color SlateSlot = new Color(0.14f, 0.18f, 0.26f, 0.92f);
        private static readonly Color SlateButton = new Color(0.18f, 0.24f, 0.34f, 0.96f);
        private static readonly Color AmberSelect = new Color(0.92f, 0.70f, 0.16f, 0.98f);
        private static readonly Color SwapSelect = new Color(0.24f, 0.68f, 0.92f, 0.98f);
        private static readonly Color TextPrimary = new Color(0.95f, 0.96f, 0.98f, 1f);
        private static readonly Color TextMuted = new Color(0.70f, 0.76f, 0.84f, 1f);

        public void Initialize(
            GameBootstrap bootstrap,
            InventoryModel inventory,
            ItemDatabase itemDb,
            RecipeDatabase recipeDb,
            GameContentCatalog catalog,
            PlayerController2D player,
            WorldMap world)
        {
            if (_inventory != null)
                _inventory.Changed -= RefreshSlots;
            if (_bootstrap != null && _bootstrap.ActiveInteraction != null)
                _bootstrap.ActiveInteraction.TownNpcInteracted -= OpenNpcDialogue;

            _bootstrap = bootstrap;
            _inventory = inventory;
            _itemDb = itemDb;
            _recipeDb = recipeDb;
            _catalog = catalog;
            _player = player;
            _world = world;
            _lastEnvTx = int.MinValue;
            _lastEnvTy = int.MinValue;

            if (!_built)
            {
                _font = ResolveFont();
                _touchVisible = Application.isMobilePlatform;
                LoadSlotBackSprites();
                BuildCanvas();
                _built = true;
            }
            else if (_spBackDefault == null)
            {
                LoadSlotBackSprites();
            }

            if (_inventory != null)
                _inventory.Changed += RefreshSlots;
            if (_bootstrap != null && _bootstrap.ActiveInteraction != null)
                _bootstrap.ActiveInteraction.TownNpcInteracted += OpenNpcDialogue;

            if (_canvasRoot == null)
                _canvasRoot = transform.Find("GameHUDCanvas");

            if (_minimap == null && _canvasRoot != null)
                _minimap = gameObject.AddComponent<WorldMinimap>();
            if (_minimap != null)
                _minimap.Initialize(_world, _player, _catalog, _canvasRoot, SlateDark, AmberSelect);

            if (_resourceTooltip == null && _canvasRoot != null)
                _resourceTooltip = gameObject.AddComponent<TerrariaResourceAndTooltipUI>();
            if (_resourceTooltip != null)
                _resourceTooltip.Initialize(_bootstrap, _player, _catalog, _canvasRoot, SlateDark, _font);

            if (_touchPanel != null)
            {
                if (_virtualTouchUI != null)
                    Destroy(_virtualTouchUI);
                for (int c = _touchPanel.transform.childCount - 1; c >= 0; c--)
                    Destroy(_touchPanel.transform.GetChild(c).gameObject);
                _virtualTouchUI = _touchPanel.AddComponent<VirtualTouchControlsUI>();
                _virtualTouchUI.Initialize(
                    _touchPanel.transform,
                    _font,
                    _player,
                    _bootstrap != null ? _bootstrap.ActiveInteraction : null,
                    _minimap,
                    _bootstrap != null ? _bootstrap.mainCamera : Camera.main,
                    msg => ShowToast(msg, 1.8f));
            }

            RefreshSlots();
        }

        private void OnDestroy()
        {
            if (_inventory != null)
                _inventory.Changed -= RefreshSlots;
            if (_bootstrap != null && _bootstrap.ActiveInteraction != null)
                _bootstrap.ActiveInteraction.TownNpcInteracted -= OpenNpcDialogue;
        }

        private void Update()
        {
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
                EventSystem.current.SetSelectedGameObject(null);

            HandleHotkeys();
            UpdateRightClickSplit(Time.deltaTime);
            UpdateGamepadUiNavigation(Time.deltaTime);
            UpdateGamepadPromptStrip();
            UpdateStatusText();
            UpdateBossBar();
            UpdateInvasionBar();
            UpdateSlotAnimations(Time.deltaTime);

            if (_bagOpen && _recipeDb != null && _player != null && _world != null)
            {
                _envScanTimer += Time.deltaTime;
                if (_envScanTimer >= 0.2f)
                {
                    _envScanTimer = 0f;
                    int tx = WorldMap.WorldToTileX(_player.Center.x);
                    int ty = WorldMap.WorldToTileY(_player.Center.y);
                    if (tx != _lastEnvTx || ty != _lastEnvTy)
                        RefreshCrafting(forceEnvScan: true);
                }
            }

            if (_openChest != null && _player != null)
            {
                float dist = Vector2.Distance(_player.Center, new Vector2(_openChest.X + 1f, -_openChest.Y - 1f));
                if (dist > 7.5f)
                    CloseChest();
            }

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.deltaTime;
                if (_toastTimer <= 0f && _toastLabel != null)
                    _toastLabel.gameObject.SetActive(false);
            }
            UpdateVanillaChatLines(Time.deltaTime);
            UpdateDeathOverlay();
        }

        public void ShowToast(string message, float seconds = 2.5f)
        {
            if (_toastLabel == null) return;
            _toastLabel.text = message;
            _toastLabel.gameObject.SetActive(true);
            _toastTimer = seconds;
        }

        public void ShowVanillaAnnouncement(string message, float seconds = 6.0f)
        {
            AddVanillaMessage(message, VanillaChatColors.WorldEvent, seconds);
        }

        /// <summary>
        /// Vanilla Main.NewText / RemadeChatMonitor bottom-left stacked colored status feed.
        /// </summary>
        public void AddVanillaMessage(string message, Color color, float duration = 10.0f)
        {
            if (string.IsNullOrEmpty(message)) return;
            _chatEntries.Insert(0, new ChatLineEntry
            {
                Text = message,
                BaseColor = color,
                Remaining = Mathf.Max(2f, duration)
            });
            while (_chatEntries.Count > MaxVanillaChatLines)
                _chatEntries.RemoveAt(_chatEntries.Count - 1);
            RefreshVanillaChatVisuals();
        }

        private void UpdateVanillaChatLines(float dt)
        {
            if (_chatEntries.Count == 0) return;
            for (int i = _chatEntries.Count - 1; i >= 0; i--)
            {
                var entry = _chatEntries[i];
                entry.Remaining -= dt;
                if (entry.Remaining <= 0f)
                    _chatEntries.RemoveAt(i);
                else
                    _chatEntries[i] = entry;
            }
            RefreshVanillaChatVisuals();
        }

        private void RefreshVanillaChatVisuals()
        {
            for (int i = 0; i < MaxVanillaChatLines; i++)
            {
                var lbl = _chatSlotLabels[i];
                if (lbl == null) continue;
                if (i < _chatEntries.Count)
                {
                    var e = _chatEntries[i];
                    lbl.gameObject.SetActive(true);
                    lbl.text = e.Text;
                    Color c = e.BaseColor;
                    c.a = e.Remaining < 1.5f ? Mathf.Clamp01(e.Remaining / 1.5f) : 1f;
                    lbl.color = c;
                }
                else if (lbl.gameObject.activeSelf)
                {
                    lbl.gameObject.SetActive(false);
                }
            }
        }

        private void UpdateDeathOverlay()
        {
            if (_deathOverlayPanel == null) return;
            bool dead = _player != null && _player.IsDead;
            if (!dead)
            {
                if (_deathOverlayPanel.activeSelf)
                    _deathOverlayPanel.SetActive(false);
                return;
            }
            if (!_deathOverlayPanel.activeSelf)
                _deathOverlayPanel.SetActive(true);
            if (_deathTitleText != null)
                _deathTitleText.text = VanillaLocalization.GetYouWereSlainText();
            if (_deathReasonText != null)
                _deathReasonText.text = _player.LastDeathMessage;
            if (_deathRespawnText != null)
            {
                int sec = Mathf.Max(1, Mathf.CeilToInt(_player.RespawnTimer));
                _deathRespawnText.text = sec.ToString();
            }
        }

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

            // Debug hotkeys isolated to F6/F7/F9/F10 so they never collide with vanilla T/L/B/E/M/Tab
            if (TerrariaInput.GetActionDown(InputActionId.DebugToggleDayNight))
            {
                _bootstrap?.ToggleDayNight();
            }
            if (TerrariaInput.GetActionDown(InputActionId.DebugBuildArena))
            {
                _bootstrap?.BuildTestWaterPoolNearPlayer();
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

        private void ToggleTouchControls()
        {
            _touchManualOverride = true;
            _touchVisible = !_touchVisible;
            if (_touchPanel != null) _touchPanel.SetActive(_touchVisible);
            if (_touchVisible)
                TerrariaInput.SetActiveMode(ActiveInputMode.Touch);
            UpdateTouchBagActionBar();
        }

        private void LoadSlotBackSprites()
        {
            _spBackDefault = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "Inventory_Back", "Assets/Sprites/UI/Inventory_Back.png");
            _spBackSelected = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "Inventory_Back14", "Assets/Sprites/UI/Inventory_Back14.png");
            _spBackFavorited = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "Inventory_Back10", "Assets/Sprites/UI/Inventory_Back10.png");
            _spBackFavoritedSelected = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "Inventory_Back17", "Assets/Sprites/UI/Inventory_Back17.png");
            _spBackEquip = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "Inventory_Back3", "Assets/Sprites/UI/Inventory_Back3.png");
            _spBackCraft = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "Inventory_Back4", "Assets/Sprites/UI/Inventory_Back4.png");
            _spBackChest = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "Inventory_Back5", "Assets/Sprites/UI/Inventory_Back5.png");
            _spBackShop = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "Inventory_Back6", "Assets/Sprites/UI/Inventory_Back6.png");
            _spBackTrash = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "Inventory_Back7", "Assets/Sprites/UI/Inventory_Back7.png");
            _spPanelBg = TerrariaResourceAndTooltipUI.LoadSlicedSpriteAsset(_catalog, "Chat_Back", "Assets/Sprites/UI/Chat_Back.png", new Vector4(8f, 8f, 8f, 8f));
            _spButtonBg = TerrariaResourceAndTooltipUI.LoadSlicedSpriteAsset(_catalog, "Inventory_Back", "Assets/Sprites/UI/Inventory_Back.png", new Vector4(8f, 8f, 8f, 8f));
            _spGoldBtnBg = TerrariaResourceAndTooltipUI.LoadSlicedSpriteAsset(_catalog, "Inventory_Back9", "Assets/Sprites/UI/Inventory_Back9.png", new Vector4(8f, 8f, 8f, 8f));
            _spTrashIcon = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "Trash", "Assets/Sprites/Standalone/Trash.png");
            _spIconInventory = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0xffee35bd", "Assets/Sprites/UI/UI_0xffee35bd.png");
            _spIconSortInv = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x7ae39604", "Assets/Sprites/UI/UI_0x7ae39604.png");
            _spIconCrafting = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x495a0dc1", "Assets/Sprites/UI/UI_0x495a0dc1.png");
            _spIconCraftingSel = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x53053df2", "Assets/Sprites/UI/UI_0x53053df2.png");
            _spIconLootAll = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0xb99c0d31", "Assets/Sprites/UI/UI_0xb99c0d31.png");
            _spIconQuickStack = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x0fbe0f5a", "Assets/Sprites/UI/UI_0x0fbe0f5a.png");
            _spIconDepositAll = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x8ce2d91d", "Assets/Sprites/UI/UI_0x8ce2d91d.png");
            _spIconSortChest = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0xdf41ab13", "Assets/Sprites/UI/UI_0xdf41ab13.png");
            _spIconSettings = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x11486bd0", "Assets/Sprites/UI/UI_0x11486bd0.png");
            _spIconHousing = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x33996138", "Assets/Sprites/UI/UI_0x33996138.png");
            _spIconShop = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0xf1c173ae", "Assets/Sprites/UI/UI_0xf1c173ae.png");
            _spIconShield = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x2d636196", "Assets/Sprites/UI/UI_0x2d636196.png");
            _spIconSave = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0xb98f6ae3", "Assets/Sprites/UI/UI_0xb98f6ae3.png");
            _spIconReload = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x1a50b7ce", "Assets/Sprites/UI/UI_0x1a50b7ce.png");
            _spIconReset = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x03e64688", "Assets/Sprites/UI/UI_0x03e64688.png");
            _spIconTouch = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x06cc406f", "Assets/Sprites/UI/UI_0x06cc406f.png");
            _spIconTime = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x21c812e0", "Assets/Sprites/UI/UI_0x21c812e0.png");
            _spIconPool = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0xeb3fce89", "Assets/Sprites/UI/UI_0xeb3fce89.png");
            _spRecLeft = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "RecLeft", "Assets/Sprites/Standalone/RecLeft.png");
            _spRecRight = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "RecRight", "Assets/Sprites/Standalone/RecRight.png");
            _spPortraitGuide = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0xc6518b7d", "Assets/Sprites/UI/UI_0xc6518b7d.png");
            _spPortraitMerchant = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x381208f5", "Assets/Sprites/UI/UI_0x381208f5.png");
            _spInfoWatch = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x494cb7d6", "Assets/Sprites/UI/UI_0x494cb7d6.png");
            _spInfoDepth = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0x0eeccd06", "Assets/Sprites/UI/UI_0x0eeccd06.png");
            _spInfoCompass = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, "UI_0xbccc1116", "Assets/Sprites/UI/UI_0xbccc1116.png");

            // Extra_54.png (102x238, 3x7 grid of 34x34 cells, 32x32 icons): 0=Helmet, 6=Breastplate, 12=Greaves, 11=Accessory
            int[] extra54Indices = { 0, 6, 12, 11 };
            for (int k = 0; k < 4; k++)
            {
                int idx = extra54Indices[k];
                int col = idx % 3;
                int row = idx / 3;
                _spEquipWatermarks[k] = TerrariaResourceAndTooltipUI.LoadSubSpriteAsset(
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
                    var def = _inventory.GetItemDef(cur.itemId);
                    long sell = def != null ? System.Math.Max(1, def.value / 5) * cur.stack : cur.stack;
                    _inventory.SetSlot(index, default);
                    _inventory.AddItem(ItemID.CopperCoin, (int)System.Math.Min(9999, sell));
                    SoundManager.PlayMenu(true);
                    ShowToast($"已出售，获得 {InventoryModel.FormatCoins(sell)}", 1.5f);
                    RefreshSlots();
                    RefreshShopView();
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
                    _slotCount[i].text = slot.stack > 1 ? slot.stack.ToString() : string.Empty;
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

        private void UpdateStatusText()
        {
            if (_statusLabel == null || _bootstrap == null) return;
            var world = _bootstrap.ActiveWorld;
            int tx = _player != null ? World.WorldMap.WorldToTileX(_player.Center.x) : 0;
            int ty = _player != null ? World.WorldMap.WorldToTileY(_player.Center.y) : 0;

            // Row 1: Watch (GameUI.TimeAtMorning / TimePastMorning + 12h clock)
            _statusLabel.text = WorldLighting.FormatVanillaClock(world);

            // Row 2: Compass (1 tile = 2 ft from world center; CompassEast / CompassWest / CompassCenter)
            if (_infoCoordLabel != null)
            {
                int centerX = world != null ? world.Width / 2 : tx;
                int dxFeet = (tx - centerX) * 2;
                if (dxFeet == 0)
                    _infoCoordLabel.text = "中心";
                else if (dxFeet > 0)
                    _infoCoordLabel.text = $"{dxFeet}英尺 东";
                else
                    _infoCoordLabel.text = $"{-dxFeet}英尺 西";
            }

            // Row 3: Biome + Vanilla Depth Meter (地上 / 水平面 / 地下 + 群系)
            if (_infoBiomeLabel != null)
            {
                int surfY = world != null ? (int)world.SurfaceLayer : ty;
                int dyFeet = (surfY - ty) * 2;
                string loc = _bootstrap.ActiveMetrics != null ? _bootstrap.ActiveMetrics.FormatLocation() : "森林 · 地表";
                bool bloodActive = WorldEventManager.Instance != null && WorldEventManager.Instance.IsBloodMoon && world != null && !world.DayTime;
                string depthStr = dyFeet == 0
                    ? "水平面"
                    : (dyFeet > 0 ? $"{dyFeet}英尺 地面上" : $"{-dyFeet}英尺 地面下");
                _infoBiomeLabel.text = bloodActive ? $"{depthStr} · {loc} · 血月" : $"{depthStr} · {loc}";
            }

            // Vanilla Buff / Debuff Bar (Main.DrawInterface_26_Buffs): 11 icons per row below Hotbar
            UpdateBuffBar();

            // Dynamic vertical stacking for boundary cases (20 hearts = 2 rows, 20 mana stars = 2 cols, minimap toggle)
            int heartRows = _resourceTooltip != null ? _resourceTooltip.ActiveHeartRows : 1;
            float heartsBottomY = heartRows > 1 ? -68f : -44f;
            _minimap?.SetMinimapTopY(heartsBottomY - 4f);

            float infoTopY = (_minimap != null && _minimap.IsMinimapVisible)
                ? (_minimap.MinimapBottomY - 4f)
                : (heartsBottomY - 4f);
            if (_infoRootRt != null && Mathf.Abs(_infoRootRt.anchoredPosition.y - infoTopY) > 0.5f)
                _infoRootRt.anchoredPosition = new Vector2(-56f, infoTopY);

            float equipTopY = infoTopY - 60f;
            if (_equipPanelRt != null && Mathf.Abs(_equipPanelRt.anchoredPosition.y - equipTopY) > 0.5f)
                _equipPanelRt.anchoredPosition = new Vector2(-56f, equipTopY);
        }

        private void UpdateBuffBar()
        {
            if (_buffBarRt == null || _player == null) return;
            Vector2 targetPos = _bagOpen ? new Vector2(588f, -20f) : new Vector2(24f, -82f);
            if (Vector2.Distance(_buffBarRt.anchoredPosition, targetPos) > 0.5f)
                _buffBarRt.anchoredPosition = targetPos;

            for (int i = 0; i < PlayerController2D.MaxBuffs; i++)
            {
                if (_buffSlotGo[i] == null) continue;
                int bt = _player.BuffType[i];
                float sec = _player.BuffTime[i];
                bool active = bt > 0 && sec > 0f;
                if (_buffSlotGo[i].activeSelf != active)
                    _buffSlotGo[i].SetActive(active);
                if (!active) continue;

                Sprite sp = GetBuffSprite(bt);
                _buffSlotIcon[i].sprite = sp;
                _buffSlotIcon[i].enabled = sp != null;

                if (PlayerController2D.IsBuffNoTimeDisplay(bt))
                {
                    _buffSlotText[i].text = string.Empty;
                }
                else
                {
                    int ceilSec = Mathf.CeilToInt(sec);
                    _buffSlotText[i].text = ceilSec >= 60 ? $"{ceilSec / 60} m" : $"{ceilSec} s";
                }
            }
        }

        private Sprite GetBuffSprite(int buffType)
        {
            if (_buffSpriteCache.TryGetValue(buffType, out var cached))
                return cached;
            string key = $"Buff_{buffType}";
            string path = $"Assets/Sprites/Buff/{key}.png";
            Sprite sp = TerrariaResourceAndTooltipUI.LoadSpriteAsset(_catalog, key, path);
            _buffSpriteCache[buffType] = sp;
            return sp;
        }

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

        private void BuildIngameOptionsMenu(Transform canvasRoot)
        {
            _optionsMenuPanel = CreatePanel("IngameOptionsMenu", canvasRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(336f, 548f), SlateDark);
            var title = CreateText("MenuTitle", _optionsMenuPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -12f), new Vector2(304f, 26f), 16, AmberSelect, TextAnchor.MiddleCenter);
            title.text = "游戏设置 (Settings)";
            var tOutline = title.gameObject.AddComponent<Outline>();
            tOutline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            tOutline.effectDistance = new Vector2(1.2f, -1.2f);

            CreateActionButton("SaveBtn", _optionsMenuPanel.transform, new Vector2(20f, -52f), new Vector2(142f, 38f), "保存进度", () =>
            {
                _bootstrap?.SaveSession();
                _optionsMenuPanel.SetActive(false);
            }, _spIconSave);
            CreateActionButton("LoadBtn", _optionsMenuPanel.transform, new Vector2(174f, -52f), new Vector2(142f, 38f), "重新读取", () =>
            {
                _bootstrap?.ReloadSession();
                _optionsMenuPanel.SetActive(false);
            }, _spIconReload);
            CreateActionButton("ResetBtn", _optionsMenuPanel.transform, new Vector2(20f, -98f), new Vector2(142f, 38f), "重置教程", () =>
            {
                _bootstrap?.ResetToTutorial();
                _optionsMenuPanel.SetActive(false);
            }, _spIconReset);
            CreateActionButton("TouchBtn", _optionsMenuPanel.transform, new Vector2(174f, -98f), new Vector2(142f, 38f), "虚拟触控", ToggleTouchControls, _spIconTouch);
            CreateActionButton("TimeBtn", _optionsMenuPanel.transform, new Vector2(20f, -144f), new Vector2(142f, 38f), "切换昼夜", () => _bootstrap?.ToggleDayNight(), _spIconTime);
            CreateActionButton("PoolBtn", _optionsMenuPanel.transform, new Vector2(174f, -144f), new Vector2(142f, 38f), "生成测试区", () =>
            {
                _bootstrap?.BuildTestWaterPoolNearPlayer();
                _optionsMenuPanel.SetActive(false);
            }, _spIconPool);

            CreateActionButton("NewCompactBtn", _optionsMenuPanel.transform, new Vector2(20f, -196f), new Vector2(142f, 40f), "新建 1600×600", () =>
            {
                var cfg = WorldGenConfig.DefaultCompact;
                cfg.SeedText = UnityEngine.Random.Range(10000, 999999).ToString();
                cfg.Size = WorldSizePreset.Compact1600;
                _bootstrap?.GenerateNewWorld(cfg);
                _optionsMenuPanel.SetActive(false);
            }, _spIconReset);
            CreateActionButton("NewSmallBtn", _optionsMenuPanel.transform, new Vector2(174f, -196f), new Vector2(142f, 40f), "新建 4200×1200", () =>
            {
                var cfg = WorldGenConfig.DefaultCompact;
                cfg.WorldName = "Terraria Small";
                cfg.SeedText = UnityEngine.Random.Range(10000, 999999).ToString();
                cfg.Size = WorldSizePreset.Small4200;
                _bootstrap?.GenerateNewWorld(cfg);
                _optionsMenuPanel.SetActive(false);
            }, _spIconReset);

            CreateActionButton("TestKitBtn", _optionsMenuPanel.transform, new Vector2(20f, -248f), new Vector2(142f, 38f), "发测试道具", () =>
            {
                _bootstrap?.GrantPhase6TestKitToPlayer();
                _optionsMenuPanel.SetActive(false);
            }, _spIconInventory);
            CreateActionButton("ClearEnemiesBtn", _optionsMenuPanel.transform, new Vector2(174f, -248f), new Vector2(142f, 38f), "清怪 (F10)", () =>
            {
                _bootstrap?.ClearAllEnemies();
                SoundManager.PlayMenu(true);
            });
            CreateActionButton("ToggleSpawnBtn", _optionsMenuPanel.transform, new Vector2(20f, -296f), new Vector2(142f, 38f), "刷怪：开 (F9)", () =>
            {
                _bootstrap?.ToggleEnemySpawn();
                RefreshEnemySpawnButtonLabel();
                SoundManager.PlayMenu(true);
            });
            _toggleSpawnBtnText = _optionsMenuPanel.transform.Find("ToggleSpawnBtn")?.GetComponentInChildren<Text>();
            CreateActionButton("BackTutBtn", _optionsMenuPanel.transform, new Vector2(174f, -296f), new Vector2(142f, 38f), "切回教程档", () =>
            {
                _bootstrap?.SwitchToSavedTutorial();
                _optionsMenuPanel.SetActive(false);
            }, _spIconReload);
            CreateActionButton("FullMapPreviewBtn", _optionsMenuPanel.transform, new Vector2(20f, -344f), new Vector2(142f, 38f), "全图地形预览(M)", () =>
            {
                _minimap?.OpenFullMapWithPreview();
                _optionsMenuPanel.SetActive(false);
            });
            CreateActionButton("MinecartTestBtn", _optionsMenuPanel.transform, new Vector2(174f, -344f), new Vector2(142f, 38f), "矿车测试图", () =>
            {
                _bootstrap?.SwitchToMinecartTestWorld();
                _optionsMenuPanel.SetActive(false);
            });
            CreateActionButton("PCVerifyTestBtn", _optionsMenuPanel.transform, new Vector2(20f, -392f), new Vector2(296f, 38f), "综合验收测试图 (重力/提示/PC控制)", () =>
            {
                _bootstrap?.SwitchToPCVerifyTestWorld();
                _optionsMenuPanel.SetActive(false);
            }, _spIconPool);
            CreateActionButton("SlimeRainTestBtn", _optionsMenuPanel.transform, new Vector2(20f, -440f), new Vector2(142f, 38f), "触发史莱姆雨", () =>
            {
                _bootstrap?.TriggerSlimeRainForTest();
                _optionsMenuPanel.SetActive(false);
            });
            CreateActionButton("StonedTestBtn", _optionsMenuPanel.transform, new Vector2(174f, -440f), new Vector2(142f, 38f), "施加石化 (8s)", () =>
            {
                _bootstrap?.ApplyStonedBuffForTest();
                _optionsMenuPanel.SetActive(false);
            });
            CreateActionButton("CloseMenuBtn", _optionsMenuPanel.transform, new Vector2(20f, -488f), new Vector2(296f, 38f), "关闭设置菜单", () =>
            {
                _optionsMenuPanel.SetActive(false);
                SoundManager.PlayMenu(false);
            });

            _optionsMenuPanel.SetActive(false);
        }

        private void RefreshEnemySpawnButtonLabel()
        {
            if (_toggleSpawnBtnText == null) return;
            bool on = _bootstrap == null || _bootstrap.IsEnemySpawnEnabled;
            _toggleSpawnBtnText.text = on ? "刷怪：开 (F9)" : "刷怪：关 (F9)";
        }

        private void BuildBossBar(Transform canvasRoot)
        {
            _bossBarPanel = CreatePanel("BossBarPanel", canvasRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 32f), new Vector2(420f, 36f), SlateDark);
            var fillGo = new GameObject("BossHpFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(_bossBarPanel.transform, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = new Vector2(0f, 0f);
            fillRt.anchorMax = new Vector2(1f, 1f);
            fillRt.offsetMin = new Vector2(6f, 6f);
            fillRt.offsetMax = new Vector2(-6f, -6f);
            _bossBarFill = fillGo.GetComponent<Image>();
            _bossBarFill.color = new Color(0.78f, 0.16f, 0.22f, 0.96f);

            _bossBarText = CreateText("BossBarText", _bossBarPanel.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero, 13, TextPrimary, TextAnchor.MiddleCenter);
            _bossBarText.GetComponent<RectTransform>().offsetMin = Vector2.zero;
            _bossBarText.GetComponent<RectTransform>().offsetMax = Vector2.zero;
            _bossBarPanel.SetActive(false);
        }

        private void UpdateBossBar()
        {
            if (_bossBarPanel == null) return;
            var boss = EnemyEntity.ActiveBoss;
            if (boss != null && boss.IsAlive)
            {
                if (!_hadActiveBoss)
                {
                    _hadActiveBoss = true;
                    AddVanillaMessage(VanillaLocalization.FormatBossAwoken(boss.DisplayName), VanillaChatColors.BossOrInvasion, 10f);
                }
                _bossBarPanel.SetActive(true);
                float ratio = Mathf.Clamp01(boss.Hp / (float)Mathf.Max(1, boss.MaxHp));
                if (_bossBarFill != null)
                {
                    var rt = _bossBarFill.rectTransform;
                    rt.anchorMax = new Vector2(ratio, 1f);
                }
                if (_bossBarText != null) _bossBarText.text = $"{boss.DisplayName}  {boss.Hp} / {boss.MaxHp}";
            }
            else
            {
                if (_hadActiveBoss)
                {
                    _hadActiveBoss = false;
                    if (EnemyEntity.LastEndedBossDefeated)
                    {
                        string bName = !string.IsNullOrEmpty(EnemyEntity.LastEndedBossName) ? EnemyEntity.LastEndedBossName : "Boss";
                        AddVanillaMessage(VanillaLocalization.FormatBossDefeated(bName), VanillaChatColors.BossOrInvasion, 10f);
                    }
                }
                if (_bossBarPanel.activeSelf)
                    _bossBarPanel.SetActive(false);
            }
        }

        private void BuildInvasionBar(Transform canvasRoot)
        {
            // Place top-center below Toast banner so it never blocks Settings button or Equip/Vanity/Dye columns
            _invasionBarPanel = CreatePanel("InvasionBarPanel", canvasRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -52f), new Vector2(290f, 34f), SlateDark);
            var fillGo = new GameObject("InvasionFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(_invasionBarPanel.transform, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = new Vector2(4f, 4f);
            fillRt.offsetMax = new Vector2(-4f, -4f);
            _invasionBarFill = fillGo.GetComponent<Image>();
            _invasionBarFill.color = new Color(0.24f, 0.56f, 0.88f, 0.92f);

            _invasionBarText = CreateText("InvasionText", _invasionBarPanel.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 12, TextPrimary, TextAnchor.MiddleCenter);
            _invasionBarText.GetComponent<RectTransform>().offsetMin = Vector2.zero;
            _invasionBarText.GetComponent<RectTransform>().offsetMax = Vector2.zero;
            _invasionBarPanel.SetActive(false);
        }

        private void UpdateInvasionBar()
        {
            if (_invasionBarPanel == null) return;
            var ev = WorldEventManager.Instance;
            if (ev != null && ev.IsGoblinArmy)
            {
                _invasionBarPanel.SetActive(true);
                if (_invasionBarFill != null)
                {
                    _invasionBarFill.color = new Color(0.28f, 0.62f, 0.36f, 0.92f);
                    _invasionBarFill.rectTransform.anchorMax = new Vector2(ev.InvasionProgress, 1f);
                }
                if (_invasionBarText != null)
                    _invasionBarText.text = $"哥布林军队 {Mathf.RoundToInt(ev.InvasionProgress * 100f)}%（{ev.InvasionKills}/{ev.InvasionSize}）";
            }
            else if (ev != null && ev.IsSlimeRain)
            {
                _invasionBarPanel.SetActive(true);
                float ratio = Mathf.Clamp01(ev.SlimeRainKills / (float)WorldEventManager.SlimeRainBossThreshold);
                if (_invasionBarFill != null)
                {
                    _invasionBarFill.color = new Color(0.24f, 0.56f, 0.92f, 0.92f);
                    _invasionBarFill.rectTransform.anchorMax = new Vector2(ratio, 1f);
                }
                if (_invasionBarText != null)
                    _invasionBarText.text = $"史莱姆雨 {ev.SlimeRainKills}/{WorldEventManager.SlimeRainBossThreshold}";
            }
            else if (_invasionBarPanel.activeSelf)
            {
                _invasionBarPanel.SetActive(false);
            }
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

        private void BuildNpcPanel(Transform canvasRoot)
        {
            _npcPanel = CreatePanel("NpcDialoguePanel", canvasRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(520f, 180f), SlateDark);

            var portGo = CreatePanel("NpcPortraitBg", _npcPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -14f), new Vector2(64f, 64f), SlateSlot);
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

            _npcTitleText = CreateText("NpcTitle", _npcPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(88f, -12f), new Vector2(416f, 24f), 14, AmberSelect, TextAnchor.MiddleLeft);
            _npcTitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _npcTitleText.verticalOverflow = VerticalWrapMode.Truncate;

            _npcBodyText = CreateText("NpcBody", _npcPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(88f, -40f), new Vector2(416f, 82f), 13, TextPrimary, TextAnchor.UpperLeft);
            _npcBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _npcBodyText.verticalOverflow = VerticalWrapMode.Truncate;
            _npcBodyText.resizeTextForBestFit = true;
            _npcBodyText.resizeTextMinSize = 10;
            _npcBodyText.resizeTextMaxSize = 13;

            CreateActionButton("NpcNextBtn", _npcPanel.transform, new Vector2(14f, -132f), new Vector2(88f, 34f), "对话", () =>
            {
                if (_activeNpc != null && _npcBodyText != null)
                    _npcBodyText.text = _activeNpc.NextDialogueTip();
            });
            CreateActionButton("NpcCheckHouseBtn", _npcPanel.transform, new Vector2(108f, -132f), new Vector2(98f, 34f), "房屋检测", CheckCurrentHousing, _spIconHousing);
            CreateActionButton("NpcSpecialBtn", _npcPanel.transform, new Vector2(212f, -132f), new Vector2(104f, 34f), "功能", OnNpcSpecialAction);
            _npcSpecialBtn = _npcPanel.transform.Find("NpcSpecialBtn").gameObject;
            _npcSpecialBtnText = _npcSpecialBtn.GetComponentInChildren<Text>();
            CreateActionButton("NpcShopBtn", _npcPanel.transform, new Vector2(322f, -132f), new Vector2(96f, 34f), "打开商店", OpenMerchantShop, _spIconShop);
            _npcShopBtn = _npcPanel.transform.Find("NpcShopBtn").gameObject;
            CreateActionButton("NpcCloseBtn", _npcPanel.transform, new Vector2(424f, -132f), new Vector2(82f, 34f), "关闭", CloseNpcDialogue);
            _npcPanel.SetActive(false);

            BuildShopPanel(canvasRoot);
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

            CreateActionButton("BuyBtn", _shopPanel.transform, new Vector2(16f, -284f), new Vector2(128f, 34f), "购买 1 件", BuySelectedShopItem, _spIconShop);
            CreateActionButton("ShopPrevBtn", _shopPanel.transform, new Vector2(154f, -284f), new Vector2(60f, 34f), "上页", () => ChangeShopPage(-1));
            _shopPageText = CreateText("ShopPage", _shopPanel.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(218f, -284f), new Vector2(72f, 34f), 12, TextMuted, TextAnchor.MiddleCenter);
            CreateActionButton("ShopNextBtn", _shopPanel.transform, new Vector2(294f, -284f), new Vector2(60f, 34f), "下页", () => ChangeShopPage(1));
            CreateActionButton("CloseShopBtn", _shopPanel.transform, new Vector2(368f, -284f), new Vector2(96f, 34f), "关闭", () => _shopPanel.SetActive(false));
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
            _currentShopStock = _activeNpc.GetShopStock();
            _shopPage = 0;
            _selectedShopIdx = _currentShopStock.Count > 0 ? 0 : -1;
            if (_shopTitleText != null)
                _shopTitleText.text = $"{_activeNpc.RoleTitle}商店 ({_currentShopStock.Count})";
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

            if (!_inventory.TrySpendCopper(entry.PriceCopper))
            {
                ShowToast("钱币不足！", 1.5f);
                return;
            }
            byte rolled = PrefixUtility.RollRandomPrefix(_inventory.GetItemDef(entry.ItemId));
            if (_inventory.AddItem(entry.ItemId, 1, rolled) > 0)
            {
                // Refund if bag is completely full
                _inventory.AddItem(ItemID.CopperCoin, (int)System.Math.Min(int.MaxValue, entry.PriceCopper));
                ShowToast("背包已满！", 1.5f);
                return;
            }
            SoundManager.PlayMenu(true);
            RefreshShopView();
            RefreshSlots();
        }

        private void OnNpcSpecialAction()
        {
            if (_activeNpc == null || _inventory == null || _player == null) return;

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
                var slot = _inventory.SelectedSlot;
                var def = _inventory.GetSelectedItemDef();
                if (slot.IsEmpty || def == null || def.maxStack > 1 || def.consumable)
                {
                    _npcBodyText.text = "请在快捷栏选中一件可重铸的武器、工具或饰品！";
                    return;
                }
                long cost = System.Math.Max(100, def.value / 3);
                if (!_inventory.TrySpendCopper(cost))
                {
                    _npcBodyText.text = $"重铸需要 {InventoryModel.FormatCoins(cost)}，你的钱币不够！";
                    return;
                }
                byte newPrefix = PrefixUtility.RollRandomPrefix(def);
                if (newPrefix == 0) newPrefix = PrefixUtility.RollRandomPrefix(def);
                slot.prefix = newPrefix;
                _inventory.SetSlot(_inventory.SelectedIndex, slot);
                SoundManager.PlayMenu(true);
                RefreshSlots();
                _npcBodyText.text = $"重铸成功（花费 {InventoryModel.FormatCoins(cost)}）！获得：{PrefixUtility.FormatItemName(def, newPrefix)}";
            }
            else if (_activeNpc.CanHeal)
            {
                var save = _player.SaveData;
                if (save == null) return;
                int missingHp = Mathf.Max(0, save.StatLifeMax - save.StatLife);
                long cost = missingHp * 75L;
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

        private void OpenNpcDialogue(TownNpcEntity npc)
        {
            if (npc == null || _npcPanel == null) return;
            if (_npcPanel.activeSelf && _activeNpc == npc)
            {
                CloseNpcDialogue();
                return;
            }
            _activeNpc = npc;
            if (_npcShopBtn != null)
                _npcShopBtn.SetActive(npc.HasShop);
            if (_npcSpecialBtn != null)
            {
                bool hasSpecial = npc.CanQueryRecipes || npc.CanReforge || npc.CanHeal;
                _npcSpecialBtn.SetActive(hasSpecial);
                if (_npcSpecialBtnText != null && hasSpecial)
                    _npcSpecialBtnText.text = npc.CanQueryRecipes ? "查材料配方" : (npc.CanReforge ? "重铸手持" : "治疗回满");
            }
            if (_npcPortraitImg != null)
            {
                Sprite port = npc.Kind == TownNpcKind.Merchant ? _spPortraitMerchant : _spPortraitGuide;
                _npcPortraitImg.sprite = port;
                _npcPortraitImg.enabled = port != null;
            }
            RefreshNpcHeader();
            _npcBodyText.text = npc.NextDialogueTip();
            _npcPanel.SetActive(true);
        }

        private void CloseNpcDialogue()
        {
            if (_npcPanel != null)
                _npcPanel.SetActive(false);
            if (_shopPanel != null)
                _shopPanel.SetActive(false);
        }

        private void RefreshNpcHeader()
        {
            if (_activeNpc == null || _npcTitleText == null) return;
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
