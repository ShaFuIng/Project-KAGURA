using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// R07 rain, APPROVED 2026-12-18 (Codex Evidence/Codex/T06/zone_D_rain_r07): R06-C streaks + walkway splashes paired with the
    /// drawn streaks (size / alpha per rate) + R04 impacts + R05 drips / ripples, in ParticleArtLab_D_Rain_R07.unity.
    /// X1: each rate replays Codex's R07 capture (seed 20261217, breeze -65 / 0.35 / 5 s, 20 s prewarm, 360 frames at 30 fps,
    /// one step and ONE draw per frame): visible streaks and paired splash total line by line against *_visible.csv, original
    /// walkway splashes 867 / 1175 / 1486 and paired 473 / 887 / 1324 (written out, Codex README), R04 impacts and R05 water / ring
    /// against the ORIGINAL R04 / R05 captures; per frame every live splash is paired iff its drop's streak is drawn, drawn
    /// splash particles = live paired splashes per stage frame 7-10, size within 10x6 / 12x7 / 14x8, alpha within the rate
    /// multiplier, bottom row on the landing row; frame 180 against Codex's lossless R07 PNG outside the character.
    /// X2: panel handlers: none drains (paired splashes finish their animation), 6-8 switch, Space, R repeatable, heavy -> none,
    /// 4 and Q change drawing only, leaf advanced rebuild keeps one clock. X3: simulated keys 5-8, 4, Q, Space, R.
    /// X4: R04 / historical R05 scenes keep R07 off and draw every splash as before.
    /// </summary>
    public class RainR07PlayModeTests : LabTestBase
    {
        RainFieldR04 _rain;
        LeafField _leaves;
        LabStage _st;
        static readonly string[] Names = { "Light", "Medium", "Heavy" };
        // Codex zone_D_rain_r07 README (12 s): original walkway splash events -> events drawn by R07 (written out, not derived)
        static readonly int[] CodexOriginal = { 867, 1175, 1486 }, CodexPaired = { 473, 887, 1324 };
        static readonly int[,] MaxSplash = { { 10, 6 }, { 12, 7 }, { 14, 8 } };
        static readonly int[] StageFrame = { 7, 8, 9, 10 };
        protected override string ReportTitle => "T06 rain R07 (approved) · zone D · Unity";
        protected override string FileStem => "rain_r07_unity";
        protected override void SetParticlesVisible(bool on) { _rain.SetRenderersEnabled(on); }
        protected override void StepSim(float dt) { _leaves.Step(dt); _rain.Step(dt); }

        IEnumerator Load(string scene = ParticleArtLabPaths.RainR07ScenePath, bool keepPanels = false)
        {
#if UNITY_EDITOR
            Assert.IsTrue(File.Exists(scene), "scene missing: " + scene);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _st = Object.FindFirstObjectByType<LabStage>();
            _leaves = Object.FindFirstObjectByType<LeafField>();
            _rain = Object.FindFirstObjectByType<RainFieldR04>();
            Assert.IsNotNull(_st); Assert.IsNotNull(_leaves); Assert.IsNotNull(_rain);
            _cam = _st.cam; _st.keys = false; _st.SetX(800f);
            foreach (var p in Object.FindObjectsByType<LeafLabPanel>(FindObjectsSortMode.None)) { p.showPanel = false; p.enabled = keepPanels; }
            foreach (var p in Object.FindObjectsByType<RainR04Panel>(FindObjectsSortMode.None)) { p.showPanel = false; p.keys = keepPanels; p.enabled = keepPanels; }
            foreach (var d in Object.FindObjectsByType<ZoneDiagnostics>(FindObjectsSortMode.None)) { d.showPanel = false; d.SetAll(false); }
            if (!keepPanels) { _leaves.autoStep = false; _rain.autoStep = false; }
            _leaves.prewarmSeconds = 20f; _rain.prewarmSeconds = 20f;
            var w = _leaves.settings.wind; w.speed = -65f; w.gust = 0.35f; w.gustPeriod = 5f;
            InitRender();
        }

        void ResetBoth(int rate)
        {
            _rain.ApplyRate(rate);
            _leaves.ResetField();
            _rain.ResetField();
            System.Array.Clear(_rain.hitTotals, 0, 4);
            System.Array.Clear(_rain.waterEvents, 0, 5);
            _rain.contacts.Clear(); _rain.waterLog.Clear(); _rain.rippleFootprint.Clear(); _rain.ringPoints = _rain.clipped = 0;
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-3f, "rain and leaves must share the wind clock");
        }

        static int FirstDiff(IList<string> a, IList<string> b) { for (int i = 0; i < Mathf.Min(a.Count, b.Count); i++) if (a[i] != b[i]) return i; return a.Count == b.Count ? -1 : Mathf.Min(a.Count, b.Count); }
        static string[] Csv(string dir, string file) => File.ReadAllLines(Path.Combine(dir, file)).Where(l => l.Length > 0).ToArray();

        /// <summary>Stage of a walkway splash at its age (R03-B as approved: drawn from 1/30 s after landing for 0.26 s; stage
        /// thresholds 0.18 / 0.46 / 0.74 of the life). -1 = not drawn. Written out here as the expectation.</summary>
        static int ExpectedStage(float age)
        {
            float a = Mathf.Max(0f, age - 1f / 30f);
            if (a >= 0.26f) return -1;
            float ph = a / 0.26f;
            return ph < 0.18f ? 0 : ph < 0.46f ? 1 : ph < 0.74f ? 2 : 3;
        }

        readonly List<RainFieldR04.SplashInfo> _sp = new List<RainFieldR04.SplashInfo>();
        readonly ParticleSystem.Particle[] _pbuf = new ParticleSystem.Particle[8192];

        /// <summary>Per-frame splash checks after the frame's single draw. Returns problems (empty = fine).</summary>
        List<string> CheckSplashes(int k, int frame, ref int maxW, ref int maxH, ref float maxA, ref int pairedLive, ref int unpairedLive)
        {
            var bad = new List<string>();
            _rain.CopySplashes(_sp);
            var want = new int[RainFieldR04.SplashFrames];
            var landRows = new HashSet<int>();
            foreach (var s in _sp)
            {
                bool kept = RainFieldR04.R07Kept(s.id, k);
                if (s.paired != kept) bad.Add($"frame {frame}: splash of drop {s.id} paired {s.paired} but its streak drawn {kept}");
                if (s.paired) pairedLive++; else unpairedLive++;
                int st = ExpectedStage(s.age);
                if (s.paired && st >= 0) { want[StageFrame[st]]++; landRows.Add(Mathf.RoundToInt(s.y)); }
            }
            int drawn = 0;
            float aMax = _rain.settings.splashAlpha * RainFieldR04.R07SplashAlpha[k] + 1e-4f;
            for (int g = RainFieldR04.GSplashBehind; g < RainFieldR04.GroupCount; g++)
            {
                int f = (g - RainFieldR04.GSplashBehind) % RainFieldR04.SplashFrames;
                // group GSplashBehind (art frame 0 behind) also carries the R04 impact / R05 water ink: not walkway splashes
                if (g == RainFieldR04.GSplashBehind) continue;
                int n = _rain.systems[g].GetParticles(_pbuf);
                if (f < 7) { if (n > 0) bad.Add($"frame {frame}: {n} splashes drawn with art frame {f} (R03-B uses 7-10)"); continue; }
                drawn += n;
                for (int i = 0; i < n; i++)
                {
                    var p = _pbuf[i];
                    int w = Mathf.RoundToInt(p.startSize3D.x * ParticleArtLabPaths.ArtPerUnit), h = Mathf.RoundToInt(p.startSize3D.y * ParticleArtLabPaths.ArtPerUnit);
                    maxW = Mathf.Max(maxW, w); maxH = Mathf.Max(maxH, h); maxA = Mathf.Max(maxA, p.startColor.a / 255f);
                    if (w > MaxSplash[k, 0] || h > MaxSplash[k, 1]) bad.Add($"frame {frame}: splash {w}x{h} > {MaxSplash[k, 0]}x{MaxSplash[k, 1]}");
                    if (p.startColor.a / 255f > aMax + 1f / 255f) bad.Add($"frame {frame}: splash alpha {p.startColor.a / 255f:0.000} > {aMax:0.000}");
                    var art = ParticleArtLabPaths.WorldToArt(p.position);
                    float bottom = art.y + h * 0.5f; // the bottom row sits on landing row + 1 (pixel edge)
                    if (!landRows.Contains(Mathf.RoundToInt(bottom - 1f)) || Mathf.Abs(bottom - Mathf.Round(bottom)) > 1e-3f) bad.Add($"frame {frame}: splash bottom {bottom:0.000} is not on a live landing row");
                }
            }
            if (drawn != want.Sum()) bad.Add($"frame {frame}: {drawn} splash particles drawn, {want.Sum()} live paired splashes in their 4 stages");
            for (int f = 7; f <= 10; f++)
            {
                int n = _rain.systems[RainFieldR04.GSplashBehind + f].particleCount + _rain.systems[RainFieldR04.GSplashFront + f].particleCount;
                if (n != want[f]) bad.Add($"frame {frame}: art frame {f}: {n} drawn, {want[f]} expected from the splash ages");
            }
            if (drawn != _rain.LastSplashesDrawn) bad.Add($"frame {frame}: LastSplashesDrawn {_rain.LastSplashesDrawn} != {drawn}");
            return bad;
        }

        /// <summary>Screen rectangle (top-left origin, padded) the character can cover.</summary>
        RectInt CharacterRect(int pad)
        {
            var b = _st.characterRenderer.bounds;
            var a0 = ParticleArtLabPaths.WorldToArt(new Vector3(b.min.x, b.max.y, 0)); var a1 = ParticleArtLabPaths.WorldToArt(new Vector3(b.max.x, b.min.y, 0));
            var s0 = ArtToScreen(a0.x, a0.y); var s1 = ArtToScreen(a1.x, a1.y);
            int x0 = Mathf.Max(0, Mathf.FloorToInt(s0.x) - pad), y0 = Mathf.Max(0, Mathf.FloorToInt(s0.y) - pad);
            int x1 = Mathf.Min(RW, Mathf.CeilToInt(s1.x) + pad), y1 = Mathf.Min(RH, Mathf.CeilToInt(s1.y) + pad);
            return new RectInt(x0, y0, x1 - x0, y1 - y0);
        }

        [UnityTest, Order(1)]
        public IEnumerator X1_Rates_Replay_Codex_R07_Capture()
        {
            yield return Load();
            Assert.IsTrue(_rain.r07, "R07 scene must run R07"); Assert.IsTrue(_rain.r05Water, "R07 includes the R05 drips / ripples");
            Assert.AreEqual(1, _rain.rate, "scene default = medium");
            Line("## X1. R07 against Codex's R07 capture (seed 20261217, breeze -65/0.35/5 s, 20 s prewarm, 360 frames at 30 fps, one step + one draw per frame)");
            for (int k = 0; k < 3; k++)
            {
                ResetBoth(k);
                _rain.recordingHits = true;
                int s0 = _rain.SplashTotal, p0 = _rain.R07PairedTotal;
                Color32[] mid = null; RectInt charRect = default;
                var rows = new List<string> { "frame,R07,pairedTotal,originalTotal,splashParticles" };
                var problems = new List<string>();
                int maxW = 0, maxH = 0, pairedLive = 0, unpairedLive = 0; float maxA = 0f;
#if UNITY_EDITOR
                using (var clip = new Clip(Path.Combine(EvidenceDir, $"R07_{Names[k]}_1080p.mp4"), RW, RH))
#endif
                {
                    for (int i = 0; i < 360; i++)
                    {
                        StepSim(Dt); // the frame's only draw happens inside Step
                        yield return null;
                        rows.Add($"{i},{_rain.LastStreaksDrawn},{_rain.R07PairedTotal - p0},{_rain.SplashTotal - s0},{_rain.LastSplashesDrawn}");
                        problems.AddRange(CheckSplashes(k, i, ref maxW, ref maxH, ref maxA, ref pairedLive, ref unpairedLive));
                        var px = Render();
#if UNITY_EDITOR
                        clip.Add(px);
#endif
                        if (i == 180) { mid = px; charRect = CharacterRect(6); SaveFull($"R07_{Names[k]}_f180.png", px); }
                        if (i % 120 == 0) SaveFull($"R07_{Names[k]}_f{i:000}.png", px);
                    }
                }
                _rain.recordingHits = false;
                File.WriteAllLines(Path.Combine(EvidenceDir, $"R07_{Names[k]}_visible_unity.csv"), rows);
                File.WriteAllLines(Path.Combine(EvidenceDir, $"R07_{Names[k]}_splash_problems.txt"), problems.Take(200));
                // per frame against Codex: R07 streaks drawn and the paired total
                var codex = Csv(ParticleArtLabPaths.RainR07CodexCapture, Names[k] + "_visible.csv");
                var mine = rows.Select(r => { var c = r.Split(','); return $"{c[0]},{c[1]},{c[2]}"; }).ToList();
                var theirs = codex.Select(r => { var c = r.Split(','); return c[0] == "frame" ? "frame,R07,pairedTotal" : $"{c[0]},{c[2]},{c[3]}"; }).ToList();
                int vd = FirstDiff(mine, theirs);
                int original = _rain.SplashTotal - s0, paired = _rain.R07PairedTotal - p0;
                // R04 impacts and R05 water against the ORIGINAL captures (expectations are Codex's files, never regenerated)
                var water = _rain.waterLog.ToArray();
                var codexWater = Csv(ParticleArtLabPaths.RainR05CodexCapture, Names[k] + "_water.csv");
                var hits = _rain.contacts.Select(c => $"{(int)c.z},{(int)c.x},{(int)c.y}").ToArray();
                var r04Hits = Csv(ParticleArtLabPaths.RainR04CodexCapture, Names[k] + "_hits.csv");
                var ring = new HashSet<string>(_rain.rippleFootprint.Select(p => $"{p % 1632},{p / 1632}"));
                var codexRing = new HashSet<string>(Csv(ParticleArtLabPaths.RainR05CodexCapture, Names[k] + "_ring.csv"));
                File.WriteAllLines(Path.Combine(EvidenceDir, $"R07_{Names[k]}_water_unity.csv"), water);
                File.WriteAllLines(Path.Combine(EvidenceDir, $"R07_{Names[k]}_hits_unity.csv"), hits);
                File.WriteAllLines(Path.Combine(EvidenceDir, $"R07_{Names[k]}_ring_unity.csv"), ring.OrderBy(s => s));
                int wd = FirstDiff(water, codexWater), hd = FirstDiff(hits, r04Hits);
                // frame 180 against Codex's lossless PNG: identical outside the character (idle phase may differ inside)
                int outside = -1, inside = -1, rectPx = charRect.width * charRect.height;
                var pngPath = Path.Combine(ParticleArtLabPaths.RainR07CodexCapture, $"R07_{Names[k]}.png");
                if (mid != null && File.Exists(pngPath))
                {
                    var t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes(pngPath));
                    var cp = t.GetPixels32(); Object.Destroy(t);
                    Assert.AreEqual(RW * RH, cp.Length, "Codex PNG size");
                    outside = inside = 0;
                    var diffImg = new Color32[cp.Length];
                    for (int i = 0; i < cp.Length; i++)
                    {
                        var a = mid[i]; var b = cp[i];
                        bool d = a.r != b.r || a.g != b.g || a.b != b.b;
                        int x = i % RW, yTop = RH - 1 - i / RW;
                        bool inChar = charRect.Contains(new Vector2Int(x, yTop));
                        if (d) { if (inChar) inside++; else outside++; }
                        diffImg[i] = d ? (inChar ? new Color32(255, 200, 0, 255) : new Color32(255, 0, 0, 255)) : new Color32((byte)(a.r / 4), (byte)(a.g / 4), (byte)(a.b / 4), 255);
                    }
                    SaveFull($"R07_{Names[k]}_f180_vs_codex_diff.png", diffImg);
                }
                Line($"- {Names[k]}: visible.csv first differing line {(vd < 0 ? "none" : vd.ToString())} ({mine.Count - 1} frames, R07 + pairedTotal columns); walkway splash events original {original} (Codex {CodexOriginal[k]}) -> drawn by R07 {paired} (Codex {CodexPaired[k]}); live splash samples paired {pairedLive} / unpaired {unpairedLive}, none drawn unpaired; max drawn {maxW}x{maxH} (limit {MaxSplash[k, 0]}x{MaxSplash[k, 1]}), max alpha {maxA:0.000}; splash problems {problems.Count}; R05 water first diff {(wd < 0 ? "none" : wd.ToString())} ({water.Length} events); ring {ring.Count} px same set {ring.SetEquals(codexRing)}; R04 impacts first diff {(hd < 0 ? "none" : hd.ToString())} ({hits.Length}); frame 180 vs Codex PNG: {outside} px differ outside the character box {charRect} ({rectPx} px box, {inside} px differ inside)");
                Metrics[$"{Names[k]}_original"] = original; Metrics[$"{Names[k]}_paired"] = paired; Metrics[$"{Names[k]}_f180_outside_diff"] = outside; Metrics[$"{Names[k]}_f180_inside_diff"] = inside;
                Metrics[$"{Names[k]}_max_splash"] = $"{maxW}x{maxH}"; Metrics[$"{Names[k]}_splash_problems"] = problems.Count;
                Assert.AreEqual(-1, vd, $"{Names[k]}: visible streak / paired count differs from Codex's {Names[k]}_visible.csv at line {vd}");
                Assert.AreEqual(CodexOriginal[k], original, $"{Names[k]}: original walkway splash events changed");
                Assert.AreEqual(CodexPaired[k], paired, $"{Names[k]}: paired walkway splash events");
                Assert.AreEqual(0, problems.Count, $"{Names[k]}: {problems.FirstOrDefault()}");
                Assert.Greater(pairedLive, 0); Assert.Greater(k == 2 ? pairedLive : unpairedLive, 0, "both paired and hidden splashes expected");
                Assert.AreEqual(-1, wd, $"{Names[k]}: R05 water event line {wd} differs from the original R05 capture");
                Assert.IsTrue(ring.SetEquals(codexRing), $"{Names[k]}: ripple pixel set differs from the original R05 capture");
                Assert.AreEqual(-1, hd, $"{Names[k]}: R04 impact line {hd} differs from the original R04 capture");
                Assert.AreEqual(0, outside, $"{Names[k]}: frame 180 differs from Codex's R07 PNG outside the character");
            }
            Line("- saved R07_{Light,Medium,Heavy}_1080p.mp4 (360 frames, leaves on), f000/f120/f180/f240 PNG, f180 diff vs Codex (red = outside character box, amber = inside), *_visible_unity.csv, water / hits / ring CSV");
        }

        [UnityTest, Order(2)]
        public IEnumerator X2_Operations_Handlers()
        {
            yield return Load(keepPanels: true);
            Line("\n## X2. Panel handlers (panel enabled; one clock)");
            var panel = Object.FindFirstObjectByType<RainR04Panel>(); var lp = Object.FindFirstObjectByType<LeafLabPanel>();
            Assert.IsNotNull(panel); Assert.IsTrue(panel.driveClock); Assert.AreSame(panel, lp.transport);
            panel.ResetAll();
            for (int i = 0; i < 20; i++) { yield return null; Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f, "one clock"); }
            // 6-8 switch: rate, streak profile and splash multipliers follow at once; sim keeps going, no reset
            int rr = _rain.ResetCount;
            for (int k = 0; k < 3; k++)
            {
                _rain.ApplyRate(k);
                for (int i = 0; i < 15; i++) yield return null;
                Assert.AreEqual(k, _rain.streakProfile); Assert.AreEqual(RainFieldR04.RateIntensity[k], _rain.settings.intensity, 1e-6f);
                Assert.LessOrEqual(_rain.LastStreaksDrawn, _rain.LastStreaksConsidered);
            }
            Assert.AreEqual(rr, _rain.ResetCount, "switching rate must not reset");
            // heavy -> none: no new drops / splashes / pairs, paired splashes finish their animation, everything drains
            _rain.ApplyRate(2); for (int i = 0; i < 30; i++) yield return null;
            _rain.ApplyRate(-1);
            int p0 = _rain.R07PairedTotal, s0 = _rain.SplashTotal; float t = 0f;
            var seenStages = new HashSet<int>();
            while (panel.Draining && t < 10f)
            {
                yield return null; t += Dt;
                _rain.CopySplashes(_sp); foreach (var s in _sp) if (s.paired) seenStages.Add(ExpectedStage(s.age));
            }
            Assert.IsFalse(panel.Draining, "rain did not drain after none");
            Assert.AreEqual(0, _rain.AliveDrops + _rain.AliveSplashes + _rain.AliveBeads + _rain.AliveHits);
            int dp = _rain.R07PairedTotal - p0, ds = _rain.SplashTotal - s0;
            Assert.AreEqual(rr, _rain.ResetCount, "none must not reset");
            Line($"- heavy -> none: drops in the air finished, {ds} late walkway landings ({dp} paired) played their stages {string.Join("/", seenStages.Where(x => x >= 0).OrderBy(x => x))} to the end, all gone after {t:0.00} s, no reset");
            // Space: both clocks stop
            _rain.ApplyRate(1); panel.ResetAll();
            panel.TogglePause(); float ts = _rain.SimTime, tl = _leaves.SimTime; int drawn = _rain.LastStreaksDrawn;
            for (int i = 0; i < 15; i++) yield return null;
            Assert.AreEqual(ts, _rain.SimTime); Assert.AreEqual(tl, _leaves.SimTime); Assert.AreEqual(drawn, _rain.LastStreaksDrawn);
            panel.TogglePause();
            // R: prewarmed restart, repeatable (streaks drawn and paired total too)
            panel.ResetAll(); int a1 = _rain.LastStreaksDrawn, b1 = _rain.R07PairedTotal, c1 = _rain.AliveSplashes, d1 = _rain.AliveBeads; float t1 = _rain.SimTime;
            for (int i = 0; i < 20; i++) yield return null;
            panel.ResetAll();
            Assert.AreEqual(t1, _rain.SimTime, 1e-3f); Assert.AreEqual(a1, _rain.LastStreaksDrawn); Assert.AreEqual(b1, _rain.R07PairedTotal); Assert.AreEqual(c1, _rain.AliveSplashes); Assert.AreEqual(d1, _rain.AliveBeads);
            Line($"- Space pauses both clocks; R = prewarmed restart, repeatable (t {t1:0.00} s, streaks {a1}, paired {b1}, splashes {c1}, drips {d1})");
            // 4 (impacts) and Q (drips / ripples) change drawing only: two runs, one toggling, same events
            var runs = new List<string>[2];
            panel.SetPaused(true);
            for (int pass = 0; pass < 2; pass++)
            {
                _rain.impacts = true; _rain.r05Visible = true;
                ResetBoth(1); _rain.recordingHits = true; int q0 = _rain.R07PairedTotal;
                var l = new List<string>();
                for (int i = 0; i < 150; i++)
                {
                    if (pass == 1 && i == 30) _rain.impacts = false; if (pass == 1 && i == 60) _rain.r05Visible = false;
                    if (pass == 1 && i == 100) { _rain.impacts = true; _rain.r05Visible = true; }
                    StepSim(Dt);
                    l.Add($"{_rain.LastStreaksDrawn},{_rain.R07PairedTotal - q0},{_rain.AliveBeads},{_rain.AliveHits}");
                }
                _rain.recordingHits = false;
                l.AddRange(_rain.waterLog); l.AddRange(_rain.contacts.Select(c => $"h{(int)c.z},{(int)c.x},{(int)c.y}"));
                runs[pass] = l;
            }
            panel.SetPaused(false);
            CollectionAssert.AreEqual(runs[0], runs[1], "4 / Q changed the simulation");
            Line($"- 4 and Q hidden for part of 5 s: streaks, paired totals, drips, impacts and event logs identical ({runs[0].Count} lines)");
            // leaf advanced controls (rebuild after a settings change) restart the rain with them: one clock, atlas kept
            panel.ResetAll(); for (int i = 0; i < 10; i++) yield return null;
            var atlas = lp.CurrentLeafSet;
            lp.SetOptionalShapes(true, true); yield return null;
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f, "leaf rebuild must restart the rain on the same clock");
            Assert.AreEqual(atlas, lp.CurrentLeafSet);
            lp.SetOptionalShapes(false, false); yield return null;
            panel.ResetAll(); yield return null;
            Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f); Assert.IsTrue(_rain.r07);
            Line("- leaf advanced rebuild (04 / 07 on, then off) restarts rain and leaves together; atlas kept; R restores; R07 still on");
        }

        [UnityTest, Order(3)]
        public IEnumerator X3_Simulated_Keys()
        {
            yield return Load(keepPanels: true);
            Line("\n## X3. Simulated keyboard: 6 7 8 5, 4, Q, Space, R");
            var panel = Object.FindFirstObjectByType<RainR04Panel>();
            var savedBg = InputSystem.settings.backgroundBehavior; var savedEd = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var kb = InputSystem.AddDevice<Keyboard>("KaguraSimKeyboardR07"); kb.MakeCurrent();
            try
            {
                yield return null;
                IEnumerator Press(Key key)
                {
                    InputSystem.QueueStateEvent(kb, new KeyboardState(key)); yield return null;
                    Assert.IsTrue(kb[key].isPressed, $"simulated {key} not delivered");
                    InputSystem.QueueStateEvent(kb, new KeyboardState()); yield return null;
                }
                int rr = _rain.ResetCount;
                yield return Press(Key.Digit6); Assert.AreEqual(0, _rain.rate);
                yield return Press(Key.Digit8); Assert.AreEqual(2, _rain.rate);
                yield return Press(Key.Digit7); Assert.AreEqual(1, _rain.rate);
                yield return Press(Key.Digit4); Assert.IsFalse(_rain.impacts); yield return Press(Key.Digit4); Assert.IsTrue(_rain.impacts);
                yield return Press(Key.Q); Assert.IsFalse(_rain.r05Visible); yield return Press(Key.Q); Assert.IsTrue(_rain.r05Visible);
                Assert.AreEqual(rr, _rain.ResetCount, "keys 4 / 6-8 / Q must not reset");
                yield return Press(Key.Space); Assert.IsTrue(panel.Paused); float t = _rain.SimTime; yield return null; yield return null; Assert.AreEqual(t, _rain.SimTime);
                yield return Press(Key.Space); Assert.IsFalse(panel.Paused);
                yield return Press(Key.R); Assert.AreEqual(rr + 1, _rain.ResetCount, "R resets once");
                yield return Press(Key.Digit5); Assert.AreEqual(-1, _rain.rate);
                Assert.AreEqual(_leaves.SimTime, _rain.SimTime, 1e-4f); Assert.IsTrue(_rain.r07);
                Line("- 6/8/7 set light/heavy/medium, 4 and Q toggle drawing (no reset), Space pauses both clocks, R resets once, 5 = none; one clock, R07 stays on");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                InputSystem.settings.backgroundBehavior = savedBg; InputSystem.settings.editorInputBehaviorInPlayMode = savedEd;
            }
        }

        [UnityTest, Order(4)]
        public IEnumerator X4_R04_And_R05_Scenes_Keep_R07_Off()
        {
            Line("\n## X4. R04 and historical R05 scenes: R07 off, every splash and every streak drawn as before");
            foreach (var scene in new[] { ParticleArtLabPaths.RainR04ScenePath, ParticleArtLabPaths.RainR05ScenePath })
            {
                yield return Load(scene);
                Assert.IsFalse(_rain.r07, scene + ": R07 must be off");
                Assert.AreEqual(scene == ParticleArtLabPaths.RainR05ScenePath, _rain.r05Water);
                ResetBoth(2);
                int unpaired = 0, frames = 0;
                for (int i = 0; i < 120; i++)
                {
                    StepSim(Dt);
                    _rain.CopySplashes(_sp);
                    int live = _sp.Count(s => ExpectedStage(s.age) >= 0); unpaired += _sp.Count(s => !s.paired);
                    Assert.AreEqual(live, _rain.LastSplashesDrawn, $"{Path.GetFileName(scene)} frame {i}: every live splash must be drawn when R07 is off");
                    frames++;
                }
                Assert.Greater(unpaired, 0);
                Line($"- {Path.GetFileName(scene)}: r07 off, r05Water {_rain.r05Water}; {frames} heavy frames, unpaired splashes still drawn ({unpaired} samples)");
            }
        }
    }
}
