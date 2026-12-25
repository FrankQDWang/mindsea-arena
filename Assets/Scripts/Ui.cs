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

        static Font font;
        static Font Font => font ? font : font = Font.CreateDynamicFontFromOSFont(new[] { "PingFang SC", "Microsoft YaHei", "Noto Sans CJK SC", "Arial" }, 32);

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
            Image fill = Box(back.transform, new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(4, 4), color);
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
