using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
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
    /// Approved static zones A / B / F in Unity (ParticleArtLab_{A,B,F}_v001.unity): back + front against the approved
    /// view.png with the character off, the three hand-off stations (feet Y=747, 288 px frame, front-layer occlusion), each
    /// mask and the anchors as overlays, and the absence of any particle field (no dynamics are approved for these zones).
    /// 1920x1080 renders. Output in KAGURA_PAL_EVIDENCE: Z{A,B,F}_*.png, static_zones_playmode_report.md.
    /// </summary>
    public class StaticZonesPlayModeTests : LabTestBase
    {
        LabStage _st;
        ZoneDiagnostics _dg;
        protected override string ReportTitle => "Approved static zones A / B / F in Unity (v001)";
        protected override string FileStem => "static_zones";
        protected override void SetParticlesVisible(bool on) { }
        protected override void StepSim(float dt) { }

        static readonly Dictionary<string, int[]> ExpectedStations = new Dictionary<string, int[]>
        { { "A", new[] { 435, 816, 1250 } }, { "B", new[] { 325, 816, 1307 } }, { "F", new[] { 248, 816, 1200 } } };
        static string ApprovedDir(string id) => $"../ArtSource/Approved/Environment/zone_{id}_v001";
        static string[] Masks(string id) => id == "A" ? ParticleArtLabPaths.ZoneAMasks : id == "B" ? ParticleArtLabPaths.ZoneBMasks : ParticleArtLabPaths.ZoneFMasks;
        static int CountAlpha255(string png)
        {
            var t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes(png));
            int n = 0; foreach (var c in t.GetPixels32()) if (c.a == 255) n++;
            Object.Destroy(t); return n;
        }

        /// <summary>Pixels whose "alpha 255" state differs between the approved PNG and the texture the scene uses.</summary>
        static int MaskPositionMismatch(string png, Texture2D used)
        {
            var t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes(png));
            var a = t.GetPixels32(); var b = used.GetPixels32();
            Object.Destroy(t);
            if (a.Length != b.Length) return int.MaxValue;
            int n = 0; for (int i = 0; i < a.Length; i++) if ((a[i].a == 255) != (b[i].a == 255)) n++;
            return n;
        }

        static string ScenePath(string id) => id == "A" ? ParticleArtLabPaths.ZoneAScenePath : id == "B" ? ParticleArtLabPaths.ZoneBScenePath : ParticleArtLabPaths.ZoneFScenePath;

        IEnumerator Load(string id)
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath(id), new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _st = Object.FindFirstObjectByType<LabStage>();
            _dg = Object.FindFirstObjectByType<ZoneDiagnostics>();
            Assert.IsNotNull(_st); Assert.IsNotNull(_dg);
            Assert.AreEqual(id, _st.zoneId);
            _cam = _st.cam;
            _st.keys = false;
            _dg.showPanel = false; _dg.SetAll(false);
            InitRender();
        }

        RectInt CharBox(out Color32[] full)
        {
            full = Render(); _st.characterRenderer.enabled = false; var none = Render(); _st.characterRenderer.enabled = true;
            return ChangedBox(full, none, new RectInt(0, 0, RW, RH), out _);
        }

        IEnumerator Check(string id)
        {
            yield return Load(id);
            Line($"\n## Zone {id} ({ScenePath(id)})");
            // 1. layers vs approved view
            _st.character.gameObject.SetActive(false); // the rig has several renderers: hide all of it
            yield return null;
            var composite = Render();
            _st.back.enabled = false; _st.front.enabled = false; _st.viewReference.enabled = true;
            var view = Render();
            _st.viewReference.enabled = false; _st.back.enabled = true; _st.front.enabled = true; _st.character.gameObject.SetActive(true);
            yield return null;
            int diff = 0, maxD = 0;
            for (int i = 0; i < composite.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(composite[i].r - view[i].r), Mathf.Max(Mathf.Abs(composite[i].g - view[i].g), Mathf.Abs(composite[i].b - view[i].b)));
                if (d > 0) diff++; maxD = Mathf.Max(maxD, d);
            }
            SaveFull($"Z{id}_01_layers_no_character.png", composite);
            Line($"- back + front vs view.png (character off, no dynamics): {diff} px differ, largest channel difference {maxD}; sorting back {_st.back.sortingOrder} · character {_st.characterRenderer.sortingOrder} · front {_st.front.sortingOrder}; camera ortho {_cam.orthographicSize:0.00}");
            Metrics[$"{id}_view_diff_px"] = diff; Metrics[$"{id}_view_max_diff"] = maxD;
            Assert.LessOrEqual(maxD, 2, $"zone {id}: layers do not reproduce the approved view");
            Assert.AreEqual(0, _st.back.sortingOrder); Assert.AreEqual(10, _st.characterRenderer.sortingOrder); Assert.AreEqual(20, _st.front.sortingOrder);
            // 2. no particle fields: dynamics are not approved here
            Assert.IsNull(Object.FindFirstObjectByType<LeafField>(), "static zone must not have a leaf field");
            Assert.IsNull(Object.FindFirstObjectByType<SakuraPetalField>(), "static zone must not have a sakura field");
            Assert.IsNull(Object.FindFirstObjectByType<RainField>()); Assert.IsNull(Object.FindFirstObjectByType<RainFieldR04>());
            // 3. stations: checked against the approved anchors file read here (not the scene's own list) and the hand-off values
            string anchorsText = File.ReadAllText(Path.Combine(ApprovedDir(id), $"anchors_{id}.json"));
            var sx = Regex.Match(anchorsText, "\"suggested_x\"\\s*:\\s*\\[([^\\]]*)\\]");
            Assert.IsTrue(sx.Success, $"zone {id}: anchors file has no suggested_x");
            var approvedStations = sx.Groups[1].Value.Split(',').Select(v => (int)float.Parse(v.Trim(), CultureInfo.InvariantCulture)).ToArray();
            CollectionAssert.AreEqual(ExpectedStations[id], approvedStations, $"zone {id}: anchors suggested_x is not the hand-off value");
            CollectionAssert.AreEqual(approvedStations, _st.stations, $"zone {id}: scene stations differ from the approved anchors (value or order)");
            var gy = Regex.Match(anchorsText, "\"ground_y\"\\s*:\\s*(\\d+)");
            Assert.AreEqual(ParticleArtLabPaths.GroundY, float.Parse(gy.Groups[1].Value, CultureInfo.InvariantCulture), $"zone {id}: approved ground_y is not 747");
            Assert.AreEqual(ParticleArtLabPaths.GroundY, _st.groundY);
            var shots = new List<(Color32[], int, int)>();
            foreach (int x in approvedStations)
            {
                _st.SetX(x);
                yield return null; yield return null;
                var cb = CharBox(out var full);
                _st.front.enabled = false; var cbNoFront = CharBox(out _); _st.front.enabled = true;
                var feet = ScreenToArt(cb.x + cb.width * 0.5f, cb.yMax);
                float hArt = cbNoFront.height / (float)RH * ParticleArtLabPaths.ArtH;
                var feetNoFront = ScreenToArt(cbNoFront.x + cbNoFront.width * 0.5f, cbNoFront.yMax);
                Line($"- station X={x}: character {hArt:0} art px tall, lowest opaque row y {feetNoFront.y:0.0} (front layer off), visible bottom with the front layer {feet.y:0.0}; mask_shelter at the feet {(_dg.IsActive("shelter", x, 740) ? "yes" : "no")}");
                Metrics[$"{id}_X{x}_feet_y"] = feetNoFront.y;
                Assert.AreEqual(ParticleArtLabPaths.GroundY, feetNoFront.y, 2.5f, $"zone {id} X={x}: feet not on Y=747");
                Assert.AreEqual(feetNoFront.y, feet.y, 0.5f, $"zone {id} X={x}: the front layer covers the feet");
                Assert.That(hArt, Is.InRange(270f, 288f), $"zone {id} X={x}: character height {hArt:0} art px is outside the 288 px frame / expected 278");
                Assert.AreEqual(x, ScreenToArt(cbNoFront.x + cbNoFront.width * 0.5f, 0).x, 60f, $"zone {id} X={x}: character is not at the station");
                SaveFull($"Z{id}_02_station_X{x}.png", full);
                shots.Add((Downscale(full, RW, RH, 3, out int w, out int h), w, h));
            }
            Save($"Z{id}_02_stations_third.png", Stack(shots, true, out int sw, out int sh), sw, sh);
            _st.SetX(_st.stations[1]);
            yield return null;
            // 4. masks and anchors
            for (int m = 0; m < _dg.maskNames.Length; m++)
            {
                _dg.SetAll(false); _dg.show[m] = true; _dg.Apply();
                SaveFull($"Z{id}_03_mask_{m + 1}_{_dg.maskNames[m]}.png", Render());
                int own = CountAlpha255(Path.Combine(ApprovedDir(id), $"mask_{_dg.maskNames[m]}.png"));
                Line($"- mask_{_dg.maskNames[m]}: {_dg.CountActive(m)} px active (approved PNG alpha 255: {own}; positions compared pixel by pixel)");
                Assert.AreEqual(own, _dg.CountActive(m), $"zone {id}: mask_{_dg.maskNames[m]} active pixels differ from the approved PNG");
                int moved = MaskPositionMismatch(Path.Combine(ApprovedDir(id), $"mask_{_dg.maskNames[m]}.png"), _dg.maskTextures[m]);
                Assert.AreEqual(0, moved, $"zone {id}: mask_{_dg.maskNames[m]} active pixels are not at the approved positions");
                Metrics[$"{id}_mask_{_dg.maskNames[m]}_px"] = _dg.CountActive(m);
            }
            CollectionAssert.AreEqual(Masks(id), _dg.maskNames, $"zone {id}: mask list differs from the hand-off");
            _dg.SetAll(false); _dg.showAnchors = true; _dg.Apply();
            yield return null;
            SaveFull($"Z{id}_04_anchors.png", Render());
            _dg.SetAll(false);
            Line($"- anchors: emit {_dg.emit.Length}, drip {_dg.drip.Length}, impact {_dg.impact.Length}, lights {_dg.lights.Length}, shelter rects {_dg.shelterRects.Length}, canopy points {_dg.canopyPointCount}; character walk range X {_st.minX:0}..{_st.maxX:0}");
            if (id == "F") Assert.LessOrEqual(_st.maxX, ParticleArtLabPaths.ZoneFPlatformEndX, "zone F: the character must stay on the flat platform (X <= 1360)");
        }

        [UnityTest, Order(1)] public IEnumerator Zone_A() { yield return Check("A"); }
        [UnityTest, Order(2)] public IEnumerator Zone_B() { yield return Check("B"); }
        [UnityTest, Order(3)] public IEnumerator Zone_F() { yield return Check("F"); }
    }
}
