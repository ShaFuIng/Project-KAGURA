using System;
using System.Collections;
using System.IO;
using Kagura.Experiments.HiFiIdle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Kagura.Experiments.FoxTail.Tests
{
    /// <summary>
    /// Frame sequences for the review videos (JPEG frames; the batch script encodes them with ffmpeg). Deterministic: manual
    /// ticks at the target frame rate, fixed flick seed. Frames go to KAGURA_FOX_FRAMES_DIR (default: temp cache).
    /// Only runs when KAGURA_FOX_RECORD=1 so the normal suite stays fast.
    /// </summary>
    public class FoxTailRecordingTests : FoxTailTestBase
    {
        static string FramesRoot
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_FOX_FRAMES_DIR");
                return !string.IsNullOrEmpty(env) ? env : Path.Combine(Application.temporaryCachePath, "fox_tail_frames");
            }
        }

        static bool Enabled => Environment.GetEnvironmentVariable("KAGURA_FOX_RECORD") == "1";

        int _frame;
        string _dir;

        void Begin(string name)
        {
            _dir = Path.Combine(FramesRoot, name);
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            Directory.CreateDirectory(_dir);
            _frame = 0;
        }

        /// <summary>Full canvas (1254 px world) into size x size.</summary>
        void FrameFull() { _cam.orthographicSize = N / 200f; _cam.transform.position = new Vector3(0f, 0f, -10f); }

        /// <summary>2x close-up centred on a top-left source pixel (720 px render = 360 source px).</summary>
        void FrameClose(Vector2 centerTopLeft)
        {
            _cam.orthographicSize = 1.8f;
            _cam.transform.position = new Vector3((centerTopLeft.x - N * 0.5f) / 100f, (N * 0.5f - centerTopLeft.y) / 100f, -10f);
        }

        void Shoot(int size)
        {
            var px = Render(size, size);
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.SetPixels32(px); t.Apply();
            File.WriteAllBytes(Path.Combine(_dir, $"f{_frame++:00000}.jpg"), t.EncodeToJPG(92));
            UnityEngine.Object.Destroy(t);
        }

        void Run(float seconds, int fps, int size, Action<float> perFrame = null)
        {
            int n = Mathf.RoundToInt(seconds * fps);
            for (int k = 0; k < n; k++)
            {
                perFrame?.Invoke(k / (float)fps);
                Step(1f / fps);
                Shoot(size);
            }
        }

        void Fresh(FoxViewMode mode, bool flicks = true)
        {
            _fox.ResetAll(); _fox.global.nineV005 = false; _fox.global.nineV007 = false; _fox.global.activeMoves = flicks; _fox.SetMode(mode); _fox.RestartMotion(); _ctrl.RestartMotion(); _fox.SnapToTargets();
            _ctrl.settings = IdleSettings.Default; _ctrl.NotifyChanged();
        }

        [UnityTest]
        public IEnumerator Record_All()
        {
            if (!Enabled) Assert.Ignore("set KAGURA_FOX_RECORD=1 to record");
            if (!HasGpu) Assert.Ignore("No GPU");
            const int Full = 1080, Close = 720;

            // 1) single tail 06, C-shaped idle (with the occasional flick), 30 and 60 fps
            foreach (int fps in new[] { 30, 60 })
            {
                Fresh(FoxViewMode.MainTail); FrameFull(); Begin($"single06_{fps}fps"); Run(12f, fps, Full);
                yield return null;
            }
            // 2) no tail, same clock (for the side-by-side with the single tail)
            Fresh(FoxViewMode.NoTail); FrameFull(); Begin("notail_30fps"); Run(12f, 30, Full);
            yield return null;
            // 3) the nine tails one by one (solo, fades included), 2.5 s each
            Fresh(FoxViewMode.Custom); FrameFull(); Begin("nine_solo_30fps");
            Run(22.5f, 30, Full, t => { int n = Mathf.Min(9, 1 + (int)(t / 2.5f)); if (_fox.solo != n) _fox.solo = n; });
            _fox.solo = 0;
            yield return null;
            // 4) all nine (stress test, provisional arrangement): out of phase, then in phase
            Fresh(FoxViewMode.AllNine); FrameFull(); Begin("all9_out_of_phase_30fps"); Run(8f, 30, Full);
            Fresh(FoxViewMode.AllNine); _fox.global.inPhase = true; _fox.SnapToTargets(); FrameFull(); Begin("all9_in_phase_30fps"); Run(8f, 30, Full);
            yield return null;
            // 5) close-ups 2x: left sleeve over the main tail, skirt with the tail root
            Fresh(FoxViewMode.MainTail); FrameClose(new Vector2(400, 520)); Begin("closeup_left_sleeve_30fps"); Run(8f, 30, Close);
            Fresh(FoxViewMode.MainTail); FrameClose(new Vector2(610, 760)); Begin("closeup_skirt_30fps"); Run(8f, 30, Close);
            Frame1to1();
            File.WriteAllText(Path.Combine(FramesRoot, "frames_done.txt"), DateTime.Now.ToString("s"));
            yield return null;
        }

        /// <summary>Panel screenshot: needs a real Game view (run without -batchmode).</summary>
        [UnityTest]
        public IEnumerator Record_PanelScreenshot()
        {
            if (!Enabled) Assert.Ignore("set KAGURA_FOX_RECORD=1 to record");
            if (Application.isBatchMode) Assert.Ignore("IMGUI panel needs a Game view: run without -batchmode");
            _ctrl.autoUpdate = true;
            _fox.showPanel = true;
            _view.ApplyFraming();
            for (int i = 0; i < 60; i++) yield return null;
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(EvidenceDir, "panel_screenshot.png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
        }
    }
}
