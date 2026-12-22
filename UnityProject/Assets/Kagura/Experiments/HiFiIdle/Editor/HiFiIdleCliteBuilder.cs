using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle.EditorTools
{
    /// <summary>
    /// C-lite v004 tassel layers (33, 34, 35, 39) + partmap_v004, approved by the user on 2026-12-16 in the
    /// project thread (reply "好開始" to the request to approve v004 with the two review exceptions; review:
    /// Evidence/ClaudeCode/HiFiIdle/clite_v004_review/REVIEW_CLITE_V004.md). The Codex manifests still say
    /// approved:false, so the approval is pinned here by SHA-256: any change to these files stops the build.
    /// Reads ArtSource only; writes Generated/Clite:
    ///   hifi_clite_base.png          inpainted body texture (copy, sprite import like F01)
    ///   hifi_clite_tassels.png       the four layers on one canvas (copy of the pixels, disjoint)
    ///   hifi_clite_body_mask/weights body mask baked from partmap_v004 with the layer pixels handed to the
    ///                                surrounding parts (the inpainted background moves with the body)
    ///   hifi_clite_layer_mask/weights layer mask: every pixel = its (nearest) tassel id, no blending
    ///   hifi_clite_rig.json          per tassel: root (manifest pivot), tip, parent, body weights at the root
    /// </summary>
    public static class HiFiIdleCliteBuilder
    {
        public const string CliteDir = "../ArtSource/Animation/Experiment_HiFiIdle/clite_v004";
        public const string PartmapDir = "../ArtSource/Animation/Experiment_HiFiIdle/partmap_v004";
        public static readonly int[] Ids = { 33, 34, 35, 39 };
        public static readonly Dictionary<string, string> Pinned = new Dictionary<string, string>
        {
            { CliteDir + "/f01_base_inpainted.png", "8a5e3b3e840489f1459500304bd389101f19631790a3f25143e1bacd3ef917fc" },
            { CliteDir + "/layer_tassel_33.png", "ae1c0489bbfacf06af8f3aa4003a144a708b342b3b47d66b803c1b9662884f86" },
            { CliteDir + "/layer_tassel_34.png", "abe4c1c00a19dd0ce137f073baf29832259b77b592a4dc384c8283743c224d2e" },
            { CliteDir + "/layer_tassel_35.png", "d0750e2685adcbc4d00ad7ce793527a78989d3cbf477aa68eaec53192f56b750" },
            { CliteDir + "/layer_tassel_39.png", "5500fcb25744dbf97e36ab1e25d751c5e23f218c15d8130c4fac9d53ac7340e1" },
            { CliteDir + "/inpaint_mask.png", "99b358218385cad72191cc8bf50b90e7acb1009705f6e779b7d47eadc651397c" },
            { PartmapDir + "/f01_partmap_v004.png", "018e21c29c39264896884856f3a297a87f2badf9f366d78c826ac838367169b1" },
            { PartmapDir + "/f01_rig_v004.json", "10213db3dc19536101e949ac4d3c356583caa2d1f1947d43de481d5278484787" },
        };
        // Manifest pivots (top-left px, = rig_v004 roots): the hanging points.
        public static readonly Dictionary<int, Vector2Int> RootTopLeft = new Dictionary<int, Vector2Int>
        {
            { 33, new Vector2Int(655, 555) }, { 34, new Vector2Int(734, 646) }, { 35, new Vector2Int(607, 724) }, { 39, new Vector2Int(575, 630) },
        };
        // Base phase (cycles) per tassel so the four never swing in step (0 / 1.3 / 2.4 / 3.6 rad).
        public static readonly Dictionary<int, float> Phase = new Dictionary<int, float> { { 33, 0f }, { 34, 0.207f }, { 35, 0.382f }, { 39, 0.573f } };

        /// <summary>Layer texels at or above this alpha are written fully opaque (see Build).</summary>
        public const byte OpaqueFrom = 250;
        public const string OutDir = HiFiIdlePaths.Root + "/Generated/Clite";
        public const string BasePng = OutDir + "/hifi_clite_base.png";
        public const string TasselsPng = OutDir + "/hifi_clite_tassels.png";
        public const string BodyMaskPng = OutDir + "/hifi_clite_body_mask.png";
        public const string BodyWeightsPng = OutDir + "/hifi_clite_body_weights.png";
        public const string LayerMaskPng = OutDir + "/hifi_clite_layer_mask.png";
        public const string LayerWeightsPng = OutDir + "/hifi_clite_layer_weights.png";
        public const string RigJson = OutDir + "/hifi_clite_rig.json";

        static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string Full(string rel) => Path.GetFullPath(Path.Combine(ProjectRoot, rel));
        static void Require(bool ok, string msg) { if (!ok) throw new InvalidDataException("[KAGURA][HiFiIdle][C-lite] " + msg); }

        public static bool SourcesAvailable => File.Exists(Full(CliteDir + "/f01_base_inpainted.png")) && File.Exists(Full(PartmapDir + "/f01_partmap_v004.png"));

        [MenuItem("Tools/Project KAGURA/Experiments/HiFi Idle/4 Build C-lite Tassel Layers")]
        public static void BuildMenu() => Build();

        public static void Build()
        {
            foreach (var kv in Pinned) Require(HiFiIdleExpressionBuilder.Sha(Full(kv.Key)) == kv.Value, "SHA-256 differs from the approved file: " + kv.Key);
            Require(HiFiIdleExpressionBuilder.Sha(Full(HiFiIdlePaths.SourcePng)) == HiFiIdleExpressionBuilder.F01Sha, "Source/kagura_f01.png is not F01");
            Directory.CreateDirectory(OutDir);

            var src = HiFiIdleMaskBaker.LoadPng(Full(HiFiIdlePaths.SourcePng));
            int w = src.width, h = src.height;
            var f01 = src.GetPixels32();
            UnityEngine.Object.DestroyImmediate(src);

            // 1) textures
            File.Copy(Full(CliteDir + "/f01_base_inpainted.png"), Full(BasePng), true);
            var canvas = new Color32[w * h];
            var layerId = new int[w * h];
            foreach (int id in Ids)
            {
                var t = HiFiIdleMaskBaker.LoadPng(Full($"{CliteDir}/layer_tassel_{id}.png"));
                Require(t.width == w && t.height == h, $"layer {id} size");
                var px = t.GetPixels32();
                UnityEngine.Object.DestroyImmediate(t);
                for (int i = 0; i < px.Length; i++)
                {
                    if (px[i].a == 0) continue;
                    Require(layerId[i] == 0, $"layers overlap at {i % w},{h - 1 - i / w}");
                    Require(px[i].r == f01[i].r && px[i].g == f01[i].g && px[i].b == f01[i].b && px[i].a == f01[i].a, $"layer {id} pixel differs from F01");
                    // F01 is 253/255 opaque almost everywhere. Over a dark background that leaks ~1 % background,
                    // but a tassel layer at 253 over the light inpainted skin leaks ~1 % skin, which URP's linear
                    // blending lifts by up to ~20/255 on the dark outlines. The layers lie inside the silhouette,
                    // so near-opaque texels are made fully opaque (RGB untouched): at rest the pair then renders
                    // like F01 (test LayersOn_AtRest_LooksLikeF01).
                    var c = px[i];
                    if (c.a >= OpaqueFrom) c.a = 255;
                    canvas[i] = c;
                    layerId[i] = id;
                }
            }
            WritePng(TasselsPng, canvas, w, h, false);

            // 2) body mask (partmap_v004, layer pixels handed to the surrounding parts)
            var opts = new HiFiIdleMaskBaker.BodyOptions
            {
                PartmapPng = PartmapDir + "/f01_partmap_v004.png", RigJson = PartmapDir + "/f01_rig_v004.json",
                Description = "Codex partmap_v004 + C-lite v004 layers 33/34/35/39 (user approved 2026-12-16)",
                LayerIds = new HashSet<int>(Ids),
            };
            var r = HiFiIdleMaskBaker.Bake(HiFiIdleMaskBaker.MaskSource.CodexPartmap, opts);
            var mask = new Color32[w * h];
            for (int i = 0; i < mask.Length; i++) mask[i] = new Color32((byte)r.Id0[i], (byte)r.LabelB[i], (byte)r.LabelC[i], r.StaticDistance[i]);
            WritePng(BodyMaskPng, mask, w, h, true);
            var wts = new Color32[w * h];
            for (int i = 0; i < wts.Length; i++) wts[i] = new Color32(r.W1[i], r.W2[i], (byte)r.LabelD[i], r.W3[i]);
            WritePng(BodyWeightsPng, wts, w, h, true);
            for (int i = 0; i < layerId.Length; i++)
                Require(layerId[i] == 0 || opts.OriginalLabel[i] == layerId[i], "layer pixel does not match partmap_v004 id");

            // 3) layer mask: own id everywhere (empty pixels take the nearest layer pixel's id), no blending,
            //    A = the body's distance to the ground contacts (same displacement budget as the body there).
            var seeds = new bool[w * h];
            var lab = new int[w * h];
            for (int i = 0; i < seeds.Length; i++) { seeds[i] = layerId[i] != 0; lab[i] = layerId[i]; }
            HiFiIdleMaskBaker.Chamfer(seeds, w, h, lab, out _);
            var lm = new Color32[w * h];
            for (int i = 0; i < lm.Length; i++) lm[i] = new Color32((byte)lab[i], (byte)lab[i], (byte)lab[i], r.StaticDistance[i]);
            WritePng(LayerMaskPng, lm, w, h, true);
            WritePng(LayerWeightsPng, new Color32[w * h], w, h, true);

            // 4) rig: root = manifest pivot, tip = rig tip, parent = nearest non-tassel part at the root in
            //    partmap_v004, body weights at the root pixel (what the body mesh does there).
            var rigRaw = JsonUtility.FromJson<RigJson>(File.ReadAllText(Full(PartmapDir + "/f01_rig_v004.json")));
            var outRig = new CliteRig { source = opts.Description };
            foreach (int id in Ids)
            {
                var tl = RootTopLeft[id];
                var root = new Vector2(tl.x + 0.5f, h - tl.y - 0.5f);
                RigPartJson rp = null;
                foreach (var p in rigRaw.parts) if (p.id == id) rp = p;
                Require(rp != null, "rig has no part " + id);
                Require(Mathf.Approximately(rp.root[0], tl.x) && Mathf.Approximately(rp.root[1], tl.y), $"rig root of {id} != manifest pivot");
                var tip = new Vector2(rp.tip[0] + 0.5f, h - rp.tip[1] - 0.5f);
                int ri = (h - 1 - tl.y) * w + tl.x;
                var l = new LayeredTassel
                {
                    id = id, root = root, tip = tip, phase = Phase[id],
                    parentId = HiFiIdleMaskBaker.NearestNonTasselPublic(opts.OriginalLabel, w, h, root),
                    bodyIds = new[] { r.Id0[ri], r.LabelB[ri], r.LabelC[ri], r.LabelD[ri] },
                    bodyWeights = new[] { 0f, r.W1[ri] / 255f, r.W2[ri] / 255f, r.W3[ri] / 255f },
                    budget = Mathf.Max(0f, r.StaticDistance[ri] - 13f) * 0.9f,
                };
                outRig.tassels.Add(l);
                Debug.Log($"[KAGURA][HiFiIdle][C-lite] tassel {id}: root {root} tip {tip} parent {l.parentId} body ids {string.Join("/", l.bodyIds)} w {string.Join("/", l.bodyWeights)}");
            }
            File.WriteAllText(Full(RigJson), JsonUtility.ToJson(outRig, true));

            AssetDatabase.ImportAsset(RigJson, ImportAssetOptions.ForceUpdate);
            HiFiIdleSceneBuilder.ConfigureSprite(BasePng, readable: true, compressed: false);
            HiFiIdleSceneBuilder.ConfigureSprite(TasselsPng, readable: true, compressed: false);
            foreach (var m in new[] { BodyMaskPng, BodyWeightsPng, LayerMaskPng, LayerWeightsPng })
            {
                AssetDatabase.ImportAsset(m, ImportAssetOptions.ForceUpdate);
                HiFiIdleMaskBaker.ConfigureMaskImporter(m);
            }
            Debug.Log($"[KAGURA][HiFiIdle][C-lite] built: {Ids.Length} tassel layers, body mask from {opts.Description}.");
        }

        static void WritePng(string path, Color32[] px, int w, int h, bool linear)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, linear);
            t.SetPixels32(px);
            t.Apply(false);
            File.WriteAllBytes(Full(path), t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
    }
}
