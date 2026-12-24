using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>Life and qi for both sides, the crosshair, and the result. Built in code, no prefab to keep in step.</summary>
    public sealed class BattleHud : MonoBehaviour
    {
        readonly Image[] life = new Image[2], qi = new Image[2];
        readonly Text[] names = new Text[2], arts = new Text[2];
        readonly string[] artsShown = new string[2];
        readonly int[] talismans = new int[2];
        Text clock, title, subtitle, help, training;
        GameObject crosshair;

        void Awake()
        {
            Ui.Canvas(gameObject, 0);
            for (int side = 0; side < 2; side++)
            {
                var corner = new Vector2(side, 1);
                float sign = side == 0 ? 1 : -1;
                names[side] = Label(corner, new Vector2(48 * sign, -28), new Vector2(560, 40), 28, side == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
                life[side] = Ui.Bar(transform, corner, new Vector2(48 * sign, -74), new Vector2(560, 20), new Color(0.80f, 0.27f, 0.22f), side);
                qi[side] = Ui.Bar(transform, corner, new Vector2(48 * sign, -102), new Vector2(420, 10), new Color(0.36f, 0.80f, 0.88f), side);
                arts[side] = Label(corner, new Vector2(48 * sign, -118), new Vector2(560, 34), 22, side == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
            }
            clock = Label(new Vector2(0.5f, 1), new Vector2(0, -34), new Vector2(200, 44), 32, TextAnchor.MiddleCenter);
            training = Label(new Vector2(0.5f, 1), new Vector2(0, -80), new Vector2(700, 40), 24, TextAnchor.MiddleCenter);
            title = Label(new Vector2(0.5f, 0.5f), new Vector2(0, 90), new Vector2(1400, 130), 92, TextAnchor.MiddleCenter);
            subtitle = Label(new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(1400, 90), 28, TextAnchor.MiddleCenter);
            help = Label(new Vector2(0.5f, 0), new Vector2(0, 28), new Vector2(1700, 40), 22, TextAnchor.MiddleCenter);
            crosshair = Ui.Box(transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(6, 6), new Color(1, 1, 1, 0.85f)).gameObject;
        }

        public void Begin(Battle battle)
        {
            names[0].text = battle.match.builds[0].Name;
            names[1].text = battle.match.opponent == Opponent.Agent ? battle.match.builds[1].Name : battle.match.opponent == Opponent.Dummy ? "木桩" : "陪练";
            title.text = subtitle.text = "";
            for (int side = 0; side < 2; side++) talismans[side] = battle.TalismanCount(side);
            crosshair.SetActive(battle.match.playing);
            training.text = "";
            help.text = !battle.match.playing
                ? "观战中    Tab 换配置    R 重来"
                : "WASD 移动    空格 上升    Shift 下降    鼠标左键 出手    E 施法    1 / 2 换兵器    Q 锁定 / 自由视角    Tab 换配置    R 重来    Esc 暂停";
        }

        public void Show(Arena world, int[,] talismansUsed)
        {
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

        public void Training(float last, float total)
        {
            training.text = "刚才一击 " + last.ToString("0") + "    这一轮 " + total.ToString("0");
        }

        // "法术 就绪    符 3 2": whether the spell can be cast, and the uses left on each talisman.
        string Arts(Arena world, int side, int[,] used)
        {
            string line = "";
            int spell = world.SpellIndex(side);
            if (spell >= 0)
            {
                int wait = Mathf.CeilToInt((world.SpellReadyAt[side] - world.Tick) * Arena.Dt);
                line = "法术 " + (world.B[spell] != null ? "飞行中" : wait > 0 ? wait + " 秒" : world.Qi[side] < world.Laws.SpellCost ? "灵力不足" : "就绪");
            }
            if (talismans[side] > 0) line += "    符";
            for (int i = 0; i < talismans[side]; i++) line += " " + (world.Laws.TalismanUses - used[side, i]);
            return line;
        }

        public void Message(string heading, string detail)
        {
            title.text = heading;
            subtitle.text = detail;
        }

        Text Label(Vector2 anchor, Vector2 position, Vector2 size, int fontSize, TextAnchor align)
            => Ui.Label(transform, anchor, position, size, fontSize, align);
    }
}
