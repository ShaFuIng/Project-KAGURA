using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Kagura.Experiments.ToriiPass;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.Media;
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// ENV-01 sakura in zone E (Play Mode, 1920x1080 off-screen renders of the lab scene camera).
    /// Simulation is stepped manually at 1/30 s with a fixed seed, so captures are repeatable.
    /// Evidence: KAGURA_PAL_EVIDENCE (default ../Evidence/ClaudeCode/T05/ParticleArtLab). MP4 only when a GPU is present.
    /// </summary>
    public class ParticleArtLabPlayModeTests
    {
        const int RW = 1920, RH = 1080, Tol = 6;
        const float Dt = 1f / 30f;
        SakuraPetalField _f;
        ParticleArtLabPanel _panel;
        ToriiPassController _tp;
        Camera _cam;
        RenderTexture _rt;
        Texture2D _read;
        static readonly StringBuilder Report = new StringBuilder();
        static readonly Dictionary<string, object> Metrics = new Dictionary<string, object>();

        static string EvidenceDir
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_PAL_EVIDENCE");
                var dir = !string.IsNullOrEmpty(env) ? env
                    : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "ClaudeCode", "T05", "ParticleArtLab"));
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        static bool HasGpu => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        IEnumerator Load()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ParticleArtLabPaths.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _f = UnityEngine.Object.FindFirstObjectByType<SakuraPetalField>();
            _panel = UnityEngine.Object.FindFirstObjectByType<ParticleArtLabPanel>();
            _tp = UnityEngine.Object.FindFirstObjectByType<ToriiPassController>();
            Assert.IsNotNull(_f, "SakuraPetalField missing");
            Assert.IsNotNull(_tp, "ToriiPassController missing (zone E scene)");
            _cam = _tp.cam;
            _f.autoStep = false;
            _f.prewarmSeconds = 0f;
            _f.settings = SakuraLabSettings.Round1(); // T1-T7 = round-1 regression; T8 covers the round 2 look
            _f.ApplySorting();
            _f.ResetField();
            if (_panel != null) _panel.showPanel = false;
            Time.captureFramerate = 30;
            _rt = new RenderTexture(RW, RH, 24, RenderTextureFormat.ARGB32);
            _read = new Texture2D(RW, RH, TextureFormat.RGBA32, false);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureFramerate = 0;
            if (_rt != null) { _rt.Release(); UnityEngine.Object.Destroy(_rt); }
            if (_read != null) UnityEngine.Object.Destroy(_read);
            File.WriteAllText(Path.Combine(EvidenceDir, "playmode_report.md"), "# Particle Art Lab · PlayMode measurements\n\n" + Report);
            File.WriteAllText(Path.Combine(EvidenceDir, "metrics.json"), ToJson(Metrics));
            yield return null;
        }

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

        Color32[] RenderWithoutPetals()
        {
            _f.SetRenderersEnabled(false);
            var px = Render();
            _f.SetRenderersEnabled(true);
            return px;
        }

        /// <summary>Screen px (top-left origin) of an art-space point for the 1920x1080 render.</summary>
        Vector2 ArtToScreen(float ax, float ay)
        {
            var w = ParticleArtLabPaths.ArtToWorld(ax, ay);
            float ortho = _cam.orthographicSize, halfW = ortho * RW / RH;
            var c = _cam.transform.position;
            return new Vector2((w.x - (c.x - halfW)) / (2f * halfW) * RW, (c.y + ortho - w.y) / (2f * ortho) * RH);
        }

        static bool Diff(Color32 a, Color32 b) => Mathf.Abs(a.r - b.r) > Tol || Mathf.Abs(a.g - b.g) > Tol || Mathf.Abs(a.b - b.b) > Tol;

        /// <summary>Changed-pixel bbox (top-left coords) inside a window.</summary>
        static RectInt ChangedBox(Color32[] a, Color32[] b, RectInt win, out int count)
        {
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1; count = 0;
            for (int y = win.yMin; y < win.yMax; y++)
                for (int x = win.xMin; x < win.xMax; x++)
                {
                    if (x < 0 || y < 0 || x >= RW || y >= RH) continue;
                    int i = (RH - 1 - y) * RW + x;
                    if (!Diff(a[i], b[i])) continue;
                    count++;
                    x0 = Mathf.Min(x0, x); y0 = Mathf.Min(y0, y); x1 = Mathf.Max(x1, x); y1 = Mathf.Max(y1, y);
                }
            return x1 < 0 ? new RectInt(0, 0, 0, 0) : new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }

        /// <summary>Crop (top-left rect) and nearest-neighbour zoom.</summary>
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

        static Color32[] Stack(List<(Color32[] px, int w, int h)> parts, bool vertical, out int W, out int H, int gap = 8)
        {
            W = vertical ? parts.Max(p => p.w) : parts.Sum(p => p.w) + gap * (parts.Count - 1);
            H = vertical ? parts.Sum(p => p.h) + gap * (parts.Count - 1) : parts.Max(p => p.h);
            var o = Enumerable.Repeat(new Color32(40, 40, 40, 255), W * H).ToArray();
            int off = 0;
            // bottom-up rows: for vertical stacking, first part goes on top
            foreach (var p in parts)
            {
                for (int y = 0; y < p.h; y++)
                    for (int x = 0; x < p.w; x++)
                    {
                        int dx = vertical ? x : off + x;
                        int dyTop = vertical ? off + (p.h - 1 - y) : (p.h - 1 - y);
                        o[(H - 1 - dyTop) * W + dx] = p.px[y * p.w + x];
                    }
                off += (vertical ? p.h : p.w) + gap;
            }
            return o;
        }

        static void Save(string name, Color32[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px); t.Apply(false);
            File.WriteAllBytes(Path.Combine(EvidenceDir, name), t.EncodeToPNG());
            UnityEngine.Object.Destroy(t);
        }

        void SaveFull(string name, Color32[] px) => Save(name, px, RW, RH);

        void Line(string s) { Report.AppendLine(s); Debug.Log("[KAGURA][ParticleArtLab] " + s); }

#if UNITY_EDITOR
        sealed class Clip : IDisposable
        {
            readonly MediaEncoder _enc; readonly Texture2D _tex;
            public int Frames;
            public Clip(string path, int w, int h)
            {
                var attr = new VideoTrackAttributes { frameRate = new MediaRational(30), width = (uint)w, height = (uint)h, includeAlpha = false, bitRateMode = UnityEditor.VideoBitrateMode.High };
                _enc = new MediaEncoder(path, attr);
                _tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            }
            public void Add(Color32[] px) { _tex.SetPixels32(px); _tex.Apply(false); _enc.AddFrame(_tex); Frames++; }
            public void Dispose() { _enc.Dispose(); UnityEngine.Object.Destroy(_tex); }
        }
