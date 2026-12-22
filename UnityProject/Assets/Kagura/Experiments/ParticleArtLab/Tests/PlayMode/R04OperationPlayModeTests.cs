using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
    /// D_Rain_R04 operated with its panels ENABLED and keys ON, driven by a SIMULATED keyboard (Input System virtual
    /// device, events queued per frame: this is simulated input, not a person at the keyboard). The panels' Update reads
    /// the keys exactly as in the Editor. IMGUI buttons are not clicked: they call the same public methods (PressPause /
    /// PressReset / TogglePause / ResetAll / CycleLeafSet), which O4 calls directly and labels as such.
    /// O1 B cycles the leaf atlas twice round (identity by texture GUID on all particle systems, 8 shapes in order);
    /// R returns to the scene default. O2 Space pauses rain + leaves + shared wind together, Space resumes, one R = exactly one
    /// reset of each system at the 20 s prewarm. O3 5/6/7/8 rates, 4 impacts, 9 leaves shown: none of them resets anything,
    /// 5 stops emission and the drops in the air finish (draining), R is the full reset. O4 button handlers.
    /// O5 recordings: R04_keys_atlas_cycle_1080p.mp4 and R04_keys_pause_resume_reset_1080p.mp4 with a per-frame CSV.
    /// </summary>
    public class R04OperationPlayModeTests : LabTestBase
    {
        RainFieldR04 _rain; LeafField _leaves; LabStage _st; RainR04Panel _panel; LeafLabPanel _lp;
        Keyboard _kb;
        InputSettings.BackgroundBehavior _savedBg; InputSettings.EditorInputBehaviorInPlayMode _savedEditorInput; bool _inputSaved;
        protected override string ReportTitle => "D_Rain_R04 operation with simulated keyboard input";
        protected override string FileStem => "r04_operation";
        protected override void SetParticlesVisible(bool on) { _rain.SetRenderersEnabled(on); _leaves.SetRenderersEnabled(on); }
        protected override void StepSim(float dt) { _panel.StepBoth(dt); }

        IEnumerator Load()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ParticleArtLabPaths.RainR04ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _st = Object.FindFirstObjectByType<LabStage>(); _rain = Object.FindFirstObjectByType<RainFieldR04>(); _leaves = Object.FindFirstObjectByType<LeafField>();
            _panel = Object.FindFirstObjectByType<RainR04Panel>(); _lp = Object.FindFirstObjectByType<LeafLabPanel>();
            Assert.IsNotNull(_st); Assert.IsNotNull(_rain); Assert.IsNotNull(_leaves); Assert.IsNotNull(_panel); Assert.IsNotNull(_lp);
            Assert.IsTrue(_panel.enabled && _panel.keys, "rain panel must be enabled with keys on");
            Assert.IsTrue(_lp.enabled, "leaf panel must be enabled");
            Assert.AreSame(_panel, _lp.transport);
            _st.keys = false; // character movement keys are not under test
            foreach (var d in Object.FindObjectsByType<ZoneDiagnostics>(FindObjectsSortMode.None)) { d.showPanel = false; d.SetAll(false); }
            _cam = _st.cam;
            InitRender();
            // batch mode has no focused Game view: let the simulated keyboard's events through regardless of focus
            _savedBg = InputSystem.settings.backgroundBehavior; _savedEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode; _inputSaved = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _kb = InputSystem.AddDevice<Keyboard>("KaguraSimKeyboard");
            _kb.MakeCurrent();
            _panel.ResetAll();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator RemoveKeyboard()
        {
            if (_kb != null) { InputSystem.RemoveDevice(_kb); _kb = null; }
            if (_inputSaved) { InputSystem.settings.backgroundBehavior = _savedBg; InputSystem.settings.editorInputBehaviorInPlayMode = _savedEditorInput; _inputSaved = false; }
            yield return null;
        }

        /// <summary>Press and release one key through the Input System (simulated). The panels see wasPressedThisFrame in
        /// the frame after the press is queued.</summary>
        IEnumerator Press(Key k)
        {
            InputSystem.QueueStateEvent(_kb, new KeyboardState(k));
            yield return null;
            Assert.IsTrue(_kb[k].isPressed, $"simulated key {k} was not delivered (Input System update mode)");
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;
        }

        static string Guid(string path) {
#if UNITY_EDITOR
            return AssetDatabase.AssetPathToGUID(path);
#else
            return "";
#endif
        }

        void AssertAtlas(int want, string when)
        {
            Assert.AreEqual(want, _lp.CurrentLeafSet, $"{when}: panel reports the wrong atlas");
            // label and approval status checked against values written here, independently of the panel's own table
            string[] expected = { "v001 approved (fallback / historical baseline)", "v002 CANDIDATE (comparison only, not approved)", "v003 approved 2026-12-17 (ArtSource/Approved/VFX/env02_leaves_v003)" };
            Assert.AreEqual(expected[want], _lp.CurrentLeafSetLabel, $"{when}: label");
            if (want == 1) StringAssert.Contains("not approved", _lp.CurrentLeafSetLabel); else { StringAssert.DoesNotContain("CANDIDATE", _lp.CurrentLeafSetLabel); StringAssert.Contains("approved", _lp.CurrentLeafSetLabel); }
            string[] sheetEnd = { "env02_64_v001_sheet.png", "env02_64_v002_sheet.png", "env02_64_v003_sheet.png" };
            StringAssert.EndsWith(sheetEnd[want], LeafLabPanel.LeafSetSheets[want], $"{when}: atlas path");
#if UNITY_EDITOR
            var set = AssetDatabase.LoadAllAssetsAtPath(LeafLabPanel.LeafSetSheets[want]).OfType<Sprite>().OrderBy(s => s.name).ToArray();
            Assert.AreEqual(8, set.Length);
            string g = Guid(LeafLabPanel.LeafSetSheets[want]);
            Assert.AreEqual(24, _leaves.systems.Length, $"{when}: leaf particle system count");
            for (int i = 0; i < _leaves.systems.Length; i++)
            {
                var ps = _leaves.systems[i];
                Assert.IsNotNull(ps, $"{when}: system {i} missing");
                Assert.AreEqual(1, ps.textureSheetAnimation.spriteCount, $"{when}: system {i} has no sprite");
                var sp = ps.textureSheetAnimation.GetSprite(0);
                Assert.IsTrue(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sp.texture, out string sg, out long _));
                Assert.AreEqual(g, sg, $"{when}: system {i} draws another atlas");
                Assert.AreSame(set[i % 8], sp, $"{when}: system {i} shape {i % 8 + 1} is not frame {i % 8 + 1:00} of the atlas");
            }
#endif
        }

        [UnityTest, Order(1)]
        public IEnumerator O1_Key_B_Two_Full_Rounds_Then_R_Restores_Default()
        {
            yield return Load();
            Line("## O1. Key B (simulated), two full rounds; identity by texture GUID on all leaf particle systems");
            Assert.AreEqual(2, _lp.DefaultLeafSet, "R04 scene default must be the approved v003");
            AssertAtlas(2, "start");
            var seen = new List<string> { _lp.CurrentLeafSetLabel };
            for (int k = 1; k <= 6; k++)
            {
                yield return Press(Key.B);
                AssertAtlas((2 + k) % 3, $"B press {k}");
                seen.Add(_lp.CurrentLeafSetLabel);
            }
            yield return Press(Key.B); // now v001
            AssertAtlas(0, "B press 7");
            int lr = _leaves.ResetCount, rr = _rain.ResetCount;
            yield return Press(Key.R);
            AssertAtlas(2, "after R");
            Assert.AreEqual(lr + 1, _leaves.ResetCount, "one R must reset the leaves exactly once"); Assert.AreEqual(rr + 1, _rain.ResetCount, "one R must reset the rain exactly once");
            Line($"- start + 6 presses: {string.Join(" → ", seen)}");
            Line($"- press 7 → v001, then R → {_lp.CurrentLeafSetLabel} (scene default); leaves reset {_leaves.ResetCount - lr}×, rain reset {_rain.ResetCount - rr}×");
            Line($"- GUIDs: v001 {Guid(LeafLabPanel.LeafSetSheets[0])}, v002 {Guid(LeafLabPanel.LeafSetSheets[1])}, v003 {Guid(LeafLabPanel.LeafSetSheets[2])}; all {_leaves.systems.Count(s => s != null)} systems checked per step");
        }

        [UnityTest, Order(2)]
        public IEnumerator O2_Space_Pause_Resume_And_One_R_Is_One_Reset()
        {
            yield return Load();
            Line("\n## O2. Space / R (simulated)");
            for (int i = 0; i < 15; i++) yield return null;
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f);
            yield return Press(Key.Space);
            Assert.IsTrue(_panel.Paused && _leaves.paused && _rain.paused, "Space did not pause both");
            float t = _rain.SimTime, tl = _leaves.SimTime; var w = _leaves.Wind; float ws = w.speed, wg = w.gust, rs = _rain.CurrentWindSpeed, rg = _rain.CurrentWindGust;
            int alive = _leaves.AliveCount, drops = _rain.AliveDrops;
            for (int i = 0; i < 20; i++) yield return null;
            Assert.AreEqual(t, _rain.SimTime, 1e-6f, "rain moved while paused"); Assert.AreEqual(tl, _leaves.SimTime, 1e-6f, "leaves moved while paused");
            Assert.AreEqual(rs, _rain.CurrentWindSpeed, 1e-6f, "rain wind moved while paused"); Assert.AreEqual(rg, _rain.CurrentWindGust, 1e-6f);
            Assert.AreEqual(ws, w.speed); Assert.AreEqual(wg, w.gust); Assert.AreEqual(alive, _leaves.AliveCount); Assert.AreEqual(drops, _rain.AliveDrops);
            Line($"- Space: paused both at t {t:0.000} s for 20 frames; leaf / rain clocks, shared wind (speed {ws:0}, gust {wg:0.00}; rain follows {rs:0.0}/{rg:0.00}), leaf count {alive}, drops {drops} unchanged");
            yield return Press(Key.Space);
            Assert.IsFalse(_panel.Paused || _leaves.paused || _rain.paused, "Space did not resume both");
            for (int i = 0; i < 10; i++) { yield return null; Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f, "clocks diverged after resume"); }
            Assert.Greater(_rain.SimTime, t);
            int lr = _leaves.ResetCount, rr = _rain.ResetCount;
            yield return Press(Key.R);
            Assert.AreEqual(lr + 1, _leaves.ResetCount, "R reset the leaves more or less than once (two panels both reacting?)");
            Assert.AreEqual(rr + 1, _rain.ResetCount, "R reset the rain more or less than once");
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f);
            Assert.AreEqual(20f, _rain.prewarmSeconds); Assert.AreEqual(20f, _leaves.prewarmSeconds);
            Assert.That(_rain.SimTime, Is.InRange(20f, 20f + 2f / 30f + 1e-4f), "R must restart at the 20 s prewarm (plus at most the frame after it)");
            Assert.Greater(_rain.AliveDrops, 0, "a full reset keeps the prewarm: rain is in the air");
            Line($"- Space again: both resume on one clock; one R: leaves reset {_leaves.ResetCount - lr}×, rain {_rain.ResetCount - rr}×, both at t {_rain.SimTime:0.000} s (20 s prewarm kept), drops {_rain.AliveDrops}");
        }

        [UnityTest, Order(3)]
        public IEnumerator O3_Rate_Impacts_Leaves_Keys_Do_Not_Reset_Anything()
        {
            yield return Load();
            Line("\n## O3. 5/6/7/8, 4, 9 (simulated): no resets; 5 = emission off + draining, R = full reset");
            int lr = _leaves.ResetCount, rr = _rain.ResetCount;
            var steps = new (Key key, string what)[] { (Key.Digit6, "6 light"), (Key.Digit8, "8 heavy"), (Key.Digit7, "7 medium"), (Key.Digit4, "4 impacts off"), (Key.Digit4, "4 impacts on"), (Key.Digit9, "9 leaves hidden"), (Key.Digit9, "9 leaves shown") };
            var log = new List<string>();
            foreach (var s in steps)
            {
                float t0 = _leaves.SimTime;
                yield return Press(s.key);
                Assert.AreEqual(lr, _leaves.ResetCount, $"{s.what} reset the leaves"); Assert.AreEqual(rr, _rain.ResetCount, $"{s.what} reset the rain");
                Assert.Greater(_leaves.SimTime, t0, $"{s.what}: the leaf clock jumped back");
                Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f);
                log.Add($"{s.what} → rate {_rain.rate}, impacts {_rain.impacts}, leaves shown {_panel.leavesVisible}, t {_rain.SimTime:0.00}");
            }
            Assert.AreEqual(1, _rain.rate); Assert.AreEqual(0.55f, _rain.settings.intensity, 1e-6f); Assert.IsTrue(_rain.impacts); Assert.IsTrue(_panel.leavesVisible);
            yield return Press(Key.Digit5);
            Assert.AreEqual(-1, _rain.rate); Assert.AreEqual(0f, _rain.settings.intensity);
            Assert.IsTrue(_panel.Draining, "5 must stop emission but let the drops in the air finish");
            Assert.Greater(_rain.AliveDrops, 0);
            float dt = 0f; while (_panel.Draining && dt < 6f) { yield return null; dt += Dt; }
            Assert.IsFalse(_panel.Draining, "rain did not finish draining");
            Assert.AreEqual(rr, _rain.ResetCount, "draining must not be a reset"); Assert.Greater(_leaves.AliveCount, 0, "leaves must keep falling while the rain drains");
            yield return Press(Key.Digit7);
            for (int i = 0; i < 30; i++) yield return null;
            Assert.Greater(_rain.AliveDrops, 0, "medium did not restart after none");
            Line("- " + string.Join("\n- ", log));
            Line($"- 5 none: emission off, {dt:0.00} s of draining, no reset (rain resets {_rain.ResetCount - rr}, leaves {_leaves.ResetCount - lr}); 7 brings medium back without a reset");
        }

        [UnityTest, Order(4)]
        public IEnumerator O4_Button_Handlers_Called_Directly()
        {
            yield return Load();
            Line("\n## O4. IMGUI button handlers (called directly, not clicked)");
            int lr = _leaves.ResetCount, rr = _rain.ResetCount;
            _lp.PressPause(); Assert.IsTrue(_panel.Paused && _leaves.paused && _rain.paused, "leaf-panel Pause button");
            _panel.TogglePause(); Assert.IsFalse(_panel.Paused || _leaves.paused || _rain.paused, "rain-panel Pause button");
            _lp.CycleLeafSet(); Assert.AreEqual(0, _lp.CurrentLeafSet);
            _lp.PressReset(); Assert.AreEqual(lr + 1, _leaves.ResetCount); Assert.AreEqual(rr + 1, _rain.ResetCount); Assert.AreEqual(2, _lp.CurrentLeafSet, "Reset button must restore the scene atlas");
            _panel.ResetAll(); Assert.AreEqual(lr + 2, _leaves.ResetCount); Assert.AreEqual(rr + 2, _rain.ResetCount);
            Line("- leaf-panel Pause / Reset and rain-panel Pause / Reset buttons each act on both systems once; Reset restores v003");
            yield return null;
        }

        /// <summary>Clocks, reset counts, shared wind, atlas and rain rate after an advanced leaf-panel action: both clocks
        /// equal right away and 10 frames later (shared clock), each system reset exactly once (no reset for "none").</summary>
        IEnumerator CheckSynced(string what, int lr, int rr, int resets, int atlas, int rate, float ws, float wg, List<string> log, bool expectRun = true)
        {
            Assert.AreEqual(lr + resets, _leaves.ResetCount, $"{what}: leaf resets"); Assert.AreEqual(rr + resets, _rain.ResetCount, $"{what}: rain resets");
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f, $"{what}: clocks differ right after");
            Assert.AreEqual(atlas, _lp.CurrentLeafSet, $"{what}: the atlas the user chose was not kept");
            Assert.AreEqual(rate, _rain.rate, $"{what}: rain rate changed"); Assert.AreEqual(ws, _leaves.Wind.speed, $"{what}: wind speed changed"); Assert.AreEqual(wg, _leaves.Wind.gust, $"{what}: gust changed");
            float t0 = _rain.SimTime;
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f, $"{what}: clocks differ 10 frames later");
            if (expectRun) Assert.Greater(_rain.SimTime, t0, $"{what}: clock did not run"); else Assert.AreEqual(t0, _rain.SimTime, 1e-6f, $"{what}: clock ran while it should be stopped");
            log.Add($"{what}: resets leaf +{_leaves.ResetCount - lr} rain +{_rain.ResetCount - rr}, t {_leaves.SimTime:0.000} / {_rain.SimTime:0.000} s, atlas {LeafLabPanel.LeafSetLabels[atlas].Split(' ')[0]}, rate {_rain.rate}, wind {_leaves.Wind.speed:0}/{_leaves.Wind.gust:0.00}");
        }

        [UnityTest, Order(6)]
        public IEnumerator O6_Advanced_Leaf_Controls_Keep_One_Clock()
        {
            yield return Load();
            Line("\n## O6. Advanced leaf-panel controls in the rain scene (handlers called directly; L simulated): one clock");
            var log = new List<string>();
            // away from the initial time, with a non-default atlas, rate and wind the user picked
            for (int i = 0; i < 60; i++) yield return null;
            Assert.Greater(_rain.SimTime, 21f);
            yield return Press(Key.B); Assert.AreEqual(0, _lp.CurrentLeafSet);
            yield return Press(Key.Digit8); yield return Press(Key.Digit2);
            float ws = _leaves.Wind.speed, wg = _leaves.Wind.gust; int rate = _rain.rate; Assert.AreEqual(2, rate); Assert.AreEqual(-110f, ws);
            int lr = _leaves.ResetCount, rr = _rain.ResetCount;

            _lp.PressAllDefaults(); yield return CheckSynced("All defaults", lr, rr, 1, 0, rate, ws, wg, log); lr = _leaves.ResetCount; rr = _rain.ResetCount;
            _lp.SetShape(3); Assert.AreEqual(3, _leaves.settings.shape); yield return CheckSynced("shape only 04", lr, rr, 1, 0, rate, ws, wg, log); lr = _leaves.ResetCount; rr = _rain.ResetCount;
            _lp.SetShape(-1); yield return CheckSynced("shape by weight", lr, rr, 1, 0, rate, ws, wg, log); lr = _leaves.ResetCount; rr = _rain.ResetCount;
            _lp.SetOptionalShapes(true, false); yield return CheckSynced("04 ginkgo on", lr, rr, 1, 0, rate, ws, wg, log); lr = _leaves.ResetCount; rr = _rain.ResetCount;
            _lp.SetOptionalShapes(false, false); yield return CheckSynced("04 ginkgo off", lr, rr, 1, 0, rate, ws, wg, log); lr = _leaves.ResetCount; rr = _rain.ResetCount;
            var preset = LeafLabSettings.FromJson(_leaves.settings.ToJson()); preset.rate = 1.0f;
            _lp.ApplySettings(preset); Assert.AreEqual(1.0f, _leaves.settings.rate, 1e-6f); yield return CheckSynced("load preset (rate 1.0)", lr, rr, 1, 0, rate, ws, wg, log); lr = _leaves.ResetCount; rr = _rain.ResetCount;
            _lp.SetLeavesEnabled(false); Assert.AreEqual(0, _leaves.AliveCount, "Leaves off must clear the leaves");
            yield return CheckSynced("Leaves on → off", lr, rr, 1, 0, rate, ws, wg, log); lr = _leaves.ResetCount; rr = _rain.ResetCount;
            _lp.SetLeavesEnabled(true); yield return CheckSynced("Leaves off → on", lr, rr, 0, 0, rate, ws, wg, log); lr = _leaves.ResetCount; rr = _rain.ResetCount;

            // the same while paused: still paused afterwards, clocks equal, then resume together
            _panel.SetPaused(true);
            _lp.SetShape(5);
            Assert.IsTrue(_panel.Paused && _leaves.paused && _rain.paused, "a settings change must not unpause");
            yield return CheckSynced("shape only 06 while paused", lr, rr, 1, 0, rate, ws, wg, log, expectRun: false); lr = _leaves.ResetCount; rr = _rain.ResetCount;
            _panel.SetPaused(false);
            for (int i = 0; i < 10; i++) { yield return null; Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f, "clocks after resume"); }

            // lineup: both frozen while it shows, L again leaves it and restarts both; R also leaves it
            yield return Press(Key.L);
            Assert.IsTrue(_leaves.LineupMode && _panel.LeafLineup, "L must open the lineup");
            float tr = _rain.SimTime;
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(tr, _rain.SimTime, 1e-6f, "rain must stop while the lineup shows"); Assert.AreEqual(0f, _leaves.SimTime, 1e-6f, "leaf clock stops in the lineup");
            lr = _leaves.ResetCount; rr = _rain.ResetCount;
            yield return Press(Key.L);
            Assert.IsFalse(_leaves.LineupMode, "L again must close the lineup");
            yield return CheckSynced("lineup closed with L", lr, rr, 1, 0, rate, ws, wg, log); lr = _leaves.ResetCount; rr = _rain.ResetCount;
            _lp.PressLineup(); Assert.IsTrue(_panel.LeafLineup); lr = _leaves.ResetCount; rr = _rain.ResetCount;
            yield return Press(Key.R);
            Assert.IsFalse(_leaves.LineupMode, "R must close the lineup");
            Assert.AreEqual(2, _lp.CurrentLeafSet, "R restores the scene atlas");
            yield return CheckSynced("lineup closed with R", lr, rr, 1, 2, rate, ws, wg, log);
            Assert.That(_rain.SimTime, Is.InRange(20f, 21f), "R restarts at the 20 s prewarm");
            Line("- " + string.Join("\n- ", log));
            Line("- D_v001 / LeafTest (no transport) keep the old behaviour: covered by LeafLabPlayModeTests / ZoneDPlayModeTests (unchanged)");
        }

        [UnityTest, Order(5)]
        public IEnumerator O5_Recordings_With_Simulated_Keys()
        {
            yield return Load();
            Line("\n## O5. Recordings (simulated keys, 1080p, 30 fps; label CSV per frame)");
            _st.SetX(800f);
            var csv = new StringBuilder("frame,event,atlas,paused,sim_time,leaf_resets,rain_resets\n");
            string ev = "";
            void Row(int f) { csv.AppendLine($"{f},{ev},{_lp.CurrentLeafSetLabel.Split(' ')[0]},{_panel.Paused},{_rain.SimTime:0.000},{_leaves.ResetCount},{_rain.ResetCount}"); ev = ""; }
#if UNITY_EDITOR
            int frame = 0;
            using (var clip = new Clip(Path.Combine(EvidenceDir, "R04_keys_atlas_cycle_1080p.mp4"), RW, RH))
            {
                for (int i = 0; i < 30; i++) { yield return null; clip.Add(Render()); Row(frame++); }
                for (int k = 0; k < 7; k++)
                {
                    var key = k < 6 ? Key.B : Key.R;
                    InputSystem.QueueStateEvent(_kb, new KeyboardState(key)); ev = k < 6 ? "B" : "R";
                    yield return null; clip.Add(Render()); Row(frame++);
                    InputSystem.QueueStateEvent(_kb, new KeyboardState());
                    for (int i = 0; i < 59; i++) { yield return null; clip.Add(Render()); Row(frame++); }
                }
            }
            File.WriteAllText(Path.Combine(EvidenceDir, "R04_keys_atlas_cycle_frames.csv"), csv.ToString());
            csv.Clear().Append("frame,event,atlas,paused,sim_time,leaf_resets,rain_resets\n"); frame = 0;
            using (var clip = new Clip(Path.Combine(EvidenceDir, "R04_keys_pause_resume_reset_1080p.mp4"), RW, RH))
            {
                var plan = new (int at, Key key, string name)[] { (60, Key.Space, "Space pause"), (120, Key.Space, "Space resume"), (180, Key.Digit5, "5 none"), (270, Key.Digit7, "7 medium"), (330, Key.R, "R reset") };
                for (int f = 0; f < 420; f++)
                {
                    var p = plan.FirstOrDefault(x => x.at == f);
                    if (p.name != null) { InputSystem.QueueStateEvent(_kb, new KeyboardState(p.key)); ev = p.name; }
                    else if (plan.Any(x => x.at == f - 1)) InputSystem.QueueStateEvent(_kb, new KeyboardState());
                    yield return null; clip.Add(Render()); Row(frame++);
                }
            }
            File.WriteAllText(Path.Combine(EvidenceDir, "R04_keys_pause_resume_reset_frames.csv"), csv.ToString());
            Line("- R04_keys_atlas_cycle_1080p.mp4 (+ _frames.csv): 1 s, then B every 2 s six times (two rounds), then R");
            Line("- R04_keys_pause_resume_reset_1080p.mp4 (+ _frames.csv): Space pause at 2 s, Space resume at 4 s, 5 none at 6 s, 7 medium at 9 s, R at 11 s");
#endif
        }
    }
}
