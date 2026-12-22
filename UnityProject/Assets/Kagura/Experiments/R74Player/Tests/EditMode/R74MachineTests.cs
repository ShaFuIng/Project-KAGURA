using NUnit.Framework;
using UnityEngine;

namespace Kagura.Experiments.R74Player.Tests
{
    /// <summary>The C# port must reproduce the approved replay: the Codex capture key script
    /// (Tools/KaguraRig/R74/capture.js) driven through R74Machine at step(1/30) gives replay.json tick for tick.</summary>
    public sealed class R74MachineTests
    {
        static R74Data Load()
        {
            var json = Resources.Load<TextAsset>(R74Player.ResourceFolder + "r74_data");
            Assert.IsNotNull(json, "Resources/R74/r74_data.json");
            return JsonUtility.FromJson<R74Data>(json.text);
        }

        [Test]
        public void Data_Contract()
        {
            var d = Load();
            Assert.AreEqual(1885, d.frameCount);
            Assert.AreEqual(33, d.clips.Length);
            Assert.AreEqual(991, d.replay.Length);
            int n = 0; foreach (var p in d.packs) { Assert.AreEqual(n, p.first); n += p.count; }
            Assert.AreEqual(1885, n);
            foreach (var p in d.packs) Assert.IsNotNull(Resources.Load<TextAsset>(R74Player.ResourceFolder + p.file.Replace(".bytes", "")), p.file);
            Assert.IsNotNull(Resources.Load<AudioClip>(R74Player.ResourceFolder + "Mechanism"));
        }

        [Test]
        public void CodexKeyScript_Reproduces_ReplayJson()
        {
            var d = Load();
            var m = new R74Machine(d);
            int ticks = 0, mismatches = 0; string first = null;
            m.Motion(1);              // key('KeyD') before the first step
            m.Step(0);
            for (int i = 0; i < 1500; i++)
            {
                var s = m.s;
                if (s.mode == R74Mode.Closed && !s.combo && s.phase == R74Phase.Walk && s.i == 71) m.Command("action");
                if (s.mode == R74Mode.Open && s.phase == R74Phase.Walk && s.i == 83) m.Motion(0);
                if (s.mode == R74Mode.Open && s.phase == R74Phase.Idle && s.i == 42 && !s.combo) m.Command("action");
                if (s.mode == R74Mode.Closed && s.phase == R74Phase.Idle && i > 500 && s.i == 10) break;
                double last = m.s.world;
                m.Step(1.0 / 30);
                Assert.LessOrEqual(System.Math.Abs(m.s.world - last), 6.001, "step " + i);
                Assert.Less(i, d.replay.Length, "longer than the replay");
                var r = d.replay[i];
                int id = m.Pose(m.s);
                string mode = m.s.mode.ToString().ToLowerInvariant(), phase = m.s.phase.ToString().ToLowerInvariant();
                bool ok = id == r.id && System.Math.Abs(m.s.world - r.x) < 1e-3 && mode == r.mode && phase == r.state && m.s.i == r.frame && m.s.dir == r.direction;
                if (!ok) { mismatches++; if (first == null) first = $"tick {i}: got {mode} {phase} i{m.s.i} d{m.s.dir} id{id} x{m.s.world:F3}, replay {r.mode} {r.state} i{r.frame} d{r.direction} id{r.id} x{r.x:F3}"; }
                int snd = R74Machine.SoundTime(m.s) >= 0 ? (int)System.Math.Round(R74Machine.SoundTime(m.s) * 30) : -1;
                Assert.AreEqual(r.soundFrame, snd, "sound frame tick " + i);
                ticks++;
            }
            Assert.AreEqual(d.replay.Length, ticks, "tick count");
            Assert.AreEqual(0, mismatches, first);
        }

        [Test]
        public void LeftWalk_And_ShortTap_And_Modes()
        {
            var m = new R74Machine(Load());
            // left: back-step, displacement goes negative, every frame id valid
            m.Motion(-1);
            double minX = 0;
            for (int i = 0; i < 400; i++) { m.Step(1.0 / 30); minX = System.Math.Min(minX, m.s.world); Assert.GreaterOrEqual(m.Pose(m.s), 0); }
            Assert.Less(minX, -300, "walks left");
            Assert.AreEqual(-1, m.s.dir);
            m.Motion(0);
            for (int i = 0; i < 200; i++) m.Step(1.0 / 30);
            Assert.AreEqual(R74Phase.Idle, m.s.phase, "stops after release");
            // 1 / 2 switch, Space from free hands only arms
            m.Command("free"); Assert.AreEqual(R74Mode.Free, m.s.mode);
            m.Command("action"); Assert.AreEqual(R74Mode.Closed, m.s.mode); Assert.IsFalse(m.s.combo);
            // Space opens: ready -> opening -> open idle
            m.Command("action");
            for (int i = 0; i < 600 && m.s.mode != R74Mode.Open; i++) m.Step(1.0 / 30);
            Assert.AreEqual(R74Mode.Open, m.s.mode);
            m.Command("armed"); Assert.AreEqual(R74Mode.Open, m.s.mode, "2 does not cancel the open umbrella");
            // P pauses, R resets to the umbrella idle at the start point
            m.Command("pause"); var before = m.s; m.Step(1); Assert.AreEqual(before.i, m.s.i);
            m.Command("reset"); Assert.AreEqual(R74Mode.Closed, m.s.mode); Assert.AreEqual(0, m.s.world); Assert.IsFalse(m.paused);
        }
    }
}
