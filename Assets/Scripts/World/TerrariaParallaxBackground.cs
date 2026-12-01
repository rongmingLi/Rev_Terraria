using System.Collections.Generic;
using TerrariaMod.Data;
using UnityEngine;

namespace TerrariaMod.World
{
    /// <summary>
    /// Renders surface parallax and depth bands using the active biome's background textures.
    /// </summary>
    public class TerrariaParallaxBackground : MonoBehaviour
    {
        private sealed class LayerMesh
        {
            public readonly Mesh Mesh;
            public readonly MeshRenderer Renderer;
            public readonly Material Material;
            private Texture2D _currentTexture;
            private Texture2D _nextTexture;

            public void SetTextures(Texture2D current, Texture2D next)
            {
                if (_currentTexture != current)
                {
                    _currentTexture = current;
                    Material.mainTexture = current;
                }
                if (_nextTexture != next)
                {
                    _nextTexture = next;
                    Material.SetTexture(NextTexId, next);
                }
            }

            public void Hide() => Renderer.enabled = false;
            public readonly List<Vector3> Verts = new List<Vector3>(64);
            public readonly List<Vector2> UVs = new List<Vector2>(64);
            public readonly List<Color32> Colors = new List<Color32>(64);
            public readonly List<int> Tris = new List<int>(96);

            public LayerMesh(Transform parent, string name, Texture2D tex, Shader shader, int sortingOrder, int renderQueue)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                var mf = go.AddComponent<MeshFilter>();
                Renderer = go.AddComponent<MeshRenderer>();
                Renderer.sortingOrder = sortingOrder;

                Material = new Material(shader)
                {
                    mainTexture = tex,
                    renderQueue = renderQueue
                };
                Renderer.sharedMaterial = Material;

                Mesh = new Mesh { name = $"BG_{name}" };
                Mesh.MarkDynamic();
                mf.sharedMesh = Mesh;
            }

            public void Clear()
            {
                Verts.Clear();
                UVs.Clear();
                Colors.Clear();
                Tris.Clear();
            }

            public void Dispose()
            {
                if (Renderer != null)
                {
                    Renderer.sharedMaterial = null;
                    var filter = Renderer.GetComponent<MeshFilter>();
                    if (filter != null) filter.sharedMesh = null;
                }
                if (Mesh != null) UnityEngine.Object.Destroy(Mesh);
                if (Material != null) UnityEngine.Object.Destroy(Material);
            }

            public void AddQuad(float x0, float y0, float w, float h, float z, float u0, float v0, float u1, float v1, Color32 col)
            {
                AddGradientQuad(x0, y0, w, h, z, u0, v0, u1, v1, col, col);
            }

            public void AddGradientQuad(float x0, float y0, float w, float h, float z, float u0, float v0, float u1, float v1, Color32 botCol, Color32 topCol)
            {
                int bv = Verts.Count;
                Verts.Add(new Vector3(x0, y0, z));
                Verts.Add(new Vector3(x0, y0 + h, z));
                Verts.Add(new Vector3(x0 + w, y0 + h, z));
                Verts.Add(new Vector3(x0 + w, y0, z));

                UVs.Add(new Vector2(u0, v0));
                UVs.Add(new Vector2(u0, v1));
                UVs.Add(new Vector2(u1, v1));
                UVs.Add(new Vector2(u1, v0));

                Colors.Add(botCol);
                Colors.Add(topCol);
                Colors.Add(topCol);
                Colors.Add(botCol);

                Tris.Add(bv);
                Tris.Add(bv + 1);
                Tris.Add(bv + 2);
                Tris.Add(bv);
                Tris.Add(bv + 2);
                Tris.Add(bv + 3);
            }

            public void Commit()
            {
                Mesh.Clear();
                if (Verts.Count == 0)
                {
                    Renderer.enabled = false;
                    return;
                }
                Mesh.SetVertices(Verts);
                Mesh.SetUVs(0, UVs);
                Mesh.SetColors(Colors);
                Mesh.SetTriangles(Tris, 0, calculateBounds: false);
                Mesh.RecalculateBounds();
                Renderer.enabled = true;
            }
        }

        private enum Layer
        {
            Far, Middle, Near, Foreground, Underground, Cavern, Underworld, HellPillars, UndergroundEdge, CavernEdge
        }

        private static readonly int NextTexId = Shader.PropertyToID("_NextTex");
        private static readonly int CurrentLayoutId = Shader.PropertyToID("_CurrentLayout");
        private static readonly int NextLayoutId = Shader.PropertyToID("_NextLayout");
        private static readonly int MixId = Shader.PropertyToID("_Mix");
        private static readonly int SamplingId = Shader.PropertyToID("_Sampling");
        private static readonly int CurrentBaseId = Shader.PropertyToID("_CurrentBase");
        private static readonly int NextBaseId = Shader.PropertyToID("_NextBase");
        private static readonly int PresenceId = Shader.PropertyToID("_Presence");
        private static readonly float[] SurfaceScroll = { 0.09f, 0.17f, 0.27f, 0.39f };
        private static readonly float[] SurfaceOffset = { 2.5f, 0.5f, -1.6f, -3.6f };
        private const float DepthFeather = 3.5f;
        private const float UndergroundScroll = 0.48f;
        private const float CavernScroll = 0.54f;

        private struct Transition
        {
            public (WorldBiome biome, int sector) From;
            public (WorldBiome biome, int sector) To;
            private float _progress;
            private const float Duration = 0.72f;

            public readonly float Mix => Mathf.SmoothStep(0f, 1f, _progress);

            public void Reset((WorldBiome biome, int sector) style)
            {
                From = To = style;
                _progress = 1f;
            }

            public void Update((WorldBiome biome, int sector) requested, float dt)
            {
                if (_progress < 1f && requested == From)
                {
                    (From, To) = (To, From);
                    _progress = 1f - _progress;
                }
                _progress = Mathf.Min(1f, _progress + dt / Duration);
                if (_progress < 1f) return;
                From = To;
                if (requested == To) return;
                To = requested;
                _progress = 0f;
            }
        }

        private readonly struct View
        {
            public readonly Vector3 Position;
            public readonly float Left, Right, Bottom, Top;
            public readonly float Surface, Rock, Underworld;

            public View(Camera camera, WorldMap world)
            {
                Position = camera.transform.position;
                float halfHeight = camera.orthographic ? camera.orthographicSize : 14f;
                float halfWidth = halfHeight * camera.aspect;
                Left = Position.x - halfWidth - 2f;
                Right = Position.x + halfWidth + 2f;
                Bottom = Position.y - halfHeight - 2f;
                Top = Position.y + halfHeight + 2f;

                Underworld = -SceneMetrics.GetUnderworldStart(world.Height);
                double surfaceDepth = world.SurfaceLayer > 10 ? world.SurfaceLayer : world.Height * 0.28;
                double rockDepth = world.RockLayer > surfaceDepth ? world.RockLayer : world.Height * 0.38;
                Surface = -(float)surfaceDepth;
                Rock = Mathf.Clamp(-(float)rockDepth, Underworld + 0.5f, Surface - 0.5f);
            }
        }

