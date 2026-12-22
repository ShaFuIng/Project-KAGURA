using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kagura.Experiments.FoxTail
{
    /// <summary>Asset paths of the isolated fox-tail phase 1 experiment (project-relative).</summary>
    public static class FoxTailPaths
    {
        public const string Root = "Assets/Kagura/Experiments/FoxTail";
        public const string GeneratedDir = Root + "/Generated";
        public const string BodyPng = GeneratedDir + "/body_clean_v001.png";            // approved bytes (reference)
        /// <summary>Body actually drawn: body_clean_v001 + F01's own faint outer outline restored (user approved 2026-12-16).</summary>
        public const string BodyEdgePng = GeneratedDir + "/body_clean_v001_f01edge.png";
        public const string BodyMaskPng = GeneratedDir + "/fox_body_mask.png";
        public const string BodyWeightsPng = GeneratedDir + "/fox_body_weights.png";
        public const string RigJson = GeneratedDir + "/fox_tail_rig.json";
        /// <summary>Poses A / B (user / Codex editable; the builder writes the default only when the file is missing).</summary>
        public const string PosesJson = Root + "/Presets/fox_tail_poses.json";
        /// <summary>Baked nine-tail v005 motion (Evidence/ClaudeCode/HiFiIdle/nine_tails_v005_unity_idle_v001/bake.py).</summary>
        public const string NineV005Bytes = GeneratedDir + "/nine_tails_v005.bytes";
        /// <summary>Approved v007 bake (ArtSource/Approved/HiFiIdle/nine_tails_breath50_vertical_idle_v007), copied under this name.</summary>
        public const string NineV007Bytes = GeneratedDir + "/nine_tails_vertical_v007.bytes";
        public static string TailPng(int n) => $"{GeneratedDir}/tail_{n:00}.png";
        /// <summary>Straight approved art of a curled Idle tail (tail_reconstruction_v003): drawn while it is out of Idle.</summary>
        public static string TailSrcPng(int n) => $"{GeneratedDir}/tail_{n:00}_src.png";
        public const string ScenePath = Root + "/Scenes/FoxTailPhase1.unity";
        public const string ApprovedBodyDir = "../ArtSource/Approved/HiFiIdle/body_clean_v001";
        public const string ApprovedTailDir = "../ArtSource/Approved/HiFiIdle/tail_reconstruction_v003";
        public const string ControlsDraft = "../Evidence/Codex/HiFiIdle/fox_tail_phase1_v001/controls_draft.json";
        public const int Size = 1254;
        public const int TailCount = 9;
        public const int MainTail = 6;
        public const int BodyOrder = 10;   // body sorting order (legacy Animated uses the same)
        public const int PelvisId = 4;     // pelvis_skirt: the tails hang from it
    }

    /// <summary>Per-tail static data written by the builder (source px, top-left origin, y down).</summary>
    [Serializable]
    public sealed class TailDef
    {
        public int n;                 // 1..9
        public Vector2 pivot;         // local pivot inside the PNG (root_px of the approved manifest)
        public Vector2 defaultHang;   // character hanging point for the pivot (default arrangement, provisional)
        public float[] guideX, guideY;// guide polyline root -> tip (controls_draft, arc-length weights)
        public int[] bbox;            // visible bbox in the PNG: x, y, w, h (top-left)
        public int visiblePx;
        public int order;             // sorting order for the layout (0 = not set; idle_v003: manifest z + 1, all behind the body)
        public Vector2 layoutOffset;  // default offset of the Idle layout (idle_v003: the user's arrangement)
        public float layoutAngle;     // default angle of the Idle layout (deg)
        // pose targets (idle_v003, tail_poses_v003 pose_transform): tangent angle along the arc s from the root is
        // theta(s) = axis + poseRot[p] + poseBend[p] * min(s, poseSpan) / poseSpan  (deg, image space = clockwise on screen),
        // p = 0 Idle, 1 A, 2 B. The mesh is the Idle art, so a pose is the change from Idle. Empty = no poses.
        public float[] poseRot, poseBend;
        public float poseSpan;
        // curled Idle tails with approved straight art: the source mesh (its own pivot / straight guide along the axis,
        // same arc length as the Idle guide). Out of Idle this mesh is drawn instead: the curled Idle art cannot unfurl
        // (the fur hidden inside the curl is not in it). srcGuideX empty = none.
        public Vector2 srcPivot;
        public float[] srcGuideX, srcGuideY;
        public int[] srcBbox;
        public TailDef SourceDef() => new TailDef { n = n, pivot = srcPivot, defaultHang = defaultHang, guideX = srcGuideX, guideY = srcGuideY, bbox = srcBbox, order = order };
        public bool HasSource => srcGuideX != null && srcGuideX.Length > 1;
    }

    [Serializable]
    public sealed class FoxTailRig
    {
        public string source;
        public List<TailDef> tails = new List<TailDef>();
        public TailDef Get(int n) => tails.Find(t => t.n == n);
    }

    /// <summary>User-adjustable settings of one tail (own preset file; the HiFi presets are never touched).</summary>
    [Serializable]
    public sealed class TailSettings
    {
        public bool visible;
        [Tooltip("Hanging point offset from the default hang (source px; +x right, +y down).")]
        public Vector2 offset;
        [Range(-180f, 180f)] public float angle;
        [Range(0.4f, 1.6f)] public float scale = 1f;
        [Range(0, 20), Tooltip("Sorting order. Body = 10: below 10 behind the body, above in front.")]
        public int order = 5;
        [Range(0f, 30f), Tooltip("Swing at the tip in degrees (C-shaped bend: small at the root, most at the tip).")]
        public float amplitude = 7f;
        [Range(0.05f, 1.5f), Tooltip("Swing cycles per second.")]
        public float speed = 0.28f;
        [Range(0f, 1f), Tooltip("Phase offset in cycles.")]
        public float phase;
        [Range(0f, 1f), Tooltip("Tip lag behind the root, in cycles across the whole tail.")]
        public float tipDelay = 0.22f;

        public TailSettings Clone() => (TailSettings)MemberwiseClone();
    }

    [Serializable]
    public sealed class FoxTailGlobal
    {
        [Range(0f, 2f)] public float masterAmplitude = 1f;
        [Range(0.25f, 2f)] public float masterSpeed = 1f;
        [Tooltip("All tails swing in step (comparison).")] public bool inPhase;
        [Range(0f, 2f), Tooltip("Follow the body breath (bend added on inhale).")] public float breathFollow = 1f;
        [Range(0f, 2f), Tooltip("Slow wind drift (uses the HiFi wind setting).")] public float windFollow = 1f;
        [Tooltip("Now and then one or two tails make a small active flick.")] public bool activeMoves = true;
        [Range(2f, 20f)] public float activeIntervalSec = 7f;
        [Range(0f, 30f)] public float activeAmplitude = 9f;
        [Range(0f, 3f), Tooltip("How much the tail roots follow the pelvis motion.")] public float rootFollow = 1f;

        // ---- ensemble idle (2026-12-16): the tails move as one mass first, individually second ----
        [Tooltip("Tails move as one mass: shared sway / gust about the pelvis hub, the fan opens a little on inhale, outer " +
                 "tails follow with a small delay, tips lag the roots. Off = phase-1 independent swing (kept for comparison).")]
        public bool ensemble = true;
        [Range(0f, 3f), Tooltip("Shared sideways sway of the whole fan (deg about the hub).")] public float ensembleSwayDeg = 0.8f;
        [Range(0f, 3f), Tooltip("Shared slow air (deg about the hub at wind 0.5), stronger on the outer tails.")] public float ensembleGustDeg = 0.5f;
        [Range(0f, 0.03f), Tooltip("Fan opening on inhale (fraction of each tail's angle from the fan centre).")] public float ensembleFan = 0.008f;
        [Range(0f, 0.4f), Tooltip("Delay of the outermost tails behind the centre (s).")] public float ensembleSpreadDelay = 0.12f;
        [Range(0f, 0.6f), Tooltip("Tip lag behind the root (s).")] public float ensembleTipLag = 0.28f;
        [Range(0f, 0.3f), Tooltip("Per-tail amplitude variation (+/-).")] public float ensembleIndividual = 0.12f;

        // ---- pose transitions Idle / A / B (2026-12-17): root first, the change runs out to the tip ----
        [Range(0.3f, 2.5f), Tooltip("Base time of a pose change (s); each tail gets more or less by how far its tip travels.")] public float poseSeconds = 0.9f;
        [Range(0f, 0.7f), Tooltip("Tip starts this fraction of its time after the root (unfurl from the root out).")] public float poseTipLag = 0.4f;
        [Range(0f, 0.15f), Tooltip("Settling overshoot at the tip (fraction of the change).")] public float poseOvershoot = 0.05f;
        [Range(0f, 0.4f), Tooltip("Outer tails start this much after the fan centre (s).")] public float poseFanDelay = 0.1f;
        [Range(0f, 1f), Tooltip("How much a tail's time follows the distance its tip travels (0 = all the same time).")] public float posePathTiming = 0.35f;

        // ---- nine tails v005 (Codex, selected by the user 2026-12-17): baked per-vertex motion on the user's Idle layout ----
        [Tooltip("Nine tails v005: the motion Codex solved for each tail (06 = tail06 v005, the others shape-specific sweeps), " +
                 "baked per vertex; plays on the Idle layout it was solved for, 4 s swing, after a 6 s fade-in. Replaces the " +
                 "ensemble / independent swing while on; pelvis follow and the body's own idle stay.")]
        public bool nineV005 = false;

        // ---- nine tails v007 (Codex, user approved 2026-12-17): vertical swing on the breath (+50 %), six breaths ----
        [Tooltip("Nine tails v007: up / down swing driven by the character's own breath clock (six breaths = 22.5 s at 16 bpm), " +
                 "baked per vertex on the user's Idle layout. Excludes v005; replaces every other tail drive while on.")]
        public bool nineV007 = true;

        // ---- experiment (2026-12-17, off by default): 06 alone swings left / right like a relaxed animal's tail ----
        [Tooltip("EXPERIMENT: only 06 moves (natural left-right swing with follow-through); the other eight hold their " +
                 "Idle shape; ensemble / breath fan / air / flicks off. Body breath and pelvis follow stay.")]
        public bool tail06Natural;
        [Range(2f, 8f), Tooltip("One full left-right-left swing (s).")] public float natPeriod = 4f;
        [Range(0f, 25f), Tooltip("Bend at the tip at full swing (deg).")] public float natAmpDeg = 11f;
        [Range(0.8f, 2.5f), Tooltip("Where the bend sits along the tail (higher = more toward the tip).")] public float natProfile = 1.3f;
        [Range(0f, 1f), Tooltip("The tip follows the swing this late (s): mid turns first at a reversal, the tip still goes on.")] public float natTipLag = 0.4f;
        [Range(0.5f, 3f), Tooltip("How the delay grows toward the tip.")] public float natLagShape = 1.5f;
        [Range(0.3f, 4f), Tooltip("Spring speed near the root (Hz).")] public float natRootHz = 1.5f;
        [Range(0.2f, 3f), Tooltip("Spring speed at the tip (Hz): lower = more carry-on and settle.")] public float natTipHz = 0.62f;
        [Range(0.1f, 1.5f), Tooltip("Damping near the root.")] public float natRootDamp = 0.8f;
        [Range(0.1f, 1.5f), Tooltip("Damping at the tip: lower = more rebound after the reversal.")] public float natTipDamp = 0.35f;
        [Range(0f, 0.99f), Tooltip("Shape of the swing: 0 = sine, near 1 = even speed with a brisker turn (more follow-through).")] public float natTurnSharp = 0.95f;
        [Range(0f, 4f), Tooltip("Fade-in from rest (s).")] public float natRampIn = 1.5f;

        public FoxTailGlobal Clone() => (FoxTailGlobal)MemberwiseClone();
    }

    [Serializable]
    public sealed class FoxTailPreset
    {
        public FoxTailGlobal global = new FoxTailGlobal();
        public TailSettings[] tails = new TailSettings[FoxTailPaths.TailCount];
    }

    public enum FoxViewMode { Legacy, NoTail, MainTail, Custom, AllNine }

    public enum FoxTailPose { Idle = 0, A = 1, B = 2 }

    /// <summary>One tail in pose A or B (fox_tail_poses.json; editable by hand, in the panel, or by Codex).</summary>
    [Serializable]
    public sealed class FoxTailPoseTail
    {
        public int n;                                   // tail number 1..9
        [Tooltip("Hanging point offset from the default hang (source px; +x right, +y down), like the panel's Offset.")]
        public Vector2 offset;
        [Tooltip("Whole-tail turn about its root (deg; + = counter-clockwise on screen), like the panel's Angle.")]
        public float angle;
        [Range(0f, 1f), Tooltip("Only curled Idle tails (02, 07, 09): 1 = keep the Idle curl, 0 = straight (the tip keeps its direction, the root part swings round).")]
        public float curl = 1f;
        [Range(-90f, 90f), Tooltip("Extra bend spread evenly along the tail (deg at the tip; + = counter-clockwise).")]
        public float bend;
        public FoxTailPoseTail Clone() => (FoxTailPoseTail)MemberwiseClone();
    }

    /// <summary>Poses A and B for the nine tails. Idle is the Idle layout (tails[] / fox_tail_preset.json).</summary>
    [Serializable]
    public sealed class FoxTailPoses
    {
        public string about = "";
        public FoxTailPoseTail[] A = new FoxTailPoseTail[0], B = new FoxTailPoseTail[0];
        public FoxTailPoseTail[] Get(FoxTailPose p) => p == FoxTailPose.A ? A : p == FoxTailPose.B ? B : null;
        public FoxTailPoseTail Get(FoxTailPose p, int n) { var a = Get(p); if (a == null) return null; foreach (var t in a) if (t != null && t.n == n) return t; return null; }
    }
}
