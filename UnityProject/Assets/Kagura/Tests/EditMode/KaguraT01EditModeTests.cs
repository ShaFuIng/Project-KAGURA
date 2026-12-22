using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Kagura.Tests
{
    public class KaguraT01EditModeTests
    {
        [Test]
        public void UnityVersion_Is63Lts() => StringAssert.StartsWith("6000.3.", Application.unityVersion);

        [Test]
        public void ActivePipeline_IsUrp() => Assert.IsInstanceOf<UniversalRenderPipelineAsset>(GraphicsSettings.currentRenderPipeline);

        [Test]
        public void SceneBuilder_IsIdempotent()
        {
            Kagura.EditorTools.KaguraSceneBootstrap.BuildScene();
            int first = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Length;
            Kagura.EditorTools.KaguraSceneBootstrap.BuildScene();
            int second = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Length;
            Assert.AreEqual(first, second, "Rerunning the scene builder duplicated objects");
        }

        [Test]
        public void GlobalLight_TargetsEverySortingLayer()
        {
            // Regression (T04): lit sprites on untargeted sorting layers render black.
            Kagura.EditorTools.KaguraSceneBootstrap.BuildScene();
            var light = Object.FindFirstObjectByType<Light2D>();
            Assert.IsNotNull(light);
            foreach (var layer in SortingLayer.layers)
                CollectionAssert.Contains(light.targetSortingLayers, layer.id, $"Global light misses sorting layer {layer.name}");
        }

        [Test]
        public void Character_PivotIsOnGroundLine()
        {
            Kagura.EditorTools.KaguraSceneBootstrap.BuildScene();
            var ch = Object.FindFirstObjectByType<Kagura.KaguraCharacterController>();
            Assert.IsNotNull(ch);
            Assert.AreEqual(Kagura.EditorTools.KaguraSceneBootstrap.GroundTopY, ch.transform.position.y, 1e-4f);
        }
    }
}
