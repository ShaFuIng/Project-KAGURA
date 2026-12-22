using System;
using UnityEngine;

namespace Kagura.Spikes.HiFiSpriteAnim
{
    /// <summary>
    /// Single source of truth for the idle sway parameters. Every property is public so the
    /// in-game sliders (and later the P0 control panel) can drive it at runtime.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HiFiSwayController : MonoBehaviour
    {
        public const float DefaultWind = 0.2f;
        public const float DefaultAmplitudePx = 4f;
        public const float DefaultSpeed = 0.55f;
        public const float DefaultUvDistortionPx = 1f;
        public const bool DefaultPixelSnap = true;

        public const float MinWind = -1f, MaxWind = 1f;
        public const float MaxAmplitudePx = 12f;
        public const float MaxSpeed = 2f;
        public const float MaxUvDistortionPx = 4f;

        [SerializeField, Range(MinWind, MaxWind)] private float windStrength = DefaultWind;
        [SerializeField, Range(0f, MaxAmplitudePx)] private float swayAmplitudePx = DefaultAmplitudePx;
        [SerializeField, Range(0f, MaxSpeed)] private float swaySpeed = DefaultSpeed;
        [SerializeField, Range(0f, MaxUvDistortionPx)] private float uvDistortionPx = DefaultUvDistortionPx;
        [SerializeField] private bool pixelSnap = DefaultPixelSnap;
        [SerializeField] private bool effectEnabled = true;
        [SerializeField] private bool showMotionMask;
        [Tooltip("Seconds to tween the effect in/out when toggled (0 = instant).")]
        [SerializeField, Min(0f)] private float fadeDuration = 0.25f;

        /// <summary>Raised when values change from code (Reset), so UI can resync.</summary>
        public event Action Changed;

        public float WindStrength { get => windStrength; set => windStrength = Mathf.Clamp(value, MinWind, MaxWind); }
        public float SwayAmplitudePx { get => swayAmplitudePx; set => swayAmplitudePx = Mathf.Clamp(value, 0f, MaxAmplitudePx); }
        /// <summary>Cycles per second.</summary>
        public float SwaySpeed { get => swaySpeed; set => swaySpeed = Mathf.Clamp(value, 0f, MaxSpeed); }
        public float UvDistortionPx { get => uvDistortionPx; set => uvDistortionPx = Mathf.Clamp(value, 0f, MaxUvDistortionPx); }
        public bool PixelSnap { get => pixelSnap; set => pixelSnap = value; }
        public bool ShowMotionMask { get => showMotionMask; set => showMotionMask = value; }
        public float FadeDuration { get => fadeDuration; set => fadeDuration = Mathf.Max(0f, value); }

        /// <summary>On/off switch. The visual intensity tweens to the new state over FadeDuration.</summary>
        public bool EffectEnabled { get => effectEnabled; set => effectEnabled = value; }

        /// <summary>0..1 eased blend actually applied to renderers (tweened from EffectEnabled).</summary>
        public float Intensity { get; private set; } = 1f;

        /// <summary>Accumulated phase in cycles. Integrated (not Time * speed) so speed changes never jump.</summary>
        public float Phase { get; private set; }

        public float EffectiveAmplitudePx => swayAmplitudePx * Intensity;
        public float EffectiveUvDistortionPx => uvDistortionPx * Intensity;
        public float EffectiveWind => windStrength * Intensity;

        private float _fadeT = 1f; // linear 0..1, eased into Intensity

        private void Awake()
        {
            _fadeT = effectEnabled ? 1f : 0f;
            Intensity = _fadeT;
        }

        private void Update() => Tick(Time.deltaTime);

        /// <summary>Advances phase and the on/off tween. Public for deterministic tests.</summary>
        public void Tick(float deltaTime)
        {
            float target = effectEnabled ? 1f : 0f;
            _fadeT = fadeDuration <= 0f ? target : Mathf.MoveTowards(_fadeT, target, deltaTime / fadeDuration);
            Intensity = HiFiEase.InOutSine(_fadeT);
            Phase = Mathf.Repeat(Phase + deltaTime * swaySpeed, 1000f);
        }

        /// <summary>Jump the on/off tween to its end state (tests / instant toggles).</summary>
        public void CompleteFade()
        {
            _fadeT = effectEnabled ? 1f : 0f;
            Intensity = _fadeT;
        }

        public void SetPhase(float cycles) => Phase = Mathf.Repeat(cycles, 1000f);

        /// <summary>Restore defaults, re-enable the effect and restart the motion from rest.</summary>
        public void ResetToDefaults()
        {
            windStrength = DefaultWind;
            swayAmplitudePx = DefaultAmplitudePx;
            swaySpeed = DefaultSpeed;
            uvDistortionPx = DefaultUvDistortionPx;
            pixelSnap = DefaultPixelSnap;
            showMotionMask = false;
            effectEnabled = true;
            Phase = 0f;
            Changed?.Invoke();
        }

        public void NotifyChanged() => Changed?.Invoke();
    }

    /// <summary>Tiny easing helpers (stand-in until the DOTween decision is made).</summary>
    public static class HiFiEase
    {
        public static float InOutSine(float t) => -(Mathf.Cos(Mathf.PI * Mathf.Clamp01(t)) - 1f) * 0.5f;

        /// <summary>Looping yoyo tween value in [-1, 1] for a phase in cycles (EaseInOutSine both ways).</summary>
        public static float YoyoInOutSine(float phaseCycles)
        {
            float t = Mathf.Repeat(phaseCycles, 1f) * 2f;
            float leg = t <= 1f ? t : 2f - t; // 0 -> 1 -> 0
            return InOutSine(leg) * 2f - 1f;
        }
    }
}
