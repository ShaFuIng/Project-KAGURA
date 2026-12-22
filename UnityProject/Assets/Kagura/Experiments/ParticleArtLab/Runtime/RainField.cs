using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// T06 rain round 1 (zone D): far / shrine-depth / walkway / near rain streaks plus short walkway splashes, drawn by
    /// Unity ParticleSystems (one per depth group and splash frame) whose particles are written by Step(dt), like the leaf
    /// field: no auto-play, a fixed seed per layer, so a run replays exactly and is independent of the frame rate.
    /// Depth and sorting (back 0, far leaves 5, character 10, mid leaves 15, front 20, near leaves 25):
    ///   far 3 (behind everything that stands on the road; hidden over the shrine roof, pillars, basin, platform, lanterns)
    ///   shrine depth 4 (stopped by the roof, never inside mask_shelter, ends behind the road back edge)
    ///   walkway, landing above the foot line 747: 6, its splashes 7 (behind the character)
    ///   walkway, landing on / below 747: 14, its splashes 14 (in front of the character)
    ///   near 24 (above the front stone layer, leaves the screen at the bottom; never cut by the shrine)
    /// Streaks: low-saturation cool blue-grey, normal alpha blending, a little warmer near the three lanterns. No glow,
    /// additive, trails or fog. Wind: the leaf field's WindSettings (shared) evaluated on this field's own clock, which is
    /// reset and stepped together with the leaves (same prewarm), so both read the same wind at the same moment; the rain
    /// leans at once (dx/dy = wind / windSlant), keeps falling and never lifts.
    /// The rain never touches the leaf field's random sequence.
    /// </summary>
    [DefaultExecutionOrder(62)]
    public sealed class RainField : MonoBehaviour
    {
        public const int Far = RainLabSettings.Far, MidBack = RainLabSettings.MidBack, Walk = RainLabSettings.Walk, Near = RainLabSettings.Near;
        /// <summary>Particle system groups.</summary>
        public const int GFar = 0, GMidBack = 1, GWalkBehind = 2, GWalkFront = 3, GNear = 4, GSplashBehind = 5, GSplashFront = 8, GroupCount = 11;
        public const int SplashFrames = 3;
        /// <summary>Drops start this far outside each side so slanted rain covers the frame; rates are per 1632 px of width.</summary>
        public const float SpawnPad = 300f;
        public static float WidthFactor => (ParticleArtLabPaths.ArtW + 2f * SpawnPad) / ParticleArtLabPaths.ArtW;

        public Camera cam;
        public Material material;
        public RainLabSettings settings = new RainLabSettings();
        [Tooltip("Shared wind (the zone's leaf field). Empty = still air.")] public LeafField windSource;
        public ZoneDiagnostics diagnostics;
        public ParticleSystem[] systems = new ParticleSystem[GroupCount];
        public int[] sorting = { 3, 4, 6, 14, 24, 7, 7, 7, 14, 14, 14 };
        public float prewarmSeconds = 20f;
        public float footY = ParticleArtLabPaths.GroundY;
        public bool autoStep = true, paused;

        struct Drop
        {
            public float x, y, speed, len, alpha, endY, warm;
            public int layer;
            public bool front, splash, wide;
            public uint id;
        }
        struct Splash { public float x, y, age, scale; public bool front; }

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
                    var t = new Texture2D(7, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "rain_splash_f" + (f + 1) + "_runtime" };
                    var px = new Color32[28];
                    for (int r = 0; r < 4; r++) for (int c = 0; c < 7; c++)
                        px[(3 - r) * 7 + c] = SplashArt[f][r][c] == '#' ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                    t.SetPixels32(px); t.Apply(false, false);
                    _splashTex[f] = t;
                }
            }
        }

        /// <summary>Creates / configures the 11 child systems (idempotent).</summary>
        public void EnsureSystems()
        {
            BuildTextures();
            if (systems == null || systems.Length != GroupCount) systems = new ParticleSystem[GroupCount];
            if (sorting == null || sorting.Length != GroupCount) sorting = new[] { 3, 4, 6, 14, 24, 7, 7, 7, 14, 14, 14 };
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
        public void ResetField()
        {
            settings.Clamp();
            _drops.Clear(); _splashes.Clear(); SplashLog.Clear();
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
            SplashTotal = WalkLanded = StoppedByRoof = ShelterKills = 0;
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
        public void ClearAll() { _drops.Clear(); _splashes.Clear(); WriteParticles(); }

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

            // move / end
            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                var d = _drops[i];
                Move(ref d, dt);
                bool dead = false;
                switch (d.layer)
                {
                    case Far: dead = d.y >= d.endY; break;
                    case MidBack:
                        if (d.y >= RainZoneD.RoofTop(d.x)) { dead = true; StoppedByRoof++; }
                        else if (diagnostics != null && diagnostics.IsActive("shelter", Mathf.FloorToInt(d.x), Mathf.FloorToInt(d.y))) { dead = true; ShelterKills++; }
                        else dead = d.y >= d.endY;
                        break;
                    case Walk:
                        if (d.y >= d.endY)
                        {
                            dead = true; WalkLanded++;
                            if (d.splash && d.x >= 0f && d.x < ParticleArtLabPaths.ArtW)
                            {
                                float depth = Mathf.InverseLerp(settings.walkLand.x, settings.walkLand.y, d.endY);
                                _splashes.Add(new Splash { x = Mathf.Round(d.x), y = d.endY, age = 0f, scale = Mathf.Lerp(0.6f, 1f, depth), front = d.front });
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
                    var d = new Drop { layer = l, speed = sp, len = Mathf.Round(len), alpha = al, id = _nextId++ };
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
                if (s.age >= settings.splashLife) { _splashes[i] = _splashes[_splashes.Count - 1]; _splashes.RemoveAt(_splashes.Count - 1); }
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
            d.x += d.speed * s * dt;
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

        public void WriteParticles()
        {
            if (systems == null || _buf == null) return;
            System.Array.Clear(_count, 0, _count.Length);
            const float U = 1f / ParticleArtLabPaths.ArtPerUnit;
            foreach (var d in _drops)
            {
                float vis = VisibleFactor(d);
                if (vis <= 0.001f) continue;
                float s = SlantAt(d.x);
                float n = Mathf.Sqrt(1f + s * s);
                float dx = s / n, dy = 1f / n; // unit direction of travel (y down)
                float cx = d.x - dx * d.len * 0.5f, cy = d.y - dy * d.len * 0.5f;
                // pixel snap: centre on a pixel centre so a 1 px quad always covers one pixel per row (run 1 lost ~40% of far pixels)
                cx = Mathf.Floor(cx) + 0.5f; cy = Mathf.Round(cy) + (((int)d.len & 1) == 1 ? 0.5f : 0f);
                float warm = WarmAt(cx, cy);
                var c = Color.Lerp(settings.color, settings.warmColor, warm);
                c.a = d.alpha * vis;
                float width = d.layer == Near && d.wide ? 2f : 1f;
                var p = new ParticleSystem.Particle
                {
                    position = ParticleArtLabPaths.ArtToWorld(cx, cy),
                    startSize3D = new Vector3(width * U, d.len * U, 1f),
                    rotation = RotationSign * Mathf.Atan(s) * Mathf.Rad2Deg,
                    startColor = c,
                    startLifetime = 1000f, remainingLifetime = 1000f,
                    randomSeed = d.id,
                };
                int g = d.layer switch { Far => GFar, MidBack => GMidBack, Walk => d.front ? GWalkFront : GWalkBehind, _ => GNear };
                Put(g, p);
            }
            foreach (var sp in _splashes)
            {
                int f = Mathf.Min(SplashFrames - 1, Mathf.FloorToInt(sp.age / Mathf.Max(1e-3f, settings.splashLife) * SplashFrames));
                var c = settings.splashColor; c.a = settings.splashAlpha * (f == SplashFrames - 1 ? 0.6f : 1f);
                float w = Mathf.Round(7f * sp.scale), h = Mathf.Max(2f, Mathf.Round(4f * sp.scale));
                var p = new ParticleSystem.Particle
                {
                    // bottom row of the splash sits on the landing row
                    position = ParticleArtLabPaths.ArtToWorld(sp.x + 0.5f, sp.y + 1f - h * 0.5f),
                    startSize3D = new Vector3(w * U, h * U, 1f),
                    rotation = 0f, startColor = c, startLifetime = 1000f, remainingLifetime = 1000f,
                };
                Put((sp.front ? GSplashFront : GSplashBehind) + f, p);
            }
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
