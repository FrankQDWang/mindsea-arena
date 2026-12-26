using System;
using System.Collections.Generic;
using System.Linq;

namespace Mindsea.Game
{
    /// <summary>What one pilot carries into battle, as chosen before the fight. Slots may be empty.</summary>
    [Serializable]
    public sealed class Build
    {
        public const int Slots = 6;
        public static readonly string[] SlotNames = { "兵器一", "兵器二", "功法", "法术", "符一", "符二" };
        public static PartKind KindOf(int slot) => slot < 2 ? PartKind.Weapon : slot == 2 ? PartKind.Body : slot == 3 ? PartKind.Spell : PartKind.Talisman;
        /// <summary>A field takes the place of a spell, since one key casts either.</summary>
        public static bool Fits(int slot, PartKind kind) => kind == KindOf(slot) || slot == 3 && kind == PartKind.Field;

        public string[] parts = new string[Slots];
        public int[] targets = new int[2];      // what each talisman is bound to: Self, Spell, or weapon 1 or 2

        public Part this[int slot] => Library.Find(parts[slot]);

        public void Use(Kit kit)
        {
            Part[] weapons = kit.Parts.Where(p => p.Kind == PartKind.Weapon).ToArray(), talismans = kit.Parts.Where(p => p.Kind == PartKind.Talisman).ToArray();
            for (int i = 0; i < 2; i++)
            {
                Set(i, i < weapons.Length ? weapons[i] : null);
                Set(4 + i, i < talismans.Length ? talismans[i] : null);
            }
            Set(2, kit.Parts.Find(p => p.Kind == PartKind.Body));
            Set(3, kit.Parts.Find(p => p.Kind == PartKind.Field) ?? kit.Parts.Find(p => p.Kind == PartKind.Spell));
        }

        public void Set(int slot, Part part)
        {
            parts[slot] = part?.Id;
            if (slot >= 4) targets[slot - 4] = part?.Target ?? Talisman.Self;
        }

        /// <summary>The next thing in this build that a talisman could be bound to.</summary>
        public void Retarget(int talisman)
        {
            int[] order = { Talisman.Self, 1, 2, Talisman.Spell };
            int at = Array.IndexOf(order, targets[talisman]);
            do at = (at + 1) % order.Length; while (!Exists(order[at]) || Taken(order[at], 1 - talisman));
            targets[talisman] = order[at];
        }

        // A weapon carries one talisman. Two may go on the pilot, and two on the spell.
        bool Taken(int target, int other) => target > 0 && Laws.Draft02.OneTalismanPerWeapon && this[4 + other] != null && targets[other] == target;

        bool Exists(int target) => target == Talisman.Self || (target == Talisman.Spell ? this[3]?.Kind == PartKind.Spell : target <= 2 && this[target - 1] != null);

        public static string TargetName(int target) => target == Talisman.Self ? "自己" : target == Talisman.Spell ? "灵团" : target == 1 ? "兵器一" : "兵器二";

        public int Sense => Enumerable.Range(0, Slots).Sum(i => this[i]?.Cost ?? 0);

        public string Name
        {
            get
            {
                Part[] chosen = Enumerable.Range(0, Slots).Select(i => this[i]).Where(p => p != null).ToArray();
                return chosen.Length == 0 ? "空手" : Whole?.Name ?? "自配";
            }
        }

        /// <summary>The kit that this build is, part for part, or null when it is mixed.</summary>
        public Kit Whole
        {
            get
            {
                Part first = Enumerable.Range(0, Slots).Select(i => this[i]).FirstOrDefault(p => p != null);
                if (first == null) return null;
                Kit kit = Library.FindKit(first.Source);
                var whole = new Build();
                whole.Use(kit);
                return whole.parts.Select(p => p ?? "").SequenceEqual(parts.Select(p => p ?? "")) && whole.targets.SequenceEqual(targets) ? kit : null;
            }
        }

        /// <summary>Why this build cannot fight, or null.</summary>
        public string Problem(Laws laws)
        {
            for (int i = 0; i < Slots; i++)
            {
                Part part = this[i];
                if (part?.Error != null) return SlotNames[i] + "：" + part.Error;
                if (i >= 4 && part != null && !Exists(targets[i - 4])) return SlotNames[i] + "贴在" + TargetName(targets[i - 4]) + "上，但那里是空的";
            }
            if (laws.OneTalismanPerWeapon && this[4] != null && this[5] != null && targets[0] > 0 && targets[0] == targets[1])
                return "两张符都贴在" + TargetName(targets[0]) + "上，一件兵器只能贴一张。点其中一张右边的“贴在”改贴别处";
            return Sense > laws.Sense ? "神识不够：需要 " + Sense + "，上限 " + laws.Sense : null;
        }

