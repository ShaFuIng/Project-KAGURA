using System.Collections;
using System.Collections.Generic;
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
    /// Zone D forest approach (approved zone_D_v001): layers, stations, seven masks + anchors (data and diagnostic view only,
    /// no water effect is produced), and ENV-02 leaves from the zone's 127 broadleaf points. Scene default = approved v001
    /// sprites; v002 / v003 candidates are swapped in at runtime only. Lab baseline: 24/32/48 px, depth 20/70/10, 1.3 leaves/s,
    /// gust lift budget + drift cap, 04 / 07 off in normal mode. Fixed seed, manual 1/30 s steps.
    /// </summary>
    public class ZoneDPlayModeTests : LabTestBase
    {
        LeafField _f;
        LabStage _st;
        ZoneDiagnostics _dg;
        Sprite[] _v1, _v2, _v3;

        protected override string ReportTitle => "Particle Art Lab · zone D forest approach · ENV-02 leaves (v001 / v003) · PlayMode measurements";
        protected override string FileStem => "zoneD";
        protected override void SetParticlesVisible(bool on) => _f.SetRenderersEnabled(on);
        protected override void StepSim(float dt) => _f.Step(dt);

        const float ColourStrong = 40f;
        static readonly Dictionary<string, (int count, RectInt box)> ExpectedMasks = new Dictionary<string, (int, RectInt)>
        {
            { "canopy", (12509, new RectInt(159, 0, 1334, 294)) },
            { "drip", (10, new RectInt(1046, 395, 448, 10)) },
            { "eave", (1422, new RectInt(1025, 346, 474, 66)) },
            { "ground", (1632, new RectInt(0, 747, 1632, 1)) },
            { "shelter", (105727, new RectInt(1060, 349, 415, 316)) },
            { "wet", (55208, new RectInt(0, 714, 1632, 62)) },
            { "basin", (961, new RectInt(1208, 581, 143, 9)) },
        };

        static Sprite[] LoadSheet(string asset)
        {
#if UNITY_EDITOR
            return AssetDatabase.LoadAllAssetsAtPath(asset).OfType<Sprite>().OrderBy(s => s.name).ToArray();
#else
            return new Sprite[0];
#endif
        }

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
            Assert.IsNotNull(_f, "LeafField missing"); Assert.IsNotNull(_st, "LabStage missing"); Assert.IsNotNull(_dg, "ZoneDiagnostics missing");
            Assert.IsNull(Object.FindFirstObjectByType<SakuraPetalField>(), "zone D must not contain sakura");
            _cam = _st.cam;
            _st.keys = false;
            _st.SetX(800f);
            _f.autoStep = false; _f.prewarmSeconds = 0f;
            Wind(-65f, 0.35f);
            _f.ApplySorting();
            foreach (var p in Object.FindObjectsByType<LeafLabPanel>(FindObjectsSortMode.None)) p.showPanel = false;
            _dg.showPanel = false; _dg.SetAll(false);
            InitRender();
            _v1 = (Sprite[])_f.shapes.Clone();
            _v2 = LoadSheet(ParticleArtLabPaths.LeafV002SheetAsset);
            _v3 = LoadSheet(ParticleArtLabPaths.LeafV003SheetAsset);
            Assert.AreEqual(8, _v2.Length, "v002 candidate not imported"); Assert.AreEqual(8, _v3.Length, "v003 candidate not imported");
            _f.ResetFieldNoPrewarm();
        }

        void Wind(float speed, float gust) { var w = _f.Wind; w.speed = speed; w.gust = gust; }

        static float Dist(Color32 a, Color32 b) { float dr = a.r - b.r, dg = a.g - b.g, db = a.b - b.b; return Mathf.Sqrt(dr * dr + dg * dg + db * db); }

        (int changed, int strong) Probe(Color32[] withP, Color32[] without, Vector2 art, float cellPx)
        {
            var c = ArtToScreen(art.x, art.y);
            int half = Mathf.CeilToInt(cellPx * 0.5f) + 2, changed = 0, strong = 0;
            for (int y = Mathf.Max(0, (int)c.y - half); y < Mathf.Min(RH, (int)c.y + half); y++)
                for (int x = Mathf.Max(0, (int)c.x - half); x < Mathf.Min(RW, (int)c.x + half); x++)
                {
                    int i = Idx(x, y);
                    if (!Diff(withP[i], without[i])) continue;
                    changed++; if (Dist(withP[i], without[i]) > ColourStrong) strong++;
                }
            return (changed, strong);
        }

        (int readable, int total) Readable(Color32[] withP, Color32[] without)
        {
            int readable = 0, total = 0;
            foreach (var p in _f.Inspect())
            {
                if (p.alpha < 0.99f) continue;
                if (p.art.x < 12f || p.art.x > ParticleArtLabPaths.ArtW - 12f || p.art.y < 12f || p.art.y > ParticleArtLabPaths.ArtH - 12f) continue;
                float px = _f.settings.layerPx[p.layer];
                total++;
                if (Probe(withP, without, p.art, px).strong >= 0.12f * px * px) readable++;
            }
            return (readable, total);
        }

        Dictionary<uint, Vector4> Snapshot()
        {
            var d = new Dictionary<uint, Vector4>();
            var buf = new ParticleSystem.Particle[64];
            for (int i = 0; i < _f.systems.Length; i++)
            {
                var ps = _f.systems[i];
                if (ps == null || ps.particleCount == 0) continue;
                if (buf.Length < ps.particleCount) buf = new ParticleSystem.Particle[ps.particleCount * 2];
                int n = ps.GetParticles(buf);
                for (int j = 0; j < n; j++) d[buf[j].randomSeed] = new Vector4(buf[j].position.x, buf[j].position.y, buf[j].rotation, i);
            }
            return d;
        }

        RectInt ArtRect(float x0, float y0, float x1, float y1)
        {
            var a = ArtToScreen(x0, y0); var b = ArtToScreen(x1, y1);
            int ax = Mathf.Clamp((int)a.x, 0, RW - 1), ay = Mathf.Clamp((int)a.y, 0, RH - 1);
            int w = Mathf.Clamp((int)b.x, ax + 1, RW) - ax, h = Mathf.Clamp((int)b.y, ay + 1, RH) - ay;
            return new RectInt(ax, ay, Mathf.Max(2, w & ~1), Mathf.Max(2, h & ~1));
        }

        RectInt CharacterBox(out Color32[] full, out Color32[] noChar)
        {
            full = Render(); _st.characterRenderer.enabled = false; noChar = Render(); _st.characterRenderer.enabled = true;
            return ChangedBox(full, noChar, new RectInt(0, 0, RW, RH), out _);
        }

        Rect ToArt(RectInt r) => new Rect(r.x / (float)RW * ParticleArtLabPaths.ArtW, r.y / (float)RH * ParticleArtLabPaths.ArtH, r.width / (float)RW * ParticleArtLabPaths.ArtW, r.height / (float)RH * ParticleArtLabPaths.ArtH);

        // ------------------------------------------------------------------ D1. layers vs the approved view
        [UnityTest, Order(1)]
        public IEnumerator D1_Layers_Match_Approved_View()
        {
            yield return Load();
            Line("## D1. Back + front layers against the approved view.png (leaves and character off)");
            _f.SetRenderersEnabled(false); _st.characterRenderer.enabled = false;
            var composite = Render();
            _st.back.enabled = false; _st.front.enabled = false; _st.viewReference.enabled = true;
            var view = Render();
            _st.viewReference.enabled = false; _st.back.enabled = true; _st.front.enabled = true;
            int diff = 0, maxD = 0;
            for (int i = 0; i < composite.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(composite[i].r - view[i].r), Mathf.Max(Mathf.Abs(composite[i].g - view[i].g), Mathf.Abs(composite[i].b - view[i].b)));
                if (d > 0) diff++; maxD = Mathf.Max(maxD, d);
            }
            SaveFull("D01_zoneD_layers_no_leaves_no_character.png", composite);
            _st.characterRenderer.enabled = true; _f.SetRenderersEnabled(true);
            Line($"- 1920x1080 render: px different from view.png {diff} of {composite.Length} (largest channel difference {maxD}); sorting back {_st.back.sortingOrder}, character {_st.characterRenderer.sortingOrder}, front {_st.front.sortingOrder}; leaves far {_f.sortFar} · mid {_f.sortMid} · near {_f.sortNear}");
            Metrics["d_view_diff_px"] = diff; Metrics["d_view_max_channel_diff"] = maxD;
            Assert.AreEqual(0, _st.back.sortingOrder); Assert.AreEqual(10, _st.characterRenderer.sortingOrder); Assert.AreEqual(20, _st.front.sortingOrder);
            Assert.LessOrEqual(maxD, 2, "back + front do not reproduce the approved view");
            Assert.AreEqual(1.53f, _cam.orthographicSize, 1e-4f);
        }

        // ------------------------------------------------------------------ D2. three stations
        [UnityTest, Order(2)]
        public IEnumerator D2_Stations()
        {
            yield return Load();
            Line("\n## D2. Character stations 340 / 800 / 1280 (feet Y=747, 288 px frame); screenshots without and with v003 leaves");
            _f.SetShapeSprites(_v3); _f.ResetFieldNoPrewarm(); Prewarm(30f);
            var crops = new List<(Color32[], int, int)>();
            foreach (int x in _st.stations)
            {
                _st.SetX(x);
                yield return null; yield return null;
                _f.SetRenderersEnabled(false);
                var cb = CharacterBox(out var full, out _);
                _st.front.enabled = false; CharacterBox(out var fullNoFront, out var noCharNoFront); _st.front.enabled = true;
                int total = ChangedSet(fullNoFront, noCharNoFront, new RectInt(0, 0, RW, RH)).Count;
                var fullAgain = Render(); _st.characterRenderer.enabled = false; var noChar = Render(); _st.characterRenderer.enabled = true;
                int visible = ChangedSet(fullAgain, noChar, new RectInt(0, 0, RW, RH)).Count;
                var feet = ScreenToArt(cb.x + cb.width * 0.5f, cb.yMax);
                float hArt = cb.height / (float)RH * ParticleArtLabPaths.ArtH;
                bool shelterFeet = _dg.IsActive("shelter", x, 740);
                Line($"- X={x}: character {cb.width * ParticleArtLabPaths.ArtW / (float)RW:0}x{hArt:0} art px; centre x {feet.x:0.0}, lowest opaque row y {feet.y:0.0}; hidden by the front layer {total - visible} of {total} px; mask_shelter at the feet {(shelterFeet ? "yes" : "no")}");
                Metrics[$"d_station_{x}_feet_y"] = feet.y; Metrics[$"d_station_{x}_height_art"] = hArt; Metrics[$"d_station_{x}_hidden_by_front_px"] = total - visible;
                Assert.AreEqual(747f, feet.y, 2.5f, $"feet line at X={x}");
                Assert.AreEqual(x, feet.x, 30f, $"character centre at X={x}");
                Assert.That(hArt, Is.InRange(230f, 290f));
                SaveFull($"D02_station_X{x}_no_leaves.png", full);
                _f.SetRenderersEnabled(true);
                yield return null;
                var withLeaves = Render();
                SaveFull($"D02_station_X{x}_v003_leaves.png", withLeaves);
                crops.Add((Crop(withLeaves, ArtRect(x - 220f, 330f, x + 220f, 850f), 1, out int w, out int h), w, h));
            }
            Save("D02_stations_340_800_1280_v003_leaves_1to1.png", Stack(crops, false, out int W, out int H), W, H);
            _st.SetX(800f); _f.SetShapeSprites(_v1);
            Line("- NOT TESTED 未測: umbrella open / close and walking (no umbrella animation in this rig)");
            Line("- saved D02_station_X{340,800,1280}_{no_leaves,v003_leaves}.png, D02_stations_*_1to1.png");
        }

        // ------------------------------------------------------------------ D3. seven masks + anchors
        [UnityTest, Order(3)]
        public IEnumerator D3_Masks_And_Anchors_Diagnostics()
        {
            yield return Load();
            Line("\n## D3. Seven masks: data, coordinate alignment, diagnostic view (no rain, drip, splash, ripple or mist is produced)");
            _f.SetRenderersEnabled(false);
            _st.character.gameObject.SetActive(false); // the whole animated rig (all its renderers) would otherwise count as overlay change
            var plain = Render();
            Assert.AreEqual(7, _dg.maskNames.Length);
            var tiles = new List<(Color32[], int, int)>();
            for (int m = 0; m < _dg.maskNames.Length; m++)
            {
                string name = _dg.maskNames[m];
                int active = _dg.CountActive(m);
                _dg.SetAll(false); _dg.show[m] = true; _dg.Apply();
                yield return null;
                var img = Render();
                var box = ChangedBox(img, plain, new RectInt(0, 0, RW, RH), out int changed);
                var a0 = ScreenToArt(box.xMin, box.yMin); var a1 = ScreenToArt(box.xMax, box.yMax);
                var e = ExpectedMasks[name];
                float err = Mathf.Max(Mathf.Max(Mathf.Abs(a0.x - e.box.xMin), Mathf.Abs(a0.y - e.box.yMin)), Mathf.Max(Mathf.Abs(a1.x - e.box.xMax), Mathf.Abs(a1.y - e.box.yMax)));
                SaveFull($"D03_mask_{m + 1}_{name}.png", img);
                tiles.Add((Downscale(img, RW, RH, 3, out int dw, out int dh), dw, dh));
                Line($"- mask_{name}: active px {active} (Python on the approved file: {e.count}); overlay changes {changed} screen px; overlay box in art px x {a0.x:0.0}..{a1.x:0.0}, y {a0.y:0.0}..{a1.y:0.0} vs mask x {e.box.xMin}..{e.box.xMax}, y {e.box.yMin}..{e.box.yMax} (largest edge offset {err:0.0} art px)");
                Metrics[$"d_mask_{name}_active"] = active; Metrics[$"d_mask_{name}_overlay_edge_err_art"] = err;
                Assert.AreEqual(e.count, active, "mask_" + name + " active pixel count");
                Assert.Greater(changed, 0, "overlay of mask_" + name + " is not visible");
                Assert.LessOrEqual(err, 2.5f, "mask_" + name + " overlay is not aligned with the art (coordinate conversion)");
            }
            var rows = new List<(Color32[], int, int)>();
            for (int r = 0; r < 3; r++) { var part = tiles.Skip(r * 3).Take(3).ToList(); if (part.Count > 0) rows.Add((Stack(part, false, out int rw, out int rh), rw, rh)); }
            Save("D03_masks_grid.png", Stack(rows, true, out int GW, out int GH), GW, GH);
            _st.character.gameObject.SetActive(true);
            _dg.SetAll(true);
            yield return null; yield return null;
            var all = Render();
            SaveFull("D03_all_masks_and_anchors.png", all);
            Save("D03_shrine_eave_drip_basin_x3.png", Crop(all, ArtRect(1000, 320, 1520, 780), 3, out int sw, out int sh), sw, sh);
            _dg.SetAll(false);
            // basin area without overlays, and with only mask_basin: are the ladles and the stone rim left out?
            yield return null;
            var basinPlain = Render();
            _dg.show[_dg.MaskIndex("basin")] = true; _dg.Apply(); yield return null;
            var basinMask = Render();
            _dg.SetAll(false);
            var bp = new List<(Color32[], int, int)> { (Crop(basinPlain, ArtRect(1180, 550, 1380, 620), 6, out int b1w, out int b1h), b1w, b1h), (Crop(basinMask, ArtRect(1180, 550, 1380, 620), 6, out int b2w, out int b2h), b2w, b2h) };
            Save("D03_basin_plain_vs_mask_x6.png", Stack(bp, true, out int BW, out int BH), BW, BH);

            int drip = _dg.MaskIndex("drip"), eave = _dg.MaskIndex("eave"), ground = _dg.MaskIndex("ground"), shelter = _dg.MaskIndex("shelter"), wet = _dg.MaskIndex("wet"), basin = _dg.MaskIndex("basin"), canopy = _dg.MaskIndex("canopy");
            int groundRows = 0, groundOff = 0;
            for (int x = 0; x < ParticleArtLabPaths.ArtW; x++) { if (_dg.IsActive(ground, x, 747)) groundRows++; if (_dg.IsActive(ground, x, 746) || _dg.IsActive(ground, x, 748)) groundOff++; }
            Line($"- ground: row 747 active on {groundRows}/1632 columns, rows 746 / 748 on {groundOff}");
            Assert.AreEqual(ParticleArtLabPaths.ArtW, groundRows); Assert.AreEqual(0, groundOff);
            var sb = new StringBuilder();
            for (int i = 0; i < _dg.drip.Length; i++)
            {
                var d = _dg.drip[i]; var im = i < _dg.impact.Length ? _dg.impact[i] : d;
                bool on = false; for (int dy = -3; dy <= 3; dy++) for (int dx = -3; dx <= 3; dx++) on |= _dg.IsActive(drip, (int)d.x + dx, (int)d.y + dy);
                int eaveY = -1; for (int y = (int)d.y; y >= (int)d.y - 20 && eaveY < 0; y--) if (_dg.IsActive(eave, (int)d.x, y)) eaveY = y;
                int landing = _dg.FirstActiveBelow(ground, (int)im.x, (int)d.y);
                sb.Append($"drip ({d.x:0},{d.y:0}) on mask_drip {(on ? "yes" : "NO")}, eave line {(eaveY < 0 ? "none within 20 px above" : $"y {eaveY}")}; impact ({im.x:0},{im.y:0}) on mask_wet {(_dg.IsActive(wet, (int)im.x, (int)im.y) ? "yes" : "no")}, ground line below impact x at y {landing}, horizontal offset drip→impact {im.x - d.x:+0;-0} px; ");
                Assert.IsTrue(on, "drip anchor not on mask_drip");
            }
            Line("- " + sb);
            foreach (var c in _dg.basinCenters)
            {
                int row = 0; for (int x = -6; x <= 6; x++) if (_dg.IsActive(basin, (int)c.x + x, (int)c.y)) row++;
                bool dripOver = _dg.drip.Any(d => Mathf.Abs(d.x - c.x) < 8f);
                Line($"- basin centre ({c.x:0},{c.y:0}): in mask_basin {(_dg.IsActive(basin, (int)c.x, (int)c.y) ? "yes" : "NO")}, 13 px row through it active {row}/13; a drip anchor above it {(dripOver ? "YES (would trigger ripples)" : "no (drips do not trigger basin ripples)")}");
                Assert.IsTrue(_dg.IsActive(basin, (int)c.x, (int)c.y));
            }
            foreach (var r in _dg.shelterRects)
            {
                int inside = 0, area = 0;
                for (int y = (int)r.y; y <= (int)r.w; y += 2) for (int x = (int)r.x; x <= (int)r.z; x += 2) { area++; if (_dg.IsActive(shelter, x, y)) inside++; }
                Line($"- anchors shelter rect ({r.x:0},{r.y:0})-({r.z:0},{r.w:0}): {100f * inside / Mathf.Max(1, area):0}% active in mask_shelter (midground shelter area; rect = rough, mask = pixel truth)");
                Metrics["d_shelter_rect_in_mask_pct"] = 100f * inside / Mathf.Max(1, area);
            }
            foreach (var l in _dg.lights) Line($"- light ({l.x:0},{l.y:0}): on wet {_dg.IsActive(wet, (int)l.x, (int)l.y)}, on shelter {_dg.IsActive(shelter, (int)l.x, (int)l.y)} (lantern position for later local glow; nothing drawn)");
            int wetTop = -1; for (int y = 0; y < 918 && wetTop < 0; y++) if (_dg.IsActive(wet, 800, y)) wetTop = y;
            int wetBottom = -1; for (int y = 917; y >= 0 && wetBottom < 0; y--) if (_dg.IsActive(wet, 800, y)) wetBottom = y;
            Line($"- wet stone at X=800: rows {wetTop}..{wetBottom} (road back edge {ParticleArtLabPaths.ZoneDBackEdgeY:0}, front stone starts {ParticleArtLabPaths.ZoneDFrontStartY:0}); canopy points used by the leaf field {_f.emitPoints.Length}, all on mask_canopy {_f.emitPoints.All(p => _dg.IsActive(canopy, (int)p.x, (int)p.y))}");
            Line("- NOT TESTED 未測 by request: rain, eave drips, splashes, basin ripples, mist (no formal water art made). Only mask data and positions were verified.");
            Line("- saved D03_mask_{1..7}_*.png, D03_masks_grid.png, D03_all_masks_and_anchors.png, D03_shrine_eave_drip_basin_x3.png, D03_basin_plain_vs_mask_x6.png (overlays / markers are debug drawings, not art)");
            _f.SetRenderersEnabled(true);
        }

        // ------------------------------------------------------------------ D4. v001 vs v003 in zone D, D forest backdrops, all-8 diagnostic
        [UnityTest, Order(4)]
        public IEnumerator D4_Versions_And_Forest_Readability()
        {
            yield return Load();
            Line("\n## D4. v001 approved vs v003 candidate in zone D (normal mode: 04 / 07 off; breeze; same seed; 20 s prewarm, 20 s recorded)");
            var sets = new[] { _v1, _v3 }; string[] ids = { "v001", "v003" };
            var stills = new List<Color32[]>(); var snaps = new List<Dictionary<uint, Vector4>>();
            for (int v = 0; v < 2; v++)
            {
                _f.SetShapeSprites(sets[v]); _f.ResetFieldNoPrewarm(); Prewarm(20f);
                int samples = 0, readable = 0, total = 0;
                yield return Run(20f, $"D04_zoneD_{ids[v]}_breeze_20s.mp4", i =>
                {
                    if (i % 15 != 0) return;
                    var r = Readable(Render(), RenderWithoutParticles()); readable += r.readable; total += r.total; samples++;
                });
                var still = Render(); stills.Add(still); snaps.Add(Snapshot());
                SaveFull($"D04_zoneD_{ids[v]}_t40s.png", still);
                Line($"- {ids[v]}: readable {readable}/{total} leaf-samples ({100f * readable / Mathf.Max(1, total):0.0}%) over {samples} sampled frames");
                Metrics[$"d_{ids[v]}_readable_pct"] = 100f * readable / Mathf.Max(1, total);
            }
            Assert.AreEqual(snaps[0].Count, snaps[1].Count);
            foreach (var kv in snaps[0]) { Assert.IsTrue(snaps[1].TryGetValue(kv.Key, out var o)); Assert.AreEqual(0f, (kv.Value - o).magnitude, 1e-4f); }
            Line($"- identity check: {snaps[0].Count} particles identical in both runs (only the sprites differ)");
            var half = stills.Select(st => (Downscale(st, RW, RH, 2, out int dw, out int dh), dw, dh)).ToList();
            Save("D04_zoneD_side_by_side_v001__v003_half.png", Stack(half, false, out int W, out int H), W, H);
            var regions = new (string id, RectInt r)[] { ("left_forest", ArtRect(100, 60, 620, 460)), ("shrine", ArtRect(1000, 0, 1520, 520)), ("road", ArtRect(400, 560, 1000, 840)) };
            foreach (var rg in regions)
                Save($"D04_crop_{rg.id}_v001__v003_x2.png", Stack(stills.Select(st => (Crop(st, rg.r, 2, out int cw, out int ch), cw, ch)).ToList(), false, out int w2, out int h2), w2, h2);

            // all 8 shapes diagnostic (04 and 07 switched on only here)
            _f.SetShapeSprites(_v3); _f.settings.enableGinkgo = true; _f.settings.enableThreeLobed = true;
            _f.ResetFieldNoPrewarm(); Prewarm(40f);
            SaveFull("D04_zoneD_v003_ALL8_DIAGNOSTIC_t40s.png", Render());
            var byShape = new int[8]; for (int c = 0; c < 24; c++) byShape[c % 8] += _f.EmittedByCell[c];
            Line($"- DIAGNOSTIC all 8 shapes on (v003, 40 s): emitted per shape 01-08 {string.Join(" / ", byShape)}");
            _f.settings.enableGinkgo = false; _f.settings.enableThreeLobed = false;

            // static readability on the D forest (8 shapes x 24 / 32 / 48 px x 0 / 45 / 90°, rows v001 / v002 / v003)
            Line("\n### D4. Readability on zone D backdrops (static, same method as the E backdrops: strong share, mean of 3 rotations)");
            Vector2[] Grid(float cx, float cy, float g) { float[] dy = { -36f, -4f, 38f }; var p = new Vector2[9]; for (int s = 0; s < 3; s++) for (int r = 0; r < 3; r++) p[s * 3 + r] = new Vector2(cx + (r - 1) * g, cy + dy[s]); return p; }
            Vector2[] RowP(float x0, float y, float g) { var p = new Vector2[9]; for (int i = 0; i < 9; i++) p[i] = new Vector2(x0 + g * i, y); return p; }
            var bgs = new (string id, Vector2[] pos)[] { ("D_broadleaf", Grid(470f, 330f, 40f)), ("D_cedar_trunk", Grid(800f, 250f, 36f)), ("D_dark_forest", Grid(640f, 130f, 40f)), ("D_wet_road", RowP(380f, 745f, 46f)) };
            float[] rots = { 0f, 45f, 90f };
            var vsets = new[] { _v1, _v2, _v3 }; string[] vid = { "v001", "v002", "v003" };
            var md = new StringBuilder("| backdrop | size | version | 01 | 02 | 03 | 04 | 05 | 06 | 07 | 08 |\n|---|---|---|---|---|---|---|---|---|---|---|\n");
            var weak = new List<string>();
            foreach (var bg in bgs)
            {
                var rect = ArtRect(bg.pos.Min(p => p.x) - 30f, bg.pos.Min(p => p.y) - 30f, bg.pos.Max(p => p.x) + 30f, bg.pos.Max(p => p.y) + 30f);
                _f.ResetFieldNoPrewarm(); yield return null;
                var without = RenderWithoutParticles();
                var rowsImg = new List<(Color32[], int, int)>();
                var stat = new float[3, 8, 3];
                for (int v = 0; v < 3; v++)
                {
                    _f.SetShapeSprites(vsets[v]);
                    var cols = new List<(Color32[], int, int)>();
                    for (int k = 0; k < 8; k++)
                    {
                        _f.ResetFieldNoPrewarm();
                        for (int s = 0; s < 3; s++) for (int r = 0; r < 3; r++) _f.PlaceStatic(k, bg.pos[s * 3 + r].x, bg.pos[s * 3 + r].y, rots[r], s);
                        yield return null;
                        var withP = Render();
                        for (int s = 0; s < 3; s++) { float fs = 0f; for (int r = 0; r < 3; r++) { var pr = Probe(withP, without, bg.pos[s * 3 + r], _f.settings.layerPx[s]); fs += pr.changed > 0 ? pr.strong / (float)pr.changed : 0f; } stat[v, k, s] = fs / 3f; }
                        cols.Add((Crop(withP, rect, 1, out int cw, out int ch), cw, ch));
                    }
                    rowsImg.Add((Stack(cols, false, out int rw, out int rh, 4), rw, rh));
                }
                var img = Stack(rowsImg, true, out int IW, out int IH, 12);
                var big = new Color32[IW * 3 * IH * 3];
                for (int y = 0; y < IH * 3; y++) for (int x = 0; x < IW * 3; x++) big[y * IW * 3 + x] = img[(y / 3) * IW + x / 3];
                Save($"D04_{bg.id}_8shapes_rows_v001_v002_v003_x3.png", big, IW * 3, IH * 3);
                for (int s = 0; s < 3; s++) for (int v = 0; v < 3; v++)
                {
                    md.Append($"| {bg.id} | {_f.settings.layerPx[s]:0} | {vid[v]} |");
                    for (int k = 0; k < 8; k++) { md.Append($" {100f * stat[v, k, s]:0} |"); Metrics[$"D4_{bg.id}_{_f.settings.layerPx[s]:0}_{vid[v]}_{k + 1:00}_strong"] = stat[v, k, s]; }
                    md.AppendLine();
                }
                for (int k = 0; k < 8; k++) for (int s = 0; s < 2; s++) if (stat[2, k, s] < 0.5f) weak.Add($"{k + 1:00} on {bg.id} @{_f.settings.layerPx[s]:0} px ({100f * stat[2, k, s]:0}%; v001 {100f * stat[0, k, s]:0}%)");
            }
            Line(md.ToString());
            Line(weak.Count == 0 ? "- v003: every shape over half strong on every zone D backdrop at 24 and 32 px" : "- v003 WEAK on zone D: " + string.Join("; ", weak));
            Line("- note: 04 and 07 are not emitted in zone D; their rows are reported for completeness.");
            Line("- saved D04_zoneD_{v001,v003}_breeze_20s.mp4, *_t40s.png, D04_zoneD_side_by_side_v001__v003_half.png, D04_crop_{left_forest,shrine,road}_*_x2.png, D04_zoneD_v003_ALL8_DIAGNOSTIC_t40s.png, D04_{D_broadleaf,D_cedar_trunk,D_dark_forest,D_wet_road}_8shapes_rows_v001_v002_v003_x3.png");
            _f.SetShapeSprites(_v1);
        }

        // ------------------------------------------------------------------ D5. four winds, per-layer behaviour (v003)
        sealed class Track
        {
            public int layer; public Vector2 first, last; public bool landed, lifted, crossedFront, crossedRoof; public float riseRun, landY, maxY; public int aboveEave;
        }

        [UnityTest, Order(5)]
        public IEnumerator D5_Four_Winds_Per_Layer()
        {
            yield return Load();
            Line("\n## D5. Four winds in zone D with v003 (normal mode, character at X=800; 20 s prewarm, 20 s recorded + 40 s measured without rendering)");
            _f.SetShapeSprites(_v3);
            var cb = CharacterBox(out _, out _);
            var face = new RectInt(cb.x + cb.width / 4, cb.y + cb.height / 16, cb.width / 2, cb.height / 6);
            var faceArt = ToArt(face); var bodyArt = ToArt(cb);
            Line($"- face rect (art px) x {faceArt.x:0}..{faceArt.xMax:0}, y {faceArt.y:0}..{faceArt.yMax:0}; body box x {bodyArt.x:0}..{bodyArt.xMax:0}, y {bodyArt.y:0}..{bodyArt.yMax:0}. A leaf counts when its drawn square (70% of the cell) overlaps the rect; far leaves are behind the character.");
            int shelter = _dg.MaskIndex("shelter"), eave = _dg.MaskIndex("eave"), canopyM = _dg.MaskIndex("canopy");
            var eaveTop = new int[ParticleArtLabPaths.ArtW];
            for (int x = 0; x < eaveTop.Length; x++) eaveTop[x] = _dg.FirstActiveBelow(eave, x, 0);
            float band = _f.settings.groundBand, jit = _f.settings.emitJitter;
            var cases = new (string id, float speed, float gust)[] { ("none", 0f, 0f), ("breeze", -65f, 0.35f), ("gust", -110f, 0.9f), ("headwind", 65f, 0.35f) };
            var grid = new List<(Color32[], int, int)>();
            var summary = new StringBuilder("| wind | layer | emitted /s | alive mean | landed | left sides | out bottom | out top | still airborne | landed share of finished |\n|---|---|---|---|---|---|---|---|---|---|\n");
            foreach (var c in cases)
            {
                Wind(c.speed, c.gust);
                _f.ResetFieldNoPrewarm(); Prewarm(20f);
                var tracks = new Dictionary<uint, Track>();
                var fin = new int[3, 4]; // layer x {landed, side, bottom, top}
                var aliveL = new long[3]; int frames = 0, faceFrames = 0, run = 0, longest = 0, bodyNear = 0, aliveMax = 0;
                long airFar = 0, airMid = 0, farOverShelter = 0, midOverShelter = 0; int offCanopyBirth = 0, births = 0;
                var steps = new List<float>(); var landYMid = new List<float>(); var landYFar = new List<float>(); float farMaxDrawnY = 0f;
                int liftedTotal = 0, liftedFinishedDown = 0, liftedFinishedOther = 0; float longestRise = 0f;
                Color32[] trails = null; bool rendering = true;
                System.Action<int> perFrame = i =>
                {
                    frames++; steps.Add(_f.LastStepMs);
                    var info = _f.Inspect(); aliveMax = Mathf.Max(aliveMax, info.Count);
                    var seen = new HashSet<uint>();
                    bool onFace = false, nearOnBody = false;
                    foreach (var p in info)
                    {
                        seen.Add(p.id); aliveL[p.layer]++;
                        if (!tracks.TryGetValue(p.id, out var t))
                        {
                            t = new Track { layer = p.layer, first = p.art, last = p.art, maxY = p.art.y };
                            tracks[p.id] = t;
                        }
                        if (p.age <= 2.5f * Dt && t.first == p.art)
                        {
                            births++; // only leaves born during the measurement (the prewarmed ones moved already)
                            float best = float.MaxValue; foreach (var e in _f.emitPoints) best = Mathf.Min(best, (e - p.art).sqrMagnitude);
                            if (Mathf.Sqrt(best) > jit * 1.5f + 8f) offCanopyBirth++;
                        }
                        if (!p.landed)
                        {
                            float dy = p.art.y - t.last.y;
                            if (dy < -0.05f) { t.riseRun += Dt; longestRise = Mathf.Max(longestRise, t.riseRun); if (t.riseRun >= 0.3f && !t.lifted) { t.lifted = true; liftedTotal++; } } else t.riseRun = 0f;
                            int ix = Mathf.Clamp(Mathf.RoundToInt(p.art.x), 0, ParticleArtLabPaths.ArtW - 1), iy = Mathf.RoundToInt(p.art.y);
                            if (p.layer == LeafField.Far) { airFar++; if (_dg.IsActive(shelter, ix, iy)) farOverShelter++; }
                            if (p.layer == LeafField.Mid) { airMid++; if (_dg.IsActive(shelter, ix, iy)) midOverShelter++; }
                            if (eaveTop[ix] >= 0) { if (p.art.y < eaveTop[ix] - 2) t.aboveEave = 1; else if (t.aboveEave == 1 && p.art.y > eaveTop[ix] + 2 && p.layer != LeafField.Near) t.crossedRoof = true; }
                            if (p.layer == LeafField.Near && p.art.y >= ParticleArtLabPaths.ZoneDFrontStartY) t.crossedFront = true;
                        }
                        else if (!t.landed) { t.landed = true; t.landY = p.art.y; if (p.layer == LeafField.Mid) landYMid.Add(p.art.y); if (p.layer == LeafField.Far) landYFar.Add(p.art.y); }
                        if (p.layer == LeafField.Far && p.alpha > 0.02f) farMaxDrawnY = Mathf.Max(farMaxDrawnY, p.art.y);
                        t.maxY = Mathf.Max(t.maxY, p.art.y); t.last = p.art;
                        if (p.layer == LeafField.Far || p.alpha < 0.5f) continue;
                        float h = _f.settings.layerPx[p.layer] * 0.35f * ParticleArtLabPaths.ArtW / RW;
                        var lr = new Rect(p.art.x - h, p.art.y - h, 2f * h, 2f * h);
                        if (lr.Overlaps(faceArt)) onFace = true;
                        if (p.layer == LeafField.Near && lr.Overlaps(bodyArt)) nearOnBody = true;
                    }
                    if (onFace) { faceFrames++; run++; longest = Mathf.Max(longest, run); } else run = 0;
                    if (nearOnBody) bodyNear++;
                    foreach (var id in tracks.Keys.Where(k => !seen.Contains(k)).ToList())
                    {
                        var t = tracks[id]; tracks.Remove(id);
                        int kind = t.landed ? 0 : (t.layer == LeafField.Near && t.last.y > ParticleArtLabPaths.ArtH) ? 2 : t.last.y < 0f ? 3 : 1;
                        fin[t.layer, kind]++;
                        if (t.crossedFront) fin_cross[t.layer]++;
                        if (t.crossedRoof) roofCross++;
                        if (t.lifted) { if (kind == 0 || kind == 2) liftedFinishedDown++; else liftedFinishedOther++; }
                    }
                    if (rendering && i % 3 == 0)
                    {
                        var withP = Render(); var without = RenderWithoutParticles();
                        if (trails == null) { trails = (Color32[])without.Clone(); for (int k = 0; k < trails.Length; k++) trails[k] = new Color32((byte)(trails[k].r / 3), (byte)(trails[k].g / 3), (byte)(trails[k].b / 3), 255); }
                        for (int k = 0; k < withP.Length; k++) if (Diff(withP[k], without[k])) trails[k] = withP[k];
                    }
                };
                fin_cross = new int[3]; roofCross = 0;
                int emitted0 = _f.EmittedTotal; var cells0 = (int[])_f.EmittedByCell.Clone();
                yield return Run(20f, $"D05_zoneD_v003_{c.id}_20s.mp4", perFrame);
                SaveFull($"D05_zoneD_v003_{c.id}_t40s.png", Render());
                Save($"D05_zoneD_v003_{c.id}_trails.png", trails, RW, RH);
                grid.Add((Downscale(trails, RW, RH, 2, out int dw, out int dh), dw, dh));
                rendering = false;
                for (int i = 0; i < 1200; i++) { _f.Step(Dt); perFrame(600 + i); if (i % 300 == 0) yield return null; }
                float secs = frames * Dt;
                var emitL = new int[3]; for (int k = 0; k < 24; k++) emitL[k / 8] += _f.EmittedByCell[k] - cells0[k];
                int ginkgo = 0, three = 0; for (int l = 0; l < 3; l++) { ginkgo += _f.EmittedByCell[l * 8 + 3]; three += _f.EmittedByCell[l * 8 + 6]; }
                var still = new int[3]; foreach (var t in tracks.Values) still[t.layer]++;
                string[] ln = { "far", "mid", "near" };
                for (int l = 0; l < 3; l++)
                {
                    int done = fin[l, 0] + fin[l, 1] + fin[l, 2] + fin[l, 3];
                    summary.AppendLine($"| {c.id} | {ln[l]} | {emitL[l] / secs:0.00} | {aliveL[l] / (float)frames:0.0} | {fin[l, 0]} | {fin[l, 1]} | {fin[l, 2]} | {fin[l, 3]} | {still[l]} | {100f * fin[l, 0] / Mathf.Max(1, done):0}% |");
                    Metrics[$"d5_{c.id}_{ln[l]}_landed"] = fin[l, 0]; Metrics[$"d5_{c.id}_{ln[l]}_side"] = fin[l, 1]; Metrics[$"d5_{c.id}_{ln[l]}_bottom"] = fin[l, 2]; Metrics[$"d5_{c.id}_{ln[l]}_top"] = fin[l, 3];
                    Metrics[$"d5_{c.id}_{ln[l]}_alive_mean"] = aliveL[l] / (float)frames; Metrics[$"d5_{c.id}_{ln[l]}_emit_per_s"] = emitL[l] / secs;
                }
                steps.Sort();
                string R(List<float> xs) => xs.Count == 0 ? "none" : $"{xs.Min():0}..{xs.Max():0} (n {xs.Count})";
                Line($"- {c.id} (wind {c.speed:0} px/s, gust {c.gust:0.00}), {secs:0} s measured: alive max {aliveMax}; births not at a canopy point {offCanopyBirth}/{births}; 04 / 07 emitted {ginkgo} / {three}; " +
                     $"face overlapped {100f * faceFrames / frames:0.0}% of frames, longest run {longest / 30f:0.00} s; near leaf over the character {100f * bodyNear / frames:0.0}%; " +
                     $"mid landing y {R(landYMid)}; far vanish y {R(landYFar)}, lowest far leaf drawn y {farMaxDrawnY:0}; near leaves that crossed the front stone edge (y ≥ {ParticleArtLabPaths.ZoneDFrontStartY:0}) {fin_cross[2]} of {fin[2, 0] + fin[2, 1] + fin[2, 2] + fin[2, 3]} finished; " +
                     $"airborne far leaf-frames over the shrine (mask_shelter) {100f * farOverShelter / Mathf.Max(1, airFar):0.0}%, mid {100f * midOverShelter / Mathf.Max(1, airMid):0.0}%; leaves that fell across the roof line {roofCross}; " +
                     $"leaves rising ≥ 0.3 s in a row {liftedTotal}, of the finished ones came back down (landed / out the bottom) {liftedFinishedDown}, left by sides / top {liftedFinishedOther}; longest continuous rise {longestRise:0.00} s; " +
                     $"step median {steps[steps.Count / 2]:0.000} ms, p95 {steps[(int)(steps.Count * 0.95f)]:0.000} ms");
                Metrics[$"d5_{c.id}_face_pct"] = 100f * faceFrames / frames; Metrics[$"d5_{c.id}_face_longest_s"] = longest / 30f; Metrics[$"d5_{c.id}_near_body_pct"] = 100f * bodyNear / frames;
                Metrics[$"d5_{c.id}_far_over_shelter_pct"] = 100f * farOverShelter / Mathf.Max(1, airFar); Metrics[$"d5_{c.id}_roof_cross"] = roofCross; Metrics[$"d5_{c.id}_longest_rise_s"] = longestRise;
                Metrics[$"d5_{c.id}_step_ms_p95"] = steps[(int)(steps.Count * 0.95f)]; Metrics[$"d5_{c.id}_alive_max"] = aliveMax;
                Assert.AreEqual(0, ginkgo, "04 emitted in zone D normal mode"); Assert.AreEqual(0, three, "07 emitted in zone D normal mode");
                Assert.AreEqual(0, offCanopyBirth, "a leaf was born away from the canopy points (trunk / rock / roof?)");
                if (landYFar.Count > 0) Assert.LessOrEqual(landYFar.Max(), ParticleArtLabPaths.ZoneDBackEdgeY + band + 1f);
                if (landYMid.Count > 0) Assert.That(landYMid.Average(), Is.InRange(740f, 754f));
            }
            Line("\n" + summary);
            Save("D05_trails_none_breeze_gust_headwind_half.png", Stack(grid, false, out int W, out int H), W, H);
            Line("- landed = touched its landing line and faded there (far: road back edge 714 ± 10, mid: feet line 747 ± 10; near never lands and leaves through the bottom over the front stone). Finished counts include the 20 s recorded part and the 40 s unrendered part.");
            Line("- saved D05_zoneD_v003_{none,breeze,gust,headwind}_20s.mp4, *_t40s.png, *_trails.png, D05_trails_*_half.png");
            Wind(-65f, 0.35f); _f.SetShapeSprites(_v1);
        }
        int[] fin_cross = new int[3]; int roofCross;

        // ------------------------------------------------------------------ D6. reset, station independence, counts
        [UnityTest, Order(6)]
        public IEnumerator D6_Reset_And_Performance()
        {
            yield return Load();
            Line("\n## D6. Reset consistency, character-station independence, particle counts");
            _f.SetShapeSprites(_v3);
            string Sig() => string.Join(";", _f.Inspect().Select(p => $"{p.layer}:{p.shape}:{p.art.x:0.00},{p.art.y:0.00}").OrderBy(x => x));
            _f.ResetFieldNoPrewarm(); Prewarm(15f); string a1 = Sig();
            int mism = 0;
            for (int i = 0; i < 5; i++) { _f.ResetFieldNoPrewarm(); Assert.AreEqual(0, _f.AliveCount); Assert.AreEqual(0, _f.EmittedTotal); Prewarm(15f); if (Sig() != a1) mism++; }
            int stationMism = 0;
            foreach (int x in new[] { 340, 1280 }) { _st.SetX(x); yield return null; _f.ResetFieldNoPrewarm(); Prewarm(15f); if (Sig() != a1) stationMism++; }
            _st.SetX(800f);
            Line($"- Reset x5 with seed {_f.settings.seed}: identical leaves (layer, shape, position) on all layers {5 - mism}/5; same result with the character at X=340 and X=1280: {2 - stationMism}/2");
            Assert.AreEqual(0, mism); Assert.AreEqual(0, stationMism);
            Assert.AreEqual(LeafField.SystemCount, Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length, "zone D should hold only the 24 leaf systems");
            Metrics["d_reset_identical"] = 5 - mism;
            // play-mode timing with autoStep (editor frame includes the editor)
            _f.ResetFieldNoPrewarm(); Prewarm(20f);
            _f.autoStep = true; Time.captureFramerate = 0;
            var dts = new List<float>(); var steps = new List<float>(); int maxAlive = 0;
            for (int i = 0; i < 300; i++) { yield return null; dts.Add(Time.unscaledDeltaTime * 1000f); steps.Add(_f.LastStepMs); maxAlive = Mathf.Max(maxAlive, _f.AliveCount); }
            _f.autoStep = false; Time.captureFramerate = 30;
            dts.Sort(); steps.Sort();
            Line($"- default (1.3 leaves/s, breeze): alive max {maxAlive} of 24 systems; frame time median {dts[150]:0.00} ms, p95 {dts[285]:0.00} ms; leaf step median {steps[150]:0.000} ms, p95 {steps[285]:0.000} ms; GPU {SystemInfo.graphicsDeviceName}");
            Metrics["d_perf_alive_max"] = maxAlive; Metrics["d_perf_step_ms_p95"] = steps[285]; Metrics["d_perf_frame_ms_p95"] = dts[285];
            _f.SetShapeSprites(_v1);
        }
    }
}
