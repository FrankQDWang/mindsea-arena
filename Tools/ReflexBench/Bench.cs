using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Mindsea;
using Mindsea.Game;
using Newtonsoft.Json.Linq;
using V = System.Numerics.Vector3;

namespace Mindsea.Game
{
    // The game's own is in a file that needs Unity.
    public interface IPilotControl { InputFrame Read(Arena world, int side); }
}

/// <summary>The built-in agent at its hardest level, as in the game.</summary>
sealed class BuiltIn : IPilotControl
{
    public InputFrame Read(Arena world, int side) => AgentPilot.Read(world, side);
}

/// <summary>
/// A judge that is always right about situations written as "field~word" parts joined by "&amp;". It answers after a
/// set delay in battle time, and can be made to err. It stands in for Jev when the question is what a fast judge
/// could be worth at best.
/// </summary>
sealed class Ideal : IJudge
{
    readonly int delay;
    readonly double wrong;
    readonly Random random;
    readonly Func<JToken, string, bool> holds;
    public Arena World;
    public Ideal(int delay, double wrong, int seed, Func<JToken, string, bool> holds = null) { this.holds = holds ?? Holds; this.delay = delay; this.wrong = wrong; random = new Random(seed); }

    public static bool Holds(JToken state, string when) => when.Split('&').All(part =>
    {
        string[] p = part.Split('~');
        string said = (string)state[p[0]];
        return p[1].StartsWith("!") ? !said.Contains(p[1].Substring(1)) : said.Contains(p[1]);
    });

    public Func<Verdict> Ask(JObject question)
    {
        var options = ((JObject)question["questions"][Reflexes.Question]["criteria"]).Properties().ToArray();
        string pick = options.Skip(1).FirstOrDefault(o => holds(question["state"], (string)o.Value))?.Name ?? options[0].Name;
        if (random.NextDouble() < wrong) pick = options[random.Next(options.Length)].Name;
        int at = World.Tick + delay;
        return () => World.Tick >= at ? new Verdict { Choice = pick, Probability = 1 } : null;
    }
}

/// <summary>
/// Reads situations as language models write them with the words of Senses, for example "没有来袭，且我方灵力不多或快没了".
/// Tells what a judge should have answered, and what a judge that never errs would win.
/// </summary>
static class Situations
{
    static readonly string[] Coming = { "没有", "马上", "快了", "还有一会儿" }, Far = { "贴身", "近", "中", "远" }, Qi = { "充足", "一般", "不多", "快没了" }, Vein = { "没人", "只有我方", "只有对手", "双方都在" }, Life = { "领先", "差不多", "落后" };
    static readonly string[] Mine = { "在我方身边", "在对手附近", "在别处" }, Theirs = { "在它身边", "在我方附近", "在别处" };

    static string Plain(string text) => Regex.Replace(Regex.Replace(text, "我方|你方|我的|你的|我|你", "我方"), "我方方|我方的", "我方");

    static bool Any(JToken value, string[] all, string clause)
    {
        string[] named = all.Where(clause.Contains).ToArray();
        if (named.Length == 0) throw new FormatException("看不懂：" + clause);
        return named.Any(((string)value).Contains) != clause.Contains("不是");
    }

    /// <summary>Whether all of these can be read without judgement.</summary>
    public static bool Exact(IEnumerable<string> whens)
    {
        var state = new JObject { ["来袭"] = "", ["对手距离"] = "", ["对手的兵器"] = "", ["我方的兵器"] = "", ["我方的灵力"] = "", ["对手的灵力"] = "", ["血量"] = "", ["灵脉"] = "" };
        try { foreach (string when in whens) foreach (string clause in Regex.Split(when, "[，。；]")) Holds(state, clause); return true; }
        catch (FormatException) { return false; }
    }

    public static bool Holds(JToken state, string when) => Regex.Split(Plain(when), "[，。；]").Where(c => c != "").All(clause =>
    {
        if (clause.Contains("来袭")) return Coming.Any(clause.Contains) ? Any(state["来袭"], Coming, clause) : !((string)state["来袭"]).StartsWith("没有");
        if (clause.Contains("兵器")) return clause.IndexOf("我方") is int me && me >= 0 && me < clause.IndexOf("兵器") ? Any(state["我方的兵器"], Mine, clause) : Any(state["对手的兵器"], Theirs, clause);
        if (clause.Contains("灵力")) return (clause.Contains("对手") || Any(state["我方的灵力"], Qi, clause)) && (clause.Contains("我方") || Any(state["对手的灵力"], Qi, clause));
        if (clause.Contains("灵脉")) return Any(new JValue(((string)state["灵脉"]).Split('，')[0]), Vein, clause);
        if (clause.Contains("血量")) return Any(state["血量"], Life, clause);
        return Any(new JValue(((string)state["对手距离"]).Split('，')[0]), Far, clause.Replace("附近", "").Replace("靠近", ""));
    });
}

