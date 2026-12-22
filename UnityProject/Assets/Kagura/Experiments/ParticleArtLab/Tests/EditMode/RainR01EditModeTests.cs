using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>T06 rain round 1 data checks: the four levels, rates, roof line vs mask_eave / mask_shelter, landing band vs mask_wet.</summary>
    public class RainR01EditModeTests
    {
        static bool[] Mask(string name, out int w, out int h)
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ParticleArtLabPaths.ZoneDApprovedDir, "mask_" + name + ".png"));
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Assert.IsTrue(t.LoadImage(File.ReadAllBytes(path)), path);
            w = t.width; h = t.height;
            var px = t.GetPixels32(); Object.DestroyImmediate(t);
            var m = new bool[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) m[y * w + x] = px[(h - 1 - y) * w + x].a == 255; // top-left rows
            return m;
        }

        [Test]
        public void Levels_And_Rates()
        {
            Assert.AreEqual(0f, RainLabSettings.None); Assert.AreEqual(0.25f, RainLabSettings.Light);
            Assert.AreEqual(0.55f, RainLabSettings.Medium); Assert.AreEqual(0.90f, RainLabSettings.Heavy);
            var s = new RainLabSettings();
            Assert.AreEqual(RainLabSettings.Medium, s.intensity, "scene default = medium (round-1 reference candidate)");
            s.intensity = 0.25f;
            for (int l = 0; l < RainLabSettings.LayerCount; l++) Assert.AreEqual(s.maxRate[l] * 0.25f, s.EffectiveRate(l), 1e-4f);
            s.intensity = 0f;
            for (int l = 0; l < RainLabSettings.LayerCount; l++) Assert.AreEqual(0f, s.EffectiveRate(l));
            Assert.AreEqual("A none", RainLabSettings.LevelName(0f)); Assert.AreEqual("D heavy", RainLabSettings.LevelName(0.9f));
            // plan lengths: far 5-9, mid 10-17, near 18-28 px
            Assert.GreaterOrEqual(s.length[0].x, 5f); Assert.LessOrEqual(s.length[0].y, 9f);
            Assert.GreaterOrEqual(s.length[1].x, 10f); Assert.LessOrEqual(s.length[2].y, 17f);
            Assert.GreaterOrEqual(s.length[3].x, 18f); Assert.LessOrEqual(s.length[3].y, 28f);
        }

        [Test]
        public void RoofLine_Above_Eave_And_Shelter()
        {
            var eave = Mask("eave", out int w, out int h);
            var shelter = Mask("shelter", out _, out _);
            int cols = 0;
            for (int x = 1030; x <= 1495; x++)
            {
                float top = RainZoneD.RoofTop(x);
                Assert.IsFalse(float.IsInfinity(top), "roof must cover x " + x);
                int firstEave = -1, firstShelter = -1;
                for (int y = 0; y < h; y++) { if (firstEave < 0 && eave[y * w + x]) firstEave = y; if (firstShelter < 0 && shelter[y * w + x]) firstShelter = y; }
                if (firstEave >= 0) { Assert.Less(top, firstEave, $"roof top above the eave at x {x}"); cols++; }
                if (firstShelter >= 0) Assert.Less(top, firstShelter, $"roof top above the shelter at x {x}");
            }
            Assert.Greater(cols, 400);
            Assert.IsTrue(float.IsInfinity(RainZoneD.RoofTop(1000f)));
            Assert.IsTrue(float.IsInfinity(RainZoneD.RoofTop(1510f)));
            // every shelter column lies under the roof span, so shrine-depth rain can never reach mask_shelter from above
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (shelter[y * w + x]) Assert.IsFalse(float.IsInfinity(RainZoneD.RoofTop(x)), $"shelter px {x},{y} outside the roof span");
        }

        [Test]
        public void LandingBand_Inside_Wet_Road_And_FarOccluders()
        {
            var wet = Mask("wet", out int w, out int h);
            int first = -1, last = -1;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (wet[y * w + x]) { if (first < 0) first = y; last = y; break; }
            var s = new RainLabSettings();
            Assert.AreEqual(714, first); Assert.AreEqual(775, last);
            Assert.GreaterOrEqual(s.walkLand.x, first); Assert.LessOrEqual(s.walkLand.y, last);
            Assert.Less(s.walkLand.x, ParticleArtLabPaths.GroundY); Assert.Greater(s.walkLand.y, ParticleArtLabPaths.GroundY);
            Assert.LessOrEqual(s.farEnd.y, ParticleArtLabPaths.ZoneDBackEdgeY);
            Assert.LessOrEqual(s.midBackEnd.y, ParticleArtLabPaths.ZoneDBackEdgeY);
            Assert.IsTrue(RainZoneD.FarHidden(62, 600), "left lantern");
            Assert.IsTrue(RainZoneD.FarHidden(1250, 300), "roof");
            Assert.IsTrue(RainZoneD.FarHidden(1280, 620), "basin");
            Assert.IsFalse(RainZoneD.FarHidden(1250, 520), "open shelter side (forest behind)");
            Assert.IsFalse(RainZoneD.FarHidden(800, 400), "centre trunk");
        }
    }
}
