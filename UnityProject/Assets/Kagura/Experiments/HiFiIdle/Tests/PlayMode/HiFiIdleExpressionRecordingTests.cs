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
    /// V3 review recordings (only when KAGURA_EXPR_REC_DIR is set). Fixed time step, Unity MediaEncoder (H.264).
    ///   idle   : A = approved V2 idle, B = V2 + natural blink (speed B, fixed seed), 24 s, 30 and 60 fps.
    ///   spirit : C = V2 + manual v005 (pure), D = C + head/shoulder candidate (amp 1), 1.5 s before,
    ///            6.7 s performance, 3 s after; both from the same body state (two simulations).
    ///   blink  : blink speed A | B | C side by side (forced from three schedulers), 30 and 60 fps.
    /// Views: face 4x, head 2x, upper body 1x, full 1x (1254), game view 1920x1080 (Full framing), side-by-sides.
    /// Body preset: KAGURA_EXPR_REC_PRESET or the user's saved preset.
    /// </summary>
    public class HiFiIdleExpressionRecordingTests
    {
        const int N = HiFiIdlePaths.SourceSize;
        static readonly RectInt Face = new RectInt(600, 170, 130, 90);    // top-left px
        static readonly RectInt HeadR = new RectInt(400, 0, 448, 352);
        static readonly RectInt Upper = new RectInt(176, 0, 912, 712);

        HiFiIdleController _ctrl; HiFiIdleView _view; HiFiIdleExpressionController _expr; Camera _cam;
        RenderTexture _rt, _rtGame;
        Texture2D _read, _readGame;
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

        static Color32[] Half(Color32[] src, int w, int h, out int ow, out int oh)
        {
            ow = (w / 2) & ~1; oh = (h / 2) & ~1;
            var o = new Color32[ow * oh];
            for (int y = 0; y < oh; y++) for (int x = 0; x < ow; x++) o[y * ow + x] = src[(2 * y) * w + 2 * x];
            return o;
        }

        static Color32[] Side(params (Color32[] px, int w, int h)[] parts)
        {
            int H = parts[0].h, W = 0; foreach (var p in parts) W += p.w;
            var o = new Color32[W * H];
            int ox = 0;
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
            e.tex.SetPixels32(px); e.tex.Apply(false);
            e.enc.AddFrame(e.tex);
#endif
        }

        void CloseAll()
        {
            foreach (var kv in _enc) { kv.Value.enc.Dispose(); UnityEngine.Object.Destroy(kv.Value.tex); }
            _enc.Clear();
        }

        Color32[] Render1to1()
        {
            _cam.orthographicSize = N / (2f * HiFiIdlePaths.PixelsPerUnit);
            _cam.transform.position = new Vector3(0f, 0f, -10f);
            _cam.targetTexture = _rt; _view.Apply(); _cam.Render();
            RenderTexture.active = _rt; _read.ReadPixels(new Rect(0, 0, N, N), 0, 0); _read.Apply(false);
            RenderTexture.active = null; _cam.targetTexture = null;
            return _read.GetPixels32();
        }

        Color32[] RenderGame()
        {
            _cam.orthographicSize = 6.7f; // the scene's Full framing at 1080p
            _cam.transform.position = new Vector3(0f, 0f, -10f);
            _cam.targetTexture = _rtGame; _view.Apply(); _cam.Render();
            RenderTexture.active = _rtGame; _readGame.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); _readGame.Apply(false);
            RenderTexture.active = null; _cam.targetTexture = null;
            return _readGame.GetPixels32();
        }

        void Views(string tag, Color32[] full, int fps, bool all)
        {
            Put(tag + "_face_4x", CropScale(full, N, N, Face, 4), Face.width * 4, Face.height * 4, fps);
            if (!all) return;
            Put(tag + "_head_2x", CropScale(full, N, N, HeadR, 2), HeadR.width * 2, HeadR.height * 2, fps);
            Put(tag + "_upper_1x", CropScale(full, N, N, Upper, 1), Upper.width, Upper.height, fps);
            Put(tag + "_full_1x", full, N, N, fps);
        }

        IEnumerator Setup()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(HiFiIdlePaths.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#endif
            for (int i = 0; i < 3; i++) yield return null;
            _ctrl = UnityEngine.Object.FindFirstObjectByType<HiFiIdleController>();
            _view = UnityEngine.Object.FindFirstObjectByType<HiFiIdleView>();
            _expr = UnityEngine.Object.FindFirstObjectByType<HiFiIdleExpressionController>();
            _cam = Camera.main;
            _ctrl.autoUpdate = false; _ctrl.usePreset = false;
            var presetPath = Environment.GetEnvironmentVariable("KAGURA_EXPR_REC_PRESET");
            if (string.IsNullOrEmpty(presetPath)) presetPath = HiFiIdleController.PresetPath;
            _ctrl.settings = File.Exists(presetPath) ? JsonUtility.FromJson<IdleSettings>(File.ReadAllText(presetPath)) : IdleSettings.Default;
            _ctrl.NotifyChanged(); _ctrl.RestartMotion();
            _log.AppendLine($"- Body preset: {presetPath} (loopSync {_ctrl.settings.loopSync}, breath {_ctrl.settings.breathBpm} bpm)");
            _expr.usePreset = false; _expr.settings = new ExpressionSettings(); _expr.ClearForce(); _expr.StopSpirit();
            _view.Mode = CompareMode.Animated;
            _rt = new RenderTexture(N, N, 24, RenderTextureFormat.ARGB32);
            _rtGame = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            _read = new Texture2D(N, N, TextureFormat.RGBA32, false);
            _readGame = new Texture2D(1920, 1080, TextureFormat.RGBA32, false);
        }

        void Teardown()
        {
            CloseAll();
            _rt.Release(); _rtGame.Release();
            File.AppendAllText(Path.Combine(_dir, "recording_log.md"), _log.ToString());
        }

        [UnityTest, Timeout(7200000)]
        public IEnumerator Record_V3_Expressions_30fps() => Record(30);

        [UnityTest, Timeout(7200000)]
        public IEnumerator Record_V3_Expressions_60fps() => Record(60);

        IEnumerator Record(int onlyFps)
        {
            _dir = Environment.GetEnvironmentVariable("KAGURA_EXPR_REC_DIR");
            if (string.IsNullOrEmpty(_dir)) { Assert.Ignore("KAGURA_EXPR_REC_DIR not set"); yield break; }
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { Assert.Ignore("No GPU"); yield break; }
            Directory.CreateDirectory(_dir);
            yield return Setup();
            _log.AppendLine($"# EXP-HIFI-IDLE V3 recording log, {onlyFps} fps (generated)\n");

            foreach (int fps in new[] { onlyFps })
            {
                float dt = 1f / fps;
                bool all = fps == 30;

                // ---- idle: A (V2) vs B (V2 + natural blink B) -----------------------------------------
                _ctrl.RestartMotion();
                _expr.ResetExpression(); _expr.usePreset = false; _expr.settings = new ExpressionSettings();
                _expr.Blink.Reseed(20261216); _expr.SetNaturalBlink(false); _expr.SetNaturalBlink(true);
                for (int i = 0; i < fps * 2; i++) _ctrl.Tick(dt); // settle
                int blinkStart = _expr.Blink.BlinksStarted;
                for (int f = 0; f < fps * 24; f++)
                {
                    _expr.showExpressions = false; var a = Render1to1();
                    _expr.showExpressions = true; var b = Render1to1();
                    Views("B_idle_blinkB", b, fps, all);
                    var fa = CropScale(a, N, N, Face, 4); var fb = CropScale(b, N, N, Face, 4);
                    Put("AB_idle_face_4x", Side((fa, 520, 360), (fb, 520, 360)), 1040, 360, fps);
                    if (all)
                    {
                        Views("A_idle_v2", a, fps, true);
                        var ha = Half(a, N, N, out int hw, out int hh); var hb = Half(b, N, N, out _, out _);
                        Put("AB_idle_full_05x", Side((ha, hw, hh), (hb, hw, hh)), 2 * hw, hh, fps);
                        Put("B_idle_blinkB_game1080p", RenderGame(), 1920, 1080, fps);
                    }
                    _ctrl.Tick(dt);
                    if (f % 30 == 0) yield return null;
                }
                _log.AppendLine($"- {fps} fps idle 24 s: {_expr.Blink.BlinksStarted - blinkStart} natural blinks (speed B, seed 20261216), doubles so far {_expr.Blink.DoublesStarted}");

                // ---- spirit: C (pure) vs D (+ head / shoulder candidate) ---------------------------------
                _ctrl.RestartMotion();
                _expr.settings = new ExpressionSettings { headMotion = false, shoulderMotion = false }; /* C = pure expression */ _expr.Blink.Reseed(7); _expr.SetNaturalBlink(false); _expr.SetNaturalBlink(true);
                var simD = new HiFiIdleSimulation(JsonUtility.FromJson<RigBaked>(_ctrl.bakedRig.text));
                var dSettings = new ExpressionSettings { headMotion = true, shoulderMotion = true };
                for (int i = 0; i < fps * 2; i++) { _ctrl.Tick(dt); simD.Step(dt, _ctrl.Breath, _ctrl.settings); }
                int total = Mathf.RoundToInt(fps * (1.5f + 6.7f + 3.0f));
                int playAt = Mathf.RoundToInt(fps * 1.5f), endFrame = -1;
                for (int f = 0; f < total; f++)
                {
                    if (f == playAt) _expr.PlaySpirit();
                    _ctrl.PushGlobalsFrom(_ctrl.Simulation); var c = Render1to1();
                    _ctrl.PushGlobalsFrom(simD); var d = Render1to1();
                    var dGame = all ? RenderGame() : null;
                    _ctrl.PushGlobals();
                    Views("C_v005_pure", c, fps, all);
                    Views("D_v005_headshoulder", d, fps, all);
                    Put("CD_v005_face_4x", Side((CropScale(c, N, N, Face, 4), 520, 360), (CropScale(d, N, N, Face, 4), 520, 360)), 1040, 360, fps);
                    if (all)
                    {
                        Put("CD_v005_head_2x", Side((CropScale(c, N, N, HeadR, 2), 896, 704), (CropScale(d, N, N, HeadR, 2), 896, 704)), 1792, 704, fps);
                        Put("CD_v005_upper_1x", Side((CropScale(c, N, N, Upper, 1), 912, 712), (CropScale(d, N, N, Upper, 1), 912, 712)), 1824, 712, fps);
                        Put("D_v005_headshoulder_game1080p", dGame, 1920, 1080, fps);
                    }
                    bool active = _expr.Spirit.Current != SpiritPlayer.State.Idle;
                    float ms = _expr.Spirit.ElapsedMs;
                    _ctrl.Tick(dt);
                    // D follows the same performance time with the candidate head / shoulder motion
                    simD.ExtraHead = active ? new Vector2(0f, SpiritMotion.HeadY(ms) * dSettings.headMotionAmplitude) : Vector2.zero;
                    simD.ExtraShoulder = active ? new Vector2(0f, SpiritMotion.ShoulderY(ms) * dSettings.shoulderMotionAmplitude) : Vector2.zero;
                    simD.Step(dt, _ctrl.Breath, _ctrl.settings);
                    if (endFrame < 0 && f > playAt && _expr.Spirit.Current == SpiritPlayer.State.Idle) endFrame = f;
                    if (f % 30 == 0) yield return null;
                }
                _log.AppendLine($"- {fps} fps v005: triggered at frame {playAt} ({playAt * dt:0.000} s), back to idle after {(endFrame - playAt) * dt * 1000f:0} ms; natural blink resumed with a new interval ({_expr.Blink.Current})");

                // ---- blink speed comparison A | B | C (forced from three schedulers) ------------------------
                _ctrl.RestartMotion();
                _expr.SetNaturalBlink(false);
                var spec = _expr.Data.blinkSpec;
                var sch = new[] { new BlinkScheduler(spec, 1), new BlinkScheduler(spec, 1), new BlinkScheduler(spec, 1) };
                var st = new[] { new ExpressionSettings { blinkSpeed = BlinkSpeed.A }, new ExpressionSettings { blinkSpeed = BlinkSpeed.B }, new ExpressionSettings { blinkSpeed = BlinkSpeed.C } };
                int frames = fps * 5;
                for (int f = 0; f < frames; f++)
                {
                    float t = f * dt;
                    foreach (float at in new[] { 0.5f, 2.0f, 3.5f })
                        if (t <= at && at < t + dt) for (int k = 0; k < 3; k++) sch[k].BlinkNow(st[k]);
                    var faces = new (Color32[], int, int)[3];
                    for (int k = 0; k < 3; k++)
                    {
                        var n = sch[k].CurrentStateName();
                        if (n == null) _expr.ClearForce(); else _expr.ForceFrame(_expr.Data.blink, _expr.Data.blink.FrameIndex(n));
                        faces[k] = (CropScale(Render1to1(), N, N, Face, 4), 520, 360);
                    }
                    Put("blink_speed_ABC_face_4x", Side(faces), 1560, 360, fps);
                    for (int k = 0; k < 3; k++) sch[k].Tick(dt, st[k]);
                    _ctrl.Tick(dt);
                    if (f % 30 == 0) yield return null;
                }
                _expr.ClearForce();
                _log.AppendLine($"- {fps} fps blink speeds: A 220 ms, B 350 ms, C 480 ms, triggered at 0.5 / 2.0 / 3.5 s (left A, middle B, right C)");
            }
            Teardown();
        }
    }
}
