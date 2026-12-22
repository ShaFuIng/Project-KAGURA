using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Kagura.Showcase.EditorTools
{
    /// <summary>
    /// Re-runnable builder of the final showcase: copies the approved review scenes to Assets/Kagura/Scenes
    /// (originals untouched), makes the showcase Volume Profile, adds the showcase object + Global Volume to
    /// KaguraFinalDemo.unity, turns on post processing for the copies' cameras and registers the scenes in Build Settings.
    /// Existing copies are kept (manual edits survive); pass force to re-copy.
    /// </summary>
    public static class KaguraShowcaseBuilder
    {
        const string Src = "Assets/Kagura/Experiments/ParticleArtLab/Scenes/";
        public const string Folder = "Assets/Kagura/Scenes/";
        public const string FogFolder = "Assets/Kagura/Experiments/ParticleArtLab/Fog/";
        public const string ProfilePath = "Assets/Kagura/Showcase/Settings/VP_KaguraShowcase.asset";
        static readonly (string src, string dst)[] Copies =
        {
            (Src + "ParticleArtLab_D_Rain_R07_C78_ReviewR02V007.unity", Folder + "KaguraFinalDemo.unity"),
            (Src + "ParticleArtLab_C_v001.unity", Folder + "KaguraFinalDemo_C.unity"),
            (Src + "ParticleArtLab_E_v001.unity", Folder + "KaguraFinalDemo_E.unity"),
        };

        [MenuItem("Kagura/Showcase/Build Final Demo")]
        public static void Build() => Build(false);

        public static string Build(bool force)
        {
            var log = new List<string>();
            foreach (var (src, dst) in Copies)
            {
                if (force && AssetDatabase.LoadAssetAtPath<SceneAsset>(dst) != null) AssetDatabase.DeleteAsset(dst);
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(dst) == null)
                {
                    if (!AssetDatabase.CopyAsset(src, dst)) throw new System.Exception("copy failed " + src);
                    log.Add("copied " + src + " -> " + dst);
                }
            }
            var profile = EnsureProfile(log);
            foreach (var (_, dst) in Copies)
            {
                var scene = EditorSceneManager.OpenScene(dst, OpenSceneMode.Single);
                foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                {
                    var d = cam.GetUniversalAdditionalCameraData();
                    d.renderPostProcessing = true; d.volumeLayerMask = ~0; cam.allowHDR = true;
                    EditorUtility.SetDirty(d); EditorUtility.SetDirty(cam);
                    log.Add($"{scene.name}: camera {cam.name} renderPostProcessing on");
                }
                if (dst.EndsWith("KaguraFinalDemo.unity"))
                {
                    var go = GameObject.Find("KaguraShowcase") ?? new GameObject("KaguraShowcase");
                    var sc = go.GetComponent<KaguraShowcase>() ?? go.AddComponent<KaguraShowcase>();
                    var volGo = go.transform.Find("KaguraShowcase_GlobalVolume")?.gameObject;
                    if (volGo == null) { volGo = new GameObject("KaguraShowcase_GlobalVolume"); volGo.transform.SetParent(go.transform, false); }
                    var vol = volGo.GetComponent<Volume>() ?? volGo.AddComponent<Volume>();
                    vol.isGlobal = true; vol.priority = 10f; vol.weight = 1f; vol.sharedProfile = profile;
                    sc.volume = vol;
                    EditorUtility.SetDirty(sc); EditorUtility.SetDirty(vol);
                    log.Add("KaguraFinalDemo: showcase + global volume");
                    // zone D fog F01-F05 (approved full3 look), scene object with serialized asset references (no Shader.Find / file IO)
                    var fogGo = GameObject.Find("ZoneD_FogF01F05") ?? new GameObject("ZoneD_FogF01F05");
                    var fog = fogGo.GetComponent<Kagura.Experiments.ParticleArtLab.Fog.ZoneDFogStack>() ?? fogGo.AddComponent<Kagura.Experiments.ParticleArtLab.Fog.ZoneDFogStack>();
                    fog.stackShader = AssetDatabase.LoadAssetAtPath<Shader>(FogFolder + "Shaders/ZoneDFogStackSprite.shader");
                    fog.nearShader = AssetDatabase.LoadAssetAtPath<Shader>(FogFolder + "Shaders/ZoneDFogNear.shader");
                    fog.f01MaskPng = AssetDatabase.LoadAssetAtPath<TextAsset>(FogFolder + "Art/f01_depth_mask_D_png.bytes");
                    fog.f23MaskPng = AssetDatabase.LoadAssetAtPath<TextAsset>(FogFolder + "Art/f02_f03_mask_D_png.bytes");
                    if (fog.stackShader == null || fog.nearShader == null || fog.f01MaskPng == null || fog.f23MaskPng == null) throw new System.Exception("fog assets missing under " + FogFolder);
                    EditorUtility.SetDirty(fog);
                    log.Add("KaguraFinalDemo: ZoneD_FogF01F05 (shaders + masks referenced)");
                }
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            var list = EditorBuildSettings.scenes.ToList();
            foreach (var (_, dst) in Copies)
                if (!list.Any(s => s.path == dst)) { list.Add(new EditorBuildSettingsScene(dst, true)); log.Add("build settings + " + dst); }
            // the entry scene first
            var entry = list.First(s => s.path == Copies[0].dst); list.Remove(entry); list.Insert(0, entry);
            EditorBuildSettings.scenes = list.ToArray();
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(Copies[0].dst, OpenSceneMode.Single);
            var msg = string.Join("\n", log);
            Debug.Log("[KaguraShowcaseBuilder]\n" + msg);
            return msg;
        }

        /// <summary>Showcase look: low bloom on the lanterns / highlights, a touch of contrast and warmth, soft vignette.</summary>
        static VolumeProfile EnsureProfile(List<string> log)
        {
            var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (p == null) { p = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(p, ProfilePath); log.Add("created " + ProfilePath); }
            var bloom = Get<Bloom>(p);
            bloom.threshold.Override(0.85f); bloom.intensity.Override(1.00f); bloom.scatter.Override(0.55f);
            bloom.tint.Override(new Color(1f, 0.86f, 0.66f)); bloom.highQualityFiltering.Override(true);
            var ca = Get<ColorAdjustments>(p);
            ca.postExposure.Override(0.20f); ca.contrast.Override(10f); ca.saturation.Override(12f); ca.colorFilter.Override(new Color(1f, 0.97f, 0.93f));
            var v = Get<Vignette>(p);
            v.intensity.Override(0.25f); v.smoothness.Override(0.45f); v.color.Override(new Color(0.02f, 0.02f, 0.05f));
            EditorUtility.SetDirty(p);
            foreach (var c in p.components) EditorUtility.SetDirty(c);
            return p;
        }

        static T Get<T>(VolumeProfile p) where T : VolumeComponent
        {
            if (p.TryGet<T>(out var c)) return c;
            c = p.Add<T>(true);
            c.name = typeof(T).Name; c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, p);
            return c;
        }
    }
}
