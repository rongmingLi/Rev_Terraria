using System;
using UnityEngine;

namespace TerrariaMod.Core
{
    /// <summary>Fixed indicator geometry and shared materials live in prefab assets.</summary>
    public static class InteractionVisualPrefabs
    {
        public const string ResourceFolder = "InteractionVisuals/";

        public static LineRenderer CreateLine(string prefabName, Transform parent, string instanceName)
        {
            string path = ResourceFolder + prefabName;
            var prefab = Resources.Load<GameObject>(path);
            if (prefab == null || prefab.GetComponent<LineRenderer>() == null)
                throw new InvalidOperationException($"Missing interaction LineRenderer prefab: Resources/{path}");

            var instance = UnityEngine.Object.Instantiate(prefab, parent, false);
            instance.name = instanceName;
            return instance.GetComponent<LineRenderer>();
        }
    }
}
