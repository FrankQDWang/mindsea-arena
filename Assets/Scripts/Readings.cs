using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>Who is moving a pilot: nobody, the keys, or the body technique, which may be getting out of something's way.</summary>
    public enum Steering { Still, Own, Auto, Dodge }

    /// <summary>Tells from the world why something happens or does not. Only the display and the record use it.</summary>
    public static class Readings
    {
        /// <summary>
        /// Whether a weapon still obeys. Beyond LinkRange it only drifts. The engine also lets go when there is no
        /// qi at all, but some comes back in every step, so in a fight the distance is what counts.
        /// </summary>
        public static bool Linked(Arena world, int blade)
        {
            return world.B[blade] == null || (world.B[blade].P - world.B[blade % 2].P).Length() <= world.Laws.LinkRange;
        }

        /// <summary>Why a spell cannot be cast now, or null if it can.</summary>
        public static string SpellWait(Arena world, int side)
        {
            int spell = world.SpellIndex(side);
            if (spell < 0) return "没带法术";
            if (world.B[spell] != null) return "飞行中";
            int wait = Mathf.CeilToInt((world.SpellReadyAt[side] - world.Tick) * Arena.Dt);
            return wait > 0 ? wait + " 秒" : world.Qi[side] < world.Laws.SpellCost ? "灵力不足" : null;
        }

        /// <summary>The same as a sentence for someone who just pressed the key.</summary>
        public static string SpellRefusal(Arena world, int side)
        {
            int spell = world.SpellIndex(side);
            if (spell < 0) return "这套配置没有带法术";
            if (world.B[spell] != null) return "上一个灵团还在飞";
            int wait = Mathf.CeilToInt((world.SpellReadyAt[side] - world.Tick) * Arena.Dt);
            if (wait > 0) return "法术还要等 " + wait + " 秒";
            return world.Qi[side] < world.Laws.SpellCost ? "灵力不够施法，先回一回气" : "这一下没有放出法术";
        }
    }

    /// <summary>Follows who moves one pilot, leaving out changes too short to see.</summary>
    public sealed class SteeringWatch
    {
        const int Settle = 7;       // steps that a change has to last
        const float Same = 0.1f;    // difference between two pushes, of 1
        Steering seen;
        int since;

        public Steering Now { get; private set; }
        /// <summary>The keys are pressed, but the technique moves the pilot another way.</summary>
        public bool Overruled { get; private set; }

        public void Restart() { Now = seen = Steering.Still; since = 0; Overruled = false; }

        /// <summary>Call after a step with what the keys asked for in it. True when the answer has changed.</summary>
        public bool Read(Arena world, int side, System.Numerics.Vector3 keys)
        {
            System.Numerics.Vector3 moved = world.MoveCommand[side];
            bool asked = keys.Length() > Same;
            Steering now = asked && (moved - keys).Length() < Same ? Steering.Own
                : moved.Length() < Same ? Steering.Still : world.Echo[side].Valid ? Steering.Dodge : Steering.Auto;
            since = now == seen ? since + 1 : 0;
            seen = now;
            if (since < Settle || now == Now) return false;
            Now = now;
            Overruled = asked && now != Steering.Own;
            return true;
        }
    }
}
