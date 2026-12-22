using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// T06 rain, zone D, APPROVED look: R03 rates + R04 impact splashes (user approval 2026-12-17, Evidence/Codex/T06/
    /// zone_D_rain_r03_rates and zone_D_rain_r04). This class is RainField (R01) with Codex's R04 build.py applied verbatim
    /// (Evidence/Codex/T06/zone_D_rain_r04/build.py + impacts.cs.txt, applied to the deployed RainField.cs whose SHA-256
    /// 705c2fb5... matches the R04 capture's sources.txt), renamed, plus:
    ///   ApplyRate(0/1/2) = Light 40% with R02-A streaks / Medium 55% with R03-A / Heavy 70% with R03-B, all with the R03-B
    ///   four-stage splash (max 14x8, 0.26 s, probability 0.5), walkway alpha x1.15 and splash colour linear x1.2 (R02-A);
    ///   ApplyRate(-1) = no rain (drops already falling finish, no new ones); impacts = draw the R04 roof-tile / lantern-cap /
    ///   step / plinth splashes (simulation and counts run either way).
    /// RainField (R01) itself is unchanged, so ParticleArtLab_D_Rain_R01.unity stays the fallback.
    /// R05 (r05Water: eave / canopy drips, basin ripples, Codex runoff.cs verbatim) and R07 (r07: R06-C streaks + walkway splashes
    /// paired with the drawn streaks, Codex zone_D_rain_r07 capture.ps1 logic as formal settings) are the APPROVED R07 rain
    /// (user 2026-12-18), switched on only in ParticleArtLab_D_Rain_R07.unity. Both flags default off, so the R04 scene
    /// (and the historical R05 scene, r07 off) draw exactly as before. R07 changes drawing only: no extra random draws. Zone D only: the roof, lantern and step geometry is zone D's.
    /// </summary>
    [DefaultExecutionOrder(62)]
    public sealed class RainFieldR04 : MonoBehaviour
    {
        public const int Far = RainLabSettings.Far, MidBack = RainLabSettings.MidBack, Walk = RainLabSettings.Walk, Near = RainLabSettings.Near;
        /// <summary>Particle system groups.</summary>
        public const int GFar = 0, GMidBack = 1, GWalkBehind = 2, GWalkFront = 3, GNear = 4, GSplashBehind = 5, GSplashFront = 16, GroupCount = 27;
        public const int SplashFrames = 11;
        [Tooltip("0 = R02-A streak lengths (light), 1 = R03-A (medium), 2 = R03-B (heavy). Set by ApplyRate.")] public int streakProfile = 1;
        const int variant = 2; // R03-B splash
        /// <summary>Approved R03 rates: rain intensity per level (Light / Medium / Heavy).</summary>
        public static readonly float[] RateIntensity = { 0.40f, 0.55f, 0.70f };
        public static readonly string[] RateNames = { "Light 40%", "Medium 55%", "Heavy 70%" };
        [Tooltip("-1 none, 0 light, 1 medium, 2 heavy (approved R03). Use ApplyRate to change it at runtime.")] public int rate = 1;
        [Tooltip("Draw the approved R04 impact splashes (roof tiles, lantern caps, steps, plinths).")] public bool impacts = true;
        [Tooltip("R05 eave drips, canopy drips and basin ripples (Codex zone_D_rain_r05). Part of the APPROVED R07 rain (user approval 2026-12-18): on in ParticleArtLab_D_Rain_R07.unity; on in the historical R05 scene; off in R04.")] public bool r05Water = false;
        [Tooltip("APPROVED R07 rain (user approval 2026-12-18, Codex zone_D_rain_r07): R06-C streak thinning / lengths / near width per rate + R07 walkway splashes paired with the drawn streaks, scaled per rate. Needs r05Water. Off in every scene except ParticleArtLab_D_Rain_R07.unity.")] public bool r07 = false;
        [Tooltip("R05 candidate drawing on / off (key Q). Only the drawing: the drips keep simulating.")] public bool r05Visible = true;
        /// <summary>R07 per rate (Light / Medium / Heavy): share of drops whose streak is drawn (stable per drop id).</summary>
        public static readonly float[] R07StreakKeep = { 0.55f, 0.75f, 0.90f };
        /// <summary>R07 near streaks are 2 px wide when the drop's surfaceU is below this.</summary>
        public static readonly float[] R07NearWide = { 0f, 0.05f, 0.12f };
        /// <summary>R07 near / walkway streak lengths (art px) per rate.</summary>
        public static readonly int[] R07NearMin = { 12, 18, 25 }, R07NearMax = { 17, 24, 32 }, R07WalkMin = { 8, 12, 16 }, R07WalkMax = { 11, 15, 20 };
        /// <summary>R07 walkway splash size and alpha multipliers per rate (after the depth scale): max 10x6 / 12x7 / 14x8 px.</summary>
        public static readonly float[] R07SplashSize = { 0.72f, 0.86f, 1f }, R07SplashAlpha = { 0.84f, 0.93f, 1f };
        /// <summary>Stable per-drop draw in [0,1) used by R07 for both the streak and its walkway splash (same id, same answer).</summary>
        public static float R07Unit(uint x)
        {
            unchecked { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; }
            return (x >> 8) * (1f / 16777216f);
        }
        /// <summary>True when R07 draws the streak of drop id at a rate (0..2); its walkway splash is drawn exactly then.</summary>
        public static bool R07Kept(uint id, int profile) => R07Unit(id) < R07StreakKeep[Mathf.Clamp(profile, 0, 2)];
        /// <summary>Walkway splash events that passed the R07 pairing filter (counted whether or not r07 draws; reset with the field).
        /// SplashTotal stays the original R03 walkway splash count.</summary>
        public int R07PairedTotal { get; private set; }
        /// <summary>Streaks looked at / drawn by the last WriteParticles (diagnostics; one draw per frame).</summary>
        public int LastStreaksConsidered { get; private set; }
        public int LastStreaksDrawn { get; private set; }
        /// <summary>Walkway splash particles written by the last WriteParticles.</summary>
        public int LastSplashesDrawn { get; private set; }
        /// <summary>Diagnostics: one live walkway splash.</summary>
        public struct SplashInfo { public uint id; public float x, y, age, scale; public bool front, paired; }
        public void CopySplashes(List<SplashInfo> into) { into.Clear(); foreach (var s in _splashes) into.Add(new SplashInfo { id = s.id, x = s.x, y = s.y, age = s.age, scale = s.scale, front = s.front, paired = s.paired }); }
        /// <summary>R05 drops / ripples alive (eave, canopy, basin beads, falling or splashing).</summary>
        public int AliveBeads => beads.Count;
        /// <summary>The basin rows (y 581..589) the R05 ripples may draw on: three [from, to] runs per row, read from the approved mask_basin.</summary>
        public static int[,] BasinWetBounds => wetBounds;
        public int AliveHits => hits.Count;
        /// <summary>Test / diagnostics: art-space position (x, y) and age t (negative = drop still falling onto it) of every live impact.</summary>
        public void CopyHits(List<Vector3> into) { into.Clear(); foreach (var a in hits) into.Add(new Vector3(a.x, a.y, a.t)); }

        /// <summary>Splash colour of R02-A: the R01 default splash colour times 1.2 in linear light (alpha kept).</summary>
        public static Color SplashColorR02A()
        {
            var b = new RainLabSettings().splashColor;
            var c = (b.linear * 1.2f).gamma; c.a = b.a;
            return c;
        }

        /// <summary>-1 = no rain; 0 / 1 / 2 = approved Light / Medium / Heavy (intensity, streak profile, splash colour).</summary>
        public void ApplyRate(int k)
        {
            rate = Mathf.Clamp(k, -1, 2);
            settings.splashColor = SplashColorR02A();
            if (rate < 0) { settings.intensity = 0f; return; }
            settings.intensity = RateIntensity[rate];
            streakProfile = rate;
        }
        /// <summary>Drops start this far outside each side so slanted rain covers the frame; rates are per 1632 px of width.</summary>
        public const float SpawnPad = 300f;
        public static float WidthFactor => (ParticleArtLabPaths.ArtW + 2f * SpawnPad) / ParticleArtLabPaths.ArtW;

        public Camera cam;
        public Material material;
        [Header("R04 effective splash: R03-B 4 stages, max 14x8 px, life 0.26 s (SplashLifeR04), probability 0.5, walkway alpha x1.15. settings.splashLife (0.16) below is the R01 value and is NOT used by this component.")]
        public RainLabSettings settings = new RainLabSettings();
        /// <summary>Approved R03-B splash life used by this component (settings.splashLife is the R01 value, unused here).</summary>
        public const float SplashLifeR04 = 0.26f;
        /// <summary>Approved walkway drop alpha multiplier (R04 build).</summary>
        public const float WalkAlphaMul = 1.15f;
        /// <summary>First SplashArt frame of the R03-B stages (4 frames).</summary>
        public const int R03BFirstFrame = 7;
        /// <summary>Splash art frame drawn for a variant (0 R01, 1 R02, 2 R03-B used by R04) and stage; R03-B = R03BFirstFrame + stage.</summary>
        public static int SplashFrame(int variant, int stage) => (variant == 0 ? 0 : variant == 1 ? 3 : R03BFirstFrame) + stage;
        /// <summary>Pixel size (w, h) of a splash art frame (tests: R03-B max 14x8).</summary>
        public static Vector2Int SplashArtSize(int f) => new Vector2Int(SplashArt[f][0].Length, SplashArt[f].Length);
        [Tooltip("Shared wind (the zone's leaf field). Empty = still air.")] public LeafField windSource;
        public ZoneDiagnostics diagnostics;
        public ParticleSystem[] systems = new ParticleSystem[GroupCount];
        public int[] sorting = { 3, 4, 6, 14, 24, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 14, 14, 14, 14, 14, 14, 14, 14, 14, 14, 14 };
        public float prewarmSeconds = 20f;
        public float footY = ParticleArtLabPaths.GroundY;
        public bool autoStep = true, paused;

        struct Drop
        {
            public float x, y, speed, len, surfaceU, surfaceQ, uLen, alpha, endY, warm;
            public int layer;
            public bool front, splash, wide;
            public uint id;
            public bool drip; public float vx; // character interaction drips (never part of the approved streams)
        }
        struct Splash { public float x, y, age, scale, dim; public bool front, paired; public uint id; }

        // ------------------------------------------------------------------ character interaction (KAGURA showcase R74, 2026-12-22)
        /// <summary>Optional collider for walk-depth drops (the character's own depth). Null = the approved rain, unchanged.
        /// Returns 0 = no contact, 1 = umbrella, 2 = body, 3 = sheltered (already under the character: removed, no splash).
        /// (x0, y0) -> (x1, y1) is the drop head's path this step, art px.</summary>
        public interface ICharacterRainCollider { int Collide(uint id, float x0, float y0, float x1, float y1, out float hx, out float hy); }
        public ICharacterRainCollider characterCollider;
        [Tooltip("Walk drops landing between these rows are at the character's depth and may hit it (foot line 747).")]
        public Vector2 characterDepthBand = new Vector2(728f, 766f);
        public int CharacterHitsUmbrella { get; private set; }
        public int CharacterHitsBody { get; private set; }
        public int CharacterSheltered { get; private set; }
        public int DripsLanded { get; private set; }
        /// <summary>Drops stopped by the character that later produced a walkway landing (must stay 0).</summary>
        public int DoubleHitViolations { get; private set; }
        readonly HashSet<uint> _stoppedIds = new HashSet<uint>();
        uint _nextDripId = 0x80000000u;
        public void ResetCharacterCounters() { CharacterHitsUmbrella = CharacterHitsBody = CharacterSheltered = DripsLanded = DoubleHitViolations = 0; _stoppedIds.Clear(); }

        /// <summary>Small impact splash at an art position (bottom row on y), drawn in front of the character.</summary>
        public void AddCharacterSplash(float x, float y, float scale, float dim)
        {
            _splashes.Add(new Splash { paired = true, id = 0, x = Mathf.Round(x), y = Mathf.Round(y), age = 0f, scale = scale, dim = dim, front = true });
        }

        /// <summary>Water drop leaving the umbrella rim: falls with the wind plus its own sideways speed and splashes on the walkway.</summary>
        public void AddDrip(float x, float y, float vx, float speed, float landY, float alpha = 0.75f)
        {
            _drops.Add(new Drop { drip = true, layer = Walk, x = x, y = y, vx = vx, speed = speed, len = 3f, uLen = 0f, alpha = alpha, endY = landY,
                front = landY >= footY, splash = true, id = _nextDripId++ });
        }

        readonly List<Drop> _drops = new List<Drop>(4096);
        readonly List<Splash> _splashes = new List<Splash>(512);
        System.Random[] _rng;
        float[] _nextCand;
        uint _nextId = 1;
        float _wSpeed, _wGust, _wPeriod = 5f;
        readonly Stopwatch _sw = new Stopwatch();
        ParticleSystem.Particle[][] _buf;
        int[] _count;
        Material[] _mats;
        Texture2D _streakTex;
        Texture2D[] _splashTex;

        public float SimTime { get; private set; }
        public float LastStepMs { get; private set; }
        public readonly int[] EmittedByLayer = new int[RainLabSettings.LayerCount];
        public readonly int[] CandidatesByLayer = new int[RainLabSettings.LayerCount];
        public int SplashTotal { get; private set; }
        public int WalkLanded { get; private set; }
        public int StoppedByRoof { get; private set; }
        public int ShelterKills { get; private set; }
        public int AliveDrops => _drops.Count;
        public int AliveSplashes => _splashes.Count;
        public int AliveInLayer(int layer) { int n = 0; foreach (var d in _drops) if (d.layer == layer) n++; return n; }
        /// <summary>Particles currently held by the Unity systems (what is drawn).</summary>
        public int ParticleCount { get { int n = 0; foreach (var s in systems) if (s != null) n += s.particleCount; return n; } }
        /// <summary>Recent splash positions (art px), for tests; cleared on reset.</summary>
        public readonly List<Vector2> SplashLog = new List<Vector2>();
        public bool logSplashes;

        WindSettings SourceWind => windSource != null ? windSource.Wind : null;
        public float CurrentWindSpeed => _wSpeed;
        public float CurrentWindGust => _wGust;

        void Awake() => EnsureSystems();
        void Start() => ResetField();
        void Update() { if (autoStep && !paused) Step(Mathf.Min(Time.deltaTime, 0.1f)); }
        void OnDestroy()
        {
            if (_mats != null) foreach (var m in _mats) if (m != null) Destroy(m);
            if (_streakTex != null) Destroy(_streakTex);
            if (_splashTex != null) foreach (var t in _splashTex) if (t != null) Destroy(t);
        }

        public static string ChildName(int g) => g switch
        {
            GFar => "Rain_far", GMidBack => "Rain_midBack_shrineDepth", GWalkBehind => "Rain_walk_behindCharacter", GWalkFront => "Rain_walk_frontOfCharacter",
            GNear => "Rain_near", _ => (g < GSplashFront ? "Splash_behind_f" + (g - GSplashBehind + 1) : "Splash_front_f" + (g - GSplashFront + 1)),
        };

        // ------------------------------------------------------------------ setup
        /// <summary>Streak: 1 x 16, head (bottom row) opaque, tail fading to 0.2. Splash frames 7 x 4 (rows top-down).</summary>
        static readonly string[][] SplashArt =
        {
            new[] { ".......", ".......", "...#...", "..###.." },
            new[] { ".#...#.", "..#.#..", ".......", ".##.##." },
            new[] { "#.....#", ".......", ".......", ".#...#." },
            new[] { "..........", "..........", "..........", "....++....", "...+##+...", "..+####+.." },
            new[] { "..........", "..+.......", "..#....#+.", "...#..#+..", "...+##....", ".+##++##+." },
            new[] { ".+......#.", ".#......+.", "..........", "...+..#...", "..+....+..", ".+#....#+." },
            new[] { "..........", "..........", "+........#", "#........+", "..........", "++......++" },
            new[] { "..............", "..............", "..............", "..............", "......+.......", ".....+##+.....", "....+####+....", "...+######+..." },
            new[] { "..............", "..............", "...+..........", "...##....+#...", "....#....#+...", ".....#..#+....", ".....+##+.....", "..+###++###+.." },
            new[] { "..#...........", "..+........##.", "...........+..", "......+.......", "....+....#....", "...#+....+....", "..............", ".+##+....+##+." },
            new[] { "..............", "..............", "..............", "+............#", "#+...........+", "..............", "..+.......+...", "+#+........+#+" },
        };

        void BuildTextures()
        {
            if (_streakTex == null)
            {
                _streakTex = new Texture2D(1, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "rain_streak_1x16_runtime" };
                var px = new Color32[16];
                for (int i = 0; i < 16; i++) { float a = Mathf.Lerp(1f, 0.35f, i / 15f); px[i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f)); }
                _streakTex.SetPixels32(px); _streakTex.Apply(false, false);
            }
            if (_splashTex == null || _splashTex.Length != SplashFrames)
            {
                _splashTex = new Texture2D[SplashFrames];
                for (int f = 0; f < SplashFrames; f++)
                {
                    int W=SplashArt[f][0].Length,H=SplashArt[f].Length; var t = new Texture2D(f==0?1:W, f==0?1:H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "rain_splash_f" + (f + 1) + "_runtime" };
                    var px = new Color32[W*H];
                    for(int r=0;r<H;r++) for(int x=0;x<W;x++){
                        char m=SplashArt[f][r][x];
                        px[(H-1-r)*W+x]=new Color32(255,255,255,(byte)(m=='#'?255:m=='+'?150:0));
                    }
                    if(f==0) t.SetPixel(0,0,Color.white); else t.SetPixels32(px); t.Apply(false, false);
                    _splashTex[f] = t;
                }
            }
        }

        /// <summary>Creates / configures the 11 child systems (idempotent).</summary>
        public void EnsureSystems()
        {
            BuildTextures();
            if (systems == null || systems.Length != GroupCount) systems = new ParticleSystem[GroupCount];
            if (sorting == null || sorting.Length != GroupCount) sorting = new[] { 3, 4, 6, 14, 24, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 14, 14, 14, 14, 14, 14, 14, 14, 14, 14, 14 };
            if (_mats == null || _mats.Length != GroupCount) _mats = new Material[GroupCount];
            _buf = new ParticleSystem.Particle[GroupCount][];
            _count = new int[GroupCount];
            for (int g = 0; g < GroupCount; g++)
            {
                if (systems[g] == null) { var ex = transform.Find(ChildName(g)); systems[g] = ex != null ? ex.GetComponent<ParticleSystem>() : null; }
                if (systems[g] == null)
                {
                    var go = new GameObject(ChildName(g));
                    go.transform.SetParent(transform, false);
                    systems[g] = go.AddComponent<ParticleSystem>();
                }
                var tex = g < GSplashBehind ? _streakTex : _splashTex[(g - GSplashBehind) % SplashFrames];
                if (material != null && Application.isPlaying)
                {
                    if (_mats[g] == null) _mats[g] = new Material(material) { name = ChildName(g) + "_mat_runtime" };
                    _mats[g].mainTexture = tex;
                }
                Configure(systems[g], g);
                _buf[g] = new ParticleSystem.Particle[256];
            }
            ApplyVisibility();
        }

        void Configure(ParticleSystem ps, int g)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true; main.duration = 10f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1000f; main.startSpeed = 0f; main.gravityModifier = 0f;
            main.startSize3D = true; main.startRotation3D = false; main.startColor = Color.white;
            main.maxParticles = g == GFar ? 6000 : 4000;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            ps.useAutoRandomSeed = false; ps.randomSeed = 1;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.alignment = ParticleSystemRenderSpace.View;
            r.sharedMaterial = _mats != null && _mats[g] != null ? _mats[g] : material;
            r.sortMode = ParticleSystemSortMode.None;
            r.minParticleSize = 0f; r.maxParticleSize = 1f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingOrder = sorting[g];
        }

        public void ApplyVisibility(bool master = true)
        {
            for (int g = 0; g < GroupCount; g++)
            {
                if (systems[g] == null) continue;
                bool on = master && (g >= GSplashBehind ? settings.splashVisible : settings.layerVisible[GroupLayer(g)]);
                systems[g].GetComponent<ParticleSystemRenderer>().enabled = on;
            }
        }

        public void SetRenderersEnabled(bool on) => ApplyVisibility(on);

        static int GroupLayer(int g) => g switch { GFar => Far, GMidBack => MidBack, GWalkBehind => Walk, GWalkFront => Walk, GNear => Near, _ => Walk };

        // ------------------------------------------------------------------ simulation
        /// <summary>How many times ResetField ran (tests: one key press must reset once).</summary>
        public int ResetCount { get; private set; }

        public void ResetField()
        {
            ResetCount++;
            settings.Clamp();
            ResetWater(); ResetHits(); _drops.Clear(); _splashes.Clear(); SplashLog.Clear();
            _rng = new System.Random[RainLabSettings.LayerCount];
            _nextCand = new float[RainLabSettings.LayerCount];
            for (int l = 0; l < _rng.Length; l++)
            {
                _rng[l] = new System.Random(settings.seed + 7919 * (l + 1));
                _nextCand[l] = NextGap(l);
            }
            _nextId = 1;
            SimTime = 0f;
            System.Array.Clear(EmittedByLayer, 0, EmittedByLayer.Length);
            System.Array.Clear(CandidatesByLayer, 0, CandidatesByLayer.Length);
            SplashTotal = WalkLanded = StoppedByRoof = ShelterKills = 0; R07PairedTotal = 0;
            var w = SourceWind;
            _wSpeed = w != null ? w.speed : 0f; _wGust = w != null ? w.gust : 0f; _wPeriod = w != null ? w.gustPeriod : 5f;
            if (prewarmSeconds > 0f)
            {
                int n = Mathf.RoundToInt(prewarmSeconds * 30f);
                for (int i = 0; i < n; i++) Step(1f / 30f, false);
            }
            WriteParticles();
        }

        public void ResetFieldNoPrewarm() { float pw = prewarmSeconds; prewarmSeconds = 0f; ResetField(); prewarmSeconds = pw; }

        /// <summary>Removes every drop and splash at once (also what Reset does first).</summary>
        public void ClearAll() { ResetHits(); beads.Clear(); _drops.Clear(); _splashes.Clear(); WriteParticles(); }

        float Rand(int l) => (float)_rng[l].NextDouble();
        float Range(int l, Vector2 r) => r.x + (r.y - r.x) * Rand(l);
        /// <summary>Gap to the next candidate drop at full rate (the candidate stream never depends on the intensity).</summary>
        float NextGap(int l)
        {
            float rate = settings.maxRate[l] * (ParticleArtLabPaths.ArtW + 2f * SpawnPad) / ParticleArtLabPaths.ArtW;
            float u = Rand(l);
            return rate <= 1e-4f ? float.PositiveInfinity : (0.2f + 1.6f * u) / rate;
        }

        /// <summary>|dx/dy| of the rain at art x now (signed: negative = drifting left).</summary>
        public float SlantAt(float artX)
        {
            if (Mathf.Approximately(_wSpeed, 0f)) return 0f;
            var w = new WindSettings { speed = _wSpeed, gust = _wGust, gustPeriod = _wPeriod };
            float s = WindField.Evaluate(w, SimTime, artX) / Mathf.Max(1f, settings.windSlant);
            return Mathf.Clamp(s, -settings.maxSlant, settings.maxSlant);
        }

        public void Step(float dt) => Step(dt, true);

        void Step(float dt, bool write)
        {
            if (_rng == null || _nextCand == null) { ResetFieldNoPrewarm(); }
            _sw.Restart();
            SimTime += dt;
            var src = SourceWind;
            if (src != null)
            {
                float k = settings.windResponse <= 1e-3f ? 1f : 1f - Mathf.Exp(-dt / settings.windResponse);
                _wSpeed += (src.speed - _wSpeed) * k; _wGust += (src.gust - _wGust) * k; _wPeriod = src.gustPeriod;
            }
            else { _wSpeed += (0f - _wSpeed) * Mathf.Min(1f, dt / Mathf.Max(1e-3f, settings.windResponse)); }

            TickHits(dt); if (r05Water) TickWater(dt); // move / end
            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                var d = _drops[i];
                float px0 = d.x, py0 = d.y;
                Move(ref d, dt);
                bool dead = false;
                if (characterCollider != null && d.layer == Walk && !d.drip && d.endY >= characterDepthBand.x && d.endY <= characterDepthBand.y
                    && settings.layerVisible[Walk] && (!r07 || R07Kept(d.id, streakProfile)))
                {
                    int k = characterCollider.Collide(d.id, px0, py0, d.x, Mathf.Min(d.y, d.endY), out _, out _);
                    if (k > 0)
                    {
                        if (k == 1) CharacterHitsUmbrella++; else if (k == 2) CharacterHitsBody++; else CharacterSheltered++;
                        if (_stoppedIds.Count < 100000) _stoppedIds.Add(d.id);
                        _drops[i] = _drops[_drops.Count - 1]; _drops.RemoveAt(_drops.Count - 1);
                        continue;
                    }
                }
                switch (d.layer)
                {
                    case Far: dead = d.y >= d.endY; break;
                    case MidBack:
                        if (d.y >= RainZoneD.RoofTop(d.x)) { TileHit(d,dt); dead = true; StoppedByRoof++; }
                        else if (diagnostics != null && diagnostics.IsActive("shelter", Mathf.FloorToInt(d.x), Mathf.FloorToInt(d.y))) { dead = true; ShelterKills++; }
                        else dead = CapHit(d,dt) || d.y >= d.endY;
                        break;
                    case Walk:
                        if (d.y >= d.endY)
                        {
                            dead = true; WalkLanded++;
                            if (d.drip) DripsLanded++;
                            else if (_stoppedIds.Contains(d.id)) DoubleHitViolations++;
                            if (d.splash && d.x >= 0f && d.x < ParticleArtLabPaths.ArtW)
                            {
                                float depth = Mathf.InverseLerp(settings.walkLand.x, settings.walkLand.y, d.endY);
                                bool paired07 = d.drip || R07Kept(d.id, streakProfile); if (paired07 && !d.drip) R07PairedTotal++;
                                _splashes.Add(new Splash { paired = paired07, id = d.id, x = Mathf.Round(d.x), y = d.endY, age = 0f, scale = Mathf.Lerp(0.6f, 1f, depth), front = d.front });
                                SplashTotal++;
                                if (logSplashes) SplashLog.Add(new Vector2(Mathf.Round(d.x), d.endY));
                            }
                        }
                        break;
                    default: dead = d.y - d.len > ParticleArtLabPaths.ArtH; break;
                }
                if (!dead && (d.x < -SpawnPad - 200f || d.x > ParticleArtLabPaths.ArtW + SpawnPad + 200f)) dead = true;
                if (dead) { _drops[i] = _drops[_drops.Count - 1]; _drops.RemoveAt(_drops.Count - 1); }
                else _drops[i] = d;
            }
            // emit: the candidate stream runs at full rate; a candidate becomes a drop when its own draw < intensity
            for (int l = 0; l < RainLabSettings.LayerCount; l++)
            {
                while (SimTime >= _nextCand[l])
                {
                    float tc = _nextCand[l];
                    // fixed draw order per candidate (accept, x, speed, length, alpha, end, width, splash): B c C c D exactly
                    float uAcc = Rand(l), ux = Rand(l), sp = Range(l, settings.speed[l]), len = Range(l, settings.length[l]), al = Range(l, settings.alpha[l]);
                    float uEnd = Rand(l), uWide = Rand(l), uSpl = Rand(l);
                    CandidatesByLayer[l]++;
                    _nextCand[l] = tc + NextGap(l);
                    if (uAcc >= settings.intensity) continue;
                    var d = new Drop { surfaceU=uWide, surfaceQ=uSpl, layer = l, speed = sp, len = Mathf.Round(len), uLen = Mathf.InverseLerp(settings.length[l].x,settings.length[l].y,len), alpha = al, id = _nextId++ };
                    d.x = -SpawnPad + ux * (ParticleArtLabPaths.ArtW + 2f * SpawnPad);
                    d.y = -d.len;
                    switch (l)
                    {
                        case Far: d.endY = Mathf.Lerp(settings.farEnd.x, settings.farEnd.y, uEnd); break;
                        case MidBack: d.endY = Mathf.Lerp(settings.midBackEnd.x, settings.midBackEnd.y, uEnd); break;
                        case Walk:
                            d.endY = Mathf.Floor(Mathf.Lerp(settings.walkLand.x, settings.walkLand.y + 1f, uEnd));
                            d.front = d.endY >= footY;
                            d.splash = uSpl < settings.splash;
                            break;
                        default: d.endY = ParticleArtLabPaths.ArtH + 40f; d.wide = uWide < settings.nearWide; break;
                    }
                    EmittedByLayer[l]++;
                    // advance by the time since the candidate's moment inside this step (no frame-synchronous rows)
                    float age = SimTime - tc;
                    Move(ref d, age);
                    _drops.Add(d);
                }
            }

            for (int i = _splashes.Count - 1; i >= 0; i--)
            {
                var s = _splashes[i]; s.age += dt;
                if (s.age >= SplashLifeR04+1f/30f) { _splashes[i] = _splashes[_splashes.Count - 1]; _splashes.RemoveAt(_splashes.Count - 1); }
                else _splashes[i] = s;
            }
            if (write) WriteParticles();
            _sw.Stop();
            LastStepMs = (float)_sw.Elapsed.TotalMilliseconds;
        }

        void Move(ref Drop d, float dt)
        {
            float s = SlantAt(d.x);
            d.y += d.speed * dt;
            d.x += (d.speed * s + d.vx) * dt;
        }

        // ------------------------------------------------------------------ drawing
        float WarmAt(float x, float y)
        {
            float best = 0f;
            foreach (var l in RainZoneD.Lights)
            {
                float d = Vector2.Distance(new Vector2(x, y), l) / Mathf.Max(1f, settings.warmRadius);
                if (d < 1f) best = Mathf.Max(best, (1f - d) * (1f - d));
            }
            return best * settings.warmMix;
        }

        /// <summary>Visible opacity factor of a drop now (far rain fades at its end and hides behind the shrine / lanterns).</summary>
        float VisibleFactor(in Drop d)
        {
            if (d.layer == Far)
            {
                if (RainZoneD.FarHidden(d.x, d.y)) return 0f;
                return Mathf.Clamp01((d.endY - d.y) / Mathf.Max(1f, settings.farFade));
            }
            if (d.layer == MidBack) return Mathf.Clamp01((d.endY - d.y) / 12f);
            return 1f;
        }

        void Put(int g, ParticleSystem.Particle p)
        {
            if (_count[g] >= _buf[g].Length) System.Array.Resize(ref _buf[g], _buf[g].Length * 2);
            _buf[g][_count[g]++] = p;
        }

        // Injected inside the isolated RainField. Screen-space coordinates, y down.
