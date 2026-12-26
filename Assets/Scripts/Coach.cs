using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>
    /// Shows a key at the moment it is of use, with one line about what it does, and takes it away as soon as
    /// the person has used it. One key at a time, and never again once it was used in two fights. This is all
    /// the teaching there is: no page has to be read before a fight. Before the very first fight the same signs come
    /// one after the other, one movement each, against a partner who does not hit back.
    /// </summary>
    public sealed class Coach
    {
        const int Enough = 2;               // fights in which a key was used after its sign
        const float Calm = 0.8f;            // seconds between two signs
        const float Linger = 0.35f;         // seconds for which a sign is still there after its key was used
        const float Least = 1.2f;           // seconds for which a sign stays, though its moment has passed

        public const string LetGo = "松开左键";
        static bool Little(Moment m) => m.World.Qi[0] < StatusView.LittleQi * m.World.Laws.Qi;

        /// <summary>What the signs look at.</summary>
        public struct Moment
        {
            public Arena World;
            public PlayerControl Player;
            public InputFrame Input;
            public StrikeWatch Blades;
            public bool ChangeMatters, Threatened;
            public Sparring Partner;        // sends swords in the lesson, or null
        }

        sealed class Tip
        {
            public string[] Keys;
            public string Words;
            public Func<Moment, bool> When, Done;
            public float Lasts = float.PositiveInfinity;    // seconds, for a sign that asks for nothing
            public string Id => "coach " + string.Join("/", Keys) + " " + Words;
        }

        /// <summary>The first key of the sign on the screen, "" for a sign without a key, null for none.</summary>
        public string Asks => shown == null || leaving > 0 ? null : shown.Keys.FirstOrDefault() ?? "";

        readonly CanvasGroup panel;
        readonly RectTransform row;
        readonly List<Tip> tips = new List<Tip>();
        bool remembers;
        Tip shown;
        float age, rest, leaving, walked, stood, struck;
        float released;     // seconds since the first key was let go for want of qi, 0 while it is down
        bool spent;         // the qi ran low while that key was down
        int focus;

        public Coach(Transform parent)
        {
            row = Ui.Place<RectTransform>(parent, new Vector2(0.5f, 0.5f), new Vector2(0, -420), new Vector2(10, 52));
            panel = row.gameObject.AddComponent<CanvasGroup>();
            panel.blocksRaycasts = false;
        }

        /// <summary>Whether every sign of the lesson has been followed.</summary>
        public bool LessonDone => lesson && tips.Count == 0 && shown == null;
        bool lesson;
        float rose, sank, bare;     // bare: seconds without a sign

        /// <summary>Whether the partner's sword is to come now.</summary>
        public bool WantsSword => shown != null && shown == guard && leaving <= 0;
        Tip guard;

        /// <summary>One movement after the other, from walking to the second key.</summary>
        /// <param name="swords">Whether the partner sends swords to try the second key on.</param>
        public void BeginLesson(Build build, bool swords)
        {
            Begin(build, false);
            tips.Clear();
            lesson = true;
            rest = 0.4f;
            Part[] weapons = KeyGuide.Weapons(build), mine = weapons.Where(w => w.TakesKeys).ToArray();
            string Of(string key) => mine.Select(w => w.Keys.TryGetValue(key, out string text) ? text : null).FirstOrDefault(t => t != null);
            void Step(string words, Func<Moment, bool> done, params string[] keys) => tips.Add(new Tip { Keys = keys, Words = words, When = m => true, Done = done });
            // Once it is there it stays for its time, also when its moment is over: nothing else would take it off the list.
            void Say(string words, Func<Moment, bool> when)
            {
                Tip tip = null;
                tip = new Tip { Keys = new string[0], Words = words, When = m => tip == shown || when(m) || bare > 6, Done = m => false, Lasts = 5 };
                tips.Add(tip);
            }
            if (build[2] == null || !build[2].IgnoresStick)
            {
                Step("走动", m => walked > 0.8f, "W", "A", "S", "D");
                Step("按住，往上飞", m => rose > 0.6f, "空格");
                Step("按住，往下降", m => sank > 0.5f, "Shift");
            }
            if (mine.Any(w => w.Uses("held")))
            {
                Step((Of(KeyGuide.Strike) ?? "出剑") + "（触控板：一指按）", m => struck > 0.9f, "左键", "J");
                Say("剑旁的数字是它离对手多远，看不见剑时有箭头指着", m => BladeSight.IsOut(m.World, m.Player.Focus));
            }
            bool bySword = mine.Any(w => w.Uses("alt"));
            string change = (bySword ? Of(KeyGuide.Change) : null) ?? KeyGuide.ChangeOfBody(build);
            if (swords)
            {
                Step("飞剑太快，看见再挡就晚了，先按住防着" + KeyGuide.TwoFingers, m => m.Partner == null || m.Partner.Over, "右键");
                guard = tips[tips.Count - 1];
                // The praise comes at once, before anything else that waits.
                tips.Insert(0, new Tip { Keys = new string[0], Words = "挡住了。自带的招式，右键都是保护自己", When = m => m.Partner.Stopped, Done = m => m.Partner.Over && !m.Partner.Stopped, Lasts = 3.5f });
            }
            else if (bySword || KeyGuide.SteersByKey(build))
                Step(change + KeyGuide.TwoFingers, m => m.Player.Change > 0, "右键");
            if (build[3] != null)
                Step(build[3].Keys.TryGetValue(KeyGuide.Cast, out string cast) ? cast : build[3].Kind == PartKind.Field ? "放出一个场" : "放出法术", m => Readings.SpellOut(m.World, 0), "E");
            Part alone = weapons.FirstOrDefault(w => !w.TakesKeys);
            if (alone != null) Say("另一把剑不用管" + (alone.Keys.TryGetValue(KeyGuide.Auto, out string itself) ? "：" + itself.Replace("，不用管它", "") : "，它自己会动"), m => true);
        }

        /// <param name="remembers">Whether what the person has learned is kept from fight to fight.</param>
        public void Begin(Build build, bool remembers)
        {
            bool taught = LessonDone;       // what the lesson has just shown is not shown again in the fight after it
            this.remembers = remembers;
            tips.Clear();
            shown = guard = null;
            age = rest = leaving = walked = stood = struck = released = 0;
            spent = lesson = false;
            rose = sank = bare = 0;
            panel.alpha = 0;
            Part[] weapons = KeyGuide.Weapons(build).Where(w => w.TakesKeys).ToArray();
            string Of(string key) => weapons.Select(w => w.Keys.TryGetValue(key, out string text) ? text : null).FirstOrDefault(t => t != null);
            bool walks = build[2] == null || !build[2].IgnoresStick;
            float Time(Moment m) => m.World.Tick * Arena.Dt;

            if (weapons.Any(w => w.Uses("held")))
                Add(new[] { "左键", "J" }, Of(KeyGuide.Strike) ?? "出剑", m => true, m => struck > 0.9f);     // more than one stray tap
            else if (weapons.Select(w => w.Keys.TryGetValue(KeyGuide.Auto, out string alone) ? alone : null).FirstOrDefault(t => t != null) is string itself)
                Add(new string[0], itself, m => true, m => false, 5);      // or the person would press the first key and wonder
            if (walks) Add(new[] { "W", "A", "S", "D" }, "走位", m => Time(m) > 2, m => walked > 0.6f);
            // A technique that does not look at the qi leaves it to the person to stop in time.
            Part spender = weapons.FirstOrDefault(w => w.Uses("held") && !w.Uses("qi") && w.Keys.ContainsKey(KeyGuide.Rest));
            if (spender != null)
                Add(new[] { LetGo }, spender.Keys[KeyGuide.Rest], m => m.Input.Held && Little(m), m => released > 0.5f);
            bool bySword = weapons.Any(w => w.Uses("alt"));
            if (bySword || KeyGuide.SteersByKey(build))
                Add(new[] { "右键" }, ((bySword ? Of(KeyGuide.Change) : null) ?? KeyGuide.ChangeOfBody(build)) + KeyGuide.TwoFingers, m => m.ChangeMatters && (m.Threatened || Time(m) > 12), m => m.Player.Change > 0);
            if (build[3] != null)
                Add(new[] { "E" }, build[3].Keys.TryGetValue(KeyGuide.Cast, out string cast) ? cast : build[3].Kind == PartKind.Field ? "放出一个场" : "放出法术", m => Time(m) > 5 && Readings.SpellWait(m.World, 0) == null, m => Readings.SpellOut(m.World, 0));
            if (walks) Add(new string[0], "站进地上的光圈，独占 90 秒也能赢", m => m.World.Laws.VeinTicks > 0 && (m.World.VeinHolder == 1 || Time(m) > 15) && !m.World.InVein(0), m => stood > 0.5f, 8);
            if (weapons.Length > 1) Add(new[] { "1", "2" }, "换一把兵器指挥", m => Time(m) > 10, m => m.Player.Focus != focus);
            // Each on its own: who has found the way up has not found the way down yet.
            if (walks) Add(new[] { "空格" }, "往上飞", m => Time(m) > 8 && m.World.B[1].P.Y - m.World.B[0].P.Y > 2.5f, m => rose > 0.1f);
            if (walks) Add(new[] { "Shift" }, "往下降", m => m.World.B[0].P.Y - m.World.B[1].P.Y > 2.5f, m => sank > 0.1f);
            Add(new[] { "Esc" }, "暂停，看全部按键", m => Time(m) > 25, m => false, 4);
            if (taught) tips.RemoveAll(t => t.Keys.Length > 0 && new[] { "左键", "W", "空格" }.Contains(t.Keys[0]));
        }

        void Add(string[] keys, string words, Func<Moment, bool> when, Func<Moment, bool> done, float lasts = float.PositiveInfinity)
        {
            var tip = new Tip { Keys = keys, Words = words, When = when, Done = done, Lasts = lasts };
            if (!remembers || PlayerPrefs.GetInt(tip.Id) < Enough) tips.Add(tip);
        }

        public void Hide()
        {
            if (!panel.gameObject.activeSelf) return;
            panel.gameObject.SetActive(false);
            if (shown == null || shown.Keys.FirstOrDefault() != "Esc") return;
            Learned(shown);     // the fight stands still, so the key was found
            shown = null;
            rest = Calm;
            panel.alpha = 0;
        }

        /// <summary>Call once per picture while the fight runs.</summary>
        public void Show(Moment m)
        {
            if (!panel.gameObject.activeSelf) panel.gameObject.SetActive(true);
            float passed = Time.deltaTime;
            if (new Vector2(m.Input.Move.X, m.Input.Move.Z).magnitude > 0.1f) walked += passed;
            if (m.World.InVein(0)) stood += passed;
            if (m.Input.Move.Y > 0.1f) rose += passed;
            if (m.Input.Move.Y < -0.1f) sank += passed;
            if (m.Player.Strike > 0) struck += passed;
            if (m.Input.Held) { spent = Little(m); released = 0; }
            else if (spent) released += passed;
            // What the person does without being told needs no sign.
            foreach (Tip known in tips.Where(t => t != shown && t.Done(m)).ToArray()) Learned(known);
            if (shown == null)
            {
                rest -= passed;
                bare += passed;
                if (rest > 0) return;
                focus = m.Player.Focus;
                shown = tips.FirstOrDefault(t => t.When(m));
                if (shown == null) return;
                age = leaving = bare = 0;
                Lay(shown);
            }
            age += passed;
            if (leaving <= 0)
            {
                bool done = shown.Done(m);
                if (done || age > shown.Lasts) { Learned(shown); leaving = Linger; }
                else if (age > Least && !shown.When(m)) leaving = Linger;       // it will come back when it is of use
            }
            else if ((leaving -= passed) <= 0)
            {
                shown = null;
                rest = Calm;
                panel.alpha = 0;
                return;
            }
            panel.alpha = leaving > 0 ? leaving / Linger : Mathf.Clamp01(age / 0.2f);
        }

        void Learned(Tip tip)
        {
            tips.Remove(tip);
            if (remembers) PlayerPrefs.SetInt(tip.Id, PlayerPrefs.GetInt(tip.Id) + 1);
        }

        void Lay(Tip tip)
        {
            foreach (Transform old in row) UnityEngine.Object.Destroy(old.gameObject);
            Image shade = Ui.Shade(row, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one);
            float x = 0;
            foreach (string key in tip.Keys) x += Ui.Key(row, new Vector2(x, 0), key) + 8;
            if (x > 0) x += 10;
            Text words = Ui.Label(row, new Vector2(0, 0.5f), new Vector2(x, 0), new Vector2(1500, 52), 33, TextAnchor.MiddleLeft);
            words.text = tip.Words;
            row.sizeDelta = new Vector2(x + words.preferredWidth, 52);
            shade.rectTransform.sizeDelta = new Vector2(row.sizeDelta.x + 220, 92);
        }
    }
}
