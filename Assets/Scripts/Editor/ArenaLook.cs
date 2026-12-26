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
    public static class ArenaLook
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
            ["Stone"] = new Skin { tint = new Color(0.60f, 0.61f, 0.62f), grey = 0.85f, vary = 0.40f, relief = 1.1f, grown = 0.36f, wet = 0.5f, shine = 0.75f },
            ["StoneWarm"] = new Skin { tint = new Color(0.68f, 0.64f, 0.58f), grey = 0.70f, vary = 0.36f, relief = 1.1f, grown = 0.36f, wet = 0.5f, shine = 0.75f },
            ["StoneDark"] = new Skin { tint = new Color(0.34f, 0.35f, 0.37f), grey = 0.85f, vary = 0.36f, relief = 1.2f, grown = 0.42f, wet = 0.5f, shine = 0.75f },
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

        /// <summary>One material of a pilot. weave is the photographed thread, size how many metres of it one picture shows.</summary>
        struct Garment
        {
            public string weave;
            public Color color, fret;
            public float size, relief, thread, smooth, metal, fuzz, through, torn, dust, hair, flesh, locks, flutter;
            public bool holes;          // the picture of its own is torn: what is clear in it is not there
            public bool painted;        // has a picture of its own, from pilot_face.py
            public string photo;        // the picture of that name, with Normal beside it if relief is not 0
            public string strands;      // another picture of hairs than Strands
        }

        static Garment Cloth(string weave, float r, float g, float b, float smooth, float fuzz, float torn, float dust, float through = 0.5f) =>
            new Garment { weave = weave, color = new Color(r, g, b), size = 0.22f, relief = 2.2f, thread = 1, smooth = smooth, fuzz = fuzz, torn = torn, dust = dust, through = through };

        static Garment Plain(string weave, float r, float g, float b, float smooth, float metal, float relief = 1.4f, float thread = 0.8f) =>
            new Garment { weave = weave, color = new Color(r, g, b), size = 0.3f, relief = relief, thread = thread, smooth = smooth, metal = metal, dust = 0.25f };

        // By the names the models give them.
        static readonly Dictionary<string, Garment> Garments = new Dictionary<string, Garment>
        {
            ["Robe"] = Cloth("Linen", 0.2f, 0.2f, 0.2f, 0.26f, 0.8f, 0.10f, 0.55f),
            ["RobeInner"] = Cloth("Linen", 0.27f, 0.25f, 0.21f, 0.20f, 0.6f, 0.06f, 0.60f),
            ["Cape"] = Cloth("Wool", 0.045f, 0.036f, 0.036f, 0.14f, 1.2f, 0.17f, 0.60f, 0.25f),
            ["Sash"] = Cloth("Silk", 0.13f, 0.022f, 0.018f, 0.42f, 0.5f, 0.05f, 0.30f),
            ["Trouser"] = Cloth("Linen", 0.022f, 0.020f, 0.020f, 0.18f, 0.4f, 0, 0.4f, 0),
            ["ElderSash"] = Cloth("Silk", 0.030f, 0.025f, 0.026f, 0.42f, 0.5f, 0.05f, 0.30f),
            ["Trim"] = new Garment { weave = "Silk", color = new Color(0.030f, 0.026f, 0.026f), fret = new Color(0.40f, 0.27f, 0.12f), size = 0.2f, relief = 1.5f, thread = 1, smooth = 0.4f, dust = 0.3f },
            ["Leather"] = Plain("Leather", 0.055f, 0.034f, 0.023f, 0.45f, 0),
            ["Wood"] = Plain("Leather", 0.034f, 0.017f, 0.012f, 0.55f, 0, 0.7f, 0.5f),
            ["Gold"] = Plain("Leather", 0.42f, 0.27f, 0.12f, 0.62f, 0.85f, 1.6f, 1.2f),
            ["Skin"] = new Garment { weave = "Leather", color = new Color(0.385f, 0.258f, 0.190f), size = 0.12f, relief = 0.35f, thread = 0.12f, smooth = 0.42f, through = 0.15f, flesh = 1 },
            ["Face"] = new Garment { weave = "Leather", color = Color.white, size = 0.05f, relief = 0.22f, thread = 0.05f, smooth = 0.40f, through = 0.15f, flesh = 1, painted = true },
            ["ElderFace"] = new Garment { weave = "Leather", color = Color.white, size = 0.05f, relief = 0.30f, thread = 0.05f, smooth = 0.36f, through = 0.12f, flesh = 1, painted = true },
            ["Iris"] = new Garment { weave = "Silk", color = new Color(0.085f, 0.040f, 0.018f), size = 1, smooth = 0.92f },
            ["EyeWhite"] = new Garment { weave = "Silk", color = new Color(0.42f, 0.39f, 0.35f), size = 1, smooth = 0.75f },
            ["Eye"] = new Garment { weave = "Silk", color = new Color(0.014f, 0.008f, 0.005f), size = 1, smooth = 0.92f },
            ["Hair"] = new Garment { weave = "Silk", color = new Color(0.020f, 0.017f, 0.017f), size = 1, smooth = 0.55f, through = 0.7f, hair = 1 },
            ["ElderHair"] = new Garment { weave = "Silk", color = new Color(0.36f, 0.35f, 0.33f), size = 1, smooth = 0.42f, through = 0.6f, hair = 1 },
            ["Fur"] = new Garment { weave = "Silk", color = new Color(0.075f, 0.055f, 0.042f), size = 1, smooth = 0.22f, through = 0.8f, hair = 1 },
        };

        // People whose skin and clothes are read from drawings of them carry a picture for each part, with the light of the drawing mostly taken out.
        static Garment Read(string photo, float smooth, float relief, float fuzz = 0, float flesh = 0, float r = 1, float g = 1, float b = 1) =>
            new Garment { weave = "Silk", color = new Color(r, g, b), size = 1, relief = relief, smooth = smooth, fuzz = fuzz, flesh = flesh, through = flesh > 0 ? 0.12f : 0.15f, photo = photo };

        static Garment Strand(float r, float g, float b, float smooth, float through, float locks = 0) =>
            new Garment { weave = "Silk", color = new Color(r, g, b), size = 1, smooth = smooth, through = through, hair = 1, strands = "Hairs", locks = locks };

        static ArenaLook()
        {
            Garments["HeHunSkin"] = Read("HeHunSkin", 0.24f, 0.9f, 0, 1, 0.76f, 0.84f, 0.94f);
            Garments["HeHunNeck"] = Read("HeHunNeck", 0.22f, 0, 0, 1, 0.76f, 0.84f, 0.94f);
            Garments["HeHunHand"] = Read("HeHunHand", 0.24f, 0.9f, 0, 1, 0.70f, 0.78f, 0.88f);
            Garments["HeHunEyeL"] = Read("HeHunEyeL", 0.12f, 0, 0, 0, 0.74f, 0.74f, 0.78f);
            Garments["HeHunEyeR"] = Read("HeHunEyeR", 0.12f, 0, 0, 0, 0.74f, 0.74f, 0.78f);
            Garments["HeHunCoat"] = Read("HeHunCoat", 0.10f, 1, 0.3f);
            Garments["HeHunOutfit"] = Read("HeHunOutfit", 0.12f, 1, 0.2f);
            Garments["HeHunHood"] = Read("HeHunHood", 0.08f, 1, 0.10f, 0, 0.52f, 0.55f, 0.62f);
            Garments["HeHunTail"] = Read("HeHunTail", 0.08f, 1, 0.10f, 0, 0.52f, 0.55f, 0.62f);
            Garments["HeHunBack"] = Read("HeHunBack", 0.10f, 0, 0, 0, 0.55f, 0.55f, 0.58f);
            Garments["HeHunFurCore"] = Read("HeHunFurCore", 0.05f, 0, 0.5f, 0, 0.36f, 0.38f, 0.42f);
            Garments["HeHunFur"] = Strand(0.185f, 0.185f, 0.20f, 0.06f, 0.2f);
            Garments["HeHunHair"] = Strand(0.010f, 0.0085f, 0.0075f, 0.35f, 0.3f);
            Garments["HeHunUnder"] = Cloth("Linen", 0.022f, 0.020f, 0.020f, 0.18f, 0.4f, 0, 0.4f, 0);
            Garments["HeHunDark"] = new Garment { weave = "Silk", color = new Color(0.02f, 0.006f, 0.005f), size = 1, smooth = 0.1f };
            Garments["HeHunTooth"] = Plain("Silk", 0.34f, 0.31f, 0.27f, 0.5f, 0);
            Garments["HeHunGum"] = Plain("Silk", 0.16f, 0.05f, 0.045f, 0.5f, 0);
            Garments["MoSkin"] = Read("MoSkin", 0.24f, 0.9f, 0, 1, 0.76f, 0.82f, 0.90f);
            Garments["MoNeck"] = Read("MoNeck", 0.22f, 0, 0, 1, 0.76f, 0.82f, 0.90f);
            Garments["MoHand"] = Read("MoHand", 0.24f, 0.9f, 0, 1, 0.70f, 0.76f, 0.84f);
            Garments["MoEyeL"] = Read("MoEyeL", 0.12f, 0, 0, 0, 0.74f, 0.74f, 0.78f);
            Garments["MoEyeR"] = Read("MoEyeR", 0.12f, 0, 0, 0, 0.74f, 0.74f, 0.78f);
            Garments["MoOutfit"] = Read("MoOutfit", 0.08f, 0.8f, 0.10f, 0, 0.60f, 0.62f, 0.68f);
            Garments["MoHair"] = Strand(0.92f, 0.94f, 1.0f, 0.16f, 0.30f, 1);
            Garments["MoBrow"] = Strand(0.42f, 0.39f, 0.35f, 0.15f, 0.3f);
            Garments["JianSkin"] = Read("JianSkin", 0.24f, 0.9f, 0, 1, 0.74f, 0.82f, 0.90f);
            Garments["JianNeck"] = Read("JianNeck", 0.22f, 0, 0, 1, 0.80f, 0.86f, 0.92f);
            Garments["JianHand"] = Read("JianHand", 0.24f, 0.9f, 0, 1, 0.68f, 0.76f, 0.84f);
            Garments["JianEyeL"] = Read("JianEyeL", 0.12f, 0, 0, 0, 0.74f, 0.74f, 0.78f);
            Garments["JianEyeR"] = Read("JianEyeR", 0.12f, 0, 0, 0, 0.74f, 0.74f, 0.78f);
            Garments["JianOutfit"] = Read("JianOutfit", 0.08f, 0.45f, 0.08f, 0, 0.44f, 0.60f, 0.92f);
            Garments["JianHair"] = Strand(0.30f, 0.28f, 0.275f, 0.30f, 0.25f, 1);
            Garments["JianBrow"] = Strand(0.20f, 0.18f, 0.16f, 0.12f, 0.2f);
            Garments["ShuangSkin"] = Read("ShuangSkin", 0.24f, 0.9f, 0, 1, 0.76f, 0.83f, 0.92f);
            Garments["ShuangNeck"] = Read("ShuangNeck", 0.22f, 0, 0, 1, 0.76f, 0.83f, 0.92f);
            Garments["ShuangHand"] = Read("ShuangHand", 0.24f, 0.9f, 0, 1, 0.70f, 0.77f, 0.86f);
            Garments["ShuangEyeL"] = Read("ShuangEyeL", 0.12f, 0, 0, 0, 0.74f, 0.74f, 0.78f);
            Garments["ShuangEyeR"] = Read("ShuangEyeR", 0.12f, 0, 0, 0, 0.74f, 0.74f, 0.78f);
            Garments["ShuangOutfit"] = Read("ShuangOutfit", 0.08f, 0.8f, 0.10f, 0, 0.56f, 0.655f, 0.74f);
            Garments["ShuangUnder"] = Cloth("Linen", 0.075f, 0.075f, 0.055f, 0.15f, 0.4f, 0, 0.4f, 0);
            Garments["ShuangHat"] = Read("ShuangHat", 0.16f, 0.8f, 0, 0, 0.70f, 0.70f, 0.72f);
            Garment veil = Read("ShuangVeil", 0.05f, 0, 0.2f, 0, 0.60f, 0.68f, 0.74f);
            veil.holes = true;
            veil.through = 0.8f;
            Garments["ShuangVeil"] = veil;
            Garments["ShuangHair"] = Strand(0.60f, 0.60f, 0.63f, 0.20f, 0.30f, 1);
            Garments["ShiSkin"] = Read("ShiSkin", 0.26f, 0.9f, 0, 1, 0.76f, 0.83f, 0.92f);
            Garments["ShiBody"] = Read("ShiBody", 0.26f, 0.9f, 0, 1, 0.76f, 0.83f, 0.92f);
            Garments["ShiHand"] = Read("ShiHand", 0.24f, 0.9f, 0, 1, 0.70f, 0.77f, 0.86f);
            Garments["ShiEyeL"] = Read("ShiEyeL", 0.12f, 0, 0, 0, 0.74f, 0.74f, 0.78f);
            Garments["ShiEyeR"] = Read("ShiEyeR", 0.12f, 0, 0, 0, 0.74f, 0.74f, 0.78f);
            Garments["ShiOutfit"] = Read("ShiOutfit", 0.08f, 0.8f, 0.10f, 0, 0.80f, 0.80f, 0.84f);
            Garments["ShiHair"] = Strand(0.34f, 0.325f, 0.32f, 0.22f, 0.25f, 1);
            Garments["ShiShade"] = Plain("Silk", 0.01f, 0.01f, 0.01f, 0, 0);
            Garments["ShiBrow"] = Strand(0.034f, 0.029f, 0.027f, 0.12f, 0.2f);
            // Loose cloth waves. The models say how loose each point is.
            foreach (var (name, far) in new[] { ("HeHunOutfit", 0.07f), ("HeHunTail", 0.045f), ("MoOutfit", 0.075f), ("MoHair", 0.03f), ("JianOutfit", 0.075f), ("ShuangOutfit", 0.075f), ("ShuangVeil", 0.05f), ("ShiOutfit", 0.06f), ("ShiHair", 0.03f) })
            {
                Garment loose = Garments[name];
                loose.flutter = far;
                Garments[name] = loose;
            }
            Garments["HeHunSocket"] = new Garment { weave = "Silk", color = new Color(0.27f, 0.135f, 0.11f), size = 1, smooth = 0.5f, flesh = 1 };
        }

        public static void Clothe(GameObject model)
        {
            foreach (Renderer part in model.GetComponentsInChildren<Renderer>())
                part.sharedMaterials = part.sharedMaterials.Select(m => m && m.name == "HeHunLid" ? Lid(m.name) : m && Garments.TryGetValue(m.name, out Garment g) ? Material(m.name, g) : m).ToArray();
        }

        // The soft shadow of the upper lid on the eye.
        static UnityEngine.Material Lid(string name) => made.TryGetValue(name, out UnityEngine.Material known) && known ? known : made[name] = Made(name, "MindSea/Lid");

        static UnityEngine.Material Material(string name, Garment g)
        {
            if (made.TryGetValue(name, out UnityEngine.Material known) && known) return known;
            UnityEngine.Material m = made[name] = Made(name, "MindSea/Pilot");
            m.SetTexture("_Mask2D", Picture(g.weave + "Mask"));
            m.SetTexture("_Normal2D", Picture(g.weave + "Normal"));
            m.SetTexture("_Strand2D", Picture(g.strands ?? "Strands"));
            m.SetTexture("_Fret2D", Picture("Fret"));
            m.SetColor("_BaseColor", g.color.gamma);
            if (g.painted)
            {
                m.SetTexture("_Face2D", Picture(name));
                m.SetTexture("_FaceHeight2D", Picture(name + "Mask"));
            }
            if (g.photo != null) m.SetTexture("_Face2D", Picture(g.photo));
            if (g.photo != null && g.relief > 0) m.SetTexture("_FaceNormal2D", Picture(g.photo + "Normal"));
            m.SetFloat("_Painted", g.photo != null ? 2 : g.painted ? 1 : 0);
            Color fret = g.fret.gamma;
            fret.a = g.fret.maxColorComponent > 0 ? 1 : 0;
            m.SetColor("_FretColor", fret);
            foreach (var (key, value) in new[] { ("_Size", g.size), ("_Relief", g.relief), ("_Thread", g.thread), ("_Smooth", g.smooth), ("_Metal", g.metal), ("_Fuzz", g.fuzz), ("_Through", g.through), ("_Torn", g.torn), ("_Dust", g.dust), ("_Hair", g.hair), ("_Locks", g.locks), ("_Flutter", g.flutter), ("_Flesh", g.flesh), ("_Holes", g.holes ? 1 : 0), ("_Cut", g.holes || g.torn + g.hair > 0 ? 1 : 0) })
                m.SetFloat(key, value);
            if (g.holes || g.torn + g.hair > 0) m.EnableKeyword("_CUT");
            else m.DisableKeyword("_CUT");
            m.SetShaderPassEnabled("ShadowCaster", !name.EndsWith("Fur") && name != "ShiHair");      // single hairs would draw ticks on the neck; ShiShade casts for it
            if (name.EndsWith("Shade"))      // nobody sees it: it only casts the shadow of the hair
                foreach (string pass in new[] { "UniversalForward", "DepthOnly", "DepthNormals" }) m.SetShaderPassEnabled(pass, false);
            return m;
        }

        // Swords, by the names their models give the materials: colour, metal, smoothness, wear, relief, burns with qi, light inside.
        static readonly Dictionary<string, (Color color, float metal, float smooth, float worn, float relief, float lit, float clear)> Forged = new Dictionary<string, (Color, float, float, float, float, float, float)>
        {
            ["Steel"] = (new Color(0.50f, 0.51f, 0.53f), 1, 0.78f, 0.45f, 0.25f, 0, 0), ["DarkIron"] = (new Color(0.17f, 0.17f, 0.18f), 1, 0.60f, 0.75f, 0.8f, 0, 0),
            ["Gold"] = (new Color(0.46f, 0.30f, 0.13f), 1, 0.58f, 0.70f, 0.7f, 0, 0), ["Bronze"] = (new Color(0.30f, 0.21f, 0.12f), 1, 0.50f, 0.85f, 0.8f, 0, 0),
            ["Copper"] = (new Color(0.25f, 0.105f, 0.06f), 1, 0.52f, 0.80f, 0.8f, 0, 0), ["Moon"] = (new Color(0.44f, 0.46f, 0.52f), 1, 0.74f, 0.50f, 0.4f, 0, 0.1f),
            ["Grip"] = (new Color(0.045f, 0.026f, 0.022f), 0, 0.30f, 0.6f, 1.2f, 0, 0), ["Silk"] = (new Color(0.20f, 0.028f, 0.022f), 0, 0.35f, 0.4f, 0.6f, 0, 0), ["SilkPale"] = (new Color(0.36f, 0.34f, 0.30f), 0, 0.30f, 0.4f, 0.6f, 0, 0),
            ["Jade"] = (new Color(0.055f, 0.16f, 0.10f), 0, 0.80f, 0.4f, 0.2f, 0, 0.3f), ["BlackJade"] = (new Color(0.018f, 0.021f, 0.026f), 0, 0.84f, 0.3f, 0.2f, 0, 0.1f), ["WhiteJade"] = (new Color(0.42f, 0.41f, 0.35f), 0, 0.76f, 0.35f, 0.2f, 0, 0.2f),
            ["Bamboo"] = (new Color(0.040f, 0.105f, 0.055f), 0, 0.62f, 0.7f, 0.6f, 0, 0.15f), ["BambooPale"] = (new Color(0.15f, 0.19f, 0.085f), 0, 0.50f, 0.6f, 0.6f, 0, 0.1f),
            ["Ice"] = (new Color(0.16f, 0.25f, 0.30f), 0, 0.90f, 0.3f, 0.5f, 0, 1), ["IceCore"] = (new Color(0.35f, 0.45f, 0.50f), 0, 0.9f, 0, 0.2f, 0.7f, 1),
            ["Shade"] = (new Color(0.040f, 0.030f, 0.060f), 0.6f, 0.66f, 0.5f, 0.6f, 0, 0.25f), ["ShadeEdge"] = (new Color(0.2f, 0.15f, 0.3f), 0, 0.5f, 0, 0, 0.75f, 0),
            ["Meteor"] = (new Color(0.050f, 0.043f, 0.043f), 0.5f, 0.42f, 0.8f, 2.2f, 0, 0), ["MeteorCrack"] = (Color.grey, 0, 0.4f, 0, 0, 1, 0), ["Stele"] = (new Color(0.13f, 0.13f, 0.125f), 0, 0.28f, 0.8f, 2.0f, 0, 0),
            ["Rune"] = (Color.grey, 0, 0.4f, 0, 0, 1, 0),
        };

        /// <summary>Gives a sword its metals and stones.</summary>
        public static void Forge(GameObject sword)
        {
            foreach (Renderer part in sword.GetComponentsInChildren<Renderer>())
                part.sharedMaterials = part.sharedMaterials.Select(m => m && Forged.ContainsKey(m.name) ? Metal(m.name) : m).ToArray();
        }

        static UnityEngine.Material Metal(string name)
        {
            string key = "Blade " + name;
            if (made.TryGetValue(key, out UnityEngine.Material known) && known) return known;
            var f = Forged[name];
            UnityEngine.Material m = made[key] = Made(key, "MindSea/Blade");
            m.SetTexture("_Sky", Picture("Sky"));
            m.SetTexture("_Mask2D", Picture("LeatherMask"));
            m.SetTexture("_Normal2D", Picture(f.relief > 1.5f ? "DarkRockNormal" : "LeatherNormal"));
            m.SetColor("_Color", f.color.gamma);
            foreach (var (part, value) in new[] { ("_Metal", f.metal), ("_Smooth", f.smooth), ("_Worn", f.worn), ("_Relief", f.relief), ("_Lit", f.lit), ("_Clear", f.clear) }) m.SetFloat(part, value);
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
            string path = Surfaces + name + (name == "Sky" ? ".hdr" : name == "Needles" || name == "Grass" || name == "Strands" || name == "Hairs" || name.EndsWith("Veil") ? ".png" : ".jpg");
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
            if (name != "Hairs" && !name.EndsWith("Veil")) return;
            importer.mipMapsPreserveCoverage = true;        // or hair would thin out with the distance
            importer.alphaTestReferenceValue = 0.35f;
        }
    }
}
