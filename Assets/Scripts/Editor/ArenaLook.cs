using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Mindsea.Game.Editor
{
    /// <summary>The light, the air and the surfaces of the arena. SceneBuilder calls this; the results go to Assets/Generated.</summary>
    static class ArenaLook
    {
        const string Generated = "Assets/Generated";
        const string Surfaces = "Assets/Art/Surfaces/";

        /// <summary>A low sun behind old cloud: long shadows, a warm side and a cold side.</summary>
        public static void Light()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.85f, 0.68f);
            sun.intensity = 3.0f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.94f;
            sun.transform.rotation = Quaternion.Euler(21, 152, 0);
            RenderSettings.sun = sun;

            var sky = Made("Sky", "MindSea/Sky");
            sky.SetTexture("_Sky", Picture("Sky"));
            RenderSettings.skybox = sky;
            RenderSettings.fog = false;         // the haze below does this, and leaves transparent things alone
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.36f, 0.39f, 0.44f);
            RenderSettings.ambientEquatorColor = new Color(0.29f, 0.28f, 0.27f);
            RenderSettings.ambientGroundColor = new Color(0.13f, 0.12f, 0.11f);

            var haze = Made("Haze", "MindSea/Haze");
            haze.SetTexture("_Sky", Picture("Sky"));
            var veil = new GameObject("Haze");
            veil.AddComponent<MeshFilter>().sharedMesh = WholePicture();
            var renderer = veil.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = haze;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;

            var clouds = Made("Cloud Sea", "MindSea/Cloud Sea");
            clouds.SetTexture("_Sky", Picture("Sky"));
            GameObject sea = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.DestroyImmediate(sea.GetComponent<Collider>());
            sea.name = "Cloud Sea";
            sea.transform.position = new Vector3(0, -12, 0);
            sea.transform.localScale = Vector3.one * 180;
            var sheet = sea.GetComponent<Renderer>();
            sheet.sharedMaterial = clouds;
            sheet.shadowCastingMode = ShadowCastingMode.Off;
            sheet.receiveShadows = false;
        }

        // One triangle that covers the screen from any place, so it is never left out.
        static Mesh WholePicture()
        {
            var mesh = new Mesh { name = "Whole Picture", vertices = new[] { new Vector3(-1, -1, 0), new Vector3(-1, 3, 0), new Vector3(3, -1, 0) }, triangles = new[] { 0, 1, 2 } };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4000);
            AssetDatabase.CreateAsset(mesh, Generated + "/Whole Picture.asset");
            return mesh;
        }

        public static void Grade()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, Generated + "/Look.asset");
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.72f);
            profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.ACES);
            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.05f);
            color.contrast.Override(12);
            color.saturation.Override(-6);
            var tones = profile.Add<ShadowsMidtonesHighlights>(true);
            tones.shadows.Override(new Vector4(0.92f, 1.0f, 1.10f, 0));
            tones.highlights.Override(new Vector4(1.06f, 1.0f, 0.90f, 0));
            var edge = profile.Add<Vignette>(true);
            edge.intensity.Override(0.27f);
            edge.smoothness.Override(0.55f);
            var grain = profile.Add<FilmGrain>(true);
            grain.intensity.Override(0.16f);
            grain.response.Override(0.8f);
            foreach (VolumeComponent part in profile.components) AssetDatabase.AddObjectToAsset(part, profile);
            var volume = new GameObject("Look").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        /// <summary>Contact shadows in corners and folds.</summary>
        public static void Corners(UniversalRendererData renderer)
        {
            if (renderer.rendererFeatures.Any(f => f is ScreenSpaceAmbientOcclusion)) return;
            var feature = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
            feature.name = "Corners";
            AssetDatabase.AddObjectToAsset(feature, renderer);
            var options = new SerializedObject(feature);
            options.FindProperty("m_Settings.Intensity").floatValue = 1.6f;
            options.FindProperty("m_Settings.Radius").floatValue = 0.32f;
            options.FindProperty("m_Settings.DirectLightingStrength").floatValue = 0.3f;
            options.FindProperty("m_Settings.Falloff").floatValue = 70;
            options.FindProperty("m_Settings.Downsample").boolValue = true;
            options.ApplyModifiedPropertiesWithoutUndo();
            var list = new SerializedObject(renderer);
            SerializedProperty features = list.FindProperty("m_RendererFeatures"), map = list.FindProperty("m_RendererFeatureMap");
            features.arraySize++;
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long id);
            map.arraySize = features.arraySize;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
            list.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderer);
        }

        sealed class Skin
        {
            public string from = "Boulder", moss = "Litter";
            public Color tint = Color.white, mossTint = new Color(0.62f, 0.60f, 0.50f);
            public float grey = 0.6f, size = 2.4f, relief = 1, shine = 1, vary = 0, grown = 0, wet = 0, mossSize = 2.2f;
        }

        // By the names the models give their materials.
        static readonly Dictionary<string, Skin> Skins = new Dictionary<string, Skin>
        {
            ["Stone"] = new Skin { tint = new Color(0.60f, 0.61f, 0.62f), grey = 0.85f, vary = 0.40f, relief = 1.1f, grown = 0.36f, wet = 0.8f },
            ["StoneWarm"] = new Skin { tint = new Color(0.68f, 0.64f, 0.58f), grey = 0.70f, vary = 0.36f, relief = 1.1f, grown = 0.36f, wet = 0.8f },
            ["StoneDark"] = new Skin { tint = new Color(0.34f, 0.35f, 0.37f), grey = 0.85f, vary = 0.36f, relief = 1.2f, grown = 0.42f, wet = 0.8f },
            ["Rock"] = new Skin { from = "Cliff", tint = new Color(0.60f, 0.62f, 0.65f), grey = 0.85f, size = 8, relief = 1.5f, grown = 0.50f, mossSize = 5 },
            ["Earth"] = new Skin { from = "Litter", tint = new Color(0.55f, 0.52f, 0.46f), grey = 0.45f, size = 2.6f, relief = 1.3f },
            ["Bark"] = new Skin { from = "Bark", tint = new Color(0.40f, 0.37f, 0.35f), grey = 0.5f, size = 0.9f, relief = 1.6f, grown = 0.3f },
            ["OldIron"] = new Skin { from = "DarkRock", tint = new Color(0.62f, 0.60f, 0.60f), grey = 0.5f, size = 5, relief = 1.2f, shine = 1.6f, grown = 0.25f, mossSize = 4 },
            ["OldBronze"] = new Skin { from = "DarkRock", tint = new Color(0.95f, 0.80f, 0.55f), grey = 0.3f, size = 1.2f, shine = 1.8f },
        };

        /// <summary>Gives a model photographed surfaces instead of its plain colours.</summary>
        public static void Dress(GameObject model)
        {
            foreach (Renderer part in model.GetComponentsInChildren<Renderer>())
                part.sharedMaterials = part.sharedMaterials.Select(m => !m ? m : m.name == "Needles" || m.name == "Grass" ? Leaves(m.name) : Skins.TryGetValue(m.name, out Skin skin) ? Material(m.name, skin) : m).ToArray();
        }

        // Cloth, skin and metal of the pilots, by the names their models give them: colour, smoothness, metal.
        static readonly Dictionary<string, (Color color, float smooth, float metal)> Garments = new Dictionary<string, (Color, float, float)>
        {
            ["Robe"] = (Color.grey, 0.28f, 0), ["RobeInner"] = (new Color(0.30f, 0.28f, 0.25f), 0.22f, 0), ["Trim"] = (new Color(0.20f, 0.18f, 0.15f), 0.3f, 0),
            ["Sash"] = (new Color(0.15f, 0.028f, 0.024f), 0.35f, 0), ["Skin"] = (new Color(0.50f, 0.35f, 0.27f), 0.42f, 0), ["Gold"] = (new Color(0.55f, 0.38f, 0.17f), 0.62f, 0.85f),
            ["EyeWhite"] = (new Color(0.50f, 0.48f, 0.45f), 0.7f, 0), ["Lip"] = (new Color(0.36f, 0.16f, 0.14f), 0.45f, 0), ["Yoke"] = (new Color(0.035f, 0.035f, 0.045f), 0.35f, 0),
        };

        public static void Clothe(GameObject model)
        {
            foreach (Renderer part in model.GetComponentsInChildren<Renderer>())
                part.sharedMaterials = part.sharedMaterials.Select(m => m && Garments.TryGetValue(m.name, out var g) ? Garment(m.name, g.color, g.smooth, g.metal) : m).ToArray();
        }

        static UnityEngine.Material Garment(string name, Color color, float smooth, float metal)
        {
            if (made.TryGetValue(name, out UnityEngine.Material known) && known) return known;
            UnityEngine.Material m = made[name] = Made(name, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", color.gamma);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            return m;
        }

        static UnityEngine.Material Leaves(string name)
        {
            if (made.TryGetValue(name, out UnityEngine.Material known) && known) return known;
            UnityEngine.Material m = made[name] = Made(name, "MindSea/Foliage");
            m.SetTexture("_Leaf", Picture(name));
            m.SetColor("_Tint", name == "Grass" ? new Color(0.62f, 0.58f, 0.50f) : new Color(0.60f, 0.62f, 0.58f));
            m.SetFloat("_Through", name == "Grass" ? 1.1f : 0.5f);
            m.SetFloat("_Wind", name == "Grass" ? 0.16f : 0.14f);
            return m;
        }

        static readonly Dictionary<string, UnityEngine.Material> made = new Dictionary<string, UnityEngine.Material>();

        public static void Forget() { made.Clear(); }

        static UnityEngine.Material Material(string name, Skin skin)
        {
            if (made.TryGetValue(name, out UnityEngine.Material known) && known) return known;
            UnityEngine.Material m = made[name] = Made(name, "MindSea/Surface");
            m.SetTexture("_Color2D", Picture(skin.from));
            m.SetTexture("_Normal2D", Picture(skin.from + "Normal"));
            m.SetTexture("_Mask2D", Picture(skin.from + "Mask"));
            m.SetTexture("_MossColor2D", Picture(skin.moss));
            m.SetColor("_Tint", skin.tint);
            m.SetColor("_MossTint", skin.mossTint);
            foreach (var (key, value) in new[] { ("_Grey", skin.grey), ("_Size", skin.size), ("_Relief", skin.relief), ("_Shine", skin.shine), ("_Vary", skin.vary), ("_Moss", skin.grown), ("_Wet", skin.wet), ("_MossSize", skin.mossSize) })
                m.SetFloat(key, value);
            return m;
        }

        static UnityEngine.Material Made(string name, string shader)
        {
            var material = new UnityEngine.Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(material, Generated + "/" + name + ".mat");
            return material;
        }

        static Texture Picture(string name)
        {
            string path = Surfaces + name + (name == "Sky" ? ".hdr" : name == "Needles" || name == "Grass" ? ".png" : ".jpg");
            var texture = AssetDatabase.LoadAssetAtPath<Texture>(path);
            if (!texture) throw new FileNotFoundException(path);
            return texture;
        }
    }

    /// <summary>Import rules for the photographed surfaces.</summary>
    sealed class SurfaceImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Art/Surfaces/")) return;
            var importer = (TextureImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            if (name.EndsWith("Normal")) importer.textureType = TextureImporterType.NormalMap;
            else importer.sRGBTexture = !name.EndsWith("Mask") && name != "Sky";
            importer.mipmapEnabled = true;
            importer.anisoLevel = name == "Sky" ? 1 : 8;
            importer.maxTextureSize = 4096;
            if (name == "Sky") importer.wrapModeV = TextureWrapMode.Clamp;
            if (!assetPath.EndsWith(".png")) return;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
        }
    }
}
