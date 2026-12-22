using System;
using System.Collections;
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
    /// <summary>C-lite v004 tassel layers in the HiFi idle scene, rendered 1:1 (source texel = render pixel).</summary>
    public class HiFiIdleClitePlayModeTests
    {
        const int N = HiFiIdlePaths.SourceSize;
        HiFiIdleController _ctrl;
        HiFiIdleView _view;
        HiFiIdleCliteController _clite;
        HiFiIdleExpressionController _expr;
        HiFiIdlePanel _panel;
        Camera _cam;
        static readonly StringBuilder Report = new StringBuilder();

        static string EvidenceDir
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_EVIDENCE_DIR");
                var dir = !string.IsNullOrEmpty(env) ? env : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "Unity", "Experiments", "HiFiIdle"));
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
            _clite = UnityEngine.Object.FindFirstObjectByType<HiFiIdleCliteController>();
            _expr = UnityEngine.Object.FindFirstObjectByType<HiFiIdleExpressionController>();
            _panel = UnityEngine.Object.FindFirstObjectByType<HiFiIdlePanel>();
            _cam = Camera.main;
            Assert.IsNotNull(_clite, "C-lite controller missing from the scene");
            Assert.IsTrue(_clite.Available, "C-lite assets missing");
            _ctrl.autoUpdate = false; _ctrl.usePreset = false;
            _ctrl.settings = IdleSettings.Default; _ctrl.NotifyChanged();
            _clite.usePreset = false; _clite.settings = new CliteSettings(); _clite.SetLayers(true);
            if (_expr != null) { _expr.usePreset = false; _expr.settings = new ExpressionSettings(); _expr.SetNaturalBlink(false); _expr.StopSpirit(); _expr.ClearForce(); }
            _cam.orthographicSize = N / (2f * HiFiIdlePaths.PixelsPerUnit);
            _cam.transform.position = new Vector3(0f, 0f, -10f);
            _view.Mode = CompareMode.Animated;
            _ctrl.Tick(0f);
            yield return null; // meshes built, alternate body sprite applied
        }

        [OneTimeTearDown]
        public void WriteReport()
        {
            if (Report.Length == 0) return;
            File.WriteAllText(Path.Combine(EvidenceDir, "hifi_idle_clite_report.md"), "# EXP-HIFI-IDLE C-lite v004 integration report (PlayMode, generated)\n\n" + Report);
        }

        bool HasGpu => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        Color32[] Render()
        {
            var rt = RenderTexture.GetTemporary(N, N, 24, RenderTextureFormat.ARGB32);
            var prevT = _cam.targetTexture; var prevA = RenderTexture.active;
            try
            {
                _cam.targetTexture = rt; _view.Apply(); _cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, N, N), 0, 0); tex.Apply();
                var px = tex.GetPixels32(); UnityEngine.Object.Destroy(tex); return px;
            }
            finally { _cam.targetTexture = prevT; RenderTexture.active = prevA; RenderTexture.ReleaseTemporary(rt); }
        }

        static int Diff(Color32[] a, Color32[] b, int tol, Func<int, bool> include = null)
        {
            int n = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (include != null && !include(i)) continue;
                if (Mathf.Abs(a[i].r - b[i].r) > tol || Mathf.Abs(a[i].g - b[i].g) > tol || Mathf.Abs(a[i].b - b[i].b) > tol) n++;
            }
            return n;
        }

        static int MaxDiff(Color32[] a, Color32[] b)
        {
            int m = 0;
            for (int i = 0; i < a.Length; i++) m = Mathf.Max(m, Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b));
            return m;
        }

        /// <summary>Top-left bounding box and a few samples of the pixels that differ by more than tol.</summary>
        static string Where(Color32[] a, Color32[] b, int tol, Func<int, bool> include = null)
        {
            int x0 = N, y0 = N, x1 = -1, y1 = -1; var sb = new StringBuilder(); int shown = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (include != null && !include(i)) continue;
                int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b));
                if (d <= tol) continue;
                int x = i % N, y = N - 1 - i / N;
                x0 = Mathf.Min(x0, x); y0 = Mathf.Min(y0, y); x1 = Mathf.Max(x1, x); y1 = Mathf.Max(y1, y);
                if (shown++ < 6) sb.Append($" ({x},{y}) {a[i]} vs {b[i]};");
            }
            return x1 < 0 ? "none" : $"bbox top-left ({x0},{y0})-({x1},{y1});{sb}";
        }

        Color32[] RenderOriginal()
        {
            var m = _view.Mode; _view.Mode = CompareMode.Original; var px = Render(); _view.Mode = m; return px;
        }

        [UnityTest]
        public IEnumerator LayersOn_AtRest_LooksLikeF01()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            Assert.IsTrue(_clite.bodyMesh.ShowingAlternate, "body should show the inpainted base");
            Assert.IsTrue(_clite.tassels.enabled, "tassel layer should be drawn");
            _ctrl.EffectEnabled = false; _ctrl.CompleteFade();
            var img = Render();
            var orig = RenderOriginal();
            int max = MaxDiff(img, orig), n3 = Diff(img, orig, 3), n0 = Diff(img, orig, 0);
            _ctrl.EffectEnabled = true; _ctrl.CompleteFade();
            Report.AppendLine($"- Effect off, layers on (inpainted base + tassel layer) vs F01 with Sprite-Lit-Default: max {max}/255, {n0} px differ at all, {n3} px above 3/255; {Where(img, orig, 3)}");
            Assert.LessOrEqual(max, 4);
            yield return null;
        }

        [UnityTest]
        public IEnumerator LayersOff_IsTheV2Idle()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            _ctrl.Tick(1.3f);
            _clite.SetLayers(false);
            var off = Render();
            Assert.IsFalse(_clite.bodyMesh.ShowingAlternate); Assert.IsFalse(_clite.tassels.enabled);
            // reference: the same simulation state with the C-lite component taken out of the view
            var keepC = _view.clite; var keepT = _view.tassels;
            _view.clite = null; _view.tassels = null; _clite.tassels.enabled = false;
            var v2 = Render();
            _view.clite = keepC; _view.tassels = keepT;
            int d = Diff(off, v2, 0);
            Report.AppendLine($"- Layers off vs V2 without the C-lite component (same state): {d} px differ");
            Assert.AreEqual(0, d);
            _clite.SetLayers(true);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RootStaysOnTheBody_TipSwingIsRestrained()
        {
            _ctrl.settings.wind = 1f; _ctrl.settings.gust = 1f; _ctrl.NotifyChanged();
            var sim = _ctrl.Simulation;
            float worstRoot = 0f; var tipMax = new float[4]; var tipSum = new float[4]; int n = 0;
            var ids = _clite.Rig.tassels.Select(t => t.id).ToArray();
            for (int f = 0; f < 30 * 30; f++)
            {
                _ctrl.Tick(1f / 30f);
                for (int k = 0; k < ids.Length; k++)
                {
                    worstRoot = Mathf.Max(worstRoot, (sim.LayerRootDisplacement(ids[k]) - sim.LayerRootBodyDisplacement(ids[k])).magnitude);
                    float tip = sim.LayerTipSwing(ids[k]).magnitude;
                    tipMax[k] = Mathf.Max(tipMax[k], tip); tipSum[k] += tip;
                }
                n++;
            }
            var line = new StringBuilder($"- 30 s at wind 1 / gust 1 (defaults otherwise): layer root vs body at the root, worst {worstRoot:0.000} px; tip swing max/mean");
            for (int k = 0; k < ids.Length; k++) line.Append($" {ids[k]}: {tipMax[k]:0.00}/{tipSum[k] / n:0.00}");
            Report.AppendLine(line.ToString());
            Assert.Less(worstRoot, 0.01f);
            for (int k = 0; k < ids.Length; k++) { Assert.LessOrEqual(tipMax[k], _clite.settings.maxTipPx + 1e-3f); Assert.Greater(tipMax[k], 0.3f, "tassel should move"); }
            // root weights baked into the rig must match the body mask texture at the root pixel
            foreach (var t in _clite.Rig.tassels)
            {
                var px = _clite.bodyMask.GetPixel(Mathf.FloorToInt(t.root.x), Mathf.FloorToInt(t.root.y));
                Assert.AreEqual(t.bodyIds[0], Mathf.RoundToInt(px.r * 255f), $"tassel {t.id} root id");
                Assert.AreEqual(t.bodyIds[1], Mathf.RoundToInt(px.g * 255f), $"tassel {t.id} root neighbour");
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator DefaultSwing_StaysWithinOneToThreePx()
        {
            // the user's tuned body preset (wind 0.5 etc.) with the default C-lite settings
            var sim = _ctrl.Simulation;
            var ids = _clite.Rig.tassels.Select(t => t.id).ToArray();
            var tipMax = new float[4]; var tipSum = new float[4]; int n = 0;
            for (int f = 0; f < 30 * 20; f++)
            {
                _ctrl.Tick(1f / 30f);
                if (f < 60) continue;
                for (int k = 0; k < ids.Length; k++) { float tip = sim.LayerTipSwing(ids[k]).magnitude; tipMax[k] = Mathf.Max(tipMax[k], tip); tipSum[k] += tip; }
                n++;
            }
            var line = new StringBuilder("- 20 s at IdleSettings.Default (wind 0.5, gust 0.4) and default C-lite: tip swing max/mean");
            for (int k = 0; k < ids.Length; k++) line.Append($" {ids[k]}: {tipMax[k]:0.00}/{tipSum[k] / n:0.00}");
            Report.AppendLine(line.ToString());
            for (int k = 0; k < ids.Length; k++) { Assert.That(tipMax[k], Is.InRange(0.8f, 3f)); }
            yield return null;
        }

        [UnityTest]
        public IEnumerator GroundContacts_StillNeverMove()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            var orig = RenderOriginal();
            var src = _view.original.sprite.texture.GetPixels32();
#if UNITY_EDITOR
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdleCliteBuilder_BodyMask).GetPixels32();
#else
            Color32[] mask = null;
#endif
            var s = _ctrl.settings;
            s.breathAmplitude = 3f; s.wind = 2f; s.gust = 1f;
            s.chest = s.shoulders = s.head = s.belt = s.sleeves = s.hair = s.tails = s.tassels = s.talismans = s.bodySway = s.skirt = s.apron = s.legs = 3f;
            _ctrl.settings = s; _ctrl.NotifyChanged();
            _clite.settings.amplitude = 2f; _clite.NotifyChanged();
            int worst = 0, count = 0;
            for (int k = 0; k < 8; k++)
            {
                for (int i = 0; i < 25; i++) _ctrl.Tick(1f / 30f);
                var px = Render();
                int bad = 0;
                for (int i = 0; i < px.Length; i++)
                {
                    if (!HiFiIdleRig.IsGroundPixel(mask[i].r, i / N + 0.5f) || src[i].a <= 8) continue;
                    if (k == 0) count++;
                    if (Mathf.Abs(px[i].r - orig[i].r) > 2 || Mathf.Abs(px[i].g - orig[i].g) > 2 || Mathf.Abs(px[i].b - orig[i].b) > 2) bad++;
                }
                worst = Mathf.Max(worst, bad);
            }
            Report.AppendLine($"- Ground contacts with layers on, all body sliders 3x, wind 2, C-lite swing 2x: {worst} / {count} px changed");
            Assert.AreEqual(0, worst);
            yield return null;
        }

        const string HiFiIdleCliteBuilder_BodyMask = HiFiIdlePaths.Root + "/Generated/Clite/hifi_clite_body_mask.png";

        [UnityTest]
        public IEnumerator ShaderGraph_Equals_Hlsl_WithLayers()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
