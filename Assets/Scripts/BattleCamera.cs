using UnityEngine;
using UnityEngine.InputSystem;

namespace Mindsea.Game
{
    /// <summary>Over-the-shoulder camera for the player, side view of both pilots when watching.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class BattleCamera : MonoBehaviour
    {
        public float sensitivity = 0.12f;
        public Vector3 shoulder = new Vector3(0.9f, 0.75f, -4.2f);
        public float watchRadius = 15;  // inside the ring of pillars, so none stands in front of the view
        public float lockSharpness = 9;
        public Vector2 lockLead = new Vector2(24, 16);  // how far the mouse can aim off a locked opponent, degrees
        public float leadReturn = 1.2f;

        public float Yaw { get; private set; }
        public bool Locked { get; set; } = true;
        /// <summary>True while the mouse belongs to the battle: hidden, and turning the view.</summary>
        public bool MouseCaptured
        {
            get => captured;
            set { captured = value; Cursor.lockState = value ? CursorLockMode.Locked : CursorLockMode.None; }
        }

        bool captured;
        float pitch = 8;
        Vector2 lead;

        public Ray CenterRay => new Ray(transform.position, transform.forward);

        void OnApplicationFocus(bool focused) { if (!focused) MouseCaptured = false; }

        public void Face(Vector3 direction)
        {
            Yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            pitch = 6;
            lead = Vector2.zero;
        }

        /// <summary>
        /// Locked, the view keeps turning toward the opponent and the mouse aims ahead of them, so
        /// leading a moving target is still up to the player. Unlocked, the mouse turns the view.
        /// </summary>
        public void Follow(Vector3 pilot, Vector3 foe, Pillar[] pillars)
        {
            Vector2 mouse = Mouse.current != null && MouseCaptured
                ? Mouse.current.delta.ReadValue() * sensitivity : Vector2.zero;
            if (Locked)
            {
                lead = (lead + mouse) * Mathf.Exp(-leadReturn * Time.deltaTime);
                lead = new Vector2(Mathf.Clamp(lead.x, -lockLead.x, lockLead.x), Mathf.Clamp(lead.y, -lockLead.y, lockLead.y));
                Vector3 toFoe = foe - (pilot + Quaternion.Euler(pitch, Yaw, 0) * shoulder);
                float turn = 1 - Mathf.Exp(-lockSharpness * Time.deltaTime);
                float flat = new Vector2(toFoe.x, toFoe.z).magnitude;
                // Straight above or below there is no heading to follow, so keep the current one.
                if (flat > 0.5f) Yaw = Mathf.LerpAngle(Yaw, Mathf.Atan2(toFoe.x, toFoe.z) * Mathf.Rad2Deg + lead.x, turn);
                pitch = Mathf.Lerp(pitch, -Mathf.Atan2(toFoe.y, flat) * Mathf.Rad2Deg - lead.y, turn);
            }
            else
            {
                Yaw += mouse.x;
                pitch -= mouse.y;
            }
            pitch = Mathf.Clamp(pitch, -80, 80);
            Quaternion rotation = Quaternion.Euler(pitch, Yaw, 0);
            Place(pilot + rotation * shoulder * Clear(pilot, rotation * shoulder, pillars), rotation);
        }

        /// <summary>Stands to the side of the line between the pilots, so both stay in view.</summary>
        public void Watch(Vector3 a, Vector3 b, bool cut)
        {
            Vector3 middle = (a + b) / 2, line = Vector3.ProjectOnPlane(b - a, Vector3.up);
            Vector3 side = Vector3.Cross(Vector3.up, line).normalized;
            if (side == Vector3.zero) side = Vector3.ProjectOnPlane(transform.position - middle, Vector3.up).normalized;
            if (!cut && Vector3.Dot(side, transform.position - middle) < 0) side = -side;
            // Far enough to hold both pilots from any angle, because they circle faster than the camera does.
            // Where the ring leaves too little room, the rest of the distance is taken as height.
            float distance = (b - a).magnitude * 0.7f + 3.5f;
            Vector3 goal = middle + side * distance;
            Vector2 flat = Vector2.ClampMagnitude(new Vector2(goal.x, goal.z), watchRadius);
            float level = new Vector2(flat.x - middle.x, flat.y - middle.z).magnitude;
            float height = Mathf.Max(distance * 0.25f, Mathf.Sqrt(Mathf.Max(0, distance * distance - level * level)));
            goal = new Vector3(flat.x, middle.y + height, flat.y);

            // It hurries when the pilots are about to leave the picture on both sides.
            float spread = Mathf.InverseLerp(45, 70, Vector3.Angle(a - transform.position, b - transform.position));
            float move = cut ? 1 : 1 - Mathf.Exp(-Mathf.Lerp(1.6f, 6, spread) * Time.deltaTime);
            Vector3 position = Apart(Vector3.Lerp(transform.position, goal, move), middle, a, b);
            Quaternion toBoth = Quaternion.LookRotation((a - position).normalized + (b - position).normalized);
            float behind = Mathf.InverseLerp(4, 14, Quaternion.Angle(transform.rotation, toBoth));
            Place(position, Quaternion.Slerp(transform.rotation, toBoth, cut ? 1 : 1 - Mathf.Exp(-Mathf.Lerp(5, 25, behind) * Time.deltaTime)));
            Yaw = transform.eulerAngles.y;
        }

        // Backs off, and up where the ring ends, just as far as it takes to see both pilots at once.
        Vector3 Apart(Vector3 from, Vector3 middle, Vector3 a, Vector3 b)
        {
            const float widest = 62, most = 14;     // degrees, metres
            Vector3 away = (from - middle + Vector3.up).normalized;
            Vector3 At(float back)
            {
                Vector3 at = from + away * back;
                Vector2 flat = Vector2.ClampMagnitude(new Vector2(at.x, at.z), watchRadius);
                return new Vector3(flat.x, at.y + new Vector2(at.x - flat.x, at.z - flat.y).magnitude, flat.y);
            }
            bool Fits(Vector3 at) => Vector3.Angle(a - at, b - at) <= widest;
            if (Fits(from)) return from;
            float near = 0, far = most;
            for (int i = 0; i < 12; i++)
            {
                float half = (near + far) / 2;
                if (Fits(At(half))) far = half; else near = half;
            }
            return At(far);
        }

        // How much of the way from the pilot to the camera is free of pillars, 0 to 1.
        static float Clear(Vector3 pilot, Vector3 offset, Pillar[] pillars)
        {
            float free = 1;
            foreach (Pillar pillar in pillars)
            {
                float half = pillar.Height / 2;
                Vector3 center = pillar.Foot.ToUnity() + Vector3.up * half;
                free = Mathf.Min(free, Arena.Contact((pilot - center).ToCore(), offset.ToCore(), pillar.Radius + 0.3f, half));
            }
            return Mathf.Max(free, 0.15f);
        }

        void Place(Vector3 position, Quaternion rotation)
        {
            position.y = Mathf.Max(position.y, 0.35f);
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
