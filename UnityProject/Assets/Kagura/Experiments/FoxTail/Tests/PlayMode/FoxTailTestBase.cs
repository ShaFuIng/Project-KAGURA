using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Kagura.Experiments.HiFiIdle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.FoxTail.Tests
{
    /// <summary>Shared set-up: the fox tail scene rendered 1:1 (source texel = render pixel), manual ticking, no user presets.</summary>
    public abstract class FoxTailTestBase
    {
        protected const int N = FoxTailPaths.Size;
        protected HiFiIdleController _ctrl;
        protected HiFiIdleView _view;
        protected HiFiIdleCliteController _clite;
        protected HiFiIdleExpressionController _expr;
        protected FoxTailController _fox;
        protected Camera _cam;
        protected static string TempPreset;

        protected static string EvidenceDir
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_FOX_EVIDENCE_DIR");
                var dir = !string.IsNullOrEmpty(env) ? env : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "Unity", "Experiments", "FoxTail"));
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        protected bool HasGpu => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            // never read or write the user's fox preset in tests
            TempPreset = Path.Combine(Application.temporaryCachePath, "fox_tail_preset_test.json");
            if (File.Exists(TempPreset)) File.Delete(TempPreset);
            FoxTailController.PresetPathOverride = TempPreset;
            // poses: the defaults (Codex A / B) whatever the user saved
            FoxTailController.PosesPathOverride = Path.Combine(Application.temporaryCachePath, "fox_tail_poses_test_none.json");
            if (File.Exists(FoxTailController.PosesPathOverride)) File.Delete(FoxTailController.PosesPathOverride);
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(FoxTailPaths.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only");
#endif
            for (int i = 0; i < 3; i++) yield return null;
            _ctrl = UnityEngine.Object.FindFirstObjectByType<HiFiIdleController>();
            _view = UnityEngine.Object.FindFirstObjectByType<HiFiIdleView>();
            _clite = UnityEngine.Object.FindFirstObjectByType<HiFiIdleCliteController>();
            _expr = UnityEngine.Object.FindFirstObjectByType<HiFiIdleExpressionController>();
            _fox = UnityEngine.Object.FindFirstObjectByType<FoxTailController>();
            _cam = Camera.main;
            Assert.IsNotNull(_fox, "FoxTailController missing");
            _ctrl.autoUpdate = false; _ctrl.usePreset = false;
            _ctrl.settings = IdleSettings.Default; _ctrl.NotifyChanged();
            if (_clite != null) { _clite.usePreset = false; _clite.settings = new CliteSettings(); }
            if (_expr != null) { _expr.usePreset = false; _expr.settings = new ExpressionSettings(); _expr.SetNaturalBlink(false); _expr.StopSpirit(); _expr.ClearForce(); }
            _fox.usePreset = false;
            _fox.ResetAll();
            _fox.global.activeMoves = false; // deterministic unless a test turns the flicks on
            _fox.global.ensemble = false;    // phase-1 tests check the independent swing; FoxTailEnsembleTests turn it on
            _fox.global.nineV005 = false; _fox.global.nineV007 = false;    // the baked v005 motion has its own tests (FoxTailNineV005Tests)
            // C-lite as the user would see it in Legacy = default settings (on); the fox modes switch it off.
            _fox.SetMode(FoxViewMode.Legacy);
            if (_clite != null) _clite.SetLayers(true);
            _fox.SetMode(FoxViewMode.MainTail);
            _fox.RestartMotion();
            _fox.SnapToTargets();
            _view.Mode = CompareMode.Animated;
            Frame1to1();
            _ctrl.RestartMotion();
            _ctrl.Tick(0f);
            yield return null; // meshes built
            _fox.SnapToTargets();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            FoxTailController.PresetPathOverride = null;
            FoxTailController.PosesPathOverride = null;
            yield return null;
        }

        protected void Frame1to1()
        {
            _cam.orthographicSize = N / (2f * HiFiIdlePaths.PixelsPerUnit);
            _cam.transform.position = new Vector3(0f, 0f, -10f);
        }

        /// <summary>Advance the idle by dt (HiFi sim + tails), then refresh the tails (snapped smoothing).</summary>
        protected void Step(float dt)
        {
            _ctrl.Tick(dt);
            _fox.Refresh(dt);
        }

        protected Color32[] Render(int w = N, int h = N)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var prevT = _cam.targetTexture; var prevA = RenderTexture.active;
            try
            {
                _cam.targetTexture = rt; _view.Apply(); _fox.Refresh(0f); _cam.Render();
                return Read(rt, w, h);
            }
            finally { _cam.targetTexture = prevT; RenderTexture.active = prevA; RenderTexture.ReleaseTemporary(rt); }
        }

        /// <summary>Render only the given plain sprites (Sprite-Lit-Default) at the character root: the static baselines.</summary>
        protected Color32[] RenderReference(params (Sprite sprite, int order)[] layers)
        {
            var lit = _view.original.sharedMaterial;
            var all = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            var was = new bool[all.Length];
            for (int i = 0; i < all.Length; i++) { was[i] = all[i].enabled; all[i].enabled = false; }
            var temp = new List<GameObject>();
            foreach (var (sprite, order) in layers)
            {
                var go = new GameObject("Ref_" + sprite.name);
                go.transform.SetParent(_fox.characterRoot, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sprite; sr.sortingOrder = order; sr.sharedMaterial = lit;
                temp.Add(go);
            }
            var rt = RenderTexture.GetTemporary(N, N, 24, RenderTextureFormat.ARGB32);
            var prevT = _cam.targetTexture; var prevA = RenderTexture.active;
            try { _cam.targetTexture = rt; _cam.Render(); return Read(rt, N, N); }
            finally
            {
                _cam.targetTexture = prevT; RenderTexture.active = prevA; RenderTexture.ReleaseTemporary(rt);
                foreach (var go in temp) UnityEngine.Object.DestroyImmediate(go);
                for (int i = 0; i < all.Length; i++) if (all[i] != null) all[i].enabled = was[i];
            }
        }

        protected static Color32[] Read(RenderTexture rt, int w, int h)
        {
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            var px = tex.GetPixels32(); UnityEngine.Object.Destroy(tex); return px;
        }

        protected static Sprite LoadSprite(string path)
        {
#if UNITY_EDITOR
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
#else
            return null;
#endif
        }

        protected static int Diff(Color32[] a, Color32[] b, int tol, Func<int, bool> include = null)
        {
            int n = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (include != null && !include(i)) continue;
                if (Mathf.Abs(a[i].r - b[i].r) > tol || Mathf.Abs(a[i].g - b[i].g) > tol || Mathf.Abs(a[i].b - b[i].b) > tol) n++;
            }
            return n;
        }

        protected static int MaxDiff(Color32[] a, Color32[] b, Func<int, bool> include = null)
        {
            int m = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (include != null && !include(i)) continue;
                m = Mathf.Max(m, Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b));
            }
            return m;
        }

        /// <summary>Top-left bbox of the pixels that differ by more than tol.</summary>
        protected static string Where(Color32[] a, Color32[] b, int tol, Func<int, bool> include = null)
        {
            int x0 = N, y0 = N, x1 = -1, y1 = -1;
            for (int i = 0; i < a.Length; i++)
            {
                if (include != null && !include(i)) continue;
                int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b));
                if (d <= tol) continue;
                int x = i % N, y = N - 1 - i / N;
                x0 = Mathf.Min(x0, x); y0 = Mathf.Min(y0, y); x1 = Mathf.Max(x1, x); y1 = Mathf.Max(y1, y);
            }
            return x1 < 0 ? "none" : $"bbox top-left x {x0}-{x1}, y {y0}-{y1}";
        }

        protected static int TopY(int i) => N - 1 - i / N;

        protected static void SavePng(string name, Color32[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px); t.Apply();
            File.WriteAllBytes(Path.Combine(EvidenceDir, name), t.EncodeToPNG());
            UnityEngine.Object.Destroy(t);
        }

        /// <summary>Crop (top-left rect) and integer upscale of a 1:1 render.</summary>
        protected static Color32[] Crop(Color32[] src, RectInt r, int s, out int w, out int h)
        {
            w = r.width * s; h = r.height * s;
            var o = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int sx = r.x + x / s, syTop = r.y + (h - 1 - y) / s;
                o[y * w + x] = src[(N - 1 - syTop) * N + sx];
            }
            return o;
        }

        protected static Color32[] SideBySide(Color32[] a, Color32[] b, int w, int h)
        {
            var o = new Color32[w * 2 * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) { o[y * w * 2 + x] = a[y * w + x]; o[y * w * 2 + w + x] = b[y * w + x]; }
            return o;
        }

        protected static void AppendReport(string file, string title, StringBuilder sb)
        {
            if (sb.Length == 0) return;
            var path = Path.Combine(EvidenceDir, file);
            if (!File.Exists(path)) File.WriteAllText(path, "# " + title + " (PlayMode, generated)\n\n");
            File.AppendAllText(path, sb.ToString());
            sb.Clear();
        }
    }
}
