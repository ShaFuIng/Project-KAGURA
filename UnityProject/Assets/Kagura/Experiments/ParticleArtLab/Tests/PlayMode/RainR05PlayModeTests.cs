using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// R05 CANDIDATE (eave drips, canopy drips, basin ripples; Codex Evidence/Codex/T06/zone_D_rain_r05, not approved) in its own
    /// scene ParticleArtLab_D_Rain_R05.unity on top of the approved R03 rates + R04 impacts. R04 stays the regression baseline.
    /// W1: each rate replays Codex's R05 capture (same seed, breeze -65 / 0.35 / 5 s, 20 s prewarm, 12 s at 30 fps): water event
    /// CSV line by line, ripple pixel set, R04 impact CSV and walkway splashes unchanged; MP4 + 6 s PNG per rate.
    /// W2: every ripple pixel lies on the approved mask_basin (alpha 255). W3: the Q drawing toggle changes pixels only near live
    /// drips / ripples and never the simulation. W4: none drains the drips too, R restarts them at the prewarm (repeatable),
    /// one clock with the leaves. W5: the R04 scene keeps R05 off (no drips simulated). W6: simulated Q key.
    /// Output in KAGURA_PAL_EVIDENCE: R05_*.mp4 / png / csv, rain_r05_unity_playmode_report.md.
    /// </summary>
    public class RainR05PlayModeTests : LabTestBase
    {
        RainFieldR04 _rain;
        LeafField _leaves;
        LabStage _st;
        static readonly string[] Names = { "Light", "Medium", "Heavy" };
        static readonly int[] CodexSplashes = { 867, 1175, 1486 };
        // Codex README event counts per 12 s (left eave, right eave, canopy, basin), written out here as an independent expectation
        static readonly int[][] CodexWater = { new[] { 11, 8, 31, 9 }, new[] { 14, 12, 41, 11 }, new[] { 18, 16, 56, 12 } };
        protected override string ReportTitle => "T06 rain R05 CANDIDATE (eave + canopy drips, basin ripples) · zone D · Unity";
        protected override string FileStem => "rain_r05_unity";
        protected override void SetParticlesVisible(bool on) { _rain.SetRenderersEnabled(on); }
        protected override void StepSim(float dt) { _leaves.Step(dt); _rain.Step(dt); }

        IEnumerator Load(string scene = ParticleArtLabPaths.RainR05ScenePath, bool keepPanels = false)
        {
#if UNITY_EDITOR
            Assert.IsTrue(File.Exists(scene), "scene missing: " + scene);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _st = Object.FindFirstObjectByType<LabStage>();
            _leaves = Object.FindFirstObjectByType<LeafField>();
            _rain = Object.FindFirstObjectByType<RainFieldR04>();
            Assert.IsNotNull(_st); Assert.IsNotNull(_leaves); Assert.IsNotNull(_rain);
            _cam = _st.cam; _st.keys = false; _st.SetX(800f);
            foreach (var p in Object.FindObjectsByType<LeafLabPanel>(FindObjectsSortMode.None)) { p.showPanel = false; p.enabled = keepPanels; }
            foreach (var p in Object.FindObjectsByType<RainR04Panel>(FindObjectsSortMode.None)) { p.showPanel = false; p.keys = keepPanels; p.enabled = keepPanels; }
            foreach (var d in Object.FindObjectsByType<ZoneDiagnostics>(FindObjectsSortMode.None)) { d.showPanel = false; d.SetAll(false); }
            if (!keepPanels) { _leaves.autoStep = false; _rain.autoStep = false; }
            _leaves.prewarmSeconds = 20f; _rain.prewarmSeconds = 20f;
            var w = _leaves.settings.wind; w.speed = -65f; w.gust = 0.35f; w.gustPeriod = 5f;
            InitRender();
        }

        void ResetBoth(int rate)
        {
            _rain.ApplyRate(rate);
            _leaves.ResetField();
            _rain.ResetField();
            System.Array.Clear(_rain.hitTotals, 0, 4);
            System.Array.Clear(_rain.waterEvents, 0, 5);
            _rain.contacts.Clear(); _rain.waterLog.Clear(); _rain.rippleFootprint.Clear(); _rain.ringPoints = _rain.clipped = 0;
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-3f, "rain and leaves must share the wind clock");
        }

        static int FirstDiff(IList<string> a, IList<string> b) { for (int i = 0; i < Mathf.Min(a.Count, b.Count); i++) if (a[i] != b[i]) return i; return a.Count == b.Count ? -1 : Mathf.Min(a.Count, b.Count); }

        static HashSet<int> MaskBasin()
        {
            var bytes = File.ReadAllBytes(Path.Combine(ParticleArtLabPaths.ZoneDApprovedDir, "mask_basin.png"));
            var t = new Texture2D(2, 2); t.LoadImage(bytes);
            var px = t.GetPixels32(); int w = t.width, h = t.height;
            var set = new HashSet<int>();
            for (int i = 0; i < px.Length; i++) if (px[i].a == 255) { int x = i % w, yBottom = i / w; set.Add((h - 1 - yBottom) * w + x); }
            Object.Destroy(t);
            return set;
        }

        [UnityTest, Order(1)]
        public IEnumerator W1_Rates_Replay_Codex_R05_Capture()
        {
            yield return Load();
            Assert.IsTrue(_rain.r05Water, "R05 scene must simulate the R05 candidate");
            Assert.AreEqual(1, _rain.rate, "scene default = approved medium");
#if UNITY_EDITOR
            Assert.AreEqual(ParticleArtLabPaths.LeafV003SheetAsset, AssetDatabase.GetAssetPath(_leaves.shapes[0]), "leaves must use the approved v003 sheet");
#endif
            Line("## W1. R05 candidate against Codex's R05 capture (same seed, breeze, 20 s prewarm, 12 s at 30 fps)");
            for (int k = 0; k < 3; k++)
            {
                ResetBoth(k);
                _rain.recordingHits = true;
                int s0 = _rain.SplashTotal;
                Color32[] mid = null;
                yield return Run(12f, $"R05_{Names[k]}_12s_1080p.mp4", i => { if (i == 180) mid = Render(); });
                _rain.recordingHits = false;
                int splashes = _rain.SplashTotal - s0;
                var water = _rain.waterLog.ToArray();
                var codexWater = File.ReadAllLines(Path.Combine(ParticleArtLabPaths.RainR05CodexCapture, Names[k] + "_water.csv")).Where(l => l.Length > 0).ToArray();
                var hits = _rain.contacts.Select(c => $"{(int)c.z},{(int)c.x},{(int)c.y}").ToArray();
                var codexHits = File.ReadAllLines(Path.Combine(ParticleArtLabPaths.RainR05CodexCapture, Names[k] + "_hits.csv")).Where(l => l.Length > 0).ToArray();
                var r04Hits = File.ReadAllLines(Path.Combine(ParticleArtLabPaths.RainR04CodexCapture, Names[k] + "_hits.csv")).Where(l => l.Length > 0).ToArray();
                var ring = new HashSet<string>(_rain.rippleFootprint.Select(p => $"{p % 1632},{p / 1632}"));
                var codexRing = new HashSet<string>(File.ReadAllLines(Path.Combine(ParticleArtLabPaths.RainR05CodexCapture, Names[k] + "_ring.csv")).Where(l => l.Length > 0));
                File.WriteAllLines(Path.Combine(EvidenceDir, $"R05_{Names[k]}_water_unity.csv"), water);
                File.WriteAllLines(Path.Combine(EvidenceDir, $"R05_{Names[k]}_ring_unity.csv"), ring.OrderBy(s => s));
                File.WriteAllLines(Path.Combine(EvidenceDir, $"R05_{Names[k]}_hits_unity.csv"), hits);
                if (mid != null) SaveFull($"R05_{Names[k]}_t6s.png", mid);
                var ev = _rain.waterEvents;
                int wd = FirstDiff(water, codexWater), hd = FirstDiff(hits, codexHits);
                Line($"- {Names[k]}: water events left {ev[0]} · right {ev[1]} · canopy {ev[2]} · basin {ev[3]} (Codex README {string.Join("/", CodexWater[k])}); water CSV {water.Length} vs Codex {codexWater.Length} lines, first differing line {(wd < 0 ? "none" : wd.ToString())}; ripple pixels {ring.Count} vs Codex {codexRing.Count}, same set {ring.SetEquals(codexRing)}; walkway splashes {splashes} (Codex {CodexSplashes[k]}); impact events {hits.Length}, first differing line vs R05 capture {(hd < 0 ? "none" : hd.ToString())}, identical to the approved R04 capture {hits.SequenceEqual(r04Hits)}");
                Metrics[$"{Names[k]}_water"] = water.Length; Metrics[$"{Names[k]}_ring_px"] = ring.Count; Metrics[$"{Names[k]}_splashes"] = splashes;
                CollectionAssert.AreEqual(CodexWater[k], ev.Take(4).ToArray(), $"{Names[k]}: drip / ripple event counts differ from Codex's README");
                Assert.AreEqual(-1, wd, $"{Names[k]}: water event line {wd} differs from Codex's capture");
                Assert.IsTrue(ring.SetEquals(codexRing), $"{Names[k]}: ripple pixel set differs from Codex's capture");
                Assert.AreEqual(CodexSplashes[k], splashes, $"{Names[k]}: walkway splashes changed (R03 must be untouched)");
                Assert.AreEqual(-1, hd, $"{Names[k]}: impact event {hd} differs from Codex's R05 capture");
                CollectionAssert.AreEqual(r04Hits, hits, $"{Names[k]}: R05 changed the approved R04 impacts");
            }
            Line("- saved R05_{Light,Medium,Heavy}_12s_1080p.mp4 (leaves shown, v003 + v006), R05_*_t6s.png, R05_*_{water,ring,hits}_unity.csv");
        }

        [UnityTest, Order(2)]
        public IEnumerator W2_Ripples_Only_On_The_Approved_Basin_Mask()
        {
            yield return Load();
            Line("\n## W2. Ripple pixels vs the approved mask_basin (alpha 255)");
            var mask = MaskBasin();
            var b = RainFieldR04.BasinWetBounds;
            for (int j = 0; j < 9; j++) for (int i = 0; i < 6; i += 2) for (int x = b[j, i]; x <= b[j, i + 1]; x++) Assert.IsTrue(mask.Contains((581 + j) * 1632 + x), $"basin bound ({x},{581 + j}) is not on the mask");
            int boundPx = 0; for (int j = 0; j < 9; j++) for (int i = 0; i < 6; i += 2) boundPx += b[j, i + 1] - b[j, i] + 1;
            int maskRows = mask.Count(p => p / 1632 >= 581 && p / 1632 <= 589);
            Assert.AreEqual(maskRows, boundPx, "basin bounds must be exactly the mask on rows 581-589");
            for (int k = 0; k < 3; k++)
            {
                ResetBoth(k); _rain.recordingHits = true;
                for (int i = 0; i < 360; i++) { StepSim(Dt); _rain.WriteParticles(); }
                _rain.recordingHits = false;
                int outside = _rain.rippleFootprint.Count(p => !mask.Contains(p));
                Line($"- {Names[k]}: {_rain.rippleFootprint.Count} distinct ripple pixels, {outside} outside mask_basin; {_rain.clipped} ripple samples clipped (not drawn) at the stone / ladles");
                Assert.Greater(_rain.rippleFootprint.Count, 0); Assert.AreEqual(0, outside, $"{Names[k]}: ripple drawn off the basin");
            }
            Line($"- mask_basin rows 581-589: {maskRows} px = the 27 runs the field uses");
        }

        [UnityTest, Order(3)]
        public IEnumerator W3_Q_Toggle_Changes_Drawing_Only()
        {
            yield return Load();
            Line("\n## W3. R05 drawing toggle (Q): pixels near live drips only, simulation unchanged");
            ResetBoth(1);
            int guard = 0; while (_rain.AliveBeads < 3 && guard++ < 300) StepSim(Dt);
            Assert.GreaterOrEqual(_rain.AliveBeads, 1, "no live drips to toggle");
            float simT = _rain.SimTime; int beads = _rain.AliveBeads, drops = _rain.AliveDrops;
            _st.character.gameObject.SetActive(false); _leaves.SetRenderersEnabled(false); yield return null;
            _rain.r05Visible = false; _rain.WriteParticles(); var off = Render();
            _rain.r05Visible = true; _rain.WriteParticles(); var on = Render();
            _st.character.gameObject.SetActive(true); _leaves.SetRenderersEnabled(true);
            var changed = ChangedSet(on, off, new RectInt(0, 0, RW, RH));
            SaveFull("R05_toggle_off.png", off); SaveFull("R05_toggle_on.png", on);
            var diffImg = new Color32[on.Length]; for (int i = 0; i < diffImg.Length; i++) diffImg[i] = new Color32(0, 0, 0, 255);
            foreach (int idx in changed) diffImg[idx] = new Color32(80, 200, 255, 255);
            SaveFull("R05_toggle_diff.png", diffImg);
            // drip paths: left eave (1041..1048, 396..744), right eave (1491..1498, 396..744), canopy tips to the walkway, basin
            var zones = new List<Rect>();
            void Z(float x0, float y0, float x1, float y1) { var a = ArtToScreen(x0, y0); var c = ArtToScreen(x1, y1); zones.Add(new Rect(a.x, a.y, c.x - a.x, c.y - a.y)); }
            Z(1041 - 40, 385, 1048 + 40, 760); Z(1491 - 40, 385, 1498 + 40, 760); Z(0, 55, 1010, 770); Z(1195, 565, 1365, 605); // canopy drips drift left with the wind
            int outside = 0;
            foreach (int idx in changed) { int x = idx % RW, yTop = RH - 1 - idx / RW; if (!zones.Any(r => r.Contains(new Vector2(x + 0.5f, yTop + 0.5f)))) outside++; }
            Line($"- same frame, medium, {beads} live drips: {changed.Count} px change, {outside} outside the drip / basin areas; sim time and counts unchanged ({simT:0.00} s)");
            Assert.Greater(changed.Count, 0, "R05 on/off changes nothing on screen");
            Assert.AreEqual(0, outside, "R05 toggle changed pixels away from the drips / basin");
            Assert.AreEqual(simT, _rain.SimTime, 1e-6f); Assert.AreEqual(beads, _rain.AliveBeads); Assert.AreEqual(drops, _rain.AliveDrops);
            var runA = new List<string>(); var runB = new List<string>();
            for (int pass = 0; pass < 2; pass++)
            {
                _rain.r05Visible = true; ResetBoth(1); _rain.recordingHits = true;
                for (int i = 0; i < 150; i++) { if (pass == 1 && i == 40) _rain.r05Visible = false; if (pass == 1 && i == 100) _rain.r05Visible = true; StepSim(Dt); _rain.WriteParticles(); }
                _rain.recordingHits = false;
                (pass == 0 ? runA : runB).AddRange(_rain.waterLog.Concat(_rain.contacts.Select(c => $"h{(int)c.z},{(int)c.x},{(int)c.y}")));
            }
            Line($"- R05 hidden 1.3-3.3 s: {runB.Count} water + impact events vs {runA.Count} without hiding, identical {runA.SequenceEqual(runB)}");
            CollectionAssert.AreEqual(runA, runB, "hiding R05 changed the simulation");
        }

        [UnityTest, Order(4)]
        public IEnumerator W4_None_Drains_Drips_R_Restarts_One_Clock()
        {
            yield return Load(keepPanels: true);
            Line("\n## W4. None / R / one clock (panel enabled, handlers called directly)");
            var panel = Object.FindFirstObjectByType<RainR04Panel>();
            Assert.IsNotNull(panel); Assert.IsTrue(panel.driveClock);
            var lp = Object.FindFirstObjectByType<LeafLabPanel>(); Assert.AreSame(panel, lp.transport);
            panel.ResetAll();
            for (int i = 0; i < 30; i++) { yield return null; Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f, "one clock"); }
            Assert.Greater(_rain.AliveBeads, 0, "medium rain after the prewarm must have drips");
            int rr = _rain.ResetCount;
            _rain.ApplyRate(-1);
            Assert.IsTrue(panel.Draining);
            int ev0 = _rain.waterEvents.Sum(); float t = 0f;
            while (panel.Draining && t < 8f) { yield return null; t += Dt; }
            Assert.IsFalse(panel.Draining, "drips did not finish after none");
            Assert.AreEqual(0, _rain.AliveBeads);
            int ev1 = _rain.waterEvents.Sum();
            for (int i = 0; i < 60; i++) yield return null;
            Assert.AreEqual(ev1, _rain.waterEvents.Sum(), "drips kept starting with no rain");
            Assert.AreEqual(rr, _rain.ResetCount, "none must not reset");
            Line($"- none: emission and new drips stop, {ev1 - ev0} drips already forming finished, everything gone after {t:0.00} s, no reset");
            _rain.ApplyRate(1);
            panel.ResetAll(); int b1 = _rain.AliveBeads, d1 = _rain.AliveDrops; float t1 = _rain.SimTime;
            for (int i = 0; i < 20; i++) yield return null;
            panel.ResetAll();
            Assert.AreEqual(t1, _rain.SimTime, 1e-3f); Assert.AreEqual(b1, _rain.AliveBeads, "R is not repeatable (drips)"); Assert.AreEqual(d1, _rain.AliveDrops);
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f);
            Line($"- R: prewarmed restart, drips {b1}, drops {d1}, t {t1:0.00} s, repeatable; leaves on the same clock");
        }

        [UnityTest, Order(5)]
        public IEnumerator W5_R04_Scene_Keeps_R05_Off()
        {
            yield return Load(ParticleArtLabPaths.RainR04ScenePath);
            Line("\n## W5. Approved R04 scene");
            Assert.IsFalse(_rain.r05Water, "the R04 scene must not run the R05 candidate");
            ResetBoth(2);
            for (int i = 0; i < 300; i++) { StepSim(Dt); _rain.WriteParticles(); }
            Assert.AreEqual(0, _rain.AliveBeads); Assert.AreEqual(0, _rain.waterEvents.Sum());
            Line("- ParticleArtLab_D_Rain_R04.unity: r05Water off, 10 s heavy rain, 0 drips / ripples (R04 regression stays in RainR04PlayModeTests R1)");
        }

        [UnityTest, Order(6)]
        public IEnumerator W6_Simulated_Q_Key()
        {
            yield return Load(keepPanels: true);
            Line("\n## W6. Key Q (simulated keyboard input)");
            var savedBg = InputSystem.settings.backgroundBehavior; var savedEd = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var kb = InputSystem.AddDevice<Keyboard>("KaguraSimKeyboardR05"); kb.MakeCurrent();
            try
            {
                yield return null;
                int rr = _rain.ResetCount, lr = _leaves.ResetCount;
                Assert.IsTrue(_rain.r05Visible);
                for (int n = 0; n < 2; n++)
                {
                    InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Q)); yield return null;
                    Assert.IsTrue(kb[Key.Q].isPressed, "simulated Q not delivered");
                    InputSystem.QueueStateEvent(kb, new KeyboardState()); yield return null;
                    Assert.AreEqual(n == 0 ? false : true, _rain.r05Visible, $"Q press {n + 1}");
                }
                Assert.AreEqual(rr, _rain.ResetCount); Assert.AreEqual(lr, _leaves.ResetCount);
                Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f);
                Line("- Q hides then shows the R05 drips; no reset, one clock");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                InputSystem.settings.backgroundBehavior = savedBg; InputSystem.settings.editorInputBehaviorInPlayMode = savedEd;
            }
        }
    }
}
