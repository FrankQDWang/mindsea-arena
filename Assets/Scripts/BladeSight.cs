using UnityEngine;
using UnityEngine.UI;

namespace Mindsea.Game
{
    /// <summary>
    /// Keeps the person in touch with their own sword while it is out. A small number goes along with it: how far it
    /// is from the opponent, or, once it is about to go out of control, how far it is from the person. When the sword
    /// leaves the view, the number waits at the edge of the screen, with an arrow that points to it.
    /// </summary>
    public sealed class BladeSight : MonoBehaviour
    {
        public static bool Mark = true;         // to film the fight without it
        const float Out = 2.6f;                 // metres from the pilot at which a sword is out
        const float Far = 0.72f;                // of the reach of control: from here on it is about to be lost
        const float Side = 118, Above = 195, Below = 210;       // room along the edges for the mark, in a layout 1080 high
        const float Kept = 0.25f;               // seconds for which the arrow stays, so that it does not flicker

        /// <summary>Whether a sword of the person has left them.</summary>
        public static bool IsOut(Arena world, int slot) => (world.B[2 * slot].P - world.B[0].P).Length() > Out;

        RectTransform area, mark;
        CanvasGroup shown, edge;
        RawImage arrow;
        Text words;
        Image shade;
        Vector2 place;
        Text missed;
        Image behind;
        float missShown;
        const float MissStays = 1.4f;           // seconds
        float seenOut, strength, pointing, turn;

