using System;
using System.Collections.Generic;
using TerrariaMod.Core;
using UnityEngine;

namespace TerrariaMod.Player
{
    public partial class PlayerController2D
    {
        private readonly RuntimeSpriteCache _runtimeSprites = new RuntimeSpriteCache();

        private void SliceVerticalFrames(Texture2D tex, List<Sprite> dst)
        {
            dst.Clear();
            if (tex == null) return;
            int rows = (tex.height + 55) / 56;
            for (int r = 0; r < rows; r++)
                dst.Add(SliceCell(tex, 0, r));
        }

        private Sprite[,] SliceSheetGrid(Texture2D tex, int cols, int rows)
        {
            var grid = new Sprite[cols, rows];
            if (tex == null) return grid;
            for (int c = 0; c < cols; c++)
                for (int r = 0; r < rows; r++)
                    grid[c, r] = SliceCell(tex, c, r);
            return grid;
        }

        private Sprite SliceCell(Texture2D tex, int col, int row)
        {
            if (tex == null) return null;
            int x = col * 40;
            int yFromTop = row * 56;
            if (x < 0 || x + 40 > tex.width || yFromTop >= tex.height) return null;
            int h = Mathf.Min(56, tex.height - yFromTop);
            int yFromBot = tex.height - yFromTop - h;
            if (yFromBot < 0 || h <= 0) return null;
            // Align shoe-bottom pixel row (y=54 from cell top) cleanly to local y=0
            float pivotY = Mathf.Clamp01((h - 54f) / h);
            return _runtimeSprites.GetOrCreate(tex, new Rect(x, yFromBot, 40, h), new Vector2(0.5f, pivotY), 16f);
        }

        private void SliceMinecartFrames(Texture2D tex, List<Sprite> dst)
        {
            dst.Clear();
            if (tex == null) return;
            int rows = Math.Max(1, tex.height / 34);
            for (int r = 0; r < rows; r++)
            {
                int yBot = tex.height - (r + 1) * 34;
                if (yBot < 0) break;
                // Wheel bottom pixels end 3px from frame bottom in 50x34 Mount_Minecart cells
                dst.Add(_runtimeSprites.GetOrCreate(tex, new Rect(0, yBot, Mathf.Min(50, tex.width), 34), new Vector2(0.5f, 3f / 34f), 16f));
            }
        }

        private void SliceWingsFrames(Texture2D tex, List<Sprite> dst, int wingSlot)
        {
            dst.Clear();
            if (tex == null) return;
            int frameCount = wingSlot == 43 ? 7 : wingSlot == 48 ? 8 : 4;
            int frameH = Mathf.Max(1, tex.height / frameCount);
            for (int r = 0; r < frameCount; r++)
            {
                int yBot = tex.height - (r + 1) * frameH;
                if (yBot < 0) break;
                dst.Add(_runtimeSprites.GetOrCreate(tex, new Rect(0, yBot, tex.width, frameH), new Vector2(0.5f, 0.5f), 16f));
            }
        }

        private void SliceMountFrames(Texture2D tex, int frameCount, float pivotY, List<Sprite> dst)
        {
            dst.Clear();
            if (tex == null) return;
            int count = Mathf.Max(1, frameCount);
            int frameH = Mathf.Max(1, tex.height / count);
            for (int r = 0; r < count; r++)
            {
                int yBot = tex.height - (r + 1) * frameH;
                if (yBot < 0) break;
                dst.Add(_runtimeSprites.GetOrCreate(tex, new Rect(0, yBot, tex.width, frameH), new Vector2(0.5f, pivotY), 16f));
            }
        }
        private Sprite SliceWholeBottomAnchored(Texture2D tex)
        {
            if (tex == null) return null;
            return _runtimeSprites.GetOrCreate(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0f), 16f);
        }
    }
}
