using System;
using System.Collections.Generic;
using TerrariaMod.World;
using UnityEngine;
using System.Linq;
using System.IO;
using Newtonsoft.Json;
using TerrariaMod.Data;
using TerrariaMod.Combat;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.SaveIO;

public static class ItemSystemChecks
{
    private static void Check(bool passed, string description)
    {
        if (!passed) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
    }

    public static void Main()
    {
        var items = new ItemDatabase();
        items.LoadFromFile("Assets/Data/Items.json");
        var drops = JsonConvert.DeserializeObject<NpcDropDatabaseRoot>(File.ReadAllText("Assets/Data/NPCDrops.json"));
        CheckEyeBag(items, drops);
    }

    private static void CheckEyeBag(ItemDatabase items, NpcDropDatabaseRoot drops)
    {
        const int bagId = ItemID.EyeOfCthulhuBossBag;
        var registration = drops.npcDrops.Single(npc => npc.npcId == NPCID.EyeofCthulhu);
        Check(registration.drops.Count(r => r.itemId == bagId) == 1 &&
            registration.drops.Any(r => r.itemId == bagId && r.rule == "BossBag" && r.chanceDenominator == 1),
            "eye has one guaranteed expert bag registration");

        var npcs = JsonConvert.DeserializeObject<NpcDatabaseRoot>(File.ReadAllText("Assets/Data/NPCs.json"));
        GameDataRegistry.NPCs.Populate(npcs.npcs);
        var inventory = new InventoryModel(items);
        var bags = new InventorySlot { itemId = bagId, stack = 2 };
        inventory.SetSlot(0, bags);
        Check(!inventory.TryOpenContainer(0, null) && inventory.CountItem(bagId) == 2,
            "eye bag needs the opening world before consuming an item");

        var world = new WorldMap(16, 16);
        foreach (bool crimson in new[] { false, true })
        foreach (int mode in new[] { 0, 1, 2 })
        {
            world.IsCrimson = crimson;
            world.GameMode = mode;
            for (int seed = 0; seed < 256; seed++)
            {
                inventory.ClearAll();
                inventory.SetSlot(0, bags);
                var reference = new System.Random(seed);
                int mask = reference.Next(7) == 0 ? 1 : 0;
                int binoculars = reference.Next(30) == 0 ? 1 : 0;
                int ore = 30 + reference.Next(21) + reference.Next(21) + reference.Next(21);
                int seeds = 1 + reference.Next(3);
                int arrows = 20 + reference.Next(31);
                float coins = (mode == 0 ? 30000f : 75000f) * (1f + reference.Next(-20, 21) * 0.01f);
                foreach (int chance in new[] { 5, 10, 15, 20 })
                    if (reference.Next(chance) == 0)
                        coins *= 1f + reference.Next(chance, 2 * chance + 1) * 0.01f;

                if (!inventory.TryOpenContainer(0, world, null, new System.Random(seed)) ||
                    inventory.CountItem(bagId) != 1 || inventory.CountItem(ItemID.EoCShield) != 1 ||
                    inventory.CountItem(ItemID.EyeMask) != mask || inventory.CountItem(ItemID.Binoculars) != binoculars ||
                    inventory.CountItem(ItemID.UnholyArrow) != arrows || inventory.GetTotalCopper() != (int)coins ||
                    inventory.CountItem(ItemID.DemoniteOre) != (crimson ? 0 : ore) ||
                    inventory.CountItem(ItemID.CrimtaneOre) != (crimson ? ore : 0) ||
                    inventory.CountItem(ItemID.CorruptSeeds) != (crimson ? 0 : seeds) ||
                    inventory.CountItem(ItemID.CrimsonSeeds) != (crimson ? seeds : 0))
                    throw new InvalidOperationException($"Eye bag mismatch: crimson={crimson}, mode={mode}, seed={seed}");
            }
            Check(true, $"256 eye bags match original reward rolls, crimson={crimson}, mode={mode}");
        }

        var full = new InventoryModel(items);
        for (int i = 0; i < InventoryModel.TotalSlotCount; i++)
        {
            int id = i < InventoryModel.CoinSlotStart ? ItemID.StoneBlock :
                i < InventoryModel.AmmoSlotStart ? ItemID.PlatinumCoin : ItemID.WoodenArrow;
            full.SetSlot(i, new InventorySlot { itemId = id, stack = 9999 });
        }
        full.SetSlot(0, bags);
        long startCoins = full.GetTotalCopper();
        int changes = 0;
        full.Changed += () => changes++;
        Check(!full.TryOpenContainer(0, world, null, new System.Random(255)) &&
            full.GetSlot(0).stack == 2 && changes == 0, "full eye bag rolls back without a drop destination");
        var overflow = new List<InventorySlot>();
        bool opened = full.TryOpenContainer(0, world, overflow.Add, new System.Random(255));
        int Dropped(int id) => overflow.Where(r => r.itemId == id).Sum(r => r.stack);
        Check(opened && full.GetSlot(0).stack == 1 && changes == 1 &&
            Dropped(ItemID.EoCShield) == 1 && Dropped(ItemID.CrimtaneOre) == inventory.CountItem(ItemID.CrimtaneOre) &&
            Dropped(ItemID.CrimsonSeeds) == inventory.CountItem(ItemID.CrimsonSeeds) &&
            Dropped(ItemID.UnholyArrow) == inventory.CountItem(ItemID.UnholyArrow) &&
            full.GetTotalCopper() - startCoins + overflow.Sum(r => InventoryModel.GetCoinValue(r.itemId) * r.stack) == inventory.GetTotalCopper(),
            "full eye bag commits one consumption and preserves overflow rewards and currency");
    }
}
