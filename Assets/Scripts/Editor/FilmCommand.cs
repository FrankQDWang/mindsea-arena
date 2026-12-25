using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Mindsea.Game.Editor
{
    /// <summary>
    /// Films a battle from the command line, without -quit:
    /// Unity -batchmode -projectPath . -executeMethod Mindsea.Game.Editor.FilmCommand.Run -film folder [-frames 900] [-pair 听风,镇岳] [-play] [-opponent Agent|Partner|Dummy] [-level 0..2] [-guest 0|1|01 [-wait seconds]] [-setup] [-replay] [-save] [-drill 0..2 -release seconds]
    /// With -play, scripted key and mouse events play side A through the real controls. With -setup, the film
    /// shows the screen before the fight instead and clicks through it.
    /// With -guest, the given sides are open to outside agents, and the film runs no faster than real time. It
    /// shows the screen before the fight for -wait seconds first, so that they can join.
    /// With -drill, it plays that round of the drill and lets go of the key at the given second of the fight.
    /// With -replay, it shows the newest saved fight again.
    /// Filmed fights are not added to the player's own records unless -save is given.
    /// </summary>
    public static class FilmCommand
    {
        const string Key = "MindSea.Film";

        public static void Run()
        {
            Directory.CreateDirectory(Argument("-film", "Recordings"));
            EditorSceneManager.OpenScene("Assets/Scenes/Arena.unity");
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Hook()
        {
            // The first scene load happens before EnteredPlayMode, so the battle is restarted with our settings.
            EditorApplication.playModeStateChanged += change =>
            {
                if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                SessionState.EraseBool(Key);
                var battle = UnityEngine.Object.FindAnyObjectByType<Battle>();
                Library.Scan();
                string[] pair = Argument("-pair", "听风,初试").Split(',');
                for (int side = 0; side < 2; side++) battle.match.builds[side].Use(Library.FindKit(pair[side]));
                var film = new GameObject("Film").AddComponent<Film>();
                film.play = Given("-play");
                battle.match.playing = film.play;
                battle.keepRecords = Given("-save");
                battle.match.opponent = (Opponent)Enum.Parse(typeof(Opponent), Argument("-opponent", "Agent"));
                battle.match.level = int.Parse(Argument("-level", "2"));
                string guests = Argument("-guest", "");
                for (int side = 0; side < 2; side++) battle.match.guest[side] = guests.Contains(side.ToString());
                film.live = guests != "";
                film.wait = float.Parse(Argument("-wait", "0"), System.Globalization.CultureInfo.InvariantCulture);
                film.battle = battle;
                if (Given("-replay"))
                {
                    var saved = BattleRecord.List(1);
                    if (saved.Count == 0)
                    {
                        Debug.LogError("There is no saved fight to show");
                        EditorApplication.Exit(1);
                        return;
                    }
                    var newest = saved[0];
                    battle.Replay(newest.Key, newest.Value);
                }
                else if (Given("-drill"))
                {
                    film.drill = int.Parse(Argument("-drill", "0"));
                    film.release = float.Parse(Argument("-release", "1.5"), System.Globalization.CultureInfo.InvariantCulture);
                    battle.Practise(film.drill);
                }
                else if (Given("-setup") || Given("-wait")) battle.Choose();
                else battle.Begin();
                film.setup = Given("-setup");
                film.folder = Argument("-film", "Recordings");
                film.frames = int.Parse(Argument("-frames", "900"));
                film.done = () => EditorApplication.Exit(0);
            };
        }

        static bool Given(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;

        static string Argument(string name, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }
    }
}
