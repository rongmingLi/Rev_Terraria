using System.Collections.Generic;
using TerrariaMod.ID;
using TerrariaMod.World;
using UnityEngine;

namespace TerrariaMod.Core
{
    /// <summary>
    /// Lightweight pooled pixel-chunk particle system (Terraria Dust / Gore bursts):
    /// - Tile hit/break bursts (Dirt, Grass, Stone, Wood, Pots, Obsidian, Torches)
    /// - Grass cutting & tree leaf/wood chips
    /// - Enemy hit/death splatters.
    /// </summary>
    public class DustManager : MonoBehaviour
    {
        public static DustManager Instance { get; private set; }

        private struct DustParticle
        {
            public GameObject Go;
            public SpriteRenderer Sr;
            public Vector2 Vel;
            public float Spin;
            public float Gravity;
            public float Life;
            public float MaxLife;
            public float BaseScale;
            public Color BaseColor;
        }

        private readonly List<DustParticle> _active = new List<DustParticle>(128);
        private readonly Stack<DustParticle> _pool = new Stack<DustParticle>(128);
        private Sprite _pixelSprite;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _pixelSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 16f);
        }

        private void OnDestroy()
        {
            if (_pixelSprite != null) Destroy(_pixelSprite);
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.04f);
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var p = _active[i];
                p.Life -= dt;
                if (p.Life <= 0f)
                {
                    p.Go.SetActive(false);
                    _pool.Push(p);
                    _active.RemoveAt(i);
                    continue;
                }

                p.Vel.y += p.Gravity * dt;
                p.Vel.x *= Mathf.Pow(0.92f, dt * 60f);
                p.Go.transform.position += new Vector3(p.Vel.x * dt, p.Vel.y * dt, 0f);
                p.Go.transform.Rotate(0f, 0f, p.Spin * dt);

                float ratio = Mathf.Clamp01(p.Life / p.MaxLife);
                float s = p.BaseScale * (0.4f + 0.6f * ratio);
                p.Go.transform.localScale = new Vector3(s, s, 1f);
                Color c = p.BaseColor;
                c.a = Mathf.Clamp01(ratio * 1.4f);
                p.Sr.color = c;

                _active[i] = p;
            }
        }

        public static void SpawnTileDust(int tx, int ty, ushort tileType, int count = 7)
        {
            if (Instance == null) return;
            Color col = GetTileDustColor(tileType);
            Vector2 center = new Vector2(WorldMap.TileToWorldX(tx), WorldMap.TileToWorldY(ty));
            Instance.SpawnBurst(center, col, count, 5.5f, -22f);
        }

        public static void SpawnColorBurst(Vector2 center, Color color, int count = 9, float speed = 6f)
        {
            if (Instance == null) return;
            Instance.SpawnBurst(center, color, count, speed, -20f);
        }

        private void SpawnBurst(Vector2 center, Color color, int count, float speed, float gravity)
        {
            for (int i = 0; i < count; i++)
            {
                if (_active.Count >= 220) break;
                var p = Acquire();
                Vector2 offset = new Vector2(Random.Range(-0.35f, 0.35f), Random.Range(-0.35f, 0.35f));
                p.Go.transform.position = new Vector3(center.x + offset.x, center.y + offset.y, -0.25f);
                p.Vel = new Vector2(Random.Range(-speed, speed), Random.Range(0.5f, speed * 1.15f));
                p.Spin = Random.Range(-360f, 360f);
                p.Gravity = gravity;
                p.MaxLife = Random.Range(0.32f, 0.68f);
                p.Life = p.MaxLife;
                p.BaseScale = Random.Range(0.6f, 1.35f);

                float shade = Random.Range(0.82f, 1.15f);
                p.BaseColor = new Color(
                    Mathf.Clamp01(color.r * shade),
                    Mathf.Clamp01(color.g * shade),
                    Mathf.Clamp01(color.b * shade),
                    1f);
                p.Sr.color = p.BaseColor;
                p.Go.transform.localScale = new Vector3(p.BaseScale, p.BaseScale, 1f);
                p.Go.SetActive(true);
                _active.Add(p);
            }
        }

        private DustParticle Acquire()
        {
            if (_pool.Count > 0)
                return _pool.Pop();

            var go = new GameObject("Dust");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = _pixelSprite;
            sr.sortingOrder = 20;
            return new DustParticle { Go = go, Sr = sr };
        }

        private static Color GetTileDustColor(ushort tileType)
        {
            switch (tileType)
            {
                case TileID.Grass:
                case TileID.Plants:
                case TileID.Plants2:
                    return new Color(0.22f, 0.78f, 0.28f, 1f);
                case TileID.Stone:
                case TileID.LargePiles:
                case TileID.LargePiles2:
                case TileID.SmallPiles:
                    return new Color(0.52f, 0.54f, 0.58f, 1f);
                case TileID.Trees:
                case TileID.WoodBlock:
                case TileID.Platforms:
                case TileID.WorkBenches:
                case TileID.Containers:
                    return new Color(0.62f, 0.42f, 0.27f, 1f);
                case TileID.Torches:
                    return new Color(1.0f, 0.68f, 0.18f, 1f);
                case TileID.Pots:
                    return new Color(0.68f, 0.34f, 0.24f, 1f);
                case TileID.Obsidian:
                    return new Color(0.32f, 0.24f, 0.48f, 1f);
                case TileID.HoneyBlock:
                    return new Color(0.95f, 0.68f, 0.12f, 1f);
                default:
                    return new Color(0.55f, 0.38f, 0.26f, 1f);
            }
        }
    }
}
