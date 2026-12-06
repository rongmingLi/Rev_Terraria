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

        /// <summary>
        /// Aggregates damped pendulum push along a hanging vine column (tx, rootY..rootY+span)
        /// so brushing any tile of a hanging vine smoothly swings the entire strand as one continuous curve.
        /// </summary>
        public float GetVineChainPush(int tx, int rootY, int segIdx)
        {
            if (_impulses.Count == 0) return 0f;
            float best = 0f;
            int maxCheck = Mathf.Max(segIdx + 2, 10);
            for (int dy = 0; dy <= maxCheck; dy++)
            {
                if (!_impulses.TryGetValue(Key(tx, rootY + dy), out var imp))
                    continue;
                float t = Mathf.Clamp01(imp.Elapsed / Mathf.Max(0.05f, imp.Duration));
                // Underdamped pendulum swing: smooth initial deflection followed by gentle damped oscillation
                float env = Mathf.Exp(-3.0f * t) * Mathf.Cos(t * Mathf.PI * 2.2f);
                float val = imp.Force * env;
                if (Mathf.Abs(val) > Mathf.Abs(best))
                    best = val;
            }
            return best;
        }

        public static float GetVineAmbientAngle(int tx, int rootY, float time)
        {
            // Single coherent breeze per vine anchor (tx, rootY) so segments never fight each other
            float gust = 0.72f + 0.28f * Mathf.Sin(time * 0.38f + tx * 0.05f);
            return Mathf.Sin(time * 1.65f + tx * 0.31f + rootY * 0.07f) * gust;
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
