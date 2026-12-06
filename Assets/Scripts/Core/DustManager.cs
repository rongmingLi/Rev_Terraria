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
        public WorldMap ActiveWorld { get; set; }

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
            public float Phase;
            public Color BaseColor;
            public byte Mode; // 0 = dust, 1 = ceiling drip, 2 = underwater bubble, 3 = underwater wake, 4 = surface ripple, 5 = smoke
            public byte LiquidType;
        }

        private readonly List<DustParticle> _active = new List<DustParticle>(160);
        private readonly Stack<DustParticle> _pool = new Stack<DustParticle>(160);
        private Sprite _pixelSprite;
        private Sprite _bubbleSprite;
        private Texture2D _rippleTex;
        private Sprite _rippleSprite;
        private float _lastDripSoundTime;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Texture2D white = Texture2D.whiteTexture;
            int pixelSize = Mathf.Min(4, Mathf.Min(white.width, white.height));
            _pixelSprite = Sprite.Create(white, new Rect(0, 0, pixelSize, pixelSize), new Vector2(0.5f, 0.5f), pixelSize * 4f);
            Texture2D bubbleTex = Resources.Load<Texture2D>("content/images/Bubble");
            if (bubbleTex != null)
                _bubbleSprite = Sprite.Create(bubbleTex, new Rect(0, 0, bubbleTex.width, bubbleTex.height), new Vector2(0.5f, 0.5f), 32f);
            BuildRippleSprite();
        }

        private void BuildRippleSprite()
        {
            const int size = 32;
            _rippleTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            float center = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    byte alpha = 0;
                    // Crisp pixel-art concentric water ripple: bright outer crest + softer inner echo ring.
                    if (dist >= 12.2f && dist <= 14.6f)
                        alpha = (byte)(dist >= 13.0f && dist <= 14.0f ? 245 : 165);
                    else if (dist >= 7.8f && dist <= 9.4f)
                        alpha = 115;
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            _rippleTex.SetPixels32(pixels);
            _rippleTex.Apply(false, true);
            _rippleSprite = Sprite.Create(_rippleTex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 32f);
        }

        private void OnDestroy()
        {
            if (_pixelSprite != null) Destroy(_pixelSprite);
            if (_bubbleSprite != null) Destroy(_bubbleSprite);
            if (_rippleSprite != null) Destroy(_rippleSprite);
            if (_rippleTex != null) Destroy(_rippleTex);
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

                float age = p.MaxLife - p.Life;
                float t = Mathf.Clamp01(age / p.MaxLife);

                if (p.Mode == 3 || p.Mode == 4)
                {
                    // Expanding water ripple (Mode 3 = circular underwater wake, Mode 4 = flat surface ellipse).
                    Vector3 nextPos = p.Go.transform.position + new Vector3(p.Vel.x * dt, p.Vel.y * dt, 0f);
                    p.Vel *= Mathf.Pow(0.88f, dt * 60f);
                    p.Go.transform.position = nextPos;

                    float ease = 1f - (1f - t) * (1f - t);
                    if (p.Mode == 4)
                    {
                        float sx = p.BaseScale * Mathf.Lerp(0.42f, 1.48f, ease);
                        float sy = p.BaseScale * Mathf.Lerp(0.14f, 0.30f, ease);
                        p.Go.transform.localScale = new Vector3(sx, sy, 1f);
                    }
                    else
                    {
                        float s = p.BaseScale * Mathf.Lerp(0.28f, 1.18f, ease);
                        p.Go.transform.localScale = new Vector3(s, s * 0.84f, 1f);
                    }

                    float fadeIn = Mathf.Clamp01(t / 0.14f);
                    float fadeOut = Mathf.Pow(1f - t, 1.35f);
                    Color c = p.BaseColor;
                    c.a = p.BaseColor.a * fadeIn * fadeOut;
                    p.Sr.color = c;
                    _active[i] = p;
                    continue;
                }

                p.Vel.y += p.Gravity * dt;
                p.Vel.x *= Mathf.Pow(0.92f, dt * 60f);
                float wobbleX = p.Mode == 2 ? Mathf.Sin(age * 6.8f + p.Phase) * 0.85f : 0f;
                Vector3 posNext = p.Go.transform.position + new Vector3((p.Vel.x + wobbleX) * dt, p.Vel.y * dt, 0f);
                p.Go.transform.position = posNext;
                p.Go.transform.Rotate(0f, 0f, p.Spin * dt);

                if (ActiveWorld != null && p.Mode is 1 or 2)
                {
                    int tx = WorldMap.WorldToTileX(posNext.x);
                    int ty = WorldMap.WorldToTileY(posNext.y);
                    if (p.Mode == 1) // Ceiling drip pops on solid block or liquid surface
                    {
                        bool hitSolid = TileRules.IsSolid(ActiveWorld, tx, ty);
                        bool hitLiquid = ActiveWorld.InBounds(tx, ty) && ActiveWorld.Liquid[ActiveWorld.Index(tx, ty)] > 0 &&
                                         posNext.y <= -(ty + 1f) + ActiveWorld.Liquid[ActiveWorld.Index(tx, ty)] / 255f;
                        if (hitSolid || hitLiquid)
                        {
                            p.Go.SetActive(false);
                            _pool.Push(p);
                            _active.RemoveAt(i);
                            SpawnBurst(posNext, p.BaseColor, 2, 2.2f, -14f);
                            if (hitLiquid)
                                WaterWaveField.QueueRipple(posNext, radius: 0.70f, strength: 0.12f);
                            if (Time.unscaledTime - _lastDripSoundTime >= 0.45f)
                            {
                                _lastDripSoundTime = Time.unscaledTime;
                                SoundManager.PlayDrip(p.LiquidType);
                            }
                            continue;
                        }
                    }
                    else if (p.Mode == 2) // Underwater bubble pops on reaching air or ceiling
                    {
                        bool hitSolid = TileRules.IsSolid(ActiveWorld, tx, ty);
                        bool inLiquid = ActiveWorld.InBounds(tx, ty) && ActiveWorld.Liquid[ActiveWorld.Index(tx, ty)] > 0 &&
                                        posNext.y <= -(ty + 1f) + ActiveWorld.Liquid[ActiveWorld.Index(tx, ty)] / 255f;
                        if (!inLiquid || hitSolid)
                        {
                            p.Go.SetActive(false);
                            _pool.Push(p);
                            _active.RemoveAt(i);
                            if (!hitSolid)
                                WaterWaveField.QueueRipple(new Vector2(posNext.x, posNext.y - 0.10f), radius: 0.65f, strength: 0.10f);
                            continue;
                        }
                    }
                }

                float ratio = Mathf.Clamp01(p.Life / p.MaxLife);
                float scale = p.BaseScale * (p.Mode == 5 ? Mathf.Lerp(0.6f, 1.5f, t) :
                    p.Mode == 2 ? 0.82f + 0.22f * Mathf.Sin(t * Mathf.PI) : 0.4f + 0.6f * ratio);
                p.Go.transform.localScale = p.Mode == 1 ? new Vector3(scale * 0.72f, scale * 1.25f, 1f) : new Vector3(scale, scale, 1f);
                Color col = p.BaseColor;
                col.a = p.BaseColor.a * Mathf.Clamp01(ratio * 1.4f);
                p.Sr.color = col;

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

        internal static void SpawnWallDust(Vector2 position, ushort wall)
        {
            Color color = wall switch
            {
                WallID.Stone or WallID.StoneUnsafe or WallID.StoneSlab => new Color(0.52f, 0.54f, 0.58f),
                WallID.ObsidianBrick or WallID.ObsidianBrickUnsafe => new Color(0.38f, 0.32f, 0.52f),
                WallID.SnowWallUnsafe or WallID.IceUnsafe or WallID.IceBrick => new Color(0.72f, 0.86f, 0.94f),
                WallID.Sandstone or WallID.HardenedSand or WallID.SandstoneEcho or WallID.HardenedSandEcho => new Color(0.82f, 0.67f, 0.4f),
                _ => new Color(0.57f, 0.45f, 0.34f)
            };
            SpawnColorBurst(position, color, 2, 3f);
        }

        public static void SpawnSmokePuff(Vector2 position) =>
            SpawnSmokePuff(position, new Color(0.26f, 0.26f, 0.26f), 1f, false);

        private static void SpawnSmokePuff(Vector2 position, Color color, float size, bool blast)
        {
            if (Instance == null || Instance._active.Count >= 200) return;
            var p = Instance.Acquire();
            p.Sr.sprite = Instance._pixelSprite;
            p.Sr.sortingOrder = blast ? 18 : 34;
            p.Mode = 5;
            p.Go.transform.position = new Vector3(position.x + Random.Range(-0.4f, 0.4f), position.y + 0.15f, -0.30f);
            p.Go.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 90f));
            p.Vel = new Vector2(Random.Range(-1.8f, 1.8f), Random.Range(0.55f, 1.35f)) * size;
            p.Spin = Random.Range(-18f, 18f);
            p.Gravity = 0.15f;
            p.Life = p.MaxLife = blast ? Random.Range(0.48f, 0.88f) : Random.Range(1.25f, 1.75f);
            p.BaseScale = Random.Range(2.4f, 4.2f) * size;
            float shade = Random.Range(0.78f, 1.22f);
            p.Sr.color = p.BaseColor = new Color(color.r * shade, color.g * shade, color.b * shade, color.a);
            p.Go.transform.localScale = Vector3.one * (p.BaseScale * 0.6f);
            p.Go.SetActive(true);
            Instance._active.Add(p);
        }

        internal static void SpawnFuseSpark(Vector2 position, Vector2 travel, Color glow)
        {
            if (Instance == null || Instance._active.Count >= 210) return;
            var p = Instance.Acquire();
            p.Sr.sprite = Instance._pixelSprite;
            p.Sr.sortingOrder = 21;
            p.Mode = 0;
            p.Go.transform.position = new Vector3(position.x, position.y, -0.25f);
            p.Go.transform.rotation = Quaternion.identity;
            p.Vel = travel * 0.17f + new Vector2(Random.Range(-1.5f, 1.5f), Random.Range(1.6f, 3.5f));
            p.Spin = 0f;
            p.Gravity = -7f;
            p.Life = p.MaxLife = Random.Range(0.16f, 0.32f);
            p.BaseScale = Random.Range(0.28f, 0.56f);
            p.Sr.color = p.BaseColor = Color.Lerp(glow, Color.white, Random.Range(0f, 0.6f));
            p.Go.transform.localScale = Vector3.one * p.BaseScale;
            p.Go.SetActive(true);
            Instance._active.Add(p);
        }

        internal static void SpawnExplosion(Vector2 center, float width, Color spark, Color smoke)
        {
            float scale = Mathf.Clamp(width / 8f, 0.55f, 2.2f);
            int puffCount = Mathf.RoundToInt(7f * scale);
            for (int i = 0; i < puffCount; i++)
            {
                Vector2 offset = Random.insideUnitCircle * (1.6f * scale);
                SpawnSmokePuff(center + offset, smoke, scale, true);
            }
            SpawnColorBurst(center, spark, Mathf.RoundToInt(22f * scale), 7f + scale * 3f);
        }

        public static void SpawnDrip(Vector2 position, Color color, float gravity = -14f, float maxLife = 1.6f, float scale = 0.55f, byte liquidType = 0)
        {
            if (Instance == null || Instance._active.Count >= 220) return;
            var p = Instance.Acquire();
            p.Sr.sprite = Instance._pixelSprite;
            p.Sr.sortingOrder = 20;
            p.Mode = 1;
            p.LiquidType = liquidType;
            p.Go.transform.position = new Vector3(position.x, position.y, -0.22f);
            p.Go.transform.rotation = Quaternion.identity;
            p.Vel = new Vector2(0f, -0.4f);
            p.Spin = 0f;
            p.Gravity = gravity;
            p.MaxLife = maxLife;
            p.Life = maxLife;
            p.BaseScale = scale;
            p.BaseColor = color;
            p.Sr.color = color;
            p.Go.transform.localScale = new Vector3(scale * 0.72f, scale * 1.25f, 1f);
            p.Go.SetActive(true);
            Instance._active.Add(p);
        }

        public static void SpawnBubble(Vector2 position, float maxLife = 1.45f, float scaleMult = 1f, byte liquidType = 0)
        {
            if (Instance == null || Instance._active.Count >= 260) return;
            var p = Instance.Acquire();
            p.Sr.sprite = Instance._bubbleSprite != null ? Instance._bubbleSprite : Instance._pixelSprite;
            p.Sr.sortingOrder = 20;
            p.Mode = 2;
            p.LiquidType = liquidType;
            p.Phase = Random.Range(0f, Mathf.PI * 2f);
            p.Go.transform.position = new Vector3(position.x, position.y, -0.25f);
            p.Go.transform.rotation = Quaternion.identity;
            float rise = liquidType == LiquidSim.LiquidHoney ? Random.Range(1.3f, 2.1f) : Random.Range(2.3f, 3.6f);
            p.Vel = new Vector2(Random.Range(-0.55f, 0.55f), rise);
            p.Spin = 0f;
            p.Gravity = liquidType == LiquidSim.LiquidHoney ? 0.6f : 1.35f;
            p.MaxLife = maxLife;
            p.Life = maxLife;
            float baseSz = Instance._bubbleSprite != null ? Random.Range(0.42f, 0.68f) : Random.Range(0.55f, 0.85f);
            p.BaseScale = baseSz * scaleMult;
            p.BaseColor = liquidType == LiquidSim.LiquidHoney
                ? new Color(1f, 0.92f, 0.56f, 0.86f)
                : liquidType == LiquidSim.LiquidShimmer
                    ? new Color(0.95f, 0.82f, 1f, 0.92f)
                    : new Color(0.84f, 0.96f, 1f, 0.90f);
            p.Sr.color = p.BaseColor;
            p.Go.transform.localScale = new Vector3(p.BaseScale, p.BaseScale, 1f);
            p.Go.SetActive(true);
            Instance._active.Add(p);
        }

        /// <summary>
        /// Spawns a pixel-art expanding water ripple (surface ellipse or underwater wake ring).
        /// </summary>
        public static void SpawnWaterRipple(Vector2 position, byte liquidType = 0, float maxScale = 1.55f, float maxLife = 0.50f, bool surfaceFlat = false, Vector2 drift = default)
        {
            if (Instance == null || Instance._rippleSprite == null || Instance._active.Count >= 260) return;
            var p = Instance.Acquire();
            p.Sr.sprite = Instance._rippleSprite;
            p.Sr.sortingOrder = 19;
            p.Mode = surfaceFlat ? (byte)4 : (byte)3;
            p.LiquidType = liquidType;
            p.Phase = 0f;
            p.Go.transform.position = new Vector3(position.x, position.y, -0.20f);
            p.Go.transform.rotation = Quaternion.identity;
            p.Vel = drift;
            p.Spin = 0f;
            p.Gravity = 0f;
            p.MaxLife = maxLife;
            p.Life = maxLife;
            p.BaseScale = maxScale;
            p.BaseColor = liquidType switch
            {
                LiquidSim.LiquidLava => new Color(1.0f, 0.72f, 0.28f, 0.72f),
                LiquidSim.LiquidHoney => new Color(1.0f, 0.90f, 0.45f, 0.74f),
                LiquidSim.LiquidShimmer => new Color(0.95f, 0.78f, 1.0f, 0.80f),
                _ => new Color(0.76f, 0.95f, 1.0f, 0.76f)
            };
            p.Sr.color = new Color(p.BaseColor.r, p.BaseColor.g, p.BaseColor.b, 0f);
            p.Go.transform.localScale = surfaceFlat
                ? new Vector3(maxScale * 0.42f, maxScale * 0.14f, 1f)
                : new Vector3(maxScale * 0.28f, maxScale * 0.24f, 1f);
            p.Go.SetActive(true);
            Instance._active.Add(p);
        }

        private void SpawnBurst(Vector2 center, Color color, int count, float speed, float gravity)
        {
            for (int i = 0; i < count; i++)
            {
                if (_active.Count >= 220) break;
                var p = Acquire();
                p.Sr.sprite = _pixelSprite;
                p.Sr.sortingOrder = 20;
                p.Mode = 0;
                p.LiquidType = 0;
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
            sr.sortingLayerName = "LiquidFront";
            sr.sortingOrder = 5;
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