        public void Build(Texture picture)
        {
            area = (RectTransform)Ui.Canvas(gameObject, -1).transform;
            mark = Ui.Place<RectTransform>(area, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10, 10));
            shown = mark.gameObject.AddComponent<CanvasGroup>();
            shown.alpha = 0;
            edge = Ui.Place<RectTransform>(mark, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10, 10)).gameObject.AddComponent<CanvasGroup>();
            Ui.Disc(edge.transform, new Vector2(0.5f, 0.5f), Vector2.zero, 104, new Color(0.03f, 0.05f, 0.07f, 0.72f));
            arrow = new GameObject("Arrow", typeof(RectTransform)).AddComponent<RawImage>();
            arrow.transform.SetParent(edge.transform, false);
            arrow.texture = picture;
            arrow.raycastTarget = false;
            arrow.rectTransform.sizeDelta = new Vector2(118, 118);
            shade = Ui.Shade(mark, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one);
            words = Ui.Label(mark, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260, 36), 25, TextAnchor.MiddleCenter);
            behind = Ui.Shade(area, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(250, 62));
            behind.enabled = false;
            missed = Ui.Label(area, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260, 40), 27, TextAnchor.MiddleLeft);
            missed.enabled = false;
        }

        /// <summary>Says beside the foe by how much a strike has just missed.</summary>
        /// <param name="beside">From the foe to the sword when it was closest.</param>
        public void Miss(float gap, Vector3 beside, Camera view)
        {
            Vector3 seen = view.transform.InverseTransformDirection(beside);
            float across = Mathf.Abs(seen.x), up = Mathf.Abs(seen.y), deep = Mathf.Abs(seen.z);
            string way = up >= across && up >= deep ? seen.y > 0 ? "高了" : "低了" : across >= deep ? seen.x > 0 ? "偏右" : "偏左" : seen.z < 0 ? "短了" : "过了";
            missed.text = gap < 0.1f ? "只差一点" : way + " " + gap.ToString("0.0") + " 米";
            missShown = MissStays;
        }

        /// <summary>Call once per picture, with where the foe is drawn.</summary>
        void ShowMiss(Vector3 foe, Camera view)
        {
            missShown -= Time.deltaTime;
            Vector3 seen = view.WorldToViewportPoint(foe);
            missed.enabled = behind.enabled = Mark && missShown > 0 && seen.z > 0.3f;
            if (!missed.enabled) return;
            float clear = 60 + 420 / Mathf.Max(1, seen.z);         // beside the body, which is larger when it is near
            missed.rectTransform.anchoredPosition = new Vector2((seen.x - 0.5f) * area.rect.width + clear + 130, (seen.y - 0.5f) * area.rect.height + 40);
            behind.rectTransform.anchoredPosition = missed.rectTransform.anchoredPosition + new Vector2(-60, 0);
            missed.color = new Color(Ui.Paper.r, Ui.Paper.g, Ui.Paper.b, Mathf.Clamp01(missShown / 0.4f));
        }

        public void Hide()
        {
            shown.alpha = strength = pointing = seenOut = missShown = 0;
            missed.enabled = behind.enabled = false;
        }

        /// <param name="limit">Metres from the pilot up to which the sword can be controlled.</param>
        public void Show(Vector3 pilot, Vector3 blade, Vector3 foe, float limit, Camera view, Color qi)
        {
            ShowMiss(foe, view);
            float away = Vector3.Distance(blade, pilot), strain = Mathf.InverseLerp(Far, 1, away / limit);
            Vector3 seen = view.WorldToViewportPoint(blade);
            bool visible = seen.z > 0.3f && seen.x > 0.02f && seen.x < 0.98f && seen.y > 0.03f && seen.y < 0.97f;
            seenOut = !visible && away > Out ? Kept : seenOut - Time.deltaTime;
            bool points = seenOut > 0, fresh = strength <= 0;
            strength = Mathf.MoveTowards(strength, Mark && away > Out ? 1 : 0, Time.deltaTime * 7);
            pointing = Mathf.MoveTowards(pointing, points ? 1 : 0, Time.deltaTime * 7);
            shown.alpha = strength;
            edge.alpha = pointing;
            if (strength <= 0) return;

            Vector2 room = area.rect.size / 2;
            Vector3 local = view.transform.InverseTransformPoint(blade);
            // Straight behind the lens there is no left or right, so what is behind goes to the bottom.
            var way = new Vector2(local.x, local.y + Mathf.Min(local.z, 0));
            if (way.sqrMagnitude < 1e-4f) way = Vector2.down;
            way.Normalize();
            float right = room.x - Side, up = way.y > 0 ? room.y - Above : room.y - Below;
            Vector2 goal = points
                ? way * Mathf.Min(right / Mathf.Max(1e-3f, Mathf.Abs(way.x)), up / Mathf.Max(1e-3f, Mathf.Abs(way.y)))
                : new Vector2((seen.x - 0.5f) * area.rect.width, (seen.y - 0.5f) * area.rect.height);
            // In view the number keeps to the sword. On its way to the edge and along it, it glides.
            float steady = fresh || !points && pointing <= 0 ? 1 : 1 - Mathf.Exp(-16 * Time.deltaTime);
            place = Vector2.Lerp(place, goal, steady);
            turn = Mathf.LerpAngle(turn, Mathf.Atan2(-way.x, way.y) * Mathf.Rad2Deg, steady);
            mark.anchoredPosition = place;
            // At the lower edge the words stand above the arrow, clear of the bars and of the signs for the keys.
            words.rectTransform.anchoredPosition = shade.rectTransform.anchoredPosition = new Vector2(0, Mathf.Lerp(-46, points && place.y < 80 - room.y + Below ? 72 : -72, pointing));
            arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, turn);
            arrow.color = Color.Lerp(Color.Lerp(qi, Color.white, 0.3f), Ui.Warning, strain);
            words.color = Color.Lerp(Ui.Paper, Ui.Warning, strain);
            string metres = (strain > 0 ? away : Vector3.Distance(blade, foe)).ToString("0") + " 米";
            words.text = strain > 0 ? "离你 " + metres : points ? "离对手 " + metres : metres;
            shade.rectTransform.sizeDelta = new Vector2(words.preferredWidth + 70, 58);
        }
    }
}
