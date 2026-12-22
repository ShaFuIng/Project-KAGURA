using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle.Tests
{
    /// <summary>W01 fox-ear autonomous motion model (no Unity scene needed).</summary>
    public class HiFiEarMotionTests
    {
        const float Hour = 3600f;

        static HiFiEarMotion Run(EarSettings s, int seed, float seconds, float dt = 1f / 60f, List<(float t, float l, float r)> trace = null)
        {
            var m = new HiFiEarMotion(s, seed);
            int n = Mathf.RoundToInt(seconds / dt);
            for (int i = 0; i < n; i++) { m.Step(dt); trace?.Add((m.Time, m.BodyDeg(EarSide.Left), m.BodyDeg(EarSide.Right))); }
            return m;
        }

        static string Sig(HiFiEarMotion m) => string.Join(";", m.Log.Select(e => $"{e.start:0.0000}{e.ear}{e.kind}{e.amp:0.000}"));

        [Test]
        public void SameSeed_SameEvents_DifferentSeed_Differs()
        {
            var a = Run(new EarSettings(), 7, 600f); var b = Run(new EarSettings(), 7, 600f); var c = Run(new EarSettings(), 8, 600f);
            Assert.AreEqual(Sig(a), Sig(b));
            Assert.AreNotEqual(Sig(a), Sig(c));
            Assert.Greater(a.Log.Count, 50);
        }

        [Test]
        public void FrameRate_Independent()
        {
            var t60 = new List<(float, float, float)>(); var t120 = new List<(float, float, float)>();
            var a = Run(new EarSettings(), 3, 120f, 1f / 60f, t60); var b = Run(new EarSettings(), 3, 120f, 1f / 120f, t120);
            Assert.AreEqual(Sig(a), Sig(b));
            for (int i = 0; i < t60.Count; i++) { Assert.AreEqual(t60[i].Item2, t120[2 * i + 1].Item2, 1e-4f); Assert.AreEqual(t60[i].Item3, t120[2 * i + 1].Item3, 1e-4f); }
        }

        [Test]
        public void Rates_Amplitudes_AndShapes_InSpec()
        {
            var s = new EarSettings();
            var m = Run(s, 11, Hour);
            var turns = m.Log.Where(e => e.kind == EarEventKind.Turn).ToList();
            var flicks = m.Log.Where(e => e.kind == EarEventKind.Flick).ToList();
            var symp = m.Log.Where(e => e.kind == EarEventKind.Sympathetic).ToList();
            TestContext.WriteLine($"1 h: turns {turns.Count}, flicks {flicks.Count}, sympathetic {symp.Count}");
            Assert.That(turns.Count, Is.InRange(Hour / 9f * 0.85f, Hour / 5f * 1.05f), "micro-turn every 5-9 s");
            Assert.That(flicks.Count, Is.InRange(Hour / 20f * 0.85f, Hour / 12f * 1.05f), "flick every 12-20 s");
            foreach (var t in turns)
            {
                float a = Mathf.Abs(t.amp);
                Assert.That(a, Is.InRange(0.75f * 3f - 1e-3f, 5f + 1e-3f));
                Assert.That(t.rise, Is.InRange(0.2f, 0.3f)); Assert.That(t.hold, Is.InRange(0.3f, 0.6f)); Assert.That(t.fall, Is.InRange(0.3f, 0.5f));
            }
            foreach (var f in flicks)
            {
                Assert.That(Mathf.Abs(f.amp), Is.InRange(8f * 0.9f - 1e-3f, 8f * 1.1f + 1e-3f));
                Assert.That(f.rise, Is.InRange(0.06f, 0.12f)); Assert.That(f.fall, Is.InRange(0.4f, 0.6f));
                // shape: peak = amp at the end of the fast part, one rebound of `rebound` x amp, back to exactly 0
                Assert.AreEqual(f.amp, f.Value(f.start + f.rise), 1e-3f);
                float min = 0f; for (float u = f.start + f.rise; u <= f.End; u += 0.002f) min = Mathf.Min(min, f.Value(u) * Mathf.Sign(f.amp));
                Assert.AreEqual(-s.rebound * Mathf.Abs(f.amp), min, 0.05f * Mathf.Abs(f.amp));
                Assert.AreEqual(0f, f.Value(f.End + 0.001f));
            }
            foreach (var y in symp)
            {
                var cause = m.Log.Where(e => e.kind != EarEventKind.Sympathetic && e.ear != y.ear && e.start <= y.start).OrderBy(e => y.start - e.start).First();
                Assert.That(y.start - cause.start, Is.InRange(0.15f - 1e-3f, 0.3f + 1e-3f));
                Assert.That(Mathf.Abs(y.amp) / Mathf.Abs(cause.amp), Is.InRange(0.2f - 1e-3f, 0.4f + 1e-3f));
            }
        }

        [Test]
        public void Left_Right_Independent_NotAlternating_NoDoubleFlicks()
        {
            var m = Run(new EarSettings(), 21, Hour);
            var prim = m.Log.Where(e => e.kind != EarEventKind.Sympathetic).OrderBy(e => e.start).ToList();
            int left = prim.Count(e => e.ear == EarSide.Left);
            Assert.That(left / (float)prim.Count, Is.InRange(0.35f, 0.65f));
            int repeats = 0; for (int i = 1; i < prim.Count; i++) if (prim[i].ear == prim[i - 1].ear) repeats++;
            Assert.Greater(repeats, prim.Count / 5, "the same ear may move twice in a row (no fixed alternation)");
            var fl = m.Log.Where(e => e.kind == EarEventKind.Flick).ToList();
            foreach (var a in fl) foreach (var b in fl) if (a.ear != b.ear) Assert.IsFalse(a.start < b.End && b.start < a.End, "two ears flick together");
            // primary events never overlap on one ear
            foreach (var side in new[] { EarSide.Left, EarSide.Right })
            {
                var es = prim.Where(e => e.ear == side).ToList();
                for (int i = 1; i < es.Count; i++) Assert.GreaterOrEqual(es[i].start, es[i - 1].End - 1e-3f);
            }
            for (int i = 1; i < prim.Count; i++) Assert.GreaterOrEqual(prim[i].start - prim[i - 1].start, new EarSettings().minGapSec - 1e-3f);
        }

        [Test]
        public void Independent_Of_Breath_Phase()
        {
            var m = Run(new EarSettings(), 5, Hour);
            const float breath = 60f / 16f;
            var bins = new int[4];
            var prim = m.Log.Where(e => e.kind != EarEventKind.Sympathetic).ToList();
            foreach (var e in prim) bins[Mathf.Min(3, (int)(Mathf.Repeat(e.start, breath) / breath * 4f))]++;
            TestContext.WriteLine("event start per breath quarter: " + string.Join(",", bins));
            foreach (var b in bins) Assert.That(b / (float)prim.Count, Is.InRange(0.15f, 0.35f));
        }

        [Test]
        public void Capped_ReturnsToRest_NoDrift_AfterAnHour()
        {
            var s = new EarSettings { frequency = 3f };
            var m = new HiFiEarMotion(s, 99);
            float maxAbs = 0f;
            for (int i = 0; i < Hour * 60; i++) { m.Step(1f / 60f); maxAbs = Mathf.Max(maxAbs, Mathf.Abs(m.BodyDeg(EarSide.Left)), Mathf.Abs(m.BodyDeg(EarSide.Right))); }
            Assert.LessOrEqual(maxAbs, s.maxDeg + 1e-4f);
            m.TriggerFlick(EarSide.Left); m.TriggerFlick(EarSide.Left); m.TriggerTurn(EarSide.Left); // forced overlap: capped
            for (int i = 0; i < 30; i++) { m.Step(1f / 60f); Assert.LessOrEqual(Mathf.Abs(m.BodyDeg(EarSide.Left)), s.maxDeg + 1e-4f); }
            s.autonomous = false;
            for (int i = 0; i < 300; i++) m.Step(1f / 60f);
            foreach (var e in new[] { EarSide.Left, EarSide.Right })
            {
                Assert.AreEqual(0f, m.BodyDeg(e), "body back to exactly 0");
                Assert.AreEqual(0f, m.TipDeg(e), "tip spring settled to exactly 0");
                Assert.AreEqual(0f, m.ShaderTipDeg(e));
            }
        }

        [Test]
        public void Switches_Turns_Flicks_Autonomous()
        {
            Assert.IsFalse(Run(new EarSettings { flicks = false }, 1, 600f).Log.Any(e => e.kind == EarEventKind.Flick));
            Assert.IsFalse(Run(new EarSettings { turns = false }, 1, 600f).Log.Any(e => e.kind == EarEventKind.Turn));
            Assert.AreEqual(0, Run(new EarSettings { autonomous = false }, 1, 600f).Log.Count);
            var m = new HiFiEarMotion(new EarSettings { autonomous = false }, 1);
            m.TriggerTurn(EarSide.Right); m.Step(0.27f);
            Assert.Greater(m.BodyDeg(EarSide.Right), 2.5f, "manual trigger works while autonomous is off");
            Assert.AreEqual(0f, m.BodyDeg(EarSide.Left));
        }

        [Test]
        public void Tip_Lags_And_Overshoots_A_Little()
        {
            var m = new HiFiEarMotion(new EarSettings { autonomous = false }, 1);
            m.TriggerFlick(EarSide.Left);
            float tBody = 0f, tTip = 0f, maxBody = 0f, maxTip = 0f;
            for (int i = 0; i < 240; i++)
            {
                m.Step(1f / 240f);
                if (m.BodyDeg(EarSide.Left) > maxBody) { maxBody = m.BodyDeg(EarSide.Left); tBody = m.Time; }
                if (m.ShaderTipDeg(EarSide.Left) > maxTip) { maxTip = m.ShaderTipDeg(EarSide.Left); tTip = m.Time; }
            }
            TestContext.WriteLine($"body peak {maxBody:0.00} at {tBody:0.000}s, tip peak {maxTip:0.00} at {tTip:0.000}s");
            Assert.Greater(tTip, tBody, "tip arrives later");
            Assert.That(maxTip / maxBody, Is.InRange(0.85f, 1.15f), "soft, not rubbery");
        }
    }
}
