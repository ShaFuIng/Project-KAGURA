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
    /// <summary>ENV-02 v002 night-readability CANDIDATE: comparison import only (not approved, never a scene default).</summary>
    public class LeafV002CandidateEditModeTests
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

        [Test]
        public void V002_Candidate_Sha_Import_Settings_And_Not_Approved()
        {
            var frames = ZoneLabBuilder.VerifySheet(ZoneLabBuilder.LeavesV002Candidate);
            Assert.AreEqual(8, frames.Count);
            string manifest = File.ReadAllText(Path.Combine(ParticleArtLabPaths.LeafV002CandidateDir, ParticleArtLabPaths.LeafV002ManifestName));
            StringAssert.IsMatch("\"approved\"\\s*:\\s*false", manifest, "v002 must still be a candidate");
            Assert.IsFalse(Directory.Exists("../ArtSource/Approved/VFX/env02_leaves_v002"), "v002 must not be in Approved (only the user approves)");
            Assert.AreEqual(ToriiPassSceneBuilder.Sha256(Path.Combine(ParticleArtLabPaths.LeafV002CandidateDir, ParticleArtLabPaths.LeafV002SheetFile)),
                            ToriiPassSceneBuilder.Sha256(ParticleArtLabPaths.LeafV002SheetAsset), "imported candidate atlas differs from the Codex file");
            var ti = (TextureImporter)AssetImporter.GetAtPath(ParticleArtLabPaths.LeafV002SheetAsset);
            Assert.AreEqual(SpriteImportMode.Multiple, ti.spriteImportMode);
            Assert.AreEqual(FilterMode.Point, ti.filterMode);
            Assert.IsFalse(ti.mipmapEnabled);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, ti.textureCompression);
            Assert.IsTrue(ti.alphaIsTransparency);
            Assert.AreEqual(100f, ti.spritePixelsPerUnit);
            var s2 = Sprites(ParticleArtLabPaths.LeafV002SheetAsset);
            Assert.AreEqual(8, s2.Length);
            for (int k = 0; k < 8; k++) { Assert.AreEqual($"env02_64_v002_f{k + 1:000}", s2[k].name); Assert.AreEqual(new Vector2(32, 32), s2[k].pivot); }
        }

        [Test]
        public void V002_Same_Alpha_Layout_As_V001_And_Colour_Statistics()
        {
            var s1 = Sprites(ParticleArtLabPaths.LeafSheetAsset); var s2 = Sprites(ParticleArtLabPaths.LeafV002SheetAsset);
            Assert.AreEqual(8, s1.Length); Assert.AreEqual(8, s2.Length);
            var p1 = s1[0].texture.GetPixels32(); var p2 = s2[0].texture.GetPixels32();
            Assert.AreEqual(p1.Length, p2.Length);
            var sb = new StringBuilder("# ENV-02 v002 candidate vs v001 approved: per-shape colour statistics (opaque pixels, sRGB bytes)\n\n");
            sb.AppendLine("| shape | opaque px | v001 mean RGB | v002 mean RGB | luma ratio | v001 sat | v002 sat | v002 hue | v002 max channel |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|");
            for (int k = 0; k < 8; k++)
            {
                Assert.AreEqual(s1[k].rect, s2[k].rect, $"cell {k + 1} rect");
                var r = s1[k].rect; int n = 0, alphaDiff = 0, max2 = 0;
                double r1 = 0, g1 = 0, b1 = 0, r2 = 0, g2 = 0, b2 = 0, sat1 = 0, sat2 = 0, y1 = 0, y2 = 0;
                for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                {
                    int i = ((int)r.y + y) * 256 + (int)r.x + x;
                    if (p1[i].a != p2[i].a) alphaDiff++;
                    if (p1[i].a == 0) continue;
                    n++;
                    r1 += p1[i].r; g1 += p1[i].g; b1 += p1[i].b; r2 += p2[i].r; g2 += p2[i].g; b2 += p2[i].b;
                    y1 += 0.2126 * p1[i].r + 0.7152 * p1[i].g + 0.0722 * p1[i].b; y2 += 0.2126 * p2[i].r + 0.7152 * p2[i].g + 0.0722 * p2[i].b;
                    Color.RGBToHSV(p1[i], out _, out float sa, out _); Color.RGBToHSV(p2[i], out _, out float sb2, out _);
                    sat1 += sa; sat2 += sb2;
                    max2 = Mathf.Max(max2, Mathf.Max(p2[i].r, Mathf.Max(p2[i].g, p2[i].b)));
                }
                Assert.AreEqual(0, alphaDiff, $"shape {k + 1}: v002 alpha differs from v001 in {alphaDiff} px");
                Color.RGBToHSV(new Color((float)(r2 / n / 255), (float)(g2 / n / 255), (float)(b2 / n / 255)), out float hue, out _, out _);
                sb.AppendLine($"| {k + 1:00} | {n} | {r1 / n:0},{g1 / n:0},{b1 / n:0} | {r2 / n:0},{g2 / n:0},{b2 / n:0} | {y2 / y1:0.000} | {sat1 / n:0.000} | {sat2 / n:0.000} | {hue * 360f:0}° | {max2} |");
                Assert.Greater(y2 / y1, 1.1, $"shape {k + 1}: v002 should be brighter than v001");
            }
            File.WriteAllText(Path.Combine(EvidenceDir, "editmode_v002_colour_stats.md"), sb.ToString());
        }

        [Test]
        public void V002_Weights_Match_Current_Lab_Baseline_And_Exclusions_Off()
        {
            var w = ZoneLabBuilder.ReadLeafWeights(ParticleArtLabPaths.LeafV002WeightsFile);
            var d = new LeafLabSettings();
            CollectionAssert.AreEqual(d.layerPx, w.px, "v002 sizes = lab baseline 24/32/48");
            CollectionAssert.AreEqual(new[] { 25f, 70f, 5f }, w.share, "v002 hand-off share (the lab baseline is now 20/70/10 by user decision)");
            CollectionAssert.AreEqual(d.shapeWeight, w.weight, "v002 shape weights = v001 table = lab defaults");
            Assert.AreEqual(LeafLabSettings.DefaultRate, w.rateD);
            string text = File.ReadAllText(ParticleArtLabPaths.LeafV002WeightsFile);
            StringAssert.IsMatch("\"optional_exclusions_enabled\"\\s*:\\s*false", text);
        }

        [Test]
        public void Scenes_Do_Not_Reference_The_Candidate()
        {
            string guid = AssetDatabase.AssetPathToGUID(ParticleArtLabPaths.LeafV002SheetAsset);
            Assert.IsNotEmpty(guid, "candidate sheet not imported");
            foreach (var scene in new[] { ParticleArtLabPaths.LeafScenePath, ParticleArtLabPaths.ZoneCScenePath, ParticleArtLabPaths.ScenePath })
                Assert.IsFalse(File.ReadAllText(scene).Contains(guid), scene + " references the unapproved v002 candidate");
            string approvedGuid = AssetDatabase.AssetPathToGUID(ParticleArtLabPaths.LeafSheetAsset);
            Assert.IsTrue(File.ReadAllText(ParticleArtLabPaths.LeafScenePath).Contains(approvedGuid), "leaf test scene must keep the approved v001 sheet");
        }
    }
}
