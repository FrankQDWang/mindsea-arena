using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Mindsea.Game.Editor
{
    /// <summary>
    /// Films a battle from the command line, without -quit:
    /// Unity -batchmode -projectPath . -executeMethod Mindsea.Game.Editor.FilmCommand.Run -film folder [-frames 900] [-pair 听风,镇岳] [-first HeHun] [-second MoWengui] [-play] [-opponent Agent|Partner|Dummy] [-level 0..2] [-guest 0|1|01 [-wait seconds]] [-setup] [-replay] [-save] [-drill 0..2 -release seconds] [-size 1280x720]
    /// With -play, scripted key and mouse events play side A through the real controls. With -setup, the film
    /// shows the screen before the fight instead and clicks through it.
    /// With -guest, the given sides are open to outside agents, and the film runs no faster than real time. It
    /// shows the screen before the fight for -wait seconds first, so that they can join.
    /// With -drill, it plays that round of the drill and lets go of the key at the given second of the fight.
    /// With -replay, it shows the newest saved fight again.
    /// It ends with a line in the log that says how long the pictures took to draw at that size.
    /// A Mac build made with -filmable takes the same arguments, with -batchmode it opens no window.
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
                Film.Begin(EditorApplication.Exit);
            };
        }

        static string Argument(string name, string fallback) => Film.Argument(name, fallback);
    }
}
