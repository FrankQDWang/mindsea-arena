using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>The screen of a fight, and its result. Built in code, no prefab to keep in step.</summary>
    public sealed class BattleHud : MonoBehaviour
    {
        /// <summary>From this share of the needed time on, a side is about to win by the vein.</summary>
        public const float VeinUrgent = 0.67f;
        static readonly Vector2 Middle = new Vector2(0.5f, 0.5f), Bottom = new Vector2(0.5f, 0);

        readonly Text[] orders = new Text[2], accounts = new Text[2];
        Text title, subtitle, help, training, summary, again, more, veinPointer, trouble;
        Image shade;
        GameObject crosshair, result, details;
        KeyGuide guide;
        Battle battle;
        StatusView status;
        Coach coach;
        DrillView drill;
        bool personal;      // the person plays side 0
        float helpLeft;     // seconds

        void Awake()
        {
            Ui.Canvas(gameObject, 0);
            Ui.TakeClicks(gameObject);
            status = new StatusView(transform);
            for (int side = 0; side < 2; side++)
            {
                orders[side] = Label(new Vector2(side, 1), new Vector2(side == 0 ? 40 : -40, -30), new Vector2(620, 90), 20, side == 0 ? TextAnchor.UpperLeft : TextAnchor.UpperRight);
                orders[side].supportRichText = false;       // an agent's own words
            }
            veinPointer = Label(Middle, Vector2.zero, new Vector2(200, 40), 24, TextAnchor.MiddleCenter);
            training = Label(new Vector2(0.5f, 1), new Vector2(0, -122), new Vector2(700, 40), 24, TextAnchor.MiddleCenter);
            shade = Ui.Shade(transform, Middle, Vector2.zero, Vector2.one);
            title = Label(Middle, new Vector2(0, 90), new Vector2(1400, 150), 104, TextAnchor.MiddleCenter);
            title.font = Ui.Carved;
            subtitle = Label(Middle, Vector2.zero, new Vector2(1400, 60), 28, TextAnchor.MiddleCenter);
            help = Label(Bottom, new Vector2(0, 100), new Vector2(1000, 40), 22, TextAnchor.MiddleCenter);
            help.color = Ui.Faint;
            trouble = Label(Middle, new Vector2(0, -230), new Vector2(800, 40), 26, TextAnchor.MiddleCenter);
            trouble.color = Ui.Warning;
            coach = new Coach(transform);

            result = Ui.Place<RectTransform>(transform, Middle, new Vector2(0, -100), new Vector2(900, 200)).gameObject;
            summary = Ui.Label(result.transform, new Vector2(0.5f, 1), Vector2.zero, new Vector2(900, 110), 27, TextAnchor.MiddleCenter);
            summary.lineSpacing = 1.25f;
            Button first = Ui.Button(result.transform, Bottom, new Vector2(-220, 0), new Vector2(200, 60), "", 25, () => battle.Again());
            first.image.color = Ui.Chosen;
            again = first.GetComponentInChildren<Text>();
            Ui.Button(result.transform, Bottom, Vector2.zero, new Vector2(200, 60), "换招式", 25, () => battle.Choose());
            more = Ui.Button(result.transform, Bottom, new Vector2(220, 0), new Vector2(200, 60), "详情", 25, () => details.SetActive(!details.activeSelf)).GetComponentInChildren<Text>();
            details = Ui.Box(result.transform, Bottom, new Vector2(0, -290), new Vector2(1120, 260), Ui.Ink).gameObject;
            for (int side = 0; side < 2; side++)
                accounts[side] = Ui.Label(details.transform, new Vector2(side, 1), new Vector2(side == 0 ? 36 : -36, -24), new Vector2(510, 220), 23, TextAnchor.UpperLeft);
            guide = new KeyGuide(transform, () => battle.Choose());
            drill = new DrillView(transform, FindAnyObjectByType<Battle>());
            crosshair = Ui.Disc(transform, Middle, Vector2.zero, 7, new Color(1, 1, 1, 0.85f)).gameObject;
        }

        public void Begin(Battle battle)
        {
            this.battle = battle;
            personal = battle.FromBehind;
            Quiet();
            status.Begin(battle, personal);
            if (battle.Lesson) coach.BeginLesson(battle.Shown.builds[0], battle.Partner != null); else coach.Begin(battle.Shown.builds[0], battle.remembersKeys);
            title.rectTransform.anchoredPosition = new Vector2(0, 90);
            subtitle.rectTransform.anchoredPosition = Vector2.zero;
            Message("", "");
            crosshair.SetActive(personal);
            training.text = summary.text = "";
            result.SetActive(false);
            guide.Hide();
            drill.Hide();
            help.text = battle.Lesson ? "回车  跳过，直接开打" : personal ? "" : "Esc 返回        R 重来";
            helpLeft = battle.Lesson ? float.PositiveInfinity : 5;
        }

        public void Show(Arena world, Camera view, Color[] qiColors, int focus)
        {
            bool ended = result.activeSelf || battle.Over;
            helpLeft -= Time.deltaTime;
            if (helpLeft <= 0) help.text = "";
            status.Show(world, qiColors, focus, ended);
            veinPointer.enabled = false;
            // Only while the foe is winning by it and it is out of view.
            if (personal && battle.Drill == null && !ended && world.VeinHolder == 1) Point(view, world, qiColors[1]);
        }

        /// <summary>What an agent of the person's own was told to do, and what it says.</summary>
        public void ShowAgents(AgentLine agents)
        {
            for (int side = 0; side < 2; side++) orders[side].text = agents.Caption(side) ?? "";
        }

        // While the vein is out of view, points to it from the nearest edge of the screen.
        void Point(Camera view, Arena world, Color color)
        {
            Vector3 at = view.WorldToViewportPoint(world.Laws.Vein.ToUnity());
            var offset = new Vector2(at.x - 0.5f, at.y - 0.5f);
            if (at.z < 0) offset = -offset;
            const float side = 0.43f, up = 0.30f;
            float reach = Mathf.Max(Mathf.Abs(offset.x) / side, Mathf.Abs(offset.y) / up);
            if (at.z > 0 && reach <= 1) return;
            veinPointer.enabled = true;
            offset /= Mathf.Max(reach, 0.001f);
            veinPointer.rectTransform.anchorMin = veinPointer.rectTransform.anchorMax = new Vector2(0.5f, 0.5f) + offset;
            string arrow = Mathf.Abs(offset.x) / side > Mathf.Abs(offset.y) / up ? offset.x > 0 ? "▶" : "◀" : offset.y > 0 ? "▲" : "▼";
            veinPointer.text = arrow + " 灵脉";
            veinPointer.color = Color.Lerp(color, Color.white, 0.4f);
        }

        /// <summary>The sign for the key that is of use now. Call while the person can act.</summary>
        public void Teach(Coach.Moment moment) => coach.Show(moment);

        public string Asks => coach.Asks;
        public bool LessonDone => coach.LessonDone;
        public bool WantsSword => coach.WantsSword;

        /// <summary>The person cannot act now, so no sign asks for it.</summary>
        public void Rest()
        {
            coach.Hide();
            trouble.text = "";
        }

        /// <summary>Why the sword does not follow the keys, or null when it does.</summary>
        public void Trouble(string words) => trouble.text = words ?? "";

        /// <summary>The spell key was pressed in vain.</summary>
        public void Refuse() => status.Refuse();

        /// <summary>The sword wants more qi than there is.</summary>
        public void Strain() => status.Strain();

        /// <summary>Call once per picture with whether the person's second key is on.</summary>
        public void Guard(Arena world, bool key) => status.Guard(world, key);

        void Quiet()
        {
            trouble.text = "";
            coach.Hide();
        }

        /// <summary>The page with every key, while the fight is paused. Null hides it.</summary>
        public void Guide(Build build)
        {
            if (build == null) guide.Hide();
            else guide.Show(build);
            crosshair.SetActive(build == null);
        }

        /// <summary>The page that explains the drill while it is paused.</summary>
        public void DrillGuide(bool there)
        {
            drill.Explain(battle.Drill, there);
            crosshair.SetActive(!there);
        }

        public void DrillSpeed() => drill.Speed(battle.Drill);

        public void ShowDrill(bool down, bool waiting, bool running) => drill.Show(battle.Drill, down, waiting, running);

        /// <summary>What the person's key did on a time line. The words follow with DrillExplained.</summary>
        public void DrillResult()
        {
            title.rectTransform.anchoredPosition = new Vector2(0, 176);
            subtitle.rectTransform.anchoredPosition = new Vector2(0, 92);
            FitTitle();
            drill.Result(battle.Drill);
            Quiet();
        }

        public void DrillExplained(string words) => drill.Explained(words);

        /// <summary>One or two lines about the fight. Where the damage came from is told when asked for.</summary>
        public void Result(BattleReport report, bool replay)
        {
            result.SetActive(true);
            details.SetActive(false);
            title.rectTransform.anchoredPosition = new Vector2(0, 176);
            subtitle.rectTransform.anchoredPosition = new Vector2(0, 92);
            FitTitle();
            shade.rectTransform.sizeDelta = new Vector2(1240, 560);
            shade.rectTransform.anchoredPosition = new Vector2(0, 40);
            for (int side = 0; side < 2; side++) accounts[side].text = Account(report.Sides[side]);
            string first = "你打中 " + report.Sides[1].Wounds.Count(w => w.By.StartsWith("a/")) + " 次，挨了 " + report.Sides[0].Wounds.Count(w => w.By.StartsWith("b/")) + " 次";
            summary.text = personal ? first + (summary.text == "" ? "" : "\n" + summary.text) : summary.text;
            again.text = replay ? "再看一遍" : "再来一场";
            Quiet();
        }

        /// <summary>What the second key was good for. It comes a moment after the fight, before or after its result.</summary>
        public void Review(string words)
        {
            if (words != "") summary.text += (summary.text == "" ? "" : "\n") + words;
        }

        static string Account(SideReport side)
        {
            string text = side.Name + "    剩 " + side.Life.ToString("0") + " 血\n";
            foreach (WeaponReport weapon in side.Weapons)
                text += (weapon.File.Contains("light") ? "轻剑" : weapon.File.Contains("heavy") ? "重剑" : "石块") + "    命中 " + weapon.Hits + " 次，伤 " + weapon.Damage.ToString("0") + "，擦过 " + weapon.NearMisses + " 次\n";
            if (side.SpellFrom != "") text += side.SpellFrom.Contains("/field.") ? "场    放了 " + side.Casts + " 次\n" : "法术    施放 " + side.Casts + " 次，伤 " + side.SpellDamage.ToString("0") + "\n";
            if (side.Talismans.Count > 0) text += "符咒    " + string.Join("、", side.Talismans.ConvertAll(t => "触发 " + t.Times.Count + " 次")) + "\n";
            if (side.VeinHeld >= 0.5f) text += "独占灵脉 " + side.VeinHeld.ToString("0") + " 秒\n";
            if (side.SelfDamage >= 0.5f) text += "误伤自己 " + side.SelfDamage.ToString("0") + "\n";
            if (side.OutOfQi >= 0.1f) text += "灵力见底的时间占 " + (side.OutOfQi * 100).ToString("0") + "%";
            return text;
        }

        public void Training(float last, float total)
        {
            if (battle.Lesson) return;      // one thing at a time
            training.text = "刚才一击 " + last.ToString("0") + "    这一轮 " + total.ToString("0");
        }

        // One soft shadow behind the big word and the line under it.
        void FitTitle()
        {
            shade.enabled = title.text != "" || subtitle.text != "";
            float top = title.rectTransform.anchoredPosition.y + 120, below = subtitle.text == "" ? top - 240 : subtitle.rectTransform.anchoredPosition.y - 60;
            shade.rectTransform.sizeDelta = new Vector2(Mathf.Max(title.preferredWidth, subtitle.preferredWidth) + 420, top - below);
            shade.rectTransform.anchoredPosition = new Vector2(0, (top + below) / 2);
        }

        public void Message(string heading, string detail)
        {
            title.text = heading;
            subtitle.text = detail;
            FitTitle();
        }

        Text Label(Vector2 anchor, Vector2 position, Vector2 size, int fontSize, TextAnchor align)
            => Ui.Label(transform, anchor, position, size, fontSize, align);
    }
}
