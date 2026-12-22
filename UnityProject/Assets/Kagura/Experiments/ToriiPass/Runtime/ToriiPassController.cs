using UnityEngine;
using UnityEngine.InputSystem;

namespace Kagura.Experiments.ToriiPass
{
    /// <summary>
    /// Local torii pass-through test. Draw order: gate_back -> existing HiFi Idle character -> gate_front.
    /// A/D (or arrows) or the slider moves the character horizontally; the gate has no colliders.
    /// Overlap fade (optional): a SpriteMask with the character sprite splits gate_front into
    /// "outside the character" (original colour) and "over the character" (alpha = 1 - reveal).
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class ToriiPassController : MonoBehaviour
    {
        public Camera cam;
        public Transform character;
        public SpriteRenderer characterRenderer;
        public SpriteRenderer gateBack, gateFront, gateFrontFaded, gateView;
        public SpriteMask characterMask;
        [Tooltip("Optional: portrait / field idle switch (v005 scene only).")]
        public ToriiFieldIdle fieldIdle;
        [Tooltip("Gate art version shown in this scene (v004 544x306, v005 1632x918 at the same world size).")]
        public string gateSetId = "v004";
        [Tooltip("Source px between the bottom of the 1254 px sprite and the lowest opaque row (written by the builder).")]
        public float footOffsetSrcPx = 25f;

        [Range(ToriiPassPaths.MinX, ToriiPassPaths.MaxX)] public float characterX = 150f;
        public float walkSpeedPx = 60f;
        public bool snapToPixel = true;
        [SerializeField] bool fadeOverlap;
        [Range(0f, 1f)] public float fadeReveal = 0.64f;
        public bool autoPingPong;
        [Tooltip("A/D and arrows walk the character (the showcase turns this off while the R74 character has the keys).")]
        public bool keys = true;
        [SerializeField] bool showReference;
        public bool showPanel = true;
        public bool letterbox = true;

        int _pingDir = 1;
        public int LastMoveDir { get; private set; }

        public bool FadeOverlap { get => fadeOverlap; set { fadeOverlap = value; ApplyLayers(); } }
        public bool ShowReference { get => showReference; set { showReference = value; ApplyLayers(); } }
        public float SnappedX => snapToPixel ? Mathf.Round(characterX) : characterX;

        void Start() { ApplyLayers(); ApplyPosition(); }

        void Update()
        {
            int dir = 0;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (keys && (kb.aKey.isPressed || kb.leftArrowKey.isPressed)) dir -= 1;
                if (keys && (kb.dKey.isPressed || kb.rightArrowKey.isPressed)) dir += 1;
                if (Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active) { }
                else if (kb.fKey.wasPressedThisFrame) FadeOverlap = !fadeOverlap;
                if (!Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active && kb.pKey.wasPressedThisFrame) autoPingPong = !autoPingPong;
                if (!Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active && kb.tabKey.wasPressedThisFrame) showPanel = !showPanel;
            }
            if (dir == 0 && autoPingPong)
            {
                if (characterX >= ToriiPassPaths.MaxX) _pingDir = -1;
                else if (characterX <= ToriiPassPaths.MinX) _pingDir = 1;
                dir = _pingDir;
            }
            LastMoveDir = dir;
            if (dir != 0) Move(dir * walkSpeedPx * Time.deltaTime);
            ApplyPosition();
        }

        void LateUpdate()
        {
            if (cam == null) return;
            if (cam.targetTexture != null || !letterbox) { cam.rect = new Rect(0, 0, 1, 1); return; }
            float target = (float)ToriiPassPaths.CanvasW / ToriiPassPaths.CanvasH;
            float screen = Screen.height > 0 ? (float)Screen.width / Screen.height : target;
            cam.rect = screen > target
                ? new Rect((1f - target / screen) * 0.5f, 0f, target / screen, 1f)
                : new Rect(0f, (1f - screen / target) * 0.5f, 1f, screen / target);
        }

        /// <summary>Horizontal move only; nothing in the gate can block it (no colliders, clamp is the test range).</summary>
        public void Move(float dxPx) => characterX = Mathf.Clamp(characterX + dxPx, ToriiPassPaths.MinX, ToriiPassPaths.MaxX);

        public void SetX(float x) { characterX = Mathf.Clamp(x, ToriiPassPaths.MinX, ToriiPassPaths.MaxX); ApplyPosition(); }

        public void ApplyPosition()
        {
            if (character == null) return;
            float s = ToriiPassPaths.CharacterScale;
            // Sprite pivot = bottom centre of the 1254 px source; lowest opaque row sits footOffsetSrcPx above it.
            character.localScale = new Vector3(s, s, 1f);
            character.position = ToriiPassPaths.CanvasToWorld(SnappedX, ToriiPassPaths.GroundY + footOffsetSrcPx * s);
        }

        public void ApplyLayers()
        {
            if (gateFront != null) gateFront.maskInteraction = fadeOverlap ? SpriteMaskInteraction.VisibleOutsideMask : SpriteMaskInteraction.None;
            if (gateFrontFaded != null)
            {
                gateFrontFaded.enabled = fadeOverlap && gateFront != null && gateFront.enabled;
                gateFrontFaded.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                gateFrontFaded.color = new Color(1f, 1f, 1f, 1f - fadeReveal);
            }
            if (characterMask != null) characterMask.enabled = fadeOverlap && (characterRenderer == null || characterRenderer.enabled);
            if (gateView != null) gateView.enabled = showReference;
        }

        void OnGUI()
        {
            if (!showPanel || Kagura.Experiments.HiFiIdle.ShowcaseInputGate.Active) return;
            GUILayout.BeginArea(new Rect(10, 10, 300, fieldIdle != null ? 295 : 270), GUI.skin.box);
            GUILayout.Label($"T05 Torii pass-through test (shrine_estate_{gateSetId})");
            GUILayout.Label($"Character X = {SnappedX:0} px   (A/D or arrows)");
            float nx = GUILayout.HorizontalSlider(characterX, ToriiPassPaths.MinX, ToriiPassPaths.MaxX);
            if (!Mathf.Approximately(nx, characterX)) SetX(nx);
            GUILayout.BeginHorizontal();
            foreach (var st in ToriiPassPaths.Stations)
                if (GUILayout.Button(st.ToString())) SetX(st);
            GUILayout.EndHorizontal();
            bool f = GUILayout.Toggle(fadeOverlap, $" Overlap fade (F), reveal {fadeReveal:P0}");
            if (f != fadeOverlap) FadeOverlap = f;
            autoPingPong = GUILayout.Toggle(autoPingPong, " Auto walk back and forth (P)");
            bool r = GUILayout.Toggle(showReference, " Show gate_view reference (compare only)");
            if (r != showReference) ShowReference = r;
            if (fieldIdle != null)
            {
                bool fi = GUILayout.Toggle(fieldIdle.Mode == IdleMode.Field, " Field idle (body x2, hair x2.5) (I)");
                if (fi != (fieldIdle.Mode == IdleMode.Field)) fieldIdle.Mode = fi ? IdleMode.Field : IdleMode.Portrait;
            }
            GUILayout.Label("Order: gate_back > character > gate_front\nTab hides this panel.");
            GUILayout.EndArea();
        }
    }
}
