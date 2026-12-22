using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Kagura.Spikes.HiFiSpriteAnim.EditorTools
{
    /// <summary>
    /// Builds the isolated spike scene Assets/Kagura/Spikes/HiFiSpriteAnim/Scenes/HiFiSpriteAnimSpike.unity.
    /// Re-runnable: the scene is regenerated from scratch each time (it only contains generated content).
    /// Not added to Build Settings, so the P0 showcase is untouched.
    /// </summary>
    public static class HiFiSpikeSceneBuilder
    {
        [MenuItem("Tools/Project KAGURA/Spikes/HiFi Sprite Anim/2 Build Spike Scene")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
        }

        /// <summary>Batch entry: -executeMethod Kagura.Spikes.HiFiSpriteAnim.EditorTools.HiFiSpikeSceneBuilder.RunBatch</summary>
        public static void RunBatch()
        {
            int code = 0;
            try { BuildAll(); }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        public static void BuildAll()
        {
            HiFiPlaceholderArtGenerator.Generate();
            var material = EnsureMaterial();
            BuildScene(material);
        }

        public static Material EnsureMaterial()
        {
            var shader = Shader.Find(HiFiPlaceholderLayout.ShaderName);
            if (shader == null) throw new System.InvalidOperationException("Shader not found: " + HiFiPlaceholderLayout.ShaderName);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(HiFiPlaceholderLayout.MaterialPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = "M_HiFiSpriteSway" };
                AssetDatabase.CreateAsset(mat, HiFiPlaceholderLayout.MaterialPath);
            }
            mat.shader = shader;
            mat.SetTexture("_MotionMask", AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiPlaceholderLayout.CompositeMaskPath));
            mat.SetFloat("_PixelsPerUnit", HiFiPlaceholderLayout.PixelsPerUnit);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        static void BuildScene(Material swayMat)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(HiFiPlaceholderLayout.ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5.4f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.13f, 0.2f, 1f);
            cam.transform.position = new Vector3(0, 0, -10);
            camGo.AddComponent<UniversalAdditionalCameraData>();

            var lightGo = new GameObject("Global Light 2D");
            var light = lightGo.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global;
            light.intensity = 1f;

            var ctrlGo = new GameObject("HiFi_SwayController");
            var controller = ctrlGo.AddComponent<HiFiSwayController>();
            var panel = ctrlGo.AddComponent<HiFiSwayControlPanel>();
            panel.controller = controller;

            var composite = AssetDatabase.LoadAssetAtPath<Sprite>(HiFiPlaceholderLayout.CompositePath);
            var compositeMask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiPlaceholderLayout.CompositeMaskPath);
            var parts = HiFiPlaceholderArtGenerator.BuildParts();

            // A: original, untouched sprite + default material (reference).
            CompositeVariant(0, composite, null);

            // B: techniques 1 + 3 + 5 : vertex sway, motion mask, subdivided mesh.
            var b = CompositeVariant(1, composite, swayMat);
            var bs = b.AddComponent<HiFiSwayRenderer>();
            bs.controller = controller; bs.useVertexSway = true; bs.useUvDistortion = false; bs.motionMask = compositeMask;
            var mesh = b.AddComponent<HiFiSubdividedSpriteMesh>();
            mesh.cellSizePx = 8; mesh.sourceSprite = composite;

            // C: techniques 2 + 3 : UV distortion only, default (tight) sprite mesh.
            var c = CompositeVariant(2, composite, swayMat);
            var cs = c.AddComponent<HiFiSwayRenderer>();
            cs.controller = controller; cs.useVertexSway = false; cs.useUvDistortion = true; cs.motionMask = compositeMask;

            // D: technique 4 : layered sprites + yoyo tween on moving layers.
            LayeredVariant(3, parts, controller, null);

            // E: hybrid (recommended): protected parts on static layers, moving layers bent by the shader.
            LayeredVariant(4, parts, controller, swayMat);

            EditorSceneManager.SaveScene(scene, HiFiPlaceholderLayout.ScenePath);
            AssetDatabase.Refresh();
            Debug.Log("[KAGURA][HiFi] Spike scene saved: " + HiFiPlaceholderLayout.ScenePath);
        }

        static Vector3 ColumnOrigin(int column) => new Vector3(HiFiPlaceholderLayout.ColumnX[column], HiFiPlaceholderLayout.BaselineY, 0f);

        static GameObject CompositeVariant(int column, Sprite sprite, Material mat)
        {
            var go = new GameObject(HiFiPlaceholderLayout.VariantNames[column]);
            go.transform.position = ColumnOrigin(column);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = 5;
            if (mat != null) sr.sharedMaterial = mat;
            return go;
        }

        static void LayeredVariant(int column, List<HiFiPlaceholderArtGenerator.Part> parts, HiFiSwayController controller, Material swayMat)
        {
            var root = new GameObject(HiFiPlaceholderLayout.VariantNames[column]);
            root.transform.position = ColumnOrigin(column);
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                var go = new GameObject("Layer_" + p.Name);
                go.transform.SetParent(root.transform, false);
                Vector2 pivot = p.Moving ? p.RootPx : HiFiPlaceholderLayout.FootPivotPx;
                go.transform.localPosition = (Vector3)((pivot - HiFiPlaceholderLayout.FootPivotPx) / HiFiPlaceholderLayout.PixelsPerUnit);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(HiFiPlaceholderLayout.LayerPath(p.Name));
                sr.sortingOrder = i;
                if (!p.Moving) continue;

                if (swayMat == null)
                {
                    var sway = go.AddComponent<HiFiLayerSway>();
                    sway.controller = controller;
                    sway.phaseOffset = p.Phase;
                    sway.tipOffsetPx = p.TipPx - p.RootPx;
                }
                else
                {
                    sr.sharedMaterial = swayMat;
                    var s = go.AddComponent<HiFiSwayRenderer>();
                    s.controller = controller; s.useVertexSway = true; s.useUvDistortion = true;
                    s.motionMask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiPlaceholderLayout.LayerMaskPath(p.Name));
                    var m = go.AddComponent<HiFiSubdividedSpriteMesh>();
                    m.cellSizePx = 8; m.sourceSprite = sr.sprite;
                }
            }
        }
    }
}
