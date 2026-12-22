using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle
{
    /// <summary>How a part is deformed by the shader.</summary>
    public enum PartMode { Static = 0, Rigid = 1, Flex = 2 }

    /// <summary>Behaviour class; derived from the part ID ranges agreed with Codex (Docs/PROPOSAL_HIFI_IDLE.md 4.1).</summary>
    public enum PartKind
    {
        None, Static, Legs, Umbrella, GripHand, Pelvis, Belt, Chest, Neck, Head, ArmL, ArmR, SleeveL, SleeveR,
        Twintail, HairOrnament, Tail, Tassel, UmbrellaCharm, Talisman
    }

    /// <summary>Slider group that scales a part's amplitude.</summary>
    public enum PartGroup { None, Chest, Shoulders, Head, Belt, Sleeves, Hair, Tails, Tassels, Talismans, Skirt, Legs }

    [Serializable]
    public sealed class RigPolygon
    {
        public float[] pts;
    }

    /// <summary>One part as stored in the region template / Codex rig JSON (top-left pixel origin).</summary>
    [Serializable]
    public sealed class RigPartJson
    {
        public int id;
        public string name;
        public float[] root;
        public float[] tip;
        public RigPolygon[] polys;
    }

    [Serializable]
    public sealed class RigJson
    {
        public string comment;
        public string source;
        public int size;
        public RigPartJson[] parts;
    }

    /// <summary>Runtime part description in texture pixels with Unity's bottom-left origin.</summary>
    [Serializable]
    public sealed class RigPart
    {
        public int id;
        public string name;
        public Vector2 root;
        public Vector2 tip;
        public int parentId;
        public PartKind Kind => HiFiIdleRig.KindOf(id);
        public PartMode Mode => HiFiIdleRig.ModeOf(Kind);
        public PartGroup Group => HiFiIdleRig.GroupOf(Kind);
        public float Length => Mathf.Max(1f, (tip - root).magnitude);
    }

    /// <summary>Rig written by the mask baker (bottom-left origin, parents resolved). Loaded at runtime.</summary>
    [Serializable]
    public sealed class RigBaked
    {
        public string source;
        public int width;
        public int height;
        public List<RigPart> parts = new List<RigPart>();
    }

    public static class HiFiIdleRig
    {
        public const int MaxParts = 48;

        public static PartKind KindOf(int id)
        {
            switch (id)
            {
                case 1: return PartKind.Legs;
                case 2: return PartKind.Umbrella;
                case 3: return PartKind.GripHand;
                case 4: return PartKind.Pelvis;
                case 5: return PartKind.Belt;
                case 6: return PartKind.Chest;
                case 7: return PartKind.Neck;
                case 8: return PartKind.Head;
                case 9: return PartKind.ArmL;
                case 10: return PartKind.ArmR;
                case 11: return PartKind.SleeveL;
                case 12: return PartKind.SleeveR;
                case 13: case 14: return PartKind.Twintail;
                case 15: case 16: return PartKind.HairOrnament;
                case 40: return PartKind.UmbrellaCharm;
            }
            if (id >= 20 && id <= 29) return PartKind.Tail;
            if (id >= 30 && id <= 39) return PartKind.Tassel;
            if (id >= 41 && id <= 43) return PartKind.Talisman;
            return PartKind.None;
        }

        // Ground contact (user decision 2026-12-15: legs / skirt / umbrella may move, but the boot soles and
        // the umbrella tip stay planted). Texture px, bottom-left origin, 1254 px source.
        public const float GroundLegsMaxY = 194f;     // boots below the ankle cuffs (top-left y >= 1060)
        public const float GroundUmbrellaMaxY = 64f;  // umbrella ferrule (top-left y >= 1190)
        public const float SwayStartY = GroundLegsMaxY;

        /// <summary>Pixels that must never move: boot soles / lower boots and the umbrella tip.</summary>
        public static bool IsGroundPixel(int id, float yUp) =>
            (id == 1 && yUp <= GroundLegsMaxY) || (id == 2 && yUp <= GroundUmbrellaMaxY);

        /// <summary>
        /// Boundary priority: where two parts meet, the softer one (lower value) takes the firmer one's motion,
        /// never the other way round, so legs/face/torso outlines are not dragged by hair, tails or tassels.
        /// </summary>
        public static int Stiffness(PartKind k)
        {
            switch (k)
            {
                case PartKind.Legs: case PartKind.Umbrella: case PartKind.GripHand: case PartKind.Talisman: case PartKind.Static: return 6;
                case PartKind.Head: case PartKind.Neck: return 5;
                case PartKind.Chest: case PartKind.Belt: case PartKind.Pelvis: case PartKind.ArmL: case PartKind.ArmR: return 4;
                case PartKind.SleeveL: case PartKind.SleeveR: return 3;
                // v2 (Codex art review v1, hotspot A): small hanging ornaments keep their own shape; the fur
                // or hair around them bends instead (tassel 37 tip was being widened by tail 27).
                case PartKind.Tassel: case PartKind.HairOrnament: case PartKind.UmbrellaCharm: return 2;
                default: return 1; // twintails, tails
            }
        }

        public static PartMode ModeOf(PartKind k)
        {
            switch (k)
            {
                case PartKind.None:
                case PartKind.Static: return PartMode.Static;
                case PartKind.Umbrella:
                case PartKind.GripHand:
                case PartKind.Neck:
                case PartKind.Head:
                case PartKind.ArmL:
                case PartKind.Talisman: return PartMode.Rigid;
                default: return PartMode.Flex;
            }
        }

        public static PartGroup GroupOf(PartKind k)
        {
            switch (k)
            {
                case PartKind.Chest: return PartGroup.Chest;
                case PartKind.ArmL: case PartKind.ArmR: case PartKind.Neck: return PartGroup.Shoulders;
                case PartKind.Head: return PartGroup.Head;
                case PartKind.Belt: return PartGroup.Belt;
                case PartKind.Legs: return PartGroup.Legs;
                case PartKind.Pelvis: return PartGroup.Skirt;
                case PartKind.SleeveL: case PartKind.SleeveR: return PartGroup.Sleeves;
                case PartKind.Twintail: case PartKind.HairOrnament: return PartGroup.Hair;
                case PartKind.Tail: return PartGroup.Tails;
                case PartKind.Tassel: case PartKind.UmbrellaCharm: return PartGroup.Tassels;
                case PartKind.Talisman: return PartGroup.Talismans;
                default: return PartGroup.None;
            }
        }

        /// <summary>Parses template/rig JSON (top-left origin) into runtime parts (bottom-left origin).</summary>
        public static List<RigPart> Parse(string json, int textureHeight, out RigJson raw)
        {
            raw = JsonUtility.FromJson<RigJson>(json);
            var list = new List<RigPart>();
            if (raw?.parts == null) return list;
            foreach (var p in raw.parts)
            {
                if (p.id <= 0 || p.id >= MaxParts) throw new ArgumentException($"Part id {p.id} out of range 1..{MaxParts - 1}");
                list.Add(new RigPart
                {
                    id = p.id,
                    name = p.name,
                    root = ToBottomLeft(p.root, textureHeight),
                    tip = ToBottomLeft(p.tip ?? p.root, textureHeight),
                });
            }
            return list;
        }

        public static Vector2 ToBottomLeft(float[] tl, int height) =>
            tl == null || tl.Length < 2 ? Vector2.zero : new Vector2(tl[0], height - tl[1]);
    }
}
