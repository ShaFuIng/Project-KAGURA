using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using Debug = UnityEngine.Debug;

namespace Kagura.Experiments.HiFiIdle.Tests
{
    /// <summary>
    /// Cost of the idle (CPU simulation, render, GC) with the C-lite layers off (V2) and on, plus evidence crops of
    /// the tassels that stay in the single mesh (30, 31, 32, 36, 37; 38 static). Batch numbers: same machine,
    /// offscreen 1920x1080, synchronous GPU readback of one pixel per frame to include GPU time. Not a substitute
    /// for the Editor Profiler on screen, but comparable between the two modes.
    /// </summary>
    public class HiFiIdlePerfTests
    {
        const int N = HiFiIdlePaths.SourceSize;
        HiFiIdleController _ctrl; HiFiIdleView _view; HiFiIdleCliteController _clite; Camera _cam;

        static string EvidenceDir
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_EVIDENCE_DIR");
                var dir = !string.IsNullOrEmpty(env) ? env : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "Unity", "Experiments", "HiFiIdle"));
                Directory.CreateDirectory(dir); return dir;
            }
        }

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(HiFiIdlePaths.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#endif
            for (int i = 0; i < 3; i++) yield return null;
            _ctrl = UnityEngine.Object.FindFirstObjectByType<HiFiIdleController>();
            _view = UnityEngine.Object.FindFirstObjectByType<HiFiIdleView>();
            _clite = UnityEngine.Object.FindFirstObjectByType<HiFiIdleCliteController>();
            _cam = Camera.main;
            _ctrl.autoUpdate = false; _ctrl.usePreset = false; _ctrl.settings = IdleSettings.Default; _ctrl.NotifyChanged();
            _clite.usePreset = false; _clite.settings = new CliteSettings();
            _view.Mode = CompareMode.Animated;
            _ctrl.Tick(0f);
            yield return null;
        }

        bool HasGpu => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        (double simMs, double renderMs, double frameMs, long gcBytes) Measure(int frames, RenderTexture rt, Texture2D one)
        {
            var sw = new Stopwatch(); double sim = 0, ren = 0, all = 0;
            // warm up
            for (int i = 0; i < 30; i++) { _ctrl.Tick(1f / 60f); _view.Apply(); _cam.targetTexture = rt; _cam.Render(); }
            long gc0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < frames; i++)
            {
                var t0 = sw.Elapsed.TotalMilliseconds; sw.Start();
                _ctrl.Tick(1f / 60f);
                var t1 = sw.Elapsed.TotalMilliseconds;
                _view.Apply();
                _cam.targetTexture = rt; _cam.Render();
                RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = null; // GPU sync
                var t2 = sw.Elapsed.TotalMilliseconds; sw.Stop();
                sim += t1 - t0; ren += t2 - t1; all += t2 - t0;
            }
            long gc = GC.GetAllocatedBytesForCurrentThread() - gc0;
            _cam.targetTexture = null;
            return (sim / frames, ren / frames, all / frames, gc / frames);
        }

        [UnityTest]
        public IEnumerator Perf_LayersOff_vs_On()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _cam.orthographicSize = 6.7f; _cam.transform.position = new Vector3(0f, 0f, -10f);
            var sb = new StringBuilder("# EXP-HIFI-IDLE performance (PlayMode batch, generated)\n\n");
            sb.AppendLine($"- GPU {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}; CPU {SystemInfo.processorType}; Unity {Application.unityVersion}; offscreen 1920x1080, 1 px readback per frame (GPU sync); 600 frames per mode, dt 1/60 s");
            var body = _clite.bodyMesh; var tm = _clite.tassels.GetComponent<HiFiIdleMesh>();
            sb.AppendLine($"- Mesh: body {body.VertexCount} vertices / {body.TriangleCount} triangles (8 px grid); tassel layer {tm.VertexCount} vertices / {tm.TriangleCount} triangles (4 px grid)");
            sb.AppendLine();
            sb.AppendLine("| mode | simulation CPU ms | render + GPU sync ms | total ms | GC bytes / frame |");
            sb.AppendLine("|---|---:|---:|---:|---:|");
            for (int rep = 0; rep < 2; rep++)
                foreach (bool on in new[] { false, true })
                {
                    _clite.SetLayers(on); yield return null;
                    var m = Measure(600, rt, one);
                    sb.AppendLine($"| {(on ? "C-lite layers on" : "V2 (layers off)")} run {rep + 1} | {m.simMs:0.000} | {m.renderMs:0.000} | {m.frameMs:0.000} | {m.gcBytes} |");
                    yield return null;
                }
            _clite.SetLayers(true);
            File.WriteAllText(Path.Combine(EvidenceDir, "hifi_idle_perf.md"), sb.ToString());
            Debug.Log(sb.ToString());
            rt.Release(); UnityEngine.Object.Destroy(one);
            yield return null;
        }

        /// <summary>Evidence: the single-mesh tassels (30, 31, 32, 36, 37) and static 38 at 3x, F01 + 7 moments at wind 1.</summary>
        [UnityTest]
        public IEnumerator Evidence_OtherTassels()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            var rt = new RenderTexture(N, N, 24, RenderTextureFormat.ARGB32);
            var read = new Texture2D(N, N, TextureFormat.RGBA32, false);
            _cam.orthographicSize = N / (2f * HiFiIdlePaths.PixelsPerUnit); _cam.transform.position = new Vector3(0f, 0f, -10f);
            Color32[] Grab()
            {
                _cam.targetTexture = rt; _view.Apply(); _cam.Render();
                RenderTexture.active = rt; read.ReadPixels(new Rect(0, 0, N, N), 0, 0); read.Apply(false); RenderTexture.active = null; _cam.targetTexture = null;
                return read.GetPixels32();
            }
            var m = _view.Mode; _view.Mode = CompareMode.Original; var f01 = Grab(); _view.Mode = m;
            _ctrl.settings.wind = 1f; _ctrl.settings.gust = 1f; _ctrl.NotifyChanged();
            var frames = new System.Collections.Generic.List<Color32[]> { f01 };
            for (int k = 0; k < 7; k++) { for (int i = 0; i < 11; i++) _ctrl.Tick(1f / 30f); frames.Add(Grab()); }
            var crops = new (int id, RectInt r)[]
            {
                (30, new RectInt(600, 272, 44, 56)), (31, new RectInt(508, 412, 56, 104)), (32, new RectInt(714, 464, 54, 74)),
                (36, new RectInt(766, 788, 54, 92)), (37, new RectInt(400, 870, 72, 136)), (38, new RectInt(724, 906, 68, 104)),
            };
            const int S = 3;
            foreach (var (id, r) in crops)
            {
                int cw = r.width * S, ch = r.height * S;
                var sheet = new Texture2D(cw * frames.Count, ch, TextureFormat.RGBA32, false);
                for (int c = 0; c < frames.Count; c++)
                    for (int y = 0; y < ch; y++)
                    for (int x = 0; x < cw; x++)
                    {
                        int sx = r.x + x / S, sy = N - 1 - (r.y + (ch - 1 - y) / S);
                        sheet.SetPixel(c * cw + x, y, frames[c][sy * N + sx]);
                    }
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(EvidenceDir, $"hifi_idle_tassel{id}_sheet_3x.png"), sheet.EncodeToPNG());
                UnityEngine.Object.Destroy(sheet);
            }
            rt.Release(); UnityEngine.Object.Destroy(read);
            yield return null;
        }
    }
}
