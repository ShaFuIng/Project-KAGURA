using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Kagura.Experiments.HiFiIdle.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle.Tests
{
    /// <summary>
    /// Seam / stretch scan. Evaluates the CPU mirror of the deformation field on a 4 px grid over two breath
    /// cycles and reports where the field bends sharply (strain = largest change of displacement per pixel).
    /// Rigid moves have strain 0; a part dragging its neighbour's outline shows up as a hot spot at the seam.
    /// Uses the user's saved preset when present (that is what they look at in Play mode).
    /// </summary>
    public class HiFiIdleStrainScanTests
    {
        const int Step = 4;
        // Single-image deformation cannot let a part slide past a neighbour, so soft parts (fur, hair, cloth)
        // bend near firmer ones. Report anything >= 1 (local 2x stretch) for review; fail on >= 2 (tear / fold).
        public const float WarnStrain = 1.0f;
        public const float FailStrain = 2.0f;

        static string EvidenceDir
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_EVIDENCE_DIR");
                var dir = !string.IsNullOrEmpty(env) ? env
                    : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "Unity", "Experiments", "HiFiIdle"));
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        static IdleSettings Settings(out string source)
        {
            var p = Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_user_preset.json");
            if (File.Exists(p)) { source = "user preset"; return JsonUtility.FromJson<IdleSettings>(File.ReadAllText(p)); }
            source = "defaults";
            return IdleSettings.Default;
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

        [Test]
        public void StrainScan_NoSharpSeams()
        {
            var source = HiFiIdleMaskBaker.CodexPartmapApproved ? HiFiIdleMaskBaker.MaskSource.CodexPartmap : HiFiIdleMaskBaker.MaskSource.Template;
            var r = HiFiIdleMaskBaker.Bake(source);
            var srcTex = HiFiIdleMaskBaker.LoadPng(Path.Combine(Application.dataPath, "..", HiFiIdlePaths.SourcePng));
            var alpha = srcTex.GetPixels32();
            UnityEngine.Object.DestroyImmediate(srcTex);
            var s = Settings(out var settingsSource);
            var sim = new HiFiIdleSimulation(r.Rig);
            int w = r.Width, h = r.Height, gw = w / Step, gh = h / Step;
            var maxStrain = new float[gw * gh];
            var why = new string[gw * gh];
            float period = 60f / s.breathBpm;
            float t = 0f; const float dt = 1f / 60f;
            int samples = 0;
            while (t < 4f * period)
            {
                t += dt;
                float b = BreathCurve(t / period);
                sim.Step(dt, b, s);
                if (t < 2f * period || ((int)(t / dt)) % 8 != 0) continue; // sample ~7.5 Hz over the last two cycles
                samples++;
                var f = new Vector2[gw * gh];
                for (int gy = 0; gy < gh; gy++)
                for (int gx = 0; gx < gw; gx++)
                    f[gy * gw + gx] = Field(sim, r, gx * Step, gy * Step);
                for (int gy = 0; gy < gh - 1; gy++)
                for (int gx = 0; gx < gw - 1; gx++)
                {
                    int i = gy * gw + gx;
                    if (alpha[gy * Step * w + gx * Step].a <= 8) continue;
                    float sx = (f[i + 1] - f[i]).magnitude / Step;
                    float sy = (f[i + gw] - f[i]).magnitude / Step;
                    float sv = Mathf.Max(sx, sy);
                    if (sv > maxStrain[i])
                    {
                        maxStrain[i] = sv;
                        int j = sx >= sy ? i + 1 : i + gw;
                        why[i] = $"{Cell(r, gx * Step, gy * Step)} d={f[i]} | {Cell(r, (j % gw) * Step, (j / gw) * Step)} d={f[j]}";
                    }
                }
            }

            // Group hot cells by part pair.
            var groups = new Dictionary<string, (int n, float max, int x, int y)>();
            int warn = 0, fail = 0;
            for (int gy = 0; gy < gh; gy++)
            for (int gx = 0; gx < gw; gx++)
            {
                float v = maxStrain[gy * gw + gx];
                if (v < WarnStrain) continue;
                warn++; if (v >= FailStrain) fail++;
                int i = gy * Step * w + gx * Step;
                int a = r.Label[i], bId = r.LabelB[i];
                string key = r.W1[i] > 12 && a != bId ? $"{Name(r, a)} / {Name(r, bId)}" : Name(r, a);
                groups.TryGetValue(key, out var g);
                if (v > g.max) g = (g.n + 1, v, gx * Step, h - 1 - gy * Step); else g.n++;
                groups[key] = g;
            }

            var sb = new StringBuilder();
            sb.AppendLine("# EXP-HIFI-IDLE strain scan (EditMode, generated)\n");
            sb.AppendLine($"- Mask: {r.SourceDescription}; settings: {settingsSource}; {samples} samples over 2 breath cycles; grid {Step} px");
            sb.AppendLine($"- Strain = largest change of displacement per pixel between neighbouring grid points. Warn >= {WarnStrain}, fail >= {FailStrain}.");
            sb.AppendLine($"- Cells >= warn: {warn}; >= fail: {fail}\n");
            sb.AppendLine("| part / seam | cells >= warn | max strain | at (top-left px) |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var kv in groups.OrderByDescending(k => k.Value.max).Take(25))
                sb.AppendLine($"| {kv.Key} | {kv.Value.n} | {kv.Value.max:0.00} | ({kv.Value.x},{kv.Value.y}) |");
            sb.AppendLine("\n## Top cells (debug)\n");
            foreach (int c in Enumerable.Range(0, maxStrain.Length).OrderByDescending(c => maxStrain[c]).Take(8))
                sb.AppendLine($"- {maxStrain[c]:0.00}: {why[c]}");
            File.WriteAllText(Path.Combine(EvidenceDir, "hifi_idle_strain_scan.md"), sb.ToString());

            // Heat image (grid resolution scaled back up).
            var tex = new Texture2D(gw, gh, TextureFormat.RGBA32, false);
            var px = new Color32[gw * gh];
            for (int i = 0; i < px.Length; i++)
            {
                float v = Mathf.Clamp01(maxStrain[i] / FailStrain);
                px[i] = alpha[(i / gw) * Step * w + (i % gw) * Step].a <= 8 ? new Color32(20, 20, 28, 255)
                    : (Color32)Color.Lerp(new Color(0.15f, 0.15f, 0.2f), v < WarnStrain / FailStrain ? new Color(0.2f, 0.5f, 1f) : new Color(1f, 0.15f, 0.1f), v);
            }
            tex.SetPixels32(px); tex.Apply();
            File.WriteAllBytes(Path.Combine(EvidenceDir, "hifi_idle_strain_heat.png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            Debug.Log("[KAGURA][HiFiIdle] strain scan: " + sb.ToString().Replace("\n", " "));
            Assert.AreEqual(0, fail, "sharp seams found; see hifi_idle_strain_scan.md");
        }

        static string Cell(HiFiIdleMaskBaker.Result r, int x, int y)
        {
            int i = y * r.Width + x;
            return $"({x},{r.Height - 1 - y}) own {r.Label[i]} ids {r.Id0[i]}/{r.LabelB[i]}/{r.LabelC[i]} w {r.W1[i]}/{r.W2[i]} gd {r.StaticDistance[i]}";
        }

        static string Name(HiFiIdleMaskBaker.Result r, int id) => r.Rig.parts.FirstOrDefault(p => p.id == id)?.name ?? id.ToString();

        /// <summary>Same shape as the DOTween breath sequence: inhale 40 % (InOutSine), hold 8 %, exhale 45 %, rest 7 %.</summary>
        static float BreathCurve(float cycles)
        {
            float u = cycles - Mathf.Floor(cycles);
            float io(float x) => -(Mathf.Cos(Mathf.PI * x) - 1f) / 2f;
            if (u < 0.40f) return io(u / 0.40f);
            if (u < 0.48f) return 1f;
            if (u < 0.93f) return 1f - io((u - 0.48f) / 0.45f);
            return 0f;
        }
    }
}
