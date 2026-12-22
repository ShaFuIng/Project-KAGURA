using System;
using System.IO;
using System.Linq;
using Kagura.Experiments.ToriiPass.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab.EditorTools
{
    /// <summary>
    /// T06 rain round 1 test scene (re-runnable). Opens ParticleArtLab_D_v001.unity, adds the rain field and its panel,
    /// shows the ENV-02 leaves with the eight v003 sprites (the version the user approved on 2026-12-17, imported at
    /// Art/env02_64_v003_candidate) and the deployed v006 motion defaults, and saves the result as a NEW scene
    /// ParticleArtLab_D_Rain_R01.unity. The zone D scene file is checked by SHA-256 before and after and is never saved.
    /// Batch: -executeMethod Kagura.Experiments.ParticleArtLab.EditorTools.RainLabBuilder.RunBatch
    /// </summary>
    public static class RainLabBuilder
    {
        [MenuItem("Tools/Project KAGURA/Experiments/T06 Rain/Build Zone D Rain R01 Scene")]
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

        public static void Build()
        {
            string dScene = ParticleArtLabPaths.ZoneDScenePath;
            if (!File.Exists(dScene)) throw new InvalidOperationException("zone D scene missing: " + dScene);
            string before = ToriiPassSceneBuilder.Sha256(dScene);

            EditorSceneManager.OpenScene(dScene, OpenSceneMode.Single);
            var leaves = UnityEngine.Object.FindFirstObjectByType<LeafField>();
            var stage = UnityEngine.Object.FindFirstObjectByType<LabStage>();
            var diag = UnityEngine.Object.FindFirstObjectByType<ZoneDiagnostics>();
            if (leaves == null || stage == null || diag == null) throw new InvalidOperationException("zone D scene is missing LeafField / LabStage / ZoneDiagnostics");

            var v3 = AssetDatabase.LoadAllAssetsAtPath(ParticleArtLabPaths.LeafV003SheetAsset).OfType<Sprite>().OrderBy(s => s.name).ToArray();
            if (v3.Length != ParticleArtLabPaths.ShapeCount) throw new InvalidOperationException("ENV-02 v003 sheet not imported at " + ParticleArtLabPaths.LeafV003SheetAsset);
            leaves.shapes = v3;
            leaves.EnsureSystems();
            var lp = leaves.GetComponent<LeafLabPanel>();
            if (lp != null) lp.zoneLabel = "D + rain R01 (ENV-02 v003 sprites, v006 motion)";

            stage.SetX(800f);
            stage.characterX = 800f;

            var go = new GameObject("ParticleArtLab_T06_Rain_ZoneD_R01");
            var rain = go.AddComponent<RainField>();
            rain.cam = stage.cam;
            rain.material = AssetDatabase.LoadAssetAtPath<Material>(ParticleArtLabBuilder.SpriteLitDefault);
            if (rain.material == null) throw new InvalidOperationException("Sprite-Lit-Default material not found");
            rain.windSource = leaves;
            rain.diagnostics = diag;
            rain.prewarmSeconds = leaves.prewarmSeconds; // same clock as the leaves after a reset
            rain.footY = stage.groundY;
            rain.settings.intensity = RainLabSettings.Medium;
            rain.EnsureSystems();
            var panel = go.AddComponent<RainLabPanel>();
            panel.rain = rain; panel.leaves = leaves;

            if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ParticleArtLabPaths.RainR01ScenePath))
                throw new InvalidOperationException("rain R01 scene save failed");
            AssetDatabase.Refresh();
            string after = ToriiPassSceneBuilder.Sha256(dScene);
            if (before != after) throw new InvalidOperationException("zone D scene changed while building the rain scene");
            Debug.Log($"[KAGURA][ParticleArtLab] T06 rain R01 scene saved: {ParticleArtLabPaths.RainR01ScenePath} (zone D scene SHA unchanged {after.Substring(0, 12)}; leaves v003 x{v3.Length}; rain systems {rain.systems.Length})");
        }
    }
}
