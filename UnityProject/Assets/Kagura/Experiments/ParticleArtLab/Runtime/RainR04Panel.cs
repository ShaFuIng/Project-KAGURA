using UnityEngine;
using UnityEngine.InputSystem;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// Zone D rain with the APPROVED R03 rates and R04 impact splashes (IMGUI, top centre). Keys: 5 none / 6 light 40% /
    /// 7 medium 55% / 8 heavy 70%, 4 R04 impact splashes on / off, Space pause, R reset, 9 leaves shown / hidden (they keep
    /// simulating), J hide this panel. Wind presets stay on the leaf panel (0-3).
    /// This panel is the scene's only clock and transport: with driveClock it steps the leaves and the rain with the same dt
    /// in one Update, Space pauses both, R restarts both at the same prewarmed state (it does not clear the screen; the
    /// prewarm is the scene's prewarmSeconds). The leaf panel's pause / reset buttons call into here.
    /// R01 fallback: open ParticleArtLab_D_Rain_R01.unity. The approved R07 rain (R06-C streaks, paired walkway splashes, R04
    /// impacts, R05 drips / ripples) is ParticleArtLab_D_Rain_R07.unity; Q shows / hides the drips and ripples there (drawing only,
    /// they keep simulating). ParticleArtLab_D_Rain_R05.unity is kept as the historical R05 review scene.
    /// </summary>
    [DefaultExecutionOrder(63)]
    public sealed class RainR04Panel : MonoBehaviour
    {
        public RainFieldR04 rain;
        public LeafField leaves;
        public bool showPanel = true, keys = true, leavesVisible = true;
        GUIStyle _small;

        [Tooltip("Step leaves and rain here with one dt (their own Update stepping is switched off).")] public bool driveClock = true;
        public bool Paused { get; private set; }

        void Start()
        {
            if (leaves != null) leaves.SetRenderersEnabled(leavesVisible);
            if (driveClock) { if (leaves != null) leaves.autoStep = false; if (rain != null) rain.autoStep = false; }
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (keys && kb != null && rain != null && !Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active)
            {
                if (kb.digit5Key.wasPressedThisFrame) rain.ApplyRate(-1);
                if (kb.digit6Key.wasPressedThisFrame) rain.ApplyRate(0);
                if (kb.digit7Key.wasPressedThisFrame) rain.ApplyRate(1);
                if (kb.digit8Key.wasPressedThisFrame) rain.ApplyRate(2);
                if (kb.digit4Key.wasPressedThisFrame) rain.impacts = !rain.impacts;
                if (kb.spaceKey.wasPressedThisFrame) TogglePause();
                if (kb.rKey.wasPressedThisFrame) ResetAll();
                if (kb.digit9Key.wasPressedThisFrame) SetLeaves(!leavesVisible);
                if (kb.jKey.wasPressedThisFrame) showPanel = !showPanel;
                if (kb.qKey.wasPressedThisFrame && rain.r05Water) rain.r05Visible = !rain.r05Visible;
            }
            if (driveClock && !Paused) StepBoth(Mathf.Min(Time.deltaTime, 0.1f));
        }

        /// <summary>One shared step: leaves first (they own the wind), then rain reading that wind.</summary>
        public void StepBoth(float dt)
        {
            if (leaves != null) leaves.Step(dt);
            // leaf lineup (L) is a diagnostic still frame: the leaf clock stops there, so the rain clock stops with it
            if (rain != null && !LeafLineup) rain.Step(dt);
        }

        /// <summary>True while the leaf panel shows the 8x3 lineup (diagnostic): both clocks are frozen; L or R leaves it and
        /// restarts both together.</summary>
        public bool LeafLineup => leaves != null && leaves.LineupMode;

        /// <summary>Space: pauses / resumes leaves and rain together.</summary>
        public void TogglePause() => SetPaused(!Paused);
        public void SetPaused(bool p)
        {
            Paused = p;
            if (leaves != null) leaves.paused = p;
            if (rain != null) rain.paused = p;
        }

        /// <summary>R: rain and leaves restart together at the same prewarmed state (same prewarm, same wind clock).
        /// This is not a "clear": after it the scene shows prewarmSeconds of rain and leaves already in the air.</summary>
        /// <param name="restoreAtlas">true for R / Reset (back to the scene's leaf atlas); false when the leaf panel rebuilds the
        /// leaves after a settings change (All defaults, shape, 04 / 07, Leaves on, Load preset, leaving the lineup): the rain
        /// restarts with them so both clocks stay equal, and the atlas and settings the user just chose are kept.</param>
        public void ResetAll(bool restoreAtlas = true)
        {
            if (leaves != null && rain != null) rain.prewarmSeconds = leaves.prewarmSeconds; // one prewarm for both (20 s unless the leaf panel slider moved)
            if (leaves != null) leaves.ResetField();
            if (rain != null) rain.ResetField();
            if (!restoreAtlas) return;
            var lp = leaves != null ? leaves.GetComponent<LeafLabPanel>() : null;
            if (lp != null) lp.RestoreDefaultAtlas();
        }

        /// <summary>The three ways to stop, kept apart: "none" (5) stops emission and lets the drops already in the air
        /// finish (Draining), leaves hidden (9) keeps simulating, R is the full reset.</summary>
        public bool Draining => rain != null && rain.rate < 0 && rain.AliveDrops + rain.AliveSplashes + rain.AliveHits + rain.AliveBeads > 0;

        public void SetLeaves(bool on) { leavesVisible = on; if (leaves != null) leaves.SetRenderersEnabled(on); }

        void OnGUI()
        {
            if (Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active) return;
            if (rain == null) return;
            if (_small == null) _small = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
            if (!showPanel) { if (GUI.Button(new Rect(Screen.width * 0.5f - 50, 10, 100, 22), "Rain (J)")) showPanel = true; return; }
            float pw = 340f;
            GUILayout.BeginArea(new Rect(Screen.width * 0.5f - pw * 0.5f, 10, pw, rain.r05Water ? 290 : 230), GUI.skin.box);
            string title = rain.r07 ? "R07 rain (approved): R06-C streaks + paired splashes + R04 impacts + R05 drips" : "R03 rates + R04 impacts (approved)";
            string level = rain.rate < 0 ? (Draining ? "none (emission off, drops in the air finishing)" : "none") : RainFieldR04.RateNames[rain.rate];
            GUILayout.Label($"T06 Rain · zone D · {title} · {level}");
            if (LeafLineup) GUILayout.Label("LEAF LINEUP (diagnostic): rain and leaves frozen · L or R leaves it and restarts both", _small);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("None")) rain.ApplyRate(-1);
            if (GUILayout.Button("Light 40")) rain.ApplyRate(0);
            if (GUILayout.Button("Medium 55")) rain.ApplyRate(1);
            if (GUILayout.Button("Heavy 70")) rain.ApplyRate(2);
            if (GUILayout.Button("Reset")) ResetAll();
            if (GUILayout.Button(Paused ? "Resume" : "Pause")) TogglePause();
            GUILayout.EndHorizontal();
            rain.impacts = GUILayout.Toggle(rain.impacts, " R04 impact splashes (roof tiles, lantern caps, steps, plinths)");
            if (rain.r05Water)
            {
                GUILayout.Label(rain.r07 ? "Eave drips, canopy drips, basin ripples (part of approved R07)" : "R05 historical review scene: eave drips, canopy drips, basin ripples (superseded by R07)", _small);
                rain.r05Visible = GUILayout.Toggle(rain.r05Visible, $" R05 drips + ripples shown (Q) · alive {rain.AliveBeads}");
            }
            bool lv = GUILayout.Toggle(leavesVisible, " ENV-02 leaves shown (they keep simulating when hidden)");
            if (lv != leavesVisible) SetLeaves(lv);
            var w = leaves != null ? leaves.Wind : null;
            GUILayout.Label($"Wind {(w != null ? w.speed : 0f):0} px/s gust {(w != null ? w.gust : 0f):0.00} (leaf panel 0-3) · drops {rain.AliveDrops} · splashes {rain.AliveSplashes} · impacts {rain.AliveHits} · t {rain.SimTime:0.0} s", _small);
            string splash = rain.r07
                ? $"Walkway splash: R03-B 4 frames, life 0.26 s, p 0.5, drawn only with its streak · size x{RainFieldR04.R07SplashSize[rain.streakProfile]:0.00} alpha x{RainFieldR04.R07SplashAlpha[rain.streakProfile]:0.00} · streaks kept {RainFieldR04.R07StreakKeep[rain.streakProfile] * 100f:0}%"
                : "Splash: R03-B 4 frames, max 14x8, life 0.26 s, p 0.5 (settings.splashLife is the R01 value and is not used here)";
            GUILayout.Label("Keys: 5 none · 6 7 8 light / medium / heavy · 4 impacts" + (rain.r05Water ? " · Q drips / ripples" : "") + " · Space pause · R reset (prewarmed restart) · 9 leaves · J hide\n" + splash + "\nR01 fallback: ParticleArtLab_D_Rain_R01 · formal rain: ParticleArtLab_D_Rain_R07", _small);
            GUILayout.EndArea();
        }
    }
}
