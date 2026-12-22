using System;
using System.Collections.Generic;

namespace Kagura.Experiments.R74Player
{
    public enum R74Mode { Free, Closed, Open }
    public enum R74Phase { Idle, Start, Walk, Stop, Ready, Unready, Opening, Closing }

    /// <summary>One character state (a copy is advanced for prediction / prefetch).</summary>
    public struct R74State
    {
        public R74Mode mode;
        public R74Phase phase;
        public int i, dir, home, exit;
        public bool combo;
        /// <summary>Accumulated displacement from the start point in source px (replay.json "x").</summary>
        public double world;
    }

    [Serializable] public sealed class R74Pack { public string file; public int first, count; }
    [Serializable] public sealed class R74Clip { public string name; public bool loop; public int[] ids; }
    [Serializable]
    public sealed class R74Sample
    {
        public int tick, id; public float x; public string mode, state; public int frame, direction, soundFrame;
    }

    /// <summary>r74_data.json (written by Evidence/ClaudeCode/R74Unity/tools/r74_build_packs.py).</summary>
    [Serializable]
    public sealed class R74Data
    {
        public string source;
        public int fps, frameCount, texW, texH, audioSamplesPerFrame;
        public float pivotX, pivotY, texelsPerSourcePx, artPxPerSourcePx, pixelsPerUnit;
        public R74Pack[] packs;
        public R74Clip[] clips;
        public R74Sample[] replay;

        Dictionary<string, int[]> _byName;
        public int[] Clip(string name)
        {
            if (_byName == null)
            {
                _byName = new Dictionary<string, int[]>();
                foreach (var c in clips) _byName[c.name] = c.ids;
            }
            if (!_byName.TryGetValue(name, out var ids)) throw new KeyException(name);
            return ids;
        }

        sealed class KeyException : Exception { public KeyException(string n) : base("R74 clip missing: " + n) { } }
    }

    /// <summary>
    /// Direct C# port of the approved R74 controller (Tools/KaguraRig/R74/player.js: fresh / advance / pose / rate /
    /// step / motion / select / command). Same frame choice, same timing rules and the same displacement formulas,
    /// so the Codex key script reproduces replay.json tick for tick (see R74MachineTests). No Unity dependencies.
    /// </summary>
    public sealed class R74Machine
    {
        public const int ReadyN = 43;
        public R74State s;
        /// <summary>Direction key held (-1, 0, 1) and the queued tap (player.js held / queued).</summary>
        public int held, queued;
        public bool keySlow, slowLock, paused;
        public double bank, elapsed;
        public string message = "";

        readonly R74Data _d;
        readonly Dictionary<string, int[]> _clip = new Dictionary<string, int[]>();

        public R74Machine(R74Data data) { _d = data; s = Fresh(R74Mode.Closed); }

        public static R74State Fresh(R74Mode m) => new R74State { mode = m, phase = R74Phase.Idle };

        public static double OffsetStart(double i) { double t = Math.Max(0, i - 47) / 13; return 39 * t * t; }
        public static double OffsetStop(double i) { double u = Math.Min(i, 17); return 6 * u - 3 * u * u / 17; }

        /// <summary>player.js wantMove(): held || queued (the value is a direction).</summary>
        int Moving => held != 0 ? held : queued;
        public bool Slow => keySlow || slowLock;

        static string M(R74Mode m) => m == R74Mode.Free ? "free" : m == R74Mode.Closed ? "closed" : "open";
        public static bool InProgress(R74Phase p) => p == R74Phase.Ready || p == R74Phase.Unready || p == R74Phase.Opening || p == R74Phase.Closing;

        int[] C(string name)
        {
            if (!_clip.TryGetValue(name, out var ids)) { ids = _d.Clip(name); _clip[name] = ids; }
            return ids;
        }

        static void Begin(ref R74State a, R74Phase p, int i = 0) { a.phase = p; a.i = i; a.home = 0; }

