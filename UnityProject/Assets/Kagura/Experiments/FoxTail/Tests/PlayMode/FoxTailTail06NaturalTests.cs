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
using UnityEngine.TestTools;

namespace Kagura.Experiments.FoxTail.Tests
{
    /// <summary>
    /// Experiment tail06_natural_idle_v001 (2026-12-17, Codex/user prompt PROMPT_CLAUDE_TAIL06_NATURAL_IDLE_v001): the
    /// user's own Idle layout (read-only copy of fox_tail_preset.json), only 06 swings left / right with follow-through,
    /// the other eight hold their Idle shape. Measures the reversal order (mid first, tip later), the counter-bend,
    /// amplitude, folds / stretch / jumps, that zero amplitude is the Idle, and records the two review videos.
    /// </summary>
    public class FoxTailTail06NaturalTests : FoxTailTestBase
    {
        static readonly StringBuilder Report = new StringBuilder();
        [OneTimeTearDown] public void WriteReport() => AppendReport("tail06_natural_report.md", "Tail 06 natural swing report", Report);

        const int T06 = FoxTailPaths.MainTail - 1;   // array index 5

        static string UserPresetPath()
        {
            var env = Environment.GetEnvironmentVariable("KAGURA_FOX_USER_PRESET");
            return !string.IsNullOrEmpty(env) ? env : Path.Combine(Application.dataPath, "Kagura/Experiments/FoxTail/Presets/fox_tail_preset.json");
        }

        static string Sha(string path) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }

        string _layoutNote;

        /// <summary>After the base reset: the user's Idle layout from a read-only copy (the user's file is never written).</summary>
        void LoadUserLayout(bool natural, float amp = -1f)
        {
            var src = UserPresetPath();
            Assert.IsTrue(File.Exists(src), "user preset missing: " + src);
            string shaBefore = Sha(src);
            File.Copy(src, TempPreset, true);                   // PresetPathOverride = TempPreset (base class)
            _fox.SetMode(FoxViewMode.AllNine);
            Assert.IsTrue(_fox.LoadPreset(), "preset copy unreadable");
            _fox.SetMode(FoxViewMode.AllNine);
            // the copy must hold exactly what the user saved
            var p = JsonUtility.FromJson<FoxTailPreset>(File.ReadAllText(src));
            for (int i = 0; i < 9; i++)
            {
                Assert.AreEqual(p.tails[i].offset, _fox.tails[i].offset, $"offset {i + 1:00}");
                Assert.AreEqual(p.tails[i].angle, _fox.tails[i].angle, 1e-4f, $"angle {i + 1:00}");
                Assert.AreEqual(p.tails[i].scale, _fox.tails[i].scale, 1e-4f, $"scale {i + 1:00}");
            }
            _fox.global.tail06Natural = natural; _fox.global.nineV005 = false; _fox.global.nineV007 = false;
            if (amp >= 0f) _fox.global.natAmpDeg = amp;
            if (!natural) { _fox.global.ensemble = true; _fox.global.masterAmplitude = 0f; }   // still Idle, nothing swings
            _fox.SnapToTargets(); _fox.RestartMotion(); _ctrl.RestartMotion(); Step(0f);
            Assert.AreEqual(Sha(src), shaBefore, "the user's preset was modified");
            _layoutNote = $"user Idle layout: {src} (SHA-256 {shaBefore}); 06 offset ({_fox.Current(T06).offset.x:0.00},{_fox.Current(T06).offset.y:0.00}) " +
                          $"angle {_fox.Current(T06).angle:0.00} order {_fox.Current(T06).order}; orders " + string.Join(",", Enumerable.Range(0, 9).Select(i => _fox.Current(i).order));
        }

        sealed class Track
        {
            public List<float> t = new List<float>();
            public List<Vector2> root = new List<Vector2>(), mid = new List<Vector2>(), tip = new List<Vector2>();
            public List<Vector2[]> others = new List<Vector2[]>();
            public List<Vector2[]> verts06 = new List<Vector2[]>();
            public int folds; public float stretch; public float rootErr;
            public List<float> cMid = new List<float>(), cTip = new List<float>();
        }

