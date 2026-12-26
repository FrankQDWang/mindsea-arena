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
        /// <summary>How to press the second key without a mouse. Said each time, because nothing on a trackpad shows it.</summary>
        public const string TwoFingers = "（触控板：两指一起按）";
        static readonly Regex Line = new Regex("^#\\s*(" + string.Join("|", Strike, Change, Rest, Move, Cast, Auto) + ")\\s*[：:]\\s*(.+?)\\s*$");

        /// <summary>Reads "# 左键：…" and the like. Null if the line says nothing about a key.</summary>
        public static KeyValuePair<string, string>? Read(string comment)
        {
            System.Text.RegularExpressions.Match found = Line.Match(comment);
            return found.Success ? new KeyValuePair<string, string>(found.Groups[1].Value, found.Groups[2].Value) : (KeyValuePair<string, string>?)null;
        }

        static readonly Regex Guard = new Regex("护身|盾|挡|防");
        /// <summary>Whether the second key of a kit puts up a guard that stays while the key is down.</summary>
        public static bool Guards(Build build) => Weapons(build).Any(w => w.TakesKeys && w.Keys.TryGetValue(Change, out string words) && Guard.IsMatch(words));

        const float Width = 860, Row = 56;
        readonly GameObject panel;
        readonly RectTransform rows;
        readonly Text title;
        readonly Text more;
        Build build;
        bool detailed;

        /// <summary>The page while a fight is paused: every key with one line, and the rest only when asked for.</summary>
        public KeyGuide(Transform parent, System.Action leave)
        {
            Image back = Ui.Box(parent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(Width, 640), new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, 0.9f));
            panel = back.gameObject;
            title = Ui.Label(back.transform, new Vector2(0.5f, 1), new Vector2(0, -26), new Vector2(Width - 80, 64), 44, TextAnchor.MiddleCenter);
            title.font = Ui.Carved;
            rows = Ui.Place<RectTransform>(back.transform, new Vector2(0, 1), new Vector2(60, -118), new Vector2(Width - 120, 10));
            more = Ui.Button(back.transform, new Vector2(0.5f, 0), new Vector2(-190, 30), new Vector2(170, 52), "", 23, () => { detailed = !detailed; Fill(); }).GetComponentInChildren<Text>();
            Ui.Button(back.transform, new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(170, 52), "换招式", 23, leave);
            Ui.Button(back.transform, new Vector2(0.5f, 0), new Vector2(190, 30), new Vector2(170, 52), "退出游戏", 23, Application.Quit);
            Text go = Ui.Label(back.transform, new Vector2(0.5f, 0), new Vector2(0, -52), new Vector2(Width, 40), 23, TextAnchor.MiddleCenter);
            go.text = "点击空白处继续";
            panel.SetActive(false);
        }

        public void Hide() => panel.SetActive(false);

        public void Show(Build build)
        {
            this.build = build;
            detailed = false;
            panel.SetActive(true);
            title.text = build.Name;
            Fill();
        }

        void Fill()
        {
            foreach (Transform old in rows) Object.Destroy(old.gameObject);
            more.text = detailed ? "按键" : "详情";
            float y = detailed ? Details() : AllKeys();
            ((RectTransform)panel.transform).sizeDelta = new Vector2(Width, 118 - y + 116);
        }

        float AllKeys()
        {
            float y = 0;
            void Line(string text, params string[] keys)
            {
                float x = 0;
                foreach (string key in keys) x += Ui.Key(rows, new Vector2(x, y - 15), key, 38) + 6;
                Text words = Ui.Label(rows, new Vector2(0, 1), new Vector2(200, y), new Vector2(Width - 320, 40), 24, TextAnchor.MiddleLeft);
                words.text = text;
                y -= Row;
            }
            Part[] weapons = Weapons(build), mine = weapons.Where(w => w.TakesKeys).ToArray();
            for (int i = 0; i < mine.Length; i++)
            {
                if (mine.Length > 1) Line("指挥第 " + (i + 1) + " 把：" + NameOf(mine[i]), (System.Array.IndexOf(weapons, mine[i]) + 1).ToString());
                foreach (KeyValuePair<string, string> key in Keys(mine[i])) Line(key.Value, key.Key == Strike ? new[] { Strike, "J" } : key.Key == Change ? new[] { Change } : new[] { key.Key });
            }
            if (SteersByKey(build)) Line(ChangeOfBody(build), Change);
            foreach (Part talisman in Talismans(build)) if (talisman.Keys.TryGetValue(Change, out string pressed)) Line(pressed, Change);
            if (build[3] != null) Line(build[3].Keys.TryGetValue(Cast, out string cast) ? cast : build[3].Note, "E");
            if (build[2] == null || !build[2].IgnoresStick)
            {
                Line("走位", "W", "A", "S", "D");
                Line("升、降", "空格", "Shift");
            }
            Text rest = Ui.Label(rows, new Vector2(0, 1), new Vector2(0, y - 6), new Vector2(Width - 120, 64), 20, TextAnchor.MiddleCenter);
            rest.text = "触控板：一指按是左键，两指一起按是右键\nQ 自由视角        R 重来        M 静音        L 剑尖的预测线        Tab 换招式";
            rest.color = Ui.Faint;
            return y - 76;
        }

        // How to play the kit as a whole, what acts by itself, and what a program measured.
        float Details()
        {
            float y = 0;
            void Line(string name, string text)
            {
                Text head = Ui.Label(rows, new Vector2(0, 1), new Vector2(0, y), new Vector2(90, 36), 21, TextAnchor.UpperLeft);
                head.text = name;
                head.color = Ui.Faint;
                Text words = Ui.Label(rows, new Vector2(0, 1), new Vector2(100, y), new Vector2(Width - 220, 300), 23, TextAnchor.UpperLeft);
                words.text = text;
                y -= Mathf.Max(36, words.preferredHeight + 8) + 10;
            }
            if (build.Whole != null)
                foreach (string line in Kit.CardLines)
                    if (build.Whole.Card.TryGetValue(line, out string text)) Line(line, line == (build.Whole.Card.ContainsKey(Kit.Detail) ? Kit.Detail : "实测") ? text + "（程序对打的结果，不是真人）" : text);
            foreach (Part own in Weapons(build).Where(w => !w.TakesKeys)) Line("兵器", NameOf(own) + "，" + own.Note);
            foreach (Part talisman in Talismans(build))
                Line("符", talisman.Keys.TryGetValue(Change, out string pressed) ? "右键触发：" + pressed : "自动触发：" + (talisman.Keys.TryGetValue(Auto, out string when) ? when : talisman.Note));
            if (y == 0) Line("说明", "作者没有写更多说明");
            return y;
        }

        /// <summary>How many weapons listen to the keys while they are selected.</summary>
        public static int KeyWeapons(Build build) => Weapons(build).Count(w => w.TakesKeys);

        /// <summary>Whether the right button changes how the pilot moves, whichever weapon is in hand.</summary>
        public static bool SteersByKey(Build build) => build[2] != null && build[2].Uses("alt");

        /// <summary>Whether any weapon or the body technique of a kit reads the right button.</summary>
        public static bool ListensToChange(Loadout kit) => kit.Weapons.Select(w => w.Technique).Append(kit.Body).Any(t => t != null && Regex.IsMatch(Regex.Replace(t, "#.*", ""), @"\balt\b"));

        public static string ChangeOfBody(Build build) => build[2].Keys.TryGetValue(Change, out string text) ? text : "换一种走位，作者没写说明";

        // As the engine counts them: an empty first slot is closed up.
        public static Part[] Weapons(Build build) => Enumerable.Range(0, 2).Select(i => build[i]).Where(p => p != null).ToArray();

        static IEnumerable<Part> Talismans(Build build) => Enumerable.Range(4, 2).Select(i => build[i]).Where(p => p != null);

        public static string NameOf(Part weapon) => (weapon.Material == "light" ? "轻剑" : weapon.Material == "heavy" ? "重剑" : "石块") + (weapon.TakesKeys ? "" : "·自动");

        static IEnumerable<KeyValuePair<string, string>> Keys(Part weapon)
        {
            string[] order = { Strike, Auto, Rest, Change };
            foreach (string key in order)
                if (weapon.Keys.TryGetValue(key, out string text)) yield return new KeyValuePair<string, string>(key, text);
            // A technique whose author left the keys unexplained.
            if (weapon.Keys.Count == 0) yield return new KeyValuePair<string, string>(weapon.Uses("held") ? Strike : Auto, weapon.Note);
            if (weapon.Uses("alt") && !weapon.Keys.ContainsKey(Change)) yield return new KeyValuePair<string, string>(Change, "有变招，作者没写说明");
        }
    }
}
