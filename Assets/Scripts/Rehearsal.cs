using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using V = System.Numerics.Vector3;

namespace Mindsea.Game
{
    /// <summary>
    /// Fights out a plan many times without showing it, so that an agent sees before the fight what its plan is
    /// worth. A plan is one order with its reactions, kept for a whole fight.
    /// </summary>
    public sealed class Rehearsal
    {
        const int AtOnce = 3;       // the game and the agent need the computer too

        readonly Laws laws;
        readonly Loadout me;
        readonly Loadout[] foes;
        readonly Func<IPilotControl> opponent;
        readonly V[] starts;        // distance, height and offset of side 0

        public Rehearsal(Laws laws, Loadout me, Loadout[] foes, Func<IPilotControl> opponent, int fights, int seed)
        {
            this.laws = laws;
            this.me = me;
            this.foes = foes;
            this.opponent = opponent;
            var random = new Random(seed);
            // The same for every plan, so that a difference comes from the plan.
            // Near and far starts take turns, in case the time runs out.
            starts = Enumerable.Range(0, fights).Select(i => new V(8 + 8f * (i * 0.618f % 1), (float)random.NextDouble() * 4, (float)random.NextDouble() * 6 - 3)).ToArray();
        }

        sealed class Tally
        {
            public double Won, Life, FoeLife, Seconds, Empty;
            public int Fights, Felled, Fell, Vein, FoeVein, Time;
            public readonly int[] Picked = new int[Reflexes.Most + 1];

            public void Add(Tally t)
            {
                Won += t.Won; Life += t.Life; FoeLife += t.FoeLife; Seconds += t.Seconds; Empty += t.Empty;
                Fights += t.Fights; Felled += t.Felled; Fell += t.Fell; Vein += t.Vein; FoeVein += t.FoeVein; Time += t.Time;
                for (int i = 0; i < Picked.Length; i++) Picked[i] += t.Picked[i];
            }
        }

        /// <summary>
        /// What became of this plan. Every situation has to be one that can be checked by rule. When the time is
        /// up it stops, and the result is that of the fights so far.
        /// </summary>
        public JObject Try(Order order, Reaction[] reactions, float seconds = float.PositiveInfinity)
        {
            foreach (Reaction r in reactions)
                if (Situations.Read(r.When) == null) return new JObject { ["error"] = "模拟不了这一条，因为它要靠判断：“" + r.When + "”。模拟时只能用 seen 里的固定说法" };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var each = foes.Select(f => new Tally()).ToArray();
            int next = -1;
            // Taken one after the other, not in blocks, so that what the time allows is spread evenly.
            Parallel.For(0, AtOnce, new ParallelOptions { MaxDegreeOfParallelism = AtOnce }, _ =>
            {
                for (int i; (i = Interlocked.Increment(ref next)) < foes.Length * starts.Length;)
                {
                    if (i >= AtOnce && clock.Elapsed.TotalSeconds > seconds) return;
                    Tally one = Fight(foes[i % foes.Length], starts[i / foes.Length], i / foes.Length & 1, order, reactions), sum = each[i % foes.Length];
                    lock (sum) sum.Add(one);
                }
            });
            var all = new Tally();
            foreach (Tally t in each) all.Add(t);
            JObject shown = Show(all, reactions.Length);
            if (foes.Length > 1) shown["win_percent_by_foe"] = new JObject(foes.Select((f, i) => new JProperty(f.Name, Percent(each[i].Won, Math.Max(1, each[i].Fights)))));
            return shown;
        }

        Tally Fight(Loadout foe, V start, int side, Order order, Reaction[] reactions)
        {
            var world = side == 0 ? new Arena(laws, me, foe) : new Arena(laws, foe, me);
            Spawn.Place(world, start.X);
            for (int k = 0; k < world.B.Length; k += 2) if (world.B[k] != null) world.B[k].P += new V(start.Z, start.Y, 0);
            var reflexes = new Reflexes(null);
            reflexes.Learn(reactions);
            var control = new OrderControl(null, reflexes);
            IPilotControl other = opponent();
            int empty = 0;
            while (!world.Finished)
            {
                if (world.Tick % 300 == 0) control.Give(order, world.Tick);
                InputFrame mine = control.Read(world, side), theirs = other.Read(world, 1 - side);
                if (side == 0) world.Step(mine, theirs); else world.Step(theirs, mine);
                if (world.Qi[side] < 0.1f * laws.Qi) empty++;
            }
            var tally = new Tally
            {
                Fights = 1, Won = world.Winner < 0 ? 0.5 : world.Winner == side ? 1 : 0, Life = Math.Max(0, world.HP[side]), FoeLife = Math.Max(0, world.HP[1 - side]),
                Seconds = world.Tick * Arena.Dt, Empty = (double)empty / world.Tick,
            };
            if (world.HP[1 - side] <= 0) tally.Felled = 1;
            else if (world.HP[side] <= 0) tally.Fell = 1;
            else if (world.VeinHeld[side] >= laws.VeinTicks) tally.Vein = 1;
            else if (world.VeinHeld[1 - side] >= laws.VeinTicks) tally.FoeVein = 1;
            else tally.Time = 1;
            reflexes.Picked.CopyTo(tally.Picked, 0);
            return tally;
        }

        static JObject Show(Tally t, int reactions)
        {
            double Mean(double x) => Math.Round(x / t.Fights, 1);
            var shown = new JObject
            {
                ["win_percent"] = Percent(t.Won, t.Fights), ["fights"] = t.Fights, ["life"] = Mean(t.Life), ["foe_life"] = Mean(t.FoeLife), ["seconds"] = Mean(t.Seconds), ["out_of_qi_percent"] = Percent(t.Empty, t.Fights),
                ["ends"] = new JObject { ["打倒对手"] = t.Felled, ["被打倒"] = t.Fell, ["占满灵脉"] = t.Vein, ["被占满灵脉"] = t.FoeVein, ["时间到"] = t.Time },
            };
            if (reactions > 0)
            {
                int all = Math.Max(1, t.Picked.Sum());
                shown["time_percent"] = new JObject { ["as_ordered"] = Percent(t.Picked[0], all), ["reactions"] = new JArray(Enumerable.Range(1, reactions).Select(i => Percent(t.Picked[i], all))) };
            }
            return shown;
        }

        static int Percent(double part, double whole) => (int)Math.Round(100 * part / whole);
    }
}
