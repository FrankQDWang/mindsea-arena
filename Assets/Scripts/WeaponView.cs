using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// Shows one weapon, so that its state can be told at a glance. Gathering, qi streams into it. Striking, it
    /// leads a broad bright trail. Knocked away, it loses that trail and tumbles. Returning, it comes back hilt first,
    /// tip still on the foe, with a thin faint trail.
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
        const float Bare = 0.22f;           // seconds without a trail after a strike has been stopped
        BladeState before;
        Vector3 lastVelocity, tumbleAxis;
        Quaternion upright;
        float bareUntil, tumble;            // tumble: degrees left to turn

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
            force = tumble = bareUntil = 0;
            before = BladeState.Rest;
            lastVelocity = Vector3.zero;
            upright = model.transform.localRotation;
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
            // It was striking, and something has thrown it off its way.
            if (before == BladeState.Strike && state != BladeState.Strike && lastVelocity.sqrMagnitude > 1 && Vector3.Dot(velocity, lastVelocity) < 0.5f * lastVelocity.sqrMagnitude) Break(velocity - lastVelocity);
            before = state;
            if (Time.deltaTime > 0) lastVelocity = Vector3.Lerp(velocity, lastVelocity, Mathf.Exp(-12 * Time.deltaTime));
            tumble *= Mathf.Exp(-7 * Time.deltaTime);
            model.transform.localRotation = tumble < 1 ? upright : Quaternion.AngleAxis(tumble, tumbleAxis) * upright;
            trail.emitting = flying && Time.time > bareUntil;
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

        // The trail so far stays behind and fades by itself. The blade goes on without one for a moment.
        void Break(Vector3 kick)
        {
            var points = new Vector3[trail.positionCount];
            int count = trail.GetPositions(points);
            if (count > 1)
            {
                TrailRenderer left = Instantiate(trail, trail.transform.position, trail.transform.rotation);
                left.Clear();
                left.AddPositions(points);
                left.emitting = false;
                Destroy(left.gameObject, left.time + 0.1f);
            }
            trail.Clear();
            bareUntil = Time.time + Bare;
            tumbleAxis = Vector3.Cross(transform.InverseTransformDirection(kick), Vector3.forward);
            tumbleAxis = tumbleAxis.sqrMagnitude > 1e-3f ? tumbleAxis.normalized : Vector3.right;
            tumble = 360;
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
