using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Mindsea;
using Mindsea.Game;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using V = System.Numerics.Vector3;

// One fight at its true speed, for a language model on the other end of the line. It hears what the game would tell it.
// First line in: {"me", "foe": folders, "start": [distance, height, offset], "side": 0 or 1, "plan": {"order", "reflex"} or null for the built-in agent, "jev": true or false, "fast": true for no waiting and no orders}
// Then orders: {"order": {…}, "reflex": […], "wait": seconds}. Each is answered with the situation. The last answer has "won".
static partial class Bench
{
    static int Live()
    {
        JObject ask = JObject.Parse(Console.ReadLine());
        Loadout a = Load((string)ask["me"]), b = Load((string)ask["foe"]);
        int side = (int)ask["side"];
        bool fast = (bool?)ask["fast"] == true;
        var world = side == 0 ? new Arena(Laws, a, b) : new Arena(Laws, b, a);
        float[] at = ask["start"].Select(x => (float)x).ToArray();
        Spawn.Place(world, at[0]);
        for (int k = 0; k < world.B.Length; k += 2) if (world.B[k] != null) world.B[k].P += new V(at[2], at[1], 0);

        JevLine jev = (bool?)ask["jev"] == true ? JevLine.Open(out string trouble) ?? throw new InvalidOperationException(trouble ?? "没有密钥") : null;
        var reflexes = new Reflexes(jev);
        var control = new OrderControl(new BuiltIn(), reflexes);
        void Take(JToken plan)
        {
            if (plan["reflex"] is JArray list) reflexes.Learn(list.Select(x => Read((JObject)x)).ToArray());
            control.Give(Read(plan["order"] as JObject ?? new JObject()).Over(control.Order ?? new Order()), world.Tick);
        }
        bool planned = ask["plan"] is JObject;
        if (planned) Take(ask["plan"]);

        var lines = new BlockingCollection<string>();
        if (!fast) new Thread(() => { for (string line; (line = Console.ReadLine()) != null;) lines.Add(line); lines.CompleteAdding(); }) { IsBackground = true }.Start();
        var news = new List<string>();
        void Tell(string what) { news.Add((world.Tick * Arena.Dt).ToString("0.0") + " 秒：" + what); if (news.Count > 8) news.RemoveAt(0); }
        JObject Pilot(int s, bool own)
        {
            var told = new JObject { ["life"] = (int)Math.Ceiling(world.HP[s] / 5) * 5 };
            if (own) told["qi_percent"] = (int)Math.Round(20 * world.Qi[s] / Laws.Qi) * 5;
            told["vein_seconds"] = (int)(world.VeinHeld[s] * Arena.Dt);
            return told;
        }
        JObject Situation()
        {
            float height = world.B[1 - side].P.Y - world.B[side].P.Y;
            var told = new JObject
            {
                ["status"] = "fighting", ["time"] = Math.Round(world.Tick * Arena.Dt, 1), ["seen"] = Senses.Describe(world, side), ["foe_is"] = height > 2 ? "在我方上方" : height < -2 ? "在我方下方" : "和我方差不多高",
                ["you"] = Pilot(side, true), ["foe"] = Pilot(1 - side, false), ["news"] = new JArray(news), ["order"] = control.Obeys(world) ? control.Order.ToString() : "没有有效的命令，内置 Agent 在代打",
            };
            if (reflexes.Reactions.Count > 0) told["reflex"] = new JObject { ["as_ordered"] = reflexes.Picked[0], ["reactions"] = new JArray(reflexes.Picked.Skip(1)) };
            reflexes.Forget();
            news.Clear();
            return told;
        }
        void Say(JObject what) => Console.WriteLine(what.ToString(Formatting.None));

        if (!fast) Say(Situation());
        var clock = Stopwatch.StartNew();
        double until = -1, since = 0;       // the open order
        bool urgent = false;
        float life = world.HP[side];
        int holder = -1, orders = 0;
        var foe = new BuiltIn();
        while (!world.Finished)
        {
            if (fast) { if (planned && world.Tick % 300 == 0) control.Give(control.Order, world.Tick); }
            else
            {
                if (lines.IsAddingCompleted && lines.Count == 0) return 1;
                while (lines.TryTake(out string line))
                {
                    JObject order = JObject.Parse(line);
                    Take(order);
                    orders++;
                    since = clock.Elapsed.TotalSeconds;
                    until = since + Math.Clamp((double?)order["wait"] ?? 2, 0, 10);
                }
                double now = clock.Elapsed.TotalSeconds;
                if (until >= 0 && (now >= until || urgent && now >= since + 0.5)) { Say(Situation()); until = -1; urgent = false; }
                if (now < world.Tick * (double)Arena.Dt) { Thread.Sleep(3); continue; }
            }
            InputFrame mine = control.Read(world, side), other = foe.Read(world, 1 - side);
            bool flew = world.SpellIndex(1 - side) >= 0 && world.B[world.SpellIndex(1 - side)] != null;
            if (side == 0) world.Step(mine, other); else world.Step(other, mine);
            if (fast) continue;
            if (!flew && world.SpellIndex(1 - side) >= 0 && world.B[world.SpellIndex(1 - side)] != null) { Tell("对手放出法术"); urgent = true; }
            if (life - world.HP[side] >= 5) { Tell("你受了重伤"); urgent = true; }
            life = world.HP[side];
            if (world.VeinHolder != holder)
            {
                holder = world.VeinHolder;
                Tell(holder < 0 ? "现在没有人独占灵脉" : holder == side ? "你独占了灵脉，开始计时" : "对手独占了灵脉，开始计时");
                urgent |= holder == 1 - side;
            }
        }
        Say(new JObject
        {
            ["status"] = "over", ["won"] = world.Winner < 0 ? .5 : world.Winner == side ? 1 : 0, ["life"] = Math.Round(Math.Max(0, world.HP[side]), 1), ["foe_life"] = Math.Round(Math.Max(0, world.HP[1 - side]), 1),
            ["seconds"] = Math.Round(world.Tick * Arena.Dt, 1), ["orders"] = orders, ["judged"] = reflexes.Answers,
        });
        return 0;
    }
}
