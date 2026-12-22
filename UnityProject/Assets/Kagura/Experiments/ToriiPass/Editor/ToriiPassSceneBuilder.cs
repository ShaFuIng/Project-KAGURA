using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Kagura.Experiments.HiFiIdle;
using Kagura.Experiments.HiFiIdle.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Kagura.Experiments.ToriiPass.EditorTools
{
    /// <summary>
    /// Builds Assets/Kagura/Experiments/ToriiPass/Scenes/ToriiPassTest_{v004,v005}.unity (re-runnable).
    /// 1. Verifies the approved shrine_estate PNGs of each GateSet against manifest.json (approved + SHA-256) and copies them
    ///    into ToriiPass/Art or Art_v005 (Point, no mipmaps, top-left pivot; PPU = 100 x scale so v005 keeps the v004 world size).
    /// 2. Reuses the existing HiFi Idle character (generated rig, SG material, expression atlas, user presets) without
    ///    rebuilding or editing anything in the HiFi Idle folder.
    /// Not added to Build Settings. Batch: -executeMethod Kagura.Experiments.ToriiPass.EditorTools.ToriiPassSceneBuilder.RunBatch
    /// </summary>
    public static class ToriiPassSceneBuilder
    {
        static readonly string[] Files = { "gate_back.png", "gate_front.png", "gate_view.png" };

        [MenuItem("Tools/Project KAGURA/Experiments/T05 Torii Pass/Build Test Scenes (v004 + v005)")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
        }

        public static void BuildAll() { foreach (var set in ToriiPassPaths.Sets) Build(set); }

        /// <summary>KAGURA_TORII_SETS=v005 (comma list) limits the batch to some versions; default builds all.</summary>
        public static void RunBatch()
        {
            int code = 0;
            try
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_TORII_SETS");
                if (string.IsNullOrEmpty(env)) BuildAll();
                else foreach (var id in env.Split(',')) Build(ToriiPassPaths.Find(id.Trim()) ?? throw new ArgumentException("Unknown gate set " + id));
            }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        public static string Sha256(string path)
        {
            using var sha = SHA256.Create();
            using var fs = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>Expected SHA-256 per file from the approved manifest; throws if not approved.</summary>
        public static string ExpectedSha(string manifestText, string file)
        {
            if (!Regex.IsMatch(manifestText, "\"approved\"\\s*:\\s*true")) throw new InvalidOperationException("gate manifest is not approved");
            var m = Regex.Match(manifestText, "\"" + Regex.Escape(file) + "\"\\s*:\\s*\"([0-9a-f]{64})\"");
            if (!m.Success) throw new InvalidOperationException("No SHA-256 for " + file + " in manifest");
            return m.Groups[1].Value;
        }

        public static void CopyApproved(GateSet set)
        {
            var manifest = File.ReadAllText(Path.Combine(set.ApprovedDir, "manifest.json"));
            Directory.CreateDirectory(set.ArtDir);
            foreach (var f in Files)
            {
                string src = Path.Combine(set.ApprovedDir, f), dst = set.ArtDir + "/" + f;
                string want = ExpectedSha(manifest, f), got = Sha256(src);
                if (got != want) throw new InvalidOperationException($"SHA-256 mismatch for approved {set.Id} {f}: {got} != {want}");
                if (!File.Exists(dst) || Sha256(dst) != want) File.Copy(src, dst, true);
                Debug.Log($"[KAGURA][ToriiPass] {set.Id} {f} SHA-256 OK {want}");
            }
            AssetDatabase.Refresh();
            foreach (var f in Files) ConfigureGate(set.ArtDir + "/" + f, set);
        }

        static void ConfigureGate(string path, GateSet set)
        {
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = set.PixelsPerUnit; // same world size for every resolution
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = new Vector2(0f, 1f); // top-left = canvas origin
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
            ti.isReadable = false;
            ti.SaveAndReimport();
        }

        /// <summary>Lowest opaque (alpha >= 128) row of the HiFi source, counted from the bottom of the sprite.</summary>
        static float FootOffsetSrcPx(Sprite sprite)
        {
            var tex = sprite.texture;
            if (!tex.isReadable) return 25f;
            var px = tex.GetPixels32();
            int w = tex.width;
            for (int y = 0; y < tex.height; y++) // Unity rows are bottom-up
                for (int x = 0; x < w; x++)
                    if (px[y * w + x].a >= 128) return y;
            return 0f;
        }

        public static void Build(GateSet set)
        {
            CopyApproved(set);
            var sgMat = AssetDatabase.LoadAssetAtPath<Material>(HiFiIdlePaths.SgMaterial);
            var rig = AssetDatabase.LoadAssetAtPath<TextAsset>(HiFiIdlePaths.RigBakedJson);
            var charSprite = AssetDatabase.LoadAssetAtPath<Sprite>(HiFiIdlePaths.SourcePng);
            if (sgMat == null || rig == null || charSprite == null)
                throw new InvalidOperationException("HiFi Idle generated assets missing; build the HiFi Idle scene first (not done automatically to avoid touching it).");

            Directory.CreateDirectory(Path.GetDirectoryName(set.ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = ToriiPassPaths.CanvasH / (2f * ToriiPassPaths.PixelsPerUnit);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.transform.position = ToriiPassPaths.CanvasToWorld(ToriiPassPaths.CanvasW * 0.5f, ToriiPassPaths.CanvasH * 0.5f) + new Vector3(0, 0, -10f);
            camGo.AddComponent<UniversalAdditionalCameraData>();

            var light = new GameObject("Global Light 2D").AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global;
            light.intensity = 1f;
            light.color = Color.white;

            var lit = AssetDatabase.LoadAssetAtPath<Material>(HiFiIdleSceneBuilder.SpriteLitDefaultPath);
            var gateRoot = new GameObject("Gate_shrine_estate_" + set.Id).transform;
            SpriteRenderer Gate(string name, string path, int order)
            {
                var go = new GameObject(name);
                go.transform.SetParent(gateRoot, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                sr.sharedMaterial = lit;
                sr.sortingOrder = order;
                return sr;
            }
            var back = Gate("gate_back", set.GateBack, -100);
            var front = Gate("gate_front", set.GateFront, 100);
            var frontFaded = Gate("gate_front_overlapFade", set.GateFront, 101);
            frontFaded.enabled = false;
            var view = Gate("gate_view_REFERENCE_ONLY", set.GateView, 200);
            view.color = new Color(1f, 1f, 1f, 0.5f);
            view.enabled = false;

            // Existing HiFi Idle character: controller + view (camera unassigned so it never reframes) + expression.
            var ctrlGo = new GameObject("HiFiIdle_Controller");
            var ctrl = ctrlGo.AddComponent<HiFiIdleController>();
            ctrl.bakedRig = rig;
            var root = new GameObject("Character").transform;
            var animGo = new GameObject("Animated");
            animGo.transform.SetParent(root, false);
            var animated = animGo.AddComponent<SpriteRenderer>();
            animated.sprite = charSprite;
            animated.sharedMaterial = sgMat;
            animated.sortingOrder = 10;
            var mesh = animGo.AddComponent<HiFiIdleMesh>();
            mesh.cellSizePx = HiFiIdleSceneBuilder.MeshCellPx; mesh.sourceSprite = charSprite; mesh.paddingCells = 1;

            var hv = ctrlGo.AddComponent<HiFiIdleView>();
            hv.controller = ctrl; hv.cam = null; hv.animated = animated;
            var atlasJson = AssetDatabase.LoadAssetAtPath<TextAsset>(HiFiIdleExpressionBuilder.AtlasJson);
            if (atlasJson != null)
            {
                var expr = ctrlGo.AddComponent<HiFiIdleExpressionController>();
                expr.controller = ctrl;
                expr.atlasJson = atlasJson;
                expr.atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleExpressionBuilder.AtlasPng);
                expr.blinkMask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleExpressionBuilder.BlinkMaskPng);
                expr.spiritMask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleExpressionBuilder.SpiritMaskPng);
                hv.expression = expr;
            }
            else Debug.LogWarning("[KAGURA][ToriiPass] HiFi expression atlas not found; character runs without the expression layer.");

            var maskGo = new GameObject("CharacterMask_forOverlapFade");
            maskGo.transform.SetParent(root, false);
            var mask = maskGo.AddComponent<SpriteMask>();
            mask.sprite = charSprite;
            mask.alphaCutoff = 0.5f;
            mask.enabled = false;

            var tp = new GameObject("ToriiPass_Controller").AddComponent<ToriiPassController>();
            tp.cam = cam; tp.character = root; tp.characterRenderer = animated;
            tp.gateBack = back; tp.gateFront = front; tp.gateFrontFaded = frontFaded; tp.gateView = view;
            tp.characterMask = mask;
            tp.gateSetId = set.Id;
            tp.footOffsetSrcPx = FootOffsetSrcPx(charSprite);
            tp.characterX = ToriiPassPaths.MinX;
            if (set.FieldIdle)
            {
                var fi = tp.gameObject.AddComponent<ToriiFieldIdle>();
                fi.controller = ctrl;
                fi.Mode = IdleMode.Field;
                tp.fieldIdle = fi;
            }
            tp.ApplyPosition();
            tp.ApplyLayers();

            EditorSceneManager.SaveScene(scene, set.ScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"[KAGURA][ToriiPass] Scene saved: {set.ScenePath} (foot offset {tp.footOffsetSrcPx} src px)");
        }
    }
}
