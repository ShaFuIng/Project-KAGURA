using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// Live tuning panel (IMGUI, right side). Keys: Space pause/resume, R reset, H hide panel, L eight-shape lineup,
    /// 0/1/2/3 = no wind / breeze / strong / head wind, V = switch round 1 / round 2 look (keeps the current wind). Every slider shows its value and has a ↺ (back to default).
    /// Labels are English first so they stay readable if the editor font lacks CJK glyphs.
    /// </summary>
    [DefaultExecutionOrder(70)]
    public sealed class ParticleArtLabPanel : MonoBehaviour
    {
        public SakuraPetalField field;
        public bool showPanel = true;
        public string zoneLabel = "E torii v005";

        static readonly SakuraLabSettings Defaults = new SakuraLabSettings();
        Vector2 _scroll;
        string _status = "";
        float _fps, _fpsAcc; int _fpsN;
        GUIStyle _small, _title;

        public static string UserPresetPath => Path.Combine(Application.dataPath, "Kagura/Experiments/ParticleArtLab/Presets/sakura_lab_user.json");

        void Update()
        {
            _fpsAcc += Time.unscaledDeltaTime; _fpsN++;
            if (_fpsAcc >= 0.5f) { _fps = _fpsN / _fpsAcc; _fpsAcc = 0f; _fpsN = 0; }
            var kb = Keyboard.current;
            if (kb == null || field == null || Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active) return;
            if (kb.spaceKey.wasPressedThisFrame) field.paused = !field.paused;
            if (kb.rKey.wasPressedThisFrame) field.ResetField();
            if (kb.hKey.wasPressedThisFrame) showPanel = !showPanel;
            if (kb.lKey.wasPressedThisFrame) field.ShowLineup();
            if (kb.digit0Key.wasPressedThisFrame) Wind(0f, 0f);
            if (kb.digit1Key.wasPressedThisFrame) Wind(-65f, 0.35f);
            if (kb.digit2Key.wasPressedThisFrame) Wind(-150f, 0.6f);
            if (kb.digit3Key.wasPressedThisFrame) Wind(65f, 0.35f);
            if (kb.vKey.wasPressedThisFrame) ApplyLook(!field.settings.IsRound1Like ? SakuraLabSettings.Round1() : new SakuraLabSettings());
        }

        /// <summary>Switches to a look preset, keeping the current wind so the comparison is like for like.</summary>
        void ApplyLook(SakuraLabSettings look)
        {
            look.wind = field.settings.wind.Clone();
            field.settings = look;
            field.ApplySorting();
            field.ResetField();
            _status = look.IsRound1Like ? "round 1 look (3 anchors, mid only)" : "round 2 look (canopy + ambient + near)";
        }

        void Wind(float speed, float gust) { field.settings.wind.speed = speed; field.settings.wind.gust = gust; }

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
            float w = 360f;
            GUILayout.BeginArea(new Rect(Screen.width - w - 10, 10, w, Screen.height - 20), GUI.skin.box);
            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label($"<b>Particle Art Lab · ENV-01 Sakura</b>  ({zoneLabel})", _title);
            GUILayout.Label($"alive {field.AliveCount} (far {field.AliveInLayer(SakuraPetalField.Far)} · mid {field.AliveInLayer(SakuraPetalField.Mid)} · near {field.AliveInLayer(SakuraPetalField.Near)}) · t {field.SimTime:0.0}s\n" +
                            $"emitted {field.EmittedTotal} (tree {field.EmittedTree} · ambient {field.EmittedAmbient} · near {field.EmittedNear}) · landed {field.LandedTotal}\n" +
                            $"{_fps:0} fps · step {field.LastStepMs:0.00} ms · 1 px = {ParticleArtLabPaths.WorldPerScreenPx(field.cam != null ? field.cam.orthographicSize : 1.53f, Screen.height):0.00000} u @{Screen.height}p", _small);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(field.paused ? "▶ Resume (Space)" : "❚❚ Pause (Space)")) field.paused = !field.paused;
            if (GUILayout.Button("Reset (R)")) field.ResetField();
            if (GUILayout.Button("Hide (H)")) showPanel = false;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("All defaults 預設")) { field.settings = Defaults.Clone(); field.ApplySorting(); field.ResetField(); _status = "defaults restored"; }
            if (GUILayout.Button("Lineup 8 (L)")) field.ShowLineup();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Round 1 look 第一輪 (V)")) ApplyLook(SakuraLabSettings.Round1());
            if (GUILayout.Button("Round 2 look 第二輪 (V)")) ApplyLook(new SakuraLabSettings());
            GUILayout.EndHorizontal();

            bool en = GUILayout.Toggle(s.enabled, " Sakura on 櫻花開關");
            if (en != s.enabled) { s.enabled = en; if (!en) field.ResetFieldNoPrewarm(); }

            GUILayout.Space(4);
            s.displayPx = Mathf.Round(Slider("Display size 尺寸", s.displayPx, 8f, 32f, Defaults.displayPx, "0", " px"));
            GUILayout.BeginHorizontal();
            foreach (var px in new[] { 8f, 16f, 24f }) if (GUILayout.Button($"{px:0} px")) s.displayPx = px;
            GUILayout.EndHorizontal();
            int mode = GUILayout.SelectionGrid(s.emitMode, new[] { "3 anchors 三點", "Canopy 樹冠範圍" }, 2);
            if (mode != s.emitMode) { s.emitMode = mode; field.ResetField(); }
            s.emitRate = Slider("Tree rate 樹上發射頻率", s.emitRate, 0f, 10f, Defaults.emitRate, "0.0", " /s");
            s.emitJitter = Slider("Emit range 發射範圍 ±", s.emitJitter, 0f, 80f, Defaults.emitJitter, "0", " px");

            GUILayout.Space(4);
            GUILayout.Label("<b>Layers 景深層</b> (ambient = whole frame, per zone 每區可調)", _small);
            s.ambientRate = Slider("Ambient rate 環境層頻率", s.ambientRate, 0f, 6f, Defaults.ambientRate, "0.0", " /s");
            s.ambientFarShare = Slider("Ambient far share 遠景比例", s.ambientFarShare, 0f, 1f, Defaults.ambientFarShare, "0.00");
            s.nearRate = Slider("Near rate 近景頻率", s.nearRate, 0f, 2f, Defaults.nearRate, "0.00", " /s");
            s.farPx = Mathf.Round(Slider("Far size 遠景尺寸", s.farPx, 4f, 32f, Defaults.farPx, "0", " px"));
            s.nearPx = Mathf.Round(Slider("Near size 近景尺寸", s.nearPx, 8f, 48f, Defaults.nearPx, "0", " px"));
            s.farSpeed = Slider("Far speed 遠景速度 ×", s.farSpeed, 0.1f, 2f, Defaults.farSpeed, "0.00");
            s.nearSpeed = Slider("Near speed 近景速度 ×", s.nearSpeed, 0.5f, 4f, Defaults.nearSpeed, "0.00");
            s.farAlpha = Slider("Far opacity 遠景透明度", s.farAlpha, 0f, 1f, Defaults.farAlpha, "0.00");
            s.nightTint = Slider("Night tint 夜間乘色", s.nightTint, 0.5f, 1f, Defaults.nightTint, "0.00");
            s.farTint = Slider("Far tint 遠景再壓暗", s.farTint, 0.5f, 1f, Defaults.farTint, "0.00");
            s.fadeIn = Slider("Fade-in 出生淡入", s.fadeIn, 0f, 2f, Defaults.fadeIn, "0.00", " s");
            s.groundBand = Slider("Ground band 落地深度帶 ±", s.groundBand, 0f, 40f, Defaults.groundBand, "0", " px");

            GUILayout.Space(4);
            GUILayout.Label("<b>Wind 風</b>  (negative = left 向左)", _small);
            s.wind.speed = Slider("Wind speed 風速", s.wind.speed, -200f, 200f, Defaults.wind.speed, "0", " px/s");
            s.wind.gust = Slider("Gust 陣風", s.wind.gust, 0f, 1f, Defaults.wind.gust, "0.00");
            s.wind.gustPeriod = Slider("Gust period 陣風週期", s.wind.gustPeriod, 2f, 8f, Defaults.wind.gustPeriod, "0.0", " s");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("None 0")) Wind(0f, 0f);
            if (GUILayout.Button("Breeze 1")) Wind(-65f, 0.35f);
            if (GUILayout.Button("Strong 2")) Wind(-150f, 0.6f);
            if (GUILayout.Button("Head 3")) Wind(65f, 0.35f);
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.Label("<b>Motion 動態</b>", _small);
            s.fallMin = Slider("Fall min 下落最小", s.fallMin, 5f, 300f, Defaults.fallMin, "0", " px/s");
            s.fallMax = Slider("Fall max 下落最大", s.fallMax, 5f, 300f, Defaults.fallMax, "0", " px/s");
            s.rotSpeed = Slider("Rotation 旋轉 ±", s.rotSpeed, 0f, 360f, Defaults.rotSpeed, "0", " °/s");
            s.drift = Slider("Drift 飄移幅度", s.drift, 0f, 60f, Defaults.drift, "0", " px");
            s.flip = Slider("Flip 翻轉強度", s.flip, 0f, 1f, Defaults.flip, "0.00");
            s.opacity = Slider("Opacity 透明度", s.opacity, 0f, 1f, Defaults.opacity, "0.00");
            s.groundFade = Slider("Ground fade 落地淡出", s.groundFade, 0f, 2f, Defaults.groundFade, "0.00", " s");

            GUILayout.Space(4);
            GUILayout.Label($"<b>Shape 造型</b>: {(s.shape < 0 ? "random of 8 八款隨機" : $"only {s.shape + 1:00}")}", _small);
            var names = new[] { "Rnd", "01", "02", "03", "04", "05", "06", "07", "08" };
            int sel = GUILayout.SelectionGrid(s.shape + 1, names, 9);
            if (sel - 1 != s.shape) { s.shape = sel - 1; field.ResetField(); }
            bool behind = GUILayout.Toggle(s.behindCharacter, " Behind character 在角色後方");
            if (behind != s.behindCharacter) { s.behindCharacter = behind; field.ApplySorting(); }
            field.prewarmSeconds = Slider("Prewarm on reset 重設預熱", field.prewarmSeconds, 0f, 30f, 20f, "0", " s");

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save preset")) Save();
            if (GUILayout.Button("Load preset")) Load();
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_status)) GUILayout.Label(_status, _small);
            GUILayout.Label("Units: motion = zone E art px (1632×918); size = screen px @1080p.\n" +
                            "Keys: Space R H L V · 0 none 1 breeze 2 strong 3 head wind · A/D move character", _small);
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
                field.settings = SakuraLabSettings.FromJson(File.ReadAllText(UserPresetPath));
                field.ApplySorting();
                field.ResetField();
                _status = "loaded " + UserPresetPath;
            }
            catch (Exception e) { _status = "load failed: " + e.Message; }
        }
    }
}
