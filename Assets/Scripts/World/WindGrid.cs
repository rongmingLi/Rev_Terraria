using System.Collections.Generic;
using UnityEngine;

namespace TerrariaMod.World
{
    /// <summary>
    /// Vanilla-aligned WindGrid + ambient wind cycle:
    /// - Global wind gusts + per-tile wave phase
    /// - Local push impulses when player walks/jumps through grass or swings near foliage.
    /// </summary>
    public class WindGrid
    {
        private struct WindImpulse
        {
            public float Force;
            public float Elapsed;
            public float Duration;
        }

        private readonly Dictionary<long, WindImpulse> _impulses = new Dictionary<long, WindImpulse>(64);
        private readonly List<long> _expired = new List<long>(32);

        public void AddPush(int tx, int ty, float force, float duration = 0.75f)
        {
            long key = Key(tx, ty);
            if (_impulses.TryGetValue(key, out var existing))
            {
                // Refresh or amplify existing push
                if (Mathf.Abs(force) >= Mathf.Abs(existing.Force) || existing.Elapsed > existing.Duration * 0.4f)
                {
                    _impulses[key] = new WindImpulse
                    {
                        Force = Mathf.Clamp(force, -0.6f, 0.6f),
                        Elapsed = 0f,
                        Duration = duration
                    };
                }
            }
            else
            {
                _impulses[key] = new WindImpulse
                {
                    Force = Mathf.Clamp(force, -0.6f, 0.6f),
                    Elapsed = 0f,
                    Duration = duration
                };
            }
        }

        public void Step(float dt)
        {
            if (_impulses.Count == 0) return;
            _expired.Clear();

            var keys = new List<long>(_impulses.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                long k = keys[i];
                var imp = _impulses[k];
                imp.Elapsed += dt;
                if (imp.Elapsed >= imp.Duration)
                    _expired.Add(k);
                else
                    _impulses[k] = imp;
            }

            for (int i = 0; i < _expired.Count; i++)
                _impulses.Remove(_expired[i]);
        }

        public float GetPushOffset(int tx, int ty)
        {
            if (!_impulses.TryGetValue(Key(tx, ty), out var imp))
                return 0f;

            float t = Mathf.Clamp01(imp.Elapsed / Mathf.Max(0.05f, imp.Duration));
            // Smooth bend-out and damped spring-back
            float envelope = Mathf.Sin((1f - t) * Mathf.PI * 0.5f) * Mathf.Cos(t * Mathf.PI * 1.5f);
            return imp.Force * envelope;
        }

        public static float GetAmbientWind(int tx, int ty, float time)
        {
            float gust = 0.75f + 0.35f * Mathf.Sin(time * 0.42f);
            float wave = Mathf.Sin(time * 2.1f + tx * 0.42f + ty * 0.15f)
                       + 0.35f * Mathf.Sin(time * 4.4f + tx * 0.85f);
            return wave * gust;
        }

        private static long Key(int tx, int ty) => ((long)tx << 32) | (uint)ty;
    }
}
