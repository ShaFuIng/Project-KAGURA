using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Spikes.HiFiSpriteAnim.Tests
{
    /// <summary>
    /// Pixel-level verification of the spike in Play Mode. The camera renders 1920x1080 at exactly
    /// 100 px/unit with scale 1, so one source texel maps to one screen pixel in every column.
    /// </summary>
    public class HiFiSpikePlayModeTests
    {
        const int W = 1920, H = 1080, N = HiFiPlaceholderLayout.CanvasSize;

        HiFiSwayController _ctrl;
        Camera _cam;
        static readonly StringBuilder Report = new StringBuilder();

        static string EvidenceDir
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_EVIDENCE_DIR");
                var dir = !string.IsNullOrEmpty(env) ? env
                    : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "Unity", "Spikes", "HiFiSpriteAnim"));
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(HiFiPlaceholderLayout.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only");
#endif
            for (int i = 0; i < 5; i++) yield return null;
            _ctrl = UnityEngine.Object.FindFirstObjectByType<HiFiSwayController>();
            _cam = Camera.main;
            Assert.IsNotNull(_ctrl);
            Assert.IsNotNull(_cam);
        }

        bool HasGpu => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        IEnumerator Pose(float phase, bool enabled = true, float amp = HiFiSwayController.MaxAmplitudePx,
            float uv = HiFiSwayController.MaxUvDistortionPx, float wind = 0.6f, bool mask = false)
        {
            _ctrl.SwaySpeed = 0f; // freeze phase; we set it explicitly
            _ctrl.SwayAmplitudePx = amp;
            _ctrl.UvDistortionPx = uv;
            _ctrl.WindStrength = wind;
            _ctrl.PixelSnap = true;
            _ctrl.ShowMotionMask = mask;
            _ctrl.EffectEnabled = enabled;
            _ctrl.CompleteFade();
            _ctrl.SetPhase(phase);
            yield return null; // LateUpdate pushes values to renderers / layers
            yield return null;
        }

        Color32[] Render()
        {
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            var prevTarget = _cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                _cam.targetTexture = rt;
                _cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                var px = tex.GetPixels32();
                UnityEngine.Object.Destroy(tex);
                return px;
            }
            finally
            {
                _cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        static int ScreenIndex(int column, int tx, int ty)
        {
            int sx = W / 2 + Mathf.RoundToInt(HiFiPlaceholderLayout.ColumnX[column] * 100f) + tx - (int)HiFiPlaceholderLayout.FootPivotPx.x;
            int sy = H / 2 + Mathf.RoundToInt(HiFiPlaceholderLayout.BaselineY * 100f) + ty - (int)HiFiPlaceholderLayout.FootPivotPx.y;
            if (sx < 0 || sy < 0 || sx >= W || sy >= H) return -1;
            return sy * W + sx;
        }

        static bool Same(Color32 a, Color32 b, int tol = 2) =>
            Mathf.Abs(a.r - b.r) <= tol && Mathf.Abs(a.g - b.g) <= tol && Mathf.Abs(a.b - b.b) <= tol;

        static Color32[] Probe()
        {
#if UNITY_EDITOR
            return AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiPlaceholderLayout.ProbeMaskPath).GetPixels32();
#else
            return null;
#endif
        }

        [UnityTest, Order(1)]
        public IEnumerator EffectOff_EveryVariantMatchesOriginalPixels()
        {
            if (!HasGpu) Assert.Ignore("needs a GPU");
            yield return Pose(0.37f, enabled: false);
            var img = Render();
            for (int col = 1; col < 5; col++)
            {
                int diff = 0, total = 0;
                for (int ty = 0; ty < N; ty++)
                for (int tx = 0; tx < N; tx++)
                {
                    int a = ScreenIndex(0, tx, ty), b = ScreenIndex(col, tx, ty);
                    if (a < 0 || b < 0) continue;
                    total++;
                    if (!Same(img[a], img[b])) diff++;
                }
                Report.AppendLine($"| Effect OFF | {HiFiPlaceholderLayout.VariantNames[col]} | differing px vs A: {diff} / {total} |");
                Assert.AreEqual(0, diff, $"{HiFiPlaceholderLayout.VariantNames[col]} differs from the original when the effect is off");
            }
        }

        [UnityTest, Order(2)]
        public IEnumerator EffectOn_ProtectedPartsUnchanged_MovingPartsMove()
        {
            if (!HasGpu) Assert.Ignore("needs a GPU");
            var probe = Probe();
            float[] phases = { 0f, 0.25f, 0.5f, 0.75f };
            var protectedChanged = new int[5, HiFiPlaceholderLayout.ProtectedPartNames.Length];
            var protectedTotal = new int[HiFiPlaceholderLayout.ProtectedPartNames.Length];
            var tipMoved = new bool[5, N * N];
            int tipTotal = probe.Count(p => p.g > 127);
            for (int i = 0; i < probe.Length; i++) if (probe[i].r > 127) protectedTotal[probe[i].b / 32]++;

            foreach (float ph in phases)
            {
                yield return Pose(ph);
                var img = Render();
                for (int col = 1; col < 5; col++)
                for (int i = 0; i < probe.Length; i++)
                {
                    bool prot = probe[i].r > 127, tip = probe[i].g > 127;
                    if (!prot && !tip) continue;
                    int a = ScreenIndex(0, i % N, i / N), b = ScreenIndex(col, i % N, i / N);
                    if (a < 0 || b < 0) continue;
                    bool same = Same(img[a], img[b]);
                    if (prot && !same) protectedChanged[col, probe[i].b / 32]++;
                    if (tip && !same) tipMoved[col, i] = true;
                }
            }

            Report.AppendLine();
            Report.AppendLine("| Variant | " + string.Join(" | ", HiFiPlaceholderLayout.ProtectedPartNames.Skip(1).Select(n => "protected " + n + " changed")) + " | moving-tip px changed (any of 4 phases) |");
            Report.AppendLine("|---|---|---|---|---|");
            for (int col = 1; col < 5; col++)
            {
                int moved = 0;
                for (int i = 0; i < N * N; i++) if (tipMoved[col, i]) moved++;
                var cells = new List<string>();
                for (int p = 1; p < protectedTotal.Length; p++) cells.Add($"{protectedChanged[col, p]} / {protectedTotal[p]}");
                Report.AppendLine($"| {HiFiPlaceholderLayout.VariantNames[col]} | {string.Join(" | ", cells)} | {moved} / {tipTotal} ({100f * moved / tipTotal:0.0}%) |");
            }
            WriteReport();

            for (int col = 1; col < 5; col++)
            {
                int moved = 0;
                for (int i = 0; i < N * N; i++) if (tipMoved[col, i]) moved++;
                for (int p = 1; p < protectedTotal.Length; p++)
                    Assert.AreEqual(0, protectedChanged[col, p],
                        $"{HiFiPlaceholderLayout.VariantNames[col]} changed protected {HiFiPlaceholderLayout.ProtectedPartNames[p]} pixels");
                Assert.Greater(moved, tipTotal / 4, $"{HiFiPlaceholderLayout.VariantNames[col]} tips barely move");
            }
        }

        [UnityTest, Order(3)]
        public IEnumerator Sliders_DriveController_ToggleAndResetWork()
        {
            var panel = UnityEngine.Object.FindFirstObjectByType<HiFiSwayControlPanel>();
            Assert.IsNotNull(panel);
            Assert.IsTrue(panel.IsBuilt, "panel UI not built");

            panel.WindSlider.value = -0.5f;
            panel.AmplitudeSlider.value = 9f;
            panel.SpeedSlider.value = 1.5f;
            panel.UvSlider.value = 2.5f;
            panel.PixelSnapToggle.isOn = false;
            Assert.AreEqual(-0.5f, _ctrl.WindStrength, 1e-4f);
            Assert.AreEqual(9f, _ctrl.SwayAmplitudePx, 1e-4f);
            Assert.AreEqual(1.5f, _ctrl.SwaySpeed, 1e-4f);
            Assert.AreEqual(2.5f, _ctrl.UvDistortionPx, 1e-4f);
            Assert.IsFalse(_ctrl.PixelSnap);

            float p0 = _ctrl.Phase;
            yield return new WaitForSeconds(0.2f);
            Assert.Greater(_ctrl.Phase, p0, "phase does not advance with speed > 0");

            panel.EffectToggle.isOn = false;
            Assert.IsFalse(_ctrl.EffectEnabled);
            yield return new WaitForSeconds(_ctrl.FadeDuration + 0.1f);
            Assert.AreEqual(0f, _ctrl.Intensity, 1e-5f, "fade-out tween did not finish");
            Assert.AreEqual(0f, _ctrl.EffectiveAmplitudePx, 1e-5f);
            foreach (var layer in UnityEngine.Object.FindObjectsByType<HiFiLayerSway>(FindObjectsSortMode.None))
                Assert.AreEqual(0f, layer.CurrentAngleDeg, 1e-4f, "layer not at rest when effect is off");

            panel.ResetButton.onClick.Invoke();
            Assert.AreEqual(HiFiSwayController.DefaultWind, _ctrl.WindStrength);
            Assert.AreEqual(HiFiSwayController.DefaultAmplitudePx, _ctrl.SwayAmplitudePx);
            Assert.AreEqual(HiFiSwayController.DefaultSpeed, _ctrl.SwaySpeed);
            Assert.AreEqual(HiFiSwayController.DefaultUvDistortionPx, _ctrl.UvDistortionPx);
            Assert.AreEqual(HiFiSwayController.DefaultPixelSnap, _ctrl.PixelSnap);
            Assert.IsTrue(_ctrl.EffectEnabled);
            Assert.AreEqual(HiFiSwayController.DefaultWind, panel.WindSlider.value, 1e-5f, "slider not resynced after reset");
            Assert.AreEqual(HiFiSwayController.DefaultAmplitudePx, panel.AmplitudeSlider.value, 1e-5f);
            Assert.IsTrue(panel.EffectToggle.isOn);
            yield return new WaitForSeconds(_ctrl.FadeDuration + 0.1f);
            Assert.AreEqual(1f, _ctrl.Intensity, 1e-5f, "fade-in tween did not finish");
        }

        [UnityTest, Order(4)]
        public IEnumerator SubdividedMesh_HasEnoughVertices_AndCostIsReported()
        {
            yield return null;
            var meshes = UnityEngine.Object.FindObjectsByType<HiFiSubdividedSpriteMesh>(FindObjectsSortMode.InstanceID);
            Assert.IsNotEmpty(meshes);
            Report.AppendLine();
            Report.AppendLine("| Mesh | original sprite verts | subdivided verts | tris |");
            Report.AppendLine("|---|---|---|---|");
            int bVerts = 0, eVerts = 0;
            foreach (var m in meshes.OrderBy(m => m.transform.root.name).ThenBy(m => m.name))
            {
                Assert.IsNotNull(m.RuntimeSprite, $"{m.name} not built");
                Assert.Less(m.VertexCount, 65535);
                Assert.Greater(m.VertexCount, m.SourceVertexCount, $"{m.name} not denser than the original mesh");
                Report.AppendLine($"| {m.transform.root.name}/{m.name} | {m.SourceVertexCount} | {m.VertexCount} | {m.TriangleCount} |");
                if (m.transform.root.name == HiFiPlaceholderLayout.VariantNames[1]) bVerts += m.VertexCount; else eVerts += m.VertexCount;
            }
            Report.AppendLine($"| total B / E | | {bVerts} / {eVerts} | |");
            Assert.Greater(bVerts, 500);

            // Frame-time smoke (informational; batch-mode GPU timings are not representative).
            _ctrl.SwaySpeed = 1f;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            const int frames = 120;
            for (int i = 0; i < frames; i++) yield return null;
            sw.Stop();
            Report.AppendLine();
            Report.AppendLine($"Frame-time smoke: {frames} frames, avg {sw.Elapsed.TotalMilliseconds / frames:0.00} ms/frame (whole scene, Editor play mode, {SystemInfo.graphicsDeviceName}).");
            WriteReport();
        }

        [UnityTest, Order(5)]
        public IEnumerator CaptureEvidence()
        {
            if (!HasGpu) Assert.Ignore("needs a GPU");
            var dir = EvidenceDir;

            // Full frame including the UI panel (switch overlay canvas to camera space for capture).
            var canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
            yield return Pose(0.2f, amp: 6f, uv: 1.5f, wind: 0.4f);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _cam;
            canvas.planeDistance = 1f;
            yield return null;
            SavePng(Path.Combine(dir, "hifi_spike_overview.png"), Render(), W, H);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            yield return Pose(0.2f, amp: 6f, uv: 1.5f, wind: 0.4f, mask: true);
            SavePng(Path.Combine(dir, "hifi_spike_motion_mask_debug.png"), Render(), W, H);

            // Phase strip: 8 phases x 5 columns, cropped to the character, max amplitude.
            const int cropX = 96, cropY = 40, cw = 320, ch = 400, steps = 8;
            var sheet = new Color32[cw * 5 * ch * steps];
            for (int s = 0; s < steps; s++)
            {
                yield return Pose(s / (float)steps, amp: 8f, uv: 2f, wind: 0.3f);
                var img = Render();
                for (int col = 0; col < 5; col++)
                for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                {
                    int si = ScreenIndex(col, cropX + x, cropY + y);
                    int dy = (steps - 1 - s) * ch + y;
                    sheet[dy * cw * 5 + col * cw + x] = si >= 0 ? img[si] : new Color32(0, 0, 0, 255);
                }
            }
            SavePng(Path.Combine(dir, "hifi_spike_phase_sheet.png"), sheet, cw * 5, ch * steps);
            Assert.IsTrue(File.Exists(Path.Combine(dir, "hifi_spike_phase_sheet.png")));
        }

        static void SavePng(string path, Color32[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px);
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.Destroy(t);
        }

        static void WriteReport()
        {
            File.WriteAllText(Path.Combine(EvidenceDir, "hifi_spike_pixel_report.md"),
                "# HiFi Sprite Animation spike - pixel report (generated by PlayMode tests)\n\n" +
                $"Generated {DateTime.Now:yyyy-MM-dd HH:mm} | {SystemInfo.graphicsDeviceName} | {SystemInfo.graphicsDeviceType}\n\n" +
                "| Check | Variant | Result |\n|---|---|---|\n" + Report);
        }
    }
}
