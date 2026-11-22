using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace TerrariaMod.Core
{
    public enum DeathCauseKind
    {
        Generic = 0,
        Fall = 1,
        Drown = 2,
        Lava = 3,
        Petrified = 4,
        Burn = 5,
        Poison = 6,
        Suffocation = 7,
        Npc = 8,
        Projectile = 9
    }

    public struct PlayerDeathReason
    {
        public DeathCauseKind Kind;
        public string SourceName;

        public static PlayerDeathReason Generic() => new PlayerDeathReason { Kind = DeathCauseKind.Generic };
        public static PlayerDeathReason ByFall() => new PlayerDeathReason { Kind = DeathCauseKind.Fall };
        public static PlayerDeathReason ByDrown() => new PlayerDeathReason { Kind = DeathCauseKind.Drown };
        public static PlayerDeathReason ByLava() => new PlayerDeathReason { Kind = DeathCauseKind.Lava };
        public static PlayerDeathReason ByPetrified() => new PlayerDeathReason { Kind = DeathCauseKind.Petrified };
        public static PlayerDeathReason ByBurn() => new PlayerDeathReason { Kind = DeathCauseKind.Burn };
        public static PlayerDeathReason ByPoison() => new PlayerDeathReason { Kind = DeathCauseKind.Poison };
        public static PlayerDeathReason BySuffocation() => new PlayerDeathReason { Kind = DeathCauseKind.Suffocation };
        public static PlayerDeathReason ByNpc(string npcName) => new PlayerDeathReason { Kind = DeathCauseKind.Npc, SourceName = npcName };
        public static PlayerDeathReason ByProjectile(string projName) => new PlayerDeathReason { Kind = DeathCauseKind.Projectile, SourceName = projName };
    }

    /// <summary>
    /// Standard vanilla Terraria chat/status line colors (Main.NewText).
    /// </summary>
    public static class VanillaChatColors
    {
        public static readonly Color Death = new Color(0.88f, 0.10f, 0.10f, 1f);           // #E11919
        public static readonly Color BossOrInvasion = new Color(0.69f, 0.29f, 1.00f, 1f);  // #AF4BFF
        public static readonly Color WorldEvent = new Color(0.20f, 1.00f, 0.51f, 1f);      // #32FF82
        public static readonly Color NpcArrival = new Color(0.20f, 0.49f, 1.00f, 1f);      // #327DFF
        public static readonly Color StatusInfo = new Color(1.00f, 0.94f, 0.08f, 1f);      // #FFF014
        public static readonly Color Neutral = new Color(0.95f, 0.96f, 0.98f, 1f);
    }

    /// <summary>
    /// Runtime loader for official vanilla Terraria v1.4.5.6.4 zh-Hans localization assets
    /// (Assets/Resources/localisation/zh-hans/zh-Hans.json, zh-Hans.Game.game, zh-Hans.Legacy.legacy).
    /// </summary>
    public static class VanillaLocalization
    {
        private static bool _loaded;
        private static readonly System.Random DefaultRng = new System.Random();

        private static readonly Dictionary<string, Dictionary<string, string>> Sections =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        private static readonly List<string> GenericDeaths = new List<string>(80);
        private static readonly List<string> FellDeaths = new List<string>(10);
        private static readonly List<string> DrownedDeaths = new List<string>(8);
        private static readonly List<string> LavaDeaths = new List<string>(6);
        private static readonly List<string> PetrifiedDeaths = new List<string>(5);
        private static readonly List<string> BurnedDeaths = new List<string>(5);
        private static readonly List<string> SuffocatedDeaths = new List<string>(4);

        public static bool IsLoaded => _loaded;
        public static int GenericDeathCount { get { EnsureLoaded(); return GenericDeaths.Count; } }
        public static int FellDeathCount { get { EnsureLoaded(); return FellDeaths.Count; } }

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;

            TextAsset mainTxt = Resources.Load<TextAsset>("localisation/zh-hans/zh-Hans");
            TextAsset gameTxt = Resources.Load<TextAsset>("localisation/zh-hans/zh-Hans.Game");
            TextAsset legacyTxt = Resources.Load<TextAsset>("localisation/zh-hans/zh-Hans.Legacy");

            LoadFromRawTexts(
                mainTxt != null ? mainTxt.text : null,
                gameTxt != null ? gameTxt.text : null,
                legacyTxt != null ? legacyTxt.text : null);
        }

        public static void LoadFromRawTexts(string mainJson, string gameJson, string legacyJson)
        {
            _loaded = true;
            Sections.Clear();
            GenericDeaths.Clear();
            FellDeaths.Clear();
            DrownedDeaths.Clear();
            LavaDeaths.Clear();
            PetrifiedDeaths.Clear();
            BurnedDeaths.Clear();
            SuffocatedDeaths.Clear();

            ParseTwoLevelJson(mainJson);
            ParseTwoLevelJson(gameJson);
            ParseTwoLevelJson(legacyJson);

            if (Sections.TryGetValue("DeathTextGeneric", out var genMap))
            {
                foreach (var kv in genMap)
                {
                    // Skip {1}-requiring "Removed" entry when formatting single-player name deaths
                    if (!string.IsNullOrEmpty(kv.Value) && !kv.Value.Contains("{1}"))
                        GenericDeaths.Add(kv.Value);
                }
            }

            if (Sections.TryGetValue("DeathText", out var dtMap))
            {
                CollectPrefixed(dtMap, "Fell_", FellDeaths);
                CollectPrefixed(dtMap, "Drowned_", DrownedDeaths);
                CollectPrefixed(dtMap, "Lava_", LavaDeaths);
                CollectPrefixed(dtMap, "Petrified_", PetrifiedDeaths);
                CollectPrefixed(dtMap, "Burned_", BurnedDeaths);
                CollectPrefixed(dtMap, "Suffocated_", SuffocatedDeaths);
            }
        }

        public static string Get(string section, string key, string fallback = "")
        {
            EnsureLoaded();
            if (Sections.TryGetValue(section, out var map) && map.TryGetValue(key, out string val) && !string.IsNullOrEmpty(val))
                return val;
            return fallback;
        }

        public static string GetYouWereSlainText() => Get("LegacyInterface", "38", "你被杀死了……");
        public static string GetBloodMoonRising() => Get("LegacyMisc", "8", "血月正在升起……");
        public static string GetSlimeRainStart() => Get("LegacyTooltip", "74", Get("LegacyMisc", "SlimeStart", "史莱姆从天而降！"));
        public static string GetSlimeRainEnd() => Get("LegacyTooltip", "75", Get("LegacyMisc", "SlimeEnd", "史莱姆已停止从天而降。"));
        public static string GetGoblinApproaching(bool fromEast) =>
            fromEast ? Get("LegacyMisc", "2", "一支哥布林军队正从东边逼近！")
                     : Get("LegacyMisc", "1", "一支哥布林军队正从西边逼近！");
        public static string GetGoblinArrived() => Get("LegacyMisc", "3", "哥布林军队来了！");
        public static string GetGoblinDefeated() => Get("LegacyMisc", "0", "哥布林军队已被打败！");

        public static string FormatBossAwoken(string bossName) =>
            string.Format(Get("Announcement", "HasAwoken", "{0}已苏醒！"), bossName);

        public static string FormatBossDefeated(string bossName) =>
            string.Format(Get("Announcement", "HasBeenDefeated_Single", "{0}已被打败！"), bossName);

        public static string FormatNpcArrived(string npcFullName) =>
            string.Format(Get("Announcement", "HasArrived", "{0}已到达！"), npcFullName);

        public static string FormatEnemiesDefeated(int count, string enemyName) =>
            string.Format(Get("Game", "EnemiesDefeatedAnnouncement", "已打败第{0}个{1}！"), count, enemyName);

        public static string GetHousingValid() => Get("LegacyInterface", "39", "此房屋符合要求。");
        public static string GetHousingInvalid() => Get("LegacyInterface", "40", "这不是有效的房屋。");
        public static string GetHousingOccupied() => Get("LegacyInterface", "41", "此房屋已被占据。");
        public static string GetHousingCorrupted() => Get("LegacyInterface", "42", "此房屋已腐化。");

        public static string FormatHousingMissing(IList<string> missingKeys)
        {
            if (missingKeys == null || missingKeys.Count == 0)
                return GetHousingInvalid();

            int n = Math.Min(4, missingKeys.Count);
            string[] names = new string[n];
            for (int i = 0; i < n; i++)
                names[i] = Get("Game", missingKeys[i], missingKeys[i]);

            switch (n)
            {
                case 1: return string.Format(Get("Game", "HouseMissing_1", "这个房屋缺少{0}。"), names[0]);
                case 2: return string.Format(Get("Game", "HouseMissing_2", "这个房屋缺少{0}和{1}。"), names[0], names[1]);
                case 3: return string.Format(Get("Game", "HouseMissing_3", "这个房屋缺少{0}、{1}和{2}。"), names[0], names[1], names[2]);
                default: return string.Format(Get("Game", "HouseMissing_4", "这个房屋缺少{0}、{1}、{2}和{3}。"), names[0], names[1], names[2], names[3]);
            }
        }

        public static string GetPylonCannotUseTooFar() => Get("Game", "CannotTeleportToPylonBecausePlayerIsNotNearAPylon", "离晶塔不够近，无法用晶塔网络传送");
        public static string GetPylonCannotUseDanger() => Get("Game", "CannotTeleportToPylonBecauseThereIsDanger", "先打败当前的威胁才能使用晶塔网络！");

        /// <summary>
        /// Formats an official vanilla zh-Hans death message using DeathText / DeathTextGeneric / DeathSource.
        /// </summary>
        public static string FormatDeathMessage(string playerName, PlayerDeathReason reason, System.Random rng = null)
        {
            EnsureLoaded();
            string name = string.IsNullOrWhiteSpace(playerName) ? "玩家" : playerName.Trim();
            var r = rng ?? DefaultRng;

            switch (reason.Kind)
            {
                case DeathCauseKind.Fall:
                    return FormatFromPool(FellDeaths, name, r, "{0}发明了重力。");
                case DeathCauseKind.Drown:
                    return FormatFromPool(DrownedDeaths, name, r, "{0}忘了呼吸。");
                case DeathCauseKind.Lava:
                    return FormatFromPool(LavaDeaths, name, r, "{0}试图在熔岩中游泳。");
                case DeathCauseKind.Petrified:
                    return FormatFromPool(PetrifiedDeaths, name, r, "{0}碎成渣了。");
                case DeathCauseKind.Burn:
                    return FormatFromPool(BurnedDeaths, name, r, "{0}无法把火扑灭。");
                case DeathCauseKind.Poison:
                    return string.Format(Get("DeathText", "Poisoned", "{0}无法找到解药。"), name);
                case DeathCauseKind.Suffocation:
                    return FormatFromPool(SuffocatedDeaths, name, r, "{0}无法呼吸。");
                case DeathCauseKind.Npc:
                case DeathCauseKind.Projectile:
                {
                    string baseAction = FormatFromPool(GenericDeaths, name, r, "{0}被杀死了");
                    if (!string.IsNullOrEmpty(reason.SourceName))
                    {
                        string srcKey = reason.Kind == DeathCauseKind.Projectile ? "Projectile" : "NPC";
                        string tpl = Get("DeathSource", srcKey, "{0}，凶手是{1}。");
                        return string.Format(tpl, baseAction, reason.SourceName);
                    }
                    return string.Format(Get("DeathText", "Default", "{0}。"), baseAction);
                }
                default:
                {
                    string baseAction = FormatFromPool(GenericDeaths, name, r, "{0}被杀死了");
                    return string.Format(Get("DeathText", "Default", "{0}。"), baseAction);
                }
            }
        }

        private static string FormatFromPool(List<string> pool, string playerName, System.Random rng, string fallbackTpl)
        {
            string tpl = pool.Count > 0 ? pool[rng.Next(pool.Count)] : fallbackTpl;
            return string.Format(tpl, playerName);
        }

        private static void CollectPrefixed(Dictionary<string, string> map, string prefix, List<string> dst)
        {
            var keys = new List<string>();
            foreach (var k in map.Keys)
                if (k.StartsWith(prefix, StringComparison.Ordinal))
                    keys.Add(k);
            keys.Sort(StringComparer.Ordinal);
            for (int i = 0; i < keys.Count; i++)
            {
                string val = map[keys[i]];
                if (!string.IsNullOrEmpty(val) && !val.Contains("{1}"))
                    dst.Add(val);
            }
        }

        /// <summary>
        /// Minimal, allocation-light two-level JSON object parser tailored to Terraria localization files
        /// (handles UTF-8 BOM, trailing commas, escaped quotes, and nested section -> key:value objects).
        /// </summary>
        private static void ParseTwoLevelJson(string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            int i = 0;
            int len = text.Length;
            if (len > 0 && text[0] == '\uFEFF') i = 1;

            int depth = 0;
            string currentSection = null;
            Dictionary<string, string> currentDict = null;

            while (i < len)
            {
                char c = text[i];
                if (c == '{')
                {
                    depth++;
                    i++;
                }
                else if (c == '}')
                {
                    depth = Math.Max(0, depth - 1);
                    if (depth <= 1)
                    {
                        currentSection = null;
                        currentDict = null;
                    }
                    i++;
                }
                else if (c == '"')
                {
                    string key = ReadJsonString(text, ref i);
                    SkipWhitespace(text, ref i);
                    if (i < len && text[i] == ':')
                    {
                        i++;
                        SkipWhitespace(text, ref i);
                        if (i < len && text[i] == '{')
                        {
                            if (depth == 1)
                            {
                                currentSection = key;
                                if (!Sections.TryGetValue(currentSection, out currentDict))
                                {
                                    currentDict = new Dictionary<string, string>(StringComparer.Ordinal);
                                    Sections[currentSection] = currentDict;
                                }
                            }
                            depth++;
                            i++;
                        }
                        else if (i < len && text[i] == '"')
                        {
                            string val = ReadJsonString(text, ref i);
                            if (depth == 2 && currentDict != null)
                                currentDict[key] = val;
                        }
                    }
                }
                else
                {
                    i++;
                }
            }
        }

        private static void SkipWhitespace(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static string ReadJsonString(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') return string.Empty;
            i++; // skip opening quote
            var sb = new StringBuilder(32);
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c == '\\' && i < s.Length)
                {
                    char esc = s[i++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 <= s.Length && int.TryParse(s.Substring(i, 4), System.Globalization.NumberStyles.HexNumber, null, out int code))
                            {
                                sb.Append((char)code);
                                i += 4;
                            }
                            break;
                        default: sb.Append(esc); break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }
    }
}
