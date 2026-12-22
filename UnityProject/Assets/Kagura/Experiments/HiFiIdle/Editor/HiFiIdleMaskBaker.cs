using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle.EditorTools
{
    /// <summary>
    /// Bakes the part mask used by the deformation shader from either
    ///   stage A: Source/region_template_v0.json (Claude's provisional polygons), or
    ///   stage B: Codex's partmap PNG + rig JSON (ArtSource/Animation/Experiment_HiFiIdle/partmap_v001/), when present.
    /// Output (Generated/): hifi_idle_partmask.png (R id A, G id B, B blend, A 255) and hifi_idle_rig_baked.json.
    /// Deterministic and re-runnable; it never touches the source art.
    /// Blend rules:
    ///   * pixels of a static part (feet/boots, umbrella, grip hand): no motion;
    ///   * moving pixels closer than <see cref="StaticHardZonePx"/> to a static part are fully pinned to it,
    ///     then released over <see cref="StaticFeatherPx"/> — so a triangle that touches a static pixel never moves;
    ///   * between two moving parts: symmetric 50/50 at the border, fading over <see cref="FeatherPx"/>.
    /// </summary>
    public static class HiFiIdleMaskBaker
    {
        public const float StaticHardZonePx = 13f;
        public const float StaticFeatherPx = 64f;
        public const float FeatherPx = 24f;
        /// <summary>Wider band where a soft part (hair, tail, tassel...) bends to match a firmer neighbour, so its larger
        /// swing is spread over more pixels instead of being squeezed at the seam (strain scan, 2026-12-15).</summary>
        public const float SoftToFirmFeatherPx = 64f;
        /// <summary>v2: band between two soft parts (hair vs tails, tail vs tail). v1 used 64.</summary>
        public static float SoftSoftFeatherPx = 40f;
        /// <summary>v2: seams are measured through opaque art only (no blending across transparent gaps). v1: false.</summary>
        public static bool UseGeodesicSeams = true;
        public const int OpaqueAlpha = 8;
        /// <summary>v2: distance cost multiplier for crossing transparent pixels when measuring seams.</summary>
        public static int GapCostMultiplier = 4;
        /// <summary>v2: blend toward a neighbour's final (already blended) motion at the seam.</summary>
        public static bool TransitiveSeams = true;
        /// <summary>Firm parts take no motion from softer neighbours (kept for the test tolerance).</summary>
        public const float StiffnessBase = 16f;

        public static string TemplateJsonPath => HiFiIdlePaths.TemplateJson;
        public const string CodexPartmapVersion = "v002";
        public const string CodexPartmapDir = "../ArtSource/Animation/Experiment_HiFiIdle/partmap_" + CodexPartmapVersion;
        public const string CodexPartmapPng = CodexPartmapDir + "/f01_partmap_" + CodexPartmapVersion + ".png";
        public const string CodexRigJson = CodexPartmapDir + "/f01_rig_" + CodexPartmapVersion + ".json";

        public sealed class Result
        {
            public int Width, Height;
            public int[] Label;     // id A per pixel (bottom-left origin, row major)
            public int[] LabelB;
            public byte[] Blend;        // W1 + W2 (total weight given to neighbours), kept for tests/debug
            public int[] LabelC, LabelD;
            public int[] Id0;           // mask R: the pixel's own part (always equals Label)
            public byte[] W1, W2, W3;   // normalised weights of LabelB / LabelC / LabelD; own weight = 1 - W1 - W2 - W3
            /// <summary>Distance to the nearest protected (static) part, px, clamped to 255. Stored in mask A.</summary>
            public byte[] StaticDistance;
            public RigBaked Rig;
            public string SourceDescription;
            public int UnlabeledOpaqueFilled;
        }

        public enum MaskSource { Auto, Template, CodexPartmap }

        /// <summary>
        /// C-lite body bake: a different (approved) partmap / rig, and part ids whose pixels are drawn by separate
        /// layers. Those pixels are handed to the nearest other part, so the body under a tassel layer (the
        /// inpainted background) moves with whatever surrounds it, never with the tassel.
        /// </summary>
        public sealed class BodyOptions
        {
            public string PartmapPng, RigJson, Description;
            public HashSet<int> LayerIds = new HashSet<int>();
            /// <summary>Filled by the bake: the partmap labels before the layer pixels were handed over.</summary>
            public int[] OriginalLabel;
        }

        [MenuItem("Tools/Project KAGURA/Experiments/HiFi Idle/1 Bake Part Mask (auto)")]
        public static void BakeMenu() => BakeMenuWith(MaskSource.Auto);

        [MenuItem("Tools/Project KAGURA/Experiments/HiFi Idle/1b Bake Part Mask (Codex partmap preview, unapproved)")]
        public static void BakeCodexMenu() => BakeMenuWith(MaskSource.CodexPartmap);

        [MenuItem("Tools/Project KAGURA/Experiments/HiFi Idle/1c Bake Part Mask (stage A template)")]
        public static void BakeTemplateMenu() => BakeMenuWith(MaskSource.Template);

        static void BakeMenuWith(MaskSource source)
        {
            var r = BakeAndSave(source);
            Debug.Log($"[KAGURA][HiFiIdle] Part mask baked from {r.SourceDescription}: {r.Rig.parts.Count} parts, {r.UnlabeledOpaqueFilled} opaque pixels filled by nearest part.");
        }

        public const string CodexManifest = CodexPartmapDir + "/manifest.json";

        public static bool CodexPartmapAvailable =>
            File.Exists(Path.Combine(ProjectRoot, CodexPartmapPng)) && File.Exists(Path.Combine(ProjectRoot, CodexRigJson));

        [Serializable] sealed class CodexManifestJson { public bool approved; }

        /// <summary>Project rule: only user-approved assets are used by default. Codex sets "approved": true after the user signs off.</summary>
        public static bool CodexPartmapApproved
        {
            get
            {
                var m = Path.Combine(ProjectRoot, CodexManifest);
                if (!CodexPartmapAvailable || !File.Exists(m)) return false;
                try { return JsonUtility.FromJson<CodexManifestJson>(File.ReadAllText(m)).approved; }
                catch { return false; }
            }
        }

        static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        public static Result BakeAndSave(MaskSource source = MaskSource.Auto)
        {
            var r = Bake(source);
            Directory.CreateDirectory(Path.GetDirectoryName(HiFiIdlePaths.PartMaskPng));
            var tex = new Texture2D(r.Width, r.Height, TextureFormat.RGBA32, false, true);
            var px = new Color32[r.Width * r.Height];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32((byte)r.Id0[i], (byte)r.LabelB[i], (byte)r.LabelC[i], r.StaticDistance[i]);
            tex.SetPixels32(px);
            tex.Apply(false);
            File.WriteAllBytes(HiFiIdlePaths.PartMaskPng, tex.EncodeToPNG());
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(r.W1[i], r.W2[i], (byte)r.LabelD[i], r.W3[i]);
            tex.SetPixels32(px);
            tex.Apply(false);
            File.WriteAllBytes(HiFiIdlePaths.PartWeightsPng, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(HiFiIdlePaths.PartWeightsPng, ImportAssetOptions.ForceUpdate);
            ConfigureMaskImporter(HiFiIdlePaths.PartWeightsPng);
            File.WriteAllText(HiFiIdlePaths.RigBakedJson, JsonUtility.ToJson(r.Rig, true));
            AssetDatabase.ImportAsset(HiFiIdlePaths.PartMaskPng, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(HiFiIdlePaths.RigBakedJson, ImportAssetOptions.ForceUpdate);
            ConfigureMaskImporter(HiFiIdlePaths.PartMaskPng);
            return r;
        }

        public static void ConfigureMaskImporter(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = false;
            ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Point;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.isReadable = true;
            ti.maxTextureSize = 2048;
            ti.SaveAndReimport();
        }

        public static Result Bake(MaskSource source = MaskSource.Auto, BodyOptions body = null)
        {
            bool useCodex = body != null || source == MaskSource.CodexPartmap || (source == MaskSource.Auto && CodexPartmapApproved);
            if (body == null && useCodex && !CodexPartmapAvailable) throw new FileNotFoundException("Codex partmap not found: " + CodexPartmapPng);
            var src = LoadPng(Path.Combine(ProjectRoot, HiFiIdlePaths.SourcePng));
            int w = src.width, h = src.height;
            var srcPx = src.GetPixels32();
            UnityEngine.Object.DestroyImmediate(src);

            var label = new int[w * h];
            List<RigPart> parts;
            string desc;
            if (body != null)
            {
                parts = LabelFromCodexPartmap(label, srcPx, w, h, body.PartmapPng, body.RigJson);
                desc = body.Description;
                body.OriginalLabel = (int[])label.Clone();
                for (int i = 0; i < label.Length; i++) if (body.LayerIds.Contains(label[i])) label[i] = 0;
            }
            else if (useCodex)
            {
                parts = LabelFromCodexPartmap(label, srcPx, w, h);
                desc = "Codex partmap " + CodexPartmapPng + (CodexPartmapApproved ? " (approved)" : " (preview, not yet approved)");
            }
            else
            {
                parts = LabelFromTemplate(label, srcPx, w, h);
                desc = "provisional template " + HiFiIdlePaths.TemplateJson;
            }

            var present = new HashSet<int>();
            foreach (var p in parts) present.Add(p.id);

            // 1) every pixel (opaque or not) gets the nearest labelled opaque pixel's id.
            int unlabeledOpaque = 0;
            for (int i = 0; i < label.Length; i++)
                if (label[i] == 0 && srcPx[i].a > 0 && (body == null || !body.LayerIds.Contains(body.OriginalLabel[i]))) unlabeledOpaque++;
            var seeds = new bool[w * h];
            for (int i = 0; i < label.Length; i++) seeds[i] = label[i] != 0;
            Chamfer(seeds, w, h, label, out _);

            // 2) up to two neighbouring parts per pixel.
            //    For a pixel of part a, neighbour k asks for a share q_k of the pixel's motion:
            //      firmer k : q = 1 - smooth(dist / band)        (soft side bends fully to the firm side at the seam)
            //      equal k  : q = 0.5 * (1 - smooth(dist / band)) (50/50 at the seam)
            //      softer k : q = 0                               (firm outlines are never dragged)
            //    The top two shares are kept after subtracting the third (continuous when neighbours swap),
            //    own weight = 1 - sum (shares rescaled if they exceed 1). Floating talismans never blend.
            const int K = 4;
            var cId = new int[w * h * K];
            var cW = new float[w * h * K];
            var cN = new int[w * h * K];
            var nearestOf = new int[w * h];
            var mine = new bool[w * h];
            var solid = new bool[w * h];
            for (int i = 0; i < solid.Length; i++) solid[i] = srcPx[i].a > OpaqueAlpha;
            var dist = new float[w * h];
            foreach (int id in present)
            {
                for (int i = 0; i < mine.Length; i++) mine[i] = label[i] == id && solid[i];
                if (UseGeodesicSeams) GeodesicChamfer(mine, solid, w, h, SoftToFirmFeatherPx, 3, dist, nearestOf);
                else { for (int i = 0; i < mine.Length; i++) mine[i] = label[i] == id; Chamfer(mine, w, h, null, out dist); for (int i = 0; i < nearestOf.Length; i++) nearestOf[i] = -1; }
                var kk = HiFiIdleRig.KindOf(id);
                int sk = HiFiIdleRig.Stiffness(kk);
                for (int i = 0; i < dist.Length; i++)
                {
                    int a = label[i];
                    if (a == id) continue;
                    var ka = HiFiIdleRig.KindOf(a);
                    if (ka == PartKind.Talisman || kk == PartKind.Talisman) continue;
                    // The umbrella is a separate rigid object standing beside the legs: no blending between them.
                    if ((ka == PartKind.Legs && kk == PartKind.Umbrella) || (ka == PartKind.Umbrella && kk == PartKind.Legs)) continue;
                    int sa = HiFiIdleRig.Stiffness(ka);
                    if (sk < sa) continue;
                    float band = sk > sa ? SoftToFirmFeatherPx : sa <= 1 ? SoftSoftFeatherPx : FeatherPx;
                    if (dist[i] >= band) continue;
                    float q = (1f - Smooth01(dist[i] / band)) * (sk > sa ? 1f : 0.5f);
                    int o = i * K;
                    for (int s = 0; s < K; s++)
                    {
                        if (q <= cW[o + s]) continue;
                        for (int m = K - 1; m > s; m--) { cW[o + m] = cW[o + m - 1]; cId[o + m] = cId[o + m - 1]; cN[o + m] = cN[o + m - 1]; }
                        cW[o + s] = q; cId[o + s] = id; cN[o + s] = nearestOf[i];
                        break;
                    }
                }
            }

            var staticId = new int[w * h];
            var staticDist = new float[w * h];
            // 2b) distance to the ground-contact pixels (boot soles, umbrella tip) — the only pinned set.
            var ground = new bool[w * h];
            for (int i = 0; i < ground.Length; i++) ground[i] = HiFiIdleRig.IsGroundPixel(label[i], i / w + 0.5f);
            {
                var gl = new int[w * h];
                for (int i = 0; i < gl.Length; i++) gl[i] = ground[i] ? label[i] : 0;
                Chamfer(ground, w, h, gl, out var gd);
                for (int i = 0; i < gd.Length; i++) { staticDist[i] = gd[i]; staticId[i] = gl[i]; }
            }

            // 3) final weights; ground contacts and the hard zone around them are pinned.
            var labelB = new int[w * h];
            var labelC = new int[w * h];
            var id0 = new int[w * h];
            var labelD = new int[w * h];
            var w3 = new byte[w * h];
            var w1 = new byte[w * h];
            var w2 = new byte[w * h];
            var blend = new byte[w * h];
            var staticDistByte = new byte[w * h];
            for (int i = 0; i < label.Length; i++)
            {
                int a = label[i];
                staticDistByte[i] = ground[i] ? (byte)0 : (byte)Mathf.Clamp(Mathf.FloorToInt(staticDist[i]), 0, 255);
                int z = a, b = a, c = a, e = a; float fb = 0f, fc = 0f, fe = 0f;
                if (ground[i]) { }
                else if (staticDist[i] < StaticHardZonePx) { b = staticId[i]; fb = 1f; } // pinned: all motion from the ground part
                else
                {
                    int o = i * K;
                    // Subtract half of the 4th share: keeps the field nearly continuous when neighbours swap
                    // order without wiping out the weights at dense junctions (4+ parts meeting).
                    float w4 = 0.5f * cW[o + 3];
                    float x1 = Mathf.Max(0f, cW[o] - w4), x2 = Mathf.Max(0f, cW[o + 1] - w4), x3 = Mathf.Max(0f, cW[o + 2] - w4);
                    float sum = x1 + x2 + x3;
                    if (sum > 1f) { x1 /= sum; x2 /= sum; x3 /= sum; }
                    if (cId[o] != 0 && x1 > 0f) { b = cId[o]; fb = x1; }
                    if (cId[o + 1] != 0 && x2 > 0f) { c = cId[o + 1]; fc = x2; }
                    if (cId[o + 2] != 0 && x3 > 0f) { e = cId[o + 2]; fe = x3; }
                }
                byte bb = (byte)Mathf.Clamp(Mathf.RoundToInt(fb * 255f), 0, 255);
                byte bc = (byte)Mathf.Clamp(Mathf.RoundToInt(fc * 255f), 0, 255 - bb);
                byte be = (byte)Mathf.Clamp(Mathf.RoundToInt(fe * 255f), 0, 255 - bb - bc);
                if (be == 0) e = z;
                if (bb == 0) b = z;
                if (bc == 0) c = z;
                id0[i] = z; labelB[i] = b; labelC[i] = c; labelD[i] = e; w1[i] = bb; w2[i] = bc; w3[i] = be;
                blend[i] = (byte)Mathf.Min(255, bb + bc + be);
            }

            // 3a) v2 transitive seams: a neighbour's motion is taken as that neighbour's *final* (blended) motion at
            //     the seam, not its raw driver. Fixes chains like fur -> tassel -> skirt (Codex hotspot A), where the
            //     fur followed the tassel's free swing while the tassel itself was following the skirt there.
            if (UseGeodesicSeams && TransitiveSeams)
            {
                var nB = new int[w * h]; var nC = new int[w * h]; var nE = new int[w * h];
                var p0 = (int[])id0.Clone(); var pB = (int[])labelB.Clone(); var pC = (int[])labelC.Clone(); var pD = (int[])labelD.Clone();
                var q1 = (byte[])w1.Clone(); var q2 = (byte[])w2.Clone(); var q3 = (byte[])w3.Clone();
                var mix = new Dictionary<int, float>();
                for (int i = 0; i < label.Length; i++)
                {
                    if (!solid[i] || ground[i] || staticDist[i] < StaticHardZonePx) continue;
                    if (q1[i] + q2[i] + q3[i] == 0) continue;
                    int o = i * K;
                    mix.Clear();
                    void Add(int id, float v) { if (id <= 0 || v <= 0f) return; mix.TryGetValue(id, out var cur); mix[id] = cur + v; }
                    void AddPixel(int j, float scale)
                    {
                        float a1 = q1[j] / 255f, a2 = q2[j] / 255f, a3 = q3[j] / 255f;
                        Add(p0[j], scale * (1f - a1 - a2 - a3)); Add(pB[j], scale * a1); Add(pC[j], scale * a2); Add(pD[j], scale * a3);
                    }
                    float x1 = q1[i] / 255f, x2 = q2[i] / 255f, x3 = q3[i] / 255f;
                    Add(p0[i], 1f - x1 - x2 - x3);
                    // slot ids in pass 1 follow the candidate order; match nearest pixels by id
                    void Slot(int id, float x)
                    {
                        // only chains toward firmer parts; equal-stiffness seams stay symmetric (50/50)
                        if (x <= 0f || id == p0[i] || HiFiIdleRig.Stiffness(HiFiIdleRig.KindOf(id)) <= HiFiIdleRig.Stiffness(HiFiIdleRig.KindOf(p0[i]))) { Add(id, x); return; }
                        int j = -1;
                        for (int sIdx = 0; sIdx < K; sIdx++) if (cId[o + sIdx] == id) { j = cN[o + sIdx]; break; }
                        if (j < 0 || !solid[j]) Add(id, x); else AddPixel(j, x);
                    }
                    Slot(pB[i], x1); Slot(pC[i], x2); Slot(pD[i], x3);
                    // keep own + top three others, renormalise
                    int a = label[i];
                    mix.TryGetValue(a, out float own);
                    int bId = a, cId2 = a, eId = a; float bW = 0f, cW2 = 0f, eW = 0f;
                    foreach (var kv in mix)
                    {
                        if (kv.Key == a) continue;
                        float v = kv.Value;
                        if (v > bW) { eId = cId2; eW = cW2; cId2 = bId; cW2 = bW; bId = kv.Key; bW = v; }
                        else if (v > cW2) { eId = cId2; eW = cW2; cId2 = kv.Key; cW2 = v; }
                        else if (v > eW) { eId = kv.Key; eW = v; }
                    }
                    float tot = own + bW + cW2 + eW;
                    if (tot <= 1e-6f) continue;
                    bW /= tot; cW2 /= tot; eW /= tot;
                    byte bb = (byte)Mathf.Clamp(Mathf.RoundToInt(bW * 255f), 0, 255);
                    byte bc = (byte)Mathf.Clamp(Mathf.RoundToInt(cW2 * 255f), 0, 255 - bb);
                    byte be = (byte)Mathf.Clamp(Mathf.RoundToInt(eW * 255f), 0, 255 - bb - bc);
                    labelB[i] = bb > 0 ? bId : a; labelC[i] = bc > 0 ? cId2 : a; labelD[i] = be > 0 ? eId : a;
                    w1[i] = bb; w2[i] = bc; w3[i] = be; blend[i] = (byte)Mathf.Min(255, bb + bc + be);
                }
            }

            // 3b) v2: transparent pixels (mesh vertices in empty space) copy the weights of the nearest opaque
            //     pixel, so the motion field stays continuous with each part's outline and only switches in the
            //     middle of a transparent gap (invisible), never on the art itself.
            if (UseGeodesicSeams)
            {
                var near = new int[w * h];
                for (int i = 0; i < near.Length; i++) near[i] = solid[i] ? i : -1;
                Chamfer(solid, w, h, near, out _);
                for (int i = 0; i < near.Length; i++)
                {
                    int j = near[i];
                    if (solid[i] || j < 0 || ground[i] || staticDist[i] < StaticHardZonePx) continue;
                    if (label[i] != label[j] && HiFiIdleRig.IsGroundPixel(label[j], i / w + 0.5f)) continue; // keep the ground set unchanged
                    label[i] = label[j]; id0[i] = id0[j]; // empty pixel belongs to the nearest art pixel's part
                    labelB[i] = labelB[j]; labelC[i] = labelC[j]; labelD[i] = labelD[j];
                    w1[i] = w1[j]; w2[i] = w2[j]; w3[i] = w3[j]; blend[i] = blend[j];
                }
            }

            // 4a) right arm: the wrist (grip on the umbrella) must be the fixed root, the shoulder the moving tip.
            foreach (var p in parts)
                if (p.Kind == PartKind.ArmR && p.root.x < p.tip.x) { var t0 = p.root; p.root = p.tip; p.tip = t0; }

            // 4b) hidden roots (tails behind the skirt, twintails under the hair tie, chest under the belt):
            //     move each flexible root along root->tip to where the part becomes visible, so the
            //     visible base has weight 0 and only the free end moves.
            NormalizeVisibleRoots(parts, label, srcPx, w);

            // 4c) legs bend from the ankle (root, fixed) to the hip (tip); umbrella pivots on its ground tip;
            //     the grip hand is a rigid point at its centroid.
            SetGroundRig(parts, label, srcPx, w, h);

            // 4) tassel parents: nearest non-tassel part around the tassel root.
            foreach (var p in parts)
            {
                p.parentId = 0;
                if (p.Kind != PartKind.Tassel) continue;
                p.parentId = NearestNonTassel(label, w, h, p.root);
            }

            parts.Sort((x, y) => x.id.CompareTo(y.id));
            return new Result
            {
                Width = w, Height = h, Label = label, Id0 = id0, LabelB = labelB, LabelC = labelC, LabelD = labelD, W1 = w1, W2 = w2, W3 = w3, Blend = blend,
                StaticDistance = staticDistByte, SourceDescription = desc,
                UnlabeledOpaqueFilled = unlabeledOpaque,
                Rig = new RigBaked { source = desc, width = w, height = h, parts = parts },
            };
        }

        public const float VisibleRootPercentile = 0.02f;

        static void NormalizeVisibleRoots(List<RigPart> parts, int[] label, Color32[] srcPx, int w)
        {
            var proj = new Dictionary<int, List<float>>();
            var byId = new Dictionary<int, RigPart>();
            foreach (var p in parts)
                if (p.Mode == PartMode.Flex && p.Kind != PartKind.ArmR) { proj[p.id] = new List<float>(); byId[p.id] = p; }
            for (int i = 0; i < label.Length; i++)
            {
                if (srcPx[i].a <= 8 || !proj.TryGetValue(label[i], out var list)) continue;
                var p = byId[label[i]];
                Vector2 ax = p.tip - p.root;
                list.Add(Vector2.Dot(new Vector2(i % w + 0.5f, i / w + 0.5f) - p.root, ax) / Mathf.Max(ax.sqrMagnitude, 1e-4f));
            }
            foreach (var kv in proj)
            {
                if (kv.Value.Count == 0) continue;
                kv.Value.Sort();
                float tMin = Mathf.Clamp(kv.Value[Mathf.FloorToInt(VisibleRootPercentile * (kv.Value.Count - 1))], 0f, 0.9f);
                var p = byId[kv.Key];
                p.root += (p.tip - p.root) * tMin;
            }
        }

        static void SetGroundRig(List<RigPart> parts, int[] label, Color32[] srcPx, int w, int h)
        {
            Vector2 Centroid(int id, Func<float, bool> rowFilter)
            {
                double sx = 0, sy = 0; int n = 0;
                for (int i = 0; i < label.Length; i++)
                {
                    if (label[i] != id || srcPx[i].a <= 8) continue;
                    float y = i / w + 0.5f;
                    if (!rowFilter(y)) continue;
                    sx += i % w + 0.5f; sy += y; n++;
                }
                return n == 0 ? Vector2.zero : new Vector2((float)(sx / n), (float)(sy / n));
            }
            foreach (var p in parts)
            {
                switch (p.Kind)
                {
                    case PartKind.Legs:
                    {
                        float x = Centroid(1, _ => true).x;
                        p.root = new Vector2(x, HiFiIdleRig.GroundLegsMaxY);
                        p.tip = new Vector2(x, h - 620f); // hip line (top-left y 620)
                        break;
                    }
                    case PartKind.Umbrella:
                    {
                        // Lowest 6 rows of the umbrella = ferrule touching the ground.
                        float minY = float.MaxValue;
                        for (int i = 0; i < label.Length; i++) if (label[i] == 2 && srcPx[i].a > 8) minY = Mathf.Min(minY, i / w + 0.5f);
                        var tip = Centroid(2, y => y <= minY + 6f);
                        p.root = p.tip = tip;
                        break;
                    }
                    case PartKind.GripHand:
                        p.root = p.tip = Centroid(3, _ => true);
                        break;
                }
            }
        }

        static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        public static int NearestNonTasselPublic(int[] label, int w, int h, Vector2 root) => NearestNonTassel(label, w, h, root);

        static int NearestNonTassel(int[] label, int w, int h, Vector2 root)
        {
            int cx = Mathf.Clamp(Mathf.RoundToInt(root.x), 0, w - 1), cy = Mathf.Clamp(Mathf.RoundToInt(root.y), 0, h - 1);
            for (int r = 0; r < 200; r++)
            for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                int x = cx + dx, y = cy + dy;
                if (x < 0 || y < 0 || x >= w || y >= h) continue;
                int id = label[y * w + x];
                var k = HiFiIdleRig.KindOf(id);
                if (id != 0 && k != PartKind.Tassel && k != PartKind.Talisman) return id;
            }
            return 0;
        }

        // ---- stage A: polygons --------------------------------------------------------------------
        static List<RigPart> LabelFromTemplate(int[] label, Color32[] srcPx, int w, int h)
        {
            var json = File.ReadAllText(Path.Combine(ProjectRoot, HiFiIdlePaths.TemplateJson));
            var parts = HiFiIdleRig.Parse(json, h, out var raw);
            foreach (var p in raw.parts)
            {
                if (p.polys == null) continue;
                foreach (var poly in p.polys)
                {
                    if (poly.pts == null || poly.pts.Length < 6) continue;
                    var pts = new Vector2[poly.pts.Length / 2];
                    for (int k = 0; k < pts.Length; k++) pts[k] = new Vector2(poly.pts[2 * k], h - poly.pts[2 * k + 1]);
                    FillPolygon(pts, w, h, (x, y) => { int i = y * w + x; if (srcPx[i].a > 0) label[i] = p.id; });
                }
            }
            return parts;
        }

        /// <summary>Even-odd scanline fill at pixel centres.</summary>
        public static void FillPolygon(Vector2[] pts, int w, int h, Action<int, int> plot)
        {
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (var p in pts) { minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
            int y0 = Mathf.Max(0, Mathf.FloorToInt(minY)), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(maxY));
            var xs = new List<float>();
            for (int y = y0; y <= y1; y++)
            {
                float sy = y + 0.5f;
                xs.Clear();
                for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
                {
                    Vector2 a = pts[i], b = pts[j];
                    if ((a.y > sy) != (b.y > sy)) xs.Add(a.x + (sy - a.y) / (b.y - a.y) * (b.x - a.x));
                }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                {
                    int xa = Mathf.Max(0, Mathf.CeilToInt(xs[k] - 0.5f)), xb = Mathf.Min(w - 1, Mathf.FloorToInt(xs[k + 1] - 0.5f));
                    for (int x = xa; x <= xb; x++) plot(x, y);
                }
            }
        }

        // ---- stage B: Codex partmap ---------------------------------------------------------------
        public static int IdFromPartmapColor(Color32 c)
        {
            if (c.a == 0) return 0;
            foreach (var kv in PartmapColors) if (kv.Value.r == c.r && kv.Value.g == c.g && kv.Value.b == c.b) return kv.Key;
            return -1;
        }

        public static readonly Dictionary<int, Color32> PartmapColors = BuildPartmapColors();

        static Dictionary<int, Color32> BuildPartmapColors()
        {
            var d = new Dictionary<int, Color32>
            {
                {1, new Color32(40, 40, 40, 255)}, {2, new Color32(60, 60, 120, 255)}, {3, new Color32(90, 90, 160, 255)},
                {4, new Color32(120, 80, 40, 255)}, {5, new Color32(200, 120, 40, 255)}, {6, new Color32(220, 60, 60, 255)},
                {7, new Color32(240, 140, 140, 255)}, {8, new Color32(255, 220, 180, 255)}, {9, new Color32(60, 160, 60, 255)},
                {10, new Color32(60, 200, 120, 255)}, {11, new Color32(40, 120, 220, 255)}, {12, new Color32(80, 160, 240, 255)},
                {13, new Color32(180, 80, 220, 255)}, {14, new Color32(210, 120, 240, 255)}, {15, new Color32(255, 0, 255, 255)},
                {16, new Color32(255, 100, 255, 255)}, {40, new Color32(255, 255, 0, 255)},
            };
            for (int n = 0; n < 10; n++) d[20 + n] = new Color32(0, (byte)(200 + 5 * n), 200, 255);
            for (int n = 0; n < 10; n++) d[30 + n] = new Color32(255, 200, (byte)(25 * n), 255);
            for (int n = 0; n < 3; n++) d[41 + n] = new Color32(255, 255, (byte)(215 - 40 * n), 255);
            return d;
        }

        static List<RigPart> LabelFromCodexPartmap(int[] label, Color32[] srcPx, int w, int h, string partmapPng = null, string rigJson = null)
        {
            var map = LoadPng(Path.Combine(ProjectRoot, partmapPng ?? CodexPartmapPng));
            if (map.width != w || map.height != h) throw new InvalidDataException($"Partmap {map.width}x{map.height} != source {w}x{h}");
            var mp = map.GetPixels32();
            UnityEngine.Object.DestroyImmediate(map);
            int unknown = 0;
            for (int i = 0; i < mp.Length; i++)
            {
                if (srcPx[i].a == 0) continue;
                int id = IdFromPartmapColor(mp[i]);
                if (id < 0) { unknown++; continue; }
                label[i] = id;
            }
            if (unknown > 0) Debug.LogWarning($"[KAGURA][HiFiIdle] Partmap: {unknown} pixels with unknown colours (filled by nearest part).");
            var parts = HiFiIdleRig.Parse(File.ReadAllText(Path.Combine(ProjectRoot, rigJson ?? CodexRigJson)), h, out _);
            return parts;
        }

        // ---- helpers ------------------------------------------------------------------------------
        public static Texture2D LoadPng(string fullPath)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            if (!tex.LoadImage(File.ReadAllBytes(fullPath), false)) throw new InvalidDataException("Cannot decode " + fullPath);
            return tex;
        }

        /// <summary>
        /// Two-pass 3-4 chamfer distance (in px, /3) from seed pixels; optionally propagates the seed's label.
        /// </summary>
        /// <summary>
        /// 3-4 chamfer distance that only travels through <paramref name="passable"/> pixels (opaque art), limited to
        /// the seeds' bounding box grown by <paramref name="maxDist"/>. Pixels separated from the seeds by a
        /// transparent gap get no distance (float.MaxValue), so parts that merely face each other across empty
        /// space never blend (Codex art review v1, hotspot A). Repeated sweeps follow concave paths.
        /// </summary>
        public static void GeodesicChamfer(bool[] seed, bool[] passable, int w, int h, float maxDist, int sweeps, float[] distPx, int[] nearest = null)
        {
            const int Inf = int.MaxValue / 4;
            int x0 = w, y0 = h, x1 = -1, y1 = -1;
            for (int i = 0; i < seed.Length; i++)
                if (seed[i]) { int x = i % w, y = i / w; if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            for (int i = 0; i < distPx.Length; i++) distPx[i] = float.MaxValue;
            if (nearest != null) for (int i = 0; i < nearest.Length; i++) nearest[i] = -1;
            if (x1 < 0) return;
            int g = Mathf.CeilToInt(maxDist) + 2;
            x0 = Mathf.Max(0, x0 - g); y0 = Mathf.Max(0, y0 - g); x1 = Mathf.Min(w - 1, x1 + g); y1 = Mathf.Min(h - 1, y1 + g);
            int bw = x1 - x0 + 1, bh = y1 - y0 + 1;
            var d = new int[bw * bh];
            var src = new int[bw * bh];
            for (int y = 0; y < bh; y++)
            for (int x = 0; x < bw; x++)
            {
                int gi = (y + y0) * w + x + x0;
                d[y * bw + x] = seed[gi] ? 0 : Inf;
                src[y * bw + x] = seed[gi] ? gi : -1;
            }
            void Take(int i, int j, int cost, ref int v) { if (d[j] + cost < v) { v = d[j] + cost; src[i] = src[j]; } }
            // Transparent pixels can be crossed, but cost GapCostMultiplier times more: a hairline gap between
            // strands is bridged, a real gap (tassel vs fur, sleeve vs tail) is not.
            int Mul(int bx, int by) => passable[(by + y0) * w + bx + x0] ? 1 : GapCostMultiplier;
            for (int it = 0; it < sweeps; it++)
            {
                for (int y = 0; y < bh; y++)
                for (int x = 0; x < bw; x++)
                {
                    int i = y * bw + x;
                    if (d[i] == 0) continue;
                    int m = Mul(x, y), a3 = 3 * m, a4 = 4 * m;
                    int v = d[i];
                    if (x > 0) Take(i, i - 1, a3, ref v);
                    if (y > 0) { Take(i, i - bw, a3, ref v); if (x > 0) Take(i, i - bw - 1, a4, ref v); if (x < bw - 1) Take(i, i - bw + 1, a4, ref v); }
                    d[i] = v;
                }
                for (int y = bh - 1; y >= 0; y--)
                for (int x = bw - 1; x >= 0; x--)
                {
                    int i = y * bw + x;
                    if (d[i] == 0) continue;
                    int m = Mul(x, y), a3 = 3 * m, a4 = 4 * m;
                    int v = d[i];
                    if (x < bw - 1) Take(i, i + 1, a3, ref v);
                    if (y < bh - 1) { Take(i, i + bw, a3, ref v); if (x < bw - 1) Take(i, i + bw + 1, a4, ref v); if (x > 0) Take(i, i + bw - 1, a4, ref v); }
                    d[i] = v;
                }
            }
            for (int y = 0; y < bh; y++)
            for (int x = 0; x < bw; x++)
            {
                int v = d[y * bw + x];
                if (v < Inf) { distPx[(y + y0) * w + x + x0] = v / 3f; if (nearest != null) nearest[(y + y0) * w + x + x0] = src[y * bw + x]; }
            }
        }

        public static void Chamfer(bool[] seed, int w, int h, int[] labels, out float[] distPx)
        {
            const int Inf = int.MaxValue / 4;
            var d = new int[w * h];
            for (int i = 0; i < d.Length; i++) d[i] = seed[i] ? 0 : Inf;

            void Relax(int i, int j, int cost)
            {
                int v = d[j] + cost;
                if (v < d[i]) { d[i] = v; if (labels != null) labels[i] = labels[j]; }
            }

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (x > 0) Relax(i, i - 1, 3);
                if (y > 0)
                {
                    Relax(i, i - w, 3);
                    if (x > 0) Relax(i, i - w - 1, 4);
                    if (x < w - 1) Relax(i, i - w + 1, 4);
                }
            }
            for (int y = h - 1; y >= 0; y--)
            for (int x = w - 1; x >= 0; x--)
            {
                int i = y * w + x;
                if (x < w - 1) Relax(i, i + 1, 3);
                if (y < h - 1)
                {
                    Relax(i, i + w, 3);
                    if (x < w - 1) Relax(i, i + w + 1, 4);
                    if (x > 0) Relax(i, i + w - 1, 4);
                }
            }
            distPx = new float[d.Length];
            for (int i = 0; i < d.Length; i++) distPx[i] = d[i] >= Inf ? float.MaxValue : d[i] / 3f;
        }
    }
}
