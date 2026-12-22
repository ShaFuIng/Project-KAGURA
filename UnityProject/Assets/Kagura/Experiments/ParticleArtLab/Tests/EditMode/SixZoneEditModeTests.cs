using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Kagura.Experiments.ParticleArtLab.EditorTools;
using Kagura.Experiments.ToriiPass.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// Six-zone integration (2026-12-17, Codex UNITY_HANDOFF_20261217): approved static packages A / B / F (SHA-256, imported
    /// copies, steps vs mask_steps), the art the existing C / D / E scenes use against their approved packages, the ENV-02 v003
    /// archive, and the approved rain R03 / R04 preset values. No rendering. Report: editmode_six_zone.md (KAGURA_PAL_EVIDENCE).
    /// </summary>
    public class SixZoneEditModeTests
    {
        static readonly StringBuilder Md = new StringBuilder();
        static string EvidenceDir
        {
            get
            {
                var env = System.Environment.GetEnvironmentVariable("KAGURA_PAL_EVIDENCE");
                var dir = !string.IsNullOrEmpty(env) ? env : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "ClaudeCode", "T06", "ParticleArtLab", "six_zone_integration_v001"));
                Directory.CreateDirectory(dir);
                return dir;
            }
        }
        static void Line(string s) { Md.AppendLine(s); Debug.Log("[KAGURA][SixZone] " + s); File.WriteAllText(Path.Combine(EvidenceDir, "editmode_six_zone.md"), "# Six-zone integration · EditMode checks\n\n" + Md); }

        static string Sha(string p) => ToriiPassSceneBuilder.Sha256(p);

        [TestCase("A"), TestCase("B"), TestCase("F")]
        public void Static_Zone_Approved_Package_And_Import(string id)
        {
            var z = ZoneLabBuilder.StaticZones.First(s => s.id == id);
            var files = ZoneLabBuilder.VerifyStaticZone(z); // throws on any mismatch
            int copied = 0, same = 0;
            foreach (var f in files.Where(f => f != "review.png"))
            {
                var b = z.artDir + "/" + f;
                if (!File.Exists(b)) continue;
                copied++;
                if (Sha(b) == Sha(Path.Combine(z.approvedDir, f))) same++;
            }
            Line($"- zone {id}: manifest approved, {files.Length} files SHA-256 OK; imported copies in {z.artDir}: {same} of {copied} identical");
            Assert.AreEqual(files.Length - 1, copied, $"zone {id}: imported copy incomplete (run the static zone builder)");
            Assert.AreEqual(copied, same, $"zone {id}: an imported copy differs from the approved file");
            Assert.AreEqual(Sha(Path.Combine(z.approvedDir, "manifest.json")), Sha(z.artDir + "/manifest.json"), $"zone {id}: imported manifest.json differs");
            foreach (var f in new[] { z.back, z.front, "view.png" })
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(z.artDir + "/" + f);
                Assert.IsNotNull(ti, f);
                Assert.AreEqual(FilterMode.Point, ti.filterMode); Assert.IsFalse(ti.mipmapEnabled);
                Assert.AreEqual(TextureImporterCompression.Uncompressed, ti.textureCompression);
                Assert.AreEqual(ParticleArtLabPaths.ArtPerUnit, ti.spritePixelsPerUnit, 1e-3f);
            }
        }

        /// <summary>steps.csv treads and mask_steps must be the same pixel set (both directions).</summary>
        [TestCase("A"), TestCase("B"), TestCase("F")]
        public void Static_Zone_Steps_Are_Treads(string id)
        {
            var z = ZoneLabBuilder.StaticZones.First(s => s.id == id);
            var tex = new Texture2D(2, 2); tex.LoadImage(File.ReadAllBytes(Path.Combine(z.approvedDir, "mask_steps.png")));
            var px = tex.GetPixels32(); int W = tex.width, H = tex.height;
            bool On(int x, int y) => x >= 0 && x < W && y >= 0 && y < H && px[(H - 1 - y) * W + x].a == 255;
            var rows = File.ReadAllLines(Path.Combine(z.approvedDir, "steps.csv")).Skip(1).Where(l => l.Trim().Length > 0)
                .Select(l => l.Split(',').Select(v => int.Parse(v.Trim(), CultureInfo.InvariantCulture)).ToArray()).ToList();
            var tread = new HashSet<(int, int)>();
            foreach (var r in rows) for (int x = r[1]; x <= r[2]; x++) tread.Add((x, r[0]));
            var mask = new HashSet<(int, int)>();
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (On(x, y)) mask.Add((x, y));
            int missing = tread.Count(p => !mask.Contains(p)), extra = mask.Count(p => !tread.Contains(p));
            Line($"- zone {id}: steps.csv {rows.Count} treads (y {rows.Min(r => r[0])}..{rows.Max(r => r[0])}), {tread.Count} tread px; mask_steps {mask.Count} px; tread px missing from the mask {missing}, mask px that are not treads {extra} (sets must be equal)");
            Assert.Greater(rows.Count, 0);
            Assert.AreEqual(0, missing, $"zone {id}: tread pixels outside mask_steps");
            Assert.AreEqual(0, extra, $"zone {id}: mask_steps has pixels that are not steps.csv treads (risers / faces would be read as landing lines)");
            Object.DestroyImmediate(tex);
        }

        [Test]
        public void Existing_C_D_E_Art_Matches_Approved()
        {
            void Same(string label, string unityDir, string approvedDir, IEnumerable<string> names)
            {
                foreach (var n in names)
                {
                    string a = Path.Combine(unityDir, n), b = Path.Combine(approvedDir, n);
                    Assert.IsTrue(File.Exists(a), a); Assert.IsTrue(File.Exists(b), b);
                    Assert.AreEqual(Sha(b), Sha(a), $"{label}: {n} differs from the approved file");
                }
                Line($"- {label}: {string.Join(", ", names)} identical to {approvedDir}");
            }
            Same("zone C", ParticleArtLabPaths.ZoneCArtDir, ParticleArtLabPaths.ZoneCApprovedDir,
                new[] { ParticleArtLabPaths.ZoneCBack, ParticleArtLabPaths.ZoneCFront, ParticleArtLabPaths.ZoneCView }.Concat(ParticleArtLabPaths.ZoneCMasks.Select(m => $"mask_{m}.png")));
            Same("zone D", ParticleArtLabPaths.ZoneDArtDir, ParticleArtLabPaths.ZoneDApprovedDir,
                new[] { ParticleArtLabPaths.ZoneDBack, ParticleArtLabPaths.ZoneDFront, ParticleArtLabPaths.ZoneDView }.Concat(ParticleArtLabPaths.ZoneDMasks.Select(m => $"mask_{m}.png")));
            Same("zone E (ToriiPass Art_v005)", "Assets/Kagura/Experiments/ToriiPass/Art_v005", "../ArtSource/Approved/Environment/shrine_estate_v005",
                new[] { "gate_back.png", "gate_front.png", "gate_view.png" });
        }

        [Test]
        public void Env02_V003_Archive_Matches_Unity_Import()
        {
            const string ap = "../ArtSource/Approved/VFX/env02_leaves_v003";
            Assert.IsTrue(File.Exists(ap + "/HANDOFF.md"), "ENV-02 v003 approved archive missing");
            string sheet = Sha(ap + "/px64/env02_64_v003_sheet.png");
            Assert.AreEqual(Sha(ParticleArtLabPaths.LeafV003CandidateDir + "/env02_64_v003_sheet.png"), sheet, "archive differs from the v003 source");
            Assert.AreEqual(sheet, Sha(ParticleArtLabPaths.LeafV003SheetAsset), "Unity v003 import differs from the approved archive");
            Assert.AreEqual(Sha(ParticleArtLabPaths.LeafV003CandidateDir + "/env02_64_v003.json"), Sha(ap + "/px64/env02_64_v003.json"));
            var ti = (TextureImporter)AssetImporter.GetAtPath(ParticleArtLabPaths.LeafV003SheetAsset);
            Assert.AreEqual(FilterMode.Point, ti.filterMode); Assert.IsFalse(ti.mipmapEnabled); Assert.AreEqual(TextureImporterCompression.Uncompressed, ti.textureCompression);
            var sprites = AssetDatabase.LoadAllAssetsAtPath(ParticleArtLabPaths.LeafV003SheetAsset).OfType<Sprite>().OrderBy(s => s.name).ToArray();
            Assert.AreEqual(8, sprites.Length);
            foreach (var s in sprites) Assert.AreEqual(new Vector2(32, 32), s.pivot, s.name);
            var d = new LeafLabSettings();
            Assert.AreEqual(40f, d.driftKnee); Assert.AreEqual(75f, d.maxDrift); Assert.AreEqual(30f, d.gustPush); Assert.AreEqual(0.5f, d.gustPushFrom);
            Assert.AreEqual(0.25f, d.gustAccel); Assert.AreEqual(0.8f, d.gustRelease); Assert.AreEqual(34f, d.idleDrift); Assert.IsFalse(d.faceFade);
            Line($"- ENV-02 v003: approved archive sheet = source = Unity import ({sheet.Substring(0, 12)}…); 8 sprites, pivot (32,32), Point, no mip, uncompressed; v006 defaults driftKnee 40 / maxDrift 75 / gustPush 30 / from 0.50 / accel 0.25 / release 0.80 / idleDrift 34 / faceFade off");
        }

        /// <summary>The leaf field as each scene really loads it (scene YAML + field defaults for keys the scene predates):
        /// v006 motion in all four leaf scenes; atlas v003 in the rain scenes (R04 main entry, R01 fallback) and v001 in the
        /// historical baselines D_v001 / LeafTest; all eight shapes are sub-assets of that atlas (texture GUID), in frame order.</summary>
        [TestCase(ParticleArtLabPaths.RainR04ScenePath, 2, true)]
        [TestCase(ParticleArtLabPaths.RainR05ScenePath, 2, true)]
        [TestCase(ParticleArtLabPaths.RainR07ScenePath, 2, true)]
        [TestCase(ParticleArtLabPaths.RainR01ScenePath, 2, true)]
        [TestCase(ParticleArtLabPaths.ZoneDScenePath, 0, true)]
        [TestCase(ParticleArtLabPaths.LeafScenePath, 0, false)]
        public void Leaf_Scene_Atlas_And_V006_As_Loaded(string scenePath, int atlas, bool zoneD)
        {
            string[] sheets = { ParticleArtLabPaths.LeafSheetAsset, ParticleArtLabPaths.LeafV002SheetAsset, ParticleArtLabPaths.LeafV003SheetAsset };
            var prev = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path;
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
            try
            {
                var fields = Object.FindObjectsByType<LeafField>(FindObjectsSortMode.None);
                Assert.AreEqual(1, fields.Length, scenePath + ": one leaf field expected");
                var f = fields[0]; var s = f.settings;
                Assert.AreEqual(40f, s.driftKnee); Assert.AreEqual(75f, s.maxDrift); Assert.AreEqual(30f, s.gustPush); Assert.AreEqual(0.5f, s.gustPushFrom);
                Assert.AreEqual(0.25f, s.gustAccel); Assert.AreEqual(0.8f, s.gustRelease); Assert.AreEqual(34f, s.idleDrift); Assert.IsFalse(s.faceFade);
                Assert.AreEqual(LeafLabSettings.DefaultRate, s.rate); CollectionAssert.AreEqual(new[] { 20f, 70f, 10f }, s.layerShare); CollectionAssert.AreEqual(new[] { 24f, 32f, 48f }, s.layerPx);
                if (zoneD) { Assert.IsFalse(s.enableGinkgo, "04 off in zone D"); Assert.IsFalse(s.enableThreeLobed, "07 off in zone D"); }
                string guid = AssetDatabase.AssetPathToGUID(sheets[atlas]);
                var set = AssetDatabase.LoadAllAssetsAtPath(sheets[atlas]).OfType<Sprite>().OrderBy(x => x.name).ToArray();
                Assert.AreEqual(8, set.Length); Assert.AreEqual(8, f.shapes.Length);
                for (int k = 0; k < 8; k++)
                {
                    Assert.IsTrue(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(f.shapes[k], out string g, out long _), $"shape {k + 1} is not an asset");
                    Assert.AreEqual(guid, g, $"{scenePath}: shape {k + 1} is not from {sheets[atlas]}");
                    Assert.AreSame(set[k], f.shapes[k], $"{scenePath}: shape {k + 1} is not frame {k + 1:00}");
                }
                Line($"- {Path.GetFileName(scenePath)} (as loaded): atlas {Path.GetFileName(sheets[atlas])} (GUID {guid}) frames 01-08 in order; v006 driftKnee {s.driftKnee} / maxDrift {s.maxDrift} / gustPush {s.gustPush} / from {s.gustPushFrom} / accel {s.gustAccel} / release {s.gustRelease} / idleDrift {s.idleDrift} / faceFade {s.faceFade}; rate {s.rate}, 20/70/10, 24/32/48{(zoneD ? ", 04/07 off" : "")}");
            }
            finally { if (!string.IsNullOrEmpty(prev)) UnityEditor.SceneManagement.EditorSceneManager.OpenScene(prev, UnityEditor.SceneManagement.OpenSceneMode.Single); }
        }

        /// <summary>Approved R04 splash constants as used by RainFieldR04 (named constants replaced the literals, same values).</summary>
        [Test]
        public void R04_Splash_Constants()
        {
            Assert.AreEqual(0.26f, RainFieldR04.SplashLifeR04, 1e-6f); Assert.AreEqual(1.15f, RainFieldR04.WalkAlphaMul, 1e-6f);
            int mw = 0, mh = 0;
            for (int f = RainFieldR04.R03BFirstFrame; f < RainFieldR04.R03BFirstFrame + 4; f++) { var sz = RainFieldR04.SplashArtSize(f); mw = Mathf.Max(mw, sz.x); mh = Mathf.Max(mh, sz.y); }
            Assert.AreEqual(14, mw, "R03-B splash max width"); Assert.AreEqual(8, mh, "R03-B splash max height");
            Assert.AreEqual(0.16f, new RainLabSettings().splashLife, 1e-6f, "R01 splashLife (unused by R04) unchanged");
            // the frames the R04 field really draws (variant 2 = R03-B): art indices 7, 8, 9, 10 for stages 0-3 (written out, not derived)
            int[] want = { 7, 8, 9, 10 };
            for (int st = 0; st < 4; st++) Assert.AreEqual(want[st], RainFieldR04.SplashFrame(2, st), $"R03-B stage {st} frame");
            Assert.AreEqual(0, RainFieldR04.SplashFrame(0, 0)); Assert.AreEqual(3, RainFieldR04.SplashFrame(1, 0));
            Line($"- R04 splash: R03-B frames {RainFieldR04.R03BFirstFrame + 1}-{RainFieldR04.R03BFirstFrame + 4}, max {mw}x{mh} px, life {RainFieldR04.SplashLifeR04} s, walkway alpha x{RainFieldR04.WalkAlphaMul}; R01 splashLife 0.16 kept for R01 only");
        }

        /// <summary>R05 candidate: only the R05 scene simulates it (serialized r05Water), the basin bounds are exactly the approved
        /// mask_basin rows 581-589, and the drip code is Codex's runoff.cs.txt.</summary>
        [Test]
        public void R05_Candidate_Scenes_And_Basin_Bounds()
        {
            Assert.IsTrue(File.Exists(ParticleArtLabPaths.RainR05ScenePath), "R05 scene missing");
            StringAssert.Contains("r05Water: 1", File.ReadAllText(ParticleArtLabPaths.RainR05ScenePath), "R05 scene must run the candidate");
            StringAssert.Contains("r05Water: 0", File.ReadAllText(ParticleArtLabPaths.RainR04ScenePath), "R04 scene must keep R05 off");
            StringAssert.DoesNotContain("r05Water", File.ReadAllText(ParticleArtLabPaths.RainR01ScenePath), "R01 uses the old RainField");
            var t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes(Path.Combine(ParticleArtLabPaths.ZoneDApprovedDir, "mask_basin.png")));
            var px = t.GetPixels32(); int w = t.width, h = t.height; Object.DestroyImmediate(t);
            var b = RainFieldR04.BasinWetBounds;
            Assert.AreEqual(9, b.GetLength(0)); Assert.AreEqual(6, b.GetLength(1));
            for (int j = 0; j < 9; j++)
            {
                int y = 581 + j; var runs = new List<int>();
                for (int x = 0; x < w; x++)
                {
                    bool on = px[(h - 1 - y) * w + x].a == 255, prev = x > 0 && px[(h - 1 - y) * w + x - 1].a == 255;
                    if (on && !prev) runs.Add(x); if (!on && prev) runs.Add(x - 1);
                }
                if (px[(h - 1 - y) * w + w - 1].a == 255) runs.Add(w - 1);
                CollectionAssert.AreEqual(runs, new[] { b[j, 0], b[j, 1], b[j, 2], b[j, 3], b[j, 4], b[j, 5] }, $"basin row {y}");
            }
            string field = File.ReadAllText(ParticleArtLabPaths.Root + "/Runtime/RainFieldR04.cs").Replace("\r\n", "\n");
            string codex = File.ReadAllText("../Evidence/Codex/T06/zone_D_rain_r05/runoff.cs.txt").Replace("\r\n", "\n");
            int cut = codex.IndexOf("static readonly int[,] wetBounds=");
            Assert.Greater(cut, 0);
            StringAssert.Contains(codex.Substring(0, cut), field, "drip code before the basin table must be Codex's runoff.cs.txt verbatim");
            StringAssert.Contains(codex.Substring(codex.IndexOf("void WaterPixel")), field, "drip drawing code must be Codex's runoff.cs.txt verbatim");
            Line($"- R05 candidate: only ParticleArtLab_D_Rain_R05 runs it (R04 r05Water 0, R01 none); basin bounds = mask_basin rows 581-589 run by run; runoff code verbatim from Codex");
        }

        /// <summary>R07 (approved 2026-12-18): only the R07 scene runs it, together with R05 (R07 needs the drips / ripples);
        /// R04 keeps both off, the historical R05 scene keeps R07 off. Per-rate values written out from Codex's
        /// zone_D_rain_r07 capture.ps1 / README (not derived from the field).</summary>
        [Test]
        public void R07_Scenes_And_Rate_Values()
        {
            Assert.IsTrue(File.Exists(ParticleArtLabPaths.RainR07ScenePath), "R07 scene missing");
            string r07 = File.ReadAllText(ParticleArtLabPaths.RainR07ScenePath), r05 = File.ReadAllText(ParticleArtLabPaths.RainR05ScenePath), r04 = File.ReadAllText(ParticleArtLabPaths.RainR04ScenePath);
            StringAssert.Contains("r05Water: 1", r07, "R07 scene must run the drips / ripples"); StringAssert.Contains("r07: 1", r07, "R07 scene must run R07");
            StringAssert.IsMatch(@"\n  rate: 1\r?\n", r07, "R07 scene default = medium");
            StringAssert.Contains("r05Water: 1", r05); StringAssert.DoesNotContain("r07: 1", r05, "historical R05 scene must keep R07 off");
            StringAssert.Contains("r05Water: 0", r04); StringAssert.DoesNotContain("r07: 1", r04, "R04 scene must keep R07 off");
            var go = new GameObject("r07_default");
            try { var f = go.AddComponent<RainFieldR04>(); Assert.IsFalse(f.r07, "r07 must default off"); Assert.IsFalse(f.r05Water, "r05Water must default off"); }
            finally { Object.DestroyImmediate(go); }
            CollectionAssert.AreEqual(new[] { 0.55f, 0.75f, 0.90f }, RainFieldR04.R07StreakKeep);
            CollectionAssert.AreEqual(new[] { 0f, 0.05f, 0.12f }, RainFieldR04.R07NearWide);
            CollectionAssert.AreEqual(new[] { 12, 18, 25 }, RainFieldR04.R07NearMin); CollectionAssert.AreEqual(new[] { 17, 24, 32 }, RainFieldR04.R07NearMax);
            CollectionAssert.AreEqual(new[] { 8, 12, 16 }, RainFieldR04.R07WalkMin); CollectionAssert.AreEqual(new[] { 11, 15, 20 }, RainFieldR04.R07WalkMax);
            CollectionAssert.AreEqual(new[] { 0.72f, 0.86f, 1f }, RainFieldR04.R07SplashSize); CollectionAssert.AreEqual(new[] { 0.84f, 0.93f, 1f }, RainFieldR04.R07SplashAlpha);
            CollectionAssert.AreEqual(new[] { 0.40f, 0.55f, 0.70f }, RainFieldR04.RateIntensity, "sim rates unchanged");
            // max splash art px per rate at full depth scale: R03-B frame sizes x multiplier, rounded (Codex README 10x6 / 12x7 / 14x8)
            int[,] want = { { 10, 6 }, { 12, 7 }, { 14, 8 } };
            for (int k = 0; k < 3; k++)
            {
                int mw = 0, mh = 0;
                for (int f = RainFieldR04.R03BFirstFrame; f < RainFieldR04.R03BFirstFrame + 4; f++) { var sz = RainFieldR04.SplashArtSize(f); mw = Mathf.Max(mw, Mathf.RoundToInt(sz.x * RainFieldR04.R07SplashSize[k])); mh = Mathf.Max(mh, Mathf.RoundToInt(sz.y * RainFieldR04.R07SplashSize[k])); }
                Assert.AreEqual(want[k, 0], mw, $"rate {k} max splash width"); Assert.AreEqual(want[k, 1], mh, $"rate {k} max splash height");
            }
            // the pairing draw is Codex's Unit06 hash (two known ids, values computed independently of the field)
            Assert.AreEqual(Unit06Ref(1u), RainFieldR04.R07Unit(1u)); Assert.AreEqual(Unit06Ref(123456u), RainFieldR04.R07Unit(123456u));
            Line("- R07: only ParticleArtLab_D_Rain_R07 runs it (r05Water 1, r07 1, medium); R05 scene r07 off, R04 both off; keep 55/75/90%, near 12-17/18-24/25-32, walk 8-11/12-15/16-20, wide <0/0.05/0.12, splash x0.72/0.86/1 (max 10x6/12x7/14x8), alpha x0.84/0.93/1");
        }

        static float Unit06Ref(uint x)
        {
            unchecked { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; }
            return (x >> 8) * (1f / 16777216f);
        }

        [Test]
        public void Rain_R03_R04_Preset_Values()
        {
            var go = new GameObject("rain_preset_check");
            try
            {
                var r = go.AddComponent<RainFieldR04>();
                var want = new[] { 0.40f, 0.55f, 0.70f };
                for (int k = 0; k < 3; k++)
                {
                    r.ApplyRate(k);
                    Assert.AreEqual(want[k], r.settings.intensity, 1e-6f); Assert.AreEqual(k, r.streakProfile);
                    Assert.AreEqual(0.5f, r.settings.splash, 1e-6f, "R03-B splash probability");
                }
                var c = RainFieldR04.SplashColorR02A();
                Assert.AreEqual(0.760f, c.r, 0.002f); Assert.AreEqual(0.846f, c.g, 0.002f); Assert.AreEqual(0.932f, c.b, 0.002f);
                r.ApplyRate(-1); Assert.AreEqual(0f, r.settings.intensity);
                Line($"- rain R03 rates 40 / 55 / 70 %, streak profiles 0 / 1 / 2, splash probability 0.5, splash colour sRGB ({c.r:0.000}, {c.g:0.000}, {c.b:0.000}) = Codex R04 report; none = 0");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
