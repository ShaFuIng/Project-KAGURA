using Kagura.Experiments.HiFiIdle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Kagura.Experiments.ToriiPass
{
    /// <summary>Which idle the character plays: Portrait = the user's HiFi Idle preset (dialogue / portrait view),
    /// Field = the same preset scaled up so it reads at the small side-scrolling size.</summary>
    public enum IdleMode { Portrait, Field }

    /// <summary>
    /// Field (side-scroll exploration) idle for the torii test (user decision 2026-12-16: body x2, hair/fur swing x2.5).
    /// Derives the field settings at runtime from whatever portrait settings the HiFiIdleController loaded (the user's
    /// preset); no preset file is ever written, and the HiFi Idle experiment stays the portrait idle.
    /// I toggles Portrait / Field (also in the ToriiPassController panel).
    ///
    /// How the simulation chains the gains (HiFiIdleSimulation.SubStepOnce / UpdatePart):
    ///   chest flex = 6 px * B * chest;  shoulders = 5.5 px * B * shoulders;  B = breath * breathAmplitude
    ///   head = 0.4 * shoulders * head  (head already follows the shoulder gain)
    ///   belt = chest flex * 0.5 * belt  (belt already follows the chest gain)
    ///   skirt waist = belt * 0.35 * skirt, skirt hem flex * skirt;  leg hips = skirt waist * legs
    ///   sleeves / hair / tails / tassels: base = parent motion, flex * group;  sway = 2 px * bodySway by height
    /// So breathAmplitude is left alone (it would multiply every breathing part and the gain would compound), and only
    /// the first link of each chain gets the body gain.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class ToriiFieldIdle : MonoBehaviour
    {
        /// <summary>Breathing rise / fall and the body sway: x2 total displacement.</summary>
        public const float BodyGain = 2f;
        /// <summary>Hair, tails, sleeves: x2.5 on their swing. Their base follows the x2 body, so the measured total
        /// (ToriiPassMotionScaleTests, p95) is hair 2.40x, tails 2.45x, sleeves 2.52x.</summary>
        public const float HairGain = 2.5f, TailsGain = 2.5f, SleevesGain = 2.5f;
        /// <summary>Skirt multiplier scales both the waist (on top of the x2 belt) and the hem: 2 x 1.25 = 2.5 waist.</summary>
        public const float SkirtGain = 1.25f;
        /// <summary>Hips follow the skirt waist (x2.5); 0.8 brings them back to the body's x2. Boots/umbrella tip stay planted by the mask.</summary>
        public const float LegsGain = 0.8f;
        public const float TasselGain = 2f, TalismanGain = 1.5f;

        public HiFiIdleController controller;
        [SerializeField] IdleMode mode = IdleMode.Field;
        public bool toggleKey = true;

        IdleSettings _portrait;
        bool _captured;

        /// <summary>The portrait settings the controller had loaded (user preset) when this component started.</summary>
        public IdleSettings PortraitSettings { get { Capture(); return _portrait; } }

        public IdleMode Mode
        {
            get => mode;
            set { mode = value; if (Application.isPlaying) Apply(); } // edit time (scene builder): only the serialized mode
        }

        void Awake() => Apply();

        void Update()
        {
            var kb = Keyboard.current;
            if (toggleKey && kb != null && kb.iKey.wasPressedThisFrame) Toggle();
        }

        public void Toggle() => Mode = mode == IdleMode.Field ? IdleMode.Portrait : IdleMode.Field;

        void Capture()
        {
            if (_captured || controller == null) return;
            controller.EnsureInitialised(); // loads the user preset
            _portrait = controller.settings;
            _captured = true;
        }

        /// <summary>Writes the settings of the current mode into the controller (keeps the breath phase and springs).</summary>
        public void Apply()
        {
            if (controller == null) return;
            Capture();
            controller.settings = mode == IdleMode.Field ? MakeField(_portrait) : _portrait;
            controller.NotifyChanged();
        }

        /// <summary>Field preset from the portrait preset. Never written to disk.</summary>
        public static IdleSettings MakeField(IdleSettings portrait)
        {
            var f = portrait;
            f.chest = portrait.chest * BodyGain;
            f.shoulders = portrait.shoulders * BodyGain;
            f.head = portrait.head;          // inherits x2 from the shoulders
            f.belt = portrait.belt;          // inherits x2 from the chest
            f.bodySway = portrait.bodySway * BodyGain;
            f.hair = portrait.hair * HairGain;
            f.tails = portrait.tails * TailsGain;
            f.sleeves = portrait.sleeves * SleevesGain;
            f.skirt = portrait.skirt * SkirtGain;
            f.legs = portrait.legs * LegsGain;
            f.apron = portrait.apron;
            f.tassels = portrait.tassels * TasselGain;
            f.talismans = portrait.talismans * TalismanGain;
            // breathBpm, breathAmplitude, wind, gust, inertia, loopSync, breathVariation unchanged.
            return f;
        }
    }
}
