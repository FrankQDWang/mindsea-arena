using System;
using System.Collections.Generic;
using System.IO;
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
        public BattleCamera view;
        public BattleHud hud;
        public PilotView[] pilots = new PilotView[2];
        public WeaponView lightSword, heavySword;
        public GameObject sparks, spellBody, spellCast, spellBurst, talismanTrigger;
        public string playerLoadout = "初试";
        public string agentLoadout = "听风";
        public bool watch;
        public float startDistance = 12;
        public Color[] robes = { new Color(0.09f, 0.27f, 0.33f), new Color(0.36f, 0.08f, 0.07f) };
        public Color[] qiColors = { new Color(0.15f, 0.8f, 1f), new Color(1f, 0.38f, 0.1f) };

        public Arena World { get; private set; }

        public int TalismanCount(int side) => loadouts[side].Talismans.Length;

        readonly Loadout[] loadouts = new Loadout[2];
        readonly IPilotControl[] control = new IPilotControl[2];
        readonly InputFrame[] input = new InputFrame[2];
        readonly bool[] wasHeld = new bool[2];
        readonly List<WeaponView> weapons = new List<WeaponView>();
        readonly GameObject[] spells = new GameObject[2];
        readonly int[,] talismansUsed = new int[2, 2];
        PlayerControl player;
        Vector3[] previous;
        float pending;
        bool over;

        public static string LoadoutRoot => Path.Combine(Application.streamingAssetsPath, "Loadouts");

        public static Loadout Load(string name)
        {
            return Loadout.FromFiles(name, Directory.GetFiles(Path.Combine(LoadoutRoot, name))
                .Select(f => new KeyValuePair<string, string>(Path.GetFileName(f), File.ReadAllText(f))));
        }

        void Start() { Restart(); }

        public void Restart()
        {
            try
            {
                loadouts[0] = Load(playerLoadout);
                loadouts[1] = Load(agentLoadout);
                World = new Arena(Laws.Draft02, loadouts[0], loadouts[1]);
            }
            catch (Exception e) when (e is FormatException || e is IOException)
            {
                World = null;
                hud.Message("功法无法使用", e.Message);
                return;
            }
            Spawn.Place(World, startDistance);
            player = watch ? null : new PlayerControl(view);
            control[0] = watch ? new AgentControl() : player;
            control[1] = new AgentControl();
            wasHeld[0] = wasHeld[1] = false;
            pending = 0;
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
                    w.Restart(qiColors[i % 2]);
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
            hud.Begin(this);
            view.MouseCaptured = false;
            if (!watch) hud.Message("识海", "点击鼠标开始");
        }

        void Update()
        {
            HandleKeys();
            if (World == null) return;
            player?.Poll(World.WeaponSlots);

            // The player's battle runs only while the mouse is captured, so Esc or leaving the window pauses it.
            if (watch || view.MouseCaptured) pending += Mathf.Min(Time.deltaTime, 0.1f);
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
            if (!watch && !over && World != null)
            {
                bool playing = view.MouseCaptured;
                if (playing && keys.escapeKey.wasPressedThisFrame) view.MouseCaptured = false;
                else if (!playing && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) view.MouseCaptured = true;
                if (view.MouseCaptured) hud.Message("", "");
                else if (World.Tick > 0) hud.Message("暂停", "点击鼠标继续");
            }
            if (keys.qKey.wasPressedThisFrame) view.Locked = !view.Locked;
            if (keys.rKey.wasPressedThisFrame) Restart();
            if (keys.tabKey.wasPressedThisFrame) { watch = !watch; Restart(); }
            if (keys.zKey.wasPressedThisFrame) { playerLoadout = Next(playerLoadout); Restart(); }
            if (keys.xKey.wasPressedThisFrame) { agentLoadout = Next(agentLoadout); Restart(); }
        }

        static string Next(string loadout)
        {
            string[] all = Directory.GetDirectories(LoadoutRoot).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            return all[(Array.IndexOf(all, loadout) + 1) % all.Length];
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

            for (int i = 0; i < World.ImpactCount; i++)
            {
                Impact hit = World.Impacts[i];
                bool pilotContact = hit.Body < 2;
                if (pilotContact && hit.Damage > 0) pilots[hit.Body].Hit();
                if (hit.Speed > 3 && (!pilotContact || hit.Damage > 0))
                    Effects.Burst(sparks, hit.Point.ToUnity(), hit.Normal.ToUnity(), qiColors[pilotContact ? hit.Other % 2 : hit.Body % 2]);
            }
            for (int i = 0; i < World.EventCount; i++) Show(World.Events[i]);
            if (World.Finished) Finish();
        }

        void Show(WorldEvent e)
        {
            Vector3 at = e.Point.ToUnity(), direction = e.Direction.ToUnity();
            switch (e.Kind)
            {
                case EventKind.Cast:
                    previous[e.Body] = at;
                    pilots[e.Side].Cast();
                    Effects.Burst(spellCast, at, direction, qiColors[e.Side]);
                    break;
                case EventKind.Burst:
                    Effects.Burst(spellBurst, at, direction, qiColors[e.Side]);
                    break;
                case EventKind.Talisman:
                    talismansUsed[e.Side, e.Index]++;
                    Effects.Burst(talismanTrigger, at, direction, qiColors[e.Side]);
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
                spells[side] = Instantiate(spellBody, at[index], Quaternion.identity, transform);
                spells[side].transform.localScale = Vector3.one * body.Radius;
                Effects.Tint(spells[side], qiColors[side]);
            }
            spells[side].transform.position = at[index];
        }

        void Finish()
        {
            over = true;
            view.MouseCaptured = false;
            float a = World.HP[0], b = World.HP[1];
            if (a <= 0) pilots[0].Defeat();
            if (b <= 0) pilots[1].Defeat();
            string title = Mathf.Abs(a - b) <= 0.01f ? "平局" : watch ? (a > b ? playerLoadout : agentLoadout) + " 胜" : a > b ? "胜" : "败";
            hud.Message(title, "R 再来一场    Tab 切换亲自上场 / 观战");
        }

        void Draw(float t)
        {
            var at = new Vector3[World.B.Length];
            for (int i = 0; i < at.Length; i++) if (World.B[i] != null) at[i] = Vector3.Lerp(previous[i], World.B[i].P.ToUnity(), t);
            for (int side = 0; side < 2; side++)
            {
                Body b = World.B[side];
                Vector3 facing = side == 0 && player != null ? input[0].Aim.ToUnity() : at[1 - side] - at[side];
                pilots[side].Show(at[side], b.Radius + b.HalfHeight, b.Velocity.ToUnity(), facing);
            }
            for (int side = 0; side < 2; side++) DrawSpell(side, at);
            for (int i = 2; i < weapons.Count; i++)
                if (weapons[i]) weapons[i].Show(at[i], World.B[i].Velocity.ToUnity(), World.B[i % 2].Velocity.ToUnity(), input[i % 2].Aim.ToUnity());
            if (watch) view.Watch(at[0], at[1], World.Tick == 0); else view.Follow(at[0], at[1], World.Laws.Pillars);
            hud.Show(World, talismansUsed);
        }
    }
}
