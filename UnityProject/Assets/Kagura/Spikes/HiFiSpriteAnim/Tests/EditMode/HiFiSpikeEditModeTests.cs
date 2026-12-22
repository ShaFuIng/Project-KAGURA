using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Kagura.Spikes.HiFiSpriteAnim.Tests
{
    public class HiFiSpikeEditModeTests
    {
        [Test]
        public void SwayShader_CompilesWithoutErrors()
        {
            var shader = Shader.Find(HiFiPlaceholderLayout.ShaderName);
            Assert.IsNotNull(shader, "shader missing");
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader), "shader has compile errors");
            Assert.IsTrue(shader.isSupported, "shader not supported on this GPU");
        }

        [Test]
        public void GeneratedAssets_ExistAndAreConfigured()
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(HiFiPlaceholderLayout.CompositePath);
            Assert.IsNotNull(sprite, "composite sprite missing");
            Assert.AreEqual(HiFiPlaceholderLayout.PixelsPerUnit, sprite.pixelsPerUnit);
            Assert.AreEqual(HiFiPlaceholderLayout.FootPivotPx, sprite.pivot);
            Assert.AreEqual(1, sprite.GetSecondaryTextureCount(), "motion mask should travel with the sprite as _MotionMask");

            var maskImp = (TextureImporter)AssetImporter.GetAtPath(HiFiPlaceholderLayout.CompositeMaskPath);
            Assert.IsFalse(maskImp.sRGBTexture, "motion mask must be linear data");
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Material>(HiFiPlaceholderLayout.MaterialPath));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(HiFiPlaceholderLayout.ScenePath));
        }

        [Test]
        public void MotionMask_ProtectsFaceBodyFeetUmbrella_AndFreesTips()
        {
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiPlaceholderLayout.CompositeMaskPath).GetPixels32();
            var probe = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiPlaceholderLayout.ProbeMaskPath).GetPixels32();
            int protectedCount = 0, protectedLeaks = 0, tips = 0, weakTips = 0;
            var perPart = new int[HiFiPlaceholderLayout.ProtectedPartNames.Length];
            for (int i = 0; i < probe.Length; i++)
            {
                if (probe[i].r > 127)
                {
                    protectedCount++;
                    perPart[probe[i].b / 32]++;
                    if (mask[i].r != 0 || mask[i].g != 0) protectedLeaks++;
                }
                if (probe[i].g > 127)
                {
                    tips++;
                    if (mask[i].r < 150) weakTips++;
                }
            }
            for (int p = 1; p < perPart.Length; p++)
                Assert.Greater(perPart[p], 200, $"too few strict probe pixels for {HiFiPlaceholderLayout.ProtectedPartNames[p]}");
            Assert.Greater(protectedCount, 2000);
            Assert.AreEqual(0, protectedLeaks, "protected pixels have non-zero motion weight");
            Assert.Greater(tips, 1000);
            Assert.AreEqual(0, weakTips);
        }

        [Test]
        public void SpikeScene_IsNotInBuildSettings()
        {
            Assert.IsFalse(EditorBuildSettings.scenes.Any(s => s.path == HiFiPlaceholderLayout.ScenePath),
                "spike scene must stay out of the P0 build list");
        }

        [Test]
        public void YoyoTween_IsContinuousAndBounded()
        {
            float prev = HiFiEase.YoyoInOutSine(0f);
            Assert.AreEqual(-1f, prev, 1e-5f);
            Assert.AreEqual(1f, HiFiEase.YoyoInOutSine(0.5f), 1e-5f);
            for (int i = 1; i <= 400; i++)
            {
                float v = HiFiEase.YoyoInOutSine(i / 200f);
                Assert.LessOrEqual(Mathf.Abs(v - prev), 0.05f);
                Assert.That(v, Is.InRange(-1f, 1f));
                prev = v;
            }
        }
    }
}
