using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Kagura.Experiments.HiFiIdle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.FoxTail.Tests
{
    /// <summary>
    /// Nine tails v007 = the character's standard no-wind Idle (user approved the Unity full Idle on 2026-12-17).
    /// Acceptance is a plain Play of FoxTailPhase1: no key T, no panel toggle, no recording env vars and no test overrides of
    /// the controllers. The user's presets are read by the controllers themselves (read-only; SHA-256 checked before / after).
    /// Also: a preset without the version fields still gives v007, v005 can still be switched on by hand, scene reload /
    /// restart / pause / resume keep v007 on the body's breath clock.
    /// </summary>
    public class FoxTailV007DefaultIdleTests
    {
        const string ApprovedSha = "3a58b539d10320d8ac2a6b904f276729acb1810125844afb314ba197a7202a9a";
        const int Fps = 30;
        static readonly StringBuilder Report = new StringBuilder();

        static string Sha(string path) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
        static string Env(string k, string fallback = null) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? fallback : v; }
        static string Pkg => Env("KAGURA_FOX_V007_DIR", Path.GetFullPath(Path.Combine(Application.dataPath, "../../ArtSource/Approved/HiFiIdle/nine_tails_breath50_vertical_idle_v007")));
        static string[] UserPresets => new[]
        {
            Path.Combine(Application.dataPath, "Kagura/Experiments/FoxTail/Presets/fox_tail_preset.json"),
            Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_user_preset.json"),
            Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_expression_preset.json"),
        };

        Dictionary<string, string> _sha;
        HiFiIdleController _ctrl;
        HiFiIdleExpressionController _expr;
        FoxTailController _fox;

        static string EvidenceDir
        {
            get
            {
                var dir = Env("KAGURA_FOX_EVIDENCE_DIR", Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "Unity", "Experiments", "FoxTail")));
                Directory.CreateDirectory(dir); return dir;
            }
        }

        [OneTimeSetUp] public void Hashes() => _sha = UserPresets.Where(File.Exists).ToDictionary(p => p, Sha);

        [OneTimeTearDown]
        public void WriteReport()
        {
            if (Report.Length == 0) return;
            var path = Path.Combine(EvidenceDir, "nine_tails_v007_default_report.md");
            if (!File.Exists(path)) File.WriteAllText(path, "# Nine tails v007 default Idle report (PlayMode, generated)\n\n");
            File.AppendAllText(path, Report.ToString()); Report.Clear();
        }

        [UnityTearDown]
        public IEnumerator Clear()
        {
            FoxTailController.PresetPathOverride = null;
            Time.timeScale = 1f;
            foreach (var kv in _sha) Assert.AreEqual(kv.Value, Sha(kv.Key), "user preset changed: " + kv.Key);
            yield return null;
        }

        IEnumerator PlainPlay(float seconds)
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(FoxTailPaths.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            _ctrl = UnityEngine.Object.FindFirstObjectByType<HiFiIdleController>();
            _expr = UnityEngine.Object.FindFirstObjectByType<HiFiIdleExpressionController>();
            _fox = UnityEngine.Object.FindFirstObjectByType<FoxTailController>();
            Assert.IsNotNull(_ctrl, "HiFiIdleController missing"); Assert.IsNotNull(_fox, "FoxTailController missing");
            // Awake, Start, preset loads and the first simulation run on the player loop like a normal Play
            float t0 = Time.realtimeSinceStartup; int frames = 0;
            while (Time.realtimeSinceStartup - t0 < seconds || frames < 10) { frames++; yield return null; }
        }

        void AssertStandardV007(string where)
        {
            Assert.IsTrue(_fox.IdleLayoutRig, where + ": rig is not the idle_v003 layout");
            Assert.AreEqual(FoxViewMode.AllNine, _fox.mode, where + ": nine-tail mode");
            Assert.AreEqual(FoxTailPose.Idle, _fox.Pose, where + ": Idle pose");
            Assert.IsFalse(_fox.PoseMoving, where + ": no pose change running");
            Assert.IsTrue(_fox.global.nineV007, where + ": nineV007");
            Assert.IsFalse(_fox.global.nineV005, where + ": nineV005 must be off");
            Assert.IsFalse(_fox.global.tail06Natural, where + ": tail 06 experiment must be off");
            Assert.IsTrue(_fox.Slot7.ok, where + ": v007 slot " + _fox.Slot7.status);
            Assert.AreSame(_fox.Slot7, _fox.ActiveSlot, where + ": active slot is not v007 (" + _fox.BakedStatus + ")");
            Assert.AreEqual(676, _fox.Baked.Frames, where + ": v007 bake frames");
        }

        int[][] RootMidTip()
        {
            var info = File.ReadAllText(Path.Combine(Pkg, "bake_info.json"));
            int[] Idx(int n) { int a = info.IndexOf($"\"{n}\": {{", StringComparison.Ordinal); int b = info.IndexOf("root_mid_tip_indices", a, StringComparison.Ordinal); int c = info.IndexOf('[', b), d = info.IndexOf(']', c); return info.Substring(c + 1, d - c - 1).Split(',').Select(x => int.Parse(x.Trim())).ToArray(); }
            return Enumerable.Range(1, 9).Select(Idx).ToArray();
        }

        static Dictionary<string, float[]> Csv(string path)
        {
            var lines = File.ReadAllLines(path); var head = lines[0].Split(',');
            var cols = head.ToDictionary(h => h, h => new float[lines.Length - 1]);
            for (int r = 1; r < lines.Length; r++) { var v = lines[r].Split(','); for (int c = 0; c < head.Length; c++) cols[head[c]][r - 1] = float.Parse(v[c], System.Globalization.CultureInfo.InvariantCulture); }
            return cols;
        }

        /// <summary>Tip relative to its own root (px): the tail's shape, independent of the pelvis follow.</summary>
        Vector2 TipRel(int i, int[][] rmt) { var d = _fox.Deformers[i]; var map = _fox.BakedMap(i); return d.CurrentPx[map[rmt[i][2]]] - d.CurrentPx[map[rmt[i][0]]]; }

        [UnityTest, Timeout(600000)]
        public IEnumerator PlainPlay_StartsWithV007_OnTheBreathClock()
        {
            Assert.AreEqual(ApprovedSha, Sha(Path.Combine(Pkg, "nine_tails_vertical_v007.bytes")), "approved package");
            Assert.AreEqual(ApprovedSha, Sha(Path.Combine(Application.dataPath, "Kagura/Experiments/FoxTail/Generated/nine_tails_vertical_v007.bytes")), "Unity copy of the approved bake");
            yield return PlainPlay(2.5f);
            AssertStandardV007("plain Play");
            Assert.IsTrue(_ctrl.autoUpdate && _ctrl.usePreset && !_ctrl.paused, "HiFi controller as in the scene (auto update, user preset, running)");
            Assert.IsTrue(_fox.usePreset, "fox controller reads the user preset");
            Assert.AreEqual(16f, _ctrl.settings.breathBpm, 1e-3f, "user preset: 16 bpm");
            bool blinkOn = _expr != null && _expr.settings.naturalBlink;
            Assert.IsTrue(blinkOn, "natural blink on (expression preset)");
            Assert.AreEqual(0d, _fox.v007CycleOrigin, "no recording origin in normal Play");
            // the sample time is the body's own breath clock, live
            double c = _ctrl.BreathCycles; double expect = ((Math.Floor(c) % 6) + (c - Math.Floor(c))) * 3.75;
            Assert.AreEqual((float)expect, _fox.V007Time(), 1e-3f, "V007Time = breath clock");
            Assert.Greater(c, 0.3d, "breath clock advanced during Play");
            // the tails move with v007 while playing (real frames)
            var rmt = RootMidTip();
            var a = Enumerable.Range(0, 9).Select(i => TipRel(i, rmt)).ToArray(); float ta = _fox.V007Time();
            float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 1.2f) yield return null;
            var b = Enumerable.Range(0, 9).Select(i => TipRel(i, rmt)).ToArray(); float tb = _fox.V007Time();
            float moved = Enumerable.Range(0, 9).Max(i => (a[i] - b[i]).magnitude);
            Assert.Greater(tb > ta ? tb - ta : tb + 22.5f - ta, 0.5f, "v007 time runs in Play");
            Assert.Greater(moved, 2f, "tails move under v007");
            AssertStandardV007("after 1.2 s more");
            var shotDir = Env("KAGURA_FOX_V007_DEFAULT_SHOT");   // optional evidence: what the scene camera shows in plain Play
            if (!string.IsNullOrEmpty(shotDir) && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Directory.CreateDirectory(shotDir);
                var cam = Camera.main; var rt = RenderTexture.GetTemporary(1254, 1254, 24, RenderTextureFormat.ARGB32);
                var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
                RenderTexture.active = rt; var tex = new Texture2D(1254, 1254, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, 1254, 1254), 0, 0); tex.Apply(); RenderTexture.active = null; RenderTexture.ReleaseTemporary(rt);
                File.WriteAllBytes(Path.Combine(shotDir, $"plain_play_v007_t{_fox.V007Time():0.00}s.png"), tex.EncodeToPNG()); UnityEngine.Object.Destroy(tex);
            }
            int folds = _fox.Deformers.Sum(d => d.CountFlippedTriangles());
            Assert.AreEqual(0, folds, "no flipped triangles");
            Report.AppendLine($"- Plain Play (no key, no toggle, no env, controllers untouched): mode {_fox.mode}, pose {_fox.Pose}, nineV007 {_fox.global.nineV007}, nineV005 {_fox.global.nineV005}, tail06Natural {_fox.global.tail06Natural}; active {_fox.BakedStatus}; " +
                              $"breath {_ctrl.settings.breathBpm} bpm, natural blink {blinkOn}; breath clock {c:0.000} cycles -> V007Time {expect:0.000} s; tip shape moved up to {moved:0.0} px over 1.2 s; folds {folds}.");

            // replay from the scene state: both clocks restart, then 120 fixed steps match Codex tips.csv (follow swapped for pelvis_reference)
            _ctrl.autoUpdate = false;
            _fox.RestartMotion(); _ctrl.RestartMotion(); _ctrl.Tick(0f); _fox.Refresh(0f);
            Assert.AreEqual(0f, _fox.V007Time(), 1e-5f, "restart = breath 0");
            var tips = Csv(Path.Combine(Pkg, "tips.csv")); var pel = Csv(Path.Combine(Pkg, "pelvis_reference.csv"));
            float err = 0f;
            for (int k = 0; k < 120; k++)
            {
                if (k > 0) _ctrl.Tick(1f / Fps);
                _fox.Refresh(0f);
                for (int i = 0; i < 9; i++)
                {
                    var d = _fox.Deformers[i]; var map = _fox.BakedMap(i);
                    var fo = d.RootPx - (_fox.Rig.Get(i + 1).defaultHang + _fox.OffsetNow(i));
                    var tip = d.CurrentPx[map[rmt[i][2]]] - fo + new Vector2(0f, pel[$"tail{i + 1:00}_dy"][k]);
                    err = Mathf.Max(err, (tip - new Vector2(tips[$"tail{i + 1:00}_x"][k], tips[$"tail{i + 1:00}_y"][k])).magnitude);
                }
                if (k % 30 == 0) yield return null;
            }
            Assert.Less(err, 0.2f, "scene default plays the approved v007 samples");
            // pause / resume (the panel's Space = controller.paused)
            _ctrl.autoUpdate = true; _ctrl.paused = true;
            float tp = _fox.V007Time(); for (int q = 0; q < 10; q++) yield return null;
            Assert.AreEqual(tp, _fox.V007Time(), 1e-6f, "pause holds v007");
            _ctrl.paused = false; t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 0.3f) yield return null;
            Assert.AreNotEqual(tp, _fox.V007Time(), "resume continues v007");
            AssertStandardV007("after restart / pause / resume");
            Report.AppendLine($"- Restart from the plain-Play scene: V007Time 0; 120 steps vs Codex tips.csv max {err:0.000} px; pause holds the time over 10 frames, resume continues.");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator SceneReload_StillV007()
        {
            yield return PlainPlay(0.5f);
            AssertStandardV007("first load");
            yield return PlainPlay(0.8f);
            AssertStandardV007("reloaded scene");
            Report.AppendLine("- Scene loaded twice in one Play session: v007 active both times.");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator OldPreset_WithoutVersionFields_GivesV007_V005StillSwitchable()
        {
            // the user's preset with every version / experiment field removed (as saved before v005 / v007 existed)
            var user = File.ReadAllText(UserPresets[0]);
            var lines = user.Split('\n').Where(l => !l.Contains("\"nineV005\"") && !l.Contains("\"nineV007\"") && !l.Contains("\"tail06Natural\"")).ToArray();
            var old = string.Join("\n", lines);
            StringAssert.DoesNotContain("nineV007", old);
            var tmp = Path.Combine(Application.temporaryCachePath, "fox_tail_preset_old_format.json");
            File.WriteAllText(tmp, old);
            FoxTailController.PresetPathOverride = tmp;
            yield return PlainPlay(0.8f);
            AssertStandardV007("old-format preset");
            // a v005-era preset that switched v005 on but knows nothing of v007: v007 wins (newest approved default)
            File.WriteAllText(tmp, old.Replace("\"global\": {", "\"global\": {\n        \"nineV005\": true,"));
            Assert.IsTrue(_fox.LoadPreset());
            Assert.IsTrue(_fox.global.nineV007 && _fox.global.nineV005);
            AssertActive(_fox.Slot7, "v005-era preset");
            // manual switch to v005 (what the panel toggles do) and back
            _fox.global.nineV007 = false; _fox.global.nineV005 = true; yield return null;
            AssertActive(_fox.Slot5, "manual v005");
            _fox.global.nineV005 = false; _fox.global.nineV007 = true; yield return null;
            AssertStandardV007("back to v007");
            File.Delete(tmp);
            Report.AppendLine("- Preset without nineV005 / nineV007 / tail06Natural -> v007; v005-era preset (nineV005 true, no nineV007) -> v007; manual v005 still plays v005, back to v007 OK.");
        }

        void AssertActive(FoxTailController.BakedSlot slot, string where)
        {
            Assert.IsTrue(slot.ok, where + ": " + slot.status);
            Assert.AreSame(slot, _fox.ActiveSlot, where + ": active " + _fox.BakedStatus);
        }
    }
}
