using UnityEngine;

namespace Kagura.Experiments.ParticleArtLab.Fog
{
    /// <summary>
    /// Zone D fog F01-F05, deployed 2026-12-21 for the final showcase (user approved the full3 look, reference F05_B.mp4):
    ///   F01 C forest depth fog (thickness 0.82), F02 ground mist (strength 1, cap 0.42), F03 C light scattering (1),
    ///   F04 C foreground fog (k 0.25, cap 0.60, high wisp weight unchanged in the shader), F05 B camera mist (peak 0.04).
    /// F01-F03 live in the back-layer shader <c>Kagura/ZoneD/FogStackSprite</c> = the formal C78 shader + fog as the last steps, swapped onto
    /// the C78 runtime material (so C78 keeps driving the forest light / lanterns; no second material, no double lantern gain).
    /// F04 / F05 are two sprites with the back-layer bounds using <c>Kagura/ZoneD/FogNear</c>, plain alpha blend, sorted above the scene
    /// renderers (F04) / everything (F05). Fog density depends on art x, y and the fog clock only (= C78 forest clock: stops when the wind
    /// is calm, follows the wind otherwise); it never reads the character (no cut-out around the figure).
    /// Maths and parameters = Evidence/ClaudeCode/T06/ParticleArtLab/zone_D_fog_f04_f05_v001 (tools/fogstack_model.py); this file only
    /// moves the test harness's per-frame SetCfg into a component. S3 f585 blend residue: Accepted Known Issue - User Accepted.
    /// Needs ZoneDLightC78 + LabStage in the scene (zone D only); otherwise it stays inactive and logs one warning.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after ZoneDLightC78.Update (Push) so the fog terms use this frame's clock / lantern signals
    public sealed class ZoneDFogStack : MonoBehaviour
    {
        public const string StackShaderName = "Kagura/ZoneD/FogStackSprite", NearShaderName = "Kagura/ZoneD/FogNear";

        [Header("Assets (assigned by the showcase builder; Shader.Find is only a fallback)")]
        public Shader stackShader;
        public Shader nearShader;
        public TextAsset f01MaskPng, f23MaskPng;

        [Header("Switches")]
        public bool fogOn = true;
        public bool f01On = true, f02On = true, f03On = true, f04On = true, f05On = true;
        [Tooltip("Overall density, 1 = the approved look. Multiplies every layer's own strength (relative strengths kept).")]
        [Range(0f, 2f)] public float density = 1f;

        [Header("Approved parameters (F01 C, F02, F03 C, F04 C, F05 B) - do not change for the showcase")]
        public float t01 = 0.82f;
        public Color fogRgb = new Color(76 / 255f, 102 / 255f, 128 / 255f, 1f);
        public float haze = 0.22f, mHaze = 0.18f, kMid = 0.62f, aMax = 0.92f, cap = 0.85f;
        public Vector4 far1 = new Vector4(340f, 90f, 6f, 11f), far2 = new Vector4(3.2f, 0.9f, 0.40f, 0.68f), mid1 = new Vector4(260f, 70f, 10f, 29f), mid2 = new Vector4(4.6f, -1.1f, 0.42f, 0.72f);
        public Vector4 envF = new Vector4(40f, 190f, 640f, 705f), envM = new Vector4(80f, 240f, 600f, 690f);
        public float k02 = 1f, cap02 = 0.42f, k03 = 1f;
        public Color rgb02 = new Color(100 / 255f, 126 / 255f, 150 / 255f, 1f);
        public Vector4 cool03 = new Vector4(40f, 60f, 80f, 0f), warm03 = new Vector4(150f, 95f, 45f, 0f);
        public float k04 = 0.25f, cap04 = 0.60f, p05 = 0.04f;
        public Color rgb04 = new Color(122 / 255f, 142 / 255f, 164 / 255f, 1f), warm04 = new Color(1f, 176 / 255f, 104 / 255f, 1f);
        public Color rgb05 = new Color(146 / 255f, 162 / 255f, 180 / 255f, 1f), warm05 = new Color(1f, 184 / 255f, 120 / 255f, 1f);

