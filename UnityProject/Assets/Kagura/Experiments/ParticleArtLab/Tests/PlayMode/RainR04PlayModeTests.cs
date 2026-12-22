using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    /// Approved rain R03 rates + R04 impact splashes as an interactive Unity feature (ParticleArtLab_D_Rain_R04.unity,
    /// RainFieldR04). R1: each approved rate replays Codex's R04 capture exactly (same seed, breeze -65 / 0.35 / 5 s, rain
    /// and leaves reset together with a 20 s prewarm, 12 s at 30 fps): walkway splashes 867 / 1175 / 1486 and the impact
    /// CSV (kind, x, y per event) byte-identical to Evidence/Codex/T06/zone_D_rain_r04/capture/*_hits.csv; 12 s 1080p MP4
    /// per rate (leaves shown), 6 s PNG. R2: none drains the rain; R restarts rain + leaves at the same prewarmed state
    /// (repeatable, not empty); the impacts toggle changes pixels only around live impacts and never the simulation.
    /// R3: the R01 fallback scene still opens with the R01 RainField. R4: the rain panel is the one clock, pause / reset
    /// from either panel act on both. R5: key B shows the atlas actually used (v003 in R04, v001 in D_v001).
    /// Output in KAGURA_PAL_EVIDENCE: R04_*.mp4 / png, rain_r04_unity_playmode_report.md.
    /// </summary>
    public class RainR04PlayModeTests : LabTestBase
    {
        RainFieldR04 _rain;
        LeafField _leaves;
        LabStage _st;
        static readonly string[] Names = { "Light", "Medium", "Heavy" };
        static readonly int[] CodexSplashes = { 867, 1175, 1486 };
        protected override string ReportTitle => "T06 rain R03 rates + R04 impacts · zone D · Unity integration";
        protected override string FileStem => "rain_r04_unity";
        protected override void SetParticlesVisible(bool on) { _rain.SetRenderersEnabled(on); }
        protected override void StepSim(float dt) { _leaves.Step(dt); _rain.Step(dt); }

        IEnumerator Load(string scene = ParticleArtLabPaths.RainR04ScenePath, bool keepPanels = false)
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _st = Object.FindFirstObjectByType<LabStage>();
            _leaves = Object.FindFirstObjectByType<LeafField>();
            Assert.IsNotNull(_st); Assert.IsNotNull(_leaves);
            _cam = _st.cam; _st.keys = false; _st.SetX(800f);
            foreach (var p in Object.FindObjectsByType<LeafLabPanel>(FindObjectsSortMode.None)) { p.showPanel = false; p.enabled = keepPanels; }
            foreach (var p in Object.FindObjectsByType<RainR04Panel>(FindObjectsSortMode.None)) { p.showPanel = false; p.keys = false; p.enabled = keepPanels; }
            foreach (var p in Object.FindObjectsByType<RainLabPanel>(FindObjectsSortMode.None)) { p.showPanel = false; p.keys = false; p.enabled = false; }
            foreach (var d in Object.FindObjectsByType<ZoneDiagnostics>(FindObjectsSortMode.None)) { d.showPanel = false; d.SetAll(false); }
            if (!keepPanels) _leaves.autoStep = false;
            _leaves.prewarmSeconds = 20f;
            var w = _leaves.settings.wind; w.speed = -65f; w.gust = 0.35f; w.gustPeriod = 5f;
            _rain = Object.FindFirstObjectByType<RainFieldR04>();
            if (_rain != null) { if (!keepPanels) _rain.autoStep = false; _rain.prewarmSeconds = 20f; }
            InitRender();
        }

        void ResetBoth(int rate)
        {
            _rain.ApplyRate(rate);
            _leaves.ResetField();
            _rain.ResetField();
            System.Array.Clear(_rain.hitTotals, 0, 4);
            _rain.contacts.Clear();
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-3f, "rain and leaves must share the wind clock");
        }

        [UnityTest, Order(1)]
        public IEnumerator R1_Approved_Rates_Replay_Codex_Capture()
        {
            yield return Load();
            Assert.IsNotNull(_rain, "RainFieldR04 missing in the R04 scene");
            Assert.AreEqual(1, _rain.rate, "scene default = approved medium");
            Assert.AreEqual(0.55f, _rain.settings.intensity, 1e-6f);
#if UNITY_EDITOR
            Assert.AreEqual(ParticleArtLabPaths.LeafV003SheetAsset, AssetDatabase.GetAssetPath(_leaves.shapes[0]), "leaves must use the approved v003 sheet");
#endif
            Line("## R1. Approved rates against Codex's R04 capture (same seed, breeze, 20 s prewarm, 12 s at 30 fps)");
            for (int k = 0; k < 3; k++)
            {
                ResetBoth(k);
                _rain.recordingHits = true;
                int s0 = _rain.SplashTotal;
                Color32[] mid = null;
                yield return Run(12f, $"R04_{Names[k]}_12s_1080p.mp4", i => { if (i == 180) mid = Render(); });
                _rain.recordingHits = false;
                int splashes = _rain.SplashTotal - s0;
                var h = _rain.hitTotals;
                var mine = _rain.contacts.Select(c => $"{(int)c.z},{(int)c.x},{(int)c.y}").ToArray();
                var codexPath = Path.Combine(ParticleArtLabPaths.RainR04CodexCapture, Names[k] + "_hits.csv");
                var codex = File.ReadAllLines(codexPath);
                int firstDiff = -1;
                for (int i = 0; i < Mathf.Min(mine.Length, codex.Length); i++) if (mine[i] != codex[i]) { firstDiff = i; break; }
                File.WriteAllLines(Path.Combine(EvidenceDir, $"R04_{Names[k]}_hits_unity.csv"), mine);
                if (mid != null) SaveFull($"R04_{Names[k]}_t6s.png", mid);
                Line($"- {Names[k]} ({RainFieldR04.RateNames[k]}, streak profile {_rain.streakProfile}): walkway splashes {splashes} (Codex {CodexSplashes[k]}); impacts tiles {h[0]} · lantern caps {h[1]} · steps {h[2]} · plinths {h[3]}; impact events {mine.Length} vs Codex CSV {codex.Length} lines, first differing line {(firstDiff < 0 ? "none" : firstDiff.ToString())}");
                Metrics[$"{Names[k]}_splashes"] = splashes; Metrics[$"{Names[k]}_impacts"] = mine.Length;
                Assert.AreEqual(CodexSplashes[k], splashes, $"{Names[k]}: walkway splash count differs from the approved capture");
                Assert.AreEqual(codex.Length, mine.Length, $"{Names[k]}: impact event count differs");
                Assert.AreEqual(-1, firstDiff, $"{Names[k]}: impact event {firstDiff} differs from Codex's capture");
            }
            Line("- saved R04_{Light,Medium,Heavy}_12s_1080p.mp4 (leaves shown, v003 + v006), R04_*_t6s.png, R04_*_hits_unity.csv");
        }

        [UnityTest, Order(2)]
        public IEnumerator R2_Runtime_Switch_None_Reset_And_Impacts_Toggle()
        {
            yield return Load();
            Line("\n## R2. Runtime switching, none, reset and the impacts toggle");
            ResetBoth(2);
            for (int i = 0; i < 150; i++) StepSim(Dt);
            int drops = _rain.AliveDrops, hits = _rain.AliveHits;
            _rain.ApplyRate(-1);
            float t = 0f; while (_rain.AliveDrops + _rain.AliveSplashes + _rain.AliveHits > 0 && t < 6f) { StepSim(Dt); t += Dt; }
            Line($"- heavy for 5 s: {drops} drops and {hits} impacts alive; switched to none: everything gone after {t:0.00} s");
            Assert.Less(t, 6f, "rain did not drain after switching to none");
            _rain.ApplyRate(0); for (int i = 0; i < 90; i++) StepSim(Dt);
            Assert.Greater(_rain.AliveDrops, 0, "light rain did not start again");
            _rain.ApplyRate(1); for (int i = 0; i < 90; i++) StepSim(Dt);

            // Reset as the R key does it: a prewarmed restart (20 s), identical each time, on the same clock for leaves and rain
            var panel = Object.FindFirstObjectByType<RainR04Panel>();
            Assert.IsNotNull(panel, "RainR04Panel missing");
            panel.ResetAll();
            int d1 = _rain.AliveDrops, s1 = _rain.AliveSplashes, h1 = _rain.AliveHits, l1 = _leaves.AliveCount; float t1 = _rain.SimTime;
            for (int i = 0; i < 45; i++) StepSim(Dt);
            panel.ResetAll();
            Line($"- R (RainR04Panel.ResetAll, 20 s prewarm): restarts at the prewarmed state, not empty: drops {d1}, splashes {s1}, impacts {h1}, leaves {l1}, t {t1:0.00} s; a second R gives drops {_rain.AliveDrops}, leaves {_leaves.AliveCount}, t {_rain.SimTime:0.00} s");
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-3f, "R must put leaves and rain on the same clock");
            Assert.AreEqual(t1, _rain.SimTime, 1e-3f); Assert.AreEqual(d1, _rain.AliveDrops, "R is not repeatable"); Assert.AreEqual(l1, _leaves.AliveCount, "R is not repeatable (leaves)");
            Assert.AreEqual(h1, _rain.AliveHits); Assert.AreEqual(s1, _rain.AliveSplashes);
            Assert.Greater(d1, 0, "after R the medium rain is prewarmed, so drops are in the air");
            _rain.ResetFieldNoPrewarm();
            Assert.AreEqual(0, _rain.AliveDrops); Assert.AreEqual(0, _rain.AliveSplashes); Assert.AreEqual(0, _rain.AliveHits);
            Line("- ResetFieldNoPrewarm (not bound to a key; used by tests): drops, splashes and impacts 0 in the same frame");

            // impacts toggle: only the drawing changes, only where impacts are, and the simulation is not reset
            _rain.impacts = true; _rain.ApplyRate(1); ResetBoth(1);
            for (int i = 0; i < 30; i++) StepSim(Dt);
            var hitList = new List<Vector3>(); _rain.CopyHits(hitList);
            Assert.Greater(hitList.Count, 0, "no live impacts to toggle");
            float simT = _rain.SimTime; int dropsBefore = _rain.AliveDrops, contactsBefore = _rain.contacts.Count;
            _st.character.gameObject.SetActive(false); yield return null; // character idle animates between frames: keep it out of the comparison
            _rain.impacts = false; _rain.WriteParticles(); var off = Render();
            _rain.impacts = true; _rain.WriteParticles(); var on = Render();
            _st.character.gameObject.SetActive(true);
            var changed = ChangedSet(on, off, new RectInt(0, 0, RW, RH));
            SaveFull("R04_impacts_toggle_off.png", off); SaveFull("R04_impacts_toggle_on.png", on);
            var diffImg = new Color32[on.Length]; for (int i = 0; i < diffImg.Length; i++) diffImg[i] = new Color32(0, 0, 0, 255);
            foreach (int idx in changed) diffImg[idx] = new Color32(255, 80, 200, 255);
            SaveFull("R04_impacts_toggle_diff.png", diffImg);
            var zones = hitList.Select(hp => { float up = Mathf.Max(130f, -hp.z * 800f + 40f), side = 48f + Mathf.Max(0f, -hp.z) * 800f * 0.6f; var a = ArtToScreen(hp.x - side, hp.y - up); var b = ArtToScreen(hp.x + side, hp.y + 14f); return new Rect(a.x, a.y, b.x - a.x, b.y - a.y); }).ToList(); // impact splash + the drop still falling onto it (t < 0, 800 px/s)
            int outside = 0;
            foreach (int idx in changed) { int x = idx % RW, yTop = RH - 1 - idx / RW; if (!zones.Any(r => r.Contains(new Vector2(x + 0.5f, yTop + 0.5f)))) outside++; }
            Line($"- impacts toggle (same frame, medium, {hitList.Count} live impacts): {changed.Count} px change, {outside} of them outside the impact areas; sim time, drops and contacts unchanged ({simT:0.00} s, {dropsBefore}, {contactsBefore})");
            Metrics["impacts_toggle_px"] = changed.Count; Metrics["impacts_toggle_outside_px"] = outside;
            Assert.Greater(changed.Count, 0, "impacts on/off changes nothing on screen");
            Assert.AreEqual(0, outside, "impacts toggle changed pixels away from any impact");
            Assert.AreEqual(simT, _rain.SimTime, 1e-6f); Assert.AreEqual(dropsBefore, _rain.AliveDrops); Assert.AreEqual(contactsBefore, _rain.contacts.Count);
            // and toggling does not alter the trajectories: same run with impacts flipped midway gives the same events
            var runA = new List<string>(); var runB = new List<string>();
            for (int pass = 0; pass < 2; pass++)
            {
                _rain.impacts = true; ResetBoth(1); _rain.recordingHits = true;
                for (int i = 0; i < 120; i++) { if (pass == 1 && i == 40) _rain.impacts = false; if (pass == 1 && i == 80) _rain.impacts = true; StepSim(Dt); }
                _rain.recordingHits = false;
                (pass == 0 ? runA : runB).AddRange(_rain.contacts.Select(c => $"{(int)c.z},{(int)c.x},{(int)c.y}"));
            }
            Line($"- impacts flipped off at 1.3 s and on at 2.7 s: {runB.Count} impact events vs {runA.Count} without flipping, identical {runA.SequenceEqual(runB)}");
            CollectionAssert.AreEqual(runA, runB, "turning impacts off/on changed the simulation");
        }

        [UnityTest, Order(4)]
        public IEnumerator R4_One_Clock_Pause_And_Reset_Through_Both_Panels()
        {
            yield return Load(keepPanels: true);
            Line("\n## R4. One clock: rain panel steps both, pause / reset from either panel (public methods the keys and buttons call; real key presses not simulated)");
            var panel = Object.FindFirstObjectByType<RainR04Panel>();
            var lp = Object.FindFirstObjectByType<LeafLabPanel>();
            Assert.IsNotNull(panel); Assert.IsNotNull(lp);
            Assert.IsTrue(panel.driveClock, "R04 scene: the rain panel must drive the clock");
            Assert.AreSame(panel, lp.transport, "leaf panel is not linked to the rain panel");
            Assert.IsFalse(_leaves.autoStep, "leaves must not step on their own in the R04 scene");
            Assert.IsFalse(_rain.autoStep, "rain must not step on its own in the R04 scene");
            panel.ResetAll();
            for (int i = 0; i < 30; i++) { yield return null; Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f, $"frame {i}: leaves and rain clocks differ"); }
            float t0 = _rain.SimTime;
            Assert.Greater(t0, 20f, "the clock did not advance");
            lp.PressPause();
            Assert.IsTrue(panel.Paused && _leaves.paused && _rain.paused, "leaf-panel pause did not pause both");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(t0, _rain.SimTime, 1e-6f, "rain advanced while paused"); Assert.AreEqual(t0, _leaves.SimTime, 1e-4f, "leaves advanced while paused");
            panel.TogglePause();
            Assert.IsFalse(panel.Paused || _leaves.paused || _rain.paused, "rain-panel resume did not resume both");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.Greater(_rain.SimTime, t0);
            lp.PressReset();
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f, "leaf-panel reset did not reset both");
            Assert.AreEqual(_rain.prewarmSeconds, _rain.SimTime, 0.05f);
            Line($"- 30 frames in step (max clock difference 0); leaf-panel Pause froze both at {t0:0.00} s for 10 frames; rain-panel Resume restarted both; leaf-panel Reset put both at {_rain.SimTime:0.00} s");
        }

        [UnityTest, Order(5)]
        public IEnumerator R5_Leaf_Atlas_Cycle_Reports_The_Real_Atlas()
        {
            Line("\n## R5. Key B leaf atlas cycle (label from the sprite's real asset path)");
            foreach (var (scene, start) in new[] { (ParticleArtLabPaths.RainR04ScenePath, 2), (ParticleArtLabPaths.ZoneDScenePath, 0) })
            {
                yield return Load(scene);
                var lp = Object.FindFirstObjectByType<LeafLabPanel>();
                Assert.IsNotNull(lp);
                Assert.AreEqual(start, lp.CurrentLeafSet, $"{scene}: wrong starting atlas");
                var seen = new List<string> { lp.CurrentLeafSetLabel };
                for (int k = 1; k <= 3; k++)
                {
                    lp.CycleLeafSet();
                    int want = (start + k) % 3;
                    Assert.AreEqual(want, lp.CurrentLeafSet, $"{scene}: press {k} shows the wrong atlas");
#if UNITY_EDITOR
                    foreach (var ps in _leaves.systems) if (ps != null) Assert.AreEqual(LeafLabPanel.LeafSetSheets[want], AssetDatabase.GetAssetPath(ps.textureSheetAnimation.GetSprite(0).texture), "particle systems do not show the atlas the panel reports");
#endif
                    seen.Add(lp.CurrentLeafSetLabel);
                }
                Line($"- {Path.GetFileName(scene)}: {string.Join(" → ", seen)}");
            }
        }

        [UnityTest, Order(3)]
        public IEnumerator R3_R01_Fallback_Scene_Still_Opens()
        {
            yield return Load(ParticleArtLabPaths.RainR01ScenePath);
            var r01 = Object.FindFirstObjectByType<RainField>();
            Assert.IsNotNull(r01, "R01 RainField missing: the fallback scene is broken");
            Assert.IsNull(Object.FindFirstObjectByType<RainFieldR04>(), "R01 scene must not carry the R04 field");
            Line($"\n## R3. R01 fallback\n- ParticleArtLab_D_Rain_R01.unity opens with the R01 RainField (intensity {r01.settings.intensity:0.00}, splash life {r01.settings.splashLife:0.00} s), no R04 field");
        }
    }
}