/// <summary>Holds the fight still until the real judge has answered, then hands the answer over after a set delay in battle time.</summary>
sealed class Paced : IJudge
{
    readonly IJudge judge;
    readonly int delay;
    public Arena World;
    public static int Asked, Lost;
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Verdict> known = new System.Collections.Concurrent.ConcurrentDictionary<string, Verdict>();
    public static TextWriter Log;       // every question with its answer, one JSON object per line
    public Paced(IJudge judge, int delay) { this.judge = judge; this.delay = delay; }

    // Null when the situations take judgement and not just reading.
    static bool? Right(JObject question, string choice)
    {
        if (!Situations.Exact(((JObject)question["questions"][Reflexes.Question]["criteria"]).Properties().Skip(1).Select(o => (string)o.Value))) return null;
        var options = ((JObject)question["questions"][Reflexes.Question]["criteria"]).Properties().ToArray();
        return choice == options[0].Name ? !options.Skip(1).Any(o => Situations.Holds(question["state"], (string)o.Value)) : Situations.Holds(question["state"], (string)options.First(o => o.Name == choice).Value);
    }

    public Func<Verdict> Ask(JObject question)
    {
        // The same words get the same answer (one of 289 repeated questions did not), so it is asked once for all fights.
        string words = question.ToString(Newtonsoft.Json.Formatting.None);
        Verdict verdict = known.TryGetValue(words, out Verdict same) ? same : null;
        for (int i = 0; i < 4 && (verdict == null || verdict.Trouble != null && !verdict.Final); i++)
        {
            if (i > 0) System.Threading.Thread.Sleep(500 << i);
            System.Threading.Interlocked.Increment(ref Asked);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Func<Verdict> answer = judge.Ask(question);
            while ((verdict = answer()) == null) System.Threading.Thread.Sleep(2);
            if (Log != null)
                lock (Log) Log.WriteLine(new JObject { ["state"] = question["state"], ["options"] = question["questions"][Reflexes.Question]["criteria"], ["choice"] = verdict.Choice, ["right"] = verdict.Choice == null ? null : Right(question, verdict.Choice), ["probability"] = verdict.Probability, ["trouble"] = verdict.Trouble, ["milliseconds"] = clock.ElapsedMilliseconds }.ToString(Newtonsoft.Json.Formatting.None));
        }
        if (verdict.Final) throw new InvalidOperationException(verdict.Trouble);
        if (verdict.Trouble != null) System.Threading.Interlocked.Increment(ref Lost);
        else known[words] = verdict;
        int at = World.Tick + delay;
        return () => World.Tick >= at ? verdict : null;
    }
}

static class Bench
{
    static readonly Laws Laws = Laws.Draft02;

    static Loadout Load(string dir) => Loadout.FromFiles(Path.GetFileName(dir), Directory.GetFiles(dir).Where(f => f.EndsWith(".mind")).Select(f => new KeyValuePair<string, string>(Path.GetFileName(f), File.ReadAllText(f))));

    static V[] Starts(int n, int seed)
    {
        var r = new Random(seed);
        return Enumerable.Range(0, n).Select(i => new V(8 + 8f * (i + .5f) / n, (float)r.NextDouble() * 4, (float)r.NextDouble() * 6 - 3)).ToArray();
    }

    sealed class Plan
    {
        public Order Order;
        public Reaction[] Reactions = new Reaction[0];
        public override string ToString() => Order + string.Concat(Reactions.Select(r => " | " + r.When + " → " + r.Over(Order)));
    }

