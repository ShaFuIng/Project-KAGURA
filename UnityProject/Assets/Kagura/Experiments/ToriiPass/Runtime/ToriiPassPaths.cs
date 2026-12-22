using UnityEngine;

namespace Kagura.Experiments.ToriiPass
{
    /// <summary>One approved gate art version. Scale = art px per canvas px; world size stays the v004 canvas.</summary>
    public sealed class GateSet
    {
        public string Id, ApprovedDir, ArtDir, ScenePath;
        public int Scale;
        /// <summary>Scene gets the ToriiFieldIdle portrait/field switch (default Field). v004 keeps the portrait idle.</summary>
        public bool FieldIdle;
        public float PixelsPerUnit => ToriiPassPaths.PixelsPerUnit * Scale;
        public string GateBack => ArtDir + "/gate_back.png";
        public string GateFront => ArtDir + "/gate_front.png";
        public string GateView => ArtDir + "/gate_view.png";
    }

    /// <summary>
    /// T05 torii pass-through local test (shrine_estate_v004 and v005). Isolated: not in Build Settings, does not touch
    /// the formal scene (shrine_night_v002 / KaguraShowcase) or the HiFi Idle experiment files.
    /// Canvas space = the 544x306 v004 handoff preview (v005 art is the same canvas at 3x), origin top-left, y down, 1 canvas px = 1/100 world unit.
    /// </summary>
    public static class ToriiPassPaths
    {
        public static readonly GateSet V004 = new GateSet
        {
            Id = "v004", Scale = 1, ApprovedDir = "../ArtSource/Approved/Environment/shrine_estate_v004",
            ArtDir = "Assets/Kagura/Experiments/ToriiPass/Art", ScenePath = "Assets/Kagura/Experiments/ToriiPass/Scenes/ToriiPassTest_v004.unity",
        };
        /// <summary>HD redraw (1632x918, 3x). Same world size, camera and character as v004.</summary>
        public static readonly GateSet V005 = new GateSet
        {
            Id = "v005", Scale = 3, FieldIdle = true, ApprovedDir = "../ArtSource/Approved/Environment/shrine_estate_v005",
            ArtDir = "Assets/Kagura/Experiments/ToriiPass/Art_v005", ScenePath = "Assets/Kagura/Experiments/ToriiPass/Scenes/ToriiPassTest_v005.unity",
        };
        public static readonly GateSet[] Sets = { V004, V005 };
        public static GateSet Find(string id) => System.Array.Find(Sets, s => s.Id == id);

        public const string Root = "Assets/Kagura/Experiments/ToriiPass";

        public const int CanvasW = 544, CanvasH = 306;
        public const float PixelsPerUnit = 100f;
        public const int GroundY = 249;                       // feet line (bottom edge of the opaque character)
        public static readonly Vector2Int LeftFrontContact = new Vector2Int(204, 258);
        public static readonly Vector2Int RightRearContact = new Vector2Int(291, 239);
        public static readonly int[] Stations = { 204, 249, 291 };
        public const float MinX = 150f, MaxX = 350f;

        /// <summary>Same resampling as the Codex preview actor (1254 px -> 96 px box, opaque height about 92 px).</summary>
        public const float CharacterScale = 96f / 1254f;

        public static Vector3 CanvasToWorld(float x, float y) => new Vector3(x / PixelsPerUnit, -y / PixelsPerUnit, 0f);
    }
}
