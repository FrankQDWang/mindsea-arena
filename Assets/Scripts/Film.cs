#if UNITY_EDITOR
using System.IO;
using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// Editor only. Saves every frame of a battle as an image at a fixed frame rate, so a battle can be
    /// filmed without a window. Added by the "Film" editor command.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class Film : MonoBehaviour
    {
        public string folder;
        public int frames = 900, width = 1280, height = 720;
        public System.Action done;
        RenderTexture target;
        Texture2D image;
        Camera lens;
        int saved;

        void Start()
        {
            Time.captureFramerate = 30;
            lens = Camera.main;
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            image = new Texture2D(width, height, TextureFormat.RGB24, false);
            lens.targetTexture = target;
            // An overlay canvas is drawn on the screen, not by the camera.
            var canvas = FindAnyObjectByType<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = lens;
            canvas.planeDistance = 0.5f;
        }

        void LateUpdate()
        {
            if (saved >= frames) return;
            lens.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(folder, saved.ToString("00000") + ".jpg"), image.EncodeToJPG(92));
            if (++saved == frames) done?.Invoke();
        }
    }
}
#endif
