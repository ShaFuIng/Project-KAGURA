using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Kagura.Experiments.FoxTail.Tests
{
    /// <summary>
    /// tail06_compare_v002 (Codex prompt PROMPT_CLAUDE_TAIL06_SIDE_BY_SIDE_v002): v001 (Claude) vs v002 "Soft Follow"
    /// (Codex, natTipLag 0.55, natTurnSharp 0.80). The body and the pelvis stay on the same Idle start frame, only the 06
    /// swing clock runs, the other eight hold still. Same clock / framing for both; frames are composed side by side
    /// outside Unity. Only runs when KAGURA_FOX_TAIL06_COMPARE (output dir) is set.
    /// </summary>
    public class FoxTailTail06CompareTests : FoxTailTestBase
    {
        static readonly StringBuilder Report = new StringBuilder();
        [OneTimeTearDown] public void WriteReport() { if (Report.Length > 0) AppendReport("tail06_compare_report.md", "Tail 06 v001 vs v002 report", Report); }

        const int T06 = FoxTailPaths.MainTail - 1;
        const int Fps = 30, Frames = 420, Size = 1080;

        static string Sha(string path) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }

        static void ApplyVersion(FoxTailGlobal g, string version, string softJson)
        {
            // v001 = the values of the tail06_natural_idle_v001 recording
            g.tail06Natural = true; g.natPeriod = 4f; g.natAmpDeg = 11f; g.natTipLag = 0.4f; g.natTipHz = 0.62f; g.natTipDamp = 0.35f;
            g.natTurnSharp = 0.95f; g.natProfile = 1.3f; g.natRootHz = 1.5f; g.natRootDamp = 0.8f; g.natLagShape = 1.5f; g.natRampIn = 1.5f;
            if (version == "v002") JsonUtility.FromJsonOverwrite(softJson, g);   // only the natural-swing fields it lists
        }

        static string NatValues(FoxTailGlobal g) =>
            $"natPeriod={g.natPeriod} natAmpDeg={g.natAmpDeg} natTipLag={g.natTipLag} natTipHz={g.natTipHz} natTipDamp={g.natTipDamp} natTurnSharp={g.natTurnSharp} " +
            $"natProfile={g.natProfile} natRootHz={g.natRootHz} natRootDamp={g.natRootDamp} natLagShape={g.natLagShape} natRampIn={g.natRampIn}";

        string _src, _soft;

        /// <summary>User layout from a read-only copy, version values in memory, clocks at 0, body on its Idle start frame.</summary>
        void Setup(string version, bool closeupOnly)
        {
            File.Copy(_src, TempPreset, true);
            _fox.SetMode(FoxViewMode.AllNine);
            Assert.IsTrue(_fox.LoadPreset());
            _fox.SetMode(FoxViewMode.AllNine);
            var p = JsonUtility.FromJson<FoxTailPreset>(File.ReadAllText(_src));
            for (int i = 0; i < 9; i++) { Assert.AreEqual(p.tails[i].offset, _fox.tails[i].offset); Assert.AreEqual(p.tails[i].angle, _fox.tails[i].angle, 1e-4f); }
            ApplyVersion(_fox.global, version, File.ReadAllText(_soft)); _fox.global.nineV005 = false; _fox.global.nineV007 = false;
            if (closeupOnly) { for (int i = 0; i < 9; i++) _fox.tails[i].visible = i == T06; _fox.SetMode(FoxViewMode.Custom); }
            _fox.showPanel = false;
            _fox.SnapToTargets(); _fox.RestartMotion(); _ctrl.RestartMotion(); Step(0f);   // Idle start frame (t = 0)
        }

        /// <summary>Frame k = 06 clock at k / Fps; the body does not move.</summary>
        void Advance(int k) { if (k > 0) _fox.AdvanceNatural(1f / Fps); _fox.Refresh(0f); }

        sealed class M
        {
            public List<Vector2> root = new List<Vector2>(), mid = new List<Vector2>(), tip = new List<Vector2>();
            public List<float> cMid = new List<float>(), cTip = new List<float>();
            public float othersMax, rootMax, stretch; public int folds;
            public float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
        }

        M Measure(string version)
        {
            Setup(version, false);
            var m = new M();
            var first = Enumerable.Range(0, 9).Where(i => i != T06).SelectMany(i => _fox.Deformers[i].CurrentPx).ToArray();
            var root0 = _fox.Deformers[T06].RootPx;
            for (int k = 0; k < Frames; k++)
            {
                Advance(k);
                var d = _fox.Deformers[T06];
                m.root.Add(d.RootPx); m.mid.Add(d.GuidePx(FoxTailDeformer.GuideSamples / 2)); m.tip.Add(d.TipPx);
                var a = _fox.NaturalNodes; int K = FoxTailController.NatNodes;
                m.cMid.Add(a[K / 2] - a[K / 4]); m.cTip.Add(a[K] - a[3 * K / 4]);
                m.folds = Mathf.Max(m.folds, d.CountFlippedTriangles()); m.stretch = Mathf.Max(m.stretch, d.MaxEdgeStretch(_fox.Current(T06).scale));
                m.rootMax = Mathf.Max(m.rootMax, (d.RootPx - root0).magnitude);
                var now = Enumerable.Range(0, 9).Where(i => i != T06).SelectMany(i => _fox.Deformers[i].CurrentPx).ToArray();
                for (int v = 0; v < now.Length; v++) m.othersMax = Mathf.Max(m.othersMax, (now[v] - first[v]).magnitude);
                foreach (var p in d.CurrentPx) { m.x0 = Mathf.Min(m.x0, p.x); m.x1 = Mathf.Max(m.x1, p.x); m.y0 = Mathf.Min(m.y0, p.y); m.y1 = Mathf.Max(m.y1, p.y); }
            }
            return m;
        }

        string Describe(string version, M m)
        {
            var dir = (m.tip[0] - m.root[0]).normalized; var across = new Vector2(-dir.y, dir.x);
            float[] lm = m.mid.Select((p, k) => Vector2.Dot(p - m.mid[0], across)).ToArray(), lt = m.tip.Select((p, k) => Vector2.Dot(p - m.tip[0], across)).ToArray();
            List<float> Turns(float[] x) { var r = new List<float>(); for (int k = 1; k < x.Length - 1; k++) { float v0 = x[k] - x[k - 1], v1 = x[k + 1] - x[k]; if (k / (float)Fps > 2.5f && Mathf.Sign(v0) != Mathf.Sign(v1) && Mathf.Abs(v0) + Mathf.Abs(v1) > 1e-5f) r.Add(k / (float)Fps); } return r; }
            var tm = Turns(lm); var tt = Turns(lt);
            var pairs = tm.Select(a => (a, b: tt.Where(b => b >= a - 0.05f).DefaultIfEmpty(float.NaN).Min())).Where(p => !float.IsNaN(p.b)).ToList();
            // counter-bend spans (mid and tip stretches bend opposite ways, tip > 0.3 deg)
            var spans = new List<(float s, float e, float peak)>(); int st = -1; float peak = 0f;
            for (int k = 0; k <= Frames; k++)
            {
                bool on = k < Frames && Mathf.Sign(m.cMid[k]) != Mathf.Sign(m.cTip[k]) && Mathf.Abs(m.cTip[k]) > 0.3f * Mathf.Deg2Rad;
                if (on) { if (st < 0) { st = k; peak = 0f; } peak = Mathf.Max(peak, Mathf.Abs(m.cTip[k]) * Mathf.Rad2Deg); }
                else if (st >= 0) { spans.Add((st / (float)Fps, k / (float)Fps, peak)); st = -1; }
            }
            float tipAmp = lt.Where((x, k) => k > 3 * Fps).Select(Mathf.Abs).Max();
            float step = 0f; for (int k = 1; k < Frames; k++) step = Mathf.Max(step, (m.tip[k] - m.tip[k - 1]).magnitude);
            var w = pairs.Where(p => p.a >= 6.5f && p.a <= 9.5f).ToList();
            var ws = spans.Where(p => p.e >= 6.5f && p.s <= 9.5f).ToList();
            return $"- **{version}**: mid / tip reversals (s) " + string.Join(", ", pairs.Select(p => $"{p.a:0.00}/{p.b:0.00} (+{p.b - p.a:0.00})")) +
                   $"; in 7-9 s: " + string.Join(", ", w.Select(p => $"mid {p.a:0.00} s, tip {p.b:0.00} s (+{p.b - p.a:0.00} s)")) +
                   $"; counter-bend in 7-9 s: " + string.Join(", ", ws.Select(p => $"{p.s:0.00}-{p.e:0.00} s ({p.e - p.s:0.00} s, up to {p.peak:0.0} deg)")) +
                   $"; tip across its line +/-{tipAmp:0.0} px; tip step per frame up to {step:0.0} px; folds {m.folds}; stretch {m.stretch:0.00}; " +
                   $"06 root moved {m.rootMax:0.000} px; other eight tails moved up to {m.othersMax:0.000} px (vs frame 0).";
        }

        [UnityTest, Timeout(3600000)]
        public IEnumerator Compare_v001_v002_SideBySideFrames()
        {
            var outDir = Environment.GetEnvironmentVariable("KAGURA_FOX_TAIL06_COMPARE");
            if (string.IsNullOrEmpty(outDir) || !HasGpu) { Assert.Ignore("KAGURA_FOX_TAIL06_COMPARE not set"); yield break; }
            _src = Environment.GetEnvironmentVariable("KAGURA_FOX_USER_PRESET");
            _soft = Environment.GetEnvironmentVariable("KAGURA_FOX_SOFT_FOLLOW");
            Assert.IsTrue(File.Exists(_src), "user preset: " + _src); Assert.IsTrue(File.Exists(_soft), "soft_follow.json: " + _soft);
            string shaBefore = Sha(_src);

            var ms = new Dictionary<string, M>();
            foreach (var v in new[] { "v001", "v002" })
            {
                ms[v] = Measure(v);
                Report.AppendLine($"- {v} values in use: {NatValues(_fox.global)}");
                yield return null;
            }
            // only natTipLag and natTurnSharp differ
            var g1 = new FoxTailGlobal(); ApplyVersion(g1, "v001", File.ReadAllText(_soft));
            var g2 = new FoxTailGlobal(); ApplyVersion(g2, "v002", File.ReadAllText(_soft));
            var diff = typeof(FoxTailGlobal).GetFields().Where(f => !Equals(f.GetValue(g1), f.GetValue(g2))).Select(f => f.Name).ToArray();
            Report.AppendLine($"- Fields that differ between the two: {string.Join(", ", diff)}.");
            CollectionAssert.AreEquivalent(new[] { "natTipLag", "natTurnSharp" }, diff);
            foreach (var v in ms.Keys) Report.AppendLine(Describe(v, ms[v]));

            // close-up frame: v001's (433, 750) half 287, widened to the union of both if either would be cut
            float ux0 = Mathf.Min(ms["v001"].x0, ms["v002"].x0), ux1 = Mathf.Max(ms["v001"].x1, ms["v002"].x1);
            float uy0 = Mathf.Min(ms["v001"].y0, ms["v002"].y0), uy1 = Mathf.Max(ms["v001"].y1, ms["v002"].y1);
            var c = new Vector2(433f, 750f); float half = 287f;
            bool fits = ux0 >= c.x - half + 4 && ux1 <= c.x + half - 4 && uy0 >= c.y - half + 4 && uy1 <= c.y + half - 4;
            if (!fits) { c = new Vector2((ux0 + ux1) * 0.5f, (uy0 + uy1) * 0.5f); half = Mathf.Max(ux1 - ux0, uy1 - uy0) * 0.5f + 60f; }
            Report.AppendLine($"- 06 extent over 14 s (both versions): x {ux0:0}-{ux1:0}, y {uy0:0}-{uy1:0} px; close-up frame centre ({c.x:0},{c.y:0}) half {half:0} px ({(fits ? "v001 frame kept" : "widened to the union")}).");

            foreach (var shot in new[] { "closeup", "full" })
                foreach (var v in new[] { "v001", "v002" })
                {
                    var sub = Path.Combine(outDir, $"{shot}_{v}"); if (Directory.Exists(sub)) Directory.Delete(sub, true); Directory.CreateDirectory(sub);
                    Setup(v, shot == "closeup");
                    if (shot == "closeup") { _cam.orthographicSize = half / 100f; _cam.transform.position = new Vector3((c.x - N * 0.5f) / 100f, (N * 0.5f - c.y) / 100f, -10f); }
                    else { _cam.orthographicSize = N / 200f; _cam.transform.position = new Vector3(0f, 0f, -10f); }
                    for (int k = 0; k < Frames; k++)
                    {
                        Advance(k);
                        var px = Render(Size, Size);
                        var t = new Texture2D(Size, Size, TextureFormat.RGBA32, false); t.SetPixels32(px); t.Apply();
                        File.WriteAllBytes(Path.Combine(sub, $"f{k:00000}.png"), t.EncodeToPNG()); UnityEngine.Object.Destroy(t);
                        if (k % 30 == 0) yield return null;
                    }
                    Frame1to1();
                }
            string shaAfter = Sha(_src);
            Report.AppendLine($"- User preset {_src}: SHA-256 before {shaBefore}, after {shaAfter} ({(shaBefore == shaAfter ? "unchanged" : "CHANGED")}).");
            File.WriteAllText(Path.Combine(outDir, "framing.txt"), $"closeup centre {c.x:0} {c.y:0} half {half:0}\n");
            Assert.AreEqual(shaBefore, shaAfter);
            foreach (var m in ms.Values) { Assert.AreEqual(0, m.folds); Assert.Less(m.othersMax, 0.001f); Assert.Less(m.rootMax, 0.001f); }
        }
    }
}