        public ZoneDLightC78 C78 { get; private set; }
        public LabStage Stage { get; private set; }
        public SpriteRenderer Near4 { get; private set; }
        public SpriteRenderer Near5 { get; private set; }
        public Material Mat4 { get; private set; }
        public Material Mat5 { get; private set; }
        public Texture2D F01Mask { get; private set; }
        public Texture2D F23Mask { get; private set; }
        public bool Ready { get; private set; }
        public string Status { get; private set; } = "not set up";
        public int Order4 { get; private set; }
        public int Order5 { get; private set; }
        public float FogClock => C78 != null ? C78.forestClock : 0f;
        /// <summary>True when the back layer currently draws with the fog stack shader (F01-F03 possible).</summary>
        public bool BackStackActive => Ready && C78.Applied && C78.Material.shader == _stack;

        Shader _stack, _near, _c78Shader;
        bool _warned;

        /// <summary>Approved defaults for every switch (Reset Fog).</summary>
        public void ResetFog() { fogOn = f01On = f02On = f03On = f04On = f05On = true; density = 1f; Apply(); }

        void Start() => TrySetup();

        public bool TrySetup()
        {
            if (Ready) return true;
            C78 = FindFirstObjectByType<ZoneDLightC78>(); Stage = FindFirstObjectByType<LabStage>();
            if (C78 == null || Stage == null || Stage.back == null || C78.Material == null)
            {
                Status = "waiting for zone D C78 / LabStage";
                return false;
            }
            _stack = stackShader != null ? stackShader : Shader.Find(StackShaderName);
            _near = nearShader != null ? nearShader : Shader.Find(NearShaderName);
            if (_stack == null || !_stack.isSupported || _near == null || !_near.isSupported) { Fail("fog shaders missing or unsupported"); return false; }
            F01Mask = ZoneDLightC78.DecodeMask(f01MaskPng, "F01 depth mask v2");
            F23Mask = ZoneDLightC78.DecodeMask(f23MaskPng, "F02 / F03 mask");
            if (F01Mask == null || F23Mask == null) { Fail("fog masks missing"); return false; }
            _c78Shader = C78.Material.shader;
            // sorting as in the approved test run: F04 just above the scene renderers that are not rain / leaves; F05 above everything
            int maxScene = int.MinValue, maxAll = int.MinValue;
            var rain = FindFirstObjectByType<RainFieldR04>(); var leaves = FindFirstObjectByType<LeafField>();
            var skip = new System.Collections.Generic.HashSet<Renderer>();
            if (rain != null) foreach (var r in rain.GetComponentsInChildren<Renderer>(true)) skip.Add(r);
            if (leaves != null) foreach (var r in leaves.GetComponentsInChildren<Renderer>(true)) skip.Add(r);
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                maxAll = Mathf.Max(maxAll, r.sortingOrder);
                if (!skip.Contains(r)) maxScene = Mathf.Max(maxScene, r.sortingOrder);
            }
            Order4 = maxScene + 1; Order5 = maxAll + 10;
            Near4 = MakeNear("ZoneDFog_F04", Order4, 4f, rgb04, warm04, out var m4); Mat4 = m4;
            Near5 = MakeNear("ZoneDFog_F05", Order5, 5f, rgb05, warm05, out var m5); Mat5 = m5;
            Ready = true;
            Status = $"ready: back {StackShaderName} on the C78 material, F04 order {Order4}, F05 order {Order5}";
            Apply();
            return true;
        }

        void Fail(string why) { Status = why; if (!_warned) { _warned = true; Debug.LogWarning("[KAGURA][ZoneDFogStack] " + why + ": fog not shown"); } }

        SpriteRenderer MakeNear(string n, int order, float mode, Color rgb, Color warm, out Material mat)
        {
            var back = Stage.back;
            var go = new GameObject(n); go.transform.SetParent(transform, false);
            go.layer = back.gameObject.layer;
            go.transform.SetPositionAndRotation(back.transform.position, back.transform.rotation); go.transform.localScale = back.transform.lossyScale;
            var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = back.sprite; sr.sortingLayerID = back.sortingLayerID; sr.sortingOrder = order;
            mat = new Material(_near) { name = n + "_runtime" };
            mat.SetFloat("_NearMode", mode); mat.SetVector("_NearRgb", (Vector4)rgb); mat.SetVector("_NearWarm", (Vector4)warm); mat.SetFloat("_NearTintAll", 0f);
            sr.sharedMaterial = mat; return sr;
        }

