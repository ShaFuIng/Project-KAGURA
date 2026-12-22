using System.Collections;
using System.Collections.Generic;
using Kagura.Experiments.ToriiPass;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// Comparison captures only: brightness x rate x depth share at the 24/32/48 baseline. Changes no default and no asset.
    /// Brightened leaves are an in-memory TEST copy of the approved sheet (RGB x factor, clamped); never saved, not formal art.
    /// </summary>
    public class LeafLookComparePlayModeTests : LabTestBase
    {
        LeafField _f;
        protected override string ReportTitle => "Particle Art Lab · ENV-02 leaves · brightness x rate x depth share comparison (captures only, defaults unchanged)";
        protected override string FileStem => "leaf_look_compare";
        protected override void SetParticlesVisible(bool on) => _f.SetRenderersEnabled(on);
        protected override void StepSim(float dt) => _f.Step(dt);

        readonly List<Object> _temp = new List<Object>();

        Sprite[] Brightened(Sprite[] src, float factor)
        {
            var tex0 = src[0].texture;
            var px = tex0.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                px[i] = new Color32((byte)Mathf.Min(255f, c.r * factor), (byte)Mathf.Min(255f, c.g * factor), (byte)Mathf.Min(255f, c.b * factor), c.a);
            }
            var tex = new Texture2D(tex0.width, tex0.height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = $"TEST_leaf_bright_x{factor:0.0}" };
            tex.SetPixels32(px); tex.Apply(false);
            _temp.Add(tex);
            var res = new Sprite[src.Length];
            for (int k = 0; k < src.Length; k++)
            {
                var r = src[k].rect;
                res[k] = Sprite.Create(tex, r, new Vector2(src[k].pivot.x / r.width, src[k].pivot.y / r.height), src[k].pixelsPerUnit, 0, SpriteMeshType.FullRect);
                _temp.Add(res[k]);
            }
            return res;
        }

        [UnityTest]
        public IEnumerator K1_Brightness_Rate_Share_Variants()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ParticleArtLabPaths.LeafScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
            if (!HasGpu) Assert.Ignore("No GPU: renders unavailable");
            _f = Object.FindFirstObjectByType<LeafField>();
            var tp = Object.FindFirstObjectByType<ToriiPassController>();
            Assert.IsNotNull(_f); Assert.IsNotNull(tp);
            _cam = tp.cam;
            _f.autoStep = false; _f.prewarmSeconds = 0f;
            _f.settings.wind = new WindSettings(); _f.settings.wind.speed = -65f; _f.settings.wind.gust = 0.35f;
            _f.settings.shape = -1; _f.frozenLayerLook = false;
            _f.settings.layerPx = new[] { 24f, 32f, 48f };
            var panel = Object.FindFirstObjectByType<LeafLabPanel>();
            if (panel != null) panel.showPanel = false;
            InitRender();

            var original = (Sprite[])_f.shapes.Clone();
            var bright = new Dictionary<float, Sprite[]> { { 1f, original }, { 1.3f, Brightened(original, 1.3f) }, { 1.6f, Brightened(original, 1.6f) } };

            var cases = new (string id, float rate, float bright, float far, float mid, float near)[]
            {
                ("G_r0.65_b1.0_share25-70-5_baseline", 0.65f, 1f, 25, 70, 5),
                ("H_r1.30_b1.0_share25-70-5", 1.3f, 1f, 25, 70, 5),
                ("I_r1.30_b1.3_share25-70-5", 1.3f, 1.3f, 25, 70, 5),
                ("J_r1.30_b1.6_share25-70-5", 1.3f, 1.6f, 25, 70, 5),
                ("K_r1.30_b1.3_share20-65-15", 1.3f, 1.3f, 20, 65, 15),
                ("L_r2.00_b1.3_share20-65-15", 2.0f, 1.3f, 20, 65, 15),
            };
            Line("\n## K1. Variants (size 24/32/48, breeze -65 px/s gust 0.35, same seed, 30 s prewarm, still at t=30 s, then 10 s recorded)");
            Line("b = RGB multiplier on an in-memory TEST copy of the approved leaf sheet (clamped at 255). Not formal art; a formal brighter leaf needs Codex.");
            var grid = new List<(Color32[], int, int)>();
            var lineups = new List<(Color32[], int, int)>();
            foreach (var c in cases)
            {
                _f.SetShapeSprites(bright[c.bright]);
                _f.settings.rate = c.rate;
                _f.settings.layerShare = new[] { c.far, c.mid, c.near };
                _f.ResetFieldNoPrewarm(); Prewarm(30f);
                var still = Render();
                SaveFull($"K1_{c.id}_t30s.png", still);
                grid.Add((Downscale(still, RW, RH, 2, out int dw, out int dh), dw, dh));
                int frames = 0, aliveSum = 0;
                yield return Run(10f, $"K1_{c.id}_10s.mp4", i => { frames++; aliveSum += _f.AliveCount; });
                Line($"- {c.id}: rate {c.rate:0.00} /s, brightness x{c.bright:0.0}, share {c.far}/{c.mid}/{c.near}, alive mean {aliveSum / (float)Mathf.Max(1, frames):0.0}");
                Metrics[$"{c.id}_alive_mean"] = aliveSum / (float)Mathf.Max(1, frames);
            }
            var top = Stack(grid.GetRange(0, 3), false, out int w1, out int h1);
            var bot = Stack(grid.GetRange(3, 3), false, out int w2, out int h2);
            var all = Stack(new List<(Color32[], int, int)> { (top, w1, h1), (bot, w2, h2) }, true, out int W, out int H);
            Save("K1_grid_top_G_H_I_bottom_J_K_L.png", all, W, H);

            // 8 shapes x 3 sizes on the tree trunks at each brightness (trunk readability of the brown leaves)
            foreach (var b in new[] { 1f, 1.3f, 1.6f })
            {
                _f.SetShapeSprites(bright[b]);
                _f.ShowLineup(40f, 52f, 290f, 44f);
                yield return null;
                var withP = Render();
                var a0 = ArtToScreen(0f, 266f); var b0 = ArtToScreen(40f + 52f * 7 + 40f, 290f + 88f + 30f);
                var r = new RectInt((int)a0.x, (int)a0.y, (int)(b0.x - a0.x), (int)(b0.y - a0.y));
                var crop = Crop(withP, r, 2, out int cw, out int ch);
                lineups.Add((crop, cw, ch));
            }
            var lu = Stack(lineups, true, out int LW, out int LH);
            Save("K1_trunk_lineup_8x3_brightness_1.0_1.3_1.6_x2.png", lu, LW, LH);
            _f.SetShapeSprites(original);
            foreach (var o in _temp) Object.Destroy(o);
            Line("- saved K1_*_t30s.png, K1_*_10s.mp4, K1_grid_top_G_H_I_bottom_J_K_L.png (half size), K1_trunk_lineup_8x3_brightness_1.0_1.3_1.6_x2.png (top to bottom x1.0, x1.3, x1.6). Not judged by a person yet.");
        }
    }
}
