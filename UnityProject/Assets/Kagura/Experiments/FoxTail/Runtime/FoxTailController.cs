using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kagura.Experiments.HiFiIdle;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

namespace Kagura.Experiments.FoxTail
{
    /// <summary>
    /// Fox tail phase 1 (isolated experiment). Same scene, switchable:
    ///   Legacy   : the current HiFi Idle exactly as before (F01, its mask, C-lite tassels as the user set them).
    ///   No tail  : approved tail-less body_clean_v001 with the same body deformation (tail pixels handed to the
    ///              surrounding parts), expressions, blink, breath, head/shoulders, single-mesh tassels.
    ///   Tail 06  : body + the main tail (default).
    ///   Custom   : any tails on/off.     All 9 : stress test, provisional arrangement.
    /// Every tail is its own CPU-deformed mesh (FoxTailDeformer) with its own transform, order, swing, speed, phase and
    /// tip delay. One HiFiIdleController drives everything (time, pause, effect fade, breath, pelvis follow).
    /// Designed for more layers later (sleeves, twintails, clothes): a layer = texture + guide + settings.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class FoxTailController : MonoBehaviour
    {
        public HiFiIdleController controller;
        public HiFiIdleView view;
        public HiFiIdleExpressionController expression;
        public HiFiIdleCliteController clite;
        public SpriteRenderer legacyBody, legacyTassels;
        public SpriteRenderer body;
        public Texture bodyMask, bodyWeights;
        public TextAsset rigJson;
        public Texture2D[] tailTextures = new Texture2D[FoxTailPaths.TailCount];
        [Tooltip("Straight approved art of the curled Idle tails (null where none): drawn while out of Idle.")]
        public Texture2D[] sourceTextures = new Texture2D[FoxTailPaths.TailCount];
        [Tooltip("Baked nine-tail v005 motion (KFT5 bytes).")]
        public TextAsset bakedMotion;
        [Tooltip("Baked nine-tail v007 motion (KFT5 bytes, six breaths).")]
        public TextAsset bakedMotionV007;
        public Material tailMaterial;
        public Transform characterRoot;

        public FoxViewMode mode = FoxViewMode.MainTail;
        [Tooltip("0 = off; 1..9 = show only this tail.")] public int solo;
        public FoxTailGlobal global = new FoxTailGlobal();
        public TailSettings[] tails = new TailSettings[FoxTailPaths.TailCount];
        public bool usePreset = true;
        public bool showPanel = true;
        public int seed = 7;
        [Tooltip("Show/hide fade (s).")] public float fadeSeconds = 0.2f;
        [Tooltip("Parameter smoothing (1/s) so slider changes, Reset and mode switches never jump.")] public float smoothing = 8f;

        public FoxTailRig Rig { get; private set; }
        public FoxTailDeformer[] Deformers { get; private set; }
        /// <summary>Source-art meshes of the curled tails (null where none).</summary>
        public FoxTailDeformer[] SourceDeformers { get; private set; }
        readonly float[] _srcK = new float[FoxTailPaths.TailCount];
        /// <summary>The mesh that shows tail i now (source art once it is out of Idle).</summary>
        public FoxTailDeformer VisibleDeformer(int i) => SourceDeformers != null && SourceDeformers[i] != null && _srcK[i] >= 0.5f ? SourceDeformers[i] : Deformers[i];
        public float SourceBlend(int i) => _srcK[i];
        public float LastDeformMs { get; private set; }
        public float Time01 => _time;
        public int ActiveFlicks { get; private set; }
        public event Action Changed;

        public static string PresetPathOverride;
        public static string PosesPathOverride;
        public static string PosesPath => PosesPathOverride ?? (Application.isEditor
            ? Path.Combine(Application.dataPath, "Kagura/Experiments/FoxTail/Presets/fox_tail_poses.json")
            : Path.Combine(Application.persistentDataPath, "fox_tail_poses.json"));
        /// <summary>Poses A / B in use (file, or the default when there is none).</summary>
        public FoxTailPoses Poses { get; private set; }
        public static string PresetPath => PresetPathOverride ?? (Application.isEditor
            ? Path.Combine(Application.dataPath, "Kagura/Experiments/FoxTail/Presets/fox_tail_preset.json")
            : Path.Combine(Application.persistentDataPath, "fox_tail_preset.json"));

        // smoothed state
        TailSettings[] _cur;
        FoxTailGlobal _gcur;
        float[] _theta, _alpha, _flickT0, _flickSign;
        float _sharedTheta, _phaseLock, _time, _nextFlick, _ensK = -1f;
        // ensemble: breath history (for the delayed / lagged samples) and per-frame fan geometry
        const int Hist = 256;
        readonly float[] _histT = new float[Hist], _histB = new float[Hist];
        int _histN, _histHead;
        readonly Vector2[] _ensTip = new Vector2[FoxTailPaths.TailCount], _ensDpos = new Vector2[FoxTailPaths.TailCount];
        readonly float[] _ensDelay = new float[FoxTailPaths.TailCount], _ensOuter = new float[FoxTailPaths.TailCount],
                         _ensRel = new float[FoxTailPaths.TailCount];
        Vector2 _ensHub;
        readonly float[] _phiLegacy = new float[FoxTailDeformer.GuideSamples + 1];
        public const float EnsembleProfile = 1.4f;
        float[] _phi = new float[FoxTailDeformer.GuideSamples + 1];
        // pose transitions: per tail the bend (rad, screen-CCW like phi) now / from / to, start and length of the change
        float[][] _poseNow, _poseFrom, _poseTo;
        readonly float[] _poseStart = new float[FoxTailPaths.TailCount], _poseDur = new float[FoxTailPaths.TailCount];
        float _poseClock;
        readonly Vector2[] _pOffNow = new Vector2[FoxTailPaths.TailCount], _pOffFrom = new Vector2[FoxTailPaths.TailCount], _pOffTo = new Vector2[FoxTailPaths.TailCount];
        readonly float[] _pAngNow = new float[FoxTailPaths.TailCount], _pAngFrom = new float[FoxTailPaths.TailCount], _pAngTo = new float[FoxTailPaths.TailCount];
        /// <summary>Hang offset / angle of tail i now (Idle layout + the pose's change).</summary>
        public Vector2 OffsetNow(int i) => _cur[i].offset + _pOffNow[i];
        public float AngleNow(int i) => _cur[i].angle + _pAngNow[i];
        readonly Vector2[] _posedGuide = new Vector2[FoxTailDeformer.GuideSamples + 1];
        public FoxTailPose Pose { get; private set; }
        /// <summary>True while any tail is still changing pose.</summary>
        public bool PoseMoving { get; private set; }
        System.Random _rng;
        bool _subscribed, _cliteWasOn, _cliteForcedOff;
        MaterialPropertyBlock _mpb;
        static readonly int IntensityId = Shader.PropertyToID("_KgIntensity");
        static readonly int ClipId = Shader.PropertyToID("_KgClip");
        static readonly int DebugId = Shader.PropertyToID("_KgDebug");
        static readonly int MaskId = Shader.PropertyToID("_KgMask");
        static readonly int WeightsId = Shader.PropertyToID("_KgWeights");

        public static TailSettings DefaultTail(int n)
        {
            // Provisional defaults (arrangement not decided). Main tail closest to the body; phases spread by the golden ratio.
            return new TailSettings
            {
                visible = n == FoxTailPaths.MainTail,
                order = n == FoxTailPaths.MainTail ? 9 : (n < FoxTailPaths.MainTail ? n : n - 1), // distinct, all behind the body (10)
                amplitude = n == FoxTailPaths.MainTail ? 6f : 7f,
                speed = 0.28f * (1f + 0.08f * Mathf.Sin(n * 1.7f)),
                phase = Mathf.Repeat(n * 0.618034f, 1f),
                tipDelay = 0.22f,
                scale = 1f,
            };
        }

        public static TailSettings[] DefaultTails()
        {
            var t = new TailSettings[FoxTailPaths.TailCount];
            for (int i = 0; i < t.Length; i++) t[i] = DefaultTail(i + 1);
            return t;
        }

        void Awake() => EnsureInitialised();

        void OnEnable()
        {
            EnsureInitialised();
            if (controller != null && !_subscribed) { controller.BeforeSimulate += Advance; _subscribed = true; }
        }

        void OnDisable()
        {
            if (controller != null && _subscribed) { controller.BeforeSimulate -= Advance; _subscribed = false; }
        }

        public void EnsureInitialised()
        {
            if (Rig != null || rigJson == null) return;
            Rig = JsonUtility.FromJson<FoxTailRig>(rigJson.text);
            if (tails == null || tails.Length != FoxTailPaths.TailCount || tails[0] == null) tails = DefaultTails();
            bool loaded = usePreset && LoadPreset();
            if (IdleLayoutRig)
            {
                // the Idle layout's depth order comes from the art (manifest z); presets saved before 2026-12-17 carried
                // order 5 for every tail (all equal -> undefined overlap), so restore it when the orders are not distinct
                NormalizeIdleOrders();
                if (!loaded && mode == FoxViewMode.AllNine) ApplyFanLayout();
            }
            if (IdleLayoutRig) LoadPoses();
            _rng = new System.Random(seed);
            _cur = new TailSettings[FoxTailPaths.TailCount];
            for (int i = 0; i < _cur.Length; i++) _cur[i] = tails[i].Clone();
            _gcur = global.Clone();
            _theta = new float[FoxTailPaths.TailCount];
            _alpha = new float[FoxTailPaths.TailCount];
            _flickT0 = new float[FoxTailPaths.TailCount];
            _flickSign = new float[FoxTailPaths.TailCount];
            for (int i = 0; i < _flickT0.Length; i++) _flickT0[i] = -100f;
            _nextFlick = global.activeIntervalSec;
            Deformers = new FoxTailDeformer[FoxTailPaths.TailCount];
            SourceDeformers = new FoxTailDeformer[FoxTailPaths.TailCount];
            _slot5 = null; _slot7 = null;
            for (int i = 0; i < FoxTailPaths.TailCount; i++)
            {
                var def = Rig.Get(i + 1);
                if (def == null || tailTextures[i] == null) continue;
                var go = new GameObject($"Tail_{i + 1:00}");
                go.transform.SetParent(characterRoot != null ? characterRoot : transform, false);
                var d = go.AddComponent<FoxTailDeformer>();
                d.Init(def, tailTextures[i], tailMaterial);
                Deformers[i] = d;
                if (def.HasSource && sourceTextures != null && i < sourceTextures.Length && sourceTextures[i] != null)
                {
                    var sg = new GameObject($"Tail_{i + 1:00}_src");
                    sg.transform.SetParent(characterRoot != null ? characterRoot : transform, false);
                    sg.transform.localPosition = new Vector3(0f, 0f, 0.01f);   // just behind the Idle art (same sorting order)
                    var sd = sg.AddComponent<FoxTailDeformer>();
                    sd.Init(def.SourceDef(), sourceTextures[i], tailMaterial);
                    SourceDeformers[i] = sd;
                }
                _alpha[i] = IsVisible(i) ? 1f : 0f;
            }
        }

        void Start() => ApplyMode(true);

        // ---------------- nine tails v005 / v007 (baked) ----------------
        /// <summary>One baked motion paired with the meshes.</summary>
        public sealed class BakedSlot
        {
            public string name; public FoxTailBakedMotion motion; public int[][] map; public Vector2[][] buf; public int[] tip;
            public bool ok; public string status = "not loaded";
        }
        BakedSlot _slot5, _slot7;
        float _v5Time;
        /// <summary>Breath cycles counted from here are v007's breath 0 (recordings that warm the body up first).</summary>
        public double v007CycleOrigin;
        public float V5Time => _v5Time;
        public BakedSlot Slot5 => _slot5 ??= LoadSlot("v005", bakedMotion);
        public BakedSlot Slot7 => _slot7 ??= LoadSlot("v007", bakedMotionV007);
        /// <summary>The slot driving the tails now (null = the guide deformation): Idle pose, no 06 experiment, v007 before v005.</summary>
        public BakedSlot ActiveSlot
        {
            get
            {
                if (global.tail06Natural || Pose != FoxTailPose.Idle || PoseMoving || Deformers == null || !IdleLayoutRig) return null;
                if (global.nineV007 && Slot7.ok) return _slot7;
                if (global.nineV005 && !global.nineV007 && Slot5.ok) return _slot5;
                return null;
            }
        }
        public bool BakedActive => ActiveSlot != null;
        public string BakedStatus => ActiveSlot?.status ?? (global.nineV007 ? Slot7.status : Slot5.status);
        public FoxTailBakedMotion Baked => ActiveSlot?.motion;
        public int[] BakedMap(int i) => ActiveSlot?.map?[i];
        public int BakedTipIndex(int i) => ActiveSlot?.tip[i] ?? -1;

        /// <summary>v007 sample time (s): (whole breaths since the origin mod 6 + phase) x period, on the body's own breath clock.</summary>
        public float V007Time()
        {
            var m = _slot7?.motion; if (m == null) return 0f;
            double c = (controller != null ? controller.BreathCycles : _v5Time / 3.75) - v007CycleOrigin;
            if (c < 0d) c = 0d;
            double whole = Math.Floor(c), phase = c - whole;
            int breaths = 6; double per = m.LoopSeconds / breaths;
            return (float)(((whole % breaths) + phase) * per);
        }

        BakedSlot LoadSlot(string name, TextAsset asset)
        {
            var sl = new BakedSlot { name = name };
            if (asset == null) { sl.status = name + ": no bake asset"; return sl; }
            if (Deformers == null || !IdleLayoutRig) { sl.status = name + ": rig not ready"; return sl; }
            try
            {
                var m = FoxTailBakedMotion.Load(asset.bytes);
                sl.motion = m; sl.map = new int[FoxTailPaths.TailCount][]; sl.buf = new Vector2[FoxTailPaths.TailCount][]; sl.tip = new int[FoxTailPaths.TailCount];
                for (int i = 0; i < FoxTailPaths.TailCount; i++)
                {
                    var t = m.Tails[i]; var d = Deformers[i];
                    if (t == null || d == null) throw new InvalidDataException($"tail {i + 1:00} missing");
                    if (t.verts != d.VertexCount) throw new InvalidDataException($"tail {i + 1:00}: bake has {t.verts} vertices, mesh {d.VertexCount}");
                    var index = new Dictionary<long, int>();
                    var rest = d.RestPx;
                    for (int v = 0; v < rest.Length; v++) index[(long)Mathf.RoundToInt(rest[v].x * 4f) * 100000 + Mathf.RoundToInt(rest[v].y * 4f)] = v;
                    var map = new int[t.verts];
                    var tipRest = d.Guide[FoxTailDeformer.GuideSamples]; float best = float.MaxValue;
                    for (int k = 0; k < t.verts; k++)
                    {
                        long key = (long)Mathf.RoundToInt(t.uvPx[k].x * 4f) * 100000 + Mathf.RoundToInt(t.uvPx[k].y * 4f);
                        if (!index.TryGetValue(key, out map[k])) throw new InvalidDataException($"tail {i + 1:00}: baked vertex ({t.uvPx[k].x},{t.uvPx[k].y}) not in the mesh");
                        float dd = (t.uvPx[k] - tipRest).sqrMagnitude; if (dd < best) { best = dd; sl.tip[i] = k; }
                    }
                    sl.map[i] = map; sl.buf[i] = new Vector2[t.verts];
                }
                sl.ok = true;
                sl.status = $"{name} bake: {m.Frames} frames @ {m.Fps} Hz, loop {m.LoopStartSeconds:0.##}-{m.LoopStartSeconds + m.LoopSeconds:0.##} s";
            }
            catch (Exception e) { sl.status = name + " bake unusable: " + e.Message; Debug.LogWarning("[KAGURA][FoxTail] " + sl.status); }
            return sl;
        }

        /// <summary>Advance only the v005 clock (body / pelvis stay): technical comparisons.</summary>
        public void AdvanceBakedOnly(float dt) { if (dt > 0f) _v5Time += dt; }

        /// <summary>Visible = what the mode / per-tail flags / solo ask for (before the fade).</summary>
        public bool IsVisible(int i)
        {
            if (mode == FoxViewMode.Legacy || mode == FoxViewMode.NoTail) return false;
            if (solo > 0) return i == solo - 1;
            return mode switch
            {
                FoxViewMode.MainTail => i == FoxTailPaths.MainTail - 1,
                FoxViewMode.AllNine => true,
                _ => tails[i].visible,
            };
        }

        public void SetMode(FoxViewMode m)
        {
            EnsureInitialised();
            mode = m;
            if (m == FoxViewMode.AllNine && !_fanApplied && Rig != null) ApplyFanLayout();
            ApplyMode(false);
            Changed?.Invoke();
        }

        /// <summary>
        /// Provisional nine-tail fan (candidate A, 2026-12-16; NOT a decided arrangement): tip directions spread evenly
        /// from left-down (tail 06, unchanged) over the top to right-down, each tail taking the slot nearest its drawn
        /// direction; hanging points spread along the back of the pelvis; centre tails deepest. Only offset / angle /
        /// order change, every value stays adjustable. Applied the first time All 9 is opened after a Reset all.
        /// </summary>
        public static readonly (int n, Vector2 hang, float angle, int order)[] Fan9 =
        {
            (6, new Vector2(610, 552), 0f, 9), (8, new Vector2(605, 565), -28f, 6), (3, new Vector2(612, 562), -21f, 4),
            (1, new Vector2(620, 559), -32f, 2), (7, new Vector2(627, 556), 1f, 1), (2, new Vector2(634, 559), -6f, 3),
            (4, new Vector2(642, 562), -5f, 5), (9, new Vector2(649, 565), -12f, 7), (5, new Vector2(656, 568), 26f, 8),
        };
        bool _fanApplied;

        /// <summary>Idle layout: depth order from the art when the saved orders are not distinct (presets before 2026-12-17 had 5 for all).</summary>
        public void NormalizeIdleOrders()
        {
            if (!IdleLayoutRig || tails == null) return;
            if (tails.Select(t => t.order).Distinct().Count() < tails.Length)
                foreach (var t in Rig.tails) tails[t.n - 1].order = t.order;
        }

        public bool IdleLayoutRig => Rig != null && Rig.source != null && Rig.source.StartsWith("idle_v003");

        public void ApplyFanLayout()
        {
            EnsureInitialised();
            if (IdleLayoutRig)
            {
                // approved collapsed Idle (tail_poses_v003): every PNG is already drawn in place; no offset / angle
                foreach (var t in Rig.tails) { var s = tails[t.n - 1]; s.offset = t.layoutOffset; s.angle = t.layoutAngle; s.scale = 1f; s.order = t.order; }
                _fanApplied = true;
                Changed?.Invoke();
                return;
            }
            foreach (var f in Fan9)
            {
                var t = tails[f.n - 1];
                t.offset = f.hang - Rig.Get(f.n).defaultHang; t.angle = f.angle; t.order = f.order;
            }
            _fanApplied = true;
            Changed?.Invoke();
        }

        void ApplyMode(bool initial)
        {
            bool legacy = mode == FoxViewMode.Legacy;
            // The tail-less body already contains the tassels: the C-lite layers (drawn over the 8-tail inpainted base)
            // must not be stacked on it, so they are switched off in the new modes and restored for Legacy.
            if (clite != null && clite.Available)
            {
                if (!legacy)
                {
                    if (!_cliteForcedOff) { _cliteWasOn = clite.settings.layersOn; _cliteForcedOff = true; }
                    if (clite.settings.layersOn) clite.SetLayers(false);
                }
                else if (_cliteForcedOff) { _cliteForcedOff = false; if (_cliteWasOn) clite.SetLayers(true); }
            }
            if (body != null) body.enabled = !legacy;
        }

        /// <summary>Called by the HiFi controller with the scaled dt (0 when paused) before the body simulation steps.</summary>
        void Advance(float dt)
        {
            if (_cur == null || dt <= 0f) return;
            _time += dt;
            _poseClock += dt;
            _v5Time += dt;
            if (global.tail06Natural) StepNatural(dt);
            // breath history for the ensemble's delayed samples
            _histT[_histHead] = _time; _histB[_histHead] = controller != null ? controller.Breath : 0f;
            _histHead = (_histHead + 1) % Hist; _histN = Mathf.Min(_histN + 1, Hist);
            float baseHz = _cur[FoxTailPaths.MainTail - 1].speed;
            _sharedTheta += 2f * Mathf.PI * baseHz * _gcur.masterSpeed * dt;
            for (int i = 0; i < _theta.Length; i++)
                _theta[i] += 2f * Mathf.PI * _cur[i].speed * _gcur.masterSpeed * dt;
            // occasional active flick: one (sometimes two) visible tails at a time
            ActiveFlicks = 0;
            for (int i = 0; i < _flickT0.Length; i++) if (_time - _flickT0[i] < FlickSeconds) ActiveFlicks++;
            if (global.activeMoves && !global.ensemble && _time >= _nextFlick)
            {
                int want = _rng.NextDouble() < 0.3 ? 2 : 1;
                for (int tries = 0; tries < 12 && want > 0 && ActiveFlicks < 2; tries++)
                {
                    int i = _rng.Next(FoxTailPaths.TailCount);
                    if (!IsVisible(i) || _time - _flickT0[i] < FlickSeconds) continue;
                    _flickT0[i] = _time; _flickSign[i] = _rng.NextDouble() < 0.5 ? -1f : 1f; want--; ActiveFlicks++;
                }
                _nextFlick = _time + global.activeIntervalSec * (0.7f + 0.6f * (float)_rng.NextDouble());
            }
        }

        /// <summary>Settings / visibility follow their targets smoothly (also while the idle is paused).</summary>
        void SmoothStep(float dt)
        {
            if (_cur == null || dt <= 0f) return;
            float k = 1f - Mathf.Exp(-smoothing * dt);
            for (int i = 0; i < _cur.Length; i++) SmoothTail(_cur[i], tails[i], k);
            SmoothGlobal(k);
            _phaseLock = Mathf.MoveTowards(_phaseLock, global.inPhase ? 1f : 0f, dt / 0.6f);
            if (_ensK < 0f) _ensK = global.ensemble ? 1f : 0f;
            _ensK = Mathf.MoveTowards(_ensK, global.ensemble ? 1f : 0f, dt / 0.8f);
            for (int i = 0; i < _alpha.Length; i++)
                _alpha[i] = Mathf.MoveTowards(_alpha[i], IsVisible(i) ? 1f : 0f, dt / Mathf.Max(0.01f, fadeSeconds));
        }

        public const float FlickSeconds = 1.4f;

        static void SmoothTail(TailSettings c, TailSettings t, float k)
        {
            c.offset = Vector2.Lerp(c.offset, t.offset, k);
            c.angle = Mathf.LerpAngle(c.angle, t.angle, k);
            c.scale = Mathf.Lerp(c.scale, t.scale, k);
            c.order = t.order;
            c.visible = t.visible;
            c.amplitude = Mathf.Lerp(c.amplitude, t.amplitude, k);
            c.speed = Mathf.Lerp(c.speed, t.speed, k);
            c.phase = c.phase + Mathf.DeltaAngle(c.phase * 360f, t.phase * 360f) / 360f * k;
            c.tipDelay = Mathf.Lerp(c.tipDelay, t.tipDelay, k);
        }

        void SmoothGlobal(float k)
        {
            _gcur.masterAmplitude = Mathf.Lerp(_gcur.masterAmplitude, global.masterAmplitude, k);
            _gcur.masterSpeed = Mathf.Lerp(_gcur.masterSpeed, global.masterSpeed, k);
            _gcur.breathFollow = Mathf.Lerp(_gcur.breathFollow, global.breathFollow, k);
            _gcur.ensembleSwayDeg = Mathf.Lerp(_gcur.ensembleSwayDeg, global.ensembleSwayDeg, k);
            _gcur.ensembleGustDeg = Mathf.Lerp(_gcur.ensembleGustDeg, global.ensembleGustDeg, k);
            _gcur.ensembleFan = Mathf.Lerp(_gcur.ensembleFan, global.ensembleFan, k);
            _gcur.ensembleSpreadDelay = Mathf.Lerp(_gcur.ensembleSpreadDelay, global.ensembleSpreadDelay, k);
            _gcur.ensembleTipLag = Mathf.Lerp(_gcur.ensembleTipLag, global.ensembleTipLag, k);
            _gcur.ensembleIndividual = Mathf.Lerp(_gcur.ensembleIndividual, global.ensembleIndividual, k);
            _gcur.windFollow = Mathf.Lerp(_gcur.windFollow, global.windFollow, k);
            _gcur.activeAmplitude = Mathf.Lerp(_gcur.activeAmplitude, global.activeAmplitude, k);
            _gcur.rootFollow = Mathf.Lerp(_gcur.rootFollow, global.rootFollow, k);
        }

        /// <summary>Snap the smoothed state to the targets (tests, captures).</summary>
        public void SnapToTargets()
        {
            EnsureInitialised();
            for (int i = 0; i < _cur.Length; i++) _cur[i] = tails[i].Clone();
            _gcur = global.Clone();
            _phaseLock = global.inPhase ? 1f : 0f;
            _ensK = global.ensemble ? 1f : 0f;
            for (int i = 0; i < _alpha.Length; i++) _alpha[i] = IsVisible(i) ? 1f : 0f;
        }

        /// <summary>Restart the tail clocks (keeps settings) — like HiFiIdleController.RestartMotion.</summary>
        public void RestartMotion()
        {
            EnsureInitialised();
            _time = 0f; _sharedTheta = 0f; _nextFlick = global.activeIntervalSec;
            for (int i = 0; i < _theta.Length; i++) { _theta[i] = 0f; _flickT0[i] = -100f; }
            _rng = new System.Random(seed);
            _histN = 0; _histHead = 0;
            ResetNatural();
            _v5Time = 0f;
        }

        // ---------------- poses Idle / A / B ----------------
        public bool HasPoses => Rig != null && Rig.tails.Count > 0 && Rig.tails.TrueForAll(t => t.poseRot != null && t.poseRot.Length == 3);

        void EnsurePoseArrays()
        {
            if (_poseNow != null) return;
            int n = FoxTailPaths.TailCount, S = FoxTailDeformer.GuideSamples + 1;
            _poseNow = new float[n][]; _poseFrom = new float[n][]; _poseTo = new float[n][];
            for (int i = 0; i < n; i++) { _poseNow[i] = new float[S]; _poseFrom[i] = new float[S]; _poseTo[i] = new float[S]; }
        }

        /// <summary>Bend (rad, screen-CCW) that turns the Idle art of tail i into pose p, per guide sample.
        /// curl: the Idle curl theta_I(s) = axis + rot + bend_I min(s, span)/span is opened by (1 - curl) keeping the tip
        /// direction; bend: an even extra bend along the arc. The whole-tail angle / offset are applied by the deformer.</summary>
        public void PoseBend(int i, FoxTailPose p, float[] outPhi)
        {
            var def = Rig.Get(i + 1); var d = Deformers[i]; var e = Poses?.Get(p, i + 1);
            int N = FoxTailDeformer.GuideSamples;
            for (int s = 0; s <= N; s++)
            {
                if (def?.poseRot == null || d == null || e == null) { outPhi[s] = 0f; continue; }
                float sp = d.GuideLength * d.GuideU[s];
                float span = Mathf.Max(1f, def.poseSpan);
                float m = Mathf.Min(sp, span) / span;
                float openImg = (1f - Mathf.Clamp01(e.curl)) * def.poseBend[0] * (1f - m);   // image space (clockwise)
                // the whole-tail turn goes in as an even bend of every segment (= a turn about the root), so it also
                // runs from the root out to the tip during a change instead of swinging the tail rigidly
                float turn = Mathf.DeltaAngle(tails[i].angle, e.angle);
                outPhi[s] = (-openImg + turn + e.bend * s / N) * Mathf.Deg2Rad;
            }
        }

        void PoseLayout(int i, FoxTailPose p, out Vector2 off, out float ang)
        {
            var e = Poses?.Get(p, i + 1);
            if (e == null) { off = Vector2.zero; ang = 0f; return; }
            off = e.offset - tails[i].offset; ang = 0f;   // the turn is part of PoseBend
        }

        /// <summary>Default A / B = Codex tail_poses_v003 (rig pose targets incl. the 07 override) on the Idle layout.</summary>
        public static FoxTailPoses DefaultPoses(FoxTailRig rig)
        {
            var ps = new FoxTailPoses { about = "Fox tail poses A / B (FoxTailPoseTail: offset px, angle deg CCW, curl 1 = Idle curl .. 0 = straight, bend deg). " +
                                                 "Default = Codex tail_poses_v003 with 07 fanned left. Edit in the fox panel (pose A / B) or here." };
            var a = new List<FoxTailPoseTail>(); var b = new List<FoxTailPoseTail>();
            foreach (var t in rig.tails.OrderBy(x => x.n))
            {
                if (t.poseRot == null || t.poseRot.Length != 3) continue;
                bool curled = Mathf.Abs(t.poseBend[0]) > 1e-3f;
                for (int k = 1; k <= 2; k++)
                {
                    float curl = curled && Mathf.Abs(t.poseBend[k]) < 1e-3f ? 0f : 1f;
                    float turnImg = t.poseRot[k] - t.poseRot[0] - (curled && curl == 0f ? t.poseBend[0] : 0f);   // image clockwise
                    var e = new FoxTailPoseTail { n = t.n, offset = t.layoutOffset, angle = Mathf.Round((t.layoutAngle - turnImg) * 100f) / 100f, curl = curl, bend = 0f };
                    (k == 1 ? a : b).Add(e);
                }
            }
            ps.A = a.ToArray(); ps.B = b.ToArray();
            return ps;
        }

        public void LoadPoses()
        {
            var def = DefaultPoses(Rig);
            if (File.Exists(PosesPath))
            {
                try
                {
                    var f = JsonUtility.FromJson<FoxTailPoses>(File.ReadAllText(PosesPath));
                    // a tail missing in the file keeps its default
                    foreach (var p in new[] { FoxTailPose.A, FoxTailPose.B })
                    {
                        var arr = def.Get(p);
                        for (int k = 0; k < arr.Length; k++) { var fe = f?.Get(p, arr[k].n); if (fe != null) arr[k] = fe; }
                    }
                    if (!string.IsNullOrEmpty(f?.about)) def.about = f.about;
                }
                catch (Exception e) { Debug.LogWarning("[KAGURA][FoxTail] poses unreadable, defaults used: " + e.Message); }
            }
            Poses = def;
            if (_poseNow != null && Pose != FoxTailPose.Idle) SetPose(Pose, true);
        }

        public void SavePoses()
        {
            if (Poses == null) return;
            var dir = Path.GetDirectoryName(PosesPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(PosesPath, JsonUtility.ToJson(Poses, true));
            Debug.Log("[KAGURA][FoxTail] poses saved: " + PosesPath);
        }

        public void ResetPoses() { Poses = DefaultPoses(Rig); if (Pose != FoxTailPose.Idle) SetPose(Pose, true); Changed?.Invoke(); }

        /// <summary>A pose value changed while the tails stand in that pose: show it at once.</summary>
        public void PoseEdited(int i)
        {
            if (_poseNow == null || Pose == FoxTailPose.Idle) return;
            PoseBend(i, Pose, _poseTo[i]); PoseLayout(i, Pose, out _pOffTo[i], out _pAngTo[i]);
            if (PoseMoving) return;                                     // the running change now ends there
            System.Array.Copy(_poseTo[i], _poseNow[i], _poseTo[i].Length); _pOffNow[i] = _pOffTo[i]; _pAngNow[i] = _pAngTo[i];
        }

        /// <summary>Start a change to pose p from wherever the tails are now (also mid-change). Snap = no motion.</summary>
        public void SetPose(FoxTailPose p, bool snap = false)
        {
            EnsureInitialised();
            if (!HasPoses) return;
            EnsurePoseArrays();
            Pose = p;
            int n = FoxTailPaths.TailCount, N = FoxTailDeformer.GuideSamples;
            var path = new float[n];
            for (int i = 0; i < n; i++)
            {
                System.Array.Copy(_poseNow[i], _poseFrom[i], N + 1);
                PoseBend(i, p, _poseTo[i]);
                _pOffFrom[i] = _pOffNow[i]; _pAngFrom[i] = _pAngNow[i];
                PoseLayout(i, p, out _pOffTo[i], out _pAngTo[i]);
                // how far the tip travels ~ arc length x mean turn along it + the whole-tail move (only for the timing)
                float L = Deformers[i] != null ? Deformers[i].GuideLength : 0f;
                float sum = 0f; for (int s = 0; s <= N; s++) sum += Mathf.Abs(_poseTo[i][s] - _poseFrom[i][s]);
                path[i] = L * sum / (N + 1) + (_pOffTo[i] - _pOffFrom[i]).magnitude;
                if (snap) { System.Array.Copy(_poseTo[i], _poseNow[i], N + 1); _pOffNow[i] = _pOffTo[i]; _pAngNow[i] = _pAngTo[i]; }
            }
            var moving = path.Where(x => x > 0.5f).OrderBy(x => x).ToArray();
            float med = moving.Length > 0 ? moving[moving.Length / 2] : 1f;
            UpdateEnsembleGeometry();
            float spread = 0.3f; for (int i = 0; i < n; i++) spread = Mathf.Max(spread, Mathf.Abs(_ensRel[i]));
            _poseClock = 0f;
            for (int i = 0; i < n; i++)
            {
                _poseStart[i] = global.poseFanDelay * Mathf.Abs(_ensRel[i]) / spread;     // fan centre first
                _poseDur[i] = global.poseSeconds * Mathf.Clamp(1f + global.posePathTiming * (path[i] / Mathf.Max(med, 1f) - 1f), 0.8f, 1.35f);
                if (snap) { _poseDur[i] = 0f; _srcK[i] = p != FoxTailPose.Idle ? 1f : 0f; }
            }
            PoseMoving = !snap;
            Changed?.Invoke();
        }

        static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        /// <summary>Smoothstep with a small overshoot o that settles back at 1.</summary>
        public static float EaseBack(float x, float o) { x = Mathf.Clamp01(x); return Ease(x) + o * Mathf.Sin(Mathf.PI * x) * x * x; }

        void StepPose()
        {
            if (_poseNow == null || !PoseMoving) return;
            int N = FoxTailDeformer.GuideSamples; bool any = false;
            float lag = Mathf.Clamp(global.poseTipLag, 0f, 0.9f);
            for (int i = 0; i < _poseNow.Length; i++)
            {
                float x = _poseDur[i] > 0f ? (_poseClock - _poseStart[i]) / _poseDur[i] : 1f;
                if (x < 1f) any = true;
                float w0 = x >= 1f ? 1f : EaseBack(x / (1f - lag), 0f);          // the root (whole-tail move) leads
                _pOffNow[i] = _pOffFrom[i] + (_pOffTo[i] - _pOffFrom[i]) * w0;
                _pAngNow[i] = _pAngFrom[i] + (_pAngTo[i] - _pAngFrom[i]) * w0;
                for (int s = 0; s <= N; s++)
                {
                    float q = (float)s / N;
                    float w = x >= 1f ? 1f : EaseBack((x - lag * q) / (1f - lag), global.poseOvershoot * q);
                    _poseNow[i][s] = _poseFrom[i][s] + (_poseTo[i][s] - _poseFrom[i][s]) * w;
                }
            }
            if (!any)
            {
                PoseMoving = false;
                for (int i = 0; i < _poseNow.Length; i++) { System.Array.Copy(_poseTo[i], _poseNow[i], N + 1); _pOffNow[i] = _pOffTo[i]; _pAngNow[i] = _pAngTo[i]; }
            }
        }

        /// <summary>Pose bend of tail i now (rad per guide sample; null = Idle).</summary>
        public float[] PoseNow(int i) => _poseNow?[i];

        void LateUpdate() => Refresh(UnityEngine.Time.deltaTime);

        /// <summary>Body block + tail deformation for this frame (LateUpdate; tests call it right before a render).</summary>
        public void Refresh(float smoothDt)
        {
            EnsureInitialised();
            if (Rig == null) return;
            bool legacy = mode == FoxViewMode.Legacy;
            // The HiFi compare view "Original" shows the untouched F01 (with its old tails): new layers step aside.
            bool original = view != null && view.Mode == CompareMode.Original;
            // HiFiIdleView (order 100) re-enables the legacy renderers every Apply; hide them after it in the new modes.
            if (!legacy && clite != null && clite.Available && clite.settings.layersOn) ApplyMode(false); // something switched them back on
            if (!legacy)
            {
                if (legacyBody != null) legacyBody.enabled = false;
                if (legacyTassels != null) legacyTassels.enabled = false;
            }
            if (body != null)
            {
                body.enabled = !legacy && !original;
                WriteBodyBlock();
            }
            SmoothStep(smoothDt);
            var sw = Stopwatch.StartNew();
            StepPose();
            float wantSrc = Pose != FoxTailPose.Idle || PoseMoving ? 1f : 0f;
            for (int i = 0; i < _srcK.Length; i++) _srcK[i] = Mathf.MoveTowards(_srcK[i], wantSrc, smoothDt / SourceSwapSeconds);
            UpdateEnsembleGeometry();
            for (int i = 0; i < Deformers.Length; i++) DeformTail(i, original);
            LastDeformMs = (float)sw.Elapsed.TotalMilliseconds;
        }

        void WriteBodyBlock()
        {
            _mpb ??= new MaterialPropertyBlock();
            body.GetPropertyBlock(_mpb);
            if (bodyMask != null) { _mpb.SetTexture(MaskId, bodyMask); _mpb.SetTexture(WeightsId, bodyWeights); }
            _mpb.SetFloat(IntensityId, controller != null ? controller.Intensity : 0f);
            var vm = view != null ? view.Mode : CompareMode.Animated;
            _mpb.SetVector(ClipId, vm == CompareMode.Split && view != null ? new Vector4(view.SplitWorldX, 1f, 0f, 0f) : Vector4.zero);
            _mpb.SetFloat(DebugId, vm == CompareMode.MotionHeat ? 1f : vm == CompareMode.Regions ? 2f : 0f);
            if (expression != null) expression.WriteBlock(_mpb, true);
            body.SetPropertyBlock(_mpb);
        }

        // ---------------- ensemble idle ----------------
        static Vector2 RotCcw(Vector2 v, float a)
        {
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(c * v.x + s * v.y, -s * v.x + c * v.y); // same convention as FoxTailDeformer (screen CCW, y down)
        }

        /// <summary>Rest geometry of the visible tails in character px: tip, hub, fan angle, and the tip motion per radian of bend.</summary>
        void UpdateEnsembleGeometry()
        {
            int n = 0; _ensHub = Vector2.zero;
            for (int i = 0; i < Deformers.Length; i++)
            {
                var d = Deformers[i];
                if (d == null || _alpha[i] <= 0f || d.Guide == null) continue;
                var c = _cur[i]; var def = Rig.Get(i + 1);
                var origin = def.defaultHang + OffsetNow(i); float ua = AngleNow(i) * Mathf.Deg2Rad;
                int N = FoxTailDeformer.GuideSamples;
                var pg = PosedGuide(i);
                Vector2 P(int s) => origin + RotCcw((pg[s] - def.pivot) * c.scale, ua);
                var tip = P(N); _ensTip[i] = tip;
                // tip motion per radian when the tangent turns by w(u) = u^p along the arc (small-angle sum over segments)
                Vector2 dp = Vector2.zero; float wPrev = 0f;
                for (int s = 1; s <= N; s++)
                {
                    float w = Mathf.Pow((float)s / N, EnsembleProfile);
                    var r = tip - P(s - 1);
                    dp += (w - wPrev) * new Vector2(r.y, -r.x);
                    wPrev = w;
                }
                _ensDpos[i] = dp;
                _ensHub += origin; n++;
            }
            if (n == 0) return;
            _ensHub /= n;
            float sx = 0f, sy = 0f;
            for (int i = 0; i < Deformers.Length; i++)
            {
                if (Deformers[i] == null || _alpha[i] <= 0f) continue;
                var r = _ensTip[i] - _ensHub; float a = Mathf.Atan2(r.y, r.x); sx += Mathf.Cos(a); sy += Mathf.Sin(a);
            }
            float ac = Mathf.Atan2(sy, sx), spread = 0.3f;
            for (int i = 0; i < Deformers.Length; i++)
            {
                if (Deformers[i] == null || _alpha[i] <= 0f) continue;
                var r = _ensTip[i] - _ensHub;
                _ensRel[i] = Mathf.DeltaAngle(ac * Mathf.Rad2Deg, Mathf.Atan2(r.y, r.x) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                spread = Mathf.Max(spread, Mathf.Abs(_ensRel[i]));
            }
            for (int i = 0; i < Deformers.Length; i++)
            {
                float q = Mathf.Abs(_ensRel[i]) / spread;
                _ensDelay[i] = _gcur.ensembleSpreadDelay * q;
                _ensOuter[i] = 0.6f + 0.4f * q;
            }
        }

        /// <summary>Rest guide of tail i bent into its current pose (PNG px). Shared buffer: use before the next call.</summary>
        Vector2[] PosedGuide(int i)
        {
            var g = Deformers[i].Guide; var p = _poseNow?[i];
            if (p == null) return g;
            _posedGuide[0] = g[0];
            for (int s = 0; s < g.Length - 1; s++) _posedGuide[s + 1] = _posedGuide[s] + RotCcw(g[s + 1] - g[s], 0.5f * (p[s] + p[s + 1]));
            return _posedGuide;
        }

        float BreathAt(float t)
        {
            if (_histN == 0) return controller != null ? controller.Breath : 0f;
            int newest = (_histHead - 1 + Hist) % Hist;
            if (t >= _histT[newest]) return _histB[newest];
            for (int k = 1; k < _histN; k++)
            {
                int a = (newest - k + Hist) % Hist, b = (a + 1) % Hist;
                if (_histT[a] <= t) return Mathf.Lerp(_histB[a], _histB[b], Mathf.InverseLerp(_histT[a], _histT[b], t));
            }
            return _histB[(newest - _histN + 1 + Hist) % Hist];
        }

        float LoopSeconds => controller != null ? HiFiIdleSimulation.LoopSeconds(controller.settings) : 15f;
        float SwayAt(float t) { float T = LoopSeconds; return Mathf.Sin(2f * Mathf.PI * 2f * t / T) + 0.25f * Mathf.Sin(2f * Mathf.PI * 5f * t / T + 1f); }
        float GustAt(float t)
        {
            float T = LoopSeconds;
            return 0.6f * Mathf.Sin(2f * Mathf.PI * t / T + 0.4f) + 0.35f * Mathf.Sin(2f * Mathf.PI * 3f * t / T + 1.3f) + 0.2f * Mathf.Sin(2f * Mathf.PI * 7f * t / T + 2.1f);
        }

        /// <summary>Tip bend (rad) of tail i at time t: the fan's shared turn about the hub, projected on what the bend can do.</summary>
        public float EnsembleAlpha(int i, float t)
        {
            var dp = _ensDpos[i]; float dd = Vector2.Dot(dp, dp);
            if (dd < 1e-6f) return 0f;
            float td = t - _ensDelay[i];
            float wind = controller != null ? controller.settings.wind : 0.5f;
            float gain = 1f + _gcur.ensembleIndividual * (2f * Mathf.Repeat((i + 1) * 0.618034f, 1f) - 1f);
            float omega = (_gcur.ensembleSwayDeg * Mathf.Deg2Rad * SwayAt(td)
                           + _gcur.ensembleGustDeg * Mathf.Deg2Rad * (wind / 0.5f) * _ensOuter[i] * GustAt(td)
                           + _gcur.ensembleFan * BreathAt(td) * _ensRel[i]) * gain;
            var r = _ensTip[i] - _ensHub;
            var want = omega * new Vector2(r.y, -r.x);                  // small turn of the tip about the hub
            return Vector2.Dot(want, dp) / dd;
        }

        /// <summary>Bend angle along the arc for tail i at the current time (radians, length GuideSamples+1).</summary>
        public float[] ComputeBend(int i, float[] phi)
        {
            if (global.tail06Natural)
            {
                // experiment: 06 swings on its own nodes, the other eight keep their Idle shape (no ensemble / fan / air)
                int NS = FoxTailDeformer.GuideSamples;
                for (int s = 0; s <= NS; s++)
                {
                    float x = (float)s / NS * NatNodes; int kn = Mathf.Min(NatNodes - 1, (int)x);
                    float a = i == FoxTailPaths.MainTail - 1 ? Mathf.Lerp(_natA[kn], _natA[kn + 1], x - kn) : 0f;
                    phi[s] = a + (_poseNow != null ? _poseNow[i][s] : 0f);
                }
                return phi;
            }
            ComputeBendLegacy(i, _ensK >= 1f ? null : _phiLegacy);
            float k = Mathf.Clamp01(_ensK);
            float intensity = controller != null ? controller.Intensity : 1f;
            float amp = _gcur.masterAmplitude;
            int N = FoxTailDeformer.GuideSamples;
            for (int s = 0; s <= N; s++)
            {
                float u = (float)s / N;
                float ens = k > 0f ? EnsembleAlpha(i, _time - _gcur.ensembleTipLag * u) * Mathf.Pow(u, EnsembleProfile) * amp * intensity : 0f;
                float leg = k < 1f ? _phiLegacy[s] : 0f;
                phi[s] = Mathf.Lerp(leg, ens, k) + (_poseNow != null ? _poseNow[i][s] : 0f);
            }
            return phi;
        }

        /// <summary>Phase-1 independent swing (each tail its own speed / phase, own wind noise, occasional flicks).</summary>
        public float[] ComputeBendLegacy(int i, float[] phi)
        {
            if (phi == null) return null;
            var c = _cur[i];
            float intensity = controller != null ? controller.Intensity : 1f;
            float breath = controller != null ? controller.Breath : 0f;
            float wind = controller != null ? controller.settings.wind : 0.5f;
            float noise = (Mathf.PerlinNoise(_time * 0.15f, 13.7f * (i + 1)) - 0.5f) * 2f;
            float flickAge = _time - _flickT0[i];
            float env = flickAge >= 0f && flickAge < FlickSeconds ? Mathf.Sin(Mathf.PI * flickAge / FlickSeconds) : 0f;
            env *= env;
            float amp = c.amplitude * _gcur.masterAmplitude * Mathf.Deg2Rad;
            float lockK = _phaseLock;
            var m = _cur[FoxTailPaths.MainTail - 1];
            int N = FoxTailDeformer.GuideSamples;
            for (int s = 0; s <= N; s++)
            {
                float u = (float)s / N;
                float own = Mathf.Sin(_theta[i] + 2f * Mathf.PI * (c.phase - c.tipDelay * u));
                float shared = Mathf.Sin(_sharedTheta + 2f * Mathf.PI * (0f - m.tipDelay * u));
                float wave = Mathf.Lerp(own, shared, lockK);
                float a = amp * Mathf.Pow(u, 1.6f) * wave;                                          // C-shaped swing
                a += _gcur.breathFollow * 2.5f * Mathf.Deg2Rad * Mathf.Pow(u, 1.3f) * (breath - 0.5f) * 2f; // breath
                a += _gcur.windFollow * wind * 4f * Mathf.Deg2Rad * u * u * noise;                  // slow wind drift
                if (env > 0f) a += _flickSign[i] * _gcur.activeAmplitude * Mathf.Deg2Rad * env * u * u
                                   * Mathf.Sin(2f * Mathf.PI * 1.3f * flickAge - 2.5f * u + Mathf.PI * 0.5f);
                phi[s] = a * intensity;
            }
            return phi;
        }

        /// <summary>Pelvis displacement at the hanging point (source px, y down).</summary>
        public Vector2 RootFollow(Vector2 hangPx)
        {
            var sim = controller != null ? controller.Simulation : null;
            if (sim == null) return Vector2.zero;
            var d = sim.DisplacementNoMicro(FoxTailPaths.PelvisId, new Vector2(hangPx.x, FoxTailPaths.Size - hangPx.y));
            return new Vector2(d.x, -d.y) * (_gcur.rootFollow * controller.Intensity);
        }

        public Vector2 HangPx(int i) => Rig.Get(i + 1).defaultHang + OffsetNow(i);
        public float Alpha(int i) => _alpha != null ? _alpha[i] : 0f;
        public TailSettings Current(int i) => _cur[i];

        /// <summary>Cross-fade between the Idle art and the straight source art of a curled tail (s).</summary>
        public const float SourceSwapSeconds = 0.15f;

        void DeformTail(int i, bool hidden)
        {
            var d = Deformers[i];
            if (d == null) return;
            var sd = SourceDeformers?[i];
            var c = _cur[i];
            float a = mode == FoxViewMode.Legacy || hidden ? 0f : _alpha[i];
            d.Renderer.sortingOrder = c.order;
            if (sd != null) sd.Renderer.sortingOrder = c.order;
            if (a <= 0f) { d.Renderer.enabled = false; if (sd != null) sd.Renderer.enabled = false; return; }
            var def = Rig.Get(i + 1);
            var hang = def.defaultHang;
            var off = OffsetNow(i); float ang = AngleNow(i);
            var follow = RootFollow(hang + off);
            var slot = ActiveSlot;
            if (slot != null)
            {
                // baked canvas positions (they already hold the user's layout), moved with the pelvis at the hang point once
                slot.motion.Sample(i, slot == _slot7 ? V007Time() : _v5Time, slot.buf[i]);
                d.PlayBaked(slot.buf[i], slot.map[i], follow, hang + off, slot.buf[i][slot.tip[i]], a);
                if (sd != null) sd.Renderer.enabled = false;
                return;
            }
            ComputeBend(i, _phi);
            float k = sd != null ? _srcK[i] : 0f;
            // the source art lies under the Idle art at full alpha while the Idle art fades (no see-through dip)
            if (k < 1f) d.Deform(_phi, hang, off, ang, c.scale, follow, a * (1f - k)); else d.Renderer.enabled = false;
            if (sd == null) return;
            if (k <= 0f) { sd.Renderer.enabled = false; return; }
            // source mesh: its rest is the straight art along the axis, so it also takes the Idle curl
            int N = FoxTailDeformer.GuideSamples; float span = Mathf.Max(1f, def.poseSpan);
            for (int s = 0; s <= N; s++)
            {
                float sp = sd.GuideLength * sd.GuideU[s];
                _phiSrc[s] = _phi[s] - (def.poseRot[0] + def.poseBend[0] * Mathf.Min(sp, span) / span) * Mathf.Deg2Rad;
            }
            sd.Deform(_phiSrc, hang, off, ang, c.scale, follow, a);
        }
        readonly float[] _phiSrc = new float[FoxTailDeformer.GuideSamples + 1];

        // ---------------- experiment: 06 natural swing (off by default) ----------------
        public const int NatNodes = 8;
        readonly float[] _natA = new float[NatNodes + 1], _natV = new float[NatNodes + 1];
        float _natTime;
        /// <summary>Bend (rad) at the natural-swing nodes u = k / NatNodes (0 = root).</summary>
        public float[] NaturalNodes => _natA;
        public float NaturalTime => _natTime;

        float NatTri(float ph)
        {
            float k = Mathf.Clamp(global.natTurnSharp, 0f, 0.99f);
            return k < 1e-3f ? Mathf.Sin(ph) : Mathf.Asin(k * Mathf.Sin(ph)) / Mathf.Asin(k);
        }

        /// <summary>The swing the tail is asked to follow at arc fraction u (rad): a smoothed triangle wave, later toward the tip.</summary>
        public float NaturalTarget(float u, float t)
        {
            float env = global.natRampIn > 0f ? Mathf.Clamp01(t / global.natRampIn) : 1f; env = env * env * (3f - 2f * env);
            float lagT = global.natTipLag * Mathf.Pow(u, global.natLagShape);
            return global.natAmpDeg * Mathf.Deg2Rad * Mathf.Pow(u, global.natProfile) * NatTri(2f * Mathf.PI * (t - lagT) / Mathf.Max(0.5f, global.natPeriod)) * env;
        }

        void StepNatural(float dt)
        {
            const float h = 1f / 240f;
            for (float left = dt; left > 1e-6f; left -= h)
            {
                float st = Mathf.Min(h, left);
                _natTime += st;
                for (int k = 1; k <= NatNodes; k++)
                {
                    float u = (float)k / NatNodes;
                    float w = 2f * Mathf.PI * Mathf.Lerp(global.natRootHz, global.natTipHz, u), z = Mathf.Lerp(global.natRootDamp, global.natTipDamp, u);
                    float acc = w * w * (NaturalTarget(u, _natTime) - _natA[k]) - 2f * z * w * _natV[k];
                    _natV[k] += acc * st; _natA[k] += _natV[k] * st;               // semi-implicit Euler, 240 Hz
                }
            }
        }

        /// <summary>Advance only the 06 swing clock (the body / pelvis stay where they are): isolated comparisons.</summary>
        public void AdvanceNatural(float dt) { if (global.tail06Natural && dt > 0f) StepNatural(dt); }

        public void ResetNatural() { _natTime = 0f; System.Array.Clear(_natA, 0, _natA.Length); System.Array.Clear(_natV, 0, _natV.Length); }


        // ---------------- presets / reset ----------------
        public void ResetTail(int i) { bool v = tails[i].visible; tails[i] = DefaultTail(i + 1); tails[i].visible = v; Changed?.Invoke(); } // keeps on/off

        public void ResetAll() { tails = DefaultTails(); global = new FoxTailGlobal(); solo = 0; _fanApplied = false; Changed?.Invoke(); }

        public void SavePreset()
        {
            var p = new FoxTailPreset { global = global.Clone() };
            for (int i = 0; i < p.tails.Length; i++) p.tails[i] = tails[i].Clone();
            var dir = Path.GetDirectoryName(PresetPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(PresetPath, JsonUtility.ToJson(p, true));
            Debug.Log("[KAGURA][FoxTail] preset saved: " + PresetPath);
        }

        public bool LoadPreset()
        {
            if (!File.Exists(PresetPath)) return false;
            try
            {
                var p = new FoxTailPreset { tails = DefaultTails() };
                JsonUtility.FromJsonOverwrite(File.ReadAllText(PresetPath), p);
                if (p.tails == null || p.tails.Length != FoxTailPaths.TailCount) return false;
                global = p.global; tails = p.tails;
                _fanApplied = true;                      // a loaded layout is not replaced by the default fan
                if (Rig != null) NormalizeIdleOrders();
                Changed?.Invoke();
                return true;
            }
            catch (Exception e) { Debug.LogWarning("[KAGURA][FoxTail] preset unreadable: " + e.Message); return false; }
        }

        // ---------------- panel (IMGUI, key T) ----------------
        int _sel = FoxTailPaths.MainTail - 1;
        Vector2 _scroll;
        Rect _win = new Rect(-1, 10, 340, 0);

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active) return;
            if (kb.tKey.wasPressedThisFrame) showPanel = !showPanel;
            if (kb.digit0Key.wasPressedThisFrame) SetMode(FoxViewMode.Legacy);
            if (HasPoses && kb.pKey.wasPressedThisFrame) SetPose((FoxTailPose)(((int)Pose + 1) % 3));
        }

        public bool panelCollapsed;
        static Texture2D _panelBg;

        void OnGUI()
        {
            if (!showPanel || Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active) return;
            if (_win.x < 0) _win.x = Screen.width - 350;
            _win.height = panelCollapsed ? 48 : Mathf.Min(Screen.height - 20, 900);
            if (_panelBg == null) { _panelBg = new Texture2D(1, 1); _panelBg.SetPixel(0, 0, new Color(0.08f, 0.09f, 0.12f, 1f)); _panelBg.Apply(); }
            GUI.DrawTexture(_win, _panelBg); // opaque: the HiFi panels behind must not show through
            _win = GUI.Window(0x46F7, _win, DrawWindow, "Fox tail phase 1 (experiment) - T hides");
        }

        void DrawWindow(int id)
        {
            if (GUILayout.Button(panelCollapsed ? "Expand panel (drag title to move)" : "Collapse panel")) panelCollapsed = !panelCollapsed;
            if (panelCollapsed) { GUI.DragWindow(); return; }
            _scroll = GUILayout.BeginScrollView(_scroll);
            if (HasPoses)
            {
                GUILayout.Label($"Tail pose{(PoseMoving ? " (changing)" : "")}  - P cycles Idle > A > B");
                int pp = GUILayout.Toolbar((int)Pose, new[] { "Idle", "A", "B" });
                if (pp != (int)Pose) SetPose((FoxTailPose)pp);
                global.poseSeconds = Slider("Change time s", global.poseSeconds, 0.3f, 2.5f);
                global.poseTipLag = Slider("Root>tip lag", global.poseTipLag, 0f, 0.7f);
                global.poseOvershoot = Slider("Tip overshoot", global.poseOvershoot, 0f, 0.15f);
                global.poseFanDelay = Slider("Fan delay s", global.poseFanDelay, 0f, 0.4f);
                global.posePathTiming = Slider("Time by travel", global.posePathTiming, 0f, 1f);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Save poses A/B")) SavePoses();
                if (GUILayout.Button("Reload")) LoadPoses();
                if (GUILayout.Button("Default A/B")) ResetPoses();
                GUILayout.EndHorizontal();
                GUILayout.Label(Pose == FoxTailPose.Idle ? "Pick A or B, then the tail sliders below edit that pose." : $"Editing pose {Pose}: tail sliders below change pose {Pose}.");
                GUILayout.Space(4);
            }
            GUILayout.Label("View");
            var names = new[] { "Legacy", "No tail", "Tail 06", "Custom", "All 9*" };
            int m = GUILayout.Toolbar((int)mode, names);
            if (m != (int)mode) SetMode((FoxViewMode)m);
            if (mode == FoxViewMode.AllNine) GUILayout.Label("* stress test, provisional arrangement (not final)");
            GUILayout.Space(4);
            GUILayout.Label("Tail (select / visible in Custom)");
            for (int row = 0; row < 3; row++)
            {
                GUILayout.BeginHorizontal();
                for (int col = 0; col < 3; col++)
                {
                    int i = row * 3 + col;
                    bool sel = GUILayout.Toggle(_sel == i, $"{i + 1:00}{(i == FoxTailPaths.MainTail - 1 ? " main" : "")}", "Button", GUILayout.Width(70));
                    if (sel) _sel = i;
                    bool v = GUILayout.Toggle(tails[i].visible, "", GUILayout.Width(18));
                    if (v != tails[i].visible) { tails[i].visible = v; if (mode != FoxViewMode.Custom) SetMode(FoxViewMode.Custom); }
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(solo == _sel + 1 ? "Solo: off" : $"Solo {_sel + 1:00}")) solo = solo == _sel + 1 ? 0 : _sel + 1;
            if (GUILayout.Button("All on")) { foreach (var t in tails) t.visible = true; SetMode(FoxViewMode.Custom); }
            if (GUILayout.Button("All off")) { foreach (var t in tails) t.visible = false; SetMode(FoxViewMode.Custom); }
            GUILayout.EndHorizontal();

            var s = tails[_sel];
            var pe = Pose != FoxTailPose.Idle ? Poses?.Get(Pose, _sel + 1) : null;
            if (pe != null)
            {
                GUILayout.Label($"Tail {_sel + 1:00} in pose {Pose}");
                var before = pe.Clone();
                pe.offset.x = Slider("Offset X", pe.offset.x, -250f, 250f);
                pe.offset.y = Slider("Offset Y", pe.offset.y, -250f, 250f);
                pe.angle = Slider("Angle", pe.angle, -180f, 180f);
                if (Mathf.Abs(Rig.Get(_sel + 1).poseBend[0]) > 1e-3f) pe.curl = Slider("Curl 1=Idle 0=str", pe.curl, 0f, 1f);
                pe.bend = Slider("Bend deg", pe.bend, -90f, 90f);
                if (pe.offset != before.offset || pe.angle != before.angle || pe.curl != before.curl || pe.bend != before.bend) PoseEdited(_sel);
                GUILayout.Label("Idle-only settings (layout in Idle, swing):");
            }
            else
            {
                GUILayout.Label($"Tail {_sel + 1:00}  hang {Rig.Get(_sel + 1).defaultHang} + offset");
                s.offset.x = Slider("Offset X", s.offset.x, -250f, 250f);
                s.offset.y = Slider("Offset Y", s.offset.y, -250f, 250f);
                s.angle = Slider("Angle", s.angle, -180f, 180f);
            }
            s.scale = Slider("Scale", s.scale, 0.4f, 1.6f);
            s.order = Mathf.RoundToInt(Slider($"Order ({(s.order < FoxTailPaths.BodyOrder ? "behind" : "front")})", s.order, 0f, 20f));
            if (s.order == FoxTailPaths.BodyOrder) s.order = FoxTailPaths.BodyOrder - 1;
            s.amplitude = Slider("Amplitude deg", s.amplitude, 0f, 30f);
            s.speed = Slider("Speed Hz", s.speed, 0.05f, 1.5f);
            s.phase = Slider("Phase", s.phase, 0f, 1f);
            s.tipDelay = Slider("Tip delay", s.tipDelay, 0f, 1f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reset tail")) ResetTail(_sel);
            if (GUILayout.Button("Reset all")) ResetAll();
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.Label("All tails");
            global.masterAmplitude = Slider("Master amp", global.masterAmplitude, 0f, 2f);
            global.masterSpeed = Slider("Master speed", global.masterSpeed, 0.25f, 2f);
            global.inPhase = GUILayout.Toggle(global.inPhase, " Same phase (compare)");
            global.breathFollow = Slider("Breath follow", global.breathFollow, 0f, 2f);
            global.windFollow = Slider("Wind follow", global.windFollow, 0f, 2f);
            global.rootFollow = Slider("Root follow", global.rootFollow, 0f, 3f);
            global.ensemble = GUILayout.Toggle(global.ensemble, " Ensemble idle (move as one mass)");
            if (global.ensemble)
            {
                global.ensembleSwayDeg = Slider("Mass sway deg", global.ensembleSwayDeg, 0f, 3f);
                global.ensembleGustDeg = Slider("Mass air deg", global.ensembleGustDeg, 0f, 3f);
                global.ensembleFan = Slider("Fan on inhale", global.ensembleFan, 0f, 0.03f);
                global.ensembleSpreadDelay = Slider("Outer delay s", global.ensembleSpreadDelay, 0f, 0.4f);
                global.ensembleTipLag = Slider("Tip lag s", global.ensembleTipLag, 0f, 0.6f);
                global.ensembleIndividual = Slider("Individual +/-", global.ensembleIndividual, 0f, 0.3f);
            }
            bool v7 = GUILayout.Toggle(global.nineV007, " Nine tails v007 (vertical, on the breath) - Idle only");
            bool v5 = GUILayout.Toggle(global.nineV005 && !v7, " Nine tails v005 (left-right, baked) - Idle only");
            if (v7 && !global.nineV007) v5 = false;                          // the two exclude each other
            if (v5 && !global.nineV005) v7 = false;
            global.nineV007 = v7; global.nineV005 = v5;
            if (v7 || v5) GUILayout.Label(BakedStatus + (BakedActive ? $"  t {(ActiveSlot == _slot7 ? V007Time() : _v5Time):0.00} s" : "  (inactive: pose / experiment / bake)"));
            global.tail06Natural = GUILayout.Toggle(global.tail06Natural, " EXPERIMENT: 06 natural swing (others hold)");
            if (global.tail06Natural)
            {
                global.natPeriod = Slider("06 period s", global.natPeriod, 2f, 8f);
                global.natAmpDeg = Slider("06 tip bend deg", global.natAmpDeg, 0f, 25f);
                global.natTipLag = Slider("06 tip lag s", global.natTipLag, 0f, 1f);
                global.natTipHz = Slider("06 tip spring Hz", global.natTipHz, 0.2f, 3f);
                global.natTipDamp = Slider("06 tip damping", global.natTipDamp, 0.1f, 1.5f);
                global.natTurnSharp = Slider("06 turn sharpness", global.natTurnSharp, 0f, 0.99f);
            }
            global.activeMoves = GUILayout.Toggle(global.activeMoves, " Occasional active flick (independent mode)");
            global.activeIntervalSec = Slider("Flick every s", global.activeIntervalSec, 2f, 20f);
            global.activeAmplitude = Slider("Flick deg", global.activeAmplitude, 0f, 30f);
            if (GUILayout.Button(IdleLayoutRig ? "Idle layout (v003)" : "Fan layout for 9 (provisional)")) { ApplyFanLayout(); SetMode(FoxViewMode.AllNine); }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save preset")) SavePreset();
            if (GUILayout.Button("Load preset")) LoadPreset();
            GUILayout.EndHorizontal();
            int verts = 0; foreach (var d in Deformers) if (d != null && d.Renderer.enabled) verts += d.VertexCount;
            GUILayout.Label($"Deform {LastDeformMs:0.00} ms, {verts} verts, flicks {ActiveFlicks}\nKeys: T panel, 0 legacy. HiFi keys unchanged.");
            GUILayout.EndScrollView();
            GUI.DragWindow();
        }

        static float Slider(string label, float v, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label} {v:0.00}", GUILayout.Width(130));
            v = GUILayout.HorizontalSlider(v, min, max);
            GUILayout.EndHorizontal();
            return v;
        }
    }
}