    static double Fight(Loadout a, Loadout b, V start, int seat, Plan plan, IJudge judge, Func<IJudge, Reflexes> pace = null, Action<Arena> watch = null)
    {
        var world = seat == 0 ? new Arena(Laws, a, b) : new Arena(Laws, b, a);
        Spawn.Place(world, start.X);
        for (int k = 0; k < world.B.Length; k += 2) if (world.B[k] != null) world.B[k].P += new V(start.Z, start.Y, 0);
        if (judge is Ideal ideal) ideal.World = world;
        if (judge is Paced paced) paced.World = world;
        var control = new OrderControl(null, judge == null ? null : pace == null ? new Reflexes(judge) : pace(judge));
        control.Reflexes?.Learn(plan.Reactions);
        var foe = new BuiltIn();
        while (!world.Finished)
        {
            if (world.Tick % 300 == 0) control.Give(plan.Order, world.Tick);
            InputFrame mine = control.Read(world, seat), other = foe.Read(world, 1 - seat);
            if (seat == 0) world.Step(mine, other); else world.Step(other, mine);
            watch?.Invoke(world);
        }
        return world.Winner < 0 ? .5 : world.Winner == seat ? 1 : 0;
    }

    static double Rate(Loadout a, Loadout b, V[] starts, Plan plan, int delay = 12, double wrong = 0)
    {
        double sum = 0;
        for (int s = 0; s < starts.Length; s++) sum += Fight(a, b, starts[s], s & 1, plan, plan.Reactions.Length == 0 ? null : new Ideal(delay, wrong, s));
        return sum / starts.Length;
    }

    static readonly string[] Whens =
    {
        "来袭~正朝我方", "来袭~马上", "来袭~快了", "来袭~正朝我方&对手距离~!贴身", "来袭~没有&对手距离~中", "对手距离~贴身", "对手距离~近", "对手距离~中", "对手距离~远", "对手距离~靠近", "对手距离~远离",
        "对手的兵器~在我方附近", "对手的兵器~在它身边", "对手的兵器~在别处", "我方的兵器~在我方身边", "我方的兵器~在对手附近", "我方的灵力~不多", "我方的灵力~快没了", "我方的灵力~一般", "对手的灵力~快没了", "对手的灵力~不多",
        "血量~我方领先", "血量~我方落后", "灵脉~只有对手", "灵脉~没人", "灵脉~只有我方",
    };

    static Order AnyOrder(Random r) => new Order { Move = Order.Moves[r.Next(Order.Moves.Length)], Strike = Order.Strikes[r.Next(3)], Alt = r.Next(3) == 0 };

    static Reaction AnyReaction(Random r)
    {
        var made = new Reaction { When = Whens[r.Next(Whens.Length)] };
        if (r.Next(3) > 0) made.Move = Order.Moves[r.Next(Order.Moves.Length)];
        if (r.Next(2) > 0) made.Strike = Order.Strikes[r.Next(3)];
        if (r.Next(2) > 0) made.Alt = r.Next(2) == 0;
        return made;
    }

    static Plan Change(Plan from, Random r)
    {
        var plan = new Plan { Order = from.Order, Reactions = from.Reactions.ToArray() };
        int what = r.Next(6);
        if (what == 0) plan.Order = AnyOrder(r);
        else if (what < 4 && plan.Reactions.Length < 4) plan.Reactions = plan.Reactions.Append(AnyReaction(r)).OrderBy(x => r.Next()).ToArray();
        else if (plan.Reactions.Length > 0)
        {
            int i = r.Next(plan.Reactions.Length);
            if (what == 4) plan.Reactions = plan.Reactions.Where((x, k) => k != i).ToArray(); else plan.Reactions[i] = AnyReaction(r);
        }
        return plan;
    }

    // What the best single order wins, and what the best order with situations wins, both chosen on some starts and scored on others.
    static void Worth(Loadout a, Loadout b, int tries)
    {
        var r = new Random(1);
        V[] few = Starts(12, 5), more = Starts(32, 6), test = Starts(100, 99);
        var orders = Order.Moves.SelectMany(m => Order.Strikes.SelectMany(s => new[] { false, true }.Select(alt => new Plan { Order = new Order { Move = m, Strike = s, Alt = alt } }))).ToArray();
        Plan[] Best(IEnumerable<Plan> from, V[] on, int keep) => from.AsParallel().AsOrdered().WithExecutionMode(ParallelExecutionMode.ForceParallelism).Select(p => (p, Rate(a, b, on, p))).OrderByDescending(x => x.Item2).Take(keep).Select(x => x.p).ToArray();
        Plan[] fixedBest = Best(orders, few, 8);
        Plan plain = Best(fixedBest, more, 1)[0];
        double alone = Rate(a, b, test, plain);
        Plan[] best = fixedBest;
        for (int round = 0; round < 4; round++) best = Best(best.Concat(Enumerable.Range(0, tries / 4).Select(_ => Change(Change(best[r.Next(best.Length)], r), r))), few, 8);
        Plan quick = Best(best, more, 1)[0];
        double[] with = new[] { (0, 0.0), (12, 0.0), (24, 0.0), (48, 0.0), (12, 0.2), (300, 0.0) }.AsParallel().AsOrdered().WithExecutionMode(ParallelExecutionMode.ForceParallelism).Select(x => Rate(a, b, test, quick, x.Item1, x.Item2)).ToArray();
        lock (Whens) Console.WriteLine(string.Join("\t", new[] { a.Name, b.Name, alone.ToString("P0") }.Concat(with.Select(w => w.ToString("P0"))).Concat(new[] { plain.ToString(), quick.ToString() })));
    }

