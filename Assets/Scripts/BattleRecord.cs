using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using V = System.Numerics.Vector3;

namespace Mindsea.Game
{
    // Field names shared with the engine's own duel report keep that report's names.
    [Serializable] public sealed class Wound { public float Time; public string By; public float Damage; }

    [Serializable]
    public sealed class WeaponReport
    {
        public string File, From;       // From: the kit file it was taken from, to know what to improve
        public int Hits, NearMisses;    // a near miss passes within 2 m of the foe, faster than 3 m/s
        public float Damage, ClosestMiss = -1, OutOfControl;
    }

    [Serializable]
    public sealed class SideReport
    {
        public string Name, PlayedBy, BodyFrom, SpellFrom;
        public float Life, SelfDamage, SpellDamage, AverageQi, OutOfQi;
        public float VeinHeld;          // seconds spent as the only pilot in the vein
        public int Casts;
        public List<Wound> Wounds = new List<Wound>();
        public List<WeaponReport> Weapons = new List<WeaponReport>();
        public List<TalismanReport> Talismans = new List<TalismanReport>();
    }

    [Serializable] public sealed class TalismanReport { public string File, From; public List<float> Times = new List<float>(); }

    [Serializable] public sealed class LawValue { public string Name; public float Value; }

    [Serializable]
    public sealed class BattleReport
    {
        public string LawsVersion, Winner;
        public LawValue[] LawOverrides;     // fields of Laws.Draft02 that the player's movement choice changed
        public int Ticks;
        public bool Finished;           // false when time ran out
        public bool Turned;             // the stage was turned half round, so side a began on the +Z side
        public string End;              // "knockout", "vein" or "time"
        public float Seconds, Distance, AverageDistance;
        public float StartLife;         // of both sides; 0 in older records, which all began with full life
        public SideReport[] Sides = { new SideReport(), new SideReport() };
        public Match Choices;
        public Smoothness Picture = new Smoothness();
    }

    /// <summary>How fast the pictures came during a fight, in milliseconds of real time.</summary>
    [Serializable] public sealed class Smoothness { public int Frames, Width, Height; public float Typical, Slow, Worst; }

    /// <summary>
    /// Watches one fight and writes it down, for the player, for an agent that improves the techniques,
    /// and for watching it again. Reads the world and never changes it.
    /// </summary>
    public sealed class BattleRecord
    {
        public static string Root => Path.Combine(Path.GetDirectoryName(Library.Own), "Battles");
        const string ReportFile = "battle.json", InputFile = "inputs.csv", TraceFile = "trace.csv", EventFile = "events.csv", KeyFile = "keys.csv";

        public readonly BattleReport Report = new BattleReport();
        readonly Loadout[] loadouts;
        readonly StringBuilder inputs = new StringBuilder("aim.x,aim.y,aim.z,move.x,move.y,move.z,held,alt,focus,cast,(the same for side b)\n");
        readonly StringBuilder trace = new StringBuilder();
        readonly StringBuilder events = new StringBuilder("t,side,event,what,amount,left\n");
        readonly InputFrame[] pressed = new InputFrame[2];
        readonly bool[] lost;
        readonly List<float> frames = new List<float>();
        int holder = -1, jammed, saturated;
        readonly float[] life = new float[2], last, near;
        readonly int weaponEnd;
        double apart;