struct Impact {
    public int kind; // tile, lantern, stair, plinth
    public float x,y,t,slant,scale,life,spin;
}
readonly List<Impact> hits=new List<Impact>();
public readonly int[] hitTotals=new int[4];
public readonly List<Vector3> contacts=new List<Vector3>();
public bool recordingHits;
System.Random stoneRng;
float stoneClock;
void ResetHits(){
    hits.Clear(); contacts.Clear(); System.Array.Clear(hitTotals,0,4);
    stoneRng=new System.Random(settings.seed+404); stoneClock=0;
}
void AddImpact(int kind,float x,float y,float age,float slant,float q){
    float size=(kind==0?0.98f:kind==1?0.93f:kind==2?1f:0.89f)*(0.84f+0.32f*q);
    hits.Add(new Impact{kind=kind,x=Mathf.Round(x),y=Mathf.Round(y),t=age,slant=slant,
        scale=size,life=(kind==1?0.215f:0.235f)+0.045f*q,spin=Mathf.Repeat(q*37f,1f)-0.5f});
    if(age>=0)CountHit(hits[hits.Count-1]);
}
void CountHit(Impact a){
    hitTotals[a.kind]++;
    if(recordingHits) contacts.Add(new Vector3(a.x,a.y,a.kind));
}
// Follow a shrine-depth segment across its contact plane. Continue from the ridge to a tile on the visible slope.
void TileHit(Drop d,float dt){
    float slope=SlantAt(d.x),u=d.surfaceU;
    float yy=u<0.19f?280f+u*25f:306f+79f*(u-0.19f)/0.81f;
    float xx=d.x+slope*(yy-d.y);
    float left=yy<305?1118f:1102f+0.42f*(yy-306f);
    float right=yy<305?1379f:1411f+0.67f*(yy-306f);
    if(xx<left || xx>right) return;
    // The continuation is drawn up to impact, even on the forward slope.
    AddImpact(0,xx,yy,(d.y-yy)/d.speed,slope,d.surfaceQ);
}
bool CapHit(Drop d,float dt){
    float slope=SlantAt(d.x);
    if(d.y<504f || d.y-d.speed*dt>531f)return false;
    foreach(var lamp in RainZoneD.Lights){
        float y=523f;
        for(int j=0;j<4;j++){
            float dx=Mathf.Abs(d.x+(y-d.y)*slope-lamp.x);
            y=dx<9?505f:Mathf.Min(526f,510f+(dx-9f)*0.63f);
        }
        float x=d.x+(y-d.y)*slope;
        if(Mathf.Abs(x-lamp.x)>36 || x<2 || x>1629 || d.y<y || d.y-d.speed*dt>=y) continue;
        AddImpact(1,x,y,(d.y-y)/d.speed,slope,d.surfaceQ);
        return true;
    }
    return false;
}
float StoneRand()=> (float)stoneRng.NextDouble();
void TickHits(float dt){
    for(int i=hits.Count-1;i>=0;i--){
        var a=hits[i]; float prev=a.t; a.t+=dt;
        if(prev<0 && a.t>=0) CountHit(a);
        if(a.t>=a.life)hits.RemoveAt(i); else hits[i]=a;
    }
    // The front lip is in a thin depth slice between the basin and the main walkway.
    // Short incident tracks fade in below eave height. No use of the walkway emitter's RNG.
    stoneClock-=dt;
    while(stoneClock<=0){
        float pick=StoneRand(),u=StoneRand(),v=StoneRand(),q=StoneRand(),accept=StoneRand();
        float age=-0.12f-stoneClock;
        stoneClock+=(0.28f+1.44f*StoneRand())/45f;
        if(accept>=settings.intensity)continue;
        int kind=3;
        float x,y;
        if(pick<0.41f){
            kind=2; x=1208+u*178; y=696.5f+v*1.6f-1.2f*u;
        }else if(pick<0.59f){
            x=1140+u*55; y=675.2f+v*1.8f;
        }else if(pick<0.77f){
            x=1396+u*60; y=672.8f+v*1.6f;
        }else{
            int index=Mathf.Min(2,(int)((pick-0.77f)*3/0.23f));
            x=RainZoneD.Lights[index].x+(u<0.5f?-1:1)*(32f+Mathf.Repeat(u*2,1)*6f);
            y=659f+v*1.4f;
            if(x>1627f)continue;
        }
        AddImpact(kind,x,y,age,SlantAt(x),q);
    }
}
void Ink(float x,float y,float width,float height,Color c,float opacity){
    if(opacity<0.035f)return;
    const float U=1f/ParticleArtLabPaths.ArtPerUnit;
    c.a=Mathf.Clamp01(opacity);
    Put(GSplashBehind,new ParticleSystem.Particle{
        position=ParticleArtLabPaths.ArtToWorld(Mathf.Round(x)+0.5f,Mathf.Round(y)+0.5f),
        startSize3D=new Vector3(width*U,height*U,1),startColor=c,startLifetime=1000,remainingLifetime=1000});
}
void DrawHits(){
    const float U=1f/ParticleArtLabPaths.ArtPerUnit;
    foreach(var a in hits){
        if(a.t<0){
            float y=a.y+a.t*800f, x=a.x+(y-a.y)*a.slant;
            float len=streakProfile==0?11:streakProfile==1?17:20;
            var color=settings.color;
            color.a=a.kind==0?0.45f:0.43f*Mathf.Clamp01((a.t+0.12f)/0.055f);
            Put(GMidBack,new ParticleSystem.Particle{
                position=ParticleArtLabPaths.ArtToWorld(x-a.slant*len*0.5f,y-len*0.5f),
                startSize3D=new Vector3(U,len*U,1),rotation=RotationSign*Mathf.Atan(a.slant)*Mathf.Rad2Deg,
                startColor=color,startLifetime=1000,remainingLifetime=1000});
            continue;
        }
        float t=a.t/a.life;
        Color c=a.kind==1?new Color(1,0.84f,0.59f):a.kind==0?new Color(0.74f,0.88f,1):new Color(0.84f,0.92f,1);
        float alpha=0.94f*(1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(0.54f,1,t)));
        float b=a.scale;
        if(t<0.28f){
            Ink(a.x,a.y,5,1,c,alpha*0.87f);
            Ink(a.x,a.y-1,3,1,Color.white,alpha);
            Ink(a.x,a.y-2,1,1,c,alpha);
        }
        for(int j=0;j<2;j++){
            int sign=j==0?-1:1;
            float u=Mathf.Clamp01(t*(1+sign*a.spin*0.25f));
            float spread=a.kind==0?7f:6f;
            float x=a.x+sign*(1+spread*b*u)+a.slant*9*u;
            float h=(a.kind==0?5.9f:5.1f)*b*(1+sign*a.spin*0.56f);
            float y=a.y-4*h*u*(1-u);
            Ink(x,y,1,1,c,alpha);
            if(t<0.55f)Ink(x,y+1,1,1,c,alpha*0.76f);
            if(t<0.38f)Ink(x-sign,y+1,1,1,c,alpha*0.71f);
            float v=Mathf.Min(1,u*1.53f);
            if(v<1)Ink(a.x+sign*(1+3*b*v),a.y-10*b*v*(1-v),1,1,c,alpha*0.87f);
            Ink(a.x+sign*(1+4*b*t),a.y,3,1,c,alpha*(1-t)*0.67f);
        }
        if(a.spin>0 && t<0.7f)Ink(a.x+2*a.spin+6*a.slant*t,a.y-22*b*t*(0.8f-t),1,1,Color.white,alpha*0.87f);
    }
}

