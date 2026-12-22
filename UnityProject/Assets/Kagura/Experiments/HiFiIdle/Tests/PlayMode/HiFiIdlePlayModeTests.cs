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
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.HiFiIdle.Tests
{
    /// <summary>
    /// Pixel-level verification in Play Mode. A test camera renders the 1254 px sprite into a 1254x1254
    /// target at exactly 100 px/unit, so source texel (x, y) = render pixel (x, y).
    /// </summary>
    public class HiFiIdlePlayModeTests
    {
        const int N = HiFiIdlePaths.SourceSize;
        HiFiIdleController _ctrl;
        HiFiIdleView _view;
        HiFiIdlePanel _panel;
        Camera _cam;
        static readonly StringBuilder Report = new StringBuilder();

        static string EvidenceDir
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_EVIDENCE_DIR");
                var dir = !string.IsNullOrEmpty(env) ? env
                    : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "Unity", "Experiments", "HiFiIdle"));
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(HiFiIdlePaths.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only");
#endif
            for (int i = 0; i < 3; i++) yield return null;
            _ctrl = UnityEngine.Object.FindFirstObjectByType<HiFiIdleController>();
            _view = UnityEngine.Object.FindFirstObjectByType<HiFiIdleView>();
            _panel = UnityEngine.Object.FindFirstObjectByType<HiFiIdlePanel>();
            _cam = Camera.main;
            Assert.IsNotNull(_ctrl); Assert.IsNotNull(_view); Assert.IsNotNull(_cam);
            _ctrl.autoUpdate = false;
            _ctrl.usePreset = false; // a user preset on disk must not change test inputs
            _ctrl.settings = IdleSettings.Default;
            _ctrl.NotifyChanged();
        }

        [OneTimeTearDown]
        public void WriteReport()
        {
            if (Report.Length == 0) return;
            File.WriteAllText(Path.Combine(EvidenceDir, "hifi_idle_pixel_report.md"),
                "# EXP-HIFI-IDLE pixel report (PlayMode, generated)\n\n" + Report);
        }

        bool HasGpu => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        void Frame1to1()
        {
            _cam.orthographicSize = N / (2f * HiFiIdlePaths.PixelsPerUnit);
            _cam.transform.position = new Vector3(0f, 0f, -10f);
        }

        Color32[] Render(int w = N, int h = N)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var prevT = _cam.targetTexture; var prevA = RenderTexture.active;
            try
            {
                _cam.targetTexture = rt;
                _view.Apply();
                _cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                var px = tex.GetPixels32();
                UnityEngine.Object.Destroy(tex);
                return px;
            }
            finally
            {
                _cam.targetTexture = prevT; RenderTexture.active = prevA; RenderTexture.ReleaseTemporary(rt);
            }
        }

        static bool Same(Color32 a, Color32 b, int tol = 2) =>
            Mathf.Abs(a.r - b.r) <= tol && Mathf.Abs(a.g - b.g) <= tol && Mathf.Abs(a.b - b.b) <= tol;

        static Color32[] Mask()
        {
#if UNITY_EDITOR
            return AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdlePaths.PartMaskPng).GetPixels32();
#else
            return null;
