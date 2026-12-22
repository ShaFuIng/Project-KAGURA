using UnityEngine;

namespace Kagura.Spikes.HiFiSpriteAnim
{
    /// <summary>
    /// Shared constants of the spike placeholder character (canvas, pivot, asset paths).
    /// The real Master Reference is never touched; everything here is generated.
    /// </summary>
    public static class HiFiPlaceholderLayout
    {
        public const int CanvasSize = 512;
        public const float PixelsPerUnit = 100f;
        /// <summary>Bottom pivot shared with Codex T02 convention (256, 48).</summary>
        public static readonly Vector2 FootPivotPx = new Vector2(256f, 48f);

        public const string Root = "Assets/Kagura/Spikes/HiFiSpriteAnim";
        public const string GeneratedDir = Root + "/Generated";
        public const string ScenePath = Root + "/Scenes/HiFiSpriteAnimSpike.unity";
        public const string ShaderName = "Kagura/Spikes/HiFiSpriteSway";
        public const string CompositePath = GeneratedDir + "/hifi_composite.png";
        public const string CompositeMaskPath = GeneratedDir + "/hifi_composite_motionmask.png";
        public const string ProbeMaskPath = GeneratedDir + "/hifi_probe_mask.png";
        public const string MaterialPath = GeneratedDir + "/M_HiFiSpriteSway.mat";

        public static string LayerPath(string layer) => $"{GeneratedDir}/hifi_layer_{layer}.png";
        public static string LayerMaskPath(string layer) => $"{GeneratedDir}/hifi_layer_{layer}_motionmask.png";

        /// <summary>Probe mask: R=255 strictly protected pixel, G=255 moving tip, B = protected part id * 32.</summary>
        public static readonly string[] ProtectedPartNames = { "none", "body_feet", "face_head", "umbrella" };

        /// <summary>Column centres of the five comparison variants (world units, scale 1, 100 px/unit).</summary>
        public static readonly float[] ColumnX = { -7.68f, -3.84f, 0f, 3.84f, 7.68f };
        public const float BaselineY = -2.2f;
        public static readonly string[] VariantNames =
        {
            "A_Original", "B_VertexMesh", "C_UvDistortion", "D_LayeredTween", "E_HybridLayeredShader"
        };
        public static readonly string[] VariantLabels =
        {
            "A Original (static)",
            "B Vertex + Mask + Mesh",
            "C UV Distortion + Mask",
            "D Layers + Tween",
            "E Hybrid: Layers + Shader"
        };
    }
}
