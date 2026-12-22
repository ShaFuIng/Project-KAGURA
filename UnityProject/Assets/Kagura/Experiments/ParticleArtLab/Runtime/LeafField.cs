using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// ENV-02 falling leaves. Independent of the sakura field (own component, own switch, own motion values); only the
    /// wind is shared: when <see cref="windSource"/> is set the leaves read that field's WindSettings, otherwise their own.
    /// 3 depth layers x 8 shapes = 24 child ParticleSystems (one Texture Sheet Animation sprite each), never auto-playing:
    /// Step(dt) emits, ages (Simulate) and drives every leaf, so a fixed seed replays exactly.
    /// Motion per leaf: pendulum flutter (slow at the ends of each swing, faster through the middle), every few seconds a
    /// short glide (nearly level, sideways) followed by a drop, and gust lift (the shared wind's gust excess pushes the
    /// leaf up; above its fall speed it is carried upwards). Gust peaks add a 1-3 leaf burst, at least gustMinGap apart.
    /// Normal alpha blending, colours only multiplied down: no emission / additive / trails / glow.
    /// </summary>
    [DefaultExecutionOrder(61)]
    public sealed class LeafField : MonoBehaviour
    {
        public const int Far = LeafLabSettings.Far, Mid = LeafLabSettings.Mid, Near = LeafLabSettings.Near, LayerCount = 3;
        public const int SystemCount = LayerCount * ParticleArtLabPaths.ShapeCount;
        const float UpwindMargin = 80f, DownwindMargin = 48f, TopKill = -260f;

        public Camera cam;
        public Sprite[] shapes = new Sprite[ParticleArtLabPaths.ShapeCount];
        public Material material;
        [Tooltip("Index = layer * 8 + shape (far 0-7, mid 8-15, near 16-23).")]
        public ParticleSystem[] systems = new ParticleSystem[SystemCount];
        public LeafLabSettings settings = new LeafLabSettings();
        [Tooltip("Optional: share this sakura field's wind (zones with both). Empty = settings.wind.")]
        public SakuraPetalField windSource;
        [Tooltip("Leaf clusters (art px). Test scene: hand-placed test clusters; a zone: its approved canopy points.")]
        public Vector2[] emitPoints = new Vector2[0];
        [Tooltip("True while emitPoints are hand-placed test clusters, not an approved canopy mask.")]
        public bool testClusters = true;
        public int sortFar = 5, sortMid = 50, sortBehind = 5, sortNear = 110;
        public float groundY = ParticleArtLabPaths.GroundY, farGroundY = ParticleArtLabPaths.PlatformBackY;
        public float prewarmSeconds = 20f;
        [Tooltip("Face-fade experiment only (settings.faceFade): art position of the character's eyes.")] public Vector2 faceCenterArt = new Vector2(810f, 513f);
        public bool autoStep = true, paused;
        [Tooltip("Tests: frozen leaves also get their layer's opacity and tint.")] public bool frozenLayerLook;

        sealed class Leaf
        {
            public float x, y, fall, rot, rotSpeed, swayMul, swayFreq, swayPhase, flipFreq, flipPhase, windMul;
            public float age, landY, restT, modeT, nextGlide, glideDir, liftT, liftCool;
            public float driftAmp, driftFreq, driftPhase, gustVx, drawX; // v006: calm drift (from a hash of rs, no extra RNG draws) and smoothed gust push
            public int shape, layer, mode; // 0 flutter, 1 glide, 2 drop
            public bool landed, frozen;
            public uint rs;
        }

        readonly Dictionary<uint, Leaf> _leaves = new Dictionary<uint, Leaf>();
        readonly HashSet<uint> _seen = new HashSet<uint>();
        ParticleSystem.Particle[] _buf = new ParticleSystem.Particle[256];
        System.Random _rng;
        uint _nextSeed = 1;
        float _nextEmit, _lastBurst, _manualGust;
        bool _gustHigh;
        readonly Stopwatch _sw = new Stopwatch();

        public float SimTime { get; private set; }
        public int EmittedTotal { get; private set; }
        public int EmittedBurst { get; private set; }
        public int BurstCount { get; private set; }
        public int LandedTotal { get; private set; }
        public int LeftScreenTotal { get; private set; }
        public int ExitedBottomTotal { get; private set; }
        public int LiftedOutTotal { get; private set; }
        /// <summary>Leaves emitted so far per layer * 8 + shape.</summary>
        public readonly int[] EmittedByCell = new int[SystemCount];
        public float LastStepMs { get; private set; }
        public bool LineupMode { get; private set; }

        public WindSettings Wind => windSource != null ? windSource.settings.wind : settings.wind;
        float Ortho => cam != null ? cam.orthographicSize : 1.53f;
        ParticleSystem Sys(int layer, int shape) => systems[layer * ParticleArtLabPaths.ShapeCount + shape];
        public float LayerWorldSize(int layer) => ParticleArtLabPaths.WorldSizeForScreenPx(settings.layerPx[layer], Ortho);
        public int SortingFor(int layer) => layer == Far ? sortFar : layer == Near ? sortNear : settings.behindCharacter ? sortBehind : sortMid;

        public int AliveCount { get { int n = 0; foreach (var s in systems) if (s != null) n += s.particleCount; return n; } }

        public int AliveInLayer(int layer)
        {
            int n = 0;
            for (int k = 0; k < ParticleArtLabPaths.ShapeCount; k++) { var s = Sys(layer, k); if (s != null) n += s.particleCount; }
            return n;
        }

        void Awake() => EnsureSystems();
        void Start() => ResetField();
        void Update() { if (autoStep && !paused) Step(Mathf.Min(Time.deltaTime, 0.1f)); }

        public static string ChildName(int layer, int k) => $"Leaf_env02_{(layer == Far ? "far" : layer == Mid ? "mid" : "near")}_shape{k + 1:00}";

        /// <summary>Creates / configures the 24 child systems (idempotent).</summary>
        public void EnsureSystems()
        {
            if (systems == null || systems.Length != SystemCount) systems = new ParticleSystem[SystemCount];
            for (int i = 0; i < systems.Length; i++)
            {
                int layer = i / ParticleArtLabPaths.ShapeCount, k = i % ParticleArtLabPaths.ShapeCount;
                if (systems[i] == null)
                {
                    var existing = transform.Find(ChildName(layer, k));
                    systems[i] = existing != null ? existing.GetComponent<ParticleSystem>() : null;
                }
                if (systems[i] == null)
                {
                    var go = new GameObject(ChildName(layer, k));
                    go.transform.SetParent(transform, false);
                    systems[i] = go.AddComponent<ParticleSystem>();
                }
                Configure(systems[i], k < shapes.Length ? shapes[k] : null);
            }
            ApplySorting();
        }

        void Configure(ParticleSystem ps, Sprite sprite)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 10f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 120f;
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            main.startSize3D = true;
            main.startRotation3D = false;
            main.startColor = Color.white;
            main.maxParticles = 256;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            ps.useAutoRandomSeed = false;
            ps.randomSeed = 1;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Sprites;
            while (tsa.spriteCount > 0) tsa.RemoveSprite(0);
            if (sprite != null) tsa.AddSprite(sprite);
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            tsa.cycleCount = 1;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.alignment = ParticleSystemRenderSpace.View;
            r.sharedMaterial = material;
            r.sortMode = ParticleSystemSortMode.None;
            r.minParticleSize = 0f;
            r.maxParticleSize = 1f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        public void ApplySorting()
        {
            for (int i = 0; i < systems.Length; i++)
                if (systems[i] != null) systems[i].GetComponent<ParticleSystemRenderer>().sortingOrder = SortingFor(i / ParticleArtLabPaths.ShapeCount);
        }

        /// <summary>How many times ResetField ran (tests: one key press must reset once).</summary>
        public int ResetCount { get; private set; }

        public void ResetField()
        {
            ResetCount++;
            foreach (var ps in systems) if (ps != null) ps.Clear(false);
            _leaves.Clear();
            settings.Clamp();
            _rng = new System.Random(settings.seed);
            _nextSeed = 1;
            SimTime = 0f;
            EmittedTotal = EmittedBurst = BurstCount = LandedTotal = LeftScreenTotal = ExitedBottomTotal = LiftedOutTotal = 0;
            System.Array.Clear(EmittedByCell, 0, EmittedByCell.Length);
            LineupMode = false;
            _lastBurst = -1000f; _manualGust = 0f; _gustHigh = false;
            _nextEmit = NextInterval();
            ApplySorting();
            if (prewarmSeconds > 0f)
            {
                int n = Mathf.RoundToInt(prewarmSeconds * 30f);
                for (int i = 0; i < n; i++) Step(1f / 30f);
            }
        }

        public void ResetFieldNoPrewarm()
        {
            float pw = prewarmSeconds;
            prewarmSeconds = 0f;
            ResetField();
            prewarmSeconds = pw;
        }

        float Range(float a, float b) => a + (b - a) * (float)_rng.NextDouble();
        float NextInterval() => settings.rate <= 0.0001f ? float.PositiveInfinity : Range(0.4f, 1.6f) / settings.rate;

        static float Rand01(Leaf p)
        {
            uint x = p.rs; x ^= x << 13; x ^= x >> 17; x ^= x << 5; p.rs = x;
            return (x & 0xFFFFFF) / 16777216f;
        }

        /// <summary>Manual gust (panel / tests): a 1.5 s lift pulse on top of the wind plus one burst, ignoring the gap.</summary>
        public void TriggerGust()
        {
            _manualGust = 1.5f;
            Burst();
        }

        void Burst()
        {
            int n = settings.gustExtraMin + _rng.Next(settings.gustExtraMax - settings.gustExtraMin + 1);
            for (int i = 0; i < n; i++) { if (EmitOne()) EmittedBurst++; }
            BurstCount++;
            _lastBurst = SimTime;
        }

        /// <summary>Gust excess felt at art x: the shared wind's own gusts plus a manual pulse (0..about 1).</summary>
        public float GustAt(float artX)
        {
            float g = WindField.GustExcess(Wind, SimTime, artX);
            if (_manualGust > 0f) g += 0.9f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(_manualGust / 1.5f));
            return g;
        }

        public void Step(float dt)
        {
            // scripts recompiled during Play: Unity does not serialize System.Random or the per-particle dictionary and does not
            // call Awake / Start again, so rebuild the field once instead of throwing every frame
            if (_rng == null) { EnsureSystems(); ResetField(); return; }
            _sw.Restart();
            settings.Clamp();
            if (!LineupMode)
            {
                SimTime += dt;
                if (_manualGust > 0f) _manualGust = Mathf.Max(0f, _manualGust - dt);
                if (settings.enabled)
                {
                    if (float.IsInfinity(_nextEmit) && settings.rate > 0f) _nextEmit = SimTime + NextInterval();
                    while (SimTime >= _nextEmit) { EmitOne(); _nextEmit += NextInterval(); }
                    // burst on the rising edge of a gust peak (at least 60% of the configured gust), min gap apart
                    var w = Wind;
                    bool high = w.gust >= 0.2f && WindField.GustExcess(w, SimTime, ParticleArtLabPaths.ArtW * 0.5f) >= 0.6f * w.gust;
                    if (high && !_gustHigh && settings.rate > 0f && SimTime - _lastBurst >= settings.gustMinGap) Burst();
                    _gustHigh = high;
                }
                else _nextEmit = float.PositiveInfinity;
                foreach (var ps in systems) if (ps != null) ps.Simulate(dt, false, false, false);
            }
            Drive(LineupMode ? 0f : dt);
            _sw.Stop();
            LastStepMs = (float)_sw.Elapsed.TotalMilliseconds;
        }

        bool EmitOne()
        {
            settings.Sample(_rng, out int layer, out int k);
            Vector2 a;
            if (emitPoints != null && emitPoints.Length > 0) a = emitPoints[_rng.Next(emitPoints.Length)];
            else a = new Vector2(Range(0f, ParticleArtLabPaths.ArtW), -24f);
            float j = settings.emitJitter;
            var p = new Leaf
            {
                x = a.x + Range(-j, j), y = a.y + Range(-j, j),
                layer = layer, shape = k,
                fall = Range(settings.fallMin, settings.fallMax),
                rot = Range(0f, 360f),
                rotSpeed = (_rng.Next(2) == 0 ? -1f : 1f) * Range(0.4f, 1f),
                swayMul = Range(0.6f, 1.2f),
                swayFreq = Range(settings.swayFreqMin, settings.swayFreqMax),
                swayPhase = Range(0f, 2f * Mathf.PI),
                flipFreq = Range(0.3f, 0.9f),
                flipPhase = Range(0f, 2f * Mathf.PI),
                windMul = Range(0.8f, 1.2f),
                nextGlide = Range(settings.glideGapMin, settings.glideGapMax) * 0.6f,
                rs = (uint)_rng.Next(1, int.MaxValue),
            };
            // calm drift parameters from a hash of the leaf's own seed: no extra draws from _rng, so the same seed emits the
            // same leaves at the same times and places as before the v006 motion change (fair before / after comparison)
            uint h = p.rs * 2654435761u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            p.driftAmp = 0.5f + 0.5f * ((h & 0xFFFF) / 65535f);
            p.driftFreq = Mathf.Lerp(0.025f, 0.07f, ((h >> 16) & 0xFF) / 255f);
            p.driftPhase = 2f * Mathf.PI * ((h >> 24) / 255f);
            float band = settings.groundBand > 0f ? Range(-settings.groundBand, settings.groundBand) : 0f;
            p.landY = layer == Far ? farGroundY + band : layer == Near ? float.PositiveInfinity : groundY + band;
            if (k < 0) return false; // every shape of this layer is switched off
            Spawn(p);
            EmittedTotal++;
            EmittedByCell[layer * ParticleArtLabPaths.ShapeCount + k]++;
            return true;
        }

        void Spawn(Leaf p)
        {
            var ps = Sys(p.layer, p.shape);
            if (ps == null) return;
            float ws = LayerWorldSize(p.layer);
            uint seed = _nextSeed++;
            _leaves[seed] = p;
            var ep = new ParticleSystem.EmitParams
            {
                position = ParticleArtLabPaths.ArtToWorld(p.x, p.y),
                velocity = Vector3.zero,
                startLifetime = 120f,
                startSize3D = new Vector3(ws, ws, 1f),
                rotation = p.rot,
                startColor = new Color(1f, 1f, 1f, settings.fadeIn > 0f && !p.frozen ? 0f : settings.opacity),
                randomSeed = seed,
                applyShapeToPosition = false,
            };
            ps.Emit(ep, 1);
        }

        void Drive(float dt)
        {
            var wind = Wind;
            float t = SimTime, w = wind.speed;
            float killL = w > 0f ? -UpwindMargin : -DownwindMargin, killR = ParticleArtLabPaths.ArtW + (w < 0f ? UpwindMargin : DownwindMargin);
            float midPx = Mathf.Max(1f, settings.layerPx[Mid]);
            _seen.Clear();
            for (int i = 0; i < systems.Length; i++)
            {
                var ps = systems[i];
                if (ps == null) continue;
                int n = ps.particleCount;
                if (n == 0) continue;
                int layer = i / ParticleArtLabPaths.ShapeCount;
                float size = LayerWorldSize(layer), mul = layer == Far ? settings.farSpeed : layer == Near ? settings.nearSpeed : 1f;
                float ratio = settings.layerPx[layer] / midPx;
                float layerAlpha = layer == Far ? settings.farAlpha : 1f;
                float layerTint = settings.nightTint * (layer == Far ? settings.farTint : 1f);
                if (_buf.Length < n) _buf = new ParticleSystem.Particle[n * 2];
                n = ps.GetParticles(_buf, n);
                for (int j = 0; j < n; j++)
                {
                    ref var q = ref _buf[j];
                    if (!_leaves.TryGetValue(q.randomSeed, out var p)) { q.remainingLifetime = 0f; continue; }
                    _seen.Add(q.randomSeed);
                    float alpha = settings.opacity, sx = 1f, tint = 1f, swayX = 0f, tilt = 0f;
                    if (!p.frozen)
                    {
                        p.age += dt;
                        alpha *= layerAlpha; tint = layerTint;
                        if (settings.fadeIn > 0f) alpha *= Mathf.Clamp01(p.age / settings.fadeIn);
                    }
                    else if (frozenLayerLook) { alpha *= layerAlpha; tint = layerTint; }
                    if (!p.frozen && !p.landed)
                    {
                        // glide / drop state machine (per-leaf random stream, independent of iteration order)
                        if (dt > 0f)
                        {
                            if (p.mode == 0)
                            {
                                p.nextGlide -= dt;
                                if (p.nextGlide <= 0f && settings.glideDurMax > 0f)
                                {
                                    p.mode = 1;
                                    p.modeT = Mathf.Lerp(settings.glideDurMin, settings.glideDurMax, Rand01(p));
                                    // mostly downwind, sometimes against it
                                    float sign = Mathf.Approximately(w, 0f) ? (Rand01(p) < 0.5f ? -1f : 1f) : (Rand01(p) < 0.75f ? Mathf.Sign(w) : -Mathf.Sign(w));
                                    p.glideDir = sign;
                                }
                            }
                            else
                            {
                                p.modeT -= dt;
                                if (p.modeT <= 0f)
                                {
                                    if (p.mode == 1) { p.mode = 2; p.modeT = Mathf.Lerp(settings.dropDurMin, settings.dropDurMax, Rand01(p)); }
                                    else { p.mode = 0; p.nextGlide = Mathf.Lerp(settings.glideGapMin, settings.glideGapMax, Rand01(p)); }
                                }
                            }
                        }
                        float flipRate = p.mode == 2 ? 2.2f : p.mode == 1 ? 0.35f : 1f;
                        p.flipPhase += 2f * Mathf.PI * p.flipFreq * flipRate * dt;
                        p.swayPhase += 2f * Mathf.PI * p.swayFreq * (p.mode == 1 ? 0.3f : 1f) * dt;
                        // pendulum: slow at the ends of the swing (|sin| = 1), fastest through the middle
                        float fallMul = 1f - settings.flutter * Mathf.Abs(Mathf.Sin(p.swayPhase));
                        if (p.mode == 1) fallMul = settings.glideFallMul;
                        else if (p.mode == 2) fallMul = settings.dropFallMul;
                        float gust = WindField.GustExcess(wind, t, p.x);
                        if (_manualGust > 0f) gust += 0.9f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(_manualGust / 1.5f));
                        // gust lift with a per-leaf budget: a leaf rises at most liftMaxTime in a row, then only feels a fraction
                        // of the push for liftRest seconds, so gusts toss leaves up in short bursts and they still come down
                        float lift = settings.gustLift * gust * p.windMul;
                        if (p.liftCool > 0f) { lift *= settings.liftRestMul; p.liftCool -= dt; }
                        float vy = p.fall * fallMul - lift;
                        if (vy < 0f)
                        {
                            vy = Mathf.Max(vy, -settings.liftMaxUp);
                            p.liftT += dt;
                            if (p.liftT >= settings.liftMaxTime) { p.liftT = 0f; p.liftCool = settings.liftRest; }
                        }
                        else p.liftT = Mathf.Max(0f, p.liftT - dt);
                        float vx = WindField.Evaluate(wind, t, p.x) * settings.windFollow * p.windMul;
                        // sideways cap: hard clamp in round 5; v006 bends smoothly from driftKnee up to maxDrift so a strong gust
                        // still surges and lulls (round 5 sat flat on the cap, which is why gust looked like breeze)
                        float knee = settings.driftKnee, cap = settings.maxDrift, av = Mathf.Abs(vx);
                        if (knee >= cap || av <= knee) vx = Mathf.Clamp(vx, -cap, cap);
                        else vx = Mathf.Sign(vx) * (knee + (cap - knee) * (float)System.Math.Tanh((av - knee) / (cap - knee)));
                        // v006 gust push: a short sideways surge above the cap at strong gust peaks, picked up fast and released slowly
                        float pushTarget = 0f;
                        if (settings.gustPush > 0f && !Mathf.Approximately(w, 0f))
                            pushTarget = Mathf.Sign(w) * settings.gustPush * p.windMul * Mathf.Clamp01((gust - settings.gustPushFrom) / (1f - settings.gustPushFrom));
                        float tau = Mathf.Abs(pushTarget) > Mathf.Abs(p.gustVx) ? settings.gustAccel : settings.gustRelease;
                        p.gustVx = tau <= 0f ? pushTarget : p.gustVx + (pushTarget - p.gustVx) * Mathf.Min(1f, dt / tau);
                        vx += p.gustVx;
                        // v006 calm drift: slow, per-leaf amplitude / period / phase; only in calm air (fades out with the wind speed)
                        if (settings.idleDrift > 0f) vx += settings.idleDrift * Mathf.Clamp01(1f - Mathf.Abs(w) / settings.idleDriftWind) * p.driftAmp * Mathf.Sin(2f * Mathf.PI * p.driftFreq * p.age + p.driftPhase);
                        if (p.mode == 1) vx += p.glideDir * settings.glideSpeed;
                        p.x += vx * mul * dt;
                        p.y += vy * mul * dt;
                        p.rot += settings.rotSpeed * p.rotSpeed * (p.mode == 2 ? 1.8f : p.mode == 1 ? 0.25f : 1f) * (1f + 1.5f * gust) * mul * dt;
                        if (p.y >= p.landY)
                        {
                            p.y = p.landY;
                            p.landed = true;
                            LandedTotal++;
                            // mid rests then fades on the floor; far disappears quickly behind the floor's back edge
                            float life = layer == Far ? Mathf.Min(0.25f, settings.groundFade) : settings.groundStay + settings.groundFade;
                            p.restT = Mathf.Max(0.0001f, life);
                            q.remainingLifetime = p.restT;
                            q.startLifetime = p.restT;
                        }
                        else if (layer == Near && p.y > ParticleArtLabPaths.ArtH + 40f) { ExitedBottomTotal++; q.remainingLifetime = 0f; continue; }
                        else if (p.y < TopKill) { LiftedOutTotal++; q.remainingLifetime = 0f; continue; }
                    }
                    if (!p.frozen)
                    {
                        float c = Mathf.Cos(p.flipPhase);
                        sx = Mathf.Lerp(1f, Mathf.Max(0.15f, Mathf.Abs(c)), settings.flip);
                        tint *= c < 0f ? Mathf.Lerp(1f, 0.86f, settings.flip) : 1f;
                        swayX = settings.swayAmp * ratio * p.swayMul * Mathf.Sin(p.swayPhase); // phase stops on landing, so x and tilt hold
                        tilt = 28f * Mathf.Cos(p.swayPhase) * Mathf.Clamp01(settings.swayAmp / 20f);
                        if (!p.landed && p.mode == 1) tilt = Mathf.Lerp(tilt, -14f * p.glideDir, 0.7f);
                        if (p.landed)
                        {
                            float fade = layer == Far ? p.restT : Mathf.Max(0.0001f, settings.groundFade);
                            alpha *= Mathf.Clamp01(q.remainingLifetime / fade);
                        }
                    }
                    float dx = p.x + swayX;
                    p.drawX = dx; // drawn position incl. sway (tests: eye cover)
                    if (settings.faceFade && layer != Far && !p.frozen)
                    {
                        float d = Vector2.Distance(new Vector2(dx, p.y), faceCenterArt), r = settings.faceFadeRadius;
                        alpha *= Mathf.Lerp(settings.faceFadeMinAlpha, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f * r, r, d)));
                    }
                    if (dx < killL || dx > killR) { if (q.remainingLifetime > 0f && !p.landed) LeftScreenTotal++; q.remainingLifetime = 0f; continue; }
                    q.position = ParticleArtLabPaths.ArtToWorld(dx, p.y);
                    q.velocity = Vector3.zero;
                    q.rotation = p.frozen ? p.rot : p.rot + tilt;
                    q.startSize3D = new Vector3(size * sx, size, 1f);
                    q.startColor = new Color(tint, tint, tint, alpha);
                }
                ps.SetParticles(_buf, n);
            }
            if (_leaves.Count > _seen.Count)
            {
                var dead = new List<uint>();
                foreach (var kv in _leaves) if (!_seen.Contains(kv.Key)) dead.Add(kv.Key);
                foreach (var d in dead) _leaves.Remove(d);
            }
        }

        /// <summary>Static check: three rows (far / mid / near size) of the eight shapes, upright, approved colours.</summary>
        public void ShowLineup(float x0 = 420f, float spacing = 100f, float y0 = 60f, float rowGap = 60f)
        {
            ResetFieldNoPrewarm();
            LineupMode = true;
            for (int layer = 0; layer < LayerCount; layer++)
                for (int k = 0; k < ParticleArtLabPaths.ShapeCount; k++)
                    Spawn(new Leaf { x = x0 + spacing * k, y = y0 + rowGap * layer, shape = k, layer = layer, frozen = true, rot = 0f });
            Drive(0f);
        }

        /// <summary>Look tests only: swaps the sprite of every system (index = shape). Not serialized; reload the scene to restore.</summary>
        public void SetShapeSprites(Sprite[] sprites)
        {
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i] == null) continue;
                var tsa = systems[i].textureSheetAnimation;
                tsa.SetSprite(0, sprites[i % ParticleArtLabPaths.ShapeCount]);
            }
        }

        /// <summary>Places one frozen leaf (tests: occlusion, rotation).</summary>
        public void PlaceStatic(int shape, float xArt, float yArt, float rotDeg = 0f, int layer = Mid)
        {
            LineupMode = true;
            Spawn(new Leaf { x = xArt, y = yArt, shape = Mathf.Clamp(shape, 0, 7), frozen = true, rot = rotDeg, layer = Mathf.Clamp(layer, Far, Near) });
            Drive(0f);
        }

        public void SetFrozenRotation(float rotDeg)
        {
            foreach (var p in _leaves.Values) if (p.frozen) p.rot = rotDeg;
            Drive(0f);
        }

        public struct LeafInfo { public uint id; public int layer, shape, mode; public float age, alpha, tint, landY; public bool landed; public Vector2 art, drawn; }

        /// <summary>Live leaves with layer, shape, state and the colour sent to the renderer (tests).</summary>
        public List<LeafInfo> Inspect()
        {
            var list = new List<LeafInfo>();
            for (int i = 0; i < systems.Length; i++)
            {
                var ps = systems[i];
                if (ps == null || ps.particleCount == 0) continue;
                if (_buf.Length < ps.particleCount) _buf = new ParticleSystem.Particle[ps.particleCount * 2];
                int n = ps.GetParticles(_buf);
                for (int j = 0; j < n; j++)
                {
                    if (!_leaves.TryGetValue(_buf[j].randomSeed, out var p)) continue;
                    var c = _buf[j].startColor;
                    list.Add(new LeafInfo { id = _buf[j].randomSeed, layer = p.layer, shape = p.shape, mode = p.mode, age = p.age, alpha = c.a / 255f, tint = c.r / 255f, landY = p.landY, landed = p.landed, art = new Vector2(p.x, p.y), drawn = new Vector2(p.drawX != 0f ? p.drawX : p.x, p.y) });
                }
            }
            return list;
        }

        public void SetRenderersEnabled(bool on)
        {
            foreach (var ps in systems) if (ps != null) ps.GetComponent<ParticleSystemRenderer>().enabled = on;
        }
    }
}
