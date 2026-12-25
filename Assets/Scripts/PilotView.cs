using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>Shows one pilot. Chooses animations from the world state and never changes it.</summary>
    public sealed class PilotView : MonoBehaviour
    {
        public Animator animator;
        public Renderer body;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        string current;
        float busyUntil;
        bool defeated;
        string gathers;
        float armed;
        const int Arms = 1;     // the animation layer that moves the arms alone, so a pilot can gather while flying

        public void Restart(Color robe)
        {
            defeated = false;
            busyUntil = 0;
            gathers = null;
            animator.SetLayerWeight(Arms, armed = 0);
            current = null;
            Play("Idle", 0);
            UnityEngine.Material[] materials = body.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null || materials[i].name != "Robe") continue;
                var block = new MaterialPropertyBlock();
                block.SetColor(BaseColor, robe);
                body.SetPropertyBlock(block, i);
            }
        }

        public void Show(Vector3 center, float footOffset, Vector3 velocity, Vector3 facing)
        {
            transform.position = center - Vector3.up * footOffset;
            facing.y = 0;
            if (facing.sqrMagnitude > 0.01f && !defeated)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(facing), 1 - Mathf.Exp(-12 * Time.deltaTime));
            if (!defeated && Time.time >= busyUntil) Play(MoveState(transform.InverseTransformDirection(velocity)), 0.2f);
        }

        /// <summary>"Raise" while a blade gathers overhead, "Draw" while it gathers behind, null otherwise. Call every frame.</summary>
        public void Gather(string pose)
        {
            bool free = !defeated && Time.time >= busyUntil;
            if (pose != null && pose != gathers) animator.CrossFadeInFixedTime(pose, armed > 0.1f ? 0.15f : 0, Arms, 0);
            if (pose != null) gathers = pose;
            armed = Mathf.MoveTowards(armed, free && pose != null ? 1 : 0, Time.deltaTime * (free ? 5 : 14));
            if (armed == 0) gathers = null;
            animator.SetLayerWeight(Arms, armed);
        }

        static string MoveState(Vector3 local)
        {
            if (new Vector2(local.x, local.z).magnitude < 1.5f) return "Idle";
            if (Mathf.Abs(local.x) > Mathf.Abs(local.z)) return local.x > 0 ? "FlyRight" : "FlyLeft";
            return local.z > 0 ? "Fly" : "FlyBack";
        }

        /// <summary>"Cast" for a sword strike, "Spell" or "Talisman" for those.</summary>
        public void Cast(string state = "Cast") { OneShot(state, state == "Spell" ? 1 : 0.75f); }
        public void Hit() { OneShot("Hit", 0.45f); }

        public void Defeat()
        {
            defeated = true;
            Play("Defeat", 0.1f);
        }

        void OneShot(string state, float seconds)
        {
            if (defeated) return;
            busyUntil = Time.time + seconds;
            current = state;
            animator.CrossFadeInFixedTime(state, 0.06f, 0, 0);
        }

        void Play(string state, float fade)
        {
            if (current == state) return;
            current = state;
            animator.CrossFadeInFixedTime(state, fade);
        }
    }
}
