using UnityEngine;

namespace TerrariaMod.World
{
    /// <summary>Paints the built-in, seamless pixel backdrops. The renderer owns the resulting textures.</summary>
    internal static class BiomeBackdropArt
    {
        private const int SurfaceWidth = 512;
        private const int SurfaceHeight = 144;
        private const int CaveSize = 128;

        private readonly struct Palette
        {
            public readonly Color32 Light, Middle, Dark, Accent, Earth;

            public Palette(uint light, uint middle, uint dark, uint accent, uint earth)
            {
                Light = Rgb(light);
                Middle = Rgb(middle);
                Dark = Rgb(dark);
                Accent = Rgb(accent);
                Earth = Rgb(earth);
            }
        }

        private static Palette Colors(WorldBiome biome) => biome switch
        {
            WorldBiome.Snow => new Palette(0xc2dde8, 0x719aaa, 0x314e68, 0xe3f3ee, 0x3e6478),
            WorldBiome.Desert => new Palette(0xe4b584, 0xb87952, 0x794139, 0xf3cc8d, 0x83503b),
            WorldBiome.Jungle => new Palette(0xa3bb85, 0x598765, 0x284f4a, 0xbacc72, 0x38514a),
            WorldBiome.Corrupt => new Palette(0xa296bc, 0x74668d, 0x3a2f51, 0xc48cd6, 0x453651),
            WorldBiome.Crimson => new Palette(0xc98d9c, 0x9d5768, 0x532c42, 0xec9a87, 0x663441),
            WorldBiome.Hallow => new Palette(0xc4bfdf, 0x8e8cba, 0x535c89, 0xb7f4dc, 0x5d5173),
            WorldBiome.Mushroom => new Palette(0x8da4cc, 0x5371a6, 0x2b365c, 0x72cadd, 0x302951),
            WorldBiome.Ocean => new Palette(0xa7cece, 0x548d9c, 0x2a556a, 0xb5ede3, 0x385766),
            WorldBiome.Underworld => new Palette(0xec9a69, 0xae5043, 0x40273b, 0xffc67d, 0x492b36),
            _ => new Palette(0xa9c1a9, 0x6d9273, 0x344f4b, 0xc3d38f, 0x42493c)
        };

        private static Color32 Rgb(uint hex) =>
            new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);

        private static Color32 Mix(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, t);

        internal static Color32 DepthBase(WorldBiome biome, bool deep)
        {
            var palette = Colors(biome);
            return Mix(palette.Earth, palette.Dark, deep ? 0.65f : 0.16f);
        }

        internal static Texture2D CreateSurface(WorldBiome biome, int layer, int seed)
        {
            var palette = Colors(biome);
            var canvas = new Canvas(SurfaceWidth, SurfaceHeight);
            var horizon = new int[SurfaceWidth];
            Color32 shadow = Mix(palette.Light, palette.Dark, 0.36f + 0.20f * layer);
            Color32 edge = Mix(shadow, palette.Accent, layer == 0 ? 0.29f : 0.18f);
            float phase = (seed & 1023) / 1024f;
            bool waves = biome == WorldBiome.Ocean && layer >= 2;

            for (int x = 0; x < SurfaceWidth; x++)
            {
                float u = x / (float)SurfaceWidth + phase;
                float low = Wave(u, 2) + 0.34f * Wave(u + 0.11f, 5);
                float ridge = 1f - Mathf.Abs(Wave(u + 0.18f, 3));
                float fine = Wave(u + 0.28f, 11);
                float shape = biome switch
                {
                    WorldBiome.Snow => 20f + 60f * ridge + 8f * low + 4f * fine,
                    WorldBiome.Desert when layer == 0 => 32f + 35f * Mathf.Floor((low + 1.4f) * 2f) / 5f,
                    WorldBiome.Desert => 28f + 19f * low + 7f * Wave(u, 3),
                    WorldBiome.Jungle => 34f + 28f * ridge + 19f * low + 4f * fine,
                    WorldBiome.Corrupt => 24f + 51f * ridge * ridge + 13f * fine + 8f * low,
                    WorldBiome.Crimson => 25f + 29f * low + 26f * Mathf.Abs(Wave(u, 6)),
                    WorldBiome.Hallow => 26f + 42f * ridge * ridge + 7f * low,
                    WorldBiome.Mushroom => 24f + 20f * low + 8f * ridge,
                    WorldBiome.Ocean when waves => 37f + 2f * Wave(u, 7) + 1.5f * fine,
                    WorldBiome.Ocean => 15f + 52f * Mathf.Max(0f, low),
                    WorldBiome.Underworld => 28f + 34f * ridge * ridge + 18f * fine,
                    _ => 32f + 22f * low + 9f * Wave(u, 3)
                };
                int top = Mathf.Clamp((int)shape - layer * 2, 8, SurfaceHeight - 30);
                horizon[x] = top;
                Color32 body = Mix(shadow, palette.Dark, (layer == 3 ? 0.55f : 0.20f) + 0.05f * fine);
                canvas.Column(x, 0, top, body);
                int edgeDepth = biome == WorldBiome.Snow ? 5 + (int)(5 * ridge) : 2;
                canvas.Column(x, top - edgeDepth, top, edge);
                int shelf = top - 6 - (int)(4 * Wave(u, 4));
                if (shelf > 2 && (x + layer * 3) % 17 > 2)
                    canvas.Pixel(x, shelf, Mix(body, edge, 0.4f));
            }

            var rng = new System.Random(seed);
            if (waves)
            {
                for (int i = 0; i < 66; i++)
                {
                    int x = rng.Next(SurfaceWidth);
                    int y = rng.Next(6, 30);
                    canvas.Line(x, y, rng.Next(4, 22), Mix(shadow, palette.Accent, i % 9 == 0 ? 0.57f : 0.22f));
                }
            }
            else if (layer > 0)
            {
                int step = layer == 1 ? 34 : 26;
                for (int x = 0; x < SurfaceWidth; x += step)
                {
                    int sx = x + rng.Next(step);
                    int y = horizon[sx % SurfaceWidth] - 3;
                    int h = rng.Next(12, 24) + layer * 4;
                    PaintLandmark(canvas, biome, sx, y, h, shadow, edge);
                }
            }

            return canvas.ToTexture($"{biome} Horizon {layer}");
        }

