using System;
using System.Collections;
using System.Collections.Generic;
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

namespace Kagura.Experiments.HiFiIdle.Tests
{
    /// <summary>V3 expression layer, rendered at 1:1 (source texel = render pixel).</summary>
    public class HiFiIdleExpressionPlayModeTests
    {
        const int N = HiFiIdlePaths.SourceSize;
        HiFiIdleController _ctrl;
        HiFiIdleView _view;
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
            _expr = UnityEngine.Object.FindFirstObjectByType<HiFiIdleExpressionController>();
            _panel = UnityEngine.Object.FindFirstObjectByType<HiFiIdlePanel>();
            _cam = Camera.main;
            Assert.IsNotNull(_expr, "expression controller missing from the scene");
            _ctrl.autoUpdate = false;
            _ctrl.usePreset = false;
            _ctrl.settings = IdleSettings.Default;
            _ctrl.NotifyChanged();
            _expr.usePreset = false;
            _expr.settings = new ExpressionSettings();
            _expr.ClearForce();
            _expr.StopSpirit();
            _expr.Blink.Reseed(4242);
            _expr.SetNaturalBlink(false); // render tests choose frames explicitly
            _cam.orthographicSize = N / (2f * HiFiIdlePaths.PixelsPerUnit);
            _cam.transform.position = new Vector3(0f, 0f, -10f);
            _view.Mode = CompareMode.Animated;
        }

        [OneTimeTearDown]
        public void WriteReport()
        {
            if (Report.Length == 0) return;
            File.WriteAllText(Path.Combine(EvidenceDir, "hifi_idle_expression_report.md"), "# EXP-HIFI-IDLE V3 expression report (PlayMode, generated)\n\n" + Report);
        }

        bool HasGpu => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        Color32[] Render()
        {
            var rt = RenderTexture.GetTemporary(N, N, 24, RenderTextureFormat.ARGB32);
            var prevT = _cam.targetTexture; var prevA = RenderTexture.active;
            try
            {
                _cam.targetTexture = rt;
                _view.Apply();
                _cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, N, N), 0, 0); tex.Apply();
                var px = tex.GetPixels32();
                UnityEngine.Object.Destroy(tex);
                return px;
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

        static Color32[] Pixels(Texture2D t)
        {
#if UNITY_EDITOR
            return t.isReadable ? t.GetPixels32() : null;
#else
            return null;
#endif
        }