        private sealed class CloudSprite
        {
            public LayerMesh Mesh;
            public Texture2D Texture;
            public float ScreenX;     // horizontal offset relative to parallax anchor
            public float HeightFrac;  // 0..1 within visible sky band
            public float Scale;
            public float Parallax;
            public float SpeedScale;
            public bool FlipX;
            public bool IsRainCloud;
            public bool Active;
        }

        private struct StarPoint
        {
            public int TextureIndex;
            public float U;           // 0..1 horizontal wrap
            public float V;           // 0..1 vertical sky band
            public float Scale;
            public float TwinklePhase;
            public float TwinkleSpeed;
            public float Brightness;
        }

        private static readonly int AuroraNoiseTexId = Shader.PropertyToID("_NoiseTex");
        private static readonly int AuroraParamsId = Shader.PropertyToID("_Params");

        private const int MaxClouds = 14;
        private const int StarTextureCount = 5;
        private const int StarCount = 72;
        private readonly LayerMesh[] _layers = new LayerMesh[10];
        private readonly LayerMesh[] _starLayers = new LayerMesh[StarTextureCount];
        private readonly StarPoint[] _stars = new StarPoint[StarCount];
        private readonly CloudSprite[] _clouds = new CloudSprite[MaxClouds];
        private readonly List<Texture2D> _clearCloudTextures = new();
        private readonly List<Texture2D> _rainCloudTextures = new();
        private readonly List<Texture2D> _rareCloudTextures = new();
        private readonly Dictionary<(WorldBiome biome, int sector, Layer layer), Texture2D> _textures = new();
        private readonly HashSet<Texture2D> _generatedTextures = new();
        private WorldMap _world;
        private Camera _camera;
        private SceneMetrics _metrics;
        private WorldEventManager _events;
        private GameContentCatalog _catalog;
        private LayerMesh _sky;
        private LayerMesh _aurora;
        private LayerMesh _sun;
        private LayerMesh _moon;
        private Texture2D _sunTexture;
        private Texture2D _moonTexture;
        private Texture2D _auroraNoiseTexture;
        private Texture2D _auroraShapeTexture;
        private Shader _spriteShader;
        private Transition _surface;
        private Transition _cave;
        private Transition _hell;
        private System.Random _cloudRng;
        private int _worldSeed;
        private int _groundSampleColumn;
        private float _groundY;
        private float _groundTarget;
        private float _lastCloudCamX;
        private bool _built;

        private void OnDestroy()
        {
            _sky?.Dispose();
            _aurora?.Dispose();
            _sun?.Dispose();
            _moon?.Dispose();
            foreach (var star in _starLayers) star?.Dispose();
            foreach (var layer in _layers) layer?.Dispose();
            foreach (var cloud in _clouds) cloud?.Mesh?.Dispose();
            ReleaseTextures();
        }

        private void ReleaseTextures()
        {
            foreach (var texture in _generatedTextures) Destroy(texture);
            _generatedTextures.Clear();
            _textures.Clear();
        }

        public void Initialize(WorldMap world, GameContentCatalog catalog, Camera camera, SceneMetrics metrics = null, WorldEventManager events = null)
        {
            ReleaseTextures();
            _world = world;
            _catalog = catalog;
            _camera = camera;
            _metrics = metrics;
            _events = events;
            _worldSeed = 23;
            if (!string.IsNullOrEmpty(world?.SeedText))
            {
                foreach (char c in world.SeedText)
                    _worldSeed = unchecked(_worldSeed * 31 + c);
            }
            else if (world != null)
            {
                _worldSeed = world.WorldId;
            }
            _cloudRng = new System.Random(_worldSeed ^ 0x51A7C10D);

            if (!_built)
            {
                _spriteShader = Shader.Find("Sprites/Default");
                Shader blendShader = Resources.Load<Shader>("BiomeParallaxBlend");
                if (_spriteShader == null || blendShader == null)
                {
                    Debug.LogError("The world background shaders could not be loaded.", this);
                    return;
                }
                _sky = new LayerMesh(transform, "Sky", Texture2D.whiteTexture, _spriteShader, -40, 2950);
                for (int i = 0; i < StarTextureCount; i++)
                    _starLayers[i] = new LayerMesh(transform, $"Stars_{i}", null, _spriteShader, -39, 2951);
                Shader auroraShader = Resources.Load<Shader>("AuroraSky");
                if (auroraShader != null)
                    _aurora = new LayerMesh(transform, "Aurora", null, auroraShader, -38, 2951);
                _sun = new LayerMesh(transform, "Sun", null, _spriteShader, -38, 2952);
                _moon = new LayerMesh(transform, "Moon", null, _spriteShader, -38, 2952);
                for (int i = 0; i < MaxClouds; i++)
                {
                    _clouds[i] = new CloudSprite
                    {
                        Mesh = new LayerMesh(transform, $"Cloud_{i}", null, _spriteShader, -37, 2953)
                    };
                }
                for (int i = 0; i < _layers.Length; i++)
                {
                    Layer slot = (Layer)i;
                    int queue = i < (int)Layer.Underground ? 2955 + i * 5 : 2973 + i - (int)Layer.Underground;
                    _layers[i] = new LayerMesh(transform, slot.ToString(), null, blendShader, -36 + i, queue);
                }
                _built = true;
            }

            _sunTexture = catalog?.GetPlayerTexture("Sun");
#if UNITY_EDITOR
            if (_sunTexture == null)
                _sunTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Sprites/Standalone/Sun.png");
#endif
            _sun.Material.mainTexture = _sunTexture;

            string moonKey = (world != null && world.DrunkWorld)
                ? "Moon_Smiley"
                : $"Moon_{(_worldSeed & 0x7fffffff) % 9}";
            _moonTexture = catalog?.GetPlayerTexture(moonKey) ?? catalog?.GetPlayerTexture("Moon_0");
#if UNITY_EDITOR
            if (_moonTexture == null)
                _moonTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Standalone/{moonKey}.png")
                    ?? UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Sprites/Standalone/Moon_0.png");
#endif
            _moon.Material.mainTexture = _moonTexture;

            LoadStarTextures(catalog);
            InitStars();
            LoadAuroraTextures(catalog);
            LoadCloudTextures(catalog);

            if (world == null || camera == null) return;
            var view = new View(camera, world);
            _surface.Reset(SurfaceStyle(view.Position.x));
            _cave.Reset(CaveStyle(view.Position.x));
            _hell.Reset((WorldBiome.Underworld, 0));
            _groundSampleColumn = int.MinValue;
            UpdateHorizon(view, true);
            InitClouds(view);
            SyncToCamera();
        }

