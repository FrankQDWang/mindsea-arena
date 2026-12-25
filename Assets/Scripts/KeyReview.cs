using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using V = System.Numerics.Vector3;

namespace Mindsea.Game
{
    /// <summary>
    /// What each press of the second key changed, found after the fight: the fight is run again from the
    /// start with that one press left out and everything else as it was. Only the moment after the press is
    /// compared, because later on the person would have done something else too.
    /// </summary>
    public sealed class KeyReview
    {
        public const int Window = 90;       // ticks after the press that are compared
        const float Moved = 0.01f;          // metres
        const float Matters = 1;            // life

        public struct Press
        {
            public int Tick, Until;         // the key was on from Tick up to, not including, Until
            public int Heard;               // ticks until one of the person's bodies moved another way, or -1
            public int Clash;               // ticks until blades met that would not have met by then, or -1
            public float Spared, Dealt;     // life that the press saved, and life that it cost the foe
        }

        public readonly List<Press> Presses = new List<Press>();

        // What there is to compare, tick by tick.
        sealed class Course
        {
            public readonly List<float[]> Life = new List<float[]>();
            public readonly List<V[]> At = new List<V[]>();
            public readonly List<bool> Met = new List<bool>();
        }

        readonly Func<Arena> start;
        readonly Func<IPilotControl> foe;
        readonly InputFrame[] person;

        /// <param name="start">Makes the world as it was before the first step.</param>
        /// <param name="foe">Makes a fresh pilot for the other side, which answers what it sees.</param>
        public KeyReview(Func<Arena> start, InputFrame[] person, Func<IPilotControl> foe)
        {
            this.start = start;
            this.person = person;
            this.foe = foe;
        }

        /// <summary>Takes a second or so, and touches nothing on stage. Stops early when asked to.</summary>
        public void Run(Func<bool> cancelled)
        {
            var spans = new List<(int From, int To)>();
            for (int i = 0; i < person.Length; i++)
            {
                if (!person[i].Alt || i > 0 && person[i - 1].Alt) continue;
                int to = i;
                while (to < person.Length && person[to].Alt) to++;
                spans.Add((i, to));
            }
            if (spans.Count == 0) return;
            Course real = Fight(person.Length, 0, 0, 0, cancelled);
            var found = new Press[spans.Count];
            Parallel.For(0, spans.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) }, i =>
            {
                if (cancelled()) return;
                (int from, int to) = spans[i];
                Course other = Fight(from + Window, from, to, from, cancelled);
                found[i] = Compare(real, other, from, to);
            });
            if (!cancelled()) Presses.AddRange(found);
        }

        // Runs the fight up to a tick with the key let go in a span, and keeps what happened after a tick.
        Course Fight(int until, int from, int to, int keep, Func<bool> cancelled)
        {
            var course = new Course();
            Arena world = start();
            IPilotControl other = foe();
            while (!world.Finished && world.Tick < until)
            {
                if (world.Tick % 300 == 0 && cancelled()) break;
                InputFrame mine = world.Tick < person.Length ? person[world.Tick] : default;
                if (world.Tick >= from && world.Tick < to) mine.Alt = false;
                int tick = world.Tick;
                world.Step(mine, other.Read(world, 1));
                if (tick < keep) continue;
                course.Life.Add(new[] { world.HP[0], world.HP[1] });
                course.At.Add(Enumerable.Range(0, world.B.Length / 2).Select(k => world.B[2 * k]?.P ?? V.Zero).ToArray());
                course.Met.Add(Met(world, 0));
            }
            return course;
        }

        /// <summary>Whether a blade of this side touched a blade or spell of the other one in the last step.</summary>
        public static bool Met(Arena world, int side)
        {
            for (int i = 0; i < world.ImpactCount; i++)
            {
                Impact hit = world.Impacts[i];
                if (hit.Body >= 2 && hit.Other >= 2 && (hit.Body & 1) != (hit.Other & 1)) return true;
            }
            return false;
        }

        static Press Compare(Course real, Course other, int from, int to)
        {
            var press = new Press { Tick = from, Until = to, Heard = -1, Clash = -1 };
            int last = Math.Min(Math.Min(real.Life.Count - from, other.Life.Count), Window);
            bool metAnyway = false;
            for (int i = 0; i < last; i++)
            {
                if (press.Heard < 0 && real.At[from + i].Zip(other.At[i], (a, b) => (a - b).Length()).Max() > Moved) press.Heard = i;
                metAnyway |= other.Met[i];
                if (press.Clash < 0 && press.Heard >= 0 && real.Met[from + i] && !metAnyway) press.Clash = i;
            }
            if (last <= 0) return press;
            // A fight that ended in the meantime keeps its last word.
            float[] now = real.Life[Math.Min(from + Window, real.Life.Count) - 1], then = other.Life[other.Life.Count - 1];
            press.Spared = now[0] - then[0];
            press.Dealt = then[1] - now[1];
            return press;
        }

        /// <summary>A line or two for the result page, or an empty text if the key was never pressed.</summary>
        public string Words()
        {
            if (Presses.Count == 0) return "";
            int less = Presses.Count(p => p.Spared >= Matters), more = Presses.Count(p => p.Spared <= -Matters), hurt = Presses.Count(p => p.Dealt >= Matters), deaf = Presses.Count(p => p.Heard < 0);
            var parts = new List<string>();
            if (less > 0) parts.Add(less + " 次少挨了血");
            if (more > 0) parts.Add(more + " 次多挨了血");
            if (hurt > 0) parts.Add(hurt + " 次多打中了对手");
            if (deaf > 0) parts.Add(deaf + " 次没改变什么");
            string text = "右键按了 " + Presses.Count + " 次" + (parts.Count == 0 ? "，和不按差不多" : "：" + string.Join("，", parts)) + "。";
            Press best = Presses.OrderByDescending(p => p.Spared).First();
            if (best.Spared >= Matters) text += "最值的是第 " + (best.Tick * Arena.Dt).ToString("0", CultureInfo.InvariantCulture) + " 秒，少挨 " + best.Spared.ToString("0", CultureInfo.InvariantCulture) + " 血。";
            return text;
        }

        /// <summary>For the folder of the fight. Times are in seconds, and empty where nothing happened.</summary>
        public string Csv()
        {
            string Number(float x) => x.ToString("0.###", CultureInfo.InvariantCulture);
            string After(int ticks) => ticks < 0 ? "" : Number(ticks * Arena.Dt);
            var text = new StringBuilder("press,release,heard_after,clash_after,life_saved,extra_damage\n");
            foreach (Press p in Presses) text.Append(string.Join(",", Number(p.Tick * Arena.Dt), Number(p.Until * Arena.Dt), After(p.Heard), After(p.Clash), Number(p.Spared), Number(p.Dealt))).Append('\n');
            return text.ToString();
        }
    }
}
