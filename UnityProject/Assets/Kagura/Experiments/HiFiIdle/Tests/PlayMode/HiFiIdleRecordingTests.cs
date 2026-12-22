using System;
using System.Collections;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.Media;
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.HiFiIdle.Tests
{
    /// <summary>
    /// Review recordings (runs only when KAGURA_RECORD_DIR is set):
    ///   * exactly one loop (4 breaths, loop sync on) at 30 fps after a 2-loop pre-roll,
    ///   * MP4 (H.264, Unity MediaEncoder) of v2 alone and of v1 | v2 side by side (same simulation state,
    ///     only the seam mask differs),
    ///   * every 3rd frame as PNG (10 fps) for GIFs and hotspot before/after crops,
    ///   * loop seam check: frame at t = loop length vs frame 0.
    /// Preset: KAGURA_RECORD_PRESET (json path) or the user's saved preset.
    /// </summary>
    public class HiFiIdleRecordingTests
    {
        const int N = HiFiIdlePaths.SourceSize;
        const int Fps = 30;

        [UnityTest]
        public IEnumerator Record_LoopV1V2()
        {
            var dir = Environment.GetEnvironmentVariable("KAGURA_RECORD_DIR");
            if (string.IsNullOrEmpty(dir)) { Assert.Ignore("KAGURA_RECORD_DIR not set"); yield break; }
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { Assert.Ignore("No GPU"); yield break; }
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(HiFiIdlePaths.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            for (int i = 0; i < 3; i++) yield return null;
            var ctrl = UnityEngine.Object.FindFirstObjectByType<HiFiIdleController>();
            var view = UnityEngine.Object.FindFirstObjectByType<HiFiIdleView>();
            var cam = Camera.main;
            Assert.IsTrue(view.HasV1Mask, "v1 mask textures missing");
            ctrl.autoUpdate = false;
            ctrl.usePreset = false;

            var presetPath = Environment.GetEnvironmentVariable("KAGURA_RECORD_PRESET");
            if (string.IsNullOrEmpty(presetPath)) presetPath = HiFiIdleController.PresetPath;
            var s = File.Exists(presetPath) ? JsonUtility.FromJson<IdleSettings>(File.ReadAllText(presetPath)) : IdleSettings.Default;
            s.loopSync = true;
            ctrl.ResetToDefaults();
            ctrl.autoUpdate = false;
            ctrl.settings = s;
            ctrl.NotifyChanged();
            ctrl.RestartMotion();

            Directory.CreateDirectory(dir);
            var pngDir = Path.Combine(dir, "frames10");
            Directory.CreateDirectory(pngDir);
            float loop = HiFiIdleSimulation.LoopSeconds(s);
            int frames = Mathf.RoundToInt(loop * Fps);
            const float dt = 1f / Fps;
            for (int i = 0; i < 2 * frames; i++) ctrl.Tick(dt); // pre-roll: springs settle into the periodic state

            cam.orthographicSize = N / (2f * HiFiIdlePaths.PixelsPerUnit);
            cam.transform.position = new Vector3(0f, 0f, -10f);
            view.Mode = CompareMode.Animated;
            var rt = new RenderTexture(N, N, 24, RenderTextureFormat.ARGB32);
            var one = new Texture2D(N, N, TextureFormat.RGBA32, false);
            var two = new Texture2D(2 * N, N, TextureFormat.RGBA32, false);

            Color32[] Grab(bool v1)
            {
                view.UseV1Mask = v1;
                view.Apply();
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                one.ReadPixels(new Rect(0, 0, N, N), 0, 0);
                one.Apply();
                RenderTexture.active = null;
                cam.targetTexture = null;
                return one.GetPixels32();
            }

            var attrOne = new VideoTrackAttributes { frameRate = new MediaRational(Fps), width = N, height = N, includeAlpha = false, bitRateMode = UnityEditor.VideoBitrateMode.High };
            var attrTwo = new VideoTrackAttributes { frameRate = new MediaRational(Fps), width = 2 * N, height = N, includeAlpha = false, bitRateMode = UnityEditor.VideoBitrateMode.High };
            Color32[] first = null;
            var row = new Color32[2 * N * N];
            using (var encV2 = new MediaEncoder(Path.Combine(dir, "idle_v2_1to1_30fps.mp4"), attrOne))
            using (var encAB = new MediaEncoder(Path.Combine(dir, "idle_v1_vs_v2_1to1_30fps.mp4"), attrTwo))
            {
                for (int f = 0; f < frames; f++)
                {
                    var p1 = Grab(true);
                    var p2 = Grab(false);
                    if (f == 0) first = (Color32[])p2.Clone();
                    for (int y = 0; y < N; y++)
                    {
                        Array.Copy(p1, y * N, row, y * 2 * N, N);
                        Array.Copy(p2, y * N, row, y * 2 * N + N, N);
                    }
                    two.SetPixels32(row); two.Apply();
                    encAB.AddFrame(two);
                    one.SetPixels32(p2); one.Apply();
                    encV2.AddFrame(one);
                    if (f % 3 == 0)
                    {
                        File.WriteAllBytes(Path.Combine(pngDir, $"v2_{f / 3:000}.png"), one.EncodeToPNG());
                        one.SetPixels32(p1); one.Apply();
                        File.WriteAllBytes(Path.Combine(pngDir, $"v1_{f / 3:000}.png"), one.EncodeToPNG());
                    }
                    ctrl.Tick(dt);
                    if (f % 30 == 0) yield return null;
                }
            }

            // Loop seam: the state after exactly one loop should reproduce frame 0.
            var after = Grab(false);
            int diff = 0, maxD = 0;
            for (int i = 0; i < after.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(after[i].r - first[i].r), Mathf.Max(Mathf.Abs(after[i].g - first[i].g), Mathf.Abs(after[i].b - first[i].b)));
                if (d > 2) diff++;
                maxD = Mathf.Max(maxD, d);
            }
            var sb = new StringBuilder();
            sb.AppendLine("# EXP-HIFI-IDLE v2 recording report (generated)\n");
            sb.AppendLine($"- Preset: {presetPath} (loop sync forced on); breath {s.breathBpm} bpm -> loop = 4 breaths = {loop:0.000} s");
            sb.AppendLine($"- {frames} frames at {Fps} fps, after a {2 * loop:0.0} s pre-roll; MP4: idle_v2_1to1_30fps.mp4, idle_v1_vs_v2_1to1_30fps.mp4 (left v1, right v2)");
            sb.AppendLine($"- Loop seam (frame at t = loop vs frame 0, 1:1, tolerance 2/255): {diff} / {after.Length} px differ, max channel diff {maxD}");
            File.WriteAllText(Path.Combine(dir, "recording_report.md"), sb.ToString());
            Debug.Log("[KAGURA][HiFiIdle] " + sb.ToString().Replace("\n", " "));
            UnityEngine.Object.Destroy(one); UnityEngine.Object.Destroy(two); rt.Release();
            Assert.Less(diff, after.Length / 200, "loop is not seamless"); // float drift over 15 s leaves a few px within a few levels
#else
            Assert.Ignore("Editor only");
            yield break;
#endif
        }
    }
}
