using System.Collections.Generic;
using UnityEngine;

namespace TerrariaMod.Core
{
    /// <summary>
    /// Lightweight pooled vanilla SFX player loading AudioClips from Resources/content/sounds/.
    /// </summary>
    public class SoundManager : MonoBehaviour
    {
        public static SoundManager Instance { get; private set; }

        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, float> _lastPlayTime = new Dictionary<string, float>();
        private AudioSource[] _sources;
        private int _nextSource;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _sources = new AudioSource[8];
            for (int i = 0; i < _sources.Length; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                _sources[i] = src;
            }
        }

        public static void Play(string clipName, float volume = 0.65f, float pitchJitter = 0.08f)
        {
            if (Instance == null || string.IsNullOrEmpty(clipName)) return;
            Instance.PlayInternal(clipName, volume, pitchJitter);
        }

        public static void PlayDig(bool metallic = false)
        {
            if (metallic) Play("Tink_0", 0.55f, 0.1f);
            else Play($"Dig_{Random.Range(0, 3)}", 0.55f, 0.1f);
        }

        public static void PlaySwing() => Play("Item_1", 0.45f, 0.08f);
        public static void PlayBow() => Play("Item_5", 0.55f, 0.06f);
        public static void PlayGrab() => Play("Grab", 0.45f, 0.12f);
        public static void PlayDoor(bool open) => Play(open ? "Door_Opened" : "Door_Closed", 0.6f, 0.05f);
        public static void PlayMenu(bool open) => Play(open ? "Menu_Open" : "Menu_Close", 0.5f, 0.02f);
        public static void PlayNpcHit() => Play("NPC_Hit_1", 0.6f, 0.1f);
        public static void PlayNpcKilled() => Play("NPC_Killed_1", 0.65f, 0.08f);
        public static void PlayPlayerHit() => Play("Player_Hit_0", 0.7f, 0.06f);

        private void PlayInternal(string clipName, float volume, float pitchJitter)
        {
            float now = Time.unscaledTime;
            if (_lastPlayTime.TryGetValue(clipName, out float prev) && now - prev < 0.045f)
                return;
            _lastPlayTime[clipName] = now;

            if (!_clips.TryGetValue(clipName, out var clip))
            {
                clip = Resources.Load<AudioClip>($"content/sounds/{clipName}");
                _clips[clipName] = clip;
            }
            if (clip == null) return;

            var src = _sources[_nextSource];
            _nextSource = (_nextSource + 1) % _sources.Length;
            src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            src.PlayOneShot(clip, volume);
        }
    }
}
