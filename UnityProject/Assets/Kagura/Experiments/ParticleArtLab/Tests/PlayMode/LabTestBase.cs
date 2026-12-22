using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.Media;
#endif

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// Shared helpers for the round 3 Play Mode tests (leaf test scene, zone C): 1920x1080 off-screen renders of the scene
    /// camera, changed-pixel measurements, crops, MP4 recording and the per-class report / metrics files.
    /// The zone E test class keeps its own copy of these helpers so its round 1 / 2 results stay byte-for-byte comparable.
    /// </summary>
    public abstract class LabTestBase
    {
        protected const int RW = 1920, RH = 1080, Tol = 6;
        protected const float Dt = 1f / 30f;
        protected Camera _cam;
        protected RenderTexture _rt;
        protected Texture2D _read;
        static readonly Dictionary<Type, StringBuilder> Reports = new Dictionary<Type, StringBuilder>();
        static readonly Dictionary<Type, Dictionary<string, object>> AllMetrics = new Dictionary<Type, Dictionary<string, object>>();

        protected abstract string ReportTitle { get; }
        /// <summary>File name stem, e.g. "leaf" gives leaf_playmode_report.md and leaf_metrics.json.</summary>
        protected abstract string FileStem { get; }
        protected abstract void SetParticlesVisible(bool on);
        protected abstract void StepSim(float dt);

        protected StringBuilder Report { get { if (!Reports.TryGetValue(GetType(), out var r)) Reports[GetType()] = r = new StringBuilder(); return r; } }
        protected Dictionary<string, object> Metrics { get { if (!AllMetrics.TryGetValue(GetType(), out var m)) AllMetrics[GetType()] = m = new Dictionary<string, object>(); return m; } }

        protected static string EvidenceDir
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

        protected static bool HasGpu => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        protected void InitRender()
        {
            Time.captureFramerate = 30;
            _rt = new RenderTexture(RW, RH, 24, RenderTextureFormat.ARGB32);
            _read = new Texture2D(RW, RH, TextureFormat.RGBA32, false);
        }

        [UnityTearDown]
        public IEnumerator TearDownBase()
        {
            Time.captureFramerate = 0;
            if (_rt != null) { _rt.Release(); UnityEngine.Object.Destroy(_rt); }
            if (_read != null) UnityEngine.Object.Destroy(_read);
            File.WriteAllText(Path.Combine(EvidenceDir, FileStem + "_playmode_report.md"), "# " + ReportTitle + "\n\n" + Report);
            File.WriteAllText(Path.Combine(EvidenceDir, FileStem + "_metrics.json"), ToJson(Metrics));
            yield return null;
        }

        protected static string ToJson(Dictionary<string, object> d) =>
            "{\n" + string.Join(",\n", d.Select(kv => $"  \"{kv.Key}\": {Val(kv.Value)}")) + "\n}\n";
        protected static string Val(object v) => v switch
        {
            string s => "\"" + s.Replace("\"", "'") + "\"",
            float f => f.ToString("0.####", CultureInfo.InvariantCulture),
            double d => d.ToString("0.####", CultureInfo.InvariantCulture),
            bool b => b ? "true" : "false",
            _ => Convert.ToString(v, CultureInfo.InvariantCulture),
        };

        protected Color32[] Render()
        {
            var prev = _cam.rect;
            _cam.targetTexture = _rt; _cam.rect = new Rect(0, 0, 1, 1);
            _cam.Render();
            RenderTexture.active = _rt;
            _read.ReadPixels(new Rect(0, 0, RW, RH), 0, 0); _read.Apply(false);
            RenderTexture.active = null; _cam.targetTexture = null; _cam.rect = prev;
            return _read.GetPixels32();
        }

        protected Color32[] RenderWithoutParticles()
        {
            SetParticlesVisible(false);
            var px = Render();
            SetParticlesVisible(true);
            return px;
        }

        /// <summary>Screen px (top-left origin) of an art-space point for the 1920x1080 render.</summary>
        protected Vector2 ArtToScreen(float ax, float ay)
        {
            var w = ParticleArtLabPaths.ArtToWorld(ax, ay);
            float ortho = _cam.orthographicSize, halfW = ortho * RW / RH;
            var c = _cam.transform.position;
            return new Vector2((w.x - (c.x - halfW)) / (2f * halfW) * RW, (c.y + ortho - w.y) / (2f * ortho) * RH);
        }

        protected Vector2 ScreenToArt(float sx, float sy) => new Vector2(sx / RW * ParticleArtLabPaths.ArtW, sy / RH * ParticleArtLabPaths.ArtH);

        protected static int Idx(int x, int yTop) => (RH - 1 - yTop) * RW + x;

        protected static bool Diff(Color32 a, Color32 b) => Mathf.Abs(a.r - b.r) > Tol || Mathf.Abs(a.g - b.g) > Tol || Mathf.Abs(a.b - b.b) > Tol;

        /// <summary>Changed-pixel bbox (top-left coords) inside a window.</summary>
        protected static RectInt ChangedBox(Color32[] a, Color32[] b, RectInt win, out int count)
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
        protected static Color32[] Crop(Color32[] src, RectInt r, int zoom, out int w, out int h)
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

        protected static Color32[] Stack(List<(Color32[] px, int w, int h)> parts, bool vertical, out int W, out int H, int gap = 8)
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

        protected static void Save(string name, Color32[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px); t.Apply(false);
            File.WriteAllBytes(Path.Combine(EvidenceDir, name), t.EncodeToPNG());
            UnityEngine.Object.Destroy(t);
        }

        protected void SaveFull(string name, Color32[] px) => Save(name, px, RW, RH);

        protected void Line(string s) { Report.AppendLine(s); Debug.Log("[KAGURA][ParticleArtLab] " + s); }

#if UNITY_EDITOR
        protected sealed class Clip : IDisposable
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
        protected IEnumerator Run(float seconds, string mp4 = null, Action<int> perFrame = null)
        {
#if UNITY_EDITOR
            Clip clip = mp4 != null ? new Clip(Path.Combine(EvidenceDir, mp4), RW, RH) : null;
#endif
            int n = Mathf.RoundToInt(seconds * 30f);
            for (int i = 0; i < n; i++)
            {
                StepSim(Dt);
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

        protected void Prewarm(float seconds) { for (int i = 0, n = Mathf.RoundToInt(seconds * 30f); i < n; i++) StepSim(Dt); }

        protected static Color32[] Downscale(Color32[] src, int w, int h, int f, out int ow, out int oh)
        {
            ow = w / f; oh = h / f;
            var o = new Color32[ow * oh];
            for (int y = 0; y < oh; y++) for (int x = 0; x < ow; x++) o[y * ow + x] = src[(y * f) * w + x * f];
            return o;
        }

        /// <summary>Changed-pixel set (with vs without) inside a window, as indices into the render buffer.</summary>
        protected static List<int> ChangedSet(Color32[] a, Color32[] b, RectInt win)
        {
            var list = new List<int>();
            for (int y = win.yMin; y < win.yMax; y++)
                for (int x = win.xMin; x < win.xMax; x++)
                {
                    if (x < 0 || y < 0 || x >= RW || y >= RH) continue;
                    int i = Idx(x, y);
                    if (Diff(a[i], b[i])) list.Add(i);
                }
            return list;
        }

        protected static float Luma(Color32 c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
    }
}
