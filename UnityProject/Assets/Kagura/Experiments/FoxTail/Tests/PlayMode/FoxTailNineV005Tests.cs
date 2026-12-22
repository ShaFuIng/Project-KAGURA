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
    /// Nine tails v005 (Codex nine_tails_v005_preview_v001, selected by the user 2026-12-17) baked into Unity: the bake pairs
    /// with the meshes, the tips follow Codex's tips.csv (body held still), and the full Idle runs with the user's own
    /// fox / HiFi / expression presets (read-only copies). Records the review video when KAGURA_FOX_V005_FRAMES is set.
    /// Inputs (env): KAGURA_FOX_USER_PRESET, KAGURA_HIFI_USER_PRESET, KAGURA_HIFI_EXPR_PRESET, KAGURA_FOX_V005_TIPS.
    /// </summary>
    public class FoxTailNineV005Tests : FoxTailTestBase
    {
        static readonly StringBuilder Report = new StringBuilder();
        [OneTimeTearDown] public void WriteReport() { if (Report.Length > 0) AppendReport("nine_tails_v005_report.md", "Nine tails v005 in Unity report", Report); }

        static string Env(string k, string fallback = null) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? fallback : v; }
        static string Sha(string path) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }

        string FoxPreset => Env("KAGURA_FOX_USER_PRESET", Path.Combine(Application.dataPath, "Kagura/Experiments/FoxTail/Presets/fox_tail_preset.json"));
        string HifiPreset => Env("KAGURA_HIFI_USER_PRESET", Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_user_preset.json"));
        string ExprPreset => Env("KAGURA_HIFI_EXPR_PRESET", Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_expression_preset.json"));

        Dictionary<string, string> _sha;

        /// <summary>The user's three presets, read-only (copies / in memory), v005 on, every clock at 0.</summary>
        void LoadUser(bool hifiToo)
        {
            _sha = new[] { FoxPreset, HifiPreset, ExprPreset }.Where(File.Exists).ToDictionary(p => p, Sha);
            File.Copy(FoxPreset, TempPreset, true);
            _fox.SetMode(FoxViewMode.AllNine);
            Assert.IsTrue(_fox.LoadPreset());
            _fox.SetMode(FoxViewMode.AllNine);
            var p = JsonUtility.FromJson<FoxTailPreset>(File.ReadAllText(FoxPreset));
            for (int i = 0; i < 9; i++) { Assert.AreEqual(p.tails[i].offset, _fox.tails[i].offset); Assert.AreEqual(p.tails[i].angle, _fox.tails[i].angle, 1e-4f); Assert.AreEqual(p.tails[i].scale, _fox.tails[i].scale, 1e-4f); }
            _fox.global.nineV005 = true; _fox.global.nineV007 = false; _fox.global.tail06Natural = false; _fox.showPanel = false;
            if (hifiToo)
            {
                _ctrl.settings = JsonUtility.FromJson<IdleSettings>(File.ReadAllText(HifiPreset)); _ctrl.NotifyChanged();
                if (_expr != null)
                {
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(ExprPreset), _expr.settings);
                    _expr.StopSpirit(); _expr.ClearForce(); _expr.SetNaturalBlink(_expr.settings.naturalBlink);
                }
            }
            _fox.SnapToTargets(); _fox.RestartMotion(); _ctrl.RestartMotion(); Step(0f);
            Assert.IsTrue(_fox.BakedActive, "v005 not active: " + _fox.BakedStatus);
        }

        void CheckShas()
        {
            foreach (var kv in _sha) Assert.AreEqual(kv.Value, Sha(kv.Key), "preset changed: " + kv.Key);
            Report.AppendLine("- Presets read-only, SHA-256 unchanged: " + string.Join("; ", _sha.Select(kv => $"{Path.GetFileName(kv.Key)} {kv.Value}")));
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator Bake_PairsWithMeshes_TipsFollowCodex_BodyHeld()
        {
            if (!_fox.IdleLayoutRig) Assert.Ignore("rig is not the idle_v003 set");
            LoadUser(false);
            Report.AppendLine($"- {_fox.BakedStatus}; layout = the user's fox_tail_preset.json.");
            // pairing: every baked vertex is a mesh vertex (by PNG px), one to one
            var sb = new StringBuilder("- Mesh pairing (baked vertex -> mesh vertex by PNG px): ");
            for (int i = 0; i < 9; i++)
            {
                var map = _fox.BakedMap(i); var d = _fox.Deformers[i];
                Assert.AreEqual(d.VertexCount, map.Length); Assert.AreEqual(map.Length, map.Distinct().Count(), "one to one");
                sb.Append($"{i + 1:00}: {map.Length} v, {d.Triangles.Length / 3} tris; ");
            }
            Report.AppendLine(sb.ToString());
            // tips vs Codex tips.csv (60 Hz; the same red-tip vertex), body held on its first frame
            var tipsPath = Env("KAGURA_FOX_V005_TIPS");
            var rows = File.Exists(tipsPath) ? File.ReadAllLines(tipsPath).Skip(1).Select(l => l.Split(',').Select(float.Parse).ToArray()).ToArray() : null;
            var root0 = Enumerable.Range(0, 9).Select(i => _fox.Deformers[i].RootPx - (_fox.Rig.Get(i + 1).defaultHang + _fox.OffsetNow(i))).ToArray();   // pelvis follow at frame 0
            var tipK = new int[9]; var err = new float[9]; var folds = new int[9]; var stretch = new float[9];
            if (rows != null)
                for (int i = 0; i < 9; i++)
                {
                    var t = _fox.Baked.Tails[i]; var p0 = new Vector2(rows[0][1 + 2 * i], rows[0][2 + 2 * i]); float best = float.MaxValue;
                    for (int k = 0; k < t.verts; k++) { float dd = (t.idle[k] - p0).sqrMagnitude; if (dd < best) { best = dd; tipK[i] = k; } }
                    Assert.Less(best, 1e-4f, $"tail {i + 1:00}: Codex tip vertex not found");
                }
            int frames = 300;   // 0..10 s at 30 Hz (fade-in + one 4 s loop)
            for (int f = 0; f <= frames; f++)
            {
                if (f > 0) _fox.AdvanceBakedOnly(1f / 30f);
                _fox.Refresh(0f);
                for (int i = 0; i < 9; i++)
                {
                    var d = _fox.Deformers[i];
                    folds[i] = Mathf.Max(folds[i], d.CountFlippedTriangles()); stretch[i] = Mathf.Max(stretch[i], d.MaxEdgeStretch(1f));
                    if (rows != null && 2 * f < rows.Length)
                    {
                        var u = d.CurrentPx[_fox.BakedMap(i)[tipK[i]]] - root0[i];
                        err[i] = Mathf.Max(err[i], (u - new Vector2(rows[2 * f][1 + 2 * i], rows[2 * f][2 + 2 * i])).magnitude);
                    }
                }
                if (f % 60 == 0) yield return null;
            }
            // loop seam: 10 s == 6 s, and 14 s plays 10 s
            var at = new Func<float, Vector2[][]>(t => Enumerable.Range(0, 9).Select(i => { var b = new Vector2[_fox.Baked.Tails[i].verts]; _fox.Baked.Sample(i, t, b); return b; }).ToArray());
            float Seam(float a, float b) { var A = at(a); var B = at(b); return A.Zip(B, (x, y) => x.Zip(y, (p, q) => (p - q).magnitude).Max()).Max(); }
            float seam = Mathf.Max(Seam(6f, 10f), Seam(10f, 14f));
            float speedAcross = 0f; { var a = at(9.99f); var b = at(10.0333f); for (int i = 0; i < 9; i++) for (int k = 0; k < a[i].Length; k++) speedAcross = Mathf.Max(speedAcross, (b[i][k] - a[i][k]).magnitude); }
            Report.AppendLine($"- Body held on its first frame, v005 clock 0-10 s at 30 Hz: red-tip vertex vs Codex tips.csv, largest difference per tail " +
                              (rows == null ? "(tips.csv not given)" : string.Join(" ", err.Select((e, i) => $"{i + 1:00}:{e:0.000}"))) + " px; folds " +
                              string.Join(" ", folds.Select((x, i) => $"{i + 1:00}:{x}")) + "; stretch " + string.Join(" ", stretch.Select((x, i) => $"{i + 1:00}:{x:0.00}")) +
                              $"; loop seam (6 s vs 10 s, 10 s vs 14 s) {seam:0.000} px; largest vertex move across the seam (9.99 -> 10.03 s) {speedAcross:0.00} px.");
            if (rows != null) Assert.Less(err.Max(), 0.15f, "tips follow Codex (f16 bake)");
            Assert.AreEqual(0, folds.Sum()); Assert.Less(stretch.Max(), 1.5f); Assert.Less(seam, 0.01f); Assert.Less(speedAcross, 6f);
            CheckShas();
        }

        [UnityTest, Timeout(3600000)]
        public IEnumerator FullIdle_UserPresets_TailsAndBodyOneClock()
        {
            if (!_fox.IdleLayoutRig) Assert.Ignore("rig is not the idle_v003 set");
            if (!HasGpu) Assert.Ignore("No GPU");
            LoadUser(true);
            var s = _ctrl.settings;
            Report.AppendLine($"- HiFi user preset in use: breath {s.breathBpm} bpm amp {s.breathAmplitude}, wind {s.wind}, gust {s.gust}, head {s.head}, hair {s.hair}, sleeves {s.sleeves}, " +
                              $"skirt {s.skirt}, tassels {s.tassels}, talismans {s.talismans}, body sway {s.bodySway}, loopSync {s.loopSync}; expression natural blink {(_expr != null ? _expr.settings.naturalBlink.ToString() : "n/a")}.");
            var dir = Env("KAGURA_FOX_V005_FRAMES");
            if (!string.IsNullOrEmpty(dir)) { if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); }
            _cam.orthographicSize = N / 200f; _cam.transform.position = new Vector3(0f, 0f, -10f);
            const int fps = 30; const float secs = 20f; int n = Mathf.RoundToInt(secs * fps);
            int blinks = 0; bool wasBlink = false; float clockErr = 0f, followMax = 0f; int folds = 0;
            Color32[] first = null; int headChanged = 0;
            var root0 = _fox.Deformers[5].RootPx;
            float t = 0f;
            for (int k = 0; k < n; k++)
            {
                if (k > 0) { _ctrl.Tick(1f / fps); t += 1f / fps; }       // one step: body sim, expression and tails (BeforeSimulate)
                var px = Render(N, N);                                     // Render refreshes with dt 0: no second step
                clockErr = Mathf.Max(clockErr, Mathf.Abs(_fox.V5Time - t));
                followMax = Mathf.Max(followMax, (_fox.Deformers[5].RootPx - root0).magnitude);
                for (int i = 0; i < 9; i++) folds += _fox.Deformers[i].CountFlippedTriangles();
                if (_expr != null) { bool b = _expr.TryGetActiveFrame(out _, out _); if (b && !wasBlink) blinks++; wasBlink = b; }
                if (first == null) first = px; else if (k % 15 == 0) { int c = 0; for (int y = 900; y < 1150; y++) for (int x = 500; x < 760; x++) { var a = px[y * N + x]; var bb = first[y * N + x]; if (Mathf.Abs(a.r - bb.r) + Mathf.Abs(a.g - bb.g) + Mathf.Abs(a.b - bb.b) > 24) c++; } headChanged = Mathf.Max(headChanged, c); }
                if (!string.IsNullOrEmpty(dir))
                {
                    var tex = new Texture2D(N, N, TextureFormat.RGBA32, false); tex.SetPixels32(px); tex.Apply();
                    File.WriteAllBytes(Path.Combine(dir, $"f{k:00000}.png"), tex.EncodeToPNG()); UnityEngine.Object.Destroy(tex);
                }
                if (k % 30 == 0) yield return null;
            }
            Frame1to1();
            Report.AppendLine($"- Full Idle {secs} s at {fps} fps ({n} frames{(string.IsNullOrEmpty(dir) ? ", not saved" : ", saved")}): tails clock vs play time {clockErr:0.0000} s; " +
                              $"06 hanging point carried by the pelvis up to {followMax:0.00} px; blinks {blinks}; head / shoulder area pixels changed vs frame 0 up to {headChanged}; folds {folds}.");
            Assert.Less(clockErr, 1e-3f, "one clock"); Assert.Greater(followMax, 0.2f, "tails follow the pelvis"); Assert.AreEqual(0, folds);
            Assert.Greater(headChanged, 50, "the body idle is running");
            CheckShas();
        }
    }
}