        public BattleRecord(Arena world, Loadout[] loadouts, Match match, float distance)
        {
            this.loadouts = loadouts;
            weaponEnd = 2 + 2 * world.WeaponSlots;
            last = new float[weaponEnd];
            lost = new bool[weaponEnd];
            near = Enumerable.Repeat(float.NaN, weaponEnd).ToArray();
            Report.LawsVersion = world.Laws.Version;
            Report.Distance = distance;
            Report.StartLife = world.HP[0];
            Report.LawOverrides = match.feel == 1 ? new LawValue[0] : new[]
            {
                new LawValue { Name = nameof(Laws.PilotAcceleration), Value = world.Laws.PilotAcceleration },
                new LawValue { Name = nameof(Laws.PilotDrag), Value = world.Laws.PilotDrag },
            };
            Report.Choices = JsonUtility.FromJson<Match>(JsonUtility.ToJson(match));
            for (int side = 0; side < 2; side++)
            {
                life[side] = world.HP[side];
                SideReport report = Report.Sides[side];
                Build build = match.builds[side];
                report.Name = loadouts[side].Name;
                report.PlayedBy = side == 0 && match.playing ? Battle.Person : "Agent（" + AgentControl.Levels[side == 0 ? AgentControl.Levels.Length - 1 : match.level] + "）";
                report.BodyFrom = build[2]?.Id ?? "";
                report.SpellFrom = build[3]?.Id ?? "";
                string[] weapons = Enumerable.Range(0, 2).Select(i => build[i]).Where(p => p != null).Select(p => p.Id).ToArray();
                string[] talismans = Enumerable.Range(4, 2).Select(i => build[i]).Where(p => p != null).Select(p => p.Id).ToArray();
                for (int i = 0; i < loadouts[side].Weapons.Length; i++) report.Weapons.Add(new WeaponReport { File = WeaponFile(loadouts[side], i), From = weapons.ElementAtOrDefault(i) });
                for (int i = 0; i < loadouts[side].Talismans.Length; i++) report.Talismans.Add(new TalismanReport { File = TalismanFile(loadouts[side], i), From = talismans.ElementAtOrDefault(i) });
            }
        }

        static string WeaponFile(Loadout loadout, int i) => i + 1 + "." + loadout.Weapons[i].Material.Id + ".mind";

        static string FieldFile(Loadout loadout) => loadout.FieldOnSelf ? Part.FieldOnSelf : Part.FieldAlongAim;

        static string TalismanFile(Loadout loadout, int i)
        {
            int target = loadout.Talismans[i].Target;
            return "talisman" + (i + 1) + "." + (target == Talisman.Self ? "self" : target == Talisman.Spell ? "spell" : target.ToString()) + ".mind";
        }

        /// <summary>What went into every step so far, for both sides.</summary>
        public readonly List<InputFrame>[] Given = { new List<InputFrame>(), new List<InputFrame>() };

        /// <summary>Call with the inputs right before every step.</summary>
        public void Before(Arena world, InputFrame a, InputFrame b)
        {
            Given[0].Add(a);
            Given[1].Add(b);
            Write(inputs, a);
            inputs.Append(',');
            Write(inputs, b);
            inputs.Append('\n');
            Effective(world, 0, a);
            Effective(world, 1, b);
            if (world.Tick % 6 == 0) Trace(world);
        }

        // What reached the techniques: a tap counts longer than the finger was down.
        void Effective(Arena world, int side, InputFrame now)
        {
            InputFrame was = pressed[side];
            if (now.Focus != was.Focus || world.Tick == 0) Note(world, side, "focus," + now.Focus);
            if (now.Held != was.Held) Note(world, side, (now.Held ? "on" : "off") + ",held");
            if (now.Alt != was.Alt) Note(world, side, (now.Alt ? "on" : "off") + ",alt");
            pressed[side] = now;
        }

        /// <summary>One line of events.csv: the event, and what it is about.</summary>
        public void Note(Arena world, int side, string words)
        {
            Number(events, world.Tick * Arena.Dt);
            events.Append(side == 0 ? ",a," : ",b,").Append(words).Append('\n');
        }

        public void Launched(Arena world, int blade) => Note(world, blade & 1, "launch," + Report.Sides[blade & 1].Weapons[blade / 2 - 1].File);

