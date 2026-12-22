using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle
{
    [Serializable]
    public sealed class CliteRig
    {
        public string source;
        public List<LayeredTassel> tassels = new List<LayeredTassel>();
    }

    /// <summary>C-lite tassel layer settings (own preset file; the body preset is never touched).</summary>
    [Serializable]
    public sealed class CliteSettings
    {
        [Tooltip("Draw tassels 33/34/35/39 as separate layers over the inpainted body (C-lite v004). Off = V2 single mesh.")]
        public bool layersOn = true;
        [Range(0f, 2f), Tooltip("Swing of the free end; 1 = designed (about 1-2 px at the tip with the default air).")]
        public float amplitude = 1f;
        [Range(0.5f, 2f), Tooltip("Spring speed / air rhythm multiplier.")]
        public float speed = 1f;
        [Range(0.5f, 3f), Tooltip("Hard cap of the tip swing in source px (review: keep at or below 3).")]
        public float maxTipPx = 3f;
        [Range(0f, 2f), Tooltip("How far apart the four tassels swing in phase (0 = in step).")]
        public float phaseSpread = 1f;
    }

    /// <summary>
    /// C-lite v004 tassel layers. On: the body sprite switches to the inpainted base (same geometry, same mask
    /// pipeline with the body mask baked from partmap_v004) and the four tassels are drawn by a second deformed
    /// sprite on top, driven by the same simulation (root glued to the body, capped restrained swing). Off: the
    /// approved V2 idle exactly as before (F01 sprite, V2 mask, single-mesh tassels).
    /// </summary>
    [DefaultExecutionOrder(-45)]
    public sealed class HiFiIdleCliteController : MonoBehaviour
    {
        public HiFiIdleController controller;
        public TextAsset rigJson;
        public SpriteRenderer tassels;
        public HiFiIdleMesh bodyMesh;
        public Sprite baseSprite;
        public Texture2D bodyMask, bodyWeights, layerMask, layerWeights;
        public CliteSettings settings = new CliteSettings();
        public bool usePreset = true;

        public event Action Changed;
        public CliteRig Rig { get; private set; }
        public bool Available => Rig != null && tassels != null && baseSprite != null && bodyMask != null && layerMask != null;
        public bool Active => Available && settings.layersOn;

        public static string PresetPath => Application.isEditor
            ? Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_clite_preset.json")
            : Path.Combine(Application.persistentDataPath, "hifi_idle_clite_preset.json");

        bool _subscribed;
        bool? _applied;

        void Awake() => EnsureInitialised();

        void OnEnable()
        {
            EnsureInitialised();
            if (controller != null && !_subscribed) { controller.BeforeSimulate += Step; _subscribed = true; }
        }

        void OnDisable()
        {
            if (controller != null && _subscribed) { controller.BeforeSimulate -= Step; _subscribed = false; }
        }

        public void EnsureInitialised()
        {
            if (Rig != null || rigJson == null) return;
            Rig = JsonUtility.FromJson<CliteRig>(rigJson.text);
            if (usePreset) LoadPreset();
        }

        /// <summary>Pushes the settings into the simulation before it steps (and switches layers on/off).</summary>
        public void Step(float dt)
        {
            EnsureInitialised();
            var sim = controller != null ? controller.Simulation : null;
            if (sim == null) return;
            ApplyTo(sim);
        }

        public void ApplyTo(HiFiIdleSimulation sim)
        {
            bool on = Active;
            if (on != sim.LayersActive) sim.SetLayeredTassels(on ? Rig.tassels : null);
            sim.LayerAmplitude = settings.amplitude;
            sim.LayerSpeed = settings.speed;
            sim.LayerMaxTipPx = settings.maxTipPx;
            sim.LayerPhaseSpread = settings.phaseSpread;
            if (_applied != on) { _applied = on; SwapBodySprite(on); }
        }

        void SwapBodySprite(bool on)
        {
            if (bodyMesh == null) return;
            bodyMesh.UseAlternate(on ? baseSprite : null);
        }

        public void SetLayers(bool on)
        {
            settings.layersOn = on;
            if (controller != null && controller.Simulation != null) { ApplyTo(controller.Simulation); controller.PushGlobals(); }
            Changed?.Invoke();
        }

        public void NotifyChanged() { if (controller != null && controller.Simulation != null) ApplyTo(controller.Simulation); Changed?.Invoke(); }

        public void ResetClite()
        {
            settings = new CliteSettings();
            if (usePreset) LoadPreset();
            NotifyChanged();
        }

        public void SavePreset()
        {
            var dir = Path.GetDirectoryName(PresetPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(PresetPath, JsonUtility.ToJson(settings, true));
            Debug.Log("[KAGURA][HiFiIdle] C-lite preset saved: " + PresetPath);
        }

        /// <summary>Loads the C-lite preset over the defaults (missing fields keep their defaults).</summary>
        public bool LoadPreset()
        {
            if (!File.Exists(PresetPath)) return false;
            try
            {
                var s = new CliteSettings();
                JsonUtility.FromJsonOverwrite(File.ReadAllText(PresetPath), s);
                settings = s;
                Changed?.Invoke();
                return true;
            }
            catch (Exception e) { Debug.LogWarning("[KAGURA][HiFiIdle] C-lite preset unreadable: " + e.Message); return false; }
        }

        /// <summary>Body mask / weights for the animated renderer (null = keep the V2 mask).</summary>
        public bool BodyTextures(out Texture mask, out Texture weights)
        {
            mask = bodyMask; weights = bodyWeights;
            return Active;
        }

        public string StatusText()
        {
            if (!Available) return "C-lite layers unavailable";
            if (!settings.layersOn) return "Tassels: V2 single mesh";
            var sim = controller != null ? controller.Simulation : null;
            if (sim == null) return "Tassels: C-lite v004";
            float max = 0f;
            foreach (var t in Rig.tassels) max = Mathf.Max(max, sim.LayerTipSwing(t.id).magnitude);
            return $"Tassels: C-lite v004 layers, tip swing {max:0.0} px (cap {settings.maxTipPx:0.0})";
        }
    }
}
