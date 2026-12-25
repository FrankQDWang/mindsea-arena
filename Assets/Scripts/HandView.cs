using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>
    /// Under the crosshair, what the person has in hand: which of two weapons listens to the keys, which key is
    /// still in effect and for how long, what the weapon is doing, and who is moving the pilot.
    /// </summary>
    public sealed class HandView
    {
        const float High = 34, Gap = 6;
        static readonly Color Off = Ui.Plate, On = new Color(0.16f, 0.46f, 0.52f, 0.95f);
        static readonly Color Quiet = new Color(0.96f, 0.96f, 0.92f, 0.8f);

        sealed class Chip
        {
            public Image Back, Left;
            public Text Word;
            public float Width;
        }

        readonly GameObject panel;
        readonly Chip[] weapons = new Chip[2], keys = new Chip[2];
        readonly Chip blade, steering;
        bool steersByKey;
        BladeState seen, shown;
        float since;        // seconds for which the blade has been in the state that was seen last
        const float Settle = 0.1f;
        Part[] carried = new Part[0];

        public HandView(Transform parent)
        {
            panel = Ui.Place<RectTransform>(parent, new Vector2(0.5f, 0.5f), new Vector2(0, -128), new Vector2(10, High)).gameObject;
            for (int i = 0; i < 2; i++) weapons[i] = Make(92);
            for (int i = 0; i < 2; i++) keys[i] = Make(i == 0 ? 72 : 150);
            keys[0].Word.text = KeyGuide.Strike;
            keys[1].Word.text = KeyGuide.Change;
            blade = Make(112);
            steering = Make(150);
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
            steersByKey = KeyGuide.SteersByKey(build);
            for (int i = 0; i < weapons.Length; i++)
            {
                if (i >= carried.Length) continue;
                Chip chip = weapons[i];
                chip.Word.text = i + 1 + " " + KeyGuide.NameOf(carried[i]);
                chip.Width = Mathf.Max(92, chip.Word.preferredWidth + 20);
                chip.Back.rectTransform.sizeDelta = chip.Word.rectTransform.sizeDelta = new Vector2(chip.Width, High);
            }
            Hide();
        }

        public void Hide() => panel.SetActive(false);

        public void Show(PlayerControl player, SteeringWatch steers, StrikeWatch watch, ChangeStep change, bool clash)
        {
            panel.SetActive(true);
            Part held = player.Focus <= carried.Length ? carried[player.Focus - 1] : null;
            float x = 0;
            for (int i = 0; i < 2; i++) Lay(weapons[i], carried.Length > 1, Off, i + 1 == player.Focus ? Ui.Paper : Quiet, i + 1 == player.Focus ? 1 : 0, ref x);
            Lay(keys[0], held != null && held.Uses("held"), player.Strike, ref x);
            // What became of the key, step by step, and only what can be told from the fight.
            bool on = player.Change > 0 && change != ChangeStep.Off;
            keys[1].Word.text = KeyGuide.Change + (!on ? "" : change == ChangeStep.Acting ? "：起效" : change == ChangeStep.Striking ? "：剑还在刺" : "：收到");
            Lay(keys[1], steersByKey || held != null && held.Uses("alt"), !on ? player.Change > 0 ? On : Off : change == ChangeStep.Acting ? Ui.Follows : change == ChangeStep.Striking ? Ui.Busy : On,
                player.Change > 0 ? Ui.Paper : Quiet, player.Change, ref x);
            Follow(2 * player.Focus < watch.Blades.Length ? watch.Blades[2 * player.Focus].State : BladeState.Rest);
            blade.Word.text = clash ? "两剑相撞" : shown == BladeState.Strike ? "剑：逼近" : shown == BladeState.Gather ? "剑：蓄势" : shown == BladeState.Return ? "剑：回来" : shown == BladeState.Pass ? "剑：飞离" : "剑：待命";
            Dark(blade, clash);
            Lay(blade, held != null, clash ? Ui.Own : shown == BladeState.Strike ? Ui.Follows : Off, clash ? Ui.OnOwn : shown == BladeState.Rest ? Quiet : Ui.Paper, 0, ref x);
            // The same three colors as in the drill: the person, the technique, the technique busy with a threat.
            Steering now = steers.Now;
            steering.Word.text = now == Steering.Own ? "走位：你" : now == Steering.Dodge ? "走位：在躲剑" : now == Steering.Auto ? "走位：功法" : "走位：停着";
            Dark(steering, now == Steering.Own);
            Lay(steering, true, now == Steering.Own ? Ui.Own : now == Steering.Dodge ? Ui.Busy : now == Steering.Auto ? Ui.Follows : Off,
                now == Steering.Own ? Ui.OnOwn : now == Steering.Still ? Quiet : Ui.Paper, 0, ref x);
            ((RectTransform)panel.transform).sizeDelta = new Vector2(x - Gap, High);
        }

        // A dark shadow smears dark letters, and they look thinner than light ones.
        static void Dark(Chip chip, bool dark)
        {
            chip.Word.GetComponent<Shadow>().enabled = !dark;
            chip.Word.fontStyle = dark ? FontStyle.Bold : FontStyle.Normal;
        }

        // Leaves out states too short to read.
        void Follow(BladeState state)
        {
            since = state == seen ? since + Time.deltaTime : 0;
            seen = state;
            if (since >= Settle) shown = state;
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
