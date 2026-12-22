using UnityEngine;
using UnityEngine.InputSystem;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// T06 rain round 1 panel (IMGUI, top centre). Keys: 5 / 6 / 7 / 8 = A none 0 / B light 0.25 / C medium 0.55 / D heavy 0.90,
    /// R reset (the leaf panel resets the leaves on the same key, so both restart on the same clock), 9 leaves shown / hidden
    /// (they keep simulating so the wind clock and their sequence never change), U / I / O / P far / mid / near / splash
    /// layers, J hide this panel. Wind presets stay on the leaf panel (0 none, 1 breeze, 2 gusty, 3 head wind).
    /// </summary>
    [DefaultExecutionOrder(63)]
    public sealed class RainLabPanel : MonoBehaviour
    {
        public RainField rain;
        public LeafField leaves;
        public bool showPanel = true, keys = true, leavesVisible = true;
        GUIStyle _small;

        void Start() { if (leaves != null) leaves.SetRenderersEnabled(leavesVisible); }

        void Update()
        {
            var kb = Keyboard.current;
            if (!keys || kb == null || rain == null) return;
            if (kb.digit5Key.wasPressedThisFrame) rain.settings.intensity = RainLabSettings.None;
            if (kb.digit6Key.wasPressedThisFrame) rain.settings.intensity = RainLabSettings.Light;
            if (kb.digit7Key.wasPressedThisFrame) rain.settings.intensity = RainLabSettings.Medium;
            if (kb.digit8Key.wasPressedThisFrame) rain.settings.intensity = RainLabSettings.Heavy;
            if (kb.rKey.wasPressedThisFrame) rain.ResetField();
            if (kb.digit9Key.wasPressedThisFrame) SetLeaves(!leavesVisible);
            if (kb.uKey.wasPressedThisFrame) ToggleLayer(RainLabSettings.Far);
            if (kb.iKey.wasPressedThisFrame) { ToggleLayer(RainLabSettings.MidBack); rain.settings.layerVisible[RainLabSettings.Walk] = rain.settings.layerVisible[RainLabSettings.MidBack]; rain.ApplyVisibility(); }
            if (kb.oKey.wasPressedThisFrame) ToggleLayer(RainLabSettings.Near);
            if (kb.pKey.wasPressedThisFrame) { rain.settings.splashVisible = !rain.settings.splashVisible; rain.ApplyVisibility(); }
            if (kb.jKey.wasPressedThisFrame) showPanel = !showPanel;
        }

        public void SetLeaves(bool on) { leavesVisible = on; if (leaves != null) leaves.SetRenderersEnabled(on); }
        void ToggleLayer(int l) { rain.settings.layerVisible[l] = !rain.settings.layerVisible[l]; rain.ApplyVisibility(); }

        void OnGUI()
        {
            if (rain == null) return;
            if (_small == null) _small = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
            if (!showPanel) { if (GUI.Button(new Rect(Screen.width * 0.5f - 50, 10, 100, 22), "Rain (J)")) showPanel = true; return; }
            float pw = 320f;
            GUILayout.BeginArea(new Rect(Screen.width * 0.5f - pw * 0.5f, 10, pw, 250), GUI.skin.box);
            var s = rain.settings;
            GUILayout.Label($"T06 Rain R01 · zone D · {RainLabSettings.LevelName(s.intensity)} · intensity {s.intensity:0.00}");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("A 0")) s.intensity = RainLabSettings.None;
            if (GUILayout.Button("B .25")) s.intensity = RainLabSettings.Light;
            if (GUILayout.Button("C .55")) s.intensity = RainLabSettings.Medium;
            if (GUILayout.Button("D .90")) s.intensity = RainLabSettings.Heavy;
            if (GUILayout.Button("Reset")) rain.ResetField();
            GUILayout.EndHorizontal();
            s.intensity = GUILayout.HorizontalSlider(s.intensity, 0f, 1f);
            GUILayout.Label($"Splash per landing {s.splash:0.00} (fixed for A–D)", _small);
            s.splash = GUILayout.HorizontalSlider(s.splash, 0f, 1f);
            GUILayout.BeginHorizontal();
            for (int l = 0; l < RainLabSettings.LayerCount; l++)
            {
                bool v = GUILayout.Toggle(s.layerVisible[l], RainLabSettings.LayerNames[l]);
                if (v != s.layerVisible[l]) { s.layerVisible[l] = v; rain.ApplyVisibility(); }
            }
            bool sv = GUILayout.Toggle(s.splashVisible, "splash");
            if (sv != s.splashVisible) { s.splashVisible = sv; rain.ApplyVisibility(); }
            GUILayout.EndHorizontal();
            bool lv = GUILayout.Toggle(leavesVisible, "ENV-02 leaves shown (they keep simulating when hidden)");
            if (lv != leavesVisible) SetLeaves(lv);
            var w = leaves != null ? leaves.Wind : null;
            GUILayout.Label($"Wind {(w != null ? w.speed : 0f):0} px/s gust {(w != null ? w.gust : 0f):0.00} (leaf panel 0–3) · rain follows {rain.CurrentWindSpeed:0}\n" +
                            $"Drops {rain.AliveDrops} · splashes {rain.AliveSplashes} · step {rain.LastStepMs:0.00} ms · t {rain.SimTime:0.0} s", _small);
            GUILayout.Label("Keys: 5 6 7 8 = A B C D · R reset · 9 leaves · U I O P layers · J hide", _small);
            GUILayout.EndArea();
        }
    }
}
