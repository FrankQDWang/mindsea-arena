using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>Builds the interface in code, in one look.</summary>
    public static class Ui
    {
        public static readonly Color Ink = new Color(0.05f, 0.07f, 0.09f, 0.82f), Paper = new Color(0.96f, 0.96f, 0.92f), Faint = new Color(0.70f, 0.74f, 0.74f);
        /// <summary>Behind words that stand in front of the stage. Light words must stay readable before a bright sky.</summary>
        public static readonly Color Plate = new Color(0.05f, 0.07f, 0.09f, 0.74f);
        /// <summary>Who decides: the person, the technique as the person wants, or the technique on its own because of a threat.</summary>
        public static readonly Color Own = new Color(0.86f, 0.83f, 0.70f), OnOwn = new Color(0.08f, 0.10f, 0.12f), Follows = new Color(0.13f, 0.55f, 0.60f), Busy = new Color(0.80f, 0.42f, 0.24f);
        public static readonly Color Field = new Color(0.16f, 0.21f, 0.24f, 0.95f), Chosen = new Color(0.16f, 0.46f, 0.52f, 1), Warning = new Color(1f, 0.62f, 0.45f);

        static Font font, carved;
        /// <summary>For names and results: letters with a brush in them.</summary>
        public static Font Carved => carved ? carved : carved = Font.CreateDynamicFontFromOSFont(new[] { "Songti SC", "STSong", "SimSun", "Noto Serif CJK SC" }, 64);
        static Font Font => font ? font : font = UnityEngine.Font.CreateDynamicFontFromOSFont(new[] { "PingFang SC", "Microsoft YaHei", "Noto Sans CJK SC", "Arial" }, 32);

        public static Canvas Canvas(GameObject owner, int order)
        {
            var canvas = owner.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = owner.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;       // never less room than on a 16:9 screen, so nothing is cut off
            return canvas;
        }

        /// <summary>Lets the canvas receive clicks.</summary>
        public static void TakeClicks(GameObject owner)
        {
            owner.AddComponent<GraphicRaycaster>();
            if (EventSystem.current) return;
            var events = new GameObject("Events", typeof(EventSystem), typeof(InputSystemUIInputModule));
            events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        public static Text Label(Transform parent, Vector2 anchor, Vector2 position, Vector2 size, int fontSize, TextAnchor align)
        {
            var text = Place<Text>(parent, anchor, position, size);
            text.font = Font;
            text.fontSize = fontSize;
            text.alignment = align;
            text.color = Paper;
            text.raycastTarget = false;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.6f);
            shadow.effectDistance = new Vector2(2, -2);
            return text;
        }

        public static Image Box(Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color color)
        {
            var image = Place<Image>(parent, anchor, position, size);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>A bar that fills from the left, or from the right for side 1.</summary>
        public static Image Bar(Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color color, int side)
        {
            Image back = Box(parent, anchor, position, size, new Color(0.05f, 0.07f, 0.09f, 0.65f));
            return Fill(back.transform, size - new Vector2(4, 4), color, side);
        }

        public static Image Fill(Transform parent, Vector2 size, Color color, int side = 0)
        {
            Image fill = Box(parent, new Vector2(0.5f, 0.5f), Vector2.zero, size, color);
            fill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one / 2);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = side;
            return fill;
        }

        public static Button Button(Transform parent, Vector2 anchor, Vector2 position, Vector2 size, string text, int fontSize, Action pressed)
        {
            Image back = Box(parent, anchor, position, size, Field);
            back.raycastTarget = true;
            back.sprite = Rounded;
            back.type = Image.Type.Sliced;
            var button = back.gameObject.AddComponent<Button>();
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f);
            colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.6f);
            colors.colorMultiplier = 1;
            button.colors = colors;
            Navigation none = button.navigation;
            none.mode = Navigation.Mode.None;
            button.navigation = none;
            button.onClick.AddListener(() => { Sounds.Play("Click", 0.5f); pressed(); });
            Text label = Label(back.transform, new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(16, 0), fontSize, TextAnchor.MiddleCenter);
            label.text = text;
            return button;
        }

        static Sprite rounded, disc, shade;

        // Drawn once in code: a shape is a function from a point to how much of it is covered.
        static Sprite Draw(int size, float border, Func<float, float, float> covered)
        {
            var picture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++) picture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(covered(x + 0.5f - size / 2f, y + 0.5f - size / 2f))));
            picture.Apply();
            return Sprite.Create(picture, new Rect(0, 0, size, size), Vector2.one / 2, 100, 0, SpriteMeshType.FullRect, Vector4.one * border);
        }

        public static Sprite Rounded => rounded ? rounded : rounded = Draw(32, 12, (x, y) => 8.5f - new Vector2(Mathf.Max(0, Mathf.Abs(x) - 8), Mathf.Max(0, Mathf.Abs(y) - 8)).magnitude);

        public static Image Disc(Transform parent, Vector2 anchor, Vector2 position, float size, Color color)
        {
            Image image = Box(parent, anchor, position, new Vector2(size, size), color);
            image.sprite = disc ? disc : disc = Draw(128, 0, (x, y) => 63.5f - Mathf.Sqrt(x * x + y * y));
            return image;
        }

        /// <summary>A shadow without an edge, behind words that stand in front of the stage.</summary>
        public static Image Shade(Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            Image image = Box(parent, anchor, position, size, new Color(0.03f, 0.04f, 0.05f, 0.62f));
            image.sprite = shade ? shade : shade = Draw(64, 0, (x, y) => Mathf.SmoothStep(0, 1, (32 - Mathf.Abs(x)) / 22) * Mathf.SmoothStep(0, 1, (32 - Mathf.Abs(y)) / 22));
            return image;
        }

        /// <summary>The cap of a key, laid out from its left edge. Returns its width.</summary>
        public static float Key(Transform parent, Vector2 position, string name, float high = 44)
        {
            Image cap = Box(parent, new Vector2(0, 0.5f), position, new Vector2(high, high), Own);
            cap.sprite = Rounded;
            cap.type = Image.Type.Sliced;
            Text word = Label(cap.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 1), new Vector2(200, high), Mathf.RoundToInt(high * 0.54f), TextAnchor.MiddleCenter);
            word.text = name;
            word.color = OnOwn;
            word.fontStyle = FontStyle.Bold;
            word.GetComponent<Shadow>().enabled = false;
            float width = Mathf.Max(high, word.preferredWidth + high * 0.5f);
            cap.rectTransform.sizeDelta = new Vector2(width, high);
            return width;
        }

        public static T Place<T>(Transform parent, Vector2 anchor, Vector2 position, Vector2 size) where T : Component
        {
            var child = new GameObject(typeof(T).Name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            var rect = (RectTransform)child.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return typeof(T) == typeof(RectTransform) ? (T)(Component)rect : child.AddComponent<T>();
        }
    }
}
