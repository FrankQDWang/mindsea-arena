using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using V = System.Numerics.Vector3;

namespace Mindsea.Game
{
    /// <summary>What to do instead of the order while something is the case. What it leaves out stays as ordered.</summary>
    public sealed class Reaction
    {
        public string When, Move, Strike;
        public bool? Alt, Cast;
        public int? Weapon;

        /// <summary>Whether it chooses what to strike with, which takes longer than moving.</summary>
        public bool Chooses => Strike != null || Alt != null || Cast != null || Weapon != null;

        public Order Over(Order order) => new Order
        {
            Move = Move ?? order.Move, Strike = Strike ?? order.Strike, Alt = Alt ?? order.Alt, Cast = Cast ?? order.Cast, Weapon = Weapon ?? order.Weapon, Say = order.Say,
        };
    }

    /// <summary>One answer to "which of these is the case now". A trouble means that there is no answer.</summary>
    public sealed class Verdict
    {
        public string Choice, Trouble;
        public float Probability;
        public bool Final;          // asking the same again would fail again
    }

    /// <summary>Something that picks one of a few options within a fraction of a second.</summary>
    public interface IJudge
    {
        /// <summary>Asks without waiting. The function returned gives null until the answer is there.</summary>
        Func<Verdict> Ask(JObject question);
    }

    /// <summary>
    /// The fast half of an outside agent. The language model says beforehand which situations matter and what to
    /// do in each. Several times a second it is found out which of them is the case: by rule where the situation
    /// is put in the fixed words, else by a fast judge. Without a clear answer the order itself counts. Neither
    /// is quicker than a person's nerves, see Nerves.
    /// </summary>
    public sealed class Reflexes
    {
        public const int Most = 5;
        public const string Question = "now";
        const string AsOrdered = "按原计划";
        const float Sure = 0.5f;            // probability from which an answer counts
const int Look = 9;                 // steps between two glimpses of the fight. Oftener won no more, and dodges stopped halfway
        const int Pause = 9, Holds = 60;    // steps between two questions, and how long an answer stays good
        const int MostGlimpses = 12;
        const int FirstRest = 60, LongestRest = 300;
        public const int MostWaiting = 4;          // questions on their way, so that a slow line does not make them rarer

        readonly IJudge judge;
        readonly int pause, holds;
        readonly bool remembers, reads;
        Reaction[] reactions = new Reaction[0];
        Func<JToken, bool>[] checks = new Func<JToken, bool>[0];    // null for a situation that takes judgement
        /// <summary>The fight as it looked at one moment, and which situations were the case.</summary>
        sealed class Glimpse { public JObject State; public int At; public bool[] Is; }
        sealed class Asked { public string State; public int At; public Func<Verdict> Answer; }

        readonly List<Glimpse> glimpses = new List<Glimpse>();      // the newest last
        readonly List<Asked> waiting = new List<Asked>();
        readonly Dictionary<string, Verdict> known = new Dictionary<string, Verdict>();     // what the judge said about a state in the same words
        int askedAt = -LongestRest, heardAt = -LongestRest, holdsUntil, restsUntil, failures;     // failures in a row
        bool stopped;
        Reaction heard;             // what the judge said last
        Reaction[] judged = new Reaction[0];        // those that take judgement

        /// <summary>What applies now, or null for the order as it was given.</summary>
        public Reaction Now { get; private set; }
        /// <summary>Whether the judge chose what applies now.</summary>
        public bool Judged => Now != null && Now == heard;
        /// <summary>Whether any situation is one for the judge.</summary>
        public bool Asks => judge != null && judged.Length > 0;
        /// <summary>The situations that wait for a judge nobody has connected.</summary>
        public IEnumerable<string> Unheard => judge != null ? new string[0] : judged.Select(r => r.When);
        public string Trouble { get; private set; }
        /// <summary>How often the judge gave a clear answer in this fight.</summary>
        public int Answers { get; private set; }
        /// <summary>Since the last look: how often the order itself and each reaction applied, then unclear answers and failures.</summary>
        public int[] Picked { get; private set; } = new int[1];
        public int Unclear { get; private set; }
        public int Failed { get; private set; }