        /// <summary>The chosen look of the weapon in the engine's slot, counted from 1 after closing up.</summary>
        public string WeaponLook(int slot) => Enumerable.Range(0, 2).Select(i => this[i]).Where(p => p != null).ElementAtOrDefault(slot - 1)?.Look;
        public string SpellLook => this[3]?.Look;
        /// <summary>The look of the talisman with this index among those carried.</summary>
        public string TalismanLook(int index) => Enumerable.Range(4, 2).Select(i => this[i]).Where(p => p != null).ElementAtOrDefault(index)?.Look;

        /// <summary>For the engine, weapon slots must count up from 1, so an empty first slot is closed up.</summary>
        public Loadout ToLoadout()
        {
            var weapons = new List<Weapon>();
            var slotOf = new int[3];
            for (int i = 0; i < 2; i++)
            {
                if (this[i] == null) continue;
                weapons.Add(new Weapon(Mindsea.Material.Find(this[i].Material), this[i].Text));
                slotOf[i + 1] = weapons.Count;
            }
            var talismans = new List<Talisman>();
            for (int i = 0; i < 2; i++)
                if (this[4 + i] != null) talismans.Add(new Talisman(targets[i] > 0 ? slotOf[targets[i]] : targets[i], this[4 + i].Text));
            bool field = this[3]?.Kind == PartKind.Field;
            return new Loadout(Name, weapons.ToArray(), this[2]?.Text, field ? null : this[3]?.Text, talismans.ToArray(), field ? this[3].Text : null, this[3]?.File == Part.FieldOnSelf);
        }

        /// <summary>Only what it takes to dodge: for a sparring partner that never hits back.</summary>
        public Loadout ToHarmless()
        {
            var charms = new List<Talisman>();
            for (int i = 0; i < 2; i++)
                if (this[4 + i] != null && targets[i] == Talisman.Self) charms.Add(new Talisman(Talisman.Self, this[4 + i].Text));
            return new Loadout(Name, new Weapon[0], this[2]?.Text, null, charms.ToArray());
        }
    }

    /// <summary>Somebody to choose before a fight. Everybody fights alike, they only look different.</summary>
    [Serializable]
    public sealed class Person
    {
        public string id, name;
        public PilotView view;
    }

    public enum Opponent { Agent, Partner, Dummy }

    /// <summary>Every choice made before a fight. Kept between sessions.</summary>
    [Serializable]
    public sealed class Match
    {
        public Build[] builds = { new Build(), new Build() };
        public bool playing = true;     // the person plays side 0; otherwise an agent does
        public Opponent opponent;
        public bool[] guest = new bool[2];  // an agent of the person's own plays this side, where an agent plays at all
        public string[] people = new string[0];     // who stands on each side. Only looks: it changes nothing in the fight
        public int level = 0;
        public int feel = 1;

        /// <summary>Whether the person's own agent is to play this side.</summary>
        public bool Guest(int side) => guest[side] && (side == 0 ? !playing : opponent == Opponent.Agent);

        public bool Training => opponent != Opponent.Agent;
    }

    /// <summary>
    /// Movement variants to compare in play. All reach the engine's top speed; they differ in how fast a
    /// pilot starts and stops. Index 1 is the engine's own setting.
    /// </summary>
    public static class Feel
    {
        public static readonly string[] Names = { "飘逸", "标准", "利落" };
        static readonly float[] Scale = { 0.7f, 1, 1.8f };
        static readonly float acceleration = Laws.Draft02.PilotAcceleration, drag = Laws.Draft02.PilotDrag;
        static readonly string version = Laws.Draft02.Version;

        public static Laws Apply(int feel)
        {
            Laws laws = Laws.Draft02;
            laws.PilotAcceleration = acceleration * Scale[feel];
            laws.PilotDrag = drag * Scale[feel];
            laws.Version = feel == 1 ? version : version + "+" + Names[feel];
            return laws;
        }
    }
}
