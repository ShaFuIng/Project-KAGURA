using System.Collections.Generic;
using UnityEngine;

namespace Kagura.Spikes.HiFiSpriteAnim
{
    /// <summary>
    /// Technique 5: replaces the sprite's mesh with a regular grid (cellSizePx) so the vertex
    /// shader has enough vertices to bend hair / tails / sleeves locally. Fully transparent
    /// cells are culled (plus a padding ring) to keep the vertex count low.
    /// Runtime clone via Sprite.OverrideGeometry: the imported sprite asset is never modified.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    [DefaultExecutionOrder(-100)]
    public sealed class HiFiSubdividedSpriteMesh : MonoBehaviour
    {
        [Min(2)] public int cellSizePx = 8;
        public bool cullTransparentCells = true;
        [Min(0)] public int paddingCells = 1;
        [Tooltip("Original sprite; filled automatically on first build.")]
        public Sprite sourceSprite;

        public int VertexCount { get; private set; }
        public int TriangleCount { get; private set; }
        public int SourceVertexCount { get; private set; }
        public Sprite RuntimeSprite => _runtimeSprite;

        private Sprite _runtimeSprite;

        private void Awake() => Build();

        private void OnDestroy()
        {
            if (_runtimeSprite != null) Destroy(_runtimeSprite);
        }

        public void Build()
        {
            var sr = GetComponent<SpriteRenderer>();
            if (sourceSprite == null) sourceSprite = sr.sprite;
            if (sourceSprite == null) return;

            var src = sourceSprite;
            SourceVertexCount = src.vertices.Length;
            Rect rect = src.rect;
            int cols = Mathf.CeilToInt(rect.width / cellSizePx);
            int rows = Mathf.CeilToInt(rect.height / cellSizePx);

            bool[,] keep = ComputeKeepCells(src.texture, rect, cols, rows);

            var index = new int[(cols + 1) * (rows + 1)];
            for (int i = 0; i < index.Length; i++) index[i] = -1;
            var verts = new List<Vector2>();
            var tris = new List<ushort>();

            int V(int cx, int cy)
            {
                int k = cy * (cols + 1) + cx;
                if (index[k] < 0)
                {
                    index[k] = verts.Count;
                    verts.Add(new Vector2(Mathf.Min(cx * cellSizePx, rect.width), Mathf.Min(cy * cellSizePx, rect.height)));
                }
                return index[k];
            }

            for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                if (!keep[x, y]) continue;
                int a = V(x, y), b = V(x + 1, y), c = V(x + 1, y + 1), d = V(x, y + 1);
                tris.Add((ushort)a); tris.Add((ushort)d); tris.Add((ushort)c);
                tris.Add((ushort)a); tris.Add((ushort)c); tris.Add((ushort)b);
            }

            if (verts.Count > ushort.MaxValue)
            {
                Debug.LogError($"[KAGURA][HiFi] {name}: {verts.Count} vertices exceed 65535; increase cellSizePx.");
                return;
            }

            if (_runtimeSprite != null) Destroy(_runtimeSprite);
            _runtimeSprite = Sprite.Create(src.texture, rect, new Vector2(src.pivot.x / rect.width, src.pivot.y / rect.height),
                src.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            _runtimeSprite.name = src.name + "_Subdiv" + cellSizePx;
            _runtimeSprite.OverrideGeometry(verts.ToArray(), tris.ToArray());
            sr.sprite = _runtimeSprite;
            VertexCount = verts.Count;
            TriangleCount = tris.Count / 3;
        }

        private bool[,] ComputeKeepCells(Texture2D tex, Rect rect, int cols, int rows)
        {
            var keep = new bool[cols, rows];
            if (!cullTransparentCells || tex == null || !tex.isReadable)
            {
                for (int y = 0; y < rows; y++) for (int x = 0; x < cols; x++) keep[x, y] = true;
                return keep;
            }

            var px = tex.GetPixels32();
            int w = tex.width;
            var solid = new bool[cols, rows];
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                int x0 = (int)rect.x + x * cellSizePx, y0 = (int)rect.y + y * cellSizePx;
                int x1 = Mathf.Min(x0 + cellSizePx, (int)rect.xMax), y1 = Mathf.Min(y0 + cellSizePx, (int)rect.yMax);
                for (int py = y0; py < y1 && !solid[x, y]; py++)
                for (int pxi = x0; pxi < x1; pxi++)
                    if (px[py * w + pxi].a > 0) { solid[x, y] = true; break; }
            }

            for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                for (int dy = -paddingCells; dy <= paddingCells && !keep[x, y]; dy++)
                for (int dx = -paddingCells; dx <= paddingCells; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < cols && ny < rows && solid[nx, ny]) { keep[x, y] = true; break; }
                }
            }
            return keep;
        }
    }
}
