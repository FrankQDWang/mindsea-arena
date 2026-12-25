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

        public AgentControl(int level) { this.level = level; }

        public InputFrame Read(Arena world, int side)
        {
            InputFrame frame = AgentPilot.Read(world, side);
            float time = world.Tick * Arena.Dt - FirstStrike[level];
            frame.Held = time >= 0 && time % Turn[level] < Strike[level];
            frame.Cast &= world.Tick * Arena.Dt >= FirstCast[level];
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
        readonly BattleCamera view;
        readonly Press strike = new Press(), change = new Press(), cast = new Press();
        bool armed;     // false until the click that started or resumed the fight is let go
        public int Focus = 1;

        /// <summary>
        /// A key that is on while it is down, and for a set time after a tap. A tap on a trackpad can go down
        /// and up within one frame, and a sword that is called back at once hits nobody.
        /// </summary>
        sealed class Press
        {
            float left;
            bool down;
            public bool On => down || left > 0;
            public void Poll(bool began, bool isDown, float tap)
            {
                left = began ? tap : left - Time.deltaTime;
                down = isDown;
            }
            public void Clear() { left = 0; down = false; }
        }

        public PlayerControl(BattleCamera view) { this.view = view; }

        /// <summary>Key presses are read once per rendered frame, so none is lost between world steps.</summary>
        public void Poll(int weaponCount)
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
            // The newer of two taps counts.
            if (right) strike.Clear();
            if (left) change.Clear();
            strike.Poll(left, armed && mouse.leftButton.isPressed || keys.jKey.isPressed, TapStrike);
            change.Poll(right, armed && mouse.rightButton.isPressed || keys.kKey.isPressed, TapStrike);
            cast.Poll(keys.eKey.wasPressedThisFrame, keys.eKey.isPressed, TapCast);
            armed |= !mouse.leftButton.isPressed && !mouse.rightButton.isPressed;
            if (keys.digit1Key.wasPressedThisFrame) Focus = 1;
            if (keys.digit2Key.wasPressedThisFrame && weaponCount > 1) Focus = 2;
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
