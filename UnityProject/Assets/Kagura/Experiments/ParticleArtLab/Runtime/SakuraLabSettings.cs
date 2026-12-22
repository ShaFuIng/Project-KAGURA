using System;
using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>Shared wind for the lab. Horizontal only in round 1; rain / leaves / mist can read the same field later.</summary>
    [Serializable]
    public sealed class WindSettings
    {
        [Tooltip("Signed horizontal wind, art px/s (negative = to the left).")] public float speed = -65f;
        [Tooltip("0 = steady, 1 = gusts double the wind for a moment.")] [Range(0f, 1f)] public float gust = 0.35f;
        [Tooltip("Average gust period, seconds.")] public float gustPeriod = 5f;

        public WindSettings Clone() => (WindSettings)MemberwiseClone();
    }

    /// <summary>
    /// ENV-01 sakura petal parameters. Defaults = round 2 (canopy source + ambient far/mid layer + rare near petals, fade-in,
    /// night tint, ground depth band); <see cref="Round1"/> reproduces the round-1 look exactly (three anchors only). Motion values are in zone E art px (1632x918 canvas), sizes in screen px
    /// at a 1080 px tall render. Defaults = the hand-off's suggested starting values.
    /// </summary>
    [Serializable]
    public sealed class SakuraLabSettings
    {
        public bool enabled = true;
        [Tooltip("0 = round 1: three tree anchors ±jitter. 1 = round 2: random blossom pixel of the canopy (from the approved background).")]
        public int emitMode = 1;
        [Tooltip("Screen px of the full 64x64 cell incl. transparent margin, un-rotated, at 1080p.")] public float displayPx = 16f;
        [Tooltip("Tree petals per second (mid layer; canopy or the three round-1 anchors).")] public float emitRate = 3f;
        [Tooltip("Random offset around each anchor, art px.")] public float emitJitter = 24f;
        public float fallMin = 45f, fallMax = 90f;
        [Tooltip("Max |angular speed|, deg/s (each petal draws a random sign and 40-100% of this).")] public float rotSpeed = 100f;
        [Tooltip("Side-to-side drift amplitude, art px.")] public float drift = 14f;
        [Tooltip("0 = flat, 1 = full face-on/edge-on flip (horizontal squash).")] [Range(0f, 1f)] public float flip = 0.6f;
        [Range(0f, 1f)] public float opacity = 1f;
        [Tooltip("Fade after touching the ground line, seconds.")] public float groundFade = 0.4f;
        [Tooltip("-1 = random of eight (fixed per petal), 0..7 = only that shape.")] public int shape = -1;
        [Tooltip("Petals draw behind the character (still in front of gate_back).")] public bool behindCharacter;
        public int seed = 20261216;

        [Header("Round 2 · layers (far / near are extra; mid = the tree petals above)")]
        [Tooltip("Ambient petals per second, entering from the top edge and the upwind side (not from the tree). Per-zone value: 0 = tree only.")]
        public float ambientRate = 1.2f;
        [Tooltip("Share of ambient petals that are far (small, slow, dim, behind the character); the rest are mid.")] [Range(0f, 1f)]
        public float ambientFarShare = 0.7f;
        [Tooltip("Near petals per second: large, fast, in front of gate_front, fall out of frame.")] public float nearRate = 0.25f;
        public float farPx = 12f, nearPx = 24f;
        [Tooltip("Far layer speed multiplier (fall, wind, rotation, drift) = parallax.")] public float farSpeed = 0.6f;
        [Tooltip("Near layer speed multiplier.")] public float nearSpeed = 1.5f;
        [Range(0f, 1f)] public float farAlpha = 0.7f;
        [Tooltip("RGB multiply for every petal (night). 1 = sprite colours as approved.")] [Range(0.5f, 1f)] public float nightTint = 0.88f;
        [Tooltip("Extra RGB multiply for the far layer (depth).")] [Range(0.5f, 1f)] public float farTint = 0.8f;
        [Tooltip("Fade-in after spawning, seconds (0 = pop in).")] public float fadeIn = 0.3f;
        [Tooltip("Landing line spread ± art px (mid on GroundY, far on the platform back edge).")] public float groundBand = 10f;

        /// <summary>Round-1 baseline (as reviewed): three anchors, 2/s, no extra layers, no fade-in, no tint, single landing line.</summary>
        public static SakuraLabSettings Round1() => new SakuraLabSettings
        {
            emitMode = 0, emitRate = 2f, ambientRate = 0f, nearRate = 0f, fadeIn = 0f, nightTint = 1f, groundBand = 0f,
        };
        public bool IsRound1Like => emitMode == 0 && ambientRate <= 0f && nearRate <= 0f;
        public WindSettings wind = new WindSettings();

        public SakuraLabSettings Clone()
        {
            var c = (SakuraLabSettings)MemberwiseClone();
            c.wind = wind.Clone();
            return c;
        }

        public void Clamp()
        {
            displayPx = Mathf.Clamp(displayPx, 8f, 32f);
            emitMode = Mathf.Clamp(emitMode, 0, 1);
            ambientRate = Mathf.Clamp(ambientRate, 0f, 10f);
            ambientFarShare = Mathf.Clamp01(ambientFarShare);
            nearRate = Mathf.Clamp(nearRate, 0f, 3f);
            farPx = Mathf.Clamp(farPx, 4f, 32f);
            nearPx = Mathf.Clamp(nearPx, 8f, 48f);
            farSpeed = Mathf.Clamp(farSpeed, 0.1f, 2f);
            nearSpeed = Mathf.Clamp(nearSpeed, 0.5f, 4f);
            farAlpha = Mathf.Clamp01(farAlpha);
            nightTint = Mathf.Clamp(nightTint, 0.5f, 1f);
            farTint = Mathf.Clamp(farTint, 0.5f, 1f);
            fadeIn = Mathf.Clamp(fadeIn, 0f, 2f);
            groundBand = Mathf.Clamp(groundBand, 0f, 40f);
            emitRate = Mathf.Clamp(emitRate, 0f, 10f);
            emitJitter = Mathf.Clamp(emitJitter, 0f, 80f);
            fallMin = Mathf.Clamp(fallMin, 5f, 300f);
            fallMax = Mathf.Clamp(fallMax, fallMin, 300f);
            rotSpeed = Mathf.Clamp(rotSpeed, 0f, 360f);
            drift = Mathf.Clamp(drift, 0f, 60f);
            flip = Mathf.Clamp01(flip);
            opacity = Mathf.Clamp01(opacity);
            groundFade = Mathf.Clamp(groundFade, 0f, 3f);
            shape = Mathf.Clamp(shape, -1, ParticleArtLabPaths.ShapeCount - 1);
            wind.speed = Mathf.Clamp(wind.speed, -200f, 200f);
            wind.gust = Mathf.Clamp01(wind.gust);
            wind.gustPeriod = Mathf.Clamp(wind.gustPeriod, 2f, 8f);
        }

        public string ToJson() => JsonUtility.ToJson(this, true);
        public static SakuraLabSettings FromJson(string json)
        {
            var s = new SakuraLabSettings();
            JsonUtility.FromJsonOverwrite(json, s);
            s.Clamp();
            return s;
        }
    }

    /// <summary>Gust model: smooth noise from two incommensurate sines, shifted by position so gusts travel across the scene.</summary>
    public static class WindField
    {
        /// <summary>Horizontal wind (art px/s) at time t for a petal at art x.</summary>
        public static float Evaluate(WindSettings w, float t, float artX)
        {
            if (Mathf.Approximately(w.speed, 0f)) return 0f;
            // gust front moves downwind: points upwind feel it first
            float lag = (artX / ParticleArtLabPaths.ArtW) * w.gustPeriod * 0.5f * -Mathf.Sign(w.speed);
            float u = (t + lag) / w.gustPeriod;
            float n = 0.5f + 0.5f * (0.65f * Mathf.Sin(2f * Mathf.PI * u) + 0.35f * Mathf.Sin(2f * Mathf.PI * u / 0.37f + 1.9f));
            n = n * n * (3f - 2f * n);
            return w.speed * Mathf.Max(0f, 1f + w.gust * (1.6f * n - 0.6f));
        }

        /// <summary>How far above its base speed the wind is right now: 0 (calm part of the cycle) .. w.gust (gust peak).
        /// Same noise as <see cref="Evaluate"/>; leaves use it for the gust lift.</summary>
        public static float GustExcess(WindSettings w, float t, float artX)
        {
            if (Mathf.Approximately(w.speed, 0f)) return 0f;
            float lag = (artX / ParticleArtLabPaths.ArtW) * w.gustPeriod * 0.5f * -Mathf.Sign(w.speed);
            float u = (t + lag) / w.gustPeriod;
            float n = 0.5f + 0.5f * (0.65f * Mathf.Sin(2f * Mathf.PI * u) + 0.35f * Mathf.Sin(2f * Mathf.PI * u / 0.37f + 1.9f));
            n = n * n * (3f - 2f * n);
            return w.gust * Mathf.Max(0f, 1.6f * n - 0.6f);
        }
    }
}
