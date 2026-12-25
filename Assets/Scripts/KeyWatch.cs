using System.Text.RegularExpressions;
using V = System.Numerics.Vector3;

namespace Mindsea.Game
{
    /// <summary>What the second key does to a pilot's body technique right now.</summary>
    public enum KeyEffect
    {
        /// <summary>Pressed or not, the technique would do the same.</summary>
        None,
        /// <summary>The technique does something else because of the key.</summary>
        Acting,
        /// <summary>The key would matter, but the technique is busy with something that flies at the pilot.</summary>
        Covered,
    }

    /// <summary>
    /// Finds out whether a body technique listens to the second key at this moment, by letting a copy of it
    /// decide about the same moment with and without the key. It only reads the world. A technique that
    /// remembers something between two looks cannot be asked twice, so there is no answer for those.
    /// </summary>
    public sealed class KeyWatch
    {
        const float Same = 0.1f;    // difference between two pushes, of 1
        readonly Mind mind;

        public bool Works => mind != null;
        /// <summary>What the key makes of this moment, whether or not it is down.</summary>
        public KeyEffect Effect { get; private set; }
        /// <summary>What the technique answered, to compare with Arena.MoveCommand.</summary>
        public V Answer { get; private set; }

        public KeyWatch(string body)
        {
            if (body == null) return;
            string code = Regex.Replace(body, "#.*", "");
            if (Regex.IsMatch(code, @"\balt\b") && !Regex.IsMatch(code, @"\bsave[01]\b")) mind = Mind.Compile(body);
        }

        /// <summary>Call right before a step, with the input for it.</summary>
        public void Read(Arena world, int side, InputFrame frame)
        {
            if (mind == null || world.Tick % 2 != 0) return;    // techniques decide thirty times a second
            Body me = world.B[side], foe = world.B[1 - side];
            Sample threat = world.Tick % 6 == 0 ? world.Scan(side) : world.Echo[side];
            if (threat.Valid) threat.Age = world.Tick % 6 * Arena.Dt;
            var look = new View
            {
                Vel = me.Velocity, Pilot = me.Velocity, Foe = foe.P - me.P, Drift = foe.Velocity,
                Aim = frame.Aim.LengthSquared() < 1e-8f ? V.Zero : V.Normalize(frame.Aim),
                Visible = (me.P - foe.P).LengthSquared() <= world.Laws.SightRange * world.Laws.SightRange,
                Held = frame.Held, Alt = frame.Alt, Time = world.Tick * Arena.Dt, Echo = threat,
                Stick = Cap(frame.Move), Qi = world.Qi[side] / world.Laws.Qi, Vein = world.Laws.Vein - me.P,
            };
            Answer = Cap(mind.Step(look));
            Effect = Matters(look) ? KeyEffect.Acting : KeyEffect.None;
            if (Effect == KeyEffect.Acting || !threat.Valid) return;
            look.Echo = default;
            if (Matters(look)) Effect = KeyEffect.Covered;
        }

        bool Matters(View look)
        {
            look.Alt = true;
            V with = Cap(mind.Step(look));
            look.Alt = false;
            return (with - Cap(mind.Step(look))).Length() > Same;
        }

        static V Cap(V v) => v.LengthSquared() > 1 ? V.Normalize(v) : v;
    }
}
