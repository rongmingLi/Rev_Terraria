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
    public partial class GameHUD : MonoBehaviour
    {
        private GameBootstrap _bootstrap;
        private InventoryModel _inventory;
        private ItemDatabase _itemDb;
        private RecipeDatabase _recipeDb;
        private GameContentCatalog _catalog;
        private readonly UISpriteAssets _spriteAssets = new UISpriteAssets();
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

        internal bool IsMapHandlingZoom => _minimap != null && _minimap.IsHandlingZoom;

        public bool IsGamepadOrModalBlockingWorld =>
            (_minimap != null && _minimap.IsFullMapOpen) ||
            (_optionsMenuPanel != null && _optionsMenuPanel.activeSelf) ||
            (_shopPanel != null && _shopPanel.activeSelf) ||
            (_reforgePanel != null && _reforgePanel.activeSelf) ||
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
        private Text _autoSwingBtnText;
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
        private int _lastClockMinuteKey = int.MinValue;
        private int _lastCoordDxFeet = int.MinValue;
        private int _lastBiomeDyFeet = int.MinValue;
        private bool _lastBiomeBlood;
        private string _lastBiomeLoc;
        private readonly int[] _lastBuffDisplayKey = new int[PlayerController2D.MaxBuffs];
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
        private readonly Dictionary<int, Sprite> _npcHeadCache = new Dictionary<int, Sprite>();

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
            _lastClockMinuteKey = int.MinValue;
            _lastCoordDxFeet = int.MinValue;
            _lastBiomeDyFeet = int.MinValue;
            _lastBiomeLoc = null;
            for (int i = 0; i < _lastBuffDisplayKey.Length; i++)
                _lastBuffDisplayKey[i] = int.MinValue;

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
            _spriteAssets.Dispose();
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
    }
}