        [UnityTest]
        public IEnumerator ExpressionsOffOrOpenFrame_IdenticalToV2()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            _ctrl.Tick(1.7f);
            _expr.showExpressions = false;
            var off = Render();
            var keep = _view.expression; _view.expression = null;
            var v2 = Render();
            _view.expression = keep; _expr.showExpressions = true;
            _expr.ForceFrame(_expr.Data.blink, _expr.Data.blink.FrameIndex("open"));
            var open = Render();
            _expr.ForceFrame(_expr.Data.spirit, 0); // v005 frame 01 = original smile
            var first = Render();
            _expr.ClearForce();
            int d1 = Diff(off, v2, 0), d2 = Diff(open, v2, 0), d3 = Diff(first, v2, 0), d3t = Diff(first, v2, 4);
            Report.AppendLine($"- Expressions hidden vs V2 (no expression layer): {d1} px; atlas 'open' frame applied vs V2: {d2} px; v005 frame 01 vs V2: {d3} px at tolerance 0, {d3t} px at tolerance 4/255 (deformed body; sub-texel GPU filtering precision differs between the 1254 px F01 and the 512 px atlas where the patch sits between pixels)");
            for (int i = 0, shown = 0; i < first.Length && shown < 6; i++)
                if (first[i].r != v2[i].r || first[i].g != v2[i].g || first[i].b != v2[i].b) { shown++; Report.AppendLine($"  - v005 f01 diff at ({i % N},{N - 1 - i / N} top-left): {first[i]} vs {v2[i]}"); }
            Assert.AreEqual(0, d1); Assert.AreEqual(0, d2); Assert.AreEqual(0, d3t); Assert.Less(d3, 64);
            yield return null;
        }

        [UnityTest]
        public IEnumerator OutsideMask_ZeroDifference_AllFrames()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            var bm = Pixels(_expr.blinkMask); var sm = Pixels(_expr.spiritMask);
            Assume.That(bm != null && sm != null, "masks must be readable");
            int worstStatic = 0, worstDeformed = 0, changedMax = 0;
            foreach (bool deform in new[] { false, true })
            {
                _ctrl.EffectEnabled = deform; _ctrl.CompleteFade();
                _ctrl.Tick(0.9f);
                _expr.ClearForce();
                var baseImg = Render();
                var sets = new List<(ExprSet set, Color32[] mask, int frame)>();
                foreach (var n in new[] { "quarter", "half", "almost", "closed" }) sets.Add((_expr.Data.blink, bm, _expr.Data.blink.FrameIndex(n)));
                for (int f = 0; f < 35; f++) sets.Add((_expr.Data.spirit, sm, f));
                foreach (var (set, mask, frame) in sets)
                {
                    _expr.ForceFrame(set, frame);
                    var img = Render();
                    // union of the channel crops, grown by 16 px when the body is deformed (head shift)
                    int grow = deform ? 16 : 0;
                    bool Inside(int i)
                    {
                        int x = i % N, y = i / N;
                        if (!deform) { var m = mask[i]; return m.r > 0 || m.g > 0 || m.b > 0; }
                        foreach (var ch in set.channels)
                            if (x >= ch.rect.x - grow && x < ch.rect.xMax + grow && y >= ch.rect.y - grow && y < ch.rect.yMax + grow) return true;
                        return false;
                    }
                    int outside = Diff(img, baseImg, 0, i => !Inside(i));
                    int inside = Diff(img, baseImg, 0, Inside);
                    changedMax = Mathf.Max(changedMax, inside);
                    if (deform) worstDeformed = Mathf.Max(worstDeformed, outside); else worstStatic = Mathf.Max(worstStatic, outside);
                }
                _expr.ClearForce();
            }
            _ctrl.EffectEnabled = true; _ctrl.CompleteFade();
            Report.AppendLine($"- Outside the expression mask, all 39 frames (blink 4 + v005 35): undeformed {worstStatic} px differ (exact mask), deformed {worstDeformed} px differ (mask crops + 16 px head travel); most pixels changed inside: {changedMax}");
            Assert.AreEqual(0, worstStatic); Assert.AreEqual(0, worstDeformed); Assert.Greater(changedMax, 100);
            yield return null;
        }

        [UnityTest]
        public IEnumerator HeadAtMaxDisplacement_FaceAndExpressionMoveRigidly()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
