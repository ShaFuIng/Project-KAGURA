using System;
using System.IO;
using UnityEngine;

namespace Kagura.Experiments.FoxTail
{
    /// <summary>
    /// Baked nine-tail motion (Codex nine_tails_v005, selected by the user 2026-12-17; baked by
    /// Evidence/ClaudeCode/HiFiIdle/nine_tails_v005_unity_idle_v001/bake.py). Per tail: the mesh vertices by PNG px, their
    /// Idle canvas px (the user's layout) and 30 Hz canvas offsets over 0..10 s: a fade-in from the Idle, then 6..10 s
    /// loops seamlessly (one 4 s swing). Sampled linearly between frames.
    /// </summary>
    public sealed class FoxTailBakedMotion
    {
        public sealed class Tail
        {
            public int n, verts;
            public Vector2[] uvPx, idle;
            public Half2[] disp;          // frames * verts
        }
        public struct Half2 { public ushort x, y; }

        public int Fps, Frames, LoopStart, LoopFrames;
        public Tail[] Tails = new Tail[FoxTailPaths.TailCount];
        public float LoopStartSeconds => LoopStart / (float)Fps;
        public float LoopSeconds => LoopFrames / (float)Fps;

        public static FoxTailBakedMotion Load(byte[] bytes)
        {
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                if (new string(r.ReadChars(4)) != "KFT5") throw new InvalidDataException("not a KFT5 bake");
                if (r.ReadUInt32() != 1) throw new InvalidDataException("unknown KFT5 version");
                var m = new FoxTailBakedMotion { Fps = (int)r.ReadUInt32(), Frames = (int)r.ReadUInt32(), LoopStart = (int)r.ReadUInt32(), LoopFrames = (int)r.ReadUInt32() };
                int count = (int)r.ReadUInt32();
                for (int t = 0; t < count; t++)
                {
                    var tail = new Tail { n = (int)r.ReadUInt32(), verts = (int)r.ReadUInt32() };
                    tail.uvPx = new Vector2[tail.verts]; tail.idle = new Vector2[tail.verts];
                    for (int v = 0; v < tail.verts; v++) tail.uvPx[v] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    for (int v = 0; v < tail.verts; v++) tail.idle[v] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    tail.disp = new Half2[m.Frames * tail.verts];
                    for (int k = 0; k < tail.disp.Length; k++) tail.disp[k] = new Half2 { x = r.ReadUInt16(), y = r.ReadUInt16() };
                    m.Tails[tail.n - 1] = tail;
                }
                return m;
            }
        }

        /// <summary>Frame position for time t (s): fade-in, then the 4 s loop forever.</summary>
        public float FrameAt(float t)
        {
            if (t <= 0f) return 0f;
            float ls = LoopStartSeconds, ln = LoopSeconds;
            if (t >= ls) t = ls + Mathf.Repeat(t - ls, ln);
            return t * Fps;
        }

        /// <summary>Canvas px of every vertex of tail i at time t (baked order).</summary>
        public void Sample(int i, float t, Vector2[] outPx)
        {
            var tail = Tails[i]; int V = tail.verts;
            float f = FrameAt(t);
            int f0 = Mathf.Min(Frames - 1, Mathf.FloorToInt(f)), f1 = Mathf.Min(Frames - 1, f0 + 1);
            float a = f - f0;
            int o0 = f0 * V, o1 = f1 * V;
            for (int v = 0; v < V; v++)
            {
                var p = tail.disp[o0 + v]; var q = tail.disp[o1 + v];
                float x = Mathf.HalfToFloat(p.x), y = Mathf.HalfToFloat(p.y);
                if (a > 0f) { x += (Mathf.HalfToFloat(q.x) - x) * a; y += (Mathf.HalfToFloat(q.y) - y) * a; }
                outPx[v] = tail.idle[v] + new Vector2(x, y);
            }
        }
    }
}