        private static void PaintLandmark(Canvas c, WorldBiome biome, int x, int y, int h, Color32 shade, Color32 lit)
        {
            switch (biome)
            {
                case WorldBiome.Snow:
                    for (int i = 0; i < 3; i++)
                    {
                        int baseY = y + i * h / 5;
                        c.Peak(x, baseY, h - i * h / 6, h / 4, shade);
                        c.Peak(x + 1, baseY + 3, h - i * h / 6 - 2, h / 6, lit);
                    }
                    break;
                case WorldBiome.Desert:
                    c.Rect(x - 2, y, 5, h * 3 / 4, shade);
                    c.Rect(x + 5, y + h / 4, 3, h / 3, shade);
                    c.Rect(x, y + h / 4, 8, 3, shade);
                    c.Rect(x - 7, y + h / 3, 3, h / 4, shade);
                    c.Line(x - 6, y + h / 3, 6, shade);
                    break;
                case WorldBiome.Jungle:
                    c.Rect(x - 2, y, 5, h - 3, shade);
                    c.Oval(x - 8, y + h - 4, h / 2, h / 5, shade);
                    c.Oval(x + 8, y + h - 2, h / 2, h / 5, lit);
                    c.Oval(x, y + h + 2, h / 2, h / 5, shade);
                    break;
                case WorldBiome.Corrupt:
                case WorldBiome.Underworld:
                    c.Peak(x, y, h, h / 4, shade, h / 5);
                    c.Peak(x - 5, y + 2, h * 2 / 3, h / 6, lit, -h / 5);
                    break;
                case WorldBiome.Crimson:
                    c.Oval(x + 2, y + h / 3, h / 5, h / 2, shade);
                    c.Oval(x + 9, y + h * 2 / 3, h / 5, h / 4, lit);
                    c.Oval(x - 6, y + h / 3, h / 6, h / 3, shade);
                    break;
                case WorldBiome.Hallow:
                    c.Peak(x, y, h, h / 5, lit, h / 8);
                    c.Peak(x + 2, y, h - 4, h / 9, shade, h / 8);
                    c.Peak(x + 8, y, h / 2, h / 7, lit, 4);
                    break;
                case WorldBiome.Mushroom:
                    c.Rect(x - 2, y, 5, h * 2 / 3, shade);
                    c.Oval(x, y + h * 2 / 3, h / 2, h / 5, shade);
                    c.Oval(x - 3, y + h * 2 / 3 + 3, h / 3, h / 8, lit);
                    break;
                case WorldBiome.Ocean:
                    c.Peak(x, y, h / 4, h / 2, shade);
                    break;
                default:
                    c.Rect(x - 1, y, 3, h * 2 / 3, shade);
                    c.Oval(x + 4, y + h / 2, h / 4, h / 3, shade);
                    c.Oval(x - 4, y + h * 2 / 3, h / 4, h / 4, lit);
                    c.Oval(x, y + h * 2 / 3, h / 4, h / 3, shade);
                    break;
            }
        }

