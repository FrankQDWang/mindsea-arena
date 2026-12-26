using System;
using V = System.Numerics.Vector3;

namespace Mindsea.Game
{
    /// <summary>
    /// The partner who teaches the second key: sends one slow sword after the other until the person has stopped
    /// one of them with the key. It is only used with kits whose key does stop a sword, which is tried out first.
    /// </summary>
    public sealed class Sparring : IPilotControl
    {
        const int Pause = 100, Longest = 180;       // steps between two swords, and for which one of them flies
        const int Enough = 5;                       // swords after which the lesson goes on in any case

        /// <summary>Flies straight at the foe while the key is down, else waits above the partner's head.</summary>
        const string Technique = @"mindsea/2
speed num 11
toward unit foe
rush scale toward speed
cut add rush drift
ease num 3
spot add home up
slow scale spot ease
rest add slow pilot
want select held cut rest
error sub want vel
gain num 14
force scale error gain
push force
";
        public static Weapon Sword => new Weapon(Material.LightSword, Technique);

        readonly Func<bool> key;
        int step, sent;
        bool flies, pressed;

        /// <summary>Whether swords are to come now.</summary>
        public bool Wanted;
        /// <summary>Whether the person has stopped or dodged one with the key.</summary>
        public bool Stopped { get; private set; }
        public bool Over => Stopped || sent >= Enough;

        /// <param name="key">Whether the person's second key is on.</param>
        public Sparring(Func<bool> key) { this.key = key; }

        public InputFrame Read(Arena world, int side)
        {
            step++;
            if (flies)
            {
                pressed |= key();
                int met = Met(world, side);
                if (met >= 0 || step > Longest)
                {
                    Stopped |= pressed && met != 1 - side;
                    flies = false;
                    step = 0;
                    sent++;
                }
            }
            else if (Wanted && !Over && step > Pause)
            {
                flies = true;
                pressed = false;
                step = 0;
            }
            return new InputFrame { Aim = world.B[1 - side].P - world.B[side].P, Focus = 1, Held = flies };
        }

        // The foe or a weapon of theirs that the sword of this side has just met, or -1.
        static int Met(Arena world, int side)
        {
            int sword = 2 + side, found = -1;
            for (int i = 0; i < world.ImpactCount; i++)
            {
                Impact hit = world.Impacts[i];
                int other = hit.Body == sword ? hit.Other : hit.Other == sword ? hit.Body : -1;
                if (other < 0 || other % 2 == side) continue;
                if (other < 2) return other;
                found = other;
            }
            return found;
        }

        /// <summary>
        /// Whether the second key of a kit stops the partner's sword when it is pressed a moment after the sword has
        /// left, and the sword mostly gets through without it. Takes a few milliseconds.
        /// </summary>
        public static bool Teaches(Laws laws, Loadout kit) => Stops(laws, kit, true) >= 8 && Stops(laws, kit, false) <= 4;

        /// <summary>How many of twelve swords do not reach the pilot.</summary>
        public static int Stops(Laws laws, Loadout kit, bool presses)
        {
            const int Settle = 60, Reaction = 18;
            int stopped = 0;
            foreach (float distance in new[] { 8f, 10f, 12f, 14f })
                foreach (float above in new[] { 0f, 2f, 4f })
                {
                    var world = new Arena(laws, kit, new Loadout("陪练", new[] { Sword }));
                    Spawn.Place(world, distance);
                    world.B[0].P += above * V.UnitY;
                    int met = -1;
                    for (int i = 0; i < Settle + Longest && met < 0; i++)
                    {
                        V aim = V.Normalize(world.B[1].P - world.B[0].P);
                        world.Step(new InputFrame { Aim = aim, Focus = 1, Alt = presses && i >= Settle + Reaction }, new InputFrame { Aim = -aim, Focus = 1, Held = i >= Settle });
                        met = Met(world, 1);
                    }
                    if (met != 0) stopped++;
                }
            return stopped;
        }
    }
}
