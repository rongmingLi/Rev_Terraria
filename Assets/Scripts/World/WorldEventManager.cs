using System;
using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.Core;
using TerrariaMod.ID;
using TerrariaMod.Player;
using UnityEngine;

namespace TerrariaMod.World
{
    /// <summary>
    /// Vanilla-aligned weather & invasion state machine (Rain, Wind, Blood Moon, Slime Rain, Goblin Army).
    /// Hooks into Main.UpdateTime transitions, EnemyManager spawn pools, SoundManager BGM, and GameHUD progress bars.
    /// </summary>
    public partial class WorldEventManager : MonoBehaviour
    {
        public static WorldEventManager Instance { get; private set; }

        public bool IsRaining { get; private set; }
        public float RainStrength { get; private set; }
        public float WindSpeed { get; private set; } = 0.25f;

        public bool IsBloodMoon { get; private set; }
        public bool IsSlimeRain { get; private set; }
        public int SlimeRainKills { get; private set; }
        public const int SlimeRainBossThreshold = 150;

        public bool IsGoblinArmy { get; private set; }
        public int InvasionSize { get; private set; }
        public int InvasionKills { get; private set; }
        public float InvasionProgress => InvasionSize > 0 ? Mathf.Clamp01(InvasionKills / (float)InvasionSize) : 0f;

        public event Action<string> BannerToast;
        public event Action<string, Color> StatusMessage;

        private readonly Dictionary<int, int> _npcKillCounts = new Dictionary<int, int>();

        private bool _lastDayTime = true;
        private bool _initializedDayState;
        private float _rainTimer;
        private float _slimeRainTimer;
        private float _goblinArriveDelay;
        private float _rainDustAccum;

        private void EmitStatus(string message, Color color)
        {
            StatusMessage?.Invoke(message, color);
            BannerToast?.Invoke(message);
        }

