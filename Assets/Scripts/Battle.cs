using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mindsea.Game
{
    /// <summary>
    /// Runs one battle: steps the rules engine at its own fixed rate and draws the state in between.
    /// The engine alone decides movement, contact, qi and damage.
    /// </summary>
    public sealed class Battle : MonoBehaviour
    {
        const string SavedMatch = "match";
        const float ReadySeconds = 1.2f;        // a breath between the start and the first strike
        const float PreviewDistance = 4.5f;     // close enough to fit between the panels of the setup screen
        const float HealAfter = 2.5f;           // training only: seconds without a hit until life is full again

        public BattleCamera view;
        public BattleHud hud;
        public PilotView[] pilots = new PilotView[2];
        public WeaponView lightSword, heavySword;
        public GameObject sparks, spellBody, spellCast, spellBurst, talismanTrigger;
        public Match match = new Match();
        public float startDistance = 12;
        public Color[] robes = { new Color(0.09f, 0.27f, 0.33f), new Color(0.36f, 0.08f, 0.07f) };
        public Color[] qiColors = { new Color(0.15f, 0.8f, 1f), new Color(1f, 0.38f, 0.1f) };

        public Arena World { get; private set; }

        public int TalismanCount(int side) => loadouts[side].Talismans.Length;
        bool Playing => player != null;

        readonly Loadout[] loadouts = new Loadout[2];
        readonly IPilotControl[] control = new IPilotControl[2];
        readonly InputFrame[] input = new InputFrame[2];
        readonly bool[] wasHeld = new bool[2];
        readonly List<WeaponView> weapons = new List<WeaponView>();
        readonly GameObject[] spells = new GameObject[2];
        readonly int[,] talismansUsed = new int[2, 2];
        PlayerControl player;
        Vector3[] previous;
        SetupScreen setup;
        float pending, ready;
        float lastHit, roundDamage, sinceHit;
        bool over;

        void Start()
        {
            string saved = PlayerPrefs.GetString(SavedMatch);
            if (saved != "") JsonUtility.FromJsonOverwrite(saved, match);
            setup = new GameObject("Setup").AddComponent<SetupScreen>();
            setup.Build(this);
            Choose();
        }

        /// <summary>Back to the screen where both sides are put together.</summary>
        public void Choose()
        {
            view.MouseCaptured = false;
            hud.gameObject.SetActive(false);
            setup.Show();
        }

        /// <summary>Shows the chosen weapons beside both pilots, standing still.</summary>
        public void Preview()
        {
            if (match.builds.All(b => b.Problem(Laws.Draft02) == null)) Restart();
        }

        public void Begin()
        {
            if (match.builds.Any(b => b.Problem(Laws.Draft02) != null)) return;
            PlayerPrefs.SetString(SavedMatch, JsonUtility.ToJson(match));
            setup.Hide();
            hud.gameObject.SetActive(true);
            Restart();
            hud.Begin(this);
            hud.Message("准备", "");
            ready = ReadySeconds;
            view.MouseCaptured = Playing;
        }

        void Restart()
        {
            loadouts[0] = match.builds[0].ToLoadout();
            loadouts[1] = match.opponent == Opponent.Agent ? match.builds[1].ToLoadout()
                : match.opponent == Opponent.Partner ? match.builds[1].ToHarmless() : new Loadout("木桩", new Weapon[0]);
            World = new Arena(Feel.Apply(match.feel), loadouts[0], loadouts[1]);
            Spawn.Place(World, setup.Open ? PreviewDistance : startDistance);
            player = match.playing ? new PlayerControl(view) : null;
            control[0] = match.playing ? (IPilotControl)player : new AgentControl(AgentControl.Levels.Length - 1);
            control[1] = match.Training ? (IPilotControl)new IdleControl() : new AgentControl(match.level);
            input[0] = input[1] = default;
            wasHeld[0] = wasHeld[1] = false;
            pending = 0;
            lastHit = roundDamage = sinceHit = 0;
            over = false;

            foreach (WeaponView w in weapons) if (w) Destroy(w.gameObject);
            weapons.Clear();
            for (int i = 0; i < 2 + 2 * World.WeaponSlots; i++)
            {
                WeaponView w = null;
                if (i >= 2 && World.B[i] != null)
                {
                    w = Instantiate(World.B[i].Material == Mindsea.Material.HeavySword ? heavySword : lightSword, World.B[i].P.ToUnity(), Quaternion.identity, transform);
                    w.gameObject.SetActive(true);
                    string kind = World.B[i].Material.Id;
                    w.Restart(qiColors[i % 2], Effects.Look(kind, match.builds[i % 2].WeaponLook(i / 2), null));
                }
                weapons.Add(w);
            }
            for (int side = 0; side < 2; side++)
            {
                pilots[side].Restart(robes[side]);
                if (spells[side]) Destroy(spells[side]);
                spells[side] = null;
            }
            Array.Clear(talismansUsed, 0, talismansUsed.Length);
            previous = World.B.Select(b => b == null ? Vector3.zero : b.P.ToUnity()).ToArray();
            view.Face((World.B[1].P - World.B[0].P).ToUnity());
        }

        void Update()
        {
            if (!setup.Open) HandleKeys();
            if (setup.Open)
            {
                if (World != null) Draw(1);
                return;
            }
            player?.Poll(World.WeaponSlots);

            // The player's battle runs only while the mouse is captured, so Esc or leaving the window pauses it.
            float passed = !Playing || view.MouseCaptured ? Mathf.Min(Time.deltaTime, 0.1f) : 0;
            if (ready > 0)
            {
                ready -= passed;
                if (ready <= 0) hud.Message("", "");
            }
            else pending += passed;
            while (pending >= Arena.Dt)
            {
                pending -= Arena.Dt;
                if (over) continue;
                Advance();
            }
            Draw(over ? 1 : pending / Arena.Dt);
        }

        void HandleKeys()
        {
            Keyboard keys = Keyboard.current;
            if (keys == null) return;
            if (Playing && !over)
            {
                bool playing = view.MouseCaptured;
                if (playing && keys.escapeKey.wasPressedThisFrame) view.MouseCaptured = false;
                else if (!playing && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) view.MouseCaptured = true;
                if (!view.MouseCaptured) hud.Message("暂停", "点击鼠标继续    Tab 换配置");
                else if (!playing) hud.Message(ready > 0 ? "准备" : "", "");
            }
            if (keys.qKey.wasPressedThisFrame) view.Locked = !view.Locked;
            if (keys.rKey.wasPressedThisFrame) Begin();
            if (keys.tabKey.wasPressedThisFrame) Choose();
        }

        void Advance()
        {
            for (int i = 0; i < World.B.Length; i++) if (World.B[i] != null) previous[i] = World.B[i].P.ToUnity();
            for (int side = 0; side < 2; side++)
            {
                input[side] = control[side].Read(World, side);
                if (input[side].Held && !wasHeld[side]) pilots[side].Cast();
                wasHeld[side] = input[side].Held;
            }
            World.Step(input[0], input[1]);
            float hurt = 0;

            for (int i = 0; i < World.ImpactCount; i++)
            {
                Impact hit = World.Impacts[i];
                bool pilotContact = hit.Body < 2;
                if (pilotContact && hit.Damage > 0) pilots[hit.Body].Hit();
                if (hit.Body == 1 && hit.Damage >= 0.5f) hurt += hit.Damage;
                if (hit.Speed > 3 && (!pilotContact || hit.Damage > 0))
                    Effects.Burst(sparks, hit.Point.ToUnity(), hit.Normal.ToUnity(), qiColors[pilotContact ? hit.Other % 2 : hit.Body % 2]);
            }
            for (int i = 0; i < World.EventCount; i++) Show(World.Events[i]);
            if (match.Training) Train(hurt);
            else if (World.Finished) Finish();
        }

        // Training has no loser: life fills up again after a pause, and it starts over when the time is up.
        void Train(float hurt)
        {
            sinceHit += Arena.Dt;
            if (hurt > 0)
            {
                if (sinceHit > HealAfter) roundDamage = 0;
                lastHit = hurt;
                roundDamage += hurt;
                sinceHit = 0;
                hud.Training(lastHit, roundDamage);
            }
            for (int side = 0; side < 2; side++)
                if (sinceHit > HealAfter || World.HP[side] <= 0) World.HP[side] = World.Laws.Life;
            if (World.Finished) Begin();
        }

        void Show(WorldEvent e)
        {
            Vector3 at = e.Point.ToUnity(), direction = e.Direction.ToUnity();
            switch (e.Kind)
            {
                case EventKind.Cast:
                    previous[e.Body] = at;
                    pilots[e.Side].Cast("Spell");
                    Effects.Burst(Effects.Look("spell-cast", match.builds[e.Side].SpellLook, spellCast), at, direction, qiColors[e.Side]);
                    break;
                case EventKind.Burst:
                    Effects.Burst(Effects.Look("spell-burst", match.builds[e.Side].SpellLook, spellBurst), at, direction, qiColors[e.Side]);
                    break;
                case EventKind.Talisman:
                    talismansUsed[e.Side, e.Index]++;
                    pilots[e.Side].Cast("Talisman");
                    Effects.Burst(Effects.Look("talisman", match.builds[e.Side].TalismanLook(e.Index), talismanTrigger), at, direction, qiColors[e.Side]);
                    break;
            }
        }

        // The spell's body in the world comes and goes, and its picture with it.
        void DrawSpell(int side, Vector3[] at)
        {
            int index = World.SpellIndex(side);
            Body body = index < 0 ? null : World.B[index];
            if (body == null)
            {
                if (spells[side]) Destroy(spells[side]);
                spells[side] = null;
                return;
            }
            if (!spells[side])
            {
                spells[side] = Instantiate(Effects.Look("spell-body", match.builds[side].SpellLook, spellBody), at[index], Quaternion.identity, transform);
                spells[side].transform.localScale = Vector3.one * body.Radius;
                Effects.Tint(spells[side], qiColors[side]);
            }
            spells[side].transform.position = at[index];
            if (body.Velocity.Length() > 1) spells[side].transform.rotation = Quaternion.LookRotation(body.Velocity.ToUnity());
        }

        void Finish()
        {
            over = true;
            view.MouseCaptured = false;
            float a = World.HP[0], b = World.HP[1];
            if (a <= 0) pilots[0].Defeat();
            if (b <= 0) pilots[1].Defeat();
            string title = Mathf.Abs(a - b) <= 0.01f ? "平局" : !Playing ? match.builds[a > b ? 0 : 1].Name + " 胜" : a > b ? "胜" : "败";
            hud.Message(title, "R 再来一场    Tab 换配置");
        }

        void Draw(float t)
        {
            var at = new Vector3[World.B.Length];
            for (int i = 0; i < at.Length; i++) if (World.B[i] != null) at[i] = Vector3.Lerp(previous[i], World.B[i].P.ToUnity(), t);
            for (int side = 0; side < 2; side++)
            {
                Body b = World.B[side];
                Vector3 facing = side == 0 && Playing && !setup.Open ? input[0].Aim.ToUnity() : at[1 - side] - at[side];
                pilots[side].Show(at[side], b.Radius + b.HalfHeight, b.Velocity.ToUnity(), facing);
            }
            for (int side = 0; side < 2; side++) DrawSpell(side, at);
            for (int i = 2; i < weapons.Count; i++)
                if (weapons[i]) weapons[i].Show(at[i], World.B[i].Velocity.ToUnity(), World.B[i % 2].Velocity.ToUnity(), input[i % 2].Aim.ToUnity());
            if (setup.Open || !Playing) view.Watch(at[0], at[1], World.Tick == 0); else view.Follow(at[0], at[1], World.Laws.Pillars);
            if (!setup.Open) hud.Show(World, talismansUsed);
        }
    }
}
