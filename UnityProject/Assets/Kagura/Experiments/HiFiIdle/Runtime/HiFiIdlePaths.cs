namespace Kagura.Experiments.HiFiIdle
{
    /// <summary>Asset paths of the isolated EXP-HIFI-IDLE experiment (project-relative).</summary>
    public static class HiFiIdlePaths
    {
        public const string Root = "Assets/Kagura/Experiments/HiFiIdle";
        public const string SourcePng = Root + "/Source/kagura_f01.png";
        public const string TemplateJson = Root + "/Source/region_template_v0.json";
        public const string PartMaskPng = Root + "/Generated/hifi_idle_partmask.png";
        public const string PartWeightsPng = Root + "/Generated/hifi_idle_partweights.png";
        public const string V1PartMaskPng = Root + "/Generated/v1/hifi_idle_partmask_v1.png";
        public const string V1PartWeightsPng = Root + "/Generated/v1/hifi_idle_partweights_v1.png";
        public const string RigBakedJson = Root + "/Generated/hifi_idle_rig_baked.json";
        public const string SgMaterial = Root + "/Generated/M_HiFiIdle_SG.mat";
        public const string HlslMaterial = Root + "/Generated/M_HiFiIdle_HLSL.mat";
        public const string ScenePath = Root + "/Scenes/HiFiIdleExperiment.unity";
        public const string ReferenceDir = Root + "/Reference/V001";
        public const string ShaderGraphName = "Kagura/Experiments/SG_HiFiIdleSpriteLit";
        public const string HlslShaderName = "Kagura/Experiments/HiFiIdleSpriteLit_HLSL";
        public const float PixelsPerUnit = 100f;
        public const int SourceSize = 1254;
    }
}
