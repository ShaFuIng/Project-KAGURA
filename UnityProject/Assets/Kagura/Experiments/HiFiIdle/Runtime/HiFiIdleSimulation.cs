using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle
{
    /// <summary>All tunables exposed to the slider panel. Amplitudes are multipliers (1 = designed default).</summary>
    [Serializable]
    public struct IdleSettings
    {
        [Range(6f, 30f)] public float breathBpm;
        [Range(0f, 3f)] public float breathAmplitude;
        [Range(0f, 2f)] public float wind;
        [Range(0f, 1f)] public float gust;
        [Range(0.25f, 2f)] public float inertia;
        [Range(0f, 3f)] public float chest;
        [Range(0f, 3f)] public float shoulders;
        [Range(0f, 3f)] public float head;
        [Range(0f, 3f)] public float belt;
        [Range(0f, 3f)] public float sleeves;
        [Range(0f, 3f)] public float hair;
        [Range(0f, 3f)] public float tails;
        [Range(0f, 3f)] public float tassels;
        [Range(0f, 3f)] public float talismans;
        [Range(0f, 3f)] public float bodySway;
        [Range(0f, 3f)] public float skirt;
        [Range(0f, 3f)] public float apron;
        [Range(0f, 3f)] public float legs;
        [Tooltip("v2: lock every slow cycle (body sway, gusts, per-part air rhythm, talismans, micro wave) to " +
                 "4 breaths so the whole idle repeats exactly (seamless loops / recordings). Off = v1 free-running.")]
        public bool loopSync;
        [Range(0f, 0.3f), Tooltip("v2: each of the 4 breaths in a loop is a little deeper or shallower (less mechanical).")]
        public float breathVariation;

        /// <summary>Defaults tuned by the user in Play mode (2026-12-15).</summary>
        public static IdleSettings Default => new IdleSettings
        {
            breathBpm = 16f, breathAmplitude = 1.5f, wind = 0.5f, gust = 0.4f, inertia = 1.23f,
            chest = 1.5f, shoulders = 2f, head = 0.6f, belt = 2f, sleeves = 2f, hair = 2f, tails = 2.5f, tassels = 3f, talismans = 3f,
            bodySway = 1.84f, skirt = 2.2f, apron = 1f, legs = 1.33f,
        };

        /// <summary>Every multiplier at 1 (the designed base amounts). Used by tests that check px values.</summary>
        public static IdleSettings Unit => new IdleSettings
        {
            breathBpm = 16f, breathAmplitude = 1f, wind = 0.15f, gust = 0.4f, inertia = 1f,
            chest = 1f, shoulders = 1f, head = 1f, belt = 1f, sleeves = 1f, hair = 1f, tails = 1f, tassels = 1f, talismans = 1f,
            bodySway = 1f, skirt = 1f, apron = 1f, legs = 1f,
        };

        public float Group(PartGroup g)
        {
            switch (g)
            {
                case PartGroup.Chest: return chest;
                case PartGroup.Shoulders: return shoulders;
                case PartGroup.Head: return head;
                case PartGroup.Belt: return belt;
                case PartGroup.Sleeves: return sleeves;
                case PartGroup.Hair: return hair;
                case PartGroup.Tails: return tails;
                case PartGroup.Tassels: return tassels;
                case PartGroup.Talismans: return talismans;
                case PartGroup.Skirt: return skirt;
                case PartGroup.Legs: return legs;
                default: return 0f;
            }
        }
    }

    /// <summary>
    /// C-lite v004 tassel drawn as its own layer (approved 2026-12-16). Its root follows the body motion at the
    /// hanging point exactly (same mask weights the shader uses for the body there), its free end swings on a
    /// spring with a restrained, capped amplitude. Texture px, bottom-left origin.
    /// </summary>
    [Serializable]
    public sealed class LayeredTassel
    {
        public int id;
        public Vector2 root, tip;
        public int parentId;
        /// <summary>Body mask at the root pixel: own id + 3 neighbours and their weights (own = 1 - sum).</summary>
        public int[] bodyIds = new int[4];
        public float[] bodyWeights = new float[4];
        /// <summary>Body displacement budget at the root (mask A): max(0, dist - 13) * 0.9.</summary>
        public float budget = 999f;
        /// <summary>Base phase (cycles) of this tassel's air rhythm; scaled by the phase spread setting.</summary>
        public float phase;
    }

    /// <summary>
    /// CPU side of the idle rig: turns a breath value (0..1, from the DOTween breath curve) plus wind into
    /// per-part driver data for the deformation shader. Each part is a damped spring following its parent,
    /// which produces the chest → shoulders → head → sleeves/hair delay and overshoot. Integration runs on
    /// a fixed 240 Hz sub-step, so results do not depend on the frame rate.
    /// Units: texture pixels, bottom-left origin, +y up.
    /// </summary>
    public sealed class HiFiIdleSimulation
    {
        public const float SubStep = 1f / 240f;

        // Designed displacement at multiplier 1 (px on the 1254 px source). The art's visible "pixel"
        // blocks are ~4 px wide, so breathing has to move several source pixels to read at 1x
        // (first pass used 2.2 / 1.6 px and was judged too subtle by the user, 2026-12-15).
        public const float ChestRisePx = 6f;
        public const float ShoulderRisePx = 5.5f;
        public const float BeltFollow = 0.5f;          // waistband ~3 px
        /// <summary>Head follows only part of the shoulder lift; the neck absorbs the rest (user feedback 2026-12-15).</summary>
        public const float HeadFollowShoulders = 0.4f;
        public const float PelvisFollowBelt = 0.35f;   // skirt ~1 px, pinned near the legs by the mask
        public const float TailFanPx = 2f;             // tails fan out along root->tip on inhale
        /// <summary>Slow weight shift: horizontal sway (px at the top of the head), period ~7 s, pivoting at the hips.</summary>
        public const float BodySwayPx = 2f;
        public const float BodySwayPeriod = 7f;
        /// <summary>Sway ramps from 0 at the ankles (ground contact) to 1 at <see cref="SwayTopY"/>.</summary>
        public const float SwayHipY = HiFiIdleRig.SwayStartY;
        public const float SwayTopY = 1214f;
        /// <summary>Inhale pushes the long sleeves slightly outward (px at the sleeve tip, before inertia).</summary>
        public const float SleeveBreathOutPx = 2.5f;
        public const float TalismanBobPx = 3f;
        public const float TalismanTiltDeg = 1f;

        struct Spring
        {
            public Vector2 p, v;
            public void Step(Vector2 target, float h, float freqHz, float zeta)
            {
                float w = 2f * Mathf.PI * freqHz;
                Vector2 a = w * w * (target - p) - 2f * zeta * w * v;
                v += a * h; // semi-implicit Euler: stable for w*h << 1 (max 2.4 Hz * 4 at 240 Hz)
                p += v * h;
            }
        }

        sealed class PartState
        {
            public RigPart part;
            public Spring tip;
            public Vector2 baseOffset, flexOffset;
            public float angle, micro, phase;
            public bool tipInitialised;
            public LayeredTassel layer;
            public Vector2 layerRootBody;
        }

        public readonly Vector4[] DriverA = new Vector4[HiFiIdleRig.MaxParts]; // base.xy, flex.xy
        public readonly Vector4[] DriverB = new Vector4[HiFiIdleRig.MaxParts]; // root.xy, tip.xy
        public readonly Vector4[] DriverC = new Vector4[HiFiIdleRig.MaxParts]; // angle, micro px, mode, phase

        public float Time { get; private set; }
        public float MicroPhase { get; private set; }
        public float Breath { get; private set; }
        public float WindNow { get; private set; }
        /// <summary>Extra head / shoulder targets (px) from the expression layer (v005 candidate motion). Springs keep the inertia.</summary>
        public Vector2 ExtraHead, ExtraShoulder;

        // ---- C-lite tassel layers ----------------------------------------------------------------------
        /// <summary>Tip displacement (px) at amplitude 1 = this share of the free tassel's air push.</summary>
        public const float LayerGain = 0.35f;
        public float LayerAmplitude = 1f, LayerSpeed = 1f, LayerMaxTipPx = 3f, LayerPhaseSpread = 1f;
        public bool LayersActive => _layerCount > 0;
        int _layerCount;
        /// <summary>x = sway px at full height, y = hip line (px), z = 1 / (top - hip). Uploaded as _KgSway.</summary>
        public Vector4 SwayGlobal { get; private set; } = new Vector4(0f, SwayHipY, 1f / (SwayTopY - SwayHipY), 0f);
        public IReadOnlyList<RigPart> Parts => _parts;

        readonly List<RigPart> _parts = new List<RigPart>();
        readonly PartState[] _state = new PartState[HiFiIdleRig.MaxParts];
        Spring _shL, _shR, _neck, _head, _belt;
        Vector2 _chestFlex;
        float _acc, _prevBreath;

        const int PelvisId = 4;
        int _gripId, _umbrellaId;

        public HiFiIdleSimulation(RigBaked rig)
        {
            foreach (var p in rig.parts)
            {
                if (p.Kind == PartKind.GripHand) _gripId = p.id;
                if (p.Kind == PartKind.Umbrella) _umbrellaId = p.id;
                _parts.Add(p);
                _state[p.id] = new PartState { part = p, phase = Hash01(p.id) };
                DriverB[p.id] = new Vector4(p.root.x, p.root.y, p.tip.x, p.tip.y);
                DriverC[p.id] = new Vector4(0f, 0f, (float)p.Mode, Hash01(p.id));
            }
        }

        /// <summary>Turns the C-lite tassel layers on (list) or back to the V2 single-mesh tassels (null).</summary>
        public void SetLayeredTassels(IEnumerable<LayeredTassel> layers)
        {
            _layerCount = 0;
            foreach (var p in _parts) { var st = _state[p.id]; st.layer = null; DriverB[p.id] = new Vector4(p.root.x, p.root.y, p.tip.x, p.tip.y); }
            if (layers != null)
                foreach (var l in layers)
                {
                    if (!HasPart(l.id)) continue;
                    _state[l.id].layer = l;
                    DriverB[l.id] = new Vector4(l.root.x, l.root.y, l.tip.x, l.tip.y);
                    _layerCount++;
                }
            foreach (var p in _parts) { var st = _state[p.id]; st.tipInitialised = false; }
            WriteDrivers();
        }

        public LayeredTassel Layer(int id) => HasPart(id) ? _state[id].layer : null;

        /// <summary>Body displacement at a layered tassel's root (what the body mesh shows there, without micro wave).</summary>
        public Vector2 LayerRootBodyDisplacement(int id) => HasPart(id) ? _state[id].layerRootBody : Vector2.zero;

        /// <summary>Layer displacement at its own root as the shader computes it (base + sway at the root height).</summary>
        public Vector2 LayerRootDisplacement(int id)
        {
            if (!HasPart(id) || _state[id].layer == null) return Vector2.zero;
            var st = _state[id];
            var d = st.baseOffset;
            d.x += SwayGlobal.x * Mathf.Clamp01((st.layer.root.y - SwayGlobal.y) * SwayGlobal.z);
            return d;
        }

        /// <summary>Layer displacement of its tip relative to its root (the swing the viewer sees), without micro wave.</summary>
        public Vector2 LayerTipSwing(int id) => HasPart(id) && _state[id].layer != null ? _state[id].flexOffset : Vector2.zero;

        Vector2 BodyAt(LayeredTassel l)
        {
            Vector2 d = Vector2.zero;
            float own = 1f;
            for (int k = 1; k < 4; k++) own -= l.bodyWeights[k];
            d += DisplacementNoMicro(l.bodyIds[0], l.root) * Mathf.Max(0f, own);
            for (int k = 1; k < 4; k++) if (l.bodyWeights[k] > 0f) d += DisplacementNoMicro(l.bodyIds[k], l.root) * l.bodyWeights[k];
            float len = d.magnitude;
            return len > l.budget ? d * (l.budget / Mathf.Max(len, 1e-5f)) : d;
        }

        public bool HasPart(int id) => id > 0 && id < HiFiIdleRig.MaxParts && _state[id] != null;
        public Vector2 BaseOffset(int id) => HasPart(id) ? _state[id].baseOffset : Vector2.zero;
        public Vector2 FlexOffset(int id) => HasPart(id) ? _state[id].flexOffset : Vector2.zero;
        public float Angle(int id) => HasPart(id) ? _state[id].angle : 0f;

        public void Reset()
        {
            _shL = _shR = _neck = _head = _belt = default;
            _chestFlex = Vector2.zero;
            _acc = 0f; Time = 0f; MicroPhase = 0f; _prevBreath = 0f; Breath = 0f;
            foreach (var p in _parts)
            {
                var s = _state[p.id];
                s.tip = default; s.tipInitialised = false;
                s.baseOffset = s.flexOffset = Vector2.zero; s.angle = 0f; s.micro = 0f;
            }
            WriteDrivers();
        }

        /// <summary>Advance by dt seconds. breath01 is the breath curve value at the end of the step.</summary>
        public void Step(float dt, float breath01, in IdleSettings s)
        {
            if (dt <= 0f) { WriteDrivers(); return; }
            float start = _prevBreath;
            float total = _acc + dt;
            int n = Mathf.FloorToInt(total / SubStep);
            _acc = total - n * SubStep;
            for (int i = 1; i <= n; i++)
            {
                float b = Mathf.Lerp(start, breath01, (float)i / n);
                SubStepOnce(b, s);
            }
            _prevBreath = breath01;
            Breath = breath01;
            WriteDrivers();
        }

        bool _loopSync;
        float _loopLen = 15f;

        static readonly float[] BreathPattern = { 0.6f, -0.8f, 1.0f, -0.4f };

        /// <summary>Per-breath depth (changes only while the chest is at rest, so it never jumps).</summary>
        float BreathDepth(in IdleSettings s)
        {
            if (s.breathVariation <= 0f) return 1f;
            float period = 60f / Mathf.Max(1f, s.breathBpm);
            int k = Mathf.FloorToInt(Time / period) & 3;
            return 1f + s.breathVariation * BreathPattern[k];
        }

        /// <summary>Loop sync: snap a frequency to a whole number of cycles per loop (4 breaths).</summary>
        float Q(float hz) => _loopSync ? Mathf.Max(1f, Mathf.Round(hz * _loopLen)) / _loopLen : hz;

        /// <summary>Length of one exact repeat when <see cref="IdleSettings.loopSync"/> is on (4 breaths).</summary>
        public static float LoopSeconds(in IdleSettings s) => 4f * 60f / Mathf.Max(1f, s.breathBpm);

        void SubStepOnce(float breath01, in IdleSettings s)
        {
            float h = SubStep;
            Time += h;
            float inertia = Mathf.Max(0.05f, s.inertia);
            float B = breath01 * s.breathAmplitude * BreathDepth(s);

            _chestFlex = new Vector2(0f, ChestRisePx * B * s.chest);
            var shoulderTarget = new Vector2(0f, ShoulderRisePx * B * s.shoulders);
            shoulderTarget += ExtraShoulder;
            _shL.Step(shoulderTarget, h, 2.4f / inertia, 0.8f);
            _shR.Step(shoulderTarget, h, 2.1f / inertia, 0.8f);
            var shAvg = 0.5f * (_shL.p + _shR.p);
            _neck.Step(0.5f * shAvg + 0.25f * _chestFlex + 0.5f * ExtraHead, h, 2.0f / inertia, 0.85f);
            _head.Step(HeadFollowShoulders * shAvg * s.head + ExtraHead, h, 1.6f / inertia, 0.7f);
            _loopSync = s.loopSync;
            _loopLen = 4f * 60f / Mathf.Max(1f, s.breathBpm);
            float swayPeriod = _loopSync ? _loopLen * 0.5f : BodySwayPeriod;
            float tp = 2f * Mathf.PI * Time / swayPeriod;
            SwayGlobal = new Vector4(BodySwayPx * s.bodySway * (0.85f * Mathf.Sin(tp) + 0.15f * Mathf.Sin((_loopSync ? 2f : 2.26f) * tp + 1f)),
                                     SwayHipY, 1f / (SwayTopY - SwayHipY), 0f);
            _belt.Step(_chestFlex * BeltFollow * s.belt, h, 3.0f / inertia, 0.9f);

            float g = 0.6f * Mathf.Sin(2f * Mathf.PI * Q(0.07f) * Time) + 0.3f * Mathf.Sin(2f * Mathf.PI * Q(0.13f) * Time + 1.3f)
                      + 0.25f * Mathf.Sin(2f * Mathf.PI * Q(0.21f) * Time + 2.1f);
            float W = Mathf.Max(0f, s.wind * (1f + s.gust * g));
            WindNow = W;
            MicroPhase += h * (_loopSync ? Q(0.35f + 0.6f * s.wind) : 0.35f + 0.6f * W);

            // Parents first: body parts, then flexible children (tassels read their parent's result).
            foreach (var p in _parts)
                if (p.Kind != PartKind.Tassel) UpdatePart(_state[p.id], B, W, h, inertia, s);
            foreach (var p in _parts)
                if (p.Kind == PartKind.Tassel) UpdatePart(_state[p.id], B, W, h, inertia, s);
        }

        void UpdatePart(PartState st, float B, float W, float h, float inertia, in IdleSettings s)
        {
            var p = st.part;
            float gScale = s.Group(p.Group);
            float flexScale = -1f;
            Vector2 baseOff = Vector2.zero;
            float freq = 1f, zeta = 0.5f, windPx = 0f, microPx = 0f;
            Vector2 extra = Vector2.zero;
            st.angle = 0f;

            switch (p.Kind)
            {
                case PartKind.Chest: st.baseOffset = Vector2.zero; st.flexOffset = _chestFlex; st.micro = 0f; return;
                case PartKind.Neck: st.baseOffset = _neck.p; st.flexOffset = Vector2.zero; st.micro = 0f; return;
                case PartKind.Head: st.baseOffset = _head.p; st.flexOffset = Vector2.zero; st.micro = 0f; return;
                case PartKind.Pelvis:
                    // Skirt: waist follows the breath, the hem trails with lag and a little air.
                    baseOff = _belt.p * PelvisFollowBelt * s.skirt; freq = 0.8f; zeta = 0.45f; windPx = 3f; microPx = 0.2f; flexScale = s.skirt;
                    break;
                case PartKind.Legs:
                    // Ankles fixed (root), hips (tip) follow the skirt waist; body sway is added per vertex by height.
                    st.baseOffset = Vector2.zero;
                    st.flexOffset = HasPart(PelvisId) ? _state[PelvisId].baseOffset * s.legs : Vector2.zero;
                    st.micro = 0f;
                    return;
                case PartKind.GripHand: st.baseOffset = Vector2.zero; st.flexOffset = Vector2.zero; st.micro = 0f; return;
                case PartKind.Umbrella:
                {
                    // Pivot on the ground tip; tilt so the grip point follows the hand (which moves with the body sway).
                    st.baseOffset = Vector2.zero; st.flexOffset = Vector2.zero; st.micro = 0f;
                    if (_gripId > 0)
                    {
                        var grip = _state[_gripId].part.root;
                        float handX = SwayGlobal.x * Mathf.Clamp01((grip.y - SwayGlobal.y) * SwayGlobal.z);
                        float lever = Mathf.Max(1f, grip.y - p.root.y);
                        st.angle = -handX / lever;
                    }
                    return;
                }
                case PartKind.Belt:
                    // Waistband rigid at the root, the long front apron below swings with lag and a little air.
                    baseOff = _belt.p; freq = 0.9f; zeta = 0.4f; windPx = 2f; microPx = 0.2f; flexScale = s.apron;
                    break;
                case PartKind.ArmL: st.baseOffset = _shL.p; st.flexOffset = Vector2.zero; st.micro = 0f; return;
                case PartKind.ArmR: st.baseOffset = Vector2.zero; st.flexOffset = _shR.p; st.micro = 0f; return;
                case PartKind.Talisman:
                {
                    float t = Time, ph = st.phase * 2f * Mathf.PI;
                    var bob = new Vector2(W * 3f + 0.6f * Mathf.Sin(2f * Mathf.PI * Q(0.11f) * t + ph * 1.7f),
                                          TalismanBobPx * Mathf.Sin(2f * Mathf.PI * Q(0.22f) * t + ph));
                    st.baseOffset = bob * gScale;
                    st.flexOffset = Vector2.zero;
                    st.angle = Mathf.Deg2Rad * (TalismanTiltDeg * Mathf.Sin(2f * Mathf.PI * Q(0.17f) * t + ph * 2.3f) - 1.5f * W) * gScale;
                    st.micro = 0f;
                    return;
                }
                case PartKind.SleeveL:
                    baseOff = _shL.p; freq = 1.0f; zeta = 0.45f; windPx = 3f; microPx = 0.3f;
                    extra = new Vector2(-SleeveBreathOutPx * B, 0f); // screen-left sleeve swings outward on inhale
                    break;
                case PartKind.SleeveR:
                    baseOff = _shR.p * 0.6f; freq = 1.1f; zeta = 0.45f; windPx = 2.5f; microPx = 0.3f;
                    extra = new Vector2(SleeveBreathOutPx * 0.6f * B, 0f);
                    break;
                case PartKind.Twintail: baseOff = _head.p; freq = 0.7f; zeta = 0.35f; windPx = 10f; microPx = 0.8f; break;
                case PartKind.HairOrnament: baseOff = _head.p; freq = 1.4f; zeta = 0.25f; windPx = 6f; microPx = 0.6f; break;
                case PartKind.Tail:
                    baseOff = Vector2.zero; freq = 0.3f + 0.1f * st.phase; zeta = 0.5f; windPx = 12f; microPx = 1f;
                    extra = (p.tip - p.root).normalized * (TailFanPx * B);
                    break;
                case PartKind.Tassel when st.layer != null:
                {
                    // C-lite layer: the hanging point stays glued to the body (the shader adds the sway at the
                    // tassel's own height on top of baseOffset, so take it out here); the free end swings with a
                    // restrained amplitude and a hard cap.
                    var l = st.layer;
                    st.layerRootBody = BodyAt(l);
                    baseOff = st.layerRootBody;
                    baseOff.x -= SwayGlobal.x * Mathf.Clamp01((l.root.y - SwayGlobal.y) * SwayGlobal.z);
                    float speed = Mathf.Max(0.1f, LayerSpeed);
                    float ph = st.phase + l.phase * LayerPhaseSpread;
                    float swayL = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * (Q(0.19f + 0.06f * st.phase) * speed * Time + ph));
                    float pushL = 8f * W * swayL;
                    var targetL = baseOff + new Vector2(pushL, -0.25f * Mathf.Abs(pushL));
                    if (!st.tipInitialised) { st.tip.p = baseOff; st.tip.v = Vector2.zero; st.tipInitialised = true; }
                    st.tip.Step(targetL, h, 1.6f * speed / inertia, 0.25f);
                    float amp = Mathf.Max(0f, LayerAmplitude) * LayerGain;
                    var swing = (st.tip.p - baseOff) * amp;
                    float cap = Mathf.Max(0f, LayerMaxTipPx);
                    if (swing.magnitude > cap) swing *= cap / swing.magnitude;
                    st.baseOffset = baseOff;
                    st.flexOffset = swing;
                    st.micro = 0.8f * (0.3f + 2f * W) * amp;
                    return;
                }
                case PartKind.Tassel:
                    baseOff = HasPart(p.parentId) ? DisplacementNoMicro(p.parentId, p.root) : Vector2.zero;
                    freq = 1.6f; zeta = 0.25f; windPx = 8f; microPx = 0.8f;
                    break;
                case PartKind.UmbrellaCharm: baseOff = HasPart(_umbrellaId) ? DisplacementNoMicro(_umbrellaId, p.root) : Vector2.zero; freq = 1.2f; zeta = 0.3f; windPx = 6f; microPx = 0.6f; break;
                default:
                    st.baseOffset = st.flexOffset = Vector2.zero; st.micro = 0f; return;
            }

            float sway = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * (Q(0.19f + 0.06f * st.phase) * Time + st.phase));
            float pushX = windPx * W * sway;
            var push = new Vector2(pushX, -0.25f * Mathf.Abs(pushX)) + extra;
            var target = baseOff + push;
            if (!st.tipInitialised) { st.tip.p = baseOff; st.tip.v = Vector2.zero; st.tipInitialised = true; }
            st.tip.Step(target, h, freq / inertia, zeta);
            st.baseOffset = baseOff;
            if (flexScale < 0f) flexScale = gScale;
            st.flexOffset = (st.tip.p - baseOff) * flexScale;
            st.micro = microPx * (0.3f + 2f * W) * flexScale;
        }

        void WriteDrivers()
        {
            foreach (var p in _parts)
            {
                var st = _state[p.id];
                DriverA[p.id] = new Vector4(st.baseOffset.x, st.baseOffset.y, st.flexOffset.x, st.flexOffset.y);
                var c = DriverC[p.id];
                DriverC[p.id] = new Vector4(st.angle, st.micro, c.z, c.w);
            }
        }

        /// <summary>CPU mirror of KgDriverDisplacePx (shader) without the micro wave.</summary>
        public Vector2 DisplacementNoMicro(int id, Vector2 px)
        {
            if (!HasPart(id)) return Vector2.zero;
            var st = _state[id];
            var part = st.part;
            if (part.Mode == PartMode.Static) return Vector2.zero;
            float f = FlexWeight(part, px);
            Vector2 d = st.baseOffset + st.flexOffset * f;
            float swayY = part.Mode == PartMode.Flex ? px.y : 0.5f * (part.root.y + part.tip.y);
            d.x += SwayGlobal.x * Mathf.Clamp01((swayY - SwayGlobal.y) * SwayGlobal.z);
            float ang = st.angle * (part.Mode == PartMode.Flex ? f : 1f);
            if (Mathf.Abs(ang) > 1e-6f)
            {
                Vector2 r = px - part.root;
                float sn = Mathf.Sin(ang), cs = Mathf.Cos(ang);
                d += new Vector2(cs * r.x - sn * r.y, sn * r.x + cs * r.y) - r;
            }
            return d;
        }

        /// <summary>0 at the part root, 1 at its tip (projection on root→tip, eased). Rigid parts: 1.</summary>
        public static float FlexWeight(RigPart part, Vector2 px)
        {
            if (part.Mode != PartMode.Flex) return 1f;
            Vector2 ax = part.tip - part.root;
            float t = Mathf.Clamp01(Vector2.Dot(px - part.root, ax) / Mathf.Max(ax.sqrMagnitude, 1e-4f));
            return Mathf.Pow(t, 1.3f);
        }

        static float Hash01(int id)
        {
            float x = Mathf.Sin(id * 12.9898f + 78.233f) * 43758.5453f;
            return x - Mathf.Floor(x);
        }
    }
}
