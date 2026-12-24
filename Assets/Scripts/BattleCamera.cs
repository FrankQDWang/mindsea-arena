using UnityEngine;
using UnityEngine.InputSystem;

namespace Mindsea.Game
{
    /// <summary>Over-the-shoulder camera for the player, slow orbit around both pilots when watching.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class BattleCamera : MonoBehaviour
    {
        public float sensitivity = 0.12f;
        public Vector3 shoulder = new Vector3(0.9f, 0.75f, -4.2f);
        public float orbitSpeed = 8;
        public float lockSharpness = 9;
        public Vector2 lockLead = new Vector2(24, 16);  // how far the mouse can aim off a locked opponent, degrees
        public float leadReturn = 1.2f;

        public float Yaw { get; private set; }
        public bool Locked { get; set; } = true;
        float pitch = 8;
        Vector2 lead;

        public Ray CenterRay => new Ray(transform.position, transform.forward);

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
        public void Follow(Vector3 pilot, Vector3 foe)
        {
            Vector2 mouse = Mouse.current != null && Cursor.lockState == CursorLockMode.Locked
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
            Place(pilot + rotation * shoulder, rotation);
        }

        public void Watch(Vector3 a, Vector3 b)
        {
            Yaw += orbitSpeed * Time.unscaledDeltaTime;
            Vector3 middle = (a + b) / 2;
            float distance = Mathf.Clamp((a - b).magnitude * 0.9f + 6, 9, 24);
            Quaternion rotation = Quaternion.Euler(16, Yaw, 0);
            Place(middle - rotation * Vector3.forward * distance, rotation);
        }

        void Place(Vector3 position, Quaternion rotation)
        {
            position.y = Mathf.Max(position.y, 0.35f);
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