        internal static Texture2D CreateCave(WorldBiome biome, bool deep, int seed)
        {
            var palette = Colors(biome);
            var canvas = new Canvas(CaveSize, CaveSize);
            float phase = (seed & 255) / 256f;
            Color32 earth = DepthBase(biome, deep);
            Color32 ledge = Mix(earth, palette.Middle, 0.56f);
            Color32 glint = Mix(earth, palette.Accent, 0.43f);
            for (int y = 0; y < CaveSize; y++)
            {
                float v = y / (float)CaveSize;
                for (int x = 0; x < CaveSize; x++)
                {
                    float u = x / (float)CaveSize + phase;
                    float bend = 0.13f * Wave(u, 2) + 0.03f * Wave(u, 7);
                    float seam = biome switch
                    {
                        WorldBiome.Snow => Wave(u + bend + 0.23f * Wave(v, 2), 5),
                        WorldBiome.Desert => Wave(v + bend * 0.30f, 8),
                        WorldBiome.Jungle => Wave(u + 0.07f * Wave(v + u, 3), 5),
                        WorldBiome.Corrupt => Wave(u + v + bend, 4),
                        WorldBiome.Crimson => Wave(v + 0.16f * Wave(u + v, 3), 4),
                        WorldBiome.Hallow => Wave(u + 2f * v + bend, 6),
                        WorldBiome.Mushroom => Wave(v + 0.21f * Wave(u, 2), 3),
                        WorldBiome.Underworld => Wave(u + 0.08f * Wave(v + u, 2), 4),
                        _ => Wave(v + bend, deep ? 4 : 6)
                    };
                    float mottling = Wave(u + v, 6) * Wave(v - u, 9);
                    float shade = 0.24f + 0.11f * Mathf.Floor(3f * mottling);
                    if (seam > 0.74f) shade += seam > 0.94f ? 0.35f : 0.18f;
                    Color32 pixel = Mix(earth, ledge, shade);
                    if (biome == WorldBiome.Underworld && seam > 0.95f)
                        pixel = Mix(pixel, glint, 0.42f);
                    canvas.Pixel(x, y, pixel);
                }
            }

            var rng = new System.Random(seed);
            for (int i = 0; i < 100; i++)
            {
                int x = rng.Next(CaveSize);
                int y = rng.Next(CaveSize);
                canvas.Line(x, y, rng.Next(2, 6), i % 23 == 0 ? glint : Mix(earth, ledge, 0.22f));
            }
            return canvas.ToTexture(deep ? $"{biome} Cavern" : $"{biome} Underground");
        }

        private static float Wave(float x, int frequency) => Mathf.Sin(x * frequency * (2f * Mathf.PI));

        private sealed class Canvas
        {
            private readonly int _width;
            private readonly int _height;
            private readonly Color32[] _pixels;

            public Canvas(int width, int height)
            {
                _width = width;
                _height = height;
                _pixels = new Color32[width * height];
            }

            public void Pixel(int x, int y, Color32 color)
            {
                if ((uint)y >= (uint)_height) return;
                int wrappedX = x % _width;
                if (wrappedX < 0) wrappedX += _width;
                _pixels[y * _width + wrappedX] = color;
            }

            public void Column(int x, int bottom, int top, Color32 color)
            {
                for (int y = Mathf.Max(0, bottom); y < Mathf.Min(_height, top); y++)
                    Pixel(x, y, color);
            }

            public void Line(int x, int y, int width, Color32 color)
            {
                for (int i = 0; i < width; i++)
                    Pixel(x + i, y, color);
            }

            public void Rect(int x, int y, int width, int height, Color32 color)
            {
                for (int i = 0; i < height; i++)
                    Line(x, y + i, width, color);
            }

            public void Peak(int x, int y, int height, int halfWidth, Color32 color, int lean = 0)
            {
                for (int i = 0; i < height; i++)
                {
                    int center = x + lean * i / height;
                    int radius = halfWidth * (height - i) / height;
                    Line(center - radius, y + i, radius * 2 + 1, color);
                }
            }

            public void Oval(int x, int y, int rx, int ry, Color32 color)
            {
                for (int j = -ry; j <= ry; j++)
                {
                    float v = j / (float)ry;
                    int halfWidth = (int)(rx * Mathf.Sqrt(1f - v * v));
                    Line(x - halfWidth, y + j, halfWidth * 2 + 1, color);
                }
            }

            public Texture2D ToTexture(string name)
            {
                var texture = new Texture2D(_width, _height, TextureFormat.RGBA32, false)
                {
                    name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat
                };
                texture.SetPixels32(_pixels);
                texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                return texture;
            }
        }
    }
}
