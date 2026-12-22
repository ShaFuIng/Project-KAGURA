using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// Zone D rain occlusion data (art px, top-left origin). The approved background is one composited picture with no
    /// depth, so these shapes are hand-measured approximations on view.png (checked by overlay in the R01 evidence,
    /// 11_occlusion_diagnostic.png); mask_shelter (pixel truth of the dry area under the roof) and mask_eave come from the
    /// approved hand-off and are read through <see cref="ZoneDiagnostics"/>.
    /// - Shrine-depth rain (MidBack) stops on the roof: x 1025..1500, at or below <see cref="RoofTop"/>. It never enters
    ///   mask_shelter. No roof splash and no eave drip in round 1.
    /// - Far rain (behind the shrine, the lanterns and the platform) is hidden while it crosses <see cref="FarOccluders"/>
    ///   or the roof; it still shows through the open sides of the shelter (the forest behind it).
    /// - Walkway and near rain are in front of the shrine and are never cut by it.
    /// </summary>
    public static class RainZoneD
    {
        public const float RoofX0 = 1025f, RoofX1 = 1500f;
        /// <summary>Roof outline top: left hip (1025,408) -> ridge (1080,268)..(1420,268) -> right hip (1500,398).</summary>
        public static readonly Vector2[] RoofPolygon = { new Vector2(1025, 408), new Vector2(1080, 268), new Vector2(1420, 268), new Vector2(1500, 398) };
        /// <summary>Bottom of the roof / eave band used for the far-rain cut (mask_eave lies at y 346..411).</summary>
        public const float RoofBottom = 412f;

        /// <summary>Opaque structures in front of the far rain (x0, y0, x1, y1 inclusive, art px): four pillars, cross beams,
        /// basin, stone platform, three lanterns.</summary>
        public static readonly RectInt[] FarOccluders =
        {
            R(1078, 400, 1108, 672), R(1145, 400, 1178, 672), R(1336, 400, 1366, 664), R(1396, 400, 1430, 672),
            R(1060, 400, 1470, 455), R(1185, 575, 1382, 668), R(1055, 655, 1466, 714),
            R(18, 485, 108, 714), R(968, 485, 1056, 714), R(1548, 485, 1631, 714),
        };

        /// <summary>Lantern lights (anchors_D.json "lights"): streaks within RainLabSettings.warmRadius lean warm.</summary>
        public static readonly Vector2[] Lights = { new Vector2(62, 555), new Vector2(1012, 555), new Vector2(1594, 555) };

        static RectInt R(int x0, int y0, int x1, int y1) => new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);

        /// <summary>Top of the roof at column x (art px), or +inf outside the roof span.</summary>
        public static float RoofTop(float x)
        {
            if (x < RoofX0 || x > RoofX1) return float.PositiveInfinity;
            var p = RoofPolygon;
            for (int i = 0; i < p.Length - 1; i++)
                if (x >= p[i].x && x <= p[i + 1].x)
                    return Mathf.Lerp(p[i].y, p[i + 1].y, (x - p[i].x) / Mathf.Max(1e-3f, p[i + 1].x - p[i].x));
            return float.PositiveInfinity;
        }

        public static bool InRoof(float x, float y) => y >= RoofTop(x) && y <= RoofBottom;

        public static bool FarHidden(float x, float y)
        {
            if (InRoof(x, y)) return true;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            foreach (var r in FarOccluders) if (ix >= r.xMin && ix < r.xMax && iy >= r.yMin && iy < r.yMax) return true;
            return false;
        }
    }
}