#endif
        }

        static bool IsGround(int id, int index) => HiFiIdleRig.IsGroundPixel(id, index / N + 0.5f);

        void MaxSettings(bool snap)
        {
            var s = _ctrl.settings;
            s.breathAmplitude = 3f; s.wind = 1f; s.gust = 1f; s.inertia = 1f;
            s.chest = s.shoulders = s.head = s.belt = s.sleeves = s.hair = s.tails = s.tassels = s.talismans = 3f;
            s.bodySway = s.skirt = s.apron = s.legs = 3f;
            _ctrl.settings = s;
            _ctrl.PixelSnap = snap;
            _ctrl.EffectEnabled = true;
            _ctrl.CompleteFade();
            _ctrl.NotifyChanged();
        }

        Color32[] RenderOriginal()
        {
            var m = _view.Mode;
            _view.Mode = CompareMode.Original;
            var px = Render();
            _view.Mode = m;
            return px;
        }

        static void Save(string name, Color32[] px, int w = N, int h = N)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px); tex.Apply();
            File.WriteAllBytes(Path.Combine(EvidenceDir, name), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
        }

        [UnityTest]
        public IEnumerator EffectOff_GraphMaterialIsIdenticalToSpriteLitDefault()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            Frame1to1();
            _ctrl.EffectEnabled = false; _ctrl.CompleteFade();
            // material equivalence on the single F01 sprite (the C-lite layer pair has its own test)
            var clite = UnityEngine.Object.FindFirstObjectByType<HiFiIdleCliteController>();
            if (clite != null) { clite.usePreset = false; clite.SetLayers(false); }
            _ctrl.Tick(1.3f);
            _view.Mode = CompareMode.Animated;
            var anim = Render();
            if (clite != null) clite.SetLayers(true);
            var orig = RenderOriginal();
            int diff = 0;
            for (int i = 0; i < anim.Length; i++) if (!Same(anim[i], orig[i])) diff++;
            Report.AppendLine($"- Effect off, Shader Graph material vs Sprite-Lit-Default: {diff} / {anim.Length} pixels differ (tolerance 2/255)");
            Assert.AreEqual(0, diff);
            yield return null;
        }

        [UnityTest]
        public IEnumerator GroundContacts_NeverChange_AtMaximumSettings([Values(false, true)] bool snap)
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            Frame1to1();
            var mask = Mask();
            var orig = RenderOriginal();
            MaxSettings(snap);
            _view.Mode = CompareMode.Animated;
            // Protected = static-part pixels that are visible art (source alpha > 8). The 1-2 alpha
            // background haze around the boots is labelled static too, but is not part of the boots.
            var srcAlpha = _view.original.sprite.texture.GetPixels32();
            int protectedCount = 0, hazeWorst = 0;
            for (int i = 0; i < mask.Length; i++) if (IsGround(mask[i].r, i) && srcAlpha[i].a > 8) protectedCount++;
            int worst = 0, movedTotal = 0, movingCount = 0;
            for (int phase = 0; phase < 8; phase++)
            {
                _ctrl.Tick(0.53f);
                var px = Render();
                int bad = 0, haze = 0, moved = 0, moving = 0;
                for (int i = 0; i < px.Length; i++)
                {
                    bool st = IsGround(mask[i].r, i);
                    if (st)
                    {
                        if (!Same(px[i], orig[i]) && srcAlpha[i].a <= 8) { haze++; continue; }
                        if (!Same(px[i], orig[i]))
                        {
                            if (bad < 8) Report.AppendLine($"  - changed protected px ({i % N},{N - 1 - i / N} top-left) id {mask[i].r} orig {orig[i]} now {px[i]}");
                            bad++;
                        }
                    }
                    else if (orig[i].a > 200) { moving++; if (!Same(px[i], orig[i], 6)) moved++; }
                }
                worst = Mathf.Max(worst, bad);
                hazeWorst = Mathf.Max(hazeWorst, haze);
                movedTotal += moved; movingCount += moving;
                if (phase == 3 && !snap) Save("hifi_idle_max_phase3.png", px);
            }
            Report.AppendLine($"- Max settings (breath 3x, wind 1, gust 1, all parts 3x incl. body sway/skirt/apron, snap {snap}), 8 phases: visible ground-contact pixels (boot soles, umbrella tip) changed (worst phase) {worst} / {protectedCount} (background haze labelled static: {hazeWorst} px covered by moving parts); " +
                              $"non-protected opaque pixels changed {100f * movedTotal / Mathf.Max(1, movingCount):0.0}%");
            Assert.AreEqual(0, worst);
            Assert.Greater(movedTotal, 0);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Head_MovesRigidly_WithPixelSnap()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            Frame1to1();
            var mask = Mask();
            var orig = RenderOriginal();
            var s = IdleSettings.Unit; s.breathAmplitude = 1.5f; s.head = 1f; s.wind = 0f;
            _ctrl.settings = s; _ctrl.PixelSnap = true; _ctrl.EffectEnabled = true; _ctrl.CompleteFade(); _ctrl.NotifyChanged();
            _view.Mode = CompareMode.Animated;
            // Interior of the head: head label, no blending, every mesh vertex that can touch it (<= 12 px) unblended.
            var head = new List<int>();
            for (int y = 24; y < N - 24; y++)
            for (int x = 24; x < N - 24; x++)
            {
                int i = y * N + x;
                if (HiFiIdleRig.KindOf(mask[i].r) != PartKind.Head || mask[i].g != mask[i].r || mask[i].b != mask[i].r || orig[i].a < 250) continue;
                bool inner = true;
                for (int ky = -24; ky <= 24 && inner; ky += 6)
                for (int kx = -24; kx <= 24 && inner; kx += 6)
                {
                    var m2 = mask[i + ky * N + kx];
                    inner = m2.r == mask[i].r && m2.g == m2.r && m2.b == m2.r; // no neighbour blending
                }
                if (inner) head.Add(i);
            }
            Assume.That(head.Count, Is.GreaterThan(3000));
            float worstMatch = 1f; Vector2Int lastShift = default;
            float t = 0f;
            for (int phase = 0; phase < 6; phase++)
            {
                _ctrl.Tick(0.4f); t += 0.4f;
                var px = Render();
                float best = 0f; Vector2Int bestShift = default;
                for (int dy = -30; dy <= 30; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int ok = 0;
                    foreach (int i in head) { int j = i + dy * N + dx; if (j >= 0 && j < px.Length && Same(px[j], orig[i])) ok++; }
                    float m = ok / (float)head.Count;
                    if (m > best) { best = m; bestShift = new Vector2Int(dx, dy); }
                }
                worstMatch = Mathf.Min(worstMatch, best);
                lastShift = bestShift;
            }
            Report.AppendLine($"- Head rigidity (snap on, breath 1.5x, head 1x, face core >= 24 px from other parts): {head.Count} interior pixels; worst phase matches the original after a pure integer shift for {100f * worstMatch:0.00}% (last shift {lastShift})");
            Assert.GreaterOrEqual(worstMatch, 0.995f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator HlslReference_MatchesShaderGraph()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
#if UNITY_EDITOR
            Frame1to1();
            MaxSettings(false);
            _ctrl.Tick(1.1f);
            _view.Mode = CompareMode.Animated;
            var sg = Render();
            var sgMat = _view.animated.sharedMaterial;
            _view.animated.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(HiFiIdlePaths.HlslMaterial);
            var hl = Render();
            _view.animated.sharedMaterial = sgMat;
            int diff = 0;
            for (int i = 0; i < sg.Length; i++) if (!Same(sg[i], hl[i])) diff++;
            Report.AppendLine($"- HLSL reference vs Shader Graph at max settings: {diff} / {sg.Length} pixels differ (tolerance 2/255)");
            Assert.Less(diff, sg.Length / 1000);
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator BreathSpeedSlider_ChangesPeriod_WithoutJumps()
        {
            const float dt = 1f / 60f;
            _ctrl.BreathBpm = 20f;
            _ctrl.RestartMotion();
            var peaks = new List<float>();
            float prev = 0f, prev2 = 0f, t = 0f, maxStep = 0f;
            for (int i = 0; i < 60 * 12; i++)
            {
                if (i == 60 * 8 + 17) _ctrl.BreathBpm = 28f; // change mid-cycle
                _ctrl.Tick(dt); t += dt;
                float b = _ctrl.Breath;
                maxStep = Mathf.Max(maxStep, Mathf.Abs(b - prev));
                if (i < 60 * 8 && prev > prev2 && prev >= b && prev > 0.99f) peaks.Add(t - dt);
                prev2 = prev; prev = b;
            }
            var periods = new List<float>();
            for (int i = 1; i < peaks.Count; i++) periods.Add(peaks[i] - peaks[i - 1]);
            float avg = periods.Count > 0 ? periods.Average() : 0f;
            Report.AppendLine($"- Breath at 20 bpm: measured period {avg:0.000} s (expected 3.000); max per-frame change after switching to 28 bpm mid-cycle {maxStep:0.000}");
            Assert.That(avg, Is.InRange(2.95f, 3.05f));
            Assert.Less(maxStep, 0.05f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Panel_SlidersDriveController_ResetRestoresDefaults()
        {
            yield return null;
            Assert.IsNotNull(_panel); Assert.IsTrue(_panel.IsBuilt);
            _panel.Sliders["Wind"].value = 0.8f;
            Assert.AreEqual(0.8f, _ctrl.settings.wind, 1e-4f);
            _panel.Sliders["Tails"].value = 1.7f;
            Assert.AreEqual(1.7f, _ctrl.settings.tails, 1e-4f);
            _panel.Sliders["Speed (bpm)"].value = 24f;
            Assert.AreEqual(24f, _ctrl.settings.breathBpm, 1e-3f);
            _panel.Toggles["Effect on"].isOn = false;
            Assert.IsFalse(_ctrl.EffectEnabled);
            _panel.Buttons["Original"].onClick.Invoke();
            Assert.AreEqual(CompareMode.Original, _view.Mode);
            Assert.IsTrue(_view.original.enabled); Assert.IsFalse(_view.animated.enabled);
            _panel.Buttons["Split"].onClick.Invoke();
            Assert.IsTrue(_view.originalClip.enabled && _view.animated.enabled);
            _panel.Buttons["Reset"].onClick.Invoke();
            Assert.AreEqual(IdleSettings.Default.wind, _ctrl.settings.wind);
            Assert.AreEqual(IdleSettings.Default.tails, _ctrl.settings.tails);
            Assert.IsTrue(_ctrl.EffectEnabled);
            Assert.AreEqual(CompareMode.Animated, _view.Mode);
            Assert.AreEqual(IdleSettings.Default.wind, _panel.Sliders["Wind"].value, 1e-4f);
            Assert.IsTrue(_panel.Toggles["Effect on"].isOn);
        }

        [UnityTest]
        public IEnumerator SplitView_LeftIsOriginal_RightIsAnimated()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            Frame1to1();
            MaxSettings(false);
            _ctrl.Tick(0.9f);
            _view.Mode = CompareMode.Animated;
            var anim = Render();
            var orig = RenderOriginal();
            _view.Mode = CompareMode.Split;
            _view.Split01 = 0.5f;
            var split = Render();
            int badL = 0, badR = 0;
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                int i = y * N + x;
                if (x < N / 2 - 2 && !Same(split[i], orig[i])) badL++;
                if (x > N / 2 + 2 && !Same(split[i], anim[i])) badR++;
            }
            Report.AppendLine($"- Split view at 50%: left half differs from original in {badL} px, right half differs from animation in {badR} px");
            Save("hifi_idle_split_view.png", split);
            Assert.AreEqual(0, badL); Assert.AreEqual(0, badR);
            yield return null;
        }

        /// <summary>Evidence: whole scene with the control panel (canvas switched to camera space for the capture).</summary>
        [UnityTest]
        public IEnumerator Evidence_PanelOverview()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            const int W = 1920, H = 1080;
            var canvas = _panel.GetComponentInChildren<Canvas>();
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            _cam.targetTexture = rt;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _cam;
            canvas.planeDistance = 1f;
            foreach (var (mode, file) in new[] { (CompareMode.Animated, "hifi_idle_overview_panel.png"), (CompareMode.Split, "hifi_idle_overview_split.png") })
            {
                _view.Mode = mode;
                _view.Preset = ViewPreset.Full;
                _ctrl.Tick(0.9f);
                yield return null;
                Canvas.ForceUpdateCanvases();
                _view.Apply();
                _cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                File.WriteAllBytes(Path.Combine(EvidenceDir, file), tex.EncodeToPNG());
                UnityEngine.Object.Destroy(tex);
                RenderTexture.active = null;
            }
            _cam.targetTexture = null;
            rt.Release();
        }

        /// <summary>Evidence images: phase sheet, motion heat map, region map; plus optional frame dump for a GIF.</summary>
        [UnityTest]
        public IEnumerator Evidence_PhaseSheet_HeatMap_Regions()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            Frame1to1();
            // KAGURA_USE_PRESET=1 renders the evidence with the user's saved preset (what they review in Play mode).
            _ctrl.usePreset = Environment.GetEnvironmentVariable("KAGURA_USE_PRESET") == "1";
            _ctrl.ResetToDefaults();
            _ctrl.autoUpdate = false;
            _ctrl.Tick(3.75f * 2f); // settle two cycles at default settings
            _view.Mode = CompareMode.MotionHeat;
            Save("hifi_idle_motion_heat.png", Render());
            _view.Mode = CompareMode.Regions;
            Save("hifi_idle_regions.png", Render());
            _view.Mode = CompareMode.Animated;

            // 8 phases of one breath, downscaled 2x into a 4x2 sheet.
            const int cell = N / 2;
            var sheet = new Color32[cell * 4 * cell * 2];
            for (int p = 0; p < 8; p++)
            {
                var px = Render();
                int ox = (p % 4) * cell, oy = (1 - p / 4) * cell;
                for (int y = 0; y < cell; y++)
                for (int x = 0; x < cell; x++)
                {
                    var c = px[(2 * y) * N + 2 * x];
                    var bg = new Color32(28, 30, 43, 255);
                    float a = c.a / 255f;
                    sheet[(oy + y) * cell * 4 + ox + x] = new Color32((byte)(c.r * a + bg.r * (1 - a)), (byte)(c.g * a + bg.g * (1 - a)), (byte)(c.b * a + bg.b * (1 - a)), 255);
                }
                _ctrl.Tick(3.75f / 8f);
            }
            Save("hifi_idle_phase_sheet.png", sheet, cell * 4, cell * 2);

            var framesDir = Environment.GetEnvironmentVariable("KAGURA_FRAMES_DIR");
            if (!string.IsNullOrEmpty(framesDir))
            {
                Directory.CreateDirectory(framesDir);
                for (int f = 0; f < 60; f++) // 2 breaths at 16 bpm, 8 fps sampling -> 7.5 s
                {
                    var px = Render();
                    var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
                    tex.SetPixels32(px); tex.Apply();
                    File.WriteAllBytes(Path.Combine(framesDir, $"frame_{f:000}.png"), tex.EncodeToPNG());
                    UnityEngine.Object.Destroy(tex);
                    _ctrl.Tick(0.125f);
                }
            }
            yield return null;
        }
    }
}
