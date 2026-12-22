using System.Collections;
using System.IO;
using UnityEngine;

namespace Kagura.Showcase
{
    /// <summary>
    /// Evidence helper: plays a scripted tour of the tool bench (the same methods its buttons call) and, when
    /// <see cref="frameFolder"/> is set, saves every rendered frame (game view incl. the IMGUI bench) as JPG at a fixed
    /// capture frame rate. Not used in the presentation itself; started from the editor (MCP) for the operation video.
    /// </summary>
    public sealed class KaguraShowcaseTour : MonoBehaviour
    {
        public string frameFolder;
        public int fps = 15;
        public bool Running { get; private set; }
        public int Frames { get; private set; }
        public string Step { get; private set; } = "";

        public void Begin(string folder, int captureFps, bool fogTour = false)
        {
            frameFolder = folder; fps = captureFps;
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            StartCoroutine(fogTour ? FogTour() : Tour());
            if (!string.IsNullOrEmpty(folder)) StartCoroutine(Capture());
        }

        IEnumerator Capture()
        {
            Time.captureFramerate = fps;
            var eof = new WaitForEndOfFrame();
            while (Running || Frames == 0)
            {
                yield return eof;
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(frameFolder, $"f{Frames:00000}.jpg"), tex.EncodeToJPG(90));
                Destroy(tex);
                Frames++;
            }
            Time.captureFramerate = 0;
        }

        IEnumerator Wait(float s) { yield return new WaitForSeconds(s); }

        /// <summary>v002 tour (~36 s): fog controls first, then compatibility with rain / wind / C78 / post / modes / stages.</summary>
        IEnumerator FogTour()
        {
            Running = true;
            var sc = KaguraShowcase.Instance;
            sc.panelVisible = true; sc.panelCollapsed = false;
            foreach (var t in new[] { "Character  (SG + DOTween)", "Particles + wind", "Rain  (R07)", "Dynamic light  (C78 / R02)" }) sc.SetSectionOpen(t, false);
            sc.SetSectionOpen("Fog / Atmosphere  (F01-F05)", true); sc.SetSectionOpen("Post Processing  (URP)", true);
            Step = "D full + fog"; yield return Wait(2.5f);
            sc.fogOn = false; sc.ApplyFog(); Step = "fog master off"; yield return Wait(2f);
            sc.fogOn = true; sc.ApplyFog(); Step = "fog master on"; yield return Wait(2f);
            sc.f01On = false; sc.ApplyFog(); yield return Wait(1.2f); sc.f01On = true; sc.ApplyFog(); yield return Wait(0.8f);
            sc.f02On = false; sc.ApplyFog(); yield return Wait(1.2f); sc.f02On = true; sc.ApplyFog(); yield return Wait(0.8f);
            sc.f03On = false; sc.ApplyFog(); yield return Wait(1.2f); sc.f03On = true; sc.ApplyFog(); yield return Wait(0.8f);
            sc.f04On = false; sc.ApplyFog(); yield return Wait(1.2f); sc.f04On = true; sc.ApplyFog(); yield return Wait(0.8f);
            sc.f05On = false; sc.ApplyFog(); yield return Wait(1.2f); sc.f05On = true; sc.ApplyFog(); yield return Wait(0.8f);
            sc.fogDensity = 2f; sc.ApplyFog(); Step = "density 200%"; yield return Wait(2f);
            sc.fogDensity = 0.5f; sc.ApplyFog(); Step = "density 50%"; yield return Wait(2f);
            sc.ResetFog(); Step = "reset fog"; yield return Wait(1.5f);
            sc.rainRate = 2; sc.ApplyRain(); sc.windPreset = 2; sc.ApplyWind(); sc.TriggerGust(); Step = "heavy rain + gust"; yield return Wait(3f);
            sc.rainRate = 1; sc.ApplyRain(); sc.windPreset = 1; sc.ApplyWind();
            sc.postOn = false; sc.ApplyPost(); Step = "post off"; yield return Wait(1.8f);
            sc.postOn = true; sc.ApplyPost(); Step = "post on"; yield return Wait(1.5f);
            sc.c78On = false; sc.ApplyLight(); Step = "C78 off"; yield return Wait(1.8f);
            sc.c78On = true; sc.ApplyLight(); Step = "C78 on"; yield return Wait(1.5f);
            sc.SetFull(false); Step = "original"; yield return Wait(2f);
            sc.SetFull(true); Step = "full"; yield return Wait(2f);
            sc.Station(0); yield return Wait(1.5f); sc.Station(1); yield return Wait(1f);
            Step = "done"; Running = false;
        }

        IEnumerator Tour()
        {
            Running = true;
            var sc = KaguraShowcase.Instance;
            sc.panelVisible = true; sc.panelCollapsed = false;
            Step = "D full"; yield return Wait(3f);
            foreach (int r in new[] { 0, 2, -1, 1 }) { sc.rainRate = r; sc.ApplyRain(); Step = "rain " + r; yield return Wait(2.5f); }
            sc.windPreset = 2; sc.ApplyWind(); sc.TriggerGust(); Step = "wind gust"; yield return Wait(3f);
            sc.windPreset = 3; sc.ApplyWind(); Step = "wind reverse"; yield return Wait(2.5f);
            sc.windPreset = 0; sc.ApplyWind(); Step = "wind none"; yield return Wait(2f);
            sc.windPreset = 1; sc.ApplyWind(); Step = "wind breeze"; yield return Wait(1.5f);
            sc.c78On = false; sc.ApplyLight(); Step = "C78 off"; yield return Wait(2.5f);
            sc.c78On = true; sc.ApplyLight(); Step = "C78 on"; yield return Wait(2f);
            sc.postOn = false; sc.ApplyPost(); Step = "post off"; yield return Wait(2.5f);
            sc.postOn = true; sc.ApplyPost(); Step = "post on"; yield return Wait(2f);
            sc.idleOn = false; sc.ApplyIdle(); Step = "idle off"; yield return Wait(3f);
            sc.idleOn = true; sc.ApplyIdle(); sc.breathAmp = 3f; sc.ApplyIdle(); Step = "idle on, breath x2"; yield return Wait(4f);
            sc.breathAmp = 1.5f; sc.ApplyIdle();
            sc.SetFull(false); Step = "original"; yield return Wait(3f);
            sc.SetFull(true); Step = "full"; yield return Wait(3f);
            sc.panelVisible = false; Step = "bench hidden"; yield return Wait(4f);
            sc.panelVisible = true;
            sc.LoadStage(KaguraShowcase.Stage.ZoneC); Step = "zone C"; yield return Wait(5f);
            sc.windPreset = 2; sc.ApplyWind(); Step = "C gust"; yield return Wait(3f);
            sc.LoadStage(KaguraShowcase.Stage.ZoneE); Step = "zone E"; yield return Wait(4f);
            sc.Station(0); yield return Wait(1.5f); sc.Station(2); yield return Wait(1.5f);
            sc.LoadStage(KaguraShowcase.Stage.ZoneD); Step = "zone D"; yield return Wait(4f);
            Step = "done"; Running = false;
        }
    }
}
