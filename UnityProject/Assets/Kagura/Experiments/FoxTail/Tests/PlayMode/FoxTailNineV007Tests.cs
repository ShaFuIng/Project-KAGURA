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
    /// Nine tails v007 (Codex, approved by the user 2026-12-17; ArtSource/Approved/HiFiIdle/nine_tails_breath50_vertical_idle_v007):
    /// the bake plays on the character's own breath clock (six breaths), the pelvis carries every hanging point once, and the
    /// result matches Codex's tips.csv / track06.csv after the actual follow is swapped for pelvis_reference.csv. The body is
    /// warmed up two breaths like the offline preview, and v007's breath 0 is the first recorded frame.
    /// Inputs (env): KAGURA_FOX_USER_PRESET, KAGURA_HIFI_USER_PRESET, KAGURA_HIFI_EXPR_PRESET, KAGURA_FOX_V007_DIR (the approved
    /// package, read-only), KAGURA_FOX_V007_FRAMES (frames for the videos, optional).
    /// </summary>
    public class FoxTailNineV007Tests : FoxTailTestBase
    {
        static readonly StringBuilder Report = new StringBuilder();
        [OneTimeTearDown] public void WriteReport() { if (Report.Length > 0) AppendReport("nine_tails_v007_report.md", "Nine tails v007 in Unity report", Report); }

        static string Env(string k, string fallback = null) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? fallback : v; }
        static string Sha(string path) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
        string FoxPreset => Env("KAGURA_FOX_USER_PRESET", Path.Combine(Application.dataPath, "Kagura/Experiments/FoxTail/Presets/fox_tail_preset.json"));
        string HifiPreset => Env("KAGURA_HIFI_USER_PRESET", Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_user_preset.json"));
        string ExprPreset => Env("KAGURA_HIFI_EXPR_PRESET", Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_expression_preset.json"));
        string Pkg => Env("KAGURA_FOX_V007_DIR", Path.GetFullPath(Path.Combine(Application.dataPath, "../../ArtSource/Approved/HiFiIdle/nine_tails_breath50_vertical_idle_v007")));

        const int Fps = 30, LoopFrames = 675, Warm = 225;   // 22.5 s; two breaths of warm-up (3.75 s each at 16 bpm)
        Dictionary<string, string> _sha;

        static Dictionary<string, float[]> Csv(string path)
        {
            var lines = File.ReadAllLines(path); var head = lines[0].Split(',');
            var cols = head.ToDictionary(h => h, h => new float[lines.Length - 1]);
            for (int r = 1; r < lines.Length; r++) { var v = lines[r].Split(','); for (int c = 0; c < head.Length; c++) cols[head[c]][r - 1] = float.Parse(v[c], System.Globalization.CultureInfo.InvariantCulture); }
            return cols;
        }

        void LoadUser()
        {
            _sha = new[] { FoxPreset, HifiPreset, ExprPreset }.Where(File.Exists).ToDictionary(p => p, Sha);
            File.Copy(FoxPreset, TempPreset, true);
            _fox.SetMode(FoxViewMode.AllNine);
            Assert.IsTrue(_fox.LoadPreset());
            _fox.SetMode(FoxViewMode.AllNine);
            var p = JsonUtility.FromJson<FoxTailPreset>(File.ReadAllText(FoxPreset));
            for (int i = 0; i < 9; i++) { Assert.AreEqual(p.tails[i].offset, _fox.tails[i].offset); Assert.AreEqual(p.tails[i].angle, _fox.tails[i].angle, 1e-4f); Assert.AreEqual(p.tails[i].scale, _fox.tails[i].scale, 1e-4f); }
            _fox.global.nineV007 = true; _fox.global.nineV005 = false; _fox.global.tail06Natural = false; _fox.showPanel = false;
            _ctrl.settings = JsonUtility.FromJson<IdleSettings>(File.ReadAllText(HifiPreset)); _ctrl.NotifyChanged();
            if (_expr != null) { JsonUtility.FromJsonOverwrite(File.ReadAllText(ExprPreset), _expr.settings); _expr.StopSpirit(); _expr.ClearForce(); _expr.SetNaturalBlink(_expr.settings.naturalBlink); }
            _fox.SnapToTargets(); _fox.RestartMotion(); _ctrl.RestartMotion(); _fox.v007CycleOrigin = 0d; Step(0f);
            Assert.IsTrue(_fox.BakedActive && _fox.Baked != null && _fox.Baked.Frames == 676, "v007 not active: " + _fox.BakedStatus);
            // warm the body two breaths like the offline preview, then v007's breath 0 = now (the body keeps its state)
            for (int k = 0; k < Warm; k++) _ctrl.Tick(1f / Fps);
            _fox.v007CycleOrigin = _ctrl.BreathCycles; _fox.Refresh(0f);
        }

        void CheckShas()
        {
            foreach (var kv in _sha) Assert.AreEqual(kv.Value, Sha(kv.Key), "preset changed: " + kv.Key);
            Report.AppendLine("- Presets read-only, SHA-256 unchanged: " + string.Join("; ", _sha.Select(kv => $"{Path.GetFileName(kv.Key)} {kv.Value}")));
        }

        Vector2 Follow(int i) => _fox.Deformers[i].RootPx - (_fox.Rig.Get(i + 1).defaultHang + _fox.OffsetNow(i));

        [UnityTest, Timeout(3600000)]
        public IEnumerator V007_BreathClock_MatchesCodex_TwoLoops_NoDrift()
        {
            if (!_fox.IdleLayoutRig) Assert.Ignore("rig is not the idle_v003 set");
            Assert.IsTrue(Directory.Exists(Pkg), "approved v007 package: " + Pkg);
            var pkgSha = Sha(Path.Combine(Pkg, "nine_tails_vertical_v007.bytes"));
            Assert.AreEqual("3a58b539d10320d8ac2a6b904f276729acb1810125844afb314ba197a7202a9a", pkgSha);
            LoadUser();
            var m = _fox.Baked;
            Report.AppendLine($"- {_fox.BakedStatus}; approved package SHA-256 {pkgSha}; warm-up {Warm} frames ({Warm / (float)Fps} s), v007 breath 0 = cycle {_fox.v007CycleOrigin:0.000000} of the body's breath clock; HiFi breath {_ctrl.settings.breathBpm} bpm.");
            var tips = Csv(Path.Combine(Pkg, "tips.csv")); var pel = Csv(Path.Combine(Pkg, "pelvis_reference.csv")); var t06 = Csv(Path.Combine(Pkg, "track06.csv"));
            var info = File.ReadAllText(Path.Combine(Pkg, "bake_info.json"));
            int[] Idx(int n) { int a = info.IndexOf($"\"{n}\": {{", StringComparison.Ordinal); int b = info.IndexOf("root_mid_tip_indices", a, StringComparison.Ordinal); int c = info.IndexOf('[', b), d = info.IndexOf(']', c); return info.Substring(c + 1, d - c - 1).Split(',').Select(x => int.Parse(x.Trim())).ToArray(); }
            var rmt = Enumerable.Range(1, 9).Select(Idx).ToArray();

            int total = 2 * LoopFrames + 30;   // two loops and a second past the seam
            var err = new float[9]; float err06 = 0f, clockErr = 0f, drift = 0f, followMax = 0f; int folds = 0; float stretch = 0f;
            var tipY = new float[9][]; for (int i = 0; i < 9; i++) tipY[i] = new float[total];
            var y06 = new float[3][]; for (int j = 0; j < 3; j++) y06[j] = new float[total];
            var firstLoop = new Vector2[9][];
            for (int k = 0; k < total; k++)
            {
                if (k > 0) _ctrl.Tick(1f / Fps);     // one step: body, expression, tails
                _fox.Refresh(0f);
                int f = k % LoopFrames;
                { float dc = Mathf.Abs(_fox.V007Time() - f / (float)Fps); clockErr = Mathf.Max(clockErr, Mathf.Min(dc, 22.5f - dc)); }
                for (int i = 0; i < 9; i++)
                {
                    var d = _fox.Deformers[i]; var map = _fox.BakedMap(i); var fo = Follow(i);
                    followMax = Mathf.Max(followMax, fo.magnitude);
                    var refDy = new Vector2(0f, pel[$"tail{i + 1:00}_dy"][f]);
                    Vector2 At(int bakedIdx) => d.CurrentPx[map[bakedIdx]] - fo + refDy;   // Unity, with Codex's preview pelvis instead of ours
                    var tip = At(rmt[i][2]);
                    err[i] = Mathf.Max(err[i], (tip - new Vector2(tips[$"tail{i + 1:00}_x"][f], tips[$"tail{i + 1:00}_y"][f])).magnitude);
                    tipY[i][k] = tip.y;
                    if (i == 5)
                    {
                        var r = At(rmt[5][0]); var mid = At(rmt[5][1]);
                        err06 = Mathf.Max(err06, Mathf.Abs(r.y - t06["root_y"][f]), Mathf.Abs(mid.y - t06["mid_y"][f]), Mathf.Abs(tip.y - t06["tip_y"][f]),
                                          Mathf.Abs(mid.x - t06["mid_x"][f]), Mathf.Abs(tip.x - t06["tip_x"][f]));
                        y06[0][k] = r.y; y06[1][k] = mid.y; y06[2][k] = tip.y;
                    }
                    folds += d.CountFlippedTriangles(); stretch = Mathf.Max(stretch, d.MaxEdgeStretch(1f));
                    var rel = d.CurrentPx.Select(p => p - fo).ToArray();
                    if (k == 100) firstLoop[i] = rel;
                    if (k == 100 + LoopFrames) drift = Mathf.Max(drift, rel.Zip(firstLoop[i], (a, b) => (a - b).magnitude).Max());
                }
                if (k % 60 == 0) yield return null;
            }
            // timing over the first loop: frame of each breath's highest tip (smallest y), per tail; 06 root / mid / tip
            int Peak(float[] y, int b) { int s = b * 112 + (b > 2 ? 1 : 0), e = Mathf.Min(LoopFrames, s + 113); int best = s; for (int q = s; q < e; q++) if (y[q] < y[best]) best = q; return best; }
            var peaks = Enumerable.Range(0, 9).Select(i => Enumerable.Range(0, 6).Select(b => Peak(tipY[i], b)).ToArray()).ToArray();
            var spread = Enumerable.Range(0, 6).Select(b => peaks.Max(p => p[b]) - peaks.Min(p => p[b])).ToArray();
            var lagMid = Enumerable.Range(0, 6).Select(b => Peak(y06[1], b) - Peak(y06[0], b)).ToArray();
            var lagTip = Enumerable.Range(0, 6).Select(b => Peak(y06[2], b) - Peak(y06[0], b)).ToArray();
            var stroke = Enumerable.Range(0, 6).Select(b => { int s = b * 112, e = Mathf.Min(LoopFrames, s + 113); float lo = float.MaxValue, hi = float.MinValue; for (int q = s; q < e; q++) { lo = Mathf.Min(lo, y06[2][q]); hi = Mathf.Max(hi, y06[2][q]); } return hi - lo; }).ToArray();
            Report.AppendLine($"- {total} frames at {Fps} fps on the body's breath clock (two loops + 1 s): sample time vs frame clock {clockErr:0.0000} s; pelvis follow up to {followMax:0.00} px.");
            Report.AppendLine("- Red tips vs Codex tips.csv (Unity canvas px - actual follow + pelvis_reference dy), largest per tail: " + string.Join(" ", err.Select((e, i) => $"{i + 1:00}:{e:0.000}")) +
                              $" px; 06 root / mid / tip vs track06.csv {err06:0.000} px; second loop vs first (shape relative to the root, frame 100) {drift:0.0000} px; folds {folds}; stretch {stretch:0.00}.");
            Report.AppendLine($"- Tip high points per breath, spread across the nine tails (frames): {string.Join(", ", spread)}; 06 mid after root: {string.Join(", ", lagMid)} frames, tip after root: {string.Join(", ", lagTip)} frames; " +
                              $"06 tip vertical stroke per breath: {string.Join(", ", stroke.Select(x => x.ToString("0.0")))} px.");
            Report.AppendLine("- Tip high-point frames per tail (first loop): " + string.Join("; ", peaks.Select((p, i) => $"{i + 1:00} " + string.Join("/", p))));
            Assert.Less(err.Max(), 0.2f, "tips follow Codex"); Assert.Less(err06, 0.2f); Assert.Less(clockErr, 0.002f); Assert.Less(drift, 0.01f);
            Assert.AreEqual(0, folds);
            // pause / resume / restart on the same clock
            float t0 = _fox.V007Time(); for (int q = 0; q < 10; q++) Step(0f); Assert.AreEqual(t0, _fox.V007Time(), 1e-6f, "pause holds");
            _ctrl.Tick(1f / Fps); Assert.AreEqual((t0 + 1f / Fps) % 22.5f, _fox.V007Time(), 1e-3f, "resume continues");
            _fox.RestartMotion(); _ctrl.RestartMotion(); _fox.v007CycleOrigin = 0d; Step(0f); Assert.AreEqual(0f, _fox.V007Time(), 1e-6f, "restart = breath 0");
            Report.AppendLine("- Pause (dt 0 x10) holds the v007 time, one step resumes it by exactly one frame, restart returns to breath 0.");
            CheckShas();
        }

        /// <summary>Frames for the videos (only when KAGURA_FOX_V007_FRAMES is set): full Idle, 675 frames after the warm-up.</summary>
        [UnityTest, Timeout(3600000)]
        public IEnumerator Frames_V007_FullIdle()
        {
            var dir = Env("KAGURA_FOX_V007_FRAMES");
            if (string.IsNullOrEmpty(dir) || !HasGpu) { Assert.Ignore("KAGURA_FOX_V007_FRAMES not set"); yield break; }
            if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
            LoadUser();
            _cam.orthographicSize = N / 200f; _cam.transform.position = new Vector3(0f, 0f, -10f);
            int blinks = 0; bool was = false;
            for (int k = 0; k < LoopFrames; k++)
            {
                if (k > 0) _ctrl.Tick(1f / Fps);
                var px = Render(N, N);
                if (_expr != null) { bool b = _expr.TryGetActiveFrame(out _, out _); if (b && !was) blinks++; was = b; }
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false); tex.SetPixels32(px); tex.Apply();
                File.WriteAllBytes(Path.Combine(dir, $"f{k:00000}.png"), tex.EncodeToPNG()); UnityEngine.Object.Destroy(tex);
                if (k % 30 == 0) yield return null;
            }
            Frame1to1();
            Report.AppendLine($"- Recorded {LoopFrames} frames (1254 px, after a {Warm}-frame warm-up; frame k = v007 frame k): blinks {blinks}.");
            CheckShas();
        }
    }
}
