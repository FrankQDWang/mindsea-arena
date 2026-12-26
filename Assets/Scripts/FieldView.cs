using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// Shows the fields: a ball that swells while it forms and wears through as it runs out. The motes in it are
    /// moved by the field's own script, so what it does to things can be seen: pulls in, throws out, lifts, stills.
    /// </summary>
    public sealed class FieldView : MonoBehaviour
    {
        public const int Count = 70;        // motes in one field
        const float Drift = 2.2f;           // m/s at which a mote sets out
        const float Light = 0.45f;          // metres per second squared for each newton
        const float Drag = 1.2f, Fastest = 9;
        const float WearsOver = 1.4f;       // last seconds in which the ball wears through, if it has not spent itself before

        sealed class Mote { public Vector3 At, Speed; public float Age, Life; public Mind Mind; }

        public Renderer[] shells = new Renderer[2];
        public ParticleSystem[] motes = new ParticleSystem[2];

        static readonly int Tint = Shader.PropertyToID("_Color"), Strength = Shader.PropertyToID("_Strength"), Left = Shader.PropertyToID("_Left");
        readonly Mote[][] all = new Mote[2][];
        readonly string[] scripts = new string[2];
        readonly int[] raised = { -1, -1 };
        readonly Vector3[] aims = new Vector3[2];
        readonly ParticleSystem.Particle[] drawn = new ParticleSystem.Particle[Count];

        void Awake()
        {
            Mesh ball = Ball(72, 36);
            foreach (Renderer shell in shells) shell.GetComponent<MeshFilter>().sharedMesh = ball;
        }

        // Unity's own ball has corners that show in an outline this large.
        static Mesh Ball(int around, int down)
        {
            var points = new Vector3[(around + 1) * (down + 1)];
            var corners = new int[around * down * 6];
            for (int y = 0, i = 0; y <= down; y++)
                for (int x = 0; x <= around; x++, i++)
                {
                    float a = 2 * Mathf.PI * x / around, b = Mathf.PI * y / down;
                    points[i] = new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a)) / 2;
                }
            for (int y = 0, i = 0; y < down; y++)
                for (int x = 0; x < around; x++)
                {
                    int at = y * (around + 1) + x, below = at + around + 1;
                    corners[i++] = at; corners[i++] = at + 1; corners[i++] = below;
                    corners[i++] = below; corners[i++] = at + 1; corners[i++] = below + 1;
                }
            var mesh = new Mesh { name = "Ball", vertices = points, normals = System.Array.ConvertAll(points, p => 2 * p), triangles = corners };
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Show(Arena world, Loadout[] loadouts, Color[] qi)
        {
            for (int side = 0; side < 2; side++)
            {
                bool there = world.HasField(side) && Readings.SpellOut(world, side);
                shells[side].enabled = there;
                if (!there)
                {
                    if (raised[side] >= 0) motes[side].Clear();
                    raised[side] = -1;
                    continue;
                }
                Vector3 center = world.FieldAt[side].ToUnity();
                float formed = Mathf.Clamp01(1 - (world.FieldStart[side] - world.Tick) * Arena.Dt / world.Laws.FieldForm), radius = world.Laws.FieldRadius;
                float left = Mathf.Min(world.FieldLeft[side] / world.Laws.FieldBudget, Mathf.Clamp01((world.FieldEnd[side] - world.Tick) * Arena.Dt / WearsOver));
                shells[side].transform.position = center;
                shells[side].transform.localScale = Vector3.one * (2 * radius * Mathf.Lerp(0.2f, 1, Mathf.Sqrt(formed)));
                shells[side].material.SetColor(Tint, formed < 1 ? Color.Lerp(Color.white, qi[side], formed) : qi[side]);
                shells[side].material.SetFloat(Strength, formed < 1 ? 1.6f : 1);
                shells[side].material.SetFloat(Left, left);
                if (raised[side] != world.FieldEnd[side] && formed <= 1 && world.Tick <= world.FieldStart[side]) Begin(world, side, loadouts[side].Field, center, radius);
                if (all[side] != null && raised[side] >= 0) Move(world, side, center, radius, formed < 1, left, qi[side]);
            }
        }

        void Begin(Arena world, int side, string script, Vector3 center, float radius)
        {
            if (all[side] == null || scripts[side] != script)
            {
                all[side] = new Mote[Count];
                for (int i = 0; i < Count; i++) all[side][i] = new Mote { Mind = Mind.Compile(script) };
                scripts[side] = script;
            }
            raised[side] = world.FieldEnd[side];
            aims[side] = (world.B[1 - side].P - world.B[side].P).ToUnity().normalized;
            foreach (Mote mote in all[side]) { Start(mote, center, radius); mote.Age = Random.value * mote.Life; }
            if (!motes[side].isPlaying) motes[side].Play();
        }

        static void Start(Mote mote, Vector3 center, float radius)
        {
            mote.At = center + Random.insideUnitSphere * (0.95f * radius);
            mote.Speed = Random.onUnitSphere * Drift;
            mote.Age = 0;
            mote.Life = Random.Range(0.7f, 1.3f);
            mote.Mind.Reset();
        }

        void Move(Arena world, int side, Vector3 center, float radius, bool forming, float left, Color qi)
        {
            float passed = Mathf.Min(Time.deltaTime, 1 / 30f);
            for (int i = 0; i < Count; i++)
            {
                Mote mote = all[side][i];
                mote.Age += passed;
                if (mote.Age > mote.Life || (mote.At - center).sqrMagnitude > radius * radius || mote.At.y < 0) Start(mote, center, radius);
                if (forming) mote.Speed = (center - mote.At) * 0.6f;
                else if (passed > 0)
                {
                    Vector3 push = mote.Mind.Step(new View
                    {
                        Home = (center - mote.At).ToCore(), Vel = mote.Speed.ToCore(), Aim = aims[side].ToCore(), Vein = world.Laws.Vein - mote.At.ToCore(),
                        Time = (world.Tick - world.FieldStart[side]) * Arena.Dt, Qi = world.FieldLeft[side] / world.Laws.FieldBudget,
                    }).ToUnity();
                    push = Vector3.ClampMagnitude(push, world.Laws.FieldForce) * Light;
                    mote.Speed = Vector3.ClampMagnitude((mote.Speed + push * passed) * Mathf.Exp(-Drag * passed), Fastest);
                }
                mote.At += mote.Speed * passed;
                float seen = Mathf.Sin(Mathf.PI * Mathf.Clamp01(mote.Age / mote.Life)) * Mathf.Lerp(0.3f, 1, left);
                drawn[i] = new ParticleSystem.Particle
                {
                    position = mote.At, velocity = mote.Speed, startSize = 0.075f, startLifetime = 1, remainingLifetime = 1,
                    startColor = new Color(qi.r, qi.g, qi.b, seen),
                };
            }
            motes[side].SetParticles(drawn, Count);
        }
    }
}
