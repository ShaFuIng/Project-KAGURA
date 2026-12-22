using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Kagura.Experiments.HiFiIdle;
using Kagura.Experiments.HiFiIdle.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace Kagura.Experiments.ToriiPass.Tests
{
    /// <summary>
    /// How far each part group of the HiFi Idle moves on a 1080p screen, for the Portrait idle (user preset) and the
    /// Field idle (<see cref="ToriiFieldIdle.MakeField"/>), plus a strain scan of the Field settings and a ground check.
    /// Uses the same CPU mirror of the deformation field as HiFiIdleStrainScanTests (logic copied, that file untouched),
    /// over 3 breath cycles. Range per pixel = size of the box its displacement moves in; per group p50 / p95 / max.
    /// Changes nothing in the project; writes motion_scale/motion_scale_report.md.
    /// </summary>
    public class ToriiPassMotionScaleTests
    {
        const int Step = 8;
        const int StrainStep = 4;
        const int GroundStep = 2;
        const float WarnStrain = 1.0f, FailStrain = 2.0f; // same thresholds as HiFiIdleStrainScanTests
        const float Tolerance = 0.15f;                    // field/portrait ratio within +-15 % of the chosen gain
        const float GroundLimitFieldPx = 0.5f;
        // source px -> 1080p screen px
        const float PortraitScale = 1080f / (2f * 6.7f * HiFiIdlePaths.PixelsPerUnit);            // HiFi Idle "Full" view
        const float FieldScale = 1080f / ToriiPassPaths.CanvasH * ToriiPassPaths.CharacterScale;  // torii scene

        static readonly (PartGroup g, float gain)[] Checked =
        {
            (PartGroup.Head, ToriiFieldIdle.BodyGain), (PartGroup.Chest, ToriiFieldIdle.BodyGain),
            (PartGroup.Shoulders, ToriiFieldIdle.BodyGain), (PartGroup.Hair, 2.5f), (PartGroup.Tails, 2.5f),
        };

        static string EvidenceDir
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_TORII_MOTION_EVIDENCE");
                var dir = Path.Combine(!string.IsNullOrEmpty(env) ? env
                    : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "ClaudeCode", "T05", "field_idle_v001")), "motion_scale");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        static Vector2 Field(HiFiIdleSimulation sim, HiFiIdleMaskBaker.Result r, int x, int y)
        {
            int i = y * r.Width + x;
            var p = new Vector2(x, y);
            float wb = r.W1[i] / 255f, wc = r.W2[i] / 255f, we = r.W3[i] / 255f;
            var d = sim.DisplacementNoMicro(r.Id0[i], p) * (1f - wb - wc - we);
            if (we > 0f) d += sim.DisplacementNoMicro(r.LabelD[i], p) * we;
            if (wb > 0f) d += sim.DisplacementNoMicro(r.LabelB[i], p) * wb;
            if (wc > 0f) d += sim.DisplacementNoMicro(r.LabelC[i], p) * wc;
            float budget = Mathf.Max(0f, r.StaticDistance[i] - 13f) * 0.9f;
            float len = d.magnitude;
            return len > budget ? d * (budget / Mathf.Max(len, 1e-5f)) : d;
        }

        static float BreathCurve(float cycles)
        {
            float u = cycles - Mathf.Floor(cycles);
            float io(float x) => -(Mathf.Cos(Mathf.PI * x) - 1f) / 2f;
            if (u < 0.40f) return io(u / 0.40f);
            if (u < 0.48f) return 1f;
            if (u < 0.93f) return 1f - io((u - 0.48f) / 0.45f);
            return 0f;
        }

        sealed class Ctx
        {
            public HiFiIdleMaskBaker.Result r;
            public Color32[] alpha;
            public Dictionary<int, PartGroup> groupOf;
            public List<int> pts, ground;
            public int w, h;
        }

        sealed class Motion
        {
            public Dictionary<PartGroup, List<float>> byGroup = new Dictionary<PartGroup, List<float>>();
            public float groundMaxDisp, groundMaxRange, legsMaxDisp;
            public int groundSamples;
            public float P(PartGroup g, float q)
            {
                var l = byGroup[g];
                return l[Mathf.Clamp((int)(q * (l.Count - 1)), 0, l.Count - 1)];
            }
        }

        static Ctx Prepare()
        {
            var source = HiFiIdleMaskBaker.CodexPartmapApproved ? HiFiIdleMaskBaker.MaskSource.CodexPartmap : HiFiIdleMaskBaker.MaskSource.Template;
            var c = new Ctx { r = HiFiIdleMaskBaker.Bake(source) };
            var srcTex = HiFiIdleMaskBaker.LoadPng(Path.Combine(Application.dataPath, "..", HiFiIdlePaths.SourcePng));
            c.alpha = srcTex.GetPixels32();
            UnityEngine.Object.DestroyImmediate(srcTex);
            c.groupOf = c.r.Rig.parts.ToDictionary(p => p.id, p => p.Group);
            c.w = c.r.Width; c.h = c.r.Height;
            c.pts = new List<int>(); c.ground = new List<int>();
            for (int y = 0; y < c.h; y += Step)
                for (int x = 0; x < c.w; x += Step)
                    if (c.alpha[y * c.w + x].a > 128) c.pts.Add(y * c.w + x);
            for (int y = 0; y < c.h; y += GroundStep)
                for (int x = 0; x < c.w; x += GroundStep)
                {
                    int i = y * c.w + x;
                    if (c.alpha[i].a > 128 && (HiFiIdleRig.IsGroundPixel(c.r.Label[i], y) || HiFiIdleRig.IsGroundPixel(c.r.Id0[i], y))) c.ground.Add(i);
                }
            return c;
        }

        static Motion Measure(Ctx c, IdleSettings s)
        {
            var r = c.r; int w = c.w;
            var sim = new HiFiIdleSimulation(r.Rig);
            var mn = Enumerable.Repeat(new Vector2(1e9f, 1e9f), c.pts.Count).ToArray();
            var mx = Enumerable.Repeat(new Vector2(-1e9f, -1e9f), c.pts.Count).ToArray();
            var gmn = Enumerable.Repeat(new Vector2(1e9f, 1e9f), c.ground.Count).ToArray();
            var gmx = Enumerable.Repeat(new Vector2(-1e9f, -1e9f), c.ground.Count).ToArray();
            var m = new Motion { groundSamples = c.ground.Count };
            float period = 60f / s.breathBpm, t = 0f; const float dt = 1f / 60f;
            int frame = 0;
            while (t < 4f * period)
            {
                t += dt; frame++;
                sim.Step(dt, BreathCurve(t / period), s);
                if (t < period || frame % 4 != 0) continue;
                for (int k = 0; k < c.pts.Count; k++)
                {
                    var f = Field(sim, r, c.pts[k] % w, c.pts[k] / w);
                    mn[k] = Vector2.Min(mn[k], f); mx[k] = Vector2.Max(mx[k], f);
                    if (c.groupOf.TryGetValue(r.Id0[c.pts[k]], out var g) && g == PartGroup.Legs) m.legsMaxDisp = Mathf.Max(m.legsMaxDisp, f.magnitude);
                }
                for (int k = 0; k < c.ground.Count; k++)
                {
                    var f = Field(sim, r, c.ground[k] % w, c.ground[k] / w);
                    gmn[k] = Vector2.Min(gmn[k], f); gmx[k] = Vector2.Max(gmx[k], f);
                    m.groundMaxDisp = Mathf.Max(m.groundMaxDisp, f.magnitude);
                }
            }
            for (int k = 0; k < c.pts.Count; k++)
            {
                var g = c.groupOf.TryGetValue(r.Id0[c.pts[k]], out var gg) ? gg : PartGroup.None;
                if (!m.byGroup.TryGetValue(g, out var l)) m.byGroup[g] = l = new List<float>();
                l.Add((mx[k] - mn[k]).magnitude);
            }
            foreach (var l in m.byGroup.Values) l.Sort();
            for (int k = 0; k < c.ground.Count; k++) m.groundMaxRange = Mathf.Max(m.groundMaxRange, (gmx[k] - gmn[k]).magnitude);
            return m;
        }

        sealed class Strain
        {
            public int samples, warn, fail;
            public float max;
            public Dictionary<string, (int n, float max, int x, int y)> groups = new Dictionary<string, (int, float, int, int)>();
        }

        /// <summary>Same scan as HiFiIdleStrainScanTests.StrainScan_NoSharpSeams (4 px grid, last 2 of 4 breath cycles).</summary>
        static Strain StrainScan(Ctx c, IdleSettings s)
        {
            var r = c.r; int w = c.w, h = c.h, gw = w / StrainStep, gh = h / StrainStep;
            var sim = new HiFiIdleSimulation(r.Rig);
            var maxStrain = new float[gw * gh];
            float period = 60f / s.breathBpm, t = 0f; const float dt = 1f / 60f;
            var st = new Strain();
            var f = new Vector2[gw * gh];
            while (t < 4f * period)
            {
                t += dt;
                sim.Step(dt, BreathCurve(t / period), s);
                if (t < 2f * period || ((int)(t / dt)) % 8 != 0) continue;
                st.samples++;
                for (int gy = 0; gy < gh; gy++)
                    for (int gx = 0; gx < gw; gx++)
                        f[gy * gw + gx] = Field(sim, r, gx * StrainStep, gy * StrainStep);
                for (int gy = 0; gy < gh - 1; gy++)
                    for (int gx = 0; gx < gw - 1; gx++)
                    {
                        int i = gy * gw + gx;
                        if (c.alpha[gy * StrainStep * w + gx * StrainStep].a <= 8) continue;
                        float sv = Mathf.Max((f[i + 1] - f[i]).magnitude, (f[i + gw] - f[i]).magnitude) / StrainStep;
                        if (sv > maxStrain[i]) maxStrain[i] = sv;
                    }
            }
            for (int gy = 0; gy < gh; gy++)
                for (int gx = 0; gx < gw; gx++)
                {
                    float v = maxStrain[gy * gw + gx];
                    st.max = Mathf.Max(st.max, v);
                    if (v < WarnStrain) continue;
                    st.warn++; if (v >= FailStrain) st.fail++;
                    int i = gy * StrainStep * w + gx * StrainStep;
                    int a = r.Label[i], bId = r.LabelB[i];
                    string key = r.W1[i] > 12 && a != bId ? $"{Name(r, a)} / {Name(r, bId)}" : Name(r, a);
                    st.groups.TryGetValue(key, out var g);
                    if (v > g.max) g = (g.n + 1, v, gx * StrainStep, h - 1 - gy * StrainStep); else g.n++;
                    st.groups[key] = g;
                }
            return st;
        }

        static string Name(HiFiIdleMaskBaker.Result r, int id) => r.Rig.parts.FirstOrDefault(p => p.id == id)?.name ?? id.ToString();

        static IdleSettings Portrait(out string source)
        {
            var presetPath = Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_user_preset.json");
            source = File.Exists(presetPath) ? "user preset" : "defaults";
            return File.Exists(presetPath) ? JsonUtility.FromJson<IdleSettings>(File.ReadAllText(presetPath)) : IdleSettings.Default;
        }

        [Test]
        public void MeasureScreenMotion_PortraitVsField()
        {
            var c = Prepare();
            var portrait = Portrait(out var settingsSource);
            var field = ToriiFieldIdle.MakeField(portrait);
            var mp = Measure(c, portrait);
            var mf = Measure(c, field);
            var sp = StrainScan(c, portrait);
            var sf = StrainScan(c, field);

            var sb = new StringBuilder();
            sb.AppendLine("# HiFi Idle on-screen motion: Portrait idle vs Field idle (torii scene, 1080p)\n");
            sb.AppendLine($"- Mask: {c.r.SourceDescription}; portrait = {settingsSource}; field = ToriiFieldIdle.MakeField(portrait) (runtime only, no preset file written)");
            sb.AppendLine($"- 3 breath cycles at {portrait.breathBpm} bpm; grid {Step} px; micro motion excluded");
            sb.AppendLine($"- Screen px per source px: portrait view {PortraitScale:0.000}, field {FieldScale:0.000} (field = {FieldScale / PortraitScale:0.00}x portrait view)");
            sb.AppendLine("- Values = peak-to-peak movement of a pixel (box diagonal). p95/max = the tips.\n");

            sb.AppendLine("## Portrait idle (user preset)\n");
            Table(sb, mp, true);
            sb.AppendLine("\n## Field idle (MakeField)\n");
            Table(sb, mf, false);

            sb.AppendLine("\n## Field / Portrait ratio (same pixels, same time steps)\n");
            sb.AppendLine("| group | target | ratio p50 | ratio p95 | ratio max | field screen px p95 / max | checked |");
            sb.AppendLine("|---|---|---|---|---|---|---|");
            var failures = new List<string>();
            foreach (var g in mp.byGroup.Keys.OrderBy(k => k.ToString()))
            {
                float r50 = mf.P(g, .5f) / Mathf.Max(1e-4f, mp.P(g, .5f));
                float r95 = mf.P(g, .95f) / Mathf.Max(1e-4f, mp.P(g, .95f));
                float rmx = mf.P(g, 1f) / Mathf.Max(1e-4f, mp.P(g, 1f));
                var chk = Checked.FirstOrDefault(k => k.g == g);
                string target = chk.gain > 0f ? $"x{chk.gain:0.0#}" : "-";
                string verdict = "-";
                if (chk.gain > 0f)
                {
                    bool ok = Mathf.Abs(r95 / chk.gain - 1f) <= Tolerance;
                    verdict = ok ? "PASS" : "FAIL";
                    if (!ok) failures.Add($"{g}: p95 ratio {r95:0.00} not within {Tolerance:P0} of x{chk.gain}");
                }
                sb.AppendLine($"| {g} | {target} | {r50:0.00} | {r95:0.00} | {rmx:0.00} | {mf.P(g, .95f) * FieldScale:0.00} / {mf.P(g, 1f) * FieldScale:0.00} | {verdict} |");
            }

            sb.AppendLine("\n## Ground stability (Field)\n");
            sb.AppendLine($"- Ground pixels (HiFiIdleRig.IsGroundPixel: boot soles / lower boots y<={HiFiIdleRig.GroundLegsMaxY}, umbrella tip y<={HiFiIdleRig.GroundUmbrellaMaxY}; grid {GroundStep} px): {mf.groundSamples} samples");
            sb.AppendLine($"- Portrait: max displacement {mp.groundMaxDisp:0.000} src px = {mp.groundMaxDisp * FieldScale:0.000} field px; max range {mp.groundMaxRange:0.000} src px");
            sb.AppendLine($"- Field: max displacement {mf.groundMaxDisp:0.000} src px = {mf.groundMaxDisp * FieldScale:0.000} field px; max range {mf.groundMaxRange:0.000} src px = {mf.groundMaxRange * FieldScale:0.000} field px (limit {GroundLimitFieldPx} field px)");
            sb.AppendLine($"- Whole Legs group (hips included, they follow the body sway by design): portrait max |d| {mp.legsMaxDisp * FieldScale:0.00} field px, field max |d| {mf.legsMaxDisp * FieldScale:0.00} field px, peak-to-peak max {mf.P(PartGroup.Legs, 1f) * FieldScale:0.00} field px. Only the ground contacts are held still; the < {GroundLimitFieldPx} px limit is checked on those.");
            if (mf.groundMaxDisp * FieldScale >= GroundLimitFieldPx) failures.Add($"ground pixels move {mf.groundMaxDisp * FieldScale:0.000} field px");
            if (mf.groundSamples < 100) failures.Add("too few ground pixels found");

            sb.AppendLine("\n## Strain scan (same method as HiFiIdleStrainScanTests, 4 px grid, 2 breath cycles)\n");
            sb.AppendLine("Strain = largest change of displacement per source pixel between neighbouring grid points; it is a ratio, so the same value applies at any screen scale. The \"field px across 4 px cell\" column is that difference on the torii screen (strain x 4 src px x field scale): how many 1080p pixels the art tears or folds across one grid cell.\n");
            sb.AppendLine($"| settings | samples | cells >= warn {WarnStrain} | cells >= fail {FailStrain} | max strain | max field px across 4 px cell |");
            sb.AppendLine("|---|---|---|---|---|---|");
            sb.AppendLine($"| portrait | {sp.samples} | {sp.warn} | {sp.fail} | {sp.max:0.00} | {sp.max * StrainStep * FieldScale:0.00} |");
            sb.AppendLine($"| field | {sf.samples} | {sf.warn} | {sf.fail} | {sf.max:0.00} | {sf.max * StrainStep * FieldScale:0.00} |");
            sb.AppendLine("\nField, per part / seam (cells >= warn):\n");
            sb.AppendLine("| part / seam | cells >= warn | max strain (src px / src px) | field px across 4 px cell | portrait max strain (same key) | at (top-left px) |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (var kv in sf.groups.OrderByDescending(k => k.Value.max).Take(30))
            {
                string pm = sp.groups.TryGetValue(kv.Key, out var pg) ? pg.max.ToString("0.00") : "< 1";
                sb.AppendLine($"| {kv.Key} | {kv.Value.n} | {kv.Value.max:0.00} | {kv.Value.max * StrainStep * FieldScale:0.00} | {pm} | ({kv.Value.x},{kv.Value.y}) |");
            }

            sb.AppendLine("\n## Settings\n\nPortrait:\n```\n" + JsonUtility.ToJson(portrait, true) + "\n```\nField:\n```\n" + JsonUtility.ToJson(field, true) + "\n```");
            sb.AppendLine($"\nResult: {(failures.Count == 0 ? "PASS" : "FAIL: " + string.Join("; ", failures))}");
            File.WriteAllText(Path.Combine(EvidenceDir, "motion_scale_report.md"), sb.ToString());
            Debug.Log("[KAGURA][ToriiPass] " + sb.ToString().Replace("\n", " "));
            Assert.Greater(c.pts.Count, 1000);
            Assert.IsEmpty(failures, string.Join("; ", failures));
        }

        static void Table(StringBuilder sb, Motion m, bool withPortraitView)
        {
            sb.AppendLine(withPortraitView
                ? "| group | samples | source px p50 / p95 / max | portrait view screen px p95 / max | field screen px p50 / p95 / max |"
                : "| group | samples | source px p50 / p95 / max | field screen px p50 / p95 / max |");
            sb.AppendLine(withPortraitView ? "|---|---|---|---|---|" : "|---|---|---|---|");
            foreach (var g in m.byGroup.Keys.OrderBy(k => k.ToString()))
            {
                var l = m.byGroup[g];
                string src = $"{m.P(g, .5f):0.0} / {m.P(g, .95f):0.0} / {m.P(g, 1f):0.0}";
                string fld = $"{m.P(g, .5f) * FieldScale:0.00} / {m.P(g, .95f) * FieldScale:0.00} / {m.P(g, 1f) * FieldScale:0.00}";
                sb.AppendLine(withPortraitView
                    ? $"| {g} | {l.Count} | {src} | {m.P(g, .95f) * PortraitScale:0.0} / {m.P(g, 1f) * PortraitScale:0.0} | {fld} |"
                    : $"| {g} | {l.Count} | {src} | {fld} |");
            }
        }
    }
}
