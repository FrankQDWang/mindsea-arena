using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>The pages around the fights of a trial. They say who won and which fight it was, and give no advice.</summary>
    public sealed class TrialView : MonoBehaviour
    {
        const string About = "两场都用锋盾，对手不同，各打 6 局。方向键、左键、右键都可以用，怎么打由你决定。想赢就行。";
        const string Question = "你觉得这场靠什么赢或输？";
        static readonly Vector2 Middle = new Vector2(0.5f, 0.5f), Top = new Vector2(0.5f, 1), Bottom = new Vector2(0.5f, 0);

        Battle battle;
        GameObject page;

        /// <summary>Whether what is typed belongs to an answer.</summary>
        public bool Writing => page && page.GetComponentInChildren<InputField>();

        public void Build(Battle owner)
        {
            battle = owner;
            Ui.Canvas(gameObject, 20);
            Ui.TakeClicks(gameObject);
        }

        public void Hide()
        {
            if (page) Destroy(page);
            page = null;
        }

        // A panel with words and, below them, one or two buttons. The first one is the way on.
        Transform Page(float high, string words, params (string Name, Action Press)[] buttons)
        {
            Hide();
            Image panel = Ui.Box(transform, Middle, new Vector2(0, -10), new Vector2(860, high), new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, 0.94f));
            page = panel.gameObject;
            Text text = Ui.Label(panel.transform, Top, new Vector2(0, -36), new Vector2(760, high - 160), 28, TextAnchor.UpperCenter);
            text.lineSpacing = 1.35f;
            text.text = words.Replace(' ', '\u00A0');
            Buttons(panel.transform, 32, buttons);
            return panel.transform;
        }

        // Nothing behind the page can be clicked.
        void Cover()
        {
            Image shade = Ui.Box(page.transform, Middle, Vector2.zero, new Vector2(4000, 4000), new Color(0, 0, 0, 0.45f));
            shade.raycastTarget = true;
            shade.transform.SetAsFirstSibling();
        }

        static void Buttons(Transform parent, float y, (string Name, Action Press)[] buttons)
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                Button button = Ui.Button(parent, Bottom, new Vector2((i - (buttons.Length - 1) / 2f) * 290, y), new Vector2(270, 62), buttons[i].Name, 25, buttons[i].Press);
                if (i == 0) button.image.color = Ui.Chosen;
            }
        }

        /// <summary>Before the first fight of a sitting, over the setup page.</summary>
        public void Intro(Trial trial)
        {
            if (trial.Unasked > 0) { Ask(trial, () => Intro(trial)); return; }
            if (trial.Finished) { Thank(trial); return; }
            Page(330, About, (trial.Begun ? "接着打" : "先打一局熟悉按键", battle.NextRound), ("返回", battle.Choose));
            Cover();
        }

        /// <summary>After a fight, under the word that says who won.</summary>
        public void Between(Trial trial)
        {
            Hide();
            page = Ui.Place<RectTransform>(transform, Middle, new Vector2(0, -170), new Vector2(860, 130)).gameObject;
            if (trial.Unasked > 0)
            {
                Buttons(page.transform, 32, new (string, Action)[] { ("继续", () => Ask(trial, () =>
                {
                    if (trial.Finished) { Thank(trial); return; }
                    battle.hud.Message(Trial.PartName(trial.Next.Part), "");
                    Between(trial);
                })) });
                return;
            }
            Trial.Round next = trial.Next;
            Buttons(page.transform, 32, new (string, Action)[] { (next.Number > 1 ? "下一局" : "开始" + Trial.PartName(next.Part), battle.NextRound), ("先停下", battle.Choose) });
        }

        /// <summary>A fight that does not count, and is fought again from the same start.</summary>
        public void Spoiled() => Page(260, "窗口离开过，这一局不算。同样的开局再打一次。", ("再打这一局", battle.NextRound), ("先停下", battle.Choose));

        /// <summary>What the keys are, in as few words as possible, while the fight stands still. A click beside the buttons goes on.</summary>
        public void Pause()
        {
            Transform panel = Page(470, "", ("离开，这一局不算", battle.Choose));
            (string[] Keys, string Does)[] rows =
            {
                (new[] { "左键", "J" }, "重剑冲出去，按住就接着冲"), (new[] { "右键", "K" }, "人让开"), (new[] { "W", "A", "S", "D" }, "走位"), (new[] { "空格", "Shift" }, "升、降"),
            };
            for (int i = 0; i < rows.Length; i++)
            {
                RectTransform row = Ui.Place<RectTransform>(panel, Top, new Vector2(0, -44 - 58 * i), new Vector2(640, 44));
                float x = 0;
                foreach (string key in rows[i].Keys) x += Ui.Key(row, new Vector2(x, 0), key) + 8;
                Ui.Label(row, new Vector2(0, 0.5f), new Vector2(230, 0), new Vector2(410, 44), 26, TextAnchor.MiddleLeft).text = rows[i].Does;
            }
            Ui.Label(panel, Bottom, new Vector2(0, 116), new Vector2(760, 40), 23, TextAnchor.MiddleCenter).text = "点击空白处继续";
            page.GetComponentInChildren<Button>().image.color = Ui.Field;
        }

        void Ask(Trial trial, Action then)
        {
            int part = trial.Unasked;
            InputField field = null;
            void Answer(string words)
            {
                trial.Tell(part, words);
                then();
            }
            battle.hud.Message("", "");
            Transform panel = Page(400, Trial.PartName(part) + "打完了。" + Question, ("写好了", () => Answer(field.text)), ("跳过", () => Answer("")));
            Cover();
            Image box = Ui.Box(panel, Top, new Vector2(0, -110), new Vector2(760, 150), Ui.Field);
            box.raycastTarget = true;
            field = box.gameObject.AddComponent<InputField>();
            field.textComponent = Ui.Label(box.transform, Middle, Vector2.zero, new Vector2(730, 130), 25, TextAnchor.UpperLeft);
            field.textComponent.supportRichText = false;
            field.lineType = InputField.LineType.MultiLineNewline;
            field.targetGraphic = box;
            BaseInputModule module = EventSystem.current.currentInputModule;
            if (module) module.inputOverride = module.TryGetComponent(out Typing typing) ? typing : module.gameObject.AddComponent<Typing>();
            field.Select();
            field.ActivateInputField();
        }

        void Thank(Trial trial)
        {
            Page(330, "12 局都打完了，谢谢。\n第一场赢 " + trial.Wins(1) + " 局，第二场赢 " + trial.Wins(2) + " 局。\n记录已经存在这台电脑上。", ("返回", battle.Choose));
            Cover();
        }

        /// <summary>Chinese is put together from several keys, and the input system's own module does not pass on the unfinished word.</summary>
        sealed class Typing : BaseInput
        {
            string word = "";
            Keyboard keys;
            protected override void OnEnable()
            {
                keys = Keyboard.current;
                if (keys != null) keys.onIMECompositionChange += Hear;
            }
            protected override void OnDisable() { if (keys != null) keys.onIMECompositionChange -= Hear; }
            void Hear(UnityEngine.InputSystem.LowLevel.IMECompositionString now) => word = now.ToString();
            public override string compositionString => word;
            public override IMECompositionMode imeCompositionMode
            {
                get => IMECompositionMode.Auto;
                set => keys?.SetIMEEnabled(value != IMECompositionMode.Off);
            }
            public override Vector2 compositionCursorPos
            {
                get => Vector2.zero;
                set => keys?.SetIMECursorPosition(value);
            }
            public override Vector2 mousePosition => Mouse.current?.position.ReadValue() ?? Vector2.zero;
        }
    }
}
