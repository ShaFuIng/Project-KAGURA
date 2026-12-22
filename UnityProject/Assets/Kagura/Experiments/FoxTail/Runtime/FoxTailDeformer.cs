using System.Collections.Generic;
using UnityEngine;

namespace Kagura.Experiments.FoxTail
{
    /// <summary>
    /// One fox tail: a grid mesh over the tail's visible pixels (transparent cells culled, one padding ring), skinned to
    /// its guide curve resampled by arc length (49 frames). Deformation = the guide is re-built segment by segment with a
    /// bend angle that varies along the arc (C shape: none at the root, soft in the middle, most at the tip, the tip
    /// lagging). Each vertex blends the frames of the nearest stretch of guide (Gaussian weights on the distance beyond
    /// the closest frame, sigma 30 px, 10 frames): the fur follows the curve instead of the root-tip line, and vertices
    /// between the arms of a curl blend smoothly instead of snapping to one arm (prototype: no folds up to 13 deg). Then the user transform (hang point, offset, angle, scale about the PNG pivot) and
    /// the pelvis follow are applied. All math in source px (top-left, y down); the mesh is in the character's local
    /// space (1 unit = 100 px, origin = bottom centre of the 1254 px canvas, like the F01 sprite pivot).
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class FoxTailDeformer : MonoBehaviour
    {
        public const int GuideSamples = 48;
        public const int Influences = 10;
        public const float SigmaPx = 30f;
        public int cellPx = 8;

        public TailDef Def { get; private set; }
        public Texture2D Texture { get; private set; }
        public int VertexCount => _rest != null ? _rest.Length : 0;
        public int CoveredOpaquePx { get; private set; }
        public Vector2[] Guide => _g;
        public float[] GuideU => _u;
        /// <summary>Arc length of the rest guide (px).</summary>
        public float GuideLength { get; private set; }
        /// <summary>Last deformed vertex positions in source px (top-left, y down).</summary>
        public Vector2[] CurrentPx => _cur;
        /// <summary>Last deformed root / tip (source px).</summary>
        public Vector2 RootPx { get; private set; }
        public Vector2 TipPx { get; private set; }

        Mesh _mesh;
        Vector2[] _rest, _cur;
        int[] _bi;      // Influences frame ids per vertex
        float[] _bw;    // their weights (sum 1)
        float[] _cs, _sn;
        Vector2[] _g;      // resampled guide (rest, PNG space)
        float[] _u;        // arc fraction per sample
        Vector2[] _gd;     // deformed guide
        Vector3[] _verts;
        Color32[] _colors;
        MeshRenderer _mr;
        MaterialPropertyBlock _mpb;
        byte _alpha = 255;

        public MeshRenderer Renderer => _mr != null ? _mr : (_mr = GetComponent<MeshRenderer>());

        public void Init(TailDef def, Texture2D tex, Material mat)
        {
            Def = def; Texture = tex;
            Renderer.sharedMaterial = mat;
            _mpb ??= new MaterialPropertyBlock();
            Renderer.GetPropertyBlock(_mpb);
            _mpb.SetTexture("_MainTex", tex);
            Renderer.SetPropertyBlock(_mpb);
            BuildGuide();
            BuildMesh();
        }

        void BuildGuide()
        {
            int n = Def.guideX.Length;
            var cum = new float[n];
            for (int i = 1; i < n; i++)
                cum[i] = cum[i - 1] + Vector2.Distance(new Vector2(Def.guideX[i], Def.guideY[i]), new Vector2(Def.guideX[i - 1], Def.guideY[i - 1]));
            float L = Mathf.Max(1f, cum[n - 1]);
            GuideLength = L;
            _g = new Vector2[GuideSamples + 1];
            _u = new float[GuideSamples + 1];
            _gd = new Vector2[GuideSamples + 1];
            int k = 0;
            for (int s = 0; s <= GuideSamples; s++)
            {
                float d = L * s / GuideSamples;
                while (k < n - 2 && cum[k + 1] < d) k++;
                float seg = Mathf.Max(1e-4f, cum[k + 1] - cum[k]);
                float t = Mathf.Clamp01((d - cum[k]) / seg);
                _g[s] = Vector2.Lerp(new Vector2(Def.guideX[k], Def.guideY[k]), new Vector2(Def.guideX[k + 1], Def.guideY[k + 1]), t);
                _u[s] = (float)s / GuideSamples;
            }
        }

        void BuildMesh()
        {
            var px = Texture.GetPixels32(); // readable import (builder)
            int W = Texture.width, H = Texture.height;
            int c = cellPx;
            int x0 = Mathf.Max(0, (Def.bbox[0] / c - 2) * c), y0 = Mathf.Max(0, (Def.bbox[1] / c - 2) * c);
            int x1 = Mathf.Min(W, ((Def.bbox[0] + Def.bbox[2]) / c + 3) * c), y1 = Mathf.Min(H, ((Def.bbox[1] + Def.bbox[3]) / c + 3) * c);
            int gw = (x1 - x0) / c, gh = (y1 - y0) / c;
            var occ = new bool[gw * gh];
            for (int gy = 0; gy < gh; gy++)
                for (int gx = 0; gx < gw; gx++)
                {
                    bool any = false;
                    for (int yy = 0; yy < c && !any; yy++)
                    {
                        int yTop = y0 + gy * c + yy;           // top-left row
                        int row = (H - 1 - yTop) * W;          // Unity rows are bottom-up
                        for (int xx = 0; xx < c; xx++) if (px[row + x0 + gx * c + xx].a > 0) { any = true; break; }
                    }
                    occ[gy * gw + gx] = any;
                }
            var used = new bool[gw * gh];
            for (int gy = 0; gy < gh; gy++)
                for (int gx = 0; gx < gw; gx++)
                {
                    if (!occ[gy * gw + gx]) continue;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int ax = gx + dx, ay = gy + dy;
                            if (ax >= 0 && ay >= 0 && ax < gw && ay < gh) used[ay * gw + ax] = true;
                        }
                }
            // coverage check: every opaque texel lies in a used cell
            int covered = 0;
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].a == 0) continue;
                int x = i % W, yTop = H - 1 - i / W;
                int gx = (x - x0) / c, gy = (yTop - y0) / c;
                if (x >= x0 && yTop >= y0 && gx < gw && gy < gh && used[gy * gw + gx]) covered++;
            }
            CoveredOpaquePx = covered;

            var index = new Dictionary<int, int>();
            var rest = new List<Vector2>();
            var tris = new List<int>();
            int V(int vx, int vy)
            {
                int key = vy * (gw + 1) + vx;
                if (index.TryGetValue(key, out var id)) return id;
                id = rest.Count; index[key] = id;
                rest.Add(new Vector2(x0 + vx * c, y0 + vy * c));
                return id;
            }
            for (int gy = 0; gy < gh; gy++)
                for (int gx = 0; gx < gw; gx++)
                {
                    if (!used[gy * gw + gx]) continue;
                    int a = V(gx, gy), b = V(gx + 1, gy), d = V(gx, gy + 1), e = V(gx + 1, gy + 1);
                    tris.Add(a); tris.Add(b); tris.Add(e);
                    tris.Add(a); tris.Add(e); tris.Add(d);
                }
            _rest = rest.ToArray();
            _cur = new Vector2[_rest.Length];
            _bi = new int[_rest.Length * Influences];
            _bw = new float[_rest.Length * Influences];
            _cs = new float[GuideSamples + 1];
            _sn = new float[GuideSamples + 1];
            _verts = new Vector3[_rest.Length];
            _colors = new Color32[_rest.Length];
            var uv = new Vector2[_rest.Length];
            for (int i = 0; i < _rest.Length; i++)
            {
                uv[i] = new Vector2(_rest[i].x / W, 1f - _rest[i].y / H);
                Bind(i);
                _colors[i] = new Color32(255, 255, 255, 255);
            }
            _mesh = new Mesh { name = "FoxTail_" + Def.n.ToString("00") };
            _mesh.MarkDynamic();
            _mesh.vertices = ToLocal(_rest);
            _mesh.uv = uv;
            _mesh.colors32 = _colors;
            _mesh.SetTriangles(tris, 0);
            _mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        /// <summary>Skinning weights: Gaussian on (distance to frame - distance to the closest frame), top Influences.</summary>
        void Bind(int i)
        {
            var p = _rest[i];
            var d = new float[GuideSamples + 1];
            float dmin = float.MaxValue;
            for (int s = 0; s <= GuideSamples; s++) { d[s] = Vector2.Distance(p, _g[s]); dmin = Mathf.Min(dmin, d[s]); }
            var ids = new int[GuideSamples + 1];
            for (int s = 0; s < ids.Length; s++) ids[s] = s;
            System.Array.Sort(d, ids);
            float sum = 0f;
            int o = i * Influences;
            for (int k = 0; k < Influences; k++)
            {
                float x = (d[k] - dmin) / SigmaPx;
                float w = Mathf.Exp(-x * x);
                _bi[o + k] = ids[k]; _bw[o + k] = w; sum += w;
            }
            for (int k = 0; k < Influences; k++) _bw[o + k] /= sum;
        }

        Vector3[] ToLocal(Vector2[] src)
        {
            var o = new Vector3[src.Length];
            for (int i = 0; i < src.Length; i++) o[i] = ToLocal(src[i]);
            return o;
        }

        public static Vector3 ToLocal(Vector2 p) =>
            new Vector3((p.x - FoxTailPaths.Size * 0.5f) / 100f, (FoxTailPaths.Size - p.y) / 100f, 0f);

        static Vector2 Rot(Vector2 v, float a)
        {
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(c * v.x + s * v.y, -s * v.x + c * v.y); // screen CCW in y-down space
        }

        /// <summary>
        /// phi[s] = bend angle (radians) of the tangent at guide sample s (0 at the root). hang/offset/angleDeg/scale =
        /// user transform of the PNG about its pivot; rootFollow = pelvis displacement (source px, y down).
        /// </summary>
        public void Deform(float[] phi, Vector2 hang, Vector2 offset, float angleDeg, float scale, Vector2 rootFollow, float alpha01)
        {
            if (_rest == null) return;
            _gd[0] = _g[0];
            for (int s = 0; s < GuideSamples; s++)
                _gd[s + 1] = _gd[s] + Rot(_g[s + 1] - _g[s], 0.5f * (phi[s] + phi[s + 1]));
            for (int s = 0; s <= GuideSamples; s++) { _cs[s] = Mathf.Cos(phi[s]); _sn[s] = Mathf.Sin(phi[s]); }
            float ua = angleDeg * Mathf.Deg2Rad;
            var pivot = Def.pivot;
            var origin = hang + offset + rootFollow;
            for (int i = 0; i < _rest.Length; i++)
            {
                var p = _rest[i];
                float qx = 0f, qy = 0f;
                int o = i * Influences;
                for (int k = 0; k < Influences; k++)
                {
                    int s = _bi[o + k]; float w = _bw[o + k];
                    float vx = p.x - _g[s].x, vy = p.y - _g[s].y;
                    qx += w * (_gd[s].x + _cs[s] * vx + _sn[s] * vy);
                    qy += w * (_gd[s].y - _sn[s] * vx + _cs[s] * vy);
                }
                var w2 = origin + Rot((new Vector2(qx, qy) - pivot) * scale, ua);
                _cur[i] = w2;
                _verts[i] = ToLocal(w2);
            }
            _lastOrigin = origin; _lastUa = ua; _lastScale = scale;
            RootPx = origin + Rot((_gd[0] - pivot) * scale, ua);
            TipPx = origin + Rot((_gd[GuideSamples] - pivot) * scale, ua);
            _mesh.vertices = _verts;
            byte al = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha01) * 255f);
            if (al != _alpha)
            {
                _alpha = al;
                for (int i = 0; i < _colors.Length; i++) _colors[i].a = al;
                _mesh.colors32 = _colors;
            }
            _mesh.RecalculateBounds();
            Renderer.enabled = al > 0;
        }

        Vector2 _lastOrigin; float _lastUa, _lastScale = 1f;

        /// <summary>Mesh vertex index of the rest vertex at PNG px (x, y), -1 if none (baked motion pairing).</summary>
        public int VertexAt(float x, float y)
        {
            if (_rest == null) return -1;
            for (int i = 0; i < _rest.Length; i++) if (Mathf.Abs(_rest[i].x - x) < 0.01f && Mathf.Abs(_rest[i].y - y) < 0.01f) return i;
            return -1;
        }
        public Vector2[] RestPx => _rest;
        public int[] Triangles => _mesh != null ? _mesh.triangles : null;

        /// <summary>
        /// Baked motion: canvas px of every vertex (in the baked order, map[k] = mesh index) plus the pelvis follow of the
        /// hanging point. Replaces the guide deformation for this frame (the bake already holds the user's layout).
        /// </summary>
        public void PlayBaked(Vector2[] canvasPx, int[] map, Vector2 follow, Vector2 rootPx, Vector2 tipPx, float alpha01)
        {
            if (_rest == null) return;
            for (int k = 0; k < map.Length; k++)
            {
                var w2 = canvasPx[k] + follow;
                _cur[map[k]] = w2; _verts[map[k]] = ToLocal(w2);
            }
            RootPx = rootPx + follow; TipPx = tipPx + follow;
            _mesh.vertices = _verts;
            byte al = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha01) * 255f);
            if (al != _alpha)
            {
                _alpha = al;
                for (int i = 0; i < _colors.Length; i++) _colors[i].a = al;
                _mesh.colors32 = _colors;
            }
            _mesh.RecalculateBounds();
            Renderer.enabled = al > 0;
        }
        /// <summary>Deformed guide sample s (0..GuideSamples) in source px, from the last Deform.</summary>
        public Vector2 GuidePx(int s) => _gd == null ? Vector2.zero : _lastOrigin + Rot((_gd[Mathf.Clamp(s, 0, GuideSamples)] - Def.pivot) * _lastScale, _lastUa);

        /// <summary>Largest edge stretch of the deformed mesh relative to rest (1 = none). Uses the last Deform.</summary>
        public float MaxEdgeStretch(float scale)
        {
            if (_mesh == null) return 1f;
            var tris = _mesh.triangles;
            float m = 0f;
            for (int i = 0; i < tris.Length; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = tris[i + k], b = tris[i + (k + 1) % 3];
                    float r = (_rest[a] - _rest[b]).magnitude * scale;
                    if (r < 1e-3f) continue;
                    m = Mathf.Max(m, (_cur[a] - _cur[b]).magnitude / r);
                }
            return m;
        }

        /// <summary>Triangles whose winding flipped against rest (fold-over = hole / self-overlap). Uses the last Deform.</summary>
        public int CountFlippedTriangles()
        {
            if (_mesh == null) return 0;
            var tris = _mesh.triangles;
            int n = 0;
            for (int i = 0; i < tris.Length; i += 3)
            {
                float r = Cross(_rest[tris[i]], _rest[tris[i + 1]], _rest[tris[i + 2]]);
                float c = Cross(_cur[tris[i]], _cur[tris[i + 1]], _cur[tris[i + 2]]);
                if (Mathf.Abs(r) > 1e-3f && r * c <= 0f) n++;
            }
            return n;
        }

        static float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        void OnDestroy() { if (_mesh != null) Destroy(_mesh); }
    }
}
