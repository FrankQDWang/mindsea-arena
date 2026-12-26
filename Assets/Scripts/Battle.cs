using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Mindsea.Game
{
    /// <summary>
    /// Runs one battle: steps the rules engine at its own fixed rate and draws the state in between.
    /// The engine alone decides movement, contact, qi and damage.
    /// </summary>
    public sealed class Battle : MonoBehaviour
    {
        const string SavedMatch = "match", NoLine = "no line";
        const float ReadySeconds = 1.2f;        // a breath between the start and the first strike
        const float PreviewDistance = 4.5f;     // close enough to fit between the panels of the setup screen, on 16:9; closer on a less wide screen
        const float HealAfter = 2.5f;           // training only: seconds without a hit until life is full again

        public BattleCamera view;
        public BattleHud hud;
        public VeinView vein;
        public FieldView fields;
        public ThreatView threats;
        public Person[] people;                 // everybody who can be chosen, the first two are the default
        public WeaponView lightSword, heavySword, stone;
        public GameObject sparks, wound, spellBody, spellCast, spellBurst, talismanTrigger, launch;
        public Match match = new Match();       // what the setup screen edits
        public Match Shown { get; private set; }   // what the fight on stage was set up with
        public float startDistance = 12;
        public bool keepRecords = true;
        [NonSerialized] public bool remembersKeys = true;      // which keys the person has learned
        public Color[] robes = { new Color(0.09f, 0.27f, 0.33f), new Color(0.50f, 0.10f, 0.07f) };
        [ColorUsage(false, true)] public Color[] rims = { Color.cyan, Color.red };      // the light from behind a pilot, which tells the sides apart
        public Color[] qiColors = { new Color(0.15f, 0.8f, 1f), new Color(1f, 0.38f, 0.1f) };

        public Arena World { get; private set; }

        public int TalismanCount(int side) => loadouts[side].Talismans.Length;
        public string NameOf(int side) => side == 1 && Trial != null ? "对手" : side == 1 && Shown.opponent == Opponent.Partner ? "陪练" : side == 1 && Drill != null ? "对手，同一套招式" : loadouts[side].Name;
        bool Playing => player != null;
        /// <summary>Shows a saved fight as the person saw it. For filming, to compare what a change of the picture does to a real fight.</summary>
        [NonSerialized] public bool throughEyes;
        /// <summary>The picture is the one of the pilot on side 0.</summary>
        public bool FromBehind => Playing || throughEyes && replay != null;
        /// <summary>A fight that can still be influenced is on stage, though the person may have paused it.</summary>
        public bool Fighting => World != null && !setup.Open && replay == null && !over;
        public bool Over => over;
        public bool Paused => paused;
        public AgentLine Agents { get; private set; }
        /// <summary>The drill on stage, or null for an ordinary fight.</summary>
        public Drill Drill { get; private set; }
        /// <summary>The keys are being learned, one after the other, before the first fight begins.</summary>
        public bool Lesson { get; private set; }
        /// <summary>Sends swords in the lesson, null when the second key of the kit would not stop them.</summary>
        public Sparring Partner { get; private set; }
        const string Learned = "lesson";
        /// <summary>The trial that is under way, or null. Its fights are set up by it alone.</summary>
        public Trial Trial { get; private set; }
        TrialView trialPages;
        BladeSight sight;
        readonly PilotView[] pilots = new PilotView[2];
        readonly Person[] stands = new Person[2];     // who is on the stage
        readonly Loadout[] loadouts = new Loadout[2];
        readonly IPilotControl[] control = new IPilotControl[2];
        readonly InputFrame[] input = new InputFrame[2];
        readonly StrikeWatch strikes = new StrikeWatch();
        readonly MissWatch misses = new MissWatch();
        readonly HomeWatch home = new HomeWatch();
        readonly ChangeWatch change = new ChangeWatch();
        readonly List<WeaponView> weapons = new List<WeaponView>();
        readonly GameObject[] spells = new GameObject[2];
        PlayerControl player;
        Vector3[] previous;
        SetupScreen setup;
        BattleRecord record;
        string replay;          // folder of the saved fight on stage, or null
        BattleReport replayed;
        float pending, ready;
        float lastHit, roundDamage, sinceHit;
        bool over, paused;
        bool lifted;            // drill only: the key was up since the round was set up
        int veinHolder, veinWarned;
        float veinSounded, heldBack, powerless;
        readonly SteeringWatch[] steers = { new SteeringWatch(), new SteeringWatch() };
        readonly bool[] castWas = new bool[2];
        readonly string[] refusals = new string[2];

        void Start()
        {
            string saved = PlayerPrefs.GetString(SavedMatch);
            if (saved != "") JsonUtility.FromJsonOverwrite(saved, match);
            Agents = AgentLine.Open(this);
            setup = new GameObject("Setup").AddComponent<SetupScreen>();
            setup.Build(this);
            trialPages = new GameObject("Trial").AddComponent<TrialView>();
            trialPages.Build(this);
            sight = new GameObject("Sight").AddComponent<BladeSight>();
            sight.Build(threats.arrow);
            Choose();
        }

        /// <summary>Back to the screen where both sides are put together.</summary>
        public void Choose()
        {
            view.MouseCaptured = false;
            Trial?.End(World, record, "中途离开");
            Trial = null;
            Lesson = false;
            trialPages.Hide();
            Drill = null;
            hud.gameObject.SetActive(false);
            setup.Show();
        }

        /// <summary>Shows the chosen weapons beside both pilots, standing still.</summary>
        public void Preview()
        {
            if (match.builds.Any(b => b.Problem(Laws.Draft02) != null)) return;
            replay = null;
            Restart();
        }

        public void Begin()
        {
            if (match.builds.Any(b => b.Problem(Laws.Draft02) != null)) return;
            if (keepRecords) PlayerPrefs.SetString(SavedMatch, JsonUtility.ToJson(match));
            replay = null;
            Drill = null;
            Lesson = match.playing && remembersKeys && PlayerPrefs.GetInt(Learned) == 0;
            Enter();
        }

        /// <summary>Goes through the keys of the chosen kit, and on into the fight.</summary>
        public void Learn()
        {
            if (match.builds.Any(b => b.Problem(Laws.Draft02) != null)) return;
            match.playing = true;
            replay = null;
            Drill = null;
            Lesson = true;
            Enter();
        }

        void EndLesson()
        {
            if (remembersKeys) PlayerPrefs.SetInt(Learned, 1);
            Lesson = false;
            Enter();
            hud.Message("开打", "");
        }

        public void OpenTrial()
        {
            Trial = Trial.Open();
            trialPages.Intro(Trial);
        }

        /// <summary>The next fight of the trial. One that did not count is fought again.</summary>
        public void NextRound()
        {
            replay = null;
            Drill = null;
            Trial.Begin(Laws.Draft02);
            trialPages.Hide();
            Enter();
        }

        // A fight of a trial that the person did not see to the end does not count.
        void OnApplicationFocus(bool focused)
        {
            if (focused || Trial == null || !Trial.Running) return;
            over = true;
            view.MouseCaptured = false;
            Trial.End(World, record, "窗口失去焦点");
            hud.Message("", "");
            trialPages.Spoiled();
        }

        /// <summary>Starts a round of the drill, in which only the second key is the person's.</summary>
        public void Practise(int round)
        {
            Lesson = false;
            replay = null;
            float speed = Drill?.Speed ?? Mindsea.Game.Drill.Slow;
            Drill = new Drill(round, KitOf(Mindsea.Game.Drill.Kit).ToLoadout()) { Speed = speed };
            Enter();
        }

        static Build KitOf(string name)
        {
            var build = new Build();
            build.Use(Library.FindKit(name));
            return build;
        }

        public void NextDrill() => Practise(Drill.Last ? 0 : Drill.Round + 1);

        public void ChangeDrillSpeed()
        {
            Drill.Speed = Drill.Speed < 1 ? 1 : Mindsea.Game.Drill.Slow;
            hud.DrillSpeed();
        }

        /// <summary>Shows a saved fight again.</summary>
        public void Replay(string folder, BattleReport report)
        {
            replay = folder;
            Lesson = false;
            replayed = report;
            Drill = null;
            Enter();
        }

        void Enter()
        {
            setup.Hide();
            hud.gameObject.SetActive(true);
            Restart();
            hud.Begin(this);
            ready = ReadySeconds;
            lifted = false;
            Ready();
            view.MouseCaptured = Playing;
            paused = false;
        }

        void Ready()
        {
            if (Drill != null) hud.Message("", "");      // it has a sign of its own
            else hud.Message(replay != null ? "重放" : Lesson ? "先认几个键" : "准备", Trial == null ? "" : Trial.Title(Trial.Now) + (Trial.Now.Part == 0 ? "，按 Esc 能看到有哪些键" : ""));
        }

        /// <summary>The fight stands still while the person reads what the keys do.</summary>
        void Explain()
        {
            hud.Message("", "");
            if (Drill != null)
            {
                hud.DrillGuide(true);
                return;
            }
            if (Trial != null) { Trial.Paused(); trialPages.Pause(); }
            else hud.Guide(Shown.builds[0]);
        }

        /// <summary>Who stands on a side. Fights from before people could be chosen, and unknown names, get the default.</summary>
        public Person Who(Match m, int side) => people.FirstOrDefault(p => side < m.people.Length && p.id == m.people[side]) ?? people[side];

        /// <summary>Puts the next person on a side of the coming fight.</summary>
        public void NextPerson(int side)
        {
            string next = people[(Array.IndexOf(people, Who(match, side)) + 1) % people.Length].id;
            match.people = Enumerable.Range(0, 2).Select(s => s == side ? next : Who(match, s).id).ToArray();
        }

        void Restart()
        {
            bool teaches = false;
            if (replay != null)
            {
                Shown = JsonUtility.FromJson<Match>(JsonUtility.ToJson(replayed.Choices));
                Shown.playing = false;
                for (int side = 0; side < 2; side++) loadouts[side] = BattleRecord.ReadLoadout(replay, side, replayed.Sides[side].Name);
            }
            else if (Drill != null)
            {
                Drill = Drill.Again();
                Shown = new Match { builds = new[] { KitOf(Mindsea.Game.Drill.Kit), KitOf(Mindsea.Game.Drill.Kit) }, people = match.people };
                for (int side = 0; side < 2; side++) loadouts[side] = Shown.builds[side].ToLoadout();
            }
            else if (Trial != null && Trial.Running)
            {
                Shown = new Match { builds = new[] { KitOf(Trial.Mine), KitOf(Trial.Now.Foe) }, people = match.people, playing = true, opponent = Opponent.Agent, level = Trial.Level };
                for (int side = 0; side < 2; side++) loadouts[side] = Shown.builds[side].ToLoadout();
            }
            else if (Lesson && !setup.Open)
            {
                Shown = JsonUtility.FromJson<Match>(JsonUtility.ToJson(match));
                Shown.opponent = Opponent.Partner;
                loadouts[0] = Shown.builds[0].ToLoadout();
                loadouts[1] = Shown.builds[1].ToHarmless();
                teaches = Sparring.Teaches(Feel.Apply(Shown.feel), loadouts[0]);
                if (teaches) loadouts[1] = new Loadout(loadouts[1].Name, new[] { Sparring.Sword });
            }
            else
            {
                Shown = match;
                loadouts[0] = match.builds[0].ToLoadout();
                loadouts[1] = match.opponent == Opponent.Agent ? match.builds[1].ToLoadout()
                    : match.opponent == Opponent.Partner ? match.builds[1].ToHarmless() : new Loadout("木桩", new Weapon[0]);
            }
            World = new Arena(Feel.Apply(Shown.feel), loadouts[0], loadouts[1]);
            bool trial = Trial != null && Trial.Running;
            float distance = Drill?.Distance ?? (replay != null ? replayed.Distance : trial ? Trial.Now.Distance : startDistance);
            bool turned = replay != null ? replayed.Turned : trial && Trial.Now.Place == 1;
            Spawn.Place(World, setup.Open ? PreviewDistance * Mathf.Min(1, Camera.main.aspect * 9 / 16) : distance);
            if (turned) Trial.Turn(World);
            float life = Drill != null ? Mindsea.Game.Drill.Life : replay != null ? replayed.StartLife : 0;
            if (life > 0) World.HP[0] = World.HP[1] = life;
            player = Shown.playing ? new PlayerControl(view, KeyGuide.Weapons(Shown.builds[0]), Drill == null) : null;
            control[0] = Shown.playing ? (IPilotControl)player : new AgentControl(AgentControl.Levels.Length - 1);
            Partner = teaches ? new Sparring(() => player.ChangeDown) : null;
            control[1] = teaches ? Partner : Shown.Training ? (IPilotControl)new IdleControl() : new AgentControl(Shown.level);
            if (Drill != null) Mindsea.Game.Drill.Pilots(() => player.ChangeDown).CopyTo(control, 0);
            Agents.Clear();
            if (!setup.Open && replay == null && Drill == null)
                for (int side = 0; side < 2; side++)
                    if (Shown.Guest(side)) control[side] = Agents.Seated(side, control[side]);
            if (replay != null)
            {
                InputFrame[][] frames = BattleRecord.ReadInputs(replay);
                for (int side = 0; side < 2; side++) control[side] = new ReplayControl(frames[side]);
            }
            input[0] = input[1] = default;
            record = setup.Open || replay != null || Shown.Training ? null : new BattleRecord(World, loadouts, Shown, distance);
            if (record != null) record.Report.Turned = turned;
            if (Drill != null) (record.Report.Sides[0].PlayedBy, record.Report.Sides[1].PlayedBy) = ("人（试炼，只管右键）", "试炼对手");
            strikes.Restart(World);
            misses.Restart();
            home.Restart();
            change.Restart();
            pending = 0;
            lastHit = roundDamage = sinceHit = 0;
            over = false;
            veinHolder = -1;
            veinWarned = 0;
            veinSounded = -10;
            foreach (SteeringWatch s in steers) s.Restart();
            castWas[0] = castWas[1] = false;

            foreach (WeaponView w in weapons) if (w) Destroy(w.gameObject);
            weapons.Clear();
            for (int i = 0; i < 2 + 2 * World.WeaponSlots; i++)
            {
                WeaponView w = null;
                if (i >= 2 && World.B[i] != null)
                {
                    w = Instantiate(World.B[i].Material == Mindsea.Material.HeavySword ? heavySword : World.B[i].Material == Mindsea.Material.Stone ? stone : lightSword, World.B[i].P.ToUnity(), Quaternion.identity, transform);
                    w.gameObject.SetActive(true);
                    string kind = World.B[i].Material.Id;
                    w.Restart(qiColors[i % 2], Effects.Look(kind, teaches && i % 2 == 1 ? null : Shown.builds[i % 2].WeaponLook(i / 2), null));
                }
                weapons.Add(w);
            }
            for (int side = 0; side < 2; side++)
            {
                Person who = Who(Shown, side);
                if (stands[side] != who)
                {
                    // Where the one before stood, or on the spot: the next picture may come before the first Draw.
                    Body b = World.B[side];
                    Transform before = pilots[side] ? pilots[side].transform : null;
                    Vector3 at = before ? before.position : b.P.ToUnity() + Vector3.down * (b.Radius + b.HalfHeight);
                    Quaternion facing = before ? before.rotation : Quaternion.LookRotation((World.B[1 - side].P - b.P).ToUnity());
                    if (before)
                    {
                        before.gameObject.SetActive(false);
                        Destroy(before.gameObject);
                    }
                    pilots[side] = Instantiate(who.view, at, facing, transform);
                    stands[side] = who;
                }
                pilots[side].Restart(robes[side], rims[side]);
                if (spells[side]) Destroy(spells[side]);
                spells[side] = null;
            }
            previous = World.B.Select(b => b == null ? Vector3.zero : b.P.ToUnity()).ToArray();
            view.Face((World.B[1].P - World.B[0].P).ToUnity());
        }

        void Update()
        {
            if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame && !trialPages.Writing) Sounds.ToggleMute();
            if (Keyboard.current != null && Keyboard.current.lKey.wasPressedThisFrame && !setup.Open && !trialPages.Writing) PlayerPrefs.SetInt(NoLine, 1 - PlayerPrefs.GetInt(NoLine));
            if (!setup.Open) HandleKeys();
            if (setup.Open)
            {
                Time.timeScale = 1;
                if (World != null) Draw(1);
                return;
            }
            player?.Poll();
            Time.timeScale = Drill != null && !over ? Drill.Speed : 1;

            // The player's battle runs only while the mouse is captured, so Esc or leaving the window pauses it.
            float passed = !Playing || view.MouseCaptured ? Mathf.Min(Time.deltaTime, 0.1f) : 0;
            if (ready > 0)
            {
                // The drill waits for the key, so that its first moment is always the same.
                if (Drill == null) ready -= passed;
                else if (!player.ChangeDown) lifted = true;
                else if (lifted) ready = 0;
                if (ready <= 0) hud.Message("", "");
            }
            else
            {
                pending += passed;
                if (passed > 0 && !over) record?.Drawn(Time.unscaledDeltaTime);
            }
            while (pending >= Arena.Dt)
            {
                pending -= Arena.Dt;
                if (over) continue;
                Advance();
            }
            Draw(over ? 1 : pending / Arena.Dt);
        }

        public void Again()
        {
            if (replay != null) Replay(replay, replayed);
            else Enter();
        }

        void HandleKeys()
        {
            Keyboard keys = Keyboard.current;
            if (keys == null) return;
            if (Playing && !over)
            {
                if (view.MouseCaptured && keys.escapeKey.wasPressedThisFrame) view.MouseCaptured = false;
                else if (!view.MouseCaptured && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && !OverButton) view.MouseCaptured = true;
                if (paused == view.MouseCaptured)       // leaving the window lets go of the mouse too
                {
                    paused = !paused;
                    if (paused) Explain();
                    else
                    {
                        trialPages.Hide();
                        if (Drill != null) hud.DrillGuide(false); else hud.Guide(null);
                        if (ready > 0) Ready(); else hud.Message("", "");
                    }
                }
            }
            if (Trial != null && !Trial.Running) return;       // its pages have buttons, and a place to write
            if (Lesson && !paused && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame || hud.LessonDone)) { EndLesson(); return; }
            if (keys.qKey.wasPressedThisFrame) view.Locked = !view.Locked;
            if (Trial != null) return;      // no fight is done twice, and none is left by a slip of the finger
            if (keys.rKey.wasPressedThisFrame) Again();
            if (keys.tabKey.wasPressedThisFrame || !Playing && keys.escapeKey.wasPressedThisFrame) Choose();
        }

        static bool OverButton => EventSystem.current && EventSystem.current.IsPointerOverGameObject();

        // A sword that does not do what the keys ask looks broken, so say why: it is beyond the reach of its
        // pilot, or there is too little qi, to start a strike or to steer one that is under way.
        void WatchBlades()
        {
            Part[] carried = KeyGuide.Weapons(Shown.builds[0]);
            for (int slot = 1; slot <= carried.Length; slot++)
                if (!Readings.Linked(World, 2 * slot))
                {
                    hud.Trouble(Trial != null ? "剑飞远了，暂时控制不了" : "剑飞远了，走近它才能控制");
                    heldBack = powerless = 0;
                    return;
                }
            int k = 2 * input[0].Focus;
            Body blade = k < 2 + 2 * World.WeaponSlots ? World.B[k] : null, pilot = World.B[0];
            float qi = World.Qi[0] / World.Laws.Qi, away = blade == null ? 0 : (blade.P - pilot.P).Length();
            bool stays = input[0].Held && !input[0].Alt && blade != null && qi < 0.46f && away < 2.6f && (blade.Velocity - pilot.Velocity).Length() < 5;
            heldBack = stays ? heldBack + Arena.Dt : 0;
            powerless = (input[0].Held || input[0].Alt) && qi < 0.01f && away >= 2.6f ? powerless + Arena.Dt : 0;
            hud.Trouble(null);
            if (powerless > 0.4f || heldBack > 0.25f) hud.Strain();
        }

        // What the technique makes of the second key, on the screen and in the record.
        void WatchKey()
        {
            int before = Drill.Effects.Count - 1;
            Drill.Before(World, input[0]);
            KeyEffect now = Drill.Effects[before + 1];
            if (before < 0 || now != Drill.Effects[before]) record?.Note(World, 0, "key," + (now == KeyEffect.Acting ? "heard" : now == KeyEffect.Covered ? "covered" : "idle"));
        }

        void Advance()
        {
            for (int i = 0; i < World.B.Length; i++) if (World.B[i] != null) previous[i] = World.B[i].P.ToUnity();
            if (Partner != null) Partner.Wanted = hud.WantsSword;
            for (int side = 0; side < 2; side++) input[side] = control[side].Read(World, side);
            if (Trial != null) Trial.Before(World, input[0], player.Fingers);
            if (player != null)
            {
                foreach (string finger in player.Fingers) record?.Note(World, 0, finger);
                player.Fingers.Clear();
            }
            record?.Before(World, input[0], input[1]);
            if (Drill != null) WatchKey();
            else if (Playing && change.Read(World, input[0], strikes))
                record?.Note(World, 0, "key," + (change.Now == ChangeStep.Acting ? "acting" : change.Now == ChangeStep.Striking ? "striking" : change.Now == ChangeStep.Heard ? "heard" : "off"));
            for (int side = 0; side < 2; side++)
            {
                refusals[side] = input[side].Cast && !castWas[side] ? Readings.SpellRefusal(World, side) : null;
                castWas[side] = input[side].Cast;
            }
            World.Step(input[0], input[1]);
            record?.After(World);
            if (Playing && Drill == null && change.ReadClash(World, input[0].Focus)) record?.Note(World, 0, "clash," + input[0].Focus);
            Agents.After(World);
            strikes.Read(World);
            if (FromBehind && misses.Read(World, strikes, 2 * input[0].Focus, out float gap, out System.Numerics.Vector3 beside)) sight.Miss(gap, beside.ToUnity(), view.GetComponent<Camera>());
            foreach (int blade in strikes.Launches) Launch(blade);
            Compare();
            float hurt = 0;

            for (int i = 0; i < World.ImpactCount; i++)
            {
                Impact hit = World.Impacts[i];
                bool pilotContact = hit.Body < 2;
                if (pilotContact && hit.Damage > 0)
                {
                    float weight = Mathf.Clamp01(hit.Damage / 18);
                    Vector3 blow = hit.Other >= 0 && World.B[hit.Other] != null ? (World.B[hit.Other].Velocity - World.B[hit.Body].Velocity).ToUnity() : hit.Normal.ToUnity();
                    pilots[hit.Body].Hit(blow, weight);
                    if (hit.Damage >= 0.5f)
                    {
                        Effects.Burst(wound, hit.Point.ToUnity(), blow, qiColors[1 - hit.Body]);
                        view.Shake(hit.Point.ToUnity(), blow, 0.35f + 0.65f * weight);
                    }
                }
                else if (!pilotContact && hit.Speed > 6) view.Shake(hit.Point.ToUnity(), hit.Normal.ToUnity(), Mathf.Clamp01(hit.Speed / 40) * (hit.Other >= 2 ? 0.6f : 0.35f));
                if (hit.Body == 1 && hit.Damage >= 0.5f) hurt += hit.Damage;
                if (!Effects.Parry(World, hit, qiColors) && hit.Speed > 3 && (!pilotContact || hit.Damage > 0))
                    Effects.Burst(sparks, hit.Point.ToUnity(), hit.Normal.ToUnity(), qiColors[pilotContact ? hit.Other % 2 : hit.Body % 2]);
            }
            for (int i = 0; i < World.ImpactCount; i++) Sound(World.Impacts[i]);
            for (int i = 0; i < World.EventCount; i++) Show(World.Events[i]);
            HearVein();
            if (Playing && Trial == null && Drill == null && home.Read(World, 2 * input[0].Focus)) Sounds.Play("Home", 0.45f);
            if (Playing && Drill == null) WatchBlades();
            if (Shown.Training) Train(hurt);
            else if (World.Finished) Finish();
        }

        // What the keys asked for against what came of it, for the person and for the record.
        void Compare()
        {
            for (int i = 0; i < World.EventCount; i++) if (World.Events[i].Kind == EventKind.Cast || World.Events[i].Kind == EventKind.Field) refusals[World.Events[i].Side] = null;
            for (int side = 0; side < 2; side++)
            {
                if (refusals[side] != null)
                {
                    record?.Note(World, side, "refused," + refusals[side]);
                    if (side == 0 && Playing) hud.Refuse();
                }
                if (steers[side].Read(World, side, input[side].Move)) record?.Note(World, side, "steer," + steers[side].Now.ToString().ToLowerInvariant());
            }
        }

        // The pilot's gesture, a flash and a sound for every single strike, also when the key stays held.
        void Launch(int blade)
        {
            Body body = World.B[blade];
            record?.Launched(World, blade);
            pilots[blade % 2].Cast();
            Sounds.Play("Launch", body.P.ToUnity(), blade % 2 == 0 ? 0.6f : 0.85f);
            Effects.Burst(launch, body.P.ToUnity(), body.Velocity.ToUnity(), qiColors[blade % 2]);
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
            for (int side = 0; side < 2; side++) if (VeinView.Share(World, side) >= 1) World.VeinHeld[side] = 0;
            if (World.Finished) Again();
        }

        // A tone when one side takes the vein, and a warning when a side has two thirds of the time it needs.
        void HearVein()
        {
            int holder = World.VeinHolder;
            if (holder != veinHolder && holder >= 0 && World.Tick * Arena.Dt - veinSounded > 2)
            {
                Sounds.Play(holder == 0 ? "VeinOurs" : "VeinTheirs", World.Laws.Vein.ToUnity(), 0.8f);
                veinSounded = World.Tick * Arena.Dt;
            }
            veinHolder = holder;
            for (int side = 0; side < 2; side++)
            {
                if ((veinWarned & 1 << side) != 0 || VeinView.Share(World, side) < BattleHud.VeinUrgent) continue;
                veinWarned |= 1 << side;
                Sounds.Play("VeinWarning", 0.8f);
            }
        }

        static void Sound(Impact hit)
        {
            Vector3 at = hit.Point.ToUnity();
            if (hit.Body < 2)
            {
                if (hit.Damage > 0.5f) Sounds.Play("Wound", at, 0.4f + hit.Damage / 40);
            }
            else if (hit.Speed > 3)
                Sounds.Play(hit.Other < 0 ? "Stone" : "Clash" + UnityEngine.Random.Range(1, 4), at, hit.Speed / 22);
        }

        void Show(WorldEvent e)
        {
            Vector3 at = e.Point.ToUnity(), direction = e.Direction.ToUnity();
            switch (e.Kind)
            {
                case EventKind.Cast:
                    previous[e.Body] = at;
                    pilots[e.Side].Cast("Spell");
                    Sounds.Play("Cast", at, 0.9f);
                    Effects.Burst(Effects.Look("spell-cast", Shown.builds[e.Side].SpellLook, spellCast), at, direction, qiColors[e.Side]);
                    break;
                case EventKind.Field:
                    pilots[e.Side].Cast("Spell");
                    Sounds.Play("Cast", at, 0.9f);
                    break;
                case EventKind.Burst:
                    Sounds.Play("Burst", at);
                    Effects.Burst(Effects.Look("spell-burst", Shown.builds[e.Side].SpellLook, spellBurst), at, direction, qiColors[e.Side]);
                    break;
                case EventKind.Talisman:
                    pilots[e.Side].Cast("Talisman");
                    Sounds.Play("Talisman", at, 0.8f);
                    Effects.Burst(Effects.Look("talisman", Shown.builds[e.Side].TalismanLook(e.Index), talismanTrigger), at, direction, qiColors[e.Side]);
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
                spells[side] = Instantiate(Effects.Look("spell-body", Shown.builds[side].SpellLook, spellBody), at[index], Quaternion.identity, transform);
                spells[side].transform.localScale = Vector3.one * body.Radius;
                Effects.Tint(spells[side], qiColors[side]);
            }
            spells[side].transform.position = at[index];
            if (body.Velocity.Length() > 1) spells[side].transform.rotation = Quaternion.LookRotation(body.Velocity.ToUnity());
        }

        const float FallSeconds = 1.3f;

        void Finish()
        {
            over = true;
            view.MouseCaptured = false;
            Sounds.Play("Gong", 0.7f);
            float a = World.HP[0], b = World.HP[1];
            if (a <= 0) Beaten(0);
            if (b <= 0) Beaten(1);
            int winner = World.Winner;
            string title = winner < 0 ? "平局" : !Playing ? loadouts[winner].Name + " 胜" : winner == 0 ? "胜" : "败";
            string how = a <= 0 || b <= 0 ? "" : winner >= 0 && VeinView.Share(World, winner) >= 1 ? (!Playing ? "" : winner == 0 ? "你" : "对手") + "占满了灵脉" : winner >= 0 ? "时间到，剩血多的一方胜" : "时间到";
            string saved = null;
            if (Trial != null)
            {
                Trial.End(World, record, null);
                how = Trial.Title(Trial.Now);
            }
            else if (record != null)
            {
                record.Finish(World);
                for (int side = 0; side < 2; side++) record.Report.Sides[side].PlayedBy = Agents.PlayedBy(side) ?? record.Report.Sides[side].PlayedBy;
                try { if (keepRecords) saved = record.Save(); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogWarning("战斗记录没有存下来：" + e.Message); }
            }
            BattleReport report = record?.Report ?? replayed;
            if (replay != null)
            {
                bool same = World.Tick == replayed.Ticks && Mathf.Abs(a - replayed.Sides[0].Life) < 0.01f && Mathf.Abs(b - replayed.Sides[1].Life) < 0.01f;
                if (same) Debug.Log("The replay ended like the fight");
                else Debug.LogWarning($"The replay ended differently: step {World.Tick} with {a} and {b}, not {replayed.Ticks} with {replayed.Sides[0].Life} and {replayed.Sides[1].Life}");
            }
            hud.Message(title, how);
            StartCoroutine(OpenResult(report, winner == 0, a <= 0 || b <= 0));
            if (Trial == null && Drill == null && report != null && report.Sides[0].PlayedBy == Person && KeyGuide.ListensToChange(loadouts[0])) ReviewKeys(saved);
        }

        /// <summary>How a record names the person.</summary>
        public const string Person = "人";

        // The fight is run again beside the stage, once for every press of the second key.
        async void ReviewKeys(string folder)
        {
            Arena fought = World;
            Loadout[] kits = { loadouts[0], loadouts[1] };
            float distance = replay != null ? replayed.Distance : startDistance;
            bool turned = replay != null && replayed.Turned;
            InputFrame[][] frames = replay != null ? BattleRecord.ReadInputs(replay) : record.Given.Select(g => g.ToArray()).ToArray();
            int level = Shown.level;
            // An agent from outside cannot be asked again, so it does what it did.
            bool outside = Shown.Guest(1);
            var review = new KeyReview(() =>
            {
                var world = new Arena(fought.Laws, kits[0], kits[1]);
                Spawn.Place(world, distance);
                if (turned) Trial.Turn(world);
                return world;
            }, frames[0], () => outside ? (IPilotControl)new ReplayControl(frames[1]) : new AgentControl(level));
            bool Gone() => World != fought;
            await System.Threading.Tasks.Task.Run(() => review.Run(Gone));
            if (!this || Gone()) return;
            hud.Review(review.Words());
            if (folder == null) return;
            try { BattleRecord.SaveKeys(folder, review); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogWarning("右键的复盘没有存下来：" + e.Message); }
        }

        // The page with the result would cover the beaten pilot, so the fall is shown first.
        System.Collections.IEnumerator OpenResult(BattleReport report, bool won, bool fell)
        {
            Arena fought = World;
            if (fell) yield return new WaitForSeconds(FallSeconds);
            if (World != fought) yield break;
            if (Trial != null) trialPages.Between(Trial);
            else if (Drill != null) ExplainDrill(won);
            else hud.Result(report, replay != null);
        }

        // The other ways this round could have gone are fought beside the stage, on another thread.
        async void ExplainDrill(bool won)
        {
            Drill drill = Drill;
            Arena fought = World;
            hud.DrillResult();
            string words = await System.Threading.Tasks.Task.Run(() => drill.Explain(won));
            if (this && World == fought) hud.DrillExplained(words);
        }

        void Beaten(int side)
        {
            pilots[side].Defeat();
            for (int i = 2 + side; i < weapons.Count; i += 2) if (weapons[i]) weapons[i].Drop();
        }

        // Whether a blade or spell of the foe is on its way to the person.
        bool Threatened => Enumerable.Range(1, World.B.Length / 2 - 1).Any(i => World.B[2 * i + 1] != null && strikes.Blades[2 * i + 1].State == BladeState.Strike);

        /// <summary>Where the blade of a side is that is out and nearest to its foe, null when none is out.</summary>
        Vector3? BladeOut(int side, Vector3[] at)
        {
            if (over || setup.Open) return null;
            Vector3? found = null;
            for (int i = 2 + side; i < at.Length; i += 2)
                if (World.B[i] != null && strikes.Blades[i].State >= BladeState.Strike && (found == null || (at[i] - at[1 - side]).sqrMagnitude < (found.Value - at[1 - side]).sqrMagnitude)) found = at[i];
            return found;
        }

        // The way of the person's own sword while it flies, and of one that is about to hit them. A foe's sword that will pass draws no line.
        // Techniques steer: a line into the foe came true nine times in ten, one beside it often hit after all, so that one stays faint and promises nothing.
        void Lead(int blade)
        {
            WeaponView w = weapons[blade];
            w.way = null;
            bool mine = blade % 2 == 0;
            if (mine && PlayerPrefs.GetInt(NoLine) == 1) return;
            if (!FromBehind || !BladeSight.Mark || over || setup.Open || Trial != null || Drill != null || (mine ? blade != 2 * input[0].Focus || strikes.Blades[blade].State < BladeState.Strike || !BladeSight.IsOut(World, blade / 2) : strikes.Blades[blade].State != BladeState.Strike)) return;
            w.meets = strikes.Blades[blade].State == BladeState.Strike & Flight.Passes(World, blade, out float after) <= 0;
            if (mine || w.meets) w.way = World.B[blade].Velocity.ToUnity() * (w.meets ? after : Flight.Ahead);
        }

        // Where the sword is that the person commands, also when it is out of view.
        void ShowSight(Vector3[] at)
        {
            int blade = 2 * input[0].Focus;
            if (!FromBehind || setup.Open || over || paused || Trial != null || Drill != null || blade < 2 || blade >= weapons.Count || !weapons[blade])
            {
                sight.Hide();
                view.Wanted = null;
                return;
            }
            view.Wanted = at[blade];
            sight.Show(at[0], at[blade], at[1], World.Laws.LinkRange, view.GetComponent<Camera>(), qiColors[0]);
        }

        void Draw(float t)
        {
            var at = new Vector3[World.B.Length];
            for (int i = 0; i < at.Length; i++) if (World.B[i] != null) at[i] = Vector3.Lerp(previous[i], World.B[i].P.ToUnity(), t);
            for (int side = 0; side < 2; side++)
            {
                Body b = World.B[side];
                Vector3 facing = side == 0 && FromBehind && !setup.Open ? input[0].Aim.ToUnity() : at[1 - side] - at[side];
                if (setup.Open)     // turned halfway to the person, so that both faces can be seen
                {
                    Vector3 here = Vector3.ProjectOnPlane(view.transform.position - at[side], Vector3.up);
                    facing = Vector3.ProjectOnPlane(facing, Vector3.up).normalized + 1.1f * here.normalized;
                }
                pilots[side].Show(at[side], b.Radius + b.HalfHeight, b.Velocity.ToUnity(), facing);
                int gathering = over || setup.Open ? -1 : strikes.Gathering(side);
                pilots[side].Gather(gathering < 0 ? null : strikes.Blades[gathering].Overhead ? "Raise" : "Draw");
                pilots[side].Guide(BladeOut(side, at));
            }
            for (int side = 0; side < 2; side++) DrawSpell(side, at);
            for (int i = 2; i < weapons.Count; i++)
            {
                if (!weapons[i]) continue;
                weapons[i].placed = !over && !setup.Open && ((i & 1) == 0 && FromBehind ? i == 2 * input[0].Focus && BladeSight.IsOut(World, i / 2) : strikes.Blades[i].State == BladeState.Strike);
                Lead(i);
                weapons[i].Show(at[i], World.B[i].Velocity.ToUnity(), World.B[i % 2].Velocity.ToUnity(), input[i % 2].Aim.ToUnity(), over || setup.Open ? BladeState.Rest : strikes.Blades[i].State, strikes.Blades[i].Closing);
            }
            PilotView.Lit(setup.Open, view.transform);
            if (setup.Open || !FromBehind) view.Watch(at[0], at[1], World.Tick == 0); else view.Follow(at[0], at[1], World.Laws.Pillars);
            if (FromBehind && !setup.Open && !over && !paused)
            {
                Camera lens = view.GetComponent<Camera>();
                threats.Show(World, strikes, at, lens, qiColors[1]);
                int blade = 2 * input[0].Focus;
                if (Drill == null && blade > 0 && blade < weapons.Count && weapons[blade]) threats.ShowOwn(at[blade], lens, change.Now, player != null && player.ChangeRunsOut ? 0.7f * player.Change : 1, change.Clashing(World), qiColors[0]);
            }
            else threats.Hide();
            ShowSight(at);
            vein.Show(World, qiColors, setup.Open);
            fields.Show(World, loadouts, qiColors);
            if (setup.Open) return;
            hud.Show(World, view.GetComponent<Camera>(), qiColors, player?.Focus ?? 1);
            if (Playing) hud.Guard(World, player.ChangeDown && !over);
            hud.ShowAgents(Agents);
            if (Drill != null) hud.ShowDrill(player.ChangeDown, !paused && ready > 0, !over && !paused && ready <= 0);
            else if (Trial != null && !over && !paused && ready <= 0) { }       // no sign says which key to press
            else if (Playing && !over && !paused && ready <= 0) hud.Teach(new Coach.Moment { World = World, Player = player, Input = input[0], Blades = strikes, ChangeMatters = change.Matters, Threatened = Threatened, Partner = Partner });
            else hud.Rest();
        }
    }
}