        public void Advance(ref R74State a, bool predict)
        {
            int i = a.i, d = a.dir; var m = a.mode;
            int moving = Moving;
            switch (a.phase)
            {
                case R74Phase.Idle:
                {
                    int n = m == R74Mode.Open ? 162 : 120;
                    if (!a.combo && moving == 0) { a.i = (i + 1) % n; a.home = 0; break; }
                    if (m == R74Mode.Open && a.combo)
                    {
                        if (i > 81) i = 162 - i;
                        if (i >= 81) { a.dir = 0; Begin(ref a, R74Phase.Closing, -8); }
                        else a.i = i + 1;
                        break;
                    }
                    if (i == 0)
                    {
                        if (a.combo) { a.dir = 0; Begin(ref a, m == R74Mode.Open ? R74Phase.Closing : R74Phase.Ready); }
                        else { a.exit = 0; a.dir = moving; if (!predict) queued = 0; Begin(ref a, R74Phase.Start); }
                        break;
                    }
                    if (a.home == 0) a.home = i > n / 2.0 ? 1 : -1;
                    a.i = (i + a.home + n) % n;
                    break;
                }
                case R74Phase.Start:
                    a.world += d > 0 ? OffsetStart(i + 1) - OffsetStart(i)
                        : i == 59 ? ((a.combo || held != d) ? OffsetStart(59) - OffsetStart(60) : -6)
                        : OffsetStop(58 - i) - OffsetStop(59 - i);
                    if (++a.i == 60)
                    {
                        if (a.combo || held != d) Begin(ref a, R74Phase.Stop);
                        else Begin(ref a, R74Phase.Walk, d > 0 ? 0 : 119);
                    }
                    break;
                case R74Phase.Walk:
                {
                    bool brake = a.combo || held != d;
                    a.world += 6 * d;
                    int next = (i + d + 120) % 120;
                    if (brake && (d > 0 ? next % 30 == 0 : i % 30 == 0))
                    {
                        a.exit = d < 0 ? i : next;
                        if (d < 0) a.world += 6 + OffsetStart(59) - OffsetStart(60);
                        Begin(ref a, R74Phase.Stop);
                    }
                    else a.i = next;
                    break;
                }
                case R74Phase.Stop:
                    a.world += d > 0 ? OffsetStop(i + 1) - OffsetStop(i) : OffsetStart(Math.Max(0, 58 - i)) - OffsetStart(59 - i);
                    if (++a.i == 60) { a.dir = 0; Begin(ref a, R74Phase.Idle); }
                    break;
                case R74Phase.Ready:
                    if (++a.i == ReadyN - 1) Begin(ref a, R74Phase.Opening);
                    break;
                case R74Phase.Opening:
                    if (++a.i == 315) { a.combo = false; a.mode = R74Mode.Open; a.dir = 0; Begin(ref a, R74Phase.Idle); }
                    break;
                case R74Phase.Closing:
                    if (++a.i == 180) Begin(ref a, R74Phase.Unready);
                    break;
                case R74Phase.Unready:
                    if (++a.i == ReadyN - 1) { a.combo = false; a.mode = R74Mode.Closed; a.dir = 0; Begin(ref a, R74Phase.Idle); }
                    break;
            }
        }

        /// <summary>Frame id (index into manifest frame_files) shown for a state (player.js pose + getPath).</summary>
        public int Pose(R74State a)
        {
            var p = a.phase; int i = a.i, d = a.dir; var m = a.mode;
            if (p == R74Phase.Stop && a.exit != 0 && i < (d < 0 ? 16 : 17))
                return d < 0 ? C(M(m) + "_start" + a.exit)[15 - i] : C(M(m) + "_stop" + a.exit)[i];
            if (d < 0 && (p == R74Phase.Start || p == R74Phase.Stop)) { p = p == R74Phase.Start ? R74Phase.Stop : R74Phase.Start; i = 59 - i; }
            switch (p)
            {
                case R74Phase.Opening: return C("opening")[i];
                case R74Phase.Closing: return C("closing")[i + 8];
                case R74Phase.Ready: return C("ready")[i];
                case R74Phase.Unready: return C("ready")[ReadyN - 1 - i];
                case R74Phase.Walk: return C(M(m) + "_walk")[i];
                case R74Phase.Idle: return C(M(m) + "_idle")[i];
                case R74Phase.Start: return C(M(m) + "_start")[i];
                default: return C(M(m) + "_stop")[i];
            }
        }

