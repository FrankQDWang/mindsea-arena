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

        public float Yaw { get; private set; }
        float pitch = 8;

        public Ray CenterRay => new Ray(transform.position, transform.forward);

        public void Face(Vector3 direction)
        {
            Yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            pitch = 6;
        }

        public void Follow(Vector3 pilot)
        {
            if (Mouse.current != null && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 delta = Mouse.current.delta.ReadValue() * sensitivity;
                Yaw += delta.x;
                pitch = Mathf.Clamp(pitch - delta.y, -75, 75);
            }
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
