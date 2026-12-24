using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Mindsea.Game.Editor
{
    /// <summary>
    /// Films a battle from the command line, without -quit:
    /// Unity -batchmode -projectPath . -executeMethod Mindsea.Game.Editor.FilmCommand.Run -film folder [-frames 900] [-pair 听风,镇岳] [-play]
    /// With -play, scripted key and mouse events play side A through the real controls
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
                string[] pair = Argument("-pair", battle.playerLoadout + "," + battle.agentLoadout).Split(',');
                battle.playerLoadout = pair[0];
                battle.agentLoadout = pair[1];
                var film = new GameObject("Film").AddComponent<Film>();
                film.play = Array.IndexOf(Environment.GetCommandLineArgs(), "-play") >= 0;
                battle.watch = !film.play;
                battle.Restart();
                battle.view.MouseCaptured = film.play;
                film.folder = Argument("-film", "Recordings");
                film.frames = int.Parse(Argument("-frames", "900"));
                film.done = () => EditorApplication.Exit(0);
            };
        }

        static string Argument(string name, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }
    }
}