#if UNITY_EDITOR
            _ctrl.settings.wind = 1.5f; _ctrl.NotifyChanged();
            _ctrl.Tick(2.1f);
            var sg = _view.animated.sharedMaterial;
            var hlsl = AssetDatabase.LoadAssetAtPath<Material>(HiFiIdlePaths.HlslMaterial);
            var a = Render();
            _view.animated.sharedMaterial = hlsl; _clite.tassels.sharedMaterial = hlsl;
            var b = Render();
            _view.animated.sharedMaterial = sg; _clite.tassels.sharedMaterial = sg;
            int d = Diff(a, b, 2);
            Report.AppendLine($"- Shader Graph vs HLSL with the tassel layer swinging: {d} px differ (tolerance 2/255)");
            Assert.AreEqual(0, d);
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator FaceAndExpression_Unaffected()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            _ctrl.Tick(1.7f);
            if (_expr != null) _expr.ForceFrame(_expr.Data.spirit, 17);
            var on = Render();
            _clite.SetLayers(false);
            var off = Render();
            _clite.SetLayers(true);
            if (_expr != null) _expr.ClearForce();
            // top-left y < 520: head, face, chest, arms (the tassels start at y 553)
            int d = Diff(on, off, 0, i => (N - 1 - i / N) < 300);
            int d2 = Diff(on, off, 0, i => (N - 1 - i / N) < 520);
            Report.AppendLine($"- Head and face (top-left y < 300, v005 frame 18 shown) with layers on vs off: {d} px differ; whole upper body y < 520: {d2} px ({Where(on, off, 0, i => (N - 1 - i / N) < 520)})");
            Assert.AreEqual(0, d);
            yield return null;
        }

        /// <summary>Evidence: waist crop (all four tassels) at 4x, F01 and eight moments of a windy idle, layers on.</summary>
        [UnityTest]
        public IEnumerator Evidence_WaistSheet()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            var crop = new RectInt(540, 530, 240, 260); const int S = 3;
            var cells = new System.Collections.Generic.List<Color32[]>();
            cells.Add(RenderOriginal());
            _ctrl.settings.wind = 1f; _ctrl.settings.gust = 1f; _ctrl.NotifyChanged();
            for (int k = 0; k < 7; k++) { for (int i = 0; i < 11; i++) _ctrl.Tick(1f / 30f); cells.Add(Render()); }
            int cw = crop.width * S, ch = crop.height * S, cols = 4, rows = 2;
            var sheet = new Texture2D(cw * cols, ch * rows, TextureFormat.RGBA32, false);
            for (int c = 0; c < cells.Count; c++)
            {
                int ox = (c % cols) * cw, oy = (rows - 1 - c / cols) * ch;
                for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                {
                    int sx = crop.x + x / S, sy = N - 1 - (crop.y + (ch - 1 - y) / S);
                    sheet.SetPixel(ox + x, oy + y, cells[c][sy * N + sx]);
                }
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(EvidenceDir, "hifi_idle_clite_waist_sheet_3x.png"), sheet.EncodeToPNG());
            UnityEngine.Object.Destroy(sheet);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ResetAndPresets_KeepUserFilesAndLayersDefault()
        {
            var userPreset = HiFiIdleController.PresetPath;
            string before = File.Exists(userPreset) ? File.ReadAllText(userPreset) : null;
            _clite.settings.amplitude = 1.7f; _clite.SetLayers(false);
            _panel.ResetAll();
            Assert.IsTrue(_clite.settings.layersOn, "Reset turns the approved layers back on");
            Assert.AreEqual(1f, _clite.settings.amplitude);
            string after = File.Exists(userPreset) ? File.ReadAllText(userPreset) : null;
            Assert.AreEqual(before, after, "the user's body preset must not be touched");
            Assert.IsTrue(_panel.Toggles.ContainsKey("Tassel layers"));
            foreach (var s in new[] { "Tassel swing", "Tassel speed", "Tassel max tip", "Tassel phase" }) Assert.IsTrue(_panel.Sliders.ContainsKey(s), s);
            yield return null;
        }
    }
}
