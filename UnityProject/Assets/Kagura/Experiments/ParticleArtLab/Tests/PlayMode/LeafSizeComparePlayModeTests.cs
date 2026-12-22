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
    /// <summary>Comparison captures only: leaf display size x daily rate. Changes no default and no scene.</summary>
    public class LeafSizeComparePlayModeTests : LabTestBase
    {
        LeafField _f;
        protected override string ReportTitle => "Particle Art Lab · ENV-02 leaves · size x density comparison (captures only, defaults unchanged)";
        protected override string FileStem => "leaf_size_compare";
        protected override void SetParticlesVisible(bool on) => _f.SetRenderersEnabled(on);
        protected override void StepSim(float dt) => _f.Step(dt);

        [UnityTest]
        public IEnumerator S1_Size_And_Rate_Variants()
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
            var panel = Object.FindFirstObjectByType<LeafLabPanel>();
            if (panel != null) panel.showPanel = false;
            InitRender();

            var cases = new (string id, float far, float mid, float near, float rate)[]
            {
                ("A_12-16-24_r0.65_current", 12, 16, 24, 0.65f),
                ("B_18-24-36_r0.65", 18, 24, 36, 0.65f),
                ("C_24-32-48_r0.65", 24, 32, 48, 0.65f),
                ("D_12-16-24_r1.30", 12, 16, 24, 1.3f),
                ("E_18-24-36_r1.30", 18, 24, 36, 1.3f),
                ("F_24-32-48_r1.30", 24, 32, 48, 1.3f),
            };
            Line("\n## S1. Variants (breeze -65 px/s gust 0.35, same seed, 30 s prewarm, still at t=30 s, then 10 s recorded)");
            Line("Sizes are the 64 px cell edge in screen px at 1080p (far-mid-near). Source art is 64 px, so 48 is still a down-scale.");
            var grid = new List<(Color32[], int, int)>();
            foreach (var c in cases)
            {
                _f.settings.layerPx = new[] { c.far, c.mid, c.near };
                _f.settings.rate = c.rate;
                _f.ResetFieldNoPrewarm(); Prewarm(30f);
                var still = Render();
                SaveFull($"S1_{c.id}_t30s.png", still);
                grid.Add((Downscale(still, RW, RH, 2, out int dw, out int dh), dw, dh));
                int frames = 0, aliveSum = 0;
                yield return Run(10f, $"S1_{c.id}_10s.mp4", i => { frames++; aliveSum += _f.AliveCount; });
                Line($"- {c.id}: far {c.far} / mid {c.mid} / near {c.near} px, rate {c.rate:0.00} /s, alive mean {aliveSum / (float)Mathf.Max(1, frames):0.0}");
                Metrics[$"{c.id}_alive_mean"] = aliveSum / (float)Mathf.Max(1, frames);
            }
            var top = Stack(grid.GetRange(0, 3), false, out int w1, out int h1);
            var bot = Stack(grid.GetRange(3, 3), false, out int w2, out int h2);
            var all = Stack(new List<(Color32[], int, int)> { (top, w1, h1), (bot, w2, h2) }, true, out int W, out int H);
            Save("S1_grid_top_A_B_C_bottom_D_E_F.png", all, W, H);
            Line("- saved S1_*_t30s.png, S1_*_10s.mp4, S1_grid_top_A_B_C_bottom_D_E_F.png (half size). Not judged by a person yet.");
        }
    }
}
