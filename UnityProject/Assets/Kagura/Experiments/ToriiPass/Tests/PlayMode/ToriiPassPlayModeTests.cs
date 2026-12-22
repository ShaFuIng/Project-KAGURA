using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Kagura.Experiments.HiFiIdle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.ToriiPass.Tests
{
    /// <summary>
    /// T05 torii pass-through in Play Mode. Renders the 544x306 canvas at 1x (1 render px = 1 canvas px) with layers
    /// toggled inside one frame, so every comparison sees the same character pose:
    ///   full / noFront / noChar / noChar+noFront.
    /// frontPx = pixels gate_front changes; charPx = pixels the character changes; overlap = both.
    /// Runs once per gate art version. v005 renders at 3x (1632x918) so 1 render px = 1 art px; world, camera and
    /// character are identical, all station coordinates stay in v004 canvas units (x3 for v005 art px).
    /// Evidence: KAGURA_TORII_EVIDENCE/{set} (default ../Evidence/ClaudeCode/T05/torii_pass_v005/{set}).
    /// </summary>
    [TestFixture("v004")]
    [TestFixture("v005")]
    public class ToriiPassPlayModeTests : InputTestFixture
    {
        const int W = ToriiPassPaths.CanvasW, H = ToriiPassPaths.CanvasH;
        const int Tol = 3; // per-channel tolerance (0..255)
        readonly GateSet _set;
        readonly int S, RW, RH;
        ToriiPassController _tp;
        HiFiIdleController _idle;
        Keyboard _kb;
        readonly StringBuilder Report = new StringBuilder();

        public ToriiPassPlayModeTests(string setId)
        {
            _set = ToriiPassPaths.Find(setId);
            S = _set.Scale; RW = W * S; RH = H * S;
        }

        string EvidenceDir
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_TORII_EVIDENCE");
                var dir = Path.Combine(!string.IsNullOrEmpty(env) ? env
                    : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "ClaudeCode", "T05", "torii_pass_v005")), _set.Id);
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        IEnumerator Load()
        {
#if UNITY_EDITOR
            _kb = InputSystem.AddDevice<Keyboard>();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(_set.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null; yield return null;
            _tp = UnityEngine.Object.FindFirstObjectByType<ToriiPassController>();
            _idle = UnityEngine.Object.FindFirstObjectByType<HiFiIdleController>();
            Assert.IsNotNull(_tp, "ToriiPassController missing");
            Assert.IsNotNull(_idle, "HiFi Idle character missing");
            _tp.showPanel = false;
#else
            Assert.Ignore("Editor only"); yield break;
#endif
        }

        Color32[] Render() => Render(RW, RH);

        Color32[] Render(int w, int h)
        {
            var cam = _tp.cam;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var prevRect = cam.rect;
            try
            {
                cam.targetTexture = rt; cam.rect = new Rect(0, 0, 1, 1);
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                var px = tex.GetPixels32();
                UnityEngine.Object.Destroy(tex);
                return px;
            }
            finally { cam.targetTexture = null; cam.rect = prevRect; RenderTexture.active = null; RenderTexture.ReleaseTemporary(rt); }
        }

        void SavePng(Color32[] px, int w, int h, string name)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px); tex.Apply();
            File.WriteAllBytes(Path.Combine(EvidenceDir, name), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
        }

        static bool Diff(Color32 a, Color32 b) =>
            Mathf.Abs(a.r - b.r) > Tol || Mathf.Abs(a.g - b.g) > Tol || Mathf.Abs(a.b - b.b) > Tol;

        struct Layers { public Color32[] full, noFront, noChar, bare; }

        Layers RenderLayers()
        {
            var L = new Layers();
            bool fade = _tp.FadeOverlap;
            L.full = Render();
            _tp.gateFront.enabled = false; _tp.ApplyLayers();
            L.noFront = Render();
            _tp.characterRenderer.enabled = false; _tp.ApplyLayers();
            L.bare = Render();
            _tp.gateFront.enabled = true; _tp.ApplyLayers();
            L.noChar = Render();
            _tp.characterRenderer.enabled = true; _tp.FadeOverlap = fade;
            return L;
        }

        /// <summary>Canvas (x, y-down) of render index i (Unity rows are bottom-up).</summary>
        Vector2Int Canvas(int i) => new Vector2Int(i % RW, RH - 1 - i / RW);

        class Station
        {
            public int x, charPx, frontPx, overlap, hiddenUnderFront, visibleChar, charOverRightPillar, rightPillarHidden;
            public int footRow, headRow;
        }

        // Right (rear) pillar region (v004 canvas px, scaled to render px), around the contact (291,239) below the lantern brackets.
        RectInt RightPillar => new RectInt(281 * S, 100 * S, 18 * S, 139 * S);

        Station Measure(int x)
        {
            _tp.SetX(x);
            var L = RenderLayers();
            var s = new Station { x = x, footRow = -1, headRow = int.MaxValue };
            for (int i = 0; i < L.full.Length; i++)
            {
                bool front = Diff(L.noChar[i], L.bare[i]);
                bool ch = Diff(L.noFront[i], L.bare[i]);
                if (front) s.frontPx++;
                if (!ch) continue;
                s.charPx++;
                var c = Canvas(i);
                s.footRow = Mathf.Max(s.footRow, c.y); s.headRow = Mathf.Min(s.headRow, c.y);
                if (front) { s.overlap++; if (!Diff(L.full[i], L.noChar[i])) s.hiddenUnderFront++; }
                else if (!Diff(L.full[i], L.noFront[i])) s.visibleChar++;
                if (RightPillar.Contains(c) && !front)
                {
                    s.charOverRightPillar++;
                    if (!Diff(L.full[i], L.noFront[i])) s.rightPillarHidden++;
                }
            }
            return s;
        }

        void Log(string line) { Report.AppendLine(line); Debug.Log($"[KAGURA][ToriiPass][{_set.Id}] " + line); }

        [UnityTest, Order(1)]
        public IEnumerator Setup_MatchesHandoff()
        {
            yield return Load();
#if UNITY_EDITOR
            var manifest = File.ReadAllText(Path.Combine(_set.ApprovedDir, "manifest.json"));
            StringAssert.Contains("\"approved\": true", manifest);
            foreach (var f in new[] { "gate_back.png", "gate_front.png", "gate_view.png" })
            {
                var want = System.Text.RegularExpressions.Regex.Match(manifest, "\"" + f + "\"\\s*:\\s*\"([0-9a-f]{64})\"").Groups[1].Value;
                using var sha = System.Security.Cryptography.SHA256.Create();
                var got = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(_set.ArtDir + "/" + f))).Replace("-", "").ToLowerInvariant();
                Assert.AreEqual(want, got, f + " SHA-256");
            }
