using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>Uses the effect prefabs by the rules in docs/art.md.</summary>
    public static class Effects
    {
        const float LongestEffect = 3;

        /// <summary>The prefab of a named look, or the standard one if there is no such look.</summary>
        public static GameObject Look(string kind, string name, GameObject standard)
        {
            GameObject found = string.IsNullOrEmpty(name) ? null : Resources.Load<GameObject>("Looks/" + kind + "/" + name);
            return found ? found : standard;
        }

        /// <summary>Plays a one-shot effect facing a direction, then removes it.</summary>
        public static void Burst(GameObject prefab, Vector3 at, Vector3 forward, Color qi)
        {
            Quaternion rotation = forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward) : Quaternion.identity;
            GameObject effect = Object.Instantiate(prefab, at, rotation);
            Tint(effect, qi);
            Object.Destroy(effect, LongestEffect);
        }

        /// <summary>Colours everything except the parts named "Fixed", then restarts it in that colour.</summary>
        public static void Tint(GameObject effect, Color qi)
        {
            foreach (ParticleSystem part in effect.GetComponentsInChildren<ParticleSystem>())
            {
                if (!part.name.StartsWith("Fixed"))
                {
                    ParticleSystem.MainModule main = part.main;
                    main.startColor = qi;
                }
                part.Clear();
                part.Play();
            }
        }
    }
}
