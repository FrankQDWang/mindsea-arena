using System.Linq;
using UnityEditor;

namespace Mindsea.Game.Editor
{
    /// <summary>Import rules for generated models: short clip names, and loops for the movement clips.</summary>
    public sealed class ModelImport : AssetPostprocessor
    {
        static readonly string[] Loops = { "Idle", "Fly", "FlyBack", "FlyLeft", "FlyRight" };

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/Art/Models/")) return;
            var importer = (ModelImporter)assetImporter;
            importer.animationType = assetPath.EndsWith("Cultivator.fbx") ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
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
    }
}
