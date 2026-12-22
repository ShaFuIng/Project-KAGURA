using System;
using System.IO;
using UnityEngine;

namespace Kagura.Experiments.HiFiIdle
{
    /// <summary>
    /// V3 expression layer: natural blink (Blink v002) and the manual-only fox-spirit performance (v005 /
    /// expression_spirit_v002). Draws by local texture replacement inside the existing deformed sprite: the
    /// shader samples the expression atlas at the same F01 UV, so the eyes, brow and mouth ride the head's
    /// rigid motion with no extra sprite, no cross fade and unchanged alpha.
    /// Priority: manual v005 > natural blink > original F01. v005 never starts by itself.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class HiFiIdleExpressionController : MonoBehaviour
    {
        public HiFiIdleController controller;
        public TextAsset atlasJson;
        public Texture2D atlas;
        public Texture2D blinkMask;
        public Texture2D spiritMask;
        public ExpressionSettings settings = new ExpressionSettings();
        [Tooltip("Off = render the plain V2 idle (expression patches hidden; timing keeps running).")]
        public bool showExpressions = true;
        [Tooltip("0 = random seed each run. Tests and recordings use a fixed seed.")]
        public int seed;
        public bool usePreset = true;

        public event Action Changed;

        public ExprAtlasData Data { get; private set; }
        public BlinkScheduler Blink { get; private set; }
        public SpiritPlayer Spirit { get; private set; }

        static readonly int OnId = Shader.PropertyToID("_KgExprOn");
        static readonly int MaskId = Shader.PropertyToID("_KgExprMask");
        static readonly int AtlasId = Shader.PropertyToID("_KgExprAtlas");
        static readonly int AtlasTexelId = Shader.PropertyToID("_KgExprAtlasTexel");
        static readonly int[] RectIds = { Shader.PropertyToID("_KgExprRect0"), Shader.PropertyToID("_KgExprRect1"), Shader.PropertyToID("_KgExprRect2") };
        static readonly int[] PosIds = { Shader.PropertyToID("_KgExprPos0"), Shader.PropertyToID("_KgExprPos1"), Shader.PropertyToID("_KgExprPos2") };

        public static string PresetPath => Application.isEditor
            ? Path.Combine(Application.dataPath, "Kagura/Experiments/HiFiIdle/Presets/hifi_idle_expression_preset.json")
            : Path.Combine(Application.persistentDataPath, "hifi_idle_expression_preset.json");

        bool _subscribed;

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

        /// <summary>True once Data, Blink and Spirit all exist. A script reload in Play Mode keeps serialisable state
        /// (Data) but drops the schedulers, so every entry point re-initialises and checks this first.</summary>
        public bool Ready => Data != null && Blink != null && Spirit != null;

        public void EnsureInitialised()
        {
            // Ready only when all three exist (an interrupted init, or Play Mode without domain reload, must not leave
            // Data set with Blink / Spirit missing: that threw a NullReferenceException every frame in the Editor).
            if ((Data != null && Blink != null && Spirit != null) || atlasJson == null) return;
            var data = JsonUtility.FromJson<ExprAtlasData>(atlasJson.text);
            if (data == null || data.blinkSpec == null || data.spirit == null) { Debug.LogWarning("[KAGURA][HiFiIdle] expression atlas JSON incomplete; expressions off."); return; }
            if (usePreset) LoadPreset();
            var blink = new BlinkScheduler(data.blinkSpec, seed != 0 ? seed : Environment.TickCount);
            var spirit = new SpiritPlayer(data.spirit);
            spirit.Started += () => { blink.Suspend(); Changed?.Invoke(); };
            spirit.Finished += () => { blink.ResumeAfterExpression(settings); Changed?.Invoke(); };
            blink.SetEnabled(settings.naturalBlink, settings);
            Blink = blink; Spirit = spirit; Data = data;
        }

        /// <summary>Advance with the idle's scaled dt (pause / time scale apply), before the body simulation.</summary>
        public void Step(float dt)
        {
            EnsureInitialised();
            if (!Ready) return;
            Spirit.Tick(dt, settings.spiritPlaybackSpeed);
            if (Spirit.Current == SpiritPlayer.State.Idle) Blink.Tick(dt, settings);

            var sim = controller != null ? controller.Simulation : null;
            if (sim != null)
            {
                bool active = Spirit.Current != SpiritPlayer.State.Idle;
                float t = Spirit.ElapsedMs;
                sim.ExtraHead = active && settings.headMotion ? new Vector2(0f, SpiritMotion.HeadY(t) * settings.headMotionAmplitude) : Vector2.zero;
                sim.ExtraShoulder = active && settings.shoulderMotion ? new Vector2(0f, SpiritMotion.ShoulderY(t) * settings.shoulderMotionAmplitude) : Vector2.zero;
            }
        }

        // ---- commands (panel / tests) ---------------------------------------------------------------
        public void PlaySpirit() { EnsureInitialised(); if (!Ready) return; Spirit.Play(); Changed?.Invoke(); }
        public void StopSpirit() { EnsureInitialised(); if (!Ready) return; Spirit.Stop(); Changed?.Invoke(); }
        public void TogglePauseSpirit() { EnsureInitialised(); if (!Ready) return; Spirit.TogglePause(); Changed?.Invoke(); }
        public void SeekSpirit(int frame) { EnsureInitialised(); if (!Ready) return; Spirit.Seek(frame); Changed?.Invoke(); }
        public void StepSpirit(int delta) { EnsureInitialised(); if (!Ready) return; Spirit.Seek(Spirit.CurrentFrame + delta); Changed?.Invoke(); }

        public void BlinkNow()
        {
            EnsureInitialised(); if (!Ready) return;
            if (Spirit.Current != SpiritPlayer.State.Idle) return; // v005 owns the eyes
            Blink.BlinkNow(settings);
            Changed?.Invoke();
        }

        public void SetNaturalBlink(bool on)
        {
            settings.naturalBlink = on;
            EnsureInitialised(); if (!Ready) { Changed?.Invoke(); return; }
            if (Spirit.Current == SpiritPlayer.State.Idle) Blink.SetEnabled(on, settings);
            else if (!on) Blink.SetEnabled(false, settings);
            Changed?.Invoke();
        }

        /// <summary>Back to the saved expression preset (or defaults). Never starts v005.</summary>
        public void ResetExpression()
        {
            EnsureInitialised(); if (!Ready) return;
            Spirit.Stop();
            settings = new ExpressionSettings();
            if (usePreset) LoadPreset();
            Blink.SetEnabled(false, settings);
            Blink.SetEnabled(settings.naturalBlink, settings);
            showExpressions = true;
            Changed?.Invoke();
        }

        public void SavePreset()
        {
            var dir = Path.GetDirectoryName(PresetPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(PresetPath, JsonUtility.ToJson(settings, true));
            Debug.Log("[KAGURA][HiFiIdle] Expression preset saved: " + PresetPath);
        }

        /// <summary>Loads the expression preset over the defaults (missing fields keep their defaults). Never starts v005.</summary>
        public bool LoadPreset()
        {
            if (!File.Exists(PresetPath)) return false;
            try
            {
                var s = new ExpressionSettings();
                JsonUtility.FromJsonOverwrite(File.ReadAllText(PresetPath), s);
                settings = s;
                if (Ready && Spirit.Current == SpiritPlayer.State.Idle) { Blink.SetEnabled(false, settings); Blink.SetEnabled(settings.naturalBlink, settings); }
                Changed?.Invoke();
                return true;
            }
            catch (Exception e) { Debug.LogWarning("[KAGURA][HiFiIdle] Expression preset unreadable: " + e.Message); return false; }
        }

        public void NotifyChanged() => Changed?.Invoke();

        // ---- rendering ----------------------------------------------------------------------------
        /// <summary>Current set and frame, or null when the face shows the original F01.</summary>
        ExprSet _forceSet; int _forceFrame = -1;

        /// <summary>Review / test override: show one frame of a set regardless of timing (null clears).</summary>
        public void ForceFrame(ExprSet set, int frame) { _forceSet = set; _forceFrame = frame; }
        public void ClearForce() { _forceSet = null; _forceFrame = -1; }

        public bool TryGetActiveFrame(out ExprSet set, out int frame)
        {
            set = null; frame = -1;
            if (!Ready) return false;
            if (_forceSet != null && _forceFrame >= 0) { set = _forceSet; frame = _forceFrame; return true; }
            if (Spirit.Current != SpiritPlayer.State.Idle) { set = Data.spirit; frame = Spirit.CurrentFrame; return true; }
            var name = Blink.CurrentStateName();
            if (name == null) return false;
            set = Data.blink; frame = Data.blink.FrameIndex(name);
            return frame >= 0;
        }

        public string StatusText()
        {
            EnsureInitialised();
            if (!Ready) return "expression data missing";
            string blink = !settings.naturalBlink ? "natural blink off" :
                Blink.Current == BlinkScheduler.State.Blinking ? $"blinking {settings.blinkSpeed} {Blink.BlinkElapsedMs:0}/{Blink.ActiveTotalMs} ms" :
                Blink.Current == BlinkScheduler.State.Waiting ? $"next blink in {Blink.TimerRemaining:0.0} s ({settings.blinkSpeed})" :
                Blink.Current == BlinkScheduler.State.Suspended ? "blink suspended" : "blink off";
            if (Spirit.Current == SpiritPlayer.State.Idle) return "Idle (F01) | " + blink;
            int f = Spirit.CurrentFrame;
            return $"v005 {(Spirit.Current == SpiritPlayer.State.Paused ? "PAUSED" : "playing")} frame {f + 1}/{Spirit.FrameCount} " +
                   $"{Spirit.ElapsedMs:0}/{Spirit.TotalMs} ms [{Data.spirit.frames[f].name}] | {blink}";
        }

        /// <summary>Writes the expression shader inputs into a renderer's property block.</summary>
        public void WriteBlock(MaterialPropertyBlock mpb, bool allow)
        {
            if (Data == null || atlas == null) { mpb.SetFloat(OnId, 0f); return; }
            mpb.SetTexture(AtlasId, atlas);
            mpb.SetVector(AtlasTexelId, new Vector4(1f / atlas.width, 1f / atlas.height, atlas.width, atlas.height));
            if (!allow || !showExpressions || !TryGetActiveFrame(out var set, out int frame))
            {
                mpb.SetTexture(MaskId, blinkMask != null ? blinkMask : Texture2D.blackTexture);
                mpb.SetFloat(OnId, 0f);
                return;
            }
            mpb.SetTexture(MaskId, set == Data.spirit ? spiritMask : blinkMask);
            mpb.SetFloat(OnId, 1f);
            for (int c = 0; c < 3; c++)
            {
                if (c < set.channels.Length)
                {
                    var r = set.channels[c].rect;
                    var p = set.frames[frame].atlasPos[c];
                    mpb.SetVector(RectIds[c], new Vector4(r.x, r.y, r.width, r.height));
                    mpb.SetVector(PosIds[c], new Vector4(p.x, p.y, 1f, 0f));
                }
                else
                {
                    mpb.SetVector(RectIds[c], Vector4.zero);
                    mpb.SetVector(PosIds[c], Vector4.zero);
                }
            }
        }
    }
}
