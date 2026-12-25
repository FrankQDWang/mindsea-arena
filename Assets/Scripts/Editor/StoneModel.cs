using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Mindsea.Game.Editor
{
    /// <summary>
    /// The flying stone: a chipped lump as large as the body in the engine, with cracks that burn with the qi of
    /// its owner. It is made here and not in a modelling program, because it is only a lump with a few cuts.
    /// </summary>
    static class StoneModel
    {
        const float Radius = 0.3f;
        const int Rounds = 5;               // times that each triangle is split in four
        const float Crack = 0.022f;

        public static GameObject Make(Transform parent, string folder)
        {
            var points = new List<Vector3>();
            List<int> all = Ball(points);
            var random = new System.Random(11);
            Vector3 Any() => new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f).normalized;
            (Vector3 way, float far)[] cuts = Enumerable.Range(0, 16).Select(_ => (Any(), 0.80f + 0.14f * (float)random.NextDouble())).ToArray();
            // Cracks run where the stone meets a few bent planes.
            (Vector3 way, float at)[] cracks = Enumerable.Range(0, 3).Select(i => (Any(), -0.35f + 0.3f * i)).ToArray();
            float Off(Vector3 p) => cracks.Min(c => Mathf.Abs(Vector3.Dot(p, c.way) - c.at + 0.10f * Wave(p * 4) + 0.04f * Wave(p * 13)));

            var shaped = new Vector3[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 p = points[i];
                float far = 1;
                foreach (var (way, reach) in cuts) { float along = Vector3.Dot(p, way); if (along > 0.05f) far = Mathf.Min(far, reach / along); }
                far += 0.035f * Wave(p * 5) + 0.015f * Wave(p * 17);
                far -= 0.09f * Mathf.Clamp01(1 - Off(p) / (2.5f * Crack));
                shaped[i] = Vector3.Scale(p * far, new Vector3(0.95f, 0.90f, 1.12f)) * Radius;
            }
            var stone = new List<int>();
            var glow = new List<int>();
            for (int i = 0; i < all.Count; i += 3)
            {
                Vector3 middle = (points[all[i]] + points[all[i + 1]] + points[all[i + 2]]).normalized;
                (Off(middle) < Crack ? glow : stone).AddRange(new[] { all[i], all[i + 1], all[i + 2] });
            }
            var mesh = new Mesh { name = "Stone", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, subMeshCount = 2 };
            mesh.SetVertices(shaped);
            mesh.SetTriangles(stone, 0);
            mesh.SetTriangles(glow, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, folder + "/StoneModel.asset");

            var model = new GameObject("Stone", typeof(MeshFilter), typeof(MeshRenderer));
            model.transform.SetParent(parent, false);
            model.GetComponent<MeshFilter>().sharedMesh = mesh;
            // Forge puts the real materials in the place of these, by their names.
            model.GetComponent<MeshRenderer>().sharedMaterials = new[] { "Meteor", "MeteorCrack" }.Select(name => new UnityEngine.Material(Shader.Find("MindSea/Blade")) { name = name }).ToArray();
            ArenaLook.Forge(model);
            return model;
        }

        static float Wave(Vector3 p) => (Mathf.PerlinNoise(p.x + 31, p.y + 17) + Mathf.PerlinNoise(p.y + 53, p.z + 5) + Mathf.PerlinNoise(p.z + 11, p.x + 71)) / 1.5f - 1;

        static List<int> Ball(List<Vector3> points)
        {
            float t = (1 + Mathf.Sqrt(5)) / 2;
            foreach (var (x, y) in new[] { (-1f, t), (1f, t), (-1f, -t), (1f, -t) }) points.Add(new Vector3(x, y, 0).normalized);
            foreach (var (y, z) in new[] { (-1f, t), (1f, t), (-1f, -t), (1f, -t) }) points.Add(new Vector3(0, y, z).normalized);
            foreach (var (z, x) in new[] { (-1f, t), (1f, t), (-1f, -t), (1f, -t) }) points.Add(new Vector3(x, 0, z).normalized);
            var faces = new List<int> { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
            for (int round = 0; round < Rounds; round++)
            {
                var halves = new Dictionary<(int, int), int>();
                int Half(int a, int b)
                {
                    var key = (Mathf.Min(a, b), Mathf.Max(a, b));
                    if (halves.TryGetValue(key, out int known)) return known;
                    points.Add((points[a] + points[b]).normalized);
                    return halves[key] = points.Count - 1;
                }
                var next = new List<int>(faces.Count * 4);
                for (int i = 0; i < faces.Count; i += 3)
                {
                    int a = faces[i], b = faces[i + 1], c = faces[i + 2], ab = Half(a, b), bc = Half(b, c), ca = Half(c, a);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                faces = next;
            }
            return faces;
        }
    }
}
