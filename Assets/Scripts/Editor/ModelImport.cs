using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mindsea.Game.Editor
{
    /// <summary>Import rules for generated models: short clip names, loops for the movement clips, and scenery cut into blocks.</summary>
    public sealed class ModelImport : AssetPostprocessor
    {
        static readonly string[] Loops = { "Idle", "Fly", "FlyBack", "FlyLeft", "FlyRight" };

        public static readonly string[] People = { "HeHun", "MoWengui", "JianXiu" };       // with a face that moves

        public override uint GetVersion() => 6;

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/Art/Models/")) return;
            var importer = (ModelImporter)assetImporter;
            bool rigged = assetPath.EndsWith("Cultivator.fbx") || People.Any(p => assetPath.EndsWith("/" + p + ".fbx"));
            importer.importBlendShapes = rigged;
            importer.importBlendShapeNormals = ModelImporterNormals.None;
            importer.animationType = rigged ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
            if (rigged) importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.generateMeshLods = true;       // a pilot 15 m away does not need 130,000 triangles
            importer.isReadable |= assetPath.EndsWith("/Palm.fbx") || assetPath.EndsWith("/IceBurst.fbx");        // particles draw it
            importer.importCameras = importer.importLights = false;
        }

        void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith("Assets/Art/Models/")) return;
            var importer = (ModelImporter)assetImporter;
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                clip.name = clip.takeName.Split('|').Last();
                clip.loopTime = Loops.Contains(clip.name);
            }
            importer.clipAnimations = clips;
        }

        // In one piece, the stage and the peaks would be drawn whole for every shadow layer, even behind the camera.
        void OnPostprocessModel(GameObject model)
        {
            float block = assetPath.EndsWith("/Stage.fbx") ? 14 : assetPath.EndsWith("/Peaks.fbx") ? 80 : 0;
            if (block == 0) return;
            foreach (MeshFilter whole in model.GetComponentsInChildren<MeshFilter>()) Cut(whole, block);
        }

        void Cut(MeshFilter whole, float block)
        {
            Mesh from = whole.sharedMesh;
            UnityEngine.Material[] materials = whole.GetComponent<MeshRenderer>().sharedMaterials;
            Matrix4x4 place = whole.transform.localToWorldMatrix;
            Vector3[] points = from.vertices, normals = from.normals;
            Vector4[] tangents = from.tangents;
            Vector2[] uv = from.uv;
            Color[] colors = from.colors;
            var blocks = new SortedDictionary<(int, int), List<int>[]>();
            for (int part = 0; part < from.subMeshCount; part++)
            {
                int[] corners = from.GetTriangles(part);
                for (int i = 0; i < corners.Length; i += 3)
                {
                    Vector3 middle = place.MultiplyPoint3x4((points[corners[i]] + points[corners[i + 1]] + points[corners[i + 2]]) / 3);
                    var key = (Mathf.FloorToInt(middle.x / block), Mathf.FloorToInt(middle.z / block));
                    if (!blocks.TryGetValue(key, out List<int>[] parts)) blocks[key] = parts = Enumerable.Range(0, from.subMeshCount).Select(_ => new List<int>()).ToArray();
                    for (int k = 0; k < 3; k++) parts[part].Add(corners[i + k]);
                }
            }
            foreach (var entry in blocks)
            {
                var kept = new List<int>();
                var renamed = new Dictionary<int, int>();
                List<int>[] used = entry.Value.Where(p => p.Count > 0).ToArray();
                foreach (List<int> part in used)
                    for (int i = 0; i < part.Count; i++)
                    {
                        if (!renamed.TryGetValue(part[i], out int to))
                        {
                            renamed[part[i]] = to = kept.Count;
                            kept.Add(part[i]);
                        }
                        part[i] = to;
                    }
                T[] Of<T>(T[] all) => all.Length == 0 ? all : kept.Select(i => all[i]).ToArray();
                var mesh = new Mesh { name = whole.name + " " + entry.Key.Item1 + " " + entry.Key.Item2, indexFormat = kept.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.vertices = Of(points);
                mesh.normals = Of(normals);
                mesh.tangents = Of(tangents);
                mesh.uv = Of(uv);
                mesh.colors = Of(colors);
                mesh.subMeshCount = used.Length;
                for (int i = 0; i < used.Length; i++) mesh.SetTriangles(used[i], i);
                mesh.RecalculateBounds();
                MeshLodUtility.GenerateMeshLods(mesh, -1);
                mesh.UploadMeshData(true);
                context.AddObjectToAsset(mesh.name, mesh);
                var piece = new GameObject(mesh.name);
                piece.transform.SetParent(whole.transform, false);
                piece.AddComponent<MeshFilter>().sharedMesh = mesh;
                piece.AddComponent<MeshRenderer>().sharedMaterials = materials.Where((_, i) => entry.Value[i].Count > 0).ToArray();
            }
            Object.DestroyImmediate(whole.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(whole);
            Object.DestroyImmediate(from, true);
        }
    }
}