    // Plans written by a language model, three ways: the order alone, situations judged at the pace of a language model
    // (every 6 s, 5 s old by the time they count), and situations judged at the pace of Jev. The judge is the same.
    static void Compare(JObject plans, int starts, int delay, bool exact)
    {
        string trouble = null;
        // "exact" reads the situations by rule instead of asking: free, and Jev agreed with it on 99.9 % of 883 states.
        JevLine jev = exact ? null : JevLine.Open(out trouble) ?? throw new InvalidOperationException(trouble ?? "没有密钥：" + JevLine.KeyPlace);
        V[] on = Starts(starts, 99);
        Console.WriteLine("我方\t对手\t方案\t内置 Agent\t只有命令\t大模型的节奏\tJev 的节奏\t程序判断\tJev 比大模型多赢（百分点，95% 区间）");
        foreach (JObject p in plans["plans"])
        {
            Loadout a = Load((string)p["me"]), b = Load((string)p["foe"]);
            var order = Read((JObject)p["order"]).Over(new Order());
            var plan = new Plan { Order = order, Reactions = p["reflex"].Select(x => Read((JObject)x)).ToArray() };
            var won = new double[4][];
            bool readable = Situations.Exact(plan.Reactions.Select(x => x.When));
            for (int way = 0; way < (readable ? 4 : 3); way++)
            {
                int w = way;
                won[w] = new double[starts];
                Parallel.For(0, starts, new ParallelOptions { MaxDegreeOfParallelism = 40 }, s => won[w][s] = Fight(a, b, on[s], s & 1, plan,
                    w == 0 ? null : w == 3 ? new Ideal(0, 0, s, Situations.Holds) : exact ? new Ideal(w == 1 ? 300 : delay, 0, s, Situations.Holds) : (IJudge)new Paced(jev, w == 1 ? 300 : delay), judge => w == 1 ? new Reflexes(judge, 360, 660, false) : new Reflexes(judge)));
            }
            double[] gain = won[2].Zip(won[1], (x, y) => x - y).ToArray();
            double mean = gain.Average(), half = 1.96 * Math.Sqrt(gain.Sum(x => (x - mean) * (x - mean)) / (starts - 1) / starts);
            double usual = Enumerable.Range(0, starts).AsParallel().Select(s => Fight(a, b, on[s], s & 1, new Plan { Order = new Order() }, null)).Average();
            Console.WriteLine($"{a.Name}\t{b.Name}\t{p["name"]}\t{usual:P0}\t{won[0].Average():P0}\t{won[1].Average():P0}\t{won[2].Average():P0}\t{(readable ? won[3].Average().ToString("P0") : "—")}\t{mean * 100:+0;-0;0} [{(mean - half) * 100:+0;-0;0}, {(mean + half) * 100:+0;-0;0}]");
        }
        if (!exact) Console.WriteLine($"问了 {Paced.Asked} 次，没有答上来 {Paced.Lost} 次，平均 {jev.Milliseconds} 毫秒");
    }