#endif

        /// <summary>Runs `seconds` of simulation at 30 fps (character animates too); optionally records an MP4.</summary>
        IEnumerator Run(float seconds, string mp4 = null, Action<int> perFrame = null)
        {
#if UNITY_EDITOR
            Clip clip = mp4 != null ? new Clip(Path.Combine(EvidenceDir, mp4), RW, RH) : null;
#endif
            int n = Mathf.RoundToInt(seconds * 30f);
            for (int i = 0; i < n; i++)
            {
                _f.Step(Dt);
                yield return null;
#if UNITY_EDITOR
                if (clip != null) clip.Add(Render());
#endif
                perFrame?.Invoke(i);
            }
#if UNITY_EDITOR
            clip?.Dispose();
#endif
        }

        void Prewarm(float seconds) { for (int i = 0, n = Mathf.RoundToInt(seconds * 30f); i < n; i++) _f.Step(Dt); }

        // ------------------------------------------------------------------ 1. eight shapes static, real displayed size
        static readonly Vector2Int[] SpriteSize = // manifest sprite_size (opaque bbox in the 64 px cell)
            { new Vector2Int(48, 56), new Vector2Int(36, 56), new Vector2Int(48, 46), new Vector2Int(54, 18),
              new Vector2Int(40, 56), new Vector2Int(56, 36), new Vector2Int(22, 60), new Vector2Int(52, 42) };

        List<(RectInt box, int px)> Lineup(float displayPx, Color32[] withP, Color32[] without)
        {
            var list = new List<(RectInt, int)>();
            for (int k = 0; k < 8; k++)
            {
                var c = ArtToScreen(420f + 100f * k, 60f);
                int half = Mathf.CeilToInt(displayPx) + 2;
                var win = new RectInt(Mathf.FloorToInt(c.x) - half, Mathf.FloorToInt(c.y) - half, half * 2, half * 2);
                var box = ChangedBox(withP, without, win, out int cnt);
                list.Add((box, cnt));
            }
            return list;
        }

        [UnityTest, Order(1)]
        public IEnumerator T1_EightShapes_StaticLineup_RealSize()
        {
            yield return Load();
            Line("## 1. Eight shapes, static, 1920x1080 render");
            float worldPerPx = ParticleArtLabPaths.WorldPerScreenPx(_cam.orthographicSize, RH);
            Line($"- camera: orthographic size {_cam.orthographicSize:0.####}, render {RW}x{RH}, 1 screen px = {worldPerPx:0.000000} u, 1 art px = {1f / ParticleArtLabPaths.ArtPerUnit:0.000000} u = {RH / (2f * _cam.orthographicSize * ParticleArtLabPaths.ArtPerUnit):0.0000} screen px");
            Line($"- 16 px particle square = {_f.WorldSize:0.000000} world units (hand-off estimate 0.04533)");
            Metrics["ortho_size"] = _cam.orthographicSize; Metrics["world_per_screen_px"] = worldPerPx; Metrics["world_size_16px"] = _f.WorldSize;
            Assert.AreEqual(0.045333f, ParticleArtLabPaths.WorldSizeForScreenPx(16f, _cam.orthographicSize, RH), 1e-5f);

            var crops = new List<(Color32[], int, int)>();
            foreach (var px in new[] { 8f, 16f, 24f })
            {
                _f.settings.displayPx = px;
                _f.ShowLineup();
                yield return null;
                var withP = Render(); var without = RenderWithoutPetals();
                var res = Lineup(px, withP, without);
                var sb = new StringBuilder($"- {px:0} px lineup: opaque bbox per shape (measured / expected from sprite_size×{px:0}/64): ");
                for (int k = 0; k < 8; k++)
                {
                    float ew = SpriteSize[k].x * px / 64f, eh = SpriteSize[k].y * px / 64f;
                    sb.Append($"{k + 1:00} {res[k].box.width}x{res[k].box.height} ({ew:0.#}x{eh:0.#}); ");
                    Assert.Greater(res[k].px, 0, $"shape {k + 1} not visible at {px} px");
                    Assert.LessOrEqual(Mathf.Abs(res[k].box.width - ew), 3f, $"shape {k + 1} width at {px}");
                    Assert.LessOrEqual(Mathf.Abs(res[k].box.height - eh), 3f, $"shape {k + 1} height at {px}");
                    Assert.LessOrEqual(res[k].box.width, Mathf.CeilToInt(px) + 1, "petal larger than its square");
                }
                Line(sb.ToString());
                if (Mathf.Approximately(px, 16f)) SaveFull("01_lineup_16px_1080p.png", withP);
                var strip = ArtToScreen(370f, 10f);
                var r = new RectInt(Mathf.FloorToInt(strip.x), Mathf.FloorToInt(strip.y), Mathf.CeilToInt(ArtToScreen(1170f, 0).x - strip.x), Mathf.CeilToInt(ArtToScreen(0, 110f).y - strip.y));
                var c1 = Crop(withP, r, 1, out int w1, out int h1);
                Save($"01_lineup_{px:0}px_1to1.png", c1, w1, h1);
                var c4 = Crop(withP, r, 4, out int w4, out int h4);
                crops.Add((c4, w4, h4));
            }
            var all = Stack(crops, true, out int W, out int H);
            Save("03_size_compare_8_16_24_x4.png", all, W, H);
            Line("- saved 01_lineup_*px_1to1.png (1:1), 01_lineup_16px_1080p.png, 03_size_compare_8_16_24_x4.png (top 8, middle 16, bottom 24)");
            _f.settings.displayPx = 16f;
        }

        // ------------------------------------------------------------------ 2/3. motion at 16 px and 8/16/24 compare
        [UnityTest, Order(2)]
        public IEnumerator T2_Motion_16px_Recording()
        {
            yield return Load();
            Line("\n## 2. Zone E motion, 16 px, breeze (wind -65 px/s, gust 0.35, 2 petals/s), 20 s after 6 s prewarm");
            Prewarm(6f);
            int maxAlive = 0;
            yield return Run(20f, "02_E_sakura_16px_breeze_20s.mp4", i => { maxAlive = Mathf.Max(maxAlive, _f.AliveCount); if (i == 299) SaveFull("02_E_sakura_16px_breeze_t16s.png", Render()); });
            Line($"- alive max {maxAlive}, emitted {_f.EmittedTotal}, landed {_f.LandedTotal}; saved 02_E_sakura_16px_breeze_20s.mp4, 02_E_sakura_16px_breeze_t16s.png");
            Metrics["breeze_alive_max"] = maxAlive; Metrics["breeze_emitted_26s"] = _f.EmittedTotal;
            Assert.Greater(_f.LandedTotal, 0, "no petal reached the ground");

            foreach (var px in new[] { 8f, 24f })
            {
                _f.settings.displayPx = px; _f.ResetField(); Prewarm(6f);
                yield return Run(10f, $"03_E_sakura_{px:0}px_breeze_10s.mp4");
                SaveFull($"03_E_sakura_{px:0}px_breeze_frame.png", Render());
            }
            _f.settings.displayPx = 16f; _f.ResetField(); Prewarm(6f); yield return Run(10f);
            SaveFull("03_E_sakura_16px_breeze_frame.png", Render());
            Line("- saved 03_E_sakura_{8,24}px_breeze_10s.mp4 and 03_E_sakura_{8,16,24}px_breeze_frame.png (same seed, same instant t=16 s)");
        }

        // ------------------------------------------------------------------ 4. wind comparison
        [UnityTest, Order(3)]
        public IEnumerator T3_Wind_None_Breeze_Strong_Head()
        {
            yield return Load();
            Line("\n## 4. Wind comparison (same seed, 6 s prewarm, 12 s each)");
            var cases = new (string id, float speed, float gust)[] { ("none", 0f, 0f), ("breeze", -65f, 0.35f), ("strong", -150f, 0.6f), ("head", 65f, 0.35f) };
            var trailsParts = new List<(Color32[], int, int)>();
            foreach (var c in cases)
            {
                _f.settings = SakuraLabSettings.Round1(); _f.settings.wind.speed = c.speed; _f.settings.wind.gust = c.gust;
                _f.ResetField(); Prewarm(6f);
                var start = _f.PetalArtPositions();
                Color32[] trails = null; Color32[] bare = null; int samples = 0;
                float sumX = 0; int nX = 0;
                yield return Run(12f, $"04_wind_{c.id}_12s.mp4", i =>
                {
                    if (i % 6 != 0) return; // 5 samples / s
                    var withP = Render(); var without = RenderWithoutPetals();
                    if (trails == null) { trails = (Color32[])without.Clone(); bare = without; for (int k = 0; k < trails.Length; k++) trails[k] = new Color32((byte)(trails[k].r / 3), (byte)(trails[k].g / 3), (byte)(trails[k].b / 3), 255); }
                    for (int k = 0; k < withP.Length; k++) if (Diff(withP[k], without[k])) trails[k] = withP[k];
                    samples++;
                });
                var end = _f.PetalArtPositions();
                Save($"04_wind_{c.id}_trails.png", trails, RW, RH);
                var small = Crop(trails, new RectInt(0, 0, RW, RH), 1, out int w, out int h);
                trailsParts.Add((Downscale(small, w, h, 2, out int dw, out int dh), dw, dh));
                // mean horizontal velocity over the run from the wind model itself
                float mean = 0; for (int s = 0; s < 360; s++) mean += WindField.Evaluate(_f.settings.wind, 6f + s / 30f, 1300f);
                mean /= 360f;
                Line($"- {c.id}: wind {c.speed:0} px/s gust {c.gust:0.00} → mean wind at x=1300 {mean:0.0} px/s; alive {start.Count}→{end.Count}, emitted {_f.EmittedTotal}, landed {_f.LandedTotal}, left screen {_f.LeftScreenTotal} (counts include the 6 s prewarm)");
                Metrics[$"wind_{c.id}_mean_px_s"] = mean; Metrics[$"wind_{c.id}_landed"] = _f.LandedTotal; Metrics[$"wind_{c.id}_alive_end"] = end.Count; Metrics[$"wind_{c.id}_left_screen"] = _f.LeftScreenTotal;
            }
            var rowA = Stack(trailsParts.Take(2).ToList(), false, out int aw, out int ah);
            var rowB = Stack(trailsParts.Skip(2).ToList(), false, out int bw, out int bh);
            var rows = new List<(Color32[], int, int)> { (rowA, aw, ah), (rowB, bw, bh) };
            var grid = Stack(rows, true, out int GW, out int GH);
            Save("04_wind_trails_grid_none_breeze__strong_head.png", grid, GW, GH);
            Line("- saved 04_wind_{none,breeze,strong,head}_12s.mp4, *_trails.png (12 s of petal positions sampled 5×/s over a darkened frame) and the 2×2 grid");
        }

        static Color32[] Downscale(Color32[] src, int w, int h, int f, out int ow, out int oh)
        {
            ow = w / f; oh = h / f;
            var o = new Color32[ow * oh];
            for (int y = 0; y < oh; y++) for (int x = 0; x < ow; x++) o[y * ow + x] = src[(y * f) * w + x * f];
            return o;
        }

        // ------------------------------------------------------------------ 5. occlusion
        [UnityTest, Order(4)]
        public IEnumerator T4_Occlusion_GateFront_Character()
        {
            yield return Load();
            Line("\n## 5. Layer order gate_back → character → petals → gate_front");
            var parts = new List<(Color32[], int, int)>();
            // character bbox (render with / without character)
            _f.ResetFieldNoPrewarm();
            var full = Render();
            _tp.characterRenderer.enabled = false; var noChar = Render(); _tp.characterRenderer.enabled = true;
            var cb = ChangedBox(full, noChar, new RectInt(0, 0, RW, RH), out _);
            var face = new RectInt(cb.x + cb.width / 4, cb.y + cb.height / 16, cb.width / 2, cb.height / 6);
            Line($"- character bbox {cb.width}x{cb.height} px at ({cb.x},{cb.y}); face test rect {face}");
            Metrics["character_height_px"] = cb.height;

            (int vis, int total) Probe(float ax, float ay, bool behind, string name)
            {
                _f.settings.behindCharacter = behind; _f.ApplySorting();
                _f.ResetFieldNoPrewarm(); _f.PlaceStatic(0, ax, ay, 0f);
                var withP = Render(); var without = RenderWithoutPetals();
                // reference: same petal without gate_front / character to know its full footprint
                _tp.gateFront.enabled = false; _tp.characterRenderer.enabled = false;
                var refWith = Render(); var refWithout = RenderWithoutPetals();
                _tp.gateFront.enabled = true; _tp.characterRenderer.enabled = true;
                var c = ArtToScreen(ax, ay);
                var win = new RectInt((int)c.x - 14, (int)c.y - 14, 28, 28);
                ChangedBox(withP, without, win, out int vis);
                ChangedBox(refWith, refWithout, win, out int tot);
                var crop = Crop(withP, new RectInt((int)c.x - 40, (int)c.y - 40, 80, 80), 4, out int w, out int h);
                parts.Add((crop, w, h));
                Line($"- {name}: visible {vis}/{tot} petal px");
                return (vis, tot);
            }
            var lp = Probe(620f, 520f, false, "on LEFT (front) pillar, x=620 y=520 → must be hidden by gate_front");
            Assert.AreEqual(0, lp.vis, "petal visible through the front pillar"); Assert.Greater(lp.total, 0);
            var rp = Probe(873f, 520f, false, "on RIGHT (rear) pillar, x=873 y=520 → must be visible over gate_back");
            Assert.AreEqual(rp.total, rp.vis, "petal hidden by the rear pillar");
            var fc = new Vector2(face.center.x, face.center.y);
            var faceArt = new Vector2(fc.x / RW * ParticleArtLabPaths.ArtW, fc.y / RH * ParticleArtLabPaths.ArtH);
            var ff = Probe(faceArt.x, faceArt.y, false, $"on the face ({faceArt.x:0},{faceArt.y:0}), default sorting (in front of character)");
            Assert.Greater(ff.vis, 0);
            var fb = Probe(faceArt.x, faceArt.y, true, "same spot, 'Behind character' on");
            Assert.Less(fb.vis, ff.vis, "behind-character toggle has no effect");
            _f.settings.behindCharacter = false; _f.ApplySorting();
            var img = Stack(parts, false, out int W, out int H);
            Save("05_occlusion_leftpillar_rightpillar_face_front_behind_x4.png", img, W, H);

            // how often petals cross the face during 60 s of breeze
            _f.settings = SakuraLabSettings.Round1(); _f.ResetField(); Prewarm(6f);
            int framesWithFace = 0, frames = 0;
            var faceArtRect = new Rect(face.x / (float)RW * ParticleArtLabPaths.ArtW, face.y / (float)RH * ParticleArtLabPaths.ArtH,
                                       face.width / (float)RW * ParticleArtLabPaths.ArtW, face.height / (float)RH * ParticleArtLabPaths.ArtH);
            for (int i = 0; i < 1800; i++)
            {
                _f.Step(Dt); frames++;
                if (_f.PetalArtPositions().Any(p => faceArtRect.Contains(p))) framesWithFace++;
            }
            float share = framesWithFace / (float)frames;
            Line($"- breeze 60 s: a petal centre is inside the face rect in {framesWithFace}/{frames} frames ({share:P1})");
            Metrics["face_overlap_share_breeze"] = share;
            Line("- saved 05_occlusion_*_x4.png (left→right: front pillar, rear pillar, face default, face behind)");
        }

        // ------------------------------------------------------------------ 6. alpha edges, atlas bleed, rotation shimmer
        [UnityTest, Order(5)]
        public IEnumerator T5_Alpha_Bleed_Rotation()
        {
            yield return Load();
            Line("\n## 6. Alpha edges, atlas bleed, rotation shimmer");
            var tex = new Texture2D(4, 4); var fill = Enumerable.Repeat(Color.white, 16).ToArray(); tex.SetPixels(fill); tex.Apply();
            var bd = new GameObject("TEST_backdrop").AddComponent<SpriteRenderer>();
            bd.sprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 1f);
            bd.sharedMaterial = _tp.gateBack.sharedMaterial;
            bd.sortingOrder = 40;
            bd.transform.position = _cam.transform.position + new Vector3(0, 0, 10f);
            bd.transform.localScale = new Vector3(2f, 2f, 1f);
            var parts = new List<(Color32[], int, int)>();
            int darkFringe = 0, edgePx = 0;
            foreach (var col in new[] { Color.black, Color.white, new Color(1f, 0f, 1f) })
            {
                bd.color = col;
                _f.settings.displayPx = 24f; _f.ShowLineup();
                yield return null;
                var withP = Render(); var without = RenderWithoutPetals();
                var a = ArtToScreen(370f, 10f); var b = ArtToScreen(1170f, 110f);
                var r = new RectInt((int)a.x, (int)a.y, (int)(b.x - a.x), (int)(b.y - a.y));
                var crop = Crop(withP, r, 6, out int w, out int h);
                parts.Add((crop, w, h));
                if (col.g == 0f && col.r == 1f) // magenta: a dark halo would be darker than both petal and backdrop
                {
                    for (int y = r.yMin + 1; y < r.yMax - 1; y++)
                        for (int x = r.xMin + 1; x < r.xMax - 1; x++)
                        {
                            int i = (RH - 1 - y) * RW + x;
                            if (!Diff(withP[i], without[i])) continue;
                            bool edge = !Diff(withP[i - 1], without[i - 1]) || !Diff(withP[i + 1], without[i + 1]) || !Diff(withP[i - RW], without[i - RW]) || !Diff(withP[i + RW], without[i + RW]);
                            if (!edge) continue;
                            edgePx++;
                            var p = withP[i];
                            if (p.r + p.g + p.b < 120) darkFringe++;
                        }
                }
            }
            UnityEngine.Object.Destroy(bd.gameObject);
            var img = Stack(parts, true, out int W, out int H);
            Save("06_alpha_edges_black_white_magenta_24px_x6.png", img, W, H);
            Line($"- edge pixels on magenta: {edgePx}, near-black fringe pixels (sum RGB < 120): {darkFringe}");
            Metrics["alpha_dark_fringe_px"] = darkFringe; Metrics["alpha_edge_px"] = edgePx;
            Assert.LessOrEqual(darkFringe, edgePx / 20, "dark fringe on the petal edges");

            // rotation: shapes 04 (thin horizontal) and 07 (thin vertical), 16 px, 0..358° in 2° steps
            var rot = new List<(Color32[], int, int)>();
            foreach (int k in new[] { 3, 6 })
            {
                _f.settings.displayPx = 16f;
                _f.ResetFieldNoPrewarm(); _f.PlaceStatic(k, 1000f, 60f, 0f);
                var c = ArtToScreen(1000f, 60f);
                var win = new RectInt((int)c.x - 12, (int)c.y - 12, 24, 24);
                var counts = new List<int>(); var tiles = new List<(Color32[], int, int)>();
                for (int deg = 0; deg < 360; deg += 2)
                {
                    _f.SetFrozenRotation(deg);
                    var withP = Render(); var without = RenderWithoutPetals();
                    ChangedBox(withP, without, win, out int n);
                    counts.Add(n);
                    if (deg % 30 == 0) tiles.Add((Crop(withP, win, 8, out int tw, out int th), tw, th));
                    if (deg % 20 == 0) yield return null;
                }
                float mean = (float)counts.Average(); int min = counts.Min(), max = counts.Max();
                float sd = Mathf.Sqrt(counts.Select(v => (v - mean) * (v - mean)).Sum() / counts.Count);
                int maxJump = 0; for (int i = 1; i < counts.Count; i++) maxJump = Mathf.Max(maxJump, Mathf.Abs(counts[i] - counts[i - 1]));
                Line($"- shape {k + 1:00} rotating at 16 px: visible px min {min} / mean {mean:0.0} / max {max}, sd {sd:0.0} ({sd / mean:P0}), max change per 2° step {maxJump}");
                Metrics[$"rot_shape{k + 1:00}_min"] = min; Metrics[$"rot_shape{k + 1:00}_mean"] = mean; Metrics[$"rot_shape{k + 1:00}_cv"] = sd / mean;
                Assert.Greater(min, 0, "petal disappears at some angle");
                rot.Add((Stack(tiles, false, out int rw, out int rh, 2), rw, rh));
            }
            var rimg = Stack(rot, true, out int RWt, out int RHt);
            Save("06_rotation_shape04_shape07_16px_every30deg_x8.png", rimg, RWt, RHt);
            Line("- saved 06_alpha_edges_*_x6.png (black / white / magenta backdrop), 06_rotation_*_x8.png");
        }

        // ------------------------------------------------------------------ 7. reset / replay, pause
        [UnityTest, Order(6)]
        public IEnumerator T6_Reset_Replay_Pause()
        {
            yield return Load();
            Line("\n## 7. Reset and replay");
            int systemsBefore = UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length;
            int children = _f.GetComponentsInChildren<ParticleSystem>(true).Length;
            string Sig() => string.Join(";", _f.PetalArtPositions().Select(p => $"{p.x:0.00},{p.y:0.00}").OrderBy(s => s));
            _f.ResetFieldNoPrewarm(); Prewarm(8f);
            string first = Sig(); int firstAlive = _f.AliveCount;
            int mismatches = 0;
            for (int i = 0; i < 10; i++)
            {
                _f.ResetFieldNoPrewarm();
                Assert.AreEqual(0, _f.AliveCount, "Reset left petals behind");
                Prewarm(8f);
                if (Sig() != first) mismatches++;
                yield return null;
            }
            int systemsAfter = UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length;
            Line($"- 10× Reset → 0 petals immediately; after 8 s replay alive {firstAlive}, identical positions {10 - mismatches}/10; ParticleSystems in scene {systemsBefore} → {systemsAfter}");
            Metrics["reset_replay_identical"] = 10 - mismatches; Metrics["particle_systems"] = systemsAfter;
            Assert.AreEqual(0, mismatches); Assert.AreEqual(systemsBefore, systemsAfter); Assert.AreEqual(SakuraPetalField.SystemCount, children); Assert.AreEqual(SakuraPetalField.SystemCount, _f.GetComponentsInChildren<ParticleSystem>(true).Length);

            // pause through the live loop
            _f.autoStep = true; _f.paused = true;
            float t0 = _f.SimTime; for (int i = 0; i < 20; i++) yield return null;
            Assert.AreEqual(t0, _f.SimTime, "paused but still simulating");
            _f.paused = false; for (int i = 0; i < 20; i++) yield return null;
            Assert.Greater(_f.SimTime, t0);
            _f.autoStep = false;
            Line("- pause: simulation time frozen for 20 frames, resumes afterwards");
        }

        // ------------------------------------------------------------------ 8. performance
        [UnityTest, Order(7)]
        public IEnumerator T7_Performance_Counts()
        {
            yield return Load();
            Line("\n## 8. Particle counts and timing (Editor Play Mode, this machine)");
            foreach (var (name, rate, r2) in new[] { ("round 1 2/s", 2f, false), ("round 1 stress 10/s", 10f, false), ("round 2 default", 3f, true), ("round 2 stress (tree 10, ambient 6, near 2)", 10f, true) })
            {
                _f.settings = r2 ? new SakuraLabSettings { emitRate = rate } : SakuraLabSettings.Round1();
                if (!r2) _f.settings.emitRate = rate;
                if (r2 && rate > 5f) { _f.settings.ambientRate = 6f; _f.settings.nearRate = 2f; }
                _f.ResetField(); Prewarm(r2 ? 20f : 10f);
                _f.autoStep = true; Time.captureFramerate = 0;
                var dts = new List<float>(); var steps = new List<float>(); int maxAlive = 0;
                for (int i = 0; i < 300; i++)
                {
                    yield return null;
                    dts.Add(Time.unscaledDeltaTime * 1000f); steps.Add(_f.LastStepMs); maxAlive = Mathf.Max(maxAlive, _f.AliveCount);
                }
                _f.autoStep = false; Time.captureFramerate = 30;
                dts.Sort(); steps.Sort();
                Line($"- {name}: alive max {maxAlive}; frame time median {dts[150]:0.00} ms, p95 {dts[285]:0.00} ms; lab step median {steps[150]:0.000} ms, p95 {steps[285]:0.000} ms");
                string id = (r2 ? "r2_" : "") + rate.ToString("0");
                Metrics[$"perf_{id}_alive_max"] = maxAlive; Metrics[$"perf_{id}_frame_ms_median"] = dts[150]; Metrics[$"perf_{id}_step_ms_p95"] = steps[285];
            }
            Line($"- GPU {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}); Editor frame times include the editor itself");
            // errors / exceptions still fail the test through the Test Framework's default log handling
        }
        // ------------------------------------------------------------------ 9. round 2: canopy + ambient + near, same shot vs round 1
        [UnityTest, Order(8)]
        public IEnumerator T8_Round2_Layers_SameShot_Compare()
        {
            yield return Load();
            Line("\n## 9. Round 2 look vs round 1 (same seed, same camera, breeze, 20 s prewarm, 20 s recorded)");
            Assert.GreaterOrEqual(_f.canopyPoints.Length, 50, "canopy points missing in the scene");
            Line($"- canopy emit points baked in the scene: {_f.canopyPoints.Length}");
            Metrics["r2_canopy_points"] = _f.canopyPoints.Length;
            var frames = new List<(Color32[], int, int)>();
            var leftShare = new Dictionary<string, float>();
            foreach (var (id, look) in new[] { ("r1", SakuraLabSettings.Round1()), ("r2", new SakuraLabSettings()) })
            {
                _f.settings = look; _f.ApplySorting(); _f.ResetFieldNoPrewarm(); Prewarm(20f);
                int frameN = 0, framesLeft = 0, aliveSum = 0, aliveMax = 0, aliveMin = int.MaxValue;
                int[] layerSum = new int[3];
                float minFadeAlpha = 1f; int young = 0, fadeErr = 0, tintErr = 0;
                var midLand = new List<float>(); float farMaxY = 0f;
                Color32[] still = null;
                yield return Run(20f, $"10_compare_{id}_breeze_20s.mp4", i =>
                {
                    var info = _f.Inspect();
                    frameN++; aliveSum += info.Count; aliveMax = Mathf.Max(aliveMax, info.Count); aliveMin = Mathf.Min(aliveMin, info.Count);
                    foreach (var p in info)
                    {
                        layerSum[p.layer]++;
                        if (p.layer == SakuraPetalField.Mid && p.landed) midLand.Add(p.art.y);
                        if (p.layer == SakuraPetalField.Far) farMaxY = Mathf.Max(farMaxY, p.art.y);
                        if (look.fadeIn > 0f && !p.landed && p.age < look.fadeIn * 0.5f)
                        {
                            young++; minFadeAlpha = Mathf.Min(minFadeAlpha, p.alpha);
                            float want = (p.layer == SakuraPetalField.Far ? look.farAlpha : 1f) * Mathf.Clamp01(p.age / look.fadeIn);
                            if (Mathf.Abs(p.alpha - want) > 0.02f) fadeErr++;
                        }
                        float maxTint = look.nightTint * (p.layer == SakuraPetalField.Far ? look.farTint : 1f);
                        if (p.tint > maxTint + 0.01f) tintErr++;
                    }
                    if (info.Any(p => p.art.x > 0f && p.art.x < ParticleArtLabPaths.ArtW / 2f && p.art.y > 0f && p.art.y < ParticleArtLabPaths.GroundY)) framesLeft++;
                    if (i == 299) still = Render();
                });
                SaveFull($"10_compare_{id}_breeze_t30s.png", still);
                frames.Add((Downscale(still, RW, RH, 2, out int dw, out int dh), dw, dh));
                float mean = aliveSum / (float)frameN; leftShare[id] = framesLeft / (float)frameN;
                Line($"- {id}: alive mean {mean:0.0} (min {aliveMin}, max {aliveMax}); per layer mean far {layerSum[0] / (float)frameN:0.0} · mid {layerSum[1] / (float)frameN:0.0} · near {layerSum[2] / (float)frameN:0.00}; " +
                     $"emitted tree {_f.EmittedTree} · ambient {_f.EmittedAmbient} · near {_f.EmittedNear}; frames with a petal over the left half {leftShare[id]:P0}");
                Metrics[$"{id}_alive_mean"] = mean; Metrics[$"{id}_alive_max"] = aliveMax; Metrics[$"{id}_left_half_share"] = leftShare[id];
                Metrics[$"{id}_far_mean"] = layerSum[0] / (float)frameN; Metrics[$"{id}_mid_mean"] = layerSum[1] / (float)frameN; Metrics[$"{id}_near_mean"] = layerSum[2] / (float)frameN;
                Assert.AreEqual(0, tintErr, "a petal is brighter than the night tint allows");
                if (id == "r1")
                {
                    Assert.AreEqual(0, layerSum[0] + layerSum[2], "round 1 look must not use far / near layers");
                    continue;
                }
                Assert.That(mean, Is.InRange(25f, 75f), "round 2 density outside the planned 30-50 (±)");
                Assert.Greater(layerSum[0], 0, "no far petals"); Assert.Greater(_f.EmittedNear, 0, "no near petals in 40 s");
                Assert.Greater(young, 0); Assert.AreEqual(0, fadeErr, "fade-in alpha does not follow age / fadeIn");
                Line($"- fade-in: {young} young-petal samples, min alpha {minFadeAlpha:0.00}, all follow age/{look.fadeIn:0.0}s");
                if (midLand.Count > 0)
                {
                    float lo = midLand.Min(), hi = midLand.Max();
                    Line($"- mid landing y {lo:0.0}..{hi:0.0} (ground {ParticleArtLabPaths.GroundY} ± {look.groundBand}); far deepest y {farMaxY:0.0} (platform back edge {ParticleArtLabPaths.PlatformBackY} ± {look.groundBand})");
                    Metrics["r2_mid_land_min"] = lo; Metrics["r2_mid_land_max"] = hi; Metrics["r2_far_max_y"] = farMaxY;
                    Assert.GreaterOrEqual(lo, ParticleArtLabPaths.GroundY - look.groundBand - 0.01f); Assert.LessOrEqual(hi, ParticleArtLabPaths.GroundY + look.groundBand + 0.01f);
                    Assert.Greater(hi - lo, 4f, "landing line still a single row");
                }
                Assert.LessOrEqual(farMaxY, ParticleArtLabPaths.PlatformBackY + look.groundBand + 0.01f, "far petal fell past the platform back edge");
            }
            Assert.Greater(leftShare["r2"], leftShare["r1"], "round 2 does not fill the left half more often");
            var cmp = Stack(frames, true, out int CW, out int CH);
            Save("10_compare_r1_top_r2_bottom_t30s.png", cmp, CW, CH);

            // layer order: near over the front pillar, far under the character
            var parts = new List<(Color32[], int, int)>();
            (int vis, int tot) Probe(int layer, float ax, float ay)
            {
                _f.ResetFieldNoPrewarm(); _f.PlaceStatic(0, ax, ay, 0f, layer);
                var withP = Render(); var without = RenderWithoutPetals();
                _tp.gateFront.enabled = false; _tp.characterRenderer.enabled = false;
                var refWith = Render(); var refWithout = RenderWithoutPetals();
                _tp.gateFront.enabled = true; _tp.characterRenderer.enabled = true;
                var c = ArtToScreen(ax, ay);
                var win = new RectInt((int)c.x - 20, (int)c.y - 20, 40, 40);
                ChangedBox(withP, without, win, out int vis); ChangedBox(refWith, refWithout, win, out int tot);
                parts.Add((Crop(withP, new RectInt((int)c.x - 40, (int)c.y - 40, 80, 80), 4, out int w, out int h), w, h));
                return (vis, tot);
            }
            var nearPillar = Probe(SakuraPetalField.Near, 620f, 520f);
            Line($"- near petal (24 px) on the front pillar: visible {nearPillar.vis}/{nearPillar.tot} px (must be all)");
            Assert.Greater(nearPillar.tot, 0); Assert.AreEqual(nearPillar.tot, nearPillar.vis, "near petal hidden by gate_front");
            var full = Render(); _tp.characterRenderer.enabled = false; var noChar = Render(); _tp.characterRenderer.enabled = true;
            var cb = ChangedBox(full, noChar, new RectInt(0, 0, RW, RH), out _);
            var body = new Vector2((cb.x + cb.width * 0.5f) / RW * ParticleArtLabPaths.ArtW, (cb.y + cb.height * 0.45f) / RH * ParticleArtLabPaths.ArtH);
            var farBody = Probe(SakuraPetalField.Far, body.x, body.y);
            Line($"- far petal on the character's body ({body.x:0},{body.y:0}): visible {farBody.vis}/{farBody.tot} px (must be hidden by the character)");
            Assert.Greater(farBody.tot, 0); Assert.Less(farBody.vis, farBody.tot, "far petal drawn over the character");
            Save("10_layers_near_on_front_pillar_far_behind_character_x4.png", Stack(parts, false, out int PW, out int PH), PW, PH);

            // determinism of the round 2 look
            _f.settings = new SakuraLabSettings(); _f.ApplySorting();
            string Sig() => string.Join(";", _f.Inspect().Select(p => $"{p.layer}:{p.art.x:0.00},{p.art.y:0.00}").OrderBy(x => x));
            _f.ResetFieldNoPrewarm(); Prewarm(12f); string a1 = Sig();
            _f.ResetFieldNoPrewarm(); Prewarm(12f); string a2 = Sig();
            Assert.AreEqual(a1, a2, "round 2 not repeatable for a fixed seed");
            Line("- round 2 reset + 12 s replay: identical positions on all three layers");
            Line("- saved 10_compare_{r1,r2}_breeze_20s.mp4, 10_compare_{r1,r2}_breeze_t30s.png, 10_compare_r1_top_r2_bottom_t30s.png, 10_layers_*_x4.png");
        }
        // ------------------------------------------------------------------ 10. re-check: far petal behind the character, pixel by pixel
        static float LumaOf(Color32 c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        [UnityTest, Order(9)]
        public IEnumerator T9_FarPetal_Behind_Character_PerPixel()
        {
            yield return Load();
            Line("\n## 10. Re-check (Codex review): far petal vs the character, classified by the character's own opacity");
            _f.settings = new SakuraLabSettings(); _f.ApplySorting(); // round 2 look: far layer at sorting 5, character at 10
            // opacity map of the character: a flat backdrop just under it (sorting 9), rendered black and white.
            // identical pixel = fully opaque character, fully different = no character, in between = semi-transparent edge.
            var tex = new Texture2D(4, 4); tex.SetPixels(Enumerable.Repeat(Color.white, 16).ToArray()); tex.Apply();
            var bd = new GameObject("TEST_backdrop").AddComponent<SpriteRenderer>();
            bd.sprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 1f);
            bd.sharedMaterial = _tp.gateBack.sharedMaterial;
            bd.sortingOrder = 9;
            bd.transform.position = _cam.transform.position + new Vector3(0, 0, 10f);
            bd.transform.localScale = new Vector3(2f, 2f, 1f);
            _tp.gateFront.enabled = false; _f.SetRenderersEnabled(false);
            bd.color = Color.black; var kB = Render(); bd.color = Color.white; var kW = Render();
            bd.enabled = false; _f.SetRenderersEnabled(true);
            var cls = new byte[kB.Length]; // 0 empty, 1 semi, 2 opaque
            int nOpaque = 0, nSemi = 0, x0 = RW, y0 = RH, x1 = 0, y1 = 0;
            for (int y = 0; y < RH; y++)
                for (int x = 0; x < RW; x++)
                {
                    int i = (RH - 1 - y) * RW + x;
                    int d = Mathf.Max(Mathf.Abs(kB[i].r - kW[i].r), Mathf.Max(Mathf.Abs(kB[i].g - kW[i].g), Mathf.Abs(kB[i].b - kW[i].b)));
                    if (d >= 250) continue;
                    cls[i] = (byte)(d <= 2 ? 2 : 1);
                    if (cls[i] == 2) nOpaque++; else nSemi++;
                    x0 = Mathf.Min(x0, x); y0 = Mathf.Min(y0, y); x1 = Mathf.Max(x1, x); y1 = Mathf.Max(y1, y);
                }
            Line($"- character at this frame: fully opaque {nOpaque} px, semi-transparent {nSemi} px, bbox ({x0},{y0})-({x1},{y1}) screen px");
            Assert.Greater(nOpaque, 1000, "character opacity map failed");

            int footOpaque = 0, footSemi = 0, footEmpty = 0, visOpaque = 0, visSemi = 0, visEmpty = 0, probes = 0, worstLeak = 0;
            var parts = new List<(Color32[], int, int)>();
            var spots = new List<Vector2>();
            for (int gy = 0; gy < 7; gy++) for (int gx = 0; gx < 5; gx++)
                spots.Add(new Vector2(Mathf.Lerp(x0, x1, 0.15f + 0.7f * gx / 4f), Mathf.Lerp(y0, y1, 0.08f + 0.84f * gy / 6f)));
            spots.Add(ArtToScreen(751f, 594f)); // the spot reported as 6/68 px visible
            // all renders below happen inside one frame, so the idle pose is the one the opacity map was taken from
            foreach (var sp in spots)
            {
                var art = new Vector2(sp.x / RW * ParticleArtLabPaths.ArtW, sp.y / RH * ParticleArtLabPaths.ArtH);
                _f.ResetFieldNoPrewarm(); _f.PlaceStatic(probes % 8, art.x, art.y, 0f, SakuraPetalField.Far);
                _tp.characterRenderer.enabled = false;
                var refWith = Render(); var refWithout = RenderWithoutPetals();
                _tp.characterRenderer.enabled = true;
                var withP = Render(); var without = RenderWithoutPetals();
                int leak = 0;
                for (int y = (int)sp.y - 12; y <= (int)sp.y + 12; y++)
                    for (int x = (int)sp.x - 12; x <= (int)sp.x + 12; x++)
                    {
                        if (x < 0 || y < 0 || x >= RW || y >= RH) continue;
                        int i = (RH - 1 - y) * RW + x;
                        if (!Diff(refWith[i], refWithout[i])) continue; // not part of this petal's footprint
                        bool vis = Diff(withP[i], without[i]);
                        if (cls[i] == 2) { footOpaque++; if (vis) { visOpaque++; leak++; } }
                        else if (cls[i] == 1) { footSemi++; if (vis) visSemi++; }
                        else { footEmpty++; if (vis) visEmpty++; }
                    }
                worstLeak = Mathf.Max(worstLeak, leak);
                if (probes % 6 == 0 || probes == spots.Count - 1) parts.Add((Crop(withP, new RectInt((int)sp.x - 20, (int)sp.y - 20, 40, 40), 6, out int w, out int h), w, h));
                probes++;
            }
            _tp.gateFront.enabled = true;
            UnityEngine.Object.Destroy(bd.gameObject);
            Line($"- {probes} far petals (12 px, all 8 shapes) placed over the character; petal footprint: on fully opaque character px {footOpaque}, on semi-transparent edge px {footSemi}, on no character {footEmpty}");
            Line($"- still visible: on fully opaque px {visOpaque} (real sorting leak, must be 0; worst single petal {worstLeak}), on semi-transparent edge px {visSemi} (expected: the edge lets the petal show through), where there is no character {visEmpty} of {footEmpty} (gaps between hair / tails / limbs)");
            Metrics["far_on_opaque_footprint_px"] = footOpaque; Metrics["far_visible_on_opaque_px"] = visOpaque; Metrics["far_visible_on_semi_px"] = visSemi; Metrics["far_visible_in_gaps_px"] = visEmpty;
            Save("10_far_petal_over_character_samples_x6.png", Stack(parts, false, out int W, out int H), W, H);
            Assert.Greater(footOpaque, 200, "probes did not cover the opaque body");
            Assert.AreEqual(0, visOpaque, "a far petal is drawn over fully opaque character pixels");
            Line("- saved 10_far_petal_over_character_samples_x6.png");
        }

        // ------------------------------------------------------------------ 11. re-check: shapes 04 / 07 rotating at 12 px (far layer look)
        [UnityTest, Order(10)]
        public IEnumerator T10_Shapes04_07_Rotation_12px_DarkForest()
        {
            yield return Load();
            Line("\n## 11. Re-check (Codex review): shapes 04 and 07 rotating at 12 px with the far-layer look (opacity 0.7, tint 0.88 × 0.8), 0..358° in 2° steps (= 60°/s at 30 fps)");
            _f.settings = new SakuraLabSettings(); _f.ApplySorting();
            _f.frozenLayerLook = true;
            _tp.characterRenderer.enabled = false;
            var spots = new (string id, float x, float y)[] { ("dark_forest", 408f, 340f), ("night_sky", 1062f, 128f) };
            var rows = new List<(Color32[], int, int)>();
            foreach (var sp in spots)
            {
                foreach (int k in new[] { 3, 6, 0 }) // 04, 07, and 01 as the reference shape
                {
                    _f.ResetFieldNoPrewarm(); _f.PlaceStatic(k, sp.x, sp.y, 0f, SakuraPetalField.Far);
                    var c = ArtToScreen(sp.x, sp.y);
                    var win = new RectInt((int)c.x - 10, (int)c.y - 10, 20, 20);
                    var counts = new List<int>(); var strong = new List<int>(); var dYs = new List<float>(); var tiles = new List<(Color32[], int, int)>();
                    Color32[] without = RenderWithoutPetals();
                    float bgY = 0f; int bgN = 0;
                    for (int y = win.yMin; y < win.yMax; y++) for (int x = win.xMin; x < win.xMax; x++) { bgY += LumaOf(without[(RH - 1 - y) * RW + x]); bgN++; }
                    for (int deg = 0; deg < 360; deg += 2)
                    {
                        _f.SetFrozenRotation(deg);
                        var withP = Render();
                        int n = 0, s = 0; float sum = 0f;
                        for (int y = win.yMin; y < win.yMax; y++)
                            for (int x = win.xMin; x < win.xMax; x++)
                            {
                                int i = (RH - 1 - y) * RW + x;
                                if (!Diff(withP[i], without[i])) continue;
                                n++; float d = Mathf.Abs(LumaOf(withP[i]) - LumaOf(without[i])); sum += d; if (d > 24f) s++;
                            }
                        counts.Add(n); strong.Add(s); dYs.Add(n > 0 ? sum / n : 0f);
                        if (deg % 30 == 0) tiles.Add((Crop(withP, win, 8, out int tw, out int th), tw, th));
                        if (deg % 40 == 0) yield return null;
                    }
                    float mean = (float)counts.Average(); int min = counts.Min(), max = counts.Max();
                    float sd = Mathf.Sqrt(counts.Select(v => (v - mean) * (v - mean)).Sum() / counts.Count);
                    int maxJump = 0; for (int i = 1; i < counts.Count; i++) maxJump = Mathf.Max(maxJump, Mathf.Abs(counts[i] - counts[i - 1]));
                    int dropouts = counts.Count(v => v < 0.6f * mean);
                    Line($"- {sp.id} (background luminance {bgY / bgN:0}/255), shape {k + 1:00}: visible px min {min} / mean {mean:0.0} / max {max}, sd {sd:0.0} ({(mean > 0 ? sd / mean : 0f):P0}), max change per 2° {maxJump}, angles under 60% of the mean {dropouts}/180; clearly different px (ΔY > 24) min {strong.Min()} / mean {strong.Average():0.0}; mean ΔY {dYs.Average():0}");
                    string id = $"rot12_{sp.id}_shape{k + 1:00}";
                    Metrics[id + "_min"] = min; Metrics[id + "_mean"] = mean; Metrics[id + "_cv"] = mean > 0 ? sd / mean : 0f; Metrics[id + "_strong_min"] = strong.Min(); Metrics[id + "_strong_mean"] = (float)strong.Average(); Metrics[id + "_dY"] = dYs.Average(); Metrics[id + "_dropouts"] = dropouts;
                    if (sp.id == "night_sky") Assert.Greater(min, 0, $"shape {k + 1} disappears at some angle on the night sky");
                    rows.Add((Stack(tiles, false, out int rw, out int rh, 2), rw, rh));
                }
            }
            _f.frozenLayerLook = false; _tp.characterRenderer.enabled = true;
            Save("11_rotation_12px_far_look_forest_04_07_01__sky_04_07_01_every30deg_x8.png", Stack(rows, true, out int W, out int H), W, H);
            Line("- rows of the saved strip: dark forest 04, 07, 01, then night sky 04, 07, 01 (every 30°, ×8). Numbers are measurements; whether it reads as flicker in motion still needs the user's eyes on the video.");
        }
    }
}