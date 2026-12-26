#if UNITY_EDITOR || MINDSEA_FILM
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Mindsea.Game
{
    /// <summary>
    /// For the editor and for builds made with -filmable, never in the released game. Saves every frame of a battle as an image at a fixed frame rate, so a battle can be
    /// filmed without a window. The sound goes to sound.f32 (stereo, 32-bit float) instead of the speakers. Added by the "Film" editor command.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class Film : MonoBehaviour
    {
        public string folder;
        public int frames = 900, width = 1280, height = 720;
        public bool play, setup, live;
        public bool steady;         // a novice who holds the first key until told to let go
        float resting;
        public bool novice;         // plays, but only does what a sign on the screen asks for, a moment after it came
        string asked;
        readonly HashSet<string> known = new HashSet<string>();
        float reading, paused;
        public float wait;
        public int drill = -1;      // the round of the drill to play, with the key let go after so many seconds
        public float release;
        public float high;          // metres above the stage at which the robot that plays stays, 0 for up and down
        public bool trial;          // goes through a trial by its pages
        bool resumes;
        float leave, pause, page;   // seconds of the fight after which the window loses the focus, or the fight is paused, once
        public Battle battle;
        public Action done;
        const float ReadingTime = 4;
        RenderTexture target;
        Texture2D image;
        Camera lens;
        int saved;
        readonly List<float> drawn = new List<float>();
        System.Diagnostics.Stopwatch clock;
        FileStream sound;

#if !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static async void InBuild()
        {
            if (!Given("-film")) return;
            await Awaitable.NextFrameAsync();       // the battle starts first
            Begin(Application.Quit);
        }
#endif

        /// <summary>Starts the battle that the command line asks for, and films it.</summary>
        public static void Begin(Action<int> quit)
        {
            var battle = FindAnyObjectByType<Battle>();
            Library.Scan();
            battle.match.people = new[] { Argument("-first", ""), Argument("-second", "") };
            string[] pair = Argument("-pair", "听风,初试").Split(',');
            for (int side = 0; side < 2; side++) battle.match.builds[side].Use(Library.FindKit(pair[side]));
            var film = new GameObject("Film").AddComponent<Film>();
            film.steady = Given("-steady");
            film.novice = film.steady || Given("-novice");
            film.play = film.novice || Given("-play");
            film.high = float.Parse(Argument("-high", "0"), System.Globalization.CultureInfo.InvariantCulture);
            string[] size = Argument("-size", "1280x720").Split('x');
            film.width = int.Parse(size[0]);
            film.height = int.Parse(size[1]);
            battle.match.playing = film.play;
            battle.keepRecords = Given("-save");
            battle.remembersKeys = false;
            battle.match.opponent = (Opponent)Enum.Parse(typeof(Opponent), Argument("-opponent", "Agent"));
            battle.match.level = int.Parse(Argument("-level", "2"));
            string guests = Argument("-guest", "");
            for (int side = 0; side < 2; side++) battle.match.guest[side] = guests.Contains(side.ToString());
            film.live = guests != "";
            film.wait = float.Parse(Argument("-wait", "0"), System.Globalization.CultureInfo.InvariantCulture);
            film.battle = battle;
            film.Aim();     // the battle looks at the shape of the picture when it starts
            if (Given("-replay"))
            {
                var saved = BattleRecord.List(1, Argument("-from", null));
                if (saved.Count == 0)
                {
                    Debug.LogError("There is no saved fight to show");
                    quit(1);
                    return;
                }
                var newest = saved[0];
                battle.throughEyes = Given("-eyes");
                BladeSight.Mark = !Given("-nomark");
                BattleCamera.Room = float.Parse(Argument("-room", "1"), System.Globalization.CultureInfo.InvariantCulture);
                battle.Replay(newest.Key, newest.Value);
            }
            else if (Given("-trial"))
            {
                Trial.Root = Argument("-trial", "");
                film.leave = float.Parse(Argument("-leave", "0"), System.Globalization.CultureInfo.InvariantCulture);
                film.pause = float.Parse(Argument("-pause", "0"), System.Globalization.CultureInfo.InvariantCulture);
                film.trial = film.play = true;
                battle.Choose();
                battle.OpenTrial();
            }
            else if (Given("-drill"))
            {
                film.drill = int.Parse(Argument("-drill", "0"));
                film.release = float.Parse(Argument("-release", "1.5"), System.Globalization.CultureInfo.InvariantCulture);
                battle.Practise(film.drill);
            }
            else if (Given("-lesson")) battle.Learn();
            else if (Given("-setup") || Given("-wait")) battle.Choose();
            else battle.Begin();
            film.setup = Given("-setup");
            film.folder = Argument("-film", "Recordings");
            film.frames = int.Parse(Argument("-frames", "900"));
            Directory.CreateDirectory(film.folder);
            film.done = () => quit(0);
        }

        int near, turned;
        readonly int[] seen = new int[3], hidden = new int[3];       // by how far apart the two are: up to 4, 8 and 16 m
        float yaw;

        // Counts the pictures of a played fight in which the person's own pilot stands before the foe, and those
        // near the foe in which the view turns too fast to follow.
        void Look()
        {
            if (!battle.FromBehind || battle.Over || battle.World.Tick == 0) return;
            Sword();
            float was = yaw;
            yaw = lens.transform.eulerAngles.y;
            Vector3 mine = lens.transform.InverseTransformPoint(battle.World.B[0].P.ToUnity()), theirs = lens.transform.InverseTransformPoint(battle.World.B[1].P.ToUnity());
            float apart = (mine - theirs).magnitude;
            if (apart > 16) return;
            if (apart <= 4)
            {
                near++;
                if (Mathf.Abs(Mathf.DeltaAngle(was, yaw)) * 30 > 180) turned++;
            }
            int band = apart <= 4 ? 0 : apart <= 8 ? 1 : 2;
            seen[band]++;
            float across = Mathf.Abs(mine.x / mine.z - theirs.x / theirs.z), up = Mathf.Abs(mine.y / mine.z - theirs.y / theirs.z);
            if (theirs.z < 0.3f || across < 0.4f / mine.z + 0.15f / theirs.z && up < 0.9f / mine.z) hidden[band]++;
        }

        readonly System.Text.StringBuilder swords = new System.Text.StringBuilder("t,x,y,z,me,foe\n");

        // Where the person's first blade is in every picture: across and up from 0 to 1, and metres before the lens.
        void Sword()
        {
            Vector3 at = battle.World.B[2].P.ToUnity(), seen = lens.WorldToViewportPoint(at);
            swords.AppendLine(string.Join(",", new[] { battle.World.Tick * Arena.Dt, seen.x, seen.y, seen.z, Vector3.Distance(at, battle.World.B[0].P.ToUnity()), Vector3.Distance(at, battle.World.B[1].P.ToUnity()) }.Select(v => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));
        }

        static bool Given(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;

        public static string Argument(string name, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }

        void Aim()
        {
            lens = Camera.main;
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            lens.targetTexture = target;
        }

        void Start()
        {
            Time.captureFramerate = 30;
            if (play || setup || drill >= 0)
            {
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
                InputSystem.AddDevice<Keyboard>().MakeCurrent();
                InputSystem.AddDevice<Mouse>().MakeCurrent();
            }
            Sounds.Muted = false;
            AudioRenderer.Start();
            sound = File.Create(Path.Combine(folder, "sound.f32"));
            image = new Texture2D(width, height, TextureFormat.RGB24, false);
            // An overlay canvas is drawn on the screen, not by the camera.
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
            {
                if (!canvas.isRootCanvas) continue;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = lens;
                canvas.planeDistance = 0.5f;
            }
        }

        // Points from the top left on a screen 1920 wide and 1247 high, the shape of -size 1512x982, clicked one after
        // the other every second: my person twice, the foe's, my kit, beside the list, the details, back.
        static readonly Vector2[] Clicks = { new Vector2(200, 870), new Vector2(200, 870), new Vector2(1740, 870), new Vector2(300, 936), new Vector2(60, 600), new Vector2(1700, 59), new Vector2(1136, 83) };

        void Click()
        {
            int step = Mathf.FloorToInt(Time.timeSinceLevelLoad) - 1;
            if (step < 0 || step >= Clicks.Length) return;
            float part = Time.timeSinceLevelLoad % 1;
            Vector2 at = Clicks[step] * (width / 1920f);
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(at.x, height - at.y) }.WithButton(MouseButton.Left, part > 0.3f && part < 0.6f));
        }

        // Clicks once in case a page is open, then strafes left and right, rises now and then, casts, changes
        // weapons, and strikes for two seconds out of three, every other time with the second button. Every
        // other of those times the first button stays down too, so that the second one comes in the middle of a strike.
        void Update()
        {
            if (setup && Time.timeSinceLevelLoad < Clicks.Length + 1) { Click(); return; }
            if (wait > 0 && Time.timeSinceLevelLoad > wait)
            {
                wait = 0;
                battle.Begin();
            }
            if (drill >= 0) Hold();
            if (trial && Turn()) return;
            if (!play) return;
            // By the clock of the fight, so that two films of one fight show the same moments.
            float t = battle.World.Tick * Arena.Dt;
            if (t <= 0 && !novice)
            {
                InputSystem.QueueStateEvent(Mouse.current, new MouseState().WithButton(MouseButton.Left, Time.timeSinceLevelLoad > 0.5f && Time.timeSinceLevelLoad < 0.7f));
                return;
            }
            if (novice) { Learn(t); return; }
            var keys = new KeyboardState(t % 6 < 3 ? Key.D : Key.A);
            if (t % 9 < 2) keys.Set(Key.W, true);
            float height = battle.World.B[0].P.Y;
            if (high > 0 ? height < high : t % 5 < 1) keys.Set(Key.Space, true);
            if (high > 0 && height > high + 1) keys.Set(Key.LeftShift, true);
            if (t % 4 < 0.2f) keys.Set(Key.E, true);
            if (t % 12 > 6 && t % 12 < 6.2f) keys.Set(Key.Digit2, true);
            if (t % 12 < 0.2f) keys.Set(Key.Digit1, true);
            InputSystem.QueueStateEvent(Keyboard.current, keys);
            InputSystem.QueueStateEvent(Mouse.current, new MouseState().WithButton(MouseButton.Left, t % 6 < 2 || t % 12 >= 8 && t % 12 < 11).WithButton(MouseButton.Right, t % 12 >= 3 && t % 12 < 5 || t % 12 >= 6.5f && t % 12 < 6.6f || t % 12 >= 9 && t % 12 < 11));
        }

        // Reads a page of the trial for two seconds and takes its first button, or clicks beside it when the fight is
        // only paused. Writes something where there is a place for it.
        bool Turn()
        {
            float t = battle.World.Tick * Arena.Dt;
            if (leave > 0 && t > leave) { leave = 0; battle.SendMessage("OnApplicationFocus", false); }
            if (pause > 0 && t > pause)
            {
                InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.Escape));
                if (battle.Paused) pause = 0;
                return true;
            }
            var button = FindAnyObjectByType<TrialView>().GetComponentInChildren<UnityEngine.UI.Button>();
            if (!button) { page = 0; return false; }
            page += Time.deltaTime;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            InputSystem.QueueStateEvent(Mouse.current, new MouseState().WithButton(MouseButton.Left, battle.Paused && !battle.Over && page > 2 && page < 2.2f));
            var field = FindAnyObjectByType<UnityEngine.UI.InputField>();
            if (field && page > 1) field.text = "试试看：能不能写字";
            if (battle.Paused && !battle.Over) return resumes = true;
            if (resumes) { resumes = false; page = 0; }     // the page is still there in the picture in which it is clicked away
            if (page < 2) return true;
            page = 0;
            button.onClick.Invoke();
            return true;
        }

        // Reads a sign for a second, then does it for a second. Walking to the middle needs the camera locked on
        // the foe, so it only goes forward.
        void Learn(float t)
        {
            string asks = battle.hud.Asks;
            if (asks != null) { reading = asks == asked ? reading + Time.deltaTime : 0; asked = asks; }
            else if (reading > 2) asked = null;
            else reading += Time.deltaTime;
            bool now = asked != null && reading > 1 && reading < 2.5f;
            if (battle.Partner != null && asked == "右键") now = reading > 2;
            if (now) known.Add(asked);
            if (now && asked == Coach.LetGo) resting = 2;
            bool again = known.Contains("左键") && (asks == null || asks == Coach.LetGo) && (resting -= Time.deltaTime) <= 0 && (steady || t % 3 < 2);      // what was learned is used from then on
            var keys = new KeyboardState();
            if (now && (asked == "W" || asked == "")) keys.Set(Key.W, true);
            if (now && asked == "E") keys.Set(Key.E, true);
            if (now && asked == "1") keys.Set(Key.Digit2, true);
            if (now && asked == "空格") keys.Set(Key.Space, true);
            if (now && asked == "Shift") keys.Set(Key.LeftShift, true);
            if (now && asked == "Esc") keys.Set(Key.Escape, true);
            if (battle.Paused)
            {
                if (paused < 1.5f && paused + Time.deltaTime >= 1.5f)       // reads the keys first, then the rest
                    FindObjectsByType<UnityEngine.UI.Button>().First(b => b.GetComponentInChildren<UnityEngine.UI.Text>()?.text == "详情").onClick.Invoke();
                paused += Time.deltaTime;
            }
            if (battle.Paused)
            {
                again = paused > 3 && paused < 3.2f;
                resting = 0.5f;     // the click that resumes is let go before the next one counts
            }
            InputSystem.QueueStateEvent(Keyboard.current, keys);
            InputSystem.QueueStateEvent(Mouse.current, new MouseState().WithButton(MouseButton.Left, again || now && asked == "左键").WithButton(MouseButton.Right, now && asked == "右键"));
        }

        // Pauses to read the page, clicks it away, and holds the key until the fight has gone on for a given time.
        void Hold()
        {
            float t = (float)saved / Time.captureFramerate;     // the drill slows the game's own clock
            InputSystem.QueueStateEvent(Mouse.current, new MouseState().WithButton(MouseButton.Left, t > 2 && t < 2.2f));
            var keys = new KeyboardState();
            keys.Set(Key.Escape, t > 1 && t < 1.1f);
            keys.Set(Key.K, t > 3.5f && !battle.Over && battle.World.Tick < release * 60);
            InputSystem.QueueStateEvent(Keyboard.current, keys);
        }

        void LateUpdate()
        {
            if (saved >= frames) return;
            if (live) KeepTime();
            var drawing = System.Diagnostics.Stopwatch.StartNew();
            lens.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            RenderTexture.active = null;
            // Reading the picture back waits for the graphics chip. A second time there is nothing to wait for, which tells how long the copying takes.
            double whole = drawing.Elapsed.TotalMilliseconds;
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            RenderTexture.active = null;
            Look();
            drawn.Add(Mathf.Max(0, (float)(2 * whole - drawing.Elapsed.TotalMilliseconds)));
            File.WriteAllBytes(Path.Combine(folder, saved.ToString("00000") + ".jpg"), image.EncodeToJPG(92));
            RecordSound();
            if (++saved < frames) return;
            string slowest = string.Join(", ", Enumerable.Range(0, frames).OrderByDescending(i => drawn[i]).Take(8).Select(i => $"{i}: {drawn[i]:0}"));
            drawn.Sort();
            if (seen.Sum() > 0) Debug.Log("Close: foe hidden in " + string.Join(", ", seen.Select((n, k) => $"{(n == 0 ? 0 : 100 * hidden[k] / n)}% of {n} up to {4 << k} m")) + $"; view turning faster than half a round a second in {(near == 0 ? 0 : 100 * turned / near)}% up to 4 m");
            Debug.Log($"Film: {frames} pictures of {width} x {height}, each drawn in {drawn[frames / 2]:0.0} ms (median), {drawn[frames * 99 / 100]:0.0} ms (99 in 100). Slowest, by number: {slowest}");
            sound.Dispose();
            File.WriteAllText(Path.Combine(folder, "swords.csv"), swords.ToString());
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
