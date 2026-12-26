using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// Two sets of six fights with one kit against two opponents, after one fight to get used to the keys.
    /// Where each fight starts is fixed beforehand, so everybody plays the same ones, and what the person did is
    /// written down for later. It can be left at any time and goes on with the next fight.
    /// </summary>
    public sealed class Trial
    {
        public const string Mine = "试打·锋盾";
        public const int Level = 2;             // the opponent holds the first key and aims at the person, nothing else
        const string Version = "锋盾两场-v1", LogFile = "rounds.json", StepFile = "steps.csv";

        public struct Round
        {
            public int Part, Number;            // Part 0 is the fight to get used to the keys
            public string Foe;
            public float Distance;
            public int Place;                   // 0: the person starts on the -Z side, 1: on the +Z side
            public Round(int part, int number, string foe, float distance, int place) { Part = part; Number = number; Foe = foe; Distance = distance; Place = place; }
        }

        const string First = "试打·并坠", Second = "试打·轻剑猛冲";
        public const int Fights = 6;            // in each part
        public static readonly Round[] Rounds =
        {
            new Round(0, 1, "听风", 12, 0),
            new Round(1, 1, First, 13.4f, 0), new Round(1, 2, First, 12.8f, 0), new Round(1, 3, First, 13.4f, 1),
            new Round(1, 4, First, 12.8f, 1), new Round(1, 5, First, 9.6f, 0), new Round(1, 6, First, 9.6f, 1),
            new Round(2, 1, Second, 15, 0), new Round(2, 2, Second, 10.6f, 0), new Round(2, 3, Second, 16.4f, 1),
            new Round(2, 4, Second, 11.8f, 1), new Round(2, 5, Second, 14.6f, 0), new Round(2, 6, Second, 16, 0),
        };

        /// <summary>One fight as it is written down. Seconds are of the fight, not of the clock.</summary>
        [Serializable]
        public sealed class Entry
        {
            public int Part, Number, Try;
            public string Foe, State, Reason;       // State: "running", "done" or "void". Reason: why it is void
            public float Distance;
            public int Place;
            public string Started, Folder, Laws;
            public string Result, End;              // Result: "win", "loss" or "draw". End: "knockout", "vein" or "time"
            public float Seconds, Life, FoeLife, VeinSeconds, FoeVeinSeconds;
            public bool Moved;                      // W, A, S or D at any time
            public float MoveSeconds, MoveShare, RiseSeconds;
            public int MovePresses;
            // What reached the techniques, where a tap counts longer than the finger was down, and then the finger itself.
            public float LeftSeconds, RightSeconds, LeftFingerSeconds, RightFingerSeconds;
            public int LeftPresses, RightPresses;
            public float FirstWeaponSeconds, SecondWeaponSeconds, BothWeaponsSeconds;
            public float VeinDistance, FoeDistance;     // averages. To the middle of the vein along the floor
            public int Pauses;
        }

        [Serializable] public sealed class Answer { public int Part; public string Text, Time; }
        [Serializable] sealed class Log { public string Trial = Version; public List<Entry> Rounds = new List<Entry>(); public List<Answer> Answers = new List<Answer>(); }

        /// <summary>Where everything is kept. Tests put it elsewhere.</summary>
        public static string Root = Path.Combine(Path.GetDirectoryName(Library.Own), "Trials");
        static string Folder => Path.Combine(Root, Version);

        readonly Log log;
        Entry now;
        StringBuilder steps;
        double veinWay, foeWay;
        InputFrame before;
        bool leftDown, rightDown;

        Trial(Log log) { this.log = log; }

        public static Trial Open()
        {
            Log log = null;
            string path = Path.Combine(Folder, LogFile);
            if (File.Exists(path))
            {
                try { log = JsonUtility.FromJson<Log>(File.ReadAllText(path)); }
                catch (ArgumentException) { File.Move(path, path + DateTime.Now.ToString(" yyyy-MM-dd HHmmss") + " 读不出来"); }
            }
            var trial = new Trial(log ?? new Log());
            foreach (Entry cut in trial.log.Rounds.Where(r => r.State == "running")) (cut.State, cut.Reason) = ("void", "程序中断");
            return trial;
        }

        bool Done(Round round) => log.Rounds.Any(e => e.State == "done" && e.Part == round.Part && e.Number == round.Number);
        /// <summary>Whether any fight was finished before.</summary>
        public bool Begun => log.Rounds.Any(e => e.State == "done");
        public bool Finished => Rounds.All(Done);
        public bool Running => now != null;
        /// <summary>The fight that is on, or else the next one.</summary>
        public Round Now { get; private set; }
        /// <summary>The next fight. Only while there is one.</summary>
        public Round Next => Rounds.First(r => !Done(r));
        /// <summary>The part whose fights are all done and about which nothing was asked yet, or 0.</summary>
        public int Unasked => new[] { 1, 2 }.FirstOrDefault(p => Rounds.Where(r => r.Part == p).All(Done) && !log.Answers.Any(a => a.Part == p));
        public int Wins(int part) => log.Rounds.Count(e => e.State == "done" && e.Part == part && e.Result == "win");

        public static string Title(Round round) => round.Part == 0 ? "熟悉按键" : PartName(round.Part) + "    第 " + round.Number + " 局，共 " + Fights + " 局";
        public static string PartName(int part) => part == 1 ? "第一场" : "第二场";

        /// <summary>Turns the stage half round, so that the person starts on the other side.</summary>
        public static void Turn(Arena world)
        {
            foreach (Body b in world.B) if (b != null) b.P = new System.Numerics.Vector3(-b.P.X, b.P.Y, -b.P.Z);
        }

        public void Begin(Laws laws)
        {
            Now = Next;
            now = new Entry
            {
                Part = Now.Part, Number = Now.Number, Foe = Now.Foe, Distance = Now.Distance, Place = Now.Place, State = "running", Laws = laws.Version,
                Try = 1 + log.Rounds.Count(e => e.Part == Now.Part && e.Number == Now.Number), Started = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            };
            log.Rounds.Add(now);
            steps = new StringBuilder("step,a.x,a.y,a.z,b.x,b.y,b.z\n");
            veinWay = foeWay = 0;
            before = default;
            leftDown = rightDown = false;
            Write();
        }

        public void Paused() { if (now != null) now.Pauses++; }

        /// <summary>Call right before every step, with what goes into it and what the fingers did since the last one.</summary>
        public void Before(Arena world, InputFrame input, IEnumerable<string> fingers)
        {
            foreach (string finger in fingers)
            {
                if (finger == "press,left") leftDown = true;
                if (finger == "release,left") leftDown = false;
                if (finger == "press,right") rightDown = true;
                if (finger == "release,right") rightDown = false;
            }
            System.Numerics.Vector3 a = world.B[0].P, b = world.B[1].P;
            steps.Append(world.Tick);
            foreach (float x in new[] { a.X, a.Y, a.Z, b.X, b.Y, b.Z }) steps.Append(',').Append(x.ToString("0.###", CultureInfo.InvariantCulture));
            steps.Append('\n');
            bool Walks(InputFrame f) => f.Move.X != 0 || f.Move.Z != 0;
            float dt = Arena.Dt;
            if (Walks(input)) { now.MoveSeconds += dt; if (!Walks(before)) now.MovePresses++; }
            if (input.Move.Y != 0) now.RiseSeconds += dt;
            if (input.Held) { now.LeftSeconds += dt; if (!before.Held) now.LeftPresses++; }
            if (input.Alt) { now.RightSeconds += dt; if (!before.Alt) now.RightPresses++; }
            if (leftDown) now.LeftFingerSeconds += dt;
            if (rightDown) now.RightFingerSeconds += dt;
            if (input.Focus == 1) now.FirstWeaponSeconds += dt; else if (input.Focus == 2) now.SecondWeaponSeconds += dt; else now.BothWeaponsSeconds += dt;
            System.Numerics.Vector3 vein = a - world.Laws.Vein;
            veinWay += Math.Sqrt(vein.X * vein.X + vein.Z * vein.Z);
            foeWay += (a - b).Length();
            before = input;
        }

        /// <summary>Ends the fight and keeps it, with the reason when it does not count.</summary>
        public void End(Arena world, BattleRecord record, string reason)
        {
            if (now == null) return;
            Entry entry = now;
            now = null;
            (entry.State, entry.Reason) = (reason == null ? "done" : "void", reason);
            if (world.Tick > 0)
            {
                record.Finish(world);
                BattleReport report = record.Report;
                (entry.Seconds, entry.Life, entry.FoeLife, entry.VeinSeconds, entry.FoeVeinSeconds) = (report.Seconds, report.Sides[0].Life, report.Sides[1].Life, report.Sides[0].VeinHeld, report.Sides[1].VeinHeld);
                if (reason == null) (entry.Result, entry.End) = (world.Winner == 0 ? "win" : world.Winner == 1 ? "loss" : "draw", report.End);
                entry.Moved = entry.MovePresses > 0;
                entry.MoveShare = entry.MoveSeconds / (world.Tick * Arena.Dt);
                (entry.VeinDistance, entry.FoeDistance) = ((float)(veinWay / world.Tick), (float)(foeWay / world.Tick));
                string name = entry.Part + "-" + entry.Number + (entry.Try > 1 ? " 第" + entry.Try + "次" : "") + (reason == null ? "" : " 作废");
                Keep(() =>
                {
                    entry.Folder = Path.GetFileName(record.Save(Folder, name));
                    File.WriteAllText(Path.Combine(Folder, entry.Folder, StepFile), steps.ToString());
                });
            }
            Write();
        }

        public void Tell(int part, string text)
        {
            log.Answers.Add(new Answer { Part = part, Text = text, Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") });
            Write();
        }

        // Written beside the old one first, so that a crash never leaves half a list.
        void Write() => Keep(() =>
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, LogFile), draft = path + ".new";
            File.WriteAllText(draft, JsonUtility.ToJson(log, true));
            if (File.Exists(path)) File.Replace(draft, path, null); else File.Move(draft, path);
        });

        static void Keep(Action write)
        {
            try { write(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogWarning("试打记录没有存下来：" + e.Message); }
        }
    }
}
