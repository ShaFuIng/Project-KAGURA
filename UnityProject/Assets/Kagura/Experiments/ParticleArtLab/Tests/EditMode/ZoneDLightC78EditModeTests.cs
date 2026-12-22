using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>Zone D approved light C78: scene, component defaults (= the approved values), data integrity; R07 untouched.</summary>
    public class ZoneDLightC78EditModeTests
    {
        const string FieldSha = "49E59F9CC59451BFA3525B0F1E8E9520D29A300E549E0C3983619E988E06A892";

        static string Full(string assetPath) => Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));

        [Test]
        public void C78_Data_Decodes_And_Field_Hash()
        {
            foreach (var n in new[] { "env_light_mask_D_l01_png", "night_env_mask_D_v003_png", "l02_forest_mask_D_png", "canopy_cast_D_v002_png" })
            {
                var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(ZoneDLightC78.DataDir + "/" + n + ".bytes");
                Assert.IsNotNull(ta, n);
                var t = ZoneDLightC78.DecodeMask(ta, n);
                Assert.IsNotNull(t, n); Assert.AreEqual(ParticleArtLabPaths.ArtW, t.width); Assert.AreEqual(ParticleArtLabPaths.ArtH, t.height);
                Assert.IsFalse(t.isDataSRGB, n + " must be linear"); Assert.AreEqual(FilterMode.Point, t.filterMode);
                Object.DestroyImmediate(t);
            }
            var f = AssetDatabase.LoadAssetAtPath<TextAsset>(ZoneDLightC78.DataDir + "/c78_forest_field_f32.bytes");
            Assert.IsNotNull(f); Assert.AreEqual(ZoneDLightC78.FieldW * ZoneDLightC78.FieldH * 16, f.bytes.Length);
            using (var s = SHA256.Create()) Assert.AreEqual(FieldSha, System.BitConverter.ToString(s.ComputeHash(f.bytes)).Replace("-", ""));
            var ft = ZoneDLightC78.DecodeField(f); Assert.IsNotNull(ft); Assert.AreEqual(TextureFormat.RGBAFloat, ft.format); Object.DestroyImmediate(ft);
            var sh = AssetDatabase.LoadAssetAtPath<Shader>(ParticleArtLabPaths.Root + "/Runtime/ZoneDLightC78Sprite.shader");
            Assert.IsNotNull(sh); Assert.AreEqual(ZoneDLightC78.ShaderName, sh.name); Assert.IsTrue(sh.isSupported);
        }

        [Test]
        public void C78_Scene_Has_Component_With_Approved_Defaults_And_R07_Is_Untouched()
        {
            Assert.IsTrue(File.Exists(Full(ZoneDLightC78.ScenePath)), ZoneDLightC78.ScenePath);
            string prev = EditorSceneManager.GetActiveScene().path;
            try
            {
                var scene = EditorSceneManager.OpenScene(ZoneDLightC78.ScenePath, OpenSceneMode.Single);
                var cs = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ZoneDLightC78>(true)).ToList();
                Assert.AreEqual(1, cs.Count, "exactly one ZoneDLightC78");
                var c = cs[0];
                Assert.IsTrue(c.enabled && c.gameObject.activeInHierarchy); Assert.IsTrue(c.c78On, "C78 on by default");
                Assert.IsNotNull(c.shader); Assert.AreEqual(ZoneDLightC78.ShaderName, c.shader.name);
                Assert.IsNotNull(c.l01MaskPng); Assert.IsNotNull(c.nightMaskPng); Assert.IsNotNull(c.l02MaskPng); Assert.IsNotNull(c.castMapPng); Assert.IsNotNull(c.forestFieldF32);
                Assert.IsTrue(c.nightOn); Assert.AreEqual(0.57f, c.nightK, 0f);
                Assert.IsTrue(c.windowOn && c.surroundOn && c.wetOn); Assert.AreEqual(new Vector3(0.42f, 0.12f, 0.46f), c.l01Amp); Assert.AreEqual(0.98f, c.cap, 0f); Assert.AreEqual(20261219, c.seed);
                Assert.IsTrue(c.l02CoolOn && c.l02ShadeOn && c.l02WindOn); Assert.AreEqual(new Vector3(0.45f, 0.40f, 0.09f), c.l02Amp);
                Assert.IsTrue(c.castShadowOn && c.castDappleOn && c.castMotionOn); Assert.AreEqual(new Vector4(0.30f, 0.45f, 10f, 0.50f), c.castAmp);
                Assert.IsTrue(c.forestOn && c.lanternGlowOn); Assert.AreEqual(1.00f, c.c78K, 0f); Assert.AreEqual(0.78f, c.lanternK, 0f);
                Assert.IsFalse(c.previewCutouts); Assert.IsFalse(c.manualControl); Assert.IsTrue(c.autoStep);
                var stage = Object.FindFirstObjectByType<LabStage>(); Assert.IsNotNull(stage); Assert.AreEqual("zoneD_back_l00", stage.back.name);
                Assert.IsNotNull(Object.FindFirstObjectByType<LeafField>()); Assert.IsNotNull(Object.FindFirstObjectByType<RainFieldR04>());
            }
            finally { if (!string.IsNullOrEmpty(prev)) EditorSceneManager.OpenScene(prev, OpenSceneMode.Single); }
            var guid = AssetDatabase.AssetPathToGUID(ParticleArtLabPaths.Root + "/Runtime/ZoneDLightC78.cs");
            Assert.IsFalse(string.IsNullOrEmpty(guid));
            StringAssert.DoesNotContain(guid, File.ReadAllText(Full(ParticleArtLabPaths.RainR07ScenePath)), "R07 scene must not contain C78");
            StringAssert.Contains(guid, File.ReadAllText(Full(ZoneDLightC78.ScenePath)));
        }
    }
}