        public void SyncToCamera()
        {
            if (!_built || _world == null || _camera == null) return;

            var view = new View(_camera, _world);
            float dt = Mathf.Min(0.1f, Time.unscaledDeltaTime);
            _surface.Update(SurfaceStyle(view.Position.x), dt);
            _cave.Update(CaveStyle(view.Position.x), dt);

            Color skyLight = WorldLighting.EvaluateSkyColor(_world, out _);
            Color surfaceTint = EvaluateSurfaceTint(skyLight);
            DrawSky(view, skyLight);
            DrawStars(view);
            DrawAurora(view);
            DrawClouds(view, surfaceTint, dt);
            DrawSurface(view, surfaceTint);
            DrawDepthBand(Layer.Underground, _cave, view, view.Rock - DepthFeather, view.Surface, UndergroundScroll,
                new Color32(231, 231, 231, 255));
            DrawDepthBand(Layer.Cavern, _cave, view, view.Underworld - DepthFeather, view.Rock, CavernScroll,
                new Color32(212, 212, 212, 255));
            DrawDepthBand(Layer.Underworld, _hell, view, view.Bottom, view.Underworld, 0.72f,
                Color.white);
            DrawHellPillars(view);
            DrawEdge(Layer.UndergroundEdge, view, view.Surface, UndergroundScroll);
            DrawEdge(Layer.CavernEdge, view, view.Rock, CavernScroll);
        }

        private (WorldBiome biome, int sector) SurfaceStyle(float x)
        {
            WorldBiome biome = _metrics?.SurfaceBackdrop ?? WorldBiome.Forest;
            return (biome, biome == WorldBiome.Forest ? ForestSector(x) : 0);
        }

        private (WorldBiome biome, int sector) CaveStyle(float x)
        {
            WorldBiome biome = _metrics?.CaveBackdrop ?? WorldBiome.Forest;
            return (biome, biome == WorldBiome.Forest ? ForestSector(x) : 0);
        }

        private int ForestSector(float x)
        {
            int sectorCount = _world.Width >= 6400 ? 4 : 3;
            float worldFraction = x / _world.Width;
            float offset = ((_worldSeed & 31) - 15) * 0.0025f;
            return Mathf.Clamp(Mathf.FloorToInt((worldFraction + offset) * sectorCount), 0, sectorCount - 1);
        }

        private Texture2D GetTexture((WorldBiome biome, int sector) style, Layer layer)
        {
            var key = (style.biome, style.sector, layer);
            if (_textures.TryGetValue(key, out Texture2D cached)) return cached;

            var profile = _catalog?.GetBiomeBackground(style.biome);
            var texture = layer switch
            {
                Layer.Far => profile?.farSurface,
                Layer.Middle => profile?.middleSurface,
                Layer.Near => profile?.nearSurface,
                Layer.Foreground => profile?.foregroundSurface,
                Layer.Underground => profile?.underground,
                Layer.Cavern or Layer.Underworld => profile?.cavern,
                Layer.HellPillars => profile?.foregroundSurface,
                Layer.UndergroundEdge => profile?.undergroundEdge,
                Layer.CavernEdge => profile?.cavernEdge,
                _ => null
            };

            if (texture == null && layer < Layer.UndergroundEdge)
            {
                int seed = unchecked(_worldSeed + (int)style.biome * 23497 + style.sector * 31319 + (int)layer * 1049);
                texture = layer switch
                {
                    Layer.Underground => BiomeBackdropArt.CreateCave(style.biome, false, seed),
                    Layer.Cavern or Layer.Underworld => BiomeBackdropArt.CreateCave(style.biome, true, seed),
                    Layer.HellPillars => BiomeBackdropArt.CreateSurface(style.biome, 2, seed),
                    _ => BiomeBackdropArt.CreateSurface(style.biome, (int)layer, seed)
                };
                _generatedTextures.Add(texture);
            }

            _textures.Add(key, texture);
            return texture;
        }

        private static void GetBiomeSkyColors(WorldBiome biome, bool isNight, out Color horizon, out Color zenith, out Color surfaceMood)
        {
            switch (biome)
            {
                case WorldBiome.Snow:
                    horizon = isNight ? new Color(0.54f, 0.72f, 0.90f) : new Color(0.76f, 0.88f, 0.96f);
                    zenith = isNight ? new Color(0.18f, 0.34f, 0.62f) : new Color(0.36f, 0.58f, 0.84f);
                    surfaceMood = isNight ? new Color(0.76f, 0.86f, 1.00f) : new Color(0.95f, 0.98f, 1.00f);
                    break;
                case WorldBiome.Desert:
                    horizon = isNight ? new Color(0.68f, 0.66f, 0.78f) : new Color(0.94f, 0.88f, 0.74f);
                    zenith = isNight ? new Color(0.22f, 0.28f, 0.56f) : new Color(0.42f, 0.60f, 0.84f);
                    surfaceMood = isNight ? new Color(0.84f, 0.82f, 0.94f) : new Color(1.00f, 0.96f, 0.88f);
                    break;
                case WorldBiome.Jungle:
                    horizon = isNight ? new Color(0.46f, 0.72f, 0.60f) : new Color(0.68f, 0.88f, 0.74f);
                    zenith = isNight ? new Color(0.14f, 0.36f, 0.34f) : new Color(0.28f, 0.58f, 0.58f);
                    surfaceMood = isNight ? new Color(0.70f, 0.92f, 0.80f) : new Color(0.90f, 1.00f, 0.92f);
                    break;
                case WorldBiome.Corrupt:
                    horizon = isNight ? new Color(0.56f, 0.42f, 0.76f) : new Color(0.64f, 0.56f, 0.78f);
                    zenith = isNight ? new Color(0.24f, 0.16f, 0.44f) : new Color(0.34f, 0.28f, 0.52f);
                    surfaceMood = isNight ? new Color(0.74f, 0.62f, 0.92f) : new Color(0.82f, 0.76f, 0.92f);
                    break;
                case WorldBiome.Crimson:
                    horizon = isNight ? new Color(0.74f, 0.36f, 0.38f) : new Color(0.80f, 0.56f, 0.56f);
                    zenith = isNight ? new Color(0.32f, 0.12f, 0.16f) : new Color(0.46f, 0.26f, 0.30f);
                    surfaceMood = isNight ? new Color(0.90f, 0.62f, 0.64f) : new Color(0.94f, 0.78f, 0.78f);
                    break;
                case WorldBiome.Hallow:
                    horizon = isNight ? new Color(0.70f, 0.60f, 0.90f) : new Color(0.88f, 0.82f, 0.96f);
                    zenith = isNight ? new Color(0.30f, 0.26f, 0.66f) : new Color(0.44f, 0.52f, 0.90f);
                    surfaceMood = isNight ? new Color(0.88f, 0.80f, 1.00f) : new Color(1.00f, 0.95f, 1.00f);
                    break;
                case WorldBiome.Mushroom:
                    horizon = new Color(0.16f, 0.28f, 0.62f);
                    zenith = new Color(0.05f, 0.10f, 0.32f);
                    surfaceMood = new Color(0.42f, 0.56f, 0.92f);
                    break;
                case WorldBiome.Ocean:
                    horizon = isNight ? new Color(0.50f, 0.70f, 0.88f) : new Color(0.74f, 0.90f, 0.96f);
                    zenith = isNight ? new Color(0.16f, 0.32f, 0.62f) : new Color(0.26f, 0.56f, 0.88f);
                    surfaceMood = isNight ? new Color(0.78f, 0.88f, 1.00f) : Color.white;
                    break;
                default: // Forest
                    horizon = isNight ? new Color(0.58f, 0.72f, 0.88f) : new Color(0.73f, 0.86f, 0.88f);
                    zenith = isNight ? new Color(0.18f, 0.30f, 0.56f) : new Color(0.30f, 0.54f, 0.78f);
                    surfaceMood = isNight ? new Color(0.82f, 0.88f, 1.00f) : Color.white;
                    break;
            }
        }

