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
using UnityEditor.Media;
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.HiFiIdle.Tests
{
    /// <summary>
    /// C-lite v004 review recordings (only when KAGURA_CLITE_REC_DIR is set). Fixed time step, H.264.
    /// Left/right comparisons run two simulations from the same start: V2 single-mesh tassels vs the
    /// C-lite layers (body motion is identical, only the four tassels differ). Natural blink on (seed fixed),
    /// v005 with the approved D head/shoulder 1.0x in the performance clip. Body preset: the user's saved preset.
    /// </summary>
    public class HiFiIdleCliteRecordingTests
    {
        const int N = HiFiIdlePaths.SourceSize;
        static readonly RectInt Waist = new RectInt(540, 530, 240, 260);   // top-left px: all four tassels
        static readonly RectInt Detail = new RectInt(586, 600, 180, 176);  // 34 + 35
        static readonly RectInt Upper = new RectInt(176, 0, 912, 800);

        HiFiIdleController _ctrl; HiFiIdleView _view; HiFiIdleCliteController _clite; HiFiIdleExpressionController _expr; Camera _cam;
        RenderTexture _rt, _rtGame; Texture2D _read, _readGame;
        readonly Dictionary<string, (MediaEncoder enc, Texture2D tex)> _enc = new Dictionary<string, (MediaEncoder, Texture2D)>();
        string _dir;
        readonly StringBuilder _log = new StringBuilder();

        static Color32[] CropScale(Color32[] src, int srcW, int srcH, RectInt tl, int scale)
        {
            int w = tl.width * scale, h = tl.height * scale;
            var o = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                int sy = srcH - 1 - (tl.y + (h - 1 - y) / scale);
                for (int x = 0; x < w; x++) o[y * w + x] = src[sy * srcW + tl.x + x / scale];
            }
            return o;
        }

        static Color32[] Side(params (Color32[] px, int w, int h)[] parts)
        {
            int H = parts[0].h, W = 0; foreach (var p in parts) W += p.w;
            var o = new Color32[W * H]; int ox = 0;
            foreach (var p in parts) { for (int y = 0; y < H; y++) Array.Copy(p.px, y * p.w, o, y * W + ox, p.w); ox += p.w; }
            return o;
        }

        void Put(string name, Color32[] px, int w, int h, int fps)
        {
#if UNITY_EDITOR
            string key = $"{name}_{fps}fps";
            if (!_enc.TryGetValue(key, out var e))
            {
                var attr = new VideoTrackAttributes { frameRate = new MediaRational(fps), width = (uint)w, height = (uint)h, includeAlpha = false, bitRateMode = UnityEditor.VideoBitrateMode.High };
                e = (new MediaEncoder(Path.Combine(_dir, key + ".mp4"), attr), new Texture2D(w, h, TextureFormat.RGBA32, false));
                _enc[key] = e;
            }
            e.tex.SetPixels32(px); e.tex.Apply(false); e.enc.AddFrame(e.tex);
#endif
        }

        void CloseAll() { foreach (var kv in _enc) { kv.Value.enc.Dispose(); UnityEngine.Object.Destroy(kv.Value.tex); } _enc.Clear(); }

        Color32[] Render1to1()
        {
            _cam.orthographicSize = N / (2f * HiFiIdlePaths.PixelsPerUnit); _cam.transform.position = new Vector3(0f, 0f, -10f);
            _cam.targetTexture = _rt; _view.Apply(); _cam.Render();
            RenderTexture.active = _rt; _read.ReadPixels(new Rect(0, 0, N, N), 0, 0); _read.Apply(false);
            RenderTexture.active = null; _cam.targetTexture = null;
            return _read.GetPixels32();
        }

        Color32[] RenderGame()
        {
            _cam.orthographicSize = 6.7f; _cam.transform.position = new Vector3(0f, 0f, -10f);
            _cam.targetTexture = _rtGame; _view.Apply(); _cam.Render();
            RenderTexture.active = _rtGame; _readGame.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); _readGame.Apply(false);
            RenderTexture.active = null; _cam.targetTexture = null;
            return _readGame.GetPixels32();
        }

        /// <summary>Render the V2 look (single mesh, F01, V2 mask) from another simulation without touching the main one.</summary>
        Color32[] RenderV2(HiFiIdleSimulation simOff)
        {
            _ctrl.PushGlobalsFrom(simOff);
            _clite.settings.layersOn = false; _clite.bodyMesh.UseAlternate(null);
            var px = Render1to1();
            _clite.settings.layersOn = true; _clite.bodyMesh.UseAlternate(_clite.baseSprite);
            _ctrl.PushGlobals();
            return px;
        }

        IEnumerator Setup()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(HiFiIdlePaths.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#endif
            for (int i = 0; i < 3; i++) yield return null;
            _ctrl = UnityEngine.Object.FindFirstObjectByType<HiFiIdleController>();
            _view = UnityEngine.Object.FindFirstObjectByType<HiFiIdleView>();
            _clite = UnityEngine.Object.FindFirstObjectByType<HiFiIdleCliteController>();
            _expr = UnityEngine.Object.FindFirstObjectByType<HiFiIdleExpressionController>();
            _cam = Camera.main;
            _ctrl.autoUpdate = false; _ctrl.usePreset = false;
            var presetPath = Environment.GetEnvironmentVariable("KAGURA_CLITE_REC_PRESET");
            if (string.IsNullOrEmpty(presetPath)) presetPath = HiFiIdleController.PresetPath;
            _ctrl.settings = File.Exists(presetPath) ? JsonUtility.FromJson<IdleSettings>(File.ReadAllText(presetPath)) : IdleSettings.Default;
            _ctrl.NotifyChanged();
            _clite.usePreset = false; _clite.settings = new CliteSettings(); _clite.SetLayers(true);
            _expr.usePreset = false; _expr.settings = new ExpressionSettings(); _expr.ClearForce(); _expr.StopSpirit();
            _expr.Blink.Reseed(20261216); _expr.SetNaturalBlink(false); _expr.SetNaturalBlink(true);
            _view.Mode = CompareMode.Animated;
            _rt = new RenderTexture(N, N, 24, RenderTextureFormat.ARGB32);
            _rtGame = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            _read = new Texture2D(N, N, TextureFormat.RGBA32, false);
            _readGame = new Texture2D(1920, 1080, TextureFormat.RGBA32, false);
            _log.AppendLine($"- Body preset: {Path.GetFileName(presetPath)} (wind {_ctrl.settings.wind}, breath {_ctrl.settings.breathBpm} bpm); C-lite defaults (swing 1, speed 1, cap 3 px, phase 1); blink B seed 20261216; v005 head/shoulder D 1.0x");
        }

        [UnityTest, Timeout(7200000)] public IEnumerator Record_Clite_30fps() => Record(30);
        [UnityTest, Timeout(7200000)] public IEnumerator Record_Clite_60fps() => Record(60);

        IEnumerator Record(int fps)
        {
            _dir = Environment.GetEnvironmentVariable("KAGURA_CLITE_REC_DIR");
            if (string.IsNullOrEmpty(_dir)) { Assert.Ignore("KAGURA_CLITE_REC_DIR not set"); yield break; }
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { Assert.Ignore("No GPU"); yield break; }
            Directory.CreateDirectory(_dir); _log.Clear(); _log.AppendLine($"## {fps} fps");
            yield return Setup();
            float dt = 1f / fps; bool all = fps == 30;
            var simOff = new HiFiIdleSimulation(JsonUtility.FromJson<RigBaked>(_ctrl.bakedRig.text));

            // ---- idle 24 s: V2 tassels (left) vs C-lite layers (right) -------------------------------
            _ctrl.RestartMotion();
            _clite.ApplyTo(_ctrl.Simulation);
            for (int f = 0; f < fps * 24; f++)
            {
                var on = Render1to1();
                var off = RenderV2(simOff);
                Put("T_waist_2x_V2left_Clite_right", Side((CropScale(off, N, N, Waist, 2), 480, 520), (CropScale(on, N, N, Waist, 2), 480, 520)), 960, 520, fps);
                Put("T_detail_4x_Clite", CropScale(on, N, N, Detail, 4), Detail.width * 4, Detail.height * 4, fps);
                if (all)
                {
                    Put("T_upper_1x_V2left_Clite_right", Side((CropScale(off, N, N, Upper, 1), 912, 800), (CropScale(on, N, N, Upper, 1), 912, 800)), 1824, 800, fps);
                    Put("T_full_1x_Clite", on, N, N, fps);
                    Put("T_game1080p_Clite", RenderGame(), 1920, 1080, fps);
                }
                _ctrl.Tick(dt);
                simOff.ExtraHead = _ctrl.Simulation.ExtraHead; simOff.ExtraShoulder = _ctrl.Simulation.ExtraShoulder;
                simOff.Step(dt, _ctrl.Breath, _ctrl.settings);
                if (f % 30 == 0) yield return null;
            }
            _log.AppendLine($"- {fps} fps idle 24 s recorded (V2 left / C-lite right; detail 4x; " + (all ? "upper 1x, full 1x, game 1080p)" : "waist and detail only)"));

            // ---- v005 with D head/shoulder 1.0x and the tassel layers: 1.5 s before, 6.7 s, 3 s after ---
            if (all)
            {
                int total = Mathf.RoundToInt(fps * 11.2f), playAt = Mathf.RoundToInt(fps * 1.5f);
                for (int f = 0; f < total; f++)
                {
                    if (f == playAt) _expr.PlaySpirit();
                    var on = Render1to1();
                    Put("T_v005_D_upper_1x_Clite", CropScale(on, N, N, Upper, 1), 912, 800, fps);
                    Put("T_v005_D_game1080p_Clite", RenderGame(), 1920, 1080, fps);
                    _ctrl.Tick(dt);
                    if (f % 30 == 0) yield return null;
                }
                _log.AppendLine($"- {fps} fps v005 + D 1.0x + C-lite layers, 11.2 s (triggered at 1.5 s)");
            }
            CloseAll(); _rt.Release(); _rtGame.Release();
            File.AppendAllText(Path.Combine(_dir, "recording_log.md"), _log.ToString());
        }
    }
}
