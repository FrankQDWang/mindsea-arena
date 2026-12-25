using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>
    /// The screen of a drill. It keeps apart what the person decided and what the technique makes of it, during
    /// the fight as one key with one word beside it and afterwards as two rows on one time line.
    /// </summary>
    public sealed class DrillView
    {
        static readonly Vector2 Middle = new Vector2(0.5f, 0.5f), Top = new Vector2(0.5f, 1), Bottom = new Vector2(0.5f, 0), TopLeft = new Vector2(0, 1);
        static readonly Color Off = Ui.Plate, Own = Ui.Own, Act = Ui.Follows, Busy = Ui.Busy, Dark = Ui.OnOwn;
        const float SignHigh = 44, LineWide = 860, LineHigh = 26;

        public const string Rule = "你只管右键什么时候松开，别的都替你安排好了。\n\n"
            + "按住右键    对手靠近时，人会往后退\n松开右键    绕着对手走\n来剑近身    功法先躲剑，这时按不按都一样";

        readonly GameObject signs, start, page, result;
        readonly Image finger;
        readonly Text fingerWord, techniqueWord, startRound, heading, speed, words, next;
        readonly RectTransform line;
        readonly Battle battle;

        public DrillView(Transform parent, Battle battle)
        {
            this.battle = battle;
            signs = Ui.Place<RectTransform>(parent, Middle, new Vector2(0, -420), new Vector2(330, SignHigh)).gameObject;
            Ui.Shade(signs.transform, Middle, Vector2.zero, new Vector2(520, 92));
            finger = Ui.Box(signs.transform, new Vector2(0, 0.5f), Vector2.zero, new Vector2(110, SignHigh), Off);
            finger.sprite = Ui.Rounded;
            finger.type = Image.Type.Sliced;
            fingerWord = Ui.Label(finger.transform, Middle, Vector2.zero, new Vector2(110, SignHigh), 25, TextAnchor.MiddleCenter);
            fingerWord.text = "右键";
            techniqueWord = Ui.Label(signs.transform, new Vector2(0, 0.5f), new Vector2(132, 0), new Vector2(240, SignHigh), 33, TextAnchor.MiddleLeft);

            RectTransform prompt = Ui.Place<RectTransform>(parent, Middle, new Vector2(0, -330), new Vector2(760, 190));
            start = prompt.gameObject;
            Ui.Shade(prompt, Middle, Vector2.zero, new Vector2(1100, 270));
            startRound = Ui.Label(prompt, Top, new Vector2(0, 0), new Vector2(600, 32), 21, TextAnchor.MiddleCenter);
            startRound.color = Ui.Faint;
            Ui.Label(prompt, Middle, new Vector2(0, 14), new Vector2(760, 64), 46, TextAnchor.MiddleCenter).text = "按住右键或 K，开始";
            Ui.Label(prompt, Bottom, new Vector2(0, 8), new Vector2(760, 40), 27, TextAnchor.MiddleCenter).text = "按住：对手近了就后退     松开：绕着对手走";

            Image back = Ui.Box(parent, Middle, new Vector2(0, -10), new Vector2(1000, 400), new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, 0.93f));
            page = back.gameObject;
            heading = Ui.Label(back.transform, TopLeft, new Vector2(40, -20), new Vector2(640, 56), 34, TextAnchor.MiddleLeft);
            Text rule = Ui.Label(back.transform, TopLeft, new Vector2(40, -100), new Vector2(920, 210), 25, TextAnchor.UpperLeft);
            rule.lineSpacing = 1.25f;
            rule.text = Rule.Replace(' ', '\u00A0');
            Ui.Label(back.transform, Bottom, new Vector2(0, 24), new Vector2(920, 80), 23, TextAnchor.LowerCenter).text = "点击空白处继续";
            speed = Ui.Button(back.transform, Vector2.one, new Vector2(-184, -24), new Vector2(160, 46), "", 22, battle.ChangeDrillSpeed).GetComponentInChildren<Text>();
            Ui.Button(back.transform, Vector2.one, new Vector2(-32, -24), new Vector2(140, 46), "离开试炼", 22, battle.Choose);

            Image box = Ui.Box(parent, Middle, new Vector2(0, -140), new Vector2(1120, 360), new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, 0.93f));
            result = box.gameObject;
            words = Ui.Label(box.transform, Top, new Vector2(0, -20), new Vector2(1060, 84), 25, TextAnchor.UpperCenter);
            words.lineSpacing = 1.2f;
            string[] rows = { "你按住", "功法" };
            for (int i = 0; i < 2; i++) Ui.Label(box.transform, TopLeft, new Vector2(40, -126 - i * 40), new Vector2(110, LineHigh), 21, TextAnchor.MiddleRight).text = rows[i];
            line = Ui.Place<RectTransform>(box.transform, TopLeft, new Vector2(170, -126), new Vector2(LineWide, 110));
            Legend(box.transform, 330, Act, "听你的，后退");
            Legend(box.transform, 590, Busy, "先躲来剑");
            Ui.Button(box.transform, Bottom, new Vector2(-260, 20), new Vector2(240, 50), "再来一次", 23, battle.Again).image.color = Ui.Chosen;
            next = Ui.Button(box.transform, Bottom, new Vector2(0, 20), new Vector2(240, 50), "", 23, battle.NextDrill).GetComponentInChildren<Text>();
            Ui.Button(box.transform, Bottom, new Vector2(260, 20), new Vector2(240, 50), "离开试炼", 23, battle.Choose);
            Hide();
        }

        static void Legend(Transform parent, float x, Color color, string text)
        {
            Ui.Box(parent, TopLeft, new Vector2(x, -246), new Vector2(22, 22), color);
            Ui.Label(parent, TopLeft, new Vector2(x + 32, -242), new Vector2(230, 30), 19, TextAnchor.MiddleLeft).text = text;
        }

        public void Hide()
        {
            signs.SetActive(false);
            start.SetActive(false);
            page.SetActive(false);
            result.SetActive(false);
        }

        public static string Title(Drill drill) => "第 " + (drill.Round + 1) + " 局，共 " + Drill.Rounds.Length + " 局";

        static string SpeedOf(Drill drill) => drill.Speed < 1 ? "速度：一半" : "速度：原速";

        /// <summary>The page while the drill is paused.</summary>
        public void Explain(Drill drill, bool there)
        {
            page.SetActive(there);
            if (!there) return;
            heading.text = Title(drill);
            speed.text = SpeedOf(drill);
        }

        public void Speed(Drill drill) => speed.text = SpeedOf(drill);

        /// <summary>During the fight: the key as the person holds it, and beside it what the technique does.</summary>
        public void Show(Drill drill, bool down, bool waiting, bool running)
        {
            start.SetActive(waiting);
            if (waiting) startRound.text = Title(drill);
            signs.SetActive(running);
            if (!running) return;
            int now = drill.Effects.Count - 1;
            KeyEffect effect = now < 0 ? KeyEffect.None : drill.Effects[now];
            finger.color = down ? Own : Off;
            fingerWord.color = down ? Dark : Ui.Paper;
            fingerWord.GetComponent<Shadow>().enabled = !down;
            techniqueWord.text = effect == KeyEffect.Covered ? "先躲来剑" : effect == KeyEffect.Acting && down ? "后退" : "绕行";
        }

        public void Result(Drill drill)
        {
            result.SetActive(true);
            words.text = "正在算这次按键改变了什么……";
            next.text = drill.Last ? "回到第 1 局" : "下一局";
            foreach (Transform old in line) UnityEngine.Object.Destroy(old.gameObject);
            int steps = drill.Keys.Count;
            for (int row = 0; row < 2; row++) Ui.Box(line, TopLeft, new Vector2(0, -row * 40), new Vector2(LineWide, LineHigh), new Color(1, 1, 1, 0.07f));
            Spans(steps, 0, i => drill.Keys[i] ? Own : (Color?)null);
            Spans(steps, 1, i => drill.Effects[i] == KeyEffect.Covered ? Busy : drill.Effects[i] == KeyEffect.Acting && drill.Keys[i] ? Act : (Color?)null);
            for (int second = 0; second * 60 <= steps; second++)
            {
                float x = LineWide * second * 60 / steps;
                Ui.Box(line, TopLeft, new Vector2(x, -70), new Vector2(2, 8), Ui.Faint);
                Text mark = Ui.Label(line, TopLeft, new Vector2(x - 30, -78), new Vector2(62, 26), 18, TextAnchor.MiddleCenter);
                mark.text = second == 0 ? "0 秒" : second.ToString();
                mark.color = Ui.Faint;
            }
        }

        public void Explained(string text) => words.text = text;

        // One box for each stretch of steps in the same color.
        void Spans(int steps, int row, Func<int, Color?> color)
        {
            int from = 0;
            for (int i = 1; i <= steps; i++)
            {
                if (i < steps && color(i) == color(from)) continue;
                if (color(from) is Color c)
                    Ui.Box(line, TopLeft, new Vector2(LineWide * from / steps, -row * 40), new Vector2(Mathf.Max(3, LineWide * (i - from) / steps), LineHigh), c);
                from = i;
            }
        }
    }
}
