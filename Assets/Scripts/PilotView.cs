using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// Shows one pilot. Everything here follows from the world state and never changes it.
    /// The clips give the poses. This gives them weight: the body leans into a start, stays slanted in flight and rocks back
    /// at a stop, the hips turn where it flies while the shoulders keep to the opponent, the legs swing behind,
    /// a blow knocks it off its axis, and cloth and hair are dragged along.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class PilotView : MonoBehaviour
    {
        public Animator animator;
        public Renderer body;
        [Range(0, 1)] public float grin;                // how much this one enjoys danger
        [Range(0, 1)] public float room = 1;            // how far the clothes let the legs go: a robe down to the calves is narrow
        [Range(0, 1)] public float heavy;               // 1: a big man in thick wool. It hangs, and he moves in one piece
        [Range(0, 1)] public float light = 1;           // how much of the light from behind, in the colour of the side, the clothes take
        static readonly int Lamp = Shader.PropertyToID("_Lamp"), LampWay = Shader.PropertyToID("_LampWay"), Rim = Shader.PropertyToID("_Rim"), BaseColor = Shader.PropertyToID("_BaseColor"), Wave = Shader.PropertyToID("_Wave"), Right = Shader.PropertyToID("_Right"), Faces = Shader.PropertyToID("_Ahead"), Flutter = Shader.PropertyToID("_Flutter"), Sideways = Animator.StringToHash("Sideways"), Ahead = Animator.StringToHash("Ahead");
        static readonly string[] Strikes = { "Cast", "Sweep", "Lift", "Chop", "Whirl" };

        static readonly Vector3[] Throw = { new Vector3(120, -170, 40), new Vector3(90, 200, -60), new Vector3(-130, -150, 50), new Vector3(200, -60, 20), new Vector3(60, 0, -50) };

        static readonly Dictionary<string, float> Dyed = new Dictionary<string, float> { ["Robe"] = 1 };

        const int Torso = 1, Legs = 2;      // the animation layers from the waist up and below it, so a pilot strikes without losing the flight
        const float Edge = 17.5f, Clear = 15.6f;    // where the stage ends, and up to where nothing stands on it
        const float FullSpeed = 7;          // m/s at which the flight poses are reached
        const float Waist = 0.95f;          // the body turns about this height
        const float HoldTime = 0.07f;       // how long a blow freezes the picture of the one it hits

        /// <summary>Someone is looking at the people and nobody fights: a lamp in front shows faces and clothes.</summary>
        public static void Lit(bool on, Transform camera)
        {
            Shader.SetGlobalColor(Lamp, on ? new Color(1.5f, 1.3f, 1.08f) : Color.black);
            Shader.SetGlobalVector(LampWay, (camera.up * 0.55f - camera.right * 0.45f - camera.forward).normalized);
        }

        Transform model, head;
        Transform[] trunk;                  // from the lowest joint of the back upwards
        Transform otherArm, otherHand;
        Transform[] arm;                    // shoulder, elbow and hand of the arm that steers the blades
        Vector3? guided;                    // where the blade is that it steers
        Vector3 pointing;
        float guiding;                      // 0 to 1
        Vector2 swing, swingSpeed;          // of the legs from the hips, degrees: back, to the right
        // Between strikes nobody keeps one pose. Every second or two the body settles into another stance.
        // In degrees: shoulders turned, bent forward, bent aside, left knee drawn up, right knee, free arm raised, its elbow bent.
        // The last one is no angle: how upright they glide, 0 thrown into the flight, 1 half standing in the air.
        static readonly Vector2[] StanceRange = { new Vector2(-26, 26), new Vector2(-8, 17), new Vector2(-12, 12), new Vector2(0, 7), new Vector2(0, 6), new Vector2(-15, 62), new Vector2(0, 60), new Vector2(0, 1) };
        readonly float[] stance = new float[8], stanceGoal = new float[8], stanceSpeed = new float[8];
        // One part starts after the other, from the waist outwards, and the heavy ones take longer.
        static readonly float[] StanceLate = { 0, 0.05f, 0.10f, 0.12f, 0.22f, 0.16f, 0.30f, 0 }, StanceStiff = { 30, 26, 22, 26, 20, 34, 44, 14 };
        readonly float[] stanceNow = new float[8];      // where each part is on its way to
        float sinceStance;
        float effort, breathing, breath;    // 0 to 1 after strikes and blows; how far the breath has run; -1 out, 1 in
        float paddle;                       // the legs in flight, never both the same
        System.Random chance;               // of its own, so that nothing else is disturbed by it
        float nextStance, wentSideways;
        float gathered;                     // seconds a blade has been gathering
        float resting;                      // 0 to 1: the blade it steers hangs still, so the arm need not point
        Vector3 bladeWas;
        float hipTurn, hipSpeed;            // degrees the hips are turned away from the opponent
        Transform[] knees;                  // hip, knee and ankle of the left leg, then of the right one
        Tail[] tails;
        MaterialPropertyBlock[] blocks;     // one for each material of the body, null where nothing waves
        float ran, pulled;                  // the waves in the loose cloth: how far they have run, how hard the air pulls, 0 to 1
        Vector2 stride, strideSpeed;        // how much of the flight poses shows: right, ahead
        Vector3 lastVelocity, push;         // push: acceleration, smoothed
        Vector3 lean, leanSpeed;            // degrees: pitch, turn, roll
        float lastTurn;
        float busyUntil, heldUntil, torso, legs, sinceStrike = 9;
        Vector3 knock, knockSpeed;          // how far a blow has thrown the picture of the body off its place, metres
        float surge, surgeSpeed;            // how far the body has thrown itself ahead, metres
        float spin, spinSpeed;              // degrees left to turn in a whirl
        float dropped, dropSpeed, fallTime; // how far a beaten pilot has fallen
        Vector3 thrown;                     // and which way the last blow carries them
        float settled;                      // seconds since they came to lie on the ground
        bool kicks, down;
        int strike;
        bool defeated, fresh;
        string gathers, shows;
        Vector3 looksAt;

        /// <summary>One bone of cloth or hair. Its tip has a weight of its own and is dragged back to where the clip wants it.</summary>
        sealed class Tail
        {
            public Transform bone;
            public Vector3 axis;            // from the bone to its tip, in the bone's own space
            public float stiff, damp, air, most;
            public float gap = 0.145f;      // from the middle of a leg to the cloth over it
            public Transform[] legs;        // for the robe: hip, knee, ankle, twice
            public Vector3 outward;         // the side of the hips it hangs on, in the space of the hips
            public Transform hips;
            Vector3 tip, speed;
            Quaternion lying;

            /// <summary>Cloth that has come to rest stays as it is.</summary>
            public void Lie() { bone.localRotation = lying; }

            // Cloth cannot go through the leg behind it: the tip is moved out until the leg has room.
            Vector3 Clear(Vector3 at)
            {
                if (legs == null) return at;
                Vector3 side = hips.TransformDirection(outward);
                Vector3 across = Vector3.Cross(hips.up, side).normalized;
                float need = 0;
                for (int i = 0; i < legs.Length; i += 3)
                    for (int k = 0; k < 2; k++)
                    {
                        Vector3 a = legs[i + k].position, b = legs[i + k + 1].position;
                        float t = Mathf.Clamp01(Vector3.Dot(at - a, b - a) / (b - a).sqrMagnitude);
                        Vector3 near = a + (b - a) * t - at;
                        float beside = Mathf.Abs(Vector3.Dot(near, across));
                        float share = 1 - Mathf.Clamp01((beside - 0.08f) / 0.17f);
                        need = Mathf.Max(need, (Vector3.Dot(near, side) + gap) * share);
                    }
                return at + side * need;
            }

            /// <param name="rest">0 in flight, 1 when the pilot lies on the ground and the cloth settles.</param>
            public void Follow(float dt, bool snap, Vector3 wind, float rest)
            {
                Vector3 from = bone.position, wanted = bone.TransformVector(axis);
                float length = wanted.magnitude;
                Vector3 goal = from + (Clear(from + wanted) - from).normalized * length;
                bone.rotation = Quaternion.FromToRotation(wanted, goal - from) * bone.rotation;
                wanted = goal - from;
                if (snap || (tip - goal).sqrMagnitude > 4) { tip = goal; speed = Vector3.zero; return; }
                speed += ((goal - tip) * (stiff * (1 - 0.75f * rest)) + (wind * (1 - 0.85f * rest) - speed) * air + Vector3.down * (14 * rest)) * dt;
                speed *= Mathf.Exp(-damp * (1 + 1.6f * rest) * dt);
                tip += speed * dt;
                Vector3 now = Vector3.RotateTowards(wanted.normalized, (tip - from).normalized, most * Mathf.Deg2Rad, 0) * wanted.magnitude;
                // Twice, because pulling it back to its length takes away a part of the room.
                Vector3 kept = from + (Clear(from + now) - from).normalized * length;
                if (legs != null) kept = from + (Clear(kept) - from).normalized * length;
                if (rest > 0 && kept.y < 0.03f) kept.y = Mathf.Lerp(kept.y, 0.03f, rest);
                now = kept - from;
                speed += (kept - tip) / Mathf.Max(dt, 1e-3f) * 0.4f;      // the cloth is not elastic
                speed = Vector3.ClampMagnitude(speed, 25);
                tip = kept;
                bone.rotation = Quaternion.FromToRotation(wanted, now) * bone.rotation;
                lying = bone.localRotation;
            }
        }

        void Prepare()
        {
            if (tails != null) return;
            model = animator.transform;
            var bones = new Dictionary<string, Transform>();
            foreach (Transform t in model.GetComponentsInChildren<Transform>()) bones[t.name] = t;
            head = bones["head"];
            trunk = System.Array.FindAll(new[] { "spine", "chest" }, bones.ContainsKey).Select(n => bones[n]).ToArray();
            (otherArm, otherHand) = (bones["upperarm_l"], bones["hand_l"]);
            arm = new[] { bones["upperarm_r"], bones["forearm_r"], bones["hand_r"] };
            // Loose things are chains of bones, named "skirt_0a", "skirt_0b" or "hair_1", "hair_2", from the root to the tip.
            // The nearer the tip, the slower it is pulled back and the further it may swing.
            var list = new List<Tail>();
            Transform hips = bones["hips"];
            knees = new[] { bones["thigh_l"], bones["shin_l"], bones["foot_l"], bones["thigh_r"], bones["shin_r"], bones["foot_r"] };
            void Chain(float stiff, float damp, float air, float most, params string[] names)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    if (!bones.TryGetValue(names[i], out Transform bone)) return;
                    // The last bone has no child to point at. It goes on in the direction of the one before it.
                    Vector3 axis = i + 1 < names.Length ? bone.InverseTransformPoint(bones[names[i + 1]].position) : bone.parent.InverseTransformPoint(bone.position);
                    float far = names.Length > 1 ? i / (names.Length - 1f) : 1;
                    Vector3 outward = Vector3.ProjectOnPlane(hips.InverseTransformPoint(bones[names[0]].position), Vector3.up).normalized;
                    list.Add(new Tail { bone = bone, axis = axis, hips = hips, outward = outward, legs = names[0].StartsWith("skirt") ? knees : null, stiff = Mathf.Lerp(stiff, stiff * 0.42f, far), damp = Mathf.Lerp(damp, damp * 0.7f, far), air = Mathf.Lerp(air, air * 1.9f, far), most = Mathf.Lerp(most * 0.55f, most, far), gap = 0.145f - heavy * (0.005f + 0.015f * far) });
                }
            }
            // No two parts of a skirt answer alike, or it would open like an umbrella.
            for (int i = 0; i < 8; i++) Chain(130 * (1 + heavy) * (1 + 0.28f * Mathf.Sin(i * 2.4f)), (5.5f + 4 * heavy) * (1 + 0.2f * Mathf.Sin(i * 1.7f + 1)), 0.9f, 36 - 20 * heavy, $"skirt_{i}a", $"skirt_{i}b", $"skirt_{i}c");
            Chain(105 * (1 + 0.7f * heavy), 4 + 3 * heavy, 1.0f, 60 - 30 * heavy, "hair_1", "hair_2", "hair_3");
            foreach (string part in new[] { "l", "m", "r" }) Chain(75, 4, 1.3f, 55, $"cape_{part}_1", $"cape_{part}_2", $"cape_{part}_3");
            foreach (string side in new[] { "l", "r" }) Chain(95, 4.5f, 1.3f, 48, "sleeve_" + side, "sleeve_" + side + "2");
            tails = list.ToArray();
            face = new Face(body as SkinnedMeshRenderer, bones, 40 + transform.GetSiblingIndex());
        }

        Face face;

        /// <summary>Eyes that hold on to the opponent, lids that blink, and a face that shows what the fight does to it.</summary>
        sealed class Face
        {
            static readonly string[] Names = { "blink", "glare", "strain", "pain", "grin" };
            readonly SkinnedMeshRenderer skin;
            readonly int[] shapes;
            readonly float[] shown = new float[Names.Length];
            readonly Transform[] eyes;
            readonly Quaternion[] rest;
            readonly System.Random chance;
            float nextBlink = 1.5f, blinking = 1, nextGlance;
            Vector3 glance;

            public Face(SkinnedMeshRenderer skin, Dictionary<string, Transform> bones, int seed)
            {
                this.skin = skin;
                chance = new System.Random(seed);
                shapes = Names.Select(n => skin ? skin.sharedMesh.GetBlendShapeIndex(n) : -1).ToArray();
                eyes = new[] { "eye_l", "eye_r" }.Where(bones.ContainsKey).Select(n => bones[n]).ToArray();
                rest = eyes.Select(e => e.localRotation).ToArray();
            }

            /// <param name="wanted">glare, strain, pain, grin, each 0 to 1.</param>
            public void Show(Vector3 foe, Vector4 wanted, bool closed, float dt)
            {
                if (shapes[0] < 0) return;
                nextBlink -= dt;
                // Nobody blinks in the moment of a blow.
                if (nextBlink <= 0 && wanted.y < 0.5f && !closed)
                {
                    blinking = 0;
                    nextBlink = chance.NextDouble() < 0.15 ? 0.25f : Mathf.Lerp(1.6f, 5.5f, (float)chance.NextDouble());
                }
                blinking = Mathf.Min(1, blinking + dt / 0.17f);
                float lid = blinking < 0.35f ? blinking / 0.35f : 1 - (blinking - 0.35f) / 0.65f;
                shown[0] = closed ? Mathf.MoveTowards(shown[0], 1, dt * 1.2f) : lid * (1 - 0.5f * shown[0 + 3]);
                for (int i = 1; i < Names.Length; i++) shown[i] = Mathf.Lerp(shown[i], wanted[i - 1], 1 - Mathf.Exp(-(wanted[i - 1] > shown[i] ? 18 : 3.5f) * dt));
                for (int i = 0; i < Names.Length; i++)
                    if (shapes[i] >= 0) skin.SetBlendShapeWeight(shapes[i], 100 * Mathf.Clamp01(shown[i]));
                // Eyes never rest quite still: they jump a little over what they look at.
                nextGlance -= dt;
                if (nextGlance <= 0)
                {
                    nextGlance = Mathf.Lerp(0.3f, 1.4f, (float)chance.NextDouble());
                    glance = new Vector3((float)chance.NextDouble() - 0.5f, (float)chance.NextDouble() - 0.4f, 0) * 0.5f;
                }
                for (int i = 0; i < eyes.Length; i++)
                {
                    eyes[i].localRotation = rest[i];
                    if (closed) continue;
                    Vector3 ahead = eyes[i].up, to = Vector3.RotateTowards(ahead, (foe + glance - eyes[i].position).normalized, 24 * Mathf.Deg2Rad, 0);
                    eyes[i].rotation = Quaternion.FromToRotation(ahead, to) * eyes[i].rotation;
                }
            }
        }

        // Calm between strikes, a hard look while a blade gathers, teeth clenched in a strike, pain when hit.
        Vector4 Mood()
        {
            if (defeated) return new Vector4(0, 0, fallTime < 1 ? 0.8f : 0.25f, 0);
            float hurt = Mathf.Clamp01((hurtUntil - Time.time) * 2.5f), strikes = Time.time < busyUntil && gathers == null ? 1 : 0, winds = gathers != null ? Mathf.Clamp01(0.4f + gathered * 0.5f) : 0;
            return new Vector4(Mathf.Max(0.25f, winds, strikes * 0.7f), strikes * 0.8f * (1 - 0.5f * grin), hurt, (1 - hurt) * grin * Mathf.Max(winds, strikes * 0.6f));
        }

        float hurtUntil;

        public void Restart(Color robe, Color rim)
        {
            Prepare();
            defeated = false;
            fresh = true;
            busyUntil = heldUntil = hurtUntil = 0;
            gathers = null;
            stride = strideSpeed = Vector2.zero;
            lastVelocity = push = lean = leanSpeed = Vector3.zero;
            animator.speed = 1;
            animator.SetLayerWeight(Torso, torso = 0);
            animator.SetLayerWeight(Legs, legs = 0);
            swing = swingSpeed = Vector2.zero;
            knock = knockSpeed = Vector3.zero;
            hipTurn = hipSpeed = guiding = 0;
            guided = null;
            chance = new System.Random(17 + transform.GetSiblingIndex());
            System.Array.Clear(stance, 0, stance.Length);
            System.Array.Clear(stanceGoal, 0, stanceGoal.Length);
            System.Array.Clear(stanceSpeed, 0, stanceSpeed.Length);
            System.Array.Clear(stanceNow, 0, stanceNow.Length);
            nextStance = wentSideways = gathered = resting = sinceStance = effort = breath = 0;
            surge = surgeSpeed = spin = spinSpeed = dropped = dropSpeed = fallTime = 0;
            thrown = Vector3.zero;
            kicks = down = false;
            settled = 0;
            animator.Play("Move", 0, 0);
            shows = "Move";
            UnityEngine.Material[] materials = body.sharedMaterials;
            blocks = new MaterialPropertyBlock[materials.Length];
            pulled = 0;
            for (int i = 0; i < materials.Length; i++)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor(Rim, rim * light);
                // Everybody wears something in the colour of the side, however else they dress.
                if (materials[i] && Dyed.TryGetValue(materials[i].name, out float share)) block.SetColor(BaseColor, Color.Lerp(materials[i].GetColor(BaseColor), robe, share));
                body.SetPropertyBlock(block, i);
                if (materials[i] && materials[i].HasFloat(Flutter) && materials[i].GetFloat(Flutter) > 0) blocks[i] = block;
            }
        }

        public void Show(Vector3 center, float footOffset, Vector3 velocity, Vector3 facing)
        {
            float dt = Time.deltaTime;
            bool held = Time.time < heldUntil;
            // The one who is hit shakes in place for a moment. The world goes on, so the picture is back with it right after.
            Vector3 shiver = held ? new Vector3(Mathf.Sin(Time.time * 190), Mathf.Sin(Time.time * 230 + 1), Mathf.Sin(Time.time * 170 + 2)) * 0.028f : Vector3.zero;
            transform.position = center - Vector3.up * footOffset + shiver;
            animator.speed = held ? 0.05f : 1;
            looksAt = center + facing;
            facing.y = 0;
            if (facing.sqrMagnitude > 0.01f && !defeated)
                transform.rotation = fresh ? Quaternion.LookRotation(facing) : Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(facing), 1 - Mathf.Exp(-11 * dt));
            if (defeated) Fall(center, footOffset, dt);
            if (dt <= 0) return;

            Vector3 change = fresh ? Vector3.zero : Vector3.ClampMagnitude((velocity - lastVelocity) / dt, 60);
            lastVelocity = velocity;
            push = Vector3.Lerp(push, change, 1 - Mathf.Exp(-14 * dt));
            Quaternion back = Quaternion.Inverse(transform.rotation);
            Vector3 local = back * velocity, pushed = back * push;

            Vector2 wanted = Vector2.ClampMagnitude(new Vector2(local.x, local.z) / FullSpeed, 1);
            stride = Vector2.SmoothDamp(stride, wanted, ref strideSpeed, 0.13f, 100, dt);
            // Even at a steady speed one does not hang in the same slant for long.
            float thrownIn = 1 - 0.55f * Mathf.Clamp01(stance[7]);
            animator.SetFloat(Sideways, stride.x * thrownIn);
            animator.SetFloat(Ahead, stride.y * thrownIn);

            float turned = fresh ? 0 : Mathf.DeltaAngle(lastTurn, transform.eulerAngles.y) / dt;
            lastTurn = transform.eulerAngles.y;
            // Into the push: forward when it speeds up, rocking back when it brakes, banking in a turn. At a steady speed it stays slanted.
            float drift = Time.time + 3 * transform.GetSiblingIndex(), going = stride.magnitude;
            var goal = new Vector3(Mathf.Clamp(pushed.z * 0.95f + stride.y * thrownIn * (stride.y > 0 ? 17 : 10) - local.y * 1.1f, -30, 34), 0, Mathf.Clamp(-pushed.x * 0.95f - stride.x * thrownIn * 17 - turned * 0.05f, -30, 30));
            // Nobody hangs still in the air.
            goal += new Vector3(Mathf.Sin(drift * 1.3f) + 0.6f * Mathf.Sin(drift * 2.9f), 0, Mathf.Sin(drift * 0.9f + 2) + 0.6f * Mathf.Sin(drift * 2.3f)) * Mathf.Lerp(2, 4.2f, going);
            if (defeated) goal = Vector3.zero;
            const float Stiff = 105, Damp = 10.5f;     // a little under what would stop it dead, so it swings past once
            if (!held)
            {
                float step = Mathf.Min(dt, 0.04f);
                leanSpeed += ((goal - lean) * Stiff - leanSpeed * Damp) * step;
                lean += leanSpeed * step;
                // The hips go first. Backwards they turn only a little, or the legs would seem to run at the opponent.
                float aside = defeated ? 0 : (stride.x * (stride.y < 0 ? 24 : 46) * (0.4f + 0.6f * thrownIn) - stance[0] * 0.9f) * (1 - 0.45f * heavy);
                hipTurn = Mathf.SmoothDamp(hipTurn, aside, ref hipSpeed, 0.12f, 600, dt);
                Vector3 felt = Quaternion.Euler(0, -hipTurn, 0) * pushed, going3 = Quaternion.Euler(0, -hipTurn, 0) * local;
                Vector2 trail = defeated ? Vector2.zero : new Vector2(Mathf.Clamp(felt.z * 1.5f + going3.z * 1.6f, -26, 38), Mathf.Clamp(-felt.x * 1.3f - going3.x * 1.3f, -22, 22));
                swingSpeed += ((trail * room - swing) * 60 - swingSpeed * 7) * step;
                swing += swingSpeed * step;
            }
            if (!held)
            {
                surgeSpeed += (-surge * 90 - surgeSpeed * 13) * Mathf.Min(dt, 0.04f);
                surge += surgeSpeed * Mathf.Min(dt, 0.04f);
                knockSpeed += (-knock * 70 - knockSpeed * 12) * Mathf.Min(dt, 0.04f);
                knock += knockSpeed * Mathf.Min(dt, 0.04f);
                spin = Mathf.SmoothDamp(spin, 0, ref spinSpeed, 0.09f, 1400, dt);
            }
            Quaternion tilt = Quaternion.Euler(lean) * Quaternion.Euler(0, spin + hipTurn, 0);
            // Out of breath after a strike or a blow, calm again some seconds later. In is quicker than out.
            effort = Mathf.MoveTowards(effort, 0, dt / 4.5f);
            breathing += dt * Mathf.Lerp(1.9f, 4.4f, effort);
            float phase = breathing + transform.GetSiblingIndex();
            breath = defeated ? 0 : Mathf.Sin(phase + 0.45f * Mathf.Sin(phase));
            paddle += dt * Mathf.Lerp(1.1f, 2.1f, stride.magnitude);
            Vector3 waist = Vector3.up * Waist;
            model.localRotation = tilt;
            model.localPosition = waist - tilt * waist + Vector3.up * (0.03f * breath * (1 - 0.7f * stride.magnitude)) + Vector3.forward * surge + knock
                // The weight goes over with every stance: the hips slide against the shoulders and sink as the back bends.
                + (defeated ? Vector3.zero : new Vector3(-0.0045f * stance[2] - 0.0012f * stance[0], -0.0025f * Mathf.Abs(stance[1]), -0.003f * stance[1]) * (1 - torso));

            sinceStrike += dt;
            if (!held && !defeated) Settle(Mathf.Min(dt, 0.04f));
            bool acts = !defeated && Time.time < busyUntil;
            float weight = acts || !defeated && gathers != null ? 1 : 0;
            torso = Mathf.MoveTowards(torso, weight, dt * (weight > torso ? 16 : 3.6f));
            float eased = torso * torso * (3 - 2 * torso);
            animator.SetLayerWeight(Torso, eased);
            float kick = acts && kicks ? 1 : 0;
            legs = Mathf.MoveTowards(legs, kick, dt * (kick > legs ? 14 : 3));
            animator.SetLayerWeight(Legs, legs * legs * (3 - 2 * legs));
        }

        void Settle(float dt)
        {
            gathered = gathers != null ? gathered + dt : 0;
            nextStance -= dt;
            sinceStance += dt;
            float way = Mathf.Abs(stride.x) > 0.35f ? Mathf.Sign(stride.x) : 0;
            bool turnedBack = way != 0 && way != wentSideways;
            if (way != 0) wentSideways = way;
            if (nextStance <= 0 || turnedBack)
            {
                nextStance = Mathf.Lerp(0.9f, 1.7f, (float)chance.NextDouble());
                sinceStance = 0;
                // Each stance goes to the other half of the range, or two in a row could look the same.
                for (int i = 0; i < stance.Length; i++)
                {
                    float middle = (StanceRange[i].x + StanceRange[i].y) / 2, far = stanceGoal[i] > middle ? StanceRange[i].x : StanceRange[i].y;
                    stanceGoal[i] = Mathf.Lerp(middle, far, Mathf.Lerp(0.35f, 1, (float)chance.NextDouble()));
                }
                // One knee is drawn up, the other leg hangs long.
                stanceGoal[stanceGoal[3] > stanceGoal[4] ? 4 : 3] *= 0.15f;
            }
            for (int i = 0; i < stance.Length; i++)
            {
                if (sinceStance >= StanceLate[i]) stanceNow[i] = stanceGoal[i];
                // It never arrives: where it wants to be wanders on.
                float wander = (Mathf.PerlinNoise(Time.time * 0.55f, 7.3f * i + 31 * transform.GetSiblingIndex()) - 0.5f) * 0.55f * (StanceRange[i].y - StanceRange[i].x);
                stanceSpeed[i] += ((stanceNow[i] + wander - stance[i]) * StanceStiff[i] - stanceSpeed[i] * 1.35f * Mathf.Sqrt(StanceStiff[i])) * dt;
                stance[i] += stanceSpeed[i] * dt;
            }
        }

        // Only the picture falls. The fight is over, and its rules left the pilot where they were beaten.
        void Fall(Vector3 center, float footOffset, float dt)
        {
            fallTime += dt;
            Vector3 feet = center - Vector3.up * footOffset;
            Vector3 carried = thrown * (1 - Mathf.Exp(-2.2f * fallTime)) / 2.2f;
            bool stage = new Vector2(feet.x + carried.x, feet.z + carried.z).magnitude < Edge;
            float ground = stage ? feet.y : 60;
            // Near the edge lie rocks. Who falls there comes to rest a little further in.
            var flat = new Vector3(feet.x + carried.x, 0, feet.z + carried.z);
            if (stage && flat.magnitude > Clear) carried -= flat.normalized * ((flat.magnitude - Clear) * (1 - Mathf.Exp(-3 * fallTime)));
            dropSpeed += 11 * dt;
            dropped = Mathf.Min(dropped + dropSpeed * dt, Mathf.Max(ground, 0));
            transform.position = feet + carried - Vector3.up * dropped;
            if (down || !stage || dropped < ground - 0.02f || fallTime < 0.5f) return;
            down = true;
            animator.CrossFadeInFixedTime("Down", 0.07f, 0);
        }

        /// <summary>"Raise" while a blade gathers overhead, "Draw" while it gathers behind, null otherwise. Call every frame.</summary>
        public void Gather(string pose)
        {
            if (defeated || Time.time < busyUntil) return;
            if (pose != null && pose != gathers) Act(pose, torso > 0.1f ? 0.16f : 0);
            gathers = pose;
        }

        /// <summary>Where the pilot's own blade is while it is out, null when none is. The hand follows it. Call every frame.</summary>
        public void Guide(Vector3? blade) => guided = blade;

        void Steer()
        {
            // A strike has a gesture of its own. The hand goes over to the blade when that ends.
            float wanted = guided == null || defeated || gathers != null ? 0 : Time.time < busyUntil - 0.25f ? 0 : 1;
            guiding = Mathf.MoveTowards(guiding, wanted, Time.deltaTime * 4);
            if (guiding <= 0) { pointing = model.forward; return; }
            Vector3 before = Vector3.RotateTowards(transform.forward, transform.right, 0.25f, 0);
            if (guided is Vector3 blade) pointing = Vector3.Slerp(pointing, Vector3.RotateTowards(before, (blade - arm[0].position).normalized, 1.25f, 0), 1 - Mathf.Exp(-10 * Time.deltaTime)).normalized;
            // It points hard at a flying blade. When the blade hangs still, the arm sinks and only follows it loosely.
            if (guided is Vector3 seen)
            {
                bool still = (seen - bladeWas).magnitude < 5 * Time.deltaTime;
                bladeWas = seen;
                resting = Mathf.MoveTowards(resting, still ? 1 : 0, Time.deltaTime * (still ? 1.8f : 7));
            }
            float share = guiding * guiding * (3 - 2 * guiding) * (1 - 0.65f * resting);
            void Aim(int joint, Vector3 way) => arm[joint].rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(arm[joint + 1].position - arm[joint].position, way), share) * arm[joint].rotation;
            // The fingers wind slowly while the blade waits.
            float wind = Time.time * 2.6f;
            pointing = Vector3.Slerp(pointing, (pointing + (transform.right * Mathf.Sin(wind) + transform.up * Mathf.Cos(wind)) * 0.05f).normalized, resting);
            Aim(0, (pointing - transform.up * (0.28f + 0.25f * resting * Mathf.Sin(wind * 0.6f)) + transform.right * 0.12f).normalized);
            Aim(1, (pointing + transform.up * 0.10f).normalized);
        }

        /// <summary>"Cast" for a sword strike, "Spell" or "Talisman" for those. Strikes in a row differ from each other.</summary>
        public void Cast(string state = "Cast")
        {
            if (state == "Cast")
            {
                strike = sinceStrike > 2.5f ? 0 : (strike + 1) % Strikes.Length;
                sinceStrike = 0;
                state = Strikes[strike];
                // The whole body goes into it.
                leanSpeed += Throw[strike];
                effort = Mathf.Min(1, effort + 0.4f);
                nextStance = 0.5f;      // out of the strike straight into a new stance, not back into the old one
                surgeSpeed += 2.6f;
                if (state == "Whirl") { spin = -360; spinSpeed = 0; }
            }
            else if (state == "Spell") { leanSpeed += new Vector3(-90, 0, 0); surgeSpeed -= 1.5f; }
            OneShot(state, state == "Spell" ? 0.95f : 0.72f, 0.05f);
        }

        /// <param name="blow">Which way the blow pushes.</param>
        /// <param name="strength">0 to 1.</param>
        public void Hit(Vector3 blow, float strength)
        {
            if (defeated) return;
            Vector3 local = Quaternion.Inverse(transform.rotation) * blow.normalized;
            float force = Mathf.Lerp(190, 620, strength);
            leanSpeed += new Vector3(local.z * force, local.x * force * 0.7f, -local.x * force);
            heldUntil = Time.time + Mathf.Lerp(0.03f, HoldTime, strength);
            hurtUntil = Time.time + Mathf.Lerp(0.3f, 1.0f, strength);
            effort = Mathf.Min(1, effort + 0.2f + 0.6f * strength);
            // Struck in the middle, the trunk goes with the blow at once and the limbs come after it.
            knockSpeed += Vector3.ClampMagnitude(new Vector3(local.x, local.y * 0.4f, local.z), 1) * Mathf.Lerp(1.6f, 6.5f, strength);
            swingSpeed += new Vector2(-local.z, local.x) * (Mathf.Lerp(80, 380, strength) * room);
            thrown = blow.normalized * Mathf.Lerp(1.5f, 3.5f, strength);
            thrown.y = 0;
            if (strength > 0.15f) OneShot(local.x > 0 ? "HitRight" : "Hit", 0.42f, 0.03f);
        }

        public void Defeat()
        {
            if (defeated) return;
            defeated = true;
            gathers = null;
            if (shows == "Defeat") return;
            shows = "Defeat";
            legs = 0;
            animator.CrossFadeInFixedTime("Defeat", 0.12f, 0);
        }

        void OneShot(string state, float seconds, float fade)
        {
            if (defeated) return;
            busyUntil = Time.time + seconds;
            gathers = null;
            kicks = state != "Talisman";
            Act(state, torso > 0.1f ? fade : 0);
            if (!kicks) return;
            if (legs > 0.1f) animator.CrossFadeInFixedTime(state, fade, Legs, 0);
            else animator.Play(state, Legs, 0);
        }

        void Act(string state, float fade)
        {
            if (fade > 0) animator.CrossFadeInFixedTime(state, fade, Torso, 0);
            else animator.Play(state, Torso, 0);
        }

        // After the clips have posed the bones.
        void LateUpdate()
        {
            if (tails == null || Time.deltaTime <= 0) return;
            if (!defeated)
            {
                // The back untwists what the hips are turned, so the shoulders and the arms keep to the opponent.
                float heave = breath * Mathf.Lerp(1.3f, 2.8f, effort);
                // A gesture has a shape of its own, so the stance shows less through it. While a blade gathers, the body winds up more and more.
                bool gathering = gathers != null;
                float free = 1 - (gathering ? 0.35f : 0.75f) * torso, wound = gathering ? 1 - Mathf.Exp(-1.6f * gathered) : 0, strain = wound * 0.9f * Mathf.Sin(Time.time * 47);
                float twist = (stance[0] * free + 17 * wound) / trunk.Length, bow = (stance[1] * free - 9 * wound + strain) / trunk.Length, aslant = stance[2] * free * (1 - 0.35f * heavy) / trunk.Length;
                // Leaning into the flight, the back bends up again: a body is a bow, not a plank.
                float curve = 0.42f * (1 - 0.7f * torso);
                Quaternion upward = Quaternion.AngleAxis(-Mathf.Clamp(lean.x, -25, 25) * curve / trunk.Length, model.right) * Quaternion.AngleAxis(-Mathf.Clamp(lean.z, -25, 25) * curve / trunk.Length, model.forward);
                foreach (Transform joint in trunk) joint.rotation = upward * Quaternion.AngleAxis(twist, model.up) * Quaternion.AngleAxis(bow, model.right) * Quaternion.AngleAxis(aslant, model.forward) * Quaternion.AngleAxis(-hipTurn / trunk.Length, model.up) * Quaternion.AngleAxis(-heave, model.right) * joint.rotation;
                // The legs are heavy and come after. Bent legs swing less, or a kick would lose its shape. One hangs lower than the other.
                float loose = 1 - 0.7f * legs;
                for (int i = 0; i < 2; i++)
                {
                    float own = loose * (i == 0 ? 1 : 0.62f), drawn = room * Mathf.Max(0, stance[3 + i]) * loose;
                    float beat = Mathf.Sin(paddle + i * 2.5f), kneel = loose * (10 + 9 * beat) * Mathf.Lerp(0.5f, 1, stride.magnitude);
                    knees[i * 3].rotation = Quaternion.AngleAxis(swing.x * own - drawn + loose * room * 6 * beat, model.right) * Quaternion.AngleAxis(-swing.y * own, model.forward) * knees[i * 3].rotation;
                    knees[i * 3 + 1].rotation = Quaternion.AngleAxis(Mathf.Max(0, swing.x) * own * 0.5f + drawn * 1.35f + kneel, model.right) * knees[i * 3 + 1].rotation;
                }
                // Arms have weight too, unless a gesture holds them.
                float easy = 1 - (gathering ? 0.35f : 0.8f) * torso, wave = Time.time * 1.4f + 2 * transform.GetSiblingIndex();
                otherArm.rotation = Quaternion.AngleAxis(easy * (swing.x * 0.45f + 5 * Mathf.Sin(wave) - stance[5]), model.right) * Quaternion.AngleAxis(easy * (4 * Mathf.Sin(wave * 0.7f) - swing.y * 0.4f), model.forward) * otherArm.rotation;
                Transform elbow = otherArm.GetChild(0);
                elbow.rotation = Quaternion.AngleAxis(-easy * Mathf.Max(0, stance[6]), model.right) * elbow.rotation;
                // The hand comes last: it drags behind what the arm does, and the shoulders rise with the breath.
                otherHand.rotation = Quaternion.AngleAxis(easy * Mathf.Clamp((stanceSpeed[6] + stanceSpeed[5]) * 0.16f + 6 * Mathf.Sin(wave * 0.9f - 0.8f), -28, 28), model.right) * otherHand.rotation;
                otherArm.rotation = Quaternion.AngleAxis(-heave * 1.2f * easy, model.forward) * otherArm.rotation;
                easy *= 1 - guiding * (1 - 0.6f * resting);
                arm[0].rotation = Quaternion.AngleAxis(easy * (swing.x * 0.28f + 5 * Mathf.Sin(wave + 1.9f)), model.right) * Quaternion.AngleAxis(easy * (4 * Mathf.Sin(wave * 0.8f + 1) - swing.y * 0.3f), model.forward) * arm[0].rotation;
                arm[1].rotation = Quaternion.AngleAxis(easy * 7 * Mathf.Sin(wave * 0.6f), model.right) * arm[1].rotation;
                // The fingers that gather a blade draw circles in the air, faster as it fills.
                if (gathering)
                {
                    float circle = gathered * (3.2f + 0.9f * Mathf.Min(gathered, 3)), wide = Mathf.Clamp01(gathered * 2.5f);
                    arm[0].rotation = Quaternion.AngleAxis(wide * 13 * Mathf.Sin(circle), model.forward) * Quaternion.AngleAxis(wide * 13 * Mathf.Cos(circle), model.right) * arm[0].rotation;
                    arm[1].rotation = Quaternion.AngleAxis(wide * 22 * Mathf.Sin(circle - 0.8f), model.forward) * Quaternion.AngleAxis(wide * 22 * Mathf.Cos(circle - 0.8f), model.right) * arm[1].rotation;
                }
                Steer();
                // The eyes stay on the opponent, as far as a neck turns.
                Vector3 toFoe = looksAt - transform.position - Vector3.up * Waist;
                Quaternion tilted = model.rotation * Quaternion.Inverse(transform.rotation);
                Quaternion upright = Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(tilted), 0.5f);
                float up = Mathf.Asin(Mathf.Clamp(toFoe.normalized.y, -1, 1)) * Mathf.Rad2Deg;
                // It tips a little against the shoulders and nods after the body, so it is never bolted on.
                Quaternion tip = Quaternion.AngleAxis(-0.35f * stance[2] - 0.012f * stanceSpeed[0], model.forward) * Quaternion.AngleAxis(0.5f * heave - 0.03f * leanSpeed.x * (1 - torso), model.right);
                head.rotation = Quaternion.AngleAxis(-Mathf.Clamp(up, -35, 35) * 0.7f, transform.right) * tip * upright * head.rotation;
            }
            face.Show(looksAt + Vector3.up * 0.55f, Mood(), defeated && fallTime > 1.1f, Time.deltaTime);
            Vector3 wind = new Vector3(1.3f, 0, 0.6f) * (0.7f + 0.5f * Mathf.Sin(Time.time * 0.9f));
            int parts = Mathf.CeilToInt(Time.deltaTime / 0.012f);
            Drag(parts, wind);
            Ripple(Time.deltaTime);
            fresh = false;
        }

        // The bones carry the cloth as a whole. The shader sends smaller waves down it, faster and higher the harder the air pulls.
        void Ripple(float dt)
        {
            if (blocks == null) return;
            float air = down ? 0 : Mathf.Clamp01(lastVelocity.magnitude / FullSpeed * 0.75f + push.magnitude * 0.012f);
            pulled = Mathf.Lerp(pulled, air, 1 - Mathf.Exp(-(air > pulled ? 7 : 2.5f) * dt));
            ran = Mathf.Repeat(ran + (down ? 0 : 1.6f + 9 * pulled) * dt, 200 * Mathf.PI);      // both waves of the shader fit into this
            var wave = new Vector4(ran, down ? 0 : pulled, 0, 0);
            for (int i = 0; i < blocks.Length; i++)
            {
                if (blocks[i] == null) continue;
                blocks[i].SetVector(Wave, wave);
                blocks[i].SetVector(Right, model.right);
                blocks[i].SetVector(Faces, model.forward);
                body.SetPropertyBlock(blocks[i], i);
            }
        }

        void Drag(int parts, Vector3 wind)
        {
            settled = down ? settled + Time.deltaTime : 0;
            if (settled > 1.8f) { foreach (Tail tail in tails) tail.Lie(); return; }
            // The bones are set from the clip once, so the small steps are taken one bone at a time from the root outwards.
            foreach (Tail tail in tails)
            {
                Quaternion posed = tail.bone.rotation;
                for (int i = 0; i < parts; i++)
                {
                    tail.bone.rotation = posed;
                    tail.Follow(Time.deltaTime / parts, fresh, wind, Mathf.Clamp01(settled * 2));
                }
            }
        }
    }
}
