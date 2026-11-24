using System;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.Data;
using TerrariaMod.Fishing;
using TerrariaMod.ID;
using TerrariaMod.UI;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {
        public int FishingSkill { get; set; }
        public bool AccFishingLine { get; set; }
        public bool AccTackleBox { get; set; }
        public bool AccLavaFishing { get; set; }
        public bool AccFishingBobber { get; set; }
        public bool SonarPotion => HasBuff(BuffID.Sonar);
        public bool CratePotion => HasBuff(BuffID.Crate);
        public bool UsedGummyWorm { get; set; }
        public int OverrideFishingBobber { get; set; } = -1;
        public int ChumBucketsInWater { get; set; }
        public float Luck { get; set; }

        /// <summary>
        /// Resets equipment-derived fishing stats at the beginning of RefreshAccessoryEffects.
        /// </summary>
        public void ResetFishingEquipStats()
        {
            FishingSkill = 0;
            AccFishingLine = false;
            AccTackleBox = false;
            AccLavaFishing = false;
            AccFishingBobber = false;
            OverrideFishingBobber = -1;
        }

        /// <summary>
        /// Evaluates a single equipped armor or accessory item ID for fishing bonuses
        /// (Angler Armor 2367..2369, 1.4.5 Upgraded Fishing Armor 5591..5593, Angler Earring 2374,
        /// Angler Tackle Bag 3721, Lavaproof Tackle Bag 5064, High Test Fishing Line 2373,
        /// Tackle Box 2375, Lavaproof Fishing Hook 4881, and 8 Fishing Bobbers 5139..5146 with boolean deduplication +10).
        /// </summary>
        public void EvaluateFishingEquipItem(int itemId)
        {
            if (itemId <= 0) return;

            switch (itemId)
            {
                // Angler Armor (2367..2369) & 1.4.5 Upgraded Captain Fishing Armor (5591..5593): +5 each
                case 2367:
                case 2368:
                case 2369:
                case 5591:
                case 5592:
                case 5593:
                    FishingSkill += 5;
                    break;

                // Angler Earring (2374): +10 fishing power
                case 2374:
                    FishingSkill += 10;
                    break;

                // High Test Fishing Line (2373): prevents line breakage
                case 2373:
                    AccFishingLine = true;
                    break;

                // Tackle Box (2375): reduces bait consumption chance
                case 2375:
                    AccTackleBox = true;
                    break;

                // Angler Tackle Bag (3721): +10 fishing power + line + tackle box
                case 3721:
                    FishingSkill += 10;
                    AccFishingLine = true;
                    AccTackleBox = true;
                    break;

                // Lavaproof Fishing Hook (4881): enables lava fishing
                case 4881:
                    AccLavaFishing = true;
                    break;

                // Lavaproof Tackle Bag (5064): +10 fishing power + line + tackle box + lava fishing
                case 5064:
                    FishingSkill += 10;
                    AccFishingLine = true;
                    AccTackleBox = true;
                    AccLavaFishing = true;
                    break;

                // 8 Fishing Bobber accessories (5139..5146): boolean deduplicated +10 & bobber projectile override (986..993)
                case 5139:
                case 5140:
                case 5141:
                case 5142:
                case 5143:
                case 5144:
                case 5145:
                case 5146:
                    if (!AccFishingBobber)
                    {
                        AccFishingBobber = true;
                        FishingSkill += 10;
                    }
                    OverrideFishingBobber = itemId - 4153; // Maps 5139..5146 -> ProjectileID 986..993
                    break;
            }
        }

        /// <summary>
        /// 1:1 Vanilla `Player.Fishing_GetBestFishingPole` (RVA 0x13DC624):
        /// Checks active/selected slot first; if not a fishing pole, scans all 58 inventory slots
        /// (`0..57`) for the pole with strictly highest `fishingPole` power.
        /// </summary>
        public void Fishing_GetBestFishingPole(out int polePower, out int poleItemType)
        {
            polePower = 0;
            poleItemType = 0;
            if (_inventory == null) return;

            var activeSlot = _inventory.GetActiveUseSlot();
            if (!activeSlot.IsEmpty)
            {
                int p = FishingSystem.GetPolePower(activeSlot.itemId);
                if (p > 0)
                {
                    polePower = p;
                    poleItemType = activeSlot.itemId;
                    return;
                }
            }

            for (int i = 0; i < InventoryModel.TotalSlotCount; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (slot.IsEmpty) continue;
                int p = FishingSystem.GetPolePower(slot.itemId);
                if (p > polePower)
                {
                    polePower = p;
                    poleItemType = slot.itemId;
                }
            }
        }

        /// <summary>
        /// 1:1 Vanilla `Player.Fishing_GetBait` (RVA 0x13DC6A8):
        /// Priority 1: Ammo slots `54..57`; Priority 2: Main inventory slots `0..49`.
        /// Returns the first item with `stack &gt;= 1` and `bait &gt;= 1`.
        /// </summary>
        public void Fishing_GetBait(out int baitPower, out int baitItemType, out int baitSlotIndex)
        {
            baitPower = 0;
            baitItemType = 0;
            baitSlotIndex = -1;
            if (_inventory == null) return;

            // Priority 1: Ammo slots 54..57
            int ammoEnd = InventoryModel.AmmoSlotStart + InventoryModel.AmmoSlotCount;
            for (int i = InventoryModel.AmmoSlotStart; i < ammoEnd; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (slot.IsEmpty) continue;
                int bp = FishingSystem.GetBaitPower(slot.itemId);
                if (bp >= 1)
                {
                    baitPower = bp;
                    baitItemType = slot.itemId;
                    baitSlotIndex = i;
                    return;
                }
            }

            // Priority 2: Main inventory slots 0..49
            for (int i = 0; i < InventoryModel.MainSlotCount; i++)
            {
                var slot = _inventory.GetSlot(i);
                if (slot.IsEmpty) continue;
                int bp = FishingSystem.GetBaitPower(slot.itemId);
                if (bp >= 1)
                {
                    baitPower = bp;
                    baitItemType = slot.itemId;
                    baitSlotIndex = i;
                    return;
                }
            }
        }

        public void Fishing_GetBait(out int baitPower, out int baitItemType) =>
            Fishing_GetBait(out baitPower, out baitItemType, out _);

        /// <summary>
        /// 1:1 Vanilla `Player.GetFishingConditions` (RVA 0x13DC4CC):
        /// Aggregates pole power, bait power, equipment bonuses, Fishing Potion (+15),
        /// Tipsy (+5), floating in water (+5), sitting/near chair (+5), Gummy Worm (+3),
        /// and multiplies by `FishingSystem.GetPowerMultiplier(_world)`.
        /// </summary>
        public PlayerFishingConditions GetFishingConditions()
        {
            RefreshFishingEquipSnapshot();

            var cond = new PlayerFishingConditions();
            Fishing_GetBestFishingPole(out cond.PolePower, out cond.PoleItemType);
            Fishing_GetBait(out cond.BaitPower, out cond.BaitItemType);

            // Truffle Worm (2673) or missing pole/bait short-circuits FinalFishingLevel to 0
            if (cond.BaitItemType == 2673 || cond.BaitPower == 0 || cond.PolePower == 0)
            {
                cond.LevelMultipliers = 0f;
                cond.FinalFishingLevel = 0;
                return cond;
            }

            int level = cond.PolePower + cond.BaitPower + FishingSkill;
            if (HasBuff(BuffID.Fishing)) level += 15;
            if (HasBuff(BuffID.Tipsy)) level += 5;
            if (IsFloatingInWaterForFishing()) level += 5;
            if (IsSittingOrNearChairForFishing()) level += 5;
            if (UsedGummyWorm) level += 3;

            cond.LevelMultipliers = FishingSystem.GetPowerMultiplier(_world);
            cond.FinalFishingLevel = (int)(level * cond.LevelMultipliers);
            return cond;
        }

        private void RefreshFishingEquipSnapshot()
        {
            ResetFishingEquipStats();
            if (_inventory == null) return;
            for (int i = 0; i < InventoryModel.EquipSlotCount; i++)
            {
                var eq = _inventory.GetEquipSlot(i);
                if (!eq.IsEmpty)
                    EvaluateFishingEquipItem(eq.itemId);
            }
        }

        private bool IsFloatingInWaterForFishing()
        {
            if (!IsWet || IsSubmerged) return false;
            if (_inventory != null)
            {
                for (int i = 3; i < InventoryModel.EquipSlotCount; i++)
                {
                    if (_inventory.GetEquipSlot(i).itemId == ItemID.FloatingTube)
                        return true;
                }
            }
            return IsMounted;
        }

        private bool IsSittingOrNearChairForFishing()
        {
            if (_world == null || !_isGrounded) return false;
            int ptx = WorldMap.WorldToTileX(Center.x);
            int pty = WorldMap.WorldToTileY(Center.y);
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    int x = ptx + dx;
                    int y = pty + dy;
                    if (!_world.InBounds(x, y) || !_world.IsActive(x, y)) continue;
                    ushort t = _world.GetTileType(x, y);
                    if (t == TileID.Chairs || t == 497) // Chairs / Toilets
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Returns true if the given item is a fishing pole, Chum Bucket (4608), or Gummy Worm (5341).
        /// </summary>
        public static bool IsFishingPoleOrChumItem(ItemDefinition def)
        {
            if (def == null) return false;
            if (def.id == 4608 || def.id == 5341) return true;
            return FishingSystem.GetPolePower(def.id) > 0;
        }

        /// <summary>
        /// Handles using a fishing pole or Chum Bucket (4608) / Gummy Worm (5341):
        /// - If the player already has an active bobber in the world, triggers `PullFishingBobbers`
        ///   (settling line breakage, bait consumption, and item reward or Blood Moon enemy spawn).
        /// - If not, checks bait and spawns the fishing bobber projectile (or throws a Chum Bucket).
        /// </summary>
        public bool TryUseFishingPoleOrChum(
            ItemDefinition def,
            Vector2 targetWorld,
            TerrariaWorldController worldCtrl,
            EnemyManager enemyMgr)
        {
            if (def == null || _world == null) return false;

            // Permanent Gummy Worm upgrade (+3 fishing skill)
            if (def.id == 5341)
            {
                if (UsedGummyWorm) return false;
                UsedGummyWorm = true;
                _inventory?.ConsumeSelected(1);
                TriggerSwing(0.3f, 2);
                SoundManager.PlayMenu(true);
                return true;
            }

            // Chum Bucket (4608): throw into water to increment pond chum count (up to +20 fishing power)
            if (def.id == 4608)
            {
                int tx = WorldMap.WorldToTileX(targetWorld.x);
                int ty = WorldMap.WorldToTileY(targetWorld.y);
                for (int step = 0; step < 12 && _world.InBounds(tx, ty); step++, ty++)
                {
                    int idx = _world.Index(tx, ty);
                    if (_world.Liquid[idx] > 0 && _world.LiquidType[idx] == 0)
                        break;
                }
                if (_world.InBounds(tx, ty))
                {
                    FishingSystem.RegisterChumBucketAt(tx, ty);
                    ChumBucketsInWater = Mathf.Min(3, ChumBucketsInWater + 1);
                }
                _inventory?.ConsumeSelected(1);
                TriggerSwing(0.28f, 1);
                SoundManager.PlaySplash(false);
                Vector2 chumPos = new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty));
                DustManager.SpawnColorBurst(chumPos, new Color(0.85f, 0.22f, 0.25f, 0.9f), 12, 5f);
                return true;
            }

            int polePower = FishingSystem.GetPolePower(def.id);
            if (polePower <= 0)
                return false;
            int poleAnimationTicks = def.useAnimation > 0 ? def.useAnimation : def.useTime;

            float dx = targetWorld.x - Center.x;
            if (Mathf.Abs(dx) > 0.1f)
                SetFacing(dx > 0f ? 1 : -1);

            // 1. Check if player already has active bobber(s) -> PullFishingBobbers
            bool hadActiveBobber = false;
            for (int i = ProjectileEntity.ActiveProjectiles.Count - 1; i >= 0; i--)
            {
                var proj = ProjectileEntity.ActiveProjectiles[i];
                if (proj == null || !proj.IsPlayerFishingBobber(this))
                    continue;

                hadActiveBobber = true;
                if (proj.BobberAi0 == 0f)
                    PullSingleFishingBobber(proj, worldCtrl, enemyMgr);
            }

            if (hadActiveBobber)
            {
                TriggerSwing(poleAnimationTicks > 0 ? poleAnimationTicks / 60f : 0.25f, 1);
                SoundManager.PlaySwing();
                return true;
            }

            // 2. No active bobber -> verify bait and cast a new bobber projectile
            Fishing_GetBait(out int baitPower, out int baitItemType);
            if (baitPower <= 0 || baitItemType <= 0)
                return false;

            RefreshFishingEquipSnapshot();
            int bobberProjId = OverrideFishingBobber >= 0
                ? OverrideFishingBobber
                : FishingSystem.GetPoleBobberProjectile(def.id, def);

            Vector2 dir = targetWorld - Center;
            if (dir.sqrMagnitude < 0.01f)
                dir = new Vector2(_facing, 0.35f);
            float dist = Mathf.Clamp(dir.magnitude, 2f, 18f);
            Vector2 shootVel = dir.normalized * Mathf.Lerp(11f, 22f, (dist - 2f) / 16f);
            shootVel.y += 3.5f;

            var go = new GameObject($"FishingBobber_{bobberProjId}");
            var bobber = go.AddComponent<ProjectileEntity>();
            Sprite sp = enemyMgr != null ? enemyMgr.GetProjectileSprite(bobberProjId) : null;
            bobber.InitializeFishingBobber(bobberProjId, def.id, _world, worldCtrl, this, enemyMgr, sp, Center + new Vector2(_facing * 0.6f, 0.4f), shootVel);

            TriggerSwing(poleAnimationTicks > 0 ? poleAnimationTicks / 60f : 0.28f, 1);
            SoundManager.PlaySwing();
            return true;
        }

        /// <summary>
        /// 1:1 Vanilla `Player.ItemCheck_PullFishingBobbers` (RVA 0x1403CE0):
        /// Resolves bait consumption, 1/7 line breakage, item catch transfer, or Blood Moon / Duke Fishron enemy spawn.
        /// </summary>
        private void PullSingleFishingBobber(
            ProjectileEntity bobber,
            TerrariaWorldController worldCtrl,
            EnemyManager enemyMgr)
        {
            if (bobber == null) return;

            bobber.BeginBobberRetract();

            // Check if bobber is currently in an active bite window (ai[1] < 0 && localAI[1] != 0)
            if (bobber.BobberAi1 >= 0f || Mathf.Approximately(bobber.BobberLocalAi1, 0f))
                return;

            int catchCode = Mathf.RoundToInt(bobber.BobberLocalAi1);
            int baitTypeToUse = Mathf.RoundToInt(bobber.BobberLocalAi2);
            bool spawnedEnemy = catchCode < 0 || baitTypeToUse == 2673;

            int caughtRare = 0;
            if (catchCode > 0 && GameDataRegistry.IsInitialized && GameDataRegistry.Items != null &&
                GameDataRegistry.Items.TryGet(catchCode, out var caughtDef) && caughtDef != null)
            {
                caughtRare = caughtDef.rare;
            }

            // 1. Consume bait check (`ItemCheck_CheckFishingBobber_ConsumeBait`, RVA 0x14047BC)
            int baitUsed = TryConsumeFishingBait(baitTypeToUse, caughtRare, spawnedEnemy);
            if (baitUsed <= 0)
                return;

            int btx = WorldMap.WorldToTileX(bobber.transform.position.x);
            int bty = WorldMap.WorldToTileY(bobber.transform.position.y);
            FishingSystem.ReduceRemainingChumsInPool(_world, btx, bty);

            // 2. PullBobber resolution (`ItemCheck_CheckFishingBobber_PullBobber`, RVA 0x1404B28)
            EnemyManager resolvedEnemyMgr = enemyMgr != null ? enemyMgr : bobber.BobberEnemyMgr;
            if (baitUsed == 2673 && catchCode != 0) // Truffle Worm -> Duke Fishron (370)
            {
                SpawnFishedEnemy(NPCID.DukeFishron, bobber.transform.position, resolvedEnemyMgr);
                bobber.TriggerBobberSnapOrEnemyExit();
                return;
            }

            if (catchCode < 0) // Blood Moon fished enemy (-npcId)
            {
                int npcId = -catchCode;
                if (npcId == NPCID.TownSlimeRed)
                    FishingSystem.UnlockedSlimeRedSpawn = true;
                Vector2 spawnPos = bobber.transform.position;
                if (npcId == NPCID.BloodNautilus) // Dreadnautilus (+64px = +4 tiles in Unity +Y)
                    spawnPos.y += 2f;
                SpawnFishedEnemy(npcId, spawnPos, resolvedEnemyMgr);
                bobber.TriggerBobberSnapOrEnemyExit();
                return;
            }

            // 3. Item catch branch: 1/7 line breakage check without High Test Fishing Line
            if (FishingSystem.ShouldBreakLine(AccFishingLine))
            {
                bobber.TriggerBobberSnapOrEnemyExit();
                return;
            }

            // Line held: attach caught item ID to bobber.ai[1] so it delivers upon reaching player
            bobber.AttachCaughtItemForDelivery(catchCode);
        }

        private int TryConsumeFishingBait(int targetBaitType, int caughtItemRare, bool spawnedEnemy)
        {
            if (_inventory == null) return 0;

            int foundSlot = -1;
            int foundType = 0;

            // Scan Ammo slots 54..57 then Main inventory 0..49 for matching bait (or any valid bait fallback)
            for (int pass = 0; pass < 2 && foundSlot < 0; pass++)
            {
                int start = pass == 0 ? InventoryModel.AmmoSlotStart : 0;
                int end = pass == 0 ? InventoryModel.AmmoSlotStart + InventoryModel.AmmoSlotCount : InventoryModel.MainSlotCount;
                for (int i = start; i < end; i++)
                {
                    var slot = _inventory.GetSlot(i);
                    if (slot.IsEmpty) continue;
                    if (targetBaitType > 0 ? slot.itemId == targetBaitType : FishingSystem.GetBaitPower(slot.itemId) > 0)
                    {
                        foundSlot = i;
                        foundType = slot.itemId;
                        break;
                    }
                }
            }

            if (foundSlot < 0)
                return 0;

            int baitPower = FishingSystem.GetBaitPower(foundType);
            if (FishingSystem.ShouldConsumeBait(baitPower, foundType, caughtItemRare, spawnedEnemy, AccTackleBox))
            {
                var slot = _inventory.GetSlot(foundSlot);
                slot.stack -= 1;
                if (slot.stack <= 0) slot.Clear();
                _inventory.SetSlot(foundSlot, slot);

                if (foundType == 4361 || foundType == 4362) // LadyBug / GoldLadyBug negative luck penalty
                    Luck = Mathf.Min(Luck, -0.2f);
            }

            return foundType;
        }

        private void SpawnFishedEnemy(int npcId, Vector2 bobberPos, EnemyManager enemyMgr)
        {
            if (enemyMgr == null)
                enemyMgr = UnityEngine.Object.FindAnyObjectByType<EnemyManager>();
            if (enemyMgr != null)
            {
                enemyMgr.SpawnFishedEnemyById(npcId, bobberPos + new Vector2(0f, 1.5f));
                SoundManager.PlayBossRoar();
            }
        }

        /// <summary>
        /// 1:1 Vanilla `Projectile.AI_061_FishingBobber_GiveItemToPlayer` (RVA 0x156FEA0):
        /// Computes stack size (including BombFish 3196 and FrostDaggerfish 3197 multi-stack rolls)
        /// and adds the item to the player's inventory or drops overflow in the world.
        /// </summary>
        public void GiveFishedItemToPlayer(int itemType, TerrariaWorldController worldCtrl)
        {
            if (itemType <= 0) return;

            int stack = 1;
            int finalLevel = GetFishingConditions().FinalFishingLevel;

            if (itemType == 3196) // BombFish
            {
                int minS = (finalLevel / 20 + 3) / 2;
                int maxS = (finalLevel / 10 + 6) / 2;
                if (UnityEngine.Random.Range(0, 50) < finalLevel) maxS++;
                if (UnityEngine.Random.Range(0, 100) < finalLevel) maxS++;
                if (UnityEngine.Random.Range(0, 150) < finalLevel) maxS++;
                if (UnityEngine.Random.Range(0, 200) < finalLevel) maxS++;
                stack = UnityEngine.Random.Range(Mathf.Max(1, minS), Mathf.Max(minS + 1, maxS + 1));
            }
            else if (itemType == 3197) // FrostDaggerfish
            {
                int minS = (finalLevel / 4 + 15) / 2;
                int maxS = (finalLevel / 2 + 40) / 2;
                if (UnityEngine.Random.Range(0, 50) < finalLevel) maxS += 6;
                if (UnityEngine.Random.Range(0, 100) < finalLevel) maxS += 6;
                if (UnityEngine.Random.Range(0, 150) < finalLevel) maxS += 6;
                if (UnityEngine.Random.Range(0, 200) < finalLevel) maxS += 6;
                stack = UnityEngine.Random.Range(Mathf.Max(1, minS), Mathf.Max(minS + 1, maxS + 1));
            }

            int remaining = _inventory != null ? _inventory.AddItem(itemType, stack) : stack;
            int added = stack - remaining;
            if (added > 0)
            {
                PopupTextManager.SpawnPickup(itemType, added, Center);
                SoundManager.PlayGrab();
            }
            if (remaining > 0 && worldCtrl != null)
            {
                worldCtrl.SpawnDrop(itemType, remaining, Center);
            }
        }
    }
}
