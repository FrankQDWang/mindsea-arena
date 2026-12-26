using System;
using V = System.Numerics.Vector3;

namespace Mindsea.Game
{
    /// <summary>
    /// Where a blade goes if nobody does anything about it, and by how much it passes a pilot. Read from the
    /// world alone, so it holds for any technique. Only the picture uses it.
    /// </summary>
    public static class Flight
    {
        /// <summary>Seconds for which a straight line says something about a blade.</summary>
        public const float Ahead = 0.5f;

        /// <summary>From the nearest point of a pilot's body to a point, metres between the two axes.</summary>
        public static V From(Laws laws, V pilot, V point)
        {
            float up = Math.Clamp(point.Y - pilot.Y, -laws.PilotHalfHeight, laws.PilotHalfHeight);
            return point - pilot - up * V.UnitY;
        }

        /// <summary>Metres of air between a blade and the body of a pilot, zero when they touch.</summary>
        public static float Gap(Arena world, int blade, int pilot) =>
            Math.Max(0, From(world.Laws, world.B[pilot].P, world.B[blade].P).Length() - world.Laws.PilotRadius - world.B[blade].Radius);

        /// <summary>How close a blade comes to its foe within half a second if both go on as they do now.</summary>
        /// <param name="after">Seconds until then.</param>
        public static float Passes(Arena world, int blade, out float after)
        {
            const int Steps = 15;
            Body sword = world.B[blade], foe = world.B[1 - blade % 2];
            V from = sword.P - foe.P, speed = sword.Velocity - foe.Velocity;
            float best = float.MaxValue;
            after = 0;
            for (int i = 0; i <= Steps; i++)
            {
                float time = Ahead * i / Steps, gap = From(world.Laws, V.Zero, from + time * speed).Length();
                if (gap >= best) continue;
                best = gap;
                after = time;
            }
            return Math.Max(0, best - world.Laws.PilotRadius - sword.Radius);
        }
    }

    /// <summary>Notices strikes that passed close by the foe without touching anything.</summary>
    public sealed class MissWatch
    {
        const float Worth = 1.5f;       // metres: a wider miss was no near miss
        const int Settled = 6;          // steps after the end of a strike in which it may still hit

        int blade;
        float nearest;                  // negative while no strike is followed
        bool touched;
        V off;

        public void Restart() => nearest = -1;

        /// <summary>Call after every step. True when a strike has just missed.</summary>
        /// <param name="gap">Metres by which it missed.</param>
        /// <param name="beside">From the foe to the blade when it was closest.</param>
        public bool Read(Arena world, StrikeWatch strikes, int blade, out float gap, out V beside)
        {
            gap = 0;
            beside = off;
            if (blade != this.blade) { this.blade = blade; nearest = -1; }
            if (blade < 2 || blade >= strikes.Blades.Length || world.B[blade] == null) return false;
            StrikeWatch.Blade now = strikes.Blades[blade];
            if (now.State == BladeState.Strike && nearest < 0) { nearest = float.MaxValue; touched = false; }
            if (nearest < 0) return false;
            float here = Flight.Gap(world, blade, 1 - blade % 2);
            if (here < nearest) { nearest = here; off = Flight.From(world.Laws, world.B[1 - blade % 2].P, world.B[blade].P); }
            for (int i = 0; i < world.ImpactCount; i++) touched |= world.Impacts[i].Body == blade || world.Impacts[i].Other == blade;
            if (now.State == BladeState.Strike || world.Tick - now.Ended < Settled) return false;
            gap = nearest;
            beside = off;
            nearest = -1;
            return !touched && gap <= Worth;
        }
    }

    /// <summary>Notices when a sword that was away is back with its pilot.</summary>
    public sealed class HomeWatch
    {
        const float Near = 2.6f, Away = 5;      // metres from the pilot: at home, and far enough to have been gone
        const int Gone = 30;                    // steps it has to have been out

        int blade, since;
        bool far;

        public void Restart() { since = 0; far = false; }

        /// <summary>Call after every step. True in the step in which the blade is back.</summary>
        public bool Read(Arena world, int blade)
        {
            if (blade != this.blade) { this.blade = blade; Restart(); }
            if (blade < 2 || blade >= 2 + 2 * world.WeaponSlots || world.B[blade] == null) return false;
            float away = (world.B[blade].P - world.B[blade % 2].P).Length();
            if (away > Near) { since++; far |= away > Away; return false; }
            bool back = far && since >= Gone;
            Restart();
            return back;
        }
    }
}
