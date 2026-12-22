using UnityEngine;
using Kagura.Experiments.ToriiPass;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// T05 Particle Art Lab (Unity) — paths and coordinate conversion. Isolated experiment, not in Build Settings.
    /// Zone E = approved shrine_estate_v005 torii (1632x918 art px, top-left origin, y down), reused from the ToriiPass
    /// v005 scene: same camera (orthographic size 1.53, 5.44 x 3.06 world units), same character and layer order.
    /// 1 art px = 1/300 world unit. At a 1080 px tall render, 1 world unit = 1080 / 3.06 = 352.94 screen px.
    /// </summary>
    public static class ParticleArtLabPaths
    {
        public const string Root = "Assets/Kagura/Experiments/ParticleArtLab";
        public const string ScenePath = Root + "/Scenes/ParticleArtLab_E_v001.unity";
        public const string ArtDir = Root + "/Art/env01_64_v001";
        public const string SheetAsset = ArtDir + "/env01_64_v001_sheet.png";
        public const string ManifestAsset = ArtDir + "/env01_64_v001.json";
        public const string PresetDir = Root + "/Presets";
        public const string UserPresetAsset = PresetDir + "/sakura_lab_user.json";
        /// <summary>Approved hand-off, relative to the Unity project folder (read-only).</summary>
        public const string ApprovedDir = "../ArtSource/Approved/VFX/env01_sakura_v001/px64";
        public const string ApprovedManifest = ApprovedDir + "/env01_64_v001.json";
        public const string SheetFile = "env01_64_v001_sheet.png";
        /// <summary>Approved zone E background (read-only); round 2 derives the canopy emit area from its blossom pixels.</summary>
        public const string ApprovedGateBack = "../ArtSource/Approved/Environment/shrine_estate_v005/gate_back.png";

        // ---- round 3: ENV-02 leaves (stand-alone test scene) and zone C (kagura plaza)
        public const string LeafScenePath = Root + "/Scenes/ParticleArtLab_LeafTest_v001.unity";
        public const string LeafArtDir = Root + "/Art/env02_64_v001";
        public const string LeafSheetFile = "env02_64_v001_sheet.png";
        public const string LeafSheetAsset = LeafArtDir + "/" + LeafSheetFile;
        public const string LeafApprovedDir = "../ArtSource/Approved/VFX/env02_leaves_v001/px64";
        public const string LeafManifestName = "env02_64_v001.json";
        // ENV-02 v002 night-readability CANDIDATE (not approved): imported for comparison only, never the scene default
        public const string LeafV002ArtDir = Root + "/Art/env02_64_v002_candidate";
        public const string LeafV002SheetFile = "env02_64_v002_sheet.png";
        public const string LeafV002SheetAsset = LeafV002ArtDir + "/" + LeafV002SheetFile;
        public const string LeafV002CandidateDir = "../ArtSource/VFX/env02_leaves_v002/px64";
        public const string LeafV002ManifestName = "env02_64_v002.json";
        public const string LeafV002WeightsFile = "../ArtSource/VFX/env02_leaves_v002/spawn_weights.json";
        // ENV-02 v003 night-readability CANDIDATE (not approved): imported for comparison only, never the scene default
        public const string LeafV003ArtDir = Root + "/Art/env02_64_v003_candidate";
        public const string LeafV003SheetFile = "env02_64_v003_sheet.png";
        public const string LeafV003SheetAsset = LeafV003ArtDir + "/" + LeafV003SheetFile;
        public const string LeafV003CandidateDir = "../ArtSource/VFX/env02_leaves_v003/px64";
        public const string LeafV003ManifestName = "env02_64_v003.json";
        public const string LeafV003WeightsFile = "../ArtSource/VFX/env02_leaves_v003/spawn_weights.json";
        public const string LeafWeightsFile = "../ArtSource/Approved/VFX/env02_leaves_v001/spawn_weights.json";
        public const string ZoneCScenePath = Root + "/Scenes/ParticleArtLab_C_v001.unity";
        public const string ZoneCArtDir = Root + "/Art/zone_C_v001";
        public const string ZoneCApprovedDir = "../ArtSource/Approved/Environment/zone_C_v001";
        public const string ZoneCBack = "zonec_l00_back_v001.png", ZoneCFront = "zonec_l20_front_v001.png", ZoneCView = "view.png";
        public static readonly string[] ZoneCMasks = { "canopy", "drip", "eave", "ground", "shelter", "wet" };

        // zone D forest approach (approved zone_D_v001): leaves from the zone's 127 broadleaf canopy points, no sakura
        public const string ZoneDScenePath = Root + "/Scenes/ParticleArtLab_D_v001.unity";
        public const string ZoneDArtDir = Root + "/Art/zone_D_v001";
        public const string ZoneDApprovedDir = "../ArtSource/Approved/Environment/zone_D_v001";
        public const string ZoneDBack = "zoned_l00_back_v001.png", ZoneDFront = "zoned_l20_front_v001.png", ZoneDView = "view.png";
        public static readonly string[] ZoneDMasks = { "canopy", "drip", "eave", "ground", "shelter", "wet", "basin" };
        /// <summary>Back edge of the wet stone road in zone D (first row of mask_wet): far leaves vanish here.</summary>
        public const float ZoneDBackEdgeY = 714f;
        /// <summary>First row of the zone D front stone layer (zoned_l20_front).</summary>
        public const float ZoneDFrontStartY = 776f;

        // T06 rain round 1: a saved copy of the zone D scene with the rain field (the zone D scene itself is not modified)
        public const string RainR01ScenePath = Root + "/Scenes/ParticleArtLab_D_Rain_R01.unity";
        // T06 rain R03 (three approved rates) + R04 (approved impact splashes), zone D: a separate scene; R01 stays as the fallback
        public const string RainR04ScenePath = Root + "/Scenes/ParticleArtLab_D_Rain_R04.unity";
        /// <summary>Codex's approved R04 capture (read-only): per-rate impact CSVs the Unity port must reproduce exactly.</summary>
        public const string RainR04CodexCapture = "../Evidence/Codex/T06/zone_D_rain_r04/capture";
        // T06 rain R05 CANDIDATE (eave drips, canopy drips, basin ripples) on top of R03 + R04: its own scene; R04 stays the regression baseline
        public const string RainR05ScenePath = Root + "/Scenes/ParticleArtLab_D_Rain_R05.unity";
        /// <summary>Codex's R05 candidate capture (read-only): per-rate water / ring / impact CSVs the Unity port must reproduce.</summary>
        public const string RainR05CodexCapture = "../Evidence/Codex/T06/zone_D_rain_r05/capture";
        // T06 rain R07 APPROVED (user 2026-12-18): R06-C streaks + R07 paired walkway splashes + R04 impacts + R05 drips / ripples.
        // Formal zone D rain entry; R01 / R04 / R05 scenes stay as history and regression baselines.
        public const string RainR07ScenePath = Root + "/Scenes/ParticleArtLab_D_Rain_R07.unity";
        /// <summary>Codex's R07 capture (read-only): per-frame visible streak counts and paired walkway splash totals per rate.</summary>
        public const string RainR07CodexCapture = "../Evidence/Codex/T06/zone_D_rain_r07/capture";

        // approved static zones A (main hall, stone stairs), B (worship hall forecourt), F (stairs down to the village):
        // static packages only (no approved dynamics), built by ZoneLabBuilder.BuildStaticZone
        public const string ZoneAScenePath = Root + "/Scenes/ParticleArtLab_A_v001.unity";
        public const string ZoneBScenePath = Root + "/Scenes/ParticleArtLab_B_v001.unity";
        public const string ZoneFScenePath = Root + "/Scenes/ParticleArtLab_F_v001.unity";
        public static readonly string[] ZoneAMasks = { "canopy", "eave", "ground", "shelter", "steps", "wet" };
        public static readonly string[] ZoneBMasks = { "drip", "eave", "ground", "shelter", "steps", "wet" };
        public static readonly string[] ZoneFMasks = { "ground", "lanterns", "mist_far", "mist_near", "paddy", "steps", "wet", "windows" };
        /// <summary>Zone F: the flat platform (feet Y=747) ends at X=1360; the stairs to the right are background only.</summary>
        public const float ZoneFPlatformEndX = 1360f;

        public const int ArtW = 1632, ArtH = 918;
        public const int ArtScale = 3;                                                     // v005 art px per v004 canvas px
        public const float ArtPerUnit = ToriiPassPaths.PixelsPerUnit * ArtScale;          // 300
        public const int ReferenceRenderHeight = 1080;
        public const int CellPx = 64, ShapeCount = 8;

        /// <summary>Zone E sakura emit anchors (shrine_vfx_refs_v001/anchors.json, art px) and ground line.</summary>
        public static readonly Vector2[] EmitAnchors = { new Vector2(1312, 175), new Vector2(1518, 102), new Vector2(1535, 294) };
        public const float GroundY = 747f;
        /// <summary>Back edge of the stone platform (art px, measured on the v005 frame): far petals vanish here.</summary>
        public const float PlatformBackY = 718f;
        /// <summary>Canopy search window (art px) for the blossom mask: x &gt;= CanopyMinX, y &lt; CanopyMaxY.</summary>
        public const int CanopyMinX = 1100, CanopyMaxY = 460, CanopyGrid = 8;
        /// <summary>Character station used by the lab (art px), = ToriiPass canvas X 249 (between the pillars).</summary>
        public const float CharacterStationCanvasX = 249f;

        /// <summary>Blossom-pink test used for the canopy mask (opaque, red-dominant pink; excludes bark, sky, neon).</summary>
        public static bool IsBlossom(Color32 c) => c.a > 200 && c.r > 150 && c.r - c.g > 45 && c.b > c.g - 10 && c.r > c.b;

        public static Vector3 ArtToWorld(float x, float y) => new Vector3(x / ArtPerUnit, -y / ArtPerUnit, 0f);
        public static Vector2 WorldToArt(Vector3 w) => new Vector2(w.x * ArtPerUnit, -w.y * ArtPerUnit);

        /// <summary>World units covered by one screen pixel for an orthographic camera rendered renderHeight px tall.</summary>
        public static float WorldPerScreenPx(float orthographicSize, int renderHeight) => 2f * orthographicSize / renderHeight;

        /// <summary>World edge length of an un-rotated particle square that shows displayPx screen px (transparent margin included).</summary>
        public static float WorldSizeForScreenPx(float displayPx, float orthographicSize, int renderHeight = ReferenceRenderHeight)
            => displayPx * WorldPerScreenPx(orthographicSize, renderHeight);
    }
}
