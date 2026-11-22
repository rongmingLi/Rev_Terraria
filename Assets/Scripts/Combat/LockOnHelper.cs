using System.Collections.Generic;
using TerrariaMod.Player;
using UnityEngine;

namespace TerrariaMod.Combat
{
    public enum LockOnMode
    {
        FocusTarget = 0,
        TargetClosest = 1,
        ThreeDS = 2
    }

    /// <summary>
    /// Cross-platform combat target lock-on helper mirroring vanilla Terraria.GameInput.LockOnHelper:
    /// - Supports FocusTarget / TargetClosest / ThreeDS modes
    /// - 62.5-tile range (vanilla 2000px / 16) filtered to alive on-screen/nearby enemies
    /// - Target cycling, velocity-based PredictedPosition, and animated world-space 4-corner reticle.
    /// </summary>
    public class LockOnHelper : MonoBehaviour
    {
        public const float LockOnRangeTiles = 62.5f; // 2000px / 16px

        public static LockOnHelper Instance { get; private set; }

        public LockOnMode UseMode { get; set; } = LockOnMode.FocusTarget;
        public bool Enabled => _enabled && _aimedTarget != null && _aimedTarget.IsAlive;
        public EnemyEntity AimedTarget => Enabled ? _aimedTarget : null;

        public Vector2 PredictedPosition
        {
            get
            {
                if (!Enabled) return Vector2.zero;
                return _aimedTarget.Center + _aimedTarget.Velocity * 0.14f;
            }
        }

        private bool _enabled;
        private EnemyEntity _aimedTarget;
        private readonly List<EnemyEntity> _candidates = new List<EnemyEntity>(32);
        private float _animTime;
        private float _cycleCooldown;

        private LineRenderer[] _cornerLines;
        private Transform _reticleRoot;

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void CycleUseModes()
        {
            UseMode = (LockOnMode)(((int)UseMode + 1) % 3);
        }

        public void Toggle(PlayerController2D player, Camera cam, Vector2 aimRefWorld, bool forceOff = false)
        {
            if (forceOff)
            {
                ClearLock();
                return;
            }

            if (_enabled && _aimedTarget != null && _aimedTarget.IsAlive)
            {
                ClearLock();
                return;
            }

            RefreshCandidates(player, cam, aimRefWorld);
            if (_candidates.Count > 0)
            {
                _enabled = true;
                _aimedTarget = _candidates[0];
                _animTime = 0f;
            }
            else
            {
                ClearLock();
            }
        }

        public bool CycleTarget(PlayerController2D player, Camera cam, Vector2 aimRefWorld, int direction)
        {
            if (!_enabled || _cycleCooldown > 0f) return false;
            RefreshCandidates(player, cam, aimRefWorld);
            if (_candidates.Count <= 1) return false;

            int curIdx = _candidates.IndexOf(_aimedTarget);
            int nextIdx = curIdx < 0
                ? 0
                : ((curIdx + (direction >= 0 ? 1 : -1)) % _candidates.Count + _candidates.Count) % _candidates.Count;
            _aimedTarget = _candidates[nextIdx];
            _animTime = 0f;
            _cycleCooldown = 0.24f;
            return true;
        }

        public void ClearLock()
        {
            _enabled = false;
            _aimedTarget = null;
            SetReticleVisible(false);
        }

        public void Step(PlayerController2D player, Camera cam, Vector2 aimRefWorld, float dt)
        {
            if (_cycleCooldown > 0f)
                _cycleCooldown = Mathf.Max(0f, _cycleCooldown - dt);

            if (player == null || player.IsDead)
            {
                ClearLock();
                return;
            }

            if (!_enabled)
            {
                SetReticleVisible(false);
                return;
            }

            bool currentValid = IsTargetValid(_aimedTarget, player, cam);
            if (UseMode == LockOnMode.TargetClosest)
            {
                RefreshCandidates(player, cam, player.Center);
                _aimedTarget = _candidates.Count > 0 ? _candidates[0] : null;
            }
            else if (!currentValid)
            {
                RefreshCandidates(player, cam, aimRefWorld);
                if (_candidates.Count > 0)
                {
                    _aimedTarget = _candidates[0];
                    _animTime = 0f;
                }
                else
                {
                    ClearLock();
                    return;
                }
            }

            if (_aimedTarget == null || !_aimedTarget.IsAlive)
            {
                ClearLock();
                return;
            }

            _animTime += dt;
            UpdateReticleVisual(_aimedTarget);
        }

