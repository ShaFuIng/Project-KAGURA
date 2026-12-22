using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// ENV-01 sakura petals for zone E. One Unity ParticleSystem per approved shape and depth layer (3 x 8 children, each a
    /// single Texture Sheet Animation sprite), so every petal keeps the shape it was born with and a single shape can be
    /// shown on demand. Layers: far (small, slow, dim, behind the character), mid (the tree petals; round 1 had only this)
    /// and near (large, fast, in front of gate_front, rare). The systems never auto-play: Step(dt) ages them (Simulate),
    /// emits (tree: canopy blossom pixels or the three round-1 anchors; ambient: top edge + upwind side; near) and drives
    /// position, rotation, flip squash, fade-in and ground fade per particle, so the motion is deterministic for a fixed seed
    /// and frame-rate independent. Normal alpha blending (Sprite-Lit-Default), colour only ever multiplied down (night tint,
    /// back face, far layer): no emission / additive / trails / glow.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class SakuraPetalField : MonoBehaviour
    {
        public const int SortFront = 50, SortBehind = 5, SortFar = 5, SortNear = 110; // character 10, gate_back -100, gate_front 100
        public const int Far = 0, Mid = 1, Near = 2, LayerCount = 3;
        public const int SystemCount = LayerCount * ParticleArtLabPaths.ShapeCount;
        const float FarVanish = 0.25f, UpwindMargin = 80f, DownwindMargin = 48f;

        public Camera cam;
        public Sprite[] shapes = new Sprite[ParticleArtLabPaths.ShapeCount];
        public Material material;
        [Tooltip("Index = layer * 8 + shape (far 0-7, mid 8-15, near 16-23).")]
        public ParticleSystem[] systems = new ParticleSystem[SystemCount];
        [Tooltip("Blossom pixels of the approved gate_back (art px), filled by the builder. Empty = fall back to the three anchors.")]
        public Vector2[] canopyPoints = new Vector2[0];
        public SakuraLabSettings settings = new SakuraLabSettings();
        [Tooltip("Seconds simulated instantly on Reset so the scene starts populated (0 = start empty).")]
        public float prewarmSeconds = 20f;
        [Header("Zone layout (defaults = zone E torii v005)")]
        [Tooltip("Sorting orders. E: gate_back -100, character 10, gate_front 100. C: back 0, character 10, front 20.")]
        public int sortFar = SortFar, sortMid = SortFront, sortBehind = SortBehind, sortNear = SortNear;
        [Tooltip("Feet line where mid petals land, and the back edge of the floor where far petals vanish (art px).")]
        public float groundY = ParticleArtLabPaths.GroundY, farGroundY = ParticleArtLabPaths.PlatformBackY;
        [Tooltip("When false, only Step() advances the simulation (tests / recordings).")]
        public bool autoStep = true;
        public bool paused;
        [Tooltip("Tests: frozen (PlaceStatic) petals also get their layer's opacity and tint, to judge the real far-layer look.")]
        public bool frozenLayerLook;
        [Tooltip("Tests: record every spawn in SpawnLog (x, y art px, z = layer, w = 0 tree / 1 ambient / 2 near).")]
        public bool logSpawns;
        public readonly List<Vector4> SpawnLog = new List<Vector4>();

        sealed class Petal
        {
            public float x, y, fall, rot, rotSpeed, driftMul, swayFreq, swayPhase, flipFreq, flipPhase, windMul;
            public bool landed, frozen;
            public int shape, layer = Mid;
            public float age, landY = ParticleArtLabPaths.GroundY, fadeDur;
        }

        readonly Dictionary<uint, Petal> _petals = new Dictionary<uint, Petal>();
        readonly HashSet<uint> _seen = new HashSet<uint>();
        ParticleSystem.Particle[] _buf = new ParticleSystem.Particle[256];
        System.Random _rng, _rng2; // _rng = tree petals (same sequence as round 1); _rng2 = layers, landing band
        uint _nextSeed = 1;
        float _nextEmit, _nextAmbient, _nextNear;
        readonly Stopwatch _sw = new Stopwatch();

        public float SimTime { get; private set; }
        public int EmittedTotal { get; private set; }
        public int LandedTotal { get; private set; }
        /// <summary>Petals recycled after drifting off the left/right edge.</summary>
        public int LeftScreenTotal { get; private set; }
        /// <summary>Near petals that fell out of the bottom of the frame.</summary>
        public int ExitedBottomTotal { get; private set; }
        public int EmittedTree { get; private set; }
        public int EmittedAmbient { get; private set; }
        public int EmittedNear { get; private set; }
        public float LastStepMs { get; private set; }
        public bool LineupMode { get; private set; }

        public int AliveCount
        {
            get { int n = 0; foreach (var s in systems) if (s != null) n += s.particleCount; return n; }
        }

        public int AliveInLayer(int layer)
        {
            int n = 0;
            for (int k = 0; k < ParticleArtLabPaths.ShapeCount; k++) { var s = Sys(layer, k); if (s != null) n += s.particleCount; }
            return n;
        }

        ParticleSystem Sys(int layer, int shape) => systems[layer * ParticleArtLabPaths.ShapeCount + shape];

        float Ortho => cam != null ? cam.orthographicSize : 1.53f;

        /// <summary>World edge length of the mid-layer particle square for the current display size (camera-based).</summary>
        public float WorldSize => ParticleArtLabPaths.WorldSizeForScreenPx(settings.displayPx, Ortho);

        public float LayerPx(int layer) => layer == Far ? settings.farPx : layer == Near ? settings.nearPx : settings.displayPx;
        public float LayerWorldSize(int layer) => ParticleArtLabPaths.WorldSizeForScreenPx(LayerPx(layer), Ortho);

        void Awake()
        {
            EnsureSystems();
        }

        void Start() => ResetField();

        void Update()
        {
            if (autoStep && !paused) Step(Mathf.Min(Time.deltaTime, 0.1f));
        }

        /// <summary>Creates / configures the 24 child systems (idempotent: finds existing children by name, never adds a second set).</summary>
        public void EnsureSystems()
        {
            if (systems == null || systems.Length != SystemCount)
            {
                var old = systems;
                systems = new ParticleSystem[SystemCount];
                if (old != null && old.Length == ParticleArtLabPaths.ShapeCount) // round-1 scene: those eight are the mid layer
                    for (int k = 0; k < old.Length; k++) systems[Mid * ParticleArtLabPaths.ShapeCount + k] = old[k];
            }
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

        /// <summary>Mid keeps the round-1 names so the old eight children are reused.</summary>
        public static string ChildName(int layer, int k) =>
            layer == Mid ? $"Sakura_env01_shape{k + 1:00}" : $"Sakura_env01_{(layer == Far ? "far" : "near")}_shape{k + 1:00}";

        void Configure(ParticleSystem ps, Sprite sprite)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;      // keeps the timeline running for Simulate(); emission module is off anyway
            main.duration = 10f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 120f;
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            main.startSize3D = true;
            main.startRotation3D = false;
            main.startColor = Color.white;
            main.maxParticles = 512;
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

        public int SortingFor(int layer) => layer == Far ? sortFar : layer == Near ? sortNear : settings.behindCharacter ? sortBehind : sortMid;

        public void ApplySorting()
        {
            for (int i = 0; i < systems.Length; i++)
                if (systems[i] != null) systems[i].GetComponent<ParticleSystemRenderer>().sortingOrder = SortingFor(i / ParticleArtLabPaths.ShapeCount);
        }

        /// <summary>Clears every petal and restarts from the seed (optionally prewarmed). Never creates extra emitters.</summary>
        public void ResetField()
        {
            foreach (var ps in systems) if (ps != null) ps.Clear(false);
            _petals.Clear();
            _rng = new System.Random(settings.seed);
            _rng2 = new System.Random(unchecked(settings.seed * 31 + 7));
            _nextSeed = 1;
            SimTime = 0f;
            EmittedTotal = EmittedTree = EmittedAmbient = EmittedNear = 0;
            LandedTotal = 0;
            LeftScreenTotal = 0;
            ExitedBottomTotal = 0;
            SpawnLog.Clear();
            LineupMode = false;
            _nextEmit = NextInterval();
            _nextAmbient = NextInterval2(settings.ambientRate);
            _nextNear = NextInterval2(settings.nearRate);
            ApplySorting();
            if (prewarmSeconds > 0f)
            {
                int n = Mathf.RoundToInt(prewarmSeconds * 30f);
                for (int i = 0; i < n; i++) Step(1f / 30f);
            }
        }

        float Range(float a, float b) => a + (b - a) * (float)_rng.NextDouble();

        float NextInterval() => settings.emitRate <= 0.0001f ? float.PositiveInfinity : Range(0.4f, 1.6f) / settings.emitRate;

        float Range2(float a, float b) => a + (b - a) * (float)_rng2.NextDouble();

        float NextInterval2(float rate) => rate <= 0.0001f ? float.PositiveInfinity : Range2(0.4f, 1.6f) / rate;

        /// <summary>Advance by dt seconds (pause = simply not calling this).</summary>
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
                if (settings.enabled)
                {
                    if (float.IsInfinity(_nextEmit) && settings.emitRate > 0f) _nextEmit = SimTime + NextInterval();
                    while (SimTime >= _nextEmit) { EmitOne(); _nextEmit += NextInterval(); }
                    if (float.IsInfinity(_nextAmbient) && settings.ambientRate > 0f) _nextAmbient = SimTime + NextInterval2(settings.ambientRate);
                    while (SimTime >= _nextAmbient) { EmitAmbient(_rng2.NextDouble() < settings.ambientFarShare ? Far : Mid); _nextAmbient += NextInterval2(settings.ambientRate); }
                    if (float.IsInfinity(_nextNear) && settings.nearRate > 0f) _nextNear = SimTime + NextInterval2(settings.nearRate);
                    while (SimTime >= _nextNear) { EmitAmbient(Near); _nextNear += NextInterval2(settings.nearRate); }
                }
                else _nextEmit = _nextAmbient = _nextNear = float.PositiveInfinity;
                foreach (var ps in systems) if (ps != null) ps.Simulate(dt, false, false, false);
            }
            Drive(LineupMode ? 0f : dt);
            _sw.Stop();
            LastStepMs = (float)_sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>Tree petal (mid layer): round 1 = anchor ±jitter; round 2 = a random canopy blossom pixel ±3 px.</summary>
        void EmitOne()
        {
            Vector2 a; float j;
            bool canopy = settings.emitMode == 1 && canopyPoints != null && canopyPoints.Length > 0;
            if (canopy) { a = canopyPoints[_rng.Next(canopyPoints.Length)]; j = Mathf.Min(settings.emitJitter, ParticleArtLabPaths.CanopyGrid * 0.5f); }
            else { a = ParticleArtLabPaths.EmitAnchors[_rng.Next(ParticleArtLabPaths.EmitAnchors.Length)]; j = settings.emitJitter; }
            var p = new Petal
            {
                x = a.x + Range(-j, j),
                y = a.y + Range(-j, j),
                fall = Range(settings.fallMin, settings.fallMax),
                rot = Range(0f, 360f),
                rotSpeed = (_rng.Next(2) == 0 ? -1f : 1f) * Range(0.4f, 1f),
                driftMul = Range(0.6f, 1.2f),
                swayFreq = Range(0.25f, 0.6f),
                swayPhase = Range(0f, 2f * Mathf.PI),
                flipFreq = Range(0.35f, 1.1f),
                flipPhase = Range(0f, 2f * Mathf.PI),
                windMul = Range(0.8f, 1.2f),
                shape = settings.shape >= 0 ? settings.shape : _rng.Next(ParticleArtLabPaths.ShapeCount),
            };
            p.landY = groundY + (settings.groundBand > 0f ? Range2(-settings.groundBand, settings.groundBand) : 0f);
            Spawn(p);
            if (logSpawns) SpawnLog.Add(new Vector4(p.x, p.y, Mid, 0));
            EmittedTotal++; EmittedTree++;
        }

        /// <summary>Ambient (far / mid) or near petal entering from the top edge or the upwind side.</summary>
        void EmitAmbient(int layer)
        {
            float w = settings.wind.speed, side = Mathf.Approximately(w, 0f) ? 0f : 0.8f * Mathf.Abs(w) / (Mathf.Abs(w) + 70f);
            float x, y, top = layer == Near ? -40f : -24f;
            if (_rng2.NextDouble() < side) { x = w < 0f ? ParticleArtLabPaths.ArtW + 40f : -40f; y = Range2(top, 560f); }
            else { x = Range2(-40f, ParticleArtLabPaths.ArtW + 40f); y = top; }
            var p = new Petal
            {
                x = x, y = y, layer = layer,
                fall = Range2(settings.fallMin, settings.fallMax),
                rot = Range2(0f, 360f),
                rotSpeed = (_rng2.Next(2) == 0 ? -1f : 1f) * Range2(0.4f, 1f),
                driftMul = Range2(0.6f, 1.2f),
                swayFreq = Range2(0.25f, 0.6f),
                swayPhase = Range2(0f, 2f * Mathf.PI),
                flipFreq = Range2(0.35f, 1.1f),
                flipPhase = Range2(0f, 2f * Mathf.PI),
                windMul = Range2(0.8f, 1.2f),
                shape = settings.shape >= 0 ? settings.shape : _rng2.Next(ParticleArtLabPaths.ShapeCount),
            };
            float band = settings.groundBand > 0f ? Range2(-settings.groundBand, settings.groundBand) : 0f;
            p.landY = layer == Far ? farGroundY + band : layer == Near ? float.PositiveInfinity : groundY + band;
            Spawn(p);
            if (logSpawns) SpawnLog.Add(new Vector4(p.x, p.y, layer, layer == Near ? 2 : 1));
            EmittedTotal++;
            if (layer == Near) EmittedNear++; else EmittedAmbient++;
        }

        float SpeedMul(int layer) => layer == Far ? settings.farSpeed : layer == Near ? settings.nearSpeed : 1f;

        void Spawn(Petal p)
        {
            var ps = Sys(p.layer, p.shape);
            if (ps == null) return;
            float ws = LayerWorldSize(p.layer);
            uint seed = _nextSeed++;
            _petals[seed] = p;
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
            float t = SimTime, w = settings.wind.speed;
            float killL = w > 0f ? -UpwindMargin : -DownwindMargin, killR = ParticleArtLabPaths.ArtW + (w < 0f ? UpwindMargin : DownwindMargin);
            _seen.Clear();
            for (int k = 0; k < systems.Length; k++)
            {
                var ps = systems[k];
                if (ps == null) continue;
                int layer = k / ParticleArtLabPaths.ShapeCount;
                float size = LayerWorldSize(layer), mul = SpeedMul(layer), ratio = LayerPx(layer) / Mathf.Max(1f, settings.displayPx);
                float layerAlpha = layer == Far ? settings.farAlpha : 1f;
                float layerTint = settings.nightTint * (layer == Far ? settings.farTint : 1f);
                int n = ps.particleCount;
                if (n == 0) continue;
                if (_buf.Length < n) _buf = new ParticleSystem.Particle[n * 2];
                n = ps.GetParticles(_buf, n);
                for (int i = 0; i < n; i++)
                {
                    ref var q = ref _buf[i];
                    if (!_petals.TryGetValue(q.randomSeed, out var p)) { q.remainingLifetime = 0f; continue; }
                    _seen.Add(q.randomSeed);
                    float alpha = settings.opacity, sx = 1f, tint = 1f;
                    if (!p.frozen) { p.age += dt; alpha *= layerAlpha; tint = layerTint; if (settings.fadeIn > 0f) alpha *= Mathf.Clamp01(p.age / settings.fadeIn); }
                    else if (frozenLayerLook) { alpha *= layerAlpha; tint = layerTint; }
                    float swayX = 0f, tilt = 0f;
                    if (p.frozen)
                    {
                        // lineup: flat, upright, full size
                    }
                    else if (!p.landed)
                    {
                        p.flipPhase += 2f * Mathf.PI * p.flipFreq * dt;
                        p.swayPhase += 2f * Mathf.PI * p.swayFreq * dt;
                        float c = Mathf.Cos(p.flipPhase);
                        // broad face down => a little more drag, edge-on => falls a little faster
                        float drag = 1f - 0.3f * settings.flip * (Mathf.Abs(c) - 0.5f);
                        p.x += WindField.Evaluate(settings.wind, t, p.x) * p.windMul * mul * dt;
                        p.y += p.fall * drag * mul * dt;
                        p.rot += settings.rotSpeed * p.rotSpeed * mul * dt;
                        if (p.y >= p.landY)
                        {
                            // mid lands and fades on the platform; far vanishes behind the platform's back edge
                            p.y = p.landY;
                            p.landed = true;
                            LandedTotal++;
                            p.fadeDur = Mathf.Max(0.0001f, layer == Far ? Mathf.Min(FarVanish, settings.groundFade) : settings.groundFade);
                            q.remainingLifetime = p.fadeDur;
                            q.startLifetime = p.fadeDur;
                        }
                        else if (layer == Near && p.y > ParticleArtLabPaths.ArtH + 40f) { ExitedBottomTotal++; q.remainingLifetime = 0f; continue; }
                    }
                    if (!p.frozen)
                    {
                        float c = Mathf.Cos(p.flipPhase);
                        sx = Mathf.Lerp(1f, Mathf.Max(0.15f, Mathf.Abs(c)), settings.flip);
                        tint *= c < 0f ? Mathf.Lerp(1f, 0.86f, settings.flip) : 1f; // back face slightly darker, never brighter
                        swayX = settings.drift * ratio * p.driftMul * Mathf.Sin(p.swayPhase);
                        tilt = 18f * Mathf.Cos(p.swayPhase) * Mathf.Clamp01(settings.drift / 20f);
                        if (p.landed) alpha *= Mathf.Clamp01(q.remainingLifetime / Mathf.Max(0.0001f, p.fadeDur));
                    }
                    float dx = p.x + swayX;
                    if (dx < killL || dx > killR) { if (q.remainingLifetime > 0f && !p.landed) LeftScreenTotal++; q.remainingLifetime = 0f; continue; }
                    q.position = ParticleArtLabPaths.ArtToWorld(dx, p.y);
                    q.velocity = Vector3.zero;
                    q.rotation = p.frozen ? p.rot : p.rot + tilt;
                    q.startSize3D = new Vector3(size * sx, size, 1f);
                    q.startColor = new Color(tint, tint, tint, alpha);
                }
                ps.SetParticles(_buf, n);
            }
            if (_petals.Count > _seen.Count)
            {
                var dead = new List<uint>();
                foreach (var kv in _petals) if (!_seen.Contains(kv.Key)) dead.Add(kv.Key);
                foreach (var d in dead) _petals.Remove(d);
            }
        }

        /// <summary>Static check: the eight shapes side by side, upright, no flip, at the current display size.</summary>
        public void ShowLineup(float yArt = 60f, float x0 = 420f, float spacing = 100f)
        {
            ResetFieldNoPrewarm();
            LineupMode = true;
            for (int k = 0; k < ParticleArtLabPaths.ShapeCount; k++)
                Spawn(new Petal { x = x0 + spacing * k, y = yArt, shape = k, frozen = true, rot = 0f });
            Drive(0f);
        }

        /// <summary>Places one frozen petal (tests: occlusion checks).</summary>
        public void PlaceStatic(int shape, float xArt, float yArt, float rotDeg = 0f, int layer = Mid)
        {
            LineupMode = true;
            Spawn(new Petal { x = xArt, y = yArt, shape = Mathf.Clamp(shape, 0, 7), frozen = true, rot = rotDeg, layer = Mathf.Clamp(layer, Far, Near) });
            Drive(0f);
        }

        public void ResetFieldNoPrewarm()
        {
            float pw = prewarmSeconds;
            prewarmSeconds = 0f;
            ResetField();
            prewarmSeconds = pw;
        }

        /// <summary>Rotates every frozen petal to rotDeg (tests: rotation shimmer).</summary>
        public void SetFrozenRotation(float rotDeg)
        {
            foreach (var p in _petals.Values) if (p.frozen) p.rot = rotDeg;
            Drive(0f);
        }

        /// <summary>Current art-space positions of live petals, all layers or one (tests: face overlap, drift statistics).</summary>
        public List<Vector2> PetalArtPositions(int layer = -1)
        {
            var list = new List<Vector2>();
            for (int i = 0; i < systems.Length; i++)
            {
                var ps = systems[i];
                if (layer >= 0 && i / ParticleArtLabPaths.ShapeCount != layer) continue;
                if (ps == null || ps.particleCount == 0) continue;
                if (_buf.Length < ps.particleCount) _buf = new ParticleSystem.Particle[ps.particleCount * 2];
                int n = ps.GetParticles(_buf);
                for (int j = 0; j < n; j++) list.Add(ParticleArtLabPaths.WorldToArt(_buf[j].position));
            }
            return list;
        }

        public struct PetalInfo { public int layer, shape; public float age, alpha, tint, landY; public bool landed; public Vector2 art; }

        /// <summary>Live petals with their layer, age and the colour actually sent to the renderer (tests: fade-in, tint, landing band).</summary>
        public List<PetalInfo> Inspect()
        {
            var list = new List<PetalInfo>();
            for (int i = 0; i < systems.Length; i++)
            {
                var ps = systems[i];
                if (ps == null || ps.particleCount == 0) continue;
                if (_buf.Length < ps.particleCount) _buf = new ParticleSystem.Particle[ps.particleCount * 2];
                int n = ps.GetParticles(_buf);
                for (int j = 0; j < n; j++)
                {
                    if (!_petals.TryGetValue(_buf[j].randomSeed, out var p)) continue;
                    var c = _buf[j].startColor;
                    list.Add(new PetalInfo { layer = p.layer, shape = p.shape, age = p.age, alpha = c.a / 255f, tint = c.r / 255f, landY = p.landY, landed = p.landed, art = ParticleArtLabPaths.WorldToArt(_buf[j].position) });
                }
            }
            return list;
        }

        public void SetRenderersEnabled(bool on)
        {
            foreach (var ps in systems) if (ps != null) ps.GetComponent<ParticleSystemRenderer>().enabled = on;
        }

        public int CountWithShape(int k)
        {
            int n = 0;
            for (int l = 0; l < LayerCount; l++) { var s = Sys(l, k); if (s != null) n += s.particleCount; }
            return n;
        }
    }
}