#endif
            var b = _tp.gateBack; var f2 = _tp.gateFront;
            foreach (var sr in new[] { b, f2 })
            {
                Assert.AreEqual(FilterMode.Point, sr.sprite.texture.filterMode, sr.name + " filter");
                Assert.AreEqual(1, sr.sprite.texture.mipmapCount, sr.name + " mipmaps");
                Assert.AreEqual(new Vector2(RW, RH), sr.sprite.rect.size, sr.name + " size");
                Assert.AreEqual(_set.PixelsPerUnit, sr.sprite.pixelsPerUnit, sr.name + " PPU keeps the v004 world size");
                Assert.Less(Vector2.Distance(new Vector2(W / 100f, H / 100f), (Vector2)sr.bounds.size), 1e-3f, sr.name + " world size");
            }
            Assert.AreEqual(b.transform.position, f2.transform.position, "same origin");
            Assert.AreEqual(b.sprite.pivot, f2.sprite.pivot, "same pivot");
            Assert.Less(b.sortingOrder, _tp.characterRenderer.sortingOrder);
            Assert.Less(_tp.characterRenderer.sortingOrder, f2.sortingOrder);
            Assert.AreEqual(0, UnityEngine.Object.FindObjectsByType<Collider2D>(FindObjectsSortMode.None).Length, "no 2D colliders");
            Assert.AreEqual(0, UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Length, "no 3D colliders");
            Assert.IsFalse(_tp.gateView.enabled, "gate_view is reference only");

            var s = Measure(249);
            Log($"setup: render {RW}x{RH}, foot row {s.footRow} (bottom edge {s.footRow + 1} = {(s.footRow + 1f) / S:0.0} canvas px), head row {s.headRow}, height {s.footRow - s.headRow + 1} render px = {(s.footRow - s.headRow + 1f) / S:0.0} canvas px, foot offset {_tp.footOffsetSrcPx} src px");
            Assert.That((s.footRow + 1f) / S, Is.InRange(ToriiPassPaths.GroundY - 1f, ToriiPassPaths.GroundY + 1f), "feet on Y=249 (v005: 747)");
            Assert.That((s.footRow - s.headRow + 1f) / S, Is.InRange(89f, 95f), "character about 92 canvas px tall (v005: 276 px)");
        }

        IEnumerator StationsFrom(int[] order, string tag, Dictionary<int, Station> outp)
        {
            _tp.FadeOverlap = false;
            foreach (var x in order)
            {
                _tp.SetX(x);
                yield return null;
                var s = Measure(x);
                outp[x] = s;
                Log($"{tag} X={x}: charPx {s.charPx}, frontPx {s.frontPx}, overlap {s.overlap}, hidden under front {s.hiddenUnderFront}, visible char {s.visibleChar}, char over right pillar {s.charOverRightPillar} (hidden {s.rightPillarHidden})");
            }
        }

        [UnityTest, Order(2)]
        public IEnumerator Stations_OcclusionOrder_BothDirections()
        {
            yield return Load();
            var fwd = new Dictionary<int, Station>(); var rev = new Dictionary<int, Station>();
            yield return StationsFrom(new[] { 204, 249, 291 }, "L->R", fwd);
            yield return StationsFrom(new[] { 291, 249, 204 }, "R->L", rev);
            foreach (var d in new[] { fwd, rev })
            {
                var a = d[204];
                Assert.Greater(a.overlap, 500 * S * S, "X=204 left pillar overlaps the character");
                Assert.AreEqual(a.overlap, a.hiddenUnderFront, "X=204 left pillar fully in front (no fade)");
                var m = d[249];
                Assert.AreEqual(0, m.overlap, "X=249 character not covered by gate_front");
                Assert.AreEqual(m.charPx, m.visibleChar, "X=249 character fully visible");
                var r = d[291];
                Assert.AreEqual(0, r.overlap, "X=291 no front overlap");
                Assert.Greater(r.charOverRightPillar, 200 * S * S, "X=291 character over right pillar");
                Assert.AreEqual(r.charOverRightPillar, r.rightPillarHidden, "X=291 character drawn in front of the right pillar");
            }
        }

        struct FadeStats { public int overlap, measured, frontOnly, frontOnlyChanged; public float medS, p95S, medL; }

        static float Lin(float v) { v /= 255f; return v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f); }

        /// <summary>Reveal per overlap pixel = projection of (fade - pillar) on (character - pillar), in sRGB bytes (what the
        /// browser preview blends) and in linear light (what URP blends).</summary>
        FadeStats MeasureFade(Layers off, Color32[] on)
        {
            var st = new FadeStats(); var ts = new List<float>(); var tl = new List<float>();
            for (int i = 0; i < on.Length; i++)
            {
                bool front = Diff(off.noChar[i], off.bare[i]);
                bool ch = Diff(off.noFront[i], off.bare[i]);
                if (!front) continue;
                if (!ch) { st.frontOnly++; if (Diff(on[i], off.full[i])) st.frontOnlyChanged++; continue; }
                st.overlap++;
                float ns = 0, ds = 0, nl = 0, dl = 0;
                for (int k = 0; k < 3; k++)
                {
                    float p = Chan(off.noChar[i], k), c = Chan(off.noFront[i], k), v = Chan(on[i], k);
                    ns += (v - p) * (c - p); ds += (c - p) * (c - p);
                    float pl = Lin(p), cl = Lin(c), vl = Lin(v);
                    nl += (vl - pl) * (cl - pl); dl += (cl - pl) * (cl - pl);
                }
                if (ds > 400f) { ts.Add(ns / ds); tl.Add(nl / dl); }
            }
            ts.Sort(); tl.Sort(); st.measured = ts.Count;
            if (ts.Count > 0) { st.medS = ts[ts.Count / 2]; st.p95S = ts[(int)(ts.Count * 0.95f)]; st.medL = tl[tl.Count / 2]; }
            return st;
        }

        [UnityTest, Order(3)]
        public IEnumerator OverlapFade_RevealsAtMost72Percent_KeepsRestOfPillar()
        {
            yield return Load();
            _tp.SetX(204);
            _tp.FadeOverlap = false;
            yield return null;
            float sceneReveal = _tp.fadeReveal;
            var off = RenderLayers();
            // Sweep: which blend weight gives about 72 % on screen (sRGB), like the browser preview?
            float best = sceneReveal, bestErr = 9f;
            for (float r = 0.50f; r <= 0.7201f; r += 0.02f)
            {
                _tp.fadeReveal = r; _tp.FadeOverlap = true;
                var fs = MeasureFade(off, Render());
                Log($"fade sweep reveal={r:0.00}: sRGB median {fs.medS:0.000}, p95 {fs.p95S:0.000}, linear median {fs.medL:0.000}");
                if (Mathf.Abs(fs.medS - 0.72f) < bestErr) { bestErr = Mathf.Abs(fs.medS - 0.72f); best = r; }
            }
            Log($"fade sweep: closest to 72 % on screen = reveal {best:0.00}");
            _tp.fadeReveal = sceneReveal; _tp.FadeOverlap = true;
            var on = Render();
            var st = MeasureFade(off, on);
            Log($"fade X=204 (scene reveal {sceneReveal:0.00}): overlap {st.overlap}, measured {st.measured}, sRGB median {st.medS:0.000}, p95 {st.p95S:0.000}, linear median {st.medL:0.000}; pillar pixels outside the character {st.frontOnly}, changed {st.frontOnlyChanged}");
            SavePng(on, RW, RH, "fade_on_204_native.png");
            Assert.That(st.medS, Is.InRange(0.67f, 0.77f), "on-screen median reveal about 72 %");
            Assert.LessOrEqual(st.p95S, 0.80f, "on-screen reveal stays near the 72 % cap");
            Assert.LessOrEqual(st.frontOnlyChanged, st.frontOnly / 100 + 5, "non-overlapping pillar keeps original colour");
            _tp.FadeOverlap = false;
        }

        static float Chan(Color32 c, int k) => k == 0 ? c.r : k == 1 ? c.g : c.b;

        [UnityTest, Order(4)]
        public IEnumerator Walk_AD_RoundTrip_NotBlocked()
        {
            yield return Load();
            _tp.SetX(ToriiPassPaths.MinX);
            Time.captureFramerate = 30; // batch mode runs uncapped; fixed 1/30 s steps like the recording
            yield return null;
            int frames = 0; float last = _tp.characterX; int stalls = 0;
            var seen = new HashSet<int>();
            Press(_kb.dKey);
            while (_tp.characterX < ToriiPassPaths.MaxX && frames++ < 3000)
            {
                yield return null;
                if (_tp.characterX <= last && _tp.characterX < ToriiPassPaths.MaxX) stalls++;
                foreach (var st in ToriiPassPaths.Stations) if (last < st && _tp.characterX >= st) seen.Add(st);
                last = _tp.characterX;
            }
            Release(_kb.dKey);
            Assert.AreEqual(ToriiPassPaths.MaxX, _tp.characterX, 0.01f, "D reaches the right end");
            int fwdFrames = frames; var seenFwd = seen.Count; seen.Clear(); frames = 0;
            Press(_kb.aKey);
            while (_tp.characterX > ToriiPassPaths.MinX && frames++ < 3000)
            {
                yield return null;
                if (_tp.characterX >= last && _tp.characterX > ToriiPassPaths.MinX) stalls++;
                foreach (var st in ToriiPassPaths.Stations) if (last > st && _tp.characterX <= st) seen.Add(st);
                last = _tp.characterX;
            }
            Release(_kb.aKey);
            Time.captureFramerate = 0;
            Log($"walk: D {fwdFrames} frames 150->350 crossed {seenFwd}/3 stations, A {frames} frames 350->150 crossed {seen.Count}/3, stalled frames {stalls}");
            Assert.AreEqual(ToriiPassPaths.MinX, _tp.characterX, 0.01f, "A reaches the left end");
            Assert.AreEqual(3, seenFwd); Assert.AreEqual(3, seen.Count);
            Assert.AreEqual(0, stalls, "nothing blocks horizontal movement");
        }

        /// <summary>Evidence: 3x station shots (fade off/on) and a 30 fps ping-pong sequence (JPG frames to KAGURA_TORII_FRAMES, encoded to MP4 outside Unity).</summary>
        [UnityTest, Order(5)]
        public IEnumerator Capture_StationsAndRoundTrip()
        {
            yield return Load();
            const int FW = 1920, FH = 1080; // same 16:9 framing as the 544x306 canvas
            foreach (var fade in new[] { false, true })
                foreach (var x in ToriiPassPaths.Stations)
                {
                    _tp.FadeOverlap = fade; _tp.SetX(x);
                    _idle.paused = true; // same pose for the v004/v005 comparison
                    _idle.RestartMotion();
                    yield return null;
                    SavePng(Render(FW, FH), FW, FH, $"station_{x}_{(fade ? "fadeOn" : "fadeOff")}_1080p.png");
                    if (!fade) SavePng(Render(), RW, RH, $"station_{x}_fadeOff_native_{RW}x{RH}.png");
                    _idle.paused = false;
                }
            foreach (var fade in new[] { false, true })
            {
                var env = Environment.GetEnvironmentVariable("KAGURA_TORII_FRAMES");
                var dir = Path.Combine(!string.IsNullOrEmpty(env) ? env : Path.Combine(Application.temporaryCachePath, "torii_frames"), _set.Id + (fade ? "_frames_fadeOn" : "_frames_fadeOff"));
                Directory.CreateDirectory(dir);
                _tp.FadeOverlap = fade; _tp.SetX(ToriiPassPaths.MinX);
                Time.captureFramerate = 30;
                int n = 0; int phase = 0; // 0 hold, 1 right, 2 hold, 3 left, 4 hold
                int hold = 0;
                var tex = new Texture2D(FW, FH, TextureFormat.RGBA32, false);
                while (phase < 5 && n < 2000)
                {
                    if (phase == 0 || phase == 2 || phase == 4) { if (++hold > 15) { hold = 0; phase++; } }
                    else if (phase == 1) { Press(_kb.dKey); if (_tp.characterX >= ToriiPassPaths.MaxX) { Release(_kb.dKey); phase++; } }
                    else if (phase == 3) { Press(_kb.aKey); if (_tp.characterX <= ToriiPassPaths.MinX) { Release(_kb.aKey); phase++; } }
                    yield return null;
                    tex.SetPixels32(Render(FW, FH)); tex.Apply();
                    File.WriteAllBytes(Path.Combine(dir, $"f{n++:0000}.jpg"), tex.EncodeToJPG(95));
                }
                UnityEngine.Object.Destroy(tex);
                Time.captureFramerate = 0;
                Log($"capture fade {(fade ? "on" : "off")}: {n} frames at 30 fps, {FW}x{FH}");
            }
            _tp.FadeOverlap = false;
        }

        ToriiFieldIdle FieldIdleOrIgnore()
        {
            if (!_set.FieldIdle)
            {
                Assert.IsNull(UnityEngine.Object.FindFirstObjectByType<ToriiFieldIdle>(), "v004 keeps the portrait idle (no field switch)");
                Assert.Ignore("Field idle switch exists only in the v005 scene");
            }
            var fi = UnityEngine.Object.FindFirstObjectByType<ToriiFieldIdle>();
            Assert.IsNotNull(fi, "ToriiFieldIdle missing in " + _set.Id);
            Assert.AreSame(fi, _tp.fieldIdle, "panel toggle wired");
            Assert.AreSame(_idle, fi.controller, "drives the scene's HiFiIdleController");
            return fi;
        }

        static string Json(IdleSettings s) => JsonUtility.ToJson(s);

        /// <summary>Default Field; I toggles to the exact portrait settings (user preset) and back to MakeField(portrait).</summary>
        [UnityTest, Order(6)]
        public IEnumerator FieldIdle_DefaultFieldAndToggle()
        {
            yield return Load();
            var fi = FieldIdleOrIgnore();
            Assert.AreEqual(IdleMode.Field, fi.Mode, "torii v005 scene starts in Field idle");
            var portrait = fi.PortraitSettings;
#if UNITY_EDITOR
            if (File.Exists(HiFiIdleController.PresetPath))
                Assert.AreEqual(Json(JsonUtility.FromJson<IdleSettings>(File.ReadAllText(HiFiIdleController.PresetPath))), Json(portrait), "portrait = user preset");
#endif
            Assert.AreEqual(Json(ToriiFieldIdle.MakeField(portrait)), Json(_idle.settings), "field settings derived at runtime");
            Press(_kb.iKey, queueEventOnly: true); yield return null; Release(_kb.iKey, queueEventOnly: true); yield return null;
            Assert.AreEqual(IdleMode.Portrait, fi.Mode, "I -> Portrait");
            Assert.AreEqual(Json(portrait), Json(_idle.settings), "portrait settings restored exactly");
            Press(_kb.iKey, queueEventOnly: true); yield return null; Release(_kb.iKey, queueEventOnly: true); yield return null;
            Assert.AreEqual(IdleMode.Field, fi.Mode, "I -> Field");
            Assert.AreEqual(Json(ToriiFieldIdle.MakeField(portrait)), Json(_idle.settings));
            Log($"field idle: default Field, I toggles Portrait/Field; portrait chest {portrait.chest:0.00} shoulders {portrait.shoulders:0.00} hair {portrait.hair:0.00} tails {portrait.tails:0.00} -> field chest {_idle.settings.chest:0.00} shoulders {_idle.settings.shoulders:0.00} hair {_idle.settings.hair:0.00} tails {_idle.settings.tails:0.00} bodySway {_idle.settings.bodySway:0.00}");
        }

        /// <summary>Evidence: 8 s Portrait then 8 s Field at X=249, fade off, 30 fps, 1920x1080 JPG frames to
        /// KAGURA_TORII_FRAMES/{set}_idle_portrait|field (+ crop_rect.txt = character box for the 2x crop, w:h:x:y).</summary>
        [UnityTest, Order(7), Timeout(900000)]
        public IEnumerator Capture_PortraitVsFieldIdle()
        {
            yield return Load();
            var fi = FieldIdleOrIgnore();
            const int FW = 1920, FH = 1080, Frames = 240;
            _tp.FadeOverlap = false; _tp.SetX(249);
            yield return null;
            // Character box on the 1080p frame (mesh bounds include the padding cells, so swinging tips stay inside).
            var b = _tp.characterRenderer.bounds;
            var cam = _tp.cam; var prevRect = cam.rect; cam.rect = new Rect(0, 0, 1, 1);
            Vector3 v0 = cam.WorldToViewportPoint(b.min), v1 = cam.WorldToViewportPoint(b.max);
            cam.rect = prevRect;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(v0.x * FW) - 8, 0, FW), x1 = Mathf.Clamp(Mathf.CeilToInt(v1.x * FW) + 8, 0, FW);
            int yTop = Mathf.Clamp(Mathf.FloorToInt((1f - v1.y) * FH) - 8, 0, FH), yBot = Mathf.Clamp(Mathf.CeilToInt((1f - v0.y) * FH) + 8, 0, FH);
            int cw = (x1 - x0) & ~1, ch = (yBot - yTop) & ~1;
            var env = Environment.GetEnvironmentVariable("KAGURA_TORII_FRAMES");
            var root = !string.IsNullOrEmpty(env) ? env : Path.Combine(Application.temporaryCachePath, "torii_frames");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, _set.Id + "_idle_crop_rect.txt"), $"{cw}:{ch}:{x0}:{yTop}");
            Log($"idle capture crop (1080p frame): {cw}x{ch} at ({x0},{yTop})");
            var tex = new Texture2D(FW, FH, TextureFormat.RGBA32, false);
            foreach (var mode in new[] { IdleMode.Portrait, IdleMode.Field })
            {
                var dir = Path.Combine(root, $"{_set.Id}_idle_{mode.ToString().ToLowerInvariant()}");
                Directory.CreateDirectory(dir);
                fi.Mode = mode;
                _idle.paused = false; _idle.timeScale = 1f;
                _idle.RestartMotion(); // both clips start from rest at the same breath phase
                Time.captureFramerate = 30;
                for (int n = 0; n < Frames; n++)
                {
                    yield return null;
                    tex.SetPixels32(Render(FW, FH)); tex.Apply();
                    File.WriteAllBytes(Path.Combine(dir, $"f{n:0000}.jpg"), tex.EncodeToJPG(95));
                }
                Time.captureFramerate = 0;
                Log($"idle capture {mode}: {Frames} frames at 30 fps, {FW}x{FH}, X=249, fade off; chest {_idle.settings.chest:0.00} hair {_idle.settings.hair:0.00} bodySway {_idle.settings.bodySway:0.00}");
            }
            UnityEngine.Object.Destroy(tex);
            fi.Mode = IdleMode.Field;
        }

        public override void TearDown() { Time.captureFramerate = 0; base.TearDown(); }

        [OneTimeTearDown]
        public void WriteReport()
        {
            if (Report.Length == 0) return;
            File.WriteAllText(Path.Combine(EvidenceDir, "playmode_measurements.txt"), Report.ToString());
        }
    }
}
