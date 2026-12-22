using System.IO;
using UnityEngine;

namespace Kagura
{
    /// <summary>
    /// Renders a camera into an offscreen RenderTexture and writes a PNG.
    /// Fallback for screenshot evidence when no Game View or MCP capture is available
    /// (for example in batch mode). Works in Edit Mode and Play Mode.
    /// </summary>
    public static class KaguraCameraCapture
    {
        public static bool Capture(Camera camera, string pngPath, int width = 1920, int height = 1080)
        {
            if (camera == null)
            {
                Debug.LogError("[KAGURA] Capture failed: camera is null");
                return false;
            }

            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var previousTarget = camera.targetTexture;
            var previousRect = camera.rect; // ignore letterboxing: capture the full 16:9 frame
            var previousActive = RenderTexture.active;
            Texture2D tex = null;
            try
            {
                camera.targetTexture = rt;
                camera.rect = new Rect(0f, 0f, 1f, 1f);
                camera.Render();
                RenderTexture.active = rt;
                tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                var dir = Path.GetDirectoryName(pngPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(pngPath, tex.EncodeToPNG());
                Debug.Log($"[KAGURA] Captured {camera.name} {width}x{height} -> {pngPath}");
                return true;
            }
            finally
            {
                camera.targetTexture = previousTarget;
                camera.rect = previousRect;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);
                if (tex != null) Object.DestroyImmediate(tex);
            }
        }
    }
}
