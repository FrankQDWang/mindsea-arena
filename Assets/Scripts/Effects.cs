using System.Collections;
using System.Linq;
using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>Uses the effect prefabs by the rules in docs/art.md.</summary>
    public static class Effects
    {
        const float LongestEffect = 3;
        const float Below = -5;     // metres, inside the rock under the stage

        /// <summary>The prefab of a named look, or the standard one if there is no such look.</summary>
        public static GameObject Look(string kind, string name, GameObject standard)
        {
            GameObject found = string.IsNullOrEmpty(name) ? null : Resources.Load<GameObject>("Looks/" + kind + "/" + name);
            return found ? found : standard;
        }

        /// <summary>
        /// Draws every effect and sword once, below the stage where nobody sees it. The graphics chip prepares a picture when it is
        /// first drawn, and that took up to a fifth of a second in the middle of a fight.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Rehearse()
        {
            var battle = Object.FindAnyObjectByType<Battle>();
            if (battle) battle.StartCoroutine(Rehearsal(battle));
        }

        static IEnumerator Rehearsal(Battle battle)
        {
            Transform eye = Camera.main.transform;
            Vector3 ahead = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
            Vector3 place = eye.position + ahead * 20;
            place.y = Below;
            var stand = new GameObject("Rehearsal");
            var effects = new[] { battle.sparks, battle.wound, battle.spellBody, battle.spellCast, battle.spellBurst, battle.talismanTrigger, battle.launch };
            foreach (GameObject prefab in effects.Concat(Resources.LoadAll<GameObject>("Looks")).Where(p => p))
            {
                GameObject one = Object.Instantiate(prefab, place, Quaternion.identity, stand.transform);
                foreach (ParticleSystem part in one.GetComponentsInChildren<ParticleSystem>()) part.Simulate(0.06f, false, true);
            }
            foreach (WeaponView weapon in new[] { battle.lightSword, battle.heavySword, battle.stone })
            {
                GameObject one = Object.Instantiate(weapon.gameObject, place, Quaternion.identity, stand.transform);
                Object.Destroy(one.GetComponent<WeaponView>());
                one.SetActive(true);
                foreach (TrailRenderer trail in one.GetComponentsInChildren<TrailRenderer>()) trail.AddPositions(new[] { place, place + Vector3.right, place + Vector3.right * 2 });
            }
            for (int i = 0; i < 3; i++) yield return null;
            Object.Destroy(stand);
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
