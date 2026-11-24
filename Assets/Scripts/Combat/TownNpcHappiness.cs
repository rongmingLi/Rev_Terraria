using System;
using System.Collections.Generic;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public struct TownNpcHappinessReport
    {
        public float PriceMultiplier;
        public string DialogueText;
        public string PrimaryBiome;
        public int PylonItemId;
    }

    /// <summary>
    /// Vanilla-aligned Town NPC Happiness evaluator (Terraria.GameContent.ShopHelper):
    /// - Evaluates biome preferences, solitude bonus, and neighbor/town crowding
    /// - Computes clamped price multiplier [0.75, 1.33] rounded to 0.01
    /// - Unlocks biome Pylon sale when happy (PriceMultiplier &lt;= 0.90) with neighbor support.
    /// </summary>
    public static class TownNpcHappiness
    {
        private enum Affection
        {
            Neutral = 0,
            Love = 1,
            Like = 2,
            Dislike = 3,
            Hate = 4
        }

        private sealed class NpcPreference
        {
            public string LikeBiome;
            public string DislikeBiome;
            public short[] LoveNpcs = Array.Empty<short>();
            public short[] LikeNpcs = Array.Empty<short>();
            public short[] DislikeNpcs = Array.Empty<short>();
            public short[] HateNpcs = Array.Empty<short>();
        }

        private static readonly SceneMetrics Metrics = new SceneMetrics();

        private static readonly Dictionary<int, NpcPreference> Preferences = new Dictionary<int, NpcPreference>
        {
            {
                NPCID.Guide, new NpcPreference
                {
                    LikeBiome = "森林", DislikeBiome = "海洋",
                    LikeNpcs = new[] { NPCID.BestiaryGirl }, DislikeNpcs = new[] { NPCID.Painter }, HateNpcs = new[] { NPCID.Steampunker }
                }
            },
            {
                NPCID.Merchant, new NpcPreference
                {
                    LikeBiome = "森林", DislikeBiome = "沙漠",
                    LikeNpcs = new[] { NPCID.Nurse, NPCID.Golfer }, DislikeNpcs = new[] { NPCID.TaxCollector }, HateNpcs = new[] { NPCID.Angler }
                }
            },
            {
                NPCID.Nurse, new NpcPreference
                {
                    LikeBiome = "神圣之地", DislikeBiome = "雪原",
                    LoveNpcs = new[] { NPCID.ArmsDealer }, LikeNpcs = new[] { NPCID.Wizard },
                    DislikeNpcs = new[] { NPCID.Dryad, NPCID.PartyGirl }, HateNpcs = new[] { NPCID.BestiaryGirl }
                }
            },
            {
                NPCID.Demolitionist, new NpcPreference
                {
                    LikeBiome = "洞穴", DislikeBiome = "海洋",
                    LoveNpcs = new[] { NPCID.DD2Bartender }, LikeNpcs = new[] { NPCID.Mechanic },
                    DislikeNpcs = new[] { NPCID.ArmsDealer, NPCID.GoblinTinkerer }
                }
            },
            {
                NPCID.ArmsDealer, new NpcPreference
                {
                    LikeBiome = "沙漠", DislikeBiome = "雪原",
                    LoveNpcs = new[] { NPCID.Nurse }, LikeNpcs = new[] { NPCID.Steampunker },
                    DislikeNpcs = new[] { NPCID.Golfer }, HateNpcs = new[] { NPCID.Demolitionist }
                }
            },
            {
                NPCID.Dryad, new NpcPreference
                {
                    LikeBiome = "丛林", DislikeBiome = "沙漠",
                    LikeNpcs = new[] { NPCID.WitchDoctor, NPCID.Truffle },
                    DislikeNpcs = new[] { NPCID.Angler }, HateNpcs = new[] { NPCID.Golfer }
                }
            },
            {
                NPCID.GoblinTinkerer, new NpcPreference
                {
                    LikeBiome = "洞穴", DislikeBiome = "丛林",
                    LoveNpcs = new[] { NPCID.Mechanic }, LikeNpcs = new[] { NPCID.DyeTrader },
                    DislikeNpcs = new[] { NPCID.Clothier }, HateNpcs = new[] { NPCID.Stylist }
                }
            },
            {
                NPCID.Mechanic, new NpcPreference
                {
                    LikeBiome = "雪原", DislikeBiome = "洞穴",
                    LoveNpcs = new[] { NPCID.GoblinTinkerer }, LikeNpcs = new[] { NPCID.Cyborg },
                    DislikeNpcs = new[] { NPCID.ArmsDealer }, HateNpcs = new[] { NPCID.Clothier }
                }
            },
            {
                NPCID.DyeTrader, new NpcPreference
                {
                    LikeBiome = "沙漠", DislikeBiome = "森林",
                    LikeNpcs = new[] { NPCID.ArmsDealer, NPCID.Painter },
                    DislikeNpcs = new[] { NPCID.Steampunker }, HateNpcs = new[] { NPCID.Pirate }
                }
            },
            {
                NPCID.Painter, new NpcPreference
                {
                    LikeBiome = "丛林", DislikeBiome = "森林",
                    LoveNpcs = new[] { NPCID.Dryad }, LikeNpcs = new[] { NPCID.PartyGirl },
                    DislikeNpcs = new[] { NPCID.Truffle, NPCID.Cyborg }
                }
            },
            {
                NPCID.Angler, new NpcPreference
                {
                    LikeBiome = "海洋", DislikeBiome = "沙漠",
                    LikeNpcs = new[] { NPCID.Demolitionist, NPCID.PartyGirl, NPCID.TaxCollector },
                    HateNpcs = new[] { NPCID.DD2Bartender }
                }
            },
            {
                NPCID.BestiaryGirl, new NpcPreference
                {
                    LikeBiome = "森林", DislikeBiome = "沙漠",
                    LoveNpcs = new[] { NPCID.WitchDoctor }, LikeNpcs = new[] { NPCID.Golfer },
                    DislikeNpcs = new[] { NPCID.Angler }, HateNpcs = new[] { NPCID.ArmsDealer }
                }
            }
        };

        public static TownNpcHappinessReport Evaluate(WorldMap world, TownNpcEntity npc, IReadOnlyList<TownNpcEntity> allNpcs = null)
        {
            if (world == null || npc == null)
            {
                return new TownNpcHappinessReport
                {
                    PriceMultiplier = 1f,
                    DialogueText = "这里住着还算凑合。",
                    PrimaryBiome = "森林",
                    PylonItemId = 0
                };
            }

            int tx = npc.HasHome ? npc.HomeX : WorldMap.WorldToTileX(npc.transform.position.x);
            int ty = npc.HasHome ? npc.HomeY : WorldMap.WorldToTileY(npc.transform.position.y);
            Metrics.Evaluate(world, tx, ty);

            if (Metrics.ZoneCorrupt || Metrics.ZoneCrimson || Metrics.ZoneDungeon)
            {
                string badName = Metrics.ZoneDungeon ? "地牢" : (Metrics.ZoneCorrupt ? "腐化之地" : "猩红之地");
                return new TownNpcHappinessReport
                {
                    PriceMultiplier = 1.33f,
                    DialogueText = $"我讨厌待在{badName}，这里令人毛骨悚然！",
                    PrimaryBiome = badName,
                    PylonItemId = 0
                };
            }

            string biomeKey = ResolveHappinessBiome(Metrics);
            float mult = 1f;
            var notes = new List<string>(4);

            var list = allNpcs ?? TownNpcEntity.ActiveTownNpcs;
            int closeNeighbors = 0;
            int townCount = 0;
            var neighborIds = new List<int>(8);
            Vector2 myPos = new Vector2(tx, -ty);

            for (int i = 0; i < list.Count; i++)
            {
                var other = list[i];
                if (other == null || ReferenceEquals(other, npc)) continue;
                int otx = other.HasHome ? other.HomeX : WorldMap.WorldToTileX(other.transform.position.x);
                int oty = other.HasHome ? other.HomeY : WorldMap.WorldToTileY(other.transform.position.y);
                float dist = Vector2.Distance(myPos, new Vector2(otx, -oty));
                if (dist <= 25f)
                {
                    closeNeighbors++;
                    neighborIds.Add(other.NpcId);
                }
                else if (dist <= 120f)
                {
                    townCount++;
                }
            }

            if (closeNeighbors <= 2 && townCount < 4)
            {
                mult *= 0.95f;
                notes.Add("我很喜欢这样宽敞清静的空间");
            }
            else if (closeNeighbors > 2)
            {
                int excess = closeNeighbors - 2;
                for (int i = 0; i < excess; i++)
                    mult *= 1.05f;
                notes.Add("这里人太多太拥挤了");
            }

            if (Preferences.TryGetValue(npc.NpcId, out var pref))
            {
                if (!string.IsNullOrEmpty(pref.LikeBiome) && biomeKey == pref.LikeBiome)
                {
                    mult *= 0.94f;
                    notes.Add($"我很喜欢住在{biomeKey}");
                }
                else if (!string.IsNullOrEmpty(pref.DislikeBiome) && biomeKey == pref.DislikeBiome)
                {
                    mult *= 1.06f;
                    notes.Add($"不太喜欢{biomeKey}的环境");
                }

                for (int i = 0; i < neighborIds.Count; i++)
                {
                    Affection aff = GetNeighborAffection(pref, neighborIds[i]);
                    if (aff == Affection.Love) { mult *= 0.88f; notes.Add("有非常要好的邻居作伴"); }
                    else if (aff == Affection.Like) { mult *= 0.94f; notes.Add("和这里的邻居相处融洽"); }
                    else if (aff == Affection.Dislike) { mult *= 1.06f; notes.Add("不太想和某些邻居挨太近"); }
                    else if (aff == Affection.Hate) { mult *= 1.12f; notes.Add("非常讨厌旁边的家伙"); }
                }
            }

            mult = Mathf.Clamp(Mathf.Round(mult * 100f) / 100f, 0.75f, 1.33f);
            int pylonId = (npc.HasShop && mult <= 0.90f && (closeNeighbors >= 1 || mult <= 0.85f))
                ? ResolvePylonItemId(Metrics)
                : 0;

            string summary = notes.Count > 0 ? string.Join("，", notes) + "。" : "这里的居住环境还不错。";
            return new TownNpcHappinessReport
            {
                PriceMultiplier = mult,
                DialogueText = summary,
                PrimaryBiome = biomeKey,
                PylonItemId = pylonId
            };
        }

        public static string ResolveHappinessBiome(SceneMetrics m)
        {
            if (m.ZoneGlowshroom) return "发光蘑菇地";
            if (m.ZoneHallow) return "神圣之地";
            if (m.ZoneJungle) return "丛林";
            if (m.ZoneSnow) return "雪原";
            if (m.ZoneDesert) return "沙漠";
            if (m.ZoneBeach) return "海洋";
            if (m.ZoneRockLayerHeight || m.ZoneDirtLayerHeight) return "洞穴";
            return "森林";
        }

        public static int ResolvePylonItemId(SceneMetrics m)
        {
            if (m.ZoneGlowshroom) return ItemID.TeleportationPylonMushroom;
            if (m.ZoneHallow) return ItemID.TeleportationPylonHallow;
            if (m.ZoneJungle) return ItemID.TeleportationPylonJungle;
            if (m.ZoneSnow) return ItemID.TeleportationPylonSnow;
            if (m.ZoneDesert) return ItemID.TeleportationPylonDesert;
            if (m.ZoneBeach) return ItemID.TeleportationPylonOcean;
            if (m.ZoneRockLayerHeight || m.ZoneDirtLayerHeight) return ItemID.TeleportationPylonUnderground;
            return ItemID.TeleportationPylonPurity;
        }

        private static Affection GetNeighborAffection(NpcPreference pref, int otherId)
        {
            short sid = (short)otherId;
            if (Array.IndexOf(pref.LoveNpcs, sid) >= 0) return Affection.Love;
            if (Array.IndexOf(pref.LikeNpcs, sid) >= 0) return Affection.Like;
            if (Array.IndexOf(pref.DislikeNpcs, sid) >= 0) return Affection.Dislike;
            if (Array.IndexOf(pref.HateNpcs, sid) >= 0) return Affection.Hate;
            return Affection.Neutral;
        }
    }
}
