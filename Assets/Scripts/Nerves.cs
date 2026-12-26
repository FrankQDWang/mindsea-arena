using System;
using V = System.Numerics.Vector3;

namespace Mindsea.Game
{
    /// <summary>
    /// What a person could notice, and how soon. Every agent on the stage is held to it, the built-in one too.
    /// What a technique does by itself is not: a person who fights with it has that as well.
    /// </summary>
    public static class Nerves
    {
        /// <summary>Seconds from the moment something can be seen until the key goes down: for what needs no choice, such as stepping aside, and for choosing what to strike with.</summary>
        public static float Notice = 0.25f, Choose = 0.4f;

        public static int Steps(float seconds) => Math.Max(0, (int)Math.Round(seconds / Arena.Dt));

        // The view a person has: over the shoulder, turned to the opponent. See BattleCamera and the scene's lens.
        const float Right = 0.9f, Up = 0.75f, Behind = 4.2f, Lens = 58, Shape = 16f / 9;
        static readonly float High = (float)Math.Tan(Lens / 2 * Math.PI / 180), Wide = High * Shape;

        /// <summary>Whether this pilot has the point on the screen, with no pillar before it.</summary>
        public static bool Sees(Arena world, int side, V point)
        {
            V me = world.B[side].P, ahead = world.B[1 - side].P - me;
            if (ahead.LengthSquared() < 1e-6f) return true;
            ahead = V.Normalize(ahead);
            V right = V.Cross(V.UnitY, ahead);
            right = right.LengthSquared() < 1e-4f ? V.UnitX : V.Normalize(right);
            V up = V.Cross(ahead, right), eye = me + Right * right + Up * up - Behind * ahead, to = point - eye;
            float depth = V.Dot(to, ahead);
            if (depth <= 0.1f || Math.Abs(V.Dot(to, right)) > Wide * depth || Math.Abs(V.Dot(to, up)) > High * depth) return false;
            foreach (Pillar pillar in world.Laws.Pillars)
            {
                float half = pillar.Height / 2;
                if (Arena.Contact(eye - pillar.Foot - half * V.UnitY, to, pillar.Radius, half) < 1) return false;
            }
            return true;
        }

        /// <summary>The spell key of an agent, which goes down a moment after the spell has become possible.</summary>
        public sealed class SpellKey
        {
            readonly int[] since = { -1, -1 };

            public bool Press(bool possible, int side, int tick)
            {
                if (!possible) since[side] = -1;
                else if (since[side] < 0 || since[side] > tick) since[side] = tick;
                return possible && tick - since[side] >= Steps(Notice);
            }
        }
    }
}