        /// <summary>Call right after every step.</summary>
        public void After(Arena world)
        {
            float time = Round(world.Tick * Arena.Dt);
            for (int i = 0; i < world.ImpactCount; i++)
            {
                Impact hit = world.Impacts[i];
                if (hit.Damage <= 0) continue;
                float damage = Mathf.Min(hit.Damage, life[hit.Body]);
                life[hit.Body] -= damage;
                int from = hit.Other & 1;
                bool spell = hit.Other >= weaponEnd;
                SideReport attacker = Report.Sides[from];
                WeaponReport weapon = spell ? null : attacker.Weapons[hit.Other / 2 - 1];
                Report.Sides[hit.Body].Wounds.Add(new Wound { Time = time, By = (from == 0 ? "a/" : "b/") + (spell ? "spell.mind" : weapon.File), Damage = Round(damage) });
                Note(world, hit.Body, "hurt," + (from == 0 ? "a/" : "b/") + (spell ? "spell.mind" : weapon.File) + "," + Text(damage) + "," + Text(life[hit.Body]));
                if (from == hit.Body) attacker.SelfDamage += damage;
                else if (spell) attacker.SpellDamage += damage;
                else
                {
                    weapon.Hits++;
                    weapon.Damage += damage;
                    near[hit.Other] = float.NaN;
                    last[hit.Other] = 0;    // leaving after a hit is not a miss
                }
            }
            for (int i = 0; i < world.EventCount; i++)
            {
                WorldEvent e = world.Events[i];
                if (e.Kind == EventKind.Cast)
                {
                    Report.Sides[e.Side].Casts++;
                    Note(world, e.Side, "cast,spell.mind");
                }
                if (e.Kind == EventKind.Field)
                {
                    Report.Sides[e.Side].Casts++;
                    Note(world, e.Side, "cast," + FieldFile(loadouts[e.Side]));
                }
                if (e.Kind == EventKind.Burst) Note(world, e.Side, "burst,spell.mind");
                if (e.Kind == EventKind.Talisman)
                {
                    TalismanReport talisman = Report.Sides[e.Side].Talismans[e.Index];
                    talisman.Times.Add(time);
                    Note(world, e.Side, "talisman," + talisman.File + ",," + (world.Laws.TalismanUses - talisman.Times.Count));
                }
            }
            if (world.VeinHolder != holder)
            {
                if (holder >= 0) Note(world, holder, "vein,lost");
                holder = world.VeinHolder;
                if (holder >= 0) Note(world, holder, "vein,held");
            }
            if (world.SaturatedTicks != saturated) Note(world, 0, "physics,saturated");
            saturated = world.SaturatedTicks;
            if (world.JammedTicks != jammed) Note(world, 0, "physics,jammed");
            jammed = world.JammedTicks;
            for (int k = 2; k < weaponEnd; k++) if (world.B[k] != null) Follow(world, k);
            for (int side = 0; side < 2; side++)
            {
                Report.Sides[side].AverageQi += world.Qi[side] / world.Laws.Qi;
                if (world.Qi[side] < 0.05f * world.Laws.Qi) Report.Sides[side].OutOfQi++;
            }
            apart += (world.B[0].P - world.B[1].P).Length();
        }

        void Follow(Arena world, int k)
        {
            WeaponReport weapon = Report.Sides[k & 1].Weapons[k / 2 - 1];
            if (lost[k] == Readings.Linked(world, k))
            {
                lost[k] = !lost[k];
                Note(world, k & 1, (lost[k] ? "lost," : "regained,") + weapon.File);
            }
            Body blade = world.B[k], foe = world.B[1 - (k & 1)];
            float distance = (blade.P - foe.P).Length();
            if (distance < last[k]) near[k] = distance;
            else
            {
                if (near[k] < 2 && (blade.Velocity - foe.Velocity).Length() > 3)
                {
                    weapon.NearMisses++;
                    if (weapon.ClosestMiss < 0 || near[k] < weapon.ClosestMiss) weapon.ClosestMiss = Round(near[k], 100);
                }
                near[k] = float.NaN;
            }
            last[k] = distance;
            if (lost[k] || world.Qi[k & 1] <= 0) weapon.OutOfControl++;
        }

        /// <summary>Call for every picture drawn while the fight runs, with the real time since the one before.</summary>
        public void Drawn(float seconds) => frames.Add(seconds * 1000);

        // Half of the pictures came faster than Typical, and one in a hundred slower than Slow.
        void Smooth()
        {
            if (frames.Count == 0) return;
            frames.Sort();
            Report.Picture = new Smoothness
            {
                Frames = frames.Count, Width = Screen.width, Height = Screen.height,
                Typical = Round(frames[frames.Count / 2]), Slow = Round(frames[frames.Count * 99 / 100]), Worst = Round(frames[frames.Count - 1]),
            };
        }

