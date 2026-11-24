using System;
using System.Reflection;
using TerrariaMod.ID;
using TerrariaMod.Player;
using TerrariaMod.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TerrariaMod.Editor
{
    public static class VisualFramingValidation
    {
        [MenuItem("TerrariaMod/Validation/Tree Roots and Player Sorting")]
        public static void Validate()
        {
            ValidateTreeRoots();
            var root = new GameObject("VisualFramingValidation");
            root.SetActive(false);
            try
            {
                var player = root.AddComponent<PlayerController2D>();
                typeof(PlayerController2D).GetMethod("BuildCharacterVisuals", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(player, null);
                var visuals = root.transform.Find("Visuals");
                var group = visuals.GetComponent<SortingGroup>();
                Require(group != null && group.sortingOrder > 15, "Enemies can overlap individual player parts.");
                foreach (var renderer in visuals.GetComponentsInChildren<SpriteRenderer>(true))
                    Require(renderer.GetComponentInParent<SortingGroup>(true) == group, "Player part escaped its sorting group.");
                var legs = visuals.Find("RiderRoot/Legs").GetComponent<SpriteRenderer>();
                var mount = visuals.Find("Mount").GetComponent<SpriteRenderer>();
                var torso = visuals.Find("RiderRoot/BobRoot/Torso").GetComponent<SpriteRenderer>();
                Require(legs.sortingOrder < mount.sortingOrder && mount.sortingOrder < torso.sortingOrder,
                    "Mount/body internal sorting changed.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
            Debug.Log("[VisualFramingValidation] PASS: tree roots, preserved special frames, player sorting group and mount order.");
        }

        public static void ValidateTreeRoots()
        {
            var world = new WorldMap(8, 8);
            world.SetTile(3, 5, TileID.Grass, active: true);
            // Ground contact must not reinterpret the authored tree/root frame.
            for (short fx = 0; fx <= 154; fx += 22)
                for (short fy = 0; fy <= 242; fy += 22)
                    CheckFrame(world, 3, 4, fx, fy, fx, fy);

            // Existing explicit roots, rounded cut stumps, branches and canopy sentinels stay intact.
            foreach (var frame in new[] { (0, 132), (22, 154), (44, 176), (66, 132), (88, 154),
                (110, 0), (110, 22), (110, 44), (22, 198), (44, 220), (66, 242) })
                CheckFrame(world, 3, 4, (short)frame.Item1, (short)frame.Item2, (short)frame.Item1, (short)frame.Item2);

            world.SetTile(3, 5, TileID.Trees, active: true);
            CheckFrame(world, 3, 4, 22, 44, 22, 44);
            world.SetTile(3, 5, TileID.Platforms, active: true);
            CheckFrame(world, 3, 4, 22, 44, 22, 44);
            world.ClearTile(3, 5);
            CheckFrame(world, 3, 4, 22, 44, 22, 44);
            CheckFrame(world, 3, 7, 22, 44, 22, 44);
        }

        private static void CheckFrame(WorldMap world, int x, int y, short fx, short fy, short expectedX, short expectedY)
        {
            world.SetTile(x, y, TileID.Trees, active: true, frameX: fx, frameY: fy);
            TileFraming.FrameTile(world, x, y);
            int index = world.Index(x, y);
            Require(world.FrameX[index] == expectedX && world.FrameY[index] == expectedY,
                $"Tree ({x},{y}) frame ({fx},{fy}) became ({world.FrameX[index]},{world.FrameY[index]}), expected ({expectedX},{expectedY}).");
            TileFraming.FrameTile(world, x, y);
            Require(world.FrameX[index] == expectedX && world.FrameY[index] == expectedY, "Repeated framing changed a valid tree frame.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
