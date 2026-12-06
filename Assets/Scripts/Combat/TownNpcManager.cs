using System;
using System.Collections.Generic;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.Fishing;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.UI;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    /// <summary>
    /// Vanilla-aligned Town NPC arrival, housing assignment, world progression tracking,
    /// and Angler daily fishing quest coordinator.
    /// </summary>
    public partial class TownNpcManager : MonoBehaviour
    {
        public static bool DownedKingSlime { get; set; }
        public static bool DownedEyeOfCthulhu { get; set; }
        public static bool DownedEvilBoss { get; set; }
        public static bool DownedQueenBee { get; set; }
        public static bool DownedSkeletron
        {
            get => FishingSystem.DownedBoss3;
            set => FishingSystem.DownedBoss3 = value;
        }
        public static bool IsHardmode => DownedWallOfFlesh || FishingSystem.HardMode;
        public static bool DownedWallOfFlesh { get; set; }
        public static bool DownedGoblinArmy { get; set; }
        public static bool VisitedOcean { get; set; }
        public static int EnemiesDefeatedCount { get; set; }
        public static int AnglerQuestsCompleted { get; set; }

        public static bool AnyBossDefeated =>
            DownedKingSlime || DownedEyeOfCthulhu || DownedEvilBoss ||
            DownedQueenBee || DownedSkeletron || DownedWallOfFlesh;

        private struct QuestFishDef
        {
            public int ItemId;
            public string LocationHint;
        }

        private static readonly QuestFishDef[] QuestPool =
        {
            new QuestFishDef { ItemId = 2472, LocationHint = "森林地表水域" },
            new QuestFishDef { ItemId = 2487, LocationHint = "任意地表水域" },
            new QuestFishDef { ItemId = 2460, LocationHint = "地表或地下土层" },
            new QuestFishDef { ItemId = 2458, LocationHint = "地下或洞穴水域" },
            new QuestFishDef { ItemId = 2469, LocationHint = "地下或洞穴水域" },
            new QuestFishDef { ItemId = 2452, LocationHint = "地表丛林水域" },
            new QuestFishDef { ItemId = 2470, LocationHint = "雪原地表或地下" },
            new QuestFishDef { ItemId = 2456, LocationHint = "海洋水域" },
            new QuestFishDef { ItemId = 4393, LocationHint = "沙漠绿洲水域" },
            new QuestFishDef { ItemId = 2454, LocationHint = "腐化之地水域" },
            new QuestFishDef { ItemId = 2463, LocationHint = "猩红之地水域" },
            new QuestFishDef { ItemId = 2453, LocationHint = "高空漂浮岛湖泊" }
        };

        private static readonly int[] CoreTownNpcOrder =
        {
            NPCID.Guide,
            NPCID.Merchant,
            NPCID.Nurse,
            NPCID.Demolitionist,
            NPCID.ArmsDealer,
            NPCID.Dryad,
            NPCID.Angler,
            NPCID.BestiaryGirl,
            NPCID.DyeTrader,
            NPCID.Painter,
            NPCID.GoblinTinkerer,
            NPCID.Mechanic,
            NPCID.Clothier
        };

        private WorldMap _world;
        private GameContentCatalog _catalog;
        private PlayerController2D _player;
        private InventoryModel _inventory;
        private GameHUD _hud;
        private float _checkTimer = 1.0f;
        private bool _wasDayTime = true;

        public static void ResetProgress()
        {
            DownedKingSlime = false;
            DownedEyeOfCthulhu = false;
            DownedEvilBoss = false;
            DownedQueenBee = false;
            DownedSkeletron = false;
            DownedWallOfFlesh = false;
            DownedGoblinArmy = false;
            VisitedOcean = false;
            EnemiesDefeatedCount = 0;
            AnglerQuestsCompleted = 0;
            FishingSystem.CurrentAnglerQuestFish = -1;
            FishingSystem.AnglerQuestFinished = false;
        }

        public static void NotifyNpcDefeated(WorldMap world, int npcId, bool isBoss)
        {
            EnemiesDefeatedCount++;
            if (!isBoss) return;
            switch (npcId)
            {
                case NPCID.KingSlime: DownedKingSlime = true; break;
                case NPCID.EyeofCthulhu: DownedEyeOfCthulhu = true; break;
                case NPCID.EaterofWorldsHead:
                case NPCID.BrainofCthulhu: DownedEvilBoss = true; break;
                case NPCID.QueenBee: DownedQueenBee = true; break;
                case NPCID.SkeletronHead:
                    world.DownedSkeletron = DownedSkeletron = true;
                    break;
                case NPCID.Plantera:
                    world.DownedPlantera = WiringSystem.IsPlanteraDefeated = true;
                    break;
                case NPCID.Golem:
                    world.DownedGolem = true;
                    break;
                case NPCID.SkeletronPrime:
                    world.MechanicalBosses.SkeletronPrime = world.MechanicalBosses.Any = true;
                    break;
                case NPCID.TheDestroyer:
                    world.MechanicalBosses.Destroyer = world.MechanicalBosses.Any = true;
                    break;
                case NPCID.Spazmatism:
                case NPCID.Retinazer:
                    world.MechanicalBosses.Twins = world.MechanicalBosses.Any = true;
                    break;
                case NPCID.WallofFlesh:
                    DownedWallOfFlesh = true;
                    world.HardMode = true;
                    break;
            }
        }

        public static void NotifyGoblinArmyDefeated()
        {
            DownedGoblinArmy = true;
        }

        public void Initialize(
            WorldMap world,
            GameContentCatalog catalog,
            PlayerController2D player,
            InventoryModel inventory,
            GameHUD hud,
            EnemyManager enemies = null)
        {
            _world = world;
            _catalog = catalog;
            _player = player;
            _inventory = inventory;
            _hud = hud;
            _dungeonEnemyManager = enemies;
            _checkTimer = 1.0f;
            _wasDayTime = world != null && world.DayTime;
            DownedSkeletron = world?.DownedSkeletron == true;
            WiringSystem.IsPlanteraDefeated = world?.DownedPlantera == true;
            InitializeDungeonNpcs();
            if (FishingSystem.CurrentAnglerQuestFish <= 0)
                RollDailyAnglerQuest(world);
        }

        public void ClearSpawnedTownNpcs(TownNpcEntity keepGuide = null)
        {
            for (int i = TownNpcEntity.ActiveTownNpcs.Count - 1; i >= 0; i--)
            {
                var npc = TownNpcEntity.ActiveTownNpcs[i];
                if (npc == null || ReferenceEquals(npc, keepGuide)) continue;
                npc.gameObject.SetActive(false);
                Destroy(npc.gameObject);
            }
        }

        private void Update()
        {
            if (_world == null || _inventory == null || _player == null) return;

            bool isDay = _world.DayTime;
            if (isDay && !_wasDayTime)
                RollDailyAnglerQuest(_world);
            _wasDayTime = isDay;

            _checkTimer -= Time.deltaTime;
            if (_checkTimer > 0f) return;
            _checkTimer = 2.0f;
            UpdateDungeonNpcs(isDay);

            if (!isDay) return;
            if (EnemyEntity.ActiveBoss != null && EnemyEntity.ActiveBoss.IsAlive) return;

            int ptx = WorldMap.WorldToTileX(_player.Center.x);
            int beachMargin = _world.Width >= 3000 ? 340 : Math.Max(80, _world.Width / 12);
            if (ptx < beachMargin || ptx >= _world.Width - beachMargin)
                VisitedOcean = true;

            ProcessHousingAndArrivals();
        }

        public bool IsNpcPresent(int npcId)
        {
            for (int i = 0; i < TownNpcEntity.ActiveTownNpcs.Count; i++)
            {
                var n = TownNpcEntity.ActiveTownNpcs[i];
                if (n != null && n.NpcId == npcId) return true;
            }
            return false;
        }

        public bool IsNpcUnlocked(int npcId)
        {
            switch (npcId)
            {
                case NPCID.Guide:
                    return true;
                case NPCID.Merchant:
                    return _inventory != null && _inventory.GetTotalCopper() >= 5000;
                case NPCID.Nurse:
                    return IsNpcPresent(NPCID.Merchant) && _player != null && _player.SaveData != null && _player.SaveData.StatLifeMax > 100;
                case NPCID.Demolitionist:
                    return IsNpcPresent(NPCID.Merchant) && _inventory != null &&
                           (_inventory.HasItemInInventory(ItemID.Bomb) ||
                            _inventory.HasItemInInventory(ItemID.StickyBomb) ||
                            _inventory.HasItemInInventory(ItemID.BouncyBomb) ||
                            _inventory.HasItemInInventory(ItemID.Dynamite) ||
                            _inventory.HasItemInInventory(ItemID.Grenade) ||
                            _inventory.HasItemInInventory(ItemID.ScarabBomb));
                case NPCID.ArmsDealer:
                    return HasGunOrBullets();
                case NPCID.Dryad:
                    return AnyBossDefeated;
                case NPCID.GoblinTinkerer:
                    return DownedGoblinArmy;
                case NPCID.Mechanic:
                    return _world?.SavedMechanic == true;
                case NPCID.Clothier:
                    return _world?.DownedSkeletron == true;
                case NPCID.Angler:
                    return VisitedOcean || CountTownResidents() >= 3;
                case NPCID.BestiaryGirl:
                    return EnemiesDefeatedCount >= 15;
                case NPCID.DyeTrader:
                    return AnyBossDefeated || CountTownResidents() >= 4;
                case NPCID.Painter:
                    return CountTownResidents() >= 5;
                default:
                    return false;
            }
        }

        private static int CountTownResidents()
        {
            int count = 0;
            foreach (var npc in TownNpcEntity.ActiveTownNpcs)
                if (npc != null && !npc.IsDungeonEncounterNpc)
                    count++;
            return count;
        }

        private bool HasGunOrBullets()
        {
            if (_inventory == null) return false;
            for (int i = 0; i < InventoryModel.TotalSlotCount; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (slot.IsEmpty) continue;
                var def = _inventory.GetItemDef(slot.itemId);
                if (def == null) continue;
                if (def.useAmmo == ItemID.MusketBall || def.ammo == ItemID.MusketBall) return true;
            }
            return false;
        }

        private void ProcessHousingAndArrivals()
        {
            // Ensure Merchant can still appear in starter/tutorial worlds even before housing is built
            if (!IsNpcPresent(NPCID.Merchant) && IsNpcUnlocked(NPCID.Merchant))
                SpawnTownNpc(NPCID.Merchant, -5, null, announce: true);

            var vacantHomes = FindVacantRooms();
            int roomCursor = 0;

            for (int i = 0; i < TownNpcEntity.ActiveTownNpcs.Count && roomCursor < vacantHomes.Count; i++)
            {
                var npc = TownNpcEntity.ActiveTownNpcs[i];
                if (npc == null || npc.HasHome || npc.IsDungeonEncounterNpc) continue;
                var home = vacantHomes[roomCursor++];
                npc.AssignHome(home.x, home.y);
            }

            if (roomCursor >= vacantHomes.Count)
                return;

            for (int i = 0; i < CoreTownNpcOrder.Length; i++)
            {
                int id = CoreTownNpcOrder[i];
                if (IsNpcPresent(id) || !IsNpcUnlocked(id)) continue;
                var home = vacantHomes[roomCursor++];
                SpawnTownNpc(id, 0, home, announce: true);
                break; // One arrival per check tick like vanilla
            }
        }

        private List<(int x, int y)> FindVacantRooms()
        {
            var rooms = new List<(int x, int y)>();
            if (_world == null) return rooms;

            int ptx = _player != null ? WorldMap.WorldToTileX(_player.Center.x) : _world.SpawnX;
            int pty = _player != null ? WorldMap.WorldToTileY(_player.Center.y) : _world.SpawnY;
            int minX = Math.Max(6, Math.Min(_world.SpawnX, ptx) - 80);
            int maxX = Math.Min(_world.Width - 7, Math.Max(_world.SpawnX, ptx) + 80);
            int minY = Math.Max(6, Math.Min(_world.SpawnY, pty) - 36);
            int maxY = Math.Min(_world.Height - 7, Math.Max(_world.SpawnY, pty) + 36);

            for (int x = minX; x <= maxX; x += 6)
            {
                for (int y = minY; y <= maxY; y += 5)
                {
                    if (TileRules.IsSolid(_world, x, y)) continue;
                    ushort wall = _world.GetWallType(x, y);
                    if (!TileRules.IsValidHouseWall(wall)) continue;

                    var res = WorldRoomChecker.CheckRoom(_world, x, y);
                    if (!res.IsValid) continue;

                    bool duplicate = false;
                    for (int r = 0; r < rooms.Count; r++)
                    {
                        if (Math.Abs(rooms[r].x - res.HomeX) <= 4 && Math.Abs(rooms[r].y - res.HomeY) <= 4)
                        {
                            duplicate = true;
                            break;
                        }
                    }
                    if (duplicate || IsHomeOccupied(res.HomeX, res.HomeY)) continue;
                    rooms.Add((res.HomeX, res.HomeY));
                }
            }
            return rooms;
        }

        private static bool IsHomeOccupied(int homeX, int homeY)
        {
            for (int i = 0; i < TownNpcEntity.ActiveTownNpcs.Count; i++)
            {
                var n = TownNpcEntity.ActiveTownNpcs[i];
                if (n != null && n.HasHome && Math.Abs(n.HomeX - homeX) <= 4 && Math.Abs(n.HomeY - homeY) <= 4)
                    return true;
            }
            return false;
        }

        public TownNpcEntity SpawnTownNpc(int npcId, int spawnOffsetX, (int x, int y)? homeSpot, bool announce)
        {
            var go = new GameObject($"TownNPC_{npcId}");
            var npc = go.AddComponent<TownNpcEntity>();
            npc.InitializeByNpcId(_world, _catalog, npcId, spawnOffsetX);
            if (npcId == NPCID.Clothier) npc.ClothierKilled += OnClothierKilled;
            if (homeSpot.HasValue)
            {
                npc.AssignHome(homeSpot.Value.x, homeSpot.Value.y);
                npc.transform.position = new Vector3(WorldMap.TileToWorldX(homeSpot.Value.x), -homeSpot.Value.y, -0.08f);
            }
            if (announce && _hud != null)
            {
                string msg = VanillaLocalization.FormatNpcArrived($"{npc.RoleTitle}{npc.NpcName}");
                _hud.AddVanillaMessage(msg, VanillaChatColors.NpcArrival);
            }
            return npc;
        }

        public int SpawnAllCoreTownNpcsNearPlayer()
        {
            if (_world == null) return 0;
            int spawned = 0;
            int offset = -12;
            for (int i = 0; i < CoreTownNpcOrder.Length; i++)
            {
                int id = CoreTownNpcOrder[i];
                if (IsNpcPresent(id)) continue;
                SpawnTownNpc(id, offset, null, announce: true);
                offset += 3;
                spawned++;
            }
            return spawned;
        }

        // =====================================================================
        // Angler Daily Fishing Quest & Reward Pool
        // =====================================================================

        private static readonly System.Random QuestRng = new System.Random();

        public static void RollDailyAnglerQuest(WorldMap world = null, int? seedOverride = null)
        {
            int idx = seedOverride.HasValue
                ? Math.Abs(seedOverride.Value) % QuestPool.Length
                : QuestRng.Next(0, QuestPool.Length);
            FishingSystem.CurrentAnglerQuestFish = QuestPool[idx].ItemId;
            FishingSystem.AnglerQuestFinished = false;
        }

        public static string GetCurrentQuestHint()
        {
            int qId = FishingSystem.CurrentAnglerQuestFish;
            for (int i = 0; i < QuestPool.Length; i++)
            {
                if (QuestPool[i].ItemId == qId)
                    return QuestPool[i].LocationHint;
            }
            return "任意对应群系水域";
        }

        public static string GetAnglerQuestStatusText(InventoryModel inv)
        {
            if (FishingSystem.AnglerQuestFinished)
                return $"今天的钓鱼差事已经完成了（累计完成 {AnglerQuestsCompleted} 次），明天黎明再来找我吧！";

            if (FishingSystem.CurrentAnglerQuestFish <= 0)
                RollDailyAnglerQuest();

            int qId = FishingSystem.CurrentAnglerQuestFish;
            var def = ResolveItemDef(inv, qId);
            string fishName = def != null && !string.IsNullOrEmpty(def.nameZh) ? def.nameZh : $"任务鱼 #{qId}";
            string hint = GetCurrentQuestHint();
            bool hasFish = inv != null && inv.HasItemInInventory(qId);
            return hasFish
                ? $"太棒了！你已经钓到了「{fishName}」！再次点击「钓鱼任务」即可交付并领取奖励。"
                : $"今天的任务鱼是「{fishName}」，听说它常在【{hint}】出没。钓到后带回来给我！（已完成 {AnglerQuestsCompleted} 次）";
        }

        public static bool TryTurnInAnglerQuest(InventoryModel inv, out string summary)
        {
            summary = string.Empty;
            if (inv == null) return false;
            if (FishingSystem.AnglerQuestFinished)
            {
                summary = GetAnglerQuestStatusText(inv);
                return false;
            }

            int qId = FishingSystem.CurrentAnglerQuestFish;
            if (qId <= 0 || !inv.HasItemInInventory(qId))
            {
                summary = GetAnglerQuestStatusText(inv);
                return false;
            }

            inv.ConsumeItem(qId, 1);
            FishingSystem.AnglerQuestFinished = true;
            AnglerQuestsCompleted++;

            var rewards = new List<string>(4);
            long coinReward = 2500L + Math.Min(5000L, AnglerQuestsCompleted * 250L);
            inv.AddCoins(coinReward);
            rewards.Add(InventoryModel.FormatCoins(coinReward));

            // Bait reward
            int baitId = AnglerQuestsCompleted >= 15 ? ItemID.MasterBait
                : (AnglerQuestsCompleted >= 5 ? ItemID.JourneymanBait : ItemID.ApprenticeBait);
            int baitCount = QuestRng.Next(2, 5);
            inv.AddItem(baitId, baitCount);
            rewards.Add($"{GetItemDisplayName(inv, baitId)} x{baitCount}");

            // Potion reward
            int[] potions = { ItemID.FishingPotion, ItemID.SonarPotion, ItemID.CratePotion };
            int potId = potions[QuestRng.Next(0, potions.Length)];
            inv.AddItem(potId, 2);
            rewards.Add($"{GetItemDisplayName(inv, potId)} x2");

            // Milestone or rare Angler equipment reward
            int bonusItem = 0;
            if (AnglerQuestsCompleted == 5) bonusItem = ItemID.FuzzyCarrot;
            else if (AnglerQuestsCompleted == 10) bonusItem = 2367; // AnglerHat
            else if (AnglerQuestsCompleted == 15) bonusItem = 2368; // AnglerVest
            else if (AnglerQuestsCompleted == 20) bonusItem = 2369; // AnglerPants
            else if (AnglerQuestsCompleted == 30) bonusItem = ItemID.GoldenFishingRod;
            else if (QuestRng.NextDouble() < 0.25)
            {
                int[] rarePool =
                {
                    ItemID.HighTestFishingLine, ItemID.AnglerEarring, ItemID.TackleBox,
                    ItemID.GoldenBugNet, ItemID.BottomlessBucket, ItemID.SuperAbsorbantSponge
                };
                bonusItem = rarePool[QuestRng.Next(0, rarePool.Length)];
            }
            if (bonusItem > 0)
            {
                inv.AddItem(bonusItem, 1);
                rewards.Add(GetItemDisplayName(inv, bonusItem));
            }

            summary = $"任务完成（第 {AnglerQuestsCompleted} 次）！获得奖励：{string.Join("、", rewards)}";
            return true;
        }

        private static ItemDefinition ResolveItemDef(InventoryModel inv, int itemId)
        {
            if (inv != null) return inv.GetItemDef(itemId);
            if (GameDataRegistry.IsInitialized && GameDataRegistry.Items != null &&
                GameDataRegistry.Items.TryGet(itemId, out var def))
                return def;
            return null;
        }

        private static string GetItemDisplayName(InventoryModel inv, int itemId)
        {
            var def = ResolveItemDef(inv, itemId);
            if (def == null) return $"#{itemId}";
            return !string.IsNullOrEmpty(def.nameZh) ? def.nameZh : def.internalName;
        }
    }
}
