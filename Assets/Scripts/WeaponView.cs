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
        const float NearView = 8, MostGrown = 3f;     // from this distance on the light around the blade grows, so it stays as easy to find
        AudioSource flight;
        ParticleSystem[] halo, gathering;
        float trailWidth, force;
        Color qi;
        static readonly int Qi = Shader.PropertyToID("_Qi"), Charge = Shader.PropertyToID("_Charge");
        Renderer[] parts;
        MaterialPropertyBlock block;
        float charge;
        Camera view;
        const float Bare = 0.22f;           // seconds without a trail after a strike has been stopped
        BladeState before;
        Vector3 lastVelocity, tumbleAxis;
        Quaternion upright;
        bool dropped;
        float fallSpeed, floor, rolled;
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
            parts = model.GetComponentsInChildren<Renderer>();
            block = new MaterialPropertyBlock();
            block.SetColor(Qi, qi);
            charge = 0;
            trail.Clear();
            Effects.Tint(gameObject, qi);
        }

        const float Edge = 17.5f, Lying = 0.05f;    // where the stage ends, and how high a blade lies on it

        /// <summary>Its pilot is beaten: nobody holds it up any more. Only the picture falls.</summary>
        public void Drop()
        {
            if (dropped) return;
            dropped = true;
            trail.emitting = false;
            Gathers(false);
            foreach (ParticleSystem part in halo) part.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Sounds.SetSpeed(flight, 0);
            lastVelocity = Vector3.ClampMagnitude(lastVelocity, 5);
            rolled = Vector3.SignedAngle(Vector3.forward, Vector3.ProjectOnPlane(transform.forward, Vector3.up), Vector3.up);
        }

        void Fall()
        {
            float dt = Time.deltaTime;
            bool stage = new Vector2(transform.position.x, transform.position.z).magnitude < Edge;
            floor = stage ? Lying : -60;
            charge = Mathf.MoveTowards(charge, 0, 1.5f * dt);
            block.SetFloat(Charge, charge);
            foreach (Renderer part in parts) part.SetPropertyBlock(block);
            if (transform.position.y <= floor + 0.001f && Mathf.Abs(fallSpeed) < 0.6f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, rolled, 90), 1 - Mathf.Exp(-14 * dt));
                return;
            }
            fallSpeed -= 11 * dt;
            transform.position += (lastVelocity + Vector3.up * fallSpeed) * dt;
            // It tips over, clatters once or twice and lies flat.
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(transform.position.y > 0.6f ? 50 : 0, rolled += 40 * dt, 90), 1 - Mathf.Exp(-5 * dt));
            lastVelocity *= Mathf.Exp(-1.2f * dt);
            if (transform.position.y > floor) return;
            transform.position = new Vector3(transform.position.x, floor, transform.position.z);
            fallSpeed = -0.32f * fallSpeed;
            lastVelocity *= 0.4f;
        }

        public void Show(Vector3 position, Vector3 velocity, Vector3 pilotVelocity, Vector3 aim, BladeState state)
        {
            if (dropped) { Fall(); return; }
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
            // The lines cut into the blade fill up while it gathers and burn while it strikes.
            charge = Mathf.MoveTowards(charge, state == BladeState.Strike ? 1 : state == BladeState.Gather ? 0.7f : 0.1f, (state == BladeState.Strike ? 9 : 1.6f) * Time.deltaTime);
            block.SetFloat(Charge, charge);
            foreach (Renderer part in parts) part.SetPropertyBlock(block);
            trail.startColor = new Color(qi.r, qi.g, qi.b, Mathf.Lerp(0.3f, 1, force));
            trail.endColor = new Color(qi.r, qi.g, qi.b, 0);
            if (!view) view = Camera.main;
            float grown = Mathf.Clamp(Vector3.Distance(view.transform.position, position) / NearView, 1, MostGrown);
            trail.widthMultiplier = trailWidth * grown * Mathf.Lerp(0.35f, 1.25f, force);
            // At rest close by, only a thin shine on the steel. Far off it keeps its full size, or it could not be found.
            float shine = Mathf.Lerp(0.5f, 1, Mathf.Max(charge, (grown - 1) / (MostGrown - 1)));
            foreach (ParticleSystem part in halo) part.transform.localScale = Vector3.one * grown * shine;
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
                left.time *= 0.4f;      // cut off from its blade, the streak is gone in a moment
                left.startColor = new Color(qi.r, qi.g, qi.b, 0.45f);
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
