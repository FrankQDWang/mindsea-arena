using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>
    /// The screen before a fight: who plays, and what both sides carry. Parts from different kits can be
    /// mixed freely as long as the build stays within the sense limit.
    /// </summary>
    public sealed class SetupScreen : MonoBehaviour
    {
        const float Width = 540, RowHeight = 74;
        static readonly Vector2 TopLeft = new Vector2(0, 1), Top = new Vector2(0.5f, 1), Bottom = new Vector2(0.5f, 0), Middle = new Vector2(0.5f, 0.5f);

        Battle battle;
        Match match;
        GameObject picker;
        Button start;
        Transform simple, advanced;     // the first page, and the one with every part and number
        // Every control redraws itself from the match, so no choice is stored twice.
        readonly List<Action> refresh = new List<Action>();

        const string OwnAgent = "你的 Agent";
        readonly Text[] agentHints = new Text[2];

        public bool Open => gameObject.activeSelf;

        public void Build(Battle owner)
        {
            battle = owner;
            match = owner.match;
            Ui.Canvas(gameObject, 10);
            Ui.TakeClicks(gameObject);
            simple = Layer();
            for (int side = 0; side < 2; side++) Choose(side);
            Go();
            advanced = Layer();
            for (int side = 0; side < 2; side++) Side(side);
            Footer();
            More(false);
        }

        Transform Layer()
        {
            var layer = Ui.Place<RectTransform>(transform, Middle, Vector2.zero, Vector2.zero);
            layer.anchorMin = Vector2.zero;
            layer.anchorMax = Vector2.one;
            return layer;
        }

        void More(bool there)
        {
            simple.gameObject.SetActive(!there);
            advanced.gameObject.SetActive(there);
        }

        // One side on the first page: which kit, what it is like, and for the foe how strong it is.
        void Choose(int side)
        {
            Build build = match.builds[side];
            var corner = new Vector2(side, 0);
            float sign = side == 0 ? 1 : -1;
            TextAnchor align = side == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            Ui.Shade(simple, corner, new Vector2(-120 * sign, -40), new Vector2(980, 560));
            Button person = Ui.Button(simple, corner, new Vector2(76 * sign, 354), new Vector2(440, 46), "", 23, () => { battle.NextPerson(side); Changed(); });
            Plain(person);
            Text who = person.GetComponentInChildren<Text>();
            who.alignment = align;
            Button kit = Ui.Button(simple, corner, new Vector2(76 * sign, 266), new Vector2(560, 90), "", 66, () => PickKit(build));
            Plain(kit);
            Text name = kit.GetComponentInChildren<Text>();
            name.font = Ui.Carved;
            name.alignment = align;
            Text note = Ui.Label(simple, corner, new Vector2(90 * sign, 190), new Vector2(540, 70), 23, side == 0 ? TextAnchor.UpperLeft : TextAnchor.UpperRight);
            refresh.Add(() =>
            {
                string problem = build.Problem(Laws.Draft02);
                name.text = side == 0 ? build.Name + "  ▾" : "▾  " + build.Name;
                note.text = problem ?? (build.Whole == null ? "自己搭配的一套" : build.Whole.Note.Split('。')[0]);
                note.color = problem == null ? Ui.Paper : Ui.Warning;
                string plays = side == 0 ? match.playing ? "你" : match.guest[0] ? OwnAgent + "上场" : "内置 Agent 上场"
                    : match.opponent == Opponent.Dummy ? "对手是木桩，不还手" : match.opponent == Opponent.Partner ? "对手是陪练，只躲不还手" : match.guest[1] ? "对手是" + OwnAgent : "对手";
                string looks = battle.Who(match, side).name;
                who.text = side == 0 ? plays + "　" + looks + "  <size=36>▸</size>" : "<size=36>◂</size>  " + looks + "　" + plays;
            });
            if (side == 0)
            {
                if (Workshop.Here) Ui.Button(simple, corner, new Vector2(90, 110), new Vector2(320, 52), "用我的 Agent 创造新招式", 22, Create);
                return;
            }
            GameObject levels = Choice(simple, 0, 0, AgentControl.Levels, () => match.level, i => match.level = i);
            var place = (RectTransform)levels.transform;
            place.anchorMin = place.anchorMax = place.pivot = corner;
            place.anchoredPosition = new Vector2(-82, 116);
            refresh.Add(() => levels.SetActive(match.opponent == Opponent.Agent && !match.guest[1]));
        }

        void Go()
        {
            Button go = Ui.Button(simple, Bottom, new Vector2(0, 100), new Vector2(300, 92), "开始", 42, () => battle.Begin());
            go.image.color = Ui.Chosen;
            go.GetComponentInChildren<Text>().font = Ui.Carved;
            refresh.Add(() => go.interactable = match.builds.All(b => b.Problem(Laws.Draft02) == null));
            Plain(Ui.Button(simple, Vector2.one, new Vector2(-40, -36), new Vector2(120, 46), "退出", 22, Application.Quit));
            Plain(Ui.Button(simple, Vector2.one, new Vector2(-160, -36), new Vector2(120, 46), "详情", 22, () => More(true)));
            Plain(Ui.Button(simple, Vector2.one, new Vector2(-280, -36), new Vector2(120, 46), "战绩", 22, PickBattle));
            Plain(Ui.Button(simple, Vector2.one, new Vector2(-400, -36), new Vector2(120, 46), "学按键", 22, battle.Learn));
        }

        // Only words, until the pointer is on it.
        static void Plain(Button button)
        {
            button.image.color = new Color(1, 1, 1, 0.12f);
            ColorBlock colors = button.colors;
            colors.normalColor = colors.selectedColor = new Color(1, 1, 1, 0);
            colors.highlightedColor = colors.pressedColor = Color.white;
            button.colors = colors;
        }

        public void Show()
        {
            gameObject.SetActive(true);
            Library.Scan();
            for (int side = 0; side < 2; side++)
                if (Enumerable.Range(0, Mindsea.Game.Build.Slots).All(i => match.builds[side][i] == null))
                    match.builds[side].Use(Library.FindKit(side == 0 ? "初试" : "青竹"));
            Changed();
        }

        public void Hide()
        {
            ClosePicker();
            gameObject.SetActive(false);
        }

        // New kits may have been written while the game was in the background.
        void OnApplicationFocus(bool focused)
        {
            if (!focused || battle == null) return;
            Library.Scan();
            Changed();
        }

        // An agent may come or go while the screen is open.
        void Update()
        {
            for (int side = 0; side < 2; side++) if (match.Guest(side)) agentHints[side].text = battle.Agents.Readiness;
        }

        void Changed()
        {
            foreach (Action action in refresh) action();
            battle.Preview();
        }

        void Side(int side)
        {
            Build build = match.builds[side];
            var corner = new Vector2(side, 0.5f);
            Transform panel = Ui.Box(advanced, corner, new Vector2(side == 0 ? 36 : -36, 0), new Vector2(Width, 960), Ui.Ink).transform;
            Label(panel, 24, -18, 300, 44, 30).text = side == 0 ? "我方" : "对手";

            if (side == 0)
            {
                Choice(panel, 24, -72, new[] { "我来打", "内置 Agent", OwnAgent }, () => match.playing ? 0 : match.guest[0] ? 2 : 1, i =>
                {
                    match.playing = i == 0;
                    match.guest[0] = i == 2;
                });
            }
            else
            {
                Choice(panel, 24, -72, new[] { "内置 Agent", OwnAgent, "陪练", "木桩" }, () => match.opponent != Opponent.Agent ? (int)match.opponent + 1 : match.guest[1] ? 1 : 0, i =>
                {
                    match.opponent = i < 2 ? Opponent.Agent : (Opponent)(i - 1);
                    match.guest[1] = i == 1;
                });
            }
            Text hint = Label(panel, 24, -120, Width - 48, 26, 17);
            hint.color = Ui.Faint;
            if (side == 1)
            {
                GameObject levels = Choice(panel, 24, -150, AgentControl.Levels, () => match.level, i => match.level = i);
                refresh.Add(() => levels.SetActive(match.opponent == Opponent.Agent));
            }
            agentHints[side] = hint;
            refresh.Add(() => hint.text = match.Guest(side) ? battle.Agents.Readiness : side == 0
                ? match.playing ? "你来操控，配置里的功法照常运行" : "让 Agent 用这套配置上场"
                : match.opponent == Opponent.Dummy ? "站着不动，也不还手。双方的血会自己回满"
                : match.opponent == Opponent.Partner ? "只会按功法躲闪，不还手。双方的血会自己回满" : "对手怎么出手：");

            const int rows = -204;
            Button kit = Ui.Button(panel, TopLeft, new Vector2(24, rows), new Vector2(Width - 48, 44), "", 21, () => PickKit(build));
            refresh.Add(() => kit.GetComponentInChildren<Text>().text = "整套配置：" + build.Name + "  ▾");
            for (int slot = 0; slot < Mindsea.Game.Build.Slots; slot++) Row(panel, side, slot, rows - 58 - slot * (RowHeight + 6));

            float below = rows - 58 - 6 * (RowHeight + 6) - 6;
            Text sense = Label(panel, 24, below, Width - 48, 30, 20);
            Image bar = Ui.Bar(panel, TopLeft, new Vector2(24, below - 34), new Vector2(Width - 48, 14), Ui.Chosen, 0);
            Text problem = Label(panel, 24, below - 56, Width - 48, 74, 18);
            problem.alignment = TextAnchor.UpperLeft;
            problem.color = Ui.Warning;
            refresh.Add(() =>
            {
                int limit = (int)Laws.Draft02.Sense, used = build.Sense;
                sense.text = "神识  " + used + " / " + limit;
                bar.fillAmount = (float)used / limit;
                bar.color = used > limit ? Ui.Warning : Ui.Chosen;
                problem.text = build.Problem(Laws.Draft02)
                    ?? (side == 0 && match.playing && build[2] != null && build[2].IgnoresStick ? "这套功法会自己走动，你的移动键不起作用。想自己走，就把功法换成“散篇”或“无”。" : "");
            });
        }

        void Row(Transform panel, int side, int slot, float y)
        {
            Build build = match.builds[side];
            bool talisman = slot >= 4;
            float width = Width - 48 - (talisman ? 98 : 0);
            Button row = Ui.Button(panel, TopLeft, new Vector2(24, y), new Vector2(width, RowHeight), "", 20, () => PickPart(build, slot));
            Text title = row.GetComponentInChildren<Text>();
            title.alignment = TextAnchor.UpperLeft;
            title.rectTransform.offsetMax -= new Vector2(0, 9);
            Text note = Label(row.transform, 8, -40, width - 16, 28, 16);
            note.color = Ui.Faint;
            Button target = null;
            if (talisman)
                target = Ui.Button(panel, TopLeft, new Vector2(24 + width + 6, y), new Vector2(92, RowHeight), "", 17, () => { build.Retarget(slot - 4); Changed(); });
            refresh.Add(() =>
            {
                Part part = build[slot];
                title.text = Mindsea.Game.Build.SlotNames[slot] + "   " + (part == null ? "无" : part.Title + "   " + part.Cost);
                note.text = part?.Note ?? "";
                if (!target) return;
                target.gameObject.SetActive(part != null);
                target.GetComponentInChildren<Text>().text = "贴在\n" + Mindsea.Game.Build.TargetName(build.targets[slot - 4]);
            });
        }

        void Footer()
        {
            Transform bar = Ui.Box(advanced, Bottom, new Vector2(0, 60), new Vector2(640, 210), Ui.Ink).transform;
            Label(bar, 24, -16, 130, 40, 20).text = "移动手感";
            Choice(bar, 140, -16, Feel.Names, () => match.feel, i => match.feel = i);
            start = Ui.Button(bar, Bottom, new Vector2(0, 50), new Vector2(592, 78), "开始", 34, () => battle.Begin());
            start.image.color = Ui.Chosen;
            Ui.Button(advanced, Top, new Vector2(-176, -60), new Vector2(164, 46), "右键试炼", 21, () => battle.Practise(0));
            Ui.Button(advanced, Top, new Vector2(0, -60), new Vector2(164, 46), "战斗记录", 21, PickBattle);
            Ui.Button(advanced, Top, new Vector2(176, -60), new Vector2(164, 46), "返回", 21, () => More(false));
            if (Workshop.Here) Ui.Button(advanced, Bottom, new Vector2(0, 282), new Vector2(320, 50), "用我的 Agent 创造新招式", 21, Create);
            Text own = Ui.Label(bar, Bottom, new Vector2(0, 12), new Vector2(600, 28), 16, TextAnchor.MiddleCenter);
            own.color = Ui.Faint;
            own.text = "你和 Agent 新写的配置放在 个人文件夹/MindSea/Loadouts，回到这里就能选";
            refresh.Add(() => start.interactable = match.builds.All(b => b.Problem(Laws.Draft02) == null));
        }

        /// <summary>A row of buttons of which one is chosen.</summary>
        GameObject Choice(Transform parent, float x, float y, string[] names, Func<int> read, Action<int> write)
        {
            float step = names.Length > 3 ? 125 : 164;      // up to four fit side by side
            var group = Ui.Place<RectTransform>(parent, TopLeft, new Vector2(x, y), new Vector2(names.Length * step, 42));
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                Button button = Ui.Button(group, TopLeft, new Vector2(i * step, 0), new Vector2(step - 8, 42), names[i], 20, () => { write(index); Changed(); });
                refresh.Add(() => button.image.color = read() == index ? Ui.Chosen : Ui.Field);
            }
            return group.gameObject;
        }

        void PickKit(Build build)
        {
            // One that is not allowed can still be taken, because it may take only one click to put it right.
            string Refused(Kit kit)
            {
                var whole = new Build();
                whole.Use(kit);
                return whole.Problem(Laws.Draft02);
            }
            bool brief = simple.gameObject.activeSelf;     // the first page has no numbers and only one sentence
            Pick(brief ? "选招式" : "选一整套", Library.Kits.Where(k => k.Complete).Select(k => (k, Problem: Refused(k))).Select(p => new Option
            {
                Title = p.k.Name, Note = p.Problem ?? (brief ? p.k.Note.Split('。')[0] : p.k.Note), Wrong = p.Problem != null, Cost = brief ? 0 : p.k.Parts.Sum(part => part.Cost), Chosen = p.k.Name == build.Name, Take = () => build.Use(p.k),
            }));
        }

        void PickBattle()
        {
            var saved = BattleRecord.List(60).Select(b => new Option
            {
                Title = b.Value.Sides[0].Name + " 对 " + b.Value.Sides[1].Name + "    " + (b.Value.Winner == "" ? "平局" : b.Value.Winner == "a" ? "我方胜" : "对手胜"),
                // A fight only runs the same under the laws it was fought with.
                Broken = !b.Value.LawsVersion.StartsWith(Laws.Draft02.Version.Split('+')[0]),
                Note = System.IO.Path.GetFileName(b.Key).Substring(0, 13).Insert(13, ":") + System.IO.Path.GetFileName(b.Key).Substring(13, 2) + "    " + b.Value.Seconds.ToString("0") + " 秒"
                    + (b.Value.LawsVersion.StartsWith(Laws.Draft02.Version.Split('+')[0]) ? "" : "    规则已经更新，不能重放"),
                Take = () => battle.Replay(b.Key, b.Value),
            }).ToArray();
            Pick(saved.Length == 0 ? "还没有战斗记录" : "选一场重放", saved);
        }

        void PickPart(Build build, int slot)
        {
            var none = new Option { Title = "无", Note = "空着", Chosen = build[slot] == null, Take = () => build.Set(slot, null) };
            Pick("选" + Mindsea.Game.Build.SlotNames[slot], new[] { none }.Concat(Library.Kits.SelectMany(k => k.Parts).Where(p => p.Kind == Mindsea.Game.Build.KindOf(slot)).Select(p => new Option
            {
                Title = p.Title, Note = p.Error ?? p.Note, Cost = p.Cost, Broken = p.Error != null, Chosen = p.Id == build.parts[slot], Take = () => build.Set(slot, p),
            })));
        }

        sealed class Option
        {
            public string Title, Note;
            public int Cost;
            public bool Chosen, Broken, Wrong;     // Wrong: can be taken, but the note is a warning
            public Action Take;
        }

        /// <summary>An empty page in front of everything else. Clicking beside it closes it.</summary>
        Transform Page(string heading, Vector2 size)
        {
            ClosePicker();
            Image shade = Ui.Box(transform, Middle, Vector2.zero, new Vector2(4000, 4000), new Color(0, 0, 0, 0.45f));
            shade.raycastTarget = true;
            shade.gameObject.AddComponent<Button>().onClick.AddListener(ClosePicker);
            picker = shade.gameObject;
            Image panel = Ui.Box(shade.transform, Middle, Vector2.zero, size, new Color(0.06f, 0.09f, 0.11f, 0.98f));
            panel.raycastTarget = true;
            Label(panel.transform, 28, -18, 600, 48, 28).text = heading;
            Ui.Button(panel.transform, Vector2.one, new Vector2(-24, -20), new Vector2(110, 44), "返回", 20, ClosePicker);
            return panel.transform;
        }

        void Pick(string heading, IEnumerable<Option> options)
        {
            Transform panel = Page(heading, new Vector2(860, 880));

            Image window = Ui.Box(panel, Top, new Vector2(0, -84), new Vector2(812, 772), Color.clear);
            window.raycastTarget = true;
            window.gameObject.AddComponent<RectMask2D>();
            Option[] all = options.ToArray();
            var content = Ui.Place<RectTransform>(window.transform, Top, Vector2.zero, new Vector2(812, all.Length * 86));
            var scroll = window.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30;
            for (int i = 0; i < all.Length; i++)
            {
                Option option = all[i];
                Button row = Ui.Button(content, Top, new Vector2(0, -i * 86), new Vector2(812, 78), option.Title, 23, () => { option.Take(); ClosePicker(); if (Open) Changed(); });
                row.interactable = !option.Broken;
                if (option.Chosen) row.image.color = Ui.Chosen;
                Text title = row.GetComponentInChildren<Text>();
                title.alignment = TextAnchor.UpperLeft;
                title.rectTransform.offsetMax -= new Vector2(0, 8);
                Text note = Label(row.transform, 8, -43, 790, 28, 17);
                note.text = option.Note;
                note.color = option.Broken || option.Wrong ? Ui.Warning : Ui.Faint;
                if (option.Cost > 0) Ui.Label(row.transform, Vector2.one, new Vector2(-14, -8), new Vector2(200, 34), 19, TextAnchor.MiddleRight).text = "神识 " + option.Cost;
            }
        }

        /// <summary>Asks before putting anything into the person's folder, then says what to do next.</summary>
        async void Create()
        {
            Transform panel = Page("用我的 Agent 创造新招式", new Vector2(860, 400));
            Text text = Label(panel, 28, -84, 804, 210, 22);
            text.alignment = TextAnchor.UpperLeft;
            text.lineSpacing = 1.25f;
            void Write(string words) => text.text = words.Replace(' ', '\u00A0');    // a plain space would break a Chinese line early
            Write("说出你想要的招式，由你自己的 Agent（Codex、Claude Code、Antigravity）写成能上场的功法。\n\n"
                + "先要把创造工具放进 个人文件夹/MindSea，约 40 MB。你已有的配置、作品和战斗记录都不会动。");
            var pressed = new System.Threading.Tasks.TaskCompletionSource<bool>();
            Button put = Ui.Button(panel, Bottom, new Vector2(0, 26), new Vector2(300, 60), "放进去", 24, () => pressed.TrySetResult(true));
            put.image.color = Ui.Chosen;
            await pressed.Task;
            put.interactable = false;
            Write("正在放……");
            Workshop.Outcome outcome = await Workshop.Install();
            if (!panel) return;     // the page was closed meanwhile
            Destroy(put.gameObject);
            Write(outcome.Text + (outcome.Say == "" ? "" : "\n\n对你的 Agent 说：“" + outcome.Say + "”"));
            if (!outcome.Done) return;
            Ui.Button(panel, Bottom, new Vector2(-160, 26), new Vector2(300, 60), "打开文件夹", 23, () => Application.OpenURL(new Uri(Workshop.Home).AbsoluteUri));
            Button copy = null;
            copy = Ui.Button(panel, Bottom, new Vector2(160, 26), new Vector2(300, 60), "复制这句话", 23, () =>
            {
                GUIUtility.systemCopyBuffer = outcome.Say;
                copy.GetComponentInChildren<Text>().text = "已复制";
            });
        }

        void ClosePicker()
        {
            if (picker) Destroy(picker);
            picker = null;
        }

        static Text Label(Transform parent, float x, float y, float width, float height, int size)
            => Ui.Label(parent, TopLeft, new Vector2(x, y), new Vector2(width, height), size, TextAnchor.MiddleLeft);
    }
}
