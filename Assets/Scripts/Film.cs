#if UNITY_EDITOR
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Mindsea.Game
{
    /// <summary>
    /// Editor only. Saves every frame of a battle as an image at a fixed frame rate, so a battle can be
    /// filmed without a window. The sound goes to sound.f32 (stereo, 32-bit float) instead of the speakers. Added by the "Film" editor command.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class Film : MonoBehaviour
    {
        public string folder;
        public int frames = 900, width = 1280, height = 720;
        public bool play, setup, live;
        public float wait;
        public int drill = -1;      // the round of the drill to play, with the key let go after so many seconds
        public float release;
        public Battle battle;
        public System.Action done;
        const float ReadingTime = 4;
        RenderTexture target;
        Texture2D image;
        Camera lens;
        int saved;
        System.Diagnostics.Stopwatch clock;
        FileStream sound;

        void Start()
        {
            Time.captureFramerate = 30;
            if (play || setup || drill >= 0)
            {
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                InputSystem.AddDevice<Keyboard>().MakeCurrent();
                InputSystem.AddDevice<Mouse>().MakeCurrent();
            }
            Sounds.Muted = false;
            AudioRenderer.Start();
            sound = File.Create(Path.Combine(folder, "sound.f32"));
            lens = Camera.main;
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            image = new Texture2D(width, height, TextureFormat.RGB24, false);
            lens.targetTexture = target;
            // An overlay canvas is drawn on the screen, not by the camera.
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
            {
                if (!canvas.isRootCanvas) continue;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = lens;
                canvas.planeDistance = 0.5f;
            }
        }

        // Points in a 1920 x 1080 layout, from the top left, clicked one after the other every second.
        static readonly Vector2[] Clicks = { new Vector2(300, 370), new Vector2(960, 420), new Vector2(520, 700), new Vector2(1500, 142), new Vector2(960, 930) };

        void Click()
        {
            int step = Mathf.FloorToInt(Time.timeSinceLevelLoad) - 1;
            if (step < 0 || step >= Clicks.Length) return;
            float part = Time.timeSinceLevelLoad % 1;
            Vector2 at = Clicks[step] * (width / 1920f);
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(at.x, height - at.y) }.WithButton(MouseButton.Left, part > 0.3f && part < 0.6f));
        }

        // Reads the key guide for a moment, then strafes left and right, rises now and then, casts, changes
        // weapons, and strikes for two seconds out of three, every other time with the second button.
        void Update()
        {
            if (setup && Time.timeSinceLevelLoad < Clicks.Length + 1) { Click(); return; }
            if (wait > 0 && Time.timeSinceLevelLoad > wait)
            {
                wait = 0;
                battle.Begin();
            }
            if (drill >= 0) Hold();
            if (!play) return;
            float t = Time.timeSinceLevelLoad - ReadingTime;
            if (t < 0) return;
            var keys = new KeyboardState(t % 6 < 3 ? Key.D : Key.A);
            if (t % 9 < 2) keys.Set(Key.W, true);
            if (t % 5 < 1) keys.Set(Key.Space, true);
            if (t % 4 < 0.2f) keys.Set(Key.E, true);
            if (t % 12 > 6 && t % 12 < 6.2f) keys.Set(Key.Digit2, true);
            if (t % 12 < 0.2f) keys.Set(Key.Digit1, true);
            InputSystem.QueueStateEvent(Keyboard.current, keys);
            InputSystem.QueueStateEvent(Mouse.current, new MouseState().WithButton(t % 6 < 3 ? MouseButton.Left : MouseButton.Right, t % 3 < 2));
        }

        // Reads the page, clicks it away, and holds the key until the fight has gone on for a given time.
        void Hold()
        {
            float t = (float)saved / Time.captureFramerate;     // the drill slows the game's own clock
            InputSystem.QueueStateEvent(Mouse.current, new MouseState().WithButton(MouseButton.Left, t > 2 && t < 2.2f));
            var keys = new KeyboardState();
            keys.Set(Key.K, t > 3.5f && !battle.Over && battle.World.Tick < release * 60);
            InputSystem.QueueStateEvent(Keyboard.current, keys);
        }

        void LateUpdate()
        {
            if (saved >= frames) return;
            if (live) KeepTime();
            lens.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(folder, saved.ToString("00000") + ".jpg"), image.EncodeToJPG(92));
            RecordSound();
            if (++saved < frames) return;
            sound.Dispose();
            AudioRenderer.Stop();
            done?.Invoke();
        }

        // An outside agent thinks in real time, so the fight must not run ahead of it.
        void KeepTime()
        {
            clock = clock ?? System.Diagnostics.Stopwatch.StartNew();
            int ahead = saved * 1000 / Time.captureFramerate - (int)clock.ElapsedMilliseconds;
            if (ahead > 0) System.Threading.Thread.Sleep(ahead);
        }

        void RecordSound()
        {
            using (var samples = new NativeArray<float>(AudioRenderer.GetSampleCountForCaptureFrame() * 2, Allocator.Temp))
            {
                AudioRenderer.Render(samples);
                sound.Write(samples.Reinterpret<byte>(4).ToArray(), 0, samples.Length * 4);
            }
        }
    }
}
#endif