        internal void AnnounceDungeonAwakened()
        {
            EmitStatus("地牢中回荡着尖叫声……", VanillaChatColors.BossOrInvasion);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        public void ResetForWorld(WorldMap world)
        {
            IsRaining = false;
            RainStrength = 0f;
            IsBloodMoon = false;
            IsSlimeRain = false;
            SlimeRainKills = 0;
            IsGoblinArmy = false;
            InvasionSize = 0;
            InvasionKills = 0;
            _goblinArriveDelay = 0f;
            _npcKillCounts.Clear();
            ResetLunarEvent();
            _initializedDayState = world != null;
            if (world != null) _lastDayTime = world.DayTime;
        }

        public void Step(WorldMap world, float dt, PlayerController2D player, EnemyManager enemyMgr, SceneMetrics metrics)
        {
            if (world == null) return;

            if (!_initializedDayState)
            {
                _initializedDayState = true;
                _lastDayTime = world.DayTime;
            }

            if (world.DayTime != _lastDayTime)
            {
                _lastDayTime = world.DayTime;
                if (!world.DayTime)
                {
                    // Dusk transition
                    int maxLife = player != null && player.SaveData != null ? player.SaveData.StatLifeMax : 100;
                    if (maxLife >= 120 && UnityEngine.Random.value < 0.11f)
                        StartBloodMoon(world);
                }
                else
                {
                    // Dawn transition (vanilla Blood Moon ends silently at dawn)
                    if (IsBloodMoon)
                    {
                        IsBloodMoon = false;
                        WorldLighting.IsBloodMoonActive = false;
                    }
                    if (!IsRaining && UnityEngine.Random.value < 0.18f)
                        StartRain(UnityEngine.Random.Range(180f, 420f));
                    if (!IsSlimeRain && !IsGoblinArmy && UnityEngine.Random.value < 0.05f)
                        StartSlimeRain();
                }
            }

            if (IsRaining)
            {
                _rainTimer -= dt;
                RainStrength = Mathf.MoveTowards(RainStrength, 1f, dt * 0.35f);
                if (_rainTimer <= 0f)
                    IsRaining = false;
            }
            else
            {
                RainStrength = Mathf.MoveTowards(RainStrength, 0f, dt * 0.35f);
            }

            if (IsSlimeRain)
            {
                _slimeRainTimer -= dt;
                if (_slimeRainTimer <= 0f)
                {
                    IsSlimeRain = false;
                    EmitStatus(VanillaLocalization.GetSlimeRainEnd(), VanillaChatColors.WorldEvent);
                }
            }

            if (IsGoblinArmy && _goblinArriveDelay > 0f)
            {
                _goblinArriveDelay -= dt;
                if (_goblinArriveDelay <= 0f)
                    EmitStatus(VanillaLocalization.GetGoblinArrived(), VanillaChatColors.BossOrInvasion);
            }

            if (RainStrength > 0.15f && player != null && (metrics == null || metrics.ZoneOverworldHeight || metrics.ZoneSkyHeight))
            {
                _rainDustAccum += dt * 45f * RainStrength;
                while (_rainDustAccum >= 1f)
                {
                    _rainDustAccum -= 1f;
                    Vector2 dropPos = new Vector2(
                        player.Center.x + UnityEngine.Random.Range(-22f, 22f),
                        player.Center.y + UnityEngine.Random.Range(10f, 18f));
                    int tx = WorldMap.WorldToTileX(dropPos.x);
                    int ty = WorldMap.WorldToTileY(dropPos.y);
                    if (world.InBounds(tx, ty) && world.GetWallType(tx, ty) == 0)
                    {
                        Color rCol = (IsBloodMoon && !world.DayTime)
                            ? new Color(0.92f, 0.20f, 0.25f, 0.80f)
                            : new Color(0.55f, 0.78f, 1f, 0.75f);
                        DustManager.SpawnColorBurst(dropPos, rCol, 1, 12f);
                    }
                }
            }
        }

        public void StartRain(float durationSeconds = 240f)
        {
            IsRaining = true;
            _rainTimer = durationSeconds;
            WindSpeed = UnityEngine.Random.Range(-0.75f, 0.75f);
        }

        public bool StartBloodMoon(WorldMap world)
        {
            if (world == null || world.DayTime) return false;
            if (IsBloodMoon || IsLunarEventActive) return false;
            IsBloodMoon = true;
            WorldLighting.IsBloodMoonActive = true;
            EmitStatus(VanillaLocalization.GetBloodMoonRising(), VanillaChatColors.WorldEvent);
            return true;
        }

        public bool StartSlimeRain()
        {
            if (IsSlimeRain || IsLunarEventActive) return false;
            IsSlimeRain = true;
            SlimeRainKills = 0;
            _slimeRainTimer = 540f;
            EmitStatus(VanillaLocalization.GetSlimeRainStart(), VanillaChatColors.WorldEvent);
            return true;
        }

        public bool StartGoblinArmy(int size = 120)
        {
            if (IsGoblinArmy || IsLunarEventActive) return false;
            IsGoblinArmy = true;
            InvasionSize = Mathf.Max(20, size);
            InvasionKills = 0;
            _goblinArriveDelay = 4.0f;
            bool fromEast = UnityEngine.Random.value < 0.5f;
            EmitStatus(VanillaLocalization.GetGoblinApproaching(fromEast), VanillaChatColors.BossOrInvasion);
            SoundManager.PlayBossRoar();
            return true;
        }

        public void OnEnemyKilled(int npcId, string enemyDisplayName = null, EnemyManager enemyMgr = null)
        {
            if (npcId > 0)
            {
                _npcKillCounts.TryGetValue(npcId, out int kills);
                kills++;
                _npcKillCounts[npcId] = kills;
                if (kills % 50 == 0 && !string.IsNullOrEmpty(enemyDisplayName))
                    EmitStatus(VanillaLocalization.FormatEnemiesDefeated(kills, enemyDisplayName), VanillaChatColors.WorldEvent);
            }

            if (IsSlimeRain && (npcId == NPCID.BlueSlime || npcId == NPCID.GreenSlime || npcId == NPCID.PurpleSlime || npcId == NPCID.UmbrellaSlime))
            {
                SlimeRainKills++;
                if (SlimeRainKills == SlimeRainBossThreshold)
                {
                    enemyMgr?.TrySummonKingSlime();
                }
            }

            if (IsGoblinArmy && (npcId == NPCID.GoblinPeon || npcId == NPCID.GoblinThief || npcId == NPCID.GoblinWarrior || npcId == NPCID.GoblinSorcerer))
            {
                InvasionKills++;
                if (InvasionKills >= InvasionSize)
                {
                    IsGoblinArmy = false;
                    _goblinArriveDelay = 0f;
                    TownNpcManager.NotifyGoblinArmyDefeated();
                    EmitStatus(VanillaLocalization.GetGoblinDefeated(), VanillaChatColors.BossOrInvasion);
                }
            }
        }
    }
}
