using System.IO;
using System.Linq;
using Kagura.Experiments.ParticleArtLab.EditorTools;
using Kagura.Experiments.ToriiPass;
using Kagura.Experiments.ToriiPass.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>Round 3: ENV-02 leaf import / weights / test scene, zone C import / canopy points / scene structure (no rendering).</summary>
    public class ZoneLabEditModeTests
    {
        static readonly float[] Table =
        {
            22, 16, 16, 0, 9, 15, 5, 17,
            20, 15, 15, 4, 9, 15, 5, 17,
            19, 15, 15, 5, 10, 14, 5, 17,
        };

        [Test]
        public void Leaves_Approved_Sha_And_Import_Settings()
        {
            var frames = ZoneLabBuilder.VerifySheet(ZoneLabBuilder.Leaves);
            Assert.AreEqual(8, frames.Count);
            string approved = ToriiPassSceneBuilder.Sha256(Path.Combine(ParticleArtLabPaths.LeafApprovedDir, ParticleArtLabPaths.LeafSheetFile));
            Assert.AreEqual(approved, ToriiPassSceneBuilder.Sha256(ParticleArtLabPaths.LeafSheetAsset), "imported leaf atlas differs from the approved file");
            var ti = (TextureImporter)AssetImporter.GetAtPath(ParticleArtLabPaths.LeafSheetAsset);
            Assert.AreEqual(SpriteImportMode.Multiple, ti.spriteImportMode);
            Assert.AreEqual(FilterMode.Point, ti.filterMode);
            Assert.IsFalse(ti.mipmapEnabled);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, ti.textureCompression);
            Assert.IsTrue(ti.alphaIsTransparency);
            Assert.AreEqual(100f, ti.spritePixelsPerUnit);
            var sprites = AssetDatabase.LoadAllAssetsAtPath(ParticleArtLabPaths.LeafSheetAsset).OfType<Sprite>().OrderBy(s => s.name).ToArray();
            Assert.AreEqual(8, sprites.Length);
            for (int k = 0; k < 8; k++)
            {
                Assert.AreEqual($"env02_64_v001_f{k + 1:000}", sprites[k].name);
                Assert.AreEqual(new Rect(frames[k].rect.x, frames[k].rect.y, 64, 64), sprites[k].rect, $"cell {k + 1}");
                Assert.AreEqual(new Vector2(32, 32), sprites[k].pivot);
                // hand-off: 01-04 are the top row (Unity rects are bottom-left, so y = 64), 05-08 the bottom row
                Assert.AreEqual(k < 4 ? 64f : 0f, sprites[k].rect.y); Assert.AreEqual(64f * (k % 4), sprites[k].rect.x);
            }
            var tex = sprites[0].texture;
            Assert.AreEqual(256, tex.width); Assert.AreEqual(128, tex.height);
            // every cell keeps a transparent border (atlas bleed) and has no half-transparent pixels
            var px = tex.GetPixels32();
            for (int k = 0; k < 8; k++)
            {
                var r = sprites[k].rect; int partial = 0, border = 0;
                for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                {
                    byte a = px[((int)r.y + y) * 256 + (int)r.x + x].a;
                    if (a != 0 && a != 255) partial++;
                    if (a != 0 && (x == 0 || y == 0 || x == 63 || y == 63)) border++;
                }
                Assert.AreEqual(0, border, $"leaf cell {k + 1} touches the cell border"); Assert.AreEqual(0, partial, $"leaf cell {k + 1} has half-transparent pixels");
            }
            Assert.IsFalse(AssetDatabase.FindAssets("env02_128 t:Texture2D").Any(), "128 px leaf candidate found in the project");
            Assert.IsFalse(AssetDatabase.FindAssets("input64 t:Texture2D").Any() || AssetDatabase.FindAssets("input128 t:Texture2D").Any(), "leaf source art found in the project");
        }

        [Test]
        public void Leaf_Weights_Match_Handoff_Table()
        {
            var w = ZoneLabBuilder.ReadLeafWeights();
            CollectionAssert.AreEqual(new[] { 25f, 70f, 5f }, w.share);
            CollectionAssert.AreEqual(new[] { 12f, 16f, 24f }, w.px);
            CollectionAssert.AreEqual(Table, w.weight);
            Assert.AreEqual(0.45f, w.rateA); Assert.AreEqual(0.65f, w.rateD); Assert.AreEqual(8f, w.gustGap); Assert.AreEqual(1, w.gustMin); Assert.AreEqual(3, w.gustMax);
            var d = new LeafLabSettings(); // code defaults = the same table
            CollectionAssert.AreEqual(Table, d.shapeWeight); CollectionAssert.AreEqual(new[] { 20f, 70f, 10f }, d.layerShare, "lab baseline (user 2026-12-17); hand-off file still says 25/70/5"); CollectionAssert.AreEqual(new[] { 24f, 32f, 48f }, d.layerPx, "lab baseline (user 2026-12-17); hand-off file still says 12/16/24");
            d.shapeWeight[LeafLabSettings.Far * 8 + LeafLabSettings.Ginkgo] = 50f; d.Clamp();
            Assert.AreEqual(0f, d.shapeWeight[3], "far ginkgo weight must be forced to 0");
            var back = LeafLabSettings.FromJson(d.ToJson());
            CollectionAssert.AreEqual(d.shapeWeight, back.shapeWeight); Assert.AreEqual(d.rate, back.rate);
        }

        [Test]
        public void Leaf_Test_Scene_Structure()
        {
            Assert.IsTrue(File.Exists(ParticleArtLabPaths.LeafScenePath), "run the round 3 builder first");
            EditorSceneManager.OpenScene(ParticleArtLabPaths.LeafScenePath, OpenSceneMode.Single);
            var fields = Object.FindObjectsByType<LeafField>(FindObjectsSortMode.None);
            Assert.AreEqual(1, fields.Length);
            var f = fields[0];
            Assert.AreEqual(0, Object.FindObjectsByType<SakuraPetalField>(FindObjectsSortMode.None).Length, "leaf test scene must not hold a sakura field");
            Assert.AreEqual(LeafField.SystemCount, Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length);
            Assert.IsTrue(f.testClusters, "the stand-alone scene must be flagged as test clusters");
            Assert.AreEqual(ZoneLabBuilder.LeafTestClusters.Length, f.emitPoints.Length);
            Assert.IsNull(f.windSource);
            CollectionAssert.AreEqual(Table, f.settings.shapeWeight); CollectionAssert.AreEqual(new[] { 20f, 70f, 10f }, f.settings.layerShare); CollectionAssert.AreEqual(new[] { 24f, 32f, 48f }, f.settings.layerPx);
            Assert.AreEqual(LeafLabSettings.DefaultRate, f.settings.rate); Assert.AreEqual(1.3f, LeafLabSettings.DefaultRate);
            for (int i = 0; i < f.systems.Length; i++)
            {
                var ps = f.systems[i]; int layer = i / 8, k = i % 8;
                Assert.IsNotNull(ps); Assert.AreEqual(LeafField.ChildName(layer, k), ps.name);
                Assert.IsFalse(ps.main.playOnAwake); Assert.IsFalse(ps.emission.enabled); Assert.IsFalse(ps.trails.enabled); Assert.IsFalse(ps.lights.enabled);
                Assert.AreEqual(1, ps.textureSheetAnimation.spriteCount);
                Assert.AreEqual($"env02_64_v001_f{k + 1:000}", ps.textureSheetAnimation.GetSprite(0).name);
                var r = ps.GetComponent<ParticleSystemRenderer>();
                Assert.AreEqual("Sprite-Lit-Default", r.sharedMaterial.name);
                Assert.AreEqual(layer == LeafField.Far ? 5 : layer == LeafField.Near ? 110 : 50, r.sortingOrder);
            }
        }

        [Test]
        public void ZoneC_Manifest_13_Sha_And_Copies()
        {
            ZoneLabBuilder.VerifyZoneC();
            Assert.AreEqual(13, ZoneLabBuilder.ZoneCFiles().Length);
            foreach (var f in ZoneLabBuilder.ZoneCFiles().Where(x => x != "review.png"))
                Assert.AreEqual(ToriiPassSceneBuilder.Sha256(Path.Combine(ParticleArtLabPaths.ZoneCApprovedDir, f)), ToriiPassSceneBuilder.Sha256(ParticleArtLabPaths.ZoneCArtDir + "/" + f), f + " copy differs from the approved file");
            Assert.IsFalse(File.Exists(ParticleArtLabPaths.ZoneCArtDir + "/review.png"), "review.png is review-only and must not be imported");
            // zone D was approved by the user on 2026-12-17 (Approved/Environment/zone_D_v001, manifest approved:true);
            // its art may be in the project only when that approved package exists
            if (Directory.Exists(ParticleArtLabPaths.Root + "/Art/zone_D_v001") || AssetDatabase.FindAssets("zoned_l").Any())
                StringAssert.IsMatch("\"approved\"\\s*:\\s*true", File.ReadAllText(Path.Combine(ParticleArtLabPaths.ZoneDApprovedDir, "manifest.json")), "zone D imported without an approved manifest");
        }

        [Test]
        public void ZoneC_Import_Settings()
        {
            var files = new[] { ParticleArtLabPaths.ZoneCBack, ParticleArtLabPaths.ZoneCFront, ParticleArtLabPaths.ZoneCView }.Concat(ParticleArtLabPaths.ZoneCMasks.Select(m => $"mask_{m}.png")).ToArray();
            Assert.AreEqual(9, files.Length);
            foreach (var f in files)
            {
                string path = ParticleArtLabPaths.ZoneCArtDir + "/" + f;
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                Assert.IsNotNull(ti, path);
                Assert.AreEqual(FilterMode.Point, ti.filterMode, f); Assert.IsFalse(ti.mipmapEnabled, f);
                Assert.AreEqual(TextureImporterCompression.Uncompressed, ti.textureCompression, f);
                Assert.AreEqual(ParticleArtLabPaths.ArtPerUnit, ti.spritePixelsPerUnit, f);
                Assert.AreEqual(f.StartsWith("mask_"), ti.isReadable, f + " readable flag");
                var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                Assert.AreEqual(1632, sp.texture.width, f); Assert.AreEqual(918, sp.texture.height, f);
                Assert.AreEqual(new Vector2(0f, 918f), sp.pivot, f + " pivot must be the top-left corner");
            }
        }

        [Test]
        public void ZoneC_Canopy_Points_From_Csv_Inside_Mask()
        {
            var pts = ZoneLabBuilder.ReadPointsCsv(Path.Combine(ParticleArtLabPaths.ZoneCApprovedDir, "canopy_points.csv"));
            Assert.AreEqual(1150, pts.Length);
            Texture2D Load(string name) { var t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes(Path.Combine(ParticleArtLabPaths.ZoneCApprovedDir, name))); return t; }
            var canopy = Load("mask_canopy.png"); var shelter = Load("mask_shelter.png");
            var c = canopy.GetPixels32(); var s = shelter.GetPixels32();
            int off = 0, onStage = 0; float minX = float.MaxValue;
            foreach (var p in pts)
            {
                int i = (917 - (int)p.y) * 1632 + (int)p.x;
                if (c[i].a != 255) off++;
                if (s[i].a == 255) onStage++;
                minX = Mathf.Min(minX, p.x);
            }
            Object.DestroyImmediate(canopy); Object.DestroyImmediate(shelter);
            Assert.AreEqual(0, off, "canopy points outside mask_canopy");
            Assert.AreEqual(0, onStage, "canopy points on the stage / shelter (the painted pine must not emit)");
            Assert.GreaterOrEqual(minX, 933f, "all points belong to the right-hand sakura tree");
            // not the zone E set
            var e = ParticleArtLabBuilder.CanopyPoints();
            Assert.AreNotEqual(e.Length, pts.Length);
        }

        [Test]
        public void ZoneC_Scene_Structure()
        {
            Assert.IsTrue(File.Exists(ParticleArtLabPaths.ZoneCScenePath), "run the round 3 builder first");
            EditorSceneManager.OpenScene(ParticleArtLabPaths.ZoneCScenePath, OpenSceneMode.Single);
            var st = Object.FindFirstObjectByType<LabStage>();
            Assert.IsNotNull(st);
            CollectionAssert.AreEqual(new[] { 405, 816, 1188 }, st.stations);
            Assert.AreEqual(747f, st.groundY);
            Assert.AreEqual(0, st.back.sortingOrder); Assert.AreEqual(10, st.characterRenderer.sortingOrder); Assert.AreEqual(20, st.front.sortingOrder);
            Assert.AreEqual("zonec_l00_back_v001", st.back.sprite.name); Assert.AreEqual("zonec_l20_front_v001", st.front.sprite.name);
            Assert.IsFalse(st.viewReference.enabled, "view.png is a reference only");
            Assert.AreEqual(1.53f, st.cam.orthographicSize, 1e-4f);
            var tp = Object.FindFirstObjectByType<ToriiPassController>(FindObjectsInactive.Include);
            Assert.IsNotNull(tp); Assert.IsFalse(tp.enabled, "the torii controller must be disabled in zone C");

            var fields = Object.FindObjectsByType<SakuraPetalField>(FindObjectsSortMode.None);
            Assert.AreEqual(1, fields.Length);
            var f = fields[0];
            Assert.AreEqual(1150, f.canopyPoints.Length);
            Assert.AreEqual(5, f.sortFar); Assert.AreEqual(15, f.sortMid); Assert.AreEqual(25, f.sortNear);
            Assert.AreEqual(747f, f.groundY); Assert.AreEqual(718f, f.farGroundY);
            Assert.AreEqual(SakuraPetalField.SystemCount, Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length);
            foreach (var ps in f.systems) { Assert.AreEqual("Sprite-Lit-Default", ps.GetComponent<ParticleSystemRenderer>().sharedMaterial.name); Assert.IsTrue(ps.textureSheetAnimation.GetSprite(0).name.StartsWith("env01_64_v001_f")); }
            var d = new SakuraLabSettings(); // zone C uses the round 2 defaults unchanged
            Assert.AreEqual(d.emitRate, f.settings.emitRate); Assert.AreEqual(d.ambientRate, f.settings.ambientRate); Assert.AreEqual(d.nearRate, f.settings.nearRate);
            Assert.AreEqual(12f, f.settings.farPx); Assert.AreEqual(16f, f.settings.displayPx); Assert.AreEqual(24f, f.settings.nearPx); Assert.AreEqual(d.seed, f.settings.seed);
            Assert.AreEqual(0, Object.FindObjectsByType<LeafField>(FindObjectsSortMode.None).Length, "no leaf emitter in zone C");

            var dg = Object.FindFirstObjectByType<ZoneDiagnostics>();
            Assert.IsNotNull(dg);
            CollectionAssert.AreEqual(ParticleArtLabPaths.ZoneCMasks, dg.maskNames);
            Assert.AreEqual(6, dg.overlays.Length); Assert.AreEqual(6, dg.maskTextures.Length);
            for (int i = 0; i < 6; i++)
            {
                Assert.IsFalse(dg.overlays[i].enabled, "diagnostic overlays are off by default");
                Assert.IsTrue(dg.maskTextures[i].isReadable); Assert.AreEqual("mask_" + dg.maskNames[i], dg.maskTextures[i].name);
                Assert.Greater(dg.overlays[i].sortingOrder, 25);
            }
            Assert.AreEqual(4, dg.emit.Length); Assert.AreEqual(6, dg.drip.Length); Assert.AreEqual(3, dg.impact.Length); Assert.AreEqual(3, dg.lights.Length); Assert.AreEqual(2, dg.shelterRects.Length);
            Assert.AreEqual(new Vector2(86, 344), dg.drip[0]); Assert.AreEqual(new Vector4(60, 301, 743, 625), dg.shelterRects[0]);
            Assert.AreEqual(1150, dg.canopyPointCount);
        }

        [Test]
        public void ZoneE_Scene_Unchanged_By_Round3()
        {
            EditorSceneManager.OpenScene(ParticleArtLabPaths.ScenePath, OpenSceneMode.Single);
            var f = Object.FindFirstObjectByType<SakuraPetalField>();
            Assert.IsNotNull(f);
            Assert.AreEqual(456, f.canopyPoints.Length, "zone E keeps its own canopy points");
            Assert.AreEqual(SakuraPetalField.SortFar, f.sortFar); Assert.AreEqual(SakuraPetalField.SortFront, f.sortMid); Assert.AreEqual(SakuraPetalField.SortNear, f.sortNear);
            Assert.AreEqual(ParticleArtLabPaths.GroundY, f.groundY); Assert.AreEqual(ParticleArtLabPaths.PlatformBackY, f.farGroundY);
            Assert.AreEqual(0, Object.FindObjectsByType<LeafField>(FindObjectsSortMode.None).Length, "no leaf emitter in zone E");
            Assert.IsNull(Object.FindFirstObjectByType<LabStage>());
        }
    }
}
