using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>
    /// What each key does in the techniques a person is carrying. The keys are always the same and the
    /// techniques give them their meaning, so the words come from the comments in the technique files.
    /// </summary>
    public sealed class KeyGuide
    {
        public const string Strike = "左键", Change = "右键", Rest = "松开", Move = "移动", Cast = "施法", Auto = "自动";
        static readonly Regex Line = new Regex("^#\\s*(" + string.Join("|", Strike, Change, Rest, Move, Cast, Auto) + ")\\s*[：:]\\s*(.+?)\\s*$");

        /// <summary>Reads "# 左键：…" and the like. Null if the line says nothing about a key.</summary>
        public static KeyValuePair<string, string>? Read(string comment)
        {
            System.Text.RegularExpressions.Match found = Line.Match(comment);
            return found.Success ? new KeyValuePair<string, string>(found.Groups[1].Value, found.Groups[2].Value) : (KeyValuePair<string, string>?)null;
        }

        static readonly Color Tip = new Color(0.55f, 0.36f, 0.16f);
        const float Width = 1240, Column = 570, Row = 44;
        readonly GameObject panel;
        readonly RectTransform rows;
        readonly Text title, footer;

        public KeyGuide(Transform parent, System.Action leave)
        {
            Image back = Ui.Box(parent, new Vector2(0.5f, 0.5f), new Vector2(0, -10), new Vector2(Width, 640), new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, 0.93f));
            panel = back.gameObject;
            title = Ui.Label(back.transform, new Vector2(0, 1), new Vector2(40, -20), new Vector2(Width - 80, 56), 34, TextAnchor.MiddleLeft);
            rows = Ui.Place<RectTransform>(back.transform, new Vector2(0, 1), new Vector2(40, -92), new Vector2(Width - 80, 10));
            footer = Ui.Label(back.transform, new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(Width - 80, 136), 23, TextAnchor.LowerCenter);
            Ui.Button(back.transform, Vector2.one, new Vector2(-32, -24), new Vector2(140, 46), "退出游戏", 22, Application.Quit);
            Ui.Button(back.transform, Vector2.one, new Vector2(-184, -24), new Vector2(140, 46), "换配置", 22, leave);
            panel.SetActive(false);
        }

        public void Hide() => panel.SetActive(false);

        public void Show(string heading, Build build, string next)
        {
            panel.SetActive(true);
            title.text = heading;
            foreach (Transform old in rows) Object.Destroy(old.gameObject);
            Part[] weapons = Weapons(build);
            float top = Card(build.Whole), deepest = top;
            for (int i = 0; i < weapons.Length; i++)
            {
                float x = i * (Column + 20), y = top;
                Label(x, y, Column, (weapons.Length < 2 ? "" : !weapons[i].TakesKeys ? "自动，不用选    " : weapons.All(w => w.TakesKeys) ? "按 " + (i + 1) + " 选中    " : "听你指挥    ") + weapons[i].Title, 26, Ui.Paper);
                y -= 38;
                Label(x, y, Column, weapons[i].Note, 19, Ui.Faint);
                y -= 40;
                foreach (KeyValuePair<string, string> key in Keys(weapons[i])) { Key(x, y, Column, key.Key, key.Value); y -= Row; }
                deepest = Mathf.Min(deepest, y);
            }
            float at = deepest - 14;
            Key(0, at, 2 * Column, "WASD", (build[2] == null ? "" : build[2].Keys.TryGetValue(Move, out string walk) ? walk : build[2].IgnoresStick ? "自动走位，不听方向键" : build[2].Note) is string own && own != "" ? own : "飞去哪由你决定，松手后还会滑一小段");
            at -= Row;
            if (build[2] == null || !build[2].IgnoresStick) { Key(0, at, 2 * Column, "升降", "空格上升，Shift 下降"); at -= Row; }
            if (SteersByKey(build)) { Key(0, at, 2 * Column, Change, ChangeOfBody(build)); at -= Row; }
            if (build[3] != null) { Key(0, at, 2 * Column, "E", build[3].Keys.TryGetValue(Cast, out string cast) ? cast : build[3].Note); at -= Row; }
            foreach (Part talisman in Enumerable.Range(4, 2).Select(i => build[i]).Where(p => p != null))
            {
                Key(0, at, 2 * Column, "符", "自动触发：" + (talisman.Keys.TryGetValue(Auto, out string when) ? when : talisman.Note));
                at -= Row;
            }
            footer.text = "用触控板：点一下就出一剑，按住就一直出；右键是双指点按。也可以用键盘 J 代替左键，K 代替右键\n不用一直左右走：拿不准就松开方向键，或者往灵脉靠\n" + (weapons.Length > 1 && weapons.All(w => w.TakesKeys) ? "一次指挥一把兵器，没选中的那把照“松开”行动\n" : "") + next;
            ((RectTransform)panel.transform).sizeDelta = new Vector2(Width, 92 - at + 162);
        }

        /// <summary>Whether the right button changes how the pilot moves, whichever weapon is in hand.</summary>
        public static bool SteersByKey(Build build) => build[2] != null && build[2].Uses("alt");

        /// <summary>Whether any weapon or the body technique of a kit reads the right button.</summary>
        public static bool ListensToChange(Loadout kit) => kit.Weapons.Select(w => w.Technique).Append(kit.Body).Any(t => t != null && Regex.IsMatch(Regex.Replace(t, "#.*", ""), @"\balt\b"));

        static string ChangeOfBody(Build build) => build[2].Keys.TryGetValue(Change, out string text) ? text : "换一种走位，作者没写说明";

        /// <summary>The keys of the weapon in hand on one line, for the edge of the screen.</summary>
        public static string Brief(Build build, int focus)
        {
            Part[] weapons = Weapons(build);
            var parts = new List<string>();
            if (focus >= 1 && focus <= weapons.Length)
            {
                if (weapons.Length > 1) parts.Add("【" + NameOf(weapons[focus - 1]) + "】");
                parts.AddRange(Keys(weapons[focus - 1]).Select(k => k.Key + " " + k.Value));
            }
            if (SteersByKey(build)) parts.Add(Change + " " + ChangeOfBody(build));
            return string.Join("    ", parts);
        }

        // As the engine counts them: an empty first slot is closed up.
        public static Part[] Weapons(Build build) => Enumerable.Range(0, 2).Select(i => build[i]).Where(p => p != null).ToArray();

        public static string NameOf(Part weapon) => (weapon.Material == "light" ? "轻剑" : weapon.Material == "heavy" ? "重剑" : "石块") + (weapon.TakesKeys ? "" : "·自动");

        static IEnumerable<KeyValuePair<string, string>> Keys(Part weapon)
        {
            string[] order = { Strike, Rest, Change, Auto };
            foreach (string key in order)
                if (weapon.Keys.TryGetValue(key, out string text)) yield return new KeyValuePair<string, string>(key, text);
            // A technique whose author left the keys unexplained.
            if (weapon.Keys.Count == 0) yield return new KeyValuePair<string, string>(weapon.Uses("held") ? Strike : Auto, weapon.Note);
            if (weapon.Uses("alt") && !weapon.Keys.ContainsKey(Change)) yield return new KeyValuePair<string, string>(Change, "有变招，作者没写说明");
        }

        Text Label(float x, float y, float width, string text, int size, Color color)
        {
            Text label = Ui.Label(rows, new Vector2(0, 1), new Vector2(x, y), new Vector2(width, 36), size, TextAnchor.MiddleLeft);
            label.text = text;
            label.color = color;
            return label;
        }

        const string Simulated = "（程序对打的结果，不是真人）";

        // How to play the kit, in two columns above the keys. Returns where the keys begin.
        float Card(Kit kit)
        {
            if (kit == null || kit.Card.Count == 0) return 0;
            float y = 0;
            int placed = 0;
            foreach (string line in Kit.CardLines)
            {
                if (line == Kit.Detail || !kit.Card.TryGetValue(line, out string text)) continue;
                bool measured = line == "实测";
                if (measured && placed % 2 == 1) placed++;      // a row of its own
                y = -(placed / 2) * Row;
                Text shown = Key(placed % 2 * (Column + 20), y, measured ? 2 * Column : Column, line, measured ? text + Simulated : text, Tip);
                if (measured && kit.Card.TryGetValue(Kit.Detail, out string numbers))
                {
                    bool open = false;
                    Ui.Button(rows, new Vector2(0, 1), new Vector2(Width - 80 - 84, y), new Vector2(84, 36), Kit.Detail, 21, () => shown.text = (open = !open) ? numbers : text + Simulated);
                }
                placed++;
            }
            y -= Row + 8;
            Ui.Box(rows, new Vector2(0, 1), new Vector2(0, y), new Vector2(Width - 80, 2), new Color(1, 1, 1, 0.18f));
            return y - 18;
        }

        void Key(float x, float y, float width, string key, string text) => Key(x, y, width, key, text, Ui.Chosen);

        Text Key(float x, float y, float width, string key, string text, Color color)
        {
            Image chip = Ui.Box(rows, new Vector2(0, 1), new Vector2(x, y), new Vector2(84, 36), color);
            Ui.Label(chip.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(84, 36), 21, TextAnchor.MiddleCenter).text = key;
            return Label(x + 100, y, width - 100, text, 23, Ui.Paper);
        }
    }
}
