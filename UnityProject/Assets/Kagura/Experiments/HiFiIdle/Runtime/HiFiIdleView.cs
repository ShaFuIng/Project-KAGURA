using System;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle
{
    public enum CompareMode { Animated, Original, Split, Onion, MotionHeat, Regions }
    public enum ViewPreset { Full, Head, FeetUmbrella, OneToOne }

    /// <summary>
    /// Original ↔ animation comparison and camera framing.
    ///   Animated   : deformed sprite (Shader Graph material).
    ///   Original   : untouched sprite with URP Sprite-Lit-Default (ground truth).
    ///   Split      : draggable divider; left = original (same Graph material at intensity 0), right = animated.
    ///   Onion      : original at 50 % over the animation.
    ///   MotionHeat : black = pixel identical to the original, blue→red = 0→4 px displacement.
    ///   Regions    : provisional part regions (blue = protected parts).
    /// Optional: V001 GPT frame-by-frame reference played next to the character (150 ms/frame).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class HiFiIdleView : MonoBehaviour
    {
        public HiFiIdleController controller;
        [Tooltip("V3 expression layer (natural blink, manual v005). Optional.")]
        public HiFiIdleExpressionController expression;
        [Tooltip("C-lite v004 tassel layers (body on the inpainted base + separate tassel sprite). Optional.")]
        public HiFiIdleCliteController clite;
        public SpriteRenderer tassels;
        public Camera cam;
        public SpriteRenderer animated;
        public SpriteRenderer originalClip;
        public SpriteRenderer original;
        public SpriteRenderer reference;
        public Sprite[] referenceFrames;
        public float referenceFrameSeconds = 0.15f;
        public float referenceOffsetX = 12.8f;
        [Tooltip("v1 part mask / weights (before the Codex art review v1 fixes), for A/B comparison.")]
        public Texture2D v1Mask, v1Weights;
        [SerializeField] bool useV1Mask;

        [SerializeField] CompareMode mode = CompareMode.Animated;
        [SerializeField, Range(0f, 1f)] float split01 = 0.62f;
        [SerializeField] bool showReference;
        [SerializeField] bool pointFilter;
        [SerializeField] ViewPreset preset = ViewPreset.Full;

        public event Action Changed;
        /// <summary>Share of the screen width covered by the control panel (camera shifts so the character stays visible).</summary>
        public static float PanelWidthFraction = 0.24f;
        /// <summary>Share of the screen width covered by the expression panel on the right.</summary>
        public static float RightPanelWidthFraction = 0f;

        static readonly int IntensityId = Shader.PropertyToID("_KgIntensity");
        static readonly int ClipId = Shader.PropertyToID("_KgClip");
        static readonly int DebugId = Shader.PropertyToID("_KgDebug");
        static readonly int MaskId = Shader.PropertyToID("_KgMask");
        static readonly int WeightsId = Shader.PropertyToID("_KgWeights");
        Texture _v2Mask, _v2Weights;

        MaterialPropertyBlock _mpb;
        float _refTime;
        FilterMode _initialFilter;
        Texture _sourceTexture;

        public CompareMode Mode { get => mode; set { mode = value; Apply(); Changed?.Invoke(); } }
        public float Split01 { get => split01; set { split01 = Mathf.Clamp01(value); Apply(); Changed?.Invoke(); } }
        public bool ShowReference { get => showReference; set { showReference = value; ApplyFraming(); Apply(); Changed?.Invoke(); } }
        public ViewPreset Preset { get => preset; set { preset = value; ApplyFraming(); Changed?.Invoke(); } }
        public bool PointFilter
        {
            get => pointFilter;
            set
            {
                pointFilter = value;
                if (_sourceTexture != null) _sourceTexture.filterMode = value ? FilterMode.Point : _initialFilter;
                if (expression != null && expression.atlas != null) expression.atlas.filterMode = value ? FilterMode.Point : FilterMode.Bilinear;
                Changed?.Invoke();
            }
        }

        public bool HasV1Mask => v1Mask != null && v1Weights != null;
        public bool UseV1Mask { get => useV1Mask && HasV1Mask; set { useV1Mask = value; Apply(); Changed?.Invoke(); } }

        public float SplitWorldX => cam != null ? cam.ViewportToWorldPoint(new Vector3(split01, 0.5f, 0f)).x : 0f;

        void Start()
        {
            if (animated != null && animated.sprite != null)
            {
                _sourceTexture = animated.sprite.texture;
                _initialFilter = _sourceTexture.filterMode;
            }
            ApplyFraming();
            Apply();
        }

        void OnDestroy()
        {
            if (_sourceTexture != null) _sourceTexture.filterMode = _initialFilter;
            if (expression != null && expression.atlas != null) expression.atlas.filterMode = FilterMode.Bilinear;
        }

        void LateUpdate()
        {
            if (showReference && reference != null && referenceFrames != null && referenceFrames.Length > 0 && controller != null)
            {
                if (!controller.paused) _refTime += Time.deltaTime * controller.timeScale;
                int f = Mathf.FloorToInt(_refTime / referenceFrameSeconds) % referenceFrames.Length;
                reference.sprite = referenceFrames[f];
            }
            Apply();
        }

        public void ResetView()
        {
            mode = CompareMode.Animated; split01 = 0.62f; showReference = false; preset = ViewPreset.Full;
            PointFilter = false;
            ApplyFraming();
            Apply();
            Changed?.Invoke();
        }

        public void Apply()
        {
            if (controller == null) return;
            _mpb ??= new MaterialPropertyBlock();
            float k = controller.Intensity;
            bool split = mode == CompareMode.Split;

            if (animated != null)
            {
                animated.enabled = mode != CompareMode.Original;
                SetBlock(animated, k, split ? new Vector4(SplitWorldX, 1f, 0f, 0f) : Vector4.zero,
                    mode == CompareMode.MotionHeat ? 1f : mode == CompareMode.Regions ? 2f : 0f);
            }
            if (tassels != null)
            {
                bool on = clite != null && clite.Active && animated != null && animated.enabled;
                tassels.enabled = on;
                if (on)
                    SetBlock(tassels, k, split ? new Vector4(SplitWorldX, 1f, 0f, 0f) : Vector4.zero,
                        mode == CompareMode.MotionHeat ? 1f : mode == CompareMode.Regions ? 2f : 0f, clite.layerMask, clite.layerWeights);
            }
            if (originalClip != null)
            {
                originalClip.enabled = split;
                SetBlock(originalClip, 0f, new Vector4(SplitWorldX, -1f, 0f, 0f), 0f);
            }
            if (original != null)
            {
                original.enabled = mode == CompareMode.Original || mode == CompareMode.Onion;
                original.color = mode == CompareMode.Onion ? new Color(1f, 1f, 1f, 0.5f) : Color.white;
            }
            if (reference != null) reference.enabled = showReference;
        }

        void SetBlock(SpriteRenderer sr, float intensity, Vector4 clip, float debug, Texture maskOverride = null, Texture weightsOverride = null)
        {
            sr.GetPropertyBlock(_mpb);
            if (_v2Mask == null && sr.sharedMaterial != null && sr.sharedMaterial.HasProperty(MaskId))
            {
                _v2Mask = sr.sharedMaterial.GetTexture(MaskId);
                _v2Weights = sr.sharedMaterial.GetTexture(WeightsId);
            }
            if (maskOverride == null && sr == animated && clite != null && clite.BodyTextures(out var bm, out var bw) && !UseV1Mask)
            { maskOverride = bm; weightsOverride = bw; }
            if (maskOverride != null)
            {
                _mpb.SetTexture(MaskId, maskOverride);
                _mpb.SetTexture(WeightsId, weightsOverride);
            }
            else if (_v2Mask != null)
            {
                _mpb.SetTexture(MaskId, UseV1Mask ? v1Mask : _v2Mask);
                _mpb.SetTexture(WeightsId, UseV1Mask ? v1Weights : _v2Weights);
            }
            _mpb.SetFloat(IntensityId, intensity);
            _mpb.SetVector(ClipId, clip);
            _mpb.SetFloat(DebugId, debug);
            if (expression != null) expression.WriteBlock(_mpb, sr == animated);
            sr.SetPropertyBlock(_mpb);
        }

        public void ApplyFraming()
        {
            if (cam == null) return;
            float aspect = cam.aspect > 0f ? cam.aspect : 16f / 9f;
            Vector2 c; float size;
            switch (preset)
            {
                case ViewPreset.Head: c = new Vector2(0.48f, 4.3f); size = 2.7f; break;
                case ViewPreset.FeetUmbrella: c = new Vector2(0.7f, -4.6f); size = 2.7f; break;
                case ViewPreset.OneToOne: c = new Vector2(0f, 0f); size = Mathf.Max(1f, cam.pixelHeight) / (2f * HiFiIdlePaths.PixelsPerUnit); break;
                default:
                    if (showReference) { c = new Vector2(referenceOffsetX * 0.5f, 0f); size = Mathf.Max(6.7f, (referenceOffsetX + 13.4f) * 0.5f / aspect); }
                    else { c = Vector2.zero; size = 6.7f; }
                    break;
            }
            // Leave room for the control panel on the left in the full views.
            if (preset != ViewPreset.OneToOne) c.x -= size * aspect * (PanelWidthFraction - RightPanelWidthFraction);
            cam.orthographicSize = size;
            cam.transform.position = new Vector3(c.x, c.y, cam.transform.position.z);
        }
    }
}
