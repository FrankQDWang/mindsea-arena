using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// Lets the person's own agents play a side. An agent joins a fight, then keeps calling "act": each call
    /// gives an order, lasts a few seconds, and returns how the fight stands. See docs/agent-play.md.
    /// </summary>
    public sealed class AgentLine : MonoBehaviour
    {
        const int Port = 47620;
        const float JoinWait = 40;          // seconds until "nothing yet", below the usual one-minute limit for a tool
        const float ActWait = 2, LongestActWait = 10, PausedWait = 20;
        const float SoonestNews = 0.5f, BadWound = 5;   // a wound this bad ends the wait
        const float SeatKept = 60;          // seconds of silence after which another agent may take the side
        const int MostNews = 12, LongestSay = 40, LongestWhen = 80;
        const int MostPlans = 4, Rehearsed = 60;        // plans in one rehearsal, and fights for each
        const float RehearsalTime = 40;     // seconds for all plans together, below the usual one-minute limit for a tool
        const float JevRetry = 5;           // seconds before the key is looked for again
        static readonly string[] Sides = { "我方", "对手" };

        sealed class Seat
        {
            public JToken Reflex;           // the situations as the agent last wrote them
            public OrderControl Control;    // null when this side is not open to an agent in the current fight
            public string Session, Client;
            public bool Joined;             // in the current fight
            public float HeardAt;
            public int Orders;
            public readonly List<string> News = new List<string>();
            public bool Urgent;
            public McpServer.Call Act;
            public float ActUntil, ActGivenUp, ActSince;    // battle time, real time, battle time
        }

        sealed class Guest { public McpServer.Call Call; public float GivenUp; }

        readonly Seat[] seats = { new Seat(), new Seat() };
        readonly List<Guest> joining = new List<Guest>();
        Battle battle;
        McpServer server;
        string trouble, jevTrouble;
        JevLine jev;                        // null without a key
        float jevSought = float.NegativeInfinity;
        readonly Dictionary<string, float> heard = new Dictionary<string, float>();     // when each agent last called, by name
        int veinHolder;
        Task rehearsing;                    // null when none was ever started
        string rehearser, builtInSetting;
        JObject builtIn;                    // how the built-in agent does in this setting

        public static AgentLine Open(Battle battle)
        {
            var line = new GameObject("Agent line").AddComponent<AgentLine>();
            line.battle = battle;
            try { line.server = new McpServer(Port, Instructions, Tools()); }
            catch (Exception e) when (e is HttpListenerException || e is System.Net.Sockets.SocketException)
            {
                line.trouble = "端口 " + Port + " 被占用，Agent 接不进来。是不是开了两个游戏？";
                Debug.LogWarning(line.trouble + " " + e.Message);
            }
            return line;
        }

        void OnDestroy()
        {
            server?.Dispose();
            jev?.Dispose();
        }

        // Only once a side is open to an agent: nobody else has use for Jev.
        void SeekJev()
        {
            if (jev != null && jev.Ready != false || Time.realtimeSinceStartup - jevSought < JevRetry) return;
            jevSought = Time.realtimeSinceStartup;
            jev?.Dispose();
            jev = JevLine.Open(out jevTrouble);
        }

        // For the battle -------------------------------------------------------------------

        /// <summary>Call for every new fight, before seating anyone.</summary>
        public void Clear()
        {
            veinHolder = -1;
            foreach (Seat seat in seats)
            {
                Stop(seat);
                seat.Control = null;
                seat.Joined = false;
                seat.Orders = 0;
                seat.News.Clear();
                seat.Reflex = null;
            }
        }

        /// <summary>Opens this side to an agent. The fallback plays whenever no fresh order is there.</summary>
        public IPilotControl Seated(int side, IPilotControl fallback)
        {
            SeekJev();
            return seats[side].Control = new OrderControl(fallback, new Reflexes(jev));
        }

        /// <summary>Call right after every step: notes what an agent should hear about.</summary>
        public void After(Arena world)
        {
            if (seats.All(s => s.Control == null)) return;
            for (int i = 0; i < world.ImpactCount; i++)
            {
                Impact hit = world.Impacts[i];
                if (hit.Damage < 0.5f) continue;
                int hurt = hit.Body, by = hit.Other & 1;
                string means = hit.Other >= 2 + 2 * world.WeaponSlots ? "法术" : "兵器", lost = "，掉 " + hit.Damage.ToString("0.0") + " 血";
                Tell(world, hurt, "你被" + (by == hurt ? "自己" : "对手") + "的" + means + "打中" + lost, hit.Damage >= BadWound);
                Tell(world, 1 - hurt, by == hurt ? "对手误伤自己" + lost : "你的" + means + "打中对手" + lost, false);
            }
            for (int i = 0; i < world.EventCount; i++)
            {
                WorldEvent e = world.Events[i];
                string what = e.Kind == EventKind.Cast ? "放出法术" : e.Kind == EventKind.Burst ? "的法术炸开" : "的符咒触发";
                Tell(world, e.Side, "你" + what, false);
                Tell(world, 1 - e.Side, "对手" + what, e.Kind == EventKind.Cast);
            }
            if (world.VeinHolder != veinHolder)
            {
                veinHolder = world.VeinHolder;
                for (int side = 0; side < 2; side++)
                    Tell(world, side, veinHolder < 0 ? "现在没有人独占灵脉" : veinHolder == side ? "你独占了灵脉，开始计时" : "对手独占了灵脉，开始计时", veinHolder == 1 - side);
            }
        }

        /// <summary>For the screen: who plays this side and what it was told, or null when it is not open to an agent.</summary>
        public string Caption(int side)
        {
            Seat seat = seats[side];
            if (seat.Control == null) return null;
            if (!seat.Joined) return "你的 Agent 还没接入，内置 Agent 先打着";
            if (seat.Control.Order == null) return seat.Client + " 正在看战况";
            if (!seat.Control.Obeys(battle.World)) return seat.Client + " 没有回应，内置 Agent 先打着";
            return seat.Client + (seat.Control.Reflexes?.Judged == true ? " + Jev：" : "：") + seat.Control.Current + (seat.Control.Order.Say == "" ? "" : "\n“" + seat.Control.Order.Say + "”");
        }

        /// <summary>For the screen before a fight.</summary>
        public string Readiness
        {
            get
            {
                if (rehearsing != null && !rehearsing.IsCompleted) return rehearser + " 正在模拟对局，想打法";
                SeekJev();
                string fast = jevTrouble ?? jev?.Trouble ?? (jev?.Ready == true ? "Jev 就绪" : null);
                string[] here = heard.Where(h => Time.realtimeSinceStartup - h.Value < SeatKept).Select(h => h.Key).ToArray();
                return (trouble ?? (here.Length > 0 ? string.Join("、", here) + " 已接入，点开始就上场" : "还没有 Agent 接入，这时会由内置 Agent 代打")) + (trouble == null && fast != null ? "。" + fast : "");
            }
        }

        /// <summary>For the record of the fight, or null when no agent gave this side an order.</summary>
        public string PlayedBy(int side)
        {
            Seat seat = seats[side];
            if (seat.Control == null || seat.Orders == 0) return null;
            int fast = seat.Control.Reflexes?.Answers ?? 0;
            return "外接 Agent（" + seat.Client + "，下令 " + seat.Orders + " 次" + (fast > 0 ? "，Jev 判断 " + fast + " 次" : "") + "）";
        }

        void Tell(Arena world, int side, string news, bool urgent)
        {
            Seat seat = seats[side];
            if (seat.Control == null) return;
            if (seat.News.Count == MostNews) seat.News.RemoveAt(0);
            seat.News.Add((world.Tick * Arena.Dt).ToString("0.0") + " 秒：" + news);
            seat.Urgent |= urgent;
        }

        // Calls ----------------------------------------------------------------------------

        void Update()
        {
            if (server == null) return;
            while (server.Calls.TryDequeue(out McpServer.Call call))
            {
                call.Client = Clean(Regex.Replace(call.Client, "(-mcp)?-client$", ""), 24);
                heard[call.Client] = Time.realtimeSinceStartup;
                if (call.Tool == "join") Join(call);
                else if (call.Tool == "act") Act(call);
                else if (call.Tool == "rehearse") Rehearse(call);
                else call.Fail("没有这个工具。可用的是 rehearse、join 和 act");
            }
            for (int i = joining.Count - 1; i >= 0; i--) if (Settle(joining[i])) joining.RemoveAt(i);
            foreach (Seat seat in seats) if (seat.Act != null) Finish(seat);
        }

        void Join(McpServer.Call call)
        {
            JToken side = call.Arguments["side"];
            if (Given(side) && Array.IndexOf(Sides, Word(side)) < 0) { call.Fail("side 只能是 我方 或 对手，也可以不写"); return; }
            joining.Add(new Guest { Call = call, GivenUp = Time.realtimeSinceStartup + JoinWait });
        }

        bool Settle(Guest guest)
        {
            McpServer.Call call = guest.Call;
            heard[call.Client] = Time.realtimeSinceStartup;
            if (battle.Fighting)
            {
                int asked = Array.IndexOf(Sides, Word(call.Arguments["side"]));
                int side = Enumerable.Range(0, 2).Where(s => (asked < 0 || s == asked) && Free(seats[s], call.Session)).OrderBy(s => seats[s].Session == call.Session ? 0 : 1).DefaultIfEmpty(-1).First();
                if (side >= 0)
                {
                    Seat seat = seats[side];
                    if (seat.Session != call.Session) Stop(seat);
                    seat.Session = call.Session;
                    seat.Client = call.Client;
                    seat.Joined = true;
                    seat.HeardAt = Time.realtimeSinceStartup;
                    call.Reply(Briefing(side));
                    return true;
                }
            }
            if (Time.realtimeSinceStartup < guest.GivenUp) return false;
            call.Reply(new JObject
            {
                ["status"] = "waiting",
                ["next"] = battle.Fighting ? "这一场没有空位给你。再调用一次 join，等下一场" : "还没开打。玩家要在备战界面把一方选成“你的 Agent”，再点开始。再调用一次 join 继续等",
            });
            return true;
        }

        // Before a fight: how plans would do between the two kits that are chosen now.
        void Rehearse(McpServer.Call call)
        {
            if (battle.Fighting) { call.Fail("正在打。用 act 下命令，打完再模拟"); return; }
            JToken asked = call.Arguments["side"], plans = call.Arguments["plans"];
            Match match = battle.Shown;
            if (match == null || battle.Drill != null || battle.Trial != null || !match.Guest(0) && !match.Guest(1)) { call.Fail("请用户先在备战界面把一方选成“你的 Agent”，再模拟"); return; }
            if (Given(asked) && Array.IndexOf(Sides, Word(asked)) < 0) { call.Fail("side 只能是 我方 或 对手，也可以不写"); return; }
            int side = Given(asked) ? Array.IndexOf(Sides, Word(asked)) : match.Guest(0) ? 0 : 1;
            if (!match.Guest(side)) { call.Fail("这一方没有留给 Agent"); return; }
            if (side == 0 && match.Training) { call.Fail("对手是木桩或陪练，不用模拟，等用户点开始就行"); return; }
            if (rehearsing != null && !rehearsing.IsCompleted) { call.Fail("上一次模拟还没算完，等它返回再试"); return; }
            if (Given(plans) && (!(plans is JArray given) || given.Count > MostPlans)) { call.Fail("plans 是一个列表，一次最多 " + MostPlans + " 套"); return; }

            var orders = new List<Order>();
            var reactions = new List<Reaction[]>();
            foreach (JToken plan in Given(plans) ? (JArray)plans : new JArray())
            {
                if (!(plan is JObject one)) { call.Fail("plans 里的每一套要写成 {\"move\": \"…\", \"strike\": \"…\", \"reflex\": […]} 这样"); return; }
                string problem = Read(one, null, out Order order, out Reaction[] with, out _);
                if (problem != null) { call.Fail(problem); return; }
                orders.Add(order);
                reactions.Add(with ?? new Reaction[0]);
            }
            var answer = new JObject();
            if (orders.Count == 0)
            {
                answer["side"] = Sides[side];
                answer["rules"] = Rules(battle.World.Laws);
                answer["your_kit"] = Kit(match.builds[side], true);
                answer["foe_kit"] = Kit(match.builds[1 - side], false);
            }
            int level = side == 0 ? match.level : AgentControl.Levels.Length - 1;
            if (side == 1 && match.playing) answer["note"] = "对面是真人，模拟里由内置 Agent 代替";
            // Everything that belongs to the game is read here. The fights themselves need nothing of it.
            var rehearsal = new Rehearsal(battle.World.Laws, match.builds[side].ToLoadout(), new[] { match.builds[1 - side].ToLoadout() }, () => new AgentControl(level), Rehearsed, 1);
            string setting = side + JsonUtility.ToJson(match);
            JObject usual = setting == builtInSetting ? builtIn : null;
            rehearser = call.Client;
            rehearsing = Task.Run(() =>
            {
                try
                {
                    float each = RehearsalTime / (orders.Count + (usual == null ? 1 : 0));
                    usual = usual ?? rehearsal.Try(new Order(), new Reaction[0], each);
                    (builtIn, builtInSetting) = (usual, setting);
                    answer["built_in"] = usual.DeepClone();
                    if (orders.Count > 0) answer["plans"] = new JArray(orders.Select((o, i) => rehearsal.Try(o, reactions[i], each)));
                    call.Reply(answer);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    call.Fail("模拟出错了，直接用 join 上场吧");
                }
            });
        }

        static bool Free(Seat seat, string session)
            => seat.Control != null && (!seat.Joined || seat.Session == session || seat.Act == null && Time.realtimeSinceStartup - seat.HeardAt > SeatKept);

        void Act(McpServer.Call call)
        {
            Seat seat = seats.FirstOrDefault(s => s.Joined && s.Session == call.Session);
            if (seat == null) { call.Fail("你现在不在场上。先调用 join"); return; }
            if (!battle.Fighting) { call.Reply(Over(Array.IndexOf(seats, seat))); return; }
            string problem = Read(call.Arguments, seat.Control.Order, out Order order, out Reaction[] reactions, out float wait);
            if (problem != null) { call.Fail(problem); return; }
            JToken reflex = call.Arguments["reflex"];
            // The same situations once more must not interrupt what is being judged.
            if (reactions != null && !JToken.DeepEquals(reflex, seat.Reflex))
            {
                seat.Reflex = reflex;
                seat.Control.Reflexes.Learn(reactions);
            }
            Stop(seat);
            float now = battle.World.Tick * Arena.Dt;
            seat.Control.Give(order, battle.World.Tick);
            seat.Orders++;
            seat.HeardAt = Time.realtimeSinceStartup;
            seat.Act = call;
            seat.ActSince = now;
            seat.ActUntil = now + wait;
            seat.ActGivenUp = Time.realtimeSinceStartup + PausedWait;
        }

        // Answers a call to "act" once its time is up, or sooner when something happened that needs a new decision.
        void Finish(Seat seat)
        {
            int side = Array.IndexOf(seats, seat);
            JObject answer;
            if (!battle.Fighting) answer = Over(side);
            else
            {
                float now = battle.World.Tick * Arena.Dt;
                bool paused = Time.realtimeSinceStartup >= seat.ActGivenUp;
                if (now < seat.ActUntil && !paused && !(seat.Urgent && now >= seat.ActSince + SoonestNews)) return;
                answer = Situation(side);
                answer["status"] = paused && now == seat.ActSince ? "paused" : "fighting";
            }
            seat.Act.Reply(answer);
            seat.Act = null;
            seat.HeardAt = Time.realtimeSinceStartup;
        }

        // A call that a new fight or a newer call has made pointless.
        static void Stop(Seat seat)
        {
            seat.Act?.Reply(new JObject { ["status"] = "stopped", ["next"] = "这一场中止了，或者你又发了新的命令。要继续就调用 join" });
            seat.Act = null;
        }

        /// <summary>Reads an order. What is left out stays as it was. Returns what is wrong with it, or null.</summary>
        static string Read(JObject from, Order last, out Order order, out Reaction[] reactions, out float wait)
        {
            order = null;
            reactions = null;
            wait = ActWait;
            JToken say = from["say"], seconds = from["wait"], reflex = from["reflex"];
            string problem = Keys(from, out Reaction keys);
            if (problem != null) return problem;
            order = keys.Over(last ?? new Order());
            order.Say = Given(say) ? Clean(Word(say), LongestSay) : "";
            if (Given(seconds))
            {
                if (!Number(seconds, out wait)) return "wait 要写秒数，0 到 " + LongestActWait;
                wait = Mathf.Clamp(wait, 0, LongestActWait);
            }
            if (!Given(reflex)) return null;
            if (!(reflex is JArray list) || list.Count > Reflexes.Most) return "reflex 是一个列表，最多 " + Reflexes.Most + " 条，每条写 when 和要改的项。写空列表就是取消";
            var read = new List<Reaction>();
            foreach (JToken item in list)
            {
                if (!(item is JObject one)) return "reflex 的每一条要写成 {\"when\": \"…\", \"move\": \"…\"} 这样";
                problem = Keys(one, out Reaction reaction);
                if (problem != null) return "reflex 里，" + problem;
                reaction.When = Clean(Word(one["when"]), LongestWhen);
                if (reaction.When == "") return "reflex 的每一条都要有 when，写清楚是什么情况";
                read.Add(reaction);
            }
            reactions = read.ToArray();
            return null;
        }

        // What an order and each of its reactions have in common.
        static string Keys(JObject from, out Reaction keys)
        {
            keys = new Reaction();
            JToken move = from["move"], strike = from["strike"], alt = from["alt"], cast = from["cast"], weapon = from["weapon"];
            if (Given(move) && Array.IndexOf(Order.Moves, keys.Move = Word(move)) < 0) return "move 只能是 " + string.Join("、", Order.Moves);
            if (Given(strike) && Array.IndexOf(Order.Strikes, keys.Strike = Word(strike)) < 0) return "strike 只能是 " + string.Join("、", Order.Strikes);
            if (Given(alt)) { if (alt.Type != JTokenType.Boolean) return "alt 只能是 true 或 false"; keys.Alt = (bool)alt; }
            if (Given(cast)) { if (cast.Type != JTokenType.Boolean) return "cast 只能是 true 或 false"; keys.Cast = (bool)cast; }
            if (Given(weapon))
            {
                if (!Number(weapon, out float slot) || slot != 0 && slot != 1 && slot != 2) return "weapon 只能是 0（两件都用）、1 或 2";
                keys.Weapon = (int)slot;
            }
            return null;
        }

        static bool Given(JToken token) => token != null && token.Type != JTokenType.Null;
        static string Word(JToken token) => token != null && token.Type == JTokenType.String ? ((string)token).Trim() : "";

        static bool Number(JToken token, out float value)
        {
            bool right = token.Type == JTokenType.Integer || token.Type == JTokenType.Float;
            double number = right ? token.Value<double>() : 0;
            value = (float)number;
            return right && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        // Words from an agent go on the screen, on one line.
        static string Clean(string text, int longest)
        {
            text = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            return text.Length <= longest ? text : text.Substring(0, longest) + "…";
        }

        // What an agent is told ------------------------------------------------------------

        JObject Situation(int side)
        {
            Arena world = battle.World;
            Seat seat = seats[side];
            var answer = new JObject
            {
                ["status"] = "fighting",
                ["time"] = Tenth(world.Tick * Arena.Dt),
                ["time_left"] = Tenth((world.Laws.MatchTicks - world.Tick) * Arena.Dt),
                ["seen"] = Senses.Describe(world, side),        // word for word what Jev is told
                ["distance"] = Tenth((world.B[0].P - world.B[1].P).Length()),
                ["you"] = Pilot(world, side),
                ["foe"] = Pilot(world, 1 - side),
                ["news"] = new JArray(seat.News),
                ["order"] = seat.Control.Obeys(world) ? seat.Control.Order.ToString() : "没有有效的命令，内置 Agent 在代打",
            };
            if (seat.Reflex is JArray list && list.Count > 0) answer["reflex"] = Judged(seat.Control.Reflexes);
            seat.News.Clear();
            seat.Urgent = false;
            return answer;
        }

        // How the situations did since the last report, so that the agent can word them better.
        JToken Judged(Reflexes reflexes)
        {
            var answer = new JObject { ["as_ordered"] = reflexes.Picked[0], ["reactions"] = new JArray(reflexes.Picked.Skip(1)) };
            string[] unheard = reflexes.Unheard.ToArray();
            if (unheard.Length > 0) answer["not_judged"] = NoJev + "：" + string.Join("；", unheard);
            else if (reflexes.Asks) answer["jev"] = new JObject { ["unclear"] = reflexes.Unclear, ["failed"] = reflexes.Failed, ["milliseconds"] = jev.Milliseconds };
            if (reflexes.Trouble != null) answer["trouble"] = reflexes.Trouble;
            reflexes.Forget();
            return answer;
        }

        static JObject Pilot(Arena world, int side)
        {
            System.Numerics.Vector3 me = world.B[side].P, foe = world.B[1 - side].P;
            var weapons = new JArray();
            for (int k = side + 2; k < 2 + 2 * world.WeaponSlots; k += 2)
                if (world.B[k] != null)
                    weapons.Add(new JObject
                    {
                        ["weapon"] = k / 2, ["to_owner"] = Tenth((world.B[k].P - me).Length()), ["to_target"] = Tenth((world.B[k].P - foe).Length()), ["speed"] = Tenth(world.B[k].Velocity.Length()),
                    });
            int spell = world.SpellIndex(side);
            float wait = (world.SpellReadyAt[side] - world.Tick) * Arena.Dt;
            return new JObject
            {
                ["life"] = Tenth(world.HP[side]),
                ["qi_percent"] = Mathf.RoundToInt(100 * world.Qi[side] / world.Laws.Qi),
                ["vein_seconds"] = Tenth(world.VeinHeld[side] * Arena.Dt),
                ["in_vein"] = world.InVein(side),
                ["to_vein"] = Tenth((me - world.Laws.Vein).Length()),
                ["height"] = Tenth(me.Y),
                ["weapons"] = weapons,
                ["spell"] = spell < 0 ? "没带" : world.B[spell] != null ? "飞行中" : wait > 0 ? "还要 " + wait.ToString("0") + " 秒" : world.Qi[side] < world.Laws.SpellCost ? "灵力不足" : "就绪",
            };
        }

        JObject Over(int side)
        {
            Arena world = battle.World;
            var answer = new JObject { ["status"] = "over", ["next"] = "想再打一场就调用 join 等下一场，不想就到此为止" };
            if (!battle.Over) { answer["result"] = "这一场中途停了，没有结果"; return answer; }
            int winner = world.Winner;
            answer["result"] = winner < 0 ? "平局" : winner == side ? "你赢了" : "你输了";
            answer["you"] = Pilot(world, side);
            answer["foe"] = Pilot(world, 1 - side);
            answer["seconds"] = Tenth(world.Tick * Arena.Dt);
            return answer;
        }

        JObject Briefing(int side)
        {
            Laws laws = battle.World.Laws;
            Build mine = battle.Shown.builds[side], theirs = battle.Shown.builds[1 - side];
            Opponent foe = side == 0 ? battle.Shown.opponent : Opponent.Agent;
            JObject now = Situation(side);
            return new JObject
            {
                ["status"] = "fighting",
                ["side"] = Sides[side],
                ["rules"] = Rules(laws),
                ["your_kit"] = Kit(mine, true),
                ["foe_kit"] = foe == Opponent.Dummy ? (JToken)"木桩，不动也不还手" : foe == Opponent.Partner ? "陪练，只躲不还手" : Kit(theirs, false),
                ["move_works"] = mine[2] == null || !mine[2].IgnoresStick,
                ["reflex_works"] = "用 seen 里的固定说法写的 when，由程序当场判断。" + (jev == null ? NoJev : jev.Ready == false ? "要靠判断的 when 现在不起作用：" + jev.Trouble : "要靠判断的 when，由 Jev 判断，约慢半秒"),
                ["now"] = now,
                ["next"] = "马上调用 act 下第一道命令，模拟过就用模拟里最好的那一套。然后一直接着调用，打得顺就不用改，直到 status 变成 over" + (mine[2] != null && mine[2].IgnoresStick ? "。这套功法自己走位，move 不起作用，你管出手、变招、法术和兵器" : ""),
            };
        }

        static string Rules(Laws laws) => "先把对手的血打到 0 就赢。独自待在台中央的灵脉里（半径 " + laws.VeinRadius + " 米）累计 " + laws.VeinTicks / 60 + " 秒也直接赢，双方都在时谁都不计时。"
            + laws.MatchTicks / 60 + " 秒打完，剩血多的一方赢。灵力用完，兵器就不听使唤，灵力会自己恢复。";

        static JArray Kit(Build build, bool own)
        {
            var parts = new JArray();
            int weapon = 0;
            for (int slot = 0; slot < Build.Slots; slot++)
            {
                Part part = build[slot];
                if (part == null) continue;
                var item = new JObject { ["part"] = Build.SlotNames[slot], ["name"] = part.Title, ["note"] = part.Note };
                if (part.Kind == PartKind.Weapon) item["weapon"] = ++weapon;
                if (own) item["technique"] = part.Text;
                parts.Add(item);
            }
            return parts;
        }

        static double Tenth(float x) => Math.Round(x, 1);

        const string NoJev = "没有接上 Jev，要靠判断的 when 不起作用";

        const string Instructions =
            "识海是一款 3D 斗法游戏。你操纵场上的一个人物。有时间就先用 rehearse 模拟：不带参数调用一次，看双方的配置和内置 Agent 的成绩，再试几套打法，看着结果改，三到六次就够。然后调用 join 等开打。然后不停地调用 act：每次下一道战术，等几秒，返回最新战况。"
            + "你管战术，瞄准、躲闪和剑怎么飞由功法执行。命令一直有效，直到你改它。战斗不会停下来等你想，所以每次想得短一点。超过 15 秒没有新命令，内置 Agent 会先替你打。"
            + "来不及想的事写进 reflex：几种情况和各自的应变，每秒看几次战况，符合哪种就先照哪种打，都不符合就照你的命令打。"
            + "status 是 over 时这一场结束。";

        static JArray Tools()
        {
            JObject Word(string about, params string[] choices) => new JObject { ["type"] = "string", ["description"] = about, ["enum"] = new JArray(choices) };
            JObject Yes(string about) => new JObject { ["type"] = "boolean", ["description"] = about };
            JObject Tool(string name, string about, JObject properties) => new JObject
            {
                ["name"] = name, ["description"] = about,
                ["inputSchema"] = new JObject { ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false },
                ["annotations"] = new JObject { ["readOnlyHint"] = false, ["destructiveHint"] = false, ["openWorldHint"] = false },
            };
            return new JArray(
                Tool("rehearse", "开打前快进模拟，看一套打法值不值得用。只在备战时能用，用的是现在选好的双方配置。每套最多打 " + Rehearsed + " 场，起始位置各不相同，每套要几秒，返回胜率、怎么输的、每条应变占的时间，还有内置 Agent 打同样这些场的成绩（built_in）。"
                    + "不带 plans 调用，返回规则和双方配置。找不到比 built_in 更好的，就用它的打法：move 听功法、strike 强攻、alt false、cast true、没有应变。", new JObject
                {
                    ["side"] = Word("替哪一方试。不写就是留给 Agent 的那一方", Sides),
                    ["plans"] = new JObject
                    {
                        ["type"] = "array", ["maxItems"] = MostPlans, ["description"] = "一次最多 " + MostPlans + " 套。每套写 move、strike、alt、cast、weapon、reflex，意思和 act 的一样，没写的就是 built_in 的打法。reflex 的 when 只能用固定说法",
                        ["items"] = new JObject { ["type"] = "object" },
                    },
                }),
                Tool("join", "上场。等到有一场开打、而且有一方留给你，就返回规则、双方配置和当前战况。最多等 " + JoinWait + " 秒，返回 waiting 时再调用一次。", new JObject
                {
                    ["side"] = Word("想操纵哪一方。不写就坐空着的那一方", Sides),
                }),
                Tool("act", "下一道战术，等几秒，返回最新战况。没写的项保持原样，什么都不写就是只看战况。受重伤、对手放法术或独占灵脉时会提前返回。不停地调用它，直到 status 是 over。", new JObject
                {
                    ["move"] = Word("怎么走位。占灵脉：去台中央，在里面绕圈。逼近：贴到对手 3 米。绕行：离对手 8 米绕圈。拉开：离对手 14 米。闪开：有兵器或法术飞来就横着让开，没有就绕着对手走。听功法：不按方向键，由功法决定", Order.Moves),
                    ["strike"] = Word("怎么出手。强攻：一直按住左键，费灵力。轮番：按一阵松一阵。收手：松开左键，让灵力恢复。兵器在这两种情况下各做什么，看功法注释里的“左键”和“松开”", Order.Strikes),
                    ["alt"] = Yes("是否一直按住右键变招。做什么看功法注释里的“右键”，多半会盖过左键，所以用完记得改回 false。功法里没有用到 alt 就没有效果"),
                    ["cast"] = Yes("true：法术一就绪、灵力也够，就放。false：先留着"),
                    ["weapon"] = new JObject { ["type"] = "integer", ["description"] = "出手和变招用哪件兵器。0 是两件都用", ["enum"] = new JArray(0, 1, 2) },
                    ["reflex"] = new JObject
                    {
                        ["type"] = "array", ["maxItems"] = Reflexes.Most,
                        ["description"] = "可选。最多 " + Reflexes.Most + " 条应变，会一直用到你改它，空列表是取消。每条写 when（一句话说清是什么情况）和这时要改的项，没写的项照命令来。"
                            + "每次只选一条，几条都符合就选最前面的，要同时满足的条件写进同一条。尽量只用 seen 里的项和说法，这样由程序当场判断，不会错：" + Senses.Words
                            + "。写不成固定说法、要靠眼光判断的，例如“对手刚冲过头，露出空当”，交给很快的模型 Jev，约慢半秒，要用户接上它才有用（见 join 返回的 reflex_works）。例：{\"when\": \"对手的兵器正朝我方飞来，对手距离是中或远\", \"move\": \"闪开\", \"alt\": true}。返回的 reflex 里有每条被选中的次数，从没选中或老被选中就改写",
                        ["items"] = new JObject
                        {
                            ["type"] = "object", ["required"] = new JArray("when"), ["additionalProperties"] = false,
                            ["properties"] = new JObject
                            {
                                ["when"] = new JObject { ["type"] = "string", ["description"] = "什么情况，最多 " + LongestWhen + " 个字" },
                                ["move"] = Word("同 act 的 move", Order.Moves), ["strike"] = Word("同 act 的 strike", Order.Strikes), ["alt"] = Yes("同 act 的 alt"), ["cast"] = Yes("同 act 的 cast"),
                                ["weapon"] = new JObject { ["type"] = "integer", ["enum"] = new JArray(0, 1, 2), ["description"] = "同 act 的 weapon" },
                            },
                        },
                    },
                    ["say"] = new JObject { ["type"] = "string", ["description"] = "可选。对场上说的一句话，会显示在屏幕上，最多 " + LongestSay + " 个字" },
                    ["wait"] = new JObject { ["type"] = "number", ["description"] = "过几秒返回，0 到 " + LongestActWait + "，默认 " + ActWait, ["minimum"] = 0, ["maximum"] = LongestActWait },
                }));
        }
    }
}
