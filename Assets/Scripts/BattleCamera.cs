using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Mindsea.Game
{
    /// <summary>Over-the-shoulder camera for the player, side view of both pilots when watching.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class BattleCamera : MonoBehaviour
    {
        public float sensitivity = 0.12f;
        public Vector3 shoulder = new Vector3(0.9f, 0.75f, -4.2f);
        public float watchRadius = 15;  // inside the ring of pillars, so none stands in front of the view
        public float lockSharpness = 9;
        public Vector2 lockLead = new Vector2(24, 16);  // how far the mouse can aim off a locked opponent, degrees
        public float leadReturn = 1.2f;

        // Places beside the pilot, in metres to the right. The view slides to another one before a pillar gets in the way.
        static readonly float[] Sides = { 0.9f, -0.9f, 2.2f, -2.2f };
        const float Early = 0.9f, Tight = 0.3f;         // free space around a pillar: to start sliding, and to stay out of it
        const float Loose = 12, Touching = 3;           // metres between the two where the view begins and ends to step aside
        const float SlideTime = 0.22f, StayTime = 1;    // seconds

        public float Yaw { get; private set; }
        public bool Locked { get; set; } = true;
        /// <summary>True while the mouse belongs to the battle: hidden, and turning the view.</summary>
        public bool MouseCaptured
        {
            get => captured;
            set { captured = value; Cursor.lockState = value ? CursorLockMode.Locked : CursorLockMode.None; }
        }

        bool captured;
        float pitch = 8;
        Vector2 lead;
        float side = Sides[0], sideGoal = Sides[0], sideSpeed, sideKept;
        float reach = 1;
        float close;        // 0 to 1: the two are at arm's length, where the pilot would hide the opponent

        /// <summary>The person's own sword, which the view makes room for while it is out, or null.</summary>
        public Vector3? Wanted { get; set; }
        public static float Room = 1;       // 0 leaves the view as it is
        const float Wide = 10, Back = 1.6f;         // degrees and metres more while the sword is out
        float wide, lensAngle;

        public Ray CenterRay => new Ray(transform.position, transform.forward);

        // A dense screen has more pixels than the eye can tell apart. The battle is drawn with at most this many and
        // sharpened to the full size. Writing and marks on the screen are always drawn in full.
        const float MostPixels = 3.8e6f;
        int drawnFor;

        void Update() => Fit();
        void OnEnable() => Fit();
        void OnDisable() { Scale(1); Shader.DisableKeyword(NearEdge); }

        void Fit()
        {
            Camera lens = GetComponent<Camera>();
            int pixels = lens.targetTexture ? lens.targetTexture.width * lens.targetTexture.height : Screen.width * Screen.height;
            if (pixels == drawnFor) return;
            drawnFor = pixels;
            Scale(Mathf.Min(1, Mathf.Sqrt(MostPixels / pixels)));
        }

        static void Scale(float scale)
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline) pipeline.renderScale = scale;
        }

        // Near the edge of the stage, trees and stones between the camera and the pilot dissolve, see Way.hlsl.
        // It is on for the first moment too, so that the graphics chip has it ready before it is needed.
        const string NearEdge = "_NEAR_EDGE";

        static void MakeWay(bool wanted)
        {
            if (wanted || Time.timeSinceLevelLoad < 0.5f) Shader.EnableKeyword(NearEdge);
            else Shader.DisableKeyword(NearEdge);
        }

        void OnApplicationFocus(bool focused) { if (!focused) MouseCaptured = false; }

        public void Face(Vector3 direction)
        {
            Yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            pitch = 6;
            lead = Vector2.zero;
            side = sideGoal = Sides[0];
            sideSpeed = sideKept = 0;
            reach = 1;
            close = wide = 0;
        }

        /// <summary>
        /// Locked, the view keeps turning toward the opponent and the mouse aims ahead of them, so
        /// leading a moving target is still up to the player. Unlocked, the mouse turns the view.
        /// </summary>
        public void Follow(Vector3 pilot, Vector3 foe, Pillar[] pillars)
        {
            Vector2 mouse = Mouse.current != null && MouseCaptured
                ? Mouse.current.delta.ReadValue() * sensitivity : Vector2.zero;
            close = Mathf.Lerp(close, Locked ? Mathf.InverseLerp(Loose, Touching, (foe - pilot).magnitude) : 0, 1 - Mathf.Exp(-4 * Time.deltaTime));
            MakeRoom(pilot);
            if (Locked)
            {
                lead = (lead + mouse) * Mathf.Exp(-leadReturn * Time.deltaTime);
                lead = new Vector2(Mathf.Clamp(lead.x, -lockLead.x, lockLead.x), Mathf.Clamp(lead.y, -lockLead.y, lockLead.y));
                Vector3 toFoe = foe - (pilot + Quaternion.Euler(pitch, Yaw, 0) * Shoulder(side));
                float turn = 1 - Mathf.Exp(-lockSharpness * Time.deltaTime);
                float flat = new Vector2(toFoe.x, toFoe.z).magnitude;
                // Straight above or below there is no heading to follow, so keep the current one.
                if (flat > 0.5f) Yaw = Mathf.LerpAngle(Yaw, Mathf.Atan2(toFoe.x, toFoe.z) * Mathf.Rad2Deg + lead.x, turn);
                pitch = Mathf.Lerp(pitch, -Mathf.Atan2(toFoe.y, flat) * Mathf.Rad2Deg - lead.y, turn);
            }
            else
            {
                Yaw += mouse.x;
                pitch -= mouse.y;
            }
            pitch = Mathf.Clamp(pitch, -80, 80);
            Quaternion rotation = Quaternion.Euler(pitch, Yaw, 0);
            ChooseSide(pilot, rotation, pillars);
            side = Mathf.SmoothDamp(side, sideGoal, ref sideSpeed, SlideTime, float.PositiveInfinity, Mathf.Max(Time.deltaTime, 1e-4f));
            // Sliding is nearly always enough. Where it is not, the view moves in quickly and out again slowly.
            float free = Clear(pilot, rotation * Shoulder(side), pillars, Tight);
            if (Mathf.Abs(side - sideGoal) > 0.15f) free = Mathf.Max(free, 0.55f);      // the way is about to be free
            reach = Mathf.Lerp(reach, free, 1 - Mathf.Exp((free < reach ? -9 : -3) * Time.deltaTime));
            Place(pilot + rotation * Shoulder(side) * reach, rotation);
            MakeWay(new Vector2(steadyPosition.x, steadyPosition.z).magnitude > 11.5f);     // pillars stand at 17 m
        }

        // Slow, and the same for as long as the sword is out, so that the view does not breathe with every strike.
        void MakeRoom(Vector3 pilot)
        {
            if (lensAngle == 0) lensAngle = GetComponent<Camera>().fieldOfView;
            float goal = Wanted is Vector3 sword ? Room * Mathf.InverseLerp(3, 9, Vector3.Distance(sword, pilot)) : 0;
            wide = Mathf.Lerp(wide, goal, 1 - Mathf.Exp((goal > wide ? -3 : -0.7f) * Time.deltaTime));
            GetComponent<Camera>().fieldOfView = lensAngle + Wide * wide;
        }

        // Up close the view steps aside, up and back, so that the opponent can be seen past the pilot.
        Vector3 Shoulder(float right) => new Vector3(right * (1 + 0.9f * close), shoulder.y + 0.6f * close, shoulder.z - 0.9f * close - Back * wide);

        // Keeps the side it has while that is free, then takes the nearest free one. It goes back to the usual side after a while.
        void ChooseSide(Vector3 pilot, Quaternion rotation, Pillar[] pillars)
        {
            sideKept += Time.deltaTime;
            bool Free(float right) => Clear(pilot, rotation * Shoulder(right), pillars, Early) >= 1;
            if (Free(sideGoal))
            {
                if (sideGoal == Sides[0] || sideKept < StayTime || !Free(Sides[0]) || !Free((sideGoal + Sides[0]) / 2)) return;
                sideGoal = Sides[0];
            }
            else
            {
                float best = sideGoal;
                foreach (float right in Sides)
                    if (Free(right) && (best == sideGoal || Mathf.Abs(right - side) < Mathf.Abs(best - side))) best = right;
                if (best == sideGoal) return;
                sideGoal = best;
            }
            sideKept = 0;
        }

        /// <summary>Stands to the side of the line between the pilots, so both stay in view.</summary>
        public void Watch(Vector3 a, Vector3 b, bool cut)
        {
            if (lensAngle > 0) GetComponent<Camera>().fieldOfView = lensAngle;
            Vector3 middle = (a + b) / 2, line = Vector3.ProjectOnPlane(b - a, Vector3.up);
            Vector3 side = Vector3.Cross(Vector3.up, line).normalized;
            if (side == Vector3.zero) side = Vector3.ProjectOnPlane(transform.position - middle, Vector3.up).normalized;
            if (!cut && Vector3.Dot(side, transform.position - middle) < 0) side = -side;
            // Far enough to hold both pilots from any angle, because they circle faster than the camera does.
            // Where the ring leaves too little room, the rest of the distance is taken as height.
            float distance = (b - a).magnitude * 0.7f + 3.5f;
            Vector3 goal = middle + side * distance;
            Vector2 flat = Vector2.ClampMagnitude(new Vector2(goal.x, goal.z), watchRadius);
            float level = new Vector2(flat.x - middle.x, flat.y - middle.z).magnitude;
            float height = Mathf.Max(distance * 0.25f, Mathf.Sqrt(Mathf.Max(0, distance * distance - level * level)));
            goal = new Vector3(flat.x, middle.y + height, flat.y);

            // It hurries when the pilots are about to leave the picture on both sides.
            float spread = Mathf.InverseLerp(45, 70, Vector3.Angle(a - transform.position, b - transform.position));
            float move = cut ? 1 : 1 - Mathf.Exp(-Mathf.Lerp(1.6f, 6, spread) * Time.deltaTime);
            Vector3 position = Apart(Vector3.Lerp(cut ? goal : steadyPosition, goal, move), middle, a, b);
            Quaternion toBoth = Quaternion.LookRotation((a - position).normalized + (b - position).normalized);
            float behind = Mathf.InverseLerp(4, 14, Quaternion.Angle(transform.rotation, toBoth));
            Place(position, Quaternion.Slerp(transform.rotation, toBoth, cut ? 1 : 1 - Mathf.Exp(-Mathf.Lerp(5, 25, behind) * Time.deltaTime)));
            Yaw = transform.eulerAngles.y;
            MakeWay(false);
        }

        // Backs off, and up where the ring ends, just as far as it takes to see both pilots at once.
        Vector3 Apart(Vector3 from, Vector3 middle, Vector3 a, Vector3 b)
        {
            const float widest = 62, most = 14;     // degrees, metres
            Vector3 away = (from - middle + Vector3.up).normalized;
            Vector3 At(float back)
            {
                Vector3 at = from + away * back;
                Vector2 flat = Vector2.ClampMagnitude(new Vector2(at.x, at.z), watchRadius);
                return new Vector3(flat.x, at.y + new Vector2(at.x - flat.x, at.z - flat.y).magnitude, flat.y);
            }
            bool Fits(Vector3 at) => Vector3.Angle(a - at, b - at) <= widest;
            if (Fits(from)) return from;
            float near = 0, far = most;
            for (int i = 0; i < 12; i++)
            {
                float half = (near + far) / 2;
                if (Fits(At(half))) far = half; else near = half;
            }
            return At(far);
        }

        // How much of the way from the pilot to the camera is free of pillars, 0 to 1.
        static float Clear(Vector3 pilot, Vector3 offset, Pillar[] pillars, float space)
        {
            float free = 1;
            foreach (Pillar pillar in pillars)
            {
                float half = pillar.Height / 2;
                Vector3 center = pillar.Foot.ToUnity() + Vector3.up * half;
                free = Mathf.Min(free, Arena.Contact((pilot - center).ToCore(), offset.ToCore(), pillar.Radius + space, half));
            }
            return Mathf.Max(free, 0.15f);
        }

        /// <summary>A jolt from a blow, weaker the farther away it is. It moves the picture only a little and never the aim for long.</summary>
        public void Shake(Vector3 at, Vector3 blow, float strength)
        {
            strength *= Mathf.Clamp01(1.25f - Vector3.Distance(at, steadyPosition) / 26);
            Vector3 local = Quaternion.Inverse(steadyRotation) * blow.normalized;
            joltSpeed = Vector3.ClampMagnitude(joltSpeed + new Vector3(local.x, local.y, local.z) * (2.6f * strength), 3.5f);
            tremble = Mathf.Max(tremble, strength);
        }

        Vector3 jolt, joltSpeed, steadyPosition;
        Quaternion steadyRotation = Quaternion.identity;
        float tremble;

        void Place(Vector3 position, Quaternion rotation)
        {
            position.y = Mathf.Max(position.y, 0.35f);
            steadyPosition = position;
            steadyRotation = rotation;
            float dt = Mathf.Min(Time.deltaTime, 0.04f);
            joltSpeed += (jolt * -420 - joltSpeed * 22) * dt;
            jolt += joltSpeed * dt;
            tremble = Mathf.MoveTowards(tremble, 0, dt * 5);
            float t = Time.time, shaken = tremble * tremble;
            Vector3 quiver = new Vector3(Mathf.Sin(t * 97), Mathf.Sin(t * 113 + 1), 0) * (0.035f * shaken);
            transform.SetPositionAndRotation(position + rotation * (jolt + quiver), rotation * Quaternion.Euler(0, 0, Mathf.Sin(t * 83) * 0.7f * shaken));
        }
    }
}
