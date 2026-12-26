using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mindsea.Game
{
    public static class Vectors
    {
        public static Vector3 ToUnity(this System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);
        public static System.Numerics.Vector3 ToCore(this Vector3 v) => new System.Numerics.Vector3(v.x, v.y, v.z);
    }

    /// <summary>Whoever decides what a pilot does: a person, an agent, or later a replay.</summary>
    public interface IPilotControl
    {
        InputFrame Read(Arena world, int side);
    }

    /// <summary>
    /// The engine's agent, which holds the main key all the time, slowed down for the lower levels: it waits
    /// before the first strike, strikes in turns, and casts late or never. What a strike does is still up to
    /// the technique, so a technique that ignores the key fights the same at every level.
    /// </summary>
    public sealed class AgentControl : IPilotControl
    {
        public static readonly string[] Levels = { "入门", "普通", "高手" };
        static readonly float[] FirstStrike = { 4, 2, 0 }, FirstCast = { float.PositiveInfinity, 6, 0 };
        static readonly float[] Turn = { 6, 3.5f, 1 }, Strike = { 0.7f, 1.4f, 1 };
        readonly int level;
        readonly Nerves.SpellKey spell = new Nerves.SpellKey();

        public AgentControl(int level) { this.level = level; }

        public InputFrame Read(Arena world, int side)
        {
            InputFrame frame = AgentPilot.Read(world, side);
            float time = world.Tick * Arena.Dt - FirstStrike[level];
            frame.Held = time >= 0 && time % Turn[level] < Strike[level];
            frame.Cast = spell.Press(frame.Cast, side, world.Tick) && world.Tick * Arena.Dt >= FirstCast[level];
            return frame;
        }
    }

    /// <summary>Presses what was pressed in a saved fight.</summary>
    public sealed class ReplayControl : IPilotControl
    {
        readonly InputFrame[] frames;
        public ReplayControl(InputFrame[] frames) { this.frames = frames; }
        public InputFrame Read(Arena world, int side) => world.Tick < frames.Length ? frames[world.Tick] : default;
    }

    /// <summary>Presses nothing. A body technique may still move it.</summary>
    public sealed class IdleControl : IPilotControl
    {
        public InputFrame Read(Arena world, int side)
        {
            return new InputFrame { Aim = (world.B[1 - side].P - world.B[side].P) };
        }
    }

    public sealed class PlayerControl : IPilotControl
    {
        const float FreeAimDistance = 30, AimAssistRadius = 1.5f;
        const float TapStrike = 0.8f, TapCast = 0.1f;     // seconds that a short tap counts for
        // A press of the second key is a tap only up to this many seconds. Letting go after a longer one counts at once.
        const float QuickChange = 0.25f;
        readonly BattleCamera view;
        readonly Press strike = new Press(), change = new Press(), cast = new Press();
        readonly HashSet<string> fingers = new HashSet<string>();     // keys that are down
        readonly bool taps;     // whether a short tap counts longer than the finger was down
        bool armed;     // false until the click that started or resumed the fight is let go
        public int Focus = 1;
        /// <summary>How much longer each key counts: 1 while it is down, then falling to 0.</summary>
        public float Strike => strike.Share(TapStrike);
        public bool ChangeDown => change.On;
        /// <summary>Whether the second key is on only because it was tapped, with no finger on it any more.</summary>
        public bool ChangeRunsOut => change.On && !change.Down;
        public float Change => change.Share(TapStrike);
        /// <summary>What the fingers did since the list was last cleared, for the record of the fight.</summary>
        public readonly List<string> Fingers = new List<string>();

        /// <summary>
        /// A key that is on while it is down, and for a set time after a tap. A tap on a trackpad can go down
        /// and up within one frame, and a sword that is called back at once hits nobody.
        /// </summary>
        sealed class Press
        {
            float left, held;
            bool down, parted;
            public bool Down => down;
            public bool On => (down || left > 0) && !parted;
            public float Share(float tap) => down ? 1 : Mathf.Clamp01(left / tap);
            /// <param name="quick">How long a press may last and still be a tap.</param>
            /// <param name="part">Whether a new press while a tap still counts is a press of its own.</param>
            public void Poll(bool began, bool isDown, float tap, float quick, bool part)
            {
                if (began)
                {
                    parted |= part && left > 0 && !down;
                    held = 0;
                }
                else if (down) held += Time.deltaTime;
                left = began ? tap : down && !isDown && held > quick ? 0 : left - Time.deltaTime;
                down = isDown;
            }
            /// <summary>Call after a step of the world: it has seen the key off between two presses.</summary>
            public void Seen() { parted = false; }
            /// <summary>Forgets a tap, but not a finger that is still on the key.</summary>
            public void DropTap() { left = 0; }
            public void Clear() { left = 0; down = parted = false; }
        }

        readonly Part[] weapons;

        public PlayerControl(BattleCamera view, Part[] weapons, bool taps = true)
        {
            this.weapons = weapons;
            for (int i = weapons.Length; i > 0; i--) if (weapons[i - 1].TakesKeys) Focus = i;
            this.view = view;
            this.taps = taps;
        }

        /// <summary>Key presses are read once per rendered frame, so none is lost between world steps.</summary>
        public void Poll()
        {
            Keyboard keys = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keys == null || mouse == null || !view.MouseCaptured)
            {
                strike.Clear();
                change.Clear();
                cast.Clear();
                armed = false;
                return;
            }
            bool left = armed && mouse.leftButton.wasPressedThisFrame || keys.jKey.wasPressedThisFrame, right = armed && mouse.rightButton.wasPressedThisFrame || keys.kKey.wasPressedThisFrame;
            // A tap was meant for the weapon that was in hand then. A key that is held down goes along to the next one.
            int chosen = keys.digit1Key.wasPressedThisFrame ? 1 : keys.digit2Key.wasPressedThisFrame && weapons.Length > 1 ? 2 : Focus;
            if (!weapons[chosen - 1].TakesKeys) chosen = Focus;     // one that acts on its own: selecting it would only silence the other one
            if (chosen != Focus)
            {
                strike.DropTap();
                change.DropTap();
                Focus = chosen;
            }
            // The newer of two taps counts, unless the weapon does not listen to that key.
            if (right && weapons[Focus - 1].Uses("alt")) strike.Clear();
            if (left && weapons[Focus - 1].Uses("held")) change.Clear();
            Follow("left", strike, left, armed && mouse.leftButton.isPressed || keys.jKey.isPressed, TapStrike, float.PositiveInfinity, false);
            Follow("right", change, right, armed && mouse.rightButton.isPressed || keys.kKey.isPressed, TapStrike, QuickChange, true);
            Follow("cast", cast, keys.eKey.wasPressedThisFrame, keys.eKey.isPressed, TapCast, float.PositiveInfinity, false);
            armed |= !mouse.leftButton.isPressed && !mouse.rightButton.isPressed;
        }

        void Follow(string name, Press key, bool began, bool isDown, float tap, float quick, bool part)
        {
            bool was = fingers.Contains(name);
            if (began) Fingers.Add("press," + name);
            if (isDown) fingers.Add(name); else fingers.Remove(name);
            if (!isDown && (was || began)) Fingers.Add("release," + name);
            key.Poll(began, isDown, taps ? tap : 0, quick, part);
        }

        public InputFrame Read(Arena world, int side)
        {
            Keyboard keys = Keyboard.current;
            Vector3 pilot = world.B[side].P.ToUnity();
            var frame = new InputFrame { Aim = AimFrom(pilot, world.B[1 - side].P.ToUnity()).ToCore(), Focus = Focus };
            if (keys == null || !view.MouseCaptured) return frame;

            Quaternion heading = Quaternion.Euler(0, view.Yaw, 0);
            Vector3 stick = heading * new Vector3(Axis(keys.dKey.isPressed, keys.aKey.isPressed), 0, Axis(keys.wKey.isPressed, keys.sKey.isPressed));
            stick.y = Axis(keys.spaceKey.isPressed, keys.leftShiftKey.isPressed);
            frame.Move = Vector3.ClampMagnitude(stick, 1).ToCore();
            frame.Held = strike.On;
            frame.Alt = change.On;
            change.Seen();
            frame.Cast = cast.On;
            return frame;
        }

        // The crosshair is offset from the pilot, so aim at the point under it, not along the camera.
        Vector3 AimFrom(Vector3 pilot, Vector3 foe)
        {
            Ray ray = view.CenterRay;
            float along = Vector3.Dot(foe - ray.origin, ray.direction);
            bool onFoe = along > 0 && (ray.GetPoint(along) - foe).magnitude < AimAssistRadius;
            return (ray.GetPoint(onFoe ? along : FreeAimDistance) - pilot).normalized;
        }

        static float Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);
    }
}
