using System;
using System.Collections.Generic;

namespace Mindsea.Game
{
    /// <summary>
    /// A short fight in which the person decides one thing: how long to hold the second key. Moving, aiming and
    /// striking are left to a fixed order, and the opponent follows one published way to judge. Every start
    /// was picked because both never pressing and never letting go lose there; DrillCheck measures that again.
    /// Both sides carry the same kit and start with little life, so that a round stays short.
    /// The idea, the kit and the opponent's judgement come from the 0.3e study.
    /// </summary>
    public sealed class Drill
    {
        public const string Kit = "试炼·借风还锋";
        public const float Life = 40;
        /// <summary>Metres between the two at the start of each round.</summary>
        public static readonly float[] Rounds = { 12, 17.9f, 14.25f };
        /// <summary>Slower than a real fight, so that there is time to look before deciding.</summary>
        public const float Slow = 0.5f;

        public readonly int Round;
        public float Speed = Slow;
        public float Distance => Rounds[Round];
        public bool Last => Round == Rounds.Length - 1;

        readonly Loadout kit;
        readonly KeyWatch watch;
        /// <summary>For every step so far, whether the key was down and what it meant to the technique.</summary>
        public readonly List<bool> Keys = new List<bool>();
        public readonly List<KeyEffect> Effects = new List<KeyEffect>();

        public Drill(int round, Loadout kit)
        {
            Round = round;
            this.kit = kit;
            watch = new KeyWatch(kit.Body);
        }

        /// <summary>The same round from the start. The fight before keeps its own notes, which may still be read.</summary>
        public Drill Again() => new Drill(Round, kit) { Speed = Speed };

        /// <summary>Both pilots for a fight in which the second key is down whenever the given function says so.</summary>
        public static IPilotControl[] Pilots(Func<bool> key) => new IPilotControl[] { new Circling(key), new Judge() };

        /// <summary>Call right before every step.</summary>
        public void Before(Arena world, InputFrame own)
        {
            watch.Read(world, 0, own);
            Keys.Add(own.Alt);
            Effects.Add(watch.Effect);
        }

        /// <summary>Circles the opponent and strikes all the time. Only the second key is open.</summary>
        sealed class Circling : IPilotControl
        {
            readonly OrderControl order = new OrderControl(null);
            readonly Func<bool> key;
            public Circling(Func<bool> key) { this.key = key; }
            public InputFrame Read(Arena world, int side)
            {
                order.Give(new Order { Move = Order.Circle, Strike = Order.Press, Alt = key(), Cast = false }, world.Tick);
                return order.Read(world, side);
            }
        }

        /// <summary>The opponent: looks at the fight every two seconds and gives itself an order.</summary>
        sealed class Judge : IPilotControl
        {
            const int Pause = 120;
            readonly OrderControl order = new OrderControl(null);
            readonly int[] charms = new int[2];
            public InputFrame Read(Arena world, int side)
            {
                for (int i = 0; i < world.EventCount; i++) if (world.Events[i].Kind == EventKind.Talisman) charms[world.Events[i].Side]++;
                if (world.Tick % Pause == 0)
                {
                    float height = world.B[side].P.Y, other = world.B[1 - side].P.Y, apart = (world.B[0].P - world.B[1].P).Length();
                    bool rest = world.Qi[side] < 0.07f * world.Laws.Qi || charms[0] >= 6 && charms[1] >= 6 || world.VeinHeld[1 - side] > 56 * 60;
                    bool level = height > 13 || apart > 19 && height > other + 5;
                    order.Give(new Order { Move = Order.Vein, Strike = rest ? Order.Rest : Order.Press, Alt = level, Cast = false }, world.Tick);
                }
                return order.Read(world, side);
            }
        }

        public struct Outcome { public bool Won; public int Ticks; }

        /// <summary>Fights this round again with other keys. The same keys always give the same fight.</summary>
        public Outcome Try(Func<int, bool> key)
        {
            var world = new Arena(Laws.Draft02, kit, kit);
            Spawn.Place(world, Distance);
            world.HP[0] = world.HP[1] = Life;
            IPilotControl[] pilots = Pilots(() => key(world.Tick));
            while (!world.Finished) world.Step(pilots[0].Read(world, 0), pilots[1].Read(world, 1));
            return new Outcome { Won = world.Winner == 0, Ticks = world.Tick };
        }

        /// <summary>
        /// What the key changed in the fight that just ended, found by fighting it again with other keys. It
        /// speaks about this one fight only. Takes a fraction of a second and touches nothing on stage.
        /// </summary>
        public string Explain(bool won)
        {
            int down = Keys.LastIndexOf(true), press = down < 0 ? -1 : Keys.LastIndexOf(false, down) + 1;
            if (down < 0) return "这一局没有按右键。";
            bool held = down == Keys.Count - 1;     // to the very end
            int release = down + 1;
            float? earlier = Turn(won, press, release, -1), later = held ? null : Turn(won, press, release, 1);
            string when = held ? "你一直按到了最后。" : "你在第 " + Seconds(release) + " 秒松手。";
            string change;
            if (won)
                change = earlier == null && later == null ? "早一点或晚一点松，这一局都还是赢。"
                    : (earlier != null ? "早 " + Text(earlier) + " 秒" : "") + (earlier != null && later != null ? "，或者" : "") + (later != null ? "晚 " + Text(later) + " 秒" : "") + "松手，这一局就会输。";
            else if (earlier == null && later == null) change = "只改最后一次松手的时间，这一局救不回来。";
            else
            {
                bool early = later == null || earlier != null && earlier <= later;
                change = (early ? held ? "提前 " : "早 " : "晚 ") + Text(early ? earlier : later) + " 秒松手，这一局就能赢。";
            }
            Outcome never = Try(t => false), always = Try(t => true);
            string ends = !never.Won && !always.Won ? "同样的开局，一次不按或一直不松，都会输。"
                : !never.Won ? "同样的开局，一次不按会输。" : !always.Won ? "同样的开局，一直不松会输。" : "";
            return when + change + "\n" + ends;
        }

        // How many seconds earlier or later the last release has to be for the other result. A result that
        // turns back a twentieth of a second away is luck, not a decision, and does not count.
        float? Turn(bool won, int press, int release, int direction)
        {
            const int Step = 6, Near = 3, Most = 150;
            for (int by = Step; by <= Most; by += Step)
            {
                int at = release + direction * by;
                if (at - Near <= press) return null;
                bool turned = true;
                foreach (int near in new[] { 0, -Near, Near }) turned = turned && Try(t => t < press ? Keys[t] : t < at + near).Won != won;
                if (turned) return by * Arena.Dt;
            }
            return null;
        }

        static string Seconds(int tick) => (tick * Arena.Dt).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        static string Text(float? seconds) => seconds.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
    }
}