        public double Rate(R74State a)
        {
            if (a.phase == R74Phase.Idle && (a.combo || Moving != 0)) return a.mode == R74Mode.Open ? 4 : 3.5;
            if (a.phase == R74Phase.Start && a.i < 41) return 2.5;
            if (a.phase == R74Phase.Stop && a.i > 19) return 1.6;
            return 1;
        }

        /// <summary>player.js step(dt): advance at 30 frames/s times the per-phase rate. Returns frames advanced.</summary>
        public int Step(double dt)
        {
            if (paused) return 0;
            double speed = Slow ? 0.5 : 1;
            elapsed += dt * speed;
            bank = Math.Min(0.18, bank + dt * speed);
            int n = 0;
            while (bank + 1e-8 >= 1 / (30 * Rate(s)))
            {
                double f = 1 / (30 * Rate(s));
                Advance(ref s, false);
                bank -= f; n++;
            }
            return n;
        }

        /// <summary>Mechanism.wav time for the state (opening frame i, closing 405 + i), or -1 for silence.</summary>
        public static double SoundTime(R74State a) =>
            a.phase == R74Phase.Opening ? a.i / 30.0 : a.phase == R74Phase.Closing ? (405 + a.i) / 30.0 : -1;

        public void Motion(int dir)
        {
            if (paused) return;
            held = dir;
            if (dir != 0 && s.phase == R74Phase.Idle && !s.combo) queued = dir;
            if (dir != 0 && s.phase == R74Phase.Stop && !s.combo) queued = dir;
        }

        public void Select(R74Mode mode, bool reset = false)
        {
            if (!reset && (s.mode == mode || mode == R74Mode.Closed && s.mode == R74Mode.Open)) return;
            double world = reset ? 0 : s.world;
            if (reset) { slowLock = false; keySlow = false; paused = false; }
            s = Fresh(mode); s.world = world;
            bank = 0; if (reset) held = 0; queued = 0;
        }

        /// <summary>player.js command(): reset, pause, slow, free, armed, action.</summary>
        public void Command(string id)
        {
            switch (id)
            {
                case "reset": Select(R74Mode.Closed, true); message = "reset to umbrella idle"; return;
                case "pause": paused = !paused; bank = 0; held = 0; queued = 0; return;
                case "slow": slowLock = !slowLock; return;
            }
            if (paused) return;
            if (id == "free" || id == "armed") { Select(id == "free" ? R74Mode.Free : R74Mode.Closed); return; }
            if (id == "action")
            {
                if (s.mode == R74Mode.Free) { Select(R74Mode.Closed); message = "umbrella in hand, Space again to open"; }
                else if (s.combo)
                {
                    if (InProgress(s.phase)) message = "action in progress";
                    else { s.combo = false; message = "cancelled"; }
                }
                else { s.combo = true; queued = 0; s.home = 0; }
            }
        }

        public string Title()
        {
            var a = s;
            string m = a.mode == R74Mode.Free ? "free hands" : a.mode == R74Mode.Closed ? "umbrella" : "umbrella on shoulder";
            string p = a.phase.ToString().ToLowerInvariant();
            if (a.mode == R74Mode.Closed && a.phase == R74Phase.Idle) p = "holding idle";
            if (a.mode == R74Mode.Closed && a.phase == R74Phase.Walk) p = "carry walk";
            if (InProgress(a.phase)) m = "umbrella";
            return m + " / " + p + (a.combo && !InProgress(a.phase) ? (a.mode == R74Mode.Open ? "  (close next)" : "  (open next)") : "");
        }
    }
}
