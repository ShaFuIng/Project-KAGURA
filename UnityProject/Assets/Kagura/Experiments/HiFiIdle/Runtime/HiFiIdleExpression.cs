using System;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle
{
    // ---------------------------------------------------------------------------------------------
    // Data written by the Editor expression builder (Generated/Expression/hifi_expression_atlas.json).
    // Coordinates are texture pixels with Unity's bottom-left origin.
    // ---------------------------------------------------------------------------------------------

    [Serializable]
    public sealed class ExprChannel
    {
        public string name;
        /// <summary>Crop rectangle in the F01 texture (mask bounding box grown by the atlas padding).</summary>
        public RectInt rect;
    }

    [Serializable]
    public sealed class ExprFrame
    {
        public string name;
        /// <summary>Display time in ms (spirit timeline); 0 for blink states (timing comes from the preset).</summary>
        public int ms;
        /// <summary>Bottom-left of this frame's crop in the atlas, one per channel.</summary>
        public Vector2Int[] atlasPos;
    }

    [Serializable]
    public sealed class ExprSet
    {
        public string id;
        public string maskAsset;
        public string manifestSha256;
        public ExprChannel[] channels;
        public ExprFrame[] frames;
        public int FrameIndex(string n) { for (int i = 0; i < frames.Length; i++) if (frames[i].name == n) return i; return -1; }
    }

    [Serializable]
    public sealed class BlinkSpec
    {
        public string[] order;   // e.g. quarter, half, almost, closed, almost, half, quarter, open
        public int[] msA, msB, msC;
        public int[] Durations(BlinkSpeed s) => s == BlinkSpeed.A ? msA : s == BlinkSpeed.C ? msC : msB;
    }

    [Serializable]
    public sealed class ExprAtlasData
    {
        public int width, height, padding;
        public ExprSet blink;
        public ExprSet spirit;
        public BlinkSpec blinkSpec;
    }

    public enum BlinkSpeed { A = 0, B = 1, C = 2 }

    /// <summary>
    /// Expression settings, saved next to the body preset (Presets/hifi_idle_expression_preset.json).
    /// Field initialisers are the defaults; an older or partial preset keeps them for missing fields.
    /// </summary>
    [Serializable]
    public sealed class ExpressionSettings
    {
        public bool naturalBlink = true;
        public BlinkSpeed blinkSpeed = BlinkSpeed.B;
        public float minInterval = 3f;
        public float maxInterval = 7f;
        [Range(0f, 1f)] public float doubleBlinkChance = 0.05f;
        public float spiritPlaybackSpeed = 1f;
        // Head / shoulder micro motion during the manual v005 performance (candidate, not yet approved).
        // D head / shoulder motion at 1.0x was approved by the user for the showcase on 2026-12-16 (default on).
        public bool headMotion = true;
        [Range(0f, 2f)] public float headMotionAmplitude = 1f;
        public bool shoulderMotion = true;
        [Range(0f, 2f)] public float shoulderMotionAmplitude = 1f;

        public ExpressionSettings Clone() => (ExpressionSettings)MemberwiseClone();
    }

    // ---------------------------------------------------------------------------------------------
    // Natural blink scheduler (pure C#, deterministic with a seed). Times in seconds of idle time.
    // ---------------------------------------------------------------------------------------------
    public sealed class BlinkScheduler
    {
        public enum State { Off, Waiting, Blinking, Suspended }

        public const float DoubleBlinkGapMin = 0.12f, DoubleBlinkGapMax = 0.22f;

        readonly BlinkSpec _spec;
        System.Random _rng;
        int[] _active;          // durations snapshot of the blink in progress (speed changes apply next blink)
        float _elapsedMs, _timer;
        bool _isSecondOfDouble, _pendingDouble;

        public State Current { get; private set; } = State.Off;
        public float TimerRemaining => _timer;
        public float BlinkElapsedMs => _elapsedMs;
        public int BlinksStarted { get; private set; }
        public int DoublesStarted { get; private set; }
        public float LastIntervalDrawn { get; private set; }
        public int ActiveTotalMs { get { if (_active == null) return 0; int t = 0; foreach (var d in _active) t += d; return t; } }

        public BlinkScheduler(BlinkSpec spec, int seed) { _spec = spec; _rng = new System.Random(seed); }
        public void Reseed(int seed) => _rng = new System.Random(seed);

        float Range(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        /// <summary>Apply the enable switch. Enabling draws a fresh full interval; disabling stops everything.</summary>
        public void SetEnabled(bool on, ExpressionSettings s)
        {
            if (!on) { Current = State.Off; _active = null; _pendingDouble = false; return; }
            if (Current == State.Off) DrawInterval(s);
        }

        void DrawInterval(ExpressionSettings s)
        {
            float lo = Mathf.Max(0.2f, Mathf.Min(s.minInterval, s.maxInterval)), hi = Mathf.Max(lo, s.maxInterval);
            _timer = LastIntervalDrawn = Range(lo, hi);
            Current = State.Waiting;
            _active = null;
        }

        /// <summary>v005 takes over: cancel the blink in progress and any pending double blink, stop the clock.</summary>
        public void Suspend() { if (Current != State.Off) Current = State.Suspended; _active = null; _pendingDouble = false; _elapsedMs = 0f; }

        /// <summary>After v005: if blinking is on, start again with a complete new interval (no immediate blink).</summary>
        public void ResumeAfterExpression(ExpressionSettings s)
        {
            if (!s.naturalBlink) { Current = State.Off; return; }
            DrawInterval(s);
        }

        public bool BlinkNow(ExpressionSettings s)
        {
            if (Current == State.Suspended) return false;
            StartBlink(s, false);
            return true;
        }

        void StartBlink(ExpressionSettings s, bool second)
        {
            _active = (int[])_spec.Durations(s.blinkSpeed).Clone();
            _elapsedMs = 0f;
            _isSecondOfDouble = second;
            Current = State.Blinking;
            BlinksStarted++;
            if (second) DoublesStarted++;
        }

        public void Tick(float dt, ExpressionSettings s)
        {
            switch (Current)
            {
                case State.Waiting:
                    _timer -= dt;
                    if (_timer <= 0f)
                    {
                        bool second = _pendingDouble;
                        _pendingDouble = false;
                        StartBlink(s, second);
                    }
                    break;
                case State.Blinking:
                    _elapsedMs += dt * 1000f;
                    if (_elapsedMs >= ActiveTotalMs)
                    {
                        _active = null;
                        if (!_isSecondOfDouble && _rng.NextDouble() < s.doubleBlinkChance)
                        {
                            _pendingDouble = true;
                            _timer = Range(DoubleBlinkGapMin, DoubleBlinkGapMax);
                            Current = State.Waiting;
                        }
                        else DrawInterval(s);
                    }
                    break;
            }
        }

        /// <summary>Current eye state name from the blink order (null = open / no override).</summary>
        public string CurrentStateName()
        {
            if (Current != State.Blinking || _active == null) return null;
            float t = _elapsedMs;
            for (int i = 0; i < _active.Length; i++)
            {
                if (t < _active[i]) return _spec.order[i] == "open" ? null : _spec.order[i];
                t -= _active[i];
            }
            return null;
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Manual v005 performance player: one play per trigger, variable ms per frame (cumulative time).
    // ---------------------------------------------------------------------------------------------
    public sealed class SpiritPlayer
    {
        public enum State { Idle, Playing, Paused }

        readonly int[] _ms;
        readonly int[] _start;
        public int TotalMs { get; }
        public State Current { get; private set; } = State.Idle;
        public float ElapsedMs { get; private set; }
        public int Plays { get; private set; }
        public event Action Started, Finished;

        public SpiritPlayer(ExprSet set)
        {
            _ms = new int[set.frames.Length];
            _start = new int[set.frames.Length];
            int t = 0;
            for (int i = 0; i < _ms.Length; i++) { _start[i] = t; _ms[i] = set.frames[i].ms; t += _ms[i]; }
            TotalMs = t;
        }

        public int FrameCount => _ms.Length;
        public int FrameStartMs(int i) => _start[Mathf.Clamp(i, 0, _start.Length - 1)];

        public int FrameAt(float ms)
        {
            if (ms <= 0f) return 0;
            for (int i = _ms.Length - 1; i >= 0; i--) if (ms >= _start[i]) return i;
            return 0;
        }

        public int CurrentFrame => FrameAt(ElapsedMs);

        /// <summary>Starts from the beginning. Ignored while already playing (no stacked performances).</summary>
        public bool Play()
        {
            if (Current == State.Playing) return false;
            if (Current == State.Paused) { Current = State.Playing; return true; }
            ElapsedMs = 0f;
            Current = State.Playing;
            Plays++;
            Started?.Invoke();
            return true;
        }

        public void Stop()
        {
            if (Current == State.Idle) return;
            Current = State.Idle;
            ElapsedMs = 0f;
            Finished?.Invoke();
        }

        public void TogglePause()
        {
            if (Current == State.Playing) Current = State.Paused;
            else if (Current == State.Paused) Current = State.Playing;
        }

        /// <summary>Scrub / step: enters the performance paused at the start of frame i.</summary>
        public void Seek(int frame)
        {
            frame = Mathf.Clamp(frame, 0, _ms.Length - 1);
            if (Current == State.Idle) { Plays++; Started?.Invoke(); }
            Current = State.Paused;
            ElapsedMs = _start[frame];
        }

        public void Tick(float dtSeconds, float speed)
        {
            if (Current != State.Playing) return;
            ElapsedMs += dtSeconds * 1000f * Mathf.Max(0f, speed);
            if (ElapsedMs >= TotalMs) { Current = State.Idle; ElapsedMs = 0f; Finished?.Invoke(); }
        }
    }

    /// <summary>
    /// Candidate head / shoulder micro motion for the v005 performance (px, texture space, +y up), as a
    /// function of the performance time. Restrained: the head sinks a little while chuckling with closed
    /// eyes (3650-4190 ms), rises slowly on the half-open look back (4190-5130), and settles by 5880.
    /// Shoulders give two tiny chuckle lifts. Zero amplitude = pure expression.
    /// </summary>
    public static class SpiritMotion
    {
        public const float HeadSinkPx = 2.0f;
        public const float ShoulderLiftPx = 0.8f;

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        public static float HeadY(float ms)
        {
            if (ms < 3650f) return 0f;
            if (ms < 3950f) return -HeadSinkPx * Ease((ms - 3650f) / 300f);
            if (ms < 4190f) return -HeadSinkPx;
            if (ms < 5130f) return -HeadSinkPx * (1f - Ease((ms - 4190f) / 940f)) + 0.2f * HeadSinkPx * Mathf.Sin(Mathf.PI * Ease((ms - 4190f) / 940f));
            return 0f; // settled before "back to idle" (5880-6700)
        }

        public static float ShoulderY(float ms)
        {
            if (ms < 3650f || ms >= 4310f) return 0f;
            float u = (ms - 3650f) / 330f; // two pulses over ~660 ms
            return ShoulderLiftPx * Mathf.Abs(Mathf.Sin(Mathf.PI * u)) * (u < 1f ? 1f : 0.7f);
        }
    }
}
