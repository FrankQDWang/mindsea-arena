using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>Shows where the spirit vein is, who holds it, and how close each side is to winning by it.</summary>
    public sealed class VeinView : MonoBehaviour
    {
        const float FloorQuad = 1.35f;      // the quad reaches past the circle, to leave room for the two arcs

        public Renderer shell, floor;
        public Color free = new Color(0.45f, 0.95f, 0.70f), contested = new Color(1f, 0.92f, 0.65f);

        static readonly int Tint = Shader.PropertyToID("_Color"), Strength = Shader.PropertyToID("_Strength"), Radius = Shader.PropertyToID("_Radius"),
            ColorA = Shader.PropertyToID("_ColorA"), ColorB = Shader.PropertyToID("_ColorB"), Held = Shader.PropertyToID("_Held");
        Color shown;
        float strength;

        void Awake() { shown = free; }

        /// <summary>How much of the time needed to win this side has, 0 to 1.</summary>
        public static float Share(Arena world, int side) => Mathf.Clamp01(world.VeinHeld[side] / (float)Mathf.Max(1, world.Laws.VeinTicks));

        /// <param name="calm">Before a fight: nobody has a claim on it yet.</param>
        public void Show(Arena world, Color[] qi, bool calm)
        {
            bool there = world.Laws.VeinTicks > 0;
            shell.enabled = floor.enabled = there;
            if (!there) return;
            Vector3 center = world.Laws.Vein.ToUnity();
            float radius = world.Laws.VeinRadius, onFloor = Mathf.Sqrt(Mathf.Max(0.01f, radius * radius - center.y * center.y));
            shell.transform.position = center;
            shell.transform.localScale = Vector3.one * (2 * radius);
            floor.transform.position = new Vector3(center.x, 0.03f, center.z);
            floor.transform.localScale = Vector3.one * (2 * onFloor * FloorQuad);

            int holder = calm ? -1 : world.VeinHolder;
            bool both = !calm && world.InVein(0) && world.InVein(1);
            float blend = 1 - Mathf.Exp(-6 * Time.deltaTime);
            shown = Color.Lerp(shown, holder >= 0 ? qi[holder] : both ? contested : free, blend);
            strength = Mathf.Lerp(strength, holder >= 0 ? 1.05f : both ? 1 + 0.35f * Mathf.Sin(Time.time * 9) : 0.8f, blend);
            shell.material.SetColor(Tint, shown);
            shell.material.SetFloat(Strength, strength);
            floor.material.SetColor(Tint, shown);
            floor.material.SetFloat(Radius, onFloor);
            floor.material.SetColor(ColorA, qi[0]);
            floor.material.SetColor(ColorB, qi[1]);
            floor.material.SetVector(Held, new Vector4(Share(world, 0), Share(world, 1)));
        }
    }
}