// ---- R05 CANDIDATE: eave drips, canopy drips, basin ripples. Codex Evidence/Codex/T06/zone_D_rain_r05/runoff.cs.txt verbatim,
// WET_ROWS filled from ArtSource/Approved/Environment/zone_D_v001/mask_basin.png as Codex build.py does. Own RNG (seed + 505):
// the rain, splashes and R04 impacts are not affected.
// D camera, art pixels, +Y down. Rain layers and splash RNG remain independent.
struct Bead {
    public int lane;
    public float x,y,dx,dy,t,flight,grow,scale;
}
readonly List<Bead> beads=new List<Bead>();
readonly float[] clocks=new float[5];
System.Random dripRng;
int previousTip;
public readonly int[] waterEvents=new int[5];
public int ringPoints,clipped;
public readonly HashSet<int> rippleFootprint=new HashSet<int>();
public readonly List<string> waterLog=new List<string>();
static readonly Vector2Int[] tips={new Vector2Int(164,76),new Vector2Int(236,148),new Vector2Int(284,148),
 new Vector2Int(300,164),new Vector2Int(348,132),new Vector2Int(540,276),new Vector2Int(556,268),
 new Vector2Int(580,260),new Vector2Int(620,284),new Vector2Int(660,244)};
float DR()=> (float)dripRng.NextDouble();
void ResetWater(){
    beads.Clear(); waterLog.Clear(); rippleFootprint.Clear();
    dripRng=new System.Random(settings.seed+505); previousTip=-1;
    System.Array.Clear(waterEvents,0,5);ringPoints=clipped=0;
    for(int i=0;i<5;i++)clocks[i]=DR()*0.65f;
}
void MakeBead(int stream,float late){
    float q=DR();
    var b=new Bead{t=late,scale=0.85f+DR()*0.3f};
    float sec;
    if(stream<2){
        b.lane=stream;
        b.x=stream==0?1048:1491;b.y=stream==0?402:396;
        b.dx=stream==0?1041:1498;b.dy=stream==0?743:744;
        b.flight=0.63f+0.055f*q;
        sec=(stream==0?0.81f:0.94f)*(0.62f+0.79f*DR())*0.55f/settings.intensity;
        b.grow=Mathf.Min(0.37f+q*0.12f,sec*0.83f);
    }else if(stream<4){
        b.lane=2;
        int idx=(stream==2?0:5)+Mathf.FloorToInt(DR()*5);
        if(idx==previousTip)idx=(stream==2?0:5)+(idx+1)%5;
        previousTip=idx;
        b.x=tips[idx].x;b.y=tips[idx].y;
        b.dy=722+Mathf.Floor(DR()*24);
        b.dx=Mathf.Round(b.x+SlantAt(b.x)*(b.dy-b.y)*(0.41f+q*0.22f));
        b.flight=Mathf.Sqrt(2f*(b.dy-b.y)/1570f);
        sec=(0.28f+DR()*0.57f)*0.55f/settings.intensity;
        b.grow=0.21f+DR()*0.16f;
    }else{
        b.lane=3;
        int n=Mathf.FloorToInt(DR()*3);
        b.x=b.dx=n==0?1232:n==1?1278:1333;
        b.y=578;b.dy=586;b.flight=0.126f;b.grow=0.28f+DR()*0.14f;
        sec=(0.74f+0.88f*DR())*Mathf.Lerp(1.15f,0.80f,Mathf.InverseLerp(0.4f,0.7f,settings.intensity));
    }
    b.t-=b.grow+b.flight;
    clocks[stream]+=sec;beads.Add(b);
}
void TickWater(float dt){
    for(int i=beads.Count-1;i>=0;i--){
        var b=beads[i];float old=b.t;b.t+=dt;
        if(old<0 && b.t>=0){
            waterEvents[b.lane]++;
            if(recordingHits)waterLog.Add($"{SimTime:F3},{b.lane},{b.x},{b.y},{b.dx},{b.dy}");
        }
        if(b.t>=(b.lane==3?0.93f:0.31f))beads.RemoveAt(i);else beads[i]=b;
    }
    if(settings.intensity<=0)return;
    for(int i=0;i<5;i++){
        clocks[i]-=dt;
        if(clocks[i]<=0)MakeBead(i,-clocks[i]);
    }
}
// Exact binary scanline bounds from the approved basin mask. Excludes ladles and stone.
static readonly int[,] wetBounds={{1208,1247,1259,1305,1317,1334},{1210,1248,1259,1307,1318,1336},{1212,1249,1260,1308,1319,1338},{1214,1250,1261,1309,1320,1340},{1216,1251,1262,1310,1321,1342},{1218,1251,1262,1311,1322,1344},{1220,1252,1263,1312,1323,1346},{1222,1253,1264,1313,1324,1348},{1224,1254,1265,1314,1325,1350}};
void WaterPixel(int x,int y,Color c,float alpha){
    if(alpha<0.035f)return;
    int j=y-581;
    if(j<0||j>8){clipped++;return;}
    for(int i=0;i<6;i+=2)if(x>=wetBounds[j,i] && x<=wetBounds[j,i+1]){
        Ink(x,y,1,1,c,alpha);
        if(recordingHits){ringPoints++;rippleFootprint.Add(y*1632+x);}
        return;
    }
    clipped++;
}
void DrawRipple(Bead b){
    float t=b.t;
    int cx=(int)b.dx;
    if(t<0.13f){
        WaterPixel(cx,586,Color.white,0.96f);
        WaterPixel(cx,585,Color.white,0.9f);
        WaterPixel(cx-1,586,Color.white,0.6f);
        WaterPixel(cx+1,586,Color.white,0.6f);
    }
    for(int k=0;k<2;k++){
        float u=(t-k*0.215f)/0.71f;if(u<0 || u>=1)continue;
        float r=1.2f+(k==0?12.5f:9f)*(1-Mathf.Pow(1-u,1.45f));
        float a=(k==0?0.82f:0.51f)*Mathf.Pow(1-u,0.84f);
        int span=Mathf.RoundToInt(r);
        for(int x=-span;x<=span;x++){
            int h=Mathf.RoundToInt(0.232f*r*Mathf.Sqrt(Mathf.Max(0,1f-x*x/(r*r))));
            WaterPixel(cx+x,586+h,new Color(0.55f,0.85f,1f),a*(x<0?1:0.73f));
            if(h>0) WaterPixel(cx+x,586-h,new Color(0.42f,0.68f,0.85f),a*0.64f);
        }
    }
}
void DrawWater(){
    foreach(var b in beads){
        bool leaf=b.lane==2,bowl=b.lane==3;
        var c=leaf?new Color(0.66f,0.89f,0.92f):new Color(0.79f,0.91f,1);
        if(b.t<0){
            float f=Mathf.Clamp01(1f+b.t/b.flight);
            float g=Mathf.Clamp01(1f+(b.t+b.flight)/b.grow);
            float x=Mathf.Lerp(b.x,b.dx,f*f);
            float y=b.y+(b.dy-b.y)*f*f;
            float neck=bowl?1:leaf?2:4;
            y+=neck*g*(1-f*f);
            float opacity=Mathf.SmoothStep(0,1,g)*0.94f;
            // The eave stream is in front of the lantern in projection.
            if(f==0)Ink(x,b.y+neck*g*0.5f,1,Mathf.Max(1,Mathf.Round(neck*g)),c,opacity*0.72f);
            int tail=bowl?1:Mathf.RoundToInt((leaf?7:10)*f);
            for(int h=1;h<=tail;h++)Ink(x-(leaf?SlantAt(x)*0.5f*h:0),y-h,1,1,c,opacity*0.68f*(1-h/(tail+1f)));
            Ink(x,y,1,1,Color.white,opacity);
            if(!bowl && g>0.60f){
                Ink(x,y-1,3,1,c,opacity*0.91f);
                Ink(x,y-2,1,1,c,opacity*0.85f);
                Ink(x-1,y-1,1,1,Color.white,opacity*0.91f);
            }
            if(!bowl && f>0.33f && f<0.91f)Ink(x+1,y-tail-4,1,1,c,0.61f);
        }else if(bowl) DrawRipple(b);
        else{
            float t=b.t/0.31f,alpha=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(0.44f,1,t));
            float s=b.scale*(leaf?0.82f:1.05f);
            if(t<0.27f)Ink(b.dx,b.dy-1,5,1,Color.white,0.97f);
            for(int side=-1;side<=1;side+=2){
                for(int n=0;n<2;n++){
                    float u=t*(n==0?1f:1.42f);if(u>=1)continue;
                    float x=b.dx+side*(1+(n==0?9:5)*s*u)+SlantAt(b.dx)*14*u;
                    float y=b.dy-4*s*(n==0?7:4)*u*(1-u);
                    Ink(x,y,1,1,c,alpha);
                    if(u<0.58f)Ink(x,y+1,1,1,c,alpha*0.87f);
                }
                Ink(b.dx+side*(1+6*t*s),b.dy,3,1,c,alpha*0.74f);
            }
        }
    }
}

        public void WriteParticles()
        {
            if (systems == null || _buf == null) return;
            System.Array.Clear(_count, 0, _count.Length);
            const float U = 1f / ParticleArtLabPaths.ArtPerUnit;
            int seen = 0, shown = 0, splashesDrawn = 0;
            foreach (var d in _drops)
            {
                float vis = VisibleFactor(d);
                if (vis <= 0.001f) continue;
                float s = SlantAt(d.x);
                float n = Mathf.Sqrt(1f + s * s);
                float dx = s / n, dy = 1f / n; // unit direction of travel (y down)
                seen++; float len=d.len;
                if(streakProfile>0 && !d.drip) {
                    bool a=streakProfile==1;
                    float lo=d.layer==Far?(a?6:7):d.layer==Near?(a?24:28):(a?14:16);
                    float hi=d.layer==Far?(a?11:13):d.layer==Near?(a?36:42):(a?22:26);
                    len=Mathf.Round(Mathf.Lerp(lo,hi,d.uLen));
                }
                if (r07 && !d.drip) {
                    int k=streakProfile;
                    if (!R07Kept(d.id, k)) continue;
                    if(d.layer==Near) len=Mathf.Round(Mathf.Lerp(R07NearMin[k],R07NearMax[k],d.uLen));
                    if(d.layer==Walk) len=Mathf.Round(Mathf.Lerp(R07WalkMin[k],R07WalkMax[k],d.uLen));
                }
                float cx=d.x-dx*len*0.5f,cy=d.y-dy*len*0.5f;
                // pixel snap: centre on a pixel centre so a 1 px quad always covers one pixel per row (run 1 lost ~40% of far pixels)
                cx = Mathf.Floor(cx) + 0.5f; cy = Mathf.Round(cy) + (((int)len & 1) == 1 ? 0.5f : 0f);
                shown++; float warm = WarmAt(cx, cy);
                var c = Color.Lerp(settings.color, settings.warmColor, warm);
                c.a = d.alpha * vis * (d.layer==Walk ? WalkAlphaMul : 1f);
                float width = d.layer == Near && (r07 ? d.surfaceU < R07NearWide[streakProfile] : d.wide) ? 2f : 1f;
                var p = new ParticleSystem.Particle
                {
                    position = ParticleArtLabPaths.ArtToWorld(cx, cy),
                    startSize3D = new Vector3(width * U, len * U, 1f),
                    rotation = RotationSign * Mathf.Atan(s) * Mathf.Rad2Deg,
                    startColor = c,
                    startLifetime = 1000f, remainingLifetime = 1000f,
                    randomSeed = d.id,
                };
                int g = d.layer switch { Far => GFar, MidBack => GMidBack, Walk => d.front ? GWalkFront : GWalkBehind, _ => GNear };
                Put(g, p);
            }
            if (impacts) DrawHits(); if (r05Water && r05Visible) DrawWater(); foreach (var sp in _splashes)
            {
                if(r07 && !sp.paired)continue; float age=variant==0?sp.age:Mathf.Max(0,sp.age-1f/30f);
                float life=variant==0?settings.splashLife:(variant==1?0.22f:SplashLifeR04);
                if(age>=life)continue;
                float phase=age/life;
                int stage=variant==0?Mathf.Min(2,(int)(phase*3)):(phase<0.18f?0:phase<0.46f?1:phase<0.74f?2:3);
                int f=SplashFrame(variant,stage);
                var c=settings.splashColor;
                c.a=(1f-sp.dim)*settings.splashAlpha*(variant==0?(stage==2?0.6f:1f):(stage==3?Mathf.Lerp(0.8f,0.15f,Mathf.InverseLerp(0.74f,1f,phase)):1f));
                float scale07=sp.scale; if(r07){scale07*=R07SplashSize[streakProfile];c.a*=R07SplashAlpha[streakProfile];} float w=Mathf.Max(1f,Mathf.Round(SplashArt[f][0].Length*scale07)),h=Mathf.Max(2f,Mathf.Round(SplashArt[f].Length*scale07));
                var p = new ParticleSystem.Particle
                {
                    // bottom row of the splash sits on the landing row
                    position = ParticleArtLabPaths.ArtToWorld(sp.x + (variant==0 || ((int)w & 1)!=0 ? 0.5f:0f), sp.y + 1f - h * 0.5f),
                    startSize3D = new Vector3(w * U, h * U, 1f),
                    rotation = 0f, startColor = c, startLifetime = 1000f, remainingLifetime = 1000f,
                };
                Put((sp.front ? GSplashFront : GSplashBehind) + f, p); splashesDrawn++;
            }
            LastStreaksConsidered = seen; LastStreaksDrawn = shown; LastSplashesDrawn = splashesDrawn;
            for (int g = 0; g < GroupCount; g++)
            {
                var ps = systems[g];
                if (ps == null) continue;
                var main = ps.main;
                if (main.maxParticles < _count[g]) main.maxParticles = _count[g] + 512;
                ps.SetParticles(_buf[g], _count[g]);
            }
        }

        /// <summary>Billboard rotation sign: verified by RainR01 test R0 (streak tail points upwind).</summary>
        public static float RotationSign = -1f; // R0 first run measured +0.397 for an expected -0.4 with +1 (billboard rotation is clockwise)

        // ------------------------------------------------------------------ inspection (tests / diagnostics)
        public struct DropInfo { public uint id; public int layer; public bool front; public float x, y, len, slant, visible, alpha; }
        public List<DropInfo> Inspect()
        {
            var list = new List<DropInfo>(_drops.Count);
            foreach (var d in _drops) list.Add(new DropInfo { id = d.id, layer = d.layer, front = d.front, x = d.x, y = d.y, len = d.len, slant = SlantAt(d.x), visible = VisibleFactor(d), alpha = d.alpha });
            return list;
        }
        public List<Vector3> InspectSplashes() { var l = new List<Vector3>(); foreach (var s in _splashes) l.Add(new Vector3(s.x, s.y, s.age)); return l; }
    }
}