        private void RefreshCandidates(PlayerController2D player, Camera cam, Vector2 aimRefWorld)
        {
            _candidates.Clear();
            if (player == null) return;

            for (int i = 0; i < EnemyEntity.ActiveEnemies.Count; i++)
            {
                var e = EnemyEntity.ActiveEnemies[i];
                if (IsTargetValid(e, player, cam))
                    _candidates.Add(e);
            }

            Vector2 pivot = UseMode == LockOnMode.TargetClosest ? player.Center : aimRefWorld;
            _candidates.Sort((a, b) =>
            {
                float da = (a.Center - pivot).sqrMagnitude;
                float db = (b.Center - pivot).sqrMagnitude;
                return da.CompareTo(db);
            });
        }

        private static bool IsTargetValid(EnemyEntity e, PlayerController2D player, Camera cam)
        {
            if (e == null || !e.IsAlive || player == null) return false;
            float distSq = (e.Center - player.Center).sqrMagnitude;
            if (distSq > LockOnRangeTiles * LockOnRangeTiles) return false;

            if (cam != null)
            {
                Vector3 vp = cam.WorldToViewportPoint(new Vector3(e.Center.x, e.Center.y, 0f));
                if (vp.x < -0.08f || vp.x > 1.08f || vp.y < -0.08f || vp.y > 1.08f)
                    return false;
            }
            return true;
        }

        private void EnsureReticle()
        {
            if (_cornerLines != null) return;

            var rootGo = new GameObject("LockOnReticleRoot");
            rootGo.transform.SetParent(transform, false);
            _reticleRoot = rootGo.transform;

            Shader shader = Shader.Find("Sprites/Default");
            Material mat = shader != null ? new Material(shader) : null;
            _cornerLines = new LineRenderer[4];

            for (int i = 0; i < 4; i++)
            {
                var go = new GameObject($"LockCorner_{i}");
                go.transform.SetParent(_reticleRoot, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 3;
                lr.loop = false;
                lr.widthMultiplier = 0.11f;
                lr.sortingOrder = 45;
                if (mat != null) lr.sharedMaterial = mat;
                lr.enabled = false;
                _cornerLines[i] = lr;
            }
        }

        private void SetReticleVisible(bool visible)
        {
            if (_cornerLines == null) return;
            for (int i = 0; i < _cornerLines.Length; i++)
            {
                if (_cornerLines[i] != null)
                    _cornerLines[i].enabled = visible;
            }
        }

        private void UpdateReticleVisual(EnemyEntity target)
        {
            EnsureReticle();
            if (_cornerLines == null) return;

            // Entrance snap + gentle pulse matching vanilla LockOnHelper reticle feel
            float entryT = Mathf.Clamp01(_animTime / 0.16f);
            float scale = Mathf.Lerp(1.65f, 1.0f, entryT * entryT * (3f - 2f * entryT));
            float pulse = 1f + Mathf.Sin(_animTime * 6.5f) * 0.06f;

            float rx = Mathf.Max(0.85f, target.HalfWidth + 0.35f) * scale * pulse;
            float ry = Mathf.Max(0.85f, target.Height * 0.5f + 0.35f) * scale * pulse;
            float arm = Mathf.Clamp(Mathf.Min(rx, ry) * 0.45f, 0.32f, 0.72f);

            Vector2 c = target.Center;
            Color col = target.IsBoss
                ? new Color(1f, 0.42f, 0.24f, 0.96f)
                : new Color(1f, 0.82f, 0.18f, 0.96f);

            // 4 L-shaped brackets around target bounding box
            Vector2[] signs =
            {
                new Vector2(-1f,  1f), // Top-Left
                new Vector2( 1f,  1f), // Top-Right
                new Vector2( 1f, -1f), // Bottom-Right
                new Vector2(-1f, -1f)  // Bottom-Left
            };

            for (int i = 0; i < 4; i++)
            {
                var lr = _cornerLines[i];
                if (lr == null) continue;
                lr.enabled = true;
                lr.startColor = col;
                lr.endColor = col;

                float sx = signs[i].x;
                float sy = signs[i].y;
                Vector3 corner = new Vector3(c.x + sx * rx, c.y + sy * ry, -0.35f);
                Vector3 pHoriz = new Vector3(corner.x - sx * arm, corner.y, -0.35f);
                Vector3 pVert = new Vector3(corner.x, corner.y - sy * arm, -0.35f);

                lr.SetPosition(0, pHoriz);
                lr.SetPosition(1, corner);
                lr.SetPosition(2, pVert);
            }
        }
    }
}
