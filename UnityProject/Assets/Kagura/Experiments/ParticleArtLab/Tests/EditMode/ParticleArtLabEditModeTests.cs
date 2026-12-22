using System.IO;
using System.Linq;
using System.Text;
using Kagura.Experiments.ParticleArtLab.EditorTools;
using Kagura.Experiments.ToriiPass.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>Import, approval and scene-structure checks for the ENV-01 sakura lab (no rendering).</summary>
    public class ParticleArtLabEditModeTests
    {
        static string EvidenceDir
        {
            get
            {
                var env = System.Environment.GetEnvironmentVariable("KAGURA_PAL_EVIDENCE");
                var dir = !string.IsNullOrEmpty(env) ? env : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "ClaudeCode", "T05", "ParticleArtLab"));
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        [Test]
        public void Approved_Manifest_And_Sha256()
        {
            var frames = ParticleArtLabBuilder.VerifyApproved();
            Assert.AreEqual(8, frames.Count);
            string approved = ToriiPassSceneBuilder.Sha256(Path.Combine(ParticleArtLabPaths.ApprovedDir, ParticleArtLabPaths.SheetFile));
            Assert.AreEqual(approved, ToriiPassSceneBuilder.Sha256(ParticleArtLabPaths.SheetAsset), "imported atlas differs from the approved file");
            Assert.IsFalse(Directory.Exists(ParticleArtLabPaths.Root + "/Art/env01_128_v001"), "128 px candidate must not be imported");
            Assert.IsFalse(AssetDatabase.FindAssets("env01_128 t:Texture2D").Any(), "128 px candidate found in the project");
            Assert.IsFalse(AssetDatabase.FindAssets("input64 t:Texture2D").Any() || AssetDatabase.FindAssets("source t:Texture2D", new[] { ParticleArtLabPaths.Root }).Any(), "source art found in the lab");
        }

        [Test]
        public void Import_Settings_Match_Handoff()
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(ParticleArtLabPaths.SheetAsset);
            Assert.IsNotNull(ti);
            Assert.AreEqual(TextureImporterType.Sprite, ti.textureType);
            Assert.AreEqual(SpriteImportMode.Multiple, ti.spriteImportMode);
            Assert.AreEqual(FilterMode.Point, ti.filterMode);
            Assert.IsFalse(ti.mipmapEnabled);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, ti.textureCompression);
            Assert.IsTrue(ti.alphaIsTransparency);
            Assert.AreEqual(100f, ti.spritePixelsPerUnit);
            var s = new TextureImporterSettings(); ti.ReadTextureSettings(s);
            Assert.AreEqual(SpriteMeshType.FullRect, s.spriteMeshType);
            var sprites = AssetDatabase.LoadAllAssetsAtPath(ParticleArtLabPaths.SheetAsset).OfType<Sprite>().OrderBy(x => x.name).ToArray();
            Assert.AreEqual(8, sprites.Length);
            var tex = sprites[0].texture;
            Assert.AreEqual(256, tex.width); Assert.AreEqual(128, tex.height);
            for (int k = 0; k < 8; k++)
            {
                var r = sprites[k].rect;
                Assert.AreEqual(64f, r.width); Assert.AreEqual(64f, r.height);
                // f001-f004 top row (y=64), f005-f008 bottom row; left to right
                Assert.AreEqual((k % 4) * 64f, r.x, sprites[k].name); Assert.AreEqual(k < 4 ? 64f : 0f, r.y, sprites[k].name);
                Assert.AreEqual(new Vector2(32f, 32f), sprites[k].pivot);
                Assert.AreEqual(4, sprites[k].vertices.Length, "Full Rect expected");
            }
        }

        /// <summary>Atlas bleed: every cell must have a fully transparent border so Point sampling at cell edges can't pick a neighbour.</summary>
        [Test]
        public void Atlas_Cells_Have_Transparent_Border_And_Expected_Content()
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(ParticleArtLabPaths.SheetAsset);
            Assert.IsTrue(tex.isReadable, "importer should keep the atlas readable for this check");
            var px = tex.GetPixels32();
            var sb = new StringBuilder("# Atlas cell check (env01_64_v001_sheet.png)\n\n| cell | opaque bbox (w×h) | min transparent margin px | partial-alpha px |\n|---|---|---|---|\n");
            int[] expectW = { 48, 36, 48, 54, 40, 56, 22, 52 }, expectH = { 56, 56, 46, 18, 56, 36, 60, 42 };
            for (int k = 0; k < 8; k++)
            {
                int cx = (k % 4) * 64, cy = k < 4 ? 64 : 0; // bottom-left
                int x0 = 99, y0 = 99, x1 = -1, y1 = -1, partial = 0;
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++)
                    {
                        var c = px[(cy + y) * tex.width + cx + x];
                        if (c.a == 0) continue;
                        if (c.a < 255) partial++;
                        x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
                    }
                int margin = Mathf.Min(Mathf.Min(x0, y0), Mathf.Min(63 - x1, 63 - y1));
                sb.AppendLine($"| {k + 1:00} | {x1 - x0 + 1}×{y1 - y0 + 1} | {margin} | {partial} |");
                Assert.GreaterOrEqual(margin, 1, $"cell {k + 1} touches the cell border (atlas bleed risk)");
                Assert.AreEqual(expectW[k], x1 - x0 + 1, $"cell {k + 1} width"); Assert.AreEqual(expectH[k], y1 - y0 + 1, $"cell {k + 1} height");
            }
            File.WriteAllText(Path.Combine(EvidenceDir, "editmode_atlas_cells.md"), sb.ToString());
        }

        [Test]
        public void World_Size_For_16px_At_1080p()
        {
            Assert.AreEqual(0.0453333f, ParticleArtLabPaths.WorldSizeForScreenPx(16f, 1.53f, 1080), 1e-6f);
            Assert.AreEqual(300f, ParticleArtLabPaths.ArtPerUnit);
        }

        [Test]
        public void Scene_Structure_Single_Emitter_Set_No_Glow()
        {
            Assert.IsTrue(File.Exists(ParticleArtLabPaths.ScenePath), "run the builder first");
            var scene = EditorSceneManager.OpenScene(ParticleArtLabPaths.ScenePath, OpenSceneMode.Single);
            var fields = Object.FindObjectsByType<SakuraPetalField>(FindObjectsSortMode.None);
            Assert.AreEqual(1, fields.Length);
            var f = fields[0];
            var systems = f.GetComponentsInChildren<ParticleSystem>(true);
            Assert.AreEqual(SakuraPetalField.SystemCount, systems.Length, "3 layers x 8 shapes");
            Assert.AreEqual(SakuraPetalField.SystemCount, Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length, "unexpected extra particle systems");
            Assert.AreEqual(SakuraPetalField.SystemCount, f.systems.Length);
            for (int i = 0; i < f.systems.Length; i++)
            {
                var ps = f.systems[i];
                int layer = i / 8, k = i % 8;
                Assert.IsNotNull(ps, $"system {i} missing");
                Assert.AreEqual(SakuraPetalField.ChildName(layer, k), ps.name);
                Assert.IsFalse(ps.main.playOnAwake); Assert.IsFalse(ps.emission.enabled);
                Assert.IsFalse(ps.trails.enabled, "no trails"); Assert.IsFalse(ps.lights.enabled, "no particle lights");
                Assert.AreEqual(1, ps.textureSheetAnimation.spriteCount);
                Assert.AreEqual($"env01_64_v001_f{k + 1:000}", ps.textureSheetAnimation.GetSprite(0).name);
                var r = ps.GetComponent<ParticleSystemRenderer>();
                Assert.AreEqual("Sprite-Lit-Default", r.sharedMaterial.name, "normal alpha-blended sprite material");
                Assert.AreEqual(layer == SakuraPetalField.Far ? SakuraPetalField.SortFar : layer == SakuraPetalField.Near ? SakuraPetalField.SortNear : SakuraPetalField.SortFront, r.sortingOrder);
            }
            Assert.GreaterOrEqual(f.canopyPoints.Length, 50, "canopy points not baked by the builder");
            var tp = Object.FindFirstObjectByType<Kagura.Experiments.ToriiPass.ToriiPassController>();
            Assert.IsNotNull(tp);
            Assert.Less(tp.gateBack.sortingOrder, tp.characterRenderer.sortingOrder);
            Assert.Less(tp.characterRenderer.sortingOrder, SakuraPetalField.SortFront);
            Assert.Less(SakuraPetalField.SortFront, tp.gateFront.sortingOrder);
            Assert.Less(SakuraPetalField.SortFar, tp.characterRenderer.sortingOrder, "far layer behind the character");
            Assert.Greater(SakuraPetalField.SortFar, tp.gateBack.sortingOrder);
            Assert.Greater(SakuraPetalField.SortNear, tp.gateFront.sortingOrder, "near layer in front of gate_front");
            Assert.AreEqual(1.53f, tp.cam.orthographicSize, 1e-4f, "camera must stay the ToriiPass v005 camera");
            Assert.IsTrue(scene.path.EndsWith("ParticleArtLab_E_v001.unity"));
        }

        [Test]
        public void Settings_Json_RoundTrip_And_Clamp()
        {
            var s = new SakuraLabSettings { displayPx = 99f, emitRate = 3f, shape = 12 };
            s.wind.speed = -500f;
            var back = SakuraLabSettings.FromJson(s.ToJson());
            Assert.AreEqual(32f, back.displayPx); Assert.AreEqual(3f, back.emitRate); Assert.AreEqual(7, back.shape); Assert.AreEqual(-200f, back.wind.speed);
            var d = new SakuraLabSettings(); // round 2 defaults
            Assert.AreEqual(16f, d.displayPx); Assert.AreEqual(-65f, d.wind.speed); Assert.AreEqual(45f, d.fallMin); Assert.AreEqual(90f, d.fallMax);
            Assert.AreEqual(100f, d.rotSpeed); Assert.AreEqual(0.4f, d.groundFade); Assert.AreEqual(24f, d.emitJitter); Assert.AreEqual(-1, d.shape);
            Assert.AreEqual(1, d.emitMode); Assert.AreEqual(3f, d.emitRate); Assert.AreEqual(1.2f, d.ambientRate); Assert.AreEqual(0.25f, d.nearRate);
            Assert.AreEqual(0.3f, d.fadeIn); Assert.AreEqual(0.88f, d.nightTint); Assert.AreEqual(10f, d.groundBand);
            Assert.IsFalse(d.IsRound1Like);
            var r1 = SakuraLabSettings.Round1(); // round 1 as reviewed
            Assert.AreEqual(0, r1.emitMode); Assert.AreEqual(2f, r1.emitRate); Assert.AreEqual(0f, r1.ambientRate); Assert.AreEqual(0f, r1.nearRate);
            Assert.AreEqual(0f, r1.fadeIn); Assert.AreEqual(1f, r1.nightTint); Assert.AreEqual(0f, r1.groundBand); Assert.IsTrue(r1.IsRound1Like);
            Assert.AreEqual(16f, r1.displayPx); Assert.AreEqual(-65f, r1.wind.speed); Assert.AreEqual(24f, r1.emitJitter);
            var old = SakuraLabSettings.FromJson("{\"displayPx\":16,\"emitRate\":2}"); // round-1 preset file: new fields fall back to round 2 defaults
            Assert.AreEqual(2f, old.emitRate); Assert.AreEqual(1.2f, old.ambientRate);
        }

        [Test]
        public void Canopy_Points_Are_Blossom_Pixels_Of_Approved_Background()
        {
            var pts = ParticleArtLabBuilder.CanopyPoints();
            Assert.GreaterOrEqual(pts.Length, 200);
            var tex = new Texture2D(2, 2); tex.LoadImage(File.ReadAllBytes(ParticleArtLabPaths.ApprovedGateBack));
            foreach (var p in pts)
            {
                Assert.GreaterOrEqual(p.x, ParticleArtLabPaths.CanopyMinX); Assert.Less(p.y, ParticleArtLabPaths.CanopyMaxY);
                Assert.IsTrue(ParticleArtLabPaths.IsBlossom(tex.GetPixel((int)p.x, tex.height - 1 - (int)p.y)), $"({p.x},{p.y}) is not a blossom pixel");
            }
            Object.DestroyImmediate(tex);
            var sb = new System.Text.StringBuilder("# Canopy emit points (round 2)\n\n");
            sb.AppendLine($"- {pts.Length} points on an {ParticleArtLabPaths.CanopyGrid} px grid, x {pts.Min(v => v.x)}..{pts.Max(v => v.x)}, y {pts.Min(v => v.y)}..{pts.Max(v => v.y)} (art px, top-left)");
            sb.AppendLine($"- source: {ParticleArtLabPaths.ApprovedGateBack} (read only); rule a>200, r>150, r-g>45, b>g-10, r>b");
            File.WriteAllText(Path.Combine(EvidenceDir, "editmode_canopy_points.md"), sb.ToString());
        }
    }
}
