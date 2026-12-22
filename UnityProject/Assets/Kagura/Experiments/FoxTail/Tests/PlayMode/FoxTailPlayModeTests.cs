using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using Kagura.Experiments.HiFiIdle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Kagura.Experiments.FoxTail.Tests
{
    /// <summary>Fox tail phase 1: baselines, independence, C-shaped idle, regression, no-jump, presets, performance.</summary>
    public class FoxTailPlayModeTests : FoxTailTestBase
    {
        static readonly StringBuilder Report = new StringBuilder();
        const string ReportFile = "fox_tail_phase1_report.md";

        [OneTimeTearDown]
        public void WriteReport() => AppendReport(ReportFile, "Fox tail phase 1 test report", Report);

        int Idx(int n) => n - 1;

        // ------------------------------------------------------------ modes / baselines
        [UnityTest]
        public IEnumerator Default_IsSingleTail06_LegacyHidden()
        {
            Assert.AreEqual(FoxViewMode.MainTail, _fox.mode);
            Render();
            for (int i = 0; i < 9; i++)
                Assert.AreEqual(i == Idx(6), _fox.Deformers[i].Renderer.enabled, $"tail {i + 1:00} renderer");
            Assert.IsFalse(_fox.legacyBody.enabled, "legacy F01 body must be hidden");
            if (_fox.legacyTassels != null) Assert.IsFalse(_fox.legacyTassels.enabled, "legacy C-lite tassel layer must be hidden");
            Assert.IsTrue(_fox.body.enabled, "clean body must be drawn");
            if (_clite != null) Assert.IsFalse(_clite.Active, "C-lite layers must be off over the clean body (it already contains the tassels)");
            Assert.AreEqual(9, _fox.Deformers[Idx(6)].Renderer.sortingOrder);
            Report.AppendLine("- Default view: single tail 06 (order 9, behind the body at 10); legacy F01 and C-lite layers hidden; C-lite off.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator NoTail_AtRest_MatchesBodyClean()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            _fox.SetMode(FoxViewMode.NoTail); _fox.SnapToTargets();
            _ctrl.EffectEnabled = false; _ctrl.CompleteFade();
            var img = Render();
            var refImg = RenderReference((LoadSprite(FoxTailPaths.BodyEdgePng), 10));
            _ctrl.EffectEnabled = true; _ctrl.CompleteFade();
            int max = MaxDiff(img, refImg), n0 = Diff(img, refImg, 0), n3 = Diff(img, refImg, 3);
            Report.AppendLine($"- No-tail baseline (effect off) vs body_clean_v001 + F01 outline (the drawn body texture) as a plain sprite (Sprite-Lit-Default): max {max}/255, {n0} px differ at all, {n3} px above 3/255 ({Where(img, refImg, 3)}). Tolerance 4/255 = the HiFi C-lite rest tolerance (bilinear sampling of the subdivided mesh vs the full-rect sprite, linear blending).");
            SavePng("baseline_notail_rest.png", img, N, N);
            Assert.LessOrEqual(max, 4);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MainTail_AtRest_MatchesBodyPlusTail06()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            _ctrl.EffectEnabled = false; _ctrl.CompleteFade();
            var img = Render();
            var refImg = RenderReference((LoadSprite(FoxTailPaths.BodyEdgePng), 10), (LoadSprite(FoxTailPaths.TailPng(6)), 9));
            var noTail = RenderReference((LoadSprite(FoxTailPaths.BodyEdgePng), 10));
            _ctrl.EffectEnabled = true; _ctrl.CompleteFade();
            int max = MaxDiff(img, refImg), n0 = Diff(img, refImg, 0), n3 = Diff(img, refImg, 3);
            var d = _fox.Deformers[Idx(6)];
            Report.AppendLine($"- Single-tail baseline (effect off) vs body_clean + approved tail_06 as plain sprites at the same coordinates: max {max}/255, {n0} px differ at all, {n3} px above 3/255 ({Where(img, refImg, 3)}). Root {d.RootPx} (drawn root 610,552), tip {d.TipPx} (drawn tip 306,937).");
            SavePng("baseline_single06_rest.png", img, N, N);
            SavePng("compare_notail_vs_single06_rest.png", SideBySide(noTail, img, N, N), 2 * N, N);
            Assert.LessOrEqual(max, 4);
            Assert.Less((d.RootPx - new Vector2(610, 552)).magnitude, 0.01f, "root must stay on the drawn root at rest");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Legacy_IsTheCurrentHiFiIdle()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            _fox.SetMode(FoxViewMode.Legacy);
            Render();
            Assert.IsFalse(_fox.body.enabled);
            Assert.IsTrue(_fox.Deformers.All(x => !x.Renderer.enabled), "no new tail in Legacy");
            Assert.IsTrue(_fox.legacyBody.enabled, "legacy F01 body drawn");
            if (_clite != null) Assert.IsTrue(_clite.Active, "C-lite restored to its setting (default on)");
            _ctrl.EffectEnabled = false; _ctrl.CompleteFade();
            var img = Render();
            var m = _view.Mode; _view.Mode = CompareMode.Original; var orig = Render(); _view.Mode = m;
            _ctrl.EffectEnabled = true; _ctrl.CompleteFade();
            int max = MaxDiff(img, orig), n3 = Diff(img, orig, 3);
            Report.AppendLine($"- Legacy (old F01 + C-lite v004, effect off) vs F01 Sprite-Lit-Default: max {max}/255, {n3} px above 3/255 (same check and tolerance as the HiFi suite).");
            Assert.LessOrEqual(max, 4);
            _fox.SetMode(FoxViewMode.MainTail);
            Render();
            if (_clite != null) Assert.IsFalse(_clite.Active, "C-lite off again after leaving Legacy");
            yield return null;
        }

        // ------------------------------------------------------------ independence / coverage
        [UnityTest]
        public IEnumerator ToggleOneTail_DoesNotAffectOtherLayers()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            _fox.SetMode(FoxViewMode.Custom);
            foreach (var t in _fox.tails) t.visible = false;
            _fox.tails[Idx(6)].visible = _fox.tails[Idx(1)].visible = _fox.tails[Idx(8)].visible = true;
            _fox.SnapToTargets();
            for (int k = 0; k < 70; k++) Step(1f / 30f);
            var v1 = _fox.Deformers[Idx(1)].CurrentPx.ToArray();
            var v8 = _fox.Deformers[Idx(8)].CurrentPx.ToArray();
            var with = Render();
            var t6 = _fox.Deformers[Idx(6)].CurrentPx;
            float x0 = t6.Min(p => p.x) - 3, x1 = t6.Max(p => p.x) + 3, y0 = t6.Min(p => p.y) - 3, y1 = t6.Max(p => p.y) + 3;
            _fox.tails[Idx(6)].visible = false; _fox.SnapToTargets();
            var without = Render();
            Assert.IsTrue(v1.SequenceEqual(_fox.Deformers[Idx(1)].CurrentPx), "tail 01 changed when 06 was hidden");
            Assert.IsTrue(v8.SequenceEqual(_fox.Deformers[Idx(8)].CurrentPx), "tail 08 changed when 06 was hidden");
            int outside = Diff(with, without, 0, i => { int x = i % N, y = TopY(i); return x < x0 || x > x1 || y < y0 || y > y1; });
            int inside = Diff(with, without, 0);
            Report.AppendLine($"- Hiding tail 06 with 01 + 08 shown (t = 2.33 s): tails 01/08 vertices identical; {inside} px change, {outside} of them outside tail 06's own deformed bounds (+3 px).");
            Assert.AreEqual(0, outside);
            Assert.Greater(inside, 1000);
            yield return null;
        }

        [UnityTest]
        public IEnumerator EveryTail_FullCoverage_NoClipping()
        {
            var sb = new StringBuilder("- Coverage (mesh cells vs opaque texels):");
            foreach (var d in _fox.Deformers)
            {
                sb.Append($" {d.Def.n:00} {d.CoveredOpaquePx}/{d.Def.visiblePx} ({d.VertexCount} v);");
                Assert.AreEqual(d.Def.visiblePx, d.CoveredOpaquePx, $"tail {d.Def.n:00} texels outside its mesh");
            }
            Report.AppendLine(sb.ToString());
            yield return null;
        }

        // ------------------------------------------------------------ C-shaped idle
        [UnityTest]
        public IEnumerator CShape_RootFollowsPelvis_TipLags()
        {
            var phi = new float[FoxTailDeformer.GuideSamples + 1];
            var sb = new StringBuilder("- C-shaped idle, 12 s at 30 fps, defaults (solo each tail):\n");
            for (int n = 1; n <= 9; n++)
            {
                _fox.solo = n; _fox.SetMode(FoxViewMode.Custom); _fox.RestartMotion(); _ctrl.RestartMotion(); _fox.SnapToTargets();
                Step(0f);
                var d = _fox.Deformers[Idx(n)];
                var tip0 = d.TipPx; var root0 = d.RootPx;
                float drift = 0f, rootMove = 0f, tipMax = 0f, midMax = 0f, rootBend = 0f;
                for (int k = 0; k < 360; k++)
                {
                    Step(1f / 30f);
                    var hang = _fox.HangPx(Idx(n));
                    var expected = hang + _fox.RootFollow(hang);
                    drift = Mathf.Max(drift, (d.RootPx - expected).magnitude);
                    rootMove = Mathf.Max(rootMove, (d.RootPx - root0).magnitude);
                    tipMax = Mathf.Max(tipMax, (d.TipPx - tip0).magnitude);
                    _fox.ComputeBend(Idx(n), phi);
                    rootBend = Mathf.Max(rootBend, Mathf.Abs(phi[0]));
                    midMax = Mathf.Max(midMax, Mathf.Abs(phi[phi.Length / 2]));
                }
                sb.AppendLine($"  - tail {n:00}: root drift from the pelvis {drift:0.000} px, root motion (pelvis) {rootMove:0.00} px, tip motion max {tipMax:0.0} px, bend at root {rootBend * Mathf.Rad2Deg:0.000} deg, mid bend max {midMax * Mathf.Rad2Deg:0.0} deg");
                Assert.Less(drift, 0.01f, $"tail {n:00} root left the pelvis hanging point");
                Assert.Less(rootBend, 1e-4f, "no bend at the root");
                Assert.Greater(tipMax, 3f, $"tail {n:00} tip barely moves");
                Assert.Less(tipMax, 160f, $"tail {n:00} tip moves too far");
            }
            _fox.solo = 0;
            Report.Append(sb);
            yield return null;
        }

        [UnityTest]
        public IEnumerator OutOfPhase_vs_InPhase()
        {
            _fox.SetMode(FoxViewMode.AllNine); _fox.SnapToTargets();
            float Spread()
            {
                float sum = 0f; int cnt = 0;
                var phi = new float[FoxTailDeformer.GuideSamples + 1];
                var tips = new float[9];
                for (int k = 0; k < 120; k++)
                {
                    Step(1f / 30f);
                    for (int i = 0; i < 9; i++) { _fox.ComputeBend(i, phi); tips[i] = phi[phi.Length - 1] / Mathf.Max(1e-4f, _fox.Current(i).amplitude * Mathf.Deg2Rad); }
                    float mean = tips.Average();
                    sum += tips.Sum(x => (x - mean) * (x - mean)) / 9f; cnt++;
                }
                return Mathf.Sqrt(sum / cnt);
            }
            float outP = Spread();
            _fox.global.inPhase = true; _fox.SnapToTargets();
            float inP = Spread();
            _fox.global.inPhase = false;
            Report.AppendLine($"- All 9 (stress, provisional): normalised tip-bend spread between tails {outP:0.000} out of phase vs {inP:0.000} in phase (breath / wind terms remain).");
            Assert.Greater(outP, 0.3f);
            Assert.Less(inP, outP * 0.5f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator TwoOverlappingTails_MoveIndependently()
        {
            _fox.SetMode(FoxViewMode.Custom);
            foreach (var t in _fox.tails) t.visible = false;
            _fox.tails[Idx(6)].visible = _fox.tails[Idx(8)].visible = true;
            _fox.tails[Idx(6)].phase = 0f; _fox.tails[Idx(8)].phase = 0.5f;
            _fox.SnapToTargets(); Step(0f);
            var a0 = _fox.Deformers[Idx(6)].TipPx; var b0 = _fox.Deformers[Idx(8)].TipPx;
            float maxRel = 0f;
            for (int k = 0; k < 180; k++)
            {
                Step(1f / 30f);
                var da = _fox.Deformers[Idx(6)].TipPx - a0; var db = _fox.Deformers[Idx(8)].TipPx - b0;
                maxRel = Mathf.Max(maxRel, (da - db).magnitude);
            }
            Report.AppendLine($"- Tails 06 and 08 (overlapping, phases 0 / 0.5, orders {_fox.tails[Idx(6)].order} / {_fox.tails[Idx(8)].order}): relative tip motion up to {maxRel:0.0} px over 6 s: they slide past each other, each on its own layer.");
            Assert.Greater(maxRel, 4f);
            Assert.AreNotEqual(_fox.Deformers[Idx(6)].Renderer.sortingOrder, _fox.Deformers[Idx(8)].Renderer.sortingOrder);
            yield return null;
        }

        // ------------------------------------------------------------ holes / extremes
        [UnityTest]
        public IEnumerator Defaults_And_Extremes_NoFolds()
        {
            // defaults = the product default (ensemble idle); the phase-1 independent swing + flicks is reported for comparison
            _fox.SetMode(FoxViewMode.AllNine); _fox.global.ensemble = true; _fox.SnapToTargets();
            (string text, int flips, float stretch) Run(string label, float seconds)
            {
                var per = new int[9]; var st = new float[9];
                for (int k = 0; k < seconds * 30; k++)
                {
                    Step(1f / 30f);
                    for (int i = 0; i < 9; i++)
                    {
                        var d = _fox.Deformers[i];
                        per[i] = Mathf.Max(per[i], d.CountFlippedTriangles());
                        st[i] = Mathf.Max(st[i], d.MaxEdgeStretch(_fox.Current(i).scale));
                    }
                }
                return ($"  - {label}: max folded triangles per tail [{string.Join(", ", per)}], max edge stretch [{string.Join(", ", st.Select(x => x.ToString("0.00")))}]", per.Max(), st.Max());
            }
            var sb = new StringBuilder("- Holes / folds (triangle winding flips) and stretch, all 9 tails:\n");
            var r0 = Run("defaults (ensemble idle), 20 s", 20f);
            sb.AppendLine(r0.text);
            _fox.global.ensemble = false; _fox.global.activeMoves = true; _fox.SnapToTargets();
            sb.AppendLine(Run("phase-1 independent swing with flicks (reported), 20 s", 20f).text);
            foreach (var t in _fox.tails) { t.amplitude = 30f; t.tipDelay = 1f; }
            _fox.global.masterAmplitude = 2f; _fox.global.activeAmplitude = 30f; _fox.global.activeIntervalSec = 2f; _fox.global.windFollow = 2f; _fox.global.breathFollow = 2f;
            _fox.SnapToTargets();
            sb.AppendLine(Run("extremes (amplitude 30 deg x master 2, tip delay 1, flick 30 deg every 2 s, wind/breath x2), 20 s", 20f).text);
            sb.AppendLine("  (extremes are reported, not gated: they are outside any intended look)");
            Report.Append(sb);
            Assert.AreEqual(0, r0.flips, "folds at the default settings");
            Assert.Less(r0.stretch, 1.6f, "stretch at the default settings (prototype: max 1.39 at 7 deg on tails 04 / 05, padding edges included)");
            yield return null;
        }

        // ------------------------------------------------------------ regression of the body
        [UnityTest]
        public IEnumerator Ground_BootsAndUmbrellaTip_StayPut()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            _ctrl.settings.wind = 1f; _ctrl.settings.gust = 1f; _ctrl.NotifyChanged();
            var rest = Render();
            int worst = 0;
            foreach (float t in new[] { 1.3f, 1.4f, 1.4f, 1.6f })
            {
                Step(t);
                var img = Render();
                worst = Mathf.Max(worst, Diff(rest, img, 2, i => TopY(i) >= 1215));
            }
            Report.AppendLine($"- Ground rows (top-left y >= 1215: boot soles, umbrella tip), windy idle at 1.3-5.7 s vs t 0: {worst} px differ above 2/255.");
            Assert.AreEqual(0, worst);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Expression_StaysInsideTheFace()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            if (_expr == null || _expr.Data == null) Assert.Ignore("expression layer not built");
            Step(1.7f);
            _expr.ForceFrame(_expr.Data.spirit, 17);
            var on = Render();
            _expr.ClearForce();
            var off = Render();
            int inFace = Diff(on, off, 0, i => TopY(i) < 300), outFace = Diff(on, off, 0, i => TopY(i) >= 300);
            Report.AppendLine($"- v005 frame 18 on the clean body: {inFace} px change in the face band (y < 300), {outFace} outside ({Where(on, off, 0, i => TopY(i) >= 300)}).");
            Assert.Greater(inFace, 50);
            Assert.AreEqual(0, outFace);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Body_MovesLikeLegacy_InTheHead()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            // body_clean drops F01's faint outer outline (alpha 5-91) and holds other RGB under alpha 0, so the motion
            // check compares the interior only (opaque >= 250 in both sources, 6 px from any edge); the edge ring is reported.
            var core = OpaqueCore(6);
            var same = SameWeights(10);
            _fox.SetMode(FoxViewMode.NoTail); _fox.SnapToTargets();
            Step(2.1f);
            var clean = Render();
            _fox.SetMode(FoxViewMode.Legacy);
            var legacy = Render();
            int head = Diff(clean, legacy, 4, i => TopY(i) < 300 && core[i] && same[i]), upper = Diff(clean, legacy, 4, i => TopY(i) < 420 && core[i] && same[i]);
            int changed = Diff(clean, legacy, 4, i => TopY(i) < 420 && core[i] && !same[i]);
            int edge = Diff(clean, legacy, 4, i => TopY(i) < 300 && !core[i]);
            Report.AppendLine($"- Clean body vs legacy body at t 2.1 s (same simulation), interior pixels whose mask + weights are identical in both bakes (10 px margin): {head} px differ above 4/255 in y < 300, {upper} px in y < 420. Where removing the old tail ids changed the weights (expected): {changed} px ({Where(clean, legacy, 4, i => TopY(i) < 420 && core[i] && !same[i])}). Edge ring y < 300 (F01 outline restored in the drawn body): {edge} px.");
            Assert.AreEqual(0, upper);
            _fox.SetMode(FoxViewMode.MainTail);
            yield return null;
        }

        static bool[] OpaqueCore(int r)
        {
            var a = LoadSprite(FoxTailPaths.BodyEdgePng).texture.GetPixels32();
            var b = LoadSprite(HiFiIdlePaths.SourcePng).texture.GetPixels32();
            var ok = new bool[a.Length];
            for (int i = 0; i < a.Length; i++) ok[i] = a[i].a >= 250 && b[i].a >= 250;
            var tmp = new bool[a.Length]; var core = new bool[a.Length];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { bool v = true; for (int d = -r; d <= r && v; d++) { int xx = x + d; v = xx >= 0 && xx < N && ok[y * N + xx]; } tmp[y * N + x] = v; }
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { bool v = true; for (int d = -r; d <= r && v; d++) { int yy = y + d; v = yy >= 0 && yy < N && tmp[yy * N + x]; } core[y * N + x] = v; }
            return core;
        }

        static bool[] SameWeights(int r)
        {
#if UNITY_EDITOR
            Color32[] P(string p) => UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(p).GetPixels32();
            var m1 = P(FoxTailPaths.BodyMaskPng); var w1 = P(FoxTailPaths.BodyWeightsPng);
            var m2 = P("Assets/Kagura/Experiments/HiFiIdle/Generated/Clite/hifi_clite_body_mask.png");
            var w2 = P("Assets/Kagura/Experiments/HiFiIdle/Generated/Clite/hifi_clite_body_weights.png");
            var diff = new bool[m1.Length];
            for (int i = 0; i < diff.Length; i++) diff[i] = !m1[i].Equals(m2[i]) || !w1[i].Equals(w2[i]);
            var same = new bool[diff.Length];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                bool ok = true;
                for (int dy = -r; dy <= r && ok; dy++) for (int dx = -r; dx <= r && ok; dx++)
                { int xx = x + dx, yy = y + dy; if (xx >= 0 && yy >= 0 && xx < N && yy < N && diff[yy * N + xx]) ok = false; }
                same[y * N + x] = ok;
            }
            return same;
#else
            return new bool[N * N];
#endif
        }

        // ------------------------------------------------------------ no jumps
        [UnityTest]
        public IEnumerator Pause_Freezes_Resume_NoJump()
        {
            var d = _fox.Deformers[Idx(6)];
            float normal = 0f;
            for (int k = 0; k < 90; k++) { var p = d.TipPx; Step(1f / 30f); normal = Mathf.Max(normal, (d.TipPx - p).magnitude); }
            var frozen = d.CurrentPx.ToArray();
            _ctrl.paused = true;
            for (int k = 0; k < 30; k++) Step(0f);
            Assert.IsTrue(frozen.SequenceEqual(d.CurrentPx), "tail moved while paused");
            _ctrl.paused = false;
            var before = d.TipPx; Step(1f / 30f);
            float first = (d.TipPx - before).magnitude;
            Report.AppendLine($"- Pause: tail frozen for 30 frames; first resumed frame tip step {first:0.00} px (normal max per frame {normal:0.00} px).");
            Assert.LessOrEqual(first, normal * 1.5f + 0.01f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ShowHide_Reset_ModeSwitch_AreSmooth()
        {
            var d = _fox.Deformers[Idx(6)];
            // big change then Reset: the tail glides back (parameter smoothing), no frame jumps more than 1/5 of the way
            _fox.tails[Idx(6)].offset = new Vector2(120f, 0f); _fox.tails[Idx(6)].angle = 40f; _fox.SnapToTargets();
            Step(0f);
            var far = d.RootPx;
            _fox.ResetTail(Idx(6));
            var p0 = d.RootPx; Step(1f / 60f);
            float total = (far - (Vector2)_fox.Rig.Get(6).defaultHang).magnitude, first = (d.RootPx - p0).magnitude;
            for (int k = 0; k < 120; k++) Step(1f / 60f);
            float left = (d.RootPx - _fox.HangPx(Idx(6)) - _fox.RootFollow(_fox.HangPx(Idx(6)))).magnitude;
            // show / hide fades
            _fox.SetMode(FoxViewMode.NoTail);
            Step(1f / 60f);
            float a1 = _fox.Alpha(Idx(6));
            for (int k = 0; k < 30; k++) Step(1f / 60f);
            float a2 = _fox.Alpha(Idx(6));
            _fox.SetMode(FoxViewMode.MainTail);
            Step(1f / 60f);
            float a3 = _fox.Alpha(Idx(6));
            Report.AppendLine($"- Reset after offset 120 px + angle 40 deg: first 60 fps frame moves {first:0.0} of {total:0.0} px, settled to {left:0.00} px after 2 s. Hide fade: alpha {a1:0.00} after 1 frame, {a2:0.00} after 0.5 s; show: {a3:0.00} after 1 frame (fade {_fox.fadeSeconds} s).");
            Assert.Less(first, total * 0.2f);
            Assert.Less(left, 0.5f);
            Assert.Greater(a1, 0.8f); Assert.AreEqual(0f, a2); Assert.Less(a3, 0.2f);
            yield return null;
        }

        // ------------------------------------------------------------ presets
        [UnityTest]
        public IEnumerator Preset_SaveLoad_RoundTrip_UserFilesUntouched()
        {
            var hifi = HiFiIdleController.PresetPath;
            string hifiBefore = File.Exists(hifi) ? File.ReadAllText(hifi) : null;
            var userFox = Path.Combine(Application.dataPath, "Kagura/Experiments/FoxTail/Presets/fox_tail_preset.json");
            string foxBefore = File.Exists(userFox) ? File.ReadAllText(userFox) : null;

            _fox.tails[Idx(3)].visible = true; _fox.tails[Idx(3)].offset = new Vector2(-40f, 12f); _fox.tails[Idx(3)].angle = -25f;
            _fox.tails[Idx(3)].order = 14; _fox.tails[Idx(3)].speed = 0.6f; _fox.global.masterAmplitude = 1.4f;
            var expect = JsonUtility.ToJson(new FoxTailPreset { global = _fox.global, tails = _fox.tails });
            _fox.SavePreset();
            _fox.ResetAll();
            Assert.AreNotEqual(expect, JsonUtility.ToJson(new FoxTailPreset { global = _fox.global, tails = _fox.tails }));
            Assert.IsTrue(_fox.LoadPreset());
            Assert.AreEqual(expect, JsonUtility.ToJson(new FoxTailPreset { global = _fox.global, tails = _fox.tails }));
            Assert.AreEqual(hifiBefore, File.Exists(hifi) ? File.ReadAllText(hifi) : null, "HiFi user preset changed");
            Assert.AreEqual(foxBefore, File.Exists(userFox) ? File.ReadAllText(userFox) : null, "user fox preset changed by the test");
            Report.AppendLine("- Fox preset save / Reset all / load round trip identical (test file in the temp cache); HiFi and user fox presets untouched.");
            yield return null;
        }

        // ------------------------------------------------------------ performance + stress
        [UnityTest]
        public IEnumerator Performance_AllNine()
        {
            _fox.SetMode(FoxViewMode.AllNine); _fox.SnapToTargets();
            for (int k = 0; k < 10; k++) Step(1f / 60f);
            float sum = 0f, max = 0f;
            for (int k = 0; k < 240; k++) { Step(1f / 60f); sum += _fox.LastDeformMs; max = Mathf.Max(max, _fox.LastDeformMs); }
            int verts = _fox.Deformers.Sum(x => x.VertexCount);
            float one = 0f;
            _fox.SetMode(FoxViewMode.MainTail); _fox.SnapToTargets();
            for (int k = 0; k < 240; k++) { Step(1f / 60f); one += _fox.LastDeformMs; }
            Report.AppendLine($"- CPU deform (Editor, PlayMode): all 9 tails {verts} vertices avg {sum / 240f:0.000} ms, max {max:0.000} ms per frame; single tail 06 avg {one / 240f:0.000} ms.");
            Assert.Less(sum / 240f, 4f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Evidence_Stills()
        {
            if (!HasGpu) Assert.Ignore("No GPU");
            // nine tails one by one (solo), 3x3 sheet at 1/2 scale, rest pose + t 2 s
            Step(2f);
            var cells = new Color32[9][];
            for (int n = 1; n <= 9; n++) { _fox.solo = n; _fox.SetMode(FoxViewMode.Custom); _fox.SnapToTargets(); cells[n - 1] = Render(); }
            _fox.solo = 0;
            int c = N / 2, sw = c * 3;
            var sheet = new Color32[sw * sw];
            for (int k = 0; k < 9; k++)
            {
                int ox = (k % 3) * c, oy = (2 - k / 3) * c;
                for (int y = 0; y < c; y++) for (int x = 0; x < c; x++) sheet[(oy + y) * sw + ox + x] = cells[k][(y * 2) * N + x * 2];
            }
            SavePng("nine_tails_solo_sheet.png", sheet, sw, sw);
            _fox.SetMode(FoxViewMode.AllNine); _fox.SnapToTargets();
            SavePng("all_nine_stress_provisional.png", Render(), N, N);
            _fox.SetMode(FoxViewMode.MainTail); _fox.SnapToTargets();
            var single = Render();
            _fox.SetMode(FoxViewMode.NoTail); _fox.SnapToTargets();
            var none = Render();
            var sleeve = new RectInt(190, 330, 420, 380);   // left sleeve over the main tail
            var skirt = new RectInt(380, 540, 460, 420);    // skirt / pelvis / tail roots
            foreach (var (name, r) in new[] { ("left_sleeve", sleeve), ("skirt", skirt) })
            {
                var a = Crop(none, r, 2, out int w, out int h); var b = Crop(single, r, 2, out _, out _);
                SavePng($"closeup_{name}_notail_vs_single_2x.png", SideBySide(a, b, w, h), 2 * w, h);
            }
            yield return null;
        }
    }
}
