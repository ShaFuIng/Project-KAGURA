using System.IO;
using System.Linq;
using Kagura.Experiments.HiFiIdle.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle.Tests
{
    /// <summary>V3 expression layer: atlas content, blink scheduler, v005 player and priority rules (no rendering).</summary>
    public class HiFiIdleExpressionEditModeTests
    {
        static ExprAtlasData Data()
        {
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(HiFiIdleExpressionBuilder.AtlasJson);
            Assume.That(ta, Is.Not.Null, "expression atlas not built");
            return JsonUtility.FromJson<ExprAtlasData>(ta.text);
        }

        static Texture2D LoadPng(string full)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            t.LoadImage(File.ReadAllBytes(full), false);
            return t;
        }

        [Test]
        public void Atlas_MatchesApprovedManifests()
        {
            var d = Data();
            Assert.AreEqual(5, d.blink.frames.Length);
            Assert.AreEqual(35, d.spirit.frames.Length);
            Assert.AreEqual(6700, d.spirit.frames.Sum(f => f.ms), "v005 must last 6700 ms");
            CollectionAssert.AreEqual(new[] { "quarter", "half", "almost", "closed", "almost", "half", "quarter", "open" }, d.blinkSpec.order);
            Assert.AreEqual(220, d.blinkSpec.msA.Sum()); Assert.AreEqual(350, d.blinkSpec.msB.Sum()); Assert.AreEqual(480, d.blinkSpec.msC.Sum());
            CollectionAssert.AreEqual(new[] { 50, 40, 30, 80, 40, 50, 60, 0 }, d.blinkSpec.msB);
            // Mask bounding boxes vs the manifests (blink: inclusive corners; v005: exclusive right/bottom), plus 2 px padding.
            const int H = HiFiIdlePaths.SourceSize, P = HiFiIdleExpressionBuilder.Padding;
            RectInt FromTopLeftInclusive(int x0, int y0, int x1, int y1) => new RectInt(x0 - P, H - 1 - (y1 + P), x1 - x0 + 1 + 2 * P, y1 - y0 + 1 + 2 * P);
            Assert.AreEqual(FromTopLeftInclusive(620, 192, 659, 219), d.blink.channels[0].rect);
            Assert.AreEqual(FromTopLeftInclusive(679, 208, 708, 231), d.blink.channels[1].rect);
            Assert.AreEqual(FromTopLeftInclusive(620, 180, 659, 219), d.spirit.channels[0].rect);
            Assert.AreEqual(FromTopLeftInclusive(679, 208, 708, 231), d.spirit.channels[1].rect);
            Assert.AreEqual(FromTopLeftInclusive(653, 239, 676, 249), d.spirit.channels[2].rect);
        }

        [Test]
        public void Atlas_CropsAreExactCopiesOfTheApprovedFrames()
        {
            var d = Data();
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var atlas = LoadPng(Path.Combine(root, HiFiIdleExpressionBuilder.AtlasPng));
            var a = atlas.GetPixels32();
            var f01 = LoadPng(Path.Combine(root, HiFiIdlePaths.SourcePng)).GetPixels32();
            int W = HiFiIdlePaths.SourceSize;
            void Check(ExprSet set, int f, Color32[] src)
            {
                for (int c = 0; c < set.channels.Length; c++)
                {
                    var r = set.channels[c].rect; var at = set.frames[f].atlasPos[c];
                    for (int y = 0; y < r.height; y++)
                    for (int x = 0; x < r.width; x++)
                    {
                        var s = src[(r.y + y) * W + r.x + x]; var t = a[(at.y + y) * atlas.width + at.x + x];
                        Assert.IsTrue(s.r == t.r && s.g == t.g && s.b == t.b, $"{set.id} frame {f} ch {c} pixel {x},{y}");
                    }
                }
            }
            Check(d.blink, d.blink.FrameIndex("open"), f01);
            foreach (var n in new[] { "quarter", "half", "almost", "closed" })
                Check(d.blink, d.blink.FrameIndex(n), LoadPng(Path.GetFullPath(Path.Combine(root, HiFiIdleExpressionBuilder.BlinkDir, $"f01_eye_{n}.png"))).GetPixels32());
            for (int i = 0; i < 35; i += 1)
                Check(d.spirit, i, LoadPng(Path.GetFullPath(Path.Combine(root, HiFiIdleExpressionBuilder.SpiritDir, $"f01_v005_{i + 1:00}.png"))).GetPixels32());
        }

        static (BlinkScheduler b, ExpressionSettings s) NewBlink(int seed = 7)
        {
            var s = new ExpressionSettings();
            var b = new BlinkScheduler(Data().blinkSpec, seed);
            b.SetEnabled(s.naturalBlink, s);
            return (b, s);
        }

        [Test]
        public void Blink_DefaultsAreOnAndB()
        {
            var s = new ExpressionSettings();
            Assert.IsTrue(s.naturalBlink); Assert.AreEqual(BlinkSpeed.B, s.blinkSpeed);
            Assert.AreEqual(3f, s.minInterval); Assert.AreEqual(7f, s.maxInterval); Assert.AreEqual(0.05f, s.doubleBlinkChance, 1e-6f);
            Assert.IsTrue(s.headMotion); Assert.IsTrue(s.shoulderMotion); // approved D 1.0x
            Assert.AreEqual(1f, s.headMotionAmplitude); Assert.AreEqual(1f, s.shoulderMotionAmplitude);
        }

        [TestCase(BlinkSpeed.A, 220), TestCase(BlinkSpeed.B, 350), TestCase(BlinkSpeed.C, 480)]
        public void Blink_FollowsManifestOrderAndMilliseconds(BlinkSpeed speed, int total)
        {
            var (b, s) = NewBlink();
            s.blinkSpeed = speed;
            b.BlinkNow(s);
            var ms = Data().blinkSpec.Durations(speed);
            var order = Data().blinkSpec.order;
            int t = 0;
            for (int i = 0; i < order.Length - 1; i++)
            {
                // sample the middle of each state at 1 ms resolution
                var b2 = NewBlink().b; var s2 = new ExpressionSettings { blinkSpeed = speed }; b2.BlinkNow(s2);
                b2.Tick((t + ms[i] * 0.5f) / 1000f, s2);
                Assert.AreEqual(order[i], b2.CurrentStateName(), $"{speed} state {i} at {t + ms[i] * 0.5f} ms");
                t += ms[i];
            }
            Assert.AreEqual(total, t);
            b.Tick((total - 1) / 1000f, s);
            Assert.AreEqual(BlinkScheduler.State.Blinking, b.Current);
            b.Tick(2f / 1000f, s);
            Assert.AreNotEqual(BlinkScheduler.State.Blinking, b.Current, "blink must end after the total time");
        }

        [Test]
        public void Blink_SpeedChangeAppliesToNextBlinkOnly()
        {
            var (b, s) = NewBlink();
            s.blinkSpeed = BlinkSpeed.C; b.BlinkNow(s);
            s.blinkSpeed = BlinkSpeed.A; // change mid-blink
            b.Tick(0.3f, s);
            Assert.AreEqual(BlinkScheduler.State.Blinking, b.Current, "current blink keeps the C timing (480 ms)");
            Assert.AreEqual(480, b.ActiveTotalMs);
            b.Tick(0.2f, s);
            Assert.AreNotEqual(BlinkScheduler.State.Blinking, b.Current);
            b.BlinkNow(s);
            Assert.AreEqual(220, b.ActiveTotalMs);
        }

        [Test]
        public void Blink_IntervalsAreRandomWithinRange_DoubleBlinkNearFivePercent()
        {
            var (b, s) = NewBlink(123);
            const float dt = 1f / 120f;
            float t = 0f, lastEnd = -1f, minGap = 99f, maxGap = 0f, sumGap = 0f; int gaps = 0;
            var state = b.Current;
            int blinks = 0;
            while (blinks < 3000)
            {
                b.Tick(dt, s); t += dt;
                if (state != BlinkScheduler.State.Blinking && b.Current == BlinkScheduler.State.Blinking) blinks++;
                if (state == BlinkScheduler.State.Blinking && b.Current == BlinkScheduler.State.Waiting && b.TimerRemaining > 1f)
                {
                    float iv = b.LastIntervalDrawn;
                    minGap = Mathf.Min(minGap, iv); maxGap = Mathf.Max(maxGap, iv); sumGap += iv; gaps++;
                }
                state = b.Current;
            }
            float ratio = b.DoublesStarted / (float)(b.BlinksStarted - b.DoublesStarted);
            Debug.Log($"[KAGURA][HiFiIdle] blink: {b.BlinksStarted} blinks, {b.DoublesStarted} doubles ({ratio:P1}); intervals {minGap:0.00}-{maxGap:0.00} s, mean {sumGap / gaps:0.00} s over {gaps}");
            Assert.GreaterOrEqual(minGap, 3f); Assert.LessOrEqual(maxGap, 7f);
            Assert.That(sumGap / gaps, Is.InRange(4.8f, 5.2f));
            Assert.That(ratio, Is.InRange(0.035f, 0.065f));
        }

        [Test]
        public void Spirit_PlaysOnce_6700ms_ByCumulativeTime()
        {
            var d = Data();
            var p = new SpiritPlayer(d.spirit);
            Assert.AreEqual(6700, p.TotalMs);
            int finished = 0; p.Finished += () => finished++;
            Assert.IsTrue(p.Play());
            Assert.IsFalse(p.Play(), "a second Play while playing must be ignored");
            int start = 0;
            for (int i = 0; i < d.spirit.frames.Length; i++)
            {
                Assert.AreEqual(i, p.FrameAt(start), $"frame {i} start");
                Assert.AreEqual(i, p.FrameAt(start + d.spirit.frames[i].ms - 0.5f), $"frame {i} end");
                start += d.spirit.frames[i].ms;
            }
            // 30 fps: finishes on the frame that reaches 6700 ms, exactly once, then stays idle
            int ticks = 0;
            while (p.Current == SpiritPlayer.State.Playing && ticks < 1000) { p.Tick(1f / 30f, 1f); ticks++; }
            Assert.That(ticks, Is.InRange(201, 202), "6700 ms at 30 fps (float accumulation)");
            Assert.AreEqual(1, finished);
            for (int i = 0; i < 600; i++) p.Tick(1f / 30f, 1f);
            Assert.AreEqual(SpiritPlayer.State.Idle, p.Current, "no looping");
            Assert.AreEqual(1, p.Plays);
        }

        [Test]
        public void Spirit_PauseResumeStopSeek()
        {
            var p = new SpiritPlayer(Data().spirit);
            p.Play(); p.Tick(1.0f, 1f);
            p.TogglePause(); float t = p.ElapsedMs; p.Tick(1f, 1f);
            Assert.AreEqual(t, p.ElapsedMs, "paused");
            p.TogglePause(); p.Tick(0.1f, 1f); Assert.Greater(p.ElapsedMs, t);
            p.Seek(19); Assert.AreEqual(SpiritPlayer.State.Paused, p.Current); Assert.AreEqual(19, p.CurrentFrame);
            p.Stop(); Assert.AreEqual(SpiritPlayer.State.Idle, p.Current); Assert.AreEqual(0f, p.ElapsedMs);
        }

        static HiFiIdleExpressionController NewController(bool blinkOn)
        {
            var go = new GameObject("expr-test");
            var e = go.AddComponent<HiFiIdleExpressionController>();
            e.usePreset = false; e.seed = 99;
            e.atlasJson = AssetDatabase.LoadAssetAtPath<TextAsset>(HiFiIdleExpressionBuilder.AtlasJson);
            e.settings = new ExpressionSettings { naturalBlink = blinkOn };
            e.EnsureInitialised();
            return e;
        }

        /// <summary>A script reload in Play Mode keeps the serialisable atlas data but drops the schedulers
        /// (Editor.log, 2026-12-17: ~1.66M NullReferenceExceptions from Step / TryGetActiveFrame / StatusText).</summary>
        [Test]
        public void ReloadInPlay_SchedulersLost_RecoversWithoutExceptions()
        {
            var e = NewController(true);
            try
            {
                var t = typeof(HiFiIdleExpressionController);
                t.GetProperty("Blink").SetValue(e, null); t.GetProperty("Spirit").SetValue(e, null);
                Assert.IsNotNull(e.Data); Assert.IsFalse(e.Ready);
                Assert.DoesNotThrow(() => { e.TryGetActiveFrame(out _, out _); e.StatusText(); e.Step(0.1f); });
                Assert.IsTrue(e.Ready, "re-initialised");
                t.GetProperty("Blink").SetValue(e, null); t.GetProperty("Spirit").SetValue(e, null); t.GetProperty("Data").SetValue(e, null);
                Assert.DoesNotThrow(() => { e.StatusText(); e.BlinkNow(); e.SetNaturalBlink(true); e.PlaySpirit(); e.StopSpirit(); e.ResetExpression(); });
                Assert.IsTrue(e.Ready);
                e.atlasJson = null; t.GetProperty("Blink").SetValue(e, null);
                Assert.DoesNotThrow(() => { e.Step(0.1f); e.TryGetActiveFrame(out _, out _); e.StatusText(); e.PlaySpirit(); e.BlinkNow(); e.SetNaturalBlink(false); e.ResetExpression(); });
            }
            finally { Object.DestroyImmediate(e.gameObject); }
        }

        [Test]
        public void Priority_V005DuringBlink_TakesOver_ThenFreshInterval()
        {
            var e = NewController(true);
            try
            {
                e.BlinkNow(); e.Step(0.1f);
                Assert.AreEqual(BlinkScheduler.State.Blinking, e.Blink.Current);
                e.PlaySpirit();
                Assert.AreEqual(BlinkScheduler.State.Suspended, e.Blink.Current, "blink cancelled");
                Assert.IsTrue(e.TryGetActiveFrame(out var set, out _) && set == e.Data.spirit, "v005 owns the face");
                e.BlinkNow(); Assert.AreEqual(BlinkScheduler.State.Suspended, e.Blink.Current, "Blink now ignored during v005");
                for (int i = 0; i < 300 && e.Spirit.Current != SpiritPlayer.State.Idle; i++) e.Step(1f / 30f);
                Assert.AreEqual(SpiritPlayer.State.Idle, e.Spirit.Current);
                Assert.AreEqual(BlinkScheduler.State.Waiting, e.Blink.Current);
                Assert.GreaterOrEqual(e.Blink.TimerRemaining, e.settings.minInterval - 0.05f, "full new interval, no immediate blink");
                Assert.IsFalse(e.TryGetActiveFrame(out _, out _), "back to F01");
            }
            finally { Object.DestroyImmediate(e.gameObject); }
        }

        [Test]
        public void Priority_BlinkOffStaysOffAfterV005()
        {
            var e = NewController(false);
            try
            {
                e.PlaySpirit();
                for (int i = 0; i < 300 && e.Spirit.Current != SpiritPlayer.State.Idle; i++) e.Step(1f / 30f);
                Assert.AreEqual(BlinkScheduler.State.Off, e.Blink.Current);
                Assert.IsFalse(e.settings.naturalBlink);
                e.PlaySpirit(); e.Step(0.5f); e.StopSpirit();
                Assert.AreEqual(BlinkScheduler.State.Off, e.Blink.Current, "manual stop keeps blink off");
            }
            finally { Object.DestroyImmediate(e.gameObject); }
        }

        [Test]
        public void V005_NeverStartsByItself_StartResetOrPreset()
        {
            var e = NewController(true);
            try
            {
                for (int i = 0; i < 300 * 30; i++) e.Step(1f / 30f); // 5 minutes of idle
                Assert.AreEqual(0, e.Spirit.Plays, "no automatic v005");
                e.ResetExpression(); e.Step(1f);
                Assert.AreEqual(0, e.Spirit.Plays, "Reset does not play v005");
                e.LoadPreset(); e.Step(1f);
                Assert.AreEqual(0, e.Spirit.Plays, "preset load does not play v005");
                Assert.Greater(e.Blink.BlinksStarted, 30, "natural blink kept running");
            }
            finally { Object.DestroyImmediate(e.gameObject); }
        }

        [Test]
        public void HeadShoulderMotion_ZeroOutsidePerformance_AndRestrained()
        {
            float maxHead = 0f, maxShoulder = 0f;
            for (int ms = 0; ms <= 6700; ms += 5)
            {
                maxHead = Mathf.Max(maxHead, Mathf.Abs(SpiritMotion.HeadY(ms)));
                maxShoulder = Mathf.Max(maxShoulder, Mathf.Abs(SpiritMotion.ShoulderY(ms)));
                if (ms < 3650 || ms >= 5880) Assert.AreEqual(0f, SpiritMotion.HeadY(ms), $"head still at {ms}");
            }
            Assert.LessOrEqual(maxHead, SpiritMotion.HeadSinkPx * 1.21f);
            Assert.LessOrEqual(maxShoulder, SpiritMotion.ShoulderLiftPx + 1e-4f);
            Assert.AreEqual(0f, SpiritMotion.HeadY(6700)); Assert.AreEqual(0f, SpiritMotion.ShoulderY(6700));
        }
    }
}
