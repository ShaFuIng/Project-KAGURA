using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Kagura.Experiments.ParticleArtLab.EditorTools;
using Kagura.Experiments.ToriiPass;
using Kagura.Experiments.ToriiPass.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// ENV-02 v003 night-readability CANDIDATE (comparison import only, not approved, never a scene default) and the zone D
    /// forest approach scene built from the approved zone_D_v001 hand-off.
    /// </summary>
    public class LeafV003ZoneDEditModeTests
    {
        static string EvidenceDir
        {
            get
            {
                var env = System.Environment.GetEnvironmentVariable("KAGURA_PAL_EVIDENCE");
                var dir = !string.IsNullOrEmpty(env) ? env
                    : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "ClaudeCode", "T05", "ParticleArtLab"));
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        static Sprite[] Sprites(string asset) => AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Sprite>().OrderBy(s => s.name).ToArray();

        // active px (alpha == 255) and bounding boxes measured independently on the approved PNGs (Python / Pillow)
        static readonly Dictionary<string, (int count, RectInt box)> ExpectedMasks = new Dictionary<string, (int, RectInt)>
        {
            { "canopy", (12509, new RectInt(159, 0, 1492 - 159 + 1, 293 + 1)) },
            { "drip", (10, new RectInt(1046, 395, 1493 - 1046 + 1, 404 - 395 + 1)) },
            { "eave", (1422, new RectInt(1025, 346, 1498 - 1025 + 1, 411 - 346 + 1)) },
            { "ground", (1632, new RectInt(0, 747, 1632, 1)) },
            { "shelter", (105727, new RectInt(1060, 349, 1474 - 1060 + 1, 664 - 349 + 1)) },
            { "wet", (55208, new RectInt(0, 714, 1632, 775 - 714 + 1)) },
            { "basin", (961, new RectInt(1208, 581, 1350 - 1208 + 1, 589 - 581 + 1)) },
        };

        // ------------------------------------------------------------------ v003 candidate
        [Test]
        public void V003_Source_Approved_Archive_And_Import_Settings()
        {
            var frames = ZoneLabBuilder.VerifySheet(ZoneLabBuilder.LeavesV003Candidate);
            Assert.AreEqual(8, frames.Count);
            string manifest = File.ReadAllText(Path.Combine(ParticleArtLabPaths.LeafV003CandidateDir, ParticleArtLabPaths.LeafV003ManifestName));
            StringAssert.IsMatch("\"approved\"\\s*:\\s*false", manifest, "the Codex source json keeps its original approved:false text (approval is in HANDOFF.md)");
            // 2026-12-17: the user approved v003 and it was archived to Approved (byte copy, approval recorded in HANDOFF.md).
            // The archive must exist, say so in its title, and list every one of its files with the SHA-256 that is on disk,
            // each equal to the Codex source file of the same name.
            const string approvedDir = "../ArtSource/Approved/VFX/env02_leaves_v003";
            string handoff = Path.Combine(approvedDir, "HANDOFF.md");
            Assert.IsTrue(File.Exists(handoff), "Approved v003 archive / HANDOFF.md missing");
            var lines = File.ReadAllLines(handoff);
            StringAssert.IsMatch("^# .*v003.*已核准", lines[0], "HANDOFF.md title does not record the approval");
            StringAssert.Contains("2026-12-17", File.ReadAllText(handoff), "HANDOFF.md has no approval date");
            var rows = lines.Select(l => System.Text.RegularExpressions.Regex.Match(l, "^\\|\\s*([^|]+?)\\s*\\|\\s*([0-9a-f]{64})\\s*\\|")).Where(m => m.Success)
                            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
            var onDisk = Directory.GetFiles(approvedDir, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) != "HANDOFF.md")
                            .Select(f => f.Substring(approvedDir.Length + 1).Replace('\\', '/')).OrderBy(f => f).ToArray();
            CollectionAssert.AreEquivalent(onDisk, rows.Keys, "HANDOFF.md hash table does not list exactly the archived files");
            foreach (var kv in rows)
            {
                string got = ToriiPassSceneBuilder.Sha256(Path.Combine(approvedDir, kv.Key));
                Assert.AreEqual(kv.Value, got, $"Approved v003 {kv.Key}: SHA-256 differs from HANDOFF.md");
                string src = Path.Combine(ParticleArtLabPaths.LeafV003CandidateDir, "..", kv.Key);
                if (!File.Exists(src)) src = Path.Combine(ParticleArtLabPaths.LeafV003CandidateDir, Path.GetFileName(kv.Key));
                Assert.IsTrue(File.Exists(src), "no Codex source for " + kv.Key);
                Assert.AreEqual(ToriiPassSceneBuilder.Sha256(src), got, $"Approved v003 {kv.Key} differs from the Codex source");
            }
            Assert.AreEqual(ToriiPassSceneBuilder.Sha256(Path.Combine(ParticleArtLabPaths.LeafV003CandidateDir, ParticleArtLabPaths.LeafV003SheetFile)),
                            ToriiPassSceneBuilder.Sha256(ParticleArtLabPaths.LeafV003SheetAsset), "imported candidate atlas differs from the Codex file");
            Assert.AreEqual("661f4f2307136a31c4808de5b6ea897fe9c35c1365504310acf01a44b1ba362a", ToriiPassSceneBuilder.Sha256(ParticleArtLabPaths.LeafV003SheetAsset), "v003 sheet is not the one handed over 2026-12-17");
            var ti = (TextureImporter)AssetImporter.GetAtPath(ParticleArtLabPaths.LeafV003SheetAsset);
            Assert.AreEqual(SpriteImportMode.Multiple, ti.spriteImportMode);
            Assert.AreEqual(FilterMode.Point, ti.filterMode);
            Assert.IsFalse(ti.mipmapEnabled);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, ti.textureCompression);
            Assert.IsTrue(ti.alphaIsTransparency);
            Assert.AreEqual(100f, ti.spritePixelsPerUnit);
            var s3 = Sprites(ParticleArtLabPaths.LeafV003SheetAsset);
            Assert.AreEqual(8, s3.Length);
            for (int k = 0; k < 8; k++) { Assert.AreEqual($"env02_64_v003_f{k + 1:000}", s3[k].name); Assert.AreEqual(new Vector2(32, 32), s3[k].pivot); }
        }

        [Test]
        public void V003_Unchanged_Shapes_Identical_To_V002_And_Colour_Statistics()
        {
            var s1 = Sprites(ParticleArtLabPaths.LeafSheetAsset); var s2 = Sprites(ParticleArtLabPaths.LeafV002SheetAsset); var s3 = Sprites(ParticleArtLabPaths.LeafV003SheetAsset);
            var petals = Sprites(ParticleArtLabPaths.SheetAsset);
            Assert.AreEqual(8, s1.Length); Assert.AreEqual(8, s2.Length, "v002 candidate not imported"); Assert.AreEqual(8, s3.Length); Assert.AreEqual(8, petals.Length);
            var p1 = s1[0].texture.GetPixels32(); var p2 = s2[0].texture.GetPixels32(); var p3 = s3[0].texture.GetPixels32();
            int W = s1[0].texture.width;
            Color Mean(Sprite sp)
            {
                var px = sp.texture.GetPixels32(); var r = sp.rect; double rr = 0, gg = 0, bb = 0; int n = 0;
                for (int y = 0; y < (int)r.height; y++) for (int x = 0; x < (int)r.width; x++)
                {
                    var c = px[((int)r.y + y) * sp.texture.width + (int)r.x + x];
                    if (c.a == 0) continue; rr += c.r; gg += c.g; bb += c.b; n++;
                }
                return new Color((float)(rr / n / 255), (float)(gg / n / 255), (float)(bb / n / 255));
            }
            Color petal = Color.black; for (int k = 0; k < 8; k++) petal += Mean(petals[k]) / 8f;
            Color.RGBToHSV(petal, out float ph, out _, out _);
            var sb = new StringBuilder("# ENV-02 v001 / v002 / v003 per-shape colour statistics (opaque px, sRGB bytes)\n\n");
            sb.AppendLine($"Sakura petals ENV-01 (8 shapes averaged): mean RGB {petal.r * 255:0},{petal.g * 255:0},{petal.b * 255:0}, hue {ph * 360:0}°\n");
            sb.AppendLine("| shape | v003 px changed vs v002 | alpha changed vs v002 | v001 mean RGB · hue | v002 mean RGB · hue | v003 mean RGB · hue | v003 luma / v002 | v003 hue apart from petals |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|");
            string D(Color c) { Color.RGBToHSV(c, out float h, out _, out _); return $"{c.r * 255:0},{c.g * 255:0},{c.b * 255:0} · {h * 360:0}°"; }
            float L(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            var unchanged = new[] { 0, 1, 3, 7 };
            for (int k = 0; k < 8; k++)
            {
                Assert.AreEqual(s2[k].rect, s3[k].rect, $"cell {k + 1} rect");
                var r = s3[k].rect; int changed = 0, alpha = 0, alpha1 = 0;
                for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                {
                    int i = ((int)r.y + y) * W + (int)r.x + x;
                    // fully transparent px are ignored: Alpha Is Transparency fills their RGB from neighbouring cells on import
                    if (p2[i].a != 0 || p3[i].a != 0) { if (!p2[i].Equals(p3[i])) changed++; }
                    if (p2[i].a != p3[i].a) alpha++;
                    if (p1[i].a != p3[i].a) alpha1++;
                }
                if (unchanged.Contains(k)) Assert.AreEqual(0, changed, $"shape {k + 1:00} should be pixel-identical to v002 (README)");
                else Assert.Greater(changed, 0, $"shape {k + 1:00} should differ from v002 (README)");
                var c3 = Mean(s3[k]);
                Color.RGBToHSV(c3, out float h3, out _, out _);
                float apart = Mathf.Abs(Mathf.DeltaAngle(h3 * 360f, ph * 360f));
                sb.AppendLine($"| {k + 1:00} | {changed} | {alpha} (vs v001 {alpha1}) | {D(Mean(s1[k]))} | {D(Mean(s2[k]))} | {D(c3)} | {L(c3) / L(Mean(s2[k])):0.000} | {apart:0}° |");
            }
            File.WriteAllText(Path.Combine(EvidenceDir, "editmode_v003_colour_stats.md"), sb.ToString());
        }

        [Test]
        public void V003_Weights_Match_Lab_Baseline_And_Exclusions_Off()
        {
            var w = ZoneLabBuilder.ReadLeafWeights(ParticleArtLabPaths.LeafV003WeightsFile);
            var d = new LeafLabSettings();
            CollectionAssert.AreEqual(d.layerPx, w.px, "v003 sizes = lab baseline 24/32/48");
            CollectionAssert.AreEqual(d.layerShare, w.share, "v003 share = lab baseline 20/70/10");
            CollectionAssert.AreEqual(d.shapeWeight, w.weight, "v003 shape weights = v001 table = lab defaults");
            Assert.AreEqual(LeafLabSettings.DefaultRate, w.rateD);
            string text = File.ReadAllText(ParticleArtLabPaths.LeafV003WeightsFile);
            StringAssert.IsMatch("\"optional_exclusions_enabled\"\\s*:\\s*false", text);
        }

        /// <summary>Which scene serializes which leaf atlas. v002 is a comparison-only candidate: no scene. v003 (approved
        /// 2026-12-17): the rain scenes R01 / R04. v001: D_v001 and LeafTest, kept as the historical baseline (not re-saved).
        /// C and E have no leaves.</summary>
        [Test]
        public void Scene_Leaf_Atlas_Assignments()
        {
            string v1 = AssetDatabase.AssetPathToGUID(ParticleArtLabPaths.LeafSheetAsset), v2 = AssetDatabase.AssetPathToGUID(ParticleArtLabPaths.LeafV002SheetAsset), v3 = AssetDatabase.AssetPathToGUID(ParticleArtLabPaths.LeafV003SheetAsset);
            Assert.IsNotEmpty(v1); Assert.IsNotEmpty(v2); Assert.IsNotEmpty(v3);
            var expect = new (string scene, bool v1, bool v3)[]
            {
                (ParticleArtLabPaths.ZoneDScenePath, true, false), (ParticleArtLabPaths.LeafScenePath, true, false),
                (ParticleArtLabPaths.RainR01ScenePath, false, true), (ParticleArtLabPaths.RainR04ScenePath, false, true), (ParticleArtLabPaths.RainR05ScenePath, false, true), (ParticleArtLabPaths.RainR07ScenePath, false, true),
                (ParticleArtLabPaths.ZoneCScenePath, false, false), (ParticleArtLabPaths.ScenePath, false, false),
            };
            foreach (var e in expect)
            {
                Assert.IsTrue(File.Exists(e.scene), e.scene);
                string t = File.ReadAllText(e.scene);
                Assert.IsFalse(t.Contains(v2), e.scene + " references the v002 comparison-only candidate");
                Assert.AreEqual(e.v1, t.Contains(v1), e.scene + (e.v1 ? " should keep the v001 historical baseline" : " should not reference v001"));
                Assert.AreEqual(e.v3, t.Contains(v3), e.scene + (e.v3 ? " should use the approved v003 atlas" : " should not reference v003"));
            }
        }

        // ------------------------------------------------------------------ zone D hand-off
        [Test]
        public void ZoneD_Approved_Files_Sha_And_Copies()
        {
            ZoneLabBuilder.VerifyZoneD();
            string dir = ParticleArtLabPaths.ZoneDApprovedDir;
            StringAssert.IsMatch("\"approved\"\\s*:\\s*true", File.ReadAllText(Path.Combine(dir, "manifest.json")));
            StringAssert.IsMatch("\"approved\"\\s*:\\s*false", File.ReadAllText(Path.Combine(dir, "anchors_D.json")), "anchors_D.json keeps its original candidate flag (manifest governs)");
            foreach (var f in ZoneLabBuilder.ZoneDFiles())
            {
                string copy = ParticleArtLabPaths.ZoneDArtDir + "/" + f;
                if (f == "review.png" || f == "basin_review.png") { Assert.IsFalse(File.Exists(copy), f + " is review-only and must not be imported"); continue; }
                Assert.AreEqual(ToriiPassSceneBuilder.Sha256(Path.Combine(dir, f)), ToriiPassSceneBuilder.Sha256(copy), f + " copy differs from the approved file");
            }
        }

        [Test]
        public void ZoneD_Masks_Counts_Boxes_And_Anchors()
        {
            var sb = new StringBuilder("# Zone D masks and anchors (EditMode, imported readable copies, art px top-left)\n\n| mask | active px | bbox x | bbox y | expected (Python) |\n|---|---|---|---|---|\n");
            var tex = new Dictionary<string, Texture2D>();
            var pix = new Dictionary<string, Color32[]>();
            foreach (var m in ParticleArtLabPaths.ZoneDMasks)
            {
                string path = $"{ParticleArtLabPaths.ZoneDArtDir}/mask_{m}.png";
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                Assert.IsTrue(ti.isReadable, m); Assert.AreEqual(FilterMode.Point, ti.filterMode, m); Assert.AreEqual(TextureImporterCompression.Uncompressed, ti.textureCompression, m);
                Assert.IsFalse(ti.mipmapEnabled, m);
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.AreEqual(1632, t.width); Assert.AreEqual(918, t.height);
                tex[m] = t;
                var px = t.GetPixels32();
                pix[m] = px;
                int n = 0, x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1, partial = 0;
                for (int y = 0; y < 918; y++) for (int x = 0; x < 1632; x++)
                {
                    byte a = px[(917 - y) * 1632 + x].a;
                    if (a != 0 && a != 255) partial++;
                    if (a != 255) continue;
                    n++; x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
                }
                var e = ExpectedMasks[m];
                sb.AppendLine($"| {m} | {n} | {x0}..{x1} | {y0}..{y1} | {e.count}, x {e.box.xMin}..{e.box.xMax - 1}, y {e.box.yMin}..{e.box.yMax - 1} |");
                Assert.AreEqual(e.count, n, m + " active px");
                Assert.AreEqual(e.box, new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1), m + " bounding box (y flipped correctly?)");
                Assert.AreEqual(0, partial, m + " has alpha other than 0 / 255");
            }
            bool On(string m, int x, int y) => x >= 0 && y >= 0 && x < 1632 && y < 918 && pix[m][(917 - y) * 1632 + x].a == 255;
            var anchors = File.ReadAllText(Path.Combine(ParticleArtLabPaths.ZoneDApprovedDir, "anchors_D.json"));
            Vector2[] P(string key) { var n = ZoneLabBuilder.JsonNumbers(anchors, key); var r = new Vector2[n.Length / 2]; for (int i = 0; i < r.Length; i++) r[i] = new Vector2(n[2 * i], n[2 * i + 1]); return r; }
            var canopy = ZoneLabBuilder.ReadPointsCsv(Path.Combine(ParticleArtLabPaths.ZoneDApprovedDir, "canopy_points.csv"));
            Assert.AreEqual(127, canopy.Length);
            int inCanopy = canopy.Count(p => On("canopy", (int)p.x, (int)p.y)), onShelter = canopy.Count(p => On("shelter", (int)p.x, (int)p.y));
            sb.AppendLine($"\n- canopy points: {canopy.Length}, inside mask_canopy {inCanopy}, inside mask_shelter {onShelter}; x {canopy.Min(p => p.x)}..{canopy.Max(p => p.x)}, y {canopy.Min(p => p.y)}..{canopy.Max(p => p.y)}");
            Assert.AreEqual(127, inCanopy); Assert.AreEqual(0, onShelter, "a leaf point sits on the shrine");
            var drip = P("drip"); var impact = P("impact"); var basin = P("basin_centers"); var lights = P("lights");
            Assert.AreEqual(2, drip.Length); Assert.AreEqual(2, impact.Length); Assert.AreEqual(3, basin.Length); Assert.AreEqual(3, lights.Length);
            for (int i = 0; i < drip.Length; i++)
            {
                int d = int.MaxValue; // distance from the drip anchor to the nearest mask_drip px (5 px sources)
                for (int y = -4; y <= 4; y++) for (int x = -4; x <= 4; x++) if (On("drip", (int)drip[i].x + x, (int)drip[i].y + y)) d = Mathf.Min(d, Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)));
                int eaveAbove = -1; for (int y = (int)drip[i].y; y >= 300; y--) if (On("eave", (int)drip[i].x, y)) { eaveAbove = y; break; }
                bool shelterPath = false; for (int y = (int)drip[i].y; y <= (int)impact[i].y; y++) shelterPath |= On("shelter", (int)impact[i].x, y);
                sb.AppendLine($"- drip {i + 1} ({drip[i].x},{drip[i].y}): nearest mask_drip px {(d == int.MaxValue ? "none within 4" : d + " px")}, eave line above at y {eaveAbove}; impact ({impact[i].x},{impact[i].y}) dx {impact[i].x - drip[i].x} px, on wet {On("wet", (int)impact[i].x, (int)impact[i].y)}, ground row {impact[i].y - 747:+0;-0} px from 747, fall path crosses mask_shelter {shelterPath}");
                Assert.LessOrEqual(d, 3, "drip anchor is not on mask_drip");
                Assert.IsTrue(On("wet", (int)impact[i].x, (int)impact[i].y), "impact anchor is not on the wet stone");
            }
            foreach (var b in basin)
            {
                int w = 0; for (int x = -6; x <= 6; x++) if (On("basin", (int)b.x + x, (int)b.y)) w++;
                sb.AppendLine($"- basin centre ({b.x},{b.y}): in mask_basin {On("basin", (int)b.x, (int)b.y)}, active px on the 13 px row through it {w}/13, inside shelter {On("shelter", (int)b.x, (int)b.y)}");
                Assert.IsTrue(On("basin", (int)b.x, (int)b.y), "basin centre outside mask_basin");
            }
            int basinOutsideShelter = 0; var bp = pix["basin"]; for (int i = 0; i < bp.Length; i++) if (bp[i].a == 255) { int x = i % 1632, y = 917 - i / 1632; if (!On("shelter", x, y)) basinOutsideShelter++; }
            sb.AppendLine($"- mask_basin px outside mask_shelter: {basinOutsideShelter} (the basin sits under the shrine roof)");
            foreach (var l in lights) sb.AppendLine($"- light ({l.x},{l.y}): on shelter {On("shelter", (int)l.x, (int)l.y)}");
            int wetFirst = -1; for (int y = 0; y < 918 && wetFirst < 0; y++) for (int x = 0; x < 1632; x += 8) if (On("wet", x, y)) { wetFirst = y; break; }
            sb.AppendLine($"- first row of mask_wet (far leaves' vanish line): {wetFirst}; lab uses {ParticleArtLabPaths.ZoneDBackEdgeY}");
            Assert.AreEqual((int)ParticleArtLabPaths.ZoneDBackEdgeY, wetFirst);
            var front = AssetDatabase.LoadAssetAtPath<Sprite>(ParticleArtLabPaths.ZoneDArtDir + "/" + ParticleArtLabPaths.ZoneDFront);
            Assert.IsNotNull(front);
            File.WriteAllText(Path.Combine(EvidenceDir, "editmode_zoneD_masks_anchors.md"), sb.ToString());
        }

        [Test]
        public void ZoneD_Scene_Structure()
        {
            Assert.IsTrue(File.Exists(ParticleArtLabPaths.ZoneDScenePath), "run ZoneLabBuilder.RunZoneDBatch first");
            EditorSceneManager.OpenScene(ParticleArtLabPaths.ZoneDScenePath, OpenSceneMode.Single);
            Assert.IsNull(Object.FindFirstObjectByType<SakuraPetalField>(), "zone D has no sakura");
            var fields = Object.FindObjectsByType<LeafField>(FindObjectsSortMode.None);
            Assert.AreEqual(1, fields.Length);
            var f = fields[0];
            Assert.AreEqual(127, f.emitPoints.Length); Assert.IsFalse(f.testClusters);
            Assert.IsFalse(f.settings.enableGinkgo, "04 off in zone D normal mode"); Assert.IsFalse(f.settings.enableThreeLobed, "07 off in zone D normal mode");
            Assert.AreEqual(0f, f.settings.EffectiveWeight(LeafLabSettings.Far, 3)); Assert.AreEqual(0f, f.settings.EffectiveWeight(LeafLabSettings.Mid, 6));
            Assert.AreEqual(LeafLabSettings.DefaultRate, f.settings.rate);
            CollectionAssert.AreEqual(new[] { 20f, 70f, 10f }, f.settings.layerShare);
            CollectionAssert.AreEqual(new[] { 24f, 32f, 48f }, f.settings.layerPx);
            Assert.AreEqual(5, f.sortFar); Assert.AreEqual(15, f.sortMid); Assert.AreEqual(5, f.sortBehind); Assert.AreEqual(25, f.sortNear);
            Assert.AreEqual(747f, f.groundY); Assert.AreEqual(714f, f.farGroundY);
            var v1 = Sprites(ParticleArtLabPaths.LeafSheetAsset);
            for (int k = 0; k < 8; k++) Assert.AreSame(v1[k], f.shapes[k], "zone D_v001 keeps the v001 sprites as the historical baseline (v003 is used by the rain scenes)");
            var st = Object.FindFirstObjectByType<LabStage>();
            Assert.AreEqual("D", st.zoneId); Assert.AreEqual(747f, st.groundY); CollectionAssert.AreEqual(new[] { 340, 800, 1280 }, st.stations);
            Assert.AreEqual(0, st.back.sortingOrder); Assert.AreEqual(20, st.front.sortingOrder); Assert.AreEqual(10, st.characterRenderer.sortingOrder);
            Assert.AreEqual(ParticleArtLabPaths.ZoneDBack, Path.GetFileName(AssetDatabase.GetAssetPath(st.back.sprite)));
            Assert.AreEqual(ParticleArtLabPaths.ZoneDFront, Path.GetFileName(AssetDatabase.GetAssetPath(st.front.sprite)));
            Assert.IsFalse(Object.FindFirstObjectByType<ToriiPassController>(FindObjectsInactive.Include).enabled);
            var dg = Object.FindFirstObjectByType<ZoneDiagnostics>();
            CollectionAssert.AreEqual(ParticleArtLabPaths.ZoneDMasks, dg.maskNames);
            Assert.AreEqual(2, dg.drip.Length); Assert.AreEqual(2, dg.impact.Length); Assert.AreEqual(3, dg.basinCenters.Length); Assert.AreEqual(3, dg.lights.Length); Assert.AreEqual(1, dg.shelterRects.Length);
            foreach (var o in dg.overlays) Assert.IsFalse(o.enabled, "diagnostic overlays are off by default");
        }
    }
}
