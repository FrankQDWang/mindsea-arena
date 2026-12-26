using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Mindsea.Game
{
    /// <summary>
    /// Reads a situation that is put together from the words of Senses, for example "没有来袭，且我方灵力不多或快没了".
    /// Such a one can be checked by rule, at once and without mistakes. Whatever else an agent writes takes judgement.
    /// </summary>
    public static class Situations
    {
        static readonly string[] Coming = { "没有", "马上", "快了", "还有一会儿" }, Far = { "贴身", "近", "中", "远" }, Closing = { "靠近", "远离", "不变" };
        static readonly string[] Mine = { "在我方身边", "在对手附近", "在别处" }, Theirs = { "在它身边", "在我方附近", "在别处", "看不见" };
        static readonly string[] Qi = { "充足", "一般", "不多", "快没了" }, Life = { "领先", "差不多", "落后" };
        static readonly string[] Vein = { "没人", "只有我方", "只有对手", "双方都在" }, Away = { "很近", "不远", "很远" };
        // Everything that may stand around the words above. What is left over means that it says more than can be checked.
        const string Around = @"[:：“”""]|\d+秒内|来袭|兵器或法术|兵器|法术|灵力|灵脉|血量|距离|对手|我方|双方|离|均|各自|各|都|正|为|是|的|在|里|内|有|只|且|而且|并且|同时|或者|或|、|了|时|到|之间|任一|朝|飞来|会|就|打中|它";

        /// <summary>A check of what Senses.Describe tells, or null when this takes judgement.</summary>
        public static Func<JToken, bool> Read(string when)
        {
            string text = Regex.Replace(when ?? "", "我方|你方|我|你", "我方").Replace("我方的", "我方").Replace("对手的", "对手").Replace("自己", "我方").Replace("，罩住", "罩住");
            var checks = new List<Func<JToken, bool>>();
            foreach (string part in Regex.Split(text, "[，。；,;]|且|并且|同时"))
            {
                string clause = Regex.Replace(part, @"\s", "");
                if (clause == "") continue;
                Func<JToken, bool> check = Clause(clause);
                if (check == null) return null;
                checks.Add(check);
            }
            return checks.Count == 0 ? (Func<JToken, bool>)null : state => checks.TrueForAll(c => c(state));
        }

        static Func<JToken, bool> Clause(string c)
        {
            if (c.Contains("场")) return Field(c);
            if (c.Contains("来袭") || c.Contains("飞来") || c.Contains("打中")) return Coming.Any(c.Contains) ? One("来袭", -1, Coming, c) : Plain(c) ? state => !Part(state, "来袭", 0).StartsWith("没有") : (Func<JToken, bool>)null;
            int mine = c.IndexOf("我方"), theirs = c.IndexOf("对手");
            if (c.Contains("兵器"))
            {
                int at = c.IndexOf("兵器");
                return mine >= 0 && mine < at ? One("我方的兵器", -1, Mine, c) : theirs >= 0 && theirs < at ? One("对手的兵器", -1, Theirs, c.Replace("它的", "").Replace("在对手身边", "在它身边")) : null;
            }
            if (c.Contains("灵力"))
            {
                // Nobody sees how much the opponent has left.
                return mine < 0 || theirs >= 0 || c.Contains("双方") ? null : One("我方的灵力", -1, Qi, c);
            }
            if (c.Contains("灵脉"))
            {
                if (Vein.Any(c.Contains)) return One("灵脉", 0, Vein, c);
                if (theirs >= 0) return null;
                if (Away.Any(c.Contains)) return One("灵脉", 1, Away, c);
                if (Regex.IsMatch(c, "不在.*灵脉[里内]?$|灵脉外")) return state => !Part(state, "灵脉", -1).Contains("里面");
                return Regex.IsMatch(c, "在灵脉[里内]?$") ? state => Part(state, "灵脉", -1).Contains("里面") : (Func<JToken, bool>)null;
            }
            if (c.Contains("血量") || Life.Any(c.Contains)) return theirs >= 0 ? null : One("血量", -1, Life, c);
            if (c.Contains("法术"))
                return theirs >= 0 ? null : c.Contains("没就绪") ? state => Part(state, "我方的法术", -1) != "就绪" : c.Contains("就绪") ? state => Part(state, "我方的法术", -1) == "就绪" : (Func<JToken, bool>)null;
            if (theirs < 0 && !c.Contains("距离")) return null;
            if (Closing.Any(c.Contains)) return One("对手距离", 1, Closing, c);
            return One("对手距离", 0, Far, c);
        }

        // "对手的场罩住我方", "我方在对手的场里", "对手的场正在成形". Without a field nothing is told about it.
        static Func<JToken, bool> Field(string c)
        {
            var whose = Regex.Match(c, "(我方|对手)(放下|放)?的?场");
            if (!whose.Success || Regex.IsMatch(c, "不|没|或")) return null;
            string field = whose.Groups[1].Value + "的场", rest = c.Remove(whose.Index, whose.Length);
            bool forming = rest.Contains("正在成形"), both = rest.Contains("双方"), me = both || rest.Contains("我方"), foe = both || rest.Contains("对手");
            if (!Plain(Regex.Replace(rest, "正在成形|罩住|里面", ""))) return null;
            return state =>
            {
                string said = ((string)state["场"] ?? "").Split('；').FirstOrDefault(f => f.StartsWith(field));
                return said != null && (!forming || said.Contains("成形")) && (!me || said.EndsWith("我方") || said.EndsWith("双方")) && (!foe || said.EndsWith("罩住对手") || said.EndsWith("双方"));
            };
        }

        static string Part(JToken state, string item, int part)
        {
            string said = (string)state[item];
            return part < 0 ? said : said.Split('，').ElementAtOrDefault(part) ?? "";
        }

        // True when the item says one of the words that the clause names, or none of them after "不是".
        static Func<JToken, bool> One(string item, int part, string[] all, string clause)
        {
            string[] named = all.Where(clause.Contains).ToArray();
            bool not = clause.Contains("不是");
            if (named.Length == 0 || !Plain(named.Aggregate(clause, (rest, word) => rest.Replace(word, "")).Replace("不是", ""))) return null;
            return state => { string said = Part(state, item, part); return Array.Exists(named, said.Contains) != not; };
        }

        static bool Plain(string rest) => Regex.Replace(rest, Around, "") == "";
    }
}
