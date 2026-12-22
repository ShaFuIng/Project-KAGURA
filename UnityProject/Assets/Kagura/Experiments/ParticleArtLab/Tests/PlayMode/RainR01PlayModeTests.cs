using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Media;
using UnityEditor.SceneManagement;
#endif
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// T06 rain round 1, zone D (ParticleArtLab_D_Rain_R01.unity). Native 1632x918 renders (1 art px = 1 screen px), character
    /// at X 800 (feet 747), same idle start (scene reloaded per test), umbrella closed (no umbrella in the zone D scene),
    /// no skills, no post-processing, Global Light 2D 1.0 white, fixed seeds, 20 s equal prewarm for rain and leaves, 30 fps
    /// manual steps. Breeze = wind -65 px/s, gust 0.35, period 5 s. Only Rain Intensity changes between A / B / C / D.
    /// Output: KAGURA_RAIN_EVIDENCE (default Evidence/ClaudeCode/T06/ParticleArtLab/zone_D_rain_r01): preview/ (review
    /// videos and comparison images), diag/ (layer / occlusion / splash diagnostics), rain_r01_playmode_report.md, rain_r01_metrics.json.
    /// </summary>
    public class RainR01PlayModeTests
    {
        const int RW = ParticleArtLabPaths.ArtW, RH = ParticleArtLabPaths.ArtH, Tol = 6;
        const float Dt = 1f / 30f, Prewarm = 20f;
        static readonly float[] Levels = { RainLabSettings.None, RainLabSettings.Light, RainLabSettings.Medium, RainLabSettings.Heavy };
        static readonly string[] LevelFile = { "A_none", "B_light", "C_medium", "D_heavy" };
        static readonly (float speed, float gust) Breeze = (-65f, 0.35f), Gust = (-110f, 0.9f);

        RainField _rain;
        LeafField _leaves;
        LabStage _st;
        ZoneDiagnostics _dg;
        Camera _cam;
        RenderTexture _rt;
        Texture2D _read;
        static readonly StringBuilder Report = new StringBuilder();
        static readonly Dictionary<string, object> Metrics = new Dictionary<string, object>();

        static string EvidenceDir
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_RAIN_EVIDENCE");
                var dir = !string.IsNullOrEmpty(env) ? env
                    : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "ClaudeCode", "T06", "ParticleArtLab", "zone_D_rain_r01"));
                Directory.CreateDirectory(dir);
                return dir;
            }
        }
        static string Sub(string name) { var d = Path.Combine(EvidenceDir, name); Directory.CreateDirectory(d); return d; }

        static bool HasGpu => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        // ------------------------------------------------------------------ setup / teardown
        IEnumerator Load()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ParticleArtLabPaths.RainR01ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _rain = Object.FindFirstObjectByType<RainField>();
            _leaves = Object.FindFirstObjectByType<LeafField>();
            _st = Object.FindFirstObjectByType<LabStage>();
            _dg = Object.FindFirstObjectByType<ZoneDiagnostics>();
            Assert.IsNotNull(_rain); Assert.IsNotNull(_leaves); Assert.IsNotNull(_st); Assert.IsNotNull(_dg);
            _cam = _st.cam;
            _st.keys = false; _st.SetX(800f);
            foreach (var p in Object.FindObjectsByType<LeafLabPanel>(FindObjectsSortMode.None)) { p.showPanel = false; p.enabled = false; }
            foreach (var p in Object.FindObjectsByType<RainLabPanel>(FindObjectsSortMode.None)) { p.showPanel = false; p.keys = false; p.enabled = false; }
            _dg.showPanel = false; _dg.SetAll(false);
            _rain.autoStep = false; _leaves.autoStep = false;
            _rain.prewarmSeconds = Prewarm; _leaves.prewarmSeconds = Prewarm;
            // ENV-02 approved look and motion (v003 sprites, v006 defaults) must be what the scene carries
            Assert.AreEqual(ParticleArtLabPaths.LeafV003SheetAsset, AssetPathOf(_leaves.shapes[0]), "leaves must use the v003 sheet");
            var s = _leaves.settings;
            CollectionAssert.AreEqual(new[] { 24f, 32f, 48f }, s.layerPx);
            CollectionAssert.AreEqual(new[] { 20f, 70f, 10f }, s.layerShare);
            Assert.AreEqual(1.3f, s.rate, 1e-4f);
            Assert.IsFalse(s.enableGinkgo); Assert.IsFalse(s.enableThreeLobed);
            Assert.AreEqual(40f, s.driftKnee, 1e-4f); Assert.AreEqual(75f, s.maxDrift, 1e-4f); Assert.AreEqual(30f, s.gustPush, 1e-4f);
            Assert.AreEqual(0.5f, s.gustPushFrom, 1e-4f); Assert.AreEqual(0.25f, s.gustAccel, 1e-4f); Assert.AreEqual(0.8f, s.gustRelease, 1e-4f);
            Assert.AreEqual(34f, s.idleDrift, 1e-4f); Assert.IsFalse(s.faceFade);
            Assert.AreEqual(127, _leaves.emitPoints.Length);
            Time.captureFramerate = 30;
            _rt = new RenderTexture(RW, RH, 24, RenderTextureFormat.ARGB32);
            _read = new Texture2D(RW, RH, TextureFormat.RGBA32, false);
            SetWind(Breeze);
        }

        static string AssetPathOf(Object o)
        {
#if UNITY_EDITOR
            return AssetDatabase.GetAssetPath(o);
#else
            return "";
#endif
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureFramerate = 0;
            if (_rt != null) { _rt.Release(); Object.Destroy(_rt); }
            if (_read != null) Object.Destroy(_read);
            File.WriteAllText(Path.Combine(EvidenceDir, "rain_r01_playmode_report.md"), "# T06 rain R01 · zone D · PlayMode measurements\n\n" + Report);
            File.WriteAllText(Path.Combine(EvidenceDir, "rain_r01_metrics.json"), ToJson(Metrics));
            yield return null;
        }

        void SetWind((float speed, float gust) w) { var x = _leaves.settings.wind; x.speed = w.speed; x.gust = w.gust; x.gustPeriod = 5f; }

        void ResetBoth(float intensity, bool leavesVisible = false)
        {
            _rain.settings.intensity = intensity;
            _leaves.ResetField();
            _rain.ResetField();
            _leaves.SetRenderersEnabled(leavesVisible);
            _rain.SetRenderersEnabled(true);
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-3f, "rain and leaves must share the wind clock");
        }

        void StepAll(RainField[] rains = null)
        {
            _leaves.Step(Dt);
            if (rains == null) _rain.Step(Dt); else foreach (var r in rains) r.Step(Dt);
        }

        static void Line(string s) { Report.AppendLine(s); Debug.Log("[KAGURA][RainR01] " + s); }
        static string F(float v, string fmt = "0.###") => v.ToString(fmt, CultureInfo.InvariantCulture);

        static string Env() => $"Unity {Application.unityVersion} · {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}) · {SystemInfo.processorType} · batch {Application.isBatchMode} · Editor PlayMode test runner";

        // ------------------------------------------------------------------ rendering helpers
        Color32[] Render()
        {
            var prev = _cam.rect;
            _cam.targetTexture = _rt; _cam.rect = new Rect(0, 0, 1, 1);
            _cam.Render();
            RenderTexture.active = _rt;
            _read.ReadPixels(new Rect(0, 0, RW, RH), 0, 0); _read.Apply(false);
            RenderTexture.active = null; _cam.targetTexture = null; _cam.rect = prev;
            return _read.GetPixels32();
        }

        static int Idx(int x, int yTop) => (RH - 1 - yTop) * RW + x;
        static bool Diff(Color32 a, Color32 b) => Mathf.Abs(a.r - b.r) > Tol || Mathf.Abs(a.g - b.g) > Tol || Mathf.Abs(a.b - b.b) > Tol;

        static int CountDiff(Color32[] a, Color32[] b, RectInt r)
        {
            int n = 0;
            for (int y = r.yMin; y < r.yMax; y++) for (int x = r.xMin; x < r.xMax; x++) if (Diff(a[Idx(x, y)], b[Idx(x, y)])) n++;
            return n;
        }

        static void SavePng(string path, Color32[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px); t.Apply(false);
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.Destroy(t);
        }

        /// <summary>Crop (top-left rect) with nearest zoom; returns bottom-up rows.</summary>
        static Color32[] Crop(Color32[] src, RectInt r, int zoom, out int w, out int h)
        {
            w = r.width * zoom; h = r.height * zoom;
            var o = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                int sy = RH - 1 - Mathf.Clamp(r.y + (h - 1 - y) / zoom, 0, RH - 1);
                for (int x = 0; x < w; x++) o[y * w + x] = src[sy * RW + Mathf.Clamp(r.x + x / zoom, 0, RW - 1)];
            }
            return o;
        }

        /// <summary>Grid of equally sized tiles (row-major, first tile top-left), gap px of dark grey.</summary>
        static Color32[] Grid(List<Color32[]> tiles, int tw, int th, int cols, int gap, out int W, out int H)
        {
            int rows = (tiles.Count + cols - 1) / cols;
            W = cols * tw + (cols - 1) * gap; H = rows * th + (rows - 1) * gap;
            var o = Enumerable.Repeat(new Color32(36, 36, 40, 255), W * H).ToArray();
            for (int i = 0; i < tiles.Count; i++)
            {
                int cx = (i % cols) * (tw + gap), cyTop = (i / cols) * (th + gap);
                for (int y = 0; y < th; y++) for (int x = 0; x < tw; x++)
                    o[(H - 1 - (cyTop + (th - 1 - y))) * W + cx + x] = tiles[i][y * tw + x];
            }
            return o;
        }

        static Color32[] Half(Color32[] src)
        {
            int w = RW / 2, h = RH / 2;
            var o = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = (2 * y) * RW + 2 * x;
                var a = src[i]; var b = src[i + 1]; var c = src[i + RW]; var d = src[i + RW + 1];
                o[y * w + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) / 4), (byte)((a.g + b.g + c.g + d.g + 2) / 4), (byte)((a.b + b.b + c.b + d.b + 2) / 4), 255);
            }
            return o;
        }

        /// <summary>Optional label overlay (evidence labels/*.png made outside Unity); alpha-blended at (x, yTop).</summary>
        static readonly Dictionary<string, Texture2D> Labels = new Dictionary<string, Texture2D>();
        static void Overlay(Color32[] dst, int W, int H, string label, int x0, int yTop)
        {
            if (!Labels.TryGetValue(label, out var t))
            {
                var p = Path.Combine(EvidenceDir, "labels", label + ".png");
                t = null;
                if (File.Exists(p)) { t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.LoadImage(File.ReadAllBytes(p)); }
                Labels[label] = t;
            }
            if (t == null) return;
            var px = t.GetPixels32();
            for (int y = 0; y < t.height; y++) for (int x = 0; x < t.width; x++)
            {
                int dx = x0 + x, dyTop = yTop + (t.height - 1 - y);
                if (dx < 0 || dx >= W || dyTop < 0 || dyTop >= H) continue;
                var s = px[y * t.width + x]; int i = (H - 1 - dyTop) * W + dx; var d = dst[i]; float a = s.a / 255f;
                dst[i] = new Color32((byte)(d.r + (s.r - d.r) * a), (byte)(d.g + (s.g - d.g) * a), (byte)(d.b + (s.b - d.b) * a), 255);
            }
        }

