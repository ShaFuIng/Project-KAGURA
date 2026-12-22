using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Kagura.Experiments.ToriiPass;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// ENV-02 leaves in the stand-alone test scene (E backdrop, hand-placed TEST clusters; not a zone emitter).
    /// Fixed seed, manual 1/30 s steps. Evidence: KAGURA_PAL_EVIDENCE.
    /// </summary>
    public class LeafLabPlayModeTests : LabTestBase
    {
        LeafField _f;
        ToriiPassController _tp;

        protected override string ReportTitle => "Particle Art Lab · ENV-02 leaves · PlayMode measurements (stand-alone test scene)";
        protected override string FileStem => "leaf";
        protected override void SetParticlesVisible(bool on) => _f.SetRenderersEnabled(on);
        protected override void StepSim(float dt) => _f.Step(dt);

        // manifest sprite_size (opaque bbox inside the 64 px cell)
        static readonly Vector2Int[] SpriteSize =
            { new Vector2Int(49, 45), new Vector2Int(46, 41), new Vector2Int(58, 20), new Vector2Int(51, 43),
              new Vector2Int(46, 45), new Vector2Int(46, 44), new Vector2Int(54, 51), new Vector2Int(51, 41) };
        // hand-off table (percent), rows far / mid / near
        static readonly float[] Table =
        {
            22, 16, 16, 0, 9, 15, 5, 17,
            20, 15, 15, 4, 9, 15, 5, 17,
            19, 15, 15, 5, 10, 14, 5, 17,
        };
        static readonly string[] LayerName = { "far", "mid", "near" };

        IEnumerator Load()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ParticleArtLabPaths.LeafScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _f = Object.FindFirstObjectByType<LeafField>();
            _tp = Object.FindFirstObjectByType<ToriiPassController>();
            Assert.IsNotNull(_f, "LeafField missing");
            Assert.IsNotNull(_tp, "backdrop scene controller missing");
            Assert.IsNull(Object.FindFirstObjectByType<SakuraPetalField>(), "the leaf test scene must not contain a sakura field");
            _cam = _tp.cam;
            _f.autoStep = false;
            _f.prewarmSeconds = 0f;
            _f.settings.wind = new WindSettings();
            _f.settings.shape = -1; _f.settings.enableGinkgo = true; _f.settings.enableThreeLobed = true; _f.settings.behindCharacter = false;
            _f.frozenLayerLook = false;
            _f.ApplySorting();
            _f.ResetField();
            var panel = Object.FindFirstObjectByType<LeafLabPanel>();
            if (panel != null) panel.showPanel = false;
            InitRender();
        }

        void Wind(float speed, float gust) { _f.settings.wind.speed = speed; _f.settings.wind.gust = gust; }

        // ------------------------------------------------------------------ L1. eight shapes x three sizes
        [UnityTest, Order(1)]
        public IEnumerator L1_EightShapes_ThreeSizes_Static()
        {
            yield return Load();
            Line("## L1. Eight shapes at the three layer sizes (1920x1080 render, upright, approved colours, no layer tint)");
            float[] px = _f.settings.layerPx;
            Line($"- lab baseline sizes (user 2026-12-17; hand-off file says 12 / 16 / 24): far {px[0]} px, mid {px[1]} px, near {px[2]} px; shares {string.Join(" / ", _f.settings.layerShare)}");
            Assert.AreEqual(24f, px[0]); Assert.AreEqual(32f, px[1]); Assert.AreEqual(48f, px[2]);

            // on the night sky (rows 24 / 62 / 100 art px, above the torii roof) and on the dark forest (left)
            var places = new (string id, float x0, float spacing, float y0, float rowGap)[] { ("night_sky", 420f, 100f, 24f, 38f), ("dark_forest", 40f, 52f, 290f, 44f) };
            foreach (var pl in places)
            {
                _f.ShowLineup(pl.x0, pl.spacing, pl.y0, pl.rowGap);
                yield return null;
                var withP = Render(); var without = RenderWithoutParticles();
                var sb = new StringBuilder();
                var weak = new List<string>();
                for (int layer = 0; layer < 3; layer++)
                {
                    sb.Append($"- {pl.id} {px[layer]:0} px: ");
                    for (int k = 0; k < 8; k++)
                    {
                        var c = ArtToScreen(pl.x0 + pl.spacing * k, pl.y0 + pl.rowGap * layer);
                        int half = Mathf.CeilToInt(px[layer]) / 2 + 3;
                        var win = new RectInt(Mathf.FloorToInt(c.x) - half, Mathf.FloorToInt(c.y) - half, half * 2, half * 2);
                        var set = ChangedSet(withP, without, win);
                        var box = ChangedBox(withP, without, win, out int cnt);
                        float ew = SpriteSize[k].x * px[layer] / 64f, eh = SpriteSize[k].y * px[layer] / 64f;
                        float contrast = set.Count == 0 ? 0f : set.Average(i => Mathf.Abs(Luma(withP[i]) - Luma(without[i])));
                        int strong = set.Count(i => Mathf.Abs(Luma(withP[i]) - Luma(without[i])) > 24f);
                        sb.Append($"{k + 1:00} {box.width}x{box.height} ({ew:0.#}x{eh:0.#}) px {cnt} ΔY {contrast:0} strong {strong}; ");
                        Metrics[$"lineup_{pl.id}_{LayerName[layer]}_{k + 1:00}_px"] = cnt;
                        Metrics[$"lineup_{pl.id}_{LayerName[layer]}_{k + 1:00}_dY"] = contrast;
                        if (pl.id != "night_sky" && strong < 6) weak.Add($"{k + 1:00}@{px[layer]:0}px ({strong} strong px)");
                        if (pl.id == "night_sky")
                        {
                            Assert.Greater(cnt, 0, $"shape {k + 1} not visible at {px[layer]} px on {pl.id}");
                            Assert.LessOrEqual(Mathf.Abs(box.width - ew), 3f, $"shape {k + 1} width at {px[layer]} px");
                            Assert.LessOrEqual(Mathf.Abs(box.height - eh), 3f, $"shape {k + 1} height at {px[layer]} px");
                        }
                    }
                    Line(sb.ToString()); sb.Clear();
                }
                if (pl.id != "night_sky")
                {
                    Line(weak.Count == 0 ? $"- {pl.id}: every shape has at least 6 clearly different px (ΔY > 24) at every size"
                                         : $"- {pl.id} READABILITY WARNING (fewer than 6 px with ΔY > 24): {string.Join(", ", weak)}");
                    Metrics[$"lineup_{pl.id}_weak_count"] = weak.Count;
                }
                var a = ArtToScreen(pl.x0 - 40f, pl.y0 - 24f); var b = ArtToScreen(pl.x0 + pl.spacing * 7 + 40f, pl.y0 + pl.rowGap * 2 + 26f);
                var r = new RectInt((int)a.x, Mathf.Max(0, (int)a.y), (int)(b.x - a.x), (int)(b.y - Mathf.Max(0f, a.y)));
                var c1 = Crop(withP, r, 1, out int w1, out int h1); Save($"L01_leaves_8x3_{pl.id}_1to1.png", c1, w1, h1);
                var c4 = Crop(withP, r, 4, out int w4, out int h4); Save($"L01_leaves_8x3_{pl.id}_x4.png", c4, w4, h4);
                if (pl.id == "night_sky") SaveFull("L01_leaves_8x3_1080p.png", withP);
            }
            Line("- columns: measured opaque bbox (expected from sprite_size×px/64), changed px, mean luminance change ΔY (0-255), px with ΔY > 24");
            Line("- saved L01_leaves_8x3_{night_sky,dark_forest}_{1to1,x4}.png (rows top to bottom: far, mid, near size), L01_leaves_8x3_1080p.png");
        }

        // ------------------------------------------------------------------ L2. sampling statistics
        [UnityTest, Order(2)]
        public IEnumerator L2_Sampling_Layers_And_Shapes()
        {
            yield return Load();
            Line("\n## L2. Depth and shape sampling (hand-off shape table; depth shares = lab baseline 20/70/10)");
            var s = _f.settings.Clone();
            const int N = 400000;
            var rng = new System.Random(12345);
            var cnt = new int[24]; var layerN = new int[3];
            for (int i = 0; i < N; i++) { s.Sample(rng, out int layer, out int k); layerN[layer]++; if (k >= 0) cnt[layer * 8 + k]++; }
            float[] share = { 20f, 70f, 10f };
            for (int layer = 0; layer < 3; layer++)
            {
                float got = 100f * layerN[layer] / N;
                var sb = new StringBuilder($"- {LayerName[layer]}: share {got:0.00}% (table {share[layer]}%); shapes ");
                Assert.AreEqual(share[layer], got, 0.4f, LayerName[layer] + " share");
                for (int k = 0; k < 8; k++)
                {
                    float p = 100f * cnt[layer * 8 + k] / Mathf.Max(1, layerN[layer]);
                    sb.Append($"{k + 1:00} {p:0.0}% ({Table[layer * 8 + k]}) ");
                    Assert.AreEqual(Table[layer * 8 + k], p, 1.2f, $"{LayerName[layer]} shape {k + 1}");
                    Metrics[$"sample_{LayerName[layer]}_{k + 1:00}_pct"] = p;
                }
                Metrics[$"sample_{LayerName[layer]}_share_pct"] = got;
                Line(sb.ToString());
            }
            Assert.AreEqual(0, cnt[LeafLabSettings.Far * 8 + LeafLabSettings.Ginkgo], "04 ginkgo sampled on the far layer");
            Line($"- {N} draws: far 04 ginkgo = {cnt[3]} (must be 0)");

            // zone switches: 04 and 07 off, remaining weights renormalised
            s.enableGinkgo = false; s.enableThreeLobed = false;
            cnt = new int[24]; layerN = new int[3];
            for (int i = 0; i < N; i++) { s.Sample(rng, out int layer, out int k); layerN[layer]++; if (k >= 0) cnt[layer * 8 + k]++; }
            for (int layer = 0; layer < 3; layer++)
            {
                float rest = 0f; for (int k = 0; k < 8; k++) if (k != 3 && k != 6) rest += Table[layer * 8 + k];
                var sb = new StringBuilder($"- 04 + 07 off, {LayerName[layer]}: ");
                for (int k = 0; k < 8; k++)
                {
                    float p = 100f * cnt[layer * 8 + k] / Mathf.Max(1, layerN[layer]);
                    float want = k == 3 || k == 6 ? 0f : 100f * Table[layer * 8 + k] / rest;
                    sb.Append($"{k + 1:00} {p:0.0}% ({want:0.0}) ");
                    Assert.AreEqual(want, p, 1.2f, $"renormalised {LayerName[layer]} shape {k + 1}");
                }
                Line(sb.ToString());
            }
            // forcing ginkgo only: the far layer must emit nothing rather than a far ginkgo
            s.enableGinkgo = true; s.shape = LeafLabSettings.Ginkgo; int farAny = 0;
            for (int i = 0; i < 20000; i++) { s.Sample(rng, out int layer, out int k); if (layer == LeafLabSettings.Far && k >= 0) farAny++; }
            Assert.AreEqual(0, farAny, "single-shape ginkgo leaked onto the far layer");

            // the running field: 300 s at 8 leaves / s, counted per layer and shape as emitted
            _f.settings.rate = 8f; Wind(-65f, 0.35f);
            _f.ResetFieldNoPrewarm();
            for (int i = 0; i < 9000; i++) { _f.Step(Dt); if (i % 1500 == 0) yield return null; }
            int total = _f.EmittedTotal;
            var per = new int[3]; for (int i = 0; i < 24; i++) per[i / 8] += _f.EmittedByCell[i];
            Line($"- field run 300 s at 8 /s: emitted {total} (gust bursts {_f.BurstCount}, {_f.EmittedBurst} leaves); far {100f * per[0] / total:0.0}% · mid {100f * per[1] / total:0.0}% · near {100f * per[2] / total:0.0}%; far 04 = {_f.EmittedByCell[3]}");
            Assert.AreEqual(0, _f.EmittedByCell[3], "field emitted a far ginkgo");
            Assert.AreEqual(20f, 100f * per[0] / total, 3f); Assert.AreEqual(70f, 100f * per[1] / total, 3f); Assert.AreEqual(10f, 100f * per[2] / total, 2.5f);
            Metrics["field_emitted_300s"] = total; Metrics["field_far_pct"] = 100f * per[0] / total; Metrics["field_mid_pct"] = 100f * per[1] / total; Metrics["field_near_pct"] = 100f * per[2] / total;
            _f.settings.rate = LeafLabSettings.DefaultRate;
        }

        // ------------------------------------------------------------------ L3. motion: no wind / breeze / gust
        [UnityTest, Order(3)]
        public IEnumerator L3_Motion_None_Breeze_Gust_Recordings()
        {
            yield return Load();
            Line("\n## L3. Motion (same seed, 20 s prewarm, 20 s recorded each; rate 1.3 /s = lab baseline, user 2026-12-17; hand-off D value was 0.65)");
            var cases = new (string id, float speed, float gust)[] { ("none", 0f, 0f), ("breeze", -65f, 0.35f), ("gust", -110f, 0.9f) };
            var grid = new List<(Color32[], int, int)>();
            foreach (var c in cases)
            {
                Wind(c.speed, c.gust);
                _f.ResetFieldNoPrewarm(); Prewarm(20f);
                var prevY = new Dictionary<uint, float>();
                int frames = 0, aliveSum = 0, aliveMax = 0, glideFrames = 0, dropFrames = 0, risingFrames = 0, leafFrames = 0;
                var layerSum = new int[3];
                float maxRise = 0f, gustMax = 0f;
                Color32[] trails = null, still = null;
                yield return Run(20f, $"L03_leaves_{c.id}_20s.mp4", i =>
                {
                    var info = _f.Inspect();
                    frames++; aliveSum += info.Count; aliveMax = Mathf.Max(aliveMax, info.Count);
                    gustMax = Mathf.Max(gustMax, _f.GustAt(ParticleArtLabPaths.ArtW * 0.5f));
                    foreach (var p in info)
                    {
                        layerSum[p.layer]++;
                        if (p.landed) continue;
                        leafFrames++;
                        if (p.mode == 1) glideFrames++; else if (p.mode == 2) dropFrames++;
                        if (prevY.TryGetValue(p.id, out float y0) && p.art.y < y0 - 0.01f) { risingFrames++; maxRise = Mathf.Max(maxRise, (y0 - p.art.y) / Dt); }
                        prevY[p.id] = p.art.y;
                    }
                    if (i % 3 == 0)
                    {
                        var withP = Render(); var without = RenderWithoutParticles();
                        if (trails == null) { trails = (Color32[])without.Clone(); for (int k = 0; k < trails.Length; k++) trails[k] = new Color32((byte)(trails[k].r / 3), (byte)(trails[k].g / 3), (byte)(trails[k].b / 3), 255); }
                        for (int k = 0; k < withP.Length; k++) if (Diff(withP[k], without[k])) trails[k] = withP[k];
                        if (i == 297) still = withP;
                    }
                });
                Save($"L03_leaves_{c.id}_trails.png", trails, RW, RH);
                SaveFull($"L03_leaves_{c.id}_t30s.png", still);
                grid.Add((Downscale(trails, RW, RH, 2, out int dw, out int dh), dw, dh));
                float mean = aliveSum / (float)frames;
                Line($"- {c.id} (wind {c.speed:0} px/s, gust {c.gust:0.00}): alive mean {mean:0.0} max {aliveMax} (far {layerSum[0] / (float)frames:0.0} · mid {layerSum[1] / (float)frames:0.0} · near {layerSum[2] / (float)frames:0.00}); " +
                     $"emitted {_f.EmittedTotal} in 40 s (bursts {_f.BurstCount}, {_f.EmittedBurst} leaves), landed {_f.LandedTotal}, left sides {_f.LeftScreenTotal}, lifted out the top {_f.LiftedOutTotal}; " +
                     $"airborne leaf-frames: glide {100f * glideFrames / Mathf.Max(1, leafFrames):0.0}% · drop {100f * dropFrames / Mathf.Max(1, leafFrames):0.0}% · moving up {100f * risingFrames / Mathf.Max(1, leafFrames):0.0}% (max {maxRise:0} px/s); gust excess peak {gustMax:0.00}");
                Metrics[$"leaf_{c.id}_alive_mean"] = mean; Metrics[$"leaf_{c.id}_alive_max"] = aliveMax; Metrics[$"leaf_{c.id}_emitted_40s"] = _f.EmittedTotal;
                Metrics[$"leaf_{c.id}_bursts"] = _f.BurstCount; Metrics[$"leaf_{c.id}_landed"] = _f.LandedTotal; Metrics[$"leaf_{c.id}_rising_pct"] = 100f * risingFrames / Mathf.Max(1, leafFrames);
                Metrics[$"leaf_{c.id}_glide_pct"] = 100f * glideFrames / Mathf.Max(1, leafFrames); Metrics[$"leaf_{c.id}_max_rise_px_s"] = maxRise;
                Assert.Greater(glideFrames, 0, c.id + ": no glide observed"); Assert.Greater(dropFrames, 0, c.id + ": no drop observed");
                if (c.id == "none") { Assert.AreEqual(0, _f.BurstCount, "gust burst without wind"); Assert.AreEqual(0, risingFrames, "leaf rising without wind"); Assert.Greater(_f.LandedTotal, 0, "no leaf landed"); }
                if (c.id == "gust")
                {
                    Assert.Greater(risingFrames, 0, "gust never lifts a leaf"); Assert.Greater(_f.BurstCount, 0, "no gust burst in 40 s");
                    // round 3 had 0 landings in gusts (leaves carried up like a conveyor): gusts must toss leaves, not hold them up
                    Assert.GreaterOrEqual(_f.LandedTotal, Mathf.CeilToInt(0.15f * _f.EmittedTotal), "gust: fewer than 15% of the leaves land in 40 s (leaves swept away / held aloft)");
                    Assert.Less(100f * risingFrames / Mathf.Max(1, leafFrames), 30f, "gust: leaves rise too much of the time");
                }
                Assert.Less(mean, 45f, "leaf density should stay below the sakura field (about 45 alive)");
            }
            var img = Stack(grid, false, out int GW, out int GH);
            Save("L03_leaves_trails_none_breeze_gust.png", img, GW, GH);

            // gust bursts keep the hand-off gap
            Wind(-110f, 0.9f); _f.ResetFieldNoPrewarm();
            var burstTimes = new List<float>(); int last = 0;
            for (int i = 0; i < 3600; i++) { _f.Step(Dt); if (_f.BurstCount != last) { burstTimes.Add(_f.SimTime); last = _f.BurstCount; } if (i % 900 == 0) yield return null; }
            float minGap = float.MaxValue; for (int i = 1; i < burstTimes.Count; i++) minGap = Mathf.Min(minGap, burstTimes[i] - burstTimes[i - 1]);
            Line($"- gust bursts in 120 s: {burstTimes.Count}, shortest gap {(burstTimes.Count > 1 ? minGap.ToString("0.0") : "n/a")} s (hand-off: at least {_f.settings.gustMinGap} s), {_f.EmittedBurst} extra leaves ({_f.settings.gustExtraMin}-{_f.settings.gustExtraMax} each)");
            if (burstTimes.Count > 1) Assert.GreaterOrEqual(minGap, _f.settings.gustMinGap - 0.05f);
            Assert.That(_f.EmittedBurst, Is.InRange(burstTimes.Count * _f.settings.gustExtraMin, burstTimes.Count * _f.settings.gustExtraMax));
            Metrics["leaf_gust_bursts_120s"] = burstTimes.Count;
            Line("- saved L03_leaves_{none,breeze,gust}_20s.mp4, *_t30s.png, *_trails.png (leaf positions every 0.1 s over a darkened frame), L03_leaves_trails_none_breeze_gust.png");
        }

        // ------------------------------------------------------------------ L4. reset / replay
        [UnityTest, Order(4)]
        public IEnumerator L4_Reset_Replay()
        {
            yield return Load();
            Line("\n## L4. Reset and fixed-seed replay");
            Wind(-110f, 0.9f); _f.settings.rate = 2f;
            int systems = Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length;
            string Sig() => string.Join(";", _f.Inspect().Select(p => $"{p.layer}:{p.shape}:{p.art.x:0.00},{p.art.y:0.00}").OrderBy(x => x));
            _f.ResetFieldNoPrewarm(); Prewarm(12f);
            string first = Sig(); int alive = _f.AliveCount, mism = 0;
            for (int i = 0; i < 10; i++)
            {
                _f.ResetFieldNoPrewarm();
                Assert.AreEqual(0, _f.AliveCount, "Reset left leaves behind");
                Prewarm(12f);
                if (Sig() != first) mism++;
                yield return null;
            }
            int after = Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length;
            Line($"- 10× Reset → 0 leaves immediately; 12 s replay (gusty wind, 2 /s) alive {alive}, identical layer / shape / position {10 - mism}/10; ParticleSystems in scene {systems} → {after}");
            Metrics["leaf_reset_identical"] = 10 - mism; Metrics["leaf_particle_systems"] = after;
            Assert.AreEqual(0, mism); Assert.AreEqual(LeafField.SystemCount, systems); Assert.AreEqual(systems, after);
            _f.settings.rate = LeafLabSettings.DefaultRate;
        }

        // ------------------------------------------------------------------ L5. landing: rest, fade, depth band
        [UnityTest, Order(5)]
        public IEnumerator L5_Landing_Rest_And_Fade()
        {
            yield return Load();
            Line("\n## L5. Landing");
            Wind(0f, 0f); _f.settings.rate = 3f;
            _f.ResetFieldNoPrewarm();
            var landedAt = new Dictionary<uint, float>(); var gone = new List<float>(); var landY = new List<float>();
            var fullAlphaFor = new Dictionary<uint, float>(); float farMaxY = 0f; int midLanded = 0;
            for (int i = 0; i < 1800; i++)
            {
                _f.Step(Dt);
                var info = _f.Inspect();
                var ids = new HashSet<uint>();
                foreach (var p in info)
                {
                    ids.Add(p.id);
                    if (p.layer == LeafField.Far) farMaxY = Mathf.Max(farMaxY, p.art.y);
                    if (p.layer != LeafField.Mid || !p.landed) continue;
                    if (!landedAt.ContainsKey(p.id)) { landedAt[p.id] = _f.SimTime; landY.Add(p.art.y); fullAlphaFor[p.id] = 0f; midLanded++; }
                    if (p.alpha >= 0.99f) fullAlphaFor[p.id] = _f.SimTime - landedAt[p.id];
                }
                foreach (var kv in landedAt.ToList()) if (!ids.Contains(kv.Key)) { gone.Add(_f.SimTime - kv.Value); landedAt.Remove(kv.Key); }
                if (i % 600 == 0) yield return null;
            }
            Assert.Greater(gone.Count, 3, "too few mid leaves completed their landing in 60 s");
            float stay = _f.settings.groundStay, fade = _f.settings.groundFade;
            float restMean = fullAlphaFor.Values.Where(v => v > 0f).DefaultIfEmpty(0f).Average();
            Line($"- mid leaves landed {midLanded}; on the ground for {gone.Min():0.00}..{gone.Max():0.00} s (setting: rest {stay} + fade {fade} = {stay + fade:0.00} s); full opacity for about {restMean:0.00} s after touching down");
            Line($"- mid landing y {landY.Min():0.0}..{landY.Max():0.0} (ground {_f.groundY} ± {_f.settings.groundBand}); far deepest y {farMaxY:0.0} (floor back edge {_f.farGroundY} ± {_f.settings.groundBand})");
            Metrics["leaf_ground_time_min"] = gone.Min(); Metrics["leaf_ground_time_max"] = gone.Max(); Metrics["leaf_land_y_min"] = landY.Min(); Metrics["leaf_land_y_max"] = landY.Max();
            Assert.AreEqual(stay + fade, gone.Min(), 0.12f); Assert.AreEqual(stay + fade, gone.Max(), 0.12f);
            Assert.GreaterOrEqual(landY.Min(), _f.groundY - _f.settings.groundBand - 0.01f); Assert.LessOrEqual(landY.Max(), _f.groundY + _f.settings.groundBand + 0.01f);
            Assert.LessOrEqual(farMaxY, _f.farGroundY + _f.settings.groundBand + 0.01f);
            _f.settings.rate = LeafLabSettings.DefaultRate;
        }

        // ------------------------------------------------------------------ L6. occlusion, blending
        [UnityTest, Order(6)]
        public IEnumerator L6_Occlusion_And_Blending()
        {
            yield return Load();
            Line("\n## L6. Layer order and blending");
            var parts = new List<(Color32[], int, int)>();
            (int vis, int tot) Probe(int layer, float ax, float ay, string what)
            {
                _f.ResetFieldNoPrewarm(); _f.PlaceStatic(0, ax, ay, 0f, layer);
                var withP = Render(); var without = RenderWithoutParticles();
                _tp.gateFront.enabled = false; _tp.characterRenderer.enabled = false;
                var refWith = Render(); var refWithout = RenderWithoutParticles();
                _tp.gateFront.enabled = true; _tp.characterRenderer.enabled = true;
                var c = ArtToScreen(ax, ay);
                var win = new RectInt((int)c.x - 20, (int)c.y - 20, 40, 40);
                ChangedBox(withP, without, win, out int vis); ChangedBox(refWith, refWithout, win, out int tot);
                parts.Add((Crop(withP, new RectInt((int)c.x - 40, (int)c.y - 40, 80, 80), 4, out int w, out int h), w, h));
                Line($"- {what}: visible {vis}/{tot} px");
                return (vis, tot);
            }
            var a = Probe(LeafField.Mid, 620f, 520f, "mid leaf on the front (left) pillar, must be hidden");
            Assert.Greater(a.tot, 0); Assert.AreEqual(0, a.vis);
            var b = Probe(LeafField.Near, 620f, 520f, "near leaf on the front pillar, must be fully visible");
            Assert.AreEqual(b.tot, b.vis);
            var full = Render(); _tp.characterRenderer.enabled = false; var noChar = Render(); _tp.characterRenderer.enabled = true;
            var cb = ChangedBox(full, noChar, new RectInt(0, 0, RW, RH), out _);
            var body = ScreenToArt(cb.x + cb.width * 0.5f, cb.y + cb.height * 0.45f);
            var m = Probe(LeafField.Mid, body.x, body.y, $"mid leaf on the character's body ({body.x:0},{body.y:0}), drawn in front");
            Assert.Greater(m.vis, 0);
            var f = Probe(LeafField.Far, body.x, body.y, "far leaf at the same spot, must be behind the character");
            Assert.Less(f.vis, Mathf.Max(1, f.tot / 4));
            Save("L06_leaf_layers_midpillar_nearpillar_midbody_farbody_x4.png", Stack(parts, false, out int W, out int H), W, H);
            foreach (var ps in _f.systems)
            {
                var r = ps.GetComponent<ParticleSystemRenderer>();
                Assert.AreEqual("Sprite-Lit-Default", r.sharedMaterial.name, "leaves must use the normal alpha-blended sprite material");
                Assert.IsFalse(ps.trails.enabled); Assert.IsFalse(ps.lights.enabled); Assert.IsFalse(ps.emission.enabled);
            }
            Line("- material Sprite-Lit-Default on all 24 systems (normal alpha blend), no trails / lights; saved L06_*_x4.png");
            yield return null;
        }

        // ------------------------------------------------------------------ L7. counts and timing
        [UnityTest, Order(7)]
        public IEnumerator L7_Performance_Counts()
        {
            yield return Load();
            Line("\n## L7. Particle counts and timing (Editor Play Mode, this machine)");
            foreach (var (name, rate) in new[] { ("default 1.3 /s, breeze", LeafLabSettings.DefaultRate), ("stress 4 /s, gusty", 4f) })
            {
                _f.settings.rate = rate; if (rate > 2f) Wind(-110f, 0.9f); else Wind(-65f, 0.35f);
                _f.ResetFieldNoPrewarm(); Prewarm(20f);
                _f.autoStep = true; Time.captureFramerate = 0;
                var dts = new List<float>(); var steps = new List<float>(); int maxAlive = 0;
                for (int i = 0; i < 300; i++) { yield return null; dts.Add(Time.unscaledDeltaTime * 1000f); steps.Add(_f.LastStepMs); maxAlive = Mathf.Max(maxAlive, _f.AliveCount); }
                _f.autoStep = false; Time.captureFramerate = 30;
                dts.Sort(); steps.Sort();
                Line($"- {name}: alive max {maxAlive}; frame time median {dts[150]:0.00} ms, p95 {dts[285]:0.00} ms; leaf step median {steps[150]:0.000} ms, p95 {steps[285]:0.000} ms");
                Metrics[$"leaf_perf_{rate:0.00}_alive_max"] = maxAlive; Metrics[$"leaf_perf_{rate:0.00}_step_ms_p95"] = steps[285]; Metrics[$"leaf_perf_{rate:0.00}_frame_ms_median"] = dts[150];
            }
            Line($"- GPU {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}); Editor frame times include the editor itself");
            _f.settings.rate = LeafLabSettings.DefaultRate;
        }
    }
}