        public Reflexes(IJudge judge, int pause = Pause, int holds = Holds, bool remembers = true, bool reads = true) { this.judge = judge; this.remembers = remembers; this.reads = reads; this.pause = pause; this.holds = holds; }

        public IReadOnlyList<Reaction> Reactions => reactions;

        /// <summary>
        /// New reactions. When the situations for the judge are still the same, what it said and what it is being
        /// asked stay good, so that a change of mind of the agent leaves no gap.
        /// </summary>
        public void Learn(Reaction[] now)
        {
            Reaction[] before = judged;
            reactions = now;
            checks = now.Select(r => reads ? Situations.Read(r.When) : null).ToArray();
            judged = now.Where((r, i) => checks[i] == null).ToArray();
            foreach (Glimpse g in glimpses) g.Is = Read(g.State);
            if (before.Select(r => r.When).SequenceEqual(judged.Select(r => r.When))) heard = heard == null ? null : judged[Array.IndexOf(before, heard)];
            else
            {
                waiting.Clear();
                known.Clear();
                heard = null;
            }
            if (stopped) Trouble = null;
            stopped = false;
            Now = heard;
            Forget();
        }

        public void Forget() { Picked = new int[reactions.Length + 1]; Unclear = Failed = 0; }

        /// <summary>
        /// Call once every step. Nothing here waits: the rules are checked several times a second, the judge is asked
        /// alongside, also while a rule applies, and the order goes on until one of them says something else.
        /// </summary>
        public void Step(Arena world, int side)
        {
            int tick = world.Tick;
            bool looks = glimpses.Count == 0 || tick >= glimpses[glimpses.Count - 1].At + Look;
            if (looks)
            {
                JObject state = Senses.Describe(world, side);
                glimpses.Add(new Glimpse { State = state, At = tick, Is = Read(state) });
                if (glimpses.Count > MostGlimpses) glimpses.RemoveAt(0);
                if (judge != null && judged.Length > 0 && !stopped && tick >= askedAt + pause && tick >= restsUntil) Ask(state, tick);
            }
            for (int i = 0; i < waiting.Count; i++)
            {
                if (tick < waiting[i].At + Later(Nerves.Choose)) continue;
                Verdict verdict = waiting[i].Answer();
                if (verdict == null) continue;
                Asked one = waiting[i];
                waiting.RemoveAt(i--);
                if (verdict.Trouble == null && remembers) known[one.State] = verdict;
                if (one.At <= heardAt) continue;        // overtaken by a later one
                heardAt = verdict.Trouble == null ? one.At : tick;
                Take(verdict, tick);
            }
            if (tick >= holdsUntil) heard = null;
            int first = Array.FindIndex(reactions, r => Noticed(r, tick));
            Now = first < 0 ? heard : reactions[first];
            if (looks) Picked[1 + Array.IndexOf(reactions, Now)]++;
        }

        // Steps before a glimpse counts, so that on average it takes this long from the moment something is the case.
        static int Later(float seconds) => Math.Max(0, Nerves.Steps(seconds) - Look / 2);

        bool[] Read(JObject state) => checks.Select(c => c != null && c(state)).ToArray();

        bool Noticed(Reaction reaction, int tick)
        {
            int before = tick - Later(reaction.Chooses ? Nerves.Choose : Nerves.Notice);
            Glimpse last = glimpses.FindLast(g => g.At <= before);
            return last != null && last.Is[Array.IndexOf(reactions, reaction)];
        }

        void Ask(JObject state, int tick)
        {
            string words = state.ToString(Newtonsoft.Json.Formatting.None);
            if (waiting.Count >= MostWaiting || waiting.Exists(w => w.State == words)) return;
            askedAt = tick;
            waiting.Add(new Asked { State = words, At = tick, Answer = known.TryGetValue(words, out Verdict same) ? () => same : judge.Ask(Ask(state)) });
        }

