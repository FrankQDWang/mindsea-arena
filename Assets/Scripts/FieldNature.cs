using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// What a field does, found out by asking its script about things at rest and in motion all over the ball. The picture follows from
    /// this and from nothing else: a field looks cold because it slows things down, whatever it is called. All sizes are shares of the
    /// strongest push a field can give.
    /// </summary>
    public sealed class FieldNature
    {
        public enum Kind { Cold, Weight, Wind, Whirl, Pull, Push, Guard, None }

        /// <summary>Slows whatever moves.</summary>
        public float Cold;
        /// <summary>Pushes everything the same way.</summary>
        public Vector3 Way;
        /// <summary>Carries round the upright axis, positive from X to Z.</summary>
        public float Whirl;
        /// <summary>Away from the middle, or toward it when negative.</summary>
        public float Out;
        /// <summary>Turns back what comes in, and leaves the inside alone.</summary>
        public float Guard;

        const float Inner = 0.40f, Outer = 0.92f;       // where it is asked, as shares of the radius
        const float Speed = 10;                         // m/s of the things in motion, that of a sword on its way
        static readonly Vector3[] ways = Ways();
        readonly Mind mind;

        public FieldNature(string script) { mind = Mind.Compile(script); }

        // The six axes and the eight corners between them: whatever is the same on all sides adds up to nothing over these.
        static Vector3[] Ways()
        {
            var all = new System.Collections.Generic.List<Vector3>();
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                        if (Mathf.Abs(x) + Mathf.Abs(y) + Mathf.Abs(z) is 1 or 3) all.Add(new Vector3(x, y, z).normalized);
            return all.ToArray();
        }

        /// <summary>The push on a thing that is `from` the middle and moves at `speed`, as a share of the strongest.</summary>
        public Vector3 Ask(Arena world, int side, Vector3 from, Vector3 speed, Vector3 aim)
        {
            mind.Reset();
            Laws laws = world.Laws;
            return Vector3.ClampMagnitude(mind.Step(new View
            {
                Home = (-from).ToCore(), Vel = speed.ToCore(), Aim = aim.ToCore(), Vein = laws.Vein - world.FieldAt[side] - from.ToCore(),
                Time = Mathf.Max(0, world.Tick - world.FieldStart[side]) * Arena.Dt, Qi = world.FieldLeft[side] / laws.FieldBudget,
            }).ToUnity() / laws.FieldForce, 1);
        }

        public void Measure(Arena world, int side, Vector3 aim, float share)
        {
            Vector3 way = Vector3.zero;
            float whirl = 0, near = 0, far = 0, slowIn = 0, slowOut = 0, back = 0;
            int around = 0, ins = 0, outs = 0;
            foreach (Vector3 d in ways)
                foreach (float r in new[] { Inner, Outer })
                {
                    Vector3 from = d * (r * world.Laws.FieldRadius), rest = Ask(world, side, from, Vector3.zero, aim);
                    way += rest / (2 * ways.Length);
                    if (r == Inner) near += Vector3.Dot(rest, d) / ways.Length; else far += Vector3.Dot(rest, d) / ways.Length;
                    Vector3 round = Vector3.Cross(d, Vector3.up);
                    if (round.sqrMagnitude > 0.01f) { whirl += Vector3.Dot(rest, round.normalized); around++; }
                    if (r == Inner) continue;
                    foreach (Vector3 e in ways)
                    {
                        float outward = Vector3.Dot(e, d);
                        if (Mathf.Abs(outward) is < 0.3f or > 0.9f) continue;       // only at a slant do slowing down and turning back differ
                        Vector3 more = Ask(world, side, from, e * Speed, aim) - rest;
                        if (outward > 0) { slowOut -= Vector3.Dot(more, e); outs++; continue; }
                        // Slowed down is against the way it goes, turned back is away from the middle.
                        Vector3 across = d - outward * e;
                        float turned = Vector3.Dot(more, across) / across.sqrMagnitude;
                        back += turned;
                        slowIn -= Vector3.Dot(more, e) - turned * outward;
                        ins++;
                    }
                }
            whirl /= around;
            float wall = Mathf.Max(0, far) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.15f, 0.40f, far > 0 ? near / far : 1)));
            Cold = Mathf.Lerp(Cold, Mathf.Clamp01(Mathf.Max(slowIn / ins, slowOut / outs)), share);
            Guard = Mathf.Lerp(Guard, Mathf.Clamp01(Mathf.Max(0, back / ins) + wall), share);
            Way = Vector3.Lerp(Way, way, share);
            Whirl = Mathf.Lerp(Whirl, whirl, share);
            Out = Mathf.Lerp(Out, (near + far - wall) / 2, share);
        }

        public float Strongest => Mathf.Max(Cold, Guard, Way.magnitude, Mathf.Abs(Whirl), Mathf.Abs(Out));

        /// <summary>How much of a look to show: what comes far behind the strongest is left out, so that the picture stays clear.</summary>
        public float Seen(float size)
        {
            float most = Strongest;
            return most < 0.02f ? 0 : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.4f, 0.8f, Mathf.Abs(size) / most)) * Mathf.Clamp01(most / 0.25f);
        }

        public Kind Main
        {
            get
            {
                float most = Strongest;
                if (most < 0.02f) return Kind.None;
                if (Cold == most) return Kind.Cold;
                if (Guard == most) return Kind.Guard;
                if (Mathf.Abs(Whirl) == most) return Kind.Whirl;
                if (Mathf.Abs(Out) == most) return Out > 0 ? Kind.Push : Kind.Pull;
                return Mathf.Abs(Way.y) > 0.7f * Way.magnitude ? Kind.Weight : Kind.Wind;
            }
        }
    }
}
