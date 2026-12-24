using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Mindsea.Game.Editor
{
    /// <summary>Runs every pair of loadouts against each other without graphics, both sides under agent control.</summary>
    public static class Trials
    {
        [MenuItem("MindSea/Run Loadout Trials")]
        public static void Run()
        {
            Library.Scan();
            string[] names = Library.Kits.Where(k => k.Complete).Select(k => k.Name).ToArray();
            var report = new StringBuilder("Trials\n");
            foreach (string a in names) foreach (string b in names) report.AppendLine(Fight(a, b));
            Debug.Log(report.ToString());
        }

        static Loadout Load(string kit)
        {
            var build = new Build();
            build.Use(Library.FindKit(kit));
            return build.ToLoadout();
        }

        static string Fight(string a, string b)
        {
            try
            {
                var world = new Arena(Laws.Draft02, Load(a), Load(b));
                Spawn.Place(world, 12);
                var control = new AgentControl(AgentControl.Levels.Length - 1);
                int contacts = 0, wounds = 0;
                float fastest = 0;
                while (!world.Finished)
                {
                    world.Step(control.Read(world, 0), control.Read(world, 1));
                    contacts += world.ImpactCount;
                    for (int i = 0; i < world.ImpactCount; i++)
                    {
                        if (world.Impacts[i].Damage > 0) wounds++;
                        fastest = Mathf.Max(fastest, world.Impacts[i].Speed);
                    }
                }
                return $"{a} vs {b}: {world.Tick * Arena.Dt:0.0}s life {world.HP[0]:0.0}/{world.HP[1]:0.0} qi {world.Qi[0]:0}/{world.Qi[1]:0} contacts {contacts} wounds {wounds} fastest {fastest:0.0} m/s";
            }
            catch (FormatException e) { return $"{a} vs {b}: {e.Message}"; }
        }
    }
}
