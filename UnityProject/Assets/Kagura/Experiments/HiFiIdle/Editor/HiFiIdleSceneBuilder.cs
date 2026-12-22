using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Kagura.Experiments.HiFiIdle.EditorTools
{
    /// <summary>
    /// Builds the isolated scene Assets/Kagura/Experiments/HiFiIdle/Scenes/HiFiIdleExperiment.unity.
    /// Re-runnable: import settings, part mask, materials and scene are regenerated; nothing outside the
    /// experiment folder is modified and the scene is NOT added to Build Settings (P0 untouched).
    /// Batch: -executeMethod Kagura.Experiments.HiFiIdle.EditorTools.HiFiIdleSceneBuilder.RunBatch
    /// </summary>
    public static class HiFiIdleSceneBuilder
    {
        public const string SpriteLitDefaultPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
        public const int MeshCellPx = 8;

        [MenuItem("Tools/Project KAGURA/Experiments/HiFi Idle/2 Build Scene")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
        }

        public static void RunBatch()
        {
            int code = 0;
            var env = System.Environment.GetEnvironmentVariable("KAGURA_HIFI_MASK") ?? "";
            var src = env == "codex" ? HiFiIdleMaskBaker.MaskSource.CodexPartmap
                    : env == "template" ? HiFiIdleMaskBaker.MaskSource.Template : HiFiIdleMaskBaker.MaskSource.Auto;
            try { BuildAll(src); }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        public static void BuildAll(HiFiIdleMaskBaker.MaskSource maskSource = HiFiIdleMaskBaker.MaskSource.Auto)
        {
            ConfigureSprite(HiFiIdlePaths.SourcePng, readable: true, compressed: false);
            foreach (var f in ReferenceFramePaths()) ConfigureSprite(f, readable: false, compressed: true);
            foreach (var v1 in new[] { HiFiIdlePaths.V1PartMaskPng, HiFiIdlePaths.V1PartWeightsPng })
                if (File.Exists(v1)) { AssetDatabase.ImportAsset(v1); HiFiIdleMaskBaker.ConfigureMaskImporter(v1); }
            var bake = HiFiIdleMaskBaker.BakeAndSave(maskSource);
            Debug.Log($"[KAGURA][HiFiIdle] Mask baked from {bake.SourceDescription}: {bake.Rig.parts.Count} parts.");
            var sg = EnsureMaterial(HiFiIdlePaths.SgMaterial, HiFiIdlePaths.ShaderGraphName, "M_HiFiIdle_SG");
            EnsureMaterial(HiFiIdlePaths.HlslMaterial, HiFiIdlePaths.HlslShaderName, "M_HiFiIdle_HLSL");
            if (HiFiIdleExpressionBuilder.SourcesAvailable) HiFiIdleExpressionBuilder.Build();
            else Debug.LogWarning("[KAGURA][HiFiIdle] Approved expression assets not found; scene built without the V3 expression layer.");
            if (HiFiIdleCliteBuilder.SourcesAvailable) HiFiIdleCliteBuilder.Build();
            else Debug.LogWarning("[KAGURA][HiFiIdle] C-lite v004 assets not found; scene built with the V2 single-mesh tassels only.");
            BuildScene(sg);
        }

        public static IEnumerable<string> ReferenceFramePaths() =>
            Directory.Exists(HiFiIdlePaths.ReferenceDir)
                ? Directory.GetFiles(HiFiIdlePaths.ReferenceDir, "v001_f*.png").Select(p => p.Replace('\\', '/')).OrderBy(p => p)
                : Enumerable.Empty<string>();

        public static void ConfigureSprite(string path, bool readable, bool compressed)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { AssetDatabase.ImportAsset(path); ti = AssetImporter.GetAtPath(path) as TextureImporter; }
            if (ti == null) throw new FileNotFoundException("Texture not found: " + path);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = HiFiIdlePaths.PixelsPerUnit;
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = new Vector2(0.5f, 0f);
            s.spriteGenerateFallbackPhysicsShape = false;
            ti.SetTextureSettings(s);
            ti.sRGBTexture = true;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Bilinear;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.maxTextureSize = 2048;
            ti.isReadable = readable;
            ti.textureCompression = compressed ? TextureImporterCompression.Compressed : TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
        }

        public static Material EnsureMaterial(string path, string shaderName, string name)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new System.InvalidOperationException("Shader not found: " + shaderName);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetTexture("_KgMask", AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdlePaths.PartMaskPng));
            mat.SetTexture("_KgWeights", AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdlePaths.PartWeightsPng));
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        static void BuildScene(Material sgMat)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(HiFiIdlePaths.ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 6.7f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.11f, 0.12f, 0.17f, 1f);
            cam.transform.position = new Vector3(0, 0, -10);
            camGo.AddComponent<UniversalAdditionalCameraData>();

            var lightGo = new GameObject("Global Light 2D");
            var light = lightGo.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global;
            light.intensity = 1f;
            light.color = Color.white;

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(HiFiIdlePaths.SourcePng);
            var litDefault = AssetDatabase.LoadAssetAtPath<Material>(SpriteLitDefaultPath);

            var ctrlGo = new GameObject("HiFiIdle_Controller");
            var ctrl = ctrlGo.AddComponent<HiFiIdleController>();
            ctrl.bakedRig = AssetDatabase.LoadAssetAtPath<TextAsset>(HiFiIdlePaths.RigBakedJson);

            var root = new GameObject("Character");
            root.transform.position = new Vector3(0f, -HiFiIdlePaths.SourceSize / (2f * HiFiIdlePaths.PixelsPerUnit), 0f);

            var animated = NewSprite(root.transform, "Animated", sprite, sgMat, 10);
            var mesh = animated.gameObject.AddComponent<HiFiIdleMesh>();
            mesh.cellSizePx = MeshCellPx; mesh.sourceSprite = sprite; mesh.paddingCells = 1;
            // C-lite v004: tassel layer drawn right above the body (same material, own mask via the property block).
            var tasselSprite = AssetDatabase.LoadAssetAtPath<Sprite>(HiFiIdleCliteBuilder.TasselsPng);
            SpriteRenderer tassels = null;
            if (tasselSprite != null)
            {
                tassels = NewSprite(root.transform, "Tassels_Clite_v004", tasselSprite, sgMat, 11);
                var tm = tassels.gameObject.AddComponent<HiFiIdleMesh>();
                tm.cellSizePx = 4; tm.sourceSprite = tasselSprite; tm.paddingCells = 1;
            }
            var originalClip = NewSprite(root.transform, "OriginalClip_SplitLeft", sprite, sgMat, 12);
            var original = NewSprite(root.transform, "Original_SpriteLitDefault", sprite, litDefault, 13);

            var frames = ReferenceFramePaths().Select(AssetDatabase.LoadAssetAtPath<Sprite>).Where(s => s != null).ToArray();
            var refSr = NewSprite(root.transform, "V001_Reference", frames.Length > 0 ? frames[0] : null, litDefault, 5);

            var view = ctrlGo.AddComponent<HiFiIdleView>();
            view.controller = ctrl; view.cam = cam;
            view.animated = animated; view.originalClip = originalClip; view.original = original;
            view.reference = refSr; view.referenceFrames = frames;
            view.v1Mask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdlePaths.V1PartMaskPng);
            view.v1Weights = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdlePaths.V1PartWeightsPng);
            refSr.transform.localPosition = new Vector3(view.referenceOffsetX, 0f, 0f);

            var atlasJson = AssetDatabase.LoadAssetAtPath<TextAsset>(HiFiIdleExpressionBuilder.AtlasJson);
            HiFiIdleExpressionController expr = null;
            if (atlasJson != null)
            {
                expr = ctrlGo.AddComponent<HiFiIdleExpressionController>();
                expr.controller = ctrl;
                expr.atlasJson = atlasJson;
                expr.atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleExpressionBuilder.AtlasPng);
                expr.blinkMask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleExpressionBuilder.BlinkMaskPng);
                expr.spiritMask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleExpressionBuilder.SpiritMaskPng);
                view.expression = expr;
            }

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
            panel.controller = ctrl; panel.view = view; panel.expression = expr; panel.clite = clite;

            EditorSceneManager.SaveScene(scene, HiFiIdlePaths.ScenePath);
            AssetDatabase.Refresh();
            Debug.Log("[KAGURA][HiFiIdle] Scene saved: " + HiFiIdlePaths.ScenePath);
        }

        static SpriteRenderer NewSprite(Transform parent, string name, Sprite sprite, Material mat, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            if (mat != null) sr.sharedMaterial = mat;
            return sr;
        }
    }
}