        Track Run(float seconds, int fps, bool keepVerts = false)
        {
            var tr = new Track();
            int n = Mathf.RoundToInt(seconds * fps);
            for (int k = 0; k <= n; k++)
            {
                if (k > 0) Step(1f / fps);
                var d = _fox.Deformers[T06];
                tr.t.Add(k / (float)fps); tr.root.Add(d.RootPx); tr.mid.Add(d.GuidePx(FoxTailDeformer.GuideSamples / 2)); tr.tip.Add(d.TipPx);
                tr.folds = Mathf.Max(tr.folds, d.CountFlippedTriangles()); tr.stretch = Mathf.Max(tr.stretch, d.MaxEdgeStretch(_fox.Current(T06).scale));
                // shapes relative to each tail's own root: the pelvis follow (a shift of the root) is the body's, not the tail's
                tr.others.Add(Enumerable.Range(0, 9).Where(i => i != T06).SelectMany(i => _fox.Deformers[i].CurrentPx.Select(v => v - _fox.Deformers[i].RootPx)).ToArray());
                if (keepVerts) tr.verts06.Add(d.CurrentPx.Select(v => v - d.RootPx).ToArray());
                // the root sits exactly where the pelvis carries the hanging point this frame
                var hang = _fox.Rig.Get(T06 + 1).defaultHang + _fox.OffsetNow(T06);
                tr.rootErr = Mathf.Max(tr.rootErr, (d.RootPx - (hang + _fox.RootFollow(hang))).magnitude);
                var a = _fox.NaturalNodes; int K = FoxTailController.NatNodes;
                tr.cMid.Add(a[K / 2] - a[K / 4]); tr.cTip.Add(a[K] - a[3 * K / 4]);
            }
            return tr;
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator Tail06_NaturalSwing_ReversalOrder_ReturnsToIdle_OthersUntouched()
        {
            if (!_fox.IdleLayoutRig) Assert.Ignore("rig is not the idle_v003 set");
            const int fps = 60; const float secs = 20f, warm = 6f;
            LoadUserLayout(false);
            var idle = Run(secs, fps, true);
            LoadUserLayout(true, 0f);
            var zero = Run(secs, fps, true);
            LoadUserLayout(true);
            var nat = Run(secs, fps);
            Report.AppendLine("- " + _layoutNote);
            var g = _fox.global;
            Report.AppendLine($"- Parameters: period {g.natPeriod} s, tip bend {g.natAmpDeg} deg, profile u^{g.natProfile}, tip lag {g.natTipLag} s (u^{g.natLagShape}), " +
                              $"springs {g.natRootHz}->{g.natTipHz} Hz, damping {g.natRootDamp}->{g.natTipDamp}, turn sharpness {g.natTurnSharp}, fade-in {g.natRampIn} s; {FoxTailController.NatNodes} nodes, 240 Hz.");

            // 1) zero amplitude == the Idle (06 and the others, every vertex, every frame) and the root follows the pelvis the same
            float zMax = 0f, rootDrift = 0f, othersMax = 0f;
            for (int k = 0; k < idle.t.Count; k++)
            {
                for (int v = 0; v < idle.verts06[k].Length; v++) zMax = Mathf.Max(zMax, (zero.verts06[k][v] - idle.verts06[k][v]).magnitude);
                rootDrift = Mathf.Max(nat.rootErr, zero.rootErr);
                for (int v = 0; v < idle.others[k].Length; v++) othersMax = Mathf.Max(othersMax, (nat.others[k][v] - idle.others[k][v]).magnitude);
            }
            Report.AppendLine($"- Amplitude 0 vs the Idle ({secs} s at {fps} fps, shapes relative to each root): 06 largest vertex difference {zMax:0.000} px; " +
                              $"06 root vs the pelvis-carried hanging point {rootDrift:0.000} px; other eight tails, every vertex, swing on vs Idle {othersMax:0.000} px.");
            Assert.Less(zMax, 0.01f); Assert.Less(rootDrift, 0.01f); Assert.Less(othersMax, 0.01f);

            // 2) motion of 06 relative to its Idle (pelvis motion removed): lateral = across the rest root->tip line
            var restDir = (idle.tip[0] - idle.root[0]).normalized; var across = new Vector2(-restDir.y, restDir.x);
            int n = nat.t.Count; var lm = new float[n]; var lt = new float[n]; var dx = new float[n]; var dy = new float[n];
            for (int k = 0; k < n; k++)
            {
                var dm = (nat.mid[k] - nat.root[k]) - (idle.mid[k] - idle.root[k]); var dt = (nat.tip[k] - nat.root[k]) - (idle.tip[k] - idle.root[k]);
                lm[k] = Vector2.Dot(dm, across); lt[k] = Vector2.Dot(dt, across); dx[k] = dt.x; dy[k] = dt.y;
            }
            var sel = Enumerable.Range(0, n).Where(k => nat.t[k] >= warm).ToArray();
            float tipAmp = sel.Max(k => Mathf.Abs(lt[k])), midAmp = sel.Max(k => Mathf.Abs(lm[k]));
            float xAmp = sel.Max(k => dx[k]) - sel.Min(k => dx[k]), yAmp = sel.Max(k => dy[k]) - sel.Min(k => dy[k]);
            // reversals: where the lateral velocity changes sign
            List<float> Turns(float[] x) { var r = new List<float>(); for (int q = 1; q < sel.Length - 1; q++) { int k = sel[q]; float v0 = x[k] - x[k - 1], v1 = x[k + 1] - x[k]; if (Mathf.Sign(v0) != Mathf.Sign(v1) && Mathf.Abs(v0) + Mathf.Abs(v1) > 1e-5f) r.Add(nat.t[k]); } return r; }
            var tm = Turns(lm); var tt = Turns(lt);
            var lags = tm.Select(a => tt.Where(b => b >= a - 0.05f).DefaultIfEmpty(float.NaN).Min() - a).Where(x => !float.IsNaN(x)).ToArray();
            // counter-bend: the mid and tip stretches of the tail bend opposite ways (short S), per half swing
            int sFrames = sel.Count(k => Mathf.Sign(nat.cMid[k]) != Mathf.Sign(nat.cTip[k]) && Mathf.Abs(nat.cTip[k]) > 0.3f * Mathf.Deg2Rad);
            float sFrac = sFrames / (float)sel.Length, halfSwings = (secs - warm) / (g.natPeriod * 0.5f);
            float sPerReversal = sFrames / (float)fps / Mathf.Max(1f, halfSwings);
            float maxCounter = sel.Where(k => Mathf.Sign(nat.cMid[k]) != Mathf.Sign(nat.cTip[k])).Select(k => Mathf.Abs(nat.cTip[k]) * Mathf.Rad2Deg).DefaultIfEmpty(0f).Max();
            // loop: one period later the same place (no drift)
            int per = Mathf.RoundToInt(g.natPeriod * fps); float loopErr = 0f;
            // (tip relative to its root and to the Idle shape: the body's own breath loop is 15 s, not the swing's period)
            foreach (int k in sel) if (k + per < n) loopErr = Mathf.Max(loopErr, new Vector2(dx[k + per] - dx[k], dy[k + per] - dy[k]).magnitude);
            float maxStep30 = 0f; for (int k = 2; k < n; k += 2) maxStep30 = Mathf.Max(maxStep30, (nat.tip[k] - nat.tip[k - 2]).magnitude);
            // first clean reversal of the tip after the fade-in (the moment to watch in the videos; recording clock = this clock)
            float watch = tt.FirstOrDefault(x => x > g.natRampIn + 1f);
            Report.AppendLine($"- 06 swing (after {warm} s): tip across its line +/-{tipAmp:0.0} px (screen x range {xAmp:0.0} px, y range {yAmp:0.0} px), mid +/-{midAmp:0.0} px; " +
                              $"reversals: tip turns {string.Join("/", lags.Take(4).Select(x => x.ToString("0.00")))} s after the mid; " +
                              $"counter-bend (S) {sFrac * 100f:0} % of the time = {sPerReversal:0.00} s per reversal, up to {maxCounter:0.0} deg at the tip stretch; " +
                              $"one period later {loopErr:0.00} px; tip step per 30 fps frame up to {maxStep30:0.0} px; folds {nat.folds}, stretch {nat.stretch:0.00} (Idle {idle.stretch:0.00}).");
            Report.AppendLine($"- Reversals of the tip (s on the video clock): {string.Join(", ", tt.Take(8).Select(x => x.ToString("0.00")))}; suggested moment to watch: {watch:0.0} s.");
            Assert.That(tipAmp, Is.InRange(25f, 90f), "visible swing");
            Assert.Greater(xAmp, yAmp * 0.8f, "reads as left / right (screen x at least comparable to y)");
            Assert.That(lags.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(lags.Average(), Is.InRange(0.08f, 0.5f), "mid turns first, the tip follows");
            Assert.That(sPerReversal, Is.InRange(0.08f, 0.9f), "a short counter-bend at each reversal, not a constant snake");
            Assert.Less(loopErr, 0.5f, "no drift"); Assert.Less(maxStep30, 12f, "no jumps");
            Assert.AreEqual(0, nat.folds); Assert.Less(nat.stretch, Mathf.Max(1.45f, idle.stretch * 1.15f), "outer side of the bend only");
            File.WriteAllText(Path.Combine(EvidenceDir, "tail06_tracks.csv"),
                "t,mid_across,tip_across,tip_dx,tip_dy,bend_mid_deg,bend_tip_deg\n" + string.Join("\n", Enumerable.Range(0, n).Select(k =>
                    $"{nat.t[k]:0.000},{lm[k]:0.00},{lt[k]:0.00},{dx[k]:0.00},{dy[k]:0.00},{nat.cMid[k] * Mathf.Rad2Deg:0.000},{nat.cTip[k] * Mathf.Rad2Deg:0.000}")));
            yield return null;
        }

        /// <summary>Frames for the two review videos (only when KAGURA_FOX_TAIL06_FRAMES is set): same motion, same clock, 30 fps.</summary>
        [UnityTest, Timeout(3600000)]
        public IEnumerator Frames_Tail06_Closeup_And_Full()
        {
            var dir = Environment.GetEnvironmentVariable("KAGURA_FOX_TAIL06_FRAMES");
            if (string.IsNullOrEmpty(dir) || !HasGpu) { Assert.Ignore("KAGURA_FOX_TAIL06_FRAMES not set"); yield break; }
            const int fps = 30; const float secs = 14f; const int size = 1080;
            // pass 0: where 06 goes (close-up framing)
            LoadUserLayout(true);
            float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
            for (int k = 0; k <= secs * fps; k++)
            {
                if (k > 0) Step(1f / fps);
                foreach (var p in _fox.Deformers[T06].CurrentPx) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y); }
            }
            var c = new Vector2((x0 + x1) * 0.5f, (y0 + y1) * 0.5f); float half = Mathf.Max(x1 - x0, y1 - y0) * 0.5f + 60f;
            foreach (var run in new[] { "closeup", "full" })
            {
                var sub = Path.Combine(dir, run); if (Directory.Exists(sub)) Directory.Delete(sub, true); Directory.CreateDirectory(sub);
                LoadUserLayout(true);
                if (run == "closeup")
                {
                    for (int i = 0; i < 9; i++) _fox.tails[i].visible = i == T06;
                    _fox.SetMode(FoxViewMode.Custom); _fox.SnapToTargets(); Step(0f);
                    _cam.orthographicSize = half / 100f;
                    _cam.transform.position = new Vector3((c.x - N * 0.5f) / 100f, (N * 0.5f - c.y) / 100f, -10f);
                }
                else { _cam.orthographicSize = N / 200f; _cam.transform.position = new Vector3(0f, 0f, -10f); }
                _fox.showPanel = false;
                int frames = Mathf.RoundToInt(secs * fps);
                for (int k = 0; k < frames; k++)
                {
                    if (k > 0) Step(1f / fps);
                    var px = Render(size, size);
                    var t = new Texture2D(size, size, TextureFormat.RGBA32, false); t.SetPixels32(px); t.Apply();
                    File.WriteAllBytes(Path.Combine(sub, $"f{k:00000}.jpg"), t.EncodeToJPG(93)); UnityEngine.Object.Destroy(t);
                    if (k % 30 == 0) yield return null;
                }
                Frame1to1();
            }
            File.WriteAllText(Path.Combine(dir, "framing.txt"), $"closeup centre ({c.x:0},{c.y:0}) px, half {half:0} px; full = 1254 px canvas; {secs} s at {fps} fps, {size} px\n{_layoutNote}\n");
        }
    }
}