#if UNITY_EDITOR
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdlePaths.PartMaskPng).GetPixels32();
            // static reference of the closed-eye chuckle frame
            _ctrl.EffectEnabled = false; _ctrl.CompleteFade(); _ctrl.Tick(0.1f);
            _expr.ForceFrame(_expr.Data.spirit, 17);
            var reference = Render();
            _expr.ClearForce();
            _ctrl.EffectEnabled = true; _ctrl.CompleteFade();
            var s = IdleSettings.Unit; s.breathAmplitude = 2f; s.head = 1.5f; s.wind = 0f;
            _ctrl.settings = s; _ctrl.PixelSnap = true; _ctrl.NotifyChanged();
            _expr.settings.headMotion = true; _expr.settings.headMotionAmplitude = 2f;
            _expr.settings.shoulderMotion = true; _expr.settings.shoulderMotionAmplitude = 2f;
            _expr.SeekSpirit(17); // paused inside the head-sink window
            for (int i = 0; i < 40; i++) _ctrl.Tick(1f / 30f);
            var img = Render();
            float headY = _ctrl.Simulation.BaseOffset(8).y;
            // face core: head pixels with no blending, >= 24 px from other parts; includes eyes, brow and mouth
            var core = new List<int>();
            for (int y = 24; y < N - 24; y++)
            for (int x = 24; x < N - 24; x++)
            {
                int i = y * N + x;
                if (HiFiIdleRig.KindOf(mask[i].r) != PartKind.Head || mask[i].g != mask[i].r || mask[i].b != mask[i].r || reference[i].a < 250) continue;
                bool inner = true;
                for (int ky = -24; ky <= 24 && inner; ky += 6)
                for (int kx = -24; kx <= 24 && inner; kx += 6) { var m2 = mask[i + ky * N + kx]; inner = m2.r == mask[i].r && m2.g == m2.r && m2.b == m2.r; }
                if (inner) core.Add(i);
            }
            float best = 0f; Vector2Int shift = default;
            for (int dy = -30; dy <= 30; dy++)
            for (int dx = -6; dx <= 6; dx++)
            {
                int ok = 0;
                foreach (int i in core)
                {
                    int j = i + dy * N + dx;
                    if (j < 0 || j >= img.Length) continue;
                    var a = img[j]; var b = reference[i];
                    if (Mathf.Abs(a.r - b.r) <= 2 && Mathf.Abs(a.g - b.g) <= 2 && Mathf.Abs(a.b - b.b) <= 2) ok++;
                }
                float m = ok / (float)core.Count;
                if (m > best) { best = m; shift = new Vector2Int(dx, dy); }
            }
            Report.AppendLine($"- Head at large displacement (breath 2x, head 1.5x, head/shoulder motion 2x, snap on, v005 frame 18 closed-eye chuckle): head offset {headY:0.00} px, best integer shift {shift}, {core.Count} face-core px match {100f * best:0.00}%");
            Assert.GreaterOrEqual(best, 0.995f);
            Assert.Greater(core.Count, 3000);
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator ShaderGraphAndHlsl_MatchWithExpressions()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
#if UNITY_EDITOR
            _ctrl.Tick(1.3f);
            var sgMat = _view.animated.sharedMaterial;
            var hlsl = AssetDatabase.LoadAssetAtPath<Material>(HiFiIdlePaths.HlslMaterial);
            int worst = 0;
            foreach (var (set, f) in new[] { (_expr.Data.blink, _expr.Data.blink.FrameIndex("closed")), (_expr.Data.spirit, 10), (_expr.Data.spirit, 20), (_expr.Data.spirit, 28) })
            {
                _expr.ForceFrame(set, f);
                var a = Render();
                _view.animated.sharedMaterial = hlsl;
                var b = Render();
                _view.animated.sharedMaterial = sgMat;
                worst = Mathf.Max(worst, Diff(a, b, 2));
            }
            _expr.ClearForce();
            Report.AppendLine($"- Shader Graph vs HLSL with expression frames (blink closed, v005 11/21/29): worst {worst} px differ (tolerance 2/255)");
            Assert.AreEqual(0, worst);
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator GroundContacts_Stable_WithHeadShoulderMotion()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            var orig = RenderOriginal();
            var src = _view.original.sprite.texture.GetPixels32();
#if UNITY_EDITOR
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(HiFiIdlePaths.PartMaskPng).GetPixels32();
#else
            Color32[] mask = null;
