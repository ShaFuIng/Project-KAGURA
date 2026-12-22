using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// Live tuning panel for the ENV-02 leaf field (IMGUI, right side). Keys: Space pause, R reset (both via the rain panel when one is linked), B leaf atlas v001 / v002 / v003, H hide, L lineup
    /// (8 shapes x 3 sizes), G manual gust, 0/1/2/3 = no wind / breeze / gusty / head wind.
    /// When the leaf field shares a sakura field's wind, the wind controls here edit that shared wind.
    /// </summary>
    [DefaultExecutionOrder(71)]
    public sealed class LeafLabPanel : MonoBehaviour
    {
        public LeafField field;
        public bool showPanel = true;
        public string zoneLabel = "stand-alone test";

        static readonly LeafLabSettings Defaults = new LeafLabSettings();
        Vector2 _scroll;
        string _status = "";
        float _fps, _fpsAcc; int _fpsN;
        GUIStyle _small, _title;

        public static string UserPresetPath => Path.Combine(Application.dataPath, "Kagura/Experiments/ParticleArtLab/Presets/leaf_lab_user.json");

        void Update()
        {
            _fpsAcc += Time.unscaledDeltaTime; _fpsN++;
            if (_fpsAcc >= 0.5f) { _fps = _fpsN / _fpsAcc; _fpsAcc = 0f; _fpsN = 0; }
            var kb = Keyboard.current;
            if (kb == null || field == null || Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active) return;
            if (transport == null && kb.spaceKey.wasPressedThisFrame) PressPause();
            if (transport == null && kb.rKey.wasPressedThisFrame) PressReset();
            if (kb.hKey.wasPressedThisFrame) showPanel = !showPanel;
            if (kb.lKey.wasPressedThisFrame) PressLineup();
            if (kb.gKey.wasPressedThisFrame) field.TriggerGust();
            if (kb.digit0Key.wasPressedThisFrame) Wind(0f, 0f);
            if (kb.digit1Key.wasPressedThisFrame) Wind(-65f, 0.35f);
            if (kb.digit2Key.wasPressedThisFrame) Wind(-110f, 0.9f);
            if (kb.digit3Key.wasPressedThisFrame) Wind(65f, 0.35f);
            if (kb.bKey.wasPressedThisFrame) CycleLeafSet();
        }

        /// <summary>When set (rain scene), pause and reset go through the rain panel so rain and leaves share one clock;
        /// this panel's Space / R keys are then ignored here (the rain panel handles them once).</summary>
        public RainR04Panel transport;

        /// <summary>Space / Pause button.</summary>
        public void PressPause() { if (transport != null) transport.TogglePause(); else field.paused = !field.paused; }
        /// <summary>R / Reset button: full reset = restart at the prewarmed state (20 s) with the scene default atlas; it does not clear the screen.</summary>
        public void PressReset() { if (transport != null) transport.ResetAll(); else { field.ResetField(); RestoreDefaultAtlas(); } }
        bool Paused => transport != null ? transport.Paused : field.paused;

        /// <summary>Rebuilds the leaves after a settings change. With a transport (rain scene) the rain restarts with them
        /// through the shared entry, so the two clocks stay equal; the current atlas and settings are kept. Without one
        /// (D_v001, LeafTest) only the leaves restart, as before.</summary>
        void Rebuild() { if (transport != null) transport.ResetAll(false); else field.ResetField(); }

        /// <summary>L / Lineup button. Without a transport: shows the lineup (as before; R leaves it). With one: toggles the
        /// lineup; while it shows, both clocks are frozen, and leaving it (L again or R) restarts rain and leaves together.</summary>
        public void PressLineup()
        {
            if (transport != null && field.LineupMode) { Rebuild(); _status = "lineup closed, rain and leaves restarted together"; }
            else field.ShowLineup();
        }
        /// <summary>All defaults button (wind kept).</summary>
        public void PressAllDefaults() { var keep = field.settings.wind; field.settings = Defaults.Clone(); field.settings.wind = keep; field.ApplySorting(); Rebuild(); _status = "defaults restored (wind kept)"; }
        /// <summary>Shape grid: -1 = by weight, 0..7 = only that shape.</summary>
        public void SetShape(int shape) { if (shape == field.settings.shape) return; field.settings.shape = shape; Rebuild(); }
        /// <summary>04 ginkgo / 07 three-lobed toggles.</summary>
        public void SetOptionalShapes(bool ginkgo, bool threeLobed)
        {
            var s = field.settings; if (ginkgo == s.enableGinkgo && threeLobed == s.enableThreeLobed) return;
            s.enableGinkgo = ginkgo; s.enableThreeLobed = threeLobed; Rebuild();
        }
        /// <summary>Leaves on toggle. Off: no leaves (rain scene: both restart together, leaves empty; elsewhere: leaves cleared
        /// as before). On: emission resumes on the running clock.</summary>
        public void SetLeavesEnabled(bool on)
        {
            if (on == field.settings.enabled) return;
            field.settings.enabled = on;
            if (!on) { if (transport != null) transport.ResetAll(false); else field.ResetFieldNoPrewarm(); }
        }
        /// <summary>Load preset (file) goes through here.</summary>
        public void ApplySettings(LeafLabSettings s) { field.settings = s; field.ApplySorting(); Rebuild(); }

        // ---- leaf sprite sets (key B, Editor only, runtime swap, nothing saved) ----
        /// <summary>The three leaf atlases by explicit asset path: v001 approved (fallback / historical baseline),
        /// v002 candidate (comparison only), v003 approved 2026-12-17.</summary>
        public static readonly string[] LeafSetSheets = { ParticleArtLabPaths.LeafSheetAsset, ParticleArtLabPaths.LeafV002SheetAsset, ParticleArtLabPaths.LeafV003SheetAsset };
        public static readonly string[] LeafSetLabels =
        {
            "v001 approved (fallback / historical baseline)",
            "v002 CANDIDATE (comparison only, not approved)",
            "v003 approved 2026-12-17 (ArtSource/Approved/VFX/env02_leaves_v003)",
        };
        readonly Sprite[][] _sets = new Sprite[3][];
        int _defaultSet = -2; // atlas the scene was saved with (read on first use); Reset returns to it

        /// <summary>Atlas index (0 v001, 1 v002, 2 v003) a sprite belongs to, by the GUID of its texture asset; -1 = none.</summary>
        public static int LeafSetOf(Sprite sp)
        {
#if UNITY_EDITOR
            if (sp == null || !UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sp.texture, out string guid, out long _)) return -1;
            for (int i = 0; i < LeafSetSheets.Length; i++) if (UnityEditor.AssetDatabase.AssetPathToGUID(LeafSetSheets[i]) == guid) return i;
#endif
            return -1;
        }

        /// <summary>Which atlas the leaf particle systems really draw now: every system's sprite must come from the same
        /// atlas (by texture GUID); -1 = unknown or mixed. Falls back to the serialized shapes before the systems exist.</summary>
        public int CurrentLeafSet
        {
            get
            {
                if (field == null) return -1;
                int found = -2;
                if (field.systems != null)
                    foreach (var ps in field.systems)
                    {
                        if (ps == null || ps.textureSheetAnimation.spriteCount == 0) continue;
                        int k = LeafSetOf(ps.textureSheetAnimation.GetSprite(0));
                        if (found == -2) found = k; else if (found != k) return -1;
                    }
                if (found != -2) return found;
                if (field.shapes == null) return -1;
                foreach (var sp in field.shapes) { int k = LeafSetOf(sp); if (found == -2) found = k; else if (found != k) return -1; }
                return found < 0 ? -1 : found;
            }
        }
        public int DefaultLeafSet { get { if (_defaultSet == -2) _defaultSet = CurrentLeafSet; return _defaultSet; } }
        void Start() { _ = DefaultLeafSet; }

        /// <summary>Puts back the atlas the scene was saved with (R / Reset).</summary>
        public void RestoreDefaultAtlas()
        {
            int d = DefaultLeafSet;
            if (d < 0 || CurrentLeafSet == d) return;
            var set = LoadSet(d);
            if (set != null) { field.SetShapeSprites(set); _status = "leaves: " + CurrentLeafSetLabel + " (scene default)"; }
        }
        public string CurrentLeafSetLabel { get { int i = CurrentLeafSet; return i < 0 ? "unknown leaf atlas" : LeafSetLabels[i]; } }

        Sprite[] LoadSet(int i)
        {
#if UNITY_EDITOR
            if (_sets[i] == null)
            {
                var list = new System.Collections.Generic.List<Sprite>();
                foreach (var o in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(LeafSetSheets[i])) if (o is Sprite s) list.Add(s);
                list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                if (list.Count == ParticleArtLabPaths.ShapeCount) _sets[i] = list.ToArray();
            }
#endif
            return _sets[i];
        }

        /// <summary>Key B: next atlas after the one actually shown (v001 -> v002 -> v003 -> v001); an atlas that is not
        /// imported is skipped. Returns the label of the atlas now shown.</summary>
        public string CycleLeafSet()
        {
            int cur = CurrentLeafSet;
            for (int k = 1; k <= 3; k++)
            {
                int i = ((cur < 0 ? -1 : cur) + k + 3) % 3;
                var set = LoadSet(i);
                if (set == null) continue;
                _ = DefaultLeafSet; field.SetShapeSprites(set);
                _status = "leaves: " + CurrentLeafSetLabel;
                return CurrentLeafSetLabel;
            }
            return CurrentLeafSetLabel;
        }

        void Wind(float speed, float gust) { var w = field.Wind; w.speed = speed; w.gust = gust; }

        float Slider(string label, float v, float min, float max, float def, string fmt, string unit = "")
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}  <b>{v.ToString(fmt)}</b>{unit}", _small, GUILayout.Width(250));
            if (GUILayout.Button("↺", GUILayout.Width(26))) v = def;
            GUILayout.EndHorizontal();
            return GUILayout.HorizontalSlider(v, min, max);
        }

        void OnGUI()
        {
            if (Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active) return;
            if (field == null) return;
            if (_small == null)
            {
                _small = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 12 };
                _title = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 14, fontStyle = FontStyle.Bold };
            }
            if (!showPanel)
            {
                if (GUI.Button(new Rect(Screen.width - 110, 10, 100, 24), "Panel (H)")) showPanel = true;
                return;
            }
            var s = field.settings;
            var w = field.Wind;
            float pw = 360f;
            GUILayout.BeginArea(new Rect(Screen.width - pw - 10, 10, pw, Screen.height - 20), GUI.skin.box);
            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label($"<b>Particle Art Lab · ENV-02 Leaves 落葉</b>  ({zoneLabel})", _title);
            GUILayout.Label($"leaf atlas (B): {CurrentLeafSetLabel}{(transport != null ? " · pause / reset shared with rain" : "")}", _small);
            if (field.testClusters) GUILayout.Label("<color=#ffcc66>TEST MODE 測試模式: hand-placed leaf clusters, not a zone emitter</color>", _small);
            GUILayout.Label($"alive {field.AliveCount} (far {field.AliveInLayer(LeafField.Far)} · mid {field.AliveInLayer(LeafField.Mid)} · near {field.AliveInLayer(LeafField.Near)}) · t {field.SimTime:0.0}s\n" +
                            $"emitted {field.EmittedTotal} (gust bursts {field.BurstCount}, {field.EmittedBurst} leaves) · landed {field.LandedTotal}\n" +
                            $"{_fps:0} fps · step {field.LastStepMs:0.00} ms · gust now {field.GustAt(ParticleArtLabPaths.ArtW * 0.5f):0.00}", _small);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Paused ? "▶ Resume (Space)" : "❚❚ Pause (Space)")) PressPause();
            if (GUILayout.Button("Reset (R)")) PressReset();
            if (GUILayout.Button("Hide (H)")) showPanel = false;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("All defaults 預設")) PressAllDefaults();
            if (GUILayout.Button(transport != null && field.LineupMode ? "Close lineup (L)" : "Lineup 8×3 (L)")) PressLineup();
            if (GUILayout.Button("Gust 陣風 (G)")) field.TriggerGust();
            GUILayout.EndHorizontal();

            bool en = GUILayout.Toggle(s.enabled, " Leaves on 落葉開關");
            if (en != s.enabled) SetLeavesEnabled(en);

            GUILayout.Space(4);
            GUILayout.Label("<b>Emission 發射</b>", _small);
            s.rate = Slider("Rate 每秒片數 (whole camera)", s.rate, 0f, 4f, Defaults.rate, "0.00", " /s");
            s.layerShare[0] = Mathf.Round(Slider("Far share 遠景比例", s.layerShare[0], 0f, 100f, Defaults.layerShare[0], "0"));
            s.layerShare[1] = Mathf.Round(Slider("Mid share 中景比例", s.layerShare[1], 0f, 100f, Defaults.layerShare[1], "0"));
            s.layerShare[2] = Mathf.Round(Slider("Near share 近景比例", s.layerShare[2], 0f, 100f, Defaults.layerShare[2], "0"));
            bool g = GUILayout.Toggle(s.enableGinkgo, " 04 ginkgo 銀杏 (never on the far layer)");
            bool t = GUILayout.Toggle(s.enableThreeLobed, " 07 three-lobed 三裂葉");
            if (g != s.enableGinkgo || t != s.enableThreeLobed) SetOptionalShapes(g, t);
            GUILayout.Label($"<b>Shape 葉型</b>: {(s.shape < 0 ? "by weight 依權重" : $"only {s.shape + 1:00}")}", _small);
            int sel = GUILayout.SelectionGrid(s.shape + 1, new[] { "Wgt", "01", "02", "03", "04", "05", "06", "07", "08" }, 9);
            if (sel - 1 != s.shape) SetShape(sel - 1);

            GUILayout.Space(4);
            GUILayout.Label($"<b>Wind 風</b>  ({(field.windSource != null ? "shared with sakura 與櫻花共用" : "own 獨立")}, negative = left)", _small);
            w.speed = Slider("Wind speed 風速", w.speed, -200f, 200f, -65f, "0", " px/s");
            w.gust = Slider("Gust 陣風", w.gust, 0f, 1f, 0.35f, "0.00");
            w.gustPeriod = Slider("Gust period 陣風週期", w.gustPeriod, 2f, 8f, 5f, "0.0", " s");
            s.gustPush = Slider("Gust push 陣風橫推", s.gustPush, 0f, 200f, Defaults.gustPush, "0", " px/s");
            s.gustRelease = Slider("Gust release 陣風回落", s.gustRelease, 0f, 3f, Defaults.gustRelease, "0.00", " s");
            s.driftKnee = Slider("Drift knee 橫移軟上限起點", s.driftKnee, 0f, 120f, Defaults.driftKnee, "0", " px/s");
            s.idleDrift = Slider("Calm drift 無風漂移", s.idleDrift, 0f, 60f, Defaults.idleDrift, "0", " px/s");
            s.faceFade = GUILayout.Toggle(s.faceFade, " Face fade 臉部淡出 (experiment, off)");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("None 0")) Wind(0f, 0f);
            if (GUILayout.Button("Breeze 1")) Wind(-65f, 0.35f);
            if (GUILayout.Button("Gusty 2")) Wind(-110f, 0.9f);
            if (GUILayout.Button("Head 3")) Wind(65f, 0.35f);
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.Label("<b>Motion 動態</b>", _small);
            s.fallMin = Slider("Fall min 下落最小", s.fallMin, 5f, 400f, Defaults.fallMin, "0", " px/s");
            s.fallMax = Slider("Fall max 下落最大", s.fallMax, 5f, 400f, Defaults.fallMax, "0", " px/s");
            s.swayAmp = Slider("Swing 左右擺動", s.swayAmp, 0f, 80f, Defaults.swayAmp, "0", " px");
            s.flutter = Slider("Flutter 擺盪減速", s.flutter, 0f, 1f, Defaults.flutter, "0.00");
            s.rotSpeed = Slider("Rotation 旋轉 ±", s.rotSpeed, 0f, 720f, Defaults.rotSpeed, "0", " °/s");
            s.flip = Slider("Flip 翻轉強度", s.flip, 0f, 1f, Defaults.flip, "0.00");
            s.glideGapMax = Slider("Glide gap max 滑翔間隔上限", s.glideGapMax, 0.2f, 20f, Defaults.glideGapMax, "0.0", " s");
            s.glideDurMax = Slider("Glide length max 滑翔長度上限", s.glideDurMax, 0f, 3f, Defaults.glideDurMax, "0.00", " s");
            s.glideSpeed = Slider("Glide speed 滑翔橫移", s.glideSpeed, 0f, 300f, Defaults.glideSpeed, "0", " px/s");
            s.dropFallMul = Slider("Drop 間歇下墜 ×", s.dropFallMul, 1f, 4f, Defaults.dropFallMul, "0.00");
            s.windFollow = Slider("Wind follow 受風程度", s.windFollow, 0f, 2f, Defaults.windFollow, "0.00");
            s.maxDrift = Slider("Max drift 最大橫移", s.maxDrift, 0f, 300f, Defaults.maxDrift, "0", " px/s");
            s.gustLift = Slider("Gust lift 陣風捲起", s.gustLift, 0f, 600f, Defaults.gustLift, "0", " px/s");
            s.liftMaxTime = Slider("Lift max time 單次最長上升", s.liftMaxTime, 0.1f, 5f, Defaults.liftMaxTime, "0.0", " s");
            s.liftRest = Slider("Lift rest 上升後休息", s.liftRest, 0f, 8f, Defaults.liftRest, "0.0", " s");

            GUILayout.Space(4);
            GUILayout.Label("<b>Look 外觀</b>", _small);
            s.layerPx[0] = Mathf.Round(Slider("Far size 遠景尺寸", s.layerPx[0], 4f, 48f, Defaults.layerPx[0], "0", " px"));
            s.layerPx[1] = Mathf.Round(Slider("Mid size 中景尺寸", s.layerPx[1], 4f, 48f, Defaults.layerPx[1], "0", " px"));
            s.layerPx[2] = Mathf.Round(Slider("Near size 近景尺寸", s.layerPx[2], 4f, 48f, Defaults.layerPx[2], "0", " px"));
            s.opacity = Slider("Opacity 透明度", s.opacity, 0f, 1f, Defaults.opacity, "0.00");
            s.farAlpha = Slider("Far opacity 遠景透明度", s.farAlpha, 0f, 1f, Defaults.farAlpha, "0.00");
            s.nightTint = Slider("Night tint 夜間乘色", s.nightTint, 0.5f, 1f, Defaults.nightTint, "0.00");
            s.farTint = Slider("Far tint 遠景再壓暗", s.farTint, 0.5f, 1f, Defaults.farTint, "0.00");
            s.groundStay = Slider("Ground rest 落地停留", s.groundStay, 0f, 5f, Defaults.groundStay, "0.00", " s");
            s.groundFade = Slider("Ground fade 落地淡出", s.groundFade, 0f, 3f, Defaults.groundFade, "0.00", " s");
            bool behind = GUILayout.Toggle(s.behindCharacter, " Mid behind character 中景在角色後方");
            if (behind != s.behindCharacter) { s.behindCharacter = behind; field.ApplySorting(); }
            field.prewarmSeconds = Slider("Prewarm on reset 重設預熱", field.prewarmSeconds, 0f, 30f, 20f, "0", " s");

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save preset")) Save();
            if (GUILayout.Button("Load preset")) Load();
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_status)) GUILayout.Label(_status, _small);
            GUILayout.Label("Units: motion = art px (1632×918); size = screen px @1080p.\nKeys: Space R H L G · 0 none 1 breeze 2 gusty 3 head wind · B v001 / v002 / v003 candidates (Editor)", _small);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            s.Clamp();
        }

        void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(UserPresetPath));
                File.WriteAllText(UserPresetPath, field.settings.ToJson());
                _status = "saved " + UserPresetPath;
            }
            catch (Exception e) { _status = "save failed: " + e.Message; }
        }

        void Load()
        {
            try
            {
                ApplySettings(LeafLabSettings.FromJson(File.ReadAllText(UserPresetPath)));
                _status = "loaded " + UserPresetPath;
            }
            catch (Exception e) { _status = "load failed: " + e.Message; }
        }
    }
}
