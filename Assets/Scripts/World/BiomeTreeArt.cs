using System;
using System.Collections.Generic;
using TerrariaMod.Data;
using TerrariaMod.ID;
using UnityEngine;

namespace TerrariaMod.World
{
    internal sealed class BiomeTreeArt : IDisposable
    {
        private readonly Dictionary<int, TreeTextures> _styles = new();

        public TreeTextures Get(int soil)
        {
            if (_styles.TryGetValue(soil, out var style)) return style;
            style = soil switch
            {
                TileID.SnowBlock => Create(soil, 60, 102, 0x554c55, 0x3e756d, 0xd0e5e5, 0),
                TileID.JungleGrass => Create(soil, 112, 72, 0x795143, 0x37745a, 0x9fb56a, 1),
                TileID.CorruptGrass or TileID.CorruptJungleGrass => Create(soil, 88, 90, 0x382e47, 0x5e4a76, 0xb686cc, 2),
                TileID.CrimsonGrass or TileID.CrimsonJungleGrass => Create(soil, 100, 81, 0x68404b, 0x984f62, 0xdb897d, 3),
                TileID.HallowedGrass => Create(soil, 88, 88, 0x7c6788, 0x8984bb, 0xe3bdde, 1),
                TileID.MushroomGrass => Create(soil, 104, 68, 0x675e86, 0x425d9b, 0x9cd7da, 4),
                _ => null
            };
            _styles.Add(soil, style);
            return style;
        }

        public void Dispose()
        {
            foreach (var style in _styles.Values)
            {
                if (style == null) continue;
                UnityEngine.Object.Destroy(style.trunk);
                UnityEngine.Object.Destroy(style.crown);
                UnityEngine.Object.Destroy(style.branches);
            }
            _styles.Clear();
        }

