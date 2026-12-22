using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab.Review.EditorTools
{
    /// <summary>
    /// Zone D C78 closeout (2026-12-21): builds the OPTIONAL review scene ParticleArtLab_D_Rain_R07_C78_ReviewR02V007.unity =
    /// the formal C78 scene + one GameObject "ZoneD_ReviewR02V007" with <see cref="ZoneDReviewR02V007"/> (loads the v007 character
    /// and applies the approved R02 character lighting when Play starts). The R07 and C78 scenes are checked by SHA-256 before and
    /// after and are never saved. Re-runnable. Roll back = delete the review scene + the ReviewR02V007 folder.
    /// Batch: -executeMethod Kagura.Experiments.ParticleArtLab.Review.EditorTools.ZoneDReviewR02V007Installer.RunBatch
    /// </summary>
    public static class ZoneDReviewR02V007Installer
    {
        public const string TailShaderPath = ParticleArtLabPaths.Root + "/ReviewR02V007/ZoneDReviewFoxTailLit2D.shader";
        public const string GoName = "ZoneD_ReviewR02V007";

        [MenuItem("Tools/Project KAGURA/Experiments/T06 Light/Build Zone D C78 Review Scene (R02 + v007, optional)")]
        public static void BuildMenu() { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) Build(); }

        public static void RunBatch()
        {
            int code = 0;
            try { Build(); } catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        static string Sha(string p) { using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(Path.GetFullPath(p)))).Replace("-", ""); }

        public static void Build()
        {
            string r07 = ParticleArtLabPaths.RainR07ScenePath, src = ZoneDLightC78.ScenePath, dst = ZoneDReviewR02V007.ScenePath;
            if (!File.Exists(src)) throw new InvalidOperationException("C78 scene missing: " + src);
            if (!File.Exists(ZoneDReviewR02V007.FoxScenePath)) throw new InvalidOperationException("FoxTailPhase1 scene missing");
            string b07 = Sha(r07), bc = Sha(src), bf = Sha(ZoneDReviewR02V007.FoxScenePath);
            var scene = EditorSceneManager.OpenScene(src, OpenSceneMode.Single);
            if (UnityEngine.Object.FindFirstObjectByType<ZoneDLightC78>() == null) throw new InvalidOperationException("C78 scene has no ZoneDLightC78");
            if (UnityEngine.Object.FindFirstObjectByType<ZoneDReviewR02V007>() != null) throw new InvalidOperationException("C78 scene already has ZoneDReviewR02V007");
            var go = new GameObject(GoName);
            var c = go.AddComponent<ZoneDReviewR02V007>();
            c.tailShader = AssetDatabase.LoadAssetAtPath<Shader>(TailShaderPath);
            if (c.tailShader == null || c.tailShader.name != ZoneDReviewR02V007.TailShaderName) throw new InvalidOperationException("review tail shader missing / wrong name");
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, dst)) throw new InvalidOperationException("could not save " + dst);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            if (Sha(r07) != b07) throw new InvalidOperationException("R07 scene changed on disk");
            if (Sha(src) != bc) throw new InvalidOperationException("C78 scene changed on disk");
            if (Sha(ZoneDReviewR02V007.FoxScenePath) != bf) throw new InvalidOperationException("FoxTailPhase1 scene changed on disk");
            Debug.Log($"[KAGURA][ZoneDReviewR02V007Installer] saved {dst}; R07 {b07.Substring(0, 12)} and C78 {bc.Substring(0, 12)} and FoxTailPhase1 {bf.Substring(0, 12)} unchanged");
        }
    }
}
