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

    /// <summary>Faces the opponent and keeps the main key held. All judgement lives in its techniques.</summary>
    public sealed class AgentControl : IPilotControl
    {
        public InputFrame Read(Arena world, int side)
        {
            Vector3 toFoe = (world.B[1 - side].P - world.B[side].P).ToUnity();
            return new InputFrame { Aim = toFoe.normalized.ToCore(), Held = true };
        }
    }

    public sealed class PlayerControl : IPilotControl
    {
        const float FreeAimDistance = 30, AimAssistRadius = 1.5f;
        readonly BattleCamera view;
        public int Focus = 1;

        public PlayerControl(BattleCamera view) { this.view = view; }

        /// <summary>Key presses are read once per rendered frame, so none is lost between world steps.</summary>
        public void Poll(int weaponCount)
        {
            Keyboard keys = Keyboard.current;
            if (keys == null) return;
            if (keys.digit1Key.wasPressedThisFrame) Focus = 1;
            if (keys.digit2Key.wasPressedThisFrame && weaponCount > 1) Focus = 2;
        }

        public InputFrame Read(Arena world, int side)
        {
            Keyboard keys = Keyboard.current;
            Mouse mouse = Mouse.current;
            Vector3 pilot = world.B[side].P.ToUnity();
            var frame = new InputFrame { Aim = AimFrom(pilot, world.B[1 - side].P.ToUnity()).ToCore(), Focus = Focus };
            if (keys == null || mouse == null || Cursor.lockState != CursorLockMode.Locked) return frame;

            Quaternion heading = Quaternion.Euler(0, view.Yaw, 0);
            Vector3 stick = heading * new Vector3(Axis(keys.dKey.isPressed, keys.aKey.isPressed), 0, Axis(keys.wKey.isPressed, keys.sKey.isPressed));
            stick.y = Axis(keys.spaceKey.isPressed, keys.leftShiftKey.isPressed);
            frame.Move = Vector3.ClampMagnitude(stick, 1).ToCore();
            frame.Held = mouse.leftButton.isPressed;
            frame.Alt = mouse.rightButton.isPressed;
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