#if UNITY_EDITOR
        sealed class Clip : IDisposable
        {
            readonly MediaEncoder _enc; readonly Texture2D _tex;
            public int Frames;
            public Clip(string path, int w, int h)
            {
                var attr = new VideoTrackAttributes { frameRate = new MediaRational(30), width = (uint)w, height = (uint)h, includeAlpha = false, bitRateMode = VideoBitrateMode.High };
                _enc = new MediaEncoder(path, attr);
                _tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            }
            public void Add(Color32[] px) { _tex.SetPixels32(px); _tex.Apply(false); _enc.AddFrame(_tex); Frames++; }
            public void Dispose() { _enc.Dispose(); Object.Destroy(_tex); }
        }
#endif

        static string ToJson(Dictionary<string, object> d) =>
            "{\n" + string.Join(",\n", d.Select(kv => $"  \"{kv.Key}\": {Val(kv.Value)}")) + "\n}\n";
        static string Val(object v) => v switch
        {
            string s => "\"" + s.Replace("\"", "'") + "\"",
            float f => f.ToString("0.####", CultureInfo.InvariantCulture),
            double d => d.ToString("0.####", CultureInfo.InvariantCulture),
            bool b => b ? "true" : "false",
            _ => Convert.ToString(v, CultureInfo.InvariantCulture),
        };

        static float Pct(List<float> v, float q) { if (v.Count == 0) return 0f; var s = v.OrderBy(x => x).ToList(); return s[Mathf.Clamp(Mathf.CeilToInt(q * s.Count) - 1, 0, s.Count - 1)]; }

        // Review crops (art px, top-left): bark of the centre cedar, eyes / face at X 800, shrine eave, stone road by the lantern
        static readonly (string id, RectInt r)[] Crops =
        {
            ("bark", new RectInt(690, 290, 160, 120)),
            ("eyes", new RectInt(740, 465, 140, 100)),
            ("eave", new RectInt(1000, 320, 180, 120)),
            ("stone", new RectInt(920, 700, 200, 90)),
        };
        static readonly RectInt EyeRect = new RectInt(796, 507, 28, 15);
        static readonly RectInt FaceRect = new RectInt(750, 486, 100, 46);

        // ------------------------------------------------------------------ R0 baseline, streak direction, determinism
        [UnityTest, Order(0)]
        public IEnumerator R0_Baseline_Direction_Determinism()
        {
            yield return Load();
            Line("## R0 · no-rain baseline, streak direction, replay and subset");
            Line("- Environment: " + Env());
            Metrics["env"] = Env();
            // A: nothing at all after reset + prewarm; render equals the scene with the rain renderers off
            ResetBoth(RainLabSettings.None);
            for (int i = 0; i < 30; i++) StepAll();
            yield return null;
            Assert.AreEqual(0, _rain.AliveDrops); Assert.AreEqual(0, _rain.AliveSplashes); Assert.AreEqual(0, _rain.ParticleCount);
            var withField = Render(); _rain.SetRenderersEnabled(false); var without = Render(); _rain.SetRenderersEnabled(true);
            int diffA = CountDiff(withField, without, new RectInt(0, 0, RW, RH));
            Assert.AreEqual(0, diffA, "A must match the zone D scene without rain");
            Line($"- A (0.00) after reset + 20 s prewarm + 1 s: drops 0, splashes 0, particles 0, render vs rain renderers off: {diffA} px differ.");
            Metrics["A_diff_px"] = diffA;

            // direction: strong steady left wind, near layer only; changed pixels of each streak must lean so the head (lower end) is downwind
            SetWind((-200f, 0f));
            ResetBoth(1f);
            _rain.settings.layerVisible = new[] { false, false, false, true }; _rain.settings.splashVisible = false; _rain.ApplyVisibility();
            for (int i = 0; i < 20; i++) StepAll();
            yield return null;
            var on = Render(); _rain.SetRenderersEnabled(false); var off = Render(); _rain.SetRenderersEnabled(true);
            float expected = Mathf.Clamp(-200f / _rain.settings.windSlant, -_rain.settings.maxSlant, _rain.settings.maxSlant);
            var slopes = StreakSlopes(on, off);
            float mean = slopes.Count > 0 ? slopes.Average() : float.NaN;
            Line($"- Direction: wind -200 px/s steady, expected dx/dy {F(expected)}; measured on {slopes.Count} near streaks: mean {F(mean)} (RotationSign {RainField.RotationSign}).");
            Metrics["direction_expected"] = expected; Metrics["direction_measured"] = mean; Metrics["direction_streaks"] = slopes.Count;
            _rain.settings.layerVisible = new[] { true, true, true, true }; _rain.settings.splashVisible = true; _rain.ApplyVisibility();
            Assert.Greater(slopes.Count, 5);
            Assert.AreEqual(expected, mean, 0.12f, "streak lean must follow the wind (head downwind)");

            // replay + subset: B c C c D (same candidates; a kept drop has the same position / length in every level)
            SetWind(Breeze);
            var sets = new List<HashSet<string>>();
            var cands = new List<int[]>();
            foreach (var lv in new[] { RainLabSettings.Light, RainLabSettings.Medium, RainLabSettings.Heavy, RainLabSettings.Light })
            {
                ResetBoth(lv);
                for (int i = 0; i < 60; i++) StepAll();
                sets.Add(new HashSet<string>(_rain.Inspect().Select(d => $"{d.layer}:{d.x:0.000}:{d.y:0.000}:{d.len}")));
                cands.Add((int[])_rain.CandidatesByLayer.Clone());
            }
            bool replay = sets[0].SetEquals(sets[3]);
            bool subBC = sets[0].IsSubsetOf(sets[1]), subCD = sets[1].IsSubsetOf(sets[2]);
            bool sameCand = cands[0].SequenceEqual(cands[1]) && cands[1].SequenceEqual(cands[2]);
            Line($"- Replay B twice: identical {replay}. Drops alive after 22 s: B {sets[0].Count}, C {sets[1].Count}, D {sets[2].Count}; B within C {subBC}, C within D {subCD}; candidate counts equal {sameCand} ({string.Join("/", cands[0])}).");
            Assert.IsTrue(replay && subBC && subCD && sameCand);
        }

        /// <summary>dx/dy of each connected streak (8-connected changed pixels, at least 12 px, at least 10 rows tall).</summary>
        static List<float> StreakSlopes(Color32[] on, Color32[] off)
        {
            var mask = new bool[RW * RH];
            for (int i = 0; i < mask.Length; i++) mask[i] = Diff(on[i], off[i]);
            var seen = new bool[mask.Length];
            var res = new List<float>();
            var stack = new Stack<int>();
            for (int s = 0; s < mask.Length; s++)
            {
                if (!mask[s] || seen[s]) continue;
                var pts = new List<(int x, int y)>();
                stack.Push(s); seen[s] = true;
                while (stack.Count > 0)
                {
                    int i = stack.Pop(); int x = i % RW, yb = i / RW; pts.Add((x, RH - 1 - yb));
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = yb + dy; if (nx < 0 || ny < 0 || nx >= RW || ny >= RH) continue;
                        int j = ny * RW + nx; if (mask[j] && !seen[j]) { seen[j] = true; stack.Push(j); }
                    }
                }
                if (pts.Count < 12 || pts.Count > 200) continue;
                int y0 = pts.Min(p => p.y), y1 = pts.Max(p => p.y);
                if (y1 - y0 < 10) continue;
                double my = pts.Average(p => p.y), mx = pts.Average(p => p.x), sxy = 0, syy = 0;
                foreach (var p in pts) { sxy += (p.x - mx) * (p.y - my); syy += (p.y - my) * (p.y - my); }
                if (syy > 0) res.Add((float)(sxy / syy));
            }
            return res;
        }

        // ------------------------------------------------------------------ R1 four levels, synchronised
        [UnityTest, Order(1)]
        public IEnumerator R1_FourLevels_Sync12s()
        {
            yield return Load();
            Line("\n## R1 · A / B / C / D synchronised, 12 s, breeze, leaves off");
            var rains = new RainField[4];
            rains[0] = _rain;
            for (int k = 1; k < 4; k++)
            {
                var go = Object.Instantiate(_rain.gameObject);
                go.name = _rain.gameObject.name + "_" + LevelFile[k];
                foreach (var p in go.GetComponents<RainLabPanel>()) Object.Destroy(p);
                rains[k] = go.GetComponent<RainField>();
                rains[k].autoStep = false;
            }
            yield return null; yield return null; // let the clones run Awake / Start before the common reset
            _leaves.ResetField(); _leaves.SetRenderersEnabled(false);
            for (int k = 0; k < 4; k++) { rains[k].settings.intensity = Levels[k]; rains[k].prewarmSeconds = Prewarm; rains[k].ResetField(); }
            foreach (var r in rains) Assert.AreEqual(_leaves.SimTime, r.SimTime, 1e-3f);
            string pv = Sub("preview");
#if UNITY_EDITOR
            var clips = new Clip[4];
            for (int k = 0; k < 4; k++) clips[k] = new Clip(Path.Combine(pv, LevelFile[k] + ".mp4"), RW, RH);
            var grid = new Clip(Path.Combine(pv, "R01_D_four_levels_sync.mp4"), RW, RH);
#endif
            var frameMs = new List<float>();
            var still = new Color32[4][];
            int frames = 360, stillAt = 180;
            var sw = new Stopwatch();
            for (int i = 0; i < frames; i++)
            {
                StepAll(rains);
                yield return null;
                sw.Restart();
                var halves = new List<Color32[]>();
                for (int k = 0; k < 4; k++)
                {
                    for (int j = 0; j < 4; j++) rains[j].SetRenderersEnabled(j == k);
                    var px = Render();
#if UNITY_EDITOR
                    clips[k].Add(px);
#endif
                    halves.Add(Half(px));
                    if (i == stillAt) still[k] = px;
                }
                var g = Grid(halves, RW / 2, RH / 2, 2, 0, out int gw, out int gh);
                for (int k = 0; k < 4; k++) Overlay(g, gw, gh, "grid_" + LevelFile[k], (k % 2) * (RW / 2) + 8, (k / 2) * (RH / 2) + 8);
#if UNITY_EDITOR
                grid.Add(g);
#endif
                if (i == stillAt) SavePng(Path.Combine(pv, "R01_D_four_levels_t06s.png"), g, gw, gh);
                sw.Stop(); frameMs.Add((float)sw.Elapsed.TotalMilliseconds);
            }
#if UNITY_EDITOR
            foreach (var c in clips) c.Dispose();
            grid.Dispose();
#endif
            foreach (var r in rains) r.SetRenderersEnabled(true);
            for (int k = 0; k < 4; k++) SavePng(Path.Combine(pv, LevelFile[k] + "_t06s.png"), still[k], RW, RH);
            // 1:1 crops (rows A..D, columns bark / eyes / eave / stone) and a x3 version
            foreach (int zoom in new[] { 1, 3 })
            {
                var tiles = new List<Color32[]>();
                int tw = 0, th = 0;
                for (int k = 0; k < 4; k++)
                    foreach (var c in Crops)
                    {
                        var cr = Crop(still[k], new RectInt(c.r.x, c.r.y, 200, 120), zoom, out tw, out th); // common tile 200x120 from each crop origin
                        tiles.Add(cr);
                    }
                var m = Grid(tiles, tw, th, 4, 6 * zoom, out int mw, out int mh);
                SavePng(Path.Combine(pv, zoom == 1 ? "R01_crops_bark_eyes_eave_stone_rows_ABCD_1to1.png" : "R01_crops_bark_eyes_eave_stone_rows_ABCD_x3.png"), m, mw, mh);
            }
            Line($"- Wrote preview/R01_D_four_levels_sync.mp4 (1632x918, quadrants 816x459: top-left A, top-right B, bottom-left C, bottom-right D), A_none / B_light / C_medium / D_heavy .mp4 (1632x918, 12 s, no UI / text), stills at t = 6 s, crops (bark 690,290 · eyes 740,465 · eave 1000,320 · stone 920,700; 200x120 art px each).");
            Line($"- Recording loop (4 renders + 5 encoder frames): {F(frameMs.Average(), "0.0")} ms mean, p95 {F(Pct(frameMs, 0.95f), "0.0")} ms per frame (recording cost, not the game's frame time).");
            for (int k = 0; k < 4; k++) Line($"- {LevelFile[k]}: emitted far/midBack/walk/near {string.Join("/", rains[k].EmittedByLayer)}, splashes {rains[k].SplashTotal}, alive at end {rains[k].AliveDrops}.");
            Metrics["record_frame_ms_mean"] = frameMs.Average();
            for (int k = 1; k < 4; k++) Object.Destroy(rains[k].gameObject);
        }

        // ------------------------------------------------------------------ R2 per-level metrics (no recording)
        [UnityTest, Order(2)]
        public IEnumerator R2_LevelMetrics_Performance_Readability()
        {
            yield return Load();
            Line("\n## R2 · per level: effective rates, peaks, step time, render time, eye / face coverage (no recording)");
            Line("| level | intensity | emitted / s far · midBack · walk · near | alive peak far · midBack · walk · near | particles peak | splashes / s | splash alive peak | step ms p50 / p95 / max | render ms rain on / off (median) | eye frames touched | eye px mean / max % | face px mean % |");
            Line("|---|---|---|---|---|---|---|---|---|---|---|---|");
            for (int k = 0; k < 4; k++)
            {
                SetWind(Breeze);
                ResetBoth(Levels[k]);
                var e0 = (int[])_rain.EmittedByLayer.Clone(); int s0 = _rain.SplashTotal;
                var peak = new int[4]; int peakP = 0, peakS = 0;
                var ms = new List<float>();
                for (int i = 0; i < 360; i++)
                {
                    _leaves.Step(Dt); _rain.Step(Dt); ms.Add(_rain.LastStepMs);
                    for (int l = 0; l < 4; l++) peak[l] = Mathf.Max(peak[l], _rain.AliveInLayer(l));
                    peakP = Mathf.Max(peakP, _rain.ParticleCount); peakS = Mathf.Max(peakS, _rain.AliveSplashes);
                }
                var rate = Enumerable.Range(0, 4).Select(l => (_rain.EmittedByLayer[l] - e0[l]) / 12f / RainField.WidthFactor).ToArray(); // per 1632 px of width
                float splashRate = (_rain.SplashTotal - s0) / 12f;
                // render cost and eye / face coverage over 6 s (each frame rendered with and without the rain)
                var rOn = new List<float>(); var rOff = new List<float>();
                int eyeFrames = 0; var eyeFrac = new List<float>(); var faceFrac = new List<float>();
                var sw = new Stopwatch();
                for (int i = 0; i < 180; i++)
                {
                    StepAll(); yield return null;
                    sw.Restart(); var a = Render(); sw.Stop(); rOn.Add((float)sw.Elapsed.TotalMilliseconds);
                    _rain.SetRenderersEnabled(false);
                    sw.Restart(); var b = Render(); sw.Stop(); rOff.Add((float)sw.Elapsed.TotalMilliseconds);
                    _rain.SetRenderersEnabled(true);
                    int eye = CountDiff(a, b, EyeRect), face = CountDiff(a, b, FaceRect);
                    if (eye > 0) eyeFrames++;
                    eyeFrac.Add(100f * eye / (EyeRect.width * EyeRect.height)); faceFrac.Add(100f * face / (FaceRect.width * FaceRect.height));
                }
                string lv = LevelFile[k];
                Line($"| {lv} | {F(Levels[k], "0.00")} | {string.Join(" · ", rate.Select(r => F(r, "0")))} | {string.Join(" · ", peak)} | {peakP} | {F(splashRate, "0.0")} | {peakS} | {F(Pct(ms, 0.5f), "0.000")} / {F(Pct(ms, 0.95f), "0.000")} / {F(ms.Max(), "0.000")} | {F(Pct(rOn, 0.5f), "0.00")} / {F(Pct(rOff, 0.5f), "0.00")} | {eyeFrames}/180 | {F(eyeFrac.Average(), "0.0")} / {F(eyeFrac.Max(), "0.0")} | {F(faceFrac.Average(), "0.0")} |");
                for (int l = 0; l < 4; l++) { Metrics[$"{lv}_rate_{RainLabSettings.LayerNames[l]}"] = rate[l]; Metrics[$"{lv}_peak_{RainLabSettings.LayerNames[l]}"] = peak[l]; }
                Metrics[$"{lv}_particles_peak"] = peakP; Metrics[$"{lv}_splash_per_s"] = splashRate; Metrics[$"{lv}_splash_alive_peak"] = peakS;
                Metrics[$"{lv}_step_ms_p95"] = Pct(ms, 0.95f); Metrics[$"{lv}_step_ms_max"] = ms.Max();
                Metrics[$"{lv}_render_ms_on_median"] = Pct(rOn, 0.5f); Metrics[$"{lv}_render_ms_off_median"] = Pct(rOff, 0.5f);
                Metrics[$"{lv}_eye_frames"] = eyeFrames; Metrics[$"{lv}_eye_px_mean_pct"] = eyeFrac.Average(); Metrics[$"{lv}_eye_px_max_pct"] = eyeFrac.Max(); Metrics[$"{lv}_face_px_mean_pct"] = faceFrac.Average();
                if (k == 0) { Assert.AreEqual(0, peakP); Assert.AreEqual(0, eyeFrames); }
                for (int l = 0; l < 4; l++) Assert.AreEqual(_rain.settings.EffectiveRate(l), rate[l], Mathf.Max(3f, 0.15f * _rain.settings.EffectiveRate(l)), $"{lv} layer {l} rate");
            }
            Line("- Rates are measured over 12 s after the 20 s prewarm, per 1632 px of width (drops also start 300 px outside each side so slanted rain covers the frame; real emission is x1.37) (expected = max rate x intensity: far 900, midBack 200, walk 360, near 26 /s at 1.0). Step = RainField.Step CPU time (simulation + SetParticles). Render = Camera.Render + ReadPixels of the 1632x918 frame in the Editor test runner (GPU sync included), measured without any recording.");
        }

        // ------------------------------------------------------------------ R3 heavy -> none, reset
        [UnityTest, Order(3)]
        public IEnumerator R3_HeavyToNone_And_Reset()
        {
            yield return Load();
            Line("\n## R3 · heavy -> none, Reset");
            ResetBoth(RainLabSettings.Heavy);
            for (int i = 0; i < 90; i++) StepAll();
            int before = _rain.AliveDrops;
            _rain.settings.intensity = 0f;
            var emitted = (int[])_rain.EmittedByLayer.Clone();
            int frames = 0;
            var curve = new List<int>();
            while ((_rain.AliveDrops > 0 || _rain.AliveSplashes > 0) && frames < 150) { StepAll(); frames++; curve.Add(_rain.AliveDrops); }
            bool noNew = emitted.SequenceEqual(_rain.EmittedByLayer);
            float clearS = frames * Dt;
            yield return null;
            var a = Render(); _rain.SetRenderersEnabled(false); var b = Render(); _rain.SetRenderersEnabled(true);
            int residual = CountDiff(a, b, new RectInt(0, 0, RW, RH));
            Line($"- D 3 s ({before} drops alive) -> intensity 0: no new drops {noNew}; last drop / splash gone after {F(clearS, "0.00")} s ({frames} frames; alive at 0.5 s {curve.ElementAtOrDefault(14)}, 1.0 s {curve.ElementAtOrDefault(29)}); residual rain pixels after that {residual}.");
            Metrics["heavy_to_none_clear_s"] = clearS; Metrics["heavy_to_none_residual_px"] = residual;
            Assert.IsTrue(noNew); Assert.LessOrEqual(clearS, 2.0f); Assert.AreEqual(0, residual);

            _rain.settings.intensity = RainLabSettings.Heavy;
            for (int i = 0; i < 60; i++) StepAll();
            int pre = _rain.AliveDrops;
            _rain.settings.intensity = 0f; _rain.ResetFieldNoPrewarm();
            yield return null;
            var c = Render(); _rain.SetRenderersEnabled(false); var d = Render(); _rain.SetRenderersEnabled(true);
            int residual2 = CountDiff(c, d, new RectInt(0, 0, RW, RH));
            Line($"- D running ({pre} drops) -> Reset with intensity 0: drops {_rain.AliveDrops}, splashes {_rain.AliveSplashes}, particles {_rain.ParticleCount}, residual pixels {residual2} (same frame).");
            Assert.AreEqual(0, _rain.AliveDrops); Assert.AreEqual(0, _rain.ParticleCount); Assert.AreEqual(0, residual2);
            Metrics["reset_residual_px"] = residual2;
        }

        // ------------------------------------------------------------------ R4 wind switch continuity
        [UnityTest, Order(4)]
        public IEnumerator R4_WindSwitch_Continuity()
        {
            yield return Load();
            Line("\n## R4 · wind switch continuity (medium rain)");
            var cases = new[] { ("breeze->gust", Breeze, Gust), ("gust->none", Gust, (0f, 0f)), ("breeze->headwind", Breeze, (65f, 0.35f)) };
            foreach (var (id, from, to) in cases)
            {
                SetWind(from);
                ResetBoth(RainLabSettings.Medium);
                var mean = new List<float>();
                for (int i = 0; i < 180; i++)
                {
                    if (i == 60) SetWind(to);
                    StepAll();
                    var dr = _rain.Inspect();
                    mean.Add(dr.Count > 0 ? dr.Average(x => x.slant) : 0f);
                }
                float maxJump = 0f; for (int i = 1; i < mean.Count; i++) maxJump = Mathf.Max(maxJump, Mathf.Abs(mean[i] - mean[i - 1]));
                float maxJumpAt = 0f; for (int i = 58; i < 64; i++) maxJumpAt = Mathf.Max(maxJumpAt, Mathf.Abs(mean[i] - mean[i - 1]));
                Line($"- {id}: mean dx/dy before {F(mean[59])}, 1 s after {F(mean[89])}, 4 s after {F(mean[179])}; largest frame-to-frame change of the mean slant {F(maxJump, "0.0000")} (around the switch {F(maxJumpAt, "0.0000")}); leaves read the new wind at once, the rain follows with a {F(_rain.settings.windResponse, "0.00")} s response.");
                Metrics[$"wind_{id}_max_frame_change"] = maxJump;
                Assert.Less(maxJump, 0.03f, id + ": the rain must not snap");
            }
#if UNITY_EDITOR
            // short review clip: medium rain, breeze for 4 s then gusty
            SetWind(Breeze); ResetBoth(RainLabSettings.Medium);
            using (var clip = new Clip(Path.Combine(Sub("diag"), "R4_C_medium_breeze_to_gust_at4s_8s.mp4"), RW, RH))
                for (int i = 0; i < 240; i++) { if (i == 120) SetWind(Gust); StepAll(); yield return null; clip.Add(Render()); }
            Line("- diag/R4_C_medium_breeze_to_gust_at4s_8s.mp4: medium rain, breeze, switched to gusty at 4 s.");
#endif
        }

        // ------------------------------------------------------------------ R5 shelter depth, layers
        [UnityTest, Order(5)]
        public IEnumerator R5_ShelterDepth_Layers()
        {
            yield return Load();
            Line("\n## R5 · shelter depth and layer diagnostics (medium rain, breeze, 12 s)");
            ResetBoth(RainLabSettings.Medium);
            int shelter = _dg.MaskIndex("shelter");
            int midInShelter = 0, midBelowRoof = 0, farVisibleOnOccluder = 0, walkOverShelter = 0, nearOverShelter = 0, farThroughOpening = 0, samples = 0;
            int roof0 = _rain.StoppedByRoof, kill0 = _rain.ShelterKills;
            for (int i = 0; i < 360; i++)
            {
                StepAll();
                foreach (var d in _rain.Inspect())
                {
                    samples++;
                    int ix = Mathf.FloorToInt(d.x), iy = Mathf.FloorToInt(d.y);
                    bool inSh = _dg.IsActive(shelter, ix, iy);
                    if (d.layer == RainLabSettings.MidBack) { if (inSh) midInShelter++; if (d.y >= RainZoneD.RoofTop(d.x)) midBelowRoof++; }
                    if (d.layer == RainLabSettings.Far && d.visible > 0f) { if (RainZoneD.FarHidden(d.x, d.y)) farVisibleOnOccluder++; else if (inSh) farThroughOpening++; }
                    if (d.layer == RainLabSettings.Walk && inSh) walkOverShelter++;
                    if (d.layer == RainLabSettings.Near && inSh) nearOverShelter++;
                }
            }
            Line($"- Shrine-depth rain: stopped on the roof {_rain.StoppedByRoof - roof0}, killed by mask_shelter {_rain.ShelterKills - kill0}; drop-frames inside mask_shelter {midInShelter}, below the roof line {midBelowRoof}.");
            Line($"- Far rain: visible drop-frames on the roof / pillars / beams / basin / platform / lanterns {farVisibleOnOccluder}; visible through the open sides of the shelter {farThroughOpening} (forest behind).");
            Line($"- Walkway rain over the shelter area (in front of the shrine, keeps falling) {walkOverShelter} drop-frames; near rain over it {nearOverShelter}.");
            Metrics["shelter_midback_inside"] = midInShelter; Metrics["shelter_far_on_occluder"] = farVisibleOnOccluder; Metrics["shelter_walk_over"] = walkOverShelter; Metrics["shelter_near_over"] = nearOverShelter;
            Assert.AreEqual(0, midInShelter); Assert.AreEqual(0, midBelowRoof); Assert.AreEqual(0, farVisibleOnOccluder);
            Assert.Greater(walkOverShelter, 0); Assert.Greater(nearOverShelter, 0);

            // layer-by-layer stills (C and D) and the occlusion diagnostic
            string dg = Sub("diag");
            foreach (var lvl in new[] { (RainLabSettings.Medium, "C_medium"), (RainLabSettings.Heavy, "D_heavy") })
            {
                ResetBoth(lvl.Item1);
                for (int i = 0; i < 60; i++) StepAll();
                yield return null;
                var tiles = new List<Color32[]>();
                var names = new[] { "all", "far", "midBack", "walk", "near", "splash", "none" };
                foreach (var n in names)
                {
                    var s = _rain.settings;
                    s.layerVisible = new[] { n == "all" || n == "far", n == "all" || n == "midBack", n == "all" || n == "walk", n == "all" || n == "near" };
                    s.splashVisible = n == "all" || n == "splash";
                    _rain.ApplyVisibility();
                    var px = Render();
                    SavePng(Path.Combine(dg, $"10_{lvl.Item2}_layer_{n}.png"), px, RW, RH);
                    if (n != "none") tiles.Add(Half(px));
                }
                _rain.settings.layerVisible = new[] { true, true, true, true }; _rain.settings.splashVisible = true; _rain.ApplyVisibility();
                var g = Grid(tiles, RW / 2, RH / 2, 3, 4, out int gw, out int gh);
                SavePng(Path.Combine(dg, $"10_{lvl.Item2}_layers_grid_all_far_midBack__walk_near_splash_half.png"), g, gw, gh);
            }
            // occlusion diagnostic: medium rain with mask_shelter tint, roof line, far occluders, landing band and foot line drawn on top
            ResetBoth(RainLabSettings.Medium);
            for (int i = 0; i < 60; i++) StepAll();
            yield return null;
            var o = Render();
            for (int y = 0; y < RH; y++) for (int x = 0; x < RW; x++)
            {
                int i = Idx(x, y);
                if (_dg.IsActive(shelter, x, y)) o[i] = Mix(o[i], new Color32(40, 140, 255, 255), 0.30f);
                if (RainZoneD.InRoof(x, y)) o[i] = Mix(o[i], new Color32(255, 60, 60, 255), 0.30f);
                bool edge = false;
                foreach (var r in RainZoneD.FarOccluders) if ((x == r.xMin || x == r.xMax - 1) && y >= r.yMin && y < r.yMax || (y == r.yMin || y == r.yMax - 1) && x >= r.xMin && x < r.xMax) edge = true;
                if (edge) o[i] = new Color32(255, 220, 0, 255);
                if (y == 716 || y == 775) o[i] = Mix(o[i], new Color32(0, 255, 255, 255), 0.8f);
                if (y == 747 && (x / 6) % 2 == 0) o[i] = new Color32(255, 255, 255, 255);
                if (Mathf.Abs(y - RainZoneD.RoofTop(x)) < 1f) o[i] = new Color32(255, 40, 40, 255);
            }
            SavePng(Path.Combine(dg, "11_occlusion_diagnostic_C_medium.png"), o, RW, RH);
            Line("- diag/10_*_layer_*.png: each layer alone (C and D, t = 2 s after the prewarm); diag/11_occlusion_diagnostic_C_medium.png: blue = mask_shelter (dry, shrine depth), red = roof (shrine-depth rain stops on its top line), yellow = far-rain occluders (hand-measured), cyan = walkway landing band 716 / 775, dashed white = foot line 747.");
        }

        static Color32 Mix(Color32 a, Color32 b, float t) => new Color32((byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), 255);

        // ------------------------------------------------------------------ R6 splash landing
        [UnityTest, Order(6)]
        public IEnumerator R6_SplashLanding()
        {
            yield return Load();
            Line("\n## R6 · walkway splashes (heavy rain, breeze, 12 s)");
            ResetBoth(RainLabSettings.Heavy);
            _rain.logSplashes = true; _rain.SplashLog.Clear();
            for (int i = 0; i < 360; i++) StepAll();
            var pts = _rain.SplashLog.ToList();
            var rows = pts.GroupBy(p => (int)p.y).ToDictionary(g => g.Key, g => g.Count());
            int minY = (int)pts.Min(p => p.y), maxY = (int)pts.Max(p => p.y);
            float maxRowShare = rows.Values.Max() / (float)pts.Count;
            int onFoot = rows.TryGetValue(747, out var f) ? f : 0;
            int shelter = _dg.MaskIndex("shelter");
            int inShelter = pts.Count(p => _dg.IsActive(shelter, (int)p.x, (int)p.y));
            int behind = pts.Count(p => p.y < 747);
            var bins = Enumerable.Range(0, 9).Select(b => pts.Count(p => p.x >= b * 200 && p.x < (b + 1) * 200)).ToArray();
            Line($"- {pts.Count} splashes ({F(pts.Count / 12f, "0.0")} / s): y {minY}..{maxY}, {rows.Count} distinct rows, busiest row {F(100f * maxRowShare, "0.0")}% of all, on the foot line 747 {onFoot} ({F(100f * onFoot / pts.Count, "0.0")}%); behind the character's foot line {behind}, on / in front {pts.Count - behind}; inside mask_shelter {inShelter}; per 200 px of x: {string.Join(" ", bins)}.");
            Metrics["splash_count_12s"] = pts.Count; Metrics["splash_y_min"] = minY; Metrics["splash_y_max"] = maxY; Metrics["splash_max_row_share"] = maxRowShare;
            Assert.GreaterOrEqual(minY, 716); Assert.LessOrEqual(maxY, 775); Assert.Less(maxRowShare, 0.06f); Assert.AreEqual(0, inShelter);
            yield return null;
            var img = Render();
            foreach (var p in pts) { int x = (int)p.x, y = (int)p.y; if (x >= 0 && x < RW) img[Idx(x, y)] = new Color32(255, 80, 200, 255); }
            SavePng(Path.Combine(Sub("diag"), "12_splash_points_D_heavy_12s.png"), img, RW, RH);
            var crop = Crop(img, new RectInt(0, 690, RW, 100), 1, out int cw, out int ch);
            SavePng(Path.Combine(Sub("diag"), "12_splash_points_D_heavy_12s_road_strip.png"), crop, cw, ch);
            _rain.logSplashes = false;
        }

        // ------------------------------------------------------------------ R7 medium rain with leaves
        [UnityTest, Order(7)]
        public IEnumerator R7_MediumWithLeaves_BreezeGust()
        {
            yield return Load();
            Line("\n## R7 · medium rain with the ENV-02 leaves (v003 sprites, v006 motion), breeze / gusty x leaves off / on, 20 s");
            string pv = Sub("preview");
            foreach (var (wid, w) in new[] { ("breeze", Breeze), ("gust", Gust) })
                foreach (bool leavesOn in new[] { false, true })
                {
                    SetWind(w);
                    ResetBoth(RainLabSettings.Medium, leavesOn);
                    string name = $"R01_C_medium_{wid}_leaves_{(leavesOn ? "on" : "off")}_20s";
#if UNITY_EDITOR
                    using (var clip = new Clip(Path.Combine(pv, name + ".mp4"), RW, RH))
                        for (int i = 0; i < 600; i++)
                        {
                            StepAll(); yield return null;
                            var px = Render(); clip.Add(px);
                            if (i == 300) SavePng(Path.Combine(pv, name.Replace("_20s", "_t10s") + ".png"), px, RW, RH);
                        }
#endif
                    Line($"- preview/{name}.mp4: leaves emitted {_leaves.EmittedTotal} (incl. prewarm), rain drops emitted {_rain.EmittedByLayer.Sum()}, clocks rain {F(_rain.SimTime, "0.00")} s = leaves {F(_leaves.SimTime, "0.00")} s.");
                    Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-3f);
                }

            // the rain never changes the leaves: same leaf trajectories with no rain, medium and heavy rain (fixed wind, 10 s)
            foreach (var (wid, w) in new[] { ("breeze", Breeze), ("gust", Gust) })
            {
                var runs = new List<List<string>>();
                foreach (var lv in new[] { RainLabSettings.None, RainLabSettings.Medium, RainLabSettings.Heavy })
                {
                    SetWind(w);
                    ResetBoth(lv, true);
                    var trace = new List<string>();
                    for (int i = 0; i < 300; i++)
                    {
                        StepAll();
                        if (i % 10 == 0) trace.Add(string.Join(";", _leaves.Inspect().OrderBy(p => p.id).Select(p => $"{p.id}:{p.art.x:0.0000}:{p.art.y:0.0000}")));
                    }
                    runs.Add(trace);
                }
                bool same = runs[1].SequenceEqual(runs[0]) && runs[2].SequenceEqual(runs[0]);
                Line($"- Leaf trajectories, {wid}, rain none / medium / heavy (30 samples over 10 s, every leaf id + position): identical {same}.");
                Metrics[$"leaves_independent_{wid}"] = same;
                Assert.IsTrue(same);
            }
        }
    }
}
