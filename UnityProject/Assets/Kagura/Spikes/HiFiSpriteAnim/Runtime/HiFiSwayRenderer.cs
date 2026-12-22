using UnityEngine;

namespace Kagura.Spikes.HiFiSpriteAnim
{
    /// <summary>
    /// Pushes the controller values into a SpriteRenderer that uses Kagura/Spikes/HiFiSpriteSway,
    /// via MaterialPropertyBlock (one shared material, per-renderer mask and toggles).
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class HiFiSwayRenderer : MonoBehaviour
    {
        public HiFiSwayController controller;
        [Tooltip("Technique 1: vertex deformation (needs a subdivided mesh to look right).")]
        public bool useVertexSway = true;
        [Tooltip("Technique 2: per-pixel UV distortion.")]
        public bool useUvDistortion = true;
        [Tooltip("Technique 3: motion weight mask (R vertex, G uv, B phase). Must match the sprite's texture layout.")]
        public Texture2D motionMask;

        private static readonly int MotionMaskId = Shader.PropertyToID("_MotionMask");
        private static readonly int PhaseId = Shader.PropertyToID("_SwayPhase");
        private static readonly int WindId = Shader.PropertyToID("_WindStrength");
        private static readonly int AmplitudeId = Shader.PropertyToID("_SwayAmplitudePx");
        private static readonly int UvId = Shader.PropertyToID("_UvDistortPx");
        private static readonly int VertexEnabledId = Shader.PropertyToID("_VertexEnabled");
        private static readonly int UvEnabledId = Shader.PropertyToID("_UvEnabled");
        private static readonly int SnapId = Shader.PropertyToID("_PixelSnap");
        private static readonly int DebugId = Shader.PropertyToID("_DebugMask");
        private static readonly int PpuId = Shader.PropertyToID("_PixelsPerUnit");

        private SpriteRenderer _renderer;
        private MaterialPropertyBlock _block;

        public SpriteRenderer Renderer => _renderer != null ? _renderer : (_renderer = GetComponent<SpriteRenderer>());

        private void LateUpdate() => Apply();

        public void Apply()
        {
            if (controller == null) controller = FindFirstObjectByType<HiFiSwayController>();
            if (controller == null) return;
            _block ??= new MaterialPropertyBlock();
            var sr = Renderer;
            sr.GetPropertyBlock(_block);
            if (motionMask != null) _block.SetTexture(MotionMaskId, motionMask);
            _block.SetFloat(PhaseId, controller.Phase);
            _block.SetFloat(WindId, controller.EffectiveWind);
            _block.SetFloat(AmplitudeId, controller.EffectiveAmplitudePx);
            _block.SetFloat(UvId, controller.EffectiveUvDistortionPx);
            _block.SetFloat(VertexEnabledId, useVertexSway ? 1f : 0f);
            _block.SetFloat(UvEnabledId, useUvDistortion ? 1f : 0f);
            _block.SetFloat(SnapId, controller.PixelSnap ? 1f : 0f);
            _block.SetFloat(DebugId, controller.ShowMotionMask ? 1f : 0f);
            _block.SetFloat(PpuId, sr.sprite != null ? sr.sprite.pixelsPerUnit : 100f);
            sr.SetPropertyBlock(_block);
        }
    }
}
