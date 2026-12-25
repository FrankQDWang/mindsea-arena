using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>
    /// Shows the person where the opponent's blades and spells are. In view, a ring closes on one that is coming,
    /// and opens and turns pale around one that was knocked away or missed. Out of view, an arrow around the
    /// crosshair points to it, and grows as it gets closer. Only what is a danger has the opponent's color.
    /// </summary>
    public sealed class ThreatView : MonoBehaviour
    {
        const float Circle = 250;               // distance of the arrows from the crosshair, in a layout 1080 high
        const float Warned = 1.2f;              // seconds before arrival at which an arrow starts to grow
        const float Edge = 0.03f;               // part of the screen along its edge that counts as out of view

        public Texture arrow, ring;
        static readonly Color Pale = new Color(0.86f, 0.88f, 0.88f);
        readonly RawImage[] arrows = new RawImage[4], rings = new RawImage[4];
        RectTransform area;

        void Awake()
        {
            area = (RectTransform)Ui.Canvas(gameObject, -1).transform;
            for (int i = 0; i < arrows.Length; i++)
            {
                arrows[i] = Picture(arrow);
                rings[i] = Picture(ring);
            }
        }

        RawImage Picture(Texture texture)
        {
            var image = new GameObject(texture.name, typeof(RectTransform)).AddComponent<RawImage>();
            image.transform.SetParent(transform, false);
            image.texture = texture;
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }

        public void Hide()
        {
            for (int i = 0; i < arrows.Length; i++) arrows[i].enabled = rings[i].enabled = false;
        }

        /// <param name="at">Where every body is drawn in this frame.</param>
        public void Show(Arena world, StrikeWatch watch, Vector3[] at, Camera view, Color foe)
        {
            Hide();
            int used = 0;
            for (int i = 3; i < world.B.Length && used < arrows.Length; i += 2)
            {
                if (world.B[i] == null) continue;
                StrikeWatch.Blade blade = watch.Blades[i];
                float near = blade.State == BladeState.Strike ? 1 - Mathf.Clamp01(blade.Arrival / Warned) : 0;
                Vector3 seen = view.WorldToViewportPoint(at[i]);
                bool visible = seen.z > 0.3f && seen.x > Edge && seen.x < 1 - Edge && seen.y > Edge && seen.y < 1 - Edge;
                float leaving = watch.Leaving(world, i);
                if (visible && leaving >= 0) Put(rings[used], OnScreen(seen), 0, Mathf.Lerp(70, 190, Mathf.Sqrt(leaving)), Color.Lerp(foe, Pale, 0.4f + leaving), 0.9f * (1 - leaving));
                else if (visible) Close(rings[used], blade.State, near, seen, foe);
                else Point(arrows[used], blade.State, near, view.transform.InverseTransformPoint(at[i]), foe);
                used++;
            }
        }

        Vector2 OnScreen(Vector3 seen) => new Vector2((seen.x - 0.5f) * area.rect.width, (seen.y - 0.5f) * area.rect.height);

        void Close(RawImage image, BladeState state, float near, Vector3 seen, Color foe)
        {
            bool strikes = state == BladeState.Strike;
            if (!strikes && state != BladeState.Gather) return;
            float size = strikes ? Mathf.Lerp(150, 56, near) : 96 + 10 * Mathf.Sin(Time.time * 9);
            Put(image, OnScreen(seen), 0, size, foe, strikes ? 0.55f + 0.45f * near : 0.5f);
        }

        void Point(RawImage image, BladeState state, float near, Vector3 local, Color foe)
        {
            // Straight behind the camera there is no left or right, so what is behind goes to the bottom.
            var direction = new Vector2(local.x, local.y + Mathf.Min(local.z, 0));
            if (direction.sqrMagnitude < 1e-4f) direction = Vector2.down;
            direction.Normalize();
            float size = 56, strength = 0.4f;
            bool danger = state == BladeState.Gather || state == BladeState.Strike;
            if (state == BladeState.Gather) { size = 84 + 8 * Mathf.Sin(Time.time * 9); strength = 0.75f; }
            if (state == BladeState.Strike) { size = Mathf.Lerp(100, 170, near); strength = 1; }
            Put(image, direction * Circle, Mathf.Atan2(-direction.x, direction.y) * Mathf.Rad2Deg, size, danger ? Color.Lerp(foe, Color.white, 0.35f * near) : Pale, strength);
        }

        static void Put(RawImage image, Vector2 position, float turn, float size, Color color, float strength)
        {
            image.enabled = true;
            color.a = strength;
            image.color = color;
            image.rectTransform.anchoredPosition = position;
            image.rectTransform.sizeDelta = new Vector2(size, size);
            image.rectTransform.localRotation = Quaternion.Euler(0, 0, turn);
        }
    }
}
