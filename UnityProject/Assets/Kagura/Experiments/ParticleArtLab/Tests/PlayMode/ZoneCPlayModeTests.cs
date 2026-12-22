using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
    /// Zone C kagura plaza (approved zone_C_v001): layers, stations, ENV-01 sakura from the zone's own canopy points, and
    /// the mask / anchor diagnostics. Sakura uses the round 2 defaults and the zone E seed. No leaves, no water effects.
    /// </summary>
    public class ZoneCPlayModeTests : LabTestBase
    {
        SakuraPetalField _f;
        LabStage _st;
        ZoneDiagnostics _dg;

        protected override string ReportTitle => "Particle Art Lab · zone C kagura plaza · PlayMode measurements";
        protected override string FileStem => "zoneC";
        protected override void SetParticlesVisible(bool on) => _f.SetRenderersEnabled(on);
        protected override void StepSim(float dt) => _f.Step(dt);

        // active pixel counts measured independently on the approved PNGs (Python / Pillow, alpha == 255)
        static readonly Dictionary<string, int> ExpectedActive = new Dictionary<string, int>
            { { "canopy", 82406 }, { "drip", 30 }, { "eave", 2571 }, { "ground", 1632 }, { "shelter", 193738 }, { "wet", 44931 } };

        IEnumerator Load()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ParticleArtLabPaths.ZoneCScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _f = Object.FindFirstObjectByType<SakuraPetalField>();
            _st = Object.FindFirstObjectByType<LabStage>();
            _dg = Object.FindFirstObjectByType<ZoneDiagnostics>();
            Assert.IsNotNull(_f, "SakuraPetalField missing"); Assert.IsNotNull(_st, "LabStage missing"); Assert.IsNotNull(_dg, "ZoneDiagnostics missing");
            Assert.IsNull(Object.FindFirstObjectByType<LeafField>(), "zone C must not contain a leaf emitter");
            _cam = _st.cam;
            _st.keys = false;
            _st.SetX(816f);
            _f.autoStep = false;
            _f.prewarmSeconds = 0f;
            _f.settings = new SakuraLabSettings();
            _f.ApplySorting();
            _f.ResetField();
            foreach (var p in Object.FindObjectsByType<ParticleArtLabPanel>(FindObjectsSortMode.None)) p.showPanel = false;
            _dg.showPanel = false; _dg.SetAll(false);
            InitRender();
        }

        RectInt CharacterBox(out Color32[] full, out Color32[] noChar)
        {
            full = Render(); _st.characterRenderer.enabled = false; noChar = Render(); _st.characterRenderer.enabled = true;
            return ChangedBox(full, noChar, new RectInt(0, 0, RW, RH), out _);
        }

        // ------------------------------------------------------------------ C1. layers vs the approved view
        [UnityTest, Order(1)]
        public IEnumerator C1_Layers_Match_Approved_View()
        {
            yield return Load();
            Line("## C1. Back + front layers against the approved view.png (particles and character off)");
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
            SaveFull("C01_zoneC_layers_no_particles_no_character.png", composite);
            _st.characterRenderer.enabled = true; _f.SetRenderersEnabled(true);
            Line($"- 1920x1080 render: pixels different from view.png {diff} of {composite.Length} (largest channel difference {maxD}); sorting back {_st.back.sortingOrder}, character {_st.characterRenderer.sortingOrder}, front {_st.front.sortingOrder}");
            Line($"- camera orthographic size {_cam.orthographicSize:0.####} (same as zone E), 1 art px = {RH / (2f * _cam.orthographicSize * ParticleArtLabPaths.ArtPerUnit):0.0000} screen px");
            Metrics["c_view_diff_px"] = diff; Metrics["c_view_max_channel_diff"] = maxD;
            Assert.AreEqual(0, _st.back.sortingOrder); Assert.AreEqual(10, _st.characterRenderer.sortingOrder); Assert.AreEqual(20, _st.front.sortingOrder);
            Assert.LessOrEqual(maxD, 2, "back + front do not reproduce the approved view");
            Assert.AreEqual(1.53f, _cam.orthographicSize, 1e-4f);
        }

        // ------------------------------------------------------------------ C2. three stations
        [UnityTest, Order(2)]
        public IEnumerator C2_Stations_Feet_Size_FrontOverlap()
        {
            yield return Load();
            Line("\n## C2. Character stations (feet line Y=747, 288 px frame)");
            _f.SetRenderersEnabled(false);
            var crops = new List<(Color32[], int, int)>();
            foreach (int x in _st.stations)
            {
                _st.SetX(x);
                yield return null; yield return null;
                var cb = CharacterBox(out var full, out _);
                // same pose without the front layer: how much of the character does the front layer hide?
                _st.front.enabled = false; var cb2 = CharacterBox(out var fullNoFront, out var noCharNoFront); _st.front.enabled = true;
                int total = ChangedSet(fullNoFront, noCharNoFront, new RectInt(0, 0, RW, RH)).Count;
                var fullAgain = Render(); _st.characterRenderer.enabled = false; var noChar = Render(); _st.characterRenderer.enabled = true;
                int visible = ChangedSet(fullAgain, noChar, new RectInt(0, 0, RW, RH)).Count;
                var feet = ScreenToArt(cb.x + cb.width * 0.5f, cb.yMax);
                float hArt = cb.height / (float)RH * ParticleArtLabPaths.ArtH;
                Line($"- X={x}: character bbox {cb.width}x{cb.height} screen px = {cb.width * ParticleArtLabPaths.ArtW / (float)RW:0}x{hArt:0} art px; centre x {feet.x:0.0}, lowest opaque row y {feet.y:0.0} art px; hidden by the front layer {total - visible} of {total} px");
                Metrics[$"c_station_{x}_feet_y"] = feet.y; Metrics[$"c_station_{x}_height_art"] = hArt; Metrics[$"c_station_{x}_hidden_by_front_px"] = total - visible;
                Assert.AreEqual(747f, feet.y, 2.5f, $"feet line at X={x}");
                Assert.AreEqual(x, feet.x, 30f, $"character centre at X={x}");
                Assert.That(hArt, Is.InRange(230f, 290f), "character height should fit the 288 px frame");
                SaveFull($"C02_station_X{x}.png", full);
                var a = ArtToScreen(x - 200f, 380f); var b = ArtToScreen(x + 200f, 820f);
                crops.Add((Crop(full, new RectInt((int)a.x, (int)a.y, (int)(b.x - a.x), (int)(b.y - a.y)), 1, out int w, out int h), w, h));
            }
            Save("C02_stations_405_816_1188_1to1.png", Stack(crops, false, out int W, out int H), W, H);
            _st.SetX(816f); _f.SetRenderersEnabled(true);
            Line("- NOT TESTED 未測: umbrella open / close and walking to the front edge (no umbrella animation or front-edge walk exists in this rig)");
            Line("- saved C02_station_X{405,816,1188}.png (1080p, no particles), C02_stations_405_816_1188_1to1.png");
        }

        // ------------------------------------------------------------------ C3. petal layers vs character and front layer
        [UnityTest, Order(3)]
        public IEnumerator C3_Petal_Layer_Order()
        {
            yield return Load();
            Line("\n## C3. Petal depth layers (far 5 < character 10 < mid 15 < front 20 < near 25)");
            Assert.AreEqual(5, _f.SortingFor(SakuraPetalField.Far)); Assert.AreEqual(15, _f.SortingFor(SakuraPetalField.Mid)); Assert.AreEqual(25, _f.SortingFor(SakuraPetalField.Near));
            var parts = new List<(Color32[], int, int)>();
            (int vis, int tot) Probe(int layer, float ax, float ay, string what)
            {
                _f.ResetFieldNoPrewarm(); _f.PlaceStatic(0, ax, ay, 0f, layer);
                var withP = Render(); var without = RenderWithoutParticles();
                _st.front.enabled = false; _st.characterRenderer.enabled = false;
                var refWith = Render(); var refWithout = RenderWithoutParticles();
                _st.front.enabled = true; _st.characterRenderer.enabled = true;
                var c = ArtToScreen(ax, ay);
                var win = new RectInt((int)c.x - 20, (int)c.y - 20, 40, 40);
                ChangedBox(withP, without, win, out int vis); ChangedBox(refWith, refWithout, win, out int tot);
                parts.Add((Crop(withP, new RectInt((int)c.x - 40, (int)c.y - 40, 80, 80), 4, out int w, out int h), w, h));
                Line($"- {what}: visible {vis}/{tot} px");
                return (vis, tot);
            }
            var cb = CharacterBox(out _, out _);
            var body = ScreenToArt(cb.x + cb.width * 0.5f, cb.y + cb.height * 0.45f);
            var far = Probe(SakuraPetalField.Far, body.x, body.y, $"far petal on the character's body ({body.x:0},{body.y:0}), must be behind");
            Assert.Greater(far.tot, 0); Assert.Less(far.vis, Mathf.Max(1, far.tot / 4));
            var mid = Probe(SakuraPetalField.Mid, body.x, body.y, "mid petal at the same spot, in front of the character");
            Assert.Greater(mid.vis, mid.tot / 2);
            // a spot where the front layer is opaque: lower front wall, well below front_start_y 772
            var midFront = Probe(SakuraPetalField.Mid, 600f, 850f, "mid petal on the front layer (600,850), must be hidden by it");
            Assert.Greater(midFront.tot, 0); Assert.AreEqual(0, midFront.vis);
            var nearFront = Probe(SakuraPetalField.Near, 600f, 850f, "near petal at the same spot, in front of the front layer");
            Assert.AreEqual(nearFront.tot, nearFront.vis);
            Save("C03_layers_farbody_midbody_midfront_nearfront_x4.png", Stack(parts, false, out int W, out int H), W, H);
            Line("- saved C03_layers_*_x4.png");
            yield return null;
        }

        // ------------------------------------------------------------------ C4. sakura breeze / gust recordings
        [UnityTest, Order(4)]
        public IEnumerator C4_Sakura_Breeze_And_Gust()
        {
            yield return Load();
            Line("\n## C4. ENV-01 sakura in zone C (round 2 defaults, zone E seed, character at X=816; 20 s prewarm, 20 s recorded)");
            Assert.AreEqual(1150, _f.canopyPoints.Length, "zone C canopy points");
            int canopy = _dg.MaskIndex("canopy"), shelter = _dg.MaskIndex("shelter");
            var cb = CharacterBox(out _, out _);
            // face / eye rectangle: same proportions as the zone E face test
            var face = new RectInt(cb.x + cb.width / 4, cb.y + cb.height / 16, cb.width / 2, cb.height / 6);
            var faceArt = new Rect(face.x / (float)RW * ParticleArtLabPaths.ArtW, face.y / (float)RH * ParticleArtLabPaths.ArtH, face.width / (float)RW * ParticleArtLabPaths.ArtW, face.height / (float)RH * ParticleArtLabPaths.ArtH);
            var castArt = new Rect(816f - 200f, 430f, 400f, 317f); // casting / umbrella space around the centre station
            Line($"- face rect (art px) x {faceArt.x:0}..{faceArt.xMax:0}, y {faceArt.y:0}..{faceArt.yMax:0}; centre space rect x 616..1016, y 430..747");
            float maxLongest = 0f, maxShare = 0f;
            var cases = new (string id, float speed, float gust)[] { ("breeze", -65f, 0.35f), ("gust", -150f, 0.6f) };
            foreach (var c in cases)
            {
                _f.settings = new SakuraLabSettings(); _f.settings.wind.speed = c.speed; _f.settings.wind.gust = c.gust;
                _f.logSpawns = true;
                _f.ApplySorting(); _f.ResetFieldNoPrewarm(); Prewarm(20f);
                int frames = 0, aliveSum = 0, aliveMax = 0, faceFrames = 0, run = 0, longest = 0, castSum = 0;
                var layerSum = new int[3]; var landX = new List<float>();
                Color32[] still = null;
                yield return Run(20f, $"C04_zoneC_sakura_{c.id}_20s.mp4", i =>
                {
                    var info = _f.Inspect();
                    frames++; aliveSum += info.Count; aliveMax = Mathf.Max(aliveMax, info.Count);
                    bool onFace = false;
                    foreach (var p in info)
                    {
                        layerSum[p.layer]++;
                        if (p.layer != SakuraPetalField.Far && faceArt.Contains(p.art)) onFace = true; // far petals are behind the character
                        if (castArt.Contains(p.art)) castSum++;
                        if (p.layer == SakuraPetalField.Mid && p.landed) landX.Add(p.art.x);
                    }
                    if (onFace) { faceFrames++; run++; longest = Mathf.Max(longest, run); } else run = 0;
                    if (i == 299) still = Render();
                });
                SaveFull($"C04_zoneC_sakura_{c.id}_t30s.png", still);
                // every tree petal was born on the canopy; none on the stage (its pine backdrop must not emit)
                int tree = 0, offCanopy = 0, inShelter = 0; float treeMinX = float.MaxValue, treeSumX = 0f;
                foreach (var sp in _f.SpawnLog)
                {
                    if (sp.w != 0f) continue;
                    tree++; treeMinX = Mathf.Min(treeMinX, sp.x); treeSumX += sp.x;
                    bool ok = false;
                    for (int dy = -5; dy <= 5 && !ok; dy++) for (int dx = -5; dx <= 5 && !ok; dx++) ok = _dg.IsActive(canopy, Mathf.RoundToInt(sp.x) + dx, Mathf.RoundToInt(sp.y) + dy);
                    if (!ok) offCanopy++;
                    if (_dg.IsActive(shelter, Mathf.RoundToInt(sp.x), Mathf.RoundToInt(sp.y))) inShelter++;
                }
                float mean = aliveSum / (float)frames, share = faceFrames / (float)frames, longestS = longest / 30f;
                maxLongest = Mathf.Max(maxLongest, longestS); maxShare = Mathf.Max(maxShare, share);
                Line($"- {c.id} (wind {c.speed:0} px/s, gust {c.gust:0.00}): alive mean {mean:0.0} max {aliveMax} (far {layerSum[0] / (float)frames:0.0} · mid {layerSum[1] / (float)frames:0.0} · near {layerSum[2] / (float)frames:0.00}); emitted in 40 s tree {_f.EmittedTree} · ambient {_f.EmittedAmbient} · near {_f.EmittedNear} (tree rate {_f.settings.emitRate}/s from {_f.canopyPoints.Length} candidate points)");
                Line($"  tree births {tree}: outside mask_canopy (±5 px) {offCanopy}, inside mask_shelter (stage / small shrine) {inShelter}, leftmost x {treeMinX:0}, mean x {treeSumX / Mathf.Max(1, tree):0}; mid petals on the ground: mean x {(landX.Count > 0 ? landX.Average() : 0f):0} (drift to the left = smaller x)");
                Line($"  face rect covered by a mid / near petal centre in {faceFrames}/{frames} frames ({share:P1}), longest run {longestS:0.00} s; petals inside the centre space: mean {castSum / (float)frames:0.00}");
                Metrics[$"c_{c.id}_alive_mean"] = mean; Metrics[$"c_{c.id}_alive_max"] = aliveMax; Metrics[$"c_{c.id}_far_mean"] = layerSum[0] / (float)frames; Metrics[$"c_{c.id}_mid_mean"] = layerSum[1] / (float)frames; Metrics[$"c_{c.id}_near_mean"] = layerSum[2] / (float)frames;
                Metrics[$"c_{c.id}_tree_births"] = tree; Metrics[$"c_{c.id}_tree_off_canopy"] = offCanopy; Metrics[$"c_{c.id}_face_share"] = share; Metrics[$"c_{c.id}_face_longest_s"] = longestS; Metrics[$"c_{c.id}_centre_space_mean"] = castSum / (float)frames;
                Assert.Greater(tree, 50); Assert.AreEqual(0, offCanopy, "a tree petal was born outside the canopy mask"); Assert.AreEqual(0, inShelter, "a tree petal was born on the stage");
                Assert.GreaterOrEqual(treeMinX, 930f, "tree petals must come from the right-hand sakura tree");
                if (landX.Count > 0) Assert.Less(landX.Average(), treeSumX / tree, "petals should drift left of where they were born");
            }
            _f.logSpawns = false;
            // emission is independent of the number of candidate points: same rate, same seed, half the points
            _f.settings = new SakuraLabSettings(); _f.ResetFieldNoPrewarm(); Prewarm(30f); int emitAll = _f.EmittedTree;
            var allPts = _f.canopyPoints; _f.canopyPoints = allPts.Where((p, i) => i % 2 == 0).ToArray();
            _f.ResetFieldNoPrewarm(); Prewarm(30f); int emitHalf = _f.EmittedTree; _f.canopyPoints = allPts;
            Line($"- emission vs candidate count: 30 s at {_f.settings.emitRate}/s gives {emitAll} tree petals with 1150 points and {emitHalf} with 575 points");
            Assert.AreEqual(emitAll, emitHalf, "tree emission must not depend on the number of canopy points");

            if (maxLongest > 0.5f || maxShare > 0.10f)
            {
                _f.settings = new SakuraLabSettings(); _f.settings.nearRate = 0f; _f.ResetFieldNoPrewarm(); Prewarm(20f);
                yield return Run(20f, "C04_zoneC_sakura_breeze_no_near_20s.mp4");
                Line("- face coverage above the comparison threshold (run > 0.5 s or > 10% of frames): recorded C04_zoneC_sakura_breeze_no_near_20s.mp4 with the near layer off");
            }
            else Line($"- face coverage stays under the comparison threshold (longest {maxLongest:0.00} s, {maxShare:P1} of frames): no reduced-near comparison recorded");

            // reset / fixed seed
            _f.settings = new SakuraLabSettings();
            string Sig() => string.Join(";", _f.Inspect().Select(p => $"{p.layer}:{p.art.x:0.00},{p.art.y:0.00}").OrderBy(x => x));
            _f.ResetFieldNoPrewarm(); Prewarm(12f); string a1 = Sig();
            int mism = 0;
            for (int i = 0; i < 5; i++) { _f.ResetFieldNoPrewarm(); Assert.AreEqual(0, _f.AliveCount); Prewarm(12f); if (Sig() != a1) mism++; }
            Line($"- Reset ×5 with the fixed seed {_f.settings.seed}: identical positions on all layers {5 - mism}/5; ParticleSystems in scene {Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length}");
            Assert.AreEqual(0, mism); Metrics["c_reset_identical"] = 5 - mism;
            Assert.AreEqual(SakuraPetalField.SystemCount, Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Length);
            Line("- saved C04_zoneC_sakura_{breeze,gust}_20s.mp4 and *_t30s.png");
        }

        // ------------------------------------------------------------------ C5. masks and anchors
        [UnityTest, Order(5)]
        public IEnumerator C5_Masks_Data_And_Diagnostics()
        {
            yield return Load();
            Line("\n## C5. Six masks: data read and diagnostic view (no water effect is produced; positions only)");
            _f.SetRenderersEnabled(false);
            var plain = Render();
            Assert.AreEqual(6, _dg.maskNames.Length);
            var tiles = new List<(Color32[], int, int)>();
            for (int m = 0; m < _dg.maskNames.Length; m++)
            {
                string name = _dg.maskNames[m];
                int active = _dg.CountActive(m);
                _dg.SetAll(false); _dg.show[m] = true; _dg.Apply();
                yield return null;
                var img = Render();
                int changed = ChangedSet(img, plain, new RectInt(0, 0, RW, RH)).Count;
                SaveFull($"C05_mask_{m + 1}_{name}.png", img);
                tiles.Add((Downscale(img, RW, RH, 3, out int dw, out int dh), dw, dh));
                Line($"- mask_{name}: active px (alpha 255) {active} (approved file: {ExpectedActive[name]}); overlay changes {changed} screen px");
                Metrics[$"c_mask_{name}_active"] = active; Metrics[$"c_mask_{name}_overlay_screen_px"] = changed;
                Assert.AreEqual(ExpectedActive[name], active, "mask_" + name + " active pixel count");
                Assert.Greater(changed, 0, "overlay of mask_" + name + " is not visible");
            }
            var row1 = Stack(tiles.Take(3).ToList(), false, out int w1, out int h1); var row2 = Stack(tiles.Skip(3).ToList(), false, out int w2, out int h2);
            Save("C05_masks_grid_canopy_drip_eave__ground_shelter_wet.png", Stack(new List<(Color32[], int, int)> { (row1, w1, h1), (row2, w2, h2) }, true, out int GW, out int GH), GW, GH);
            _dg.SetAll(true);
            yield return null; yield return null;
            SaveFull("C05_all_masks_and_anchors.png", Render());
            _dg.SetAll(false);

            int ground = _dg.MaskIndex("ground"), drip = _dg.MaskIndex("drip"), eave = _dg.MaskIndex("eave"), canopy = _dg.MaskIndex("canopy"), shelter = _dg.MaskIndex("shelter"), wet = _dg.MaskIndex("wet");
            // ground: exactly one row at 747 across the whole width
            int groundRows = 0, groundOff = 0;
            for (int x = 0; x < ParticleArtLabPaths.ArtW; x++) { if (_dg.IsActive(ground, x, 747)) groundRows++; if (_dg.IsActive(ground, x, 746) || _dg.IsActive(ground, x, 748)) groundOff++; }
            Line($"- ground: row 747 active on {groundRows}/1632 columns, rows 746 / 748 active on {groundOff} columns (one pixel thick: a falling particle must be tested as crossing the line, not as touching it)");
            Assert.AreEqual(ParticleArtLabPaths.ArtW, groundRows); Assert.AreEqual(0, groundOff);
            // drip anchors: on mask_drip, and directly on / under an eave line
            int dripOn = 0; var sbDrip = new System.Text.StringBuilder();
            foreach (var d in _dg.drip)
            {
                bool on = false; int near = 99;
                for (int dy = -3; dy <= 3; dy++) for (int dx = -3; dx <= 3; dx++) if (_dg.IsActive(drip, (int)d.x + dx, (int)d.y + dy)) { on = true; near = Mathf.Min(near, Mathf.Abs(dx) + Mathf.Abs(dy)); }
                int eaveY = -1; for (int y = (int)d.y - 12; y <= (int)d.y + 4 && eaveY < 0; y++) if (_dg.IsActive(eave, (int)d.x, y)) eaveY = y;
                int landing = _dg.FirstActiveBelow(ground, (int)d.x, (int)d.y);
                bool sheltered = _dg.IsActive(shelter, (int)d.x, (int)d.y + 40);
                if (on) dripOn++;
                sbDrip.Append($"({d.x:0},{d.y:0}) mask {(on ? "yes" : "NO")} eave y {(eaveY < 0 ? "none within 12 px" : eaveY.ToString())} falls {landing - (int)d.y} px to the ground line, 40 px below is {(sheltered ? "inside" : "outside")} mask_shelter; ");
            }
            Line($"- drip anchors {_dg.drip.Length}: {sbDrip}");
            Assert.AreEqual(_dg.drip.Length, dripOn, "a drip anchor is not on mask_drip");
            // the four emit anchors sit on the canopy; lights / impact are reported
            int emitOn = _dg.emit.Count(e => _dg.IsActive(canopy, (int)e.x, (int)e.y));
            int impactWet = _dg.impact.Count(p => _dg.IsActive(wet, (int)p.x, (int)p.y));
            Line($"- emit anchors on mask_canopy {emitOn}/{_dg.emit.Length} (positioning aids only; emission uses the 1,150 points); impact anchors on mask_wet {impactWet}/{_dg.impact.Length}; lights {_dg.lights.Length}");
            Metrics["c_emit_anchors_on_canopy"] = emitOn; Metrics["c_impact_on_wet"] = impactWet;
            // same X under the eave and in front of the stage: where would mid-layer rain be blocked?
            foreach (int x in new[] { 405, 816, 1188, 1490 })
            {
                int top = -1, bottom = -1;
                for (int y = 0; y < ParticleArtLabPaths.ArtH; y++) if (_dg.IsActive(shelter, x, y)) { if (top < 0) top = y; bottom = y; }
                bool feet = _dg.IsActive(shelter, x, 747), wetFeet = _dg.IsActive(wet, x, 747);
                Line($"- column X={x}: mask_shelter rows {(top < 0 ? "none" : $"{top}..{bottom}")}; feet line (y 747) sheltered {(feet ? "yes" : "no")}, wet-stone reflection allowed {(wetFeet ? "yes" : "no")}");
                Metrics[$"c_shelter_x{x}_top"] = top; Metrics[$"c_shelter_x{x}_bottom"] = bottom;
            }
            // shelter rectangles from anchors are only approximate: how well do they agree with the mask?
            foreach (var r in _dg.shelterRects)
            {
                int inside = 0, area = 0;
                for (int y = (int)r.y; y <= (int)r.w; y += 2) for (int x = (int)r.x; x <= (int)r.z; x += 2) { area++; if (_dg.IsActive(shelter, x, y)) inside++; }
                Line($"- anchors shelter rect ({r.x:0},{r.y:0})-({r.z:0},{r.w:0}): {100f * inside / Mathf.Max(1, area):0}% of it is active in mask_shelter (rect = rough positioning, mask = pixel truth)");
            }
            Line("- NOT TESTED 未測: rain, eave drips, splashes, wet-stone reflections (no approved water art yet). Only the mask data and event positions above were verified.");
            Line("- saved C05_mask_{1..6}_*.png, C05_masks_grid_*.png, C05_all_masks_and_anchors.png (overlays and markers are debug drawings, not art)");
            _f.SetRenderersEnabled(true);
        }

        // ------------------------------------------------------------------ C6. counts and timing
        [UnityTest, Order(6)]
        public IEnumerator C6_Performance_Counts()
        {
            yield return Load();
            Line("\n## C6. Particle counts and timing in zone C (Editor Play Mode, this machine)");
            foreach (var (name, stress) in new[] { ("round 2 default, breeze", false), ("stress (tree 10, ambient 6, near 2)", true) })
            {
                _f.settings = new SakuraLabSettings();
                if (stress) { _f.settings.emitRate = 10f; _f.settings.ambientRate = 6f; _f.settings.nearRate = 2f; }
                _f.ResetFieldNoPrewarm(); Prewarm(20f);
                _f.autoStep = true; Time.captureFramerate = 0;
                var dts = new List<float>(); var steps = new List<float>(); int maxAlive = 0;
                for (int i = 0; i < 300; i++) { yield return null; dts.Add(Time.unscaledDeltaTime * 1000f); steps.Add(_f.LastStepMs); maxAlive = Mathf.Max(maxAlive, _f.AliveCount); }
                _f.autoStep = false; Time.captureFramerate = 30;
                dts.Sort(); steps.Sort();
                Line($"- {name}: alive max {maxAlive}; frame time median {dts[150]:0.00} ms, p95 {dts[285]:0.00} ms; lab step median {steps[150]:0.000} ms, p95 {steps[285]:0.000} ms");
                Metrics[$"c_perf_{(stress ? "stress" : "default")}_alive_max"] = maxAlive; Metrics[$"c_perf_{(stress ? "stress" : "default")}_step_ms_p95"] = steps[285];
            }
            Line($"- GPU {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}); Editor frame times include the editor itself");
        }
    }
}