        void Take(Verdict verdict, int tick)
        {
            Trouble = verdict.Trouble;
            if (verdict.Trouble != null)
            {
                Failed++;
                stopped = verdict.Final;
                // One late answer is normal.
                if (++failures > 1) restsUntil = tick + Math.Min(FirstRest << Math.Min(failures - 2, 8), LongestRest);
                return;
            }
            failures = 0;
            int pick = Array.FindIndex(judged, r => Name(Array.IndexOf(judged, r)) == verdict.Choice);
            if (verdict.Choice != AsOrdered && pick < 0 || verdict.Probability < Sure) { Unclear++; return; }
            Answers++;
            heard = pick < 0 ? null : judged[pick];
            holdsUntil = tick + holds;
        }

        static string Name(int judged) => "应变" + "一二三四五"[judged];

        JObject Ask(JObject state)
        {
            // Such judges lean to the first option, so that one is the harmless one.
            var options = new JObject { [AsOrdered] = "下面几种情况都不符合" };
            for (int i = 0; i < judged.Length; i++) options[Name(i)] = judged[i].When;
            return new JObject
            {
                ["state"] = state,
                ["questions"] = new JObject
                {
                    [Question] = new JObject { ["type"] = "choice", ["instructions"] = "`state` 是一场斗法此刻的情况。选项里的“我”和“你”都指我方。哪一条说的正是此刻的情况？", ["criteria"] = options },
                },
            };
        }

        /// <summary>Reads an answer in the format of TypeSafe's System One interface.</summary>
        public static Verdict Read(string body)
        {
            try
            {
                JToken answer = JObject.Parse(body)["answers"][Question];
                string choice = (string)answer["choice"];
                return new Verdict { Choice = choice, Probability = (float)answer["probabilities"][choice] };
            }
            catch (Exception e) when (e is Newtonsoft.Json.JsonException || e is InvalidOperationException || e is NullReferenceException || e is ArgumentException || e is FormatException || e is InvalidCastException || e is OverflowException)
            {
                return new Verdict { Trouble = "Jev 的回答看不懂" };
            }
        }
    }

    /// <summary>
    /// Puts a fight into words for a judge that reads well but does not calculate: distances, times and shares
    /// come as named steps. The words here are also what an agent should use for its situations.
    /// </summary>
    public static class Senses
    {
        /// <summary>For the agent that writes the situations.</summary>
        public const string Words =
            "有来袭、没有来袭，来袭马上、快了、还有一会儿（兵器或法术 0.3、0.6、1 秒内会打中我方）。对手距离贴身（4 米内）、近（4 到 8）、中（8 到 13）、远（13 以上），对手在靠近、在远离、不变。"
            + "对手的兵器在它身边、在我方附近、在别处、看不见。我方的兵器在我方身边、在对手附近、在别处。我方灵力充足（60% 以上）、一般（30 到 60）、不多（10 到 30）、快没了。"
            + "血量我方领先、差不多、我方落后。灵脉没人、只有我方、只有对手、双方都在。我方在灵脉里、在灵脉外。我方的法术就绪、没就绪。有场时：我方的场或对手的场，正在成形，罩住我方、对手或双方。镜头外的来袭看不见，对手的灵力和法术好没好也看不见";

        const float Reach = 2, Ahead = 1;       // metres by which something may miss, seconds to look ahead

