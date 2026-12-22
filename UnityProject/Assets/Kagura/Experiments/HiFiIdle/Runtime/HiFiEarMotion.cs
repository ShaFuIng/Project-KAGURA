using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle
{
    public enum EarSide { Left = 0, Right = 1 }
    public enum EarEventKind { Turn = 0, Flick = 1, Sympathetic = 2 }

    /// <summary>
    /// W01 fox-ear autonomous motion (no wind). Units: degrees, seconds. Positive angle = the ear turns OUTWARD
    /// (screen-left ear tip to the left, screen-right ear tip to the right); the controller maps it to the
    /// shader's rotation sign. Ears are quiet most of the time: occasional micro-turns (as if hearing something)
    /// and rarer flicks with one soft rebound. Rhythm runs on its own clock, never on the breath.
    /// </summary>
    [Serializable]
    public sealed class EarSettings
    {
        [Tooltip("Master switch for the new autonomous ear motion (off = the approved ears, head follow only).")]
        public bool autonomous = true;
        public bool turns = true;
        public bool flicks = true;

        [Header("Micro-turn")]
        [Range(0f, 8f)] public float turnDeg = 4f;
        [Range(0f, 0.5f), Tooltip("Random spread of the turn amplitude (fraction).")] public float turnJitter = 0.25f;
        public Vector2 turnRiseSec = new Vector2(0.2f, 0.3f);
        public Vector2 turnHoldSec = new Vector2(0.3f, 0.6f);
        public Vector2 turnReturnSec = new Vector2(0.3f, 0.5f);
        [Tooltip("Whole-character interval between micro-turns (s, min/max).")]
        public Vector2 turnIntervalSec = new Vector2(5f, 9f);
        [Range(0f, 1f), Tooltip("Share of micro-turns that turn outward (the rest turn slightly inward).")]
        public float turnOutward = 0.7f;

        [Header("Flick")]
        [Range(0f, 16f)] public float flickDeg = 8f;
        [Range(0f, 0.3f)] public float flickJitter = 0.1f;
        public Vector2 flickFastSec = new Vector2(0.06f, 0.12f);
        [Range(0f, 0.5f), Tooltip("Rebound = this fraction of the flick, the other way (one rebound only).")]
        public float rebound = 0.18f;
        public Vector2 flickTotalSec = new Vector2(0.4f, 0.6f);
        public Vector2 flickIntervalSec = new Vector2(12f, 20f);
        [Range(0f, 1f)] public float flickOutward = 0.85f;

        [Header("Other ear")]
        [Range(0f, 1f), Tooltip("Chance that the other ear answers a flick with a small reaction.")]
        public float sympatheticChance = 0.35f;
        [Range(0f, 1f), Tooltip("Chance for a micro-turn.")] public float sympatheticTurnChance = 0.1f;
        public Vector2 sympatheticDelaySec = new Vector2(0.15f, 0.3f);
        public Vector2 sympatheticScale = new Vector2(0.2f, 0.4f);

        [Header("Rhythm")]
        [Range(0.25f, 3f), Tooltip("Event rate multiplier (2 = twice as often).")] public float frequency = 1f;
        [Range(0f, 4f), Tooltip("Minimum gap between two primary events anywhere on the head (s).")] public float minGapSec = 1.2f;
        [Range(0f, 25f), Tooltip("Hard cap of the combined autonomous angle per ear (deg).")] public float maxDeg = 15f;

        [Header("Tip softness")]
        [Range(0f, 1f), Tooltip("0 = rigid ear; 1 = tip follows on its own spring (slight delay / overshoot).")]
        public float tipSoftness = 0.6f;
        [Range(1f, 12f)] public float tipFreqHz = 5f;
        [Range(0.2f, 1.2f)] public float tipDamping = 0.55f;

        [Header("Reproducibility")]
        [Tooltip("On: the same seed always gives the same event times and left / right order.")]
        public bool fixedSeed;
        public int seed = 1201;

        public EarSettings Clone() => (EarSettings)MemberwiseClone();

        /// <summary>W01-B natural (recommended start): turn ~4 deg, flick 8 deg, soft rebound.</summary>
        public static EarSettings PresetB() => new EarSettings();
        /// <summary>W01-C clear flick: flick 12 deg, clear but natural rebound.</summary>
        public static EarSettings PresetC() { var s = new EarSettings { flickDeg = 12f, rebound = 0.24f, tipSoftness = 0.7f }; return s; }
    }

    /// <summary>One scheduled or manual ear event. amp in degrees (sign: + outward).</summary>
    [Serializable]
    public struct EarEvent
    {
        public float start;
        public EarSide ear;
        public EarEventKind kind;
        public float amp;
        public float rise, hold, fall;   // turn / sympathetic: rise, hold, return; flick: fast, (rebound swing), total
        public float rebound;            // flick only: fraction

        public float End => kind == EarEventKind.Flick ? start + fall : start + rise + hold + fall;

        public float Value(float t)
        {
            float u = t - start;
            if (u <= 0f) return 0f;
            if (kind == EarEventKind.Flick)
            {
                float fast = Mathf.Max(1e-3f, rise), total = Mathf.Max(fast + 0.05f, fall);
                float swing = Mathf.Min(0.2f, 0.4f * (total - fast));          // the ear passes zero into the rebound
                if (u < fast) { float x = u / fast; return amp * (1f - (1f - x) * (1f - x) * (1f - x)); }   // ease-out cubic: quick
                u -= fast;
                if (u < swing) return Mathf.Lerp(amp, -rebound * amp, EaseInOut(u / swing));
                u -= swing;
                float rest = total - fast - swing;
                if (u < rest) return -rebound * amp * (1f - EaseOutSine(u / rest));                          // slow settle
                return 0f;
            }
            if (u < rise) return amp * EaseInOut(u / Mathf.Max(1e-3f, rise));
            u -= rise;
            if (u < hold) return amp;
            u -= hold;
            if (u < fall) return amp * (1f - EaseInOut(u / Mathf.Max(1e-3f, fall)));
            return 0f;
        }

        static float EaseInOut(float x) => 0.5f - 0.5f * Mathf.Cos(Mathf.PI * Mathf.Clamp01(x));
        static float EaseOutSine(float x) => Mathf.Sin(0.5f * Mathf.PI * Mathf.Clamp01(x));
    }

    /// <summary>
    /// Deterministic ear simulation: scheduler (seeded System.Random) + event envelopes + a per-ear tip spring
    /// integrated on a fixed 240 Hz sub-step (frame-rate independent). Output per ear: body / tip angle (deg)
    /// of the autonomous layer, plus a reserved external layer (W03 wind) that the composer adds.
    /// </summary>
    public sealed class HiFiEarMotion
    {
        public const float SubStep = 1f / 240f;

        public float Time { get; private set; }
        public EarSettings Settings;
        /// <summary>Scripted demo timeline: when set, the random scheduler is off and only these (plus manual) play.</summary>
        public List<EarEvent> Script;

        readonly List<EarEvent> _active = new List<EarEvent>();
        readonly List<EarEvent> _log = new List<EarEvent>();
        System.Random _rng;
        float _nextTurn, _nextFlick, _lastPrimary = -99f;
        int _scriptIndex;
        float _acc;
        readonly float[] _body = new float[2], _tip = new float[2], _tipV = new float[2];

        /// <summary>Reserved for W03 (passive wind bend, strong-wind fold-back). Degrees, + outward. Not used in W01.</summary>
        public readonly float[] ExternalBodyDeg = new float[2], ExternalTipDeg = new float[2];

        public IReadOnlyList<EarEvent> Log => _log;
        public IReadOnlyList<EarEvent> Active => _active;
        public int UsedSeed { get; private set; }

        public HiFiEarMotion(EarSettings s, int seed)
        {
            Settings = s ?? new EarSettings();
            Restart(seed);
        }

        public void Restart(int seed)
        {
            UsedSeed = seed;
            _rng = new System.Random(seed);
            Time = 0f; _acc = 0f; _lastPrimary = -99f; _scriptIndex = 0;
            _active.Clear(); _log.Clear();
            for (int e = 0; e < 2; e++) { _body[e] = _tip[e] = _tipV[e] = 0f; }
            // first events come a little sooner than a full interval, so a session does not open with 10 s of nothing
            _nextTurn = Range(Settings.turnIntervalSec) * Range(0.3f, 0.7f) / Mathf.Max(0.05f, Settings.frequency);
            _nextFlick = Range(Settings.flickIntervalSec) * Range(0.35f, 0.75f) / Mathf.Max(0.05f, Settings.frequency);
        }

        float Range(Vector2 r) => Range(r.x, r.y);
        float Range(float a, float b) => a + (float)_rng.NextDouble() * (b - a);
        bool Chance(float p) => _rng.NextDouble() < p;

        public float BodyDeg(EarSide e) => _body[(int)e];
        public float TipDeg(EarSide e) => _tip[(int)e];
        /// <summary>Final angles handed to the shader: autonomous + external (each layer can be off on its own).</summary>
        public float FinalBodyDeg(EarSide e) => _body[(int)e] + ExternalBodyDeg[(int)e];
        public float FinalTipDeg(EarSide e) => _tip[(int)e] + ExternalTipDeg[(int)e];
        public bool Busy(EarSide e) { foreach (var a in _active) if (a.ear == e && Time < a.End) return true; return false; }
        bool BusyAt(EarSide e, float t) { foreach (var a in _active) if (a.ear == e && t < a.End + 0.15f) return true; return false; }
        bool FlickActiveOn(EarSide e) { foreach (var a in _active) if (a.ear == e && a.kind == EarEventKind.Flick && Time < a.End) return true; return false; }

        public EarEvent MakeTurn(EarSide ear, float start, float sign = 1f, float ampScale = 1f)
        {
            var s = Settings;
            return new EarEvent
            {
                start = start, ear = ear, kind = EarEventKind.Turn,
                amp = sign * s.turnDeg * ampScale * (1f + s.turnJitter * Range(-1f, 1f)),
                rise = Range(s.turnRiseSec), hold = Range(s.turnHoldSec), fall = Range(s.turnReturnSec),
            };
        }

        public EarEvent MakeFlick(EarSide ear, float start, float sign = 1f, float ampScale = 1f)
        {
            var s = Settings;
            return new EarEvent
            {
                start = start, ear = ear, kind = EarEventKind.Flick,
                amp = sign * s.flickDeg * ampScale * (1f + s.flickJitter * Range(-1f, 1f)),
                rise = Range(s.flickFastSec), fall = Range(s.flickTotalSec), rebound = s.rebound,
            };
        }

        EarEvent MakeSympathetic(EarEvent cause)
        {
            var s = Settings;
            float k = Range(s.sympatheticScale);
            return new EarEvent
            {
                start = cause.start + Range(s.sympatheticDelaySec), ear = cause.ear == EarSide.Left ? EarSide.Right : EarSide.Left,
                kind = EarEventKind.Sympathetic, amp = Mathf.Abs(cause.amp) * k * Mathf.Sign(cause.amp == 0f ? 1f : cause.amp),
                rise = 0.12f, hold = 0.05f, fall = Range(0.3f, 0.45f),
            };
        }

        /// <summary>Add an event now or later (manual buttons, scripted timeline). Bypasses the scheduler rules.</summary>
        public void Add(EarEvent ev, bool allowSympathetic = false)
        {
            _active.Add(ev); _log.Add(ev);
            if (ev.kind != EarEventKind.Sympathetic) _lastPrimary = Mathf.Max(_lastPrimary, ev.start);
            if (allowSympathetic)
            {
                float p = ev.kind == EarEventKind.Flick ? Settings.sympatheticChance : Settings.sympatheticTurnChance;
                var other = ev.ear == EarSide.Left ? EarSide.Right : EarSide.Left;
                if (Chance(p) && !BusyAt(other, ev.start + 0.3f)) { var sy = MakeSympathetic(ev); _active.Add(sy); _log.Add(sy); }
            }
        }

        public void TriggerTurn(EarSide ear, float sign = 1f) => Add(MakeTurn(ear, Time, sign));
        public void TriggerFlick(EarSide ear, float sign = 1f) => Add(MakeFlick(ear, Time, sign));

        void Schedule()
        {
            var s = Settings;
            float rate = Mathf.Max(0.05f, s.frequency);
            if (Script != null)
            {
                while (_scriptIndex < Script.Count && Script[_scriptIndex].start <= Time) { var ev = Script[_scriptIndex++]; _active.Add(ev); _log.Add(ev); }
                return;
            }
            if (!s.autonomous) return;
            if (Time >= _nextFlick)
            {
                if (!s.flicks) _nextFlick = Time + Range(s.flickIntervalSec) / rate;
                else if (!TryStart(EarEventKind.Flick)) _nextFlick = Time + 0.5f;
                else _nextFlick = Time + Range(s.flickIntervalSec) / rate;
            }
            if (Time >= _nextTurn)
            {
                if (!s.turns) _nextTurn = Time + Range(s.turnIntervalSec) / rate;
                else if (!TryStart(EarEventKind.Turn)) _nextTurn = Time + 0.5f;
                else _nextTurn = Time + Range(s.turnIntervalSec) / rate;
            }
        }

        bool TryStart(EarEventKind kind)
        {
            if (Time - _lastPrimary < Settings.minGapSec) return false;
            var first = Chance(0.5f) ? EarSide.Left : EarSide.Right;   // no fixed alternation: the same ear may go twice
            var second = first == EarSide.Left ? EarSide.Right : EarSide.Left;
            EarSide ear;
            if (!Busy(first)) ear = first; else if (!Busy(second)) ear = second; else return false;
            var other = ear == EarSide.Left ? EarSide.Right : EarSide.Left;
            if (kind == EarEventKind.Flick && FlickActiveOn(other)) return false;  // no two flicks together
            float sign;
            EarEvent ev;
            if (kind == EarEventKind.Flick) { sign = Chance(Settings.flickOutward) ? 1f : -1f; ev = MakeFlick(ear, Time, sign); }
            else { sign = Chance(Settings.turnOutward) ? 1f : -0.75f; ev = MakeTurn(ear, Time, sign); }
            Add(ev, allowSympathetic: true);
            return true;
        }

        /// <summary>Advance by dt seconds (scaled time; 0 = paused).</summary>
        public void Step(float dt)
        {
            if (dt <= 0f) return;
            float total = _acc + dt;
            int n = Mathf.FloorToInt(total / SubStep);
            _acc = total - n * SubStep;
            for (int i = 0; i < n; i++) SubStepOnce();
        }

        void SubStepOnce()
        {
            Time += SubStep;
            Schedule();
            var s = Settings;
            for (int e = 0; e < 2; e++)
            {
                float v = 0f;
                foreach (var a in _active) if ((int)a.ear == e) v += a.Value(Time);
                v = Mathf.Clamp(v, -s.maxDeg, s.maxDeg);
                _body[e] = v;
                // tip: spring on the body angle (semi-implicit Euler, stable at 240 Hz for <= 12 Hz)
                float w = 2f * Mathf.PI * s.tipFreqHz;
                float acc = w * w * (v - _tip[e]) - 2f * s.tipDamping * w * _tipV[e];
                _tipV[e] += acc * SubStep;
                float springTip = _tip[e] + _tipV[e] * SubStep;
                _tip[e] = springTip;
            }
            _active.RemoveAll(a => Time > a.End + 0.05f);
            // settle exactly to rest (no accumulated error over long runs)
            for (int e = 0; e < 2; e++)
                if (_body[e] == 0f && Mathf.Abs(_tip[e]) < 1e-4f && Mathf.Abs(_tipV[e]) < 1e-3f) { _tip[e] = 0f; _tipV[e] = 0f; }
        }

        /// <summary>Tip angle actually used: blend of the rigid body angle and the spring tip by tipSoftness.</summary>
        public float ShaderTipDeg(EarSide e) => Mathf.Lerp(_body[(int)e], _tip[(int)e], Settings.tipSoftness) + ExternalTipDeg[(int)e];
    }
}
