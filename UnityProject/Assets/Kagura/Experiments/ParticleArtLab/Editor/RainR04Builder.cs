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
    /// Zone D rain with the APPROVED R03 rates and R04 impact splashes (re-runnable). Opens ParticleArtLab_D_v001.unity, adds
    /// RainFieldR04 (medium 55% by default) and its panel, shows the ENV-02 leaves with the approved v003 sprites and the v006
    /// motion defaults, and saves a NEW scene ParticleArtLab_D_Rain_R04.unity. The zone D scene and the R01 rain scene are
    /// checked by SHA-256 before and after and are never saved.
    /// Batch: -executeMethod Kagura.Experiments.ParticleArtLab.EditorTools.RainR04Builder.RunBatch
    /// </summary>
    public static class RainR04Builder
    {
        [MenuItem("Tools/Project KAGURA/Experiments/T06 Rain/Build Zone D Rain R04 Scene (approved R03 rates + R04 impacts)")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        [MenuItem("Tools/Project KAGURA/Experiments/T06 Rain/Build Zone D Rain R05 Scene (R04 + R05 drips and ripples, CANDIDATE)")]
        public static void BuildR05Menu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(true);
        }

        [MenuItem("Tools/Project KAGURA/Experiments/T06 Rain/Build Zone D Rain R07 Scene (approved: R06-C streaks + paired splashes + R04 + R05)")]
        public static void BuildR07Menu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildR07();
        }

        /// <summary>Builds only the approved R07 scene; R01 / R04 / R05 are checked unchanged by SHA-256 and never saved.
        /// Batch: -executeMethod Kagura.Experiments.ParticleArtLab.EditorTools.RainR04Builder.RunBatchR07</summary>
        public static void RunBatchR07()
        {
            int code = 0;
            try { BuildR07(); }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        public static void BuildR07() => Build(true, true);

        /// <summary>Builds the approved R04 scene, then the R05 candidate scene (R04 is checked unchanged by the second build).</summary>
        public static void RunBatch()
        {
            int code = 0;
            try { Build(); Build(true); }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        public static void Build() => Build(false);

        /// <param name="r05">false: ParticleArtLab_D_Rain_R04.unity (approved R03 + R04, as before). true: a separate
        /// ParticleArtLab_D_Rain_R05.unity with the R05 CANDIDATE drips / ripples switched on (rain.r05Water); the R04 scene is
        /// checked by SHA-256 and never saved by this build.</param>
        public static void Build(bool r05) => Build(r05, false);

        /// <param name="r07">true (needs r05): ParticleArtLab_D_Rain_R07.unity, the APPROVED R07 rain (user 2026-12-18): R06-C
        /// streaks + paired walkway splashes + R04 impacts + R05 drips / ripples, medium by default. R04 and R05 scenes are checked
        /// by SHA-256 and never saved by this build.</param>
        public static void Build(bool r05, bool r07)
        {
            if (r07 && !r05) throw new ArgumentException("R07 includes the R05 drips / ripples");
            string dScene = ParticleArtLabPaths.ZoneDScenePath;
            if (!File.Exists(dScene)) throw new InvalidOperationException("zone D scene missing: " + dScene);
            string before = ToriiPassSceneBuilder.Sha256(dScene);
            string r01 = ParticleArtLabPaths.RainR01ScenePath, r01Before = File.Exists(r01) ? ToriiPassSceneBuilder.Sha256(r01) : null;
            string r04 = ParticleArtLabPaths.RainR04ScenePath, r04Before = r05 && File.Exists(r04) ? ToriiPassSceneBuilder.Sha256(r04) : null;
            string r05p = ParticleArtLabPaths.RainR05ScenePath, r05Before = r07 && File.Exists(r05p) ? ToriiPassSceneBuilder.Sha256(r05p) : null;
            if (r07 && (r04Before == null || r05Before == null)) throw new InvalidOperationException("build R07 next to the existing R04 and R05 scenes");
            string outPath = r07 ? ParticleArtLabPaths.RainR07ScenePath : r05 ? ParticleArtLabPaths.RainR05ScenePath : ParticleArtLabPaths.RainR04ScenePath;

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
            if (lp != null) lp.zoneLabel = r07 ? "D + rain R07 approved (R06-C streaks, paired splashes, R04 impacts, R05 drips; ENV-02 v003, v006)" : r05 ? "D + rain R03/R04 approved + R05 CANDIDATE (ENV-02 v003, v006)" : "D + rain R03/R04 approved (ENV-02 v003 sprites, v006 motion)";

            stage.SetX(800f);
            stage.characterX = 800f;

            var go = new GameObject(r07 ? "ParticleArtLab_T06_Rain_ZoneD_R07" : r05 ? "ParticleArtLab_T06_Rain_ZoneD_R03R04_R05candidate" : "ParticleArtLab_T06_Rain_ZoneD_R03R04");
            var rain = go.AddComponent<RainFieldR04>();
            rain.cam = stage.cam;
            rain.material = AssetDatabase.LoadAssetAtPath<Material>(ParticleArtLabBuilder.SpriteLitDefault);
            if (rain.material == null) throw new InvalidOperationException("Sprite-Lit-Default material not found");
            rain.windSource = leaves;
            rain.diagnostics = diag;
            rain.prewarmSeconds = leaves.prewarmSeconds; // same clock as the leaves after a reset
            rain.footY = stage.groundY;
            rain.ApplyRate(1); // approved medium 55%
            rain.r05Water = r05; rain.r05Visible = true; rain.r07 = r07;
            rain.EnsureSystems();
            var panel = go.AddComponent<RainR04Panel>();
            panel.rain = rain; panel.leaves = leaves; panel.driveClock = true;
            if (lp != null) lp.transport = panel; // one pause / reset for rain and leaves
            diag.note = r07
                ? "rain on: R07 approved (R06-C streaks + paired walkway splashes + R04 impacts + R05 eave / canopy drips, basin ripples), panel top centre, Q drips\nmasks + positions are diagnostics only"
                : r05
                ? "rain on: R03 rates + R04 impact splashes (approved), panel top centre\nR05 eave drips, canopy drips, basin ripples: CANDIDATE, not approved (Q toggles)\nmasks + positions are diagnostics only"
                : "rain on: R03 rates + R04 impact splashes (approved), panel top centre\nR05 eave drips / basin ripples: candidate, not built\nmasks + positions are diagnostics only";

            if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), outPath))
                throw new InvalidOperationException("rain scene save failed: " + outPath);
            AssetDatabase.Refresh();
            string after = ToriiPassSceneBuilder.Sha256(dScene);
            if (before != after) throw new InvalidOperationException("zone D scene changed while building the rain scene");
            if (r01Before != null && ToriiPassSceneBuilder.Sha256(r01) != r01Before) throw new InvalidOperationException("rain R01 scene changed while building " + outPath);
            if (r04Before != null && ToriiPassSceneBuilder.Sha256(r04) != r04Before) throw new InvalidOperationException("rain R04 scene changed while building " + outPath);
            if (r05Before != null && ToriiPassSceneBuilder.Sha256(r05p) != r05Before) throw new InvalidOperationException("rain R05 scene changed while building " + outPath);
            Debug.Log($"[KAGURA][ParticleArtLab] T06 rain scene saved: {outPath} (r05 {r05}, r07 {r07}; zone D scene SHA unchanged {after.Substring(0, 12)}; leaves v003 x{v3.Length}; rain systems {rain.systems.Length})");
        }
    }
}
