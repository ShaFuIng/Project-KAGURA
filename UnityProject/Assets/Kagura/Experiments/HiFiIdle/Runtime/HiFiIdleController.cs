using System;
using DG.Tweening;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle
{
    /// <summary>
    /// Single source of truth for EXP-HIFI-IDLE. Owns the DOTween breath curve, the spring simulation and
    /// the global shader data (_KgDrvA/B/C, _KgGlobal). The slider panel only writes properties here.
    /// Breath curve (one loop of a DOTween Sequence, Manual update): inhale 40 % (InOutSine) → hold 8 %
    /// → exhale 45 % (InOutSine) → rest 7 %. Speed changes use tween.timeScale, so the curve never jumps.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class HiFiIdleController : MonoBehaviour
    {
        public const float ReferenceBpm = 16f;
        public const float FadeSeconds = 0.25f;

        [Tooltip("Generated/hifi_idle_rig_baked.json (written by the mask baker).")]
        public TextAsset bakedRig;
        public IdleSettings settings = IdleSettings.Default;
        [SerializeField] bool effectEnabled = true;
        [SerializeField] bool pixelSnap;
        [Range(0f, 1.5f)] public float timeScale = 1f;
        public bool paused;
        [Tooltip("Off for tests: call Tick() manually.")]
        public bool autoUpdate = true;
        [Tooltip("Load the user's saved preset at start and on Reset (Save preset button). Tests turn this off.")]
        public bool usePreset = true;

        /// <summary>Editor: inside the experiment folder (can be committed). Player builds: persistentDataPath.</summary>
        public static string PresetPath => Application.isEditor
            ? System.IO.Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_user_preset.json")
            : System.IO.Path.Combine(Application.persistentDataPath, "hifi_idle_user_preset.json");

        public bool HasPreset => System.IO.File.Exists(PresetPath);

        public void SavePreset()
        {
            var dir = System.IO.Path.GetDirectoryName(PresetPath);
            if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllText(PresetPath, JsonUtility.ToJson(settings, true));
            Debug.Log("[KAGURA][HiFiIdle] Preset saved: " + PresetPath);
            Changed?.Invoke();
        }

        /// <summary>Reloads the saved body preset (keeps everything else). Returns false when none is saved.</summary>
        public bool LoadPresetNow()
        {
            if (!TryLoadPreset(out var s)) return false;
            settings = s;
            NotifyChanged();
            return true;
        }

        bool TryLoadPreset(out IdleSettings s)
        {
            s = IdleSettings.Default;
            if (!usePreset || !HasPreset) return false;
            try { s = JsonUtility.FromJson<IdleSettings>(System.IO.File.ReadAllText(PresetPath)); return true; }
            catch (Exception e) { Debug.LogWarning("[KAGURA][HiFiIdle] Preset unreadable, using defaults: " + e.Message); return false; }
        }

        public event Action Changed;

        public HiFiIdleSimulation Simulation { get; private set; }
        /// <summary>Where the part mask came from (stage A template or Codex partmap).</summary>
        public string RigSource { get; private set; } = "";
        public float Breath => _breath;
        public float Intensity => _intensity;
        public float BreathPeriodSeconds => 60f / Mathf.Max(1f, settings.breathBpm);
        /// <summary>Breaths since the last restart: completed loops + phase of the current one (the breath clock itself).</summary>
        public double BreathCycles => _breathSeq == null ? 0d : _breathSeq.CompletedLoops() + (double)_breathSeq.ElapsedPercentage(false);

        static readonly int DrvAId = Shader.PropertyToID("_KgDrvA");
        static readonly int DrvBId = Shader.PropertyToID("_KgDrvB");
        static readonly int DrvCId = Shader.PropertyToID("_KgDrvC");
        static readonly int GlobalId = Shader.PropertyToID("_KgGlobal");
        static readonly int SwayId = Shader.PropertyToID("_KgSway");

        Sequence _breathSeq;
        Tween _fade;
        float _breath;
        float _intensity = 1f;

        public bool EffectEnabled
        {
            get => effectEnabled;
            set
            {
                if (effectEnabled == value) return;
                effectEnabled = value;
                _fade?.Kill();
                _fade = DOTween.To(() => _intensity, v => _intensity = v, value ? 1f : 0f, FadeSeconds)
                    .SetEase(Ease.InOutSine).SetUpdate(UpdateType.Manual);
                Changed?.Invoke();
            }
        }

        public bool PixelSnap { get => pixelSnap; set { pixelSnap = value; Changed?.Invoke(); } }

        public float BreathBpm
        {
            get => settings.breathBpm;
            set
            {
                settings.breathBpm = Mathf.Clamp(value, 6f, 30f);
                if (_breathSeq != null) _breathSeq.timeScale = settings.breathBpm / ReferenceBpm;
                Changed?.Invoke();
            }
        }

        /// <summary>Call after editing <see cref="settings"/> directly (keeps the breath speed and listeners in sync).</summary>
        public void NotifyChanged()
        {
            settings.breathBpm = Mathf.Clamp(settings.breathBpm, 6f, 30f);
            if (_breathSeq != null) _breathSeq.timeScale = settings.breathBpm / ReferenceBpm;
            Changed?.Invoke();
        }

        void Awake() => EnsureInitialised();

        public void EnsureInitialised()
        {
            if (Simulation != null) return;
            if (bakedRig == null) throw new InvalidOperationException("[KAGURA][HiFiIdle] bakedRig is not assigned (run Tools/Project KAGURA/Experiments/HiFi Idle/2 Build Scene).");
            var rig = JsonUtility.FromJson<RigBaked>(bakedRig.text);
            if (TryLoadPreset(out var preset)) settings = preset;
            Simulation = new HiFiIdleSimulation(rig);
            RigSource = rig.source ?? "";
            _intensity = effectEnabled ? 1f : 0f;
            BuildBreathSequence();
            PushGlobals();
        }

        void BuildBreathSequence()
        {
            _breathSeq?.Kill();
            _breath = 0f;
            float p = 60f / ReferenceBpm;
            _breathSeq = DOTween.Sequence()
                .Append(DOTween.To(() => _breath, v => _breath = v, 1f, 0.40f * p).SetEase(Ease.InOutSine))
                .AppendInterval(0.08f * p)
                .Append(DOTween.To(() => _breath, v => _breath = v, 0f, 0.45f * p).SetEase(Ease.InOutSine))
                .AppendInterval(0.07f * p)
                .SetLoops(-1, LoopType.Restart)
                .SetUpdate(UpdateType.Manual)
                .SetAutoKill(false);
            _breathSeq.timeScale = settings.breathBpm / ReferenceBpm;
        }

        void OnDestroy()
        {
            _breathSeq?.Kill();
            _fade?.Kill();
        }

        void Update()
        {
            if (!autoUpdate) return;
            Tick(paused ? 0f : Time.deltaTime * timeScale);
        }

        /// <summary>Advance the whole rig by dt seconds (scaled time) and upload shader data.</summary>
        /// <summary>Called with the scaled dt before the body simulation steps (expression layer).</summary>
        public event Action<float> BeforeSimulate;

        public void Tick(float dt)
        {
            EnsureInitialised();
            BeforeSimulate?.Invoke(dt);
            if (dt > 0f)
            {
                _breathSeq.ManualUpdate(dt, dt);
                if (_fade != null && _fade.IsActive()) _fade.ManualUpdate(dt, dt);
            }
            Simulation.Step(dt, _breath, settings);
            PushGlobals();
        }

        /// <summary>Completes the on/off fade immediately (tests, Reset).</summary>
        public void CompleteFade()
        {
            if (_fade != null && _fade.IsActive()) _fade.Complete();
            _intensity = effectEnabled ? 1f : 0f;
        }

        public void PushGlobals() => PushGlobalsFrom(Simulation);

        /// <summary>Uploads the shader data of any simulation (recordings compare two simulations side by side).</summary>
        public void PushGlobalsFrom(HiFiIdleSimulation sim)
        {
            if (sim == null) return;
            Shader.SetGlobalVectorArray(DrvAId, sim.DriverA);
            Shader.SetGlobalVectorArray(DrvBId, sim.DriverB);
            Shader.SetGlobalVectorArray(DrvCId, sim.DriverC);
            Shader.SetGlobalVector(GlobalId, new Vector4(HiFiIdlePaths.PixelsPerUnit, pixelSnap ? 1f : 0f, sim.MicroPhase, 0f));
            Shader.SetGlobalVector(SwayId, sim.SwayGlobal);
        }

        public void ResetToDefaults()
        {
            settings = TryLoadPreset(out var preset) ? preset : IdleSettings.Default;
            effectEnabled = true;
            pixelSnap = false;
            timeScale = 1f;
            paused = false;
            _fade?.Kill();
            _intensity = 1f;
            BuildBreathSequence();
            Simulation?.Reset();
            PushGlobals();
            Changed?.Invoke();
        }

        /// <summary>Restart breath + simulation from rest (keeps settings). Used by tests and phase captures.</summary>
        public void RestartMotion()
        {
            BuildBreathSequence();
            Simulation?.Reset();
            PushGlobals();
        }
    }
}
