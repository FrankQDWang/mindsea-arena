using System.Collections.Generic;
using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// Shows one pilot. Everything here follows from the world state and never changes it.
    /// The clips give the poses. This gives them weight: the body leans into a start and rocks back at a stop,
    /// a blow knocks it off its axis, the head keeps to the opponent, and cloth and hair are dragged along.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class PilotView : MonoBehaviour
    {
        public Animator animator;
        public Renderer body;
        [ColorUsage(false, true)] public Color rim;     // the light from behind, in the colour of the pilot's side
        static readonly int Rim = Shader.PropertyToID("_Rim"), BaseColor = Shader.PropertyToID("_BaseColor"), Sideways = Animator.StringToHash("Sideways"), Ahead = Animator.StringToHash("Ahead");
        static readonly string[] Strikes = { "Cast", "Sweep", "Chop" };

        const int Torso = 1;                // the animation layer from the waist up, so a pilot strikes without losing the flight below
        const float FullSpeed = 7;          // m/s at which the flight poses are reached
        const float Waist = 0.95f;          // the body turns about this height
        const float HoldTime = 0.07f;       // how long a blow freezes the picture of the one it hits

        Transform model, head;
        Tail[] tails;
        Vector2 stride, strideSpeed;        // how much of the flight poses shows: right, ahead
        Vector3 lastVelocity, push;         // push: acceleration, smoothed
        Vector3 lean, leanSpeed;            // degrees: pitch, turn, roll
        float lastTurn;
        float busyUntil, heldUntil, torso, sinceStrike = 9;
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
            Vector3 tip, speed;

            public void Follow(float dt, bool snap, Vector3 wind)
            {
                Vector3 from = bone.position, wanted = bone.TransformVector(axis), goal = from + wanted;
                if (snap || (tip - goal).sqrMagnitude > 4) { tip = goal; speed = Vector3.zero; return; }
                speed += ((goal - tip) * stiff + (wind - speed) * air) * dt;
                speed *= Mathf.Exp(-damp * dt);
                tip += speed * dt;
                Vector3 now = Vector3.RotateTowards(wanted.normalized, (tip - from).normalized, most * Mathf.Deg2Rad, 0) * wanted.magnitude;
                Vector3 kept = from + now;
                speed += (kept - tip) / Mathf.Max(dt, 1e-3f) * 0.4f;      // the cloth is not elastic
                speed = Vector3.ClampMagnitude(speed, 25);
                tip = kept;
                bone.rotation = Quaternion.FromToRotation(wanted, now) * bone.rotation;
            }
        }

        void Prepare()
        {
            if (tails != null) return;
            model = animator.transform;
            var bones = new Dictionary<string, Transform>();
            foreach (Transform t in model.GetComponentsInChildren<Transform>()) bones[t.name] = t;
            head = bones["head"];
            // Loose things are chains of bones, named "skirt_0a", "skirt_0b" or "hair_1", "hair_2", from the root to the tip.
            // The nearer the tip, the slower it is pulled back and the further it may swing.
            var list = new List<Tail>();
            void Chain(float stiff, float damp, float air, float most, params string[] names)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    if (!bones.TryGetValue(names[i], out Transform bone)) return;
                    // The last bone has no child to point at. It goes on in the direction of the one before it.
                    Vector3 axis = i + 1 < names.Length ? bone.InverseTransformPoint(bones[names[i + 1]].position) : bone.parent.InverseTransformPoint(bone.position);
                    float far = names.Length > 1 ? i / (names.Length - 1f) : 1;
                    list.Add(new Tail { bone = bone, axis = axis, stiff = Mathf.Lerp(stiff, stiff * 0.42f, far), damp = Mathf.Lerp(damp, damp * 0.7f, far), air = Mathf.Lerp(air, air * 1.9f, far), most = Mathf.Lerp(most * 0.55f, most, far) });
                }
            }
            for (int i = 0; i < 8; i++) Chain(130, 5.5f, 0.9f, 36, $"skirt_{i}a", $"skirt_{i}b", $"skirt_{i}c");
            Chain(105, 4, 1.0f, 60, "hair_1", "hair_2", "hair_3");
            foreach (string part in new[] { "l", "m", "r" }) Chain(75, 4, 1.3f, 55, $"cape_{part}_1", $"cape_{part}_2", $"cape_{part}_3");
            foreach (string side in new[] { "l", "r" }) Chain(95, 4.5f, 1.3f, 48, "sleeve_" + side, "sleeve_" + side + "2");
            tails = list.ToArray();
        }

        public void Restart(Color robe)
        {
            Prepare();
            defeated = false;
            fresh = true;
            busyUntil = heldUntil = 0;
            gathers = null;
            stride = strideSpeed = Vector2.zero;
            lastVelocity = push = lean = leanSpeed = Vector3.zero;
            animator.speed = 1;
            animator.SetLayerWeight(Torso, torso = 0);
            animator.Play("Move", 0, 0);
            shows = "Move";
            UnityEngine.Material[] materials = body.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor(Rim, rim);
                if (materials[i] && materials[i].name == "Robe") block.SetColor(BaseColor, robe);
                body.SetPropertyBlock(block, i);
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
            if (dt <= 0) return;

            Vector3 change = fresh ? Vector3.zero : Vector3.ClampMagnitude((velocity - lastVelocity) / dt, 60);
            lastVelocity = velocity;
            push = Vector3.Lerp(push, change, 1 - Mathf.Exp(-14 * dt));
            Quaternion back = Quaternion.Inverse(transform.rotation);
            Vector3 local = back * velocity, pushed = back * push;

            Vector2 wanted = Vector2.ClampMagnitude(new Vector2(local.x, local.z) / FullSpeed, 1);
            stride = Vector2.SmoothDamp(stride, wanted, ref strideSpeed, 0.13f, 100, dt);
            animator.SetFloat(Sideways, stride.x);
            animator.SetFloat(Ahead, stride.y);

            float turned = fresh ? 0 : Mathf.DeltaAngle(lastTurn, transform.eulerAngles.y) / dt;
            lastTurn = transform.eulerAngles.y;
            // Into the push: forward when it speeds up, rocking back when it brakes, banking in a turn.
            var goal = new Vector3(Mathf.Clamp(pushed.z * 0.75f - local.y * 0.9f, -24, 24), 0, Mathf.Clamp(-pushed.x * 0.75f - turned * 0.035f, -22, 22));
            if (defeated) goal = Vector3.zero;
            const float Stiff = 120, Damp = 13;     // a little under what would stop it dead, so it swings past once
            if (!held)
            {
                leanSpeed += ((goal - lean) * Stiff - leanSpeed * Damp) * Mathf.Min(dt, 0.04f);
                lean += leanSpeed * Mathf.Min(dt, 0.04f);
            }
            Quaternion tilt = Quaternion.Euler(lean);
            float breath = defeated ? 0 : 0.03f * Mathf.Sin(Time.time * 1.9f + transform.GetSiblingIndex()) * (1 - stride.magnitude);
            Vector3 waist = Vector3.up * Waist;
            model.localRotation = tilt;
            model.localPosition = waist - tilt * waist + Vector3.up * breath;

            sinceStrike += dt;
            bool acts = !defeated && Time.time < busyUntil;
            float weight = acts || !defeated && gathers != null ? 1 : 0;
            torso = Mathf.MoveTowards(torso, weight, dt * (weight > torso ? 16 : 3.6f));
            float eased = torso * torso * (3 - 2 * torso);
            animator.SetLayerWeight(Torso, eased);
        }

        /// <summary>"Raise" while a blade gathers overhead, "Draw" while it gathers behind, null otherwise. Call every frame.</summary>
        public void Gather(string pose)
        {
            if (defeated || Time.time < busyUntil) return;
            if (pose != null && pose != gathers) Act(pose, torso > 0.1f ? 0.16f : 0);
            gathers = pose;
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
                leanSpeed += new Vector3(strike == 2 ? 190 : 120, strike == 1 ? 260 : -170, strike == 1 ? -60 : 40);
            }
            else if (state == "Spell") leanSpeed += new Vector3(-110, 0, 0);
            OneShot(state, state == "Spell" ? 0.95f : 0.62f, 0.05f);
        }

        /// <param name="blow">Which way the blow pushes.</param>
        /// <param name="strength">0 to 1.</param>
        public void Hit(Vector3 blow, float strength)
        {
            if (defeated) return;
            Vector3 local = Quaternion.Inverse(transform.rotation) * blow.normalized;
            float force = Mathf.Lerp(150, 430, strength);
            leanSpeed += new Vector3(local.z * force, local.x * force * 0.7f, -local.x * force);
            heldUntil = Time.time + Mathf.Lerp(0.03f, HoldTime, strength);
            if (strength > 0.15f) OneShot("Hit", 0.38f, 0.03f);
        }

        public void Defeat()
        {
            if (defeated) return;
            defeated = true;
            gathers = null;
            if (shows == "Defeat") return;
            shows = "Defeat";
            animator.CrossFadeInFixedTime("Defeat", 0.12f, 0);
        }

        void OneShot(string state, float seconds, float fade)
        {
            if (defeated) return;
            busyUntil = Time.time + seconds;
            gathers = null;
            Act(state, torso > 0.1f ? fade : 0);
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
                // The eyes stay on the opponent, as far as a neck turns.
                Vector3 toFoe = looksAt - transform.position - Vector3.up * Waist;
                Quaternion tilted = model.rotation * Quaternion.Inverse(transform.rotation);
                Quaternion upright = Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(tilted), 0.5f);
                float up = Mathf.Asin(Mathf.Clamp(toFoe.normalized.y, -1, 1)) * Mathf.Rad2Deg;
                head.rotation = Quaternion.AngleAxis(-Mathf.Clamp(up, -35, 35) * 0.7f, transform.right) * upright * head.rotation;
            }
            Vector3 wind = new Vector3(1.3f, 0, 0.6f) * (0.7f + 0.5f * Mathf.Sin(Time.time * 0.9f));
            int parts = Mathf.CeilToInt(Time.deltaTime / 0.012f);
            Drag(parts, wind);
            fresh = false;
        }

        void Drag(int parts, Vector3 wind)
        {
            // The bones are set from the clip once, so the small steps are taken one bone at a time from the root outwards.
            foreach (Tail tail in tails)
            {
                Quaternion posed = tail.bone.rotation;
                for (int i = 0; i < parts; i++)
                {
                    tail.bone.rotation = posed;
                    tail.Follow(Time.deltaTime / parts, fresh, wind);
                }
            }
        }
    }
}
