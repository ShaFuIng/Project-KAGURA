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
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// ENV-02 leaves: approved v001 against the v002 night-readability CANDIDATE, in the stand-alone leaf test scene (E backdrop).
    /// Sprites are swapped at runtime only; the scene keeps v001 and no default changes. The x1.3 set is the earlier in-memory
    /// test copy of v001 (not art). Fixed seed, manual 1/30 s steps. Evidence: KAGURA_PAL_EVIDENCE.
    /// </summary>
    public class LeafV002ReviewPlayModeTests : LabTestBase
    {
        LeafField _f;
        ToriiPassController _tp;
        Sprite[] _v1, _v2, _v1x13;
        readonly List<Object> _temp = new List<Object>();

        protected override string ReportTitle => "Particle Art Lab · ENV-02 leaves · v001 vs v002 candidate review (stand-alone test scene, E backdrop)";
        protected override string FileStem => "leaf_v002_review";
        protected override void SetParticlesVisible(bool on) => _f.SetRenderersEnabled(on);
        protected override void StepSim(float dt) => _f.Step(dt);

        const float ColourStrong = 40f; // RGB distance (0-441) that counts as clearly different from the backdrop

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
            Assert.IsNotNull(_f); Assert.IsNotNull(_tp);
            _cam = _tp.cam;
            _f.autoStep = false; _f.prewarmSeconds = 0f;
            var d = new LeafLabSettings();
            _f.settings.layerPx = (float[])d.layerPx.Clone(); _f.settings.layerShare = (float[])d.layerShare.Clone(); _f.settings.rate = LeafLabSettings.DefaultRate;
            _f.settings.wind = new WindSettings(); Wind(-65f, 0.35f);
            _f.settings.shape = -1; _f.settings.enableGinkgo = true; _f.settings.enableThreeLobed = true; _f.settings.behindCharacter = false;
            _f.frozenLayerLook = false;
            _f.ApplySorting();
            var panel = Object.FindFirstObjectByType<LeafLabPanel>();
            if (panel != null) panel.showPanel = false;
            InitRender();
            _v1 = (Sprite[])_f.shapes.Clone();
#if UNITY_EDITOR
            _v2 = AssetDatabase.LoadAllAssetsAtPath(ParticleArtLabPaths.LeafV002SheetAsset).OfType<Sprite>().OrderBy(s => s.name).ToArray();
#endif
            Assert.IsNotNull(_v2); Assert.AreEqual(8, _v2.Length, "v002 candidate sheet not imported (run ZoneLabBuilder.ImportLeafV002Batch)");
            _v1x13 = Brightened(_v1, 1.3f);
            _f.SetShapeSprites(_v1);
            _f.ResetFieldNoPrewarm();
        }

        [TearDown]
        public void Cleanup() { foreach (var o in _temp) if (o != null) Object.Destroy(o); _temp.Clear(); }

        void Wind(float speed, float gust) { _f.settings.wind.speed = speed; _f.settings.wind.gust = gust; }

        Sprite[] Brightened(Sprite[] src, float factor)
        {
            var tex0 = src[0].texture;
            var px = tex0.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                px[i] = new Color32((byte)Mathf.Min(255f, c.r * factor), (byte)Mathf.Min(255f, c.g * factor), (byte)Mathf.Min(255f, c.b * factor), c.a);
            }
            var tex = new Texture2D(tex0.width, tex0.height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TEST_leaf_v001_x1.3" };
            tex.SetPixels32(px); tex.Apply(false);
            _temp.Add(tex);
            var res = new Sprite[src.Length];
            for (int k = 0; k < src.Length; k++)
            {
                var r = src[k].rect;
                res[k] = Sprite.Create(tex, r, new Vector2(src[k].pivot.x / r.width, src[k].pivot.y / r.height), src[k].pixelsPerUnit, 0, SpriteMeshType.FullRect);
                _temp.Add(res[k]);
            }
            return res;
        }

        static float Dist(Color32 a, Color32 b)
        {
            float dr = a.r - b.r, dg = a.g - b.g, db = a.b - b.b;
            return Mathf.Sqrt(dr * dr + dg * dg + db * db);
        }

        /// <summary>Changed px, clearly different px (RGB distance over ColourStrong) and mean RGB distance inside a window centred on an art position.</summary>
        (int changed, int strong, float meanDist) Probe(Color32[] withP, Color32[] without, Vector2 art, float cellPx)
        {
            var c = ArtToScreen(art.x, art.y);
            int half = Mathf.CeilToInt(cellPx * 0.5f) + 2, changed = 0, strong = 0; float sum = 0f;
            for (int y = Mathf.Max(0, (int)c.y - half); y < Mathf.Min(RH, (int)c.y + half); y++)
                for (int x = Mathf.Max(0, (int)c.x - half); x < Mathf.Min(RW, (int)c.x + half); x++)
                {
                    int i = Idx(x, y);
                    if (!Diff(withP[i], without[i])) continue;
                    float dd = Dist(withP[i], without[i]);
                    changed++; sum += dd; if (dd > ColourStrong) strong++;
                }
            return (changed, strong, changed > 0 ? sum / changed : 0f);
        }

        /// <summary>Leaves in the air that show at least 12% of their cell area as clearly different px (about 40% of a leaf's own area).</summary>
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
            return new RectInt(ax, ay, Mathf.Clamp((int)b.x, ax + 1, RW) - ax, Mathf.Clamp((int)b.y, ay + 1, RH) - ay);
        }

        RectInt CharacterBox()
        {
            _f.SetRenderersEnabled(false);
            var full = Render(); _tp.characterRenderer.enabled = false; var noChar = Render(); _tp.characterRenderer.enabled = true;
            _f.SetRenderersEnabled(true);
            return ChangedBox(full, noChar, new RectInt(0, 0, RW, RH), out _);
        }

        // ------------------------------------------------------------------ A. v001 / v001 x1.3 / v002
        [UnityTest, Order(1)]
        public IEnumerator A_Version_And_Brightness_Compare()
        {
            yield return Load();
            Line("## A. v001 approved / v001 RGB x1.3 (earlier in-memory test copy) / v002 candidate");
            Line($"Same seed, camera and settings: sizes 24/32/48 px, shares {string.Join("/", _f.settings.layerShare)}, 1.3 leaves/s, breeze -65 px/s gust 0.35. 20 s prewarm, 20 s recorded, still at t = 40 s.");
            var sets = new (string id, Sprite[] sprites)[] { ("A1_v001", _v1), ("A2_v001_x1.3", _v1x13), ("A3_v002", _v2) };
            var stills = new List<Color32[]>();
            var snaps = new List<Dictionary<uint, Vector4>>();
            Color32[] without = null;
            foreach (var s in sets)
            {
                _f.SetShapeSprites(s.sprites);
                _f.ResetFieldNoPrewarm(); Prewarm(20f);
                int samples = 0, readable = 0, total = 0, frames = 0, aliveSum = 0;
                yield return Run(20f, $"A_{s.id}_breeze_20s.mp4", i =>
                {
                    frames++; aliveSum += _f.AliveCount;
                    if (i % 15 != 0) return;
                    var w = Render(); var wo = RenderWithoutParticles();
                    var r = Readable(w, wo); readable += r.readable; total += r.total; samples++;
                });
                var still = Render(); without = RenderWithoutParticles();
                stills.Add(still); snaps.Add(Snapshot());
                SaveFull($"A_{s.id}_t40s.png", still);
                var now = Readable(still, without);
                Line($"- {s.id}: alive mean {aliveSum / (float)frames:0.0}; leaves clearly readable against the backdrop: {readable}/{total} leaf-samples ({100f * readable / Mathf.Max(1, total):0.0}%) over {samples} sampled frames; at t = 40 s {now.readable}/{now.total}");
                Metrics[$"{s.id}_readable_pct"] = 100f * readable / Mathf.Max(1, total); Metrics[$"{s.id}_alive_mean"] = aliveSum / (float)frames;
            }
            // identical particles in the three sets
            for (int k = 1; k < snaps.Count; k++)
            {
                Assert.AreEqual(snaps[0].Count, snaps[k].Count, "particle count differs between sets");
                foreach (var kv in snaps[0])
                {
                    Assert.IsTrue(snaps[k].TryGetValue(kv.Key, out var o), "particle id missing in " + sets[k].id);
                    Assert.AreEqual(0f, (kv.Value - o).magnitude, 1e-4f, "position / rotation / shape differs in " + sets[k].id);
                }
            }
            Line($"- identity check at t = 40 s: {snaps[0].Count} particles, same id, position, rotation and system (layer + shape) in all three sets");
            Metrics["A_particles_t40"] = snaps[0].Count;

            var half = stills.Select(st => { var dpx = Downscale(st, RW, RH, 2, out int dw, out int dh); return (dpx, dw, dh); }).ToList();
            Save("A_side_by_side_v001__v001x1.3__v002_half.png", Stack(half, false, out int W, out int H), W, H);
            var regions = new (string id, RectInt r)[] { ("left_forest", ArtRect(0, 150, 420, 560)), ("sky_right", ArtRect(950, 0, 1400, 330)), ("ground_centre", ArtRect(560, 560, 1140, 800)) };
            foreach (var rg in regions)
            {
                var parts = stills.Select(st => { var c = Crop(st, rg.r, 1, out int cw, out int ch); return (c, cw, ch); }).ToList();
                Save($"A_crop_{rg.id}_v001__v001x1.3__v002_1to1.png", Stack(parts, false, out int w2, out int h2), w2, h2);
            }
            Line("- saved A_*_breeze_20s.mp4, A_*_t40s.png, A_side_by_side_*_half.png, A_crop_{left_forest,sky_right,ground_centre}_*_1to1.png (left to right: v001, v001 x1.3, v002)");

            // 05 / 07 against the sakura petals: colour numbers and a static side-by-side (sprites only, not a field)
            _f.SetShapeSprites(_v1); _f.ResetFieldNoPrewarm();
#if UNITY_EDITOR
            var sakura = AssetDatabase.LoadAllAssetsAtPath(ParticleArtLabPaths.SheetAsset).OfType<Sprite>().OrderBy(x => x.name).ToArray();
            Assert.AreEqual(8, sakura.Length);
            Line("\n### A. 05 / 07 against the ENV-01 petals (mean colour of opaque px; petals shown with their night tint 0.88)");
            Color Mean(Sprite sp, float mul)
            {
                var px = sp.texture.GetPixels32(); var r = sp.rect; double rr = 0, gg = 0, bb = 0; int n = 0;
                for (int y = 0; y < (int)r.height; y++) for (int x = 0; x < (int)r.width; x++)
                {
                    var c = px[((int)r.y + y) * sp.texture.width + (int)r.x + x];
                    if (c.a == 0) continue; rr += c.r; gg += c.g; bb += c.b; n++;
                }
                return new Color((float)(rr / n / 255) * mul, (float)(gg / n / 255) * mul, (float)(bb / n / 255) * mul);
            }
            string Desc(Color c) { Color.RGBToHSV(c, out float h, out float s, out float v); return $"RGB {c.r * 255:0},{c.g * 255:0},{c.b * 255:0} · hue {h * 360:0}° sat {s:0.00} val {v:0.00}"; }
            Color petal = Color.black; for (int k = 0; k < 8; k++) petal += Mean(sakura[k], 0.88f) / 8f;
            Line($"- sakura petals (8 shapes averaged): {Desc(petal)}");
            Color.RGBToHSV(petal, out float ph, out float psat, out float pv);
            foreach (int k in new[] { 4, 6 })
            {
                var c1 = Mean(_v1[k], 1f); var c2 = Mean(_v2[k], 1f);
                Color.RGBToHSV(c2, out float h2, out float s2, out float v2);
                float dh = Mathf.Abs(Mathf.DeltaAngle(h2 * 360f, ph * 360f));
                Line($"- leaf {k + 1:00}: v001 {Desc(c1)} | v002 {Desc(c2)} | v002 to petal: hue apart {dh:0}°, value {v2 - pv:+0.00;-0.00}, RGB distance {Dist((Color32)c2, (Color32)petal):0}");
                Metrics[$"leaf{k + 1:00}_v002_hue_from_petal_deg"] = dh; Metrics[$"leaf{k + 1:00}_v002_rgb_dist_from_petal"] = Dist((Color32)c2, (Color32)petal);
            }
            // static side-by-side on the sky and on the city: row 1 petals 16 px (mid), row 2 petals 24 px (near), row 3 leaves 24 px, row 4 leaves 32 px
            var gos = new List<GameObject>();
            void Put(Sprite sp, float ax, float ay, float px, float mul)
            {
                var go = new GameObject("TEST_static_" + sp.name); gos.Add(go);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sp; sr.sharedMaterial = _f.material; sr.sortingOrder = 300; sr.color = new Color(mul, mul, mul, 1f);
                float world = ParticleArtLabPaths.WorldSizeForScreenPx(px, _cam.orthographicSize);
                go.transform.position = ParticleArtLabPaths.ArtToWorld(ax, ay);
                go.transform.localScale = Vector3.one * (world / (sp.rect.width / sp.pixelsPerUnit));
            }
            var spots = new (string id, float x0, float y0)[] { ("night_sky", 1010f, 24f), ("neon_city", 1090f, 440f) };
            var cmp = new List<(Color32[], int, int)>();
            foreach (var spot in spots)
            {
                for (int k = 0; k < 8; k++) { Put(sakura[k], spot.x0 + 40f * k, spot.y0, 16f, 0.88f); Put(sakura[k], spot.x0 + 40f * k, spot.y0 + 30f, 24f, 0.88f); }
                var leaves = new[] { _v2[4], _v2[6], _v1[4], _v1[6], _v2[1], _v2[3] };
                for (int k = 0; k < leaves.Length; k++) { Put(leaves[k], spot.x0 + 40f * k, spot.y0 + 64f, 24f, 1f); Put(leaves[k], spot.x0 + 40f * k, spot.y0 + 100f, 32f, 1f); }
                yield return null;
                var img = Render();
                var c = Crop(img, ArtRect(spot.x0 - 24f, spot.y0 - 16f, spot.x0 + 40f * 7 + 24f, spot.y0 + 124f), 3, out int cw, out int ch);
                cmp.Add((c, cw, ch));
                foreach (var g in gos) Object.Destroy(g); gos.Clear();
                yield return null;
            }
            Save("A_petals_vs_leaves_05_07_sky_city_x3.png", Stack(cmp, true, out int PW, out int PH), PW, PH);
            Line("- saved A_petals_vs_leaves_05_07_sky_city_x3.png (rows: petals 16 px, petals 24 px, leaves 24 px, leaves 32 px; leaf columns: v002 05, v002 07, v001 05, v001 07, v002 02, v002 04)");
#endif
        }

        // ------------------------------------------------------------------ B. backdrop readability
        static Vector2[] Grid(float cx, float cy, float colGap)
        {
            float[] dy = { -36f, -4f, 38f };
            var p = new Vector2[9];
            for (int s = 0; s < 3; s++) for (int r = 0; r < 3; r++) p[s * 3 + r] = new Vector2(cx + (r - 1) * colGap, cy + dy[s]);
            return p;
        }
        static Vector2[] Row(float x0, float y, float gap)
        {
            var p = new Vector2[9];
            for (int i = 0; i < 9; i++) p[i] = new Vector2(x0 + gap * i, y);
            return p;
        }

        [UnityTest, Order(2)]
        public IEnumerator B_Backdrop_Readability()
        {
            yield return Load();
            Line("\n## B. Readability on five E-zone backdrops (static leaves, upright cell sizes 24 / 32 / 48 px, rotations 0° / 45° / 90°, no layer tint)");
            Line($"Per leaf: changed px, px whose RGB distance from the backdrop is over {ColourStrong:0} (\"strong\"), mean RGB distance (0-441). 24 px numbers are the mean of the three rotations.");
            var bgs = new (string id, string label, Vector2[] pos)[]
            {
                ("night_sky", "deep blue night sky", Grid(1060f, 70f, 44f)),
                ("cedar_bark", "left cedar bark", Grid(165f, 370f, 36f)),
                ("dark_foliage", "dark green foliage", Grid(255f, 110f, 44f)),
                ("neon_city", "far neon city", Grid(1210f, 500f, 44f)),
                ("wet_stone", "wet stone platform", Row(1090f, 748f, 46f)),
            };
            float[] rots = { 0f, 45f, 90f };
            var versions = new (string id, Sprite[] sp)[] { ("v001", _v1), ("v002", _v2) };
            var weakAll = new List<string>();
            foreach (var bg in bgs)
            {
                float minX = bg.pos.Min(p => p.x) - 30f, maxX = bg.pos.Max(p => p.x) + 30f, minY = bg.pos.Min(p => p.y) - 30f, maxY = bg.pos.Max(p => p.y) + 30f;
                var rect = ArtRect(minX, minY, maxX, maxY);
                _f.ResetFieldNoPrewarm(); yield return null;
                var without = RenderWithoutParticles();
                var rows = new List<(Color32[], int, int)>();
                var stat = new float[2, 8, 3]; // version, shape, {mean dist 24, strong fraction 24, strong fraction 32}
                for (int v = 0; v < 2; v++)
                {
                    _f.SetShapeSprites(versions[v].sp);
                    var cols = new List<(Color32[], int, int)>();
                    for (int k = 0; k < 8; k++)
                    {
                        _f.ResetFieldNoPrewarm();
                        for (int s = 0; s < 3; s++) for (int r = 0; r < 3; r++) _f.PlaceStatic(k, bg.pos[s * 3 + r].x, bg.pos[s * 3 + r].y, rots[r], s);
                        yield return null;
                        var withP = Render();
                        for (int s = 0; s < 2; s++)
                        {
                            float dsum = 0f, fsum = 0f;
                            for (int r = 0; r < 3; r++)
                            {
                                var pr = Probe(withP, without, bg.pos[s * 3 + r], _f.settings.layerPx[s]);
                                dsum += pr.meanDist; fsum += pr.changed > 0 ? pr.strong / (float)pr.changed : 0f;
                            }
                            if (s == 0) { stat[v, k, 0] = dsum / 3f; stat[v, k, 1] = fsum / 3f; } else stat[v, k, 2] = fsum / 3f;
                        }
                        var c = Crop(withP, rect, 1, out int cw, out int ch);
                        cols.Add((c, cw, ch));
                    }
                    var row = Stack(cols, false, out int rw, out int rh, 4);
                    rows.Add((row, rw, rh));
                }
                var img = Stack(rows, true, out int W, out int H, 12);
                Save($"B_{bg.id}_8shapes_v001_top_v002_bottom_1to1.png", img, W, H);
                // x3 nearest
                var big = new Color32[W * 3 * H * 3];
                for (int y = 0; y < H * 3; y++) for (int x = 0; x < W * 3; x++) big[y * W * 3 + x] = img[(y / 3) * W + x / 3];
                Save($"B_{bg.id}_8shapes_v001_top_v002_bottom_x3.png", big, W * 3, H * 3);

                var sb = new StringBuilder($"- {bg.id} ({bg.label}) at 24 px, v001 -> v002 [mean RGB distance | strong share]: ");
                for (int k = 0; k < 8; k++)
                {
                    sb.Append($"{k + 1:00} {stat[0, k, 0]:0}->{stat[1, k, 0]:0} | {stat[0, k, 1]:P0}->{stat[1, k, 1]:P0}; ");
                    Metrics[$"B_{bg.id}_{k + 1:00}_v001_dist24"] = stat[0, k, 0]; Metrics[$"B_{bg.id}_{k + 1:00}_v002_dist24"] = stat[1, k, 0];
                    Metrics[$"B_{bg.id}_{k + 1:00}_v001_strong24"] = stat[0, k, 1]; Metrics[$"B_{bg.id}_{k + 1:00}_v002_strong24"] = stat[1, k, 1];
                    if (stat[1, k, 1] < 0.5f) weakAll.Add($"{k + 1:00} on {bg.id} @24 px ({stat[1, k, 1]:P0} strong, v001 {stat[0, k, 1]:P0})");
                    if (stat[1, k, 2] < 0.5f) weakAll.Add($"{k + 1:00} on {bg.id} @32 px ({stat[1, k, 2]:P0} strong)");
                }
                Line(sb.ToString());
            }
            Line(weakAll.Count == 0 ? "- v002: every shape has at least half of its visible px clearly different from every backdrop at 24 and 32 px"
                                    : "- v002 WEAK (under half of the visible px clearly different from the backdrop): " + string.Join(", ", weakAll));
            Metrics["B_v002_weak_count"] = weakAll.Count;
            Line("- saved B_{night_sky,cedar_bark,dark_foliage,neon_city,wet_stone}_8shapes_v001_top_v002_bottom_{1to1,x3}.png (columns 01-08; in each cell rows = 24 / 32 / 48 px, columns = 0° / 45° / 90°; wet_stone is one row: 24 px x3 rotations, 32 px x3, 48 px x3)");

            // 24 px rotation sweep on the bark: flicker / broken outline
            Line("\n### B. 24 px rotation sweep on the cedar bark (every 10°, 36 angles): strong px per angle");
            var centre = new Vector2(165f, 370f);
            _f.ResetFieldNoPrewarm(); yield return null;
            var bare = RenderWithoutParticles();
            for (int v = 0; v < 2; v++)
            {
                _f.SetShapeSprites(versions[v].sp);
                var sb = new StringBuilder($"- {versions[v].id}: ");
                for (int k = 0; k < 8; k++)
                {
                    _f.ResetFieldNoPrewarm();
                    _f.PlaceStatic(k, centre.x, centre.y, 0f, LeafField.Far);
                    var strong = new List<float>(); var changed = new List<float>();
                    for (int a = 0; a < 360; a += 10)
                    {
                        _f.SetFrozenRotation(a);
                        yield return null;
                        var pr = Probe(Render(), bare, centre, 24f);
                        strong.Add(pr.strong); changed.Add(pr.changed);
                    }
                    float mean = strong.Average(), min = strong.Min(), sd = Mathf.Sqrt(strong.Select(x => (x - mean) * (x - mean)).Average());
                    float cmean = changed.Average(), cmin = changed.Min();
                    sb.Append($"{k + 1:00} strong mean {mean:0} min {min:0} sd {100f * sd / Mathf.Max(1f, mean):0}% (drawn px mean {cmean:0} min {cmin:0}); ");
                    Metrics[$"B_sweep_{versions[v].id}_{k + 1:00}_strong_mean"] = mean; Metrics[$"B_sweep_{versions[v].id}_{k + 1:00}_strong_min"] = min; Metrics[$"B_sweep_{versions[v].id}_{k + 1:00}_drawn_min_over_mean"] = cmin / Mathf.Max(1f, cmean);
                }
                Line(sb.ToString());
            }
            _f.SetShapeSprites(_v1); _f.ResetFieldNoPrewarm();
        }

        // ------------------------------------------------------------------ C. depth shares
        [UnityTest, Order(3)]
        public IEnumerator C_Depth_Share_Compare()
        {
            yield return Load();
            Line("\n## C. Depth shares with v002 (1.3 leaves/s, breeze, same seed; 20 s prewarm, 20 s recorded)");
            var cb = CharacterBox();
            var face = new RectInt(cb.x + cb.width / 4, cb.y + cb.height / 16, cb.width / 2, cb.height / 6);
            Rect ToArt(RectInt r) => new Rect(r.x / (float)RW * ParticleArtLabPaths.ArtW, r.y / (float)RH * ParticleArtLabPaths.ArtH, r.width / (float)RW * ParticleArtLabPaths.ArtW, r.height / (float)RH * ParticleArtLabPaths.ArtH);
            var faceArt = ToArt(face); var bodyArt = ToArt(cb);
            Line($"- character bbox {cb.width}x{cb.height} screen px; face rect (art px) x {faceArt.x:0}..{faceArt.xMax:0}, y {faceArt.y:0}..{faceArt.yMax:0}. A leaf counts when its drawn square (70% of the cell) overlaps the rect; far leaves are behind the character and do not count.");
            _f.SetShapeSprites(_v2);
            var cases = new (string id, float far, float mid, float near)[] { ("C1_25-70-5", 25, 70, 5), ("C2_20-70-10", 20, 70, 10), ("C3_20-65-15", 20, 65, 15) };
            var stills = new List<(Color32[], int, int)>();
            foreach (var c in cases)
            {
                _f.settings.layerShare = new[] { c.far, c.mid, c.near };
                _f.ResetFieldNoPrewarm(); Prewarm(20f);
                int frames = 0, faceFrames = 0, run = 0, longest = 0, bodyFrames = 0, nearBodyFrames = 0, samples = 0, readable = 0, total = 0, nearMax = 0;
                var layerSum = new int[3]; var steps = new List<float>();
                yield return Run(20f, $"C_{c.id}_v002_breeze_20s.mp4", i =>
                {
                    frames++; steps.Add(_f.LastStepMs);
                    bool onFace = false, onBody = false, nearOnBody = false; int near = 0;
                    foreach (var p in _f.Inspect())
                    {
                        layerSum[p.layer]++;
                        if (p.layer == LeafField.Near) near++;
                        if (p.layer == LeafField.Far || p.alpha < 0.5f) continue;
                        float h = _f.settings.layerPx[p.layer] * 0.35f * ParticleArtLabPaths.ArtW / RW;
                        var lr = new Rect(p.art.x - h, p.art.y - h, 2f * h, 2f * h);
                        if (lr.Overlaps(faceArt)) onFace = true;
                        if (lr.Overlaps(bodyArt)) { onBody = true; if (p.layer == LeafField.Near) nearOnBody = true; }
                    }
                    nearMax = Mathf.Max(nearMax, near);
                    if (onFace) { faceFrames++; run++; longest = Mathf.Max(longest, run); } else run = 0;
                    if (onBody) bodyFrames++; if (nearOnBody) nearBodyFrames++;
                    if (i % 15 != 0) return;
                    var w = Render(); var wo = RenderWithoutParticles();
                    var r = Readable(w, wo); readable += r.readable; total += r.total; samples++;
                });
                var still = Render();
                SaveFull($"C_{c.id}_v002_t40s.png", still);
                stills.Add((Downscale(still, RW, RH, 2, out int dw, out int dh), dw, dh));
                steps.Sort();
                Line($"- {c.id}: alive mean far {layerSum[0] / (float)frames:0.0} · mid {layerSum[1] / (float)frames:0.0} · near {layerSum[2] / (float)frames:0.00} (near max {nearMax}); emitted {_f.EmittedTotal} in 40 s; " +
                     $"face overlapped in {faceFrames}/{frames} frames ({100f * faceFrames / frames:0.0}%), longest run {longest / 30f:0.00} s; character bbox overlapped {100f * bodyFrames / frames:0.0}% (by a near leaf {100f * nearBodyFrames / frames:0.0}%); " +
                     $"readable {100f * readable / Mathf.Max(1, total):0.0}% of {total} leaf-samples; leaf step median {steps[steps.Count / 2]:0.000} ms, p95 {steps[(int)(steps.Count * 0.95f)]:0.000} ms");
                Metrics[$"{c.id}_face_pct"] = 100f * faceFrames / frames; Metrics[$"{c.id}_face_longest_s"] = longest / 30f; Metrics[$"{c.id}_body_pct"] = 100f * bodyFrames / frames;
                Metrics[$"{c.id}_near_body_pct"] = 100f * nearBodyFrames / frames; Metrics[$"{c.id}_alive_near_mean"] = layerSum[2] / (float)frames; Metrics[$"{c.id}_alive_mean"] = (layerSum[0] + layerSum[1] + layerSum[2]) / (float)frames;
                Metrics[$"{c.id}_step_ms_p95"] = steps[(int)(steps.Count * 0.95f)];
            }
            Save("C_shares_25-70-5__20-70-10__20-65-15_t40s_half.png", Stack(stills, false, out int W, out int H), W, H);
            Line("- saved C_*_v002_breeze_20s.mp4, C_*_v002_t40s.png, C_shares_*_t40s_half.png. Face / body numbers are 20 s of one seed with the character standing at the torii; no umbrella or skill effect was on screen.");
            _f.settings.layerShare = new LeafLabSettings().layerShare; _f.SetShapeSprites(_v1);
        }

        // ------------------------------------------------------------------ D. wind and natural motion
        [UnityTest, Order(4)]
        public IEnumerator D_Wind_And_Motion()
        {
            yield return Load();
            Line("\n## D. Wind cases with v002 (shares from lab defaults, 1.3 leaves/s, same seed; 20 s prewarm, 20 s recorded)");
            _f.SetShapeSprites(_v2);
            var cases = new (string id, float speed, float gust)[] { ("none", 0f, 0f), ("breeze", -65f, 0.35f), ("gust", -110f, 0.9f), ("headwind", 65f, 0.35f) };
            var grid = new List<(Color32[], int, int)>();
            foreach (var c in cases)
            {
                Wind(c.speed, c.gust);
                _f.ResetFieldNoPrewarm(); Prewarm(20f);
                var prev = new Dictionary<uint, Vector4>();
                var fall = new Dictionary<uint, List<float>>(); var spin = new Dictionary<uint, List<float>>(); var drift = new Dictionary<uint, List<float>>();
                int frames = 0, aliveSum = 0, glide = 0, drop = 0, rising = 0, leafFrames = 0;
                Color32[] trails = null;
                yield return Run(20f, $"D_{c.id}_v002_20s.mp4", i =>
                {
                    frames++;
                    var info = _f.Inspect(); aliveSum += info.Count;
                    var landed = new HashSet<uint>();
                    foreach (var p in info) { if (p.landed) { landed.Add(p.id); continue; } leafFrames++; if (p.mode == 1) glide++; else if (p.mode == 2) drop++; }
                    var snap = Snapshot();
                    foreach (var kv in snap)
                    {
                        if (landed.Contains(kv.Key) || !prev.TryGetValue(kv.Key, out var o)) continue;
                        float vy = -(kv.Value.y - o.y) / Dt * ParticleArtLabPaths.ArtPerUnit, vx = (kv.Value.x - o.x) / Dt * ParticleArtLabPaths.ArtPerUnit;
                        float w = Mathf.DeltaAngle(o.z, kv.Value.z) / Dt;
                        if (!fall.ContainsKey(kv.Key)) { fall[kv.Key] = new List<float>(); spin[kv.Key] = new List<float>(); drift[kv.Key] = new List<float>(); }
                        fall[kv.Key].Add(vy); spin[kv.Key].Add(w); drift[kv.Key].Add(vx);
                        if (vy < -0.5f) rising++;
                    }
                    prev = snap;
                    if (i % 3 == 0)
                    {
                        var withP = Render(); var without = RenderWithoutParticles();
                        if (trails == null) { trails = (Color32[])without.Clone(); for (int k = 0; k < trails.Length; k++) trails[k] = new Color32((byte)(trails[k].r / 3), (byte)(trails[k].g / 3), (byte)(trails[k].b / 3), 255); }
                        for (int k = 0; k < withP.Length; k++) if (Diff(withP[k], without[k])) trails[k] = withP[k];
                    }
                });
                SaveFull($"D_{c.id}_v002_t40s.png", Render());
                Save($"D_{c.id}_v002_trails.png", trails, RW, RH);
                grid.Add((Downscale(trails, RW, RH, 2, out int dw, out int dh), dw, dh));
                var leaves = fall.Where(kv => kv.Value.Count >= 30).Select(kv => kv.Key).ToList();
                float Sd(IEnumerable<float> xs) { var a = xs.ToArray(); if (a.Length == 0) return 0f; float m = a.Average(); return Mathf.Sqrt(a.Select(x => (x - m) * (x - m)).Average()); }
                var meanFall = leaves.Select(id => fall[id].Average()).ToList();
                var withinFall = leaves.Select(id => Sd(fall[id])).ToList();
                var meanSpin = leaves.Select(id => spin[id].Average()).ToList();
                int cw = meanSpin.Count(x => x < -1f), ccw = meanSpin.Count(x => x > 1f);
                float mf = meanFall.Count > 0 ? meanFall.Average() : 0f;
                Line($"- {c.id} (wind {c.speed:0} px/s, gust {c.gust:0.00}): alive mean {aliveSum / (float)frames:0.0}; landed {_f.LandedTotal}, left by the sides {_f.LeftScreenTotal}, lifted out the top {_f.LiftedOutTotal}, gust bursts {_f.BurstCount}; " +
                     $"airborne frames: glide {100f * glide / Mathf.Max(1, leafFrames):0.0}% · drop {100f * drop / Mathf.Max(1, leafFrames):0.0}% · moving up {100f * rising / Mathf.Max(1, leafFrames):0.0}%; " +
                     $"{leaves.Count} leaves tracked for at least 1 s: mean fall speed {mf:0} art px/s, spread between leaves sd {Sd(meanFall):0} ({100f * Sd(meanFall) / Mathf.Max(1f, Mathf.Abs(mf)):0}%), speed change within one leaf sd {(withinFall.Count > 0 ? withinFall.Average() : 0f):0} px/s; " +
                     $"mean sideways speed {(leaves.Count > 0 ? leaves.Select(id => drift[id].Average()).Average() : 0f):0} px/s; spin: {cw} clockwise / {ccw} counter-clockwise, |mean spin| {(meanSpin.Count > 0 ? meanSpin.Select(x => Mathf.Abs(x)).Average() : 0f):0}°/s, spread sd {Sd(meanSpin):0}°/s");
                Metrics[$"D_{c.id}_alive_mean"] = aliveSum / (float)frames; Metrics[$"D_{c.id}_landed"] = _f.LandedTotal; Metrics[$"D_{c.id}_glide_pct"] = 100f * glide / Mathf.Max(1, leafFrames);
                Metrics[$"D_{c.id}_rising_pct"] = 100f * rising / Mathf.Max(1, leafFrames); Metrics[$"D_{c.id}_fall_mean"] = mf; Metrics[$"D_{c.id}_fall_sd_between"] = Sd(meanFall);
                Metrics[$"D_{c.id}_fall_sd_within"] = withinFall.Count > 0 ? withinFall.Average() : 0f; Metrics[$"D_{c.id}_spin_cw"] = cw; Metrics[$"D_{c.id}_spin_ccw"] = ccw;
                if (leaves.Count >= 5)
                {
                    Assert.Greater(Sd(meanFall), 3f, c.id + ": every leaf falls at the same speed");
                    Assert.Greater(withinFall.Average(), 5f, c.id + ": leaves fall at a constant speed (no flutter / glide / drop)");
                    Assert.Greater(Sd(meanSpin), 5f, c.id + ": every leaf spins the same way");
                }
            }
            Save("D_trails_none_breeze_gust_headwind_half.png", Stack(grid, false, out int W, out int H), W, H);
            Line("- sakura petals for reference (round 2 settings): fall 45-90 px/s, spin up to ±100°/s, constant fall with sway only; leaves add glide and drop states, wind follow 0.75 and gust lift.");
            Line("- saved D_{none,breeze,gust,headwind}_v002_20s.mp4, *_t40s.png, *_trails.png, D_trails_none_breeze_gust_headwind_half.png (leaf positions every 0.1 s over a darkened frame)");
            _f.SetShapeSprites(_v1); Wind(-65f, 0.35f);
        }
        // ------------------------------------------------------------------ E. depth shares again: several seeds (C used one seed and could not separate C2 from C3)
        [UnityTest, Order(5)]
        public IEnumerator E_Depth_Share_MultiSeed()
        {
            yield return Load();
            Line("\n## E. Depth shares, several seeds (v002, 1.3 leaves/s, breeze; per seed 20 s prewarm + 60 s measured, no rendering). Added because experiment C's single seed drew the same leaves for C2 and C3.");
            var cb = CharacterBox();
            var face = new RectInt(cb.x + cb.width / 4, cb.y + cb.height / 16, cb.width / 2, cb.height / 6);
            Rect ToArt(RectInt r) => new Rect(r.x / (float)RW * ParticleArtLabPaths.ArtW, r.y / (float)RH * ParticleArtLabPaths.ArtH, r.width / (float)RW * ParticleArtLabPaths.ArtW, r.height / (float)RH * ParticleArtLabPaths.ArtH);
            var faceArt = ToArt(face); var bodyArt = ToArt(cb);
            _f.SetShapeSprites(_v2);
            int baseSeed = _f.settings.seed;
            var cases = new (string id, float far, float mid, float near)[] { ("E1_25-70-5", 25, 70, 5), ("E2_20-70-10", 20, 70, 10), ("E3_20-65-15", 20, 65, 15) };
            const int Seeds = 8;
            int videoSeed = -1;
            var nearEmitted = new int[cases.Length, Seeds];
            for (int ci = 0; ci < cases.Length; ci++)
            {
                var c = cases[ci];
                _f.settings.layerShare = new[] { c.far, c.mid, c.near };
                int frames = 0, faceFrames = 0, longest = 0, bodyNear = 0, nearSum = 0, nearMax = 0, aliveSum = 0, nearFrames = 0;
                for (int sd = 0; sd < Seeds; sd++)
                {
                    _f.settings.seed = baseSeed + sd * 101;
                    _f.ResetFieldNoPrewarm(); Prewarm(20f);
                    int run = 0;
                    for (int i = 0; i < 1800; i++)
                    {
                        _f.Step(Dt); frames++;
                        bool onFace = false, nearOnBody = false; int near = 0, alive = 0;
                        foreach (var p in _f.Inspect())
                        {
                            alive++;
                            if (p.layer == LeafField.Near) near++;
                            if (p.layer == LeafField.Far || p.alpha < 0.5f) continue;
                            float h = _f.settings.layerPx[p.layer] * 0.35f * ParticleArtLabPaths.ArtW / RW;
                            var lr = new Rect(p.art.x - h, p.art.y - h, 2f * h, 2f * h);
                            if (lr.Overlaps(faceArt)) onFace = true;
                            if (p.layer == LeafField.Near && lr.Overlaps(bodyArt)) nearOnBody = true;
                        }
                        aliveSum += alive; nearSum += near; nearMax = Mathf.Max(nearMax, near); if (near > 0) nearFrames++;
                        if (onFace) { faceFrames++; run++; longest = Mathf.Max(longest, run); } else run = 0;
                        if (nearOnBody) bodyNear++;
                        if (i % 600 == 0) yield return null;
                    }
                    int ne = 0; for (int k = 0; k < 8; k++) ne += _f.EmittedByCell[LeafField.Near * 8 + k];
                    nearEmitted[ci, sd] = ne;
                }
                Line($"- {c.id}: {Seeds} seeds x 60 s: alive mean {aliveSum / (float)frames:0.0}; near leaves alive mean {nearSum / (float)frames:0.00}, max {nearMax}, at least one near leaf on screen {100f * nearFrames / frames:0.0}% of the time; " +
                     $"face overlapped by a mid / near leaf {100f * faceFrames / frames:0.0}% of frames, longest run {longest / 30f:0.00} s; a near leaf over the character bbox {100f * bodyNear / frames:0.0}% of frames");
                Metrics[$"{c.id}_near_alive_mean"] = nearSum / (float)frames; Metrics[$"{c.id}_near_max"] = nearMax; Metrics[$"{c.id}_near_on_screen_pct"] = 100f * nearFrames / frames;
                Metrics[$"{c.id}_face_pct"] = 100f * faceFrames / frames; Metrics[$"{c.id}_face_longest_s"] = longest / 30f; Metrics[$"{c.id}_near_body_pct"] = 100f * bodyNear / frames;
            }
            for (int sd = 0; sd < Seeds && videoSeed < 0; sd++)
                if (nearEmitted[0, sd] < nearEmitted[1, sd] && nearEmitted[1, sd] < nearEmitted[2, sd]) videoSeed = sd;
            if (videoSeed < 0) { Line("- no seed gave three different near counts: no extra recordings"); }
            else
            {
                var stills = new List<(Color32[], int, int)>();
                foreach (var c in cases)
                {
                    _f.settings.layerShare = new[] { c.far, c.mid, c.near };
                    _f.settings.seed = baseSeed + videoSeed * 101;
                    _f.ResetFieldNoPrewarm(); Prewarm(20f);
                    Color32[] best = null; int bestNear = -1;
                    yield return Run(20f, $"E_{c.id}_v002_breeze_seed{videoSeed}_20s.mp4", i =>
                    {
                        if (i % 10 != 0) return;
                        int near = _f.Inspect().Count(p => p.layer == LeafField.Near && p.alpha > 0.9f);
                        if (near > bestNear) { bestNear = near; best = Render(); }
                    });
                    SaveFull($"E_{c.id}_v002_seed{videoSeed}_most_near_frame.png", best);
                    stills.Add((Downscale(best, RW, RH, 2, out int dw, out int dh), dw, dh));
                }
                Save($"E_shares_25-70-5__20-70-10__20-65-15_seed{videoSeed}_most_near_half.png", Stack(stills, false, out int W, out int H), W, H);
                Line($"- recordings with seed index {videoSeed} (near leaves emitted in 80 s: {nearEmitted[0, videoSeed]} / {nearEmitted[1, videoSeed]} / {nearEmitted[2, videoSeed]}): E_*_v002_breeze_seed{videoSeed}_20s.mp4, E_*_most_near_frame.png (the frame with the most near leaves in each recording), E_shares_*_most_near_half.png");
            }
            _f.settings.seed = baseSeed; _f.settings.layerShare = new LeafLabSettings().layerShare; _f.SetShapeSprites(_v1);
        }
    }
}
