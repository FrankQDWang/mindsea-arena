using V = System.Numerics.Vector3;

namespace Mindsea.Game
{
    /// <summary>What has become of the second key.</summary>
    public enum ChangeStep
    {
        /// <summary>The key is not on.</summary>
        Off,
        /// <summary>It is on, and changes nothing at this moment.</summary>
        Heard,
        /// <summary>It is on and changes nothing, while the blade is still on its way to the foe.</summary>
        Striking,
        /// <summary>The blade or the pilot does something else because of it.</summary>
        Acting,
    }

    /// <summary>
    /// Follows the second key from the finger to the blade, by asking the techniques what they would do with
    /// and without it. It says what is so now, and never what will come of it.
    /// </summary>
    public sealed class ChangeWatch
    {
        const float Same = 0.1f;        // of the larger of two pushes
        const int Keep = 24;            // steps for which an effect is still shown, so that the word can be read
        const int ClashKeep = 30;
        int acted, clashed;

        public ChangeStep Now { get; private set; }
        /// <summary>Whether the key makes a difference at this moment, pressed or not.</summary>
        public bool Matters { get; private set; }

        public void Restart() { Now = ChangeStep.Off; Matters = false; acted = clashed = -1000; }

        /// <summary>Call right before a step, with the input for it. True when the answer has changed.</summary>
        public bool Read(Arena world, InputFrame frame, StrikeWatch blades)
        {
            ChangeStep was = Now;
            int blade = 2 * frame.Focus;
            Matters = Differs(world, 0, frame) || blade < 2 + 2 * world.WeaponSlots && Differs(world, blade, frame);
            if (!frame.Alt)
            {
                acted = -1000;
                Now = ChangeStep.Off;
            }
            else
            {
                if (Matters) acted = world.Tick;
                Now = world.Tick - acted < Keep ? ChangeStep.Acting
                    : blade < blades.Blades.Length && Readings.Linked(world, blade) && blades.Blades[blade].State == BladeState.Strike ? ChangeStep.Striking : ChangeStep.Heard;
            }
            return Now != was;
        }

        static bool Differs(Arena world, int body, InputFrame frame)
        {
            frame.Alt = true;
            V with = world.Ask(body, frame);
            frame.Alt = false;
            V without = world.Ask(body, frame);
            float larger = System.Math.Max(with.Length(), without.Length());
            return larger > 0.01f && (with - without).Length() > Same * larger;
        }

        /// <summary>Call right after a step. True when the person's blade has just met one of the foe's.</summary>
        public bool ReadClash(Arena world, int focus)
        {
            int blade = 2 * focus, end = 2 + 2 * world.WeaponSlots;
            for (int i = 0; i < world.ImpactCount; i++)
            {
                Impact hit = world.Impacts[i];
                int other = hit.Body == blade ? hit.Other : hit.Other == blade ? hit.Body : -1;
                if (other < 2 || other >= end || (other & 1) == 0) continue;
                bool fresh = world.Tick - clashed >= ClashKeep;
                if (fresh) clashed = world.Tick;
                return fresh;
            }
            return false;
        }

        /// <summary>How long ago the blades met, from 0 to 1, or -1 when it is over.</summary>
        public float Clashing(Arena world) => world.Tick - clashed < ClashKeep ? (world.Tick - clashed) / (float)ClashKeep : -1;
    }
}
