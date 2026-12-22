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
    /// W00 / W01 fox ears in the approved full Idle (FoxTailPhase1: nine tails v007, user presets read-only).
    /// Env (optional): KAGURA_FOX_USER_PRESET / KAGURA_HIFI_USER_PRESET / KAGURA_HIFI_EXPR_PRESET (read-only presets),
    /// KAGURA_EAR_FRAMES (dir: write PNG frames for the review videos), KAGURA_EAR_VARIANTS (comma list, default all).
    /// </summary>
    public class FoxTailEarTests : FoxTailTestBase
    {
        static readonly StringBuilder Report = new StringBuilder();
        [OneTimeTearDown] public void WriteReport() { if (Report.Length > 0) AppendReport("ear_w01_report.md", "W00 / W01 fox ears report", Report); }

        static string Env(string k, string fallback = null) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? fallback : v; }
        static string Sha(string path) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
        string FoxPreset => Env("KAGURA_FOX_USER_PRESET", Path.Combine(Application.dataPath, "Kagura/Experiments/FoxTail/Presets/fox_tail_preset.json"));
        string HifiPreset => Env("KAGURA_HIFI_USER_PRESET", Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_user_preset.json"));
        string ExprPreset => Env("KAGURA_HIFI_EXPR_PRESET", Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_expression_preset.json"));

        const int Fps = 30;
        const int BlinkSeed = 424242;
        HiFiEarController _ear;
        Dictionary<string, string> _sha;
        Color32[] _mask;   // ear mask (CPU copy)
        Color32[] _art;    // body art (alpha)

        void LoadUser(float wind = -1f)
        {
            _sha = new[] { FoxPreset, HifiPreset, ExprPreset }.Where(File.Exists).ToDictionary(p => p, Sha);
            File.Copy(FoxPreset, TempPreset, true);
            _fox.SetMode(FoxViewMode.AllNine);
            Assert.IsTrue(_fox.LoadPreset());
            _fox.SetMode(FoxViewMode.AllNine);
            _fox.global.nineV007 = true; _fox.global.nineV005 = false; _fox.global.tail06Natural = false; _fox.showPanel = false;
            _ctrl.settings = JsonUtility.FromJson<IdleSettings>(File.ReadAllText(HifiPreset));
            if (wind >= 0f) _ctrl.settings.wind = wind;
            _ctrl.NotifyChanged();
            if (_expr != null)
            {
                JsonUtility.FromJsonOverwrite(File.ReadAllText(ExprPreset), _expr.settings); _expr.StopSpirit(); _expr.ClearForce();
                _expr.Blink.Reseed(BlinkSeed); _expr.SetNaturalBlink(false); _expr.SetNaturalBlink(_expr.settings.naturalBlink);
            }
            _ear = UnityEngine.Object.FindFirstObjectByType<HiFiEarController>();
            Assert.IsNotNull(_ear, "HiFiEarController missing in FoxTailPhase1 (run HiFiEarBaker)");
            HiFiEarController.PresetPathOverride = Path.Combine(Application.temporaryCachePath, "hifi_ear_preset_test_none.json");
            _ear.usePreset = false; _ear.layerOn = true;
            _ear.settings = new EarSettings { autonomous = false }; _ear.Motion.Script = null; _ear.Restart(1);
            _mask ??= _ear.earMask.GetPixels32();
            _fox.SnapToTargets(); _fox.RestartMotion(); _ctrl.RestartMotion(); _fox.v007CycleOrigin = 0d; Step(0f);
            Assert.IsTrue(_fox.BakedActive, "v007 not active: " + _fox.BakedStatus);
        }

        void CheckShas()
        {
            foreach (var kv in _sha) Assert.AreEqual(kv.Value, Sha(kv.Key), "preset changed: " + kv.Key);
        }

        void Tick(float dt) { _ctrl.Tick(dt); _fox.Refresh(0f); }

        int EarW(int i) => Mathf.Max(_mask[i].r, _mask[i].g);   // i = bottom-up row index (same layout as the render)

        Color32[] RenderEars(bool on)
        {
            bool was = _ear.layerOn; _ear.layerOn = on; _ear.Push();
            try { return Render(); } finally { _ear.layerOn = was; _ear.Push(); }
        }

        // ------------------------------------------------------------------------------------------------ W00
        [UnityTest, Timeout(600000)]
        public IEnumerator W00_ApprovedWind_vs_NoWind_Report()
        {
            LoadUser();
            Report.AppendLine($"## W00 ({DateTime.Now:yyyy-MM-dd HH:mm})");
            Report.AppendLine($"- Approved user preset as played: wind {_ctrl.settings.wind}, gust {_ctrl.settings.gust}, hair {_ctrl.settings.hair}, sleeves {_ctrl.settings.sleeves}, skirt {_ctrl.settings.skirt}, apron {_ctrl.settings.apron}, tassels {_ctrl.settings.tassels}, talismans {_ctrl.settings.talismans}, breath {_ctrl.settings.breathBpm} bpm.");
            var sim = _ctrl.Simulation;
            var groups = new Dictionary<string, int[]> { { "twintails 13/14", new[] { 13, 14 } }, { "hair ornaments 15/16", new[] { 15, 16 } }, { "sleeves 11/12", new[] { 11, 12 } },
                                                          { "skirt 4", new[] { 4 } }, { "apron 5", new[] { 5 } }, { "tassels 30-39", Enumerable.Range(30, 10).ToArray() }, { "talismans 41-43", new[] { 41, 42, 43 } }, { "head 8 (ears ride on it)", new[] { 8 } } };
            var res = new Dictionary<string, (float mx, float sd, float p95)[]>();
            float[] winds = { _ctrl.settings.wind, 0f };
            var tails = new List<Vector2[]>[2];
            for (int w = 0; w < 2; w++)
            {
                _ctrl.settings.wind = winds[w]; _ctrl.NotifyChanged(); _ctrl.RestartMotion(); _fox.RestartMotion(); _fox.v007CycleOrigin = 0d; Step(0f);
                var samples = groups.ToDictionary(g => g.Key, g => new List<Vector2>());
                tails[w] = new List<Vector2[]>();
                for (int k = 0; k < 60 * Fps; k++)
                {
                    Tick(1f / Fps);
                    foreach (var g in groups)
                    {
                        Vector2 sum = Vector2.zero; int c = 0;
                        foreach (var id in g.Value) if (sim.HasPart(id)) { var p = sim.Parts.First(q => q.id == id); sum += sim.DisplacementNoMicro(id, p.tip); c++; }
                        if (c > 0) samples[g.Key].Add(sum / c);
                    }
                    if (k % 30 == 0) tails[w].Add(Enumerable.Range(0, 9).Select(i => _fox.Deformers[i].CurrentPx.Last()).ToArray());
                    if (k % 120 == 0) yield return null;
                }
                foreach (var g in samples)
                {
                    if (g.Value.Count == 0) continue;
                    var xs = g.Value.Select(v => v.x).ToArray();
                    float mean = xs.Average(), sd = Mathf.Sqrt(xs.Select(x => (x - mean) * (x - mean)).Average());
                    var mags = g.Value.Select(v => v.magnitude).OrderBy(x => x).ToArray();
                    if (!res.ContainsKey(g.Key)) res[g.Key] = new (float, float, float)[2];
                    res[g.Key][w] = (mean, sd, mags[(int)(0.95f * (mags.Length - 1))]);
                }
            }
            Report.AppendLine($"- 60 s of the body simulation each (same restart, 30 fps). Free end (tip) of each part, px on the 1254 px canvas; A = approved (wind {winds[0]}), B = wind 0:");
            Report.AppendLine("  | part | A mean x | A sd x | A p95 | B mean x | B sd x | B p95 |");
            Report.AppendLine("  |---|---|---|---|---|---|---|");
            foreach (var kv in res) Report.AppendLine($"  | {kv.Key} | {kv.Value[0].mx:0.00} | {kv.Value[0].sd:0.00} | {kv.Value[0].p95:0.00} | {kv.Value[1].mx:0.00} | {kv.Value[1].sd:0.00} | {kv.Value[1].p95:0.00} |");
            float tailDiff = 0f;
            for (int k = 0; k < tails[0].Count; k++) for (int i = 0; i < 9; i++) tailDiff = Mathf.Max(tailDiff, (tails[0][k][i] - tails[1][k][i]).magnitude);
            Report.AppendLine($"- Nine tails v007 tip, A vs B: largest difference {tailDiff:0.00} px (v007 is a bake on the breath clock; only the pelvis hanging point carries the skirt's air push).");
            CheckShas();
        }

        // ------------------------------------------------------------------------------------------------ W01
        [UnityTest, Timeout(600000)]
        public IEnumerator W01_EarsOff_Equals_Approved_And_Flick_Stays_In_Ear_Regions()
        {
            if (!HasGpu) Assert.Ignore("no GPU");
            LoadUser();
            _art ??= _fox.body.sprite.texture.GetPixels32();
            for (int k = 0; k < 40; k++) Tick(1f / Fps);
            var off = RenderEars(false); var onRest = RenderEars(true);
            Assert.AreEqual(0, Diff(off, onRest, 0), "ear layer on at rest == approved render, pixel for pixel");
            Report.AppendLine($"## W01 ({DateTime.Now:yyyy-MM-dd HH:mm})");
            Report.AppendLine("- Ear layer on, no event: 0 px differ from the ear layer off (the approved ears).");
            foreach (var (preset, name) in new[] { (EarSettings.PresetB(), "B"), (EarSettings.PresetC(), "C") })
            foreach (var side in new[] { EarSide.Left, EarSide.Right })
            foreach (var sign in new[] { 1f, -1f })
            {
                preset.autonomous = false; _ear.settings = preset; _ear.Restart(1);
                _ear.Motion.Add(new EarEvent { start = _ear.Motion.Time, ear = side, kind = EarEventKind.Flick, amp = sign * preset.flickDeg, rise = 0.09f, fall = 0.5f, rebound = preset.rebound });
                for (int k = 0; k < 26; k++) Tick(1f / 240f);   // 0.108 s: body at its peak, tip arriving
                float peakBody = Mathf.Abs(_ear.Motion.ShaderTipDeg(side));
                var peakImg = RenderEars(true); var peakOff = RenderEars(false);
                var bg = peakOff[N * N - 1];
                int changed = 0, outside = 0, belowBase = 0; var outsideAt = new StringBuilder();
                var e = _ear.EarOf(side);
                for (int i = 0; i < off.Length; i++)
                {
                    var p = peakImg[i]; var q = peakOff[i];
                    if (Mathf.Max(Mathf.Abs(p.r - q.r), Mathf.Abs(p.g - q.g), Mathf.Abs(p.b - q.b)) <= 2) continue;
                    changed++;
                    int x = i % N, y = i / N;
                    bool nearEar = false;
                    for (int dy = -2; dy <= 2 && !nearEar; dy++) for (int dx = -2; dx <= 2 && !nearEar; dx++)
                    { int xx = x + dx, yy = y + dy; if (xx >= 0 && yy >= 0 && xx < N && yy < N && (EarW(yy * N + xx) > 0 || _mask[yy * N + xx].a == 255)) nearEar = true; }
                    // faint AI halo pixels (alpha < 12 / 255 around every outline) are not art: ignore them here
                    if (!nearEar && _art[i].a >= 12) { outside++; if (outsideAt.Length < 300) outsideAt.Append($"({x},{N - 1 - y}) "); }
                    // below the visible base line (the ear root): must not move (2 px margin for the furry blend)
                    Vector2 d = e.baseB - e.baseA, n = new Vector2(-d.y, d.x).normalized; if (Vector2.Dot(e.tip - e.baseA, n) < 0) n = -n;
                    float dist = Vector2.Dot(new Vector2(x + 0.5f, y + 0.5f) - e.baseA, n);
                    if (dist < -2f && Mathf.Abs(x - e.pivot.x) < 70) belowBase++;
                }
                // opaque area in the ear's region: no holes / no big stretch
                int aOff = 0, aOn = 0;
                for (int i = 0; i < off.Length; i++) if (EarW(i) > 0 && (side == EarSide.Left ? _mask[i].r : _mask[i].g) > 0) { if (!Same(peakOff[i], bg)) aOff++; if (!Same(peakImg[i], bg)) aOn++; }
                Report.AppendLine($"- Preset {name}, {side} flick {(sign > 0 ? "outward" : "inward")} {preset.flickDeg} deg (tip peak {peakBody:0.0} deg): {changed} px changed, {outside} px outside the ear regions, {belowBase} px below the ear base line{(outside > 0 ? " [outside at top-left " + outsideAt + "]" : "")}; ear-region drawn area {aOff} -> {aOn} px ({(aOn - aOff) * 100f / Mathf.Max(1, aOff):+0.0;-0.0} %).");
                Assert.Greater(changed, 200, "flick visible");
                Assert.AreEqual(0, outside, "nothing outside the ear regions moves");
                Assert.AreEqual(0, belowBase, "ear root does not slide");
                Assert.Less(Mathf.Abs(aOn - aOff), 0.05f * aOff, "no hole / no large stretch");
                if (name == "C" && sign > 0) SavePng($"ear_peak_{name}_{side}.png", Crop(peakImg, new RectInt(520, 0, 300, 170), 3, out int w, out int h), w, h);
                for (int k = 0; k < 60; k++) Tick(1f / Fps);
                Assert.AreEqual(0f, _ear.Motion.BodyDeg(side)); Assert.AreEqual(0f, _ear.Motion.ShaderTipDeg(side));
                Assert.AreEqual(0, Diff(RenderEars(true), RenderEars(false), 0), "back to the approved ears after the flick");
                yield return null;
            }
            CheckShas();
            LogAssert.NoUnexpectedReceived();
        }

        static bool Same(Color32 a, Color32 b) => Mathf.Abs(a.r - b.r) <= 3 && Mathf.Abs(a.g - b.g) <= 3 && Mathf.Abs(a.b - b.b) <= 3;

        [UnityTest, Timeout(600000)]
        public IEnumerator W01_Mesh_NoFold_LowStretch_At_C_Peak()
        {
            LoadUser();
            int cell = 8;
            float worstStretch = 0f, worstSquash = 9f; int folds = 0, foldsEmpty = 0; var foldAt = new StringBuilder();
            _art ??= _fox.body.sprite.texture.GetPixels32();
            foreach (var side in new[] { EarSide.Left, EarSide.Right })
            foreach (var sign in new[] { 1f, -1f })
            {
                var s = EarSettings.PresetC(); s.autonomous = false; _ear.settings = s; _ear.Restart(1);
                _ear.Motion.Add(new EarEvent { start = 0f, ear = side, kind = EarEventKind.Flick, amp = sign * 12f, rise = 0.09f, fall = 0.5f, rebound = 0.25f });
                float tMax = 0f;
                for (int k = 0; k < 120; k++)
                {
                    _ear.Motion.Step(1f / 240f);
                    tMax = Mathf.Max(tMax, Mathf.Abs(_ear.Motion.ShaderTipDeg(side)));
                    if (k % 6 != 0) continue;
                    // CPU mirror on the 8 px mesh grid inside this ear's region
                    for (int y = 0; y + cell < N; y += cell)
                    for (int x = 0; x + cell < N; x += cell)
                    {
                        int i0 = y * N + x;
                        if (EarW(i0) == 0 && EarW(i0 + cell) == 0 && EarW(i0 + cell * N) == 0 && EarW(i0 + cell * N + cell) == 0) continue;
                        Vector2 P(int xx, int yy) { var m = _mask[yy * N + xx]; var p = new Vector2(xx, yy); return p + _ear.DisplacementAt(p, m.r / 255f, m.g / 255f, m.b / 255f); }
                        var a = P(x, y); var b = P(x + cell, y); var c = P(x, y + cell); var d = P(x + cell, y + cell);
                        float ar1 = Cross(b - a, c - a), ar2 = Cross(c - d, b - d);
                        bool art = false;
                        for (int yy = y; yy <= y + cell && !art; yy++) for (int xx = x; xx <= x + cell && !art; xx++) if (_art[yy * N + xx].a >= 12) art = true;
                        if (ar1 <= 0f || ar2 <= 0f) { if (art) { folds++; if (foldAt.Length < 200) foldAt.Append($"({x},{N - 1 - y}) "); } else foldsEmpty++; }
                        if (!art) continue;
                        foreach (var len in new[] { (b - a).magnitude, (c - a).magnitude, (d - b).magnitude, (d - c).magnitude })
                        { worstStretch = Mathf.Max(worstStretch, len / cell); worstSquash = Mathf.Min(worstSquash, len / cell); }
                    }
                }
                Report.AppendLine($"- Mesh check {side} {(sign > 0 ? "outward" : "inward")} 12 deg flick (tip up to {tMax:0.0} deg): 8 px cells inside the ear regions.");
                yield return null;
            }
            Report.AppendLine($"- Mesh over all C flicks (8 px cells that hold art): folds {folds}, largest cell-edge stretch x{worstStretch:0.00}, squash x{worstSquash:0.00}; fully transparent margin cells folded {foldsEmpty} (invisible).{(folds > 0 ? " Folds at top-left cell corners " + foldAt : "")}");
            Assert.AreEqual(0, folds);
            Assert.Less(worstStretch, 1.6f); Assert.Greater(worstSquash, 0.5f);
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        [UnityTest, Timeout(900000)]
        public IEnumerator W01_Regression_Tails_Breath_Blink_Unchanged()
        {
            LoadUser();
            var runs = new List<Vector2[]>[2]; var cycles = new double[2][]; var blinks = new int[2];
            for (int r = 0; r < 2; r++)
            {
                var s = EarSettings.PresetC(); s.frequency = 3f; s.fixedSeed = true; s.seed = 77; s.autonomous = r == 0;
                _ear.settings = s; _ear.layerOn = r == 0; _ear.Motion.Script = null; _ear.Restart(77);
                _expr.Blink.Reseed(BlinkSeed); _expr.SetNaturalBlink(false); _expr.SetNaturalBlink(true);
                _ctrl.RestartMotion(); _fox.RestartMotion(); _fox.v007CycleOrigin = 0d; Step(0f);
                runs[r] = new List<Vector2[]>(); cycles[r] = new double[900]; bool was = false;
                for (int k = 0; k < 900; k++)
                {
                    Tick(1f / Fps);
                    runs[r].Add(Enumerable.Range(0, 9).SelectMany(i => _fox.Deformers[i].CurrentPx).ToArray());
                    cycles[r][k] = _ctrl.BreathCycles;
                    bool b = _expr.TryGetActiveFrame(out _, out _); if (b && !was) blinks[r]++; was = b;
                    if (k % 120 == 0) yield return null;
                }
            }
            float d = 0f;
            for (int k = 0; k < 900; k++) for (int j = 0; j < runs[0][k].Length; j++) d = Mathf.Max(d, (runs[0][k][j] - runs[1][k][j]).magnitude);
            double dc = 0; for (int k = 0; k < 900; k++) dc = Math.Max(dc, Math.Abs(cycles[0][k] - cycles[1][k]));
            int events = _ear.Motion.Log.Count;
            Report.AppendLine($"- Regression 30 s, ears C at 3x frequency vs ears off: nine-tail vertices max diff {d:0.000000} px, breath clock diff {dc:0.000000} cycles ({cycles[0][899]:0.000} breaths in 30 s = {cycles[0][899] * 2:0.0} bpm), blinks {blinks[0]} vs {blinks[1]}.");
            Assert.AreEqual(0f, d, "tails identical"); Assert.AreEqual(0d, dc, "breath identical");
            Assert.AreEqual(blinks[1], blinks[0]); Assert.Greater(blinks[0], 0);
            Assert.AreEqual(16f, _ctrl.settings.breathBpm);
            CheckShas();
            LogAssert.NoUnexpectedReceived();
        }

        // ------------------------------------------------------------------------------------------------ frames for the videos
        /// <summary>Scripted demo (same events for A / B / C): durations fixed, amplitudes from each preset.</summary>
        static List<EarEvent> Demo(EarSettings s)
        {
            EarEvent T(float t, EarSide e, float sign, float k = 1f) => new EarEvent { start = t, ear = e, kind = EarEventKind.Turn, amp = sign * s.turnDeg * k, rise = 0.25f, hold = 0.45f, fall = 0.4f };
            EarEvent F(float t, EarSide e, float sign) => new EarEvent { start = t, ear = e, kind = EarEventKind.Flick, amp = sign * s.flickDeg, rise = 0.09f, fall = 0.5f, rebound = s.rebound };
            EarEvent Y(float t, EarSide e, float amp) => new EarEvent { start = t, ear = e, kind = EarEventKind.Sympathetic, amp = amp, rise = 0.12f, hold = 0.05f, fall = 0.38f };
            return new List<EarEvent>
            {
                T(1.2f, EarSide.Left, 1f), T(3.4f, EarSide.Right, 1f, 1.1f),
                F(5.6f, EarSide.Left, 1f), Y(5.82f, EarSide.Right, 0.3f * s.flickDeg),
                T(8.6f, EarSide.Right, -0.75f), F(10.8f, EarSide.Right, 1f),
                T(13.6f, EarSide.Left, 1f, 0.85f), F(15.6f, EarSide.Left, 1f), T(18.0f, EarSide.Right, 1f, 0.8f),
            };
        }

        [UnityTest, Timeout(7200000)]
        public IEnumerator Frames_Ears()
        {
            var dir = Env("KAGURA_EAR_FRAMES");
            if (string.IsNullOrEmpty(dir) || !HasGpu) { Assert.Ignore("KAGURA_EAR_FRAMES not set"); yield break; }
            var want = Env("KAGURA_EAR_VARIANTS", "W00A,W00B,A,B,C,NB,NC").Split(',');
            var log = new StringBuilder();
            foreach (var v in want)
            {
                bool natural = v.StartsWith("N"); bool w00 = v.StartsWith("W00");
                LoadUser(v == "W00B" ? 0f : -1f);
                EarSettings s = v == "C" || v == "NC" ? EarSettings.PresetC() : EarSettings.PresetB();
                s.fixedSeed = true; s.seed = int.Parse(Env("KAGURA_EAR_SEED", "20261217"));
                s.autonomous = natural;
                _ear.settings = s;
                _ear.Motion.Script = (v == "A" || w00 || natural) ? null : Demo(s);
                if (v == "A" || w00) _ear.settings.autonomous = false;
                _ear.Restart(s.seed);
                int frames = (natural ? 60 : 20) * Fps;
                var sub = Path.Combine(dir, v); if (Directory.Exists(sub)) Directory.Delete(sub, true); Directory.CreateDirectory(sub);
                var csv = new StringBuilder("frame,t,L_body,L_tip,R_body,R_tip,breath,blink\n");
                for (int k = 0; k < frames; k++)
                {
                    if (k > 0) Tick(1f / Fps);
                    var px = Render(N, N);
                    var tex = new Texture2D(N, N, TextureFormat.RGBA32, false); tex.SetPixels32(px); tex.Apply();
                    File.WriteAllBytes(Path.Combine(sub, $"f{k:00000}.png"), tex.EncodeToPNG()); UnityEngine.Object.Destroy(tex);
                    var m = _ear.Motion;
                    csv.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0},{1:0.000},{2:0.000},{3:0.000},{4:0.000},{5:0.000},{6:0.0000},{7}", k, k / (float)Fps,
                        m.BodyDeg(EarSide.Left), m.ShaderTipDeg(EarSide.Left), m.BodyDeg(EarSide.Right), m.ShaderTipDeg(EarSide.Right), _ctrl.Breath, _expr.TryGetActiveFrame(out _, out _) ? 1 : 0));
                    if (k % 30 == 0) yield return null;
                }
                File.WriteAllText(Path.Combine(sub, "ear_track.csv"), csv.ToString());
                File.WriteAllText(Path.Combine(sub, "settings.json"), JsonUtility.ToJson(_ear.settings, true));
                File.WriteAllText(Path.Combine(sub, "hifi_settings.json"), JsonUtility.ToJson(_ctrl.settings, true));
                var evs = string.Join("\n", _ear.Motion.Log.Select(e => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.000}s {1} {2} {3:+0.00;-0.00} deg rise {4:0.000} hold {5:0.000} fall/total {6:0.000} rebound {7:0.00}", e.start, e.ear, e.kind, e.amp, e.rise, e.hold, e.fall, e.rebound)));
                File.WriteAllText(Path.Combine(sub, "events.txt"), evs + "\n");
                log.AppendLine($"- {v}: {frames} frames, wind {_ctrl.settings.wind}, events {_ear.Motion.Log.Count} (seed {_ear.Motion.UsedSeed}{(_ear.Motion.Script != null ? ", scripted demo" : "")}).");
            }
            Frame1to1();
            Report.Append(log);
            CheckShas();
        }
    }
}
