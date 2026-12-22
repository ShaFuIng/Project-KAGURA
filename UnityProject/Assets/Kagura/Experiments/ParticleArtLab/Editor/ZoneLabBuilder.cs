using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// Round 3 scenes (re-runnable; the zone E lab scene and its art import are not rebuilt or rewritten here):
    /// A. ParticleArtLab_LeafTest_v001.unity: stand-alone ENV-02 leaf test. A copy of the ToriiPass v005 scene used only as
    ///    a backdrop, with a LeafField fed by hand-placed TEST clusters. No sakura field in it; nothing is added to the
    ///    zone E or zone C scenes for leaves.
    /// B. ParticleArtLab_C_v001.unity: zone C kagura plaza. Approved zone_C_v001 back / front / view + six masks (13 SHA-256
    ///    of the manifest checked), the same camera and character, sakura from the zone's own 1,150 canopy points, and the
    ///    mask / anchor diagnostics. Sorting: back 0, far petals 5, character 10, mid petals 15, front 20, near petals 25.
    /// Batch: -executeMethod Kagura.Experiments.ParticleArtLab.EditorTools.ZoneLabBuilder.RunBatch
    /// </summary>
    public static class ZoneLabBuilder
    {
        public sealed class SheetSpec
        {
            public string approvedDir, manifestName, sheetFile, artDir, framePrefix, label;
            /// <summary>true = unapproved candidate imported for comparison only (manifest must say approved:false).</summary>
            public bool candidate;
            public string SheetAsset => artDir + "/" + sheetFile;
        }

        public static readonly SheetSpec Leaves = new SheetSpec
        {
            approvedDir = ParticleArtLabPaths.LeafApprovedDir, manifestName = ParticleArtLabPaths.LeafManifestName,
            sheetFile = ParticleArtLabPaths.LeafSheetFile, artDir = ParticleArtLabPaths.LeafArtDir, framePrefix = "env02_64_v001_f", label = "ENV-02",
        };

        public static readonly SheetSpec LeavesV002Candidate = new SheetSpec
        {
            approvedDir = ParticleArtLabPaths.LeafV002CandidateDir, manifestName = ParticleArtLabPaths.LeafV002ManifestName,
            sheetFile = ParticleArtLabPaths.LeafV002SheetFile, artDir = ParticleArtLabPaths.LeafV002ArtDir, framePrefix = "env02_64_v002_f", label = "ENV-02 v002 candidate", candidate = true,
        };

        public static readonly SheetSpec LeavesV003Candidate = new SheetSpec
        {
            approvedDir = ParticleArtLabPaths.LeafV003CandidateDir, manifestName = ParticleArtLabPaths.LeafV003ManifestName,
            sheetFile = ParticleArtLabPaths.LeafV003SheetFile, artDir = ParticleArtLabPaths.LeafV003ArtDir, framePrefix = "env02_64_v003_f", label = "ENV-02 v003 candidate", candidate = true,
        };

        [MenuItem("Tools/Project KAGURA/Experiments/T05 Particle Art Lab/Import ENV-02 v003 CANDIDATE sheet (comparison only)")]
        public static void ImportLeafV003Menu() { ImportSheet(LeavesV003Candidate); }

        [MenuItem("Tools/Project KAGURA/Experiments/T05 Particle Art Lab/Build Zone D Scene (forest approach)")]
        public static void BuildZoneDMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildZoneD();
        }

        /// <summary>Batch entry for the v003 / zone D round: imports the v003 candidate atlas (comparison only) and builds the
        /// zone D scene. The E, C and leaf test scenes, the v001 / v002 imports and every default stay untouched.</summary>
        public static void RunZoneDBatch()
        {
            int code = 0;
            try
            {
                var s = ImportSheet(LeavesV003Candidate);
                Debug.Log($"[KAGURA][ParticleArtLab] ENV-02 v003 CANDIDATE imported for comparison only: {s.Length} sprites at {ParticleArtLabPaths.LeafV003SheetAsset}");
                BuildZoneD();
            }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        [MenuItem("Tools/Project KAGURA/Experiments/T05 Particle Art Lab/Import ENV-02 v002 CANDIDATE sheet (comparison only)")]
        public static void ImportLeafV002Menu() { ImportSheet(LeavesV002Candidate); }

        /// <summary>Batch entry: imports only the v002 candidate atlas. Scenes, the v001 import and every default stay untouched.</summary>
        public static void ImportLeafV002Batch()
        {
            int code = 0;
            try { var s = ImportSheet(LeavesV002Candidate); Debug.Log($"[KAGURA][ParticleArtLab] ENV-02 v002 CANDIDATE imported for comparison only: {s.Length} sprites at {ParticleArtLabPaths.LeafV002SheetAsset}"); }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        static string ManifestSha(string text, string file)
        {
            var m = Regex.Match(text, "\"" + Regex.Escape(file) + "\"\\s*:\\s*\"([0-9a-f]{64})\"");
            if (!m.Success) throw new InvalidOperationException("No SHA-256 for " + file + " in manifest");
            return m.Groups[1].Value;
        }

        /// <summary>Hand-placed TEST clusters for the stand-alone leaf scene (art px). Three sit on the broadleaf foliage of
        /// the left tree of the E backdrop, three are spread along the top so leaves cross the sky, city and pillars too.
        /// They are a motion / readability test, not a zone emitter.</summary>
        public static readonly Vector2[] LeafTestClusters =
        {
            new Vector2(212, 145), new Vector2(408, 195), new Vector2(442, 280),
            new Vector2(900, 40), new Vector2(1200, 60), new Vector2(1500, 40),
        };

        [MenuItem("Tools/Project KAGURA/Experiments/T05 Particle Art Lab/Build Leaf Test Scene (ENV-02, stand-alone)")]
        public static void BuildLeafMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildLeafTest();
        }

        [MenuItem("Tools/Project KAGURA/Experiments/T05 Particle Art Lab/Build Zone C Scene (kagura plaza)")]
        public static void BuildZoneCMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildZoneC();
        }

        public static void RunBatch()
        {
            int code = 0;
            try { BuildLeafTest(); BuildZoneC(); }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        // ------------------------------------------------------------------ approved particle sheet (generic)
        public static List<ParticleArtLabBuilder.ApprovedFrame> VerifySheet(SheetSpec spec)
        {
            var text = File.ReadAllText(Path.Combine(spec.approvedDir, spec.manifestName));
            bool approved = Regex.IsMatch(text, "\"approved\"\\s*:\\s*true");
            if (!spec.candidate && !approved) throw new InvalidOperationException(spec.label + " manifest is not approved");
            if (spec.candidate && approved) throw new InvalidOperationException(spec.label + " is flagged as a candidate but its manifest says approved: use the approved import path instead");
            if (!Regex.IsMatch(text, "\"frame_size\"\\s*:\\s*\\[\\s*64\\s*,\\s*64\\s*\\]")) throw new InvalidOperationException(spec.label + " manifest is not the 64x64 version");
            var files = new List<string> { spec.sheetFile };
            for (int i = 1; i <= ParticleArtLabPaths.ShapeCount; i++) files.Add($"{spec.framePrefix}{i:000}.png");
            foreach (var f in files)
            {
                string want = spec.candidate ? ManifestSha(text, f) : ToriiPassSceneBuilder.ExpectedSha(text, f), got = ToriiPassSceneBuilder.Sha256(Path.Combine(spec.approvedDir, f));
                if (got != want) throw new InvalidOperationException($"SHA-256 mismatch for {spec.label} {f}: {got} != {want}");
                Debug.Log($"[KAGURA][ParticleArtLab] {f} SHA-256 OK {want}");
            }
            var rects = Regex.Matches(text, "\"atlas_rect_xywh_bottom_left\"\\s*:\\s*\\[\\s*(\\d+)\\s*,\\s*(\\d+)\\s*,\\s*(\\d+)\\s*,\\s*(\\d+)\\s*\\]");
            if (rects.Count != ParticleArtLabPaths.ShapeCount) throw new InvalidOperationException($"expected 8 atlas rects, found {rects.Count}");
            var list = new List<ParticleArtLabBuilder.ApprovedFrame>();
            for (int i = 0; i < rects.Count; i++)
            {
                var g = rects[i].Groups;
                list.Add(new ParticleArtLabBuilder.ApprovedFrame
                {
                    name = $"{spec.framePrefix}{i + 1:000}",
                    rect = new RectInt(int.Parse(g[1].Value), int.Parse(g[2].Value), int.Parse(g[3].Value), int.Parse(g[4].Value)),
                });
            }
            return list;
        }

        /// <summary>Copies only the approved 256x128 atlas (+ manifest for provenance) and slices it: Sprite Multiple, Full Rect,
        /// centre pivot, Point, no mipmaps, uncompressed, Alpha Is Transparency, PPU 100.</summary>
        public static Sprite[] ImportSheet(SheetSpec spec)
        {
            var frames = VerifySheet(spec);
            Directory.CreateDirectory(spec.artDir);
            string src = Path.Combine(spec.approvedDir, spec.sheetFile), dst = spec.SheetAsset;
            string want = ToriiPassSceneBuilder.Sha256(src);
            if (!File.Exists(dst) || ToriiPassSceneBuilder.Sha256(dst) != want) File.Copy(src, dst, true);
            File.Copy(Path.Combine(spec.approvedDir, spec.manifestName), spec.artDir + "/" + spec.manifestName, true);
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
            ti.isReadable = true;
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
                rect = new Rect(f.rect.x, f.rect.y, f.rect.width, f.rect.height),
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

        /// <summary>The already imported ENV-01 sprites (zone E import is left untouched); imports only if the lab was never built.</summary>
        static Sprite[] SakuraSprites()
        {
            var sprites = AssetDatabase.LoadAllAssetsAtPath(ParticleArtLabPaths.SheetAsset).OfType<Sprite>().OrderBy(x => x.name).ToArray();
            if (sprites.Length == ParticleArtLabPaths.ShapeCount) { ParticleArtLabBuilder.VerifyApproved(); return sprites; }
            return ParticleArtLabBuilder.ImportSheet();
        }

        /// <summary>The already imported approved ENV-02 v001 sprites (no re-import when present, so the leaf test scene's
        /// import is not touched); imports only if the leaf scene was never built.</summary>
        static Sprite[] LeafSprites()
        {
            var sprites = AssetDatabase.LoadAllAssetsAtPath(ParticleArtLabPaths.LeafSheetAsset).OfType<Sprite>().OrderBy(x => x.name).ToArray();
            if (sprites.Length == ParticleArtLabPaths.ShapeCount) { VerifySheet(Leaves); return sprites; }
            return ImportSheet(Leaves);
        }

        static Material Lit()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(ParticleArtLabBuilder.SpriteLitDefault);
            if (m == null) throw new InvalidOperationException("Sprite-Lit-Default material not found");
            return m;
        }

        static ToriiPassController OpenBackdropScene()
        {
            var torii = ToriiPassPaths.V005;
            if (!File.Exists(torii.ScenePath))
                throw new InvalidOperationException("ToriiPass v005 scene missing: run Tools/Project KAGURA/Experiments/T05 Torii Pass/Build Test Scenes first.");
            EditorSceneManager.OpenScene(torii.ScenePath, OpenSceneMode.Single);
            var tp = UnityEngine.Object.FindFirstObjectByType<ToriiPassController>();
            if (tp == null) throw new InvalidOperationException("ToriiPassController not found in the v005 scene");
            return tp;
        }

        // ------------------------------------------------------------------ hand-off spawn weights
        public sealed class LeafWeights { public float[] share = new float[3], px = new float[3], weight = new float[24]; public float rateA, rateD, gustGap; public int gustMin, gustMax; }

        /// <summary>Reads spawn_weights.json (layers in file order far / mid / near).</summary>
        public static LeafWeights ReadLeafWeights(string path = ParticleArtLabPaths.LeafWeightsFile)
        {
            var text = File.ReadAllText(path);
            var ms = Regex.Matches(text, "\"name\"\\s*:\\s*\"(\\w+)\"\\s*,\\s*\"px\"\\s*:\\s*([\\d.]+)\\s*,\\s*\"share_pct\"\\s*:\\s*([\\d.]+)\\s*,\\s*\"frame_pct\"\\s*:\\s*\\[([^\\]]*)\\]");
            if (ms.Count != 3) throw new InvalidOperationException($"spawn_weights.json: expected 3 layers, found {ms.Count}");
            var w = new LeafWeights();
            string[] order = { "far", "mid", "near" };
            for (int i = 0; i < 3; i++)
            {
                if (ms[i].Groups[1].Value != order[i]) throw new InvalidOperationException("spawn_weights.json: layer order is not far / mid / near");
                w.px[i] = float.Parse(ms[i].Groups[2].Value, CultureInfo.InvariantCulture);
                w.share[i] = float.Parse(ms[i].Groups[3].Value, CultureInfo.InvariantCulture);
                var nums = ms[i].Groups[4].Value.Split(',').Select(v => float.Parse(v.Trim(), CultureInfo.InvariantCulture)).ToArray();
                if (nums.Length != 8) throw new InvalidOperationException("spawn_weights.json: frame_pct needs 8 values");
                Array.Copy(nums, 0, w.weight, i * 8, 8);
            }
            float Num(string pattern, float def) { var m = Regex.Match(text, pattern); return m.Success ? float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : def; }
            w.rateA = Num("\"A\"\\s*:\\s*([\\d.]+)", 0.45f);
            w.rateD = Num("\"D\"\\s*:\\s*([\\d.]+)", 0.65f);
            w.gustGap = Num("\"gust_min_gap_s\"\\s*:\\s*([\\d.]+)", 8f);
            var g = Regex.Match(text, "\"gust_extra_count_range\"\\s*:\\s*\\[\\s*(\\d+)\\s*,\\s*(\\d+)\\s*\\]");
            w.gustMin = g.Success ? int.Parse(g.Groups[1].Value) : 1; w.gustMax = g.Success ? int.Parse(g.Groups[2].Value) : 3;
            return w;
        }

        public static void ApplyWeights(LeafLabSettings s, LeafWeights w)
        {
            s.layerShare = new LeafLabSettings().layerShare; /* hand-off share (w.share 25/70/5) read and reported only; lab baseline 20/70/10 = user decision 2026-12-17 */ s.layerPx = new LeafLabSettings().layerPx; /* hand-off px (w.px 12/16/24) is read and reported only; lab baseline 24/32/48 = user decision 2026-12-17 */ s.shapeWeight = (float[])w.weight.Clone();
            s.gustExtraMin = w.gustMin; s.gustExtraMax = w.gustMax; s.gustMinGap = w.gustGap;
            s.Clamp();
        }

        // ------------------------------------------------------------------ A. stand-alone leaf test scene
        public static void BuildLeafTest()
        {
            var sprites = ImportSheet(Leaves);
            var weights = ReadLeafWeights();
            var tp = OpenBackdropScene();
            tp.showPanel = false;
            tp.SetX(ParticleArtLabPaths.CharacterStationCanvasX);

            var root = new GameObject("ParticleArtLab_ENV02_Leaves_TEST");
            var field = root.AddComponent<LeafField>();
            field.cam = tp.cam;
            field.shapes = sprites;
            field.material = Lit();
            field.emitPoints = (Vector2[])LeafTestClusters.Clone();
            field.testClusters = true;
            ApplyWeights(field.settings, weights);
            field.settings.rate = LeafLabSettings.DefaultRate; // lab baseline 1.3 / s (user 2026-12-17); hand-off start values D 0.65 / A 0.45 are read and reported only
            field.EnsureSystems();
            var panel = root.AddComponent<LeafLabPanel>();
            panel.field = field;
            panel.zoneLabel = "stand-alone test on the E backdrop";

            Directory.CreateDirectory(Path.GetDirectoryName(ParticleArtLabPaths.LeafScenePath));
            if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ParticleArtLabPaths.LeafScenePath)) throw new InvalidOperationException("leaf scene save failed");
            AssetDatabase.Refresh();
            Debug.Log($"[KAGURA][ParticleArtLab] Leaf test scene saved: {ParticleArtLabPaths.LeafScenePath} (rate {field.settings.rate}/s, shares {string.Join("/", weights.share)}, px {string.Join("/", weights.px)})");
        }

        // ------------------------------------------------------------------ B. zone C
        public static string[] ZoneCFiles()
        {
            var list = new List<string> { ParticleArtLabPaths.ZoneCBack, ParticleArtLabPaths.ZoneCFront, ParticleArtLabPaths.ZoneCView, "review.png", "anchors_C.json", "canopy_points.csv", "layers.json" };
            list.AddRange(ParticleArtLabPaths.ZoneCMasks.Select(m => $"mask_{m}.png"));
            return list.ToArray();
        }

        /// <summary>Checks approved=true and the 13 SHA-256 of manifest.json against the files on disk.</summary>
        public static void VerifyZoneC(string dir = ParticleArtLabPaths.ZoneCApprovedDir)
        {
            var manifest = File.ReadAllText(Path.Combine(dir, "manifest.json"));
            var files = ZoneCFiles();
            if (files.Length != 13) throw new InvalidOperationException("zone C file list should have 13 entries");
            foreach (var f in files)
            {
                string want = ToriiPassSceneBuilder.ExpectedSha(manifest, f), got = ToriiPassSceneBuilder.Sha256(Path.Combine(dir, f));
                if (got != want) throw new InvalidOperationException($"SHA-256 mismatch for approved zone C {f}: {got} != {want}");
                Debug.Log($"[KAGURA][ParticleArtLab] zone C {f} SHA-256 OK {want}");
            }
        }

        public static Vector2[] ReadPointsCsv(string path)
        {
            var list = new List<Vector2>();
            foreach (var line in File.ReadAllLines(path).Skip(1))
            {
                var parts = line.Split(',');
                if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[0])) continue;
                list.Add(new Vector2(float.Parse(parts[0].Trim(), CultureInfo.InvariantCulture), float.Parse(parts[1].Trim(), CultureInfo.InvariantCulture)));
            }
            return list.ToArray();
        }

        /// <summary>All numbers of the JSON array stored under key (nested arrays flattened), e.g. "drip": [[86,344],[259,351]].</summary>
        public static float[] JsonNumbers(string json, string key)
        {
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\[");
            if (!m.Success) return new float[0];
            int start = m.Index + m.Length, depth = 1, i = start;
            for (; i < json.Length && depth > 0; i++) { if (json[i] == '[') depth++; else if (json[i] == ']') depth--; }
            var body = json.Substring(start, i - 1 - start);
            return Regex.Matches(body, "-?\\d+(\\.\\d+)?").Cast<Match>().Select(x => float.Parse(x.Value, CultureInfo.InvariantCulture)).ToArray();
        }

        static Vector2[] Pairs(float[] n) { var r = new Vector2[n.Length / 2]; for (int i = 0; i < r.Length; i++) r[i] = new Vector2(n[2 * i], n[2 * i + 1]); return r; }

        static Sprite ImportZoneImage(string path, bool readable)
        {
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = ParticleArtLabPaths.ArtPerUnit; // 1632 px = 5.44 units, same as zone E
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = new Vector2(0f, 1f); // top-left = art origin
            s.spriteGenerateFallbackPhysicsShape = false;
            ti.SetTextureSettings(s);
            ti.filterMode = FilterMode.Point;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.alphaIsTransparency = false;
            ti.sRGBTexture = true;
            ti.maxTextureSize = 2048;
            ti.isReadable = readable;
            ti.SaveAndReimport();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new InvalidOperationException("sprite import failed: " + path);
            if (sprite.texture.width != ParticleArtLabPaths.ArtW || sprite.texture.height != ParticleArtLabPaths.ArtH)
                throw new InvalidOperationException($"{path} is {sprite.texture.width}x{sprite.texture.height}, expected 1632x918");
            return sprite;
        }

        public static void BuildZoneC()
        {
            string src = ParticleArtLabPaths.ZoneCApprovedDir, art = ParticleArtLabPaths.ZoneCArtDir;
            VerifyZoneC();
            Directory.CreateDirectory(art);
            // review.png is review-only and is not imported; everything else is copied unchanged
            var copy = ZoneCFiles().Where(f => f != "review.png").Concat(new[] { "manifest.json" });
            foreach (var f in copy)
            {
                string a = Path.Combine(src, f), b = art + "/" + f;
                if (!File.Exists(b) || ToriiPassSceneBuilder.Sha256(b) != ToriiPassSceneBuilder.Sha256(a)) File.Copy(a, b, true);
            }
            AssetDatabase.Refresh();
            var back = ImportZoneImage(art + "/" + ParticleArtLabPaths.ZoneCBack, false);
            var front = ImportZoneImage(art + "/" + ParticleArtLabPaths.ZoneCFront, false);
            var view = ImportZoneImage(art + "/" + ParticleArtLabPaths.ZoneCView, false);
            var masks = ParticleArtLabPaths.ZoneCMasks.Select(m => ImportZoneImage($"{art}/mask_{m}.png", true)).ToArray();

            var anchors = File.ReadAllText(Path.Combine(src, "anchors_C.json"));
            var points = ReadPointsCsv(Path.Combine(src, "canopy_points.csv"));
            int expectCount = int.Parse(Regex.Match(anchors, "\"emit_count\"\\s*:\\s*(\\d+)").Groups[1].Value);
            if (points.Length != expectCount) throw new InvalidOperationException($"canopy_points.csv has {points.Length} points, anchors say {expectCount}");
            var canopyPx = masks[0].texture.GetPixels32();
            foreach (var p in points)
                if (canopyPx[(ParticleArtLabPaths.ArtH - 1 - (int)p.y) * ParticleArtLabPaths.ArtW + (int)p.x].a != 255)
                    throw new InvalidOperationException($"canopy point ({p.x},{p.y}) is outside mask_canopy");
            float groundY = int.Parse(Regex.Match(anchors, "\"ground_y\"\\s*:\\s*(\\d+)").Groups[1].Value);
            var stations = JsonNumbers(anchors, "suggested_x").Select(v => (int)v).ToArray();

            var tp = OpenBackdropScene();
            // repurpose the torii layers: same objects, zone C art and the hand-off sorting (back 0, character 10, front 20)
            tp.gateBack.sprite = back; tp.gateBack.sortingOrder = 0; tp.gateBack.name = "zoneC_back_l00";
            tp.gateFront.sprite = front; tp.gateFront.sortingOrder = 20; tp.gateFront.name = "zoneC_front_l20";
            tp.gateFront.maskInteraction = SpriteMaskInteraction.None;
            if (tp.gateFrontFaded != null) { tp.gateFrontFaded.sprite = front; tp.gateFrontFaded.sortingOrder = 21; tp.gateFrontFaded.enabled = false; tp.gateFrontFaded.name = "zoneC_front_overlapFade_UNUSED"; }
            if (tp.gateView != null) { tp.gateView.sprite = view; tp.gateView.sortingOrder = 200; tp.gateView.color = Color.white; tp.gateView.enabled = false; tp.gateView.name = "zoneC_view_REFERENCE_ONLY"; }
            if (tp.gateBack.transform.parent != null) tp.gateBack.transform.parent.name = "Zone_C_v001";
            if (tp.characterMask != null) tp.characterMask.enabled = false;
            tp.characterRenderer.sortingOrder = 10;
            tp.showPanel = false;
            tp.enabled = false; // its 150..350 canvas clamp and panel are torii-specific; LabStage places the character

            var stage = new GameObject("LabStage_C").AddComponent<LabStage>();
            stage.zoneId = "C";
            stage.cam = tp.cam; stage.character = tp.character; stage.characterRenderer = tp.characterRenderer;
            stage.back = tp.gateBack; stage.front = tp.gateFront; stage.viewReference = tp.gateView;
            stage.footOffsetSrcPx = tp.footOffsetSrcPx;
            stage.groundY = groundY;
            stage.stations = stations;
            stage.characterX = stations.Length > 1 ? stations[1] : 816;
            stage.ApplyPosition();

            var root = new GameObject("ParticleArtLab_ENV01_Sakura_ZoneC");
            var field = root.AddComponent<SakuraPetalField>();
            field.cam = tp.cam;
            field.shapes = SakuraSprites();
            field.material = Lit();
            field.canopyPoints = points;               // the zone's own 1,150 points; the E zone's 456 are not used here
            field.sortFar = 5; field.sortBehind = 5; field.sortMid = 15; field.sortNear = 25;
            field.groundY = groundY;
            field.farGroundY = 718f;                   // first row of mask_wet = back edge of the wet stone floor
            field.EnsureSystems();
            var panel = root.AddComponent<ParticleArtLabPanel>();
            panel.field = field;
            panel.zoneLabel = "C kagura plaza v001";

            var diagGo = new GameObject("ZoneDiagnostics_C");
            var diag = diagGo.AddComponent<ZoneDiagnostics>();
            diag.zoneId = "C";
            diag.stage = stage;
            diag.maskNames = (string[])ParticleArtLabPaths.ZoneCMasks.Clone();
            diag.maskTextures = masks.Select(m => m.texture).ToArray();
            diag.show = new bool[masks.Length];
            diag.overlays = new SpriteRenderer[masks.Length];
            var lit = Lit();
            for (int i = 0; i < masks.Length; i++)
            {
                var go = new GameObject("DIAG_mask_" + diag.maskNames[i]);
                go.transform.SetParent(diagGo.transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = masks[i]; sr.sharedMaterial = lit;
                sr.color = ZoneDiagnostics.MaskColors[i];
                sr.sortingOrder = ZoneDiagnostics.OverlaySort + i;
                sr.enabled = false;
                diag.overlays[i] = sr;
            }
            diag.emit = Pairs(JsonNumbers(anchors, "emit"));
            diag.drip = Pairs(JsonNumbers(anchors, "drip"));
            diag.impact = Pairs(JsonNumbers(anchors, "impact"));
            diag.lights = Pairs(JsonNumbers(anchors, "lights"));
            var sh = JsonNumbers(anchors, "shelter");
            diag.shelterRects = Enumerable.Range(0, sh.Length / 4).Select(i => new Vector4(sh[4 * i], sh[4 * i + 1], sh[4 * i + 2], sh[4 * i + 3])).ToArray();
            diag.canopyPointCount = points.Length;

            Directory.CreateDirectory(Path.GetDirectoryName(ParticleArtLabPaths.ZoneCScenePath));
            if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ParticleArtLabPaths.ZoneCScenePath)) throw new InvalidOperationException("zone C scene save failed");
            AssetDatabase.Refresh();
            Debug.Log($"[KAGURA][ParticleArtLab] Zone C scene saved: {ParticleArtLabPaths.ZoneCScenePath} (canopy points {points.Length}, stations {string.Join(",", stations)}, ground {groundY}, drip {diag.drip.Length}, impact {diag.impact.Length}, lights {diag.lights.Length}, shelter rects {diag.shelterRects.Length})");
        }

        // ------------------------------------------------------------------ C. zone D forest approach
        /// <summary>The 16 files listed in the zone D manifest's files_sha256 (manifest.json itself excluded).</summary>
        public static string[] ZoneDFiles()
        {
            var list = new List<string> { ParticleArtLabPaths.ZoneDBack, ParticleArtLabPaths.ZoneDFront, ParticleArtLabPaths.ZoneDView, "review.png", "basin_review.png",
                "anchors_D.json", "canopy_points.csv", "layers.json", "HANDOFF.md" };
            list.AddRange(ParticleArtLabPaths.ZoneDMasks.Select(m => $"mask_{m}.png"));
            return list.ToArray();
        }

        /// <summary>Checks approved=true in manifest.json (the approval record; anchors_D.json keeps its original approved:false
        /// flag by design) and the 16 SHA-256 against the files on disk.</summary>
        public static void VerifyZoneD(string dir = ParticleArtLabPaths.ZoneDApprovedDir)
        {
            var manifest = File.ReadAllText(Path.Combine(dir, "manifest.json"));
            if (!Regex.IsMatch(manifest, "\"approved\"\\s*:\\s*true")) throw new InvalidOperationException("zone D manifest.json is not approved");
            var files = ZoneDFiles();
            if (files.Length != 16) throw new InvalidOperationException("zone D file list should have 16 entries");
            foreach (var f in files)
            {
                string want = ManifestSha(manifest, f), got = ToriiPassSceneBuilder.Sha256(Path.Combine(dir, f));
                if (got != want) throw new InvalidOperationException($"SHA-256 mismatch for approved zone D {f}: {got} != {want}");
                Debug.Log($"[KAGURA][ParticleArtLab] zone D {f} SHA-256 OK {want}");
            }
        }

        public static void BuildZoneD()
        {
            string src = ParticleArtLabPaths.ZoneDApprovedDir, art = ParticleArtLabPaths.ZoneDArtDir;
            VerifyZoneD();
            Directory.CreateDirectory(art);
            // review.png / basin_review.png are review-only and are not imported; everything else is copied unchanged
            var copy = ZoneDFiles().Where(f => f != "review.png" && f != "basin_review.png").Concat(new[] { "manifest.json" });
            foreach (var f in copy)
            {
                string a = Path.Combine(src, f), b = art + "/" + f;
                if (!File.Exists(b) || ToriiPassSceneBuilder.Sha256(b) != ToriiPassSceneBuilder.Sha256(a)) File.Copy(a, b, true);
            }
            AssetDatabase.Refresh();
            var back = ImportZoneImage(art + "/" + ParticleArtLabPaths.ZoneDBack, false);
            var front = ImportZoneImage(art + "/" + ParticleArtLabPaths.ZoneDFront, false);
            var view = ImportZoneImage(art + "/" + ParticleArtLabPaths.ZoneDView, false);
            var masks = ParticleArtLabPaths.ZoneDMasks.Select(m => ImportZoneImage($"{art}/mask_{m}.png", true)).ToArray();

            var anchors = File.ReadAllText(Path.Combine(src, "anchors_D.json"));
            var points = ReadPointsCsv(Path.Combine(src, "canopy_points.csv"));
            int expectCount = int.Parse(Regex.Match(anchors, "\"emit_count\"\\s*:\\s*(\\d+)").Groups[1].Value);
            if (points.Length != expectCount) throw new InvalidOperationException($"canopy_points.csv has {points.Length} points, anchors say {expectCount}");
            var canopyPx = masks[0].texture.GetPixels32();
            foreach (var p in points)
                if (canopyPx[(ParticleArtLabPaths.ArtH - 1 - (int)p.y) * ParticleArtLabPaths.ArtW + (int)p.x].a != 255)
                    throw new InvalidOperationException($"canopy point ({p.x},{p.y}) is outside mask_canopy");
            float groundY = int.Parse(Regex.Match(anchors, "\"ground_y\"\\s*:\\s*(\\d+)").Groups[1].Value);
            var stations = JsonNumbers(anchors, "suggested_x").Select(v => (int)v).ToArray();

            var tp = OpenBackdropScene();
            // repurpose the torii layers: same objects, zone D art and the hand-off sorting (back 0, character 10, front 20)
            tp.gateBack.sprite = back; tp.gateBack.sortingOrder = 0; tp.gateBack.name = "zoneD_back_l00";
            tp.gateFront.sprite = front; tp.gateFront.sortingOrder = 20; tp.gateFront.name = "zoneD_front_l20";
            tp.gateFront.maskInteraction = SpriteMaskInteraction.None;
            if (tp.gateFrontFaded != null) { tp.gateFrontFaded.sprite = front; tp.gateFrontFaded.sortingOrder = 21; tp.gateFrontFaded.enabled = false; tp.gateFrontFaded.name = "zoneD_front_overlapFade_UNUSED"; }
            if (tp.gateView != null) { tp.gateView.sprite = view; tp.gateView.sortingOrder = 200; tp.gateView.color = Color.white; tp.gateView.enabled = false; tp.gateView.name = "zoneD_view_REFERENCE_ONLY"; }
            if (tp.gateBack.transform.parent != null) tp.gateBack.transform.parent.name = "Zone_D_v001";
            if (tp.characterMask != null) tp.characterMask.enabled = false;
            tp.characterRenderer.sortingOrder = 10;
            tp.showPanel = false;
            tp.enabled = false;

            var stage = new GameObject("LabStage_D").AddComponent<LabStage>();
            stage.zoneId = "D";
            stage.cam = tp.cam; stage.character = tp.character; stage.characterRenderer = tp.characterRenderer;
            stage.back = tp.gateBack; stage.front = tp.gateFront; stage.viewReference = tp.gateView;
            stage.footOffsetSrcPx = tp.footOffsetSrcPx;
            stage.groundY = groundY;
            stage.stations = stations;
            stage.characterX = stations.Length > 1 ? stations[1] : 800;
            stage.ApplyPosition();

            // ENV-02 leaves from the zone's own 127 broadleaf points (five clusters share one rate); approved v001 sprites.
            // Zone D rules: no ginkgo (04) and no three-lobed leaf (07) in normal mode (weights renormalised by LeafLabSettings),
            // no sakura field, nothing emitted from cedar trunks, rocks or the shrine roof (only canopy points are used).
            var root = new GameObject("ParticleArtLab_ENV02_Leaves_ZoneD");
            var field = root.AddComponent<LeafField>();
            field.cam = tp.cam;
            field.shapes = LeafSprites();
            field.material = Lit();
            field.emitPoints = points;
            field.testClusters = false;
            ApplyWeights(field.settings, ReadLeafWeights());
            field.settings.rate = LeafLabSettings.DefaultRate; // D 1.3 / s (user 2026-12-17)
            field.settings.enableGinkgo = false;
            field.settings.enableThreeLobed = false;
            field.sortFar = 5; field.sortBehind = 5; field.sortMid = 15; field.sortNear = 25;
            field.groundY = groundY;
            field.farGroundY = ParticleArtLabPaths.ZoneDBackEdgeY; // first row of mask_wet = back edge of the stone road
            field.EnsureSystems();
            var panel = root.AddComponent<LeafLabPanel>();
            panel.field = field;
            panel.zoneLabel = "D forest approach v001";

            var diagGo = new GameObject("ZoneDiagnostics_D");
            var diag = diagGo.AddComponent<ZoneDiagnostics>();
            diag.zoneId = "D";
            diag.stage = stage;
            diag.maskNames = (string[])ParticleArtLabPaths.ZoneDMasks.Clone();
            diag.maskTextures = masks.Select(m => m.texture).ToArray();
            diag.show = new bool[masks.Length];
            diag.overlays = new SpriteRenderer[masks.Length];
            var lit = Lit();
            for (int i = 0; i < masks.Length; i++)
            {
                var go = new GameObject("DIAG_mask_" + diag.maskNames[i]);
                go.transform.SetParent(diagGo.transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = masks[i]; sr.sharedMaterial = lit;
                sr.color = ZoneDiagnostics.MaskColors[i];
                sr.sortingOrder = ZoneDiagnostics.OverlaySort + i;
                sr.enabled = false;
                diag.overlays[i] = sr;
            }
            diag.emit = Pairs(JsonNumbers(anchors, "emit"));
            diag.drip = Pairs(JsonNumbers(anchors, "drip"));
            diag.impact = Pairs(JsonNumbers(anchors, "impact"));
            diag.lights = Pairs(JsonNumbers(anchors, "lights"));
            diag.basinCenters = Pairs(JsonNumbers(anchors, "basin_centers"));
            var sh = JsonNumbers(anchors, "shelter");
            diag.shelterRects = Enumerable.Range(0, sh.Length / 4).Select(i => new Vector4(sh[4 * i], sh[4 * i + 1], sh[4 * i + 2], sh[4 * i + 3])).ToArray();
            diag.canopyPointCount = points.Length;

            Directory.CreateDirectory(Path.GetDirectoryName(ParticleArtLabPaths.ZoneDScenePath));
            if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ParticleArtLabPaths.ZoneDScenePath)) throw new InvalidOperationException("zone D scene save failed");
            AssetDatabase.Refresh();
            Debug.Log($"[KAGURA][ParticleArtLab] Zone D scene saved: {ParticleArtLabPaths.ZoneDScenePath} (canopy points {points.Length}, stations {string.Join(",", stations)}, ground {groundY}, drip {diag.drip.Length}, impact {diag.impact.Length}, basin centres {diag.basinCenters.Length}, lights {diag.lights.Length}, shelter rects {diag.shelterRects.Length})");
        }

        // ------------------------------------------------------------------ approved static zones A / B / F
        public sealed class StaticZone
        {
            public string id, scenePath, approvedDir, artDir, back, front, label;
            public string[] masks;
            public float maxX = ParticleArtLabPaths.ArtW - 60f;
        }

        public static StaticZone ZoneA => new StaticZone { id = "A", label = "A main hall and stone stairs v001 (static)", scenePath = ParticleArtLabPaths.ZoneAScenePath,
            approvedDir = "../ArtSource/Approved/Environment/zone_A_v001", artDir = ParticleArtLabPaths.Root + "/Art/zone_A_v001",
            back = "zonea_l00_back_v001.png", front = "zonea_l20_front_v001.png", masks = ParticleArtLabPaths.ZoneAMasks };
        public static StaticZone ZoneB => new StaticZone { id = "B", label = "B worship hall forecourt v001 (static)", scenePath = ParticleArtLabPaths.ZoneBScenePath,
            approvedDir = "../ArtSource/Approved/Environment/zone_B_v001", artDir = ParticleArtLabPaths.Root + "/Art/zone_B_v001",
            back = "zoneb_l00_back_v001.png", front = "zoneb_l20_front_v001.png", masks = ParticleArtLabPaths.ZoneBMasks };
        public static StaticZone ZoneF => new StaticZone { id = "F", label = "F stairs down to the village v001 (static)", scenePath = ParticleArtLabPaths.ZoneFScenePath,
            approvedDir = "../ArtSource/Approved/Environment/zone_F_v001", artDir = ParticleArtLabPaths.Root + "/Art/zone_F_v001",
            back = "zonef_l00_back_v001.png", front = "zonef_l20_front_v001.png", masks = ParticleArtLabPaths.ZoneFMasks,
            maxX = ParticleArtLabPaths.ZoneFPlatformEndX - 30f };
        public static StaticZone[] StaticZones => new[] { ZoneA, ZoneB, ZoneF };

        /// <summary>All file names listed under files_sha256 in an approved zone manifest.</summary>
        public static string[] ManifestFiles(string manifest)
        {
            var m = Regex.Match(manifest, "\"files_sha256\"\\s*:\\s*\\{([^}]*)\\}");
            if (!m.Success) throw new InvalidOperationException("manifest has no files_sha256");
            return Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\"\\s*:\\s*\"[0-9a-f]{64}\"").Cast<Match>().Select(x => x.Groups[1].Value).ToArray();
        }

        /// <summary>approved=true in manifest.json and every SHA-256 of files_sha256 against the files on disk. Returns the file list.</summary>
        public static string[] VerifyStaticZone(StaticZone z)
        {
            var manifest = File.ReadAllText(Path.Combine(z.approvedDir, "manifest.json"));
            if (!Regex.IsMatch(manifest, "\"approved\"\\s*:\\s*true")) throw new InvalidOperationException($"zone {z.id} manifest.json is not approved");
            var files = ManifestFiles(manifest);
            foreach (var f in new[] { z.back, z.front, "view.png" }.Concat(z.masks.Select(m => $"mask_{m}.png")))
                if (!files.Contains(f)) throw new InvalidOperationException($"zone {z.id}: {f} is not in files_sha256");
            foreach (var f in files)
            {
                string want = ManifestSha(manifest, f), got = ToriiPassSceneBuilder.Sha256(Path.Combine(z.approvedDir, f));
                if (got != want) throw new InvalidOperationException($"SHA-256 mismatch for approved zone {z.id} {f}: {got} != {want}");
            }
            Debug.Log($"[KAGURA][ParticleArtLab] zone {z.id}: approved, {files.Length} files SHA-256 OK");
            return files;
        }

        /// <summary>Static zone scene (re-runnable, writes only its own scene and Art/zone_X_v001): the approved back / front
        /// layers on the ToriiPass v005 camera and character (back 0, character 10, front 20, feet Y=747, three hand-off
        /// stations), the zone's masks and anchors as diagnostics. No particle field: dynamics, day / night and mist are not
        /// approved for these zones. The zone C, D, E scenes and the main showcase scene are not touched.</summary>
        public static void BuildStaticZone(StaticZone z)
        {
            var files = VerifyStaticZone(z);
            Directory.CreateDirectory(z.artDir);
            foreach (var f in files.Where(f => f != "review.png").Concat(new[] { "manifest.json" }))
            {
                string a = Path.Combine(z.approvedDir, f), b = z.artDir + "/" + f;
                if (!File.Exists(b) || ToriiPassSceneBuilder.Sha256(b) != ToriiPassSceneBuilder.Sha256(a)) File.Copy(a, b, true);
            }
            AssetDatabase.Refresh();
            var back = ImportZoneImage(z.artDir + "/" + z.back, false);
            var front = ImportZoneImage(z.artDir + "/" + z.front, false);
            var view = ImportZoneImage(z.artDir + "/view.png", false);
            var masks = z.masks.Select(m => ImportZoneImage($"{z.artDir}/mask_{m}.png", true)).ToArray();
            var anchors = File.ReadAllText(Path.Combine(z.approvedDir, $"anchors_{z.id}.json"));
            float groundY = int.Parse(Regex.Match(anchors, "\"ground_y\"\\s*:\\s*(\\d+)").Groups[1].Value);
            var stations = JsonNumbers(anchors, "suggested_x").Select(v => (int)v).ToArray();
            if (stations.Length != 3) throw new InvalidOperationException($"zone {z.id}: expected 3 suggested_x stations");

            var tp = OpenBackdropScene();
            tp.gateBack.sprite = back; tp.gateBack.sortingOrder = 0; tp.gateBack.name = $"zone{z.id}_back_l00";
            tp.gateFront.sprite = front; tp.gateFront.sortingOrder = 20; tp.gateFront.name = $"zone{z.id}_front_l20";
            tp.gateFront.maskInteraction = SpriteMaskInteraction.None;
            if (tp.gateFrontFaded != null) { tp.gateFrontFaded.sprite = front; tp.gateFrontFaded.sortingOrder = 21; tp.gateFrontFaded.enabled = false; tp.gateFrontFaded.name = $"zone{z.id}_front_overlapFade_UNUSED"; }
            if (tp.gateView != null) { tp.gateView.sprite = view; tp.gateView.sortingOrder = 200; tp.gateView.color = Color.white; tp.gateView.enabled = false; tp.gateView.name = $"zone{z.id}_view_REFERENCE_ONLY"; }
            if (tp.gateBack.transform.parent != null) tp.gateBack.transform.parent.name = $"Zone_{z.id}_v001";
            if (tp.characterMask != null) tp.characterMask.enabled = false;
            tp.characterRenderer.sortingOrder = 10;
            tp.showPanel = false;
            tp.enabled = false;

            var stage = new GameObject($"LabStage_{z.id}").AddComponent<LabStage>();
            stage.zoneId = z.id;
            stage.cam = tp.cam; stage.character = tp.character; stage.characterRenderer = tp.characterRenderer;
            stage.back = tp.gateBack; stage.front = tp.gateFront; stage.viewReference = tp.gateView;
            stage.footOffsetSrcPx = tp.footOffsetSrcPx;
            stage.groundY = groundY;
            stage.stations = stations;
            stage.maxX = z.maxX;
            stage.characterX = stations[1];
            stage.ApplyPosition();

            var diagGo = new GameObject($"ZoneDiagnostics_{z.id}");
            var diag = diagGo.AddComponent<ZoneDiagnostics>();
            diag.zoneId = z.id;
            diag.stage = stage;
            diag.note = "static zone: dynamics / day-night / mist not approved\nmasks + positions only";
            diag.maskNames = (string[])z.masks.Clone();
            diag.maskTextures = masks.Select(m => m.texture).ToArray();
            diag.show = new bool[masks.Length];
            diag.overlays = new SpriteRenderer[masks.Length];
            var lit = Lit();
            for (int i = 0; i < masks.Length; i++)
            {
                var go = new GameObject("DIAG_mask_" + diag.maskNames[i]);
                go.transform.SetParent(diagGo.transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = masks[i]; sr.sharedMaterial = lit;
                sr.color = ZoneDiagnostics.MaskColors[i];
                sr.sortingOrder = ZoneDiagnostics.OverlaySort + i;
                sr.enabled = false;
                diag.overlays[i] = sr;
            }
            diag.emit = Pairs(JsonNumbers(anchors, "emit"));
            diag.drip = Pairs(JsonNumbers(anchors, "drip"));
            diag.impact = Pairs(JsonNumbers(anchors, "impact"));
            diag.lights = Pairs(JsonNumbers(anchors, "lights"));
            var sh = JsonNumbers(anchors, "shelter");
            diag.shelterRects = Enumerable.Range(0, sh.Length / 4).Select(i => new Vector4(sh[4 * i], sh[4 * i + 1], sh[4 * i + 2], sh[4 * i + 3])).ToArray();
            var canopy = Path.Combine(z.approvedDir, "canopy_points.csv");
            diag.canopyPointCount = File.Exists(canopy) ? ReadPointsCsv(canopy).Length : 0;

            Directory.CreateDirectory(Path.GetDirectoryName(z.scenePath));
            if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), z.scenePath)) throw new InvalidOperationException($"zone {z.id} scene save failed");
            AssetDatabase.Refresh();
            Debug.Log($"[KAGURA][ParticleArtLab] Zone {z.id} static scene saved: {z.scenePath} (files {files.Length}, masks {masks.Length}, stations {string.Join(",", stations)}, ground {groundY}, maxX {z.maxX})");
        }

        [MenuItem("Tools/Project KAGURA/Experiments/T05 Particle Art Lab/Build Static Zones A B F")]
        public static void BuildStaticZonesMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            foreach (var z in StaticZones) BuildStaticZone(z);
        }

        /// <summary>Batch: -executeMethod Kagura.Experiments.ParticleArtLab.EditorTools.ZoneLabBuilder.RunStaticZonesBatch.
        /// The C, D, E, LeafTest and rain R01 scene files are hashed before and after and must not change.</summary>
        public static void RunStaticZonesBatch()
        {
            int code = 0;
            try
            {
                var keep = new[] { ParticleArtLabPaths.ScenePath, ParticleArtLabPaths.LeafScenePath, ParticleArtLabPaths.ZoneCScenePath, ParticleArtLabPaths.ZoneDScenePath, ParticleArtLabPaths.RainR01ScenePath }
                    .Where(File.Exists).ToDictionary(p => p, ToriiPassSceneBuilder.Sha256);
                foreach (var z in StaticZones) BuildStaticZone(z);
                foreach (var kv in keep)
                    if (ToriiPassSceneBuilder.Sha256(kv.Key) != kv.Value) throw new InvalidOperationException("existing scene changed: " + kv.Key);
            }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }
    }
}
