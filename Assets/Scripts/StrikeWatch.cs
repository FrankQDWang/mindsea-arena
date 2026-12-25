using System.Collections.Generic;
using V = System.Numerics.Vector3;

namespace Mindsea.Game
{
    /// <summary>Pass is fast flight that is neither at the foe nor home: past a foe, or around one.</summary>
    public enum BladeState { Rest, Gather, Strike, Return, Pass }

    /// <summary>
    /// Tells from the world alone what every blade and spell is up to, so that it holds for any technique,
    /// also one created a minute ago. Only the picture and the sound use it.
    /// </summary>
    public sealed class StrikeWatch
    {
        const float Fast = 8, Slow = 5, Closing = 7, Turned = 2;    // m/s
        const float Straight = 0.6f;            // blades that circle at speed are not strikes
        const float AwayFromHand = 1.9f, NearHand = 1.6f;   // metres: a blade that waits farther out is gathering, until it comes near again
        const int Pause = 20;                   // ticks between two launches of one blade

        public struct Blade
        {
            public BladeState State;
            public bool Overhead;               // while gathering: above the pilot rather than behind
            public float Arrival;               // seconds until a striking blade reaches its foe
            public int Launched;                // tick of the last launch
        }

        public Blade[] Blades { get; private set; } = new Blade[0];
        /// <summary>Bodies of the blades that began a strike in the last step.</summary>
        public readonly List<int> Launches = new List<int>();

        public void Restart(Arena world)
        {
            Blades = new Blade[world.B.Length];
            for (int i = 0; i < Blades.Length; i++) Blades[i].Launched = -Pause;
            Launches.Clear();
        }

        /// <summary>Call after every step of the world.</summary>
        public void Read(Arena world)
        {
            Launches.Clear();
            int spells = 2 + 2 * world.WeaponSlots;
            for (int i = 2; i < Blades.Length; i++)
            {
                Body body = world.B[i], pilot = world.B[i % 2], foe = world.B[1 - i % 2];
                if (body == null) { Blades[i].State = BladeState.Rest; continue; }
                V toFoe = foe.P - body.P, approach = body.Velocity - foe.Velocity, fromPilot = body.P - pilot.P;
                float distance = toFoe.Length(), speed = approach.Length(), own = (body.Velocity - pilot.Velocity).Length();
                float closing = distance > 0.01f ? V.Dot(approach, toFoe) / distance : 0;
                bool was = Blades[i].State == BladeState.Strike;
                bool away = fromPilot.Length() > (Blades[i].State == BladeState.Gather ? NearHand : AwayFromHand);
                bool strikes = was ? own > Slow && closing > Turned : own > Fast && closing > Closing && closing > Straight * speed;
                if (i >= spells) strikes = closing > Turned;    // a spell has no hand to rest at
                Blades[i].Arrival = strikes ? distance / closing : 0;
                if (strikes)
                {
                    if (!was && i < spells && world.Tick - Blades[i].Launched >= Pause)
                    {
                        Blades[i].Launched = world.Tick;
                        Launches.Add(i);
                    }
                    Blades[i].State = BladeState.Strike;
                    continue;
                }
                V ahead = foe.P - pilot.P;
                bool gathers = i < spells && own <= Slow && away && V.Dot(fromPilot, ahead) < 0.4f * fromPilot.Length() * ahead.Length();
                bool home = V.Dot(body.Velocity - pilot.Velocity, fromPilot) < -0.5f * own * fromPilot.Length();
                Blades[i].State = own > Slow && away ? home ? BladeState.Return : BladeState.Pass : gathers ? BladeState.Gather : BladeState.Rest;
                Blades[i].Overhead = fromPilot.Y > 0.6f * fromPilot.Length();
            }
        }

        /// <summary>The first gathering blade of a side, or -1.</summary>
        public int Gathering(int side)
        {
            for (int i = 2 + side; i < Blades.Length; i += 2) if (Blades[i].State == BladeState.Gather) return i;
            return -1;
        }
    }
}
