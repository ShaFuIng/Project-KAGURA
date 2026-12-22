using System.Collections.Generic;
using System.Linq;
using Kagura.Experiments.HiFiIdle.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle.Tests
{
    public class HiFiIdleEditModeTests
    {
        static IEnumerable<HiFiIdleMaskBaker.MaskSource> Sources()
        {
            yield return HiFiIdleMaskBaker.MaskSource.Template;
            if (HiFiIdleMaskBaker.CodexPartmapAvailable) yield return HiFiIdleMaskBaker.MaskSource.CodexPartmap;
        }

        static bool IsGround(int id, int index, int w) => HiFiIdleRig.IsGroundPixel(id, index / w + 0.5f);

        [Test]
        public void Shaders_GraphAndHlsl_CompileWithoutErrors()
        {
            foreach (var name in new[] { HiFiIdlePaths.ShaderGraphName, HiFiIdlePaths.HlslShaderName })
            {
                var s = Shader.Find(name);
                Assert.IsNotNull(s, name);
                Assert.IsFalse(ShaderUtil.ShaderHasError(s), name + " has compile errors");
                Assert.IsTrue(s.isSupported, name + " not supported");
            }
        }

        [Test]
        public void Bake_IsDeterministic_AndLabelsEveryOpaquePixel([ValueSource(nameof(Sources))] HiFiIdleMaskBaker.MaskSource source)
        {
            var a = HiFiIdleMaskBaker.Bake(source);
            var b = HiFiIdleMaskBaker.Bake(source);
            CollectionAssert.AreEqual(a.Label, b.Label);
            CollectionAssert.AreEqual(a.LabelB, b.LabelB);
            CollectionAssert.AreEqual(a.Blend, b.Blend);
            CollectionAssert.AreEqual(a.LabelC, b.LabelC);
            CollectionAssert.AreEqual(a.W1, b.W1);
            CollectionAssert.AreEqual(a.W2, b.W2);
            CollectionAssert.AreEqual(a.W3, b.W3);
            var known = new HashSet<int>(a.Rig.parts.Select(p => p.id));
            for (int i = 0; i < a.Label.Length; i++)
                Assert.IsTrue(known.Contains(a.Label[i]), $"pixel {i} has unknown id {a.Label[i]}");
            Debug.Log($"[KAGURA][HiFiIdle] {source}: {a.Rig.parts.Count} parts, {a.UnlabeledOpaqueFilled} opaque px filled by nearest part");
        }

        [Test]
        public void Bake_PinsEverythingWithinHardZoneOfGroundContacts([ValueSource(nameof(Sources))] HiFiIdleMaskBaker.MaskSource source)
        {
            var r = HiFiIdleMaskBaker.Bake(source);
            int w = r.Width, h = r.Height;
            var seeds = new bool[w * h];
            for (int i = 0; i < seeds.Length; i++) seeds[i] = IsGround(r.Label[i], i, w);
            HiFiIdleMaskBaker.Chamfer(seeds, w, h, null, out var dist);
            int checkedPx = 0;
            for (int i = 0; i < seeds.Length; i++)
            {
                if (seeds[i])
                {
                    Assert.IsTrue(r.Blend[i] == 0 && r.Id0[i] == r.Label[i], "ground pixel must not blend");
                    Assert.AreEqual(0, r.StaticDistance[i], "ground pixel must have a zero displacement budget");
                    continue;
                }
                if (dist[i] < HiFiIdleMaskBaker.StaticHardZonePx - 0.01f)
                {
                    checkedPx++;
                    Assert.IsTrue((r.LabelB[i] == 1 || r.LabelB[i] == 2) && r.W1[i] == 255,
                        $"pixel {i % w},{i / w} at {dist[i]:0.0}px from a ground contact is not pinned to the legs / umbrella");
                }
            }
            Assert.Greater(checkedPx, 1000);
        }

        [Test]
        public void Bake_FirmPartsNeverTakeMotionFromSofterNeighbours([ValueSource(nameof(Sources))] HiFiIdleMaskBaker.MaskSource source)
        {
            // Regression: the left shin was dragged by a fox tail behind it (user report 2026-12-15).
            // Firmer parts may take at most 1/16 of a softer neighbour's motion per stiffness step (continuity),
            // i.e. <= ~6 % for one step and well under 1 % for legs vs tails.
            var r = HiFiIdleMaskBaker.Bake(source);
            int bad = 0; float worst = 0f;
            for (int i = 0; i < r.Label.Length; i++)
            {
                int sa = HiFiIdleRig.Stiffness(HiFiIdleRig.KindOf(r.Label[i]));
                float soft = 0f; int minStep = 99;
                if (r.Id0[i] != r.Label[i]) { int s0 = HiFiIdleRig.Stiffness(HiFiIdleRig.KindOf(r.Id0[i])); if (s0 < sa) { soft += 1f - (r.W1[i] + r.W2[i] + r.W3[i]) / 255f; minStep = Mathf.Min(minStep, sa - s0); } }
                if (r.W1[i] > 0) { int sb = HiFiIdleRig.Stiffness(HiFiIdleRig.KindOf(r.LabelB[i])); if (sb < sa) { soft += r.W1[i] / 255f; minStep = Mathf.Min(minStep, sa - sb); } }
                if (r.W2[i] > 0) { int sc = HiFiIdleRig.Stiffness(HiFiIdleRig.KindOf(r.LabelC[i])); if (sc < sa) { soft += r.W2[i] / 255f; minStep = Mathf.Min(minStep, sa - sc); } }
                if (r.W3[i] > 0) { int sd = HiFiIdleRig.Stiffness(HiFiIdleRig.KindOf(r.LabelD[i])); if (sd < sa) { soft += r.W3[i] / 255f; minStep = Mathf.Min(minStep, sa - sd); } }
                if (soft <= 0f) continue;
                // one stiffness step: <= ~12 %; two or more (e.g. legs vs tails): <= 2 %
                float allowed = minStep <= 1 ? 0.12f : 0.02f;
                worst = Mathf.Max(worst, soft);
                if (soft > allowed) bad++;
            }
            Debug.Log($"[KAGURA][HiFiIdle] max weight a firm pixel gives to softer neighbours: {worst:0.000}");
            Assert.AreEqual(0, bad, "firm pixels taking too much motion from softer parts");
        }

        [Test]
        public void Bake_RightArmRootIsTheGripWrist([ValueSource(nameof(Sources))] HiFiIdleMaskBaker.MaskSource source)
        {
            var arm = HiFiIdleMaskBaker.Bake(source).Rig.parts.First(p => p.Kind == PartKind.ArmR);
            Assert.Greater(arm.root.x, arm.tip.x, "arm_R root must be the wrist (screen right), tip the shoulder");
        }

        static HiFiIdleSimulation NewSim(out RigBaked rig)
        {
            rig = HiFiIdleMaskBaker.Bake(HiFiIdleMaskBaker.MaskSource.Template).Rig;
            return new HiFiIdleSimulation(rig);
        }

        static float BreathAt(float t, float period) => 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * t / period);

        [Test]
        public void Simulation_IsFrameRateIndependent()
        {
            var s = IdleSettings.Default; s.wind = 0.6f; s.gust = 1f;
            float[] dts = { 1f / 30f, 1f / 144f };
            var results = new List<Vector4[]>();
            foreach (float dt in dts)
            {
                var sim = NewSim(out _);
                float t = 0f;
                while (t < 8f - 1e-4f) { t += dt; sim.Step(dt, BreathAt(t, 3.75f), s); }
                results.Add((Vector4[])sim.DriverA.Clone());
            }
            float max = 0f;
            for (int i = 0; i < HiFiIdleRig.MaxParts; i++) max = Mathf.Max(max, (results[0][i] - results[1][i]).magnitude);
            Debug.Log($"[KAGURA][HiFiIdle] 30 vs 144 fps max driver difference after 8 s: {max:0.000} px");
            Assert.Less(max, 0.25f);
        }

        [Test]
        public void Simulation_LoopSync_RepeatsExactlyAfterFourBreaths()
        {
            var sim = NewSim(out _);
            var s = IdleSettings.Default; s.loopSync = true;
            float loop = HiFiIdleSimulation.LoopSeconds(s), period = 60f / s.breathBpm;
            const float dt = 1f / 30f;
            int n = Mathf.RoundToInt(loop / dt);
            float t = 0f;
            for (int i = 0; i < 2 * n; i++) { t += dt; sim.Step(dt, BreathAt(t, period), s); }
            var a = (Vector4[])sim.DriverA.Clone(); var c = (Vector4[])sim.DriverC.Clone(); float mp = sim.MicroPhase;
            for (int i = 0; i < n; i++) { t += dt; sim.Step(dt, BreathAt(t, period), s); }
            float maxA = 0f, maxC = 0f;
            int worst = 0;
            for (int i = 0; i < a.Length; i++) { float da = (a[i] - sim.DriverA[i]).magnitude; if (da > maxA) { maxA = da; worst = i; } maxC = Mathf.Max(maxC, (c[i] - sim.DriverC[i]).magnitude); }
            Debug.Log($"[KAGURA][HiFiIdle] loop sync worst part id {worst}: {a[worst]} vs {sim.DriverA[worst]}");
            float dmp = Mathf.Abs(Mathf.Repeat(sim.MicroPhase - mp + 0.5f, 1f) - 0.5f);
            Debug.Log($"[KAGURA][HiFiIdle] loop sync: driver diff after one loop {maxA:0.0000} px, angle/micro {maxC:0.0000}, micro phase {dmp:0.0000}");
            Assert.Less(maxA, 0.05f); Assert.Less(maxC, 0.05f); Assert.Less(dmp, 0.01f);
        }

        [Test]
        public void Simulation_ChainHasDelay_ChestShouldersHeadThenSleevesAndHair()
        {
            var sim = NewSim(out var rig);
            var s = IdleSettings.Unit; s.wind = 0f; s.gust = 0f;
            int chest = rig.parts.First(p => p.Kind == PartKind.Chest).id;
            int armL = rig.parts.First(p => p.Kind == PartKind.ArmL).id;
            int head = rig.parts.First(p => p.Kind == PartKind.Head).id;
            var sleeve = rig.parts.First(p => p.Kind == PartKind.SleeveL);
            var tail = rig.parts.First(p => p.Kind == PartKind.Twintail);
            const float dt = 1f / 240f, period = 3.75f;
            // settle 3 cycles, then record the 4th
            float t = 0f;
            var peak = new Dictionary<string, (float v, float t)>();
            void Rec(string k, float v) { if (!peak.TryGetValue(k, out var p) || v > p.v) peak[k] = (v, t); }
            while (t < 4f * period)
            {
                t += dt;
                sim.Step(dt, BreathAt(t, period), s);
                if (t < 3f * period) continue;
                Rec("chest", sim.FlexOffset(chest).y);
                Rec("shoulder", sim.BaseOffset(armL).y);
                Rec("head", sim.BaseOffset(head).y);
                Rec("sleeveTip", (sim.BaseOffset(sleeve.id) + sim.FlexOffset(sleeve.id)).y);
                Rec("twintailTip", (sim.BaseOffset(tail.id) + sim.FlexOffset(tail.id)).y);
            }
            string Log(string k) => $"{k} {peak[k].v:0.00}px @{(peak[k].t - 3f * period):0.000}s";
            Debug.Log("[KAGURA][HiFiIdle] peaks: " + string.Join(", ", peak.Keys.Select(Log)));
            Assert.Less(peak["chest"].t, peak["shoulder"].t);
            Assert.Less(peak["shoulder"].t, peak["head"].t);
            Assert.Less(peak["shoulder"].t, peak["sleeveTip"].t);
            Assert.Less(peak["head"].t, peak["twintailTip"].t);
            Assert.That(peak["chest"].v, Is.InRange(5f, 9f), "chest rise px");
            Assert.That(peak["head"].v, Is.InRange(1.2f, 3.5f), "head rise px");
            Assert.Less(peak["head"].v, peak["shoulder"].v, "head must move less than the shoulders");
        }

        [Test]
        public void Simulation_GroundContactsStayPut_UmbrellaFollowsHand_TalismanFollowsItsSlider()
        {
            var sim = NewSim(out var rig);
            var s = IdleSettings.Default;
            foreach (var f in typeof(IdleSettings).GetFields()) if (f.Name != "breathBpm" && f.Name != "inertia") f.SetValueDirect(__makeref(s), 2f);
            s.wind = 1f; s.gust = 1f;
            int talisman = rig.parts.First(p => p.Kind == PartKind.Talisman).id;
            var legs = rig.parts.First(p => p.Kind == PartKind.Legs);
            var umbrella = rig.parts.First(p => p.Kind == PartKind.Umbrella);
            var grip = rig.parts.First(p => p.Kind == PartKind.GripHand);
            float maxTal = 0f, maxHand = 0f;
            for (int i = 0; i < 2000; i++)
            {
                sim.Step(1f / 120f, BreathAt(i / 120f, 3f), s);
                Assert.Less(sim.DisplacementNoMicro(legs.id, new Vector2(legs.root.x, HiFiIdleRig.GroundLegsMaxY - 20f)).magnitude, 1e-4f, "boot sole moved");
                Assert.Less(sim.DisplacementNoMicro(umbrella.id, umbrella.root).magnitude, 1e-4f, "umbrella tip moved");
                var hand = sim.DisplacementNoMicro(grip.id, grip.root);
                var umbAtGrip = sim.DisplacementNoMicro(umbrella.id, grip.root);
                Assert.Less(Mathf.Abs(hand.x - umbAtGrip.x), 0.15f, "umbrella must follow the grip hand");
                maxHand = Mathf.Max(maxHand, Mathf.Abs(hand.x));
                maxTal = Mathf.Max(maxTal, sim.BaseOffset(talisman).magnitude);
            }
            Assert.Greater(maxTal, 2f);
            Assert.Greater(maxHand, 0.5f, "grip hand should sway with the body");
            s.talismans = 0f;
            sim.Step(1f / 60f, 0.5f, s);
            Assert.AreEqual(Vector2.zero, sim.BaseOffset(talisman));
            Assert.AreEqual(0f, sim.Angle(talisman));
        }
    }
}