        public static JObject Describe(Arena world, int side)
        {
            Body me = world.B[side], foe = world.B[1 - side];
            V to = foe.P - me.P;
            float distance = to.Length(), closing = distance < 0.01f ? 0 : -V.Dot(to, foe.Velocity - me.Velocity) / distance;
            float lead = world.HP[side] - world.HP[1 - side];
            int spell = world.SpellIndex(side);
            bool mine = world.InVein(side), theirs = world.InVein(1 - side);
            var told = new JObject
            {
                ["来袭"] = Coming(world, side),
                ["对手距离"] = (distance < 4 ? "贴身" : distance < 8 ? "近" : distance < 13 ? "中" : "远") + "，" + (closing > 1.5f ? "在靠近" : closing < -1.5f ? "在远离" : "不变"),
                ["对手的兵器"] = Weapons(world, 1 - side, side, "在它身边", "在我方附近"),
                ["我方的兵器"] = Weapons(world, side, side, "在我方身边", "在对手附近"),
                ["我方的灵力"] = Qi(world, side),
                ["血量"] = lead > 8 ? "我方领先" : lead < -8 ? "我方落后" : "差不多",
                ["灵脉"] = (mine && theirs ? "双方都在" : mine ? "只有我方" : theirs ? "只有对手" : "没人") + "，我方离灵脉" + (mine ? "很近，就在里面" : (me.P - world.Laws.Vein).Length() < 9 ? "不远" : "很远"),
                ["我方的法术"] = world.HasField(side) ? world.Tick >= world.FieldReadyAt[side] && world.Qi[side] >= world.Laws.FieldCost ? "就绪" : "没就绪"
                    : spell < 0 ? "没带" : world.B[spell] == null && world.Tick >= world.SpellReadyAt[side] && world.Qi[side] >= world.Laws.SpellCost ? "就绪" : "没就绪",
            };
            string fields = Fields(world, side);
            if (fields != "") told["场"] = fields;
            return told;
        }

        // Fields that are up or forming, and whom they hold. Empty when there is none, which is most of the time.
        static string Fields(Arena world, int side)
        {
            var told = new List<string>();
            for (int s = 0; s < 2; s++)
            {
                if (!world.HasField(s) || world.Tick >= world.FieldEnd[s]) continue;
                bool Holds(int pilot) => (world.B[pilot].P - world.FieldAt[s]).Length() <= world.Laws.FieldRadius;
                bool me = Holds(side), foe = Holds(1 - side);
                told.Add((s == side ? "我方的场" : "对手的场") + (world.FieldOpen(s) ? "" : "正在成形，") + (me && foe ? "罩住双方" : me ? "罩住我方" : foe ? "罩住对手" : "里面没有人"));
            }
            return string.Join("；", told);
        }

        static string Qi(Arena world, int side)
        {
            float share = world.Qi[side] / world.Laws.Qi;
            return share > 0.6f ? "充足" : share > 0.3f ? "一般" : share > 0.1f ? "不多" : "快没了";
        }

        static string Weapons(Arena world, int side, int eyes, string home, string away)
        {
            var places = new List<string>();
            for (int k = side + 2; k < 2 + 2 * world.WeaponSlots; k += 2)
            {
                if (world.B[k] == null) continue;
                float own = (world.B[k].P - world.B[side].P).Length(), other = (world.B[k].P - world.B[1 - side].P).Length();
                if (side != eyes && !Nerves.Sees(world, eyes, world.B[k].P)) { places.Add("看不见"); continue; }
                places.Add(other < 4 && other < own ? away : own < 4 ? home : "在别处");
            }
            return places.Count == 0 ? "没有" : string.Join("；", places.Distinct());
        }

        static string Coming(Arena world, int side)
        {
            int first = Next(world, side, out float time);
            if (first < 0) return "没有";
            return "对手的" + (first == world.SpellIndex(1 - side) ? "法术" : "兵器") + "正朝我方飞来，" + (time < 0.3f ? "马上就打中" : time < 0.6f ? "快了" : "还有一会儿");
        }

        /// <summary>The foe's weapon or spell in view that will reach this pilot first, or -1 when none will soon.</summary>
        public static int Next(Arena world, int side, out float time)
        {
            int first = -1;
            time = Ahead;
            for (int k = 3 - side; k < world.B.Length; k += 2)
            {
                Body b = world.B[k];
                if (b == null || !Nerves.Sees(world, side, b.P)) continue;
                V p = b.P - world.B[side].P, v = b.Velocity - world.B[side].Velocity;
                float fast = v.LengthSquared();
                if (fast < 16) continue;
                float t = -V.Dot(p, v) / fast;
                if (t <= 0 || t >= time || (p + t * v).Length() > Reach) continue;
                first = k;
                time = t;
            }
            return first;
        }
    }
}
