using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle.EditorTools
{
    /// <summary>
    /// W01 fox ears: bakes the ear weight mask and rig from the approved F01 alpha (read-only; no art is changed).
    /// The two ears are part of head_rigid (id 8) in the partmap, so they have no layer of their own; instead each
    /// ear gets a region (ear + its transparent margin, never another opaque part), a visible base line (where the
    /// ear disappears into fur / the fox mask: nothing moves there) and a tip. The shader turns the ear about the
    /// middle of its base line. Re-runnable: Tools/Project KAGURA/Experiments/HiFi Idle/Bake Fox Ears, or batch
    /// -executeMethod Kagura.Experiments.HiFiIdle.EditorTools.HiFiEarBaker.RunBatch (bake + install into FoxTailPhase1).
    /// </summary>
    public static class HiFiEarBaker
    {
        public const string Dir = HiFiIdlePaths.Root + "/Generated/Ears";
        public const string MaskPng = Dir + "/hifi_ear_mask.png";
        public const string RigJson = Dir + "/hifi_ear_rig.json";
        public const string FoxScene = "Assets/Kagura/Experiments/FoxTail/Scenes/FoxTailPhase1.unity";
        public const float FalloffPx = 24f;
        /// <summary>Ear weight is 0 within this distance of foreign art (one mesh cell diagonal = 11.3 px) ...</summary>
        public const float ForeignClearPx = 12f;
        /// <summary>... and back to full at this distance.</summary>
        public const int ForeignRampEndPx = 32;

        /// <summary>Ear definitions in F01 top-left px (checked on the 1254 px source with an overlay, 2026-12-17).</summary>
        sealed class EarDef
        {
            public int side; public Vector2[] region; public Vector2 baseA, baseB, tip; public float outward;
        }

        static readonly EarDef[] Ears =
        {
            new EarDef   // screen-left ear: base = where the ear fur meets the hair, between the red ribbon and the mask's left spike
            {
                side = 0, outward = +1f,
                region = new[] { V(567,118), V(566,100), V(563,86), V(556,60), V(560,30), V(575,8), V(595,2), V(615,18), V(640,42), V(652,62), V(655,80), V(655,95), V(656,104) },
                baseA = V(567,118), baseB = V(656,104), tip = V(589,21),
            },
            new EarDef   // screen-right ear: its root is behind the fox mask; base = the mask's top edge
            {
                side = 1, outward = -1f,
                region = new[] { V(699,82), V(703,72), V(715,58), V(740,34), V(760,22), V(775,24), V(778,60), V(773,100), V(765,122), V(752,130), V(742,132) },
                baseA = V(699,82), baseB = V(742,132), tip = V(763,35),
            },
        };

        static Vector2 V(float x, float y) => new Vector2(x, y);

        [MenuItem("Tools/Project KAGURA/Experiments/HiFi Idle/Bake Fox Ears (W01)")]
        public static void BakeMenu() { Bake(); InstallIntoScene(FoxScene); }

        public static void RunBatch()
        {
            int code = 0;
            try { Bake(); InstallIntoScene(FoxScene); }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        static string Full(string assetPath) => Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));

        public static void Bake()
        {
            var src = HiFiIdleMaskBaker.LoadPng(Full(HiFiIdlePaths.SourcePng));
            int W = src.width, H = src.height;
            var px = src.GetPixels32();
            UnityEngine.Object.DestroyImmediate(src);
            var outPx = new Color32[W * H];
            var rig = new EarRigJson { source = "F01 alpha + hand ear regions (HiFiEarBaker)", width = W, height = H, baseRamp = 0.15f, tipRampStart = 0.5f };
            rig.ears = new EarRigJson.Ear[Ears.Length];
            int[] counts = new int[2];
            for (int k = 0; k < Ears.Length; k++)
            {
                var e = Ears[k];
                Vector2 d = e.baseB - e.baseA, n = new Vector2(d.y, -d.x).normalized;
                if (Vector2.Dot(e.tip - e.baseA, n) < 0f) n = -n;
                float h = Vector2.Dot(e.tip - e.baseA, n);
                float x0 = e.region.Min(p => p.x) - FalloffPx - 2, x1 = e.region.Max(p => p.x) + FalloffPx + 2;
                float y0 = e.region.Min(p => p.y) - FalloffPx - 2, y1 = e.region.Max(p => p.y) + FalloffPx + 2;
                // Foreign art = every opaque pixel that is not this ear (hair, fur below the base, ribbon, the fox mask).
                // The body mesh has 8 px cells, so a moving vertex next to such a pixel would drag it: the ear weight
                // fades to 0 within ForeignClearPx of foreign art (the ear's own base corners stiffen like fur).
                int fx0 = Mathf.Max(0, (int)x0 - ForeignRampEndPx), fx1 = Mathf.Min(W, (int)x1 + ForeignRampEndPx);
                int fy0 = Mathf.Max(0, (int)y0 - ForeignRampEndPx), fy1 = Mathf.Min(H, (int)y1 + ForeignRampEndPx);
                var foreign = new List<Vector2Int>();
                for (int yt = fy0; yt < fy1; yt++)
                for (int x = fx0; x < fx1; x++)
                {
                    int i = (H - 1 - yt) * W + x;
                    if (px[i].a < 12) continue;   // faint stray edge pixels do not pin the ear
                    var p = new Vector2(x + 0.5f, yt + 0.5f);
                    if (Vector2.Dot(p - e.baseA, n) > 0f && Inside(e.region, p)) continue;
                    foreign.Add(new Vector2Int(x, yt));
                }
                var grid = new Dictionary<int, List<Vector2Int>>();
                foreach (var f in foreign) { int key = (f.y / ForeignRampEndPx) * 4096 + f.x / ForeignRampEndPx; if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<Vector2Int>(); l.Add(f); }
                float ForeignDist(int x, int yt)
                {
                    float best = ForeignRampEndPx;
                    int gx = x / ForeignRampEndPx, gy = yt / ForeignRampEndPx;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                        if (grid.TryGetValue((gy + dy) * 4096 + gx + dx, out var l))
                            foreach (var f in l) { float dd = Mathf.Sqrt((f.x - x) * (f.x - x) + (f.y - yt) * (f.y - yt)); if (dd < best) best = dd; }
                    return best;
                }
                for (int yt = Mathf.Max(0, (int)y0); yt < Mathf.Min(H, (int)y1); yt++)
                for (int x = Mathf.Max(0, (int)x0); x < Mathf.Min(W, (int)x1); x++)
                {
                    var p = new Vector2(x + 0.5f, yt + 0.5f);
                    float t = Vector2.Dot(p - e.baseA, n) / h;
                    if (t <= 0f) continue;
                    int i = (H - 1 - yt) * W + x;   // texture rows are bottom-up
                    bool inside = Inside(e.region, p);
                    float w;
                    if (inside) w = 1f;
                    else if (px[i].a > 0) w = 0f;                  // another opaque part: never dragged
                    else { float dist = DistToPoly(e.region, p); w = dist >= FalloffPx ? 0f : 1f - Smooth(dist / FalloffPx); }
                    if (w > 0f) w *= Smooth((ForeignDist(x, yt) - ForeignClearPx) / (ForeignRampEndPx - ForeignClearPx));
                    if (w <= 0f && !inside) continue;
                    var c = outPx[i];
                    byte wb = (byte)Mathf.RoundToInt(Mathf.Clamp01(w) * 255f);
                    if (e.side == 0) c.r = (byte)Mathf.Max(c.r, wb); else c.g = (byte)Mathf.Max(c.g, wb);
                    c.b = (byte)Mathf.RoundToInt(Mathf.Clamp01(t) * 255f);
                    c.a = (byte)Mathf.Max(c.a, inside ? 255 : 128);   // A: 255 = inside an ear's region (for tests / debug), 128 = margin
                    outPx[i] = c;
                    if (inside && px[i].a > 0) counts[e.side]++;
                }
                var pivotTl = 0.5f * (e.baseA + e.baseB);
                rig.ears[k] = new EarRigJson.Ear
                {
                    side = e.side, outwardSign = e.outward,
                    pivot = BL(pivotTl, H), baseA = BL(e.baseA, H), baseB = BL(e.baseB, H), tip = BL(e.tip, H),
                };
            }
            Directory.CreateDirectory(Full(Dir));
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(outPx); tex.Apply();
            File.WriteAllBytes(Full(MaskPng), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            File.WriteAllText(Full(RigJson), JsonUtility.ToJson(rig, true));
            AssetDatabase.Refresh();
            HiFiIdleMaskBaker.ConfigureMaskImporter(MaskPng);
            AssetDatabase.ImportAsset(RigJson, ImportAssetOptions.ForceUpdate);
            Debug.Log($"[KAGURA][HiFiEar] baked {MaskPng}: opaque ear px L {counts[0]}, R {counts[1]}");
        }

        static Vector2 BL(Vector2 tl, int h) => new Vector2(tl.x, h - tl.y);
        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        static bool Inside(Vector2[] poly, Vector2 p)
        {
            bool c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) c = !c;
            return c;
        }

        static float DistToPoly(Vector2[] poly, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                Vector2 a = poly[j], b = poly[i], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                best = Mathf.Min(best, (a + ab * t - p).magnitude);
            }
            return best;
        }

        /// <summary>Adds (or refreshes) the ear controller next to the HiFi controller. Settings already in the scene are kept.</summary>
        public static HiFiEarController AddTo(GameObject host, HiFiIdleController ctrl)
        {
            var ear = host.GetComponent<HiFiEarController>();
            if (ear == null)
            {
                ear = host.AddComponent<HiFiEarController>();
                // Until the user picks a version at the W01 review, plain Play stays the approved Idle (ears follow the
                // head only). Panel (key E): Preset B / Preset C switch the autonomous motion on.
                ear.settings.autonomous = false;
            }
            ear.controller = ctrl;
            ear.earMask = AssetDatabase.LoadAssetAtPath<Texture2D>(MaskPng);
            ear.earRig = AssetDatabase.LoadAssetAtPath<TextAsset>(RigJson);
            if (ear.earMask == null || ear.earRig == null) throw new InvalidOperationException("[KAGURA][HiFiEar] bake the ears first: " + MaskPng);
            EditorUtility.SetDirty(ear);
            return ear;
        }

        /// <summary>Installs the ear controller into an existing scene without rebuilding it (keeps every other object as saved).</summary>
        public static void InstallIntoScene(string scenePath)
        {
            if (!File.Exists(Full(scenePath))) { Debug.LogWarning("[KAGURA][HiFiEar] scene not found: " + scenePath); return; }
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var ctrl = UnityEngine.Object.FindFirstObjectByType<HiFiIdleController>();
            if (ctrl == null) throw new InvalidOperationException("[KAGURA][HiFiEar] no HiFiIdleController in " + scenePath);
            AddTo(ctrl.gameObject, ctrl);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[KAGURA][HiFiEar] installed into " + scenePath);
        }
    }
}