        /// <summary>Completes the report. Write it to disk with Save.</summary>
        public void Finish(Arena world)
        {
            Smooth();
            Report.Ticks = world.Tick;
            Report.Seconds = Round(world.Tick * Arena.Dt);
            Report.AverageDistance = Round((float)(apart / world.Tick));
            bool fell = world.HP[0] <= 0 || world.HP[1] <= 0, vein = VeinView.Share(world, 0) >= 1 || VeinView.Share(world, 1) >= 1;
            Report.Finished = fell || vein;
            Report.End = fell ? "knockout" : vein ? "vein" : "time";
            Report.Winner = world.Winner < 0 ? "" : world.Winner == 0 ? "a" : "b";
            for (int side = 0; side < 2; side++)
            {
                SideReport report = Report.Sides[side];
                report.Life = world.HP[side];       // exact, so a replay can be checked against it
                report.VeinHeld = Round(world.VeinHeld[side] * Arena.Dt);
                report.SelfDamage = Round(report.SelfDamage);
                report.SpellDamage = Round(report.SpellDamage);
                report.AverageQi = Round(report.AverageQi / world.Tick, 100);
                report.OutOfQi = Round(report.OutOfQi / world.Tick, 100);
                foreach (WeaponReport weapon in report.Weapons)
                {
                    weapon.Damage = Round(weapon.Damage);
                    weapon.OutOfControl = Round(weapon.OutOfControl / world.Tick, 100);
                }
            }
        }

        /// <summary>Writes the fight to its own folder under Root and returns the path.</summary>
        public string Save() => Save(Root, DateTime.Now.ToString("yyyy-MM-dd HHmmss ") + Report.Sides[0].Name + " 对 " + Report.Sides[1].Name);

        public string Save(string root, string name)
        {
            string draft = Path.Combine(root, "." + name), folder = Path.Combine(root, name);
            for (int side = 0; side < 2; side++)
            {
                string kit = Path.Combine(draft, side == 0 ? "a" : "b");
                Directory.CreateDirectory(kit);
                foreach (KeyValuePair<string, string> file in Files(loadouts[side])) File.WriteAllText(Path.Combine(kit, file.Key), file.Value);
            }
            File.WriteAllText(Path.Combine(draft, ReportFile), JsonUtility.ToJson(Report, true));
            File.WriteAllText(Path.Combine(draft, InputFile), inputs.ToString());
            File.WriteAllText(Path.Combine(draft, TraceFile), trace.ToString());
            File.WriteAllText(Path.Combine(draft, EventFile), events.ToString());
            Directory.Move(draft, folder);      // so nobody ever reads half a fight
            return folder;
        }

        /// <summary>Adds what each press of the second key changed, which is known a moment after the fight.</summary>
        public static void SaveKeys(string folder, KeyReview keys) => File.WriteAllText(Path.Combine(folder, KeyFile), keys.Csv());

        static IEnumerable<KeyValuePair<string, string>> Files(Loadout loadout)
        {
            for (int i = 0; i < loadout.Weapons.Length; i++) yield return Pair(WeaponFile(loadout, i), loadout.Weapons[i].Technique);
            if (loadout.Body != null) yield return Pair("body.mind", loadout.Body);
            if (loadout.Spell != null) yield return Pair("spell.mind", loadout.Spell);
            if (loadout.Field != null) yield return Pair(FieldFile(loadout), loadout.Field);
            for (int i = 0; i < loadout.Talismans.Length; i++) yield return Pair(TalismanFile(loadout, i), loadout.Talismans[i].Script);
        }

        static KeyValuePair<string, string> Pair(string name, string text) => new KeyValuePair<string, string>(name, text);

        // The same columns as the engine's own trace.
        void Trace(Arena world)
        {
            if (world.Tick == 0)
            {
                trace.Append('t');
                for (int side = 0; side < 2; side++)
                {
                    string who = side == 0 ? "a" : "b";
                    trace.Append($",{who}.hp,{who}.qi,{who}.vein,{who}.incoming");
                    foreach (int k in Bodies(world, side))
                    {
                        string body = who + "." + (k < 2 ? "pilot" : k < weaponEnd ? k / 2 + "." + world.B[k].Material.Id : "spell");
                        foreach (string axis in new[] { "x", "y", "z", "vx", "vy", "vz" }) trace.Append(',').Append(body).Append('.').Append(axis);
                    }
                }
                trace.Append('\n');
            }
            Number(trace, world.Tick * Arena.Dt);
            for (int side = 0; side < 2; side++)
            {
                Number(trace.Append(','), world.HP[side]);
                Number(trace.Append(','), world.Qi[side]);
                Number(trace.Append(','), world.VeinHeld[side] * Arena.Dt);
                trace.Append(world.Echo[side].Valid ? ",1" : ",0");
                foreach (int k in Bodies(world, side))
                {
                    Body body = world.B[k];
                    if (body == null) { trace.Append(",,,,,,"); continue; }
                    foreach (float x in new[] { body.P.X, body.P.Y, body.P.Z, body.Velocity.X, body.Velocity.Y, body.Velocity.Z }) Number(trace.Append(','), x);
                }
            }
            trace.Append('\n');
        }

