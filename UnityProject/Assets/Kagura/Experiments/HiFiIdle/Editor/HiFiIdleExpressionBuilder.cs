using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle.EditorTools
{
    /// <summary>
    /// Builds the V3 expression atlas from the user-approved Codex assets (read only):
    ///   ArtSource/Approved/HiFiIdle/expression_blink_v002   (Blink v002: quarter, half, almost, closed + mask R/G)
    ///   ArtSource/Approved/HiFiIdle/expression_spirit_v002  (fox-spirit performance v005: 35 frames + mask R/G/B)
    /// Verifies approval, manifest SHA-256, source SHA-256 and every used output hash, then crops each mask
    /// channel's bounding box (+2 px padding of real image pixels) from every frame, de-duplicates identical
    /// crops and packs them into Generated/Expression/hifi_expression_atlas.png with a JSON description.
    /// Re-runnable and deterministic; nothing in ArtSource is modified.
    /// </summary>
    public static class HiFiIdleExpressionBuilder
    {
        public const string BlinkDir = "../ArtSource/Approved/HiFiIdle/expression_blink_v002";
        public const string SpiritDir = "../ArtSource/Approved/HiFiIdle/expression_spirit_v002";
        public const string BlinkManifestSha = "d7d0b1fac277d05c35ebb6d53a125ad53c8446b9c98e93f2ce07395ed114c226";
        public const string SpiritManifestSha = "8aefdfdeec9a8f021843ce0c143e77aeebc4df953c2d49968d84366f626becb4";
        public const string F01Sha = "2c949286986846a7719ff48b571066633415758f97dc3c9d779a463caba7b586";
        public const string OutDir = HiFiIdlePaths.Root + "/Generated/Expression";
        public const string AtlasPng = OutDir + "/hifi_expression_atlas.png";
        public const string AtlasJson = OutDir + "/hifi_expression_atlas.json";
        public const string BlinkMaskPng = OutDir + "/hifi_expression_mask_blink_v002.png";
        public const string SpiritMaskPng = OutDir + "/hifi_expression_mask_spirit_v005.png";
        public const int Padding = 2;
        public const int Gap = 2;
        public const int AtlasWidth = 512;

        static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string Full(string rel) => Path.GetFullPath(Path.Combine(ProjectRoot, rel));

        public static bool SourcesAvailable => File.Exists(Full(BlinkDir + "/manifest.json")) && File.Exists(Full(SpiritDir + "/manifest.json"));

        [MenuItem("Tools/Project KAGURA/Experiments/HiFi Idle/3 Build Expression Atlas")]
        public static void BuildMenu() => Build();

        public static string Sha(string path)
        {
            using var s = SHA256.Create();
            return BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }

        static void Require(bool ok, string msg) { if (!ok) throw new InvalidDataException("[KAGURA][HiFiIdle][Expression] " + msg); }

        static Dictionary<string, string> Outputs(string manifest)
        {
            var d = new Dictionary<string, string>();
            var m = Regex.Match(manifest, "\"outputs\"\\s*:\\s*\\{(.*?)\\}", RegexOptions.Singleline);
            Require(m.Success, "manifest has no outputs");
            foreach (Match e in Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\"\\s*:\\s*\"([0-9a-f]{64})\"")) d[e.Groups[1].Value] = e.Groups[2].Value;
            return d;
        }

        static void VerifyManifest(string dir, string manifestSha, out string text)
        {
            var mpath = Full(dir + "/manifest.json");
            Require(File.Exists(mpath), "missing " + mpath);
            Require(Sha(mpath) == manifestSha, $"manifest SHA-256 mismatch for {dir}");
            text = File.ReadAllText(mpath);
            Require(Regex.IsMatch(text, "\"approved\"\\s*:\\s*true"), $"{dir} is not approved");
            Require(text.Contains(F01Sha), $"{dir} source SHA-256 is not F01");
        }

        static Texture2D Load(string full)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            Require(t.LoadImage(File.ReadAllBytes(full), false), "cannot decode " + full);
            return t;
        }

        static RectInt MaskBox(Color32[] mask, int w, int h, int channel)
        {
            int x0 = w, y0 = h, x1 = -1, y1 = -1;
            for (int i = 0; i < mask.Length; i++)
            {
                byte v = channel == 0 ? mask[i].r : channel == 1 ? mask[i].g : mask[i].b;
                if (v == 0) continue;
                int x = i % w, y = i / w;
                if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
            }
            Require(x1 >= 0, "empty mask channel " + channel);
            x0 = Mathf.Max(0, x0 - Padding); y0 = Mathf.Max(0, y0 - Padding);
            x1 = Mathf.Min(w - 1, x1 + Padding); y1 = Mathf.Min(h - 1, y1 + Padding);
            return new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }

        sealed class Crop { public Color32[] px; public int w, h; public Vector2Int at; public string key; }

        public static ExprAtlasData Build()
        {
            Require(SourcesAvailable, "approved expression folders not found");
            var f01Path = Full(HiFiIdlePaths.SourcePng);
            Require(Sha(f01Path) == F01Sha, "Source/kagura_f01.png is not the approved F01");

            VerifyManifest(BlinkDir, BlinkManifestSha, out var blinkManifest);
            VerifyManifest(SpiritDir, SpiritManifestSha, out var spiritManifest);
            var blinkOut = Outputs(blinkManifest);
            var spiritOut = Outputs(spiritManifest);

            // ---- blink spec -----------------------------------------------------------------------
            var order = Regex.Matches(Regex.Match(blinkManifest, "\"order\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline).Groups[1].Value, "\"(\\w+)\"")
                .Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            int[] Ms(string key) => Regex.Match(blinkManifest, "\"durations_ms\"\\s*:\\s*\\{.*?\"" + key + "\"\\s*:\\s*\\[([^\\]]*)\\]", RegexOptions.Singleline)
                .Groups[1].Value.Split(',').Select(v => int.Parse(v.Trim())).ToArray();
            var spec = new BlinkSpec { order = order, msA = Ms("A"), msB = Ms("B"), msC = Ms("C") };
            Require(order.Length == 8 && spec.msA.Length == 8 && spec.msB.Length == 8 && spec.msC.Length == 8, "unexpected blink runtime spec");

            // ---- spirit timeline ------------------------------------------------------------------
            var files = Regex.Matches(Regex.Match(spiritManifest, "\"frame_files\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline).Groups[1].Value, "\"([^\"]+\\.png)\"")
                .Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            var tl = Regex.Matches(Regex.Match(spiritManifest, "\"timeline\"\\s*:\\s*\\[(.*?)\\]\\s*,\\s*\"timeline_fields\"", RegexOptions.Singleline).Groups[1].Value,
                    "\\[\\s*\"([^\"]*)\"\\s*,\\s*(\\d+)").Cast<Match>().Select(m => (stage: m.Groups[1].Value, ms: int.Parse(m.Groups[2].Value))).ToArray();
            Require(files.Length == 35 && tl.Length == files.Length, $"spirit frames {files.Length} / timeline {tl.Length}");
            Require(tl.Sum(t => t.ms) == 6700, "spirit timeline is not 6700 ms");

            var f01 = Load(f01Path);
            int W = f01.width, H = f01.height;
            var f01Px = f01.GetPixels32();
            UnityEngine.Object.DestroyImmediate(f01);

            Color32[] LoadVerified(string dir, string file, Dictionary<string, string> outputs)
            {
                var p = Full(dir + "/" + file);
                Require(outputs.TryGetValue(file, out var sha) && Sha(p) == sha, "hash mismatch " + file);
                var t = Load(p);
                Require(t.width == W && t.height == H, "size mismatch " + file);
                var px = t.GetPixels32();
                UnityEngine.Object.DestroyImmediate(t);
                return px;
            }

            var blinkMask = LoadVerified(BlinkDir, "f01_expression_mask_v002.png", blinkOut);
            var spiritMask = LoadVerified(SpiritDir, "f01_expression_mask_v005.png", spiritOut);
            var blinkRects = new[] { MaskBox(blinkMask, W, H, 0), MaskBox(blinkMask, W, H, 1) };
            var spiritRects = new[] { MaskBox(spiritMask, W, H, 0), MaskBox(spiritMask, W, H, 1), MaskBox(spiritMask, W, H, 2) };

            var crops = new List<Crop>();
            var byKey = new Dictionary<string, Crop>();
            Crop CropOf(Color32[] src, RectInt r)
            {
                var c = new Crop { w = r.width, h = r.height, px = new Color32[r.width * r.height] };
                for (int y = 0; y < r.height; y++)
                for (int x = 0; x < r.width; x++) c.px[y * r.width + x] = src[(r.y + y) * W + r.x + x];
                var bytes = new byte[c.px.Length * 4];
                for (int i = 0; i < c.px.Length; i++) { bytes[4 * i] = c.px[i].r; bytes[4 * i + 1] = c.px[i].g; bytes[4 * i + 2] = c.px[i].b; bytes[4 * i + 3] = c.px[i].a; }
                using (var s = SHA256.Create()) c.key = $"{r.width}x{r.height}:" + BitConverter.ToString(s.ComputeHash(bytes));
                if (byKey.TryGetValue(c.key, out var existing)) return existing;
                byKey[c.key] = c; crops.Add(c);
                return c;
            }

            var framesCrops = new List<(ExprSet set, ExprFrame frame, Crop[] crops)>();
            var blinkSet = new ExprSet
            {
                id = "expression_blink_v002", maskAsset = BlinkMaskPng, manifestSha256 = BlinkManifestSha,
                channels = new[] { new ExprChannel { name = "screen left eye", rect = blinkRects[0] }, new ExprChannel { name = "screen right eye", rect = blinkRects[1] } },
            };
            var blinkFrames = new List<ExprFrame>();
            foreach (var state in new[] { "open", "quarter", "half", "almost", "closed" })
            {
                var px = state == "open" ? f01Px : LoadVerified(BlinkDir, $"f01_eye_{state}.png", blinkOut);
                var fr = new ExprFrame { name = state, ms = 0 };
                blinkFrames.Add(fr);
                framesCrops.Add((blinkSet, fr, blinkRects.Select(r => CropOf(px, r)).ToArray()));
            }
            blinkSet.frames = blinkFrames.ToArray();

            var spiritSet = new ExprSet
            {
                id = "expression_spirit_v002 (v005)", maskAsset = SpiritMaskPng, manifestSha256 = SpiritManifestSha,
                channels = new[] { new ExprChannel { name = "screen left eye + brow", rect = spiritRects[0] }, new ExprChannel { name = "screen right eye", rect = spiritRects[1] }, new ExprChannel { name = "mouth", rect = spiritRects[2] } },
            };
            var spiritFrames = new List<ExprFrame>();
            for (int i = 0; i < files.Length; i++)
            {
                var px = LoadVerified(SpiritDir, files[i], spiritOut);
                var fr = new ExprFrame { name = $"{i + 1:00} {tl[i].stage}", ms = tl[i].ms };
                spiritFrames.Add(fr);
                framesCrops.Add((spiritSet, fr, spiritRects.Select(r => CropOf(px, r)).ToArray()));
            }
            spiritSet.frames = spiritFrames.ToArray();

            // ---- shelf packing (tallest first) ------------------------------------------------------
            int cx = Gap, cy = Gap, shelf = 0;
            foreach (var c in crops.OrderByDescending(c => c.h).ThenByDescending(c => c.w))
            {
                if (cx + c.w + Gap > AtlasWidth) { cx = Gap; cy += shelf + Gap; shelf = 0; }
                c.at = new Vector2Int(cx, cy);
                cx += c.w + Gap; shelf = Mathf.Max(shelf, c.h);
            }
            int atlasH = Mathf.NextPowerOfTwo(cy + shelf + Gap);
            var atlasPx = new Color32[AtlasWidth * atlasH];
            foreach (var c in crops)
                for (int y = 0; y < c.h; y++)
                for (int x = 0; x < c.w; x++) atlasPx[(c.at.y + y) * AtlasWidth + c.at.x + x] = c.px[y * c.w + x];
            foreach (var (set, frame, cs) in framesCrops) frame.atlasPos = cs.Select(c => c.at).ToArray();

            Directory.CreateDirectory(Full(OutDir));
            var atlasTex = new Texture2D(AtlasWidth, atlasH, TextureFormat.RGBA32, false, false);
            atlasTex.SetPixels32(atlasPx); atlasTex.Apply(false);
            File.WriteAllBytes(Full(AtlasPng), atlasTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(atlasTex);
            File.Copy(Full(BlinkDir + "/f01_expression_mask_v002.png"), Full(BlinkMaskPng), true);
            File.Copy(Full(SpiritDir + "/f01_expression_mask_v005.png"), Full(SpiritMaskPng), true);

            var data = new ExprAtlasData { width = AtlasWidth, height = atlasH, padding = Padding, blink = blinkSet, spirit = spiritSet, blinkSpec = spec };
            File.WriteAllText(Full(AtlasJson), JsonUtility.ToJson(data, true));

            AssetDatabase.ImportAsset(AtlasPng, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(AtlasJson, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(BlinkMaskPng, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(SpiritMaskPng, ImportAssetOptions.ForceUpdate);
            ConfigureAtlas(AtlasPng);
            HiFiIdleMaskBaker.ConfigureMaskImporter(BlinkMaskPng);
            HiFiIdleMaskBaker.ConfigureMaskImporter(SpiritMaskPng);
            Debug.Log($"[KAGURA][HiFiIdle] Expression atlas {AtlasWidth}x{atlasH}: {crops.Count} unique crops for {framesCrops.Count} frames (blink 5, v005 35).");
            return data;
        }

        static void ConfigureAtlas(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;            // same colour space as F01
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Bilinear;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.isReadable = true;
            ti.maxTextureSize = 2048;
            ti.SaveAndReimport();
        }
    }
}
