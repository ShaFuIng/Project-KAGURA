using UnityEngine;

namespace Kagura
{
    /// <summary>
    /// Keeps the camera at a fixed aspect (16:9) by letterboxing/pillarboxing the viewport,
    /// so the composition and screenshots match the 1920x1080 reference in any Game View size.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    public sealed class KaguraAspectLetterbox : MonoBehaviour
    {
        public float targetAspect = 16f / 9f;

        private Camera _cam;
        private int _lastW, _lastH;

        private void OnEnable()
        {
            _cam = GetComponent<Camera>();
            _lastW = _lastH = 0;
            Apply();
        }

        private void Update()
        {
            if (Screen.width != _lastW || Screen.height != _lastH) Apply();
        }

        private void Apply()
        {
            if (_cam == null || Screen.height == 0) return;
            _lastW = Screen.width;
            _lastH = Screen.height;
            float windowAspect = (float)Screen.width / Screen.height;
            float scale = windowAspect / targetAspect;
            _cam.rect = scale < 1f
                ? new Rect(0f, (1f - scale) / 2f, 1f, scale)
                : new Rect((1f - 1f / scale) / 2f, 0f, 1f / scale, 1f);
        }

        private void OnDisable()
        {
            if (_cam != null) _cam.rect = new Rect(0f, 0f, 1f, 1f);
        }
    }
}
