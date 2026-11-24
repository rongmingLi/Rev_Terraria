using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {
        private sealed class DeathPart
        {
            public Transform Transform;
            public Vector2 Velocity; // Original pixels/tick, Y points down.
        }
        private readonly List<DeathPart> _deathParts = new List<DeathPart>(3);
        private GameObject _deathVisualRoot;
        private float _deathVisualAccumulator;

        private void BeginDeathVisuals()
        {
            ClearDeathVisuals();
            if (_visualRoot == null) return;
            _deathVisualRoot = new GameObject("PlayerDeathVisuals");
            _deathVisualRoot.transform.position = transform.position;
            var sorting = _deathVisualRoot.AddComponent<SortingGroup>();
            sorting.sortingOrder = 16;
            Vector2 motion = _velocity;
            for (int group = 0; group < 3; group++)
            {
                var part = new GameObject(group == 0 ? "Head" : group == 1 ? "Body" : "Legs");
                part.transform.SetParent(_deathVisualRoot.transform, false);
                part.transform.position = transform.position + Vector3.up * (group == 0 ? 2.1f : group == 1 ? 1.25f : 0.35f);
                // Player.KillMe: X=random(-20,21)*.1 + hitDirection*2; Y=random(-40,-10)*.1.
                int hitDirection = motion.x == 0f ? 0 : motion.x > 0 ? 1 : -1;
                _deathParts.Add(new DeathPart { Transform = part.transform,
                    Velocity = new Vector2(UnityEngine.Random.Range(-20, 21) * 0.1f + hitDirection * 2f,
                        UnityEngine.Random.Range(-40, -10) * 0.1f) });
            }
            foreach (var source in _visualRoot.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (!source.enabled || source.sprite == null || source == _heldItemSr || source == _wingsSr ||
                    source == _mountSr || source == _minecartSr || source == _stonedSr) continue;
                int group = IsHeadDeathLayer(source) ? 0 : source == _legsSr || source == _shoesSr || source == _armorLegsSr ? 2 : 1;
                var copy = new GameObject(source.name).AddComponent<SpriteRenderer>();
                copy.transform.SetParent(_deathParts[group].Transform, false);
                copy.transform.position = source.transform.position;
                copy.transform.rotation = source.transform.rotation;
                copy.transform.localScale = source.transform.lossyScale;
                copy.sprite = source.sprite;
                copy.color = source.color;
                copy.sharedMaterial = source.sharedMaterial;
                copy.sortingOrder = source.sortingOrder;
                copy.flipX = source.flipX;
                copy.flipY = source.flipY;
            }
        }

        private bool IsHeadDeathLayer(SpriteRenderer source) => source == _headSr || source == _eyeWhiteSr ||
            source == _eyeIrisSr || source == _hairSr || source == _armorHeadSr || source == _eyelidSr;

        private void TickDeathVisuals(float dt)
        {
            if (_deathVisualRoot == null) return;
            _deathVisualAccumulator += Mathf.Max(0f, dt);
            while (_deathVisualAccumulator >= 1f / 60f)
            {
                _deathVisualAccumulator -= 1f / 60f;
                foreach (var part in _deathParts)
                {
                    // Player.UpdateDead: position += velocity, rotation += vx*.1; vx*=.99, vy+=.1.
                    Vector2 v = part.Velocity;
                    part.Transform.position += new Vector3(v.x / 16f, -v.y / 16f, 0f);
                    part.Transform.Rotate(0f, 0f, -v.x * 0.1f * Mathf.Rad2Deg);
                    part.Velocity = new Vector2(v.x * 0.99f, v.y + 0.1f);
                }
            }
        }

        private void ClearDeathVisuals()
        {
            _deathParts.Clear();
            _deathVisualAccumulator = 0f;
            if (_deathVisualRoot != null)
            {
                if (Application.isPlaying) Destroy(_deathVisualRoot);
                else DestroyImmediate(_deathVisualRoot);
                _deathVisualRoot = null;
            }
        }
    }
}
