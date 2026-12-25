using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>
    /// Under the crosshair, what the person has in hand: which of two weapons listens to the keys, which key is
    /// still in effect and for how long, and who is moving the pilot.
    /// </summary>
    public sealed class HandView
    {
        const float High = 34, Gap = 6;
        static readonly Color Off = new Color(0.05f, 0.07f, 0.09f, 0.6f), On = new Color(0.16f, 0.46f, 0.52f, 0.95f);
        static readonly Color Quiet = new Color(0.96f, 0.96f, 0.92f, 0.65f);

        sealed class Chip
        {
            public Image Back, Left;
            public Text Word;
            public float Width;
        }

        readonly GameObject panel;
        readonly Chip[] weapons = new Chip[2], keys = new Chip[2];
        readonly Chip steering;
        Part[] carried = new Part[0];

        public HandView(Transform parent)
        {
            panel = Ui.Place<RectTransform>(parent, new Vector2(0.5f, 0.5f), new Vector2(0, -128), new Vector2(10, High)).gameObject;
            for (int i = 0; i < 2; i++) weapons[i] = Make(92);
            for (int i = 0; i < 2; i++) keys[i] = Make(72);
            keys[0].Word.text = KeyGuide.Strike;
            keys[1].Word.text = KeyGuide.Change;
            steering = Make(100);
        }

        Chip Make(float width)
        {
            var chip = new Chip { Width = width, Back = Ui.Box(panel.transform, new Vector2(0, 0.5f), Vector2.zero, new Vector2(width, High), Off) };
            chip.Word = Ui.Label(chip.Back.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 1), new Vector2(width, High), 20, TextAnchor.MiddleCenter);
            chip.Left = Ui.Box(chip.Back.transform, Vector2.zero, Vector2.zero, new Vector2(0, 4), Ui.Paper);
            return chip;
        }

        public void Begin(Build build)
        {
            carried = KeyGuide.Weapons(build);
            for (int i = 0; i < weapons.Length; i++)
                if (i < carried.Length) weapons[i].Word.text = i + 1 + " " + KeyGuide.NameOf(carried[i]);
            Hide();
        }

        public void Hide() => panel.SetActive(false);

        public void Show(PlayerControl player, SteeringWatch steers)
        {
            panel.SetActive(true);
            Part held = player.Focus <= carried.Length ? carried[player.Focus - 1] : null;
            float x = 0;
            for (int i = 0; i < 2; i++) Lay(weapons[i], carried.Length > 1, Off, i + 1 == player.Focus ? Ui.Paper : Quiet, i + 1 == player.Focus ? 1 : 0, ref x);
            Lay(keys[0], held != null && held.Uses("held"), player.Strike, ref x);
            Lay(keys[1], held != null && held.Uses("alt"), player.Change, ref x);
            steering.Word.text = steers.Now == Steering.Own ? "你在走" : steers.Now == Steering.Dodge ? "自动避让" : steers.Now == Steering.Auto ? "自动走位" : "停着";
            Lay(steering, true, Off, steers.Overruled ? Ui.Warning : steers.Now == Steering.Own ? Ui.Paper : Quiet, 0, ref x);
            ((RectTransform)panel.transform).sizeDelta = new Vector2(x - Gap, High);
        }

        // The bar under a key is how much of a tap is left. A key that is held down keeps it full.
        static void Lay(Chip key, bool there, float left, ref float x) => Lay(key, there, left > 0 ? On : Off, left > 0 ? Ui.Paper : Quiet, left, ref x);

        static void Lay(Chip chip, bool there, Color back, Color word, float bar, ref float x)
        {
            chip.Back.gameObject.SetActive(there);
            if (!there) return;
            chip.Back.rectTransform.anchoredPosition = new Vector2(x, 0);
            chip.Back.color = back;
            chip.Word.color = word;
            chip.Left.rectTransform.sizeDelta = new Vector2(chip.Width * bar, 4);
            x += chip.Width + Gap;
        }
    }
}