        private static TreeTextures Create(int soil, int w, int h, uint barkRgb, uint leafRgb, uint lightRgb, int shape)
        {
            Color32 bark = Rgb(barkRgb), leaves = Rgb(leafRgb), light = Rgb(lightRgb);
            var shade = Color32.Lerp(bark, new Color32(18, 16, 24, 255), 0.46f);
            var trunk = new SpriteSheet(176, 198);
            int halfWidth = shape == 1 ? 6 : 4;
            for (int row = 0; row < 9; row++)
            {
                for (int col = 0; col < 8; col++)
                {
                    int bx = col * 22, by = row * 22;
                    bool sideRoot = row >= 6 && (col == 1 || col == 2);
                    for (int y = 0; y < 20; y++)
                    {
                        if (sideRoot)
                        {
                            if (y < 8) continue;
                            int length = (y - 6) * 20 / 14;
                            int rootLeft = col == 1 ? 0 : 20 - length;
                            trunk.Line(bx + rootLeft, by + y, length, y >= 17 ? shade : bark);
                            continue;
                        }
                        int radius = halfWidth + (row >= 6 ? y / 6 : 0);
                        int lean = y > 1 && y < 18 ? (row + col) % 3 - 1 : 0;
                        trunk.Line(bx + 10 + lean - radius, by + y, radius * 2, shade);
                        trunk.Line(bx + 11 + lean - radius, by + y, radius + 1, bark);
                        if ((y + col + row * 3) % 6 == 0)
                            trunk.Line(bx + 10, by + y, 2, Color32.Lerp(bark, light, 0.24f));
                    }
                }
            }

            var crown = new SpriteSheet((w + 2) * 3, h);
            var branches = new SpriteSheet(84, 126);
            for (int variant = 0; variant < 3; variant++)
            {
                int cx = variant * (w + 2) + w / 2;
                int hy = h - 3;
                crown.Stroke(cx, hy, cx + variant - 1, h / 3, 5, bark);
                switch (shape)
                {
                    case 0:
                        for (int i = 0; i < 4; i++)
                        {
                            int y = 3 + i * h / 6;
                            crown.Taper(cx + variant - 1, y, h / 2, w / 5 + i * 2, leaves);
                            crown.Taper(cx - 2, y + 2, h / 3, w / 8 + i, light);
                        }
                        break;
                    case 1:
                        crown.Oval(cx - w / 5, h / 2, w / 4, h / 5, leaves);
                        crown.Oval(cx + w / 5, h / 2 - 6, w / 4, h / 5, leaves);
                        crown.Oval(cx + variant * 3, h / 3, w / 3, h / 4, leaves);
                        crown.Oval(cx - w / 12, h / 4, w / 4, h / 9, light);
                        crown.Oval(cx + w / 5, h / 2 - 12, w / 8, h / 12, light);
                        break;
                    case 2:
                        for (int side = -1; side <= 1; side++)
                        {
                            int tipX = cx + side * (w / 3 - variant * 2);
                            int tipY = 8 + Math.Abs(side) * 18;
                            crown.Stroke(cx, hy - 8, tipX, tipY, side == 0 ? 4 : 3, bark);
                            crown.Taper(tipX, tipY, h / 3, 7, leaves);
                            crown.Stroke(tipX, tipY + 4, tipX - side * 6, tipY + 19, 1, light);
                        }
                        break;
                    case 3:
                        crown.Stroke(cx, hy, cx - w / 4, h / 3, 4, bark);
                        crown.Stroke(cx, hy, cx + w / 4, h / 4, 4, bark);
                        crown.Oval(cx - w / 4, h / 3, w / 6, h / 5, leaves);
                        crown.Oval(cx + w / 4, h / 4, w / 6, h / 5, leaves);
                        crown.Oval(cx, h / 2 + variant * 3, w / 5, h / 6, light);
                        break;
                    case 4:
                        crown.Oval(cx, h / 2, w / 3, h / 4, bark);
                        crown.Oval(cx, h / 2 - 6, w / 3, h / 5, leaves);
                        for (int i = -2; i <= 2; i++)
                            crown.Oval(cx + i * (w / 10), h / 2 - 11 + i * i, 3 + variant, 2, light);
                        break;
                }

                for (int side = 0; side < 2; side++)
                {
                    int ox = side * 42, oy = variant * 42;
                    int endX = side == 0 ? 11 : 28;
                    branches.Stroke(ox + (side == 0 ? 38 : 1), oy + 23, ox + endX, oy + 13, 3, bark);
                    if (shape is 0 or 2)
                        branches.Taper(ox + endX, oy + 5, 17, 8, leaves);
                    else
                        branches.Oval(ox + endX, oy + 12, 9, 6, leaves);
                    branches.Line(ox + endX - 3, oy + 9, 7, light);
                }
            }

            return new TreeTextures { soilTile = soil, crownSize = new Vector2Int(w, h), branchSize = new Vector2Int(40, 40),
                trunk = trunk.Upload(soil, "trunk"), crown = crown.Upload(soil, "crown"), branches = branches.Upload(soil, "branches") };
        }

        private static Color32 Rgb(uint rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        private sealed class SpriteSheet
        {
            private readonly int _width, _height;
            private readonly Color32[] _pixels;

            public SpriteSheet(int width, int height)
            {
                _width = width;
                _height = height;
                _pixels = new Color32[width * height];
            }

            public void Line(int x, int y, int length, Color32 ink)
            {
                if ((uint)y >= (uint)_height) return;
                for (int p = Math.Max(0, x); p < Math.Min(_width, x + length); p++)
                    _pixels[(_height - 1 - y) * _width + p] = ink;
            }

            public void Stroke(int x, int y, int tx, int ty, int width, Color32 ink)
            {
                int steps = Math.Max(1, Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)));
                for (int i = 0; i <= steps; i++)
                    Line(x + (tx - x) * i / steps - width / 2, y + (ty - y) * i / steps, width, ink);
            }

            public void Taper(int x, int y, int h, int w, Color32 ink)
            {
                for (int i = 0; i < h; i++)
                {
                    int span = i * w / h;
                    Line(x - span, y + i, span * 2 + 1, ink);
                }
            }

            public void Oval(int x, int y, int rx, int ry, Color32 ink)
            {
                for (int i = -ry; i <= ry; i++)
                {
                    float t = i / (float)ry;
                    int span = (int)(rx * Mathf.Sqrt(1f - t * t));
                    Line(x - span, y + i, span * 2 + 1, ink);
                }
            }

            public Texture2D Upload(int soil, string part)
            {
                var tex = new Texture2D(_width, _height, TextureFormat.RGBA32, false)
                {
                    name = $"Tree {soil} {part}",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                tex.SetPixels32(_pixels);
                tex.Apply(false, true);
                return tex;
            }
        }
    }
}
