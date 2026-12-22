using UnityEngine;
using UnityEngine.InputSystem;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// Project KAGURA zone D approved light C78 (user approved 2026-12-20). Runs entirely in the zone D back layer's fragment shader
    /// (<see cref="ShaderName"/>): approved night D v003 (night darkening K 0.57, L01 lantern breathing window / surround / wet 0.42 / 0.12 /
    /// 0.46, cap 0.98, seed 20261219) + L02 D forest light (cool 0.45, shade 0.40, leaf-edge wind 0.09, canopy cast depth 0.30, dapple 0.45,
    /// sway +-10 art px, floor 0.50) + C78: the Codex forest C layer at 100 % and the added lantern warm light (halo, stone, wet stone,
    /// window core) at 78 %. No extra lights, no video, no per-frame look-up table, no per-frame allocation; the character, tails, rain,
    /// leaves and the front layer are untouched (other renderers). Three lanterns keep their own breathing (L01 signal per lantern).
    /// Wind-driven motion (canopy sway, forest gaps / rays) follows the leaf field's wind clock and stops while the wind is calm; the
    /// lanterns keep breathing on their own clock. F11 (toggleKey) toggles C78 in Play Mode (off = the back layer's original material).
    /// Closeout 2026-12-21: the key moved from F6 to F11 because F6 is ZoneDiagnostics' mask_6 overlay key in every zone scene (the real-key
    /// test showed one F6 press switched C78 AND the diagnostics overlay). Nothing else changed.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZoneDLightC78 : MonoBehaviour
    {
        public const string ScenePath = ParticleArtLabPaths.Root + "/Scenes/ParticleArtLab_D_Rain_R07_C78.unity";
        public const string DataDir = ParticleArtLabPaths.Root + "/Art/zone_D_light_c78";
        public const string ShaderName = "Kagura/ZoneD/LightC78Sprite";
        public const int FieldW = 816, FieldH = 459;
        public static readonly Vector2[] LanternArt = { new Vector2(62, 555), new Vector2(1012, 555), new Vector2(1594, 555) };
        public static readonly float[] P1 = { 4.6f, 5.4f, 4.1f }, P2 = { 3.1f, 3.7f, 5.9f };
        public static readonly Vector2 SwayDir = new Vector2(-1f, 0.35f).normalized;
        public static ZoneDLightC78 Active { get; private set; }

        [Header("Data (assigned by ZoneDLightC78Installer)")]
        public Shader shader;
        public TextAsset l01MaskPng, nightMaskPng, l02MaskPng, castMapPng, forestFieldF32;

        [Header("Master switch (F11 in Play Mode). Off = the back layer's original material")]
        public bool c78On = true;
        public bool keyToggle = true;
        [Tooltip("C78 on / off key (F6 is taken by ZoneDiagnostics mask_6)")] public Key toggleKey = Key.F11;
        [Header("Approved night D: night v003 + L01")]
        public bool nightOn = true;
        public float nightK = 0.57f;
        public bool windowOn = true, surroundOn = true, wetOn = true;
        public Vector3 l01Amp = new Vector3(0.42f, 0.12f, 0.46f);
        public Color warmTint = new Color(1.00f, 0.74f, 0.46f, 1f);
        public float cap = 0.98f;
        public int seed = 20261219;
        public float noiseKnot = 0.9f, noiseWeight = 0.10f;
        [Header("L02 D: forest light + canopy cast")]
        public bool l02CoolOn = true, l02ShadeOn = true, l02WindOn = true;
        public Vector3 l02Amp = new Vector3(0.45f, 0.40f, 0.09f);
        public Color coolTint = new Color(0.70f, 0.86f, 1.00f, 1f);
        public bool castShadowOn = true, castDappleOn = true, castMotionOn = true;
        [Tooltip("x shadow depth, y dapple gain, z sway art px, w total-darkness floor")] public Vector4 castAmp = new Vector4(0.30f, 0.45f, 10f, 0.50f);
        public float castLagMax = 2.5f;
        [Header("C78: forest C (k 1.00) + added lantern warm light x0.78")]
        public bool forestOn = true, lanternGlowOn = true;
        public float c78K = 1.00f, lanternK = 0.78f;
        [Tooltip("Reproduce the preview's fixed cut-outs (character area, left edge of the middle lantern). Off in the game: the character is its own renderer.")]
        public bool previewCutouts;
        public float forestProbeX = 830f, forestProbeLag = 0.569f; // cast-map A at art (830,200) x castLagMax
        public float forestTimeOffset = 20f + 1f / 30f;           // forest clock = leaf sim time - offset (= the preview's frame / 30)
        [Header("Clocks")]
        public bool autoStep = true;
        public float lanternTime;
        public float forestClock;
        [Header("TEST ONLY")]
        public bool manualControl;
        public Vector3 forceSignal = new Vector3(float.NaN, float.NaN, float.NaN);
        public float forceWindTime = float.NaN;
        public bool forceCalm;
        public int debugMode;

        public SpriteRenderer Target { get; private set; }
        public LeafField Leaves { get; private set; }
        public Material Material { get; private set; }
        public Texture2D L01Mask { get; private set; }
        public Texture2D NightMask { get; private set; }
        public Texture2D L02Mask { get; private set; }
        public Texture2D CastMap { get; private set; }
        public Texture2D ForestField { get; private set; }
        public Material OriginalMaterial => _original;
        public bool Blowing { get; private set; }
        public float ForestA { get; private set; }
        public readonly float[] phase1 = new float[3], phase2 = new float[3];
        Material _original; bool _applied, _clockInit; float _lastSim;

        static readonly int idSignal = Shader.PropertyToID("_L01Signal"), idAmp = Shader.PropertyToID("_L01Amp"), idOn = Shader.PropertyToID("_L01On"),
            idTint = Shader.PropertyToID("_L01Tint"), idCap = Shader.PropertyToID("_L01Cap"), idMask = Shader.PropertyToID("_L01Mask"),
            idDebug = Shader.PropertyToID("_L01Debug"), idShift = Shader.PropertyToID("_L01MaskShift"),
            idNight = Shader.PropertyToID("_NightMask"), idNightK = Shader.PropertyToID("_NightK"), idNightOn = Shader.PropertyToID("_NightOn"),
            idL02 = Shader.PropertyToID("_L02Mask"), idL02Amp = Shader.PropertyToID("_L02Amp"), idL02On = Shader.PropertyToID("_L02On"),
            idCool = Shader.PropertyToID("_L02CoolTint"), idWind = Shader.PropertyToID("_L02Wind"), idL02Shift = Shader.PropertyToID("_L02MaskShift"),
            idCast = Shader.PropertyToID("_CastTex"), idCastAmp = Shader.PropertyToID("_CastAmp"), idCastOn = Shader.PropertyToID("_CastOn"),
            idCastDir = Shader.PropertyToID("_CastDir"), idCastWind = Shader.PropertyToID("_CastWind"), idCastForce = Shader.PropertyToID("_CastForce"),
            idField = Shader.PropertyToID("_C78Field"), idC78On = Shader.PropertyToID("_C78On"), idC78K = Shader.PropertyToID("_C78K"), idClock = Shader.PropertyToID("_C78Clock");

        /// <summary>Finds the zone D back layer (LabStage.back) and the leaf field (wind clock), decodes the data and builds the material.
        /// Returns false (and logs a warning) when this scene has no zone D back layer.</summary>
        public bool Setup()
        {
            if (Material != null) return true;
            var st = FindFirstObjectByType<LabStage>();
            Target = st != null ? st.back : null;
            Leaves = FindFirstObjectByType<LeafField>();
            if (Target == null || Target.sprite == null) { Debug.LogWarning("[KAGURA][ZoneDLightC78] no LabStage.back in this scene: C78 not applied"); return false; }
            var sh = shader != null ? shader : Shader.Find(ShaderName);
            if (sh == null || !sh.isSupported) { Debug.LogWarning("[KAGURA][ZoneDLightC78] shader " + ShaderName + " missing or unsupported: C78 not applied"); return false; }
            L01Mask = DecodeMask(l01MaskPng, "L01 mask"); NightMask = DecodeMask(nightMaskPng, "night mask");
            L02Mask = DecodeMask(l02MaskPng, "L02 mask"); CastMap = DecodeMask(castMapPng, "canopy cast map");
            ForestField = DecodeField(forestFieldF32);
            if (L01Mask == null || NightMask == null || L02Mask == null || CastMap == null || ForestField == null) return false;
            Material = new Material(sh) { name = "ZoneDLightC78_back_runtime" };
            Material.SetTexture("_MainTex", Target.sprite.texture);
            Material.SetTexture(idMask, L01Mask); Material.SetTexture(idNight, NightMask); Material.SetTexture(idL02, L02Mask);
            Material.SetTexture(idCast, CastMap); Material.SetTexture(idField, ForestField);
            var rnd = new System.Random(seed);
            for (int i = 0; i < 3; i++) { phase1[i] = (float)(rnd.NextDouble() * 2 * Mathf.PI); phase2[i] = (float)(rnd.NextDouble() * 2 * Mathf.PI); }
            Active = this;
            Push();
            return true;
        }

        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        /// <summary>PNG bytes -> LINEAR RGBA32, point, clamp, no mip (weights are data, not colour). Must be art size.</summary>
        public static Texture2D DecodeMask(TextAsset png, string what)
        {
            if (png == null) { Debug.LogWarning("[KAGURA][ZoneDLightC78] missing " + what); return null; }
            var tmp = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tmp.LoadImage(png.bytes, false)) { Kill(tmp); Debug.LogWarning("[KAGURA][ZoneDLightC78] cannot decode " + what); return null; }
            if (tmp.width != ParticleArtLabPaths.ArtW || tmp.height != ParticleArtLabPaths.ArtH) { Kill(tmp); Debug.LogWarning("[KAGURA][ZoneDLightC78] " + what + " is not art size"); return null; }
            var t = new Texture2D(tmp.width, tmp.height, TextureFormat.RGBA32, false, true) { name = what, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0 };
            t.SetPixels32(tmp.GetPixels32()); t.Apply(false, false); Kill(tmp);
            return t;
        }
        /// <summary>Baked float32 RGBA 816x459, rows bottom-up (n, m, receiver mask, preview cut-out weight).</summary>
        public static Texture2D DecodeField(TextAsset f32)
        {
            if (f32 == null || f32.bytes.Length != FieldW * FieldH * 16) { Debug.LogWarning("[KAGURA][ZoneDLightC78] forest field missing or wrong size"); return null; }
            var t = new Texture2D(FieldW, FieldH, TextureFormat.RGBAFloat, false, true) { name = "C78 forest field", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0 };
            t.LoadRawTextureData(f32.bytes); t.Apply(false, false);
            return t;
        }

        void Start() { if (Setup() && c78On) Apply(); }
        void OnDisable() { Remove(); }
        void OnEnable() { if (Material != null && c78On) Apply(); }
        void OnDestroy()
        {
            if (Active == this) Active = null;
            Remove();
            if (Material != null) Kill(Material);
            foreach (var t in new[] { L01Mask, NightMask, L02Mask, CastMap, ForestField }) if (t != null) Kill(t);
        }

        /// <summary>Put the C78 material on the back layer (remembering the material it had).</summary>
        public void Apply()
        {
            if (Target == null || Material == null) return;
            if (Target.sharedMaterial != Material) _original = Target.sharedMaterial;
            Target.sharedMaterial = Material; _applied = true; Push();
        }
        /// <summary>Restore the back layer's original material.</summary>
        public void Remove()
        {
            if (_applied && Target != null && _original != null && Target.sharedMaterial == Material) Target.sharedMaterial = _original;
            _applied = false;
        }
        public bool Applied => _applied && Target != null && Target.sharedMaterial == Material;
        public void SetC78(bool on) { c78On = on; if (Material == null) return; if (on) Apply(); else Remove(); }

        void Update()
        {
            if (manualControl || Material == null) return;
            if (keyToggle && Keyboard.current != null && toggleKey != Key.None && Keyboard.current[toggleKey].wasPressedThisFrame) SetC78(!c78On);
            if (autoStep) lanternTime += Time.deltaTime;
            Push();
        }
        /// <summary>Advance the lantern clock by dt and push (tests: one call per simulation step).</summary>
        public void Step(float dt) { lanternTime += dt; Push(); }
        /// <summary>Lantern clock to 0 and the forest clock re-anchored to the current wind time (scene restart / tests).</summary>
        public void ResetClocks() { lanternTime = 0f; _clockInit = false; Push(); }

        static float Hash(int seed, int i, int k)
        {
            unchecked { uint h = (uint)(seed * 73856093) ^ (uint)(i * 19349663) ^ (uint)(k * 83492791); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return (h & 0xFFFFFF) / (float)0xFFFFFF * 2f - 1f; }
        }
        public float Noise(int i, float t)
        {
            float u = t / noiseKnot; int k = Mathf.FloorToInt(u); float f = u - k; f = (1f - Mathf.Cos(f * Mathf.PI)) * 0.5f;
            return Mathf.Lerp(Hash(seed, i, k), Hash(seed, i, k + 1), f);
        }
        /// <summary>Lantern i breathing signal at time t, -1..1 (identical to the approved L01 DEnvLightL01.Signal).</summary>
        public float Signal(int i, float t)
        {
            float f = forceSignal[i]; if (!float.IsNaN(f)) return f;
            float s = 0.62f * Mathf.Sin(2f * Mathf.PI * t / P1[i] + phase1[i]) + 0.28f * Mathf.Sin(2f * Mathf.PI * t / P2[i] + phase2[i]) + noiseWeight * Noise(i, t);
            return Mathf.Clamp(s, -1f, 1f);
        }
        /// <summary>= WindField.GustExcess noise before the clamp (the L02 shader's L02GustPhaseT), 0..1.</summary>
        public static float GustPhase(WindSettings w, float t, float artX)
        {
            float lag = (artX / ParticleArtLabPaths.ArtW) * w.gustPeriod * 0.5f * -Mathf.Sign(w.speed);
            float u = (t + lag) / w.gustPeriod;
            float n = 0.5f + 0.5f * (0.65f * Mathf.Sin(2f * Mathf.PI * u) + 0.35f * Mathf.Sin(2f * Mathf.PI * u / 0.37f + 1.9f));
            return n * n * (3f - 2f * n);
        }
        public float WindTime => !float.IsNaN(forceWindTime) ? forceWindTime : (Leaves != null ? Leaves.SimTime : 0f);

        public void Push()
        {
            if (Material == null) return;
            var m = Material;
            var w = Leaves != null ? Leaves.Wind : null;
            float simT = WindTime;
            Blowing = !forceCalm && w != null && !Mathf.Approximately(w.speed, 0f) && w.gust > 0f;
            if (!_clockInit) { forestClock = simT - forestTimeOffset; _clockInit = true; }
            else if (Blowing) forestClock += simT - _lastSim;
            _lastSim = simT;
            ForestA = Blowing ? 2f * GustPhase(w, simT + forestProbeLag, forestProbeX) - 1f : 0f;
            m.SetVector(idSignal, new Vector4(Signal(0, lanternTime), Signal(1, lanternTime), Signal(2, lanternTime), 0f));
            m.SetVector(idAmp, new Vector4(l01Amp.x, l01Amp.y, l01Amp.z, 0f));
            m.SetVector(idOn, new Vector4(windowOn ? 1 : 0, surroundOn ? 1 : 0, wetOn ? 1 : 0, 0f));
            m.SetColor(idTint, warmTint); m.SetFloat(idCap, cap); m.SetFloat(idDebug, debugMode); m.SetVector(idShift, Vector4.zero);
            m.SetFloat(idNightK, nightK); m.SetFloat(idNightOn, nightOn ? 1f : 0f);
            m.SetVector(idL02Amp, new Vector4(l02Amp.x, l02Amp.y, l02Amp.z, 0f));
            m.SetVector(idL02On, new Vector4(l02CoolOn ? 1 : 0, l02ShadeOn ? 1 : 0, l02WindOn ? 1 : 0, 0f));
            m.SetColor(idCool, coolTint);
            m.SetVector(idWind, new Vector4(simT, w != null ? w.gustPeriod : 5f, w != null ? -Mathf.Sign(w.speed) : 1f, ParticleArtLabPaths.ArtW));
            m.SetVector(idL02Shift, Vector4.zero);
            m.SetVector(idCastAmp, castAmp);
            m.SetVector(idCastOn, new Vector4(castShadowOn ? 1 : 0, castDappleOn ? 1 : 0, castMotionOn ? 1 : 0, 0f));
            m.SetVector(idCastDir, new Vector4(SwayDir.x, SwayDir.y, castLagMax, 0f));
            m.SetVector(idCastWind, new Vector4(Blowing ? 1 : 0, 0, 0, 0));
            m.SetVector(idCastForce, new Vector4(-1f, 0f, 0f, 0f));
            m.SetVector(idC78On, new Vector4(forestOn ? 1 : 0, lanternGlowOn ? 1 : 0, 0f, 0f));
            m.SetVector(idC78K, new Vector4(c78K, lanternK, previewCutouts ? 1 : 0, 0f));
            m.SetVector(idClock, new Vector4(forestClock, ForestA, 0f, 0f));
        }

        public struct LanternState
        {
            public int index; public Vector2 artPos; public Vector3 worldPos; public Color baseColor; public float time, signal, p;
            public override string ToString() => $"L{index} art ({artPos.x:0},{artPos.y:0}) t {time:0.000} s {signal:0.0000} p {p:0.0000}";
        }
        /// <summary>For future character lighting: lantern i position, colour and current breathing (p = the C78 radius / glow phase).</summary>
        public LanternState GetLantern(int i)
        {
            float s = Signal(i, lanternTime);
            return new LanternState { index = i, artPos = LanternArt[i], worldPos = ParticleArtLabPaths.ArtToWorld(LanternArt[i].x, LanternArt[i].y), baseColor = warmTint, time = lanternTime, signal = s, p = Mathf.Clamp01(0.53f + 0.63f * s) };
        }
        public string Describe() =>
            $"C78 on {c78On}: night {(nightOn ? nightK.ToString("0.00") : "off")}; L01 {l01Amp} cap {cap} seed {seed}; L02 D {l02Amp}; cast {castAmp} (on {castShadowOn}/{castDappleOn}/{castMotionOn}); " +
            $"forest {forestOn} k {c78K}; lantern glow {lanternGlowOn} x{lanternK}; preview cut-outs {previewCutouts}; probe x {forestProbeX} lag {forestProbeLag}; clock offset {forestTimeOffset:0.0000}";
    }
}