        void LateUpdate()
        {
            if (!Ready) { if (!TrySetup()) return; }
            Apply();
        }

        /// <summary>Push the current switches to the materials (also called by the showcase right after a change).</summary>
        public void Apply()
        {
            if (!Ready || C78 == null || C78.Material == null) return;
            var m = C78.Material;
            float d = Mathf.Max(0f, density);
            bool back = fogOn && (f01On || f02On || f03On);
            var want = back ? _stack : _c78Shader;
            if (m.shader != want) { m.shader = want; Rebind(m); C78.Push(); }
            var sig = m.GetVector("_L01Signal");
            if (back)
            {
                m.SetTexture("_FogMask", F01Mask);
                m.SetVector("_FogColor", (Vector4)fogRgb);
                m.SetVector("_FogA", new Vector4(f01On ? t01 * d : 0f, aMax, haze, mHaze));
                m.SetVector("_FogB", new Vector4(kMid, FogClock, 0f, cap));
                m.SetVector("_FogFar1", far1); m.SetVector("_FogFar2", far2); m.SetVector("_FogMid1", mid1); m.SetVector("_FogMid2", mid2);
                m.SetVector("_FogEnvF", envF); m.SetVector("_FogEnvM", envM); m.SetFloat("_FogTintAll", 0f);
                m.SetTexture("_F23Mask", F23Mask);
                m.SetVector("_F02A", new Vector4(f02On ? k02 * d : 0f, cap02, 0f, 0f)); m.SetVector("_F02Color", (Vector4)rgb02);
                m.SetVector("_F03A", new Vector4(f03On ? k03 * d : 0f, 0f, 0f, 0f)); m.SetVector("_F03Cool", cool03); m.SetVector("_F03Warm", warm03);
                m.SetVector("_FSSignal", sig);
            }
            // F04 / F05 follow the zone, not C78: they also show with C78 off (F01-F03 need the C78 back layer)
            float a4 = fogOn && f04On ? k04 * d : 0f, a5 = fogOn && f05On ? p05 * d : 0f;
            Mat4.SetVector("_NearA", new Vector4(a4, cap04, FogClock, 0f)); Mat4.SetVector("_NearSig", sig);
            Mat5.SetVector("_NearA", new Vector4(a5, 1f, FogClock, 0f)); Mat5.SetVector("_NearSig", sig);
            Near4.enabled = a4 > 0f; Near5.enabled = a5 > 0f;
        }

        void Rebind(Material m)
        {
            if (m.HasProperty("_L01Mask")) m.SetTexture("_L01Mask", C78.L01Mask);
            if (m.HasProperty("_NightMask")) m.SetTexture("_NightMask", C78.NightMask);
            if (m.HasProperty("_L02Mask")) m.SetTexture("_L02Mask", C78.L02Mask);
            if (m.HasProperty("_CastTex")) m.SetTexture("_CastTex", C78.CastMap);
            if (m.HasProperty("_C78Field")) m.SetTexture("_C78Field", C78.ForestField);
        }

        void OnDisable()
        {
            if (C78 != null && C78.Material != null && _c78Shader != null && C78.Material.shader != _c78Shader) { C78.Material.shader = _c78Shader; Rebind(C78.Material); C78.Push(); }
            if (Near4 != null) Near4.enabled = false;
            if (Near5 != null) Near5.enabled = false;
        }

        void OnEnable() { if (Ready) Apply(); }

        void OnDestroy()
        {
            foreach (var o in new Object[] { Mat4, Mat5, F01Mask, F23Mask }) if (o != null) Destroy(o);
        }

        public string Describe() =>
            $"fog {(fogOn ? "on" : "off")} F01 {f01On} F02 {f02On} F03 {f03On} F04 {f04On} F05 {f05On} density {density:0.00}; t01 {t01} k02 {k02} k03 {k03} k04 {k04} p05 {p05}; {Status}";
    }
}
