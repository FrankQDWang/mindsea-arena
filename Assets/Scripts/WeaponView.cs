using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>Shows one weapon. The tip follows its motion, or the pilot's aim while hovering.</summary>
    public sealed class WeaponView : MonoBehaviour
    {
        public TrailRenderer trail;
        public GameObject model;
        const float FlyingSpeed = 6;
        AudioSource flight;

        public void Restart(Color qi, GameObject look)
        {
            if (look)
            {
                Destroy(model);
                model = Instantiate(look, transform, false);
            }
            flight = Sounds.Flight(gameObject);
            trail.startColor = qi;
            trail.endColor = new Color(qi.r, qi.g, qi.b, 0);
            trail.Clear();
            Effects.Tint(gameObject, qi);
        }

        public void Show(Vector3 position, Vector3 velocity, Vector3 pilotVelocity, Vector3 aim)
        {
            transform.position = position;
            bool flying = (velocity - pilotVelocity).magnitude > FlyingSpeed;
            Vector3 direction = flying ? velocity : aim;
            if (direction.sqrMagnitude > 1e-4f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), 1 - Mathf.Exp(-18 * Time.deltaTime));
            trail.emitting = flying;
            Sounds.SetSpeed(flight, (velocity - pilotVelocity).magnitude);
        }
    }
}
