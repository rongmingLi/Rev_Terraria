using System.Collections.Generic;
using TerrariaMod.Combat;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Core
{
    /// <summary>
    /// Vanilla SFX + dual-channel crossfading BGM player loading AudioClips from
    /// Resources/content/sounds/ and Resources/content/music/Music_{id}.
    /// </summary>
    public class SoundManager : MonoBehaviour
    {
        public static SoundManager Instance { get; private set; }

        [Range(0f, 1f)] public float sfxVolume = 0.75f;
        [Range(0f, 1f)] public float musicVolume = 0.42f;
        public bool musicMuted;

        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, float> _lastPlayTime = new Dictionary<string, float>();
        private AudioSource[] _sources;
        private int _nextSource;

        private AudioSource _bgmActive;
        private AudioSource _bgmFading;
        private AudioSource _waterfallAmbience;
        private AudioSource _lavaAmbience;
        private int _currentMusicId = MusicID.None;
        private int _pendingMusicId = MusicID.None;
        private ResourceRequest _musicLoadReq;
        private AudioClip _loadedMusicClip;
        private float _fadeProgress = 1f;
        private const float FadeDuration = 1.25f;

        public int CurrentMusicId => _currentMusicId;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _sources = new AudioSource[10];
            for (int i = 0; i < _sources.Length; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                _sources[i] = src;
            }

            _bgmActive = CreateLoopSource("Music_A");
            _bgmFading = CreateLoopSource("Music_B");
        }

        private AudioSource CreateLoopSource(string label)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.volume = 0f;
            return src;
        }

        private void Update()
        {
            if (_musicLoadReq != null && _musicLoadReq.isDone)
            {
                var clip = _musicLoadReq.asset as AudioClip;
                _musicLoadReq = null;
                if (clip != null && _pendingMusicId > 0)
                    BeginCrossfade(clip, _pendingMusicId);
            }

            if (_fadeProgress < 1f)
            {
                _fadeProgress = Mathf.Min(1f, _fadeProgress + Time.unscaledDeltaTime / FadeDuration);
                float targetVol = musicMuted ? 0f : musicVolume;
                _bgmActive.volume = targetVol * _fadeProgress;
                _bgmFading.volume = targetVol * (1f - _fadeProgress);
                if (_fadeProgress >= 1f && _bgmFading.isPlaying)
                {
                    var oldClip = _bgmFading.clip;
                    _bgmFading.Stop();
                    _bgmFading.clip = null;
                    if (oldClip != null && oldClip != _loadedMusicClip)
                        Resources.UnloadAsset(oldClip);
                }
            }
            else if (_bgmActive != null && _bgmActive.isPlaying)
            {
                _bgmActive.volume = musicMuted ? 0f : musicVolume;
            }
        }

        public void UpdateMusic(SceneMetrics metrics, WorldMap world, bool isRaining = false, bool isBloodMoon = false, bool isSlimeRain = false, bool isGoblinArmy = false)
        {
            int targetId = ResolveMusicId(metrics, world, isRaining, isBloodMoon, isSlimeRain, isGoblinArmy);
            if (targetId <= 0 || targetId == _currentMusicId || targetId == _pendingMusicId)
                return;

            _pendingMusicId = targetId;
            _musicLoadReq = Resources.LoadAsync<AudioClip>($"content/music/Music_{targetId}");
        }

        private void BeginCrossfade(AudioClip clip, int musicId)
        {
            var prev = _bgmActive;
            _bgmActive = _bgmFading;
            _bgmFading = prev;

            _bgmActive.clip = clip;
            _bgmActive.volume = 0f;
            _bgmActive.Play();

            _loadedMusicClip = clip;
            _currentMusicId = musicId;
            _pendingMusicId = MusicID.None;
            _fadeProgress = 0f;
        }

        public static int ResolveMusicId(SceneMetrics m, WorldMap world, bool isRaining, bool isBloodMoon, bool isSlimeRain, bool isGoblinArmy)
        {
            var boss = EnemyEntity.ActiveBoss;
            if (boss != null && boss.IsAlive)
            {
                switch (boss.NpcId)
                {
                    case NPCID.KingSlime: return MusicID.KingSlime;
                    case NPCID.EyeofCthulhu: return MusicID.Boss1;
                    case NPCID.EaterofWorldsHead: return MusicID.EaterOfWorlds;
                    case NPCID.BrainofCthulhu: return MusicID.Boss3;
                    case NPCID.QueenBee: return MusicID.QueenBee;
                    case NPCID.SkeletronHead: return MusicID.Skeletron;
                    case NPCID.WallofFlesh: return MusicID.Boss2;
                    case NPCID.TheDestroyer: return MusicID.Destroyer;
                    case NPCID.Retinazer:
                    case NPCID.Spazmatism: return MusicID.Twins;
                    case NPCID.SkeletronPrime: return MusicID.SkeletronPrime;
                    default: return MusicID.Boss1;
                }
            }

            if (isGoblinArmy) return MusicID.GoblinArmy;
            if (isSlimeRain) return MusicID.SlimeRain;

            bool day = world == null || world.DayTime;
            if (m != null)
            {
                if (m.ZoneShimmer) return MusicID.Aether;
                if (m.ZoneUnderworldHeight) return MusicID.Underworld;
                if (m.ZoneDungeon) return MusicID.Dungeon;

                bool underground = m.ZoneDirtLayerHeight || m.ZoneRockLayerHeight;
                if (m.ZoneCorrupt) return underground ? MusicID.UndergroundCorruption : MusicID.Corruption;
                if (m.ZoneCrimson) return underground ? MusicID.UndergroundCrimson : MusicID.Crimson;
                if (m.ZoneHallow) return underground ? MusicID.UndergroundHallow : MusicID.Hallow;
                if (m.ZoneGlowshroom) return MusicID.Mushroom;
                if (m.ZoneJungle) return underground ? MusicID.UndergroundJungle : (day ? MusicID.JungleDay : MusicID.JungleNight);
                if (m.ZoneSnow) return underground ? MusicID.Ice : MusicID.Snow;
                if (m.ZoneDesert) return underground ? MusicID.UndergroundDesert : MusicID.Desert;
                if (m.ZoneGraveyard) return MusicID.Graveyard;
                if (m.ZoneBeach) return day ? MusicID.OceanDay : MusicID.OceanNight;
                if (m.ZoneSkyHeight) return day ? MusicID.SpaceDay : MusicID.SpaceNight;
                if (underground) return MusicID.Underground;
                if (isBloodMoon && !day) return MusicID.Eerie;
                if (m.ZoneTown) return day ? MusicID.TownDay : MusicID.TownNight;
            }

            if (isRaining) return MusicID.Rain;
            return day ? MusicID.OverworldDay : MusicID.OverworldNight;
        }

        public static void Play(string clipName, float volume = 0.65f, float pitchJitter = 0.08f)
        {
            if (Instance == null || string.IsNullOrEmpty(clipName)) return;
            Instance.PlayInternal(clipName, volume, pitchJitter);
        }

        public static void PlayDig(bool metallic = false)
        {
            if (metallic) Play($"Tink_{Random.Range(0, 3)}", 0.55f, 0.1f);
            else Play($"Dig_{Random.Range(0, 3)}", 0.55f, 0.1f);
        }

        public static void PlayTileHit(ushort tileType)
        {
            if (tileType == TileID.Plants || tileType == TileID.CorruptPlants || tileType == TileID.JunglePlants || tileType == TileID.Plants2)
            {
                Play("Grass", 0.55f, 0.12f);
                return;
            }
            bool metallic = tileType == TileID.Stone || tileType == TileID.Ebonstone || tileType == TileID.Crimstone ||
                            tileType == TileID.Copper || tileType == TileID.Iron || tileType == TileID.Silver || tileType == TileID.Gold ||
                            tileType == TileID.Demonite || tileType == TileID.Crimtane || tileType == TileID.Obsidian ||
                            tileType == TileID.BlueDungeonBrick || tileType == TileID.GreenDungeonBrick || tileType == TileID.PinkDungeonBrick;
            PlayDig(metallic);
        }

        public static void PlayUseSound(int itemSoundStyle)
        {
            if (itemSoundStyle <= 0)
            {
                PlaySwing();
                return;
            }
            Play($"Item_{itemSoundStyle}", 0.55f, 0.06f);
        }

        public static void PlaySwing() => Play("Item_1", 0.45f, 0.08f);
        public static void PlayBow() => Play("Item_5", 0.55f, 0.06f);
        public static void PlayGrab() => Play("Grab", 0.45f, 0.12f);
        public static void PlayCoin() => Play($"Coin_{Random.Range(0, 5)}", 0.5f, 0.08f);
        public static void PlaySplash(bool big = false) => Play(big ? "Splash_0" : $"Splash_{Random.Range(1, 6)}", 0.55f, 0.08f);

        public static void PlayLiquidSplash(byte liquidType, bool big = false)
        {
            switch (liquidType)
            {
                case LiquidSim.LiquidLava:
                case LiquidSim.LiquidHoney: Play("Splash_1", 0.55f, 0.08f); break;
                case LiquidSim.LiquidShimmer: Play(big ? "Splash_2" : "Splash_3", 0.55f, 0.08f); break;
                default: PlaySplash(big); break;
            }
        }

        internal void UpdateLiquidAmbience((float strength, float pan) waterfall, (float strength, float pan) lava)
        {
            UpdateAmbientLoop(ref _waterfallAmbience, "Liquid_0", waterfall.strength * 0.20f, waterfall.pan);
            UpdateAmbientLoop(ref _lavaAmbience, "Liquid_1", lava.strength * 0.65f, lava.pan);
        }

        internal void StopLiquidAmbience()
        {
            if (_waterfallAmbience != null)
            {
                _waterfallAmbience.Stop();
                _waterfallAmbience.volume = 0f;
            }
            if (_lavaAmbience != null)
            {
                _lavaAmbience.Stop();
                _lavaAmbience.volume = 0f;
            }
        }

        private void UpdateAmbientLoop(ref AudioSource source, string clipName, float gain, float pan)
        {
            float target = gain * sfxVolume;
            if (source == null)
            {
                if (target <= 0f) return;
                var clip = GetEffectClip(clipName);
                if (clip == null) return;
                source = CreateLoopSource(clipName);
                source.clip = clip;
            }

            source.panStereo = pan;
            source.volume = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime * 1.5f);
            if (source.volume > 0f)
            {
                if (!source.isPlaying) source.Play();
            }
            else if (source.isPlaying)
            {
                source.Stop();
            }
        }

        public static void PlayLiquidMerge(ushort mergeTileType)
        {
            switch (mergeTileType)
            {
                case TileID.Obsidian:
                    Play($"custom/liquids_water_lava_{Random.Range(0, 3)}", 0.6f, 0.06f);
                    break;
                case TileID.HoneyBlock:
                    Play($"custom/liquids_honey_water_{Random.Range(0, 3)}", 0.6f, 0.06f);
                    break;
                case TileID.CrispyHoneyBlock:
                    Play($"custom/liquids_honey_lava_{Random.Range(0, 2)}", 0.6f, 0.06f);
                    break;
                case TileID.ShimmerBlock:
                    Play("Item_176", 0.55f, 0.08f);
                    break;
                default:
                    PlaySplash(false);
                    break;
            }
        }

        public static void PlayLiquidBucket(byte liquidType, bool pouring)
        {
            if (liquidType == 1) Play("Liquid_1", 0.52f, 0.08f);
            else if (liquidType == 2) Play("Liquid_0", 0.52f, 0.08f);
            else if (liquidType == 3) Play("Item_176", 0.45f, 0.08f);
            else PlaySplash(pouring);
        }

        public static void PlayDrip(byte liquidType)
        {
            int idx = liquidType == 1 ? 1 : (liquidType == 2 ? 2 : 0);
            Play($"Drip_{idx}", 0.22f, 0.1f);
        }
        public static void PlayJump(bool doubleJump = false) => Play(doubleJump ? "Double_Jump" : "Jump", 0.45f, 0.05f);
        public static void PlayDoor(bool open) => Play(open ? "Door_Opened" : "Door_Closed", 0.6f, 0.05f);
        public static void PlayMenu(bool open) => Play(open ? "Menu_Open" : "Menu_Close", 0.5f, 0.02f);
        public static void PlayMenuTick() => Play("Menu_Tick", 0.4f, 0.02f);
        public static void PlayBossRoar() => Play("Roar_0", 0.7f, 0.04f);
        public static void PlayUnlock() => Play("Unlock", 0.6f, 0.03f);
        public static void PlayShatter() => Play("Shatter", 0.6f, 0.08f);
        public static void PlayResearch() => Play("Research_0", 0.6f, 0.04f);
        public static void PlayMaxMana() => Play("MaxMana", 0.55f, 0.03f);
        public static void PlayNpcHit() => Play("NPC_Hit_1", 0.6f, 0.1f);
        public static void PlayNpcKilled() => Play("NPC_Killed_1", 0.65f, 0.08f);
        public static void PlayPlayerHit() => Play("Player_Hit_0", 0.7f, 0.06f);
        public static void PlayPlayerKilled() => Play("Player_Killed", 0.75f, 0.02f);

        internal static void StartBombFuse(GameObject bomb)
        {
            var manager = Instance;
            if (manager == null) return;
            var clip = manager.GetEffectClip("custom/fuse");
            if (clip == null) return;

            var source = bomb.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.clip = clip;
            source.volume = 0.32f * manager.sfxVolume;
            source.spatialBlend = 0.75f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = 27f;
            source.Play();
        }

        private AudioClip GetEffectClip(string clipName)
        {
            if (!_clips.TryGetValue(clipName, out var clip))
            {
                clip = Resources.Load<AudioClip>($"content/sounds/{clipName}");
                _clips[clipName] = clip;
            }
            return clip;
        }

        private void PlayInternal(string clipName, float volume, float pitchJitter)
        {
            float now = Time.unscaledTime;
            if (_lastPlayTime.TryGetValue(clipName, out float prev) && now - prev < 0.045f)
                return;
            _lastPlayTime[clipName] = now;

            var clip = GetEffectClip(clipName);
            if (clip == null) return;

            var src = _sources[_nextSource];
            _nextSource = (_nextSource + 1) % _sources.Length;
            src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            src.PlayOneShot(clip, volume * sfxVolume);
        }
    }
}
