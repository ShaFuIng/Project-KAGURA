using Kagura.Experiments.ToriiPass;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Kagura.Experiments.ParticleArtLab
{
    /// <summary>
    /// Stage for a 1632x918 zone other than the torii (zone C onwards): back layer -> character -> front layer, the
    /// ToriiPass v005 camera and the same HiFi character at the same size (288 art px frame, feet on groundY).
    /// The scene is a saved copy of the ToriiPass v005 scene with the ToriiPassController disabled (its 150..350 canvas
    /// clamp does not fit other zones); this component places the character instead. Units: art px, top-left origin.
    /// Keys: A/D or arrows move, Z / X / C jump to the three test stations.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class LabStage : MonoBehaviour
    {
        public string zoneId = "C";
        public Camera cam;
        public Transform character;
        public SpriteRenderer characterRenderer, back, front, viewReference;
        [Tooltip("Source px between the bottom of the 1254 px sprite and its lowest opaque row (copied from the ToriiPass scene).")]
        public float footOffsetSrcPx = 25f;
        public float characterX = 816f, groundY = ParticleArtLabPaths.GroundY;
        public float minX = 60f, maxX = ParticleArtLabPaths.ArtW - 60f, walkSpeed = 180f;
        public int[] stations = { 405, 816, 1188 };
        public bool letterbox = true, keys = true;

        void Start() => ApplyPosition();

        void Update()
        {
            var kb = Keyboard.current;
            if (keys && kb != null)
            {
                int dir = 0;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) dir -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) dir += 1;
                if (dir != 0) characterX = Mathf.Clamp(characterX + dir * walkSpeed * Time.deltaTime, minX, maxX);
                if (stations != null)
                {
                    if (kb.zKey.wasPressedThisFrame && stations.Length > 0) characterX = stations[0];
                    if (kb.xKey.wasPressedThisFrame && stations.Length > 1) characterX = stations[1];
                    if (kb.cKey.wasPressedThisFrame && stations.Length > 2) characterX = stations[2];
                }
            }
            ApplyPosition();
        }

        void LateUpdate()
        {
            if (cam == null) return;
            if (cam.targetTexture != null || !letterbox) { cam.rect = new Rect(0, 0, 1, 1); return; }
            float target = (float)ParticleArtLabPaths.ArtW / ParticleArtLabPaths.ArtH;
            float screen = Screen.height > 0 ? (float)Screen.width / Screen.height : target;
            cam.rect = screen > target
                ? new Rect((1f - target / screen) * 0.5f, 0f, target / screen, 1f)
                : new Rect(0f, (1f - screen / target) * 0.5f, 1f, screen / target);
        }

        public void SetX(float artX) { characterX = Mathf.Clamp(artX, minX, maxX); ApplyPosition(); }

        /// <summary>Same placement rule as ToriiPassController: sprite pivot = bottom centre of the 1254 px source, the
        /// lowest opaque row (the feet) sits on groundY. Snapped to whole art px.</summary>
        public void ApplyPosition()
        {
            if (character == null) return;
            float s = ToriiPassPaths.CharacterScale; // canvas px per source px (canvas = art / 3)
            character.localScale = new Vector3(s, s, 1f);
            float footArt = footOffsetSrcPx * s * ParticleArtLabPaths.ArtScale;
            character.position = ParticleArtLabPaths.ArtToWorld(Mathf.Round(characterX), groundY + footArt);
        }
    }
}