    // Moments of real fights in three spellings, with the options that are true, one JSON object per line.
    static void Moments(JObject plans, int starts)
    {
        double[] Point(V v) => new[] { Math.Round(v.X, 1), Math.Round(v.Y, 1), Math.Round(v.Z, 1) };
        foreach (JObject p in plans["plans"])
        {
            Loadout a = Load((string)p["me"]), b = Load((string)p["foe"]);
            var plan = new Plan { Order = Read((JObject)p["order"]).Over(new Order()), Reactions = p["reflex"].Select(x => Read((JObject)x)).ToArray() };
            foreach (V start in Starts(starts, 42))
                Fight(a, b, start, 0, plan, new Ideal(22, 0, 0, Situations.Holds), null, world =>
                {
                    if (world.Tick % 97 != 0) return;
                    JObject words = Senses.Describe(world, 0), numbers = new JObject(), raw = new JObject();
                    for (int side = 0; side < 2; side++)
                    {
                        string who = side == 0 ? "我方" : "对手";
                        V me = world.B[side].P, foe = world.B[1 - side].P;
                        var near = new JArray();
                        raw[who] = new JObject { ["位置"] = new JArray(Point(me)), ["速度"] = new JArray(Point(world.B[side].Velocity)), ["灵力"] = Math.Round(world.Qi[side]), ["血"] = Math.Round(world.HP[side]) };
                        for (int k = side + 2; k < world.B.Length; k += 2)
                        {
                            if (world.B[k] == null) continue;
                            string what = k == world.SpellIndex(side) ? "法术" : "兵器" + k / 2;
                            raw[who + "的" + what] = new JObject { ["位置"] = new JArray(Point(world.B[k].P)), ["速度"] = new JArray(Point(world.B[k].Velocity)) };
                            V to = foe - world.B[k].P;
                            near.Add(new JObject { ["是"] = what, ["离主人_米"] = Math.Round((world.B[k].P - me).Length(), 1), ["离对方_米"] = Math.Round(to.Length(), 1), ["朝对方的速度_米每秒"] = Math.Round(V.Dot(world.B[k].Velocity - world.B[1 - side].Velocity, V.Normalize(to)), 1) });
                        }
                        numbers[who] = new JObject { ["灵力百分比"] = Math.Round(100 * world.Qi[side] / world.Laws.Qi), ["血"] = Math.Round(world.HP[side]), ["离灵脉中心_米"] = Math.Round((me - world.Laws.Vein).Length(), 1), ["兵器和法术"] = near };
                    }
                    numbers["双方距离_米"] = Math.Round((world.B[0].P - world.B[1].P).Length(), 1);
                    raw["灵脉中心"] = new JArray(Point(world.Laws.Vein));
                    raw["灵力上限"] = world.Laws.Qi;
                    string[] whens = plan.Reactions.Select(x => x.When).ToArray();
                    int[] right = Enumerable.Range(0, whens.Length).Where(i => Situations.Holds(words, whens[i])).Select(i => i + 1).ToArray();
                    Console.WriteLine(new JObject { ["words"] = words, ["numbers"] = numbers, ["raw"] = raw, ["whens"] = new JArray(whens), ["right"] = new JArray(right.Length == 0 ? new[] { 0 } : right) }.ToString(Newtonsoft.Json.Formatting.None));
                });
        }
    }

    static Reaction Read(JObject from) => new Reaction { When = (string)from["when"], Move = (string)from["move"], Strike = (string)from["strike"], Alt = (bool?)from["alt"], Cast = (bool?)from["cast"], Weapon = (int?)from["weapon"] };

    static int Main(string[] args)
    {
        string game = "Assets/StreamingAssets/Loadouts";
        if (args.Length > 0 && args[0] == "worth")
        {
            var mine = args[1].Split(',').Select(n => Load(Path.Combine(game, n))).ToArray();
            var foes = args[2].Split(',').Select(n => Load(n.Contains('/') ? n : Path.Combine(game, n))).ToArray();
            Console.WriteLine("我方\t对手\t一道命令\t即时\t0.2秒\t0.4秒\t0.8秒\t0.2秒错两成\t5秒\t最好的命令\t最好的应变");
            foreach (Loadout a in mine) foreach (Loadout b in foes) if (a.Name != b.Name) Worth(a, b, args.Length > 3 ? int.Parse(args[3]) : 200);
            return 0;
        }
        if (args.Length > 1 && args[0] == "compare")
        {
            bool exact = args.Length > 4 && args[4] == "exact";
            if (args.Length > 4 && !exact) Paced.Log = new StreamWriter(args[4]) { AutoFlush = true };
            Compare(JObject.Parse(File.ReadAllText(args[1])), args.Length > 2 ? int.Parse(args[2]) : 60, args.Length > 3 ? int.Parse(args[3]) : 12, exact);
            return 0;
        }
        if (args.Length > 1 && args[0] == "moments")
        {
            Moments(JObject.Parse(File.ReadAllText(args[1])), args.Length > 2 ? int.Parse(args[2]) : 4);
            return 0;
        }
        Console.Error.WriteLine("moments 方案.json [场数]\ncompare 方案.json [场数] [延迟步数] [记录.jsonl|exact]\nworth 我方,我方 对手,对手 [次数]");
        return 2;
    }
}
