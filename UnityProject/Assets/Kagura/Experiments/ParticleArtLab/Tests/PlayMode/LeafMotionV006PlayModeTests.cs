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

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// ENV-02 motion v006 in zone D (v003 candidate sprites swapped in at runtime; art, sizes 24/32/48, depth 20/70/10, 1.3 /s,
    /// 04 / 07 off all unchanged). Same seed before (round-5 motion: LeafLabSettings.UseMotionBeforeV006) and after (new defaults:
    /// calm drift, gust push with fast pick-up and slow release). The calm drift uses a hash of each leaf's own seed, so before and
    /// after emit exactly the same leaves at the same times and places. Also: eye-pixel occlusion (not only the face box), the
    /// face-fade experiment (off by default), and the shrine depth check.
    /// </summary>
    public class LeafMotionV006PlayModeTests : LabTestBase
    {
        LeafField _f;
        LabStage _st;
        ZoneDiagnostics _dg;
        Sprite[] _v3;
        string _defJson; // full settings snapshot taken right after the scene loads (deployed defaults)

        protected override string ReportTitle => "Particle Art Lab · ENV-02 motion v006 in zone D (v003 sprites) · before / after, same seed";
        protected override string FileStem => "motion_v006";
        protected override void SetParticlesVisible(bool on) => _f.SetRenderersEnabled(on);
        protected override void StepSim(float dt) => _f.Step(dt);

        /// <summary>Eyes at station X=800, measured on the 1080p render (art px): x 796..823, y 507..521.</summary>
        Rect EyeArt => new Rect(_st.characterX - 4f, 507f, 27f, 14f);

        IEnumerator Load()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ParticleArtLabPaths.ZoneDScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _f = Object.FindFirstObjectByType<LeafField>();
            _st = Object.FindFirstObjectByType<LabStage>();
            _dg = Object.FindFirstObjectByType<ZoneDiagnostics>();
            Assert.IsNotNull(_f); Assert.IsNotNull(_st); Assert.IsNotNull(_dg);
            _cam = _st.cam;
            _st.keys = false; _st.SetX(800f);
            _f.autoStep = false; _f.prewarmSeconds = 0f;
            foreach (var p in Object.FindObjectsByType<LeafLabPanel>(FindObjectsSortMode.None)) p.showPanel = false;
            _dg.showPanel = false; _dg.SetAll(false);
            InitRender();
#if UNITY_EDITOR
            _v3 = AssetDatabase.LoadAllAssetsAtPath(ParticleArtLabPaths.LeafV003SheetAsset).OfType<Sprite>().OrderBy(s => s.name).ToArray();
#endif
            Assert.AreEqual(8, _v3.Length, "v003 candidate not imported");
            _f.SetShapeSprites(_v3);
            // the baseline that must not move
            CollectionAssert.AreEqual(new[] { 24f, 32f, 48f }, _f.settings.layerPx);
            CollectionAssert.AreEqual(new[] { 20f, 70f, 10f }, _f.settings.layerShare);
            Assert.AreEqual(1.3f, _f.settings.rate, 1e-4f);
            Assert.IsFalse(_f.settings.enableGinkgo); Assert.IsFalse(_f.settings.enableThreeLobed);
            Assert.IsFalse(_f.settings.faceFade, "face fade must be off by default");
            _defJson = JsonUtility.ToJson(_f.settings);
        }

        /// <summary>Every run starts from the full snapshot (no setting can leak from the previous run), then before = round-5 motion.
        /// Asserts the effective values so a report row can never claim a motion it did not run.</summary>
        void Motion(bool after)
        {
            JsonUtility.FromJsonOverwrite(_defJson, _f.settings);
            if (!after) _f.settings.UseMotionBeforeV006();
            _f.settings.faceFade = false;
            var s = _f.settings;
            if (after) { Assert.AreEqual(40f, s.driftKnee, 1e-4f, "after: driftKnee"); Assert.AreEqual(30f, s.gustPush, 1e-4f, "after: gustPush"); Assert.AreEqual(34f, s.idleDrift, 1e-4f, "after: idleDrift"); Assert.AreEqual(0.8f, s.gustRelease, 1e-4f, "after: gustRelease"); }
            else { Assert.GreaterOrEqual(s.driftKnee, s.maxDrift, "before: hard cap"); Assert.AreEqual(0f, s.gustPush); Assert.AreEqual(0f, s.idleDrift); }
        }
        string Cfg() { var s = _f.settings; return $"driftKnee {s.driftKnee:0} / maxDrift {s.maxDrift:0} / gustPush {s.gustPush:0} / gustPushFrom {s.gustPushFrom:0.00} / gustAccel {s.gustAccel:0.00} s / gustRelease {s.gustRelease:0.00} s / idleDrift {s.idleDrift:0} / faceFade {(s.faceFade ? "on" : "off")}"; }

        void Wind(float speed, float gust) { var w = _f.Wind; w.speed = speed; w.gust = gust; }
        static readonly (string id, float speed, float gust)[] Winds = { ("none", 0f, 0f), ("breeze", -65f, 0.35f), ("gust", -110f, 0.9f), ("headwind", 65f, 0.35f) };
        static (string id, float speed, float gust) W(string id) => Winds.First(w => w.id == id);

        RectInt ScreenRect(Rect art)
        {
            var a = ArtToScreen(art.xMin, art.yMin); var b = ArtToScreen(art.xMax, art.yMax);
            return new RectInt((int)a.x, (int)a.y, Mathf.Max(1, (int)b.x - (int)a.x), Mathf.Max(1, (int)b.y - (int)a.y));
        }
        RectInt EvenRect(float x0, float y0, float x1, float y1)
        {
            var r = ScreenRect(new Rect(x0, y0, x1 - x0, y1 - y0));
            return new RectInt(Mathf.Clamp(r.x, 0, RW - 2), Mathf.Clamp(r.y, 0, RH - 2), Mathf.Max(2, r.width & ~1), Mathf.Max(2, r.height & ~1));
        }

        // ------------------------------------------------------------------ shared per-frame measurement
        sealed class Stat
        {
            public int frames, faceBox, faceRun, faceLongest, eyeAny, eyePart, eyeHeavy, runAny, longestAny, runPart, longestPart, longestPartEnd = -1, longestAnyEnd = -1;
            public int rising, airborne; public float longestRise;
            public readonly int[,] fin = new int[3, 4];
            public readonly List<float> meanAbsVx = new List<float>(), absVx = new List<float>(), accel = new List<float>(), calmDx = new List<float>();
            public readonly List<(int layer, Vector2 at)> farVanish = new List<(int, Vector2)>();
            public int roofCrossMid, roofCrossFar, overShelterFar, overShelterMid, airFar, airMid, fadedLeafFrames, visibleNearFace;
            public int[] eyeAnyE = new int[2], eyePartE = new int[2], runPartE = new int[2], longestPartE = new int[2], runAnyE = new int[2], longestAnyE = new int[2];
            public float[] peakE = new float[2]; public int renders;
            public readonly List<float> calmDxNew = new List<float>();
        }
        sealed class Tr { public int layer, nv; public Vector2 birth, last; public float lastVx, rise; public bool landed, above, bornInWindow; public int roofCross; }

        /// <summary>Steps `frames` frames (rendering only where needed) and fills a Stat. eyes: also measure eye-pixel cover.</summary>
        IEnumerator Measure(Stat s, int frames, bool eyes, Clip clip = null, RectInt? clipRect = null, int clipZoom = 1)
        {
            var tracks = new Dictionary<uint, Tr>();
            var faceArt = new Rect(_st.characterX - 50f, 486f, 100f, 46f); // same face box as the zoneD report
            var eye = EyeArt; var eyeScr = ScreenRect(eye); int eyeArea = eyeScr.width * eyeScr.height;
            int midX = eyeScr.xMin + eyeScr.width / 2; int[] eArea = { (midX - eyeScr.xMin) * eyeScr.height, (eyeScr.xMax - midX) * eyeScr.height }; // screen-left / screen-right eye
            int shelter = _dg.MaskIndex("shelter"), eaveM = _dg.MaskIndex("eave");
            var eaveTop = new int[ParticleArtLabPaths.ArtW]; for (int x = 0; x < eaveTop.Length; x++) eaveTop[x] = _dg.FirstActiveBelow(eaveM, x, 0);
            for (int i = 0; i < frames; i++)
            {
                _f.Step(Dt); s.frames++;
                var info = _f.Inspect();
                var seen = new HashSet<uint>();
                bool faceHit = false, eyeCand = false; float sumAbs = 0f; int nAir = 0;
                foreach (var p in info)
                {
                    seen.Add(p.id);
                    bool isNew = !tracks.TryGetValue(p.id, out var t);
                    if (isNew) { t = new Tr { layer = p.layer, birth = p.art, last = p.art, bornInWindow = p.age <= 2.5f * Dt }; tracks[p.id] = t; }
                    if (!p.landed)
                    {
                        if (!isNew)
                        {
                            float vx = (p.art.x - t.last.x) / Dt;
                            s.absVx.Add(Mathf.Abs(vx)); sumAbs += Mathf.Abs(vx); nAir++;
                            t.nv++;
                            if (t.nv >= 2) s.accel.Add(Mathf.Abs(vx - t.lastVx) / Dt); // only between two measured velocities (no birth / window-start jump)
                            t.lastVx = vx;
                            s.airborne++;
                            if (p.art.y < t.last.y - 0.05f) { s.rising++; t.rise += Dt; s.longestRise = Mathf.Max(s.longestRise, t.rise); } else t.rise = 0f;
                        }
                        int ix = Mathf.Clamp(Mathf.RoundToInt(p.art.x), 0, ParticleArtLabPaths.ArtW - 1), iy = Mathf.RoundToInt(p.art.y);
                        if (p.layer == LeafField.Far) { s.airFar++; if (_dg.IsActive(shelter, ix, iy)) s.overShelterFar++; }
                        if (p.layer == LeafField.Mid) { s.airMid++; if (_dg.IsActive(shelter, ix, iy)) s.overShelterMid++; }
                        if (eaveTop[ix] >= 0) { if (p.art.y < eaveTop[ix] - 2) t.above = true; else if (t.above && p.art.y > eaveTop[ix] + 2 && t.roofCross == 0) t.roofCross = p.layer == LeafField.Far ? 1 : p.layer == LeafField.Mid ? 2 : 3; }
                    }
                    else if (!t.landed)
                    {
                        t.landed = true;
                        if (p.layer == LeafField.Mid) { s.calmDx.Add(p.art.x - t.birth.x); if (t.bornInWindow) s.calmDxNew.Add(p.art.x - t.birth.x); }
                        if (p.layer == LeafField.Far) s.farVanish.Add((p.layer, p.art));
                    }
                    t.last = p.art;
                    if (p.layer == LeafField.Far) continue;
                    float h = _f.settings.layerPx[p.layer] * 0.35f * ParticleArtLabPaths.ArtW / RW;
                    var lr = new Rect(p.art.x - h, p.art.y - h, 2f * h, 2f * h);
                    if (p.alpha >= 0.5f && lr.Overlaps(faceArt)) faceHit = true;
                    // eye candidates from the drawn position (sway included) with the full sprite half-size plus a margin
                    float hd = _f.settings.layerPx[p.layer] * 0.75f * ParticleArtLabPaths.ArtW / RW + 4f;
                    if (new Rect(p.drawn.x - hd, p.drawn.y - hd, 2f * hd, 2f * hd).Overlaps(eye)) eyeCand = true;
                    if (_f.settings.faceFade && lr.Overlaps(faceArt)) { if (p.alpha < 0.95f) s.fadedLeafFrames++; if (p.alpha > 0.3f) s.visibleNearFace++; }
                }
                if (nAir > 0) s.meanAbsVx.Add(sumAbs / nAir);
                foreach (var id in tracks.Keys.Where(k => !seen.Contains(k)).ToList())
                {
                    var t = tracks[id]; tracks.Remove(id);
                    int kind = t.landed ? 0 : (t.layer == LeafField.Near && t.last.y > ParticleArtLabPaths.ArtH) ? 2 : t.last.y < 0f ? 3 : 1;
                    s.fin[t.layer, kind]++;
                    if (t.roofCross == 1) s.roofCrossFar++; else if (t.roofCross == 2) s.roofCrossMid++;
                }
                if (faceHit) { s.faceBox++; s.faceRun++; s.faceLongest = Mathf.Max(s.faceLongest, s.faceRun); } else s.faceRun = 0;
                bool any = false, part = false;
                bool needRender = clip != null || (eyes && eyeCand);
                if (needRender) yield return null; // the character advances its pose only on rendered frames: renders below share one pose
                if (eyes && eyeCand)
                {
                    var w = Render(); var wo = RenderWithoutParticles(); s.renders++;
                    int changed = 0; var ce = new int[2];
                    for (int y = eyeScr.yMin; y < eyeScr.yMax; y++) for (int x = eyeScr.xMin; x < eyeScr.xMax; x++) { int k = Idx(x, y); if (Diff(w[k], wo[k])) { changed++; ce[x < midX ? 0 : 1]++; } }
                    any = changed > 0; part = changed >= 0.15f * eyeArea;
                    if (changed >= 0.4f * eyeArea) s.eyeHeavy++;
                    for (int e = 0; e < 2; e++)
                    {
                        float fr = ce[e] / (float)Mathf.Max(1, eArea[e]); s.peakE[e] = Mathf.Max(s.peakE[e], fr);
                        if (ce[e] > 0) { s.eyeAnyE[e]++; s.runAnyE[e]++; s.longestAnyE[e] = Mathf.Max(s.longestAnyE[e], s.runAnyE[e]); } else s.runAnyE[e] = 0;
                        if (fr >= 0.15f) { s.eyePartE[e]++; s.runPartE[e]++; s.longestPartE[e] = Mathf.Max(s.longestPartE[e], s.runPartE[e]); } else s.runPartE[e] = 0;
                    }
                }
                else for (int e = 0; e < 2; e++) { s.runAnyE[e] = 0; s.runPartE[e] = 0; }
                if (any) { s.eyeAny++; s.runAny++; if (s.runAny > s.longestAny) { s.longestAny = s.runAny; s.longestAnyEnd = s.frames; } } else s.runAny = 0;
                if (part) { s.eyePart++; s.runPart++; if (s.runPart > s.longestPart) { s.longestPart = s.runPart; s.longestPartEnd = s.frames; } } else s.runPart = 0;
#if UNITY_EDITOR
                if (clip != null) clip.Add(Crop(Render(), clipRect ?? new RectInt(0, 0, RW, RH), clipZoom, out _, out _));
#endif
                if (!needRender && i % 120 == 0) yield return null;
            }
        }

        string Fin(Stat s)
        {
            string[] ln = { "far", "mid", "near" }; var sb = new StringBuilder();
            for (int l = 0; l < 3; l++) sb.Append($"{ln[l]} landed {s.fin[l, 0]} · sides {s.fin[l, 1]} · bottom {s.fin[l, 2]} · top {s.fin[l, 3]}; ");
            return sb.ToString();
        }
        static float P(List<float> xs, float q) { if (xs.Count == 0) return 0f; var a = xs.OrderBy(x => x).ToList(); return a[Mathf.Clamp((int)(q * a.Count), 0, a.Count - 1)]; }
        static float Sd(List<float> xs) { if (xs.Count == 0) return 0f; float m = xs.Average(); return Mathf.Sqrt(xs.Select(x => (x - m) * (x - m)).Average()); }

        // ------------------------------------------------------------------ M1. headwind face: box overlap vs eye pixels, longest event, fade experiment
        string EyeLine(string id, Stat s)
        {
            string E(int e) => $"{(e == 0 ? "screen-left" : "screen-right")} eye touched {100f * s.eyeAnyE[e] / s.frames:0.0}% (longest {s.longestAnyE[e] / 30f:0.00} s), ≥15% {100f * s.eyePartE[e] / s.frames:0.0}% (longest {s.longestPartE[e] / 30f:0.00} s), peak {100f * s.peakE[e]:0}%";
            return $"- {id}: face box overlapped {100f * s.faceBox / s.frames:0.0}% of frames (longest {s.faceLongest / 30f:0.00} s) — both eyes: touched {100f * s.eyeAny / s.frames:0.0}% (longest {s.longestAny / 30f:0.00} s), ≥15% {100f * s.eyePart / s.frames:0.0}% (longest {s.longestPart / 30f:0.00} s), ≥40% {100f * s.eyeHeavy / s.frames:0.0}% — {E(0)}; {E(1)} — eye frames rendered {s.renders}";
        }

        IEnumerator RecordEyeEvent(bool after, Stat b, bool fade, string tag)
        {
            int end = b.longestPart > 0 ? b.longestPartEnd : b.longestAnyEnd, len = b.longestPart > 0 ? b.longestPart : b.longestAny;
            if (end <= 0) { Line($"- {tag}: no eye event to record"); yield break; }
            int start = Mathf.Max(0, end - len - 60), stop = Mathf.Min(1800, end + 60);
            Motion(after); Wind(W("headwind").speed, W("headwind").gust); _f.settings.faceFade = fade; _f.faceCenterArt = EyeArt.center;
            Line($"- {tag}: longest {(b.longestPart > 0 ? "≥15%" : "touch")} event frames {end - len}..{end} ({(end - len) / 30f:0.0}–{end / 30f:0.0} s after prewarm), recorded {start / 30f:0.0}–{stop / 30f:0.0} s; {Cfg()}");
            _f.ResetFieldNoPrewarm(); Prewarm(20f); for (int i = 0; i < start; i++) _f.Step(Dt);
            var crop = EvenRect(_st.characterX - 110f, 440f, _st.characterX + 110f, 600f);
#if UNITY_EDITOR
            using (var full = new Clip(Path.Combine(EvidenceDir, $"M1_{tag}_full.mp4"), RW, RH))
            using (var face = new Clip(Path.Combine(EvidenceDir, $"M1_{tag}_face_with_without_x3.mp4"), crop.width * 3 * 2 + 8, crop.height * 3))
            {
                Color32[] peakW = null, peakWo = null;
                for (int i = start; i < stop; i++)
                {
                    _f.Step(Dt); yield return null;
                    var wP = Render(); var woP = RenderWithoutParticles();
                    full.Add(wP);
                    var parts = new List<(Color32[], int, int)> { (Crop(wP, crop, 3, out int cw, out int ch), cw, ch), (Crop(woP, crop, 3, out _, out _), cw, ch) };
                    face.Add(Stack(parts, false, out _, out _));
                    if (i == end - len / 2) { peakW = wP; peakWo = woP; }
                }
                if (peakW != null)
                {
                    var parts = new List<(Color32[], int, int)> { (Crop(peakW, crop, 3, out int cw, out int ch), cw, ch), (Crop(peakWo, crop, 3, out _, out _), cw, ch) };
                    Save($"M1_{tag}_middle_with_without_x3.png", Stack(parts, false, out int W2, out int H2), W2, H2);
                }
            }
#endif
            _f.settings.faceFade = false;
        }

        [UnityTest, Order(1)]
        public IEnumerator M1_Headwind_Eye_Occlusion()
        {
            yield return Load();
            Line("## M1. Face box overlap vs actual eye pixels (zone D, character at X=800, v003, 20 s prewarm + 60 s)");
            Line($"Eye rect (art px) x {EyeArt.xMin:0}..{EyeArt.xMax:0}, y {EyeArt.yMin:0}..{EyeArt.yMax:0}, split in a screen-left and a screen-right half (each judged against its own area). A frame is rendered with and without leaves (same pose) whenever a mid / near leaf's drawn position (sway included) plus its full half-size + 4 px touches the eye rect; changed px are counted. ≥15% / ≥40% = share of the eye area changed. Far leaves are behind the character. Every run restores the full settings snapshot first; the effective motion values are printed and asserted. Two runs are repeated in reverse order to show nothing leaks between runs.");
            var res = new Dictionary<string, Stat>();
            var order = new[] { (false, "headwind"), (true, "headwind"), (true, "breeze"), (false, "breeze"), (true, "headwind"), (false, "headwind") };
            foreach (var (after, wind) in order)
            {
                Motion(after); var w = W(wind); Wind(w.speed, w.gust);
                string id = (after ? "after" : "before") + "_" + wind;
                _f.ResetFieldNoPrewarm(); Prewarm(20f);
                var s = new Stat();
                yield return Measure(s, 1800, true);
                if (res.TryGetValue(id, out var first))
                {
                    Assert.AreEqual(first.faceBox, s.faceBox, $"{id}: rerun in another order differs (face box)");
                    Assert.AreEqual(first.eyeAny, s.eyeAny, $"{id}: rerun in another order differs (eye)");
                    Line($"- order check: {id} rerun after a different run gives identical face box {s.faceBox} and eye {s.eyeAny} frames");
                    continue;
                }
                res[id] = s;
                Line($"- {id} settings: {Cfg()}");
                Line(EyeLine(id, s));
                Metrics[$"M1_{id}_facebox_pct"] = 100f * s.faceBox / s.frames; Metrics[$"M1_{id}_facebox_longest_s"] = s.faceLongest / 30f;
                Metrics[$"M1_{id}_eye_any_pct"] = 100f * s.eyeAny / s.frames; Metrics[$"M1_{id}_eye_any_longest_s"] = s.longestAny / 30f;
                Metrics[$"M1_{id}_eye_part_pct"] = 100f * s.eyePart / s.frames; Metrics[$"M1_{id}_eye_part_longest_s"] = s.longestPart / 30f; Metrics[$"M1_{id}_eye_heavy_pct"] = 100f * s.eyeHeavy / s.frames;
                for (int e = 0; e < 2; e++) { Metrics[$"M1_{id}_eye{e}_part_pct"] = 100f * s.eyePartE[e] / s.frames; Metrics[$"M1_{id}_eye{e}_part_longest_s"] = s.longestPartE[e] / 30f; Metrics[$"M1_{id}_eye{e}_peak_pct"] = 100f * s.peakE[e]; }
            }
            // longest events with 2 s before and after: after motion (deployed) as is and with the fade experiment, and before motion
            yield return RecordEyeEvent(true, res["after_headwind"], false, "headwind_after_longest_eye_event_as_is");
            yield return RecordEyeEvent(true, res["after_headwind"], true, "headwind_after_longest_eye_event_FADE_EXPERIMENT");
            yield return RecordEyeEvent(false, res["before_headwind"], false, "headwind_before_longest_eye_event_as_is");
            Line("- saved M1_headwind_{after,before}_longest_eye_event_*_full.mp4, *_face_with_without_x3.mp4 (left with leaves, right the same frame without), *_middle_with_without_x3.png");
            // face-fade experiment over the full 60 s (after motion, headwind)
            Motion(true); Wind(W("headwind").speed, W("headwind").gust); _f.settings.faceFade = true; _f.faceCenterArt = EyeArt.center;
            _f.ResetFieldNoPrewarm(); Prewarm(20f);
            var fs = new Stat(); yield return Measure(fs, 1800, true);
            Line($"- FADE EXPERIMENT settings: {Cfg()}, radius {_f.settings.faceFadeRadius:0} art px, min alpha {_f.settings.faceFadeMinAlpha:0.00}");
            Line(EyeLine("after_headwind_FADE_EXPERIMENT", fs) + $"; leaf-frames over the face box drawn faded {fs.fadedLeafFrames}, still visible (alpha > 0.3) {fs.visibleNearFace}. A dimmed leaf still changes eye px, so 'touched' cannot drop; compare ≥15% and peak.");
            Metrics["M1_fade_eye_part_pct"] = 100f * fs.eyePart / fs.frames; Metrics["M1_fade_eye_part_longest_s"] = fs.longestPart / 30f; Metrics["M1_fade_eye_heavy_pct"] = 100f * fs.eyeHeavy / fs.frames;
            _f.settings.faceFade = false;
        }

        // ------------------------------------------------------------------ M2. no wind: columns before / after
        [UnityTest, Order(2)]
        public IEnumerator M2_Calm_Columns()
        {
            yield return Load();
            Line("\n## M2. No wind: straight columns under the five canopy clusters, before / after (same seed, 20 s prewarm, 20 s recorded + 40 s measured)");
            var trailsAll = new List<(Color32[], int, int)>();
            foreach (bool after in new[] { false, true })
            {
                Motion(after); Wind(0f, 0f);
                _f.ResetFieldNoPrewarm(); Prewarm(20f);
                var s = new Stat();
                Color32[] trails = null;
                yield return Run(20f, $"M2_none_{(after ? "after" : "before")}_20s.mp4", i =>
                {
                    if (i % 3 != 0) return;
                    var w = Render(); var wo = RenderWithoutParticles();
                    if (trails == null) { trails = (Color32[])wo.Clone(); for (int k = 0; k < trails.Length; k++) trails[k] = new Color32((byte)(trails[k].r / 3), (byte)(trails[k].g / 3), (byte)(trails[k].b / 3), 255); }
                    for (int k = 0; k < w.Length; k++) if (Diff(w[k], wo[k])) trails[k] = w[k];
                });
                Save($"M2_none_{(after ? "after" : "before")}_trails.png", trails, RW, RH);
                trailsAll.Add((Downscale(trails, RW, RH, 2, out int dw, out int dh), dw, dh));
                yield return Measure(s, 1200, false);
                var dx = s.calmDx;
                // landing coverage: 16 px bins along the road hit by mid landings
                Line($"- {(after ? "after" : "before")}: mid landings measured {dx.Count}; landing x minus birth x: mean |dx| {(dx.Count > 0 ? dx.Select(Mathf.Abs).Average() : 0f):0.0} px, sd {Sd(dx):0.0} px, range {(dx.Count > 0 ? dx.Min() : 0f):0}..{(dx.Count > 0 ? dx.Max() : 0f):0}; airborne mean |vx| {(s.absVx.Count > 0 ? s.absVx.Average() : 0f):0.0} px/s; {Fin(s)}");
                var dn = s.calmDxNew;
                Line($"  - {(after ? "after" : "before")} settings: {Cfg()}; mid leaves born and landed inside the 40 s window (whole fall observed): {dn.Count}, mean |dx| {(dn.Count > 0 ? dn.Select(Mathf.Abs).Average() : 0f):0.0} px, sd {Sd(dn):0.0} px, signed mean {(dn.Count > 0 ? dn.Average() : 0f):0.0} px");
                Metrics[$"M2_{(after ? "after" : "before")}_dx_sd"] = Sd(dx); Metrics[$"M2_{(after ? "after" : "before")}_dx_abs_mean"] = dx.Count > 0 ? dx.Select(Mathf.Abs).Average() : 0f;
                if (after) Assert.Greater(Sd(dx), 15f, "calm drift should spread the landings");
            }
            Save("M2_none_trails_before_after_half.png", Stack(trailsAll, true, out int W, out int H), W, H);
            Line("- saved M2_none_{before,after}_20s.mp4, *_trails.png, M2_none_trails_before_after_half.png (top before, bottom after; leaf positions every 0.1 s)");
        }

        // ------------------------------------------------------------------ M3. breeze vs gust rhythm: soft cap and push separated
        [UnityTest, Order(3)]
        public IEnumerator M3_Gust_vs_Breeze()
        {
            yield return Load();
            Line("\n## M3. Breeze / gust / headwind: hard cap vs soft cap vs gust push (same seed per wind; 20 s prewarm, 20 s recorded + 60 s measured)");
            Line("Horizontal speed from each airborne leaf's art x (sway excluded). Rhythm = sd over time of the per-frame mean |vx|. Sideways accel only between two measured velocities of the same leaf. Landed / sides count leaves whose life ended in the 60 s. Suggested D floor (Codex): far+mid landed ≥ 20 and mid ≥ 16 for gust.");
            var cfgs = new (string id, bool after, System.Action<LeafLabSettings> mod, bool video)[]
            {
                ("A before: knee 75 (hard) / push 0", false, null, true),
                ("B knee 40 / push 0", true, st => st.gustPush = 0f, false),
                ("C knee 40 / push 30 / release 1.2 (first v006)", true, st => st.gustRelease = 1.2f, true),
                ("D knee 40 / push 30 / release 0.8 (deployed)", true, null, true),
                ("E knee 40 / push 30 / release 1.2 / pushFrom 0.6", true, st => { st.gustRelease = 1.2f; st.gustPushFrom = 0.6f; }, false),
            };
            var md = new StringBuilder("| config | wind | mean abs vx | p95 abs vx | rhythm sd | p95 sideways accel | rising frames | longest rise | far / mid / near landed | far+mid | left by the sides | out the top |\n|---|---|---|---|---|---|---|---|---|---|---|---|\n");
            var trails = new Dictionary<string, (Color32[], int, int)>();
            var first = new Dictionary<string, Stat>();
            foreach (var c in cfgs)
            {
                Motion(c.after); c.mod?.Invoke(_f.settings);
                Line($"- {c.id}: {Cfg()}");
                string key = c.id.Substring(0, 1);
                foreach (var wid in new[] { "breeze", "gust", "headwind" })
                {
                    var w = W(wid); Wind(w.speed, w.gust);
                    if (c.video && wid != "headwind")
                    {
                        _f.ResetFieldNoPrewarm(); Prewarm(20f);
                        Color32[] tr = null;
                        yield return Run(20f, $"M3_{wid}_{key}_20s.mp4", i =>
                        {
                            if (i % 3 != 0) return;
                            var a2 = Render(); var wo = RenderWithoutParticles();
                            if (tr == null) { tr = (Color32[])wo.Clone(); for (int k = 0; k < tr.Length; k++) tr[k] = new Color32((byte)(tr[k].r / 3), (byte)(tr[k].g / 3), (byte)(tr[k].b / 3), 255); }
                            for (int k = 0; k < a2.Length; k++) if (Diff(a2[k], wo[k])) tr[k] = a2[k];
                        });
                        trails[wid + key] = (Downscale(tr, RW, RH, 2, out int dw, out int dh), dw, dh);
                    }
                    _f.ResetFieldNoPrewarm(); Prewarm(20f);
                    var s = new Stat(); yield return Measure(s, 1800, false);
                    first[key + wid] = s;
                    int sides = s.fin[0, 1] + s.fin[1, 1] + s.fin[2, 1], top = s.fin[0, 3] + s.fin[1, 3] + s.fin[2, 3], fm = s.fin[0, 0] + s.fin[1, 0];
                    md.AppendLine($"| {c.id} | {wid} | {s.absVx.Average():0} | {P(s.absVx, 0.95f):0} | {Sd(s.meanAbsVx):0.0} | {P(s.accel, 0.95f):0} | {100f * s.rising / Mathf.Max(1, s.airborne):0.0}% | {s.longestRise:0.00} s | {s.fin[0, 0]} / {s.fin[1, 0]} / {s.fin[2, 0]} | {fm}{(wid == "gust" ? (fm >= 20 && s.fin[1, 0] >= 16 ? " ✓" : " ✗") : "")} | {sides} | {top} |");
                    string tag = key + "_" + wid;
                    Metrics[$"M3_{tag}_absvx_mean"] = s.absVx.Average(); Metrics[$"M3_{tag}_absvx_p95"] = P(s.absVx, 0.95f); Metrics[$"M3_{tag}_rhythm_sd"] = Sd(s.meanAbsVx); Metrics[$"M3_{tag}_accel_p95"] = P(s.accel, 0.95f);
                    Metrics[$"M3_{tag}_rising_pct"] = 100f * s.rising / Mathf.Max(1, s.airborne); Metrics[$"M3_{tag}_longest_rise_s"] = s.longestRise; Metrics[$"M3_{tag}_landed_far"] = s.fin[0, 0]; Metrics[$"M3_{tag}_landed_mid"] = s.fin[1, 0]; Metrics[$"M3_{tag}_sides"] = sides; Metrics[$"M3_{tag}_top"] = top;
                    Assert.LessOrEqual(s.longestRise, _f.settings.liftMaxTime + 0.05f, $"{c.id} {wid}: a leaf kept rising longer than the lift limit");
                    Assert.AreEqual(0, top, $"{c.id} {wid}: leaves carried out of the top");
                }
            }
            Line(md.ToString());
            // order check: A and C gust again, after other configs ran
            foreach (var (key, after) in new[] { ("A", false), ("D", true) })
            {
                Motion(after); Wind(W("gust").speed, W("gust").gust);
                _f.ResetFieldNoPrewarm(); Prewarm(20f);
                var s = new Stat(); yield return Measure(s, 1800, false);
                var f0 = first[key + "gust"];
                Assert.AreEqual(f0.fin[1, 0], s.fin[1, 0], $"{key} gust rerun differs (mid landed)");
                Assert.AreEqual(f0.absVx.Average(), s.absVx.Average(), 1e-3f, $"{key} gust rerun differs (mean vx)");
                Line($"- order check: {key} gust rerun at the end gives identical numbers (mid landed {s.fin[1, 0]}, mean |vx| {s.absVx.Average():0.0})");
            }
            if (trails.ContainsKey("gustA") && trails.ContainsKey("gustC") && trails.ContainsKey("gustD"))
                Save("M3_trails_gust_A_top_C_mid_D_bottom_half.png", Stack(new List<(Color32[], int, int)> { trails["gustA"], trails["gustC"], trails["gustD"] }, true, out int g1, out int g2), g1, g2);
            if (trails.ContainsKey("breezeA") && trails.ContainsKey("breezeC"))
                Save("M3_trails_breeze_A_top_C_bottom_half.png", Stack(new List<(Color32[], int, int)> { trails["breezeA"], trails["breezeC"] }, true, out int b1, out int b2), b1, b2);
            Line("- saved M3_{breeze,gust}_{A,C,D}_20s.mp4, M3_trails_gust_A_top_C_mid_D_bottom_half.png, M3_trails_breeze_A_top_C_bottom_half.png");
        }

        // ------------------------------------------------------------------ M4. shrine depth per layer
        [UnityTest, Order(4)]
        public IEnumerator M4_Shrine_Depth()
        {
            yield return Load();
            Line("\n## M4. Leaves and the purification shrine, per layer (after motion, 20 s prewarm + 60 s)");
            Line("Depth planes: far leaves vanish on the road back edge (y 714 ± 10), mid leaves land on the character's feet line (747 ± 10), near leaves pass over the front stone. The shrine stands behind the road (its platform ends above the road's back edge), so every leaf layer is in front of it: a leaf drawn over the roof is in front of the roof, not through it.");
            int shrineX0 = 1040, shrineX1 = 1475;
            foreach (var wid in new[] { "none", "breeze" })
            {
                Motion(true); var w = W(wid); Wind(w.speed, w.gust);
                _f.ResetFieldNoPrewarm(); Prewarm(20f);
                var s = new Stat(); yield return Measure(s, 1800, false);
                int farOnPlatform = s.farVanish.Count(v => v.at.x >= shrineX0 && v.at.x <= shrineX1 && v.at.y < ParticleArtLabPaths.ZoneDBackEdgeY);
                int farUnder = s.farVanish.Count(v => v.at.x >= shrineX0 && v.at.x <= shrineX1);
                Line($"- {wid}: airborne leaf-frames over mask_shelter: far {100f * s.overShelterFar / Mathf.Max(1, s.airFar):0.0}%, mid {100f * s.overShelterMid / Mathf.Max(1, s.airMid):0.0}%; leaves that fell across the roof line: far {s.roofCrossFar}, mid {s.roofCrossMid}; far leaves that vanished below the shrine {farUnder}, of them above the road edge y 714 (on the shrine's stone platform) {farOnPlatform}");
                Metrics[$"M4_{wid}_roof_far"] = s.roofCrossFar; Metrics[$"M4_{wid}_roof_mid"] = s.roofCrossMid; Metrics[$"M4_{wid}_far_on_platform"] = farOnPlatform;
            }
            Motion(true); Wind(0f, 0f); _f.ResetFieldNoPrewarm(); Prewarm(20f);
            var crop = EvenRect(980f, 0f, 1540f, 780f);
#if UNITY_EDITOR
            using (var clip = new Clip(Path.Combine(EvidenceDir, "M4_shrine_none_after_20s_x2.mp4"), crop.width * 2, crop.height * 2))
            {
                var s = new Stat();
                yield return Measure(s, 600, false, clip, crop, 2);
            }
#endif
            Line("- saved M4_shrine_none_after_20s_x2.mp4 (shrine area, nearest x2)");
        }
    }
}
