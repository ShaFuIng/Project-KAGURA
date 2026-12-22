using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kagura.Experiments.FoxTail.EditorTools;
using Kagura.Experiments.HiFiIdle.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Kagura.Experiments.FoxTail.Tests
{
    /// <summary>Approved sources, generated rig and body mask of the fox tail phase 1 experiment (run after the builder).</summary>
    public class FoxTailEditModeTests
    {
        [Test]
        public void ApprovedSources_ManifestsFileCountAndSha()
        {
            Assert.DoesNotThrow(() => FoxTailSceneBuilder.VerifyApproved());
            Assert.AreEqual(FoxTailSceneBuilder.ApprovedSha(FoxTailSceneBuilder.BodyManifest, "body_clean_v001.png"),
                HiFiIdleExpressionBuilder.Sha(FoxTailSceneBuilder.Full(FoxTailPaths.BodyPng)), "Generated body is not the approved file");
            for (int n = 1; n <= FoxTailPaths.TailCount; n++)
                Assert.AreEqual(FoxTailSceneBuilder.UseIdleV003 ? FoxTailSceneBuilder.IdlePinned[$"Idle/tail_{n:00}.png"] : FoxTailSceneBuilder.ApprovedSha(FoxTailSceneBuilder.TailManifest, $"tail_{n:00}.png"),
                    HiFiIdleExpressionBuilder.Sha(FoxTailSceneBuilder.Full(FoxTailPaths.TailPng(n))), $"Generated tail_{n:00} is not the approved file");
        }

        [Test]
        public void Import_MatchesF01Settings()
        {
            foreach (var p in new[] { FoxTailPaths.BodyPng, FoxTailPaths.BodyEdgePng }.Concat(Enumerable.Range(1, 9).Select(FoxTailPaths.TailPng)))
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(p);
                Assert.AreEqual(100f, ti.spritePixelsPerUnit, p);
                Assert.AreEqual(new Vector2(0.5f, 0f), ti.spritePivot, p);
                Assert.IsFalse(ti.mipmapEnabled, p);
                Assert.AreEqual(FilterMode.Bilinear, ti.filterMode, p);
                Assert.AreEqual(TextureImporterCompression.Uncompressed, ti.textureCompression, p);
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                Assert.AreEqual(1254, t.width, p); Assert.AreEqual(1254, t.height, p);
            }
        }

        [Test]
        public void Rig_NineTails_GuidesStartAtPivot_HangsDistinct()
        {
            var rig = JsonUtility.FromJson<FoxTailRig>(File.ReadAllText(FoxTailSceneBuilder.Full(FoxTailPaths.RigJson)));
            Assert.AreEqual(9, rig.tails.Count);
            if (FoxTailSceneBuilder.UseIdleV003)
            {
                // approved collapsed Idle: every PNG drawn in place, pivot = hanging point = manifest root, distinct orders behind the body
                foreach (var t in rig.tails)
                {
                    Assert.AreEqual(t.pivot, t.defaultHang, "tail " + t.n);
                    Assert.AreEqual(t.pivot.x, t.guideX[0], 0.5f); Assert.AreEqual(t.pivot.y, t.guideY[0], 0.5f);
                    Assert.AreEqual(552f, t.pivot.y, 0.5f, "roots on the pelvis line");
                    Assert.That(t.order, Is.InRange(1, FoxTailPaths.BodyOrder - 1));
                }
                Assert.AreEqual(9, rig.tails.Select(t => t.order).Distinct().Count());
                Assert.AreEqual(1, rig.Get(7).order, "07 is the back-most"); Assert.AreEqual(9, rig.Get(6).order, "06 is the front-most tail");
                return;
            }
            var six = new[] { 2, 3, 5, 7, 8, 9 };
            foreach (var t in rig.tails)
            {
                Assert.GreaterOrEqual(t.guideX.Length, 2);
                Assert.AreEqual(t.pivot.x, t.guideX[0], 0.5f); Assert.AreEqual(t.pivot.y, t.guideY[0], 0.5f);
                if (six.Contains(t.n)) Assert.AreEqual(new Vector2(627, 627), t.pivot, "local pivot of tail " + t.n);
            }
            Assert.AreEqual(new Vector2(610, 552), rig.Get(6).defaultHang);
            Assert.AreEqual(new Vector2(610, 552), rig.Get(6).pivot);
            Assert.AreEqual(new Vector2(620, 539), rig.Get(1).defaultHang);
            Assert.AreEqual(new Vector2(695, 557), rig.Get(4).defaultHang);
            var hangs = rig.tails.Select(t => t.defaultHang).ToList();
            Assert.AreEqual(hangs.Count, hangs.Distinct().Count(), "two tails share a hanging point");
            // tail 06 guide ends at the drawn tip
            var t6 = rig.Get(6);
            Assert.AreEqual(306f, t6.guideX[t6.guideX.Length - 1], 0.5f); Assert.AreEqual(937f, t6.guideY[t6.guideY.Length - 1], 0.5f);
        }

        [Test]
        public void EdgeBody_IsApprovedBodyPlusF01SamplesOnly()
        {
            var e = HiFiIdleMaskBaker.LoadPng(FoxTailSceneBuilder.Full(FoxTailPaths.BodyEdgePng));
            var b = HiFiIdleMaskBaker.LoadPng(FoxTailSceneBuilder.Full(FoxTailPaths.BodyPng));
            var f = HiFiIdleMaskBaker.LoadPng(FoxTailSceneBuilder.Full(Kagura.Experiments.HiFiIdle.HiFiIdlePaths.SourcePng));
            var ep = e.GetPixels32(); var bp = b.GetPixels32(); var fp = f.GetPixels32();
            Object.DestroyImmediate(e); Object.DestroyImmediate(b); Object.DestroyImmediate(f);
            int changedOpaque = 0, notF01 = 0, restored = 0;
            for (int i = 0; i < ep.Length; i++)
            {
                if (bp[i].a > 0) { if (!ep[i].Equals(bp[i])) changedOpaque++; continue; }
                if (ep[i].a > 0) { restored++; if (!ep[i].Equals(fp[i])) notF01++; }
                else if (ep[i].r != fp[i].r && !(ep[i].Equals(bp[i]))) notF01++;
            }
            Assert.AreEqual(0, changedOpaque, "approved body pixels changed");
            Assert.AreEqual(0, notF01, "restored texels must be F01 samples");
            Assert.Greater(restored, 5000);
        }

        [Test]
        public void BodyMask_HasNoOldTailIds()
        {
            var m = HiFiIdleMaskBaker.LoadPng(FoxTailSceneBuilder.Full(FoxTailPaths.BodyMaskPng));
            var w = HiFiIdleMaskBaker.LoadPng(FoxTailSceneBuilder.Full(FoxTailPaths.BodyWeightsPng));
            var mp = m.GetPixels32(); var wp = w.GetPixels32();
            Object.DestroyImmediate(m); Object.DestroyImmediate(w);
            bool Tail(int id) => id >= 20 && id <= 27;
            int bad = 0;
            for (int i = 0; i < mp.Length; i++)
                if (Tail(mp[i].r) || (wp[i].r > 0 && Tail(mp[i].g)) || (wp[i].g > 0 && Tail(mp[i].b)) || (wp[i].a > 0 && Tail(wp[i].b))) bad++;
            Assert.AreEqual(0, bad, "mask pixels still driven by an old tail id");
            StringAssert.Contains("still referencing ids 20-27: 0", File.ReadAllText(FoxTailSceneBuilder.Full(FoxTailSceneBuilder.BakeReport)));
        }

        [Test]
        public void Defaults_SingleMainTail_DistinctOrdersBehindBody()
        {
            var d = FoxTailController.DefaultTails();
            Assert.AreEqual(1, d.Count(t => t.visible));
            Assert.IsTrue(d[FoxTailPaths.MainTail - 1].visible);
            Assert.AreEqual(9, d.Select(t => t.order).Distinct().Count());
            Assert.IsTrue(d.All(t => t.order < FoxTailPaths.BodyOrder));
            Assert.AreEqual(9, d.Select(t => Mathf.Round(t.phase * 1000f)).Distinct().Count(), "phases must differ");
        }

        [Test]
        public void Approved_And_Codex_Files_Untouched_ByBuilder()
        {
            // The builder never writes outside FoxTail: the approved PNGs still match their manifests after a build.
            Assert.DoesNotThrow(() => FoxTailSceneBuilder.VerifyApproved());
            Assert.IsTrue(File.Exists(FoxTailSceneBuilder.Full(FoxTailPaths.ScenePath)));
        }
    }
}
