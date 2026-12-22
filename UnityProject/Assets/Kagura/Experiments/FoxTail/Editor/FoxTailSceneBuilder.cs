using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Kagura.Experiments.HiFiIdle;
using Kagura.Experiments.HiFiIdle.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Kagura.Experiments.FoxTail.EditorTools
{
    /// <summary>
    /// Fox tail phase 1 (isolated experiment). Reads ArtSource/Approved and the Codex controls draft read-only, writes only
    /// Assets/Kagura/Experiments/FoxTail/{Generated,Scenes}. The HiFi Idle experiment is used read-only (its F01 sprite,
    /// shader graph material, expression atlas and C-lite assets); its files, presets and scene are never written.
    ///   1) re-checks both Approved manifests: approved:true, file count, SHA-256 of every PNG; F01 and partmap_v004 SHAs
    ///   2) copies body_clean_v001 + tail_01..09 into Generated, imported exactly like F01 (PPU 100, full canvas,
    ///      pivot bottom centre, bilinear, no mips, uncompressed, readable)
    ///   3) bakes the body mask from partmap_v004 with the eight old tail ids (20-27) removed: their pixels are handed
    ///      to the surrounding parts, so the reconstructed sleeve / skirt / leg pixels move with those parts
    ///   4) writes fox_tail_rig.json (pivot = manifest root_px, guide = controls_draft guide, default hanging points)
    ///   5) builds Scenes/FoxTailPhase1.unity = the HiFi Idle scene layout (legacy body, C-lite, expressions, panel)
    ///      + the clean body + the FoxTailController (tails are created at runtime)
    /// Batch: -executeMethod Kagura.Experiments.FoxTail.EditorTools.FoxTailSceneBuilder.RunBatch
    /// </summary>
    public static class FoxTailSceneBuilder
    {
        public const string BodyManifest = FoxTailPaths.ApprovedBodyDir + "/manifest.json";
        public const string TailManifest = FoxTailPaths.ApprovedTailDir + "/manifest.json";
        public const string MaterialPath = FoxTailPaths.GeneratedDir + "/M_FoxTail.mat";
        public const string ShaderName = "Kagura/Experiments/FoxTailSprite";
        public const string BakeReport = FoxTailPaths.GeneratedDir + "/fox_body_mask_report.txt";
        public static readonly int[] OldTailIds = { 20, 21, 22, 23, 24, 25, 26, 27 };

        /// <summary>
        /// Provisional default hanging points (source px, top-left) for the PNG pivots. 01 / 04 / 06 keep their drawn
        /// roots; the six tails drawn around the local pivot (627,627) get distinct points behind the pelvis, next to
        /// the drawn roots (610,552) / (620,539) / (695,557). Arrangement NOT decided: every value is adjustable.
        /// </summary>
        public static readonly Dictionary<int, Vector2> DefaultHang = new Dictionary<int, Vector2>
        {
            { 1, new Vector2(620, 539) }, { 4, new Vector2(695, 557) }, { 6, new Vector2(610, 552) },
            { 2, new Vector2(628, 548) }, { 3, new Vector2(606, 560) }, { 5, new Vector2(632, 566) },
            { 7, new Vector2(618, 540) }, { 8, new Vector2(600, 570) }, { 9, new Vector2(640, 556) },
        };

        static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        public static string Full(string rel) => Path.GetFullPath(Path.Combine(ProjectRoot, rel));
        static void Require(bool ok, string msg) { if (!ok) throw new InvalidDataException("[KAGURA][FoxTail] " + msg); }

        [MenuItem("Tools/Project KAGURA/Experiments/Fox Tail/Build Phase 1 Scene")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
        }

        public static void RunBatch()
        {
            int code = 0;
            try { BuildAll(); }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        // ---- 2026-12-16: tail set = the collapsed Idle of tail_poses_v003 (user approved the import in the project thread,
        //      reply "核准" to the request to import tail_idle_v002 01/03/04/05/06/08 and the imagegen 09; 02/07 long tails were
        //      already approved). The Codex manifest still says approved:false, so the bytes are pinned here.
        public const string IdleDir = "../ArtSource/Animation/Experiment_HiFiIdle/tail_poses_v003";
        public static readonly Dictionary<string, string> IdlePinned = new Dictionary<string, string>
        {
            { "Idle/tail_01.png", "66b1b77e16295504b2529ffef0ca09e2d03ae70bdf3fcb9ba22d77f280c32fc3" },
            { "Idle/tail_02.png", "288b610518fe8b0f995f5fe5edd53480ae3665671b6efb2d370f1465c60ffbb2" },
            { "Idle/tail_03.png", "5f84beb6a036b45c314becff7b15b43356cdb900f9492d022631af02b72ed165" },
            { "Idle/tail_04.png", "0929c56e785c398eaf96366681ab56915f8def0c42be741af294ee0952a07596" },
            { "Idle/tail_05.png", "cb7b672df0fa851117d879b2449c06b90b9f8989dc14274b452fd83cd0ad805b" },
            { "Idle/tail_06.png", "06033d4eb0497d6a92b2c724f76e2e2c4cfec6d80fd50356ce26bea06f0ff038" },
            { "Idle/tail_07.png", "22aa2f0b364e31fcf5811fe5cad1961c405506cbd589591c090840200c6be466" },
            { "Idle/tail_08.png", "e53ade7ec611a8094d762c83e6067e129ee60a2cf05eb873229e6e65330dc7a9" },
            { "Idle/tail_09.png", "ddd337d728f5a21bd06885488011421d0d5edfe68e9eb72a92915bb7ccf8b7bd" },
            { "manifest.json", "1afc83ed51f4580a48922846882697c1add3e512ccf5638f189dbdd0d7c0cd1d" },
        };
        public static bool UseIdleV003 => File.Exists(Full(IdleDir + "/manifest.json"));

        /// <summary>The user's Idle arrangement (dragged in the Editor and saved to fox_tail_preset.json, 2026-12-17):
        /// 07 and 02 raised behind the hair, 06 a little out, 09 out to the right at hip height. Hanging points stay behind the body.</summary>
        /// <summary>Transition targets that differ from Codex's A / B rotation (deg). 07 at Codex A (-22) / B (-30) stands
        /// straight up past the left twin-tail and reads as hair (user, 2026-12-16); fanned out to the upper left instead
        /// (offline check: Evidence/ClaudeCode/HiFiIdle/tail_transition_v001/head_t07_m45.png). Art and manifest untouched.</summary>
        public static readonly Dictionary<(int n, string pose), float> PoseRotOverride = new Dictionary<(int, string), float>
        {
            { (7, "A"), -45f }, { (7, "B"), -55f },
        };

        public static readonly Dictionary<int, (Vector2 offset, float angle)> UserIdleLayout = new Dictionary<int, (Vector2, float)>
        {
            { 2, (new Vector2(-56.96f, -88.61f), 4.557f) }, { 6, (new Vector2(15.82f, 15.82f), 0f) },
            { 7, (new Vector2(69.62f, -72.79f), 0f) }, { 9, (new Vector2(94.94f, 12.66f), -34.177f) },
        };

        public static void BuildAll()
        {
            var tailMan = VerifyApproved();
            Directory.CreateDirectory(Full(FoxTailPaths.GeneratedDir));
            Directory.CreateDirectory(Full(Path.GetDirectoryName(FoxTailPaths.ScenePath)));
            Directory.CreateDirectory(Full(FoxTailPaths.Root + "/Presets"));
            AssetDatabase.Refresh();

            File.Copy(Full(FoxTailPaths.ApprovedBodyDir + "/body_clean_v001.png"), Full(FoxTailPaths.BodyPng), true);
            bool idle = UseIdleV003;
            if (idle) foreach (var kv in IdlePinned) Require(HiFiIdleExpressionBuilder.Sha(Full(IdleDir + "/" + kv.Key)) == kv.Value, "tail_poses_v003 differs from the approved file: " + kv.Key);
            for (int n = 1; n <= FoxTailPaths.TailCount; n++)
                File.Copy(Full(idle ? $"{IdleDir}/Idle/tail_{n:00}.png" : $"{FoxTailPaths.ApprovedTailDir}/tail_{n:00}.png"), Full(FoxTailPaths.TailPng(n)), true);
            AssetDatabase.Refresh();
            HiFiIdleSceneBuilder.ConfigureSprite(FoxTailPaths.BodyPng, readable: true, compressed: false);
            for (int n = 1; n <= FoxTailPaths.TailCount; n++) HiFiIdleSceneBuilder.ConfigureSprite(FoxTailPaths.TailPng(n), readable: true, compressed: false);
            // the copies must still be the approved bytes
            Require(HiFiIdleExpressionBuilder.Sha(Full(FoxTailPaths.BodyPng)) == ApprovedSha(BodyManifest, "body_clean_v001.png"), "copied body differs");

            CopyApprovedV007();
            RestoreF01Edge();
            HiFiIdleSceneBuilder.ConfigureSprite(FoxTailPaths.BodyEdgePng, readable: true, compressed: false);

            BakeBodyMask();
            if (idle) WriteRigIdleV003(); else WriteRig(tailMan);
            var mat = EnsureTailMaterial();
            BuildScene(mat);
        }

        // ---------------------------------------------------------------- 1) approval
        public static string ApprovedSha(string manifestRel, string file)
        {
            var m = FoxTailMiniJson.Parse(File.ReadAllText(Full(manifestRel)));
            return (string)FoxTailMiniJson.Obj(m, "files")[file];
        }

        /// <summary>Re-checks both Approved manifests and the pinned inputs. Returns the parsed tail manifest.</summary>
        public static object VerifyApproved()
        {
            var log = new StringBuilder();
            foreach (var (rel, count) in new[] { (BodyManifest, 1), (TailManifest, FoxTailPaths.TailCount) })
            {
                Require(File.Exists(Full(rel)), "Approved manifest missing: " + rel);
                var m = FoxTailMiniJson.Parse(File.ReadAllText(Full(rel)));
                Require(FoxTailMiniJson.Has(m, "approved") && (bool)((Dictionary<string, object>)m)["approved"], "manifest is not approved: " + rel);
                var files = FoxTailMiniJson.Obj(m, "files");
                Require(files.Count == count, $"{rel}: {files.Count} files listed, {count} expected");
                var dir = Path.GetDirectoryName(Full(rel));
                var pngs = Directory.GetFiles(dir, "*.png").Select(Path.GetFileName).OrderBy(x => x).ToArray();
                Require(pngs.SequenceEqual(files.Keys.OrderBy(x => x)), $"{rel}: PNGs on disk ({string.Join(",", pngs)}) differ from the manifest");
                foreach (var kv in files)
                {
                    var sha = HiFiIdleExpressionBuilder.Sha(Path.Combine(dir, kv.Key));
                    Require(sha == (string)kv.Value, $"SHA-256 of {kv.Key} differs from the approved manifest");
                    log.AppendLine($"{kv.Key} {sha} ok");
                }
            }
            var body = FoxTailMiniJson.Parse(File.ReadAllText(Full(BodyManifest)));
            Require((string)((Dictionary<string, object>)body)["source_sha256"] == HiFiIdleExpressionBuilder.F01Sha, "body_clean was not made from F01");
            Require(HiFiIdleExpressionBuilder.Sha(Full(HiFiIdlePaths.SourcePng)) == HiFiIdleExpressionBuilder.F01Sha, "HiFi Source/kagura_f01.png is not F01");
            foreach (var p in new[] { HiFiIdleCliteBuilder.PartmapDir + "/f01_partmap_v004.png", HiFiIdleCliteBuilder.PartmapDir + "/f01_rig_v004.json" })
                Require(HiFiIdleExpressionBuilder.Sha(Full(p)) == HiFiIdleCliteBuilder.Pinned[p], "partmap_v004 differs from the approved file: " + p);
            Require(File.Exists(Full(FoxTailPaths.ControlsDraft)), "controls_draft.json missing: " + FoxTailPaths.ControlsDraft);
            Debug.Log("[KAGURA][FoxTail] approved sources verified:\n" + log);
            return FoxTailMiniJson.Parse(File.ReadAllText(Full(TailManifest)));
        }

        /// <summary>Nine tails v007, approved by the user 2026-12-17 (handoff HANDOFF_CLAUDE.md): copied byte for byte
        /// under FoxTail/Generated after the SHA-256 of its approved manifest checks out. Missing package = no v007.</summary>
        public const string V007Dir = "../ArtSource/Approved/HiFiIdle/nine_tails_breath50_vertical_idle_v007";
        public const string V007Sha = "3a58b539d10320d8ac2a6b904f276729acb1810125844afb314ba197a7202a9a";
        static void CopyApprovedV007()
        {
            var src = Full(V007Dir + "/nine_tails_vertical_v007.bytes");
            if (!File.Exists(src)) { Debug.LogWarning("[KAGURA][FoxTail] v007 package missing: " + src); return; }
            Require(HiFiIdleExpressionBuilder.Sha(src) == V007Sha, "nine_tails_vertical_v007.bytes differs from the approved file");
            var man = File.ReadAllText(Full(V007Dir + "/manifest.json"));
            Require(man.Contains(V007Sha), "v007 manifest does not list the approved SHA-256");
            File.Copy(src, Full(FoxTailPaths.NineV007Bytes), true);
            AssetDatabase.ImportAsset(FoxTailPaths.NineV007Bytes, ImportAssetOptions.ForceUpdate);
        }

        public const string EdgeReport = FoxTailPaths.GeneratedDir + "/fox_body_edge_report.txt";

        /// <summary>
        /// body_clean_v001 lost F01's faint outer outline (alpha ~5-90, 1 px) and holds other RGB under alpha 0. The user
        /// approved restoring it on 2026-12-16 ("你說要補上的地方我授權讓你直接改了"). Only F01's own samples are used and
        /// the approved PNG is untouched; the result is a separate Generated texture:
        ///   restore  = body alpha 0, F01 alpha > 0, within 2 px of the body, and more than 4 px from the removed old-tail
        ///              area (F01 alpha >= 128 where the body is empty), so no old tail fur comes back
        ///   colour   = for the other empty texels within 2 px of the body (same tail clearance), F01's RGB with alpha 0, so
        ///              bilinear filtering at the outline blends the same colours as F01
        /// </summary>
        public static void RestoreF01Edge()
        {
            var bt = HiFiIdleMaskBaker.LoadPng(Full(FoxTailPaths.BodyPng));
            var ft = HiFiIdleMaskBaker.LoadPng(Full(HiFiIdlePaths.SourcePng));
            int w = bt.width, h = bt.height;
            Require(ft.width == w && ft.height == h, "F01 size");
            var b = bt.GetPixels32(); var f = ft.GetPixels32();
            Object.DestroyImmediate(bt); Object.DestroyImmediate(ft);
            var body = new bool[w * h]; var removed = new bool[w * h];
            for (int i = 0; i < b.Length; i++) { body[i] = b[i].a > 0; removed[i] = b[i].a == 0 && f[i].a >= 128; }
            var nearBody = Dilate(body, w, h, 2);
            var nearTail = Dilate(removed, w, h, 4);
            var o = (Color32[])b.Clone();
            int restored = 0, recoloured = 0, head = 0;
            for (int i = 0; i < o.Length; i++)
            {
                if (body[i] || !nearBody[i] || nearTail[i]) continue;
                if (f[i].a > 0) { o[i] = f[i]; restored++; if (h - 1 - i / w < 300) head++; }
                else { o[i] = new Color32(f[i].r, f[i].g, f[i].b, 0); recoloured++; }
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(o); t.Apply(false);
            File.WriteAllBytes(Full(FoxTailPaths.BodyEdgePng), t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(FoxTailPaths.BodyEdgePng, ImportAssetOptions.ForceUpdate);
            var rep = $"# body_clean_v001 + F01 outline (generated)\nrestored F01 outline texels: {restored} (head band y < 300: {head})\nempty texels given F01 RGB (alpha 0): {recoloured}\nrule: within 2 px of the body, more than 4 px from the removed old-tail area; F01 samples only\n";
            File.WriteAllText(Full(EdgeReport), rep);
            Debug.Log("[KAGURA][FoxTail] " + rep);
        }

        /// <summary>Square (Chebyshev) dilation by r texels.</summary>
        static bool[] Dilate(bool[] src, int w, int h, int r)
        {
            var tmp = new bool[src.Length]; var o = new bool[src.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool v = false;
                    for (int d = -r; d <= r && !v; d++) { int xx = x + d; v = xx >= 0 && xx < w && src[y * w + xx]; }
                    tmp[y * w + x] = v;
                }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool v = false;
                    for (int d = -r; d <= r && !v; d++) { int yy = y + d; v = yy >= 0 && yy < h && tmp[yy * w + x]; }
                    o[y * w + x] = v;
                }
            return o;
        }

        // ---------------------------------------------------------------- 3) body mask
        public static void BakeBodyMask()
        {
            var opts = new HiFiIdleMaskBaker.BodyOptions
            {
                PartmapPng = HiFiIdleCliteBuilder.PartmapDir + "/f01_partmap_v004.png",
                RigJson = HiFiIdleCliteBuilder.PartmapDir + "/f01_rig_v004.json",
                Description = "Codex partmap_v004 with the old tail ids 20-27 removed (fox tail phase 1, body_clean_v001)",
                LayerIds = new HashSet<int>(OldTailIds),
            };
            var r = HiFiIdleMaskBaker.Bake(HiFiIdleMaskBaker.MaskSource.CodexPartmap, opts);
            int w = r.Width, h = r.Height;
            var bodyTex = HiFiIdleMaskBaker.LoadPng(Full(FoxTailPaths.BodyPng));
            Require(bodyTex.width == w && bodyTex.height == h, "body size");
            var body = bodyTex.GetPixels32();
            Object.DestroyImmediate(bodyTex);

            var tail = new HashSet<int>(OldTailIds);
            int reassigned = 0, bad = 0;
            var to = new SortedDictionary<int, int>();
            for (int i = 0; i < w * h; i++)
            {
                if (tail.Contains(r.Id0[i]) || (r.W1[i] > 0 && tail.Contains(r.LabelB[i])) || (r.W2[i] > 0 && tail.Contains(r.LabelC[i])) || (r.W3[i] > 0 && tail.Contains(r.LabelD[i]))) bad++;
                if (body[i].a > 0 && tail.Contains(opts.OriginalLabel[i]))
                {
                    reassigned++;
                    to.TryGetValue(r.Id0[i], out int c); to[r.Id0[i]] = c + 1;
                }
            }
            Require(bad == 0, $"{bad} mask pixels still reference an old tail id");
            var mask = new Color32[w * h];
            for (int i = 0; i < mask.Length; i++) mask[i] = new Color32((byte)r.Id0[i], (byte)r.LabelB[i], (byte)r.LabelC[i], r.StaticDistance[i]);
            WritePng(FoxTailPaths.BodyMaskPng, mask, w, h);
            var wts = new Color32[w * h];
            for (int i = 0; i < wts.Length; i++) wts[i] = new Color32(r.W1[i], r.W2[i], (byte)r.LabelD[i], r.W3[i]);
            WritePng(FoxTailPaths.BodyWeightsPng, wts, w, h);
            foreach (var m in new[] { FoxTailPaths.BodyMaskPng, FoxTailPaths.BodyWeightsPng }) HiFiIdleMaskBaker.ConfigureMaskImporter(m);

            var rep = new StringBuilder();
            rep.AppendLine("# fox tail phase 1 body mask bake (generated)");
            rep.AppendLine("source: " + opts.Description);
            rep.AppendLine($"mask pixels still referencing ids 20-27: {bad}");
            rep.AppendLine($"opaque body_clean pixels that were old-tail pixels in partmap_v004 (reconstructed areas): {reassigned}");
            rep.AppendLine("  now driven by: " + string.Join(", ", to.Select(kv => $"id {kv.Key} ({PartName(kv.Key)}): {kv.Value}")));
            rep.AppendLine("note: the baker measures seam distances through F01 alpha (the old tail area counts as solid), not body_clean alpha.");
            File.WriteAllText(Full(BakeReport), rep.ToString());
            Debug.Log("[KAGURA][FoxTail] " + rep);
        }

        static string PartName(int id) => id switch
        {
            1 => "legs_boots", 2 => "umbrella", 3 => "grip_hand", 4 => "pelvis_skirt", 5 => "belt_obi", 6 => "torso_chest", 7 => "neck_collar", 8 => "head",
            9 => "arm_L", 10 => "arm_R", 11 => "sleeve_L", 12 => "sleeve_R", 13 => "twintail_L", 14 => "twintail_R", 15 => "ornament_L", 16 => "ornament_R",
            _ => id >= 30 && id <= 39 ? "tassel" : id == 40 ? "umbrella_charm" : id >= 41 && id <= 43 ? "talisman" : "id" + id,
        };

        static void WritePng(string path, Color32[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            t.SetPixels32(px);
            t.Apply(false);
            File.WriteAllBytes(Full(path), t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }

        // ---------------------------------------------------------------- 4) rig
        public static FoxTailRig WriteRig(object tailManifest)
        {
            var sprites = FoxTailMiniJson.Obj(tailManifest, "sprites");
            var draft = FoxTailMiniJson.Parse(File.ReadAllText(Full(FoxTailPaths.ControlsDraft)));
            var curves = FoxTailMiniJson.Arr(draft, "curves");
            var rig = new FoxTailRig { source = "Approved tail_reconstruction_v003 manifest (pivot, bbox) + controls_draft.json guides (unapproved helper) + provisional hanging points" };
            for (int n = 1; n <= FoxTailPaths.TailCount; n++)
            {
                var sp = (Dictionary<string, object>)sprites[n.ToString("00")];
                var root = (List<object>)sp["root_px"];
                var bbox = ((List<object>)sp["bbox"]).Select(v => (int)FoxTailMiniJson.Num(v)).ToArray();
                var curve = curves.Cast<Dictionary<string, object>>().FirstOrDefault(c => (string)c["name"] == $"tail_{n:00}");
                Require(curve != null, $"controls_draft has no tail_{n:00}");
                var guide = (List<object>)curve["guide"];
                Require(guide.Count >= 2, $"tail_{n:00} guide too short");
                var gx = guide.Select(p => (float)FoxTailMiniJson.Num(((List<object>)p)[0])).ToArray();
                var gy = guide.Select(p => (float)FoxTailMiniJson.Num(((List<object>)p)[1])).ToArray();
                var pivot = new Vector2((float)FoxTailMiniJson.Num(root[0]), (float)FoxTailMiniJson.Num(root[1]));
                Require(Mathf.Abs(gx[0] - pivot.x) < 0.5f && Mathf.Abs(gy[0] - pivot.y) < 0.5f, $"tail_{n:00} guide does not start at the manifest root {pivot}");
                rig.tails.Add(new TailDef
                {
                    n = n, pivot = pivot, defaultHang = DefaultHang[n], guideX = gx, guideY = gy, bbox = bbox,
                    visiblePx = (int)FoxTailMiniJson.Num(sp["visible_px"]),
                });
            }
            File.WriteAllText(Full(FoxTailPaths.RigJson), JsonUtility.ToJson(rig, true));
            AssetDatabase.ImportAsset(FoxTailPaths.RigJson, ImportAssetOptions.ForceUpdate);
            return rig;
        }

        /// <summary>Rig of the collapsed Idle: each PNG is a full 1254 canvas already drawn in place, so pivot = hanging point =
        /// the manifest root, guide = the manifest's Idle guide, order = z + 1 (07 back ... 06 front, all behind the body).</summary>
        public static FoxTailRig WriteRigIdleV003()
        {
            var man = FoxTailMiniJson.Parse(File.ReadAllText(Full(IdleDir + "/manifest.json")));
            var poses = FoxTailMiniJson.Obj(man, "poses");
            var curves = FoxTailMiniJson.Arr(FoxTailMiniJson.Obj(poses, "Idle"), "curves");
            Dictionary<string, object> Curve(string pose, int n) => FoxTailMiniJson.Arr(FoxTailMiniJson.Obj(poses, pose), "curves")
                .Cast<Dictionary<string, object>>().FirstOrDefault(x => (string)x["name"] == $"tail_{n:00}");
            var rig = new FoxTailRig { source = "idle_v003: tail_poses_v003 Idle (user approved 2026-12-16), manifest roots / guides / z" };
            for (int n = 1; n <= FoxTailPaths.TailCount; n++)
            {
                var c = curves.Cast<Dictionary<string, object>>().FirstOrDefault(x => (string)x["name"] == $"tail_{n:00}");
                Require(c != null, $"tail_poses_v003 Idle has no tail_{n:00}");
                var root = (List<object>)c["root"]; var guide = (List<object>)c["guide"];
                var pivot = new Vector2((float)FoxTailMiniJson.Num(root[0]), (float)FoxTailMiniJson.Num(root[1]));
                var gx = guide.Select(p => (float)FoxTailMiniJson.Num(((List<object>)p)[0])).ToArray();
                var gy = guide.Select(p => (float)FoxTailMiniJson.Num(((List<object>)p)[1])).ToArray();
                Require(Mathf.Abs(gx[0] - pivot.x) < 0.5f && Mathf.Abs(gy[0] - pivot.y) < 0.5f, $"tail_{n:00} guide does not start at its root");
                // pose targets Idle / A / B from Codex's pose_transform (+ PoseRotOverride)
                var rot = new float[3]; var bend = new float[3]; float span = 1f, axis = 0f;
                string[] names = { "Idle", "A", "B" };
                for (int k = 0; k < 3; k++)
                {
                    var ck = Curve(names[k], n); Require(ck != null, $"tail_poses_v003 {names[k]} has no tail_{n:00}");
                    var pt = FoxTailMiniJson.Obj(ck, "pose_transform");
                    rot[k] = PoseRotOverride.TryGetValue((n, names[k]), out var ov) ? ov : (float)FoxTailMiniJson.Num(pt["rotation_deg"]);
                    bend[k] = (float)FoxTailMiniJson.Num(pt["bend_deg"]);
                    if (k == 0) { span = Mathf.Max(1f, (float)FoxTailMiniJson.Num(pt["bend_span_px"])); axis = (float)FoxTailMiniJson.Num(pt["axis_rad"]); }
                }
                Vector2 srcPivot = Vector2.zero; float[] sgx = null, sgy = null; int[] sbbox = null;
                if (Mathf.Abs(bend[0]) > 1e-3f)
                {
                    // a curled Idle tail: the guide is the pose model's own centre line, so arc length = the model's s. It
                    // runs to the far end of the source art along its axis (the manifest "tip" is the red tip mark, off the line).
                    var pt0 = FoxTailMiniJson.Obj(c, "pose_transform"); var sr = (List<object>)pt0["source_root"];
                    var srcRoot = new Vector2((float)FoxTailMiniJson.Num(sr[0]), (float)FoxTailMiniJson.Num(sr[1]));
                    var stex = HiFiIdleMaskBaker.LoadPng(Full("../" + (string)c["source"]));
                    var spx = stex.GetPixels32(); int sw = stex.width, sh = stex.height; UnityEngine.Object.DestroyImmediate(stex);
                    float smax = 0f, ca = Mathf.Cos(axis), sa = Mathf.Sin(axis);
                    for (int q = 0; q < spx.Length; q++)
                    {
                        if (spx[q].a == 0) continue;
                        float x = q % sw + 0.5f, y = sh - 1 - q / sw + 0.5f;
                        smax = Mathf.Max(smax, (x - srcRoot.x) * ca + (y - srcRoot.y) * sa);
                    }
                    Require(smax > 50f, $"tail_{n:00}: source art has no length along its axis");
                    // approved straight art (tail_reconstruction_v003): its own mesh draws the tail out of Idle
                    string srcRel = "../" + (string)c["source"], appr = FoxTailPaths.ApprovedTailDir + "/";
                    if (srcRel.StartsWith(appr) && HiFiIdleExpressionBuilder.Sha(Full(srcRel)) == ApprovedSha(TailManifest, Path.GetFileName(srcRel)))
                    {
                        File.Copy(Full(srcRel), Full(FoxTailPaths.TailSrcPng(n)), true);
                        srcPivot = srcRoot;
                        const int SG = 32; sgx = new float[SG + 1]; sgy = new float[SG + 1];
                        for (int g = 0; g <= SG; g++) { float q = smax * g / SG; sgx[g] = srcRoot.x + ca * q; sgy[g] = srcRoot.y + sa * q; }
                        int bx0 = sw, by0 = sh, bx1 = -1, by1 = -1;
                        for (int q = 0; q < spx.Length; q++)
                        {
                            if (spx[q].a == 0) continue;
                            int x = q % sw, y = sh - 1 - q / sw;
                            bx0 = Mathf.Min(bx0, x); bx1 = Mathf.Max(bx1, x); by0 = Mathf.Min(by0, y); by1 = Mathf.Max(by1, y);
                        }
                        sbbox = new[] { bx0, by0, bx1 - bx0 + 1, by1 - by0 + 1 };
                    }
                    int bestK = Mathf.RoundToInt(smax);
                    var line = new List<Vector2> { pivot }; var pp = pivot;
                    for (int q = 1; q <= bestK; q++)
                    {
                        float th = axis + (rot[0] + bend[0] * Mathf.Min(q - 0.5f, span) / span) * Mathf.Deg2Rad;
                        pp += new Vector2(Mathf.Cos(th), Mathf.Sin(th)); line.Add(pp);
                    }
                    const int G = 32;
                    gx = new float[G + 1]; gy = new float[G + 1];
                    for (int g = 0; g <= G; g++) { var q = line[Mathf.RoundToInt((float)bestK * g / G)]; gx[g] = q.x; gy[g] = q.y; }
                }
                var tex = HiFiIdleMaskBaker.LoadPng(Full($"{IdleDir}/Idle/tail_{n:00}.png"));
                var px = tex.GetPixels32(); int w = tex.width, h = tex.height; UnityEngine.Object.DestroyImmediate(tex);
                int x0 = w, y0 = h, x1 = -1, y1 = -1, vis = 0;
                for (int i = 0; i < px.Length; i++)
                {
                    if (px[i].a == 0) continue;
                    int x = i % w, y = h - 1 - i / w; vis++;
                    x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
                }
                rig.tails.Add(new TailDef
                {
                    n = n, pivot = pivot, defaultHang = pivot, guideX = gx, guideY = gy, bbox = new[] { x0, y0, x1 - x0 + 1, y1 - y0 + 1 },
                    visiblePx = vis, order = (int)FoxTailMiniJson.Num(c["z"]) + 1,
                    layoutOffset = UserIdleLayout.TryGetValue(n, out var ul) ? ul.offset : Vector2.zero,
                    layoutAngle = UserIdleLayout.TryGetValue(n, out var ua) ? ua.angle : 0f,
                    poseRot = rot, poseBend = bend, poseSpan = span,
                    srcPivot = srcPivot, srcGuideX = sgx, srcGuideY = sgy, srcBbox = sbbox,
                });
            }
            AssetDatabase.Refresh();
            foreach (var t in rig.tails) if (t.HasSource) HiFiIdleSceneBuilder.ConfigureSprite(FoxTailPaths.TailSrcPng(t.n), readable: true, compressed: false);
            // poses A / B: the default is written only when there is no file (the user's / Codex's edits are never overwritten)
            if (!File.Exists(Full(FoxTailPaths.PosesJson)))
            {
                File.WriteAllText(Full(FoxTailPaths.PosesJson), JsonUtility.ToJson(FoxTailController.DefaultPoses(rig), true));
                Debug.Log("[KAGURA][FoxTail] default poses written: " + FoxTailPaths.PosesJson);
            }
            File.WriteAllText(Full(FoxTailPaths.RigJson), JsonUtility.ToJson(rig, true));
            AssetDatabase.ImportAsset(FoxTailPaths.RigJson, ImportAssetOptions.ForceUpdate);
            return rig;
        }

        static Material EnsureTailMaterial()
        {
            var shader = Shader.Find(ShaderName);
            Require(shader != null, "shader not found: " + ShaderName);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null) { mat = new Material(shader) { name = "M_FoxTail" }; AssetDatabase.CreateAsset(mat, MaterialPath); }
            mat.shader = shader;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        // ---------------------------------------------------------------- 5) scene
        static void BuildScene(Material tailMat)
        {
            var sgMat = AssetDatabase.LoadAssetAtPath<Material>(HiFiIdlePaths.SgMaterial);
            Require(sgMat != null, "HiFi shader graph material missing (build the HiFi Idle scene first): " + HiFiIdlePaths.SgMaterial);
            var rigBaked = AssetDatabase.LoadAssetAtPath<TextAsset>(HiFiIdlePaths.RigBakedJson);
            Require(rigBaked != null, "HiFi baked rig missing: " + HiFiIdlePaths.RigBakedJson);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 6.7f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.11f, 0.12f, 0.17f, 1f);
            cam.transform.position = new Vector3(0, 0, -10);
            camGo.AddComponent<UniversalAdditionalCameraData>();
            var light = new GameObject("Global Light 2D").AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global; light.intensity = 1f; light.color = Color.white;

            var f01 = AssetDatabase.LoadAssetAtPath<Sprite>(HiFiIdlePaths.SourcePng);
            var litDefault = AssetDatabase.LoadAssetAtPath<Material>(HiFiIdleSceneBuilder.SpriteLitDefaultPath);
            var ctrlGo = new GameObject("HiFiIdle_Controller");
            var ctrl = ctrlGo.AddComponent<HiFiIdleController>();
            ctrl.bakedRig = rigBaked;

            var root = new GameObject("Character");
            root.transform.position = new Vector3(0f, -HiFiIdlePaths.SourceSize / (2f * HiFiIdlePaths.PixelsPerUnit), 0f);

            // Legacy = the HiFi Idle exactly as in its own scene (F01 + C-lite tassel layers).
            var animated = NewSprite(root.transform, "Legacy_Animated_F01", f01, sgMat, FoxTailPaths.BodyOrder);
            var mesh = animated.gameObject.AddComponent<HiFiIdleMesh>();
            mesh.cellSizePx = HiFiIdleSceneBuilder.MeshCellPx; mesh.sourceSprite = f01; mesh.paddingCells = 1;
            var tasselSprite = AssetDatabase.LoadAssetAtPath<Sprite>(HiFiIdleCliteBuilder.TasselsPng);
            SpriteRenderer tassels = null;
            if (tasselSprite != null)
            {
                tassels = NewSprite(root.transform, "Legacy_Tassels_Clite_v004", tasselSprite, sgMat, FoxTailPaths.BodyOrder + 1);
                var tm = tassels.gameObject.AddComponent<HiFiIdleMesh>();
                tm.cellSizePx = 4; tm.sourceSprite = tasselSprite; tm.paddingCells = 1;
            }
            var originalClip = NewSprite(root.transform, "OriginalClip_SplitLeft", f01, sgMat, 12);
            var original = NewSprite(root.transform, "Original_SpriteLitDefault", f01, litDefault, 13);
            var frames = HiFiIdleSceneBuilder.ReferenceFramePaths().Select(AssetDatabase.LoadAssetAtPath<Sprite>).Where(s => s != null).ToArray();
            var refSr = NewSprite(root.transform, "V001_Reference", frames.Length > 0 ? frames[0] : null, litDefault, 5);

            // New body: approved tail-less body_clean_v001 (+ F01 outline restored), same mesh / shader / simulation, own mask (old tail ids removed).
            var bodySprite = AssetDatabase.LoadAssetAtPath<Sprite>(FoxTailPaths.BodyEdgePng);
            var body = NewSprite(root.transform, "Body_Clean_v001", bodySprite, sgMat, FoxTailPaths.BodyOrder);
            var bm = body.gameObject.AddComponent<HiFiIdleMesh>();
            bm.cellSizePx = HiFiIdleSceneBuilder.MeshCellPx; bm.sourceSprite = bodySprite; bm.paddingCells = 1;

            var view = ctrlGo.AddComponent<HiFiIdleView>();
            view.controller = ctrl; view.cam = cam;
            view.animated = animated; view.originalClip = originalClip; view.original = original;
            view.reference = refSr; view.referenceFrames = frames;
            view.v1Mask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdlePaths.V1PartMaskPng);
            view.v1Weights = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdlePaths.V1PartWeightsPng);
            refSr.transform.localPosition = new Vector3(view.referenceOffsetX, 0f, 0f);

            HiFiIdleExpressionController expr = null;
            var atlasJson = AssetDatabase.LoadAssetAtPath<TextAsset>(HiFiIdleExpressionBuilder.AtlasJson);
            if (atlasJson != null)
            {
                expr = ctrlGo.AddComponent<HiFiIdleExpressionController>();
                expr.controller = ctrl; expr.atlasJson = atlasJson;
                expr.atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleExpressionBuilder.AtlasPng);
                expr.blinkMask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleExpressionBuilder.BlinkMaskPng);
                expr.spiritMask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleExpressionBuilder.SpiritMaskPng);
                view.expression = expr;
            }
            else Debug.LogWarning("[KAGURA][FoxTail] HiFi expression atlas missing: scene built without expressions.");

            HiFiIdleCliteController clite = null;
            var cliteRig = AssetDatabase.LoadAssetAtPath<TextAsset>(HiFiIdleCliteBuilder.RigJson);
            if (tassels != null && cliteRig != null)
            {
                clite = ctrlGo.AddComponent<HiFiIdleCliteController>();
                clite.controller = ctrl; clite.rigJson = cliteRig; clite.tassels = tassels; clite.bodyMesh = mesh;
                clite.baseSprite = AssetDatabase.LoadAssetAtPath<Sprite>(HiFiIdleCliteBuilder.BasePng);
                clite.bodyMask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleCliteBuilder.BodyMaskPng);
                clite.bodyWeights = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleCliteBuilder.BodyWeightsPng);
                clite.layerMask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleCliteBuilder.LayerMaskPng);
                clite.layerWeights = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleCliteBuilder.LayerWeightsPng);
                view.clite = clite; view.tassels = tassels;
            }

            var panel = ctrlGo.AddComponent<HiFiIdlePanel>();
            // No C-lite section in this scene's HiFi panel: the fox modes switch the layers off at runtime, and a C-lite
            // "Save" pressed then would write layersOn=false into the user's shared C-lite preset.
            panel.controller = ctrl; panel.view = view; panel.expression = expr; panel.clite = null;

            // W01 fox ears (autonomous micro-turn / flick, no wind): same controller object, own panel (key E).
            if (File.Exists(Full(HiFiEarBaker.MaskPng))) HiFiEarBaker.AddTo(ctrlGo, ctrl);
            else Debug.LogWarning("[KAGURA][FoxTail] ear mask missing (run HiFiEarBaker): scene built without the W01 ears.");

            var foxGo = new GameObject("FoxTail_Controller");
            var fox = foxGo.AddComponent<FoxTailController>();
            fox.controller = ctrl; fox.view = view; fox.expression = expr; fox.clite = clite;
            fox.legacyBody = animated; fox.legacyTassels = tassels; fox.body = body;
            fox.bodyMask = AssetDatabase.LoadAssetAtPath<Texture2D>(FoxTailPaths.BodyMaskPng);
            fox.bodyWeights = AssetDatabase.LoadAssetAtPath<Texture2D>(FoxTailPaths.BodyWeightsPng);
            fox.rigJson = AssetDatabase.LoadAssetAtPath<TextAsset>(FoxTailPaths.RigJson);
            fox.tailTextures = Enumerable.Range(1, FoxTailPaths.TailCount).Select(n => AssetDatabase.LoadAssetAtPath<Texture2D>(FoxTailPaths.TailPng(n))).ToArray();
            fox.tailMaterial = tailMat;
            fox.bakedMotion = AssetDatabase.LoadAssetAtPath<TextAsset>(FoxTailPaths.NineV005Bytes);   // null = no v005 bake (mode off)
            fox.bakedMotionV007 = AssetDatabase.LoadAssetAtPath<TextAsset>(FoxTailPaths.NineV007Bytes);
            fox.sourceTextures = Enumerable.Range(1, FoxTailPaths.TailCount).Select(n => File.Exists(Full(FoxTailPaths.TailSrcPng(n))) ? AssetDatabase.LoadAssetAtPath<Texture2D>(FoxTailPaths.TailSrcPng(n)) : null).ToArray();
            if (UseIdleV003)
            {
                fox.mode = FoxViewMode.AllNine;   // the approved collapsed Idle with all nine tails is the default view
                var rigDef = JsonUtility.FromJson<FoxTailRig>(File.ReadAllText(Full(FoxTailPaths.RigJson)));
                fox.tails = FoxTailController.DefaultTails();
                foreach (var t in rigDef.tails) { var s = fox.tails[t.n - 1]; s.offset = t.layoutOffset; s.angle = t.layoutAngle; s.order = t.order; s.visible = true; }
            }
            fox.characterRoot = root.transform;
            Require(fox.tailTextures.All(t => t != null) && fox.rigJson != null && fox.bodyMask != null, "generated assets missing");

            EditorSceneManager.SaveScene(scene, FoxTailPaths.ScenePath);
            AssetDatabase.Refresh();
            Debug.Log("[KAGURA][FoxTail] Scene saved: " + FoxTailPaths.ScenePath);
        }

        static SpriteRenderer NewSprite(Transform parent, string name, Sprite sprite, Material mat, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite; sr.sortingOrder = order;
            if (mat != null) sr.sharedMaterial = mat;
            return sr;
        }
    }
}
