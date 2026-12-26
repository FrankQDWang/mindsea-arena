using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// Shows the fields: a ball that swells while it forms and wears through as it runs out, on a seal. What is drawn on both
    /// follows from what the field does, see <see cref="FieldNature"/>. The motes and the threads in it are moved by the field's own
    /// script, so what it does to things can be seen: pulls in, throws out, lifts, stills.
    /// </summary>
    public sealed class FieldView : MonoBehaviour
    {
        public const int Count = 64;        // motes in one field
        public const int Threads = 9, Puffs = 9;
        const float Drift = 2.2f;           // m/s at which a mote sets out
        const float Light = 0.45f;          // metres per second squared for each newton
        const float Drag = 1.2f, Fastest = 9;
        const float WearsOver = 1.4f;       // last seconds in which the ball wears through, if it has not spent itself before
        const float Low = 0.62f;            // how far below the middle the seal lies, as a share of the radius, unless the floor is nearer
        const float Asks = 0.1f;            // seconds between two looks at what the field does

        sealed class Mote { public Vector3 At, Speed; public float Age, Life; public Mind Mind; }

        [System.Serializable]
        public sealed class Side
        {
            public Renderer shell, seal;
            public ParticleSystem sparks, flakes, mist;
            public TrailRenderer[] threads;
        }

        sealed class State
        {
            public Mote[] Motes, Threads;
            public string Script;
            public int Raised = -1;
            public Vector3 Aim;
            public FieldNature Nature;
            public float Turn, Asked;
        }

        public Side[] sides = new Side[2];

        static readonly int Tint = Shader.PropertyToID("_Color"), Strength = Shader.PropertyToID("_Strength"), Left = Shader.PropertyToID("_Left"),
            Way = Shader.PropertyToID("_Way"), Does = Shader.PropertyToID("_Does"), Held = Shader.PropertyToID("_Held"),
            Other = Shader.PropertyToID("_Other"), Split = Shader.PropertyToID("_Split"), Which = Shader.PropertyToID("_Which"), Turn = Shader.PropertyToID("_Turn"), Flip = Shader.PropertyToID("_Flip"), Dark = Shader.PropertyToID("_Dark");
        readonly State[] states = { new State(), new State() };
        readonly ParticleSystem.Particle[] drawn = new ParticleSystem.Particle[Count];
        readonly Vector4[] held = new Vector4[4];

        void Awake()
        {
            Mesh ball = Ball(72, 36);
            foreach (Side side in sides) side.shell.GetComponent<MeshFilter>().sharedMesh = ball;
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
                Side view = sides[side];
                State state = states[side];
                bool there = world.HasField(side) && Readings.SpellOut(world, side);
                view.shell.enabled = view.seal.enabled = there;
                if (!there)
                {
                    if (state.Raised >= 0) Clear(view);
                    state.Raised = -1;
                    continue;
                }
                Vector3 center = world.FieldAt[side].ToUnity();
                float formed = Mathf.Clamp01(1 - (world.FieldStart[side] - world.Tick) * Arena.Dt / world.Laws.FieldForm), radius = world.Laws.FieldRadius;
                float left = Mathf.Min(world.FieldLeft[side] / world.Laws.FieldBudget, Mathf.Clamp01((world.FieldEnd[side] - world.Tick) * Arena.Dt / WearsOver));
                if (state.Raised != world.FieldEnd[side] && (state.Raised < 0 || world.Tick <= world.FieldStart[side])) Begin(world, side, loadouts[side].Field, center, radius);
                state.Asked += Time.deltaTime;
                if (state.Asked > Asks) { state.Asked = 0; state.Nature.Measure(world, side, state.Aim, 0.4f); }
                DrawBall(world, side, center, radius, formed, left, qi[side]);
                Move(world, side, center, radius, formed < 1, left, qi[side]);
                DrawThreads(view, state, formed < 1 ? 0 : left, qi[side]);
                DrawMist(view, state, center, radius, formed, left, qi[side]);
            }
        }

        static void Clear(Side view)
        {
            view.sparks.Clear();
            view.flakes.Clear();
            view.mist.Clear();
            foreach (TrailRenderer thread in view.threads) { thread.emitting = false; thread.Clear(); }
        }

        void DrawBall(Arena world, int side, Vector3 center, float radius, float formed, float left, Color qi)
        {
            FieldNature nature = states[side].Nature;
            float grown = Mathf.Lerp(0.2f, 1, Mathf.Sqrt(formed)), shown = Mathf.SmoothStep(0, 1, formed);
            Renderer shell = sides[side].shell, seal = sides[side].seal;
            shell.transform.position = center;
            shell.transform.localScale = Vector3.one * (2 * radius * grown);
            UnityEngine.Material ball = shell.material;
            ball.SetColor(Tint, formed < 1 ? Color.Lerp(Color.white, qi, formed) : qi);
            ball.SetFloat(Strength, formed < 1 ? 1.4f : 1);
            ball.SetFloat(Left, left);
            Vector3 way = nature.Way.sqrMagnitude > 1e-6f ? nature.Way.normalized : Vector3.down;
            ball.SetVector(Way, new Vector4(way.x, way.y, way.z, nature.Seen(nature.Way.magnitude) * shown));
            ball.SetVector(Does, new Vector4(nature.Seen(nature.Cold), Mathf.Sign(nature.Whirl) * nature.Seen(nature.Whirl), Mathf.Sign(nature.Out) * nature.Seen(nature.Out), nature.Seen(nature.Guard)) * shown);
            ball.SetVectorArray(Held, Hold(world, side, center, radius));

            // The other field, and the plane halfway to it. Raised at the same place, they are parted by where their casters stand.
            Vector4 other = Vector4.zero, split = Vector4.zero;
            if (world.HasField(1 - side) && Readings.SpellOut(world, 1 - side))
            {
                Vector3 there = world.FieldAt[1 - side].ToUnity(), apart = center - there + 0.05f * (world.B[side].P - world.B[1 - side].P).ToUnity();
                if (apart.sqrMagnitude < 1e-6f) apart = Vector3.right * (side == 0 ? 1 : -1);
                apart.Normalize();
                other = new Vector4(there.x, there.y, there.z, radius * Mathf.Clamp01(1 - (world.FieldStart[1 - side] - world.Tick) * Arena.Dt / world.Laws.FieldForm));
                split = new Vector4(apart.x, apart.y, apart.z, Vector3.Dot(apart, (center + there) / 2));
            }
            foreach (UnityEngine.Material one in new[] { ball, seal.material }) { one.SetVector(Other, other); one.SetVector(Split, split); }

            // The seal is as wide as the ball is where it lies.
            float y = Mathf.Max(0.06f, center.y - Low * radius), down = center.y - y;
            seal.transform.position = new Vector3(center.x, y, center.z);
            FieldNature.Kind kind = nature.Main;
            float heading = kind == FieldNature.Kind.Wind ? Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg : 0;
            seal.transform.rotation = Quaternion.Euler(90, heading, 0);
            seal.transform.localScale = Vector3.one * (2 * grown * Mathf.Sqrt(Mathf.Max(0.01f, radius * radius - down * down)));
            float speed = kind == FieldNature.Kind.Whirl ? 1.6f * -Mathf.Sign(nature.Whirl) : kind is FieldNature.Kind.Wind or FieldNature.Kind.Weight or FieldNature.Kind.None ? 0 : 0.18f;
            State state = states[side];
            state.Turn = kind == FieldNature.Kind.Wind ? 0 : state.Turn + speed * Time.deltaTime;
            UnityEngine.Material sign = seal.material;
            sign.SetColor(Tint, qi);
            sign.SetFloat(Strength, formed < 1 ? 1.5f * formed : 0.62f);
            sign.SetFloat(Left, formed < 1 ? formed : Readings.FieldLeft(world, side));
            sign.SetFloat(Which, (int)kind);
            sign.SetFloat(Turn, state.Turn);
            sign.SetFloat(Flip, kind == FieldNature.Kind.Whirl && nature.Whirl < 0 ? -1 : 1);
            sign.SetFloat(Dark, kind == FieldNature.Kind.Weight && way.y < 0 ? 1 : 0);
        }

        // The blades the field pushes at this moment, and how hard. The wall lights up beside them.
        Vector4[] Hold(Arena world, int side, Vector3 center, float radius)
        {
            System.Array.Clear(held, 0, held.Length);
            if (!world.FieldOpen(side)) return held;
            for (int i = 2, found = 0; i < world.B.Length && found < held.Length; i++)
            {
                if (world.B[i] == null) continue;
                Vector3 at = world.B[i].P.ToUnity(), from = at - center;
                if (from.sqrMagnitude > radius * radius) continue;
                float push = states[side].Nature.Ask(world, side, from, world.B[i].Velocity.ToUnity(), states[side].Aim).magnitude;
                held[found++] = new Vector4(at.x, at.y, at.z, push);
            }
            return held;
        }

        void Begin(Arena world, int side, string script, Vector3 center, float radius)
        {
            State state = states[side];
            if (state.Motes == null || state.Script != script)
            {
                state.Motes = new Mote[Count];
                state.Threads = new Mote[Threads];
                for (int i = 0; i < Count; i++) state.Motes[i] = new Mote { Mind = Mind.Compile(script) };
                for (int i = 0; i < Threads; i++) state.Threads[i] = new Mote { Mind = Mind.Compile(script) };
                state.Script = script;
                state.Nature = new FieldNature(script);
            }
            state.Raised = world.FieldEnd[side];
            state.Aim = (world.B[1 - side].P - world.B[side].P).ToUnity().normalized;
            state.Turn = state.Asked = 0;
            state.Nature.Measure(world, side, state.Aim, 1);
            Clear(sides[side]);
            foreach (Mote mote in state.Motes) { Start(mote, center, radius); mote.Age = Random.value * mote.Life; }
            foreach (Mote mote in state.Threads) { Start(mote, center, radius); mote.Age = Random.value * mote.Life; }
            foreach (ParticleSystem part in new[] { sides[side].sparks, sides[side].flakes, sides[side].mist }) if (!part.isPlaying) part.Play();
        }

        static void Start(Mote mote, Vector3 center, float radius)
        {
            mote.At = center + Random.insideUnitSphere * (0.95f * radius);
            mote.At.y = Mathf.Max(mote.At.y, 0.05f);
            mote.Speed = Random.onUnitSphere * Drift;
            mote.Age = 0;
            mote.Life = Random.Range(0.7f, 1.3f);
            mote.Mind.Reset();
        }

        /// <returns>False when it set out anew.</returns>
        bool Step(Arena world, int side, Mote mote, Vector3 center, float radius, bool forming, float passed)
        {
            bool stays = true;
            mote.Age += passed;
            if (mote.Age > mote.Life || (mote.At - center).sqrMagnitude > radius * radius || mote.At.y < 0) { Start(mote, center, radius); stays = false; }
            if (forming) mote.Speed = (center - mote.At) * 0.6f;
            else if (passed > 0)
            {
                Vector3 push = mote.Mind.Step(new View
                {
                    Home = (center - mote.At).ToCore(), Vel = mote.Speed.ToCore(), Aim = states[side].Aim.ToCore(), Vein = world.Laws.Vein - mote.At.ToCore(),
                    Time = (world.Tick - world.FieldStart[side]) * Arena.Dt, Qi = world.FieldLeft[side] / world.Laws.FieldBudget,
                }).ToUnity();
                push = Vector3.ClampMagnitude(push, world.Laws.FieldForce) * Light;
                mote.Speed = Vector3.ClampMagnitude((mote.Speed + push * passed) * Mathf.Exp(-Drag * passed), Fastest);
            }
            mote.At += mote.Speed * passed;
            return stays;
        }

        void Move(Arena world, int side, Vector3 center, float radius, bool forming, float left, Color qi)
        {
            float passed = Mathf.Min(Time.deltaTime, 1 / 30f);
            State state = states[side];
            Side view = sides[side];
            // In the cold the motes are flakes of ice, elsewhere sparks that draw out along their way.
            bool cold = state.Nature.Main == FieldNature.Kind.Cold;
            Color tint = cold ? Color.Lerp(qi, new Color(0.86f, 0.93f, 1), 0.35f) : qi;
            for (int i = 0; i < Count; i++)
            {
                Mote mote = state.Motes[i];
                Step(world, side, mote, center, radius, forming, passed);
                float seen = Mathf.Sin(Mathf.PI * Mathf.Clamp01(mote.Age / mote.Life)) * Mathf.Lerp(0.3f, 1, left);
                drawn[i] = new ParticleSystem.Particle
                {
                    position = mote.At, velocity = mote.Speed, startSize = cold ? 0.10f + 0.12f * (i * 0.618f % 1) : 0.075f, startLifetime = 1, remainingLifetime = 1,
                    rotation = cold ? i * 47 : 0, startColor = new Color(tint.r, tint.g, tint.b, seen),
                };
            }
            (cold ? view.flakes : view.sparks).SetParticles(drawn, Count);
            (cold ? view.sparks : view.flakes).Clear();

            for (int i = 0; i < Threads; i++)
            {
                TrailRenderer thread = view.threads[i];
                bool stays = Step(world, side, state.Threads[i], center, radius, forming, passed);
                thread.transform.position = state.Threads[i].At;
                if (!stays) thread.Clear();
            }
        }

        // Threads of torn air behind a few of the motes, where the field carries things along.
        static void DrawThreads(Side view, State state, float left, Color qi)
        {
            FieldNature nature = state.Nature;
            float upright = Mathf.Abs(nature.Way.normalized.y), wind = Mathf.Max(nature.Seen(nature.Way.magnitude) * (1 - upright), nature.Seen(nature.Whirl));
            float carried = Mathf.Max(wind, 0.75f * Mathf.Max(nature.Seen(nature.Way.magnitude), nature.Seen(nature.Out)));
            for (int i = 0; i < Threads; i++)
            {
                Mote mote = state.Threads[i];
                TrailRenderer thread = view.threads[i];
                float seen = carried * Mathf.Sin(Mathf.PI * Mathf.Clamp01(mote.Age / mote.Life)) * Mathf.Lerp(0.2f, 1, left);
                thread.emitting = left > 0 && carried > 0.05f;
                thread.widthMultiplier = Mathf.Lerp(0.07f, 0.30f, wind);
                thread.startColor = new Color(qi.r, qi.g, qi.b, seen);
                thread.endColor = new Color(qi.r, qi.g, qi.b, 0);
            }
        }

        // Cold air sinks: a few thin banks of it creep round the lower half, below the height of a face.
        void DrawMist(Side view, State state, Vector3 center, float radius, float formed, float left, Color qi)
        {
            float cold = state.Nature.Seen(state.Nature.Cold) * formed * Mathf.Clamp01(left * 2);
            if (cold <= 0) { view.mist.Clear(); return; }
            Color tint = Color.Lerp(qi, new Color(0.80f, 0.84f, 0.86f), 0.7f);
            for (int i = 0; i < Puffs; i++)
            {
                float a = i * 2.4f + Time.time * (0.16f + 0.05f * (i % 3)), away = radius * (0.30f + 0.38f * (i * 0.618f % 1));
                float y = Mathf.Max(0.45f, center.y - radius * (0.55f - 0.12f * (i % 3)));
                drawn[i] = new ParticleSystem.Particle
                {
                    position = new Vector3(center.x + Mathf.Cos(a) * away, y, center.z + Mathf.Sin(a) * away), startSize = radius * (0.62f + 0.05f * (i % 4)), startLifetime = 1, remainingLifetime = 1,
                    rotation = i * 71 + 9 * Time.time, randomSeed = (uint)(i * 7919 + 1), startColor = new Color(tint.r, tint.g, tint.b, 0.20f * cold),
                };
            }
            view.mist.SetParticles(drawn, Puffs);
        }
    }
}
