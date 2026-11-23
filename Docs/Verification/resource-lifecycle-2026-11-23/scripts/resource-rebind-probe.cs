using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEditor;
using TerrariaMod.Core;
using TerrariaMod.Combat;

var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
var enemies = UnityEngine.Object.FindAnyObjectByType<EnemyManager>();
var method = typeof(GameBootstrap).GetMethod("BindLoadedWorldToSystems", BindingFlags.Instance | BindingFlags.NonPublic);
if (!Application.isPlaying || bootstrap == null || method == null) throw new InvalidOperationException("PlayableLoop must be running.");
int CountDynamic<T>() where T : UnityEngine.Object
{
    int count = 0;
    foreach (var value in Resources.FindObjectsOfTypeAll<T>())
        if (value != null && !EditorUtility.IsPersistent(value)) count++;
    return count;
}
IEnumerator Probe()
{
    bool spawning = enemies.AutoSpawnEnabled;
    enemies.AutoSpawnEnabled = false;
    var samples = new List<string>();
    try
    {
        // Warm up one rebind before measuring delayed destruction and reusable pools.
        for (int cycle = 0; cycle < 7; cycle++)
        {
            method.Invoke(bootstrap, new object[] { false });
            yield return null;
            yield return null;
            yield return null;
            if (cycle > 0)
                samples.Add($"{cycle}: Sprite={CountDynamic<Sprite>()}, Texture={CountDynamic<Texture2D>()}, Material={CountDynamic<Material>()}, Mesh={CountDynamic<Mesh>()}");
        }
        Debug.Log("[ResourceRebindProbe] " + string.Join(" | ", samples));
    }
    finally
    {
        if (enemies != null) enemies.AutoSpawnEnabled = spawning;
    }
}
bootstrap.StartCoroutine(Probe());
return new { started = true, frame = Time.frameCount };