        private Color EvaluateSurfaceTint(Color skyLight)
        {
            bool isNight = !_world.DayTime;
            GetBiomeSkyColors(_surface.From.biome, isNight, out _, out _, out Color fromMood);
            GetBiomeSkyColors(_surface.To.biome, isNight, out _, out _, out Color toMood);
            Color mood = Color.Lerp(fromMood, toMood, _surface.Mix);

            float mushroomMix = (_surface.From.biome == WorldBiome.Mushroom ? (1f - _surface.Mix) : 0f) +
                                (_surface.To.biome == WorldBiome.Mushroom ? _surface.Mix : 0f);
            Color effectiveLight = Color.Lerp(skyLight, new Color(0.24f, 0.34f, 0.56f), mushroomMix * (isNight ? 0.45f : 0.75f));

            float rain = _events != null ? _events.RainStrength : 0f;
            if (rain > 0.01f)
                effectiveLight = Color.Lerp(effectiveLight, effectiveLight * new Color(0.72f, 0.76f, 0.82f), rain * 0.55f);

            return new Color(effectiveLight.r * mood.r, effectiveLight.g * mood.g, effectiveLight.b * mood.b, 1f);
        }

        private void DrawSky(View view, Color skyLight)
        {
            _sky.Clear();
            _sun.Clear();
            _moon.Clear();
            float bottom = Mathf.Max(view.Bottom, view.Surface - DepthFeather);
            if (view.Top > bottom)
            {
                bool isNight = !_world.DayTime;
                GetBiomeSkyColors(_surface.From.biome, isNight, out Color fromH, out Color fromZ, out _);
                GetBiomeSkyColors(_surface.To.biome, isNight, out Color toH, out Color toZ, out _);
                Color baseHorizon = Color.Lerp(fromH, toH, _surface.Mix);
                Color baseZenith = Color.Lerp(fromZ, toZ, _surface.Mix);

                float mushroomMix = (_surface.From.biome == WorldBiome.Mushroom ? (1f - _surface.Mix) : 0f) +
                                    (_surface.To.biome == WorldBiome.Mushroom ? _surface.Mix : 0f);
                Color lightForSky = Color.Lerp(skyLight, new Color(0.32f, 0.42f, 0.68f), mushroomMix * (isNight ? 0.35f : 0.75f));

                float rain = _events != null ? _events.RainStrength : 0f;
                if (rain > 0.01f)
                {
                    baseHorizon = Color.Lerp(baseHorizon, new Color(0.48f, 0.52f, 0.58f), rain * 0.55f);
                    baseZenith = Color.Lerp(baseZenith, new Color(0.28f, 0.33f, 0.40f), rain * 0.55f);
                }

                Color horizon = baseHorizon * lightForSky;
                Color zenith = baseZenith * lightForSky;
                if (WorldLighting.IsBloodMoonActive && isNight)
                {
                    horizon = Color.Lerp(horizon, new Color(0.42f, 0.07f, 0.09f), 0.70f);
                    zenith = Color.Lerp(zenith, new Color(0.14f, 0.02f, 0.04f), 0.75f);
                }
                horizon.a = 1f;
                zenith.a = 1f;

                float lowerBlend = Mathf.InverseLerp(view.Surface - 3f, view.Surface + 56f, bottom);
                float upperBlend = Mathf.InverseLerp(view.Surface - 3f, view.Surface + 56f, view.Top);
                _sky.AddGradientQuad(view.Left, bottom, view.Right - view.Left, view.Top - bottom, 4f,
                    0f, 0f, 1f, 1f, Color.Lerp(horizon, zenith, lowerBlend), Color.Lerp(horizon, zenith, upperBlend));

                float halfHeight = (view.Top - view.Bottom) * 0.5f - 2f;
                if (_world.DayTime && _sunTexture != null)
                {
                    float day = Mathf.Clamp01((float)(_world.Time / WorldLighting.DayLength));
                    float sunX = Mathf.Lerp(view.Left, view.Right, Mathf.Lerp(0.12f, 0.88f, day));
                    float sunY = view.Position.y + halfHeight * Mathf.Lerp(0.08f, 0.74f, Mathf.Sin(day * Mathf.PI));
                    float sunSize = 3.8f;
                    Color sunTint = Color.Lerp(new Color(1f, 0.96f, 0.86f, 1f), new Color(0.85f, 0.85f, 0.88f, 0.55f), rain * 0.7f);
                    _sun.AddQuad(sunX - sunSize * 0.5f, sunY - sunSize * 0.5f, sunSize, sunSize, 3.8f, 0f, 0f, 1f, 1f, sunTint);
                }
                else if (isNight && _moonTexture != null)
                {
                    float night = Mathf.Clamp01((float)(_world.Time / WorldLighting.NightLength));
                    float moonX = Mathf.Lerp(view.Left, view.Right, Mathf.Lerp(0.15f, 0.85f, night));
                    float moonY = view.Position.y + halfHeight * Mathf.Lerp(0.10f, 0.72f, Mathf.Sin(night * Mathf.PI));
                    // 8 moon phases stacked vertically in vanilla Moon_*.png
                    int phase = (_worldSeed & 0x7fffffff) % 8;
                    float v1 = 1f - phase * 0.125f;
                    float v0 = v1 - 0.125f;
                    Color32 tint = WorldLighting.IsBloodMoonActive
                        ? new Color32(255, 58, 66, 255)
                        : new Color32(236, 242, 255, 255);
                    _moon.AddQuad(moonX - 1.8f, moonY - 1.8f, 3.6f, 3.6f, 3.8f, 0f, v0, 1f, v1, tint);
                }
            }
            _sky.Commit();
            _sun.Commit();
            _moon.Commit();
        }

