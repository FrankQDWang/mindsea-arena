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
        Text clock, title, subtitle, help;
        GameObject crosshair;
        Font font;

        void Awake()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] { "PingFang SC", "Microsoft YaHei", "Noto Sans CJK SC", "Arial" }, 32);
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            for (int side = 0; side < 2; side++)
            {
                var corner = new Vector2(side, 1);
                float sign = side == 0 ? 1 : -1;
                names[side] = Label(corner, new Vector2(48 * sign, -28), new Vector2(560, 40), 28, side == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
                life[side] = Bar(corner, new Vector2(48 * sign, -74), new Vector2(560, 20), new Color(0.80f, 0.27f, 0.22f), side);
                qi[side] = Bar(corner, new Vector2(48 * sign, -102), new Vector2(420, 10), new Color(0.36f, 0.80f, 0.88f), side);
                arts[side] = Label(corner, new Vector2(48 * sign, -118), new Vector2(560, 34), 22, side == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
            }
            clock = Label(new Vector2(0.5f, 1), new Vector2(0, -34), new Vector2(200, 44), 32, TextAnchor.MiddleCenter);
            title = Label(new Vector2(0.5f, 0.5f), new Vector2(0, 90), new Vector2(1400, 130), 92, TextAnchor.MiddleCenter);
            subtitle = Label(new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(1400, 90), 28, TextAnchor.MiddleCenter);
            help = Label(new Vector2(0.5f, 0), new Vector2(0, 28), new Vector2(1700, 40), 22, TextAnchor.MiddleCenter);
            crosshair = Box(transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(6, 6), new Color(1, 1, 1, 0.85f)).gameObject;
        }

        public void Begin(Battle battle)
        {
            names[0].text = battle.playerLoadout;
            names[1].text = battle.agentLoadout;
            title.text = subtitle.text = "";
            for (int side = 0; side < 2; side++) talismans[side] = battle.TalismanCount(side);
            crosshair.SetActive(!battle.watch);
            help.text = battle.watch
                ? "观战中    Tab 亲自上场    Z / X 换双方配置    R 重来"
                : "WASD 移动    空格 上升    Shift 下降    鼠标左键 出手    E 施法    1 / 2 换兵器    Q 锁定 / 自由视角    Z / X 换双方配置    Tab 观战    R 重来    Esc 暂停";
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
            int seconds = Mathf.CeilToInt((world.Laws.MatchTicks - world.Tick) * Arena.Dt);
            clock.text = seconds / 60 + ":" + (seconds % 60).ToString("00");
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
        {
            var text = Place<Text>(transform, anchor, position, size);
            text.font = font;
            text.fontSize = fontSize;
            text.alignment = align;
            text.color = new Color(0.96f, 0.96f, 0.92f);
            text.raycastTarget = false;
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.6f);
            shadow.effectDistance = new Vector2(2, -2);
            return text;
        }

        Image Bar(Vector2 anchor, Vector2 position, Vector2 size, Color color, int side)
        {
            Image back = Box(transform, anchor, position, size, new Color(0.05f, 0.07f, 0.09f, 0.65f));
            Image fill = Box(back.transform, new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(4, 4), color);
            fill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one / 2);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = side;
            return fill;
        }

        static Image Box(Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color color)
        {
            var image = Place<Image>(parent, anchor, position, size);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static T Place<T>(Transform parent, Vector2 anchor, Vector2 position, Vector2 size) where T : Component
        {
            var child = new GameObject(typeof(T).Name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            var rect = (RectTransform)child.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return child.AddComponent<T>();
        }
    }
}
