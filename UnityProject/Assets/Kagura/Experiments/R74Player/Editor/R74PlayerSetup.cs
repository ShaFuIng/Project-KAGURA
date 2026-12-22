using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Kagura.Experiments.R74Player.Editor
{
    /// <summary>Adds (or updates) the R74_UmbrellaPlayer object in KaguraFinalDemo.unity. Refuses to touch an open scene
    /// with unsaved changes. The frames are loaded from Resources/R74 at run time, so the scene holds no frame data.</summary>
    public static class R74PlayerSetup
    {
        public const string ScenePath = "Assets/Kagura/Scenes/KaguraFinalDemo.unity";
        public const string ObjectName = "R74_UmbrellaPlayer";

        [MenuItem("Kagura/Showcase/Add R74 Player to Final Demo")]
        public static string Run()
        {
            if (EditorApplication.isPlaying) return "stop Play Mode first";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (scene.isDirty) return "active scene has unsaved changes: " + scene.path;
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            else if (scene.isDirty) return "KaguraFinalDemo has unsaved changes; save or discard them first";
            var go = GameObject.Find(ObjectName);
            if (go == null) go = new GameObject(ObjectName);
            var p = go.GetComponent<R74Player>();
            if (p == null) p = go.AddComponent<R74Player>();
            p.material = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "R74_UmbrellaPlayer saved in " + ScenePath + " (material " + (p.material != null ? p.material.name : "runtime Sprite-Lit-Default") + ")";
        }
    }
}
