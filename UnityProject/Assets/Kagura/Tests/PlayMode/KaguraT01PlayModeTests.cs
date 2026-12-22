using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Kagura.Tests
{
    /// <summary>
    /// A01 smoke test: the showcase scene loads in Play Mode, runtime code runs,
    /// URP 2D objects exist, and no unexpected errors are logged.
    /// </summary>
    public class KaguraT01PlayModeTests
    {
        private const string SceneName = "KaguraShowcase";

        [UnityTest]
        public IEnumerator ShowcaseScene_EntersPlayMode_AndRunsRuntimeCode()
        {
            LogAssert.Expect(LogType.Log, KaguraBootstrapMarker.PlayMessage);
            yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Single);

            for (int i = 0; i < 30; i++) yield return null;

            Assert.IsTrue(Application.isPlaying, "Not in Play Mode");
            var marker = Object.FindFirstObjectByType<KaguraBootstrapMarker>();
            Assert.IsNotNull(marker, "KaguraBootstrapMarker missing");
            Assert.Greater(marker.FramesSeen, 10, "Update loop did not run");

            var cam = Camera.main;
            Assert.IsNotNull(cam, "Main Camera missing");
            Assert.IsTrue(cam.orthographic, "Camera should be orthographic");

            var light = Object.FindFirstObjectByType<Light2D>();
            Assert.IsNotNull(light, "Global Light 2D missing");
            Assert.AreEqual(Light2D.LightType.Global, light.lightType);

            Assert.IsNotNull(GameObject.Find("PH_Kagura"), "Placeholder character missing");

            var repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            var png = Path.Combine(repoRoot, "Evidence", "Unity", "latest_playmode_camera_capture.png");
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex(@"^\[KAGURA\] Captured "));
                Assert.IsTrue(KaguraCameraCapture.Capture(cam, png), "Play Mode capture failed");
            }

            LogAssert.NoUnexpectedReceived();
        }
    }
}
