using System;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// ENV-02 broadleaf fragments. Sampling = Codex hand-off spawn_weights.json (trial_01, "suggested_for_unity_test"):
    /// pick the depth layer first (far 25 / mid 70 / near 5), then the shape from that layer's row; the shape is fixed for
    /// the leaf's life. Shape 04 (ginkgo) never appears on the far layer; 04 and 07 (three-lobed) can be switched off per
    /// zone, the remaining weights are renormalised. Motion values: zone art px (1632x918), sizes: screen px at 1080p.
    /// </summary>
    [Serializable]
    public sealed class LeafLabSettings
    {
        public const int Far = 0, Mid = 1, Near = 2, Ginkgo = 3, ThreeLobed = 6;

        public bool enabled = true;
        /// <summary>Lab baseline chosen by the user 2026-12-17 after the size / look comparison (hand-off start values: A 0.45, D 0.65).</summary>
        public const float DefaultRate = 1.3f;
        [Tooltip("Leaves per second for the whole camera, shared by every emit point (lab baseline 1.3; hand-off: A 0.45, D 0.65).")]
        public float rate = DefaultRate;
        [Tooltip("Random offset around the chosen emit point, art px.")] public float emitJitter = 6f;
        [Tooltip("Depth shares far / mid / near (any scale, normalised). Lab baseline 20/70/10 chosen by the user 2026-12-17 after the v002 review (hand-off: 25/70/5).")] public float[] layerShare = { 20f, 70f, 10f };
        [Tooltip("Displayed cell edge per layer, screen px at 1080p. Lab baseline 24/32/48 chosen by the user 2026-12-17 (hand-off 12/16/24 read too small: the leaf fills about 70% of its cell).")] public float[] layerPx = { 24f, 32f, 48f };
        [Tooltip("Shape weights per layer, index = layer * 8 + shape (hand-off table, percent).")]
        public float[] shapeWeight =
        {
            22, 16, 16, 0, 9, 15, 5, 17,
            20, 15, 15, 4, 9, 15, 5, 17,
            19, 15, 15, 5, 10, 14, 5, 17,
        };
        [Tooltip("04 ginkgo: only where the zone has a ginkgo tree.")] public bool enableGinkgo = true;
        [Tooltip("07 three-lobed leaf: only where the zone has such a tree.")] public bool enableThreeLobed = true;
        [Tooltip("-1 = sampled by weight, 0..7 = only that shape (far ginkgo still excluded).")] public int shape = -1;

        [Header("Motion (heavier than petals)")]
        public float fallMin = 70f, fallMax = 120f;
        [Tooltip("Side-to-side pendulum swing, art px.")] public float swayAmp = 26f;
        public float swayFreqMin = 0.45f, swayFreqMax = 0.8f;
        [Tooltip("0..1: how much the fall slows at the ends of each swing.")] [Range(0f, 1f)] public float flutter = 0.5f;
        [Tooltip("Max |angular speed|, deg/s.")] public float rotSpeed = 140f;
        [Tooltip("0 = flat, 1 = full flip (horizontal squash).")] [Range(0f, 1f)] public float flip = 0.8f;
        [Tooltip("Seconds between glide events per leaf (random in this range). A glide is followed by a drop.")]
        public float glideGapMin = 1.5f, glideGapMax = 4f;
        public float glideDurMin = 0.4f, glideDurMax = 0.9f;
        [Tooltip("Fall speed multiplier while gliding.")] public float glideFallMul = 0.2f;
        [Tooltip("Sideways speed while gliding, art px/s.")] public float glideSpeed = 70f;
        public float dropDurMin = 0.25f, dropDurMax = 0.5f;
        [Tooltip("Fall speed multiplier during the drop after a glide.")] public float dropFallMul = 1.7f;
        [Tooltip("How strongly a leaf follows the shared wind (petals = 1).")] public float windFollow = 0.75f;
        [Tooltip("Upward push at full gust excess (1.0), art px/s. Above the fall speed the leaf is carried up. Round 3 used 170 (gusts kept leaves aloft: 0 of 57 landed in 40 s).")] public float gustLift = 130f;
        [Tooltip("Longest time one leaf can keep rising in a row, seconds. Then it tires and the gust only slows it for liftRest seconds.")] public float liftMaxTime = 0.6f;
        [Tooltip("After a lift the leaf feels only liftRestMul of the gust push for this long, seconds.")] public float liftRest = 3f;
        [Range(0f, 1f)] public float liftRestMul = 0f;
        [Tooltip("Leaves are heavier than petals: the wind can carry them sideways at most this fast, art px/s (glides add on top). Breeze stays under it; strong gusts no longer sweep every leaf off screen before it lands.")] public float maxDrift = 75f;
        [Tooltip("Cap on upward speed, art px/s.")] public float liftMaxUp = 90f;

        [Header("Motion v006 (2026-12-17): calm drift, gust push, face fade")]
        [Tooltip("Slow sideways drift of each leaf, art px/s at full amplitude (each leaf: own amplitude 0.5-1, period 14-40 s, phase). Breaks the straight columns under the emit clusters when there is no wind; fades out as the wind rises (gone at idleDriftWind). 0 = round-5 motion.")]
        public float idleDrift = 34f;
        [Tooltip("Wind speed (art px/s) at which the calm drift has faded out completely, so breeze / headwind / gust keep their own motion.")] public float idleDriftWind = 40f;
        [Tooltip("Soft knee of the sideways cap, art px/s: below it the leaf follows the wind 1:1, above it the speed bends smoothly up to maxDrift. Strong winds keep their surge / lull rhythm instead of sitting flat on the cap. >= maxDrift = round-5 hard clamp.")]
        public float driftKnee = 40f;
        [Tooltip("Extra sideways push at a strong gust peak, art px/s (on top of the cap: a short horizontal surge). 0 = round-5 motion.")]
        public float gustPush = 30f;
        [Tooltip("Gust excess below this gives no push (breeze / headwind gusts, at most 0.35, get none), 0..1.")] [Range(0f, 0.9f)] public float gustPushFrom = 0.5f;
        [Tooltip("Seconds for a leaf to pick up the gust push (short surge).")] public float gustAccel = 0.25f;
        [Tooltip("Seconds for the push to die away after the gust (natural fall back).")] public float gustRelease = 0.8f; // 1.2 in the first v006 run; 0.8 gives the same rhythm with more leaves landing (Codex re-check, M3 config D)
        [Tooltip("Experiment, off by default: mid / near leaves fade softly (never vanish) when they pass over faceCenterArt.")]
        public bool faceFade;
        public float faceFadeRadius = 34f;
        [Range(0f, 1f)] public float faceFadeMinAlpha = 0.45f;

        /// <summary>Round-5 motion (before the v006 change): no calm drift, no gust push. For same-seed before / after comparisons.</summary>
        public void UseMotionBeforeV006() { idleDrift = 0f; driftKnee = maxDrift; gustPush = 0f; gustAccel = 0f; gustRelease = 0f; faceFade = false; }

        [Header("Gust bursts (hand-off: 1-3 extra leaves, at least 8 s apart)")]
        public int gustExtraMin = 1, gustExtraMax = 3;
        public float gustMinGap = 8f;

        [Header("Look")]
        [Range(0f, 1f)] public float opacity = 1f;
        [Tooltip("Far layer speed multiplier (parallax).")] public float farSpeed = 0.6f;
        public float nearSpeed = 1.5f;
        [Range(0f, 1f)] public float farAlpha = 0.85f;
        [Tooltip("RGB multiply for every leaf. 1 = approved colours (already painted for the night scene).")] [Range(0.5f, 1f)] public float nightTint = 1f;
        [Range(0.5f, 1f)] public float farTint = 0.85f;
        public float fadeIn = 0.25f;
        [Tooltip("Rest on the ground before fading, seconds.")] public float groundStay = 0.8f;
        public float groundFade = 0.5f;
        [Tooltip("Landing line spread, art px.")] public float groundBand = 10f;
        public bool behindCharacter;
        public int seed = 20261217;
        [Tooltip("Used only when the field has no shared wind source (stand-alone test scene).")]
        public WindSettings wind = new WindSettings();

        public LeafLabSettings Clone()
        {
            var c = (LeafLabSettings)MemberwiseClone();
            c.layerShare = (float[])layerShare.Clone(); c.layerPx = (float[])layerPx.Clone(); c.shapeWeight = (float[])shapeWeight.Clone();
            c.wind = wind.Clone();
            return c;
        }

        public void Clamp()
        {
            if (layerShare == null || layerShare.Length != 3) layerShare = new[] { 20f, 70f, 10f };
            if (layerPx == null || layerPx.Length != 3) layerPx = new[] { 24f, 32f, 48f };
            if (shapeWeight == null || shapeWeight.Length != 24) shapeWeight = new LeafLabSettings().shapeWeight;
            for (int i = 0; i < 3; i++) { layerShare[i] = Mathf.Clamp(layerShare[i], 0f, 100f); layerPx[i] = Mathf.Clamp(layerPx[i], 4f, 48f); }
            for (int i = 0; i < 24; i++) shapeWeight[i] = Mathf.Clamp(shapeWeight[i], 0f, 100f);
            shapeWeight[Far * 8 + Ginkgo] = 0f; // hand-off rule: the thin stalk breaks up at 12 px
            rate = Mathf.Clamp(rate, 0f, 10f);
            emitJitter = Mathf.Clamp(emitJitter, 0f, 80f);
            shape = Mathf.Clamp(shape, -1, 7);
            fallMin = Mathf.Clamp(fallMin, 5f, 400f); fallMax = Mathf.Clamp(fallMax, fallMin, 400f);
            swayAmp = Mathf.Clamp(swayAmp, 0f, 80f);
            swayFreqMin = Mathf.Clamp(swayFreqMin, 0.05f, 3f); swayFreqMax = Mathf.Clamp(swayFreqMax, swayFreqMin, 3f);
            flutter = Mathf.Clamp01(flutter); flip = Mathf.Clamp01(flip);
            rotSpeed = Mathf.Clamp(rotSpeed, 0f, 720f);
            glideGapMin = Mathf.Clamp(glideGapMin, 0.2f, 20f); glideGapMax = Mathf.Clamp(glideGapMax, glideGapMin, 20f);
            glideDurMin = Mathf.Clamp(glideDurMin, 0f, 3f); glideDurMax = Mathf.Clamp(glideDurMax, glideDurMin, 3f);
            glideFallMul = Mathf.Clamp(glideFallMul, 0f, 1f); glideSpeed = Mathf.Clamp(glideSpeed, 0f, 300f);
            dropDurMin = Mathf.Clamp(dropDurMin, 0f, 3f); dropDurMax = Mathf.Clamp(dropDurMax, dropDurMin, 3f);
            dropFallMul = Mathf.Clamp(dropFallMul, 1f, 4f);
            windFollow = Mathf.Clamp(windFollow, 0f, 2f); gustLift = Mathf.Clamp(gustLift, 0f, 600f);
            liftMaxTime = Mathf.Clamp(liftMaxTime, 0.1f, 10f); liftRest = Mathf.Clamp(liftRest, 0f, 10f); liftRestMul = Mathf.Clamp01(liftRestMul); liftMaxUp = Mathf.Clamp(liftMaxUp, 0f, 400f); maxDrift = Mathf.Clamp(maxDrift, 0f, 400f);
            idleDrift = Mathf.Clamp(idleDrift, 0f, 120f); idleDriftWind = Mathf.Clamp(idleDriftWind, 1f, 400f); driftKnee = Mathf.Clamp(driftKnee, 0f, 400f); gustPush = Mathf.Clamp(gustPush, 0f, 400f); gustPushFrom = Mathf.Clamp(gustPushFrom, 0f, 0.9f);
            gustAccel = Mathf.Clamp(gustAccel, 0f, 5f); gustRelease = Mathf.Clamp(gustRelease, 0f, 10f);
            faceFadeRadius = Mathf.Clamp(faceFadeRadius, 4f, 200f); faceFadeMinAlpha = Mathf.Clamp01(faceFadeMinAlpha);
            gustExtraMin = Mathf.Clamp(gustExtraMin, 0, 10); gustExtraMax = Mathf.Clamp(gustExtraMax, gustExtraMin, 10);
            gustMinGap = Mathf.Clamp(gustMinGap, 1f, 60f);
            opacity = Mathf.Clamp01(opacity); farAlpha = Mathf.Clamp01(farAlpha);
            farSpeed = Mathf.Clamp(farSpeed, 0.1f, 2f); nearSpeed = Mathf.Clamp(nearSpeed, 0.5f, 4f);
            nightTint = Mathf.Clamp(nightTint, 0.5f, 1f); farTint = Mathf.Clamp(farTint, 0.5f, 1f);
            fadeIn = Mathf.Clamp(fadeIn, 0f, 2f); groundStay = Mathf.Clamp(groundStay, 0f, 5f); groundFade = Mathf.Clamp(groundFade, 0f, 3f);
            groundBand = Mathf.Clamp(groundBand, 0f, 40f);
            wind.speed = Mathf.Clamp(wind.speed, -200f, 200f); wind.gust = Mathf.Clamp01(wind.gust); wind.gustPeriod = Mathf.Clamp(wind.gustPeriod, 2f, 8f);
        }

        /// <summary>Weight of a shape on a layer after the zone switches (0 when disabled or forced-single-shape excludes it).</summary>
        public float EffectiveWeight(int layer, int k)
        {
            if (layer == Far && k == Ginkgo) return 0f;
            if (k == Ginkgo && !enableGinkgo) return 0f;
            if (k == ThreeLobed && !enableThreeLobed) return 0f;
            if (shape >= 0) return k == shape ? 1f : 0f;
            return shapeWeight[layer * 8 + k];
        }

        /// <summary>Draws the depth layer, then the shape for that layer. shape = -1 when the layer has nothing enabled.</summary>
        public void Sample(System.Random rng, out int layer, out int k)
        {
            float total = layerShare[0] + layerShare[1] + layerShare[2];
            float r = (float)rng.NextDouble() * total;
            layer = r < layerShare[0] ? Far : r < layerShare[0] + layerShare[1] ? Mid : Near;
            float sum = 0f;
            for (int i = 0; i < 8; i++) sum += EffectiveWeight(layer, i);
            float pick = (float)rng.NextDouble() * sum; // always draw, so the sequence does not depend on the switches
            k = -1;
            if (sum <= 0f) return;
            float acc = 0f;
            for (int i = 0; i < 8; i++)
            {
                float w = EffectiveWeight(layer, i);
                if (w <= 0f) continue;
                acc += w; k = i;
                if (pick < acc) return;
            }
        }

        public string ToJson() => JsonUtility.ToJson(this, true);
        public static LeafLabSettings FromJson(string json)
        {
            var s = new LeafLabSettings();
            JsonUtility.FromJsonOverwrite(json, s);
            s.Clamp();
            return s;
        }
    }
}
