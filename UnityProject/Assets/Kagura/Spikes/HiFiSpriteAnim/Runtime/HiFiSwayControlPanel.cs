using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Kagura.Spikes.HiFiSpriteAnim
{
    /// <summary>
    /// In-game control panel (uGUI, built from code so the scene builder stays re-runnable):
    /// sliders for wind / amplitude / speed / UV distortion, toggles for effect on-off,
    /// pixel snap and motion-mask debug view, and a Reset button.
    /// </summary>
    public sealed class HiFiSwayControlPanel : MonoBehaviour
    {
        public HiFiSwayController controller;

        public Slider WindSlider { get; private set; }
        public Slider AmplitudeSlider { get; private set; }
        public Slider SpeedSlider { get; private set; }
        public Slider UvSlider { get; private set; }
        public Toggle EffectToggle { get; private set; }
        public Toggle PixelSnapToggle { get; private set; }
        public Toggle MaskToggle { get; private set; }
        public Button ResetButton { get; private set; }
        public bool IsBuilt => ResetButton != null;

        private Font _font;
        private Text _windValue, _ampValue, _speedValue, _uvValue;

        private void Start()
        {
            if (controller == null) controller = FindFirstObjectByType<HiFiSwayController>();
            Build();
        }

        private void OnDestroy()
        {
            if (controller != null) controller.Changed -= SyncFromController;
        }

        public void Build()
        {
            if (IsBuilt || controller == null) return;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            EnsureEventSystem();

            var canvasGo = new GameObject("HiFi_ControlCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            // Column titles (screen fifths match the five world-space columns).
            for (int i = 0; i < HiFiPlaceholderLayout.VariantLabels.Length; i++)
            {
                var t = CreateText(canvasGo.transform, "Label_" + HiFiPlaceholderLayout.VariantNames[i], HiFiPlaceholderLayout.VariantLabels[i], 24, TextAnchor.MiddleCenter);
                var rt = t.rectTransform;
                rt.anchorMin = new Vector2(i / 5f, 1f);
                rt.anchorMax = new Vector2((i + 1) / 5f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(0f, 48f);
                rt.anchoredPosition = new Vector2(0f, -24f);
            }

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvasGo.transform, false);
            panel.GetComponent<Image>().color = new Color(0.05f, 0.06f, 0.1f, 0.85f);
            var prt = (RectTransform)panel.transform;
            prt.anchorMin = new Vector2(0f, 0f);
            prt.anchorMax = new Vector2(1f, 0f);
            prt.pivot = new Vector2(0.5f, 0f);
            prt.sizeDelta = new Vector2(0f, 230f);

            var title = CreateText(panel.transform, "Title", "High-fidelity Sprite Animation spike - idle sway controls (placeholder art)", 22, TextAnchor.MiddleLeft);
            Place(title.rectTransform, 40, 190, 1200, 32);

            WindSlider = CreateSliderRow(panel.transform, "Wind", 40, 140, HiFiSwayController.MinWind, HiFiSwayController.MaxWind, out _windValue,
                v => controller.WindStrength = v);
            AmplitudeSlider = CreateSliderRow(panel.transform, "Amplitude (px)", 40, 90, 0f, HiFiSwayController.MaxAmplitudePx, out _ampValue,
                v => controller.SwayAmplitudePx = v);
            SpeedSlider = CreateSliderRow(panel.transform, "Speed (cycles/s)", 980, 140, 0f, HiFiSwayController.MaxSpeed, out _speedValue,
                v => controller.SwaySpeed = v);
            UvSlider = CreateSliderRow(panel.transform, "UV Distortion (px)", 980, 90, 0f, HiFiSwayController.MaxUvDistortionPx, out _uvValue,
                v => controller.UvDistortionPx = v);

            EffectToggle = CreateToggle(panel.transform, "Effect On", 40, 30, v => controller.EffectEnabled = v);
            PixelSnapToggle = CreateToggle(panel.transform, "Pixel Snap", 300, 30, v => controller.PixelSnap = v);
            MaskToggle = CreateToggle(panel.transform, "Show Motion Mask", 560, 30, v => controller.ShowMotionMask = v);

            var resetGo = new GameObject("ResetButton", typeof(RectTransform), typeof(Image), typeof(Button));
            resetGo.transform.SetParent(panel.transform, false);
            resetGo.GetComponent<Image>().color = new Color(0.75f, 0.2f, 0.25f, 1f);
            Place((RectTransform)resetGo.transform, 980, 18, 220, 44);
            var rl = CreateText(resetGo.transform, "Text", "Reset", 22, TextAnchor.MiddleCenter);
            Stretch(rl.rectTransform);
            ResetButton = resetGo.GetComponent<Button>();
            ResetButton.onClick.AddListener(() => controller.ResetToDefaults());

            controller.Changed += SyncFromController;
            SyncFromController();
        }

        /// <summary>Pull values from the controller into the widgets without firing callbacks.</summary>
        public void SyncFromController()
        {
            if (!IsBuilt) return;
            WindSlider.SetValueWithoutNotify(controller.WindStrength);
            AmplitudeSlider.SetValueWithoutNotify(controller.SwayAmplitudePx);
            SpeedSlider.SetValueWithoutNotify(controller.SwaySpeed);
            UvSlider.SetValueWithoutNotify(controller.UvDistortionPx);
            EffectToggle.SetIsOnWithoutNotify(controller.EffectEnabled);
            PixelSnapToggle.SetIsOnWithoutNotify(controller.PixelSnap);
            MaskToggle.SetIsOnWithoutNotify(controller.ShowMotionMask);
            RefreshValueLabels();
        }

        private void RefreshValueLabels()
        {
            _windValue.text = controller.WindStrength.ToString("0.00");
            _ampValue.text = controller.SwayAmplitudePx.ToString("0.0");
            _speedValue.text = controller.SwaySpeed.ToString("0.00");
            _uvValue.text = controller.UvDistortionPx.ToString("0.0");
        }

        private Slider CreateSliderRow(Transform parent, string label, float x, float y, float min, float max, out Text valueText, Action<float> onChange)
        {
            var l = CreateText(parent, label + "_Label", label, 20, TextAnchor.MiddleLeft);
            Place(l.rectTransform, x, y, 220, 36);

            var go = new GameObject(label + "_Slider", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, x + 230, y + 8, 520, 20);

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
            handle.rectTransform.sizeDelta = new Vector2(16, 0);
            handle.rectTransform.anchorMin = new Vector2(0, 0);
            handle.rectTransform.anchorMax = new Vector2(0, 1);
            handle.rectTransform.offsetMin = new Vector2(-8, -6);
            handle.rectTransform.offsetMax = new Vector2(8, 6);

            var slider = go.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = min;
            slider.maxValue = max;
            slider.direction = Slider.Direction.LeftToRight;

            valueText = CreateText(parent, label + "_Value", "0", 20, TextAnchor.MiddleLeft);
            Place(valueText.rectTransform, x + 770, y, 120, 36);
            slider.onValueChanged.AddListener(v => { onChange(v); RefreshValueLabels(); });
            return slider;
        }

        private Toggle CreateToggle(Transform parent, string label, float x, float y, Action<bool> onChange)
        {
            var go = new GameObject(label + "_Toggle", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Place((RectTransform)go.transform, x, y, 240, 32);
            var box = NewImage(go.transform, "Background", new Color(0.25f, 0.27f, 0.35f, 1f));
            Place(box.rectTransform, 0, 2, 28, 28);
            var check = NewImage(box.transform, "Checkmark", new Color(0.95f, 0.55f, 0.3f, 1f));
            check.rectTransform.anchorMin = Vector2.zero;
            check.rectTransform.anchorMax = Vector2.one;
            check.rectTransform.offsetMin = new Vector2(5, 5);
            check.rectTransform.offsetMax = new Vector2(-5, -5);
            var text = CreateText(go.transform, "Label", label, 20, TextAnchor.MiddleLeft);
            Place(text.rectTransform, 38, 0, 200, 32);
            var toggle = go.AddComponent<Toggle>();
            toggle.targetGraphic = box;
            toggle.graphic = check;
            toggle.onValueChanged.AddListener(v => onChange(v));
            return toggle;
        }

        private Image NewImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            return img;
        }

        private Text CreateText(Transform parent, string name, string text, int size, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font;
            t.fontSize = size;
            t.alignment = anchor;
            t.color = new Color(0.93f, 0.93f, 0.96f, 1f);
            t.text = text;
            t.raycastTarget = false;
            return t;
        }

        private static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private static void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            es.transform.SetParent(null);
        }
    }
}
