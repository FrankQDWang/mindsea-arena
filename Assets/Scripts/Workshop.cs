using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// The creation tools of mindsea-forge, which come with a packaged game. Only when the person asks for it
    /// are they put into ~/MindSea, where the person's own agent uses them. The tool does the placing itself.
    /// </summary>
    public static class Workshop
    {
        const int Patience = 30000;     // milliseconds

        public sealed class Outcome
        {
            public bool Done;
            public string Text = "";    // for the person
            public string Say = "";     // what the person can send to their agent
        }

        static string Folder => Path.Combine(Application.streamingAssetsPath, "Forge");
        static string Tool => Path.Combine(Folder, Application.platform == RuntimePlatform.WindowsPlayer ? "forge.exe" : "forge");

        /// <summary>False in a game that was packaged without the tools.</summary>
        public static bool Here => File.Exists(Tool);
        public static string Home => Path.GetDirectoryName(Library.Own);

        public static Task<Outcome> Install()
        {
            string tool = Tool, folder = Folder;    // Unity answers for its paths on the main thread only
            return Task.Run(() => Run(tool, folder));
        }

        static Outcome Run(string tool, string folder)
        {
            try
            {
                using (var process = Process.Start(new ProcessStartInfo(tool, "install")
                {
                    WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8,
                }))
                {
                    Task<string> said = process.StandardOutput.ReadToEndAsync(), wrong = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(Patience))
                    {
                        process.Kill();
                        return new Outcome { Text = "创造工具没有回应，没有放好。再点一次试试" };
                    }
                    if (process.ExitCode != 0) return new Outcome { Text = "没有放好：" + wrong.Result.Trim() };
                    // The last line is for the agent, the ones before it for the person.
                    string[] lines = said.Result.Split('\n').Select(l => l.Trim()).Where(l => l != "").ToArray();
                    return new Outcome { Done = true, Text = string.Join("\n", lines.Take(lines.Length - 1)), Say = lines.LastOrDefault() ?? "" };
                }
            }
            catch (Exception e) when (e is Win32Exception || e is IOException || e is InvalidOperationException) { return new Outcome { Text = "没有放好：" + e.Message }; }
        }
    }
}