        private void LoadStarTextures(GameContentCatalog catalog)
        {
            for (int i = 0; i < StarTextureCount; i++)
            {
                Texture2D tex = catalog?.GetPlayerTexture($"Star_{i}");
#if UNITY_EDITOR
                if (tex == null)
                    tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Sprites/Standalone/Star_{i}.png");
#endif
                if (_starLayers[i] != null)
                    _starLayers[i].Material.mainTexture = tex;
            }
        }

        private void InitStars()
        {
            var rng = new System.Random(_worldSeed ^ 0x3A917E5B);
            for (int i = 0; i < StarCount; i++)
            {
                _stars[i] = new StarPoint
                {
                    TextureIndex = rng.Next(StarTextureCount),
                    U = (float)rng.NextDouble(),
                    V = 0.08f + (float)rng.NextDouble() * 0.88f,
                    Scale = 0.22f + (float)rng.NextDouble() * 0.30f,
                    TwinklePhase = (float)rng.NextDouble() * Mathf.PI * 2f,
                    TwinkleSpeed = 1.2f + (float)rng.NextDouble() * 2.4f,
                    Brightness = 0.55f + (float)rng.NextDouble() * 0.45f
                };
            }
        }

        private float EvaluateStarVisibility()
        {
            float mushroomMix = (_surface.From.biome == WorldBiome.Mushroom ? (1f - _surface.Mix) : 0f) +
                                (_surface.To.biome == WorldBiome.Mushroom ? _surface.Mix : 0f);
            float baseVis;
            if (!_world.DayTime)
            {
                float night = Mathf.Clamp01((float)(_world.Time / WorldLighting.NightLength));
                // Smooth fade in after dusk (first 8%) and fade out before dawn (last 8%)
                float fadeIn = Mathf.Clamp01(night / 0.08f);
                float fadeOut = Mathf.Clamp01((1f - night) / 0.08f);
                baseVis = Mathf.Min(fadeIn, fadeOut);
            }
            else
            {
                // Subtle dusk/dawn stars at the very edges of daytime
                float day = Mathf.Clamp01((float)(_world.Time / WorldLighting.DayLength));
                float dawn = Mathf.Clamp01(1f - day / 0.04f) * 0.45f;
                float dusk = Mathf.Clamp01((day - 0.96f) / 0.04f) * 0.45f;
                baseVis = Mathf.Max(dawn, dusk);
            }

            baseVis = Mathf.Max(baseVis, mushroomMix * 0.65f);
            float rain = _events != null ? _events.RainStrength : 0f;
            return baseVis * (1f - rain * 0.85f);
        }

        private void DrawStars(View view)
        {
            float bottom = Mathf.Max(view.Bottom, view.Surface - DepthFeather);
            float visibility = view.Top > bottom ? EvaluateStarVisibility() : 0f;
            if (visibility < 0.01f)
            {
                for (int i = 0; i < StarTextureCount; i++) _starLayers[i]?.Hide();
                return;
            }

            for (int i = 0; i < StarTextureCount; i++) _starLayers[i]?.Clear();

            float viewW = view.Right - view.Left;
            float skyBottom = Mathf.Max(bottom, view.Surface + 1f);
            float skyH = Mathf.Max(8f, view.Top - skyBottom);
            float now = Time.unscaledTime;
            bool bloodMoon = WorldLighting.IsBloodMoonActive && !_world.DayTime;
            float camShift = view.Position.x * 0.0022f;

            for (int i = 0; i < StarCount; i++)
            {
                ref readonly StarPoint s = ref _stars[i];
                LayerMesh layer = _starLayers[s.TextureIndex];
                if (layer == null || layer.Material.mainTexture == null) continue;

                float twinkle = 0.65f + 0.35f * Mathf.Sin(now * s.TwinkleSpeed + s.TwinklePhase);
                float alpha = Mathf.Clamp01(visibility * s.Brightness * twinkle);
                if (alpha < 0.02f) continue;

                float uWrapped = Mathf.Repeat(s.U - camShift, 1f);
                float x = view.Left + uWrapped * viewW;
                float y = skyBottom + s.V * skyH;
                Texture tex = layer.Material.mainTexture;
                float w = (tex.width / 16f) * s.Scale * (0.85f + 0.25f * twinkle);
                float h = (tex.height / 16f) * s.Scale * (0.85f + 0.25f * twinkle);

                Color col = bloodMoon
                    ? new Color(1.0f, 0.68f, 0.70f, alpha)
                    : new Color(0.95f, 0.97f, 1.0f, alpha);
                layer.AddQuad(x - w * 0.5f, y - h * 0.5f, w, h, 3.9f, 0f, 0f, 1f, 1f, col);
            }

            for (int i = 0; i < StarTextureCount; i++) _starLayers[i]?.Commit();
        }

        private void LoadAuroraTextures(GameContentCatalog catalog)
        {
            _auroraNoiseTexture = catalog?.GetPlayerTexture("Extra_286");
            _auroraShapeTexture = catalog?.GetPlayerTexture("Extra_287");
#if UNITY_EDITOR
            if (_auroraNoiseTexture == null)
                _auroraNoiseTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Sprites/Standalone/Extra_286.png");
            if (_auroraShapeTexture == null)
                _auroraShapeTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Sprites/Standalone/Extra_287.png");
#endif
            if (_aurora != null)
            {
                _aurora.Material.mainTexture = _auroraShapeTexture;
                _aurora.Material.SetTexture(AuroraNoiseTexId, _auroraNoiseTexture);
            }
        }

