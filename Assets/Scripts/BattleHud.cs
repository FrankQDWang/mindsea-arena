using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>Life and qi for both sides, the crosshair, and the result. Built in code, no prefab to keep in step.</summary>
    public sealed class BattleHud : MonoBehaviour
    {
        readonly Image[] life = new Image[2], qi = new Image[2];
        readonly Text[] names = new Text[2], arts = new Text[2], orders = new Text[2];
        readonly string[] artsShown = new string[2];
        readonly int[] talismans = new int[2];
        Text clock, title, subtitle, help, training, resultHelp, review;
        /// <summary>From this share of the needed time on, a side is about to win by the vein.</summary>
        public const float VeinUrgent = 0.67f;
        readonly Image[] veinBars = new Image[2];
        readonly Text[] veinSeconds = new Text[2];
        Text veinState, veinPointer;
        GameObject vein;
        GameObject crosshair, result;
        readonly Text[] accounts = new Text[2];
        KeyGuide guide;
        Battle battle;
        Text again;
        HandView hand;
        DrillView drill;
        Image noticeBack;
        Text notice;
        float noticeLeft;   // seconds
        string trouble;     // with the sword, as long as it lasts, or null
        bool personal;      // the person plays side 0
        Text keys;
        Image keysBack, helpBack, titleBack;
        int focusShown;

        void Awake()
        {
            Ui.Canvas(gameObject, 0);
            Ui.TakeClicks(gameObject);
            for (int side = 0; side < 2; side++)
            {
                var corner = new Vector2(side, 1);
                float sign = side == 0 ? 1 : -1;
                Ui.Box(transform, corner, new Vector2(28 * sign, -22), new Vector2(600, 134), Ui.Plate);
                names[side] = Label(corner, new Vector2(48 * sign, -28), new Vector2(560, 40), 28, side == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
                life[side] = Ui.Bar(transform, corner, new Vector2(48 * sign, -74), new Vector2(560, 20), new Color(0.80f, 0.27f, 0.22f), side);
                qi[side] = Ui.Bar(transform, corner, new Vector2(48 * sign, -102), new Vector2(420, 10), new Color(0.36f, 0.80f, 0.88f), side);
                arts[side] = Label(corner, new Vector2(48 * sign, -118), new Vector2(560, 34), 22, side == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
                orders[side] = Label(corner, new Vector2(48 * sign, -154), new Vector2(760, 64), 20, side == 0 ? TextAnchor.UpperLeft : TextAnchor.UpperRight);
                orders[side].supportRichText = false;       // an agent's own words
            }
            Ui.Box(transform, new Vector2(0.5f, 1), new Vector2(0, -32), new Vector2(150, 48), Ui.Plate);
            clock = Label(new Vector2(0.5f, 1), new Vector2(0, -34), new Vector2(200, 44), 32, TextAnchor.MiddleCenter);
            vein = Ui.Box(transform, new Vector2(0.5f, 1), new Vector2(0, -84), new Vector2(620, 34), Ui.Plate).gameObject;
            for (int side = 0; side < 2; side++)
            {
                var edge = new Vector2(side, 0.5f);
                float sign = side == 0 ? 1 : -1;
                veinSeconds[side] = Ui.Label(vein.transform, edge, Vector2.zero, new Vector2(44, 34), 22, side == 0 ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
                veinBars[side] = Ui.Bar(vein.transform, edge, new Vector2(54 * sign, 0), new Vector2(160, 12), Color.white, side);
            }
            veinState = Ui.Label(vein.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(180, 34), 22, TextAnchor.MiddleCenter);
            veinPointer = Label(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200, 40), 22, TextAnchor.MiddleCenter);
            training = Label(new Vector2(0.5f, 1), new Vector2(0, -122), new Vector2(700, 40), 24, TextAnchor.MiddleCenter);
            titleBack = Ui.Box(transform, new Vector2(0.5f, 0.5f), new Vector2(0, 90), new Vector2(100, 128), Ui.Plate);
            title = Label(new Vector2(0.5f, 0.5f), new Vector2(0, 90), new Vector2(1400, 130), 92, TextAnchor.MiddleCenter);
            subtitle = Label(new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(1400, 90), 28, TextAnchor.MiddleCenter);
            helpBack = Ui.Box(transform, new Vector2(0.5f, 0), new Vector2(0, 26), new Vector2(100, 40), Ui.Plate);
            help = Label(new Vector2(0.5f, 0), new Vector2(0, 28), new Vector2(1700, 40), 22, TextAnchor.MiddleCenter);
            result = Ui.Box(transform, new Vector2(0.5f, 0.5f), new Vector2(0, -170), new Vector2(1120, 450), Ui.Ink).gameObject;
            for (int side = 0; side < 2; side++)
                accounts[side] = Ui.Label(result.transform, new Vector2(side, 1), new Vector2(side == 0 ? 36 : -36, -24), new Vector2(510, 250), 23, TextAnchor.UpperLeft);
            resultHelp = Ui.Label(result.transform, new Vector2(0.5f, 0), new Vector2(0, 80), new Vector2(1080, 34), 20, TextAnchor.MiddleCenter);
            resultHelp.color = Ui.Faint;
            review = Ui.Label(result.transform, new Vector2(0.5f, 0), new Vector2(0, 120), new Vector2(1048, 64), 22, TextAnchor.MiddleCenter);
            again = Ui.Button(result.transform, new Vector2(0.5f, 0), new Vector2(-240, 20), new Vector2(220, 50), "", 23, () => battle.Again()).GetComponentInChildren<Text>();
            Ui.Button(result.transform, new Vector2(0.5f, 0), new Vector2(0, 20), new Vector2(220, 50), "换配置", 23, () => battle.Choose());
            Ui.Button(result.transform, new Vector2(0.5f, 0), new Vector2(240, 20), new Vector2(220, 50), "退出游戏", 23, Application.Quit);
            hand = new HandView(transform);
            noticeBack = Ui.Box(transform, new Vector2(0.5f, 0.5f), new Vector2(0, -178), new Vector2(420, 42), Ui.Plate);
            notice = Ui.Label(noticeBack.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(800, 40), 24, TextAnchor.MiddleCenter);
            keysBack = Ui.Box(transform, new Vector2(0.5f, 0), new Vector2(0, 66), new Vector2(100, 46), Ui.Plate);
            keys = Ui.Label(keysBack.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1800, 44), 26, TextAnchor.MiddleCenter);
            guide = new KeyGuide(transform, () => battle.Choose());
            drill = new DrillView(transform, FindAnyObjectByType<Battle>());
            crosshair = Ui.Box(transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(6, 6), new Color(1, 1, 1, 0.85f)).gameObject;
        }

        public void Begin(Battle battle)
        {
            this.battle = battle;
            Quiet();
            hand.Begin(battle.Shown.builds[0]);
            names[0].text = battle.NameOf(0);
            names[1].text = battle.NameOf(1);
            title.text = subtitle.text = "";
            title.rectTransform.anchoredPosition = new Vector2(0, 90);
            subtitle.rectTransform.anchoredPosition = Vector2.zero;
            FitTitle();
            for (int side = 0; side < 2; side++) talismans[side] = battle.TalismanCount(side);
            personal = battle.Shown.playing;
            crosshair.SetActive(personal);
            training.text = "";
            result.SetActive(false);
            review.text = "";
            help.text = !battle.Shown.playing
                ? "观战中    Esc 或 Tab 换配置    R 重来    M 静音"
                : "WASD 移动    空格 上升    Shift 下降" + (battle.Shown.builds[0][3] != null ? "    E 施法" : "") + (KeyGuide.Weapons(battle.Shown.builds[0]).Count(w => w.TakesKeys) > 1 ? "    1 / 2 换兵器" : "")
                    + "    J / K 代替左右键    Q 锁定 / 自由视角    Esc 暂停、看说明、退出    Tab 换配置    R 重来    M 静音";
            keysBack.enabled = false;
            keys.text = "";
            focusShown = 0;
            guide.Hide();
            drill.Hide();
            if (battle.Drill != null) help.text = "K 或右键 按住、松开    Esc 暂停、看说明    R 重来    Tab 离开试炼    M 静音";
            helpBack.rectTransform.sizeDelta = new Vector2(help.preferredWidth + 48, 40);
        }

        public void Show(Arena world, int[,] talismansUsed, Camera view, Color[] qiColors)
        {
            ShowVein(world, view, qiColors);
            for (int side = 0; side < 2; side++)
            {
                life[side].fillAmount = world.HP[side] / world.Laws.Life;
                qi[side].fillAmount = world.Qi[side] / world.Laws.Qi;
            }
            for (int side = 0; side < 2; side++)
            {
                string line = Arts(world, side, talismansUsed);
                if (line != artsShown[side]) arts[side].text = artsShown[side] = line;
            }
            int seconds = Mathf.CeilToInt((world.Laws.MatchTicks - world.Tick) * Arena.Dt - 0.01f);
            seconds = Mathf.Max(seconds, 0);
            clock.text = seconds / 60 + ":" + (seconds % 60).ToString("00");
        }

        /// <summary>What an agent of the person's own was told to do, and what it says.</summary>
        public void ShowAgents(AgentLine agents)
        {
            for (int side = 0; side < 2; side++) orders[side].text = agents.Caption(side) ?? "";
        }

        void ShowVein(Arena world, Camera view, Color[] qiColors)
        {
            bool there = world.Laws.VeinTicks > 0;
            vein.SetActive(there);
            veinPointer.enabled = false;
            if (!there) return;
            int holder = world.VeinHolder;
            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.time * 8);
            for (int side = 0; side < 2; side++)
            {
                float share = VeinView.Share(world, side);
                veinBars[side].fillAmount = share;
                veinBars[side].color = qiColors[side] * (share >= VeinUrgent ? new Color(1, 1, 1, pulse) : Color.white);
                veinSeconds[side].text = (world.VeinHeld[side] / 60).ToString();
                veinSeconds[side].color = share >= VeinUrgent ? Ui.Warning : Ui.Paper;
            }
            veinState.text = holder >= 0 ? NameOf(holder) + "占灵脉" : world.InVein(0) ? "灵脉争夺中" : "灵脉无人";
            veinState.color = holder >= 0 ? Color.Lerp(qiColors[holder], Color.white, 0.65f) : Ui.Paper;
            if (personal && battle.Drill == null && !result.activeSelf && !world.InVein(0)) Point(view, world);
        }

        // "我方" for the person's own side, because the names of two kits say little in the middle of a fight.
        string NameOf(int side) => personal ? side == 0 ? "我方" : "对手" : names[side].text;

        // While the vein is out of view, points to it from the nearest edge of the screen.
        void Point(Camera view, Arena world)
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
            veinPointer.text = arrow + " 灵脉 " + Mathf.Max(0, (world.B[0].P - world.Laws.Vein).Length() - world.Laws.VeinRadius).ToString("0") + " 米";
        }

        /// <summary>What the person has in hand, and short words about what just happened to it.</summary>
        public void ShowHand(PlayerControl player, SteeringWatch steers, StrikeWatch blades, ChangeStep change, bool clash)
        {
            hand.Show(player, steers, blades, change, clash);
            noticeLeft -= Time.deltaTime;
            bool says = noticeLeft > 0;
            noticeBack.gameObject.SetActive(says || trouble != null);
            if (!says && trouble != null) Word(trouble, Ui.Warning);
        }

        public void HideHand()
        {
            hand.Hide();
            noticeBack.gameObject.SetActive(false);
        }

        /// <summary>Why the sword does not follow the keys, or null when it does.</summary>
        public void Trouble(string words) => trouble = words;

        /// <summary>Says something for a moment. A refusal is not covered up by lesser news.</summary>
        public void Notice(string words, bool refusal)
        {
            if (!refusal && noticeLeft > 0 && notice.color == Ui.Warning) return;
            Word(words, refusal ? Ui.Warning : Ui.Paper);
            noticeLeft = refusal ? 1.4f : 1;
        }

        void Word(string words, Color color)
        {
            if (notice.text != words)
            {
                notice.text = words;
                noticeBack.rectTransform.sizeDelta = new Vector2(notice.preferredWidth + 48, 42);
            }
            notice.color = color;
        }

        void Quiet()
        {
            trouble = null;
            noticeLeft = 0;
            HideHand();
        }

        /// <summary>Says what the keys do with the weapon that is selected.</summary>
        public void Focus(Build build, int focus)
        {
            if (focus == focusShown) return;
            focusShown = focus;
            keys.text = KeyGuide.Brief(build, focus);
            keysBack.enabled = keys.text != "";
            keysBack.rectTransform.sizeDelta = new Vector2(keys.preferredWidth + 56, 46);
        }

        /// <summary>The page with every key, shown before a fight and while it is paused. Null hides it.</summary>
        public void Guide(string heading, Build build = null, string next = null)
        {
            if (heading == null) guide.Hide();
            else guide.Show(heading, build, next);
            crosshair.SetActive(heading == null);
        }

        /// <summary>The page that explains the drill, shown before it and while it is paused.</summary>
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

        /// <summary>Where the damage came from, for both sides.</summary>
        public void Result(BattleReport report, bool replay)
        {
            result.SetActive(true);
            title.rectTransform.anchoredPosition = new Vector2(0, 176);
            subtitle.rectTransform.anchoredPosition = new Vector2(0, 92);
            FitTitle();
            for (int side = 0; side < 2; side++) accounts[side].text = Account(report.Sides[side]);
            again.text = replay ? "再看一遍" : "再来一场";
            resultHelp.text = replay ? "" : "这一场已存档，可以重放，也可以让 Agent 拿去分析";
            Quiet();
        }

        /// <summary>What the second key was good for. It comes a moment after the result.</summary>
        public void Review(string words) => review.text = words;

        static string Account(SideReport side)
        {
            string text = side.Name + "    剩 " + side.Life.ToString("0") + " 血\n";
            foreach (WeaponReport weapon in side.Weapons)
                text += (weapon.File.Contains("light") ? "轻剑" : weapon.File.Contains("heavy") ? "重剑" : "石块") + "    命中 " + weapon.Hits + " 次，伤 " + weapon.Damage.ToString("0") + "，擦过 " + weapon.NearMisses + " 次\n";
            if (side.SpellFrom != "") text += "法术    施放 " + side.Casts + " 次，伤 " + side.SpellDamage.ToString("0") + "\n";
            if (side.Talismans.Count > 0) text += "符咒    " + string.Join("、", side.Talismans.ConvertAll(t => "触发 " + t.Times.Count + " 次")) + "\n";
            if (side.VeinHeld >= 0.5f) text += "独占灵脉 " + side.VeinHeld.ToString("0") + " 秒\n";
            if (side.SelfDamage >= 0.5f) text += "误伤自己 " + side.SelfDamage.ToString("0") + "\n";
            if (side.OutOfQi >= 0.1f) text += "灵力见底的时间占 " + (side.OutOfQi * 100).ToString("0") + "%";
            return text;
        }

        public void Training(float last, float total)
        {
            training.text = "刚才一击 " + last.ToString("0") + "    这一轮 " + total.ToString("0");
        }

        public static readonly string[] TalismanNames = { "符一", "符二" };

        // "法术 就绪    符一剩 3    符二剩 2": whether the spell can be cast, and the uses left on each talisman.
        string Arts(Arena world, int side, int[,] used)
        {
            string line = "";
            if (world.SpellIndex(side) >= 0) line = "法术 " + (Readings.SpellWait(world, side) ?? "就绪") + "    ";
            for (int i = 0; i < talismans[side]; i++) line += TalismanNames[i] + "剩 " + (world.Laws.TalismanUses - used[side, i]) + "    ";
            return line;
        }

        // One plate behind the big word and the line under it.
        void FitTitle()
        {
            titleBack.enabled = title.text != "" || subtitle.text != "";
            float top = title.rectTransform.anchoredPosition.y + 62, below = subtitle.text == "" ? top - 124 : subtitle.rectTransform.anchoredPosition.y - 26;
            titleBack.rectTransform.sizeDelta = new Vector2(Mathf.Max(title.preferredWidth, subtitle.preferredWidth) + 72, top - below);
            titleBack.rectTransform.anchoredPosition = new Vector2(0, (top + below) / 2);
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
