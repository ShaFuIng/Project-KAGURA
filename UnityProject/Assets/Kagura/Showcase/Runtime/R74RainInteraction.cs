using Kagura.Experiments.ParticleArtLab;
using Kagura.Experiments.R74Player;
using UnityEngine;

namespace Kagura.Showcase
{
    /// <summary>
    /// R74 x zone D rain (RainFieldR04, approved R04 / R05 / R07). The collision shape is the rain-facing contour of the
    /// frame actually on screen (first opaque texel row per column of the decoded R74 frame), placed with the real sprite
    /// pivot, scale and art position. The widest run of columns taller than <see cref="canopyMinHeightTex"/> texels is the
    /// open umbrella canopy (measured: open idle / walk 208 columns, closed or free hands 82 = head only); everything else on
    /// the contour is body (hair, ears, shoulders, tails, closed umbrella).
    /// Only walk-depth drops that are actually drawn take part (RainFieldR04 filters by depth band, R07 drawn subset and layer
    /// visibility); far, shrine-depth and near (foreground) rain are untouched. The drop head's path of the step is marched at
    /// 1 art px so fast drops cannot pass through. A stopped drop never lands (RainFieldR04 counts violations).
    /// Umbrella hits splash on the canopy and add water to the lower side; the rims drip, the drips keep the wind slant and the
    /// character's sideways speed and splash on the walkway; closing lets the remaining water fall as a few drops.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class R74RainInteraction : MonoBehaviour, RainFieldR04.ICharacterRainCollider
    {
        public R74Player player;
        public RainFieldR04 rain;
        public bool characterRain = true, umbrellaImpact = true, umbrellaDrip = true, debugOutline = false;
        [Tooltip("Texels above the feet; open canopy columns reach 280-363, the head of the closed poses 300-332 over about 80 columns.")]
        public float canopyMinHeightTex = 270f;
        public int canopyMinWidth = 150;
        [Range(0f, 1f)] public float bodySplashChance = 0.6f;
        public float umbrellaSplashScale = 0.8f, bodySplashScale = 0.45f;

        public bool Bound => rain != null && player != null && ReferenceEquals(rain.characterCollider, this);
        public bool CanopyOpen => _canopy;
        public int UmbrellaSplashes { get; private set; }
        public int BodySplashes { get; private set; }
        public int DripsSpawned { get; private set; }
        public int ResidualDrips { get; private set; }
        public float WaterLeft => _waterL;
        public float WaterRight => _waterR;

        short[] _top; int _w, _h; float _pivX, _pivY, _tpa, _artX, _groundY;
        bool _canopy, _hadCanopy; int _cL = -1, _cR = -1, _apex = -1;
        float _waterL, _waterR, _needL = 2f, _needR = 2f, _lastX, _vel;
        Vector2 _rimL, _rimR;
        System.Random _rng = new System.Random(74);
        LineRenderer[] _lines;

        public void Bind(R74Player p, RainFieldR04 r)
        {
            player = p; rain = r;
            if (rain != null) { rain.characterCollider = this; rain.ResetCharacterCounters(); }
            UmbrellaSplashes = BodySplashes = DripsSpawned = ResidualDrips = 0;
            _waterL = _waterR = 0f; _hadCanopy = false; _top = null;
            if (player != null) _lastX = player.CurrentArtX;
        }

        public void Unbind()
        {
            if (rain != null && ReferenceEquals(rain.characterCollider, this)) rain.characterCollider = null;
            rain = null; player = null; _top = null; _canopy = _hadCanopy = false; _waterL = _waterR = 0f;
            ShowLines(false);
        }

        public void ResetCounters()
        {
            UmbrellaSplashes = BodySplashes = DripsSpawned = ResidualDrips = 0;
            if (rain != null) rain.ResetCharacterCounters();
        }

        float Height(int c) => _top[c] < 0 ? 0f : _h - _top[c];
        float ColX(int c) => _artX + (c + 0.5f - _pivX) / _tpa;
        int Col(float x) => Mathf.FloorToInt((x - _artX) * _tpa + _pivX);
        /// <summary>Art y (y down) of the top edge of the contour in texel column c.</summary>
        float SurfaceY(int c) => _groundY - (Height(c) - _pivY) / _tpa;

        // after the R74 sprite moved and every Update ran: the shape for the rain's next step (the frame now on screen)
        void LateUpdate()
        {
            if (player == null || rain == null || !player.Active || !player.CurrentContour(out var top)) { _top = null; ShowLines(false); return; }
            var d = player.Data;
            _top = top; _w = top.Length; _h = d.texH; _pivX = d.pivotX; _pivY = d.pivotY; _tpa = player.TexelsPerArt;
            _artX = player.CurrentArtX; _groundY = player.groundArtY;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            _vel = Time.deltaTime > 0f ? (_artX - _lastX) / dt : 0f; _lastX = _artX;

            // canopy = widest run of tall columns
            int best = 0, bestL = -1, run = 0;
            for (int c = 0; c < _w; c++)
            {
                if (Height(c) > canopyMinHeightTex) { run++; if (run > best) { best = run; bestL = c - run + 1; } }
                else run = 0;
            }
            _canopy = best >= canopyMinWidth;
            if (_canopy)
            {
                _cL = bestL; _cR = bestL + best - 1; _apex = _cL;
                for (int c = _cL; c <= _cR; c++) if (Height(c) > Height(_apex)) _apex = c;
                _rimL = new Vector2(ColX(_cL) - 1f, SurfaceY(_cL) + 4f);
                _rimR = new Vector2(ColX(_cR) + 1f, SurfaceY(_cR) + 4f);
            }

            if (umbrellaDrip && Time.deltaTime > 0f)
            {
                if (_canopy)
                {
                    while (_waterL >= _needL) { _waterL -= _needL; _needL = 2f + (float)_rng.NextDouble() * 1.5f; Drip(_rimL, -1); }
                    while (_waterR >= _needR) { _waterR -= _needR; _needR = 2f + (float)_rng.NextDouble() * 1.5f; Drip(_rimR, 1); }
                }
                else if (_hadCanopy)
                {
                    // closing: the remaining water runs off as a few drops along the folding canopy
                    int n = Mathf.Min(3, Mathf.RoundToInt(_waterL + _waterR) + 1);
                    for (int i = 0; i < n; i++) { Drip(i % 2 == 0 ? _rimL : _rimR, i % 2 == 0 ? -1 : 1); ResidualDrips++; }
                    _waterL = _waterR = 0f;
                }
            }
            if (!_canopy) { _waterL = _waterR = 0f; }
            _hadCanopy = _canopy;
            DrawLines();
        }

        void Drip(Vector2 rim, int side)
        {
            if (rain == null) return;
            float land = _groundY + 2f + (float)_rng.NextDouble() * 12f;
            if (rim.y >= land - 2f) return;
            float vx = _vel * 0.6f + side * (6f + (float)_rng.NextDouble() * 10f);
            rain.AddDrip(rim.x, rim.y, vx, 240f + (float)_rng.NextDouble() * 90f, land);
            DripsSpawned++;
        }

        public int Collide(uint id, float x0, float y0, float x1, float y1, out float hx, out float hy)
        {
            hx = hy = 0f;
            if (_top == null) return 0;
            bool umb = umbrellaImpact && _canopy;
            if (!umb && !characterRain) return 0;
            float minX = ColX(0) - 1f, maxX = ColX(_w - 1) + 1f;
            if (Mathf.Max(x0, x1) < minX || Mathf.Min(x0, x1) > maxX) return 0;
            int n = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(y1 - y0), Mathf.Abs(x1 - x0))));
            for (int s = 0; s <= n; s++)
            {
                float t = (float)s / n, x = x0 + (x1 - x0) * t, y = y0 + (y1 - y0) * t;
                int c = Col(x);
                if (c < 0 || c >= _w || _top[c] < 0) continue;
                float sy = SurfaceY(c);
                if (y < sy) continue;
                bool can = _canopy && c >= _cL && c <= _cR;
                if (can ? !umb : !characterRain) continue;
                hx = x; hy = sy;
                if (s == 0) return 3; // already under the character (it moved under the drop): removed without a splash
                if (can)
                {
                    rain.AddCharacterSplash(x, sy, umbrellaSplashScale, 0f); UmbrellaSplashes++;
                    bool left = c < _apex;
                    float hl = Height(_cL), hr = Height(_cR);
                    if (Mathf.Abs(hl - hr) > 15f && _rng.NextDouble() < 0.35) left = hl < hr; // tilt: part of the water runs to the lower rim
                    if (left) _waterL += 1f; else _waterR += 1f;
                    return 1;
                }
                if (_rng.NextDouble() < bodySplashChance) { rain.AddCharacterSplash(x, sy, bodySplashScale, 0.35f); BodySplashes++; }
                return 2;
            }
            return 0;
        }

        // ------------------------------------------------------------------ debug outline (off by default)
        void ShowLines(bool on)
        {
            if (_lines == null) return;
            foreach (var l in _lines) if (l != null) l.enabled = on;
        }

        void DrawLines()
        {
            if (!debugOutline || _top == null) { ShowLines(false); return; }
            if (_lines == null)
            {
                var mat = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")) { name = "R74RainOutline_runtime" };
                _lines = new LineRenderer[3];
                var colors = new[] { new Color(1f, 0.3f, 0.25f, 1f), new Color(0.3f, 0.9f, 1f, 1f), new Color(0.3f, 0.9f, 1f, 1f) };
                for (int i = 0; i < 3; i++)
                {
                    var go = new GameObject("R74RainOutline_" + i); go.transform.SetParent(transform, false);
                    var l = go.AddComponent<LineRenderer>();
                    l.sharedMaterial = mat; l.useWorldSpace = true; l.widthMultiplier = 2f / ParticleArtLabPaths.ArtPerUnit;
                    l.startColor = l.endColor = colors[i]; l.sortingOrder = 450; l.numCapVertices = 0;
                    _lines[i] = l;
                }
            }
            int a = _canopy ? _cL : _w, b = _canopy ? _cR : -1;
            Fill(_lines[0], _canopy ? _cL : 0, _canopy ? _cR : -1);
            Fill(_lines[1], 0, (_canopy ? a : _w) - 1);
            Fill(_lines[2], _canopy ? b + 1 : _w, _w - 1);
        }

        void Fill(LineRenderer l, int c0, int c1)
        {
            int n = 0; var pts = new Vector3[Mathf.Max(0, c1 - c0 + 1)];
            for (int c = c0; c <= c1; c++) if (_top[c] >= 0) pts[n++] = ParticleArtLabPaths.ArtToWorld(ColX(c), SurfaceY(c));
            System.Array.Resize(ref pts, n);
            l.positionCount = n;
            if (n > 0) l.SetPositions(pts);
            l.enabled = n > 1;
        }
    }
}