        private void DrawAurora(View view)
        {
            if (_aurora == null) return;
            float bottom = Mathf.Max(view.Bottom, view.Surface - DepthFeather);
            if (view.Top <= bottom || _auroraNoiseTexture == null || _auroraShapeTexture == null || _world.DayTime)
            {
                _aurora.Hide();
                return;
            }

            float snowMix = (_surface.From.biome == WorldBiome.Snow ? (1f - _surface.Mix) : 0f) +
                            (_surface.To.biome == WorldBiome.Snow ? _surface.Mix : 0f);
            if (snowMix < 0.01f)
            {
                _aurora.Hide();
                return;
            }

            float night = Mathf.Clamp01((float)(_world.Time / WorldLighting.NightLength));
            float nightFade = Mathf.Min(Mathf.Clamp01(night / 0.12f), Mathf.Clamp01((1f - night) / 0.12f));
            float rain = _events != null ? _events.RainStrength : 0f;
            bool bloodMoon = WorldLighting.IsBloodMoonActive && !_world.DayTime;
            float intensity = snowMix * nightFade * (1f - rain * 0.7f) * (bloodMoon ? 0.35f : 0.85f);
            if (intensity < 0.01f)
            {
                _aurora.Hide();
                return;
            }

            float viewW = view.Right - view.Left;
            float skyBottom = Mathf.Max(bottom, view.Surface + 2f);
            float skyH = Mathf.Max(8f, view.Top - skyBottom);
            float scroll = view.Position.x * 0.0045f;
            float phase = (_worldSeed & 255) * 0.1f;

            _aurora.Material.SetVector(AuroraParamsId, new Vector4(Time.unscaledTime, scroll, intensity, phase));
            _aurora.Clear();

            Color ribbonTint = bloodMoon
                ? new Color(1.0f, 0.45f, 0.52f, 1f)
                : new Color(0.95f, 1.0f, 0.98f, 1f);

            // Primary upper aurora curtain + softer secondary ribbon
            float y1 = skyBottom + skyH * 0.50f;
            float h1 = skyH * 0.42f;
            _aurora.AddQuad(view.Left, y1, viewW, h1, 3.85f, 0f, 0f, 1f, 1f, ribbonTint);

            Color secondaryTint = ribbonTint;
            secondaryTint.a = 0.50f;
            float y2 = skyBottom + skyH * 0.38f;
            float h2 = skyH * 0.34f;
            _aurora.AddQuad(view.Left, y2, viewW, h2, 3.86f, 0.38f, 0f, 1.38f, 1f, secondaryTint);

            _aurora.Commit();
        }

        private void LoadCloudTextures(GameContentCatalog catalog)
        {
            _clearCloudTextures.Clear();
            _rainCloudTextures.Clear();
            _rareCloudTextures.Clear();
            if (catalog == null) return;

            for (int id = 0; id <= 40; id++)
            {
                Texture2D tex = catalog.GetPlayerTexture($"Cloud_{id}");
                if (tex == null) continue;
                if (id <= 21) _clearCloudTextures.Add(tex);
                else if (id <= 36) _rainCloudTextures.Add(tex);
                else _rareCloudTextures.Add(tex);
            }
        }

        private Texture2D PickCloudTexture(float rainStrength, out bool isRain)
        {
            isRain = false;
            if (_cloudRng == null) _cloudRng = new System.Random(23);

            bool wantRain = _rainCloudTextures.Count > 0 && (_cloudRng.NextDouble() < rainStrength * 0.85f);
            if (wantRain)
            {
                isRain = true;
                return _rainCloudTextures[_cloudRng.Next(_rainCloudTextures.Count)];
            }
            if (_rareCloudTextures.Count > 0 && _cloudRng.Next(120) == 0)
                return _rareCloudTextures[_cloudRng.Next(_rareCloudTextures.Count)];
            if (_clearCloudTextures.Count > 0)
                return _clearCloudTextures[_cloudRng.Next(_clearCloudTextures.Count)];
            if (_rainCloudTextures.Count > 0)
            {
                isRain = true;
                return _rainCloudTextures[_cloudRng.Next(_rainCloudTextures.Count)];
            }
            return null;
        }

        private void InitClouds(View view)
        {
            _lastCloudCamX = view.Position.x;
            float span = Mathf.Max(40f, (view.Right - view.Left) + 24f);
            float rain = _events != null ? _events.RainStrength : 0f;
            for (int i = 0; i < MaxClouds; i++)
            {
                CloudSprite cloud = _clouds[i];
                if (cloud == null) continue;
                RespawnCloud(cloud, rain, initialScatter: true, span: span, index: i);
            }
        }

        private void RespawnCloud(CloudSprite cloud, float rainStrength, bool initialScatter, float span, int index, float spawnSide = -1f)
        {
            Texture2D tex = PickCloudTexture(rainStrength, out bool isRain);
            cloud.Texture = tex;
            cloud.IsRainCloud = isRain;
            cloud.Active = tex != null;
            if (!cloud.Active)
            {
                cloud.Mesh.Hide();
                return;
            }
            cloud.Mesh.Material.mainTexture = tex;
            cloud.Scale = 0.65f + (float)_cloudRng.NextDouble() * 0.70f;
            cloud.Parallax = 0.04f + (cloud.Scale - 0.65f) * 0.14f;
            cloud.SpeedScale = 0.55f + (float)_cloudRng.NextDouble() * 0.75f;
            cloud.HeightFrac = 0.14f + (float)_cloudRng.NextDouble() * 0.76f;
            cloud.FlipX = _cloudRng.Next(2) == 0;

            float halfSpan = span * 0.5f;
            float halfCloudW = (tex.width / 16f) * cloud.Scale * 0.5f;
            if (initialScatter)
                cloud.ScreenX = -halfSpan + ((index + (float)_cloudRng.NextDouble()) / MaxClouds) * span;
            else
                cloud.ScreenX = spawnSide < 0f ? (-halfSpan - halfCloudW) : (halfSpan + halfCloudW);
        }