        IEnumerable<int> Bodies(Arena world, int side)
        {
            yield return side;
            for (int slot = 1; slot <= loadouts[side].Weapons.Length; slot++) yield return side + 2 * slot;
            if (world.SpellIndex(side) >= 0) yield return world.SpellIndex(side);
        }

        static string Text(float x) => x.ToString("0.###", CultureInfo.InvariantCulture);
        static void Number(StringBuilder to, float x) => to.Append(Text(x));
        static float Round(float x, int parts = 10) => Mathf.Round(x * parts) / parts;

        // Nine digits bring back the same float, which an exact replay needs.
        static void Write(StringBuilder to, InputFrame f)
        {
            foreach (float x in new[] { f.Aim.X, f.Aim.Y, f.Aim.Z, f.Move.X, f.Move.Y, f.Move.Z }) to.Append(x.ToString("G9", CultureInfo.InvariantCulture)).Append(',');
            to.Append(f.Held ? "1," : "0,").Append(f.Alt ? "1," : "0,").Append(f.Focus).Append(f.Cast ? ",1" : ",0");
        }

        // Reading back ---------------------------------------------------------------------

        // Fights under these end the same under the laws of today. Fields came with draft.11, and nobody had one before.
        static readonly string[] Alike = { "0.2-draft.10", "0.2-draft.11" };

        /// <summary>A fight only runs the same under the laws it was fought with, or under laws that leave it alone.</summary>
        public static bool CanReplay(BattleReport fight)
        {
            string then = fight.LawsVersion.Split('+')[0], now = Laws.Draft02.Version.Split('+')[0];
            return then == now || Alike.Contains(then) && Alike.Contains(now);
        }

        /// <summary>Saved fights, newest first. One that cannot be read is left out.</summary>
        public static List<KeyValuePair<string, BattleReport>> List(int most, string root = null)
        {
            root = root ?? Root;
            var found = new List<KeyValuePair<string, BattleReport>>();
            if (!Directory.Exists(root)) return found;
            foreach (string folder in Directory.GetDirectories(root).Where(d => !Path.GetFileName(d).StartsWith(".")).OrderByDescending(d => d, StringComparer.Ordinal).Take(most))
            {
                try { found.Add(new KeyValuePair<string, BattleReport>(folder, JsonUtility.FromJson<BattleReport>(File.ReadAllText(Path.Combine(folder, ReportFile))))); }
                catch (Exception e) when (e is IOException || e is ArgumentException) { }
            }
            return found;
        }

        public static Loadout ReadLoadout(string folder, int side, string name)
        {
            return Loadout.FromFiles(name, Directory.GetFiles(Path.Combine(folder, side == 0 ? "a" : "b"))
                .Select(f => new KeyValuePair<string, string>(Path.GetFileName(f), File.ReadAllText(f))));
        }

        public static InputFrame[][] ReadInputs(string folder)
        {
            string[][] rows = File.ReadLines(Path.Combine(folder, InputFile)).Skip(1).Select(l => l.Split(',')).ToArray();
            return new[] { rows.Select(r => Read(r, 0)).ToArray(), rows.Select(r => Read(r, 10)).ToArray() };
        }

        static InputFrame Read(string[] row, int at)
        {
            float F(int i) => float.Parse(row[at + i], NumberStyles.Float, CultureInfo.InvariantCulture);
            return new InputFrame
            {
                Aim = new V(F(0), F(1), F(2)), Move = new V(F(3), F(4), F(5)),
                Held = row[at + 6] == "1", Alt = row[at + 7] == "1", Focus = int.Parse(row[at + 8]), Cast = row[at + 9] == "1",
            };
        }
    }
}
