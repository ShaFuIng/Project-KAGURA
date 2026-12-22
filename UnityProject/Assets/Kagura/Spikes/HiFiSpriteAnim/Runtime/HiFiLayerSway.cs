using UnityEngine;

namespace Kagura.Spikes.HiFiSpriteAnim
{
    /// <summary>
    /// Technique 4: a separate sprite layer (hair / tail / sleeve / tassel) rotated around its
    /// root pivot by a looping yoyo tween (EaseInOutSine). The tween is driven by the shared
    /// accumulated phase, so slider changes to speed/amplitude apply live without restarting it.
    /// Protected parts stay on their own static layers and are never transformed.
    /// </summary>
    public sealed class HiFiLayerSway : MonoBehaviour
    {
        public HiFiSwayController controller;
        [Tooltip("Rhythm offset of this part, in cycles.")]
        public float phaseOffset;
        [Tooltip("Vector from the root pivot to the tip, in source pixels.")]
        public Vector2 tipOffsetPx = new Vector2(0f, -100f);
        [Tooltip("Scales the controller amplitude for this part.")]
        public float amplitudeScale = 1f;

        private Quaternion _restRotation;
        private bool _hasRest;

        public float CurrentAngleDeg { get; private set; }

        private void Awake() => CaptureRest();

        private void CaptureRest()
        {
            if (_hasRest) return;
            _restRotation = transform.localRotation;
            _hasRest = true;
        }

        private void LateUpdate() => Apply();

        public void Apply()
        {
            CaptureRest();
            if (controller == null) controller = FindFirstObjectByType<HiFiSwayController>();
            if (controller == null) return;

            float amp = controller.EffectiveAmplitudePx * amplitudeScale;
            float sway = HiFiEase.YoyoInOutSine(controller.Phase + phaseOffset);
            float gust = controller.EffectiveWind * (0.8f + 0.2f * Mathf.Sin((controller.Phase * 0.5f + phaseOffset) * Mathf.PI * 2f));
            float dxPx = amp * (sway * 0.9f + gust);
            if (controller.PixelSnap) dxPx = Mathf.Round(dxPx);

            // Small-angle rotation that moves the tip by dxPx horizontally: theta = -v.y * dx / |v|^2.
            float len2 = Mathf.Max(tipOffsetPx.sqrMagnitude, 1f);
            float thetaRad = -tipOffsetPx.y * dxPx / len2;
            CurrentAngleDeg = thetaRad * Mathf.Rad2Deg;
            transform.localRotation = _restRotation * Quaternion.Euler(0f, 0f, CurrentAngleDeg);
        }

        public void ResetPose()
        {
            CaptureRest();
            transform.localRotation = _restRotation;
            CurrentAngleDeg = 0f;
        }
    }
}
