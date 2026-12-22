namespace Kagura.Experiments.HiFiIdle
{
    /// <summary>Final showcase (KAGURA VFX Showcase): while <see cref="Active"/> is true the experiment panels
    /// skip their own hotkeys and IMGUI, so only the unified showcase tool bench reads input.
    /// Character walking (A/D, arrows, Z/X/C stations in LabStage) is left on. Default false = old behaviour.</summary>
    public static class ShowcaseInputGate
    {
        public static bool Active;
    }
}
