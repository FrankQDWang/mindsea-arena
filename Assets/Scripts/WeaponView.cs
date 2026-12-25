using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// Shows one weapon, so that its state can be told at a glance. Gathering, qi streams into it. Striking, it
    /// leads a broad bright trail. Returning, it comes back hilt first, tip still on the foe, with a thin faint trail.
    /// </summary>
    public sealed class WeaponView : MonoBehaviour
    {
        public TrailRenderer trail;
        public GameObject model, gather;
        const float FlyingSpeed = 6;
        const float NearView = 8, MostGrown = 2.4f;     // from this distance on the light around the blade grows, so it stays as easy to find
        AudioSource flight;
        ParticleSystem[] halo, gathering;
        float trailWidth, force;
        Color qi;
        Camera view;

        public void Restart(Color qi, GameObject look)
        {
            if (look)
            {
                Destroy(model);
                model = Instantiate(look, transform, false);
            }
            flight = Sounds.Flight(gameObject);
            trailWidth = trail.widthMultiplier;
            gathering = gather.GetComponentsInChildren<ParticleSystem>();
            halo = System.Array.FindAll(GetComponentsInChildren<ParticleSystem>(), p => p.name.StartsWith("Halo"));
            Gathers(false);
            this.qi = qi;
            force = 0;
            trail.Clear();
            Effects.Tint(gameObject, qi);
        }

        public void Show(Vector3 position, Vector3 velocity, Vector3 pilotVelocity, Vector3 aim, BladeState state)
        {
            transform.position = position;
            bool flying = (velocity - pilotVelocity).magnitude > FlyingSpeed;
            Vector3 direction = flying && state != BladeState.Return ? velocity : aim;
            if (direction.sqrMagnitude > 1e-4f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), 1 - Mathf.Exp(-18 * Time.deltaTime));
            trail.emitting = flying;
            Gathers(state == BladeState.Gather);
            force = Mathf.MoveTowards(force, state == BladeState.Strike ? 1 : 0, 8 * Time.deltaTime);
            trail.startColor = new Color(qi.r, qi.g, qi.b, Mathf.Lerp(0.3f, 1, force));
            trail.endColor = new Color(qi.r, qi.g, qi.b, 0);
            if (!view) view = Camera.main;
            float grown = Mathf.Clamp(Vector3.Distance(view.transform.position, position) / NearView, 1, MostGrown);
            trail.widthMultiplier = trailWidth * grown * Mathf.Lerp(0.35f, 1.25f, force);
            foreach (ParticleSystem part in halo) part.transform.localScale = Vector3.one * grown;
            Sounds.SetSpeed(flight, (velocity - pilotVelocity).magnitude);
        }

        void Gathers(bool on)
        {
            foreach (ParticleSystem part in gathering)
            {
                ParticleSystem.EmissionModule emission = part.emission;
                emission.enabled = on;
            }
        }
    }
}
