using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TerrariaModUnity.Editor
{
    /// <summary>
    /// Ensures the project uses URP (2D Renderer) instead of the deprecated Built-in Render Pipeline.
    /// </summary>
    [InitializeOnLoad]
    public static class UrpSetupUtility
    {
        private const string SettingsDir = "Assets/Settings";
        private const string RendererAssetPath = SettingsDir + "/TerrariaURP_2DRenderer.asset";
        private const string PipelineAssetPath = SettingsDir + "/TerrariaURP_Asset.asset";
        private const string UrpPackagePath = "Packages/com.unity.render-pipelines.universal";

        static UrpSetupUtility()
        {
            EditorApplication.delayCall += EnsureUrpConfiguredIfMissing;
        }

        private static void EnsureUrpConfiguredIfMissing()
        {
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset)
                return;

            SetupUrp();
        }

        [MenuItem("Terraria/Setup URP (2D Renderer)")]
        public static void SetupUrp()
        {
            if (!AssetDatabase.IsValidFolder(SettingsDir))
            {
                AssetDatabase.CreateFolder("Assets", "Settings");
            }

            var rendererData = AssetDatabase.LoadAssetAtPath<Renderer2DData>(RendererAssetPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<Renderer2DData>();
                AssetDatabase.CreateAsset(rendererData, RendererAssetPath);
                ResourceReloader.ReloadAllNullIn(rendererData, UrpPackagePath);
                EditorUtility.SetDirty(rendererData);
            }

            var urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelineAssetPath);
            if (urpAsset == null)
            {
                urpAsset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(urpAsset, PipelineAssetPath);
                EditorUtility.SetDirty(urpAsset);
            }

            // Assign to GraphicsSettings (default render pipeline)
            GraphicsSettings.defaultRenderPipeline = urpAsset;

            // Assign to all Quality levels so no level falls back to Built-in RP
            int originalLevel = QualitySettings.GetQualityLevel();
            int levelCount = QualitySettings.names.Length;
            for (int i = 0; i < levelCount; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = urpAsset;
            }
            QualitySettings.SetQualityLevel(originalLevel, false);

            // Ensure Main Camera in PlayableLoop.unity has UniversalAdditionalCameraData
            const string playableScenePath = "Assets/Scenes/PlayableLoop.unity";
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.path != playableScenePath)
            {
                if (File.Exists(playableScenePath))
                {
                    scene = EditorSceneManager.OpenScene(playableScenePath, OpenSceneMode.Single);
                }
            }

            if (scene.IsValid())
            {
                var mainCam = Camera.main;
                if (mainCam != null && mainCam.GetComponent<UniversalAdditionalCameraData>() == null)
                {
                    mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[UrpSetupUtility] Configured URP (2D Renderer) as the active render pipeline.");
        }
    }
}
