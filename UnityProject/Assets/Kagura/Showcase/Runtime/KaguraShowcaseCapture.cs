using System.Collections;
using System.IO;
using UnityEngine;

namespace Kagura.Showcase
{
    /// <summary>
    /// Evidence helper (not used in the presentation): renders the showcase camera into a RenderTexture of a chosen size
    /// (post processing included, no IMGUI) at a fixed capture frame rate and saves JPG frames.
    /// mode 0 = current state; mode 1 = the same simulation frame rendered twice, fog OFF then fog ON (files a_/b_).
    /// </summary>
    public sealed class KaguraShowcaseCapture : MonoBehaviour
    {
        public bool Running { get; private set; }
        public int Frames { get; private set; }

        public void Begin(string folder, int fps, float seconds, int w, int h, int mode)
        {
            Directory.CreateDirectory(folder);
            StartCoroutine(Run(folder, fps, Mathf.RoundToInt(seconds * fps), w, h, mode));
        }

        IEnumerator Run(string folder, int fps, int count, int w, int h, int mode)
        {
            Running = true; Frames = 0;
            var sc = KaguraShowcase.Instance;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var read = new Texture2D(w, h, TextureFormat.RGB24, false);
            Time.captureFramerate = fps;
            var eof = new WaitForEndOfFrame();
            for (int f = 0; f < count; f++)
            {
                yield return eof;
                if (mode == 1 && sc != null && sc.Fog != null)
                {
                    bool keep = sc.fogOn;
                    sc.fogOn = false; sc.ApplyFog(); Shot(sc.Cam, rt, read, Path.Combine(folder, $"a_{f:00000}.jpg"));
                    sc.fogOn = true; sc.ApplyFog(); Shot(sc.Cam, rt, read, Path.Combine(folder, $"b_{f:00000}.jpg"));
                    sc.fogOn = keep; sc.ApplyFog();
                }
                else Shot(sc != null ? sc.Cam : Camera.main, rt, read, Path.Combine(folder, $"f_{f:00000}.jpg"));
                Frames++;
            }
            Time.captureFramerate = 0;
            rt.Release(); Destroy(rt); Destroy(read);
            Running = false;
        }

        static void Shot(Camera cam, RenderTexture rt, Texture2D read, string path)
        {
            var prevT = cam.targetTexture; var prevR = cam.rect;
            cam.targetTexture = rt; cam.rect = new Rect(0, 0, 1, 1); cam.Render();
            var prevA = RenderTexture.active; RenderTexture.active = rt;
            read.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); read.Apply(false);
            RenderTexture.active = prevA; cam.targetTexture = prevT; cam.rect = prevR;
            File.WriteAllBytes(path, read.EncodeToJPG(92));
        }
    }
}
