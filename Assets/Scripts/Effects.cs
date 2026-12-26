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
            foreach (GameObject prefab in effects.Concat(Resources.LoadAll<GameObject>("Looks")).Concat(Resources.LoadAll<GameObject>("Clashes")).Where(p => p))
            {
                GameObject one = Object.Instantiate(prefab, place, Quaternion.identity, stand.transform);
                foreach (ParticleSystem part in one.GetComponentsInChildren<ParticleSystem>()) part.Simulate(0.06f, false, true);
            }
            foreach (Renderer part in new[] { battle.fields.sides[0].shell, battle.fields.sides[0].seal }) Object.Instantiate(part.gameObject, place, part.transform.rotation, stand.transform).GetComponent<Renderer>().enabled = true;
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

        const float Guarded = 3.4f;             // metres from its pilot within which a weapon that stops another one is a guard
        const float Again = 0.16f;              // seconds in which one meeting is not shown twice
        static float parried = -1;
        static GameObject ward, clash;

        /// <summary>
        /// A weapon or spell was stopped by a weapon of the other side. Held close to its pilot it is a guard, and the ward it raises
        /// flares up in the colour of the one who is safe. Out in the field two blades only ring. False: this was something else.
        /// </summary>
        public static bool Parry(Arena world, Impact hit, Color[] qi)
        {
            if (hit.Body < 2 || hit.Other < 2 || hit.Body % 2 == hit.Other % 2 || hit.Speed <= 3) return false;
            Body a = world.B[hit.Body], b = world.B[hit.Other];
            if (a == null || b == null) return false;
            if (Time.time - parried < Again && Time.time >= parried) return true;
            parried = Time.time;
            if (!ward) ward = Resources.Load<GameObject>("Clashes/Ward");
            if (!clash) clash = Resources.Load<GameObject>("Clashes/Clash");
            float Out(int body) => (world.B[body].P - world.B[body % 2].P).Length();
            int guard = Out(hit.Body) < Out(hit.Other) ? hit.Body : hit.Other, other = guard == hit.Body ? hit.Other : hit.Body;
            bool held = guard < 2 + 2 * world.WeaponSlots && Out(guard) < Guarded;
            Vector3 at = hit.Point.ToUnity(), forward = held ? at - world.B[guard % 2].P.ToUnity() : (world.B[other].P - world.B[guard].P).ToUnity();
            GameObject effect = Object.Instantiate(held ? ward : clash, at, forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward) : Quaternion.identity);
            // Seen from its edge a ward would be a line, so it leans toward whoever is looking.
            Vector3 eye = Camera.main.transform.position - at;
            if (held) effect.transform.rotation = Quaternion.LookRotation(Vector3.Slerp(forward.normalized * (Vector3.Dot(forward, eye) < 0 ? -1 : 1), eye.normalized, 0.55f));
            effect.transform.localScale = Vector3.one * (Mathf.Lerp(0.75f, 1.25f, hit.Speed / 40) * Mathf.Sqrt(SwordLight.Grown(Vector3.Distance(Camera.main.transform.position, at))));
            Tint(effect, qi[guard % 2]);
            Object.Destroy(effect, LongestEffect);
            return true;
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
