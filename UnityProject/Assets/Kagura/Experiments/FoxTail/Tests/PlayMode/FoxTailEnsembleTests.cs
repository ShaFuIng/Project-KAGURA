using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Kagura.Experiments.HiFiIdle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Kagura.Experiments.FoxTail.Tests
{
    /// <summary>
    /// Ensemble idle (2026-12-16): the visible tails move as one mass (shared sway / air about the pelvis hub, fan opens on
    /// inhale), outer tails follow with a small delay, tips lag the roots. Same self-check gates as the offline prototype
    /// (Evidence/ClaudeCode/HiFiIdle/tail_ensemble_v001), measured on the deformed meshes over one loop (4 breaths).
    /// </summary>
    public class FoxTailEnsembleTests : FoxTailTestBase
    {
        static readonly StringBuilder Report = new StringBuilder();
        [OneTimeTearDown] public void WriteReport() => AppendReport("fox_tail_ensemble_report.md", "Fox tail ensemble idle report", Report);

        sealed class Run
        {
            public List<int> tails = new List<int>();
            public Dictionary<int, List<Vector2>> tip = new Dictionary<int, List<Vector2>>(), root = new Dictionary<int, List<Vector2>>();
            public List<Vector2> hub = new List<Vector2>();
            public int folds; public float stretch;
        }

        Run Record(FoxViewMode mode, bool ensemble, float seconds, int fps = 60)
        {
            _fox.global.ensemble = ensemble; _fox.SetMode(mode); _fox.SnapToTargets();
            _fox.RestartMotion(); _ctrl.RestartMotion(); _fox.SnapToTargets(); Step(0f);
            var r = new Run();
            for (int i = 0; i < 9; i++) if (_fox.Deformers[i] != null && _fox.Deformers[i].Renderer.enabled) { r.tails.Add(i); r.tip[i] = new List<Vector2>(); r.root[i] = new List<Vector2>(); }
            int n = Mathf.RoundToInt(seconds * fps);
            for (int k = 0; k <= n; k++)
            {
                if (k > 0) Step(1f / fps);
                Vector2 hub = Vector2.zero;
                foreach (int i in r.tails) { var d = _fox.Deformers[i]; r.tip[i].Add(d.TipPx); r.root[i].Add(d.RootPx); hub += d.RootPx; }
                r.hub.Add(hub / r.tails.Count);
                foreach (int i in r.tails) { r.folds = Mathf.Max(r.folds, _fox.Deformers[i].CountFlippedTriangles()); r.stretch = Mathf.Max(r.stretch, _fox.Deformers[i].MaxEdgeStretch(_fox.Current(i).scale)); }
            }
            return r;
        }

        static float Corr(float[] a, float[] b)
        {
            float ma = a.Average(), mb = b.Average(); double sab = 0, saa = 0, sbb = 0;
            for (int k = 0; k < a.Length; k++) { sab += (a[k] - ma) * (b[k] - mb); saa += (a[k] - ma) * (a[k] - ma); sbb += (b[k] - mb) * (b[k] - mb); }
            return (float)(sab / Math.Sqrt(Math.Max(1e-12, saa * sbb)));
        }

        /// <summary>Gates on a run: cohesion, spacing, order, delay, amplitude, loop.</summary>
        Dictionary<string, float> Metrics(Run r)
        {
            int n = r.hub.Count;
            // angle of each tip about the (moving) hub, relative to its own root motion removed
            var ang = new Dictionary<int, float[]>(); var rel = new Dictionary<int, Vector2[]>();
            foreach (int i in r.tails)
            {
                var a = new float[n]; var q = new Vector2[n];
                for (int k = 0; k < n; k++) { var v = r.tip[i][k] - r.hub[k]; a[k] = Mathf.Atan2(v.y, v.x); q[k] = (r.tip[i][k] - r.root[i][k]) - (r.tip[i][0] - r.root[i][0]); }
                for (int k = 1; k < n; k++) a[k] = a[k - 1] + Mathf.DeltaAngle(a[k - 1] * Mathf.Rad2Deg, a[k] * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                ang[i] = a; rel[i] = q;
            }
            var vel = r.tails.ToDictionary(i => i, i => Enumerable.Range(1, n - 1).Select(k => ang[i][k] - ang[i][k - 1]).ToArray());
            // fan order: by angle from the fan's mean direction (the fan does not wrap round under the body)
            float sx = r.tails.Sum(i => Mathf.Cos(ang[i][0])), sy = r.tails.Sum(i => Mathf.Sin(ang[i][0]));
            float ac = Mathf.Atan2(sy, sx) * Mathf.Rad2Deg;
            var order = r.tails.OrderBy(i => Mathf.DeltaAngle(ac, ang[i][0] * Mathf.Rad2Deg)).ToList();
            var adj = order.Zip(order.Skip(1), (a, b) => Corr(vel[a], vel[b])).ToList();
            var all = new List<float>();
            for (int x = 0; x < order.Count; x++) for (int y = x + 1; y < order.Count; y++) all.Add(Corr(vel[order[x]], vel[order[y]]));
            float gmin = 9f, gmax = 0f; int flips = 0;
            foreach (var (a, b) in order.Zip(order.Skip(1), (a, b) => (a, b)))
            {
                float d0 = (r.tip[a][0] - r.tip[b][0]).magnitude;
                for (int k = 0; k < n; k++)
                {
                    float d = (r.tip[a][k] - r.tip[b][k]).magnitude / Mathf.Max(1f, d0);
                    gmin = Mathf.Min(gmin, d); gmax = Mathf.Max(gmax, d);
                    float s0 = Mathf.Sign(Mathf.DeltaAngle(ang[a][0] * Mathf.Rad2Deg, ang[b][0] * Mathf.Rad2Deg));
                    if (Mathf.Sign(Mathf.DeltaAngle(ang[a][k] * Mathf.Rad2Deg, ang[b][k] * Mathf.Rad2Deg)) != s0) flips++;
                }
            }
            float ampMax = 0f, ampMinOfMax = 1e9f;
            foreach (int i in r.tails) { float m = rel[i].Max(v => v.magnitude); ampMax = Mathf.Max(ampMax, m); ampMinOfMax = Mathf.Min(ampMinOfMax, m); }
            float loop = r.tails.Max(i => (rel[i][n - 1] - rel[i][0]).magnitude);
            LastDetail = "adjacent (fan order) " + string.Join(" ", order.Zip(order.Skip(1), (x, y) => $"{x + 1:00}-{y + 1:00}:{Corr(vel[x], vel[y]):0.00}"))
                         + " | tip max px " + string.Join(" ", r.tails.Select(i => $"{i + 1:00}:{rel[i].Max(v => v.magnitude):0.0}"));
            return new Dictionary<string, float>
            {
                ["corr_all_mean"] = all.Count > 0 ? all.Average() : 1f, ["corr_adjacent_min"] = adj.Count > 0 ? adj.Min() : 1f,
                ["gap_ratio_min"] = gmin, ["gap_ratio_max"] = gmax, ["order_flips"] = flips,
                ["tip_amp_max_px"] = ampMax, ["tip_amp_min_of_max_px"] = ampMinOfMax, ["loop_err_px"] = loop,
                ["folds"] = r.folds, ["stretch"] = r.stretch,
            };
        }

        string LastDetail = "";
        static string Fmt(Dictionary<string, float> m) => string.Join(", ", m.Select(kv => $"{kv.Key} {kv.Value:0.###}"));

        [UnityTest]
        public IEnumerator IdleLayout_AtRest_MatchesTheApprovedIdle()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            if (!_fox.IdleLayoutRig) Assert.Ignore("rig is not the idle_v003 set");
            _fox.SetMode(FoxViewMode.AllNine);
            // the meshes must reproduce the approved PNGs exactly where they were drawn (layout offsets off for this check)
            var keep = _fox.tails.Select(t => (t.offset, t.angle)).ToArray();
            foreach (var t in _fox.tails) { t.offset = Vector2.zero; t.angle = 0f; }
            _fox.SnapToTargets();
            _ctrl.EffectEnabled = false; _ctrl.CompleteFade();
            var img = Render();
            for (int i = 0; i < 9; i++) { _fox.tails[i].offset = keep[i].offset; _fox.tails[i].angle = keep[i].angle; }
            _fox.SnapToTargets();
            var layers = new List<(Sprite, int)> { (LoadSprite(FoxTailPaths.BodyEdgePng), FoxTailPaths.BodyOrder) };
            foreach (var t in _fox.Rig.tails) layers.Add((LoadSprite(FoxTailPaths.TailPng(t.n)), t.order));
            var refImg = RenderReference(layers.ToArray());
            _ctrl.EffectEnabled = true; _ctrl.CompleteFade();
            int max = MaxDiff(img, refImg), n0 = Diff(img, refImg, 0), n3 = Diff(img, refImg, 3);
            Report.AppendLine($"- Approved collapsed Idle (tail_poses_v003), effect off, nine tails on their meshes vs the same PNGs as plain sprites in manifest z order: max {max}/255, {n0} px differ at all, {n3} px above 3/255 ({Where(img, refImg, 3)}).");
            SavePng("idle_v003_rest.png", img, N, N);
            Assert.LessOrEqual(max, 4);
            yield return null;
        }

        [UnityTest]
        public IEnumerator IdleLayout_UserArrangement_RootsHiddenDepthFromArt()
        {
            if (!_fox.IdleLayoutRig) Assert.Ignore("rig is not the idle_v003 set");
            _fox.SetMode(FoxViewMode.AllNine); _fox.SnapToTargets(); Step(0f);
#if UNITY_EDITOR
            var body = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(FoxTailPaths.BodyEdgePng);
            var sb = new StringBuilder("- User Idle arrangement (2026-12-17): ");
            foreach (var t in _fox.Rig.tails)
            {
                var s = _fox.Current(t.n - 1);
                Assert.AreEqual(t.layoutOffset, s.offset, "offset of " + t.n); Assert.AreEqual(t.layoutAngle, s.angle, 1e-3f, "angle of " + t.n);
                Assert.AreEqual(t.order, s.order, "order of " + t.n);
                var root = _fox.Deformers[t.n - 1].RootPx;
                float a = body.GetPixel(Mathf.RoundToInt(root.x), N - 1 - Mathf.RoundToInt(root.y)).a;
                sb.Append($"{t.n:00} root ({root.x:0},{root.y:0}) body alpha {a * 255:0}; ");
                Assert.Greater(a, 0.95f, $"tail {t.n:00} root is not hidden behind the body");
            }
            Report.AppendLine(sb.ToString());
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator AllNine_Ensemble_MovesAsOneMass()
        {
            float loop = HiFiIdleSimulation.LoopSeconds(_ctrl.settings);
            _ctrl.settings.loopSync = true; _ctrl.NotifyChanged();
            var ens = Metrics(Record(FoxViewMode.AllNine, true, loop));
            string ensDetail = LastDetail;
            var old = Metrics(Record(FoxViewMode.AllNine, false, loop));
            Report.AppendLine($"- All nine, one loop ({loop:0.00} s, loop sync on), user-default wind {_ctrl.settings.wind}:");
            Report.AppendLine($"  - ensemble: {Fmt(ens)}");
            Report.AppendLine($"    {ensDetail}");
            Report.AppendLine($"  - phase-1 independent (for comparison): {Fmt(old)}");
            Assert.GreaterOrEqual(ens["corr_all_mean"], 0.6f, "cohesion");
            Assert.GreaterOrEqual(ens["corr_adjacent_min"], 0.8f, "neighbours move together");
            Assert.GreaterOrEqual(ens["gap_ratio_min"], 0.8f); Assert.LessOrEqual(ens["gap_ratio_max"], 1.25f);
            Assert.AreEqual(0f, ens["order_flips"], "neighbours never cross");
            Assert.That(ens["tip_amp_max_px"], Is.InRange(4f, 20f));
            Assert.Less(ens["loop_err_px"], 1.0f, "seamless loop");
            Assert.AreEqual(0f, ens["folds"]);
            Assert.Less(ens["corr_adjacent_min"] - old["corr_adjacent_min"], 2f);
            yield return null;
        }

        /// <summary>Frames for review (only when KAGURA_FOX_ENS_FRAMES is set): All 9, one loop at 15 fps, ensemble then independent.</summary>
        [UnityTest, Timeout(3600000)]
        public IEnumerator Frames_Ensemble_vs_Independent()
        {
            var dir = Environment.GetEnvironmentVariable("KAGURA_FOX_ENS_FRAMES");
            if (string.IsNullOrEmpty(dir) || !HasGpu) { Assert.Ignore("KAGURA_FOX_ENS_FRAMES not set"); yield break; }
            _ctrl.settings.loopSync = true; _ctrl.NotifyChanged();
            float loop = HiFiIdleSimulation.LoopSeconds(_ctrl.settings);
            foreach (string run in new[] { "ensemble", "legacy" })
            {
                bool ens = run == "ensemble";
                var sub = System.IO.Path.Combine(dir, run);
                System.IO.Directory.CreateDirectory(sub);
                _fox.global.ensemble = true; _fox.global.activeMoves = false; _fox.SetMode(ens ? FoxViewMode.AllNine : FoxViewMode.Legacy);
                _fox.RestartMotion(); _ctrl.RestartMotion(); _fox.SnapToTargets(); Step(0f);
                int n = Mathf.RoundToInt(loop * 15f);
                for (int k = 0; k < n; k++)
                {
                    if (k > 0) for (int j = 0; j < 4; j++) Step(1f / 60f);
                    SavePngTo(System.IO.Path.Combine(sub, $"f{k:000}.png"), Render(), N, N);
                    if (k % 20 == 0) yield return null;
                }
            }
        }

        static void SavePngTo(string path, Color32[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false); t.SetPixels32(px); t.Apply();
            System.IO.File.WriteAllBytes(path, t.EncodeToPNG()); UnityEngine.Object.Destroy(t);
        }

        [UnityTest]
        public IEnumerator Ensemble_Toggle_IsSmooth_And_MainTailStillMoves()
        {
            _fox.SetMode(FoxViewMode.AllNine); _fox.global.ensemble = false; _fox.SnapToTargets();
            for (int k = 0; k < 60; k++) Step(1f / 60f);
            var prev = Enumerable.Range(0, 9).Where(i => _fox.Deformers[i] != null).ToDictionary(i => i, i => _fox.Deformers[i].TipPx);
            _fox.global.ensemble = true;
            float worst = 0f;
            for (int k = 0; k < 90; k++)
            {
                Step(1f / 60f);
                foreach (var kv in prev.ToList()) { worst = Mathf.Max(worst, (_fox.Deformers[kv.Key].TipPx - kv.Value).magnitude); prev[kv.Key] = _fox.Deformers[kv.Key].TipPx; }
            }
            Report.AppendLine($"- Switching independent -> ensemble while playing: largest tip step per 60 fps frame {worst:0.00} px (blend 0.8 s).");
            Assert.Less(worst, 3f);
            // single main tail (default view) also moves with the ensemble model
            var m = Metrics(Record(FoxViewMode.MainTail, true, 6f));
            Report.AppendLine($"- Main tail only, ensemble: tip motion max {m["tip_amp_max_px"]:0.0} px, folds {m["folds"]}.");
            Assert.Greater(m["tip_amp_max_px"], 2f);
            yield return null;
        }
    }
}
