using System;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// T06 rain round 1 (zone D) parameters. Units: art px (1632x918, top-left origin, y down) = screen px at the native
    /// 1632x918 render. Rain Intensity is the only control the four review levels change: it scales every layer's emission
    /// rate (a candidate drop stream at full rate is drawn from the layer seed and a drop is kept when its own draw is below
    /// the intensity, so light rain is an exact subset of medium and heavy rain). Splash strength is fixed: the number of
    /// splashes follows the number of drops that land on the walkway.
    /// </summary>
    [Serializable]
    public sealed class RainLabSettings
    {
        /// <summary>Layer indices. MidBack = shrine depth (behind the character, stopped by the shrine roof); Walk = the stone
        /// walkway in front of the shrine (lands 716..775 and splashes; behind the character when it lands above the foot line).</summary>
        public const int Far = 0, MidBack = 1, Walk = 2, Near = 3, LayerCount = 4;
        public static readonly string[] LayerNames = { "far", "midBack", "walk", "near" };

        public const float None = 0f, Light = 0.25f, Medium = 0.55f, Heavy = 0.90f;

        [Range(0f, 1f)] public float intensity = Medium;
        [Tooltip("Splash chance per landing walkway drop (fixed for the four levels).")] [Range(0f, 1f)] public float splash = 0.5f;
        public int seed = 20261217;

        [Tooltip("Drops per second over the full 1632 px width at intensity 1, per layer (far, midBack, walk, near).")]
        public float[] maxRate = { 900f, 200f, 360f, 26f };
        [Tooltip("Fall speed, art px/s (min, max per layer: far, midBack, walk, near).")]
        public Vector2[] speed = { new Vector2(470f, 560f), new Vector2(700f, 800f), new Vector2(880f, 1000f), new Vector2(1350f, 1550f) };
        [Tooltip("Streak length, art px.")]
        public Vector2[] length = { new Vector2(5f, 9f), new Vector2(10f, 13f), new Vector2(12f, 17f), new Vector2(18f, 28f) };
        [Tooltip("Streak opacity range per layer.")]
        public Vector2[] alpha = { new Vector2(0.30f, 0.42f), new Vector2(0.40f, 0.54f), new Vector2(0.50f, 0.66f), new Vector2(0.42f, 0.56f) }; // run 1 (0.16..0.40) was unreadable at review size
        [Tooltip("Near rain: share of 2 px wide streaks (the rest are 1 px).")] [Range(0f, 1f)] public float nearWide = 0.35f;

        [Tooltip("Low-saturation cool blue-grey of the streaks (normal alpha blend, multiplied by the layer opacity).")]
        public Color color = new Color(0.68f, 0.76f, 0.84f, 1f);
        [Tooltip("Streaks near the lanterns lean warm (anchors_D lights, radius art px, 0..1 mix at the centre).")]
        public Color warmColor = new Color(0.92f, 0.76f, 0.54f, 1f);
        public float warmRadius = 150f;
        [Range(0f, 1f)] public float warmMix = 0.55f;

        [Tooltip("Slant per wind: |dx/dy| = |wind| / windSlant (breeze 65 -> 0.13, ~7 deg). Rain reacts to the wind at once (no flutter, no lift) and keeps falling.")]
        public float windSlant = 500f;
        [Tooltip("Largest |dx/dy| of a streak.")] public float maxSlant = 0.5f;
        [Tooltip("Seconds for the rain to follow a change of the wind setting (speed / gust) so a preset switch does not snap every streak at once.")]
        public float windResponse = 0.35f;

        [Tooltip("Far rain ends between these y (art px) and fades over its last farFade px (behind the road back edge 714).")]
        public Vector2 farEnd = new Vector2(600f, 712f);
        public float farFade = 40f;
        [Tooltip("Shrine-depth rain ends here (just behind the road back edge) unless the roof stops it first.")]
        public Vector2 midBackEnd = new Vector2(690f, 713f);
        [Tooltip("Walkway landing band (first / last row of mask_wet's visible road, Y 714..775); 747 = foot line.")]
        public Vector2 walkLand = new Vector2(716f, 775f);

        [Tooltip("Splash life, seconds (three frames).")] public float splashLife = 0.16f;
        [Range(0f, 1f)] public float splashAlpha = 0.65f; // run 3: 0.5 hard to find on the stone at 1:1
        public Color splashColor = new Color(0.70f, 0.78f, 0.86f, 1f);

        [Tooltip("Per layer on / off (diagnostics). Hidden layers keep simulating.")]
        public bool[] layerVisible = { true, true, true, true };
        public bool splashVisible = true;

        public float EffectiveRate(int layer) => maxRate[layer] * Mathf.Clamp01(intensity);

        public static string LevelName(float intensity) =>
            intensity <= 0.001f ? "A none" : intensity < 0.4f ? "B light" : intensity < 0.75f ? "C medium" : "D heavy";

        public void Clamp()
        {
            intensity = Mathf.Clamp01(intensity);
            splash = Mathf.Clamp01(splash);
            if (layerVisible == null || layerVisible.Length != LayerCount) layerVisible = new[] { true, true, true, true };
        }

        public RainLabSettings Clone()
        {
            var s = (RainLabSettings)MemberwiseClone();
            s.maxRate = (float[])maxRate.Clone(); s.speed = (Vector2[])speed.Clone(); s.length = (Vector2[])length.Clone();
            s.alpha = (Vector2[])alpha.Clone(); s.layerVisible = (bool[])layerVisible.Clone();
            return s;
        }
    }
}