#endif
            var s = _ctrl.settings;
            s.breathAmplitude = 3f; s.wind = 1f; s.gust = 1f;
            s.chest = s.shoulders = s.head = s.belt = s.sleeves = s.hair = s.tails = s.tassels = s.talismans = s.bodySway = s.skirt = s.apron = s.legs = 3f;
            _ctrl.settings = s; _ctrl.NotifyChanged();
            _expr.settings.headMotion = _expr.settings.shoulderMotion = true;
            _expr.settings.headMotionAmplitude = _expr.settings.shoulderMotionAmplitude = 2f;
            _expr.PlaySpirit();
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
            Report.AppendLine($"- Ground contacts during v005 with head/shoulder motion 2x and all body sliders 3x: {worst} / {count} px changed");
            Assert.AreEqual(0, worst);
            yield return null;
        }

        Color32[] RenderOriginal()
        {
            var m = _view.Mode; _view.Mode = CompareMode.Original;
            var px = Render(); _view.Mode = m; return px;
        }

        [UnityTest]
        public IEnumerator Timing_At30And60Fps()
        {
            foreach (int fps in new[] { 30, 60 })
            {
                float dt = 1f / fps;
                _expr.StopSpirit();
                _expr.PlaySpirit();
                int ticks = 0;
                while (_expr.Spirit.Current != SpiritPlayer.State.Idle && ticks < 2000) { _ctrl.Tick(dt); ticks++; }
                float spiritMs = ticks * dt * 1000f;
                var line = new StringBuilder($"- {fps} fps: v005 finished after {ticks} frames = {spiritMs:0} ms; blink ");
                foreach (BlinkSpeed sp in new[] { BlinkSpeed.A, BlinkSpeed.B, BlinkSpeed.C })
                {
                    _expr.settings.blinkSpeed = sp;
                    _expr.BlinkNow();
                    int bt = 0;
                    while (_expr.Blink.Current == BlinkScheduler.State.Blinking && bt < 1000) { _ctrl.Tick(dt); bt++; }
                    line.Append($"{sp} {bt} frames ({bt * dt * 1000f:0} ms) ");
                    Assert.That(bt * dt * 1000f, Is.InRange(_expr.Data.blinkSpec.Durations(sp).Sum0() - 0.01f, _expr.Data.blinkSpec.Durations(sp).Sum0() + dt * 1000f + 0.01f));
                }
                Report.AppendLine(line.ToString());
                Assert.That(spiritMs, Is.InRange(6700f - 0.01f, 6700f + dt * 1000f + 0.01f));
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator Panel_ExpressionControls()
        {
            yield return null;
            Assert.IsTrue(_panel.IsBuilt);
            foreach (var b in new[] { "Blink now", "A 220 ms", "B 350 ms", "C 480 ms", "Play v005", "Stop", "Pause/Resume", "< Prev frame", "Next frame >", "Save presets", "Load presets", "Reset all", "Original idle (V2)" })
                Assert.IsTrue(_panel.Buttons.ContainsKey(b), "missing button " + b);
            foreach (var s in new[] { "Min interval s", "Max interval s", "Double blink", "Playback speed", "Frame", "Head amplitude", "Shoulder amplitude" })
                Assert.IsTrue(_panel.Sliders.ContainsKey(s), "missing slider " + s);
            foreach (var t in new[] { "Enable natural blink", "Show expressions", "Head motion", "Shoulder motion" })
                Assert.IsTrue(_panel.Toggles.ContainsKey(t), "missing toggle " + t);
            _panel.Buttons["C 480 ms"].onClick.Invoke(); Assert.AreEqual(BlinkSpeed.C, _expr.settings.blinkSpeed);
            _panel.Buttons["Play v005"].onClick.Invoke(); Assert.AreEqual(SpiritPlayer.State.Playing, _expr.Spirit.Current);
            _panel.Buttons["Play v005"].onClick.Invoke(); Assert.AreEqual(1, _expr.Spirit.Plays, "no stacked plays");
            _panel.Buttons["Pause/Resume"].onClick.Invoke(); Assert.AreEqual(SpiritPlayer.State.Paused, _expr.Spirit.Current);
            _panel.Buttons["Next frame >"].onClick.Invoke(); Assert.AreEqual(1, _expr.Spirit.CurrentFrame);
            _panel.Sliders["Frame"].value = 20; Assert.AreEqual(19, _expr.Spirit.CurrentFrame);
            _panel.Buttons["Stop"].onClick.Invoke(); Assert.AreEqual(SpiritPlayer.State.Idle, _expr.Spirit.Current);
            _panel.Toggles["Enable natural blink"].isOn = false; Assert.IsFalse(_expr.settings.naturalBlink);
            Assert.AreEqual(BlinkScheduler.State.Off, _expr.Blink.Current);
            _panel.Buttons["Reset all"].onClick.Invoke();
            Assert.AreEqual(SpiritPlayer.State.Idle, _expr.Spirit.Current, "Reset never plays v005");
            Assert.IsTrue(_expr.settings.naturalBlink); Assert.AreEqual(BlinkSpeed.B, _expr.settings.blinkSpeed);
            Assert.AreEqual(BlinkScheduler.State.Waiting, _expr.Blink.Current);
            Assert.IsFalse(string.IsNullOrEmpty(_expr.StatusText()));
        }
    }

    static class IntArrayExt
    {
        public static float Sum0(this int[] a) { float s = 0; foreach (var v in a) s += v; return s; }
    }
}
