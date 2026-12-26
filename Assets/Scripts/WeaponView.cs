using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// Shows one weapon, so that its state can be told at a glance. Gathering, qi streams into it. Striking, it
    /// leads a broad bright trail. Knocked away, it loses that trail and tumbles. Returning, it comes back hilt first,
    /// tip still on the foe, with a thin faint trail. In flight its trail is bright in the pilot's color while the
    /// foe gets nearer, and turns pale and short as soon as the foe gets farther away. The rush of air follows, higher and lower.
    /// </summary>
    public sealed class WeaponView : MonoBehaviour
    {
        public TrailRenderer trail;
        public GameObject model, gather;
        public SwordLight beacon;
        /// <summary>Whether the person needs to know where on the stage it is: their own sword that is out, or one that comes at them.</summary>
        [System.NonSerialized] public bool placed;
        /// <summary>The way it will fly in the next moment, for a sword whose path is worth drawing, and whether that leads into its foe.</summary>
        [System.NonSerialized] public Vector3? way;
        [System.NonSerialized] public bool meets;
        public bool rolls;                  // a stone turns over in flight, faster the faster it is
        const float FlyingSpeed = 6;
        const float NearView = 8, MostGrown = 3f;     // from this distance on the light around the blade grows, so it stays as easy to find
        AudioSource flight;
        ParticleSystem[] halo, gathering;
        float trailWidth, trailTime, force;
        float toward;                       // 1: it is nearing its foe, -1: it is leaving
        const float Clear = 5;              // m/s at which nearing or leaving is shown in full
        static readonly Color Pale = new Color(0.86f, 0.88f, 0.88f);
        Color qi;
        static readonly int Qi = Shader.PropertyToID("_Qi"), Charge = Shader.PropertyToID("_Charge");
        Renderer[] parts;
        MaterialPropertyBlock block;
        float charge;
        float lamp;                         // how brightly the halo lights what is around it, as it was made
        Camera view;
        const float Bare = 0.22f;           // seconds without a trail after a strike has been stopped
        BladeState before;
        Vector3 lastVelocity, tumbleAxis;
        Quaternion upright;
        Vector3 size;
        bool dropped;
        float fallSpeed, floor, rolled, rolling;
        float bareUntil, tumble;            // tumble: degrees left to turn

        public void Restart(Color qi, GameObject look)
        {
            if (look)
            {
                Destroy(model);
                model = Instantiate(look, transform, false);
            }
            size = model.transform.localScale;
            beacon.Restart(qi, model.transform);
            flight = Sounds.Flight(gameObject);
            trailWidth = trail.widthMultiplier;
            trailTime = trail.time;
            gathering = gather.GetComponentsInChildren<ParticleSystem>();
            halo = System.Array.FindAll(GetComponentsInChildren<ParticleSystem>(), p => p.name.StartsWith("Halo"));
            foreach (ParticleSystem part in halo) if (part.lights.enabled) lamp = part.lights.intensityMultiplier;
            Gathers(false);
            this.qi = qi;
            force = toward = tumble = bareUntil = 0;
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
            beacon.Hide();
            Gathers(false);
            foreach (ParticleSystem part in halo) part.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Sounds.SetSpeed(flight, 0);
            lastVelocity = Vector3.ClampMagnitude(lastVelocity, 5);
            rolled = Vector3.SignedAngle(Vector3.forward, Vector3.ProjectOnPlane(transform.forward, Vector3.up), Vector3.up);
        }

        void Fall()
        {
            float dt = Time.deltaTime;
            model.transform.localScale = Vector3.Lerp(size, model.transform.localScale, Mathf.Exp(-4 * dt));
            bool stage = new Vector2(transform.position.x, transform.position.z).magnitude < Edge;
            floor = stage ? rolls ? 0.24f : Lying : -60;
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

        public void Show(Vector3 position, Vector3 velocity, Vector3 pilotVelocity, Vector3 aim, BladeState state, float closing)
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
            if (rolls) rolling = Mathf.Repeat(rolling + 40 * (velocity - pilotVelocity).magnitude * Time.deltaTime, 360);
            Quaternion rest = Quaternion.AngleAxis(rolling, Vector3.right) * upright;
            model.transform.localRotation = tumble < 1 ? rest : Quaternion.AngleAxis(tumble, tumbleAxis) * rest;
            trail.emitting = flying && Time.time > bareUntil;
            Gathers(state == BladeState.Gather);
            force = Mathf.MoveTowards(force, state == BladeState.Strike ? 1 : 0, 8 * Time.deltaTime);
            toward = Mathf.MoveTowards(toward, flying ? Mathf.Clamp(closing / Clear, -1, 1) : 0, 10 * Time.deltaTime);
            float nears = Mathf.Max(0, toward), leaves = Mathf.Max(0, -toward);
            // The lines cut into the blade fill up while it gathers and burn while it strikes.
            charge = Mathf.MoveTowards(charge, state == BladeState.Strike ? 1 : state == BladeState.Gather ? 0.7f : 0.1f, (state == BladeState.Strike ? 9 : 1.6f) * Time.deltaTime);
            block.SetFloat(Charge, charge);
            foreach (Renderer part in parts) part.SetPropertyBlock(block);
            Color streak = Color.Lerp(qi, Pale, leaves);
            streak.a = Mathf.Lerp(0.3f + 0.4f * nears, 1, force);
            trail.startColor = streak;
            streak.a = 0;
            trail.endColor = streak;
            trail.time = trailTime * Mathf.Lerp(1, 0.55f, leaves);
            if (!view) view = Camera.main;
            float distance = Vector3.Distance(view.transform.position, position), grown = Mathf.Clamp(distance / NearView, 1, MostGrown);
            model.transform.localScale = size * SwordLight.Grown(distance);
            beacon.Show(view, distance, force, placed);
            beacon.Lead(way, meets, distance);
            trail.widthMultiplier = trailWidth * grown * Mathf.Lerp(0.45f + 0.35f * nears, 1.1f, force);
            // At rest close by, only a thin shine on the steel. Far off it keeps its full size, or it could not be found.
            float shine = Mathf.Lerp(0.5f, 1, Mathf.Max(charge, (grown - 1) / (MostGrown - 1)));
            shine *= (1 + 0.3f * nears - 0.4f * leaves) * Mathf.Lerp(1, 0.55f, (grown - 1) / (MostGrown - 1));        // from afar the sword of light takes over
            foreach (ParticleSystem part in halo)
            {
                part.transform.localScale = Vector3.one * grown * shine * 0.8f;
                ParticleSystem.LightsModule lights = part.lights;
                // A blade at rest hangs beside its pilot and would paint the face.
                if (lights.enabled) lights.intensityMultiplier = lamp * Mathf.Lerp(0.12f, 1, Mathf.InverseLerp(0.1f, 0.6f, charge));
            }
            Sounds.SetSpeed(flight, (velocity - pilotVelocity).magnitude, toward);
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
