using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    /// ENV-02 leaves: approved v001 against the v002 and v003 night-readability CANDIDATES, in the stand-alone leaf test scene
    /// (E backdrop), plus one diagnostic run of v003 leaves in the same field as the ENV-01 sakura (zone E scene, runtime only).
    /// Sprites are swapped at runtime only; scenes keep v001 and no default changes. Fixed seed, manual 1/30 s steps.
    /// Baseline: 24/32/48 px, depth 20/70/10, 1.3 leaves/s, current gust lift budget and drift cap. Evidence: KAGURA_PAL_EVIDENCE.
    /// </summary>
    public class LeafV003ReviewPlayModeTests : LabTestBase
    {
        LeafField _f;
        SakuraPetalField _sf;
        ToriiPassController _tp;
        Sprite[] _v1, _v2, _v3, _petals;
        readonly List<GameObject> _gos = new List<GameObject>();

        protected override string ReportTitle => "Particle Art Lab · ENV-02 leaves · v001 / v002 / v003 candidate review (E backdrop)";
        protected override string FileStem => "leaf_v003_review";
        protected override void SetParticlesVisible(bool on) { if (_f != null) _f.SetRenderersEnabled(on); if (_sf != null) _sf.SetRenderersEnabled(on); }
        protected override void StepSim(float dt) { if (_sf != null) _sf.Step(dt); if (_f != null) _f.Step(dt); }

        const float ColourStrong = 40f; // RGB distance (0-441) that counts as clearly different from the backdrop
        static readonly string[] VerId = { "v001", "v002", "v003" };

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
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ParticleArtLabPaths.LeafScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _sf = null;
            _f = Object.FindFirstObjectByType<LeafField>();
            _tp = Object.FindFirstObjectByType<ToriiPassController>();
            Assert.IsNotNull(_f); Assert.IsNotNull(_tp);
            _cam = _tp.cam;
            Baseline(_f);
            var panel = Object.FindFirstObjectByType<LeafLabPanel>();
            if (panel != null) panel.showPanel = false;
            InitRender();
            LoadSets();
            _f.SetShapeSprites(_v1);
            _f.ResetFieldNoPrewarm();
        }

        void LoadSets()
        {
            _v1 = LoadSheet(ParticleArtLabPaths.LeafSheetAsset);
            _v2 = LoadSheet(ParticleArtLabPaths.LeafV002SheetAsset);
            _v3 = LoadSheet(ParticleArtLabPaths.LeafV003SheetAsset);
            _petals = LoadSheet(ParticleArtLabPaths.SheetAsset);
            Assert.AreEqual(8, _v1.Length); Assert.AreEqual(8, _v2.Length, "v002 candidate not imported"); Assert.AreEqual(8, _v3.Length, "v003 candidate not imported (ZoneLabBuilder.RunZoneDBatch)");
            Assert.AreEqual(8, _petals.Length);
        }

        /// <summary>Confirmed lab baseline (user decisions 2026-12-17); wind = breeze.</summary>
        static void Baseline(LeafField f)
        {
            f.autoStep = false; f.prewarmSeconds = 0f;
            var d = new LeafLabSettings();
            f.settings.layerPx = (float[])d.layerPx.Clone(); f.settings.layerShare = (float[])d.layerShare.Clone(); f.settings.rate = LeafLabSettings.DefaultRate;
            f.settings.wind = new WindSettings(); f.settings.wind.speed = -65f; f.settings.wind.gust = 0.35f;
            f.settings.shape = -1; f.settings.enableGinkgo = true; f.settings.enableThreeLobed = true; f.settings.behindCharacter = false;
            f.frozenLayerLook = false;
            f.ApplySorting();
        }

        [TearDown]
        public void Cleanup() { foreach (var g in _gos) if (g != null) Object.Destroy(g); _gos.Clear(); }

        void Wind(float speed, float gust) { var w = _f.Wind; w.speed = speed; w.gust = gust; }

        static float Dist(Color32 a, Color32 b)
        {
            float dr = a.r - b.r, dg = a.g - b.g, db = a.b - b.b;
            return Mathf.Sqrt(dr * dr + dg * dg + db * db);
        }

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

        /// <summary>Visible fragments of one leaf: 8-connected groups of px that differ from the backdrop inside its window;
        /// groups of 1-2 px count as stray px. One fragment = the leaf reads as one piece.</summary>
        (int fragments, int stray, int changed, int strong) Fragments(Color32[] withP, Color32[] without, Vector2 art, float cellPx)
        {
            var c = ArtToScreen(art.x, art.y);
            int half = Mathf.CeilToInt(cellPx * 0.5f) + 2, n = 2 * half;
            int x0 = (int)c.x - half, y0 = (int)c.y - half;
            var on = new bool[n * n]; int changed = 0, strong = 0;
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                int sx = x0 + x, sy = y0 + y;
                if (sx < 0 || sy < 0 || sx >= RW || sy >= RH) continue;
                int i = Idx(sx, sy);
                if (!Diff(withP[i], without[i])) continue;
                on[y * n + x] = true; changed++;
                if (Dist(withP[i], without[i]) > ColourStrong) strong++;
            }
            int frags = 0, stray = 0;
            var seen = new bool[n * n]; var stack = new Stack<int>();
            for (int s = 0; s < on.Length; s++)
            {
                if (!on[s] || seen[s]) continue;
                int size = 0; stack.Push(s); seen[s] = true;
                while (stack.Count > 0)
                {
                    int q = stack.Pop(); size++;
                    int qx = q % n, qy = q / n;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = qx + dx, ny = qy + dy;
                        if (nx < 0 || ny < 0 || nx >= n || ny >= n) continue;
                        int ni = ny * n + nx;
                        if (on[ni] && !seen[ni]) { seen[ni] = true; stack.Push(ni); }
                    }
                }
                if (size <= 2) stray++; else frags++;
            }
            return (frags, stray, changed, strong);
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
            return new RectInt(ax, ay, Mathf.Max(2, w & ~1), Mathf.Max(2, h & ~1)); // even sizes (video encoder)
        }

        /// <summary>A static sprite (sorting 300, Sprite-Lit-Default) at an art position: lets several versions share one frame.</summary>
        GameObject Put(Sprite sp, float ax, float ay, float px, float rot = 0f, float mul = 1f)
        {
            var go = new GameObject("TEST_static_" + sp.name); _gos.Add(go);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp; sr.sharedMaterial = _f != null ? _f.material : _sf.material; sr.sortingOrder = 300; sr.color = new Color(mul, mul, mul, 1f);
            float world = ParticleArtLabPaths.WorldSizeForScreenPx(px, _cam.orthographicSize);
            go.transform.position = ParticleArtLabPaths.ArtToWorld(ax, ay);
            go.transform.rotation = Quaternion.Euler(0f, 0f, rot);
            go.transform.localScale = Vector3.one * (world / (sp.rect.width / sp.pixelsPerUnit));
            return go;
        }

        void ClearPut() { foreach (var g in _gos) if (g != null) Object.Destroy(g); _gos.Clear(); }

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

        static Color Mean(Sprite sp, float mul)
        {
            var px = sp.texture.GetPixels32(); var r = sp.rect; double rr = 0, gg = 0, bb = 0; int n = 0;
            for (int y = 0; y < (int)r.height; y++) for (int x = 0; x < (int)r.width; x++)
            {
                var c = px[((int)r.y + y) * sp.texture.width + (int)r.x + x];
                if (c.a == 0) continue; rr += c.r; gg += c.g; bb += c.b; n++;
            }
            return new Color((float)(rr / n / 255) * mul, (float)(gg / n / 255) * mul, (float)(bb / n / 255) * mul);
        }
        static string Desc(Color c) { Color.RGBToHSV(c, out float h, out float s, out float v); return $"RGB {c.r * 255:0},{c.g * 255:0},{c.b * 255:0} · hue {h * 360:0}° sat {s:0.00} val {v:0.00}"; }

        // ------------------------------------------------------------------ A. v001 / v002 / v003 in one field
        [UnityTest, Order(1)]
        public IEnumerator A_Three_Version_Compare()
        {
            yield return Load();
            Line("## A. v001 approved / v002 candidate / v003 candidate in the same field");
            Line($"Same seed, camera, emit clusters, shapes, sizes 24/32/48 px, depth {string.Join("/", _f.settings.layerShare)}, 1.3 leaves/s, breeze -65 px/s gust 0.35, lifetime and rotation / flip. 20 s prewarm, 20 s recorded, still at t = 40 s. Only the sprite sheet differs.");
            var sets = new[] { _v1, _v2, _v3 };
            var stills = new List<Color32[]>();
            var snaps = new List<Dictionary<uint, Vector4>>();
            for (int v = 0; v < 3; v++)
            {
                _f.SetShapeSprites(sets[v]);
                _f.ResetFieldNoPrewarm(); Prewarm(20f);
                int samples = 0, readable = 0, total = 0, frames = 0, aliveSum = 0;
                yield return Run(20f, $"A_{VerId[v]}_breeze_20s.mp4", i =>
                {
                    frames++; aliveSum += _f.AliveCount;
                    if (i % 15 != 0) return;
                    var w = Render(); var wo = RenderWithoutParticles();
                    var r = Readable(w, wo); readable += r.readable; total += r.total; samples++;
                });
                var still = Render(); var without = RenderWithoutParticles();
                stills.Add(still); snaps.Add(Snapshot());
                SaveFull($"A_{VerId[v]}_t40s.png", still);
                var now = Readable(still, without);
                Line($"- {VerId[v]}: alive mean {aliveSum / (float)frames:0.0}; clearly readable leaves {readable}/{total} leaf-samples ({100f * readable / Mathf.Max(1, total):0.0}%) over {samples} sampled frames; at t = 40 s {now.readable}/{now.total}");
                Metrics[$"A_{VerId[v]}_readable_pct"] = 100f * readable / Mathf.Max(1, total); Metrics[$"A_{VerId[v]}_alive_mean"] = aliveSum / (float)frames;
            }
            for (int k = 1; k < snaps.Count; k++)
            {
                Assert.AreEqual(snaps[0].Count, snaps[k].Count, "particle count differs between sets");
                foreach (var kv in snaps[0])
                {
                    Assert.IsTrue(snaps[k].TryGetValue(kv.Key, out var o), "particle id missing in " + VerId[k]);
                    Assert.AreEqual(0f, (kv.Value - o).magnitude, 1e-4f, "position / rotation / shape differs in " + VerId[k]);
                }
            }
            Line($"- identity check at t = 40 s: {snaps[0].Count} particles with the same id, position, rotation, layer and shape in all three sets");
            Metrics["A_particles_t40"] = snaps[0].Count;
            var half = stills.Select(st => { var dpx = Downscale(st, RW, RH, 2, out int dw, out int dh); return (dpx, dw, dh); }).ToList();
            Save("A_side_by_side_v001__v002__v003_half.png", Stack(half, false, out int W, out int H), W, H);
            var regions = new (string id, RectInt r)[] { ("left_forest", ArtRect(0, 150, 420, 560)), ("sky_right", ArtRect(950, 0, 1400, 330)), ("ground_centre", ArtRect(560, 560, 1140, 800)) };
            foreach (var rg in regions)
            {
                var parts = stills.Select(st => { var c = Crop(st, rg.r, 2, out int cw, out int ch); return (c, cw, ch); }).ToList();
                Save($"A_crop_{rg.id}_v001__v002__v003_x2.png", Stack(parts, false, out int w2, out int h2), w2, h2);
            }
            Line("- saved A_{v001,v002,v003}_breeze_20s.mp4, A_*_t40s.png, A_side_by_side_v001__v002__v003_half.png, A_crop_{left_forest,sky_right,ground_centre}_*_x2.png (left to right: v001, v002, v003)");
            _f.SetShapeSprites(_v1);
        }

        // ------------------------------------------------------------------ B. five E backdrops, 8 shapes x 3 sizes x 3 rotations
        [UnityTest, Order(2)]
        public IEnumerator B_Backdrop_Readability_E()
        {
            yield return Load();
            Line("\n## B. Readability on five E-zone backdrops (static leaves, cell 24 / 32 / 48 px, rotations 0° / 45° / 90°, no layer tint). Zone D forest: see zoneD report.");
            Line($"Number per shape and size = share of the leaf's visible px whose RGB distance from the backdrop is over {ColourStrong:0} (\"strong\"), mean of the three rotations.");
            var bgs = new (string id, string label, Vector2[] pos)[]
            {
                ("night_sky", "deep blue night sky", Grid(1060f, 70f, 44f)),
                ("cedar_bark", "left cedar bark", Grid(165f, 370f, 36f)),
                ("dark_foliage", "dark green foliage", Grid(255f, 110f, 44f)),
                ("neon_city", "far neon city", Grid(1210f, 500f, 44f)),
                ("wet_stone", "wet stone platform", Row(1090f, 748f, 46f)),
            };
            float[] rots = { 0f, 45f, 90f };
            var sets = new[] { _v1, _v2, _v3 };
            var weak = new List<string>();
            var md = new StringBuilder("| backdrop | size | version | 01 | 02 | 03 | 04 | 05 | 06 | 07 | 08 |\n|---|---|---|---|---|---|---|---|---|---|---|\n");
            foreach (var bg in bgs)
            {
                var rect = ArtRect(bg.pos.Min(p => p.x) - 30f, bg.pos.Min(p => p.y) - 30f, bg.pos.Max(p => p.x) + 30f, bg.pos.Max(p => p.y) + 30f);
                _f.ResetFieldNoPrewarm(); yield return null;
                var without = RenderWithoutParticles();
                var rows = new List<(Color32[], int, int)>();
                var stat = new float[3, 8, 3]; // version, shape, size -> strong share
                for (int v = 0; v < 3; v++)
                {
                    _f.SetShapeSprites(sets[v]);
                    var cols = new List<(Color32[], int, int)>();
                    for (int k = 0; k < 8; k++)
                    {
                        _f.ResetFieldNoPrewarm();
                        for (int s = 0; s < 3; s++) for (int r = 0; r < 3; r++) _f.PlaceStatic(k, bg.pos[s * 3 + r].x, bg.pos[s * 3 + r].y, rots[r], s);
                        yield return null;
                        var withP = Render();
                        for (int s = 0; s < 3; s++)
                        {
                            float fsum = 0f;
                            for (int r = 0; r < 3; r++) { var pr = Probe(withP, without, bg.pos[s * 3 + r], _f.settings.layerPx[s]); fsum += pr.changed > 0 ? pr.strong / (float)pr.changed : 0f; }
                            stat[v, k, s] = fsum / 3f;
                        }
                        cols.Add((Crop(withP, rect, 1, out int cw, out int ch), cw, ch));
                    }
                    rows.Add((Stack(cols, false, out int rw, out int rh, 4), rw, rh));
                }
                var img = Stack(rows, true, out int W, out int H, 12);
                var big = new Color32[W * 3 * H * 3];
                for (int y = 0; y < H * 3; y++) for (int x = 0; x < W * 3; x++) big[y * W * 3 + x] = img[(y / 3) * W + x / 3];
                Save($"B_{bg.id}_8shapes_rows_v001_v002_v003_x3.png", big, W * 3, H * 3);
                for (int s = 0; s < 3; s++)
                    for (int v = 0; v < 3; v++)
                    {
                        md.Append($"| {bg.id} | {_f.settings.layerPx[s]:0} | {VerId[v]} |");
                        for (int k = 0; k < 8; k++)
                        {
                            md.Append($" {100f * stat[v, k, s]:0} |");
                            Metrics[$"B_{bg.id}_{_f.settings.layerPx[s]:0}_{VerId[v]}_{k + 1:00}_strong"] = stat[v, k, s];
                        }
                        md.AppendLine();
                    }
                for (int k = 0; k < 8; k++)
                    for (int s = 0; s < 2; s++)
                        if (stat[2, k, s] < 0.5f) weak.Add($"{k + 1:00} on {bg.id} @{_f.settings.layerPx[s]:0} px ({100f * stat[2, k, s]:0}% strong; v001 {100f * stat[0, k, s]:0}%, v002 {100f * stat[1, k, s]:0}%)");
            }
            Line(md.ToString());
            Line(weak.Count == 0 ? "- v003: every shape has at least half of its visible px clearly different from every E backdrop at 24 and 32 px"
                                 : "- v003 WEAK (under half of the visible px clearly different): " + string.Join("; ", weak));
            Metrics["B_v003_weak_count"] = weak.Count;
            Line("- saved B_{night_sky,cedar_bark,dark_foliage,neon_city,wet_stone}_8shapes_rows_v001_v002_v003_x3.png (columns 01-08; rows v001 / v002 / v003; in each cell rows = 24 / 32 / 48 px, columns = 0° / 45° / 90°; wet_stone is one line: 24 px x3, 32 px x3, 48 px x3)");
            _f.SetShapeSprites(_v1);
        }

        // ------------------------------------------------------------------ R. 03 / 06 continuous rotation with sub-pixel offsets
        [UnityTest, Order(3)]
        public IEnumerator R_Rotation_SubPixel_03_06()
        {
            yield return Load();
            _f.SetRenderersEnabled(false);
            Line("\n## R. 03 / 06 under continuous rotation (3° steps over 360°) with sub-pixel offsets (0, 1/3, 2/3 screen px in x and y, cycling)");
            Line("Per leaf and angle: visible px, strong px, visible fragments (8-connected groups over 2 px) and stray groups (1-2 px). Flicker = mean frame-to-frame change of visible px / mean visible px.");
            var slots = new (int ver, int shape)[] { (0, 2), (1, 2), (2, 2), (0, 5), (1, 5), (2, 5), (2, 0), (2, 4), (2, 6) };
            var sets = new[] { _v1, _v2, _v3 };
            var bgs = new (string id, Vector2[] pos)[] { ("wet_stone", Row(1090f, 748f, 46f)), ("neon_city", Grid(1210f, 500f, 44f)), ("dark_foliage", Grid(255f, 110f, 44f)), ("cedar_bark", Grid(165f, 370f, 36f)) };
            float subArt = ParticleArtLabPaths.ArtW / (float)RW / 3f;
            var md = new StringBuilder("| backdrop | size | leaf | visible px mean / min | strong px mean / min | angles in >1 fragment | stray groups / angle | flicker |\n|---|---|---|---|---|---|---|---|\n");
            yield return null;
            foreach (var bg in bgs)
            {
                var without = RenderWithoutParticles();
                var rect = ArtRect(bg.pos.Min(p => p.x) - 30f, bg.pos.Min(p => p.y) - 30f, bg.pos.Max(p => p.x) + 30f, bg.pos.Max(p => p.y) + 30f);
#if UNITY_EDITOR
                Clip clip = null;
#endif
                foreach (float px in new[] { 24f, 32f })
                {
                    var vis = new List<float>[9]; var str = new List<float>[9]; var multi = new int[9]; var strays = new int[9];
                    for (int s = 0; s < 9; s++) { vis[s] = new List<float>(); str[s] = new List<float>(); }
                    for (int a = 0; a < 120; a++)
                    {
                        ClearPut();
                        float ox = (a % 3) * subArt, oy = ((a / 3) % 3) * subArt, ang = a * 3f;
                        for (int s = 0; s < 9; s++) Put(sets[slots[s].ver][slots[s].shape], bg.pos[s].x + ox, bg.pos[s].y + oy, px, ang);
                        yield return null;
                        var img = Render();
                        for (int s = 0; s < 9; s++)
                        {
                            var fr = Fragments(img, without, bg.pos[s] + new Vector2(ox, oy), px);
                            vis[s].Add(fr.changed); str[s].Add(fr.strong); if (fr.fragments > 1) multi[s]++; strays[s] += fr.stray;
                        }
#if UNITY_EDITOR
                        var crop = Crop(img, rect, 4, out int cw, out int ch);
                        if (clip == null) clip = new Clip(Path.Combine(EvidenceDir, $"R_{bg.id}_rotation_03_06_24then32px_x4.mp4"), cw, ch);
                        clip.Add(crop);
#endif
                        if (a == 0 || a == 30) { var c0 = Crop(img, rect, 4, out int w0, out int h0); Save($"R_{bg.id}_{px:0}px_angle{ang:0}_x4.png", c0, w0, h0); }
                    }
                    for (int s = 0; s < 9; s++)
                    {
                        float vm = vis[s].Average(), flick = 0f;
                        for (int i = 1; i < vis[s].Count; i++) flick += Mathf.Abs(vis[s][i] - vis[s][i - 1]);
                        flick /= (vis[s].Count - 1) * Mathf.Max(1f, vm);
                        string leaf = $"{VerId[slots[s].ver]} {slots[s].shape + 1:00}";
                        md.AppendLine($"| {bg.id} | {px:0} | {leaf} | {vm:0} / {vis[s].Min():0} | {str[s].Average():0} / {str[s].Min():0} | {100f * multi[s] / 120f:0}% | {strays[s] / 120f:0.00} | {100f * flick:0}% |");
                        string key = $"R_{bg.id}_{px:0}_{VerId[slots[s].ver]}_{slots[s].shape + 1:00}";
                        Metrics[key + "_multi_pct"] = 100f * multi[s] / 120f; Metrics[key + "_stray_per_angle"] = strays[s] / 120f; Metrics[key + "_flicker_pct"] = 100f * flick;
                        Metrics[key + "_strong_min"] = str[s].Min(); Metrics[key + "_visible_min"] = vis[s].Min();
                    }
                }
#if UNITY_EDITOR
                clip?.Dispose();
#endif
                ClearPut();
            }
            Line(md.ToString());
            Line("- leaf slots left to right / top to bottom: v001 03, v002 03, v003 03, v001 06, v002 06, v003 06, v003 01 (control), v003 05, v003 07");
            Line("- saved R_{wet_stone,neon_city,dark_foliage,cedar_bark}_rotation_03_06_24then32px_x4.mp4 (8 s: 4 s at 24 px, 4 s at 32 px, 90°/s, nearest x4) and R_*_{24,32}px_angle{0,90}_x4.png");
            _f.SetRenderersEnabled(true);
        }

        // ------------------------------------------------------------------ P. 05 / 07 against the sakura petals
        [UnityTest, Order(4)]
        public IEnumerator P_Petals_vs_05_07_Static()
        {
            yield return Load();
            Line("\n## P. 05 / 07 against the ENV-01 sakura petals");
            Color petal = Color.black; for (int k = 0; k < 8; k++) petal += Mean(_petals[k], 0.88f) / 8f;
            Color.RGBToHSV(petal, out float ph, out _, out float pv);
            Line($"- sakura petals (8 shapes averaged, night tint 0.88): {Desc(petal)}");
            var sets = new[] { _v1, _v2, _v3 };
            foreach (int k in new[] { 4, 6 })
            {
                var sb = new StringBuilder($"- leaf {k + 1:00}: ");
                for (int v = 0; v < 3; v++)
                {
                    var c = Mean(sets[v][k], 1f);
                    Color.RGBToHSV(c, out float h, out _, out float val);
                    float dh = Mathf.Abs(Mathf.DeltaAngle(h * 360f, ph * 360f));
                    sb.Append($"{VerId[v]} {Desc(c)} → hue apart from petals {dh:0}°, value {val - pv:+0.00;-0.00}, RGB distance {Dist((Color32)c, (Color32)petal):0}; ");
                    Metrics[$"P_{VerId[v]}_{k + 1:00}_hue_from_petal"] = dh; Metrics[$"P_{VerId[v]}_{k + 1:00}_rgb_from_petal"] = Dist((Color32)c, (Color32)petal);
                }
                Line(sb.ToString());
            }
            _f.SetRenderersEnabled(false);
            var spots = new (string id, float x0, float y0)[] { ("night_sky", 1010f, 24f), ("neon_city", 1090f, 440f), ("cedar_bark", 40f, 300f), ("wet_stone", 1000f, 700f) };
            var cmp = new List<(Color32[], int, int)>();
            foreach (var spot in spots)
            {
                ClearPut();
                for (int k = 0; k < 8; k++) { Put(_petals[k], spot.x0 + 40f * k, spot.y0, 16f, 0f, 0.88f); Put(_petals[k], spot.x0 + 40f * k, spot.y0 + 30f, 24f, 0f, 0.88f); }
                var leaves = new[] { _v3[4], _v3[6], _v2[4], _v2[6], _v1[4], _v1[6], _v3[1], _v3[3] };
                for (int k = 0; k < leaves.Length; k++) { Put(leaves[k], spot.x0 + 40f * k, spot.y0 + 64f, 24f); Put(leaves[k], spot.x0 + 40f * k, spot.y0 + 100f, 32f); }
                yield return null;
                var img = Render();
                cmp.Add((Crop(img, ArtRect(spot.x0 - 24f, spot.y0 - 16f, spot.x0 + 40f * 7 + 24f, spot.y0 + 124f), 3, out int cw, out int ch), cw, ch));
            }
            ClearPut();
            Save("P_petals_vs_leaves_05_07_sky_city_bark_stone_x3.png", Stack(cmp, true, out int PW, out int PH), PW, PH);
            Line("- saved P_petals_vs_leaves_05_07_sky_city_bark_stone_x3.png (per backdrop rows: petals 16 px, petals 24 px, leaves 24 px, leaves 32 px; leaf columns: v003 05, v003 07, v002 05, v002 07, v001 05, v001 07, v003 02, v003 04)");
            _f.SetRenderersEnabled(true);
        }

        // ------------------------------------------------------------------ S. same field as the sakura (DIAGNOSTIC, zone E scene, runtime only)
        [UnityTest, Order(5)]
        public IEnumerator S_SameField_Sakura_And_V003_Diagnostic()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ParticleArtLabPaths.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _f = null;
            _sf = Object.FindFirstObjectByType<SakuraPetalField>();
            _tp = Object.FindFirstObjectByType<ToriiPassController>();
            Assert.IsNotNull(_sf); Assert.IsNotNull(_tp);
            Assert.IsNull(Object.FindFirstObjectByType<LeafField>(), "zone E scene must not contain a saved leaf emitter");
            _cam = _tp.cam;
            _sf.autoStep = false; _sf.prewarmSeconds = 0f;
            foreach (var p in Object.FindObjectsByType<ParticleArtLabPanel>(FindObjectsSortMode.None)) p.showPanel = false;
            _tp.showPanel = false;
            InitRender();
            LoadSets();
            Line("\n## S. DIAGNOSTIC: v003 leaves in the same field as the ENV-01 sakura (zone E scene; leaf field added at runtime only, nothing saved; formal emit rules unchanged)");
            var go = new GameObject("TEST_runtime_leaves_DIAGNOSTIC");
            _f = go.AddComponent<LeafField>();
            _f.cam = _cam; _f.shapes = (Sprite[])_v3.Clone(); _f.material = _sf.material;
            _f.emitPoints = new[] { new Vector2(212, 145), new Vector2(408, 195), new Vector2(442, 280), new Vector2(900, 40), new Vector2(1200, 60), new Vector2(1500, 40) };
            _f.testClusters = true;
            _f.windSource = _sf; // one wind for petals and leaves
            _f.EnsureSystems();
            Baseline(_f);
            _f.windSource = _sf;
            var w = _sf.settings.wind; w.speed = -65f; w.gust = 0.35f;
            yield return null; // let the runtime field run its Start() (ResetField) before the measured run
            _sf.ResetField(); _f.ResetFieldNoPrewarm();
            Prewarm(20f);
            int frames = 0, near40 = 0, leafSamples = 0, petalSum = 0, leafSum = 0;
            Color32[] best = null; int bestCount = -1;
            yield return Run(20f, "S_E_sakura_plus_v003_leaves_DIAGNOSTIC_20s.mp4", i =>
            {
                frames++;
                var petals = _sf.Inspect(); var leaves = _f.Inspect();
                petalSum += petals.Count; leafSum += leaves.Count;
                int warm = 0;
                foreach (var l in leaves)
                {
                    if (l.shape != 4 && l.shape != 6) continue;
                    warm++; leafSamples++;
                    if (petals.Any(p => (p.art - l.art).sqrMagnitude < 40f * 40f)) near40++;
                }
                if (i % 10 == 0 && warm > bestCount) { bestCount = warm; best = Render(); }
            });
            SaveFull("S_E_sakura_plus_v003_leaves_DIAGNOSTIC_most_05_07.png", best);
            Save("S_E_sakura_plus_v003_leaves_DIAGNOSTIC_crop_tree_x2.png", Crop(best, ArtRect(1000, 0, 1632, 560), 2, out int cw, out int ch), cw, ch);
            Line($"- 20 s after 20 s prewarm, one shared breeze: petals alive mean {petalSum / (float)frames:0.0}, leaves alive mean {leafSum / (float)frames:0.0}; 05 / 07 leaf-samples {leafSamples}, of which within 40 art px of a petal {near40} ({100f * near40 / Mathf.Max(1, leafSamples):0.0}%)");
            Line("- saved S_E_sakura_plus_v003_leaves_DIAGNOSTIC_20s.mp4, *_most_05_07.png (frame with the most 05 / 07 leaves), *_crop_tree_x2.png. Diagnostic only: the leaf clusters are the leaf test scene's test points, not a zone E rule.");
            Metrics["S_petals_alive_mean"] = petalSum / (float)frames; Metrics["S_leaves_alive_mean"] = leafSum / (float)frames; Metrics["S_05_07_near_petal_pct"] = 100f * near40 / Mathf.Max(1, leafSamples);
            Object.Destroy(go); _f = null;
        }
    }
}
