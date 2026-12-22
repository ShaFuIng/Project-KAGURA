using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab.EditorTools
{
    /// <summary>
    /// Zone D approved light C78 (user approved 2026-12-20). Opens the approved R07 rain scene, adds one GameObject
    /// "ZoneD_LightC78" with <see cref="ZoneDLightC78"/> (C78 on by default, data assigned) and saves it as a NEW scene
    /// ParticleArtLab_D_Rain_R07_C78.unity. The R07 scene is checked by SHA-256 before and after and is never saved.
    /// Re-runnable (the C78 scene is rebuilt from R07 each time). Roll back = delete the C78 scene (see the evidence README).
    /// Batch: -executeMethod Kagura.Experiments.ParticleArtLab.EditorTools.ZoneDLightC78Installer.RunBatch
    /// </summary>
    public static class ZoneDLightC78Installer
    {
        public const string ShaderPath = ParticleArtLabPaths.Root + "/Runtime/ZoneDLightC78Sprite.shader";
        public const string GoName = "ZoneD_LightC78";

        [MenuItem("Tools/Project KAGURA/Experiments/T06 Light/Build Zone D Rain R07 + Light C78 Scene (approved)")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        public static void RunBatch()
        {
            int code = 0;
            try { Build(); }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        static string Sha(string assetPath)
        {
            using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(Path.GetFullPath(assetPath)))).Replace("-", "");
        }
        static T Load<T>(string path) where T : UnityEngine.Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a == null) throw new InvalidOperationException("missing asset " + path);
            return a;
        }

        public static void Build()
        {
            string src = ParticleArtLabPaths.RainR07ScenePath, dst = ZoneDLightC78.ScenePath;
            string before = Sha(src);
            var scene = EditorSceneManager.OpenScene(src, OpenSceneMode.Single);
            var stage = UnityEngine.Object.FindFirstObjectByType<LabStage>();
            if (stage == null || stage.back == null || stage.back.name != "zoneD_back_l00") throw new InvalidOperationException("R07 scene has no LabStage.back zoneD_back_l00");
            if (UnityEngine.Object.FindFirstObjectByType<LeafField>() == null) throw new InvalidOperationException("R07 scene has no LeafField");
            if (UnityEngine.Object.FindFirstObjectByType<ZoneDLightC78>() != null) throw new InvalidOperationException("R07 scene already has ZoneDLightC78");
            var go = new GameObject(GoName);
            var c = go.AddComponent<ZoneDLightC78>();
            c.shader = Load<Shader>(ShaderPath);
            if (c.shader.name != ZoneDLightC78.ShaderName) throw new InvalidOperationException("shader name " + c.shader.name);
            c.l01MaskPng = Load<TextAsset>(ZoneDLightC78.DataDir + "/env_light_mask_D_l01_png.bytes");
            c.nightMaskPng = Load<TextAsset>(ZoneDLightC78.DataDir + "/night_env_mask_D_v003_png.bytes");
            c.l02MaskPng = Load<TextAsset>(ZoneDLightC78.DataDir + "/l02_forest_mask_D_png.bytes");
            c.castMapPng = Load<TextAsset>(ZoneDLightC78.DataDir + "/canopy_cast_D_v002_png.bytes");
            c.forestFieldF32 = Load<TextAsset>(ZoneDLightC78.DataDir + "/c78_forest_field_f32.bytes");
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, dst)) throw new InvalidOperationException("could not save " + dst);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            if (Sha(src) != before) throw new InvalidOperationException("R07 scene changed on disk");
            Debug.Log($"[KAGURA][ZoneDLightC78Installer] saved {dst} (R07 unchanged {before.Substring(0, 12)}); {c.Describe()}");
        }
    }
}
