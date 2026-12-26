using UnityEngine;

namespace Mindsea.Game
{
    /// <summary>
    /// Makes a flying sword easy to find and to place: a sword of light around it that keeps its size on the screen when it is far
    /// away, a mark on the stage straight below it, and a thread between the two. Only the picture: the sword hits where it always did.
    /// </summary>
    public sealed class SwordLight : MonoBehaviour
    {
        public Renderer blade, thread, mark;
        const float Near = 7, Far = 17;             // metres from the camera between which the light takes over from the steel
        const float MostGrown = 2.6f;
        const float Stage = 17.5f, Low = 0.9f, High = 2.2f;     // a sword lower than this needs no mark to be placed

        static readonly int Hilt = Shader.PropertyToID("_Hilt"), Tip = Shader.PropertyToID("_Tip"), Half = Shader.PropertyToID("_Half"),
            Distant = Shader.PropertyToID("_Far"), Power = Shader.PropertyToID("_Power"), Qi = Shader.PropertyToID("_Qi"), Thread = Shader.PropertyToID("_Thread");
        MaterialPropertyBlock block;
        Color qi;
        float marked;                   // 0 to 1: how much of the mark on the stage is shown
        const float Round = 0.4f;       // a disc of light is so much larger than a sword that it would hide the stone in it
        bool round;
        float back, front, half;        // the sword along its own axis, and half its width

        /// <summary>How much larger than life a sword is drawn at this distance from the camera.</summary>
        public static float Grown(float distance) => Mathf.Clamp(distance / Near, 1, MostGrown);

        Renderer path;
        float sure;                     // 0 to 1: how brightly the path is drawn

        public void Restart(Color owner, Transform model)
        {
            if (!path)
            {
                path = Instantiate(thread, thread.transform.parent);
                path.name = "Path";
            }
            block = new MaterialPropertyBlock();
            qi = owner;
            var size = new Bounds();
            bool any = false;
            foreach (MeshFilter part in model.GetComponentsInChildren<MeshFilter>())
            {
                Bounds b = part.sharedMesh.bounds;
                Matrix4x4 here = transform.worldToLocalMatrix * part.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = here.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1)));
                    if (any) size.Encapsulate(corner); else size = new Bounds(corner, Vector3.zero);
                    any = true;
                }
            }
            back = size.min.z;
            front = size.max.z;
            half = Mathf.Clamp(Mathf.Max(size.extents.x, size.extents.y) * 0.42f, 0.045f, 0.2f);
            // Whatever is as wide as it is long is a disc of light.
            round = Mathf.Max(size.extents.x, size.extents.y) > 0.6f * size.extents.z;
            if (round)
            {
                back = front = (back + front) / 2;
                half = size.extents.z * 0.7f;
            }
            foreach (Renderer part in new[] { blade, thread, mark, path }) part.localBounds = new Bounds(Vector3.zero, Vector3.one * 60);
        }

        public void Hide() => blade.enabled = thread.enabled = mark.enabled = path.enabled = false;

        /// <summary>Draws the way it will fly in the next moment, from the tip on. Bright when it leads into the foe.</summary>
        /// <param name="way">From the sword to where it will be, null for no path.</param>
        public void Lead(Vector3? way, bool meets, float distance)
        {
            path.enabled = way != null;
            if (way == null) { sure = 0; return; }
            sure = Mathf.MoveTowards(sure, meets ? 1 : 0, 9 * Time.deltaTime);
            Vector3 at = transform.position, along = way.Value.normalized;
            block.SetColor(Qi, Color.Lerp(qi, Color.white, 0.5f * sure));
            block.SetFloat(Distant, 1);
            block.SetFloat(Half, Mathf.Lerp(0.012f, 0.03f, sure) * Grown(distance));
            block.SetFloat(Thread, 1);
            block.SetFloat(Power, Mathf.Lerp(1, 4, sure));
            block.SetVector(Hilt, at + along * Mathf.Min(front * Grown(distance), way.Value.magnitude));
            block.SetVector(Tip, at + way.Value);
            path.SetPropertyBlock(block);
        }

        /// <param name="force">0 to 1: how hard it strives.</param>
        /// <param name="marks">Whether the place below it matters now.</param>
        public void Show(Camera view, float distance, float force, bool marks)
        {
            float far = Mathf.InverseLerp(Near, Far, distance), grown = Grown(distance);
            Vector3 at = transform.position, along = transform.forward * grown;
            block.SetColor(Qi, qi);
            block.SetFloat(Distant, Mathf.Max(far, 0.35f * force));
            block.SetFloat(Power, (Mathf.Lerp(0.55f, 1, Mathf.Max(far, force)) + 0.35f * force) * (round ? Round : 1));
            block.SetFloat(Half, half * grown);
            block.SetFloat(Thread, 0);
            block.SetVector(Hilt, at + along * back);
            block.SetVector(Tip, at + along * front);
            blade.enabled = true;
            blade.SetPropertyBlock(block);

            // Straight below, unless it is over the abyss.
            marked = Mathf.MoveTowards(marked, marks ? 1 : 0, 4 * Time.deltaTime);
            bool over = marked > 0 && new Vector2(at.x, at.z).magnitude < Stage && at.y > Low;
            thread.enabled = mark.enabled = over;
            if (!over) return;
            float shown = marked * Mathf.InverseLerp(Low, High, at.y);
            var ground = new Vector3(at.x, 0.03f, at.z);
            block.SetVector(Hilt, ground);
            block.SetVector(Tip, at);
            block.SetFloat(Half, 0.010f * grown);
            block.SetFloat(Thread, 1);
            block.SetFloat(Power, shown);
            thread.SetPropertyBlock(block);
            block.SetFloat(Power, 0.75f * shown);
            mark.SetPropertyBlock(block);
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            float size = 1.15f * Mathf.Clamp(Vector3.Distance(view.transform.position, ground) / 10, 1, 1.8f);
            mark.transform.SetPositionAndRotation(ground, Quaternion.LookRotation(Vector3.down, heading.sqrMagnitude > 1e-3f ? heading : Vector3.forward));
            mark.transform.localScale = new Vector3(size, size, size);
        }
    }
}
