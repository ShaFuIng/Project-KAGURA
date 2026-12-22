using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Kagura.Experiments.HiFiIdle
{
    /// <summary>Ear rig baked by HiFiEarBaker (texture px, bottom-left origin).</summary>
    [Serializable]
    public sealed class EarRigJson
    {
        [Serializable]
        public sealed class Ear
        {
            public int side;              // 0 = screen-left ear, 1 = screen-right ear
            public Vector2 pivot;         // turn centre (middle of the visible base line)
            public Vector2 baseA, baseB;  // visible base line (fur / mask edge): no motion there
            public Vector2 tip;
            public float outwardSign;     // shader rotation sign (+ = CCW, y up) that turns this ear outward
        }
        public string source;
        public int width, height;
        public float baseRamp = 0.3f;
        public float tipRampStart = 0.5f;
        public Ear[] ears;
    }

    /// <summary>
    /// W01 fox ears: autonomous micro-turns and flicks (no wind) on top of the head's own follow motion.
    /// Driven by the HiFi controller's clock (pause / time scale / restart apply), independent of the breath.
    /// Uploads _KgEarMask / _KgEarL / _KgEarR / _KgEarShape (see HiFiIdleDeform.hlsl). Off = exactly the
    /// approved ears. Panel: key E. Future W03 wind input goes to Motion.ExternalBodyDeg / ExternalTipDeg.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class HiFiEarController : MonoBehaviour
    {
        public HiFiIdleController controller;
        public Texture2D earMask;
        public TextAsset earRig;
        public EarSettings settings = new EarSettings();
        [Tooltip("Load Presets/hifi_ear_preset.json at start / Reset when it exists. Tests turn this off.")]
        public bool usePreset = true;
        [Tooltip("Ear layer on/off as a whole (off = shader no-op, the approved ears).")]
        public bool layerOn = true;
        public bool showPanel;

        public static string PresetPathOverride;
        public static string PresetPath => PresetPathOverride ?? (Application.isEditor
            ? Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_ear_preset.json")
            : Path.Combine(Application.persistentDataPath, "hifi_ear_preset.json"));

        public HiFiEarMotion Motion { get; private set; }
        public EarRigJson Rig { get; private set; }
        public event Action Changed;

        static readonly int MaskId = Shader.PropertyToID("_KgEarMask");
        static readonly int LId = Shader.PropertyToID("_KgEarL");
        static readonly int RId = Shader.PropertyToID("_KgEarR");
        static readonly int ShapeId = Shader.PropertyToID("_KgEarShape");
        HiFiIdleController _hooked;

        void Awake() => EnsureInitialised();

        public void EnsureInitialised()
        {
            if (Motion != null) return;
            if (earRig != null) Rig = JsonUtility.FromJson<EarRigJson>(earRig.text);
            if (usePreset) TryLoadPreset();
            Motion = new HiFiEarMotion(settings, PickSeed());
            Hook();
            Push();
        }

        int PickSeed() => settings.fixedSeed ? settings.seed : Environment.TickCount;

        void OnEnable() { Hook(); Push(); }
        void OnDisable()
        {
            if (_hooked != null) _hooked.BeforeSimulate -= OnTick;
            _hooked = null;
            Shader.SetGlobalVector(ShapeId, Vector4.zero);
        }

        void Hook()
        {
            if (controller == null || _hooked == controller || !isActiveAndEnabled) return;
            if (_hooked != null) _hooked.BeforeSimulate -= OnTick;
            controller.BeforeSimulate += OnTick;
            _hooked = controller;
        }

        void OnTick(float dt)
        {
            if (Motion == null) return;
            Motion.Settings = settings;
            Motion.Step(dt);
            Push();
        }

        /// <summary>Upload the ear data now (also after a manual change while paused).</summary>
        public void Push()
        {
            bool on = layerOn && isActiveAndEnabled && earMask != null && Rig?.ears != null && Motion != null;
            Shader.SetGlobalVector(ShapeId, on ? new Vector4(Rig.baseRamp, Rig.tipRampStart, 1f, 0f) : Vector4.zero);
            if (!on) return;
            Shader.SetGlobalTexture(MaskId, earMask);
            foreach (var e in Rig.ears)
            {
                var side = (EarSide)e.side;
                float body = Motion.FinalBodyDeg(side), tip = Motion.ShaderTipDeg(side);
                var v = new Vector4(e.pivot.x, e.pivot.y, e.outwardSign * body * Mathf.Deg2Rad, e.outwardSign * tip * Mathf.Deg2Rad);
                Shader.SetGlobalVector(side == EarSide.Left ? LId : RId, v);
            }
        }

        public EarRigJson.Ear EarOf(EarSide s) { if (Rig?.ears != null) foreach (var e in Rig.ears) if (e.side == (int)s) return e; return null; }

        /// <summary>CPU mirror of the shader's ear displacement (px, bottom-left) for a pixel with the given baked weights.</summary>
        public Vector2 DisplacementAt(Vector2 px, float wL, float wR, float t)
        {
            if (Rig == null || Motion == null || !layerOn) return Vector2.zero;
            float s1 = Smooth(0f, Mathf.Max(Rig.baseRamp, 1e-3f), t), s2 = Smooth(Rig.tipRampStart, 1f, t);
            Vector2 d = Vector2.zero;
            foreach (var e in Rig.ears)
            {
                float w = e.side == 0 ? wL : wR;
                if (w <= 0f) continue;
                var side = (EarSide)e.side;
                float b = e.outwardSign * Motion.FinalBodyDeg(side) * Mathf.Deg2Rad, tp = e.outwardSign * Motion.ShaderTipDeg(side) * Mathf.Deg2Rad;
                float ang = w * (b * s1 + (tp - b) * s2);
                var r = px - e.pivot; float sn = Mathf.Sin(ang), cs = Mathf.Cos(ang);
                d += new Vector2(cs * r.x - sn * r.y, sn * r.x + cs * r.y) - r;
            }
            return d;
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        // ---------------------------------------------------------------- control API
        public void Restart(int? seed = null)
        {
            Motion.Settings = settings;
            Motion.Restart(seed ?? PickSeed());
            Push(); Changed?.Invoke();
        }
        public void SetScript(List<EarEvent> script) { Motion.Script = script; Restart(Motion.UsedSeed); }
        public void TriggerTurn(EarSide s, float sign = 1f) { Motion.TriggerTurn(s, sign); }
        public void TriggerFlick(EarSide s, float sign = 1f) { Motion.TriggerFlick(s, sign); }

        public void ResetToDefaults()
        {
            settings = new EarSettings();
            if (usePreset) TryLoadPreset();
            layerOn = true;
            Motion.Script = null;
            Restart();
        }

        public bool TryLoadPreset()
        {
            if (!File.Exists(PresetPath)) return false;
            try { var s = new EarSettings(); JsonUtility.FromJsonOverwrite(File.ReadAllText(PresetPath), s); settings = s; return true; }
            catch (Exception ex) { Debug.LogWarning("[KAGURA][HiFiEar] preset unreadable, defaults used: " + ex.Message); return false; }
        }

        public void SavePreset()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PresetPath));
            File.WriteAllText(PresetPath, JsonUtility.ToJson(settings, true));
            Debug.Log("[KAGURA][HiFiEar] preset saved: " + PresetPath);
        }

        // ---------------------------------------------------------------- panel (IMGUI, key E)
        Rect _win = new Rect(10, -1, 330, 0);
        Vector2 _scroll;
        static Texture2D _bg;

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && !Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active && kb.eKey.wasPressedThisFrame) showPanel = !showPanel;
        }

        void OnGUI()
        {
            if (!showPanel || Motion == null || Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active) return;
            _win.height = Mathf.Min(Screen.height - 20, 640);
            if (_win.y < 0) _win.y = Screen.height - _win.height - 10;
            if (_bg == null) { _bg = new Texture2D(1, 1); _bg.SetPixel(0, 0, new Color(0.08f, 0.09f, 0.12f, 1f)); _bg.Apply(); }
            GUI.DrawTexture(_win, _bg);
            _win = GUI.Window(0x4541, _win, DrawWindow, "Fox ears W01 (no wind) - E hides");
        }

        void DrawWindow(int id)
        {
            var s = settings;
            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label($"L body {Motion.BodyDeg(EarSide.Left):+0.0;-0.0} tip {Motion.ShaderTipDeg(EarSide.Left):+0.0;-0.0}   R body {Motion.BodyDeg(EarSide.Right):+0.0;-0.0} tip {Motion.ShaderTipDeg(EarSide.Right):+0.0;-0.0} deg");
            layerOn = GUILayout.Toggle(layerOn, " Ear layer (off = approved ears)");
            s.autonomous = GUILayout.Toggle(s.autonomous, " Autonomous ear motion");
            GUILayout.BeginHorizontal();
            s.turns = GUILayout.Toggle(s.turns, " Micro-turns");
            s.flicks = GUILayout.Toggle(s.flicks, " Flicks");
            GUILayout.EndHorizontal();
            s.turnDeg = Slider("Turn deg", s.turnDeg, 0f, 8f);
            s.flickDeg = Slider("Flick deg", s.flickDeg, 0f, 16f);
            s.rebound = Slider("Rebound", s.rebound, 0f, 0.5f);
            s.frequency = Slider("Frequency x", s.frequency, 0.25f, 3f);
            s.tipSoftness = Slider("Tip softness", s.tipSoftness, 0f, 1f);
            s.sympatheticChance = Slider("Other ear", s.sympatheticChance, 0f, 1f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("L turn")) TriggerTurn(EarSide.Left);
            if (GUILayout.Button("R turn")) TriggerTurn(EarSide.Right);
            if (GUILayout.Button("L flick")) TriggerFlick(EarSide.Left);
            if (GUILayout.Button("R flick")) TriggerFlick(EarSide.Right);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Preset B")) { settings = EarSettings.PresetB(); Motion.Settings = settings; }
            if (GUILayout.Button("Preset C")) { settings = EarSettings.PresetC(); Motion.Settings = settings; }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            s.fixedSeed = GUILayout.Toggle(s.fixedSeed, " Fixed seed", GUILayout.Width(100));
            if (int.TryParse(GUILayout.TextField(s.seed.ToString(), GUILayout.Width(70)), out var sd)) s.seed = sd;
            if (GUILayout.Button("Restart")) Restart();
            GUILayout.EndHorizontal();
            GUILayout.Label($"seed {Motion.UsedSeed}, t {Motion.Time:0.0} s, events {Motion.Log.Count}");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reset to defaults")) ResetToDefaults();
            if (GUILayout.Button("Save preset")) SavePreset();
            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
            GUI.DragWindow();
            if (!Motion.Settings.Equals(settings)) Motion.Settings = settings;
            if (controller != null && controller.paused) Push();
        }

        static float Slider(string label, float v, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(90));
            v = GUILayout.HorizontalSlider(v, min, max);
            GUILayout.Label(v.ToString("0.00"), GUILayout.Width(40));
            GUILayout.EndHorizontal();
            return v;
        }
    }
}
