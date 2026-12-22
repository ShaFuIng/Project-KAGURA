using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// One real Unity render per zone scene (A, B, C, D, D rain R01, D rain R04, E, F) after 3 s of play with whatever the
    /// scene runs on its own (no test-driven stepping), plus an inventory: sprites (asset path, sorting order) and the lab
    /// components present. Output in KAGURA_PAL_EVIDENCE: S_*.png, six_zone_shots_playmode_report.md.
    /// The scenes are separate experiment scenes; this does not connect them into a map.
    /// </summary>
    public class SixZoneScreenshotPlayModeTests : LabTestBase
    {
        protected override string ReportTitle => "Six zones: real Unity renders + scene inventory";
        protected override string FileStem => "six_zone_shots";
        // also asserts which effect components each scene runs, the ground line and the camera scale
        protected override void SetParticlesVisible(bool on) { }
        protected override void StepSim(float dt) { }

        static readonly Dictionary<string, string> Scenes = new Dictionary<string, string>
        {
            { "A", ParticleArtLabPaths.ZoneAScenePath },
            { "B", ParticleArtLabPaths.ZoneBScenePath },
            { "C", ParticleArtLabPaths.ZoneCScenePath },
            { "D", ParticleArtLabPaths.ZoneDScenePath },
            { "D_Rain_R01", ParticleArtLabPaths.RainR01ScenePath },
            { "D_Rain_R04", ParticleArtLabPaths.RainR04ScenePath },
            { "D_Rain_R05", ParticleArtLabPaths.RainR05ScenePath },
            { "D_Rain_R07", ParticleArtLabPaths.RainR07ScenePath },
            { "E", ParticleArtLabPaths.ScenePath },
            { "F", ParticleArtLabPaths.ZoneFScenePath },
        };

        [UnityTest]
        public IEnumerator Shot([Values("A", "B", "C", "D", "D_Rain_R01", "D_Rain_R04", "D_Rain_R05", "D_Rain_R07", "E", "F")] string id)
        {
            var path = Scenes[id];
#if UNITY_EDITOR
            Assert.IsTrue(System.IO.File.Exists(path), $"scene missing: {path}");
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            var st = Object.FindFirstObjectByType<LabStage>();
            _cam = st != null && st.cam != null ? st.cam : (Camera.main != null ? Camera.main : Object.FindFirstObjectByType<Camera>());
            Assert.IsNotNull(_cam, "no camera");
            InitRender();
            for (int i = 0; i < 90; i++) yield return null; // 3 s at captureFramerate 30
            var px = Render();
            SaveFull($"S_{id}.png", px);
            float lum = 0; for (int i = 0; i < px.Length; i += 97) lum += Luma(px[i]); lum /= px.Length / 97f;
            Assert.Greater(lum, 3f, "render is black");

            Line($"\n## {id}\n- open: `Assets/{path.Substring(path.IndexOf("Kagura/"))}` (full: `UnityProject/{path}`)");
            Line($"- render: S_{id}.png (1920x1080, after 3 s play), mean luma {lum:0.0}; camera ortho {_cam.orthographicSize:0.00}");
            var srs = Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).OrderBy(r => r.sortingOrder).ThenBy(r => r.name);
            foreach (var r in srs)
            {
                string asset = "(none)";
#if UNITY_EDITOR
                if (r.sprite != null) asset = AssetDatabase.GetAssetPath(r.sprite.texture);
#endif
                Line($"  - sprite `{r.name}` order {r.sortingOrder} {(r.enabled && r.gameObject.activeInHierarchy ? "on" : "off")}: {asset}");
            }
            var comps = Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                .Where(m => m.GetType().Namespace != null && m.GetType().Namespace.StartsWith("Kagura.Experiments.ParticleArtLab"))
                .Select(m => m.GetType().Name).GroupBy(n => n).Select(g => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key).OrderBy(s => s);
            Line($"- lab components: {string.Join(", ", comps)}");
            // what each scene must / must not run (approved dynamics only)
            bool Has<T>() where T : Object => Object.FindFirstObjectByType<T>() != null;
            bool leaf = Has<LeafField>(), sakura = Has<SakuraPetalField>(), r01 = Has<RainField>(), r04 = Has<RainFieldR04>();
            var want = new Dictionary<string, (bool leaf, bool sakura, bool r01, bool r04)>
            {
                { "A", (false, false, false, false) }, { "B", (false, false, false, false) }, { "F", (false, false, false, false) },
                { "C", (false, true, false, false) }, { "E", (false, true, false, false) },
                { "D", (true, false, false, false) }, { "D_Rain_R01", (true, false, true, false) }, { "D_Rain_R04", (true, false, false, true) }, { "D_Rain_R05", (true, false, false, true) }, { "D_Rain_R07", (true, false, false, true) },
            }[id];
            Assert.AreEqual(want, (leaf, sakura, r01, r04), $"{id}: effect components (leaf, sakura, R01 rain, R04 rain) not as approved");
            var rf = Object.FindFirstObjectByType<RainFieldR04>();
            if (rf != null) Assert.AreEqual(id == "D_Rain_R05" || id == "D_Rain_R07", rf.r05Water, $"{id}: R05 drips run only in the R05 (historical) and R07 scenes; R04 keeps them off");
            if (rf != null) Assert.AreEqual(id == "D_Rain_R07", rf.r07, $"{id}: R07 must run only in the R07 scene");
            if (st != null) Assert.AreEqual(ParticleArtLabPaths.GroundY, st.groundY, $"{id}: ground line");
            Assert.AreEqual(1.53f, _cam.orthographicSize, 0.01f, $"{id}: camera scale differs from the other zones");
            // composition: back + front alone (every other renderer off: character, particles, overlays) must reproduce the
            // approved view.png of the zone, so a wrong layer, a missing sprite or a moved layer fails here
            var all = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            var srsAll = all.OfType<SpriteRenderer>().ToArray();
            SpriteRenderer back = st != null ? st.back : srsAll.FirstOrDefault(r => r.name == "gate_back");
            SpriteRenderer front = st != null ? st.front : srsAll.FirstOrDefault(r => r.name == "gate_front");
            SpriteRenderer view = st != null ? st.viewReference : srsAll.FirstOrDefault(r => r.name.Contains("view_REFERENCE_ONLY"));
            Assert.IsNotNull(back, $"{id}: back layer missing"); Assert.IsNotNull(front, $"{id}: front layer missing"); Assert.IsNotNull(view, $"{id}: view reference missing");
            var was = all.ToDictionary(r => r, r => r.enabled);
            foreach (var r in all) r.enabled = r == back || r == front;
            var comp = Render();
            var viewColor = view.color; view.color = Color.white; // E keeps its reference at 50 % alpha for overlay use
            foreach (var r in all) r.enabled = r == view;
            var refPx = Render(); view.color = viewColor;
            foreach (var kv in was) kv.Key.enabled = kv.Value;
            int maxD = 0, nd = 0;
            for (int i = 0; i < comp.Length; i++) { int d = Mathf.Max(Mathf.Abs(comp[i].r - refPx[i].r), Mathf.Max(Mathf.Abs(comp[i].g - refPx[i].g), Mathf.Abs(comp[i].b - refPx[i].b))); if (d > 2) nd++; maxD = Mathf.Max(maxD, d); }
            string viewAsset = "?";
#if UNITY_EDITOR
            viewAsset = AssetDatabase.GetAssetPath(view.sprite.texture);
#endif
            Line($"- composition: back + front vs {viewAsset}: {nd} px differ by more than 2, largest channel difference {maxD}");
            Metrics[$"{id}_composition_max_diff"] = maxD;
            Assert.LessOrEqual(maxD, 2, $"{id}: back + front do not reproduce the approved view (wrong layer, missing sprite or moved layer)");
            foreach (var lf in Object.FindObjectsByType<LeafField>(FindObjectsSortMode.None))
            {
                string sheet = "?";
#if UNITY_EDITOR
                var sp = lf.shapes != null ? lf.shapes.FirstOrDefault(x => x != null) : null;
                if (sp != null) sheet = AssetDatabase.GetAssetPath(sp.texture);
#endif
                Line($"  - LeafField `{lf.name}` leaf sprite: {sheet}");
            }
            var r04c = Object.FindFirstObjectByType<RainFieldR04>();
            if (r04c != null) Line($"  - RainFieldR04 rate {(r04c.rate < 0 ? "none" : RainFieldR04.RateNames[r04c.rate])} impacts {r04c.impacts}");
            Metrics[$"{id}_luma"] = lum;
        }
    }
}
