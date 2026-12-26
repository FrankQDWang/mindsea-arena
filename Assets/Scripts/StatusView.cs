using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>
    /// What stays on the screen during a fight: the life of both, the person's qi and spell, and who is
    /// winning by the vein. Everything else appears only at the moment it matters.
    /// </summary>
    public sealed class StatusView
    {
        const float Urgent = BattleHud.VeinUrgent, LastSeconds = 30;
        /// <summary>The part of the qi below which it is shown to run out.</summary>
        public const float LittleQi = 0.25f;
        static readonly Vector2 Top = new Vector2(0.5f, 1), Bottom = new Vector2(0.5f, 0), Middle = new Vector2(0.5f, 0.5f);
        static readonly Color Blood = new Color(0.74f, 0.20f, 0.16f), Lost = new Color(0.93f, 0.80f, 0.62f), Breath = new Color(0.36f, 0.80f, 0.88f);

        readonly Image[] life = new Image[2], wound = new Image[2], share = new Image[2];
        readonly Text[] names = new Text[2];
        readonly Image qi, spell, spellBack, holder;
        readonly Text spellKey, clock, warning;
        readonly Image warned;
        readonly Image[] hands = new Image[2];
        readonly Text[] handKeys = new Text[2];
        readonly GameObject vein;
        readonly float[] behind = { 1, 1 };
        float refused, strained;
        Image named;
        bool own, two, training, guards;
        const float Slow = 1.5f;        // seconds over which the use of qi is evened out
        const float Soon = 30;          // seconds: a guard that lasts longer needs no number
        const float Empty = 0.05f;      // share of all qi below which the guard is about to fail
        float qiWas, use, guarded, told;

        public StatusView(Transform parent)
        {
            for (int side = 0; side < 2; side++)
            {
                Vector2 end = side == 0 ? Bottom : Top;
                Vector2 at = side == 0 ? new Vector2(0, 50) : new Vector2(0, -62);
                var size = new Vector2(side == 0 ? 460 : 620, side == 0 ? 14 : 11);
                life[side] = Ui.Bar(parent, end, at, size, Blood, 0);
                wound[side] = Ui.Fill(life[side].transform.parent, size - new Vector2(4, 4), Lost);
                life[side].transform.SetAsLastSibling();
                if (side == 1) named = Ui.Shade(parent, end, new Vector2(0, -24), new Vector2(240, 54));      // or it is lost against the sun
                names[side] = Ui.Label(parent, end, side == 0 ? new Vector2(0, 66) : new Vector2(0, -24), new Vector2(620, 34), 22, TextAnchor.MiddleCenter);
            }
            qi = Ui.Bar(parent, Bottom, new Vector2(0, 35), new Vector2(460, 12), Breath, 0);
            spellBack = Ui.Disc(parent, Bottom, new Vector2(276, 26), 52, new Color(0.05f, 0.07f, 0.09f, 0.65f));
            spell = Ui.Disc(spellBack.transform, Middle, Vector2.zero, 46, Breath);
            spell.type = Image.Type.Filled;
            spell.fillMethod = Image.FillMethod.Radial360;
            spell.fillOrigin = (int)Image.Origin360.Top;
            spellKey = Ui.Label(spellBack.transform, Middle, new Vector2(0, 1), new Vector2(52, 52), 24, TextAnchor.MiddleCenter);
            spellKey.text = "E";
            for (int i = 0; i < 2; i++)
            {
                hands[i] = Ui.Disc(parent, Bottom, new Vector2(-316 + 48 * i, 32), 40, Color.white);
                handKeys[i] = Ui.Label(hands[i].transform, Middle, new Vector2(0, 1), new Vector2(40, 40), 21, TextAnchor.MiddleCenter);
                handKeys[i].text = (i + 1).ToString();
            }
            vein = Ui.Place<RectTransform>(parent, Top, new Vector2(0, -88), new Vector2(340, 20)).gameObject;
            for (int side = 0; side < 2; side++) share[side] = Ui.Bar(vein.transform, new Vector2(side, 0.5f), Vector2.zero, new Vector2(154, 8), Color.white, 1 - side);
            Image edge = Ui.Box(vein.transform, Middle, Vector2.zero, new Vector2(18, 18), new Color(0.05f, 0.07f, 0.09f, 0.8f));
            edge.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            holder = Ui.Box(edge.transform, Middle, Vector2.zero, new Vector2(12, 12), Color.white);
            warned = Ui.Shade(parent, Top, new Vector2(0, -98), new Vector2(400, 58));
            warned.enabled = false;
            warning = Ui.Label(parent, Top, new Vector2(0, -108), new Vector2(900, 38), 24, TextAnchor.MiddleCenter);
            clock = Ui.Label(parent, Top, new Vector2(400, -44), new Vector2(120, 44), 32, TextAnchor.MiddleCenter);
        }

        /// <param name="own">The person plays side 0.</param>
        public void Begin(Battle battle, bool own)
        {
            this.own = own;
            training = battle.Shown.Training;
            names[0].text = own ? "" : battle.NameOf(0);
            names[1].text = battle.NameOf(1);
            named.enabled = names[1].text != "";
            guards = own && KeyGuide.Guards(battle.Shown.builds[0]);
            qiWas = use = guarded = told = 0;
            vein.SetActive(false);
            for (int i = 0; i < 2; i++) hands[i].enabled = handKeys[i].enabled = false;
            refused = strained = 0;
            two = own && KeyGuide.KeyWeapons(battle.Shown.builds[0]) > 1;
        }

        /// <summary>The spell key was pressed in vain.</summary>
        public void Refuse() => refused = 0.5f;

        /// <summary>The sword wants more qi than there is.</summary>
        public void Strain() => strained = 0.3f;

        public void Show(Arena world, Color[] colors, int focus, bool ended)
        {
            float passed = Time.deltaTime, beat = 0.6f + 0.4f * Mathf.Sin(Time.time * 9);
            for (int side = 0; side < 2; side++)
            {
                float left = world.HP[side] / world.Laws.Life;
                // What was just lost stays for a moment, so that a hit can be read off without a number.
                behind[side] = world.Tick == 0 ? left : Mathf.Max(left, behind[side] - passed * 0.25f);
                life[side].fillAmount = left;
                wound[side].fillAmount = behind[side];
            }
            strained -= passed;
            qi.fillAmount = world.Qi[0] / world.Laws.Qi;
            Color calm = Color.Lerp(Ui.Warning, Breath, Mathf.InverseLerp(LittleQi - 0.03f, LittleQi + 0.03f, qi.fillAmount));
            qi.color = strained > 0 ? Color.Lerp(Breath, Ui.Warning, beat) : calm;
            ShowSpell(world, passed);
            for (int i = 0; i < 2; i++)
            {
                hands[i].enabled = handKeys[i].enabled = two;
                bool on = i + 1 == focus;
                hands[i].color = on ? Ui.Own : new Color(0.05f, 0.07f, 0.09f, 0.6f);
                handKeys[i].color = on ? Ui.OnOwn : Ui.Faint;
                handKeys[i].GetComponent<Shadow>().enabled = !on;
            }
            ShowVein(world, colors, beat, ended);
            float seconds = (world.Laws.MatchTicks - world.Tick) * Arena.Dt;
            clock.text = seconds <= LastSeconds && !ended ? Mathf.CeilToInt(Mathf.Max(0, seconds - 0.01f)).ToString() : "";
        }

        /// <summary>Says above the bars that the guard is up and, when qi runs out under it, for how long it still holds.</summary>
        /// <param name="key">Whether the second key is on.</param>
        public void Guard(Arena world, bool key)
        {
            if (!guards) return;
            float now = world.Qi[0], passed = Time.deltaTime;
            if (!key || passed <= 0) { if (!key) { names[0].text = ""; guarded = use = 0; } qiWas = now; return; }
            if (guarded <= 0) qiWas = now;
            use = Mathf.Lerp(use, (qiWas - now) / passed, 1 - Mathf.Exp(-passed / Slow));
            qiWas = now;
            guarded += passed;
            if (now < world.Laws.Qi * Empty)
            {
                names[0].text = "灵力见底，快护不住了";
                names[0].color = Ui.Warning;
                told = 0.5f;
                return;
            }
            if (guarded > 0.05f && names[0].text == "")
            {
                names[0].text = "护身中";
                names[0].color = Ui.Paper;
            }
            // A number that jumps about says nothing, so it is written anew only now and then, and never at once.
            if (guarded < Slow || (told -= passed) > 0) return;
            told = 0.5f;
            float left = use > 1 ? now / use : float.PositiveInfinity;
            names[0].text = left < Soon ? "护身中，灵力还能撑约 " + Mathf.Max(1, Mathf.RoundToInt(left)) + " 秒" : "护身中";
            names[0].color = left < 6 ? Ui.Warning : Ui.Paper;
        }

        void ShowSpell(Arena world, float passed)
        {
            bool field = world.HasField(0), any = field || world.SpellIndex(0) >= 0;
            spellBack.gameObject.SetActive(any);
            if (!any) return;
            refused -= passed;
            bool flying = Readings.SpellOut(world, 0), ready = Readings.SpellWait(world, 0) == null;
            float wait = field ? (world.FieldReadyAt[0] - world.Tick) / ((world.Laws.FieldGap - world.Laws.FieldForm - world.Laws.FieldLife) / Arena.Dt) : (world.SpellReadyAt[0] - world.Tick) / (world.Laws.SpellGap / Arena.Dt);
            // While a field is up the disc empties with it.
            spell.fillAmount = flying ? field ? Readings.FieldLeft(world, 0) : 0 : 1 - Mathf.Clamp01(wait);
            spell.color = refused > 0 ? Ui.Warning : ready || flying ? Breath : new Color(0.36f, 0.50f, 0.54f, 0.8f);
            spellKey.color = ready ? Ui.OnOwn : Ui.Faint;
            spellKey.GetComponent<Shadow>().enabled = !ready;
            spellBack.rectTransform.anchoredPosition = new Vector2(276 + (refused > 0 ? 5 * Mathf.Sin(refused * 60) : 0), 26);
        }

        void ShowVein(Arena world, Color[] colors, float beat, bool ended)
        {
            bool matters = world.Laws.VeinTicks > 0 && (world.VeinHolder >= 0 || world.VeinHeld[0] + world.VeinHeld[1] > 0);
            vein.SetActive(matters);
            warning.text = "";
            warned.enabled = false;
            if (!matters) return;
            holder.color = world.VeinHolder < 0 ? new Color(0.75f, 0.77f, 0.75f, 0.9f) : colors[world.VeinHolder];
            for (int side = 0; side < 2; side++)
            {
                float part = VeinView.Share(world, side);
                share[side].fillAmount = part;
                share[side].color = part >= Urgent ? colors[side] * new Color(1, 1, 1, beat) : colors[side];
                // What will lose the fight is said from the start, what will win it once it is near.
                if (part < Urgent && !(own && side == 1 && !training) || world.VeinHolder != side || ended) continue;
                int left = Mathf.CeilToInt((1 - part) * world.Laws.VeinTicks * Arena.Dt);
                warning.text = (own ? side == 0 ? "你" : "对手" : names[side].text) + "再占 " + left + " 秒就赢";
                warned.enabled = true;
                warning.color = side == 0 || part < Urgent ? Ui.Paper : Ui.Warning;
            }
        }
    }
}
