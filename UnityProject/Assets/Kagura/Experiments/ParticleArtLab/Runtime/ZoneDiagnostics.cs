using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// Zone data reader + diagnostic view for the approved hand-off masks and anchors (zone C onwards).
    /// Data: each mask is the approved PNG imported readable (alpha 255 = active, Point, uncompressed); IsActive / CountActive
    /// answer pixel questions in art px (top-left origin). Anchors (emit, drip, impact, lights, shelter rectangles) are baked
    /// from anchors_X.json by the builder.
    /// Diagnostic view: tinted mask overlays and anchor markers drawn above everything. They are debug drawings made at
    /// runtime from the data (flat colour squares), not art, and are off by default. No water / rain effect is produced here.
    /// Keys: F1..F6 masks (hand-off order), F9 a 7th mask (zone D basin), F7 anchors, F8 all on / off, Tab hides the panel.
    /// </summary>
    [DefaultExecutionOrder(55)]
    public sealed class ZoneDiagnostics : MonoBehaviour
    {
        public const int OverlaySort = 300, MarkerSort = 310;
        public static readonly Color[] MaskColors =
        {
            new Color(0.25f, 1f, 0.65f, 0.55f),  // canopy  green
            new Color(1f, 0.55f, 0.1f, 1f),      // drip    orange
            new Color(1f, 0.9f, 0.1f, 1f),       // eave    yellow
            new Color(1f, 1f, 1f, 1f),           // ground  white
            new Color(0.2f, 0.6f, 1f, 0.45f),    // shelter blue
            new Color(0.2f, 1f, 1f, 0.45f),      // wet     cyan
            new Color(1f, 0.3f, 0.8f, 0.55f),    // (spare, zones with a 7th mask)
            new Color(0.7f, 0.5f, 1f, 0.55f),    // (spare, zones with an 8th mask: zone F)
        };

        public string zoneId = "C";
        public LabStage stage;
        public string[] maskNames = new string[0];
        public Texture2D[] maskTextures = new Texture2D[0];
        public SpriteRenderer[] overlays = new SpriteRenderer[0];
        public bool[] show = new bool[0];
        public bool showAnchors, showPanel = true;
        public Vector2[] emit = new Vector2[0], drip = new Vector2[0], impact = new Vector2[0], lights = new Vector2[0];
        [Tooltip("Basin ripple centres from anchors (zone D); diagnostic markers only, no ripple is drawn.")]
        public Vector2[] basinCenters = new Vector2[0];
        [Tooltip("Approximate shelter rectangles from anchors (x1,y1,x2,y2); mask_shelter is the pixel truth.")]
        public Vector4[] shelterRects = new Vector4[0];
        public int canopyPointCount;
        [Tooltip("Shown at the bottom of the panel.")] public string note = "water effects not built: masks + positions only";

        readonly List<GameObject> _markers = new List<GameObject>();
        Transform _markerRoot;
        Sprite _dot;
        readonly Dictionary<int, Color32[]> _px = new Dictionary<int, Color32[]>();

        void Start() { BuildMarkers(); Apply(); }

        public int MaskIndex(string name) => System.Array.IndexOf(maskNames, name);

        Color32[] Pixels(int mask)
        {
            if (!_px.TryGetValue(mask, out var px)) { px = maskTextures[mask].GetPixels32(); _px[mask] = px; }
            return px;
        }

        /// <summary>True when the mask pixel at art (x, y) (top-left origin) has alpha 255.</summary>
        public bool IsActive(int mask, int x, int y)
        {
            if (mask < 0 || mask >= maskTextures.Length || maskTextures[mask] == null) return false;
            var t = maskTextures[mask];
            if (x < 0 || y < 0 || x >= t.width || y >= t.height) return false;
            return Pixels(mask)[(t.height - 1 - y) * t.width + x].a == 255;
        }

        public bool IsActive(string mask, int x, int y) => IsActive(MaskIndex(mask), x, y);

        public int CountActive(int mask)
        {
            int n = 0;
            foreach (var c in Pixels(mask)) if (c.a == 255) n++;
            return n;
        }

        /// <summary>First active row of a mask in column x at or below yFrom (-1 = none). Used to find the eave / ground under a point.</summary>
        public int FirstActiveBelow(int mask, int x, int yFrom)
        {
            var t = maskTextures[mask];
            for (int y = Mathf.Max(0, yFrom); y < t.height; y++) if (IsActive(mask, x, y)) return y;
            return -1;
        }

        public void SetAll(bool on) { for (int i = 0; i < show.Length; i++) show[i] = on; showAnchors = on; Apply(); }

        public void Apply()
        {
            for (int i = 0; i < overlays.Length; i++) if (overlays[i] != null) overlays[i].enabled = i < show.Length && show[i];
            if (_markerRoot != null) _markerRoot.gameObject.SetActive(showAnchors);
        }

        void BuildMarkers()
        {
            if (_markerRoot != null) return;
            _markerRoot = new GameObject("DIAG_anchor_markers (runtime, debug only)").transform;
            _markerRoot.SetParent(transform, false);
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            tex.SetPixel(0, 0, Color.white); tex.Apply();
            _dot = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            var mat = overlays.Length > 0 && overlays[0] != null ? overlays[0].sharedMaterial : null;
            void Dot(Vector2 art, Color col, float sizeArtPx, string name)
            {
                foreach (var (s, c, order) in new[] { (sizeArtPx + 4f, Color.black, MarkerSort), (sizeArtPx, col, MarkerSort + 1) })
                {
                    var go = new GameObject(name);
                    go.transform.SetParent(_markerRoot, false);
                    go.transform.position = ParticleArtLabPaths.ArtToWorld(art.x, art.y);
                    go.transform.localScale = Vector3.one * (s / ParticleArtLabPaths.ArtPerUnit);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = _dot; sr.color = c; sr.sortingOrder = order;
                    if (mat != null) sr.sharedMaterial = mat;
                    _markers.Add(go);
                }
            }
            foreach (var p in emit) Dot(p, new Color(0.3f, 1f, 0.7f), 10f, "emit");
            foreach (var p in drip) Dot(p, new Color(1f, 0.55f, 0.1f), 10f, "drip");
            foreach (var p in impact) Dot(p, new Color(0.1f, 0.9f, 1f), 10f, "impact");
            foreach (var p in lights) Dot(p, new Color(1f, 1f, 0.8f), 10f, "light");
            foreach (var p in basinCenters) Dot(p, new Color(0.6f, 0.4f, 1f), 6f, "basin_centre");
            if (stage != null && stage.stations != null)
                foreach (var x in stage.stations) Dot(new Vector2(x, stage.groundY), new Color(1f, 0.5f, 0.9f), 12f, "station");
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active) return;
            var keys = new[] { kb.f1Key, kb.f2Key, kb.f3Key, kb.f4Key, kb.f5Key, kb.f6Key, kb.f9Key, kb.f10Key }; // 7th mask on F9 (zone D basin), 8th on F10 (zone F)
            bool changed = false;
            for (int i = 0; i < keys.Length && i < show.Length; i++)
                if (keys[i].wasPressedThisFrame) { show[i] = !show[i]; changed = true; }
            if (kb.f7Key.wasPressedThisFrame) { showAnchors = !showAnchors; changed = true; }
            if (kb.f8Key.wasPressedThisFrame) { bool any = showAnchors; foreach (var b in show) any |= b; SetAll(!any); }
            if (kb.tabKey.wasPressedThisFrame) showPanel = !showPanel;
            if (changed) Apply();
        }

        void OnGUI()
        {
            if (!showPanel || Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active) return;
            GUILayout.BeginArea(new Rect(10, 10, 270, 150 + 22 * maskNames.Length), GUI.skin.box);
            GUILayout.Label($"Zone {zoneId} · diagnostics 診斷 (Tab)");
            if (stage != null && stage.stations != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"X {stage.characterX:0}", GUILayout.Width(60));
                foreach (var x in stage.stations) if (GUILayout.Button(x.ToString())) stage.SetX(x);
                GUILayout.EndHorizontal();
            }
            bool changed = false;
            for (int i = 0; i < maskNames.Length; i++)
            {
                bool v = GUILayout.Toggle(show[i], $" F{(i < 6 ? i + 1 : i == 6 ? 9 : 10)} mask_{maskNames[i]}");
                if (v != show[i]) { show[i] = v; changed = true; }
            }
            bool a = GUILayout.Toggle(showAnchors, " F7 anchors 錨點 (emit / drip / impact / light / basin / station)");
            if (a != showAnchors) { showAnchors = a; changed = true; }
            GUILayout.Label($"canopy points {canopyPointCount} · masks: alpha 255 = active\n{note}");
            GUILayout.EndArea();
            if (changed) Apply();
        }
    }
}
