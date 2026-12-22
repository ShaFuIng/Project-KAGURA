using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Kagura.Experiments.ToriiPass;
using Kagura.Experiments.ToriiPass.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab.EditorTools
{
    /// <summary>
    /// Builds Assets/Kagura/Experiments/ParticleArtLab (re-runnable, never touches other experiments' files):
    /// 1. Reads the approved ENV-01 px64 manifest (approved=true) and checks the SHA-256 of the atlas and of the eight
    ///    single frames against approval.files_sha256; only the 256x128 atlas is copied (128 px candidates and source art
    ///    are never imported). Import: Sprite Multiple (8 cells from atlas_rect_xywh_bottom_left), Full Rect, centre pivot,
    ///    Point, no mipmaps, uncompressed, Alpha Is Transparency, PPU 100.
    /// 2. Opens the ToriiPass v005 scene (approved shrine_estate_v005, gate_back -> HiFi character -> gate_front, same
    ///    camera) and saves a copy as ParticleArtLab_E_v001.unity with the sakura field + panel added. The ToriiPass scene
    ///    file itself is not written. Not added to Build Settings.
    /// Batch: -executeMethod Kagura.Experiments.ParticleArtLab.EditorTools.ParticleArtLabBuilder.RunBatch
    /// </summary>
    public static class ParticleArtLabBuilder
    {
        public const string SpriteLitDefault = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";

        [MenuItem("Tools/Project KAGURA/Experiments/T05 Particle Art Lab/Build Scene (ENV-01 sakura, zone E)")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        public static void RunBatch()
        {
            int code = 0;
            try { Build(); }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        public class ApprovedFrame { public string name; public RectInt rect; }

        /// <summary>Verifies the approved manifest and files; returns the eight atlas rects (bottom-left origin).</summary>
        public static List<ApprovedFrame> VerifyApproved(string approvedDir = ParticleArtLabPaths.ApprovedDir)
        {
            var manifestPath = Path.Combine(approvedDir, "env01_64_v001.json");
            var text = File.ReadAllText(manifestPath);
            if (!Regex.IsMatch(text, "\"approved\"\\s*:\\s*true")) throw new InvalidOperationException("ENV-01 manifest is not approved");
            if (!Regex.IsMatch(text, "\"frame_size\"\\s*:\\s*\\[\\s*64\\s*,\\s*64\\s*\\]")) throw new InvalidOperationException("ENV-01 manifest is not the 64x64 version");
            var files = new List<string> { ParticleArtLabPaths.SheetFile };
            for (int i = 1; i <= ParticleArtLabPaths.ShapeCount; i++) files.Add($"env01_64_v001_f{i:000}.png");
            foreach (var f in files)
            {
                string want = ToriiPassSceneBuilder.ExpectedSha(text, f), got = ToriiPassSceneBuilder.Sha256(Path.Combine(approvedDir, f));
                if (got != want) throw new InvalidOperationException($"SHA-256 mismatch for approved {f}: {got} != {want}");
                Debug.Log($"[KAGURA][ParticleArtLab] {f} SHA-256 OK {want}");
            }
            var rects = Regex.Matches(text, "\"atlas_rect_xywh_bottom_left\"\\s*:\\s*\\[\\s*(\\d+)\\s*,\\s*(\\d+)\\s*,\\s*(\\d+)\\s*,\\s*(\\d+)\\s*\\]");
            if (rects.Count != ParticleArtLabPaths.ShapeCount) throw new InvalidOperationException($"expected 8 atlas rects, found {rects.Count}");
            var list = new List<ApprovedFrame>();
            for (int i = 0; i < rects.Count; i++)
            {
                var g = rects[i].Groups;
                list.Add(new ApprovedFrame
                {
                    name = $"env01_64_v001_f{i + 1:000}",
                    rect = new RectInt(int.Parse(g[1].Value), int.Parse(g[2].Value), int.Parse(g[3].Value), int.Parse(g[4].Value)),
                });
            }
            return list;
        }

        public static Sprite[] ImportSheet()
        {
            var frames = VerifyApproved();
            Directory.CreateDirectory(ParticleArtLabPaths.ArtDir);
            string src = Path.Combine(ParticleArtLabPaths.ApprovedDir, ParticleArtLabPaths.SheetFile);
            string dst = ParticleArtLabPaths.SheetAsset;
            string want = ToriiPassSceneBuilder.Sha256(src);
            if (!File.Exists(dst) || ToriiPassSceneBuilder.Sha256(dst) != want) File.Copy(src, dst, true);
            File.Copy(ParticleArtLabPaths.ApprovedManifest, ParticleArtLabPaths.ManifestAsset, true); // provenance (TextAsset)
            AssetDatabase.Refresh();
            AssetDatabase.ImportAsset(dst);

            var ti = (TextureImporter)AssetImporter.GetAtPath(dst);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Multiple;
            ti.spritePixelsPerUnit = 100f;
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            s.spriteGenerateFallbackPhysicsShape = false;
            ti.SetTextureSettings(s);
            ti.filterMode = FilterMode.Point;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.alphaIsTransparency = true;
            ti.sRGBTexture = true;
            ti.isReadable = true; // tests read the cells for the atlas-bleed check
            ti.maxTextureSize = 2048;
            ti.SaveAndReimport();

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var dp = factory.GetSpriteEditorDataProviderFromObject(ti);
            dp.InitSpriteEditorDataProvider();
            var old = dp.GetSpriteRects().ToDictionary(r => r.name, r => r.spriteID);
            var rects = frames.Select(f => new SpriteRect
            {
                name = f.name,
                rect = new Rect(f.rect.x, f.rect.y, f.rect.width, f.rect.height), // Unity sprite rects are bottom-left too
                alignment = SpriteAlignment.Center,
                pivot = new Vector2(0.5f, 0.5f),
                border = Vector4.zero,
                spriteID = old.TryGetValue(f.name, out var id) ? id : GUID.Generate(),
            }).ToArray();
            dp.SetSpriteRects(rects);
            var names = dp.GetDataProvider<ISpriteNameFileIdDataProvider>();
            names?.SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)).ToList());
            dp.Apply();
            ti.SaveAndReimport();

            var sprites = AssetDatabase.LoadAllAssetsAtPath(dst).OfType<Sprite>().OrderBy(x => x.name).ToArray();
            if (sprites.Length != ParticleArtLabPaths.ShapeCount) throw new InvalidOperationException($"expected 8 sprites, got {sprites.Length}");
            return sprites;
        }

        /// <summary>
        /// Round 2 tree source: blossom pixels of the approved zone E background (read from disk, never written), sampled on
        /// an 8 px grid inside the canopy window (x &gt;= 1100, y &lt; 460 art px). Returns art px, top-left origin.
        /// </summary>
        public static Vector2[] CanopyPoints(string path = ParticleArtLabPaths.ApprovedGateBack)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("approved zone E background not found (canopy source)", path);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!tex.LoadImage(File.ReadAllBytes(path), false)) throw new InvalidOperationException("cannot decode " + path);
                if (tex.width != ParticleArtLabPaths.ArtW || tex.height != ParticleArtLabPaths.ArtH)
                    throw new InvalidOperationException($"zone E background is {tex.width}x{tex.height}, expected {ParticleArtLabPaths.ArtW}x{ParticleArtLabPaths.ArtH}");
                var px = tex.GetPixels32();
                var list = new List<Vector2>();
                int g = ParticleArtLabPaths.CanopyGrid;
                for (int y = g / 2; y < ParticleArtLabPaths.CanopyMaxY; y += g)
                    for (int x = ParticleArtLabPaths.CanopyMinX + g / 2; x < ParticleArtLabPaths.ArtW; x += g)
                        if (ParticleArtLabPaths.IsBlossom(px[(tex.height - 1 - y) * tex.width + x])) list.Add(new Vector2(x, y));
                if (list.Count < 50) throw new InvalidOperationException($"canopy mask found only {list.Count} blossom points");
                Debug.Log($"[KAGURA][ParticleArtLab] canopy points {list.Count} (x {list.Min(v => v.x)}..{list.Max(v => v.x)}, y {list.Min(v => v.y)}..{list.Max(v => v.y)}) from {path} SHA-256 {ToriiPassSceneBuilder.Sha256(path)}");
                return list.ToArray();
            }
            finally { UnityEngine.Object.DestroyImmediate(tex); }
        }

        public static void Build()
        {
            var sprites = ImportSheet();
            var torii = ToriiPassPaths.V005;
            if (!File.Exists(torii.ScenePath))
                throw new InvalidOperationException("ToriiPass v005 scene missing: run Tools/Project KAGURA/Experiments/T05 Torii Pass/Build Test Scenes first.");
            var scene = EditorSceneManager.OpenScene(torii.ScenePath, OpenSceneMode.Single);
            var tp = UnityEngine.Object.FindFirstObjectByType<ToriiPassController>();
            if (tp == null) throw new InvalidOperationException("ToriiPassController not found in the v005 scene");
            tp.showPanel = false;                     // the lab panel replaces it; A/D still move the character
            tp.SetX(ParticleArtLabPaths.CharacterStationCanvasX);

            var root = new GameObject("ParticleArtLab_ENV01_Sakura");
            var field = root.AddComponent<SakuraPetalField>();
            field.cam = tp.cam;
            field.shapes = sprites;
            field.material = AssetDatabase.LoadAssetAtPath<Material>(SpriteLitDefault);
            if (field.material == null) throw new InvalidOperationException("Sprite-Lit-Default material not found");
            field.canopyPoints = CanopyPoints();
            field.EnsureSystems();
            var panel = root.AddComponent<ParticleArtLabPanel>();
            panel.field = field;

            Directory.CreateDirectory(Path.GetDirectoryName(ParticleArtLabPaths.ScenePath));
            Directory.CreateDirectory(ParticleArtLabPaths.PresetDir);
            if (!EditorSceneManager.SaveScene(scene, ParticleArtLabPaths.ScenePath))
                throw new InvalidOperationException("scene save failed");
            AssetDatabase.Refresh();
            Debug.Log($"[KAGURA][ParticleArtLab] Scene saved: {ParticleArtLabPaths.ScenePath} (ortho {tp.cam.orthographicSize}, 16 px = {field.WorldSize:0.000000} u @1080p)");
        }
    }
}
