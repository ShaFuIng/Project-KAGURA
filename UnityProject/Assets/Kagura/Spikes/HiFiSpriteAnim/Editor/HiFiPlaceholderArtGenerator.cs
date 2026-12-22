using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Kagura.Spikes.HiFiSpriteAnim.EditorTools
{
    /// <summary>
    /// Generates the spike's PLACEHOLDER character (not the Master Reference): a pixel-art fox
    /// shrine maiden with long hair, four fox tails, long sleeves, a closed umbrella and a tassel.
    /// Outputs per-layer sprites, a composite sprite, motion masks and a test probe mask.
    /// Deterministic and re-runnable; only writes inside Spikes/HiFiSpriteAnim/Generated.
    /// </summary>
    public static class HiFiPlaceholderArtGenerator
    {
        const int N = HiFiPlaceholderLayout.CanvasSize;

        public sealed class Part
        {
            public string Name;
            public bool Moving;
            public Vector2 RootPx;       // pivot of the layer (moving parts rotate / bend from here)
            public Vector2 TipPx;        // representative tip (for the layered tween)
            public float WeightStartPx;  // distance from root where weight starts rising
            public float WeightEndPx;    // distance where weight reaches 1
            public float Phase;          // cycles
            public int ProtectedId;      // HiFiPlaceholderLayout.ProtectedPartNames index for static parts
            public Action<Color32[]> Draw;
        }

        // ---------- palette ----------
        static readonly Color32 Outline = new Color32(38, 30, 52, 255);
        static readonly Color32 Skin = new Color32(250, 220, 200, 255);
        static readonly Color32 SkinShade = new Color32(232, 188, 172, 255);
        static readonly Color32 Hair = new Color32(214, 220, 238, 255);
        static readonly Color32 HairShade = new Color32(160, 168, 200, 255);
        static readonly Color32 TailBase = new Color32(246, 214, 160, 255);
        static readonly Color32 TailMid = new Color32(252, 236, 206, 255);
        static readonly Color32 TailTip = new Color32(255, 255, 255, 255);
        static readonly Color32 RobeWhite = new Color32(244, 244, 250, 255);
        static readonly Color32 RobeShade = new Color32(208, 210, 228, 255);
        static readonly Color32 Hakama = new Color32(196, 40, 58, 255);
        static readonly Color32 HakamaShade = new Color32(150, 26, 48, 255);
        static readonly Color32 Boots = new Color32(48, 40, 60, 255);
        static readonly Color32 Gold = new Color32(236, 186, 70, 255);
        static readonly Color32 Canopy = new Color32(92, 52, 128, 255);
        static readonly Color32 CanopyShade = new Color32(66, 36, 98, 255);
        static readonly Color32 Wood = new Color32(110, 70, 48, 255);
        static readonly Color32 Tassel = new Color32(214, 44, 60, 255);
        static readonly Color32 Eye = new Color32(70, 30, 60, 255);
        static readonly Color32 Blush = new Color32(232, 96, 110, 255);
        static readonly Color32 EarInner = new Color32(244, 170, 180, 255);

        static readonly Vector2 TailRoot = new Vector2(256, 150);
        static readonly Vector2 HeadCenter = new Vector2(256, 334);
        const float TailLength = 160f;

        public static List<Part> BuildParts()
        {
            var parts = new List<Part>();
            float[] tailAngles = { -78f, -54f, 54f, 78f };
            for (int i = 0; i < tailAngles.Length; i++)
            {
                float ang = tailAngles[i];
                Vector2 tip = TailRoot + Dir(ang) * TailLength;
                parts.Add(new Part
                {
                    Name = "tail_" + i, Moving = true, RootPx = TailRoot, TipPx = tip,
                    WeightStartPx = 30f, WeightEndPx = TailLength, Phase = 0.07f + 0.23f * i,
                    Draw = px => DrawTail(px, ang),
                });
            }
            parts.Add(new Part { Name = "body", ProtectedId = 1, RootPx = HiFiPlaceholderLayout.FootPivotPx, Draw = DrawBody });
            parts.Add(new Part
            {
                Name = "sleeve_L", Moving = true, RootPx = new Vector2(224, 286), TipPx = new Vector2(176, 168),
                WeightStartPx = 30f, WeightEndPx = 125f, Phase = 0.15f, Draw = px => DrawSleeve(px, false),
            });
            parts.Add(new Part
            {
                Name = "sleeve_R", Moving = true, RootPx = new Vector2(288, 286), TipPx = new Vector2(336, 168),
                WeightStartPx = 30f, WeightEndPx = 125f, Phase = 0.4f, Draw = px => DrawSleeve(px, true),
            });
            parts.Add(new Part
            {
                Name = "hair_locks", Moving = true, RootPx = HeadCenter, TipPx = new Vector2(306, 206),
                WeightStartPx = 48f, WeightEndPx = 140f, Phase = 0.0f, Draw = DrawHairLocks,
            });
            parts.Add(new Part { Name = "head", ProtectedId = 2, RootPx = HiFiPlaceholderLayout.FootPivotPx, Draw = DrawHead });
            parts.Add(new Part { Name = "umbrella", ProtectedId = 3, RootPx = HiFiPlaceholderLayout.FootPivotPx, Draw = DrawUmbrella });
            parts.Add(new Part
            {
                Name = "tassel", Moving = true, RootPx = new Vector2(372, 132), TipPx = new Vector2(370, 58),
                WeightStartPx = 4f, WeightEndPx = 70f, Phase = 0.62f, Draw = DrawTassel,
            });
            return parts;
        }

        [MenuItem("Tools/Project KAGURA/Spikes/HiFi Sprite Anim/1 Generate Placeholder Art")]
        public static void GenerateMenu() => Generate();

        public static void Generate()
        {
            Directory.CreateDirectory(HiFiPlaceholderLayout.GeneratedDir);
            var parts = BuildParts();
            var layers = new List<Color32[]>();
            foreach (var p in parts)
            {
                var px = new Color32[N * N];
                p.Draw(px);
                AddOutline(px, Outline);
                layers.Add(px);
            }

            // Composite (alpha-over in draw order) + which layer is on top of each pixel.
            var composite = new Color32[N * N];
            var top = new int[N * N];
            for (int i = 0; i < top.Length; i++) top[i] = -1;
            for (int l = 0; l < layers.Count; l++)
            for (int i = 0; i < composite.Length; i++)
                if (layers[l][i].a > 0) { composite[i] = layers[l][i]; top[i] = l; }

            // Motion masks: per moving layer (no occlusion) and composite (top-most layer wins).
            var compMask = new Color32[N * N];
            for (int i = 0; i < compMask.Length; i++)
            {
                if (top[i] < 0) { compMask[i] = new Color32(0, 0, 0, 255); continue; }
                var p = parts[top[i]];
                compMask[i] = p.Moving ? MaskValue(p, i % N, i / N) : new Color32(0, 0, 0, 255);
            }
            DilateMaskIntoTransparent(compMask, composite, 3);

            WritePng(HiFiPlaceholderLayout.CompositePath, composite);
            WritePng(HiFiPlaceholderLayout.CompositeMaskPath, compMask);
            for (int l = 0; l < parts.Count; l++)
            {
                WritePng(HiFiPlaceholderLayout.LayerPath(parts[l].Name), layers[l]);
                if (!parts[l].Moving) continue;
                var m = new Color32[N * N];
                for (int i = 0; i < m.Length; i++)
                    m[i] = layers[l][i].a > 0 ? MaskValue(parts[l], i % N, i / N) : new Color32(0, 0, 0, 255);
                DilateMaskIntoTransparent(m, layers[l], 3);
                WritePng(HiFiPlaceholderLayout.LayerMaskPath(parts[l].Name), m);
            }
            WritePng(HiFiPlaceholderLayout.ProbeMaskPath, BuildProbeMask(parts, layers, top));

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ConfigureMask(HiFiPlaceholderLayout.CompositeMaskPath);
            ConfigureMask(HiFiPlaceholderLayout.ProbeMaskPath);
            ConfigureSprite(HiFiPlaceholderLayout.CompositePath, HiFiPlaceholderLayout.FootPivotPx, HiFiPlaceholderLayout.CompositeMaskPath);
            foreach (var p in parts)
            {
                string mask = p.Moving ? HiFiPlaceholderLayout.LayerMaskPath(p.Name) : null;
                if (mask != null) ConfigureMask(mask);
                ConfigureSprite(HiFiPlaceholderLayout.LayerPath(p.Name), p.Moving ? p.RootPx : HiFiPlaceholderLayout.FootPivotPx, mask);
            }
            Debug.Log($"[KAGURA][HiFi] Placeholder art generated: {parts.Count} layers + composite + masks in {HiFiPlaceholderLayout.GeneratedDir}");
        }

        // ---------- masks ----------
        static Color32 MaskValue(Part p, int x, int y)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), p.RootPx);
            float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.WeightStartPx, p.WeightEndPx, d));
            float uvW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, w)); // fine flutter only near tips
            return new Color32((byte)Mathf.RoundToInt(w * 255f), (byte)Mathf.RoundToInt(uvW * 255f),
                (byte)Mathf.RoundToInt(Mathf.Repeat(p.Phase, 1f) * 255f), 255);
        }

        /// <summary>Copy weights a few pixels into transparent space so bilinear / vertex sampling at silhouette edges stays continuous.</summary>
        static void DilateMaskIntoTransparent(Color32[] mask, Color32[] color, int iterations)
        {
            var filled = new bool[N * N];
            for (int i = 0; i < filled.Length; i++) filled[i] = color[i].a > 0;
            for (int it = 0; it < iterations; it++)
            {
                var next = (bool[])filled.Clone();
                for (int y = 1; y < N - 1; y++)
                for (int x = 1; x < N - 1; x++)
                {
                    int i = y * N + x;
                    if (filled[i]) continue;
                    int[] nb = { i - 1, i + 1, i - N, i + N };
                    foreach (int j in nb)
                        if (filled[j] && mask[j].r > 0) { mask[i] = mask[j]; next[i] = true; break; }
                }
                filled = next;
            }
        }

        /// <summary>
        /// R=255: strictly protected pixel (static part on top, >= 20 px from any visible pixel with motion weight
        /// and >= 8 px from any visible moving-layer pixel),
        /// G=255: moving tip (weight > 0.6), B = protected part id * 32.
        /// </summary>
        static Color32[] BuildProbeMask(List<Part> parts, List<Color32[]> layers, int[] top)
        {
            const int margin = 20;
            // Only visible moving pixels matter: hidden moving layers behind a static part can never cover it.
            // Weight-0 roots (e.g. hair next to the face) do not move in the shader variants.
            var movingVisible = new bool[N * N];
            for (int i = 0; i < movingVisible.Length; i++)
                movingVisible[i] = top[i] >= 0 && parts[top[i]].Moving && MaskValue(parts[top[i]], i % N, i / N).r > 0;
            var anyMovingVisible = new bool[N * N];
            for (int i = 0; i < anyMovingVisible.Length; i++) anyMovingVisible[i] = top[i] >= 0 && parts[top[i]].Moving;
            var near = Dilate(movingVisible, margin);
            var nearRoot = Dilate(anyMovingVisible, 8); // rigid layer rotation still moves roots a few px
            for (int i = 0; i < near.Length; i++) near[i] |= nearRoot[i];
            var probe = new Color32[N * N];
            for (int i = 0; i < probe.Length; i++)
            {
                probe[i] = new Color32(0, 0, 0, 255);
                if (top[i] < 0) continue;
                var p = parts[top[i]];
                if (!p.Moving && !near[i]) probe[i] = new Color32(255, 0, (byte)(p.ProtectedId * 32), 255);
                else if (p.Moving && MaskValue(p, i % N, i / N).r > 153) probe[i].g = 255;
            }
            return probe;
        }

        static bool[] Dilate(bool[] src, int r)
        {
            // separable square dilation
            var tmp = new bool[N * N];
            var dst = new bool[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                if (!src[y * N + x]) continue;
                for (int dx = Mathf.Max(0, x - r); dx <= Mathf.Min(N - 1, x + r); dx++) tmp[y * N + dx] = true;
            }
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                if (!tmp[y * N + x]) continue;
                for (int dy = Mathf.Max(0, y - r); dy <= Mathf.Min(N - 1, y + r); dy++) dst[dy * N + x] = true;
            }
            return dst;
        }

        // ---------- drawing ----------
        static Vector2 Dir(float degFromUp) => new Vector2(Mathf.Sin(degFromUp * Mathf.Deg2Rad), Mathf.Cos(degFromUp * Mathf.Deg2Rad));

        static void DrawTail(Color32[] px, float ang)
        {
            float side = Mathf.Sign(ang);
            Vector2 tip = TailRoot + Dir(ang) * TailLength;
            Vector2 ctrl = TailRoot + Dir(ang - side * 18f) * 85f;
            var pts = new List<Vector2>();
            var radii = new List<float>();
            for (int i = 0; i <= 24; i++)
            {
                float t = i / 24f;
                pts.Add(Bezier(TailRoot, ctrl, tip, t));
                radii.Add(Mathf.Lerp(12f, 3f, t) + Mathf.Sin(t * Mathf.PI) * 16f);
            }
            FillStroke(px, pts, radii, t => t > 0.82f ? TailTip : (t > 0.45f ? TailMid : TailBase));
        }

        static void DrawHairLocks(Color32[] px)
        {
            // Two long side locks that fall in front of the shoulders / sleeves down to the waist.
            foreach (float s in new[] { -1f, 1f })
            {
                var pts = new List<Vector2>();
                var radii = new List<float>();
                Vector2 a = HeadCenter + new Vector2(s * 33, 4), c = HeadCenter + new Vector2(s * 52, -62), b = new Vector2(256 + s * 50, 206);
                for (int i = 0; i <= 20; i++)
                {
                    float t = i / 20f;
                    pts.Add(Bezier(a, c, b, t));
                    radii.Add(Mathf.Lerp(13f, 5f, t));
                }
                FillStroke(px, pts, radii, t => ((int)(t * 9f) % 3 == 1) ? HairShade : Hair);
            }
        }

        static void DrawBody(Color32[] px)
        {
            // feet
            FillRect(px, 228, 48, 252, 78, Boots);
            FillRect(px, 260, 48, 284, 78, Boots);
            // hakama (trapezoid)
            FillPolygon(px, new[] { new Vector2(200, 74), new Vector2(312, 74), new Vector2(298, 204), new Vector2(214, 204) }, Hakama);
            FillRect(px, 254, 74, 258, 190, HakamaShade);
            // kimono top
            FillPolygon(px, new[] { new Vector2(216, 200), new Vector2(296, 200), new Vector2(290, 290), new Vector2(222, 290) }, RobeWhite);
            FillPolygon(px, new[] { new Vector2(244, 290), new Vector2(268, 290), new Vector2(256, 256) }, Hakama); // collar
            FillRect(px, 216, 200, 296, 212, HakamaShade); // obi
            FillRect(px, 222, 212, 230, 288, RobeShade);
            // neck
            FillRect(px, 248, 284, 264, 300, SkinShade);
        }

        static void DrawSleeve(Color32[] px, bool right)
        {
            Vector2[] poly =
            {
                new Vector2(232, 292), new Vector2(206, 294), new Vector2(166, 184),
                new Vector2(178, 164), new Vector2(222, 172), new Vector2(234, 236),
            };
            if (right) for (int i = 0; i < poly.Length; i++) poly[i].x = 512 - poly[i].x;
            FillPolygon(px, poly, RobeWhite);
            // red trim on the hem and a gold tassel bead
            for (int y = 160; y < 186; y++)
            for (int x = 150; x < 362; x++)
            {
                int i = y * N + x;
                if (px[i].a > 0 && y < 180) px[i] = Hakama;
            }
            Vector2 bead = right ? new Vector2(512 - 172, 166) : new Vector2(172, 166);
            FillEllipse(px, bead, 4, 4, Gold);
        }

        static void DrawHead(Color32[] px)
        {
            Vector2 c = HeadCenter;
            // hair mass behind the head (static: the crown keeps its original silhouette)
            FillEllipse(px, c + new Vector2(0, 4), 46, 46, Hair);
            // ears
            foreach (float s in new[] { -1f, 1f })
            {
                FillPolygon(px, new[] { c + new Vector2(s * 18, 30), c + new Vector2(s * 44, 76), c + new Vector2(s * 40, 22) }, Hair);
                FillPolygon(px, new[] { c + new Vector2(s * 24, 32), c + new Vector2(s * 40, 62), c + new Vector2(s * 37, 28) }, EarInner);
            }
            FillEllipse(px, c, 34, 34, Skin);
            // fringe / hair cap (top of head) - part of the protected head
            for (int y = (int)c.y + 6; y < (int)c.y + 40; y++)
            for (int x = (int)c.x - 40; x <= (int)c.x + 40; x++)
            {
                float dx = (x - c.x) / 38f, dy = (y - c.y) / 38f;
                if (dx * dx + dy * dy > 1f) continue;
                bool fringeGap = y < c.y + 16 && ((x - (int)c.x + 64) % 16) < 5;
                if (!fringeGap) px[y * N + x] = ((x / 6) % 3 == 0) ? HairShade : Hair;
            }
            // eyes, blush, mouth
            FillRect(px, 240, 322, 246, 332, Eye);
            FillRect(px, 266, 322, 272, 332, Eye);
            FillRect(px, 241, 329, 243, 331, RobeWhite);
            FillRect(px, 267, 329, 269, 331, RobeWhite);
            FillRect(px, 234, 314, 242, 317, Blush);
            FillRect(px, 270, 314, 278, 317, Blush);
            FillRect(px, 253, 309, 259, 311, Blush);
        }

        static void DrawUmbrella(Color32[] px)
        {
            // closed umbrella held upright on the right: handle, canopy bundle with gold bands, ferrule
            var shaft = new List<Vector2> { new Vector2(372, 132), new Vector2(374, 170) };
            FillStroke(px, shaft, new List<float> { 4f, 4f }, _ => Wood);
            var canopy = new List<Vector2>();
            var r = new List<float>();
            for (int i = 0; i <= 16; i++)
            {
                float t = i / 16f;
                canopy.Add(Vector2.Lerp(new Vector2(374, 168), new Vector2(384, 408), t));
                r.Add(Mathf.Lerp(7f, 15f, Mathf.Sin(Mathf.Clamp01(t * 1.15f) * Mathf.PI * 0.5f)) * (t > 0.85f ? Mathf.Lerp(1f, 0.25f, (t - 0.85f) / 0.15f) : 1f));
            }
            FillStroke(px, canopy, r, t => (t > 0.3f && t < 0.34f) || (t > 0.7f && t < 0.74f) ? Gold : ((int)(t * 40) % 4 == 0 ? CanopyShade : Canopy));
            FillStroke(px, new List<Vector2> { new Vector2(384, 406), new Vector2(385, 424) }, new List<float> { 2.5f, 1.5f }, _ => Gold);
            // hand gripping the handle
            FillEllipse(px, new Vector2(372, 176), 8, 7, Skin);
        }

        static void DrawTassel(Color32[] px)
        {
            var cord = new List<Vector2> { new Vector2(372, 130), new Vector2(371, 92) };
            FillStroke(px, cord, new List<float> { 1.6f, 1.6f }, _ => Gold);
            FillEllipse(px, new Vector2(371, 90), 5, 5, Gold);
            FillPolygon(px, new[] { new Vector2(364, 86), new Vector2(378, 86), new Vector2(382, 58), new Vector2(360, 58) }, Tassel);
            for (int x = 362; x <= 380; x += 4) FillRect(px, x, 58, x + 1, 80, HakamaShade);
        }

        // ---------- raster helpers ----------
        static Vector2 Bezier(Vector2 a, Vector2 c, Vector2 b, float t) => (1 - t) * (1 - t) * a + 2 * (1 - t) * t * c + t * t * b;

        static void Set(Color32[] px, int x, int y, Color32 c)
        {
            if (x < 0 || y < 0 || x >= N || y >= N) return;
            px[y * N + x] = c;
        }

        static void FillRect(Color32[] px, int x0, int y0, int x1, int y1, Color32 c)
        {
            for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) Set(px, x, y, c);
        }

        static void FillEllipse(Color32[] px, Vector2 c, float rx, float ry, Color32 col)
        {
            for (int y = (int)(c.y - ry - 1); y <= (int)(c.y + ry + 1); y++)
            for (int x = (int)(c.x - rx - 1); x <= (int)(c.x + rx + 1); x++)
            {
                float dx = (x + 0.5f - c.x) / rx, dy = (y + 0.5f - c.y) / ry;
                if (dx * dx + dy * dy <= 1f) Set(px, x, y, col);
            }
        }

        static void FillPolygon(Color32[] px, Vector2[] poly, Color32 col)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (var p in poly) { minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
            for (int y = (int)minY; y <= (int)maxY; y++)
            for (int x = (int)minX; x <= (int)maxX; x++)
                if (Inside(poly, new Vector2(x + 0.5f, y + 0.5f))) Set(px, x, y, col);
        }

        static bool Inside(Vector2[] poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                    p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            return inside;
        }

        /// <summary>Union of tapered capsules along a polyline; colour picked by normalised length t.</summary>
        static void FillStroke(Color32[] px, List<Vector2> pts, List<float> radii, Func<float, Color32> colorAt)
        {
            float maxR = 0f;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < pts.Count; i++)
            {
                maxR = Mathf.Max(maxR, radii[i]);
                minX = Mathf.Min(minX, pts[i].x); maxX = Mathf.Max(maxX, pts[i].x);
                minY = Mathf.Min(minY, pts[i].y); maxY = Mathf.Max(maxY, pts[i].y);
            }
            for (int y = (int)(minY - maxR - 1); y <= (int)(maxY + maxR + 1); y++)
            for (int x = (int)(minX - maxR - 1); x <= (int)(maxX + maxR + 1); x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float best = float.MaxValue, bestT = 0f;
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    Vector2 a = pts[i], b = pts[i + 1], ab = b - a;
                    float h = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-5f));
                    float r = Mathf.Lerp(radii[i], radii[i + 1], h);
                    float d = Vector2.Distance(p, a + ab * h) - r;
                    if (d < best) { best = d; bestT = (i + h) / (pts.Count - 1); }
                }
                if (best <= 0f) Set(px, x, y, colorAt(bestT));
            }
        }

        static void AddOutline(Color32[] px, Color32 col)
        {
            var src = (Color32[])px.Clone();
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                if (src[y * N + x].a > 0) continue;
                bool edge = (x > 0 && src[y * N + x - 1].a > 0) || (x < N - 1 && src[y * N + x + 1].a > 0) ||
                            (y > 0 && src[(y - 1) * N + x].a > 0) || (y < N - 1 && src[(y + 1) * N + x].a > 0);
                if (edge) px[y * N + x] = col;
            }
        }

        // ---------- IO / import ----------
        static void WritePng(string path, Color32[] px)
        {
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        static void ConfigureMask(string path)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = false; // weights are linear data
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.isReadable = true;
            imp.SaveAndReimport();
        }

        static void ConfigureSprite(string path, Vector2 pivotPx, string maskPath)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = HiFiPlaceholderLayout.PixelsPerUnit;
            imp.filterMode = FilterMode.Point;
            imp.mipmapEnabled = false;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.alphaIsTransparency = true;
            imp.isReadable = true; // HiFiSubdividedSpriteMesh culls empty cells
            var s = new TextureImporterSettings();
            imp.ReadTextureSettings(s);
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = pivotPx / N;
            s.spriteMeshType = SpriteMeshType.Tight;
            imp.SetTextureSettings(s);
            if (maskPath != null)
            {
                // Production path: the mask travels with the sprite (also through Sprite Atlas packing).
                var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);
                imp.secondarySpriteTextures = new[] { new SecondarySpriteTexture { name = "_MotionMask", texture = mask } };
            }
            imp.SaveAndReimport();
        }
    }
}
