using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>
    /// The screen of a drill. It keeps apart what the person decided and what the technique makes of it, during
    /// the fight as two signs under the crosshair and afterwards as two rows on one time line.
    /// </summary>
    public sealed class DrillView
    {
        static readonly Vector2 Middle = new Vector2(0.5f, 0.5f), Top = new Vector2(0.5f, 1), Bottom = new Vector2(0.5f, 0), TopLeft = new Vector2(0, 1);
        static readonly Color Off = new Color(0.05f, 0.07f, 0.09f, 0.7f), Own = new Color(0.86f, 0.83f, 0.70f), Act = new Color(0.13f, 0.55f, 0.60f), Busy = new Color(0.80f, 0.42f, 0.24f), Dark = new Color(0.08f, 0.10f, 0.12f);
        const float SignHigh = 44, LineWide = 860, LineHigh = 26;

        public const string Rule = "移动和左键都已经替你安排好，你只管一件事：右键什么时候松开。\n\n"
            + "按住右键    对手靠近时，人会往后退\n松开右键    绕着对手走\n来剑近身    功法先躲剑，这时按不按都一样\n\n"
            + "看着对手的距离和来剑，自己决定什么时候松手。随时可以再按。";

        readonly GameObject signs, start, page, result;
        readonly Image finger, technique;
        readonly Text fingerWord, techniqueWord, startRound, heading, speed, words, next, resultSpeed;
        readonly RectTransform line;
        readonly Battle battle;

        public DrillView(Transform parent, Battle battle)
        {
            this.battle = battle;
            signs = Ui.Place<RectTransform>(parent, Middle, new Vector2(0, -140), new Vector2(600, SignHigh)).gameObject;
            finger = Ui.Box(signs.transform, new Vector2(0, 0.5f), Vector2.zero, new Vector2(270, SignHigh), Off);
            technique = Ui.Box(signs.transform, new Vector2(1, 0.5f), Vector2.zero, new Vector2(320, SignHigh), Off);
            fingerWord = Ui.Label(finger.transform, Middle, Vector2.zero, new Vector2(270, SignHigh), 24, TextAnchor.MiddleCenter);
            techniqueWord = Ui.Label(technique.transform, Middle, Vector2.zero, new Vector2(320, SignHigh), 24, TextAnchor.MiddleCenter);

            Image prompt = Ui.Box(parent, Middle, new Vector2(0, 150), new Vector2(620, 170), Ui.Ink);
            start = prompt.gameObject;
            startRound = Ui.Label(prompt.transform, Top, new Vector2(0, -14), new Vector2(600, 32), 21, TextAnchor.MiddleCenter);
            startRound.color = Ui.Faint;
            Ui.Label(prompt.transform, Middle, new Vector2(0, 0), new Vector2(600, 64), 46, TextAnchor.MiddleCenter).text = "按住右键，开始";
            Ui.Label(prompt.transform, Bottom, new Vector2(0, 14), new Vector2(600, 34), 23, TextAnchor.MiddleCenter).text = "也可以按住键盘 K";

            Image back = Ui.Box(parent, Middle, new Vector2(0, -10), new Vector2(1000, 560), new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, 0.93f));
            page = back.gameObject;
            heading = Ui.Label(back.transform, TopLeft, new Vector2(40, -20), new Vector2(640, 56), 34, TextAnchor.MiddleLeft);
            Text rule = Ui.Label(back.transform, TopLeft, new Vector2(40, -100), new Vector2(920, 330), 25, TextAnchor.UpperLeft);
            rule.lineSpacing = 1.25f;
            rule.text = Rule.Replace(' ', '\u00A0');
            Ui.Label(back.transform, Bottom, new Vector2(0, 24), new Vector2(920, 80), 23, TextAnchor.LowerCenter).text = "建议用键盘 K 代替右键，按住和松开都更准\n点击空白处继续";
            speed = Ui.Button(back.transform, Vector2.one, new Vector2(-184, -24), new Vector2(160, 46), "", 22, battle.ChangeDrillSpeed).GetComponentInChildren<Text>();
            Ui.Button(back.transform, Vector2.one, new Vector2(-32, -24), new Vector2(140, 46), "离开试炼", 22, battle.Choose);

            Image box = Ui.Box(parent, Middle, new Vector2(0, -140), new Vector2(1120, 400), new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, 0.93f));
            result = box.gameObject;
            words = Ui.Label(box.transform, Top, new Vector2(0, -20), new Vector2(1060, 84), 25, TextAnchor.UpperCenter);
            words.lineSpacing = 1.2f;
            string[] rows = { "你按住", "功法" };
            for (int i = 0; i < 2; i++) Ui.Label(box.transform, TopLeft, new Vector2(40, -126 - i * 40), new Vector2(110, LineHigh), 21, TextAnchor.MiddleRight).text = rows[i];
            line = Ui.Place<RectTransform>(box.transform, TopLeft, new Vector2(170, -126), new Vector2(LineWide, 110));
            Legend(box.transform, 330, Act, "听你的，在后退");
            Legend(box.transform, 590, Busy, "先躲来剑，没听你的");
            Text caution = Ui.Label(box.transform, Bottom, new Vector2(0, 82), new Vector2(1060, 30), 19, TextAnchor.MiddleCenter);
            caution.text = "只说这一局。换个对手、换个距离，合适的时候就不一样";
            caution.color = Ui.Faint;
            Ui.Button(box.transform, Bottom, new Vector2(-390, 20), new Vector2(240, 50), "再来一次", 23, battle.Again).image.color = Ui.Chosen;
            next = Ui.Button(box.transform, Bottom, new Vector2(-130, 20), new Vector2(240, 50), "", 23, battle.NextDrill).GetComponentInChildren<Text>();
            resultSpeed = Ui.Button(box.transform, Bottom, new Vector2(130, 20), new Vector2(240, 50), "", 23, battle.ChangeDrillSpeed).GetComponentInChildren<Text>();
            Ui.Button(box.transform, Bottom, new Vector2(390, 20), new Vector2(240, 50), "离开试炼", 23, battle.Choose);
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

        public static string Title(Drill drill) => "右键试炼    第 " + (drill.Round + 1) + " 局，共 " + Drill.Rounds.Length + " 局";

        static string SpeedOf(Drill drill) => drill.Speed < 1 ? "速度：一半" : "速度：原速";

        /// <summary>The page before the first round and while the drill is paused.</summary>
        public void Explain(Drill drill, bool there)
        {
            page.SetActive(there);
            if (!there) return;
            heading.text = Title(drill);
            speed.text = SpeedOf(drill);
        }

        /// <summary>Shows a new speed wherever it can be changed.</summary>
        public void Speed(Drill drill) => speed.text = resultSpeed.text = SpeedOf(drill);

        /// <summary>During the fight: the person's own decision on the left, the technique on the right.</summary>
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
            fingerWord.text = down ? "你：按住了" : "你：松开了";
            technique.color = effect == KeyEffect.Covered ? Busy : effect == KeyEffect.Acting && down ? Act : Off;
            techniqueWord.color = Ui.Paper;
            techniqueWord.text = effect == KeyEffect.Covered ? "功法：先躲来剑" : effect == KeyEffect.Acting && down ? "功法：正在后退" : down ? "功法：绕行，近了才退" : "功法：绕行";
        }

        public void Result(Drill drill)
        {
            result.SetActive(true);
            words.text = "正在算这次按键改变了什么……";
            next.text = drill.Last ? "回到第 1 局" : "下一局";
            Speed(drill);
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
