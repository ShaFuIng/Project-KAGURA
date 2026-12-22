using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Kagura.Experiments.HiFiIdle
{
    /// <summary>
    /// Runtime control panel (uGUI built from code so the scene builder stays re-runnable).
    /// Keys: H hide/show panel, Tab original ↔ animated, Space pause, R reset.
    /// Dragging in the scene while in Split mode moves the divider.
    /// </summary>
    public sealed class HiFiIdlePanel : MonoBehaviour
    {
        public HiFiIdleController controller;
        public HiFiIdleView view;
        [Tooltip("V3 expression layer; builds the Expression panel on the right when assigned.")]
        public HiFiIdleExpressionController expression;
        [Tooltip("C-lite v004 tassel layers; adds a section to the right panel when assigned.")]
        public HiFiIdleCliteController clite;

        public bool IsBuilt { get; private set; }
        public bool PanelVisible => _panelRoot != null && _panelRoot.activeSelf;
        public readonly Dictionary<string, Slider> Sliders = new Dictionary<string, Slider>();
        public readonly Dictionary<string, Toggle> Toggles = new Dictionary<string, Toggle>();
        public readonly Dictionary<string, Button> Buttons = new Dictionary<string, Button>();

        const float PanelWidth = 460f;
        Font _font;
        GameObject _panelRoot, _exprRoot;
        Text _exprStatus;
        Slider _frameSlider;
        RectTransform _divider;
        readonly List<Action> _sync = new List<Action>();
        float _y;

        void Start()
        {
            if (controller == null) controller = FindFirstObjectByType<HiFiIdleController>();
            if (view == null) view = FindFirstObjectByType<HiFiIdleView>();
            Build();
        }

        void OnDestroy()
        {
            if (controller != null) controller.Changed -= SyncFromModel;
            if (view != null) view.Changed -= SyncFromModel;
        }

        public void Build()
        {
            if (IsBuilt || controller == null || view == null) return;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            EnsureEventSystem();

            var canvasGo = new GameObject("HiFiIdle_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            var div = NewImage(canvasGo.transform, "SplitDivider", new Color(1f, 1f, 1f, 0.85f));
            _divider = div.rectTransform;
            _divider.anchorMin = new Vector2(0.5f, 0f); _divider.anchorMax = new Vector2(0.5f, 1f);
            _divider.sizeDelta = new Vector2(2f, 0f);
            var divLabel = CreateText(div.transform, "Label", "ORIGINAL  |  ANIMATED", 18, TextAnchor.UpperCenter);
            divLabel.rectTransform.anchorMin = new Vector2(0.5f, 1f); divLabel.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            divLabel.rectTransform.pivot = new Vector2(0.5f, 1f);
            divLabel.rectTransform.sizeDelta = new Vector2(320f, 30f);
            divLabel.rectTransform.anchoredPosition = new Vector2(0f, -8f);

            _panelRoot = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            _panelRoot.transform.SetParent(canvasGo.transform, false);
            _panelRoot.GetComponent<Image>().color = new Color(0.05f, 0.06f, 0.1f, 0.88f);
            var prt = (RectTransform)_panelRoot.transform;
            prt.anchorMin = new Vector2(0f, 0f); prt.anchorMax = new Vector2(0f, 1f);
            prt.pivot = new Vector2(0f, 0.5f);
            prt.sizeDelta = new Vector2(PanelWidth, 0f);
            var parent = _panelRoot.transform;
            _y = -12f;

            controller.EnsureInitialised();
            string stage = controller.RigSource.Contains("Codex") ? "Codex partmap " + (controller.RigSource.Contains("partmap_v") ? controller.RigSource.Substring(controller.RigSource.IndexOf("partmap_v") + 8, 4) : "") : "stage A template";
            Header(parent, "EXP-HIFI-IDLE  hi-res idle", 22);
            Note(parent, "Mask: " + stage);
            Note(parent, "H hide · Tab original/anim · Space pause · R reset");

            Section(parent, "Compare");
            ButtonRow(parent, ("Animated", () => view.Mode = CompareMode.Animated), ("Original", () => view.Mode = CompareMode.Original), ("Split", () => view.Mode = CompareMode.Split));
            ButtonRow(parent, ("Onion 50%", () => view.Mode = CompareMode.Onion), ("Motion heat", () => view.Mode = CompareMode.MotionHeat), ("Regions", () => view.Mode = CompareMode.Regions));
            SliderRow(parent, "Split", 0f, 1f, () => view.Split01, v => view.Split01 = v, "0.00");

            Section(parent, "Breath");
            SliderRow(parent, "Speed (bpm)", 6f, 30f, () => controller.settings.breathBpm, v => controller.BreathBpm = v, "0.0");
            SliderRow(parent, "Amplitude", 0f, 3f, () => controller.settings.breathAmplitude, v => { controller.settings.breathAmplitude = v; controller.NotifyChanged(); });

            SliderRow(parent, "Variation", 0f, 0.3f, () => controller.settings.breathVariation, v => { controller.settings.breathVariation = v; controller.NotifyChanged(); });
            SliderRow(parent, "Body sway", 0f, 3f, () => controller.settings.bodySway, v => { controller.settings.bodySway = v; controller.NotifyChanged(); });

            Section(parent, "Air");
            SliderRow(parent, "Wind", 0f, 2f, () => controller.settings.wind, v => { controller.settings.wind = v; controller.NotifyChanged(); });
            SliderRow(parent, "Gust", 0f, 1f, () => controller.settings.gust, v => { controller.settings.gust = v; controller.NotifyChanged(); });
            SliderRow(parent, "Inertia", 0.25f, 2f, () => controller.settings.inertia, v => { controller.settings.inertia = v; controller.NotifyChanged(); });

            Section(parent, "Part amplitude");
            PartRow(parent, "Chest", () => controller.settings.chest, v => controller.settings.chest = v);
            PartRow(parent, "Shoulders", () => controller.settings.shoulders, v => controller.settings.shoulders = v);
            PartRow(parent, "Head", () => controller.settings.head, v => controller.settings.head = v);
            PartRow(parent, "Belt", () => controller.settings.belt, v => controller.settings.belt = v);
            PartRow(parent, "Apron", () => controller.settings.apron, v => controller.settings.apron = v);
            PartRow(parent, "Skirt", () => controller.settings.skirt, v => controller.settings.skirt = v);
            PartRow(parent, "Legs", () => controller.settings.legs, v => controller.settings.legs = v);
            PartRow(parent, "Sleeves", () => controller.settings.sleeves, v => controller.settings.sleeves = v);
            PartRow(parent, "Hair", () => controller.settings.hair, v => controller.settings.hair = v);
            PartRow(parent, "Tails", () => controller.settings.tails, v => controller.settings.tails = v);
            PartRow(parent, "Tassels", () => controller.settings.tassels, v => controller.settings.tassels = v);
            PartRow(parent, "Talismans", () => controller.settings.talismans, v => controller.settings.talismans = v);

            Section(parent, "Playback / view");
            SliderRow(parent, "Time scale", 0f, 1.5f, () => controller.timeScale, v => { controller.timeScale = v; controller.NotifyChanged(); });
            ToggleRow(parent, ("Effect on", () => controller.EffectEnabled, v => controller.EffectEnabled = v),
                              ("Pause", () => controller.paused, v => { controller.paused = v; controller.NotifyChanged(); }));
            ToggleRow(parent, ("Pixel snap", () => controller.PixelSnap, v => controller.PixelSnap = v),
                              ("Point filter", () => view.PointFilter, v => view.PointFilter = v));
            ToggleRow(parent, ("V001 reference", () => view.ShowReference, v => view.ShowReference = v),
                              ("Loop sync", () => controller.settings.loopSync, v => { controller.settings.loopSync = v; controller.NotifyChanged(); }));
            if (view.HasV1Mask) ToggleRow(parent, ("v1 seams (compare)", () => view.UseV1Mask, v => view.UseV1Mask = v), default);
            ButtonRow(parent, ("Full", () => view.Preset = ViewPreset.Full), ("Head 2x", () => view.Preset = ViewPreset.Head),
                              ("Feet 2x", () => view.Preset = ViewPreset.FeetUmbrella), ("1:1", () => view.Preset = ViewPreset.OneToOne));
            _y -= 6f;
            ButtonRow(parent, ("Save preset", () => controller.SavePreset()), ("Reset", ResetAll));

            if (expression != null) BuildExpressionPanel(canvasGo.transform);

            controller.Changed += SyncFromModel;
            view.Changed += SyncFromModel;
            if (expression != null) expression.Changed += SyncFromModel;
            if (clite != null) clite.Changed += SyncFromModel;
            IsBuilt = true;
            SyncFromModel();
        }

        void BuildExpressionPanel(Transform canvas)
        {
            _exprRoot = new GameObject("ExpressionPanel", typeof(RectTransform), typeof(Image));
            _exprRoot.transform.SetParent(canvas, false);
            _exprRoot.GetComponent<Image>().color = new Color(0.05f, 0.06f, 0.1f, 0.88f);
            var rt = (RectTransform)_exprRoot.transform;
            rt.anchorMin = new Vector2(1f, 0f); rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(PanelWidth, 0f);
            HiFiIdleView.RightPanelWidthFraction = 0.24f;
            view.ApplyFraming();
            var p = _exprRoot.transform;
            var e = expression;
            _y = -12f;

            Header(p, "EXPRESSION  V3", 22);
            _exprStatus = CreateText(p, "ExprStatus", "", 14, TextAnchor.UpperLeft);
            _exprStatus.color = new Color(0.75f, 0.85f, 1f, 1f);
            Place(_exprStatus.rectTransform, 16f, _y, PanelWidth - 32f, 58f);
            _y -= 62f;

            Section(p, "Natural blink (Blink v002)");
            ToggleRow(p, ("Enable natural blink", () => e.settings.naturalBlink, v => e.SetNaturalBlink(v)),
                         ("Show expressions", () => e.showExpressions, v => { e.showExpressions = v; e.NotifyChanged(); }));
            ButtonRow(p, ("Blink now", () => e.BlinkNow()));
            ButtonRow(p, ("A 220 ms", () => { e.settings.blinkSpeed = BlinkSpeed.A; e.NotifyChanged(); }),
                         ("B 350 ms", () => { e.settings.blinkSpeed = BlinkSpeed.B; e.NotifyChanged(); }),
                         ("C 480 ms", () => { e.settings.blinkSpeed = BlinkSpeed.C; e.NotifyChanged(); }));
            SliderRow(p, "Min interval s", 0.5f, 12f, () => e.settings.minInterval, v => { e.settings.minInterval = v; if (e.settings.maxInterval < v) e.settings.maxInterval = v; e.NotifyChanged(); }, "0.0");
            SliderRow(p, "Max interval s", 0.5f, 15f, () => e.settings.maxInterval, v => { e.settings.maxInterval = v; if (e.settings.minInterval > v) e.settings.minInterval = v; e.NotifyChanged(); }, "0.0");
            SliderRow(p, "Double blink", 0f, 0.5f, () => e.settings.doubleBlinkChance, v => { e.settings.doubleBlinkChance = v; e.NotifyChanged(); });

            Section(p, "Fox spirit v005 (manual only)");
            ButtonRow(p, ("Play v005", () => e.PlaySpirit()), ("Stop", () => e.StopSpirit()), ("Pause/Resume", () => e.TogglePauseSpirit()));
            SliderRow(p, "Playback speed", 0.25f, 2f, () => e.settings.spiritPlaybackSpeed, v => { e.settings.spiritPlaybackSpeed = v; e.NotifyChanged(); });
            _frameSlider = SliderRow(p, "Frame", 1f, e.Spirit != null ? e.Spirit.FrameCount : 35f, () => e.Spirit != null ? e.Spirit.CurrentFrame + 1 : 1, v => e.SeekSpirit(Mathf.RoundToInt(v) - 1), "0");
            _frameSlider.wholeNumbers = true;
            ButtonRow(p, ("< Prev frame", () => e.StepSpirit(-1)), ("Next frame >", () => e.StepSpirit(1)));

            Section(p, "Head / shoulder (v005, D 1.0x approved)");
            ToggleRow(p, ("Head motion", () => e.settings.headMotion, v => { e.settings.headMotion = v; e.NotifyChanged(); }),
                         ("Shoulder motion", () => e.settings.shoulderMotion, v => { e.settings.shoulderMotion = v; e.NotifyChanged(); }));
            SliderRow(p, "Head amplitude", 0f, 2f, () => e.settings.headMotionAmplitude, v => { e.settings.headMotionAmplitude = v; e.NotifyChanged(); });
            SliderRow(p, "Shoulder amplitude", 0f, 2f, () => e.settings.shoulderMotionAmplitude, v => { e.settings.shoulderMotionAmplitude = v; e.NotifyChanged(); });

            if (clite != null && clite.Available)
            {
                var c = clite;
                Section(p, "Tassel layers (C-lite v004)");
                ToggleRow(p, ("Tassel layers", () => c.settings.layersOn, v => c.SetLayers(v)), default);
                SliderRow(p, "Tassel swing", 0f, 2f, () => c.settings.amplitude, v => { c.settings.amplitude = v; c.NotifyChanged(); });
                SliderRow(p, "Tassel speed", 0.5f, 2f, () => c.settings.speed, v => { c.settings.speed = v; c.NotifyChanged(); });
                SliderRow(p, "Tassel max tip", 0.5f, 3f, () => c.settings.maxTipPx, v => { c.settings.maxTipPx = v; c.NotifyChanged(); }, "0.0");
                SliderRow(p, "Tassel phase", 0f, 2f, () => c.settings.phaseSpread, v => { c.settings.phaseSpread = v; c.NotifyChanged(); });
            }

            Section(p, "Compare / presets");
            ButtonRow(p, ("Original idle (V2)", () => { e.showExpressions = !e.showExpressions; e.NotifyChanged(); }));
            ButtonRow(p, ("Save presets", () => { controller.SavePreset(); e.SavePreset(); if (clite != null) clite.SavePreset(); }),
                         ("Load presets", () => { controller.LoadPresetNow(); e.LoadPreset(); if (clite != null) clite.LoadPreset(); clite?.NotifyChanged(); }),
                         ("Reset all", ResetAll));
        }

        public void ResetAll()
        {
            controller.ResetToDefaults();
            view.ResetView();
            if (expression != null) expression.ResetExpression();
            if (clite != null) clite.ResetClite();
            SyncFromModel();
        }

        public void SetPanelVisible(bool visible)
        {
            if (_panelRoot == null) return;
            _panelRoot.SetActive(visible);
            HiFiIdleView.PanelWidthFraction = visible ? 0.24f : 0f;
            if (_exprRoot != null) { _exprRoot.SetActive(visible); HiFiIdleView.RightPanelWidthFraction = visible ? 0.24f : 0f; }
            view.ApplyFraming();
        }

        void Update()
        {
            if (!IsBuilt) return;
            var kb = Keyboard.current;
            if (kb != null && !Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active)
            {
                if (kb.hKey.wasPressedThisFrame) SetPanelVisible(!PanelVisible);
                if (kb.tabKey.wasPressedThisFrame) view.Mode = view.Mode == CompareMode.Original ? CompareMode.Animated : CompareMode.Original;
                if (kb.spaceKey.wasPressedThisFrame) { controller.paused = !controller.paused; controller.NotifyChanged(); }
                if (kb.rKey.wasPressedThisFrame) ResetAll();
            }
            var mouse = Mouse.current;
            if (mouse != null && view.Mode == CompareMode.Split && mouse.leftButton.isPressed &&
                (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
            {
                float x = mouse.position.ReadValue().x / Mathf.Max(1f, Screen.width);
                view.Split01 = x;
            }
            if (_exprStatus != null && expression != null)
            {
                _exprStatus.text = expression.StatusText() + (clite != null ? "\n" + clite.StatusText() : "");
                if (_frameSlider != null && expression.Spirit != null) _frameSlider.SetValueWithoutNotify(expression.Spirit.CurrentFrame + 1);
            }
            if (_divider != null)
            {
                _divider.gameObject.SetActive(view.Mode == CompareMode.Split);
                _divider.anchorMin = new Vector2(view.Split01, 0f);
                _divider.anchorMax = new Vector2(view.Split01, 1f);
            }
        }

        /// <summary>Pull values from the model into the widgets without firing callbacks.</summary>
        public void SyncFromModel()
        {
            foreach (var a in _sync) a();
        }

        // ---- widgets ----------------------------------------------------------------------------
        void Header(Transform p, string text, int size)
        {
            var t = CreateText(p, "Title", text, size, TextAnchor.MiddleLeft);
            Place(t.rectTransform, 16f, _y, PanelWidth - 32f, 32f);
            _y -= 32f;
        }

        void Note(Transform p, string text)
        {
            var t = CreateText(p, "Note", text, 15, TextAnchor.MiddleLeft);
            t.color = new Color(0.7f, 0.72f, 0.8f, 1f);
            Place(t.rectTransform, 16f, _y, PanelWidth - 32f, 22f);
            _y -= 24f;
        }

        void Section(Transform p, string text)
        {
            _y -= 4f;
            var t = CreateText(p, "Section_" + text, text.ToUpperInvariant(), 15, TextAnchor.MiddleLeft);
            t.color = new Color(0.95f, 0.6f, 0.4f, 1f);
            Place(t.rectTransform, 16f, _y, PanelWidth - 32f, 22f);
            _y -= 24f;
        }

        void PartRow(Transform p, string label, Func<float> get, Action<float> set) =>
            SliderRow(p, label, 0f, 3f, get, v => { set(v); controller.NotifyChanged(); });

        Slider SliderRow(Transform parent, string label, float min, float max, Func<float> get, Action<float> set, string fmt = "0.00")
        {
            var l = CreateText(parent, label + "_Label", label, 17, TextAnchor.MiddleLeft);
            Place(l.rectTransform, 16f, _y, 140f, 28f);

            var go = new GameObject(label + "_Slider", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, 160f, _y - 8f, 210f, 14f);
            var bg = NewImage(go.transform, "Background", new Color(0.25f, 0.27f, 0.35f, 1f));
            Stretch(bg.rectTransform);
            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(go.transform, false);
            Stretch((RectTransform)fillArea.transform);
            var fill = NewImage(fillArea.transform, "Fill", new Color(0.95f, 0.55f, 0.3f, 1f));
            Stretch(fill.rectTransform);
            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(go.transform, false);
            Stretch((RectTransform)handleArea.transform);
            var handle = NewImage(handleArea.transform, "Handle", Color.white);
            handle.rectTransform.anchorMin = new Vector2(0, 0); handle.rectTransform.anchorMax = new Vector2(0, 1);
            handle.rectTransform.offsetMin = new Vector2(-6, -5); handle.rectTransform.offsetMax = new Vector2(6, 5);

            var slider = go.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = min; slider.maxValue = max;
            slider.direction = Slider.Direction.LeftToRight;

            var value = CreateText(parent, label + "_Value", "0", 17, TextAnchor.MiddleRight);
            Place(value.rectTransform, 376f, _y, 68f, 28f);
            slider.onValueChanged.AddListener(v => { set(v); value.text = v.ToString(fmt); });
            _sync.Add(() => { float v = get(); slider.SetValueWithoutNotify(v); value.text = v.ToString(fmt); });
            Sliders[label] = slider;
            _y -= 27f;
            return slider;
        }

        void ToggleRow(Transform parent, (string label, Func<bool> get, Action<bool> set) a, (string label, Func<bool> get, Action<bool> set) b)
        {
            AddToggle(parent, a, 16f);
            if (b.label != null) AddToggle(parent, b, 236f);
            _y -= 30f;
        }

        void AddToggle(Transform parent, (string label, Func<bool> get, Action<bool> set) t, float x)
        {
            var go = new GameObject(t.label + "_Toggle", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, x, _y, 210f, 28f);
            var box = NewImage(go.transform, "Background", new Color(0.25f, 0.27f, 0.35f, 1f));
            Place(box.rectTransform, 0f, -2f, 24f, 24f);
            var check = NewImage(box.transform, "Checkmark", new Color(0.95f, 0.55f, 0.3f, 1f));
            check.rectTransform.anchorMin = Vector2.zero; check.rectTransform.anchorMax = Vector2.one;
            check.rectTransform.offsetMin = new Vector2(4, 4); check.rectTransform.offsetMax = new Vector2(-4, -4);
            var text = CreateText(go.transform, "Label", t.label, 17, TextAnchor.MiddleLeft);
            Place(text.rectTransform, 32f, 0f, 176f, 28f);
            var toggle = go.AddComponent<Toggle>();
            toggle.targetGraphic = box;
            toggle.graphic = check;
            var set = t.set; var get = t.get;
            toggle.onValueChanged.AddListener(v => set(v));
            _sync.Add(() => toggle.SetIsOnWithoutNotify(get()));
            Toggles[t.label] = toggle;
        }

        void ButtonRow(Transform parent, params (string label, Action onClick)[] buttons)
        {
            float gap = 6f, w = (PanelWidth - 32f - gap * (buttons.Length - 1)) / buttons.Length;
            for (int i = 0; i < buttons.Length; i++)
            {
                var (label, onClick) = buttons[i];
                var go = new GameObject(label + "_Button", typeof(RectTransform), typeof(Image), typeof(Button));
                go.transform.SetParent(parent, false);
                go.GetComponent<Image>().color = label == "Reset" ? new Color(0.75f, 0.2f, 0.25f, 1f) : new Color(0.22f, 0.25f, 0.36f, 1f);
                Place((RectTransform)go.transform, 16f + i * (w + gap), _y, w, 30f);
                var t = CreateText(go.transform, "Text", label, 16, TextAnchor.MiddleCenter);
                Stretch(t.rectTransform);
                var b = go.GetComponent<Button>();
                b.onClick.AddListener(() => onClick());
                Buttons[label] = b;
            }
            _y -= 36f;
        }

        Image NewImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            return img;
        }

        Text CreateText(Transform parent, string name, string text, int size, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font; t.fontSize = size; t.alignment = anchor;
            t.color = new Color(0.93f, 0.93f, 0.96f, 1f);
            t.text = text; t.raycastTarget = false;
            return t;
        }

        /// <summary>Top-left anchored placement; y is negative going down.</summary>
        static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
    }
}
