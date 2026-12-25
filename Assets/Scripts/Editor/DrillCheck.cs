using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Mindsea.Game.Editor
{
    /// <summary>
    /// Measures again whether every round of the drill still asks for a decision: never pressing loses, never
    /// letting go loses, and there is a stretch of at least a second in which letting go wins. Run it after
    /// every change of the laws, because the starts were picked by trying them out.
    /// </summary>
    public static class DrillCheck
    {
        [MenuItem("MindSea/Check Drill")]
        public static void Run()
        {
            Library.Scan();
            Loadout Load(string kit)
            {
                var build = new Build();
                build.Use(Library.FindKit(kit));
                return build.ToLoadout();
            }
            for (int round = 0; round < Drill.Rounds.Length; round++)
            {
                var drill = new Drill(round, Load(Drill.Own), Load(Drill.Foe));
                bool[] wins = Enumerable.Range(0, 301).Select(release => drill.Try(t => t < release).Won).ToArray();
                bool always = drill.Try(t => true).Won;
                int best = 0, end = 0, run = 0;
                for (int i = 0; i < wins.Length; i++)
                {
                    run = wins[i] ? run + 1 : 0;
                    if (run > best) { best = run; end = i; }
                }
                bool good = !wins[0] && !always && best >= 60;
                Debug.Log($"Drill round {round + 1} at {drill.Distance} m {(good ? "good" : "BROKEN")}: never {wins[0]}, always {always}, letting go wins from {(end - best + 1) / 60f:0.00} to {end / 60f:0.00} s");
            }
        }
    }
}