        private void DrawClouds(View view, Color skyLight, float dt)
        {
            float deltaCamX = view.Position.x - _lastCloudCamX;
            _lastCloudCamX = view.Position.x;

            float bottom = Mathf.Max(view.Bottom, view.Surface - DepthFeather);
            bool visible = view.Top > bottom && (_clearCloudTextures.Count > 0 || _rainCloudTextures.Count > 0);
            if (!visible)
            {
                for (int i = 0; i < MaxClouds; i++) _clouds[i]?.Mesh?.Hide();
                return;
            }

            float rainStrength = _events != null ? _events.RainStrength : 0f;
            float wind = _events != null ? _events.WindSpeed : 0.25f;
            int activeLimit = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(8f, MaxClouds, rainStrength)), 6, MaxClouds);
            float viewWidth = view.Right - view.Left;
            float span = Mathf.Max(40f, viewWidth + 24f);
            float halfSpan = span * 0.5f;
            float skyBottom = Mathf.Max(bottom, view.Surface + 2f);
            float skyBandHeight = Mathf.Max(8f, view.Top - skyBottom);
            bool bloodMoon = WorldLighting.IsBloodMoonActive && !_world.DayTime;

            for (int i = 0; i < MaxClouds; i++)
            {
                CloudSprite cloud = _clouds[i];
                if (cloud == null) continue;
                if (i >= activeLimit || !cloud.Active || cloud.Texture == null)
                {
                    cloud.Mesh.Hide();
                    continue;
                }

                float worldW = (cloud.Texture.width / 16f) * cloud.Scale;
                float worldH = (cloud.Texture.height / 16f) * cloud.Scale;
                float edgeLimit = halfSpan + worldW * 0.5f + 1f;
                cloud.ScreenX += wind * 1.8f * cloud.SpeedScale * dt - deltaCamX * cloud.Parallax;
                if (cloud.ScreenX > edgeLimit)
                {
                    RespawnCloud(cloud, rainStrength, initialScatter: false, span: span, index: i, spawnSide: -1f);
                    if (!cloud.Active || cloud.Texture == null) continue;
                    worldW = (cloud.Texture.width / 16f) * cloud.Scale;
                    worldH = (cloud.Texture.height / 16f) * cloud.Scale;
                }
                else if (cloud.ScreenX < -edgeLimit)
                {
                    RespawnCloud(cloud, rainStrength, initialScatter: false, span: span, index: i, spawnSide: 1f);
                    if (!cloud.Active || cloud.Texture == null) continue;
                    worldW = (cloud.Texture.width / 16f) * cloud.Scale;
                    worldH = (cloud.Texture.height / 16f) * cloud.Scale;
                }

                float cx = view.Position.x + cloud.ScreenX;
                float cy = skyBottom + skyBandHeight * cloud.HeightFrac;
                if (cx + worldW * 0.5f < view.Left || cx - worldW * 0.5f > view.Right || cy + worldH * 0.5f < bottom || cy - worldH * 0.5f > view.Top)
                {
                    cloud.Mesh.Hide();
                    continue;
                }

                Color tint = skyLight;
                if (bloodMoon) tint = Color.Lerp(tint, new Color(0.68f, 0.22f, 0.24f), 0.55f);
                if (rainStrength > 0.01f) tint = Color.Lerp(tint, tint * new Color(0.66f, 0.70f, 0.76f), rainStrength * 0.65f);
                tint.a = cloud.IsRainCloud ? Mathf.Lerp(0.75f, 0.92f, rainStrength) : 0.88f;

                float u0 = cloud.FlipX ? 1f : 0f;
                float u1 = cloud.FlipX ? 0f : 1f;
                cloud.Mesh.Clear();
                cloud.Mesh.AddQuad(cx - worldW * 0.5f, cy - worldH * 0.5f, worldW, worldH, 3.7f, u0, 0f, u1, 1f, tint);
                cloud.Mesh.Commit();
            }
        }

        private void DrawSurface(View view, Color tint)
        {
            float bottom = Mathf.Max(view.Bottom, view.Surface - DepthFeather);
            bool visible = view.Top > bottom;
            if (visible) UpdateHorizon(view, false);
            tint.a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(21f, 81f, view.Position.y - _groundY));
            float horizonY = view.Position.y + Mathf.Clamp((_groundY - view.Position.y) * 0.18f, -9f, 5f);
            for (int i = 0; i < SurfaceOffset.Length; i++)
            {
                LayerMesh mesh = _layers[i];
                if (!visible || tint.a < 0.004f)
                {
                    mesh.Hide();
                    continue;
                }
                Texture2D from = GetTexture(_surface.From, (Layer)i);
                Texture2D to = GetTexture(_surface.To, (Layer)i);
                float x = view.Position.x * (1f - SurfaceScroll[i]);
                float y = horizonY + SurfaceOffset[i];
                Vector4 fromLayout = SurfaceLayout(from, _surface.From.biome, x, y, out Color fromBase);
                Vector4 toLayout = SurfaceLayout(to, _surface.To.biome, x, y, out Color toBase);
                Prepare(mesh, from, to, fromLayout, toLayout, _surface.Mix, fromBase, toBase);
                AddGradient(mesh, view, bottom, view.Top, 3.5f - i * 0.2f, tint, tint);
                mesh.Commit();
            }
        }

        private void UpdateHorizon(View view, bool snap)
        {
            int column = Mathf.FloorToInt(view.Position.x / 6f);
            if (_groundSampleColumn != column)
            {
                _groundSampleColumn = column;
                int center = Mathf.Clamp((int)view.Position.x, 0, _world.Width - 1);
                int minY = Mathf.Max(1, (int)-view.Surface - Mathf.Min(156, _world.Height / 4));
                int maxY = Mathf.Min(_world.Height - 3, (int)-view.Surface + 20);
                _groundTarget = view.Surface;
                for (int y = minY; y <= maxY; y++)
                {
                    if (!TileRules.IsSolid(_world, center, y) || !TileRules.IsSolid(_world, center, y + 1) ||
                        !TileRules.IsSolid(_world, center, y + 2)) continue;
                    _groundTarget = -y;
                    break;
                }
            }

            _groundY = snap ? _groundTarget
                : Mathf.Lerp(_groundY, _groundTarget, 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime));
        }

        private void DrawDepthBand(Layer slot, Transition transition, View view, float lowerEdge, float upperEdge,
            float scroll, Color tint)
        {
            LayerMesh mesh = _layers[(int)slot];
            float bottom = Mathf.Max(view.Bottom, lowerEdge);
            float top = Mathf.Min(view.Top, upperEdge + DepthFeather);
            if (top <= bottom)
            {
                mesh.Hide();
                return;
            }

            Texture2D from = GetTexture(transition.From, slot);
            Texture2D to = GetTexture(transition.To, slot);
            float x = view.Position.x * scroll;
            Vector4 fromLayout = DepthLayout(from, view, x, out bool repeatFrom);
            Vector4 toLayout = DepthLayout(to, view, x, out bool repeatTo);
            bool deep = slot != Layer.Underground;
            Prepare(mesh, from, to, fromLayout, toLayout, transition.Mix,
                BiomeBackdropArt.DepthBase(transition.From.biome, deep),
                BiomeBackdropArt.DepthBase(transition.To.biome, deep),
                repeatFrom, repeatTo, fillBehind: true);
            float fadeStart = upperEdge - DepthFeather;
            float middle = Mathf.Clamp(fadeStart, bottom, top);
            AddGradient(mesh, view, bottom, middle, 2f, tint, tint);
            Color low = tint;
            Color high = tint;
            low.a *= 1f - Mathf.InverseLerp(fadeStart, upperEdge + DepthFeather, middle);
            high.a *= 1f - Mathf.InverseLerp(fadeStart, upperEdge + DepthFeather, top);
            AddGradient(mesh, view, middle, top, 2f, low, high);
            mesh.Commit();
        }

        private void DrawHellPillars(View view)
        {
            const Layer slot = Layer.HellPillars;
            LayerMesh mesh = _layers[(int)slot];
            float top = Mathf.Min(view.Top, view.Underworld - DepthFeather);
            float fade = Mathf.InverseLerp(view.Underworld, view.Underworld - 21f, view.Position.y);
            if (top <= view.Bottom || fade <= 0f)
            {
                mesh.Hide();
                return;
            }

            Texture2D texture = GetTexture(_hell.To, slot);
            if (texture == GetTexture(_hell.To, Layer.Underworld))
            {
                mesh.Hide();
                return;
            }

            Vector4 layout = SurfaceLayout(texture, WorldBiome.Underworld,
                view.Position.x * 0.90f, view.Position.y - 3.25f, out Color fill);
            Prepare(mesh, texture, texture, layout, layout, 0f, fill, fill);
            float artTop = Mathf.Min(top, layout.y + 1f / layout.w);
            float blendStart = Mathf.Max(view.Bottom, artTop - 3f);
            Color tint = new Color(0.82f, 0.76f, 0.80f, 0.55f * fade);
            AddGradient(mesh, view, view.Bottom, blendStart, 1.8f, tint, tint);
            AddGradient(mesh, view, blendStart, artTop, 1.8f, tint, WithAlpha(tint, 0f));
            mesh.Commit();
        }

        private void DrawEdge(Layer slot, View view, float edge, float scroll)
        {
            LayerMesh mesh = _layers[(int)slot];
            Texture2D from = GetTexture(_cave.From, slot);
            Texture2D to = GetTexture(_cave.To, slot);
            float halfHeight = Mathf.Max(from != null ? from.height : 0, to != null ? to.height : 0) / 32f;
            float bottom = Mathf.Max(view.Bottom, edge - halfHeight);
            float top = Mathf.Min(view.Top, edge + halfHeight);
            if (top <= bottom)
            {
                mesh.Hide();
                return;
            }

            float x = view.Position.x * scroll;
            Prepare(mesh, from, to, Layout(from, x, edge, 0.5f), Layout(to, x, edge, 0.5f),
                _cave.Mix, Color.clear, Color.clear);
            float middle = Mathf.Clamp(edge, bottom, top);
            Color EdgeAt(float y) => WithAlpha(Color.white, 0.7f * (1f - Mathf.Abs(y - edge) / halfHeight));
            AddGradient(mesh, view, bottom, middle, 1.9f, EdgeAt(bottom), EdgeAt(middle));
            AddGradient(mesh, view, middle, top, 1.9f, EdgeAt(middle), EdgeAt(top));
            mesh.Commit();
        }

        private Vector4 SurfaceLayout(Texture2D texture, WorldBiome biome, float x, float y, out Color baseColor)
        {
            baseColor = Color.clear;
            if (texture == null) return Layout(null, x, y);

            float height = texture.height / 16f;
            float width = texture.width / 16f;
            Vector2 rows = new Vector2(0f, 1f);
            if (_catalog != null && _catalog.TryGetBackdropLayout(texture, out var info))
            {
                rows = info.visibleRows;
                baseColor = info.baseColor;
            }
            else if (_generatedTextures.Contains(texture))
            {
                baseColor = BiomeBackdropArt.DepthBase(biome, true);
            }

            // Transparent margins do not affect vertical framing. Scale both axes together.
            float contentSpan = Mathf.Max(0.01f, rows.y - rows.x);
            float scale = Mathf.Min(1f, 22f / (height * contentSpan));
            float anchor = Mathf.Lerp(rows.x, rows.y, 0.60f);
            return new Vector4(x, y - anchor * height * scale, 1f / (width * scale), 1f / (height * scale));
        }

        private static Vector4 Layout(Texture2D texture, float x, float y, float verticalAnchor = 0f)
        {
            float width = texture != null ? texture.width / 16f : 1f;
            float height = texture != null ? texture.height / 16f : 1f;
            return new Vector4(x, y - verticalAnchor * height, 1f / width, 1f / height);
        }

        private Vector4 DepthLayout(Texture2D texture, View view, float x, out bool repeat)
        {
            // A strip with a transparent vertical margin is laid out once above its solid fill.
            if (_catalog != null && _catalog.TryGetBackdropLayout(texture, out var info) &&
                (info.visibleRows.x > 0.005f || info.visibleRows.y < 0.995f))
            {
                repeat = false;
                float anchor = (info.visibleRows.x + info.visibleRows.y) * 0.5f;
                return Layout(texture, x, view.Position.y, anchor);
            }

            repeat = true;
            return Layout(texture, x, view.Position.y * 0.42f);
        }

        private static void Prepare(LayerMesh mesh, Texture2D from, Texture2D to, Vector4 fromLayout, Vector4 toLayout,
            float mix, Color fromBase, Color toBase, bool repeatFrom = false, bool repeatTo = false, bool fillBehind = false)
        {
            mesh.Clear();
            mesh.SetTextures(from ?? Texture2D.whiteTexture, to ?? Texture2D.whiteTexture);
            var material = mesh.Material;
            material.SetVector(CurrentLayoutId, fromLayout);
            material.SetVector(NextLayoutId, toLayout);
            material.SetVector(PresenceId, new Vector4(from != null ? 1f : 0f, to != null ? 1f : 0f, 0f, 0f));
            bool sameAppearance = from == to && fromLayout == toLayout && fromBase == toBase && repeatFrom == repeatTo;
            material.SetFloat(MixId, sameAppearance ? 0f : mix);
            material.SetVector(SamplingId, new Vector4(repeatFrom ? 1f : 0f, repeatTo ? 1f : 0f, fillBehind ? 1f : 0f, 0f));
            material.SetColor(CurrentBaseId, fromBase);
            material.SetColor(NextBaseId, toBase);
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = Mathf.Clamp01(alpha);
            return color;
        }

        private static void AddGradient(LayerMesh mesh, View view, float bottom, float top, float z, Color32 low, Color32 high)
        {
            if (top <= bottom) return;
            mesh.AddGradientQuad(view.Left, bottom, view.Right - view.Left, top - bottom,
                z, 0f, 0f, 1f, 1f, low, high);
        }
    }
}
