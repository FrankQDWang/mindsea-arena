using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mindsea.Art.Editor
{
    /// <summary>
    /// Builds the effect prefabs in Assets/Art/Effects. Edit this file rather than the prefabs.
    /// Every effect points its push direction along +Z. The game tints a particle system by setting
    /// its start colour; systems whose name starts with "Fixed" keep their own.
    /// </summary>
    public static partial class EffectBuilder
    {
        const string Root = "Assets/Art/Effects/";
        static readonly Color Qi = new Color(0.4f, 0.95f, 1f);

        [MenuItem("MindSea/Rebuild Effects")]
        public static void Build()
        {
            Directory.CreateDirectory(Root + "Materials");
            foreach (string path in Directory.GetFiles(Root + "Textures", "*.png"))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            SwordTrail();
            SwordGlow();
            SwordGather();
            Launch();
            Sparks();
            SpellBody();
            SpellCast();
            SpellBurst();
            TalismanTrigger();
            Mist();
            Looks();
            foreach (string path in Directory.GetFiles(Root + "Materials", "*.mat")) Normalize(path);
            AssetDatabase.SaveAssets();
            Debug.Log("Effects rebuilt");
        }

        static void SwordTrail()
        {
            var root = new GameObject("SwordTrail");
            var trail = root.AddComponent<TrailRenderer>();
            trail.time = 0.45f;
            trail.minVertexDistance = 0.08f;
            trail.widthMultiplier = 0.32f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(0.15f, 1), new Keyframe(1, 0.25f));
            trail.sharedMaterial = Blended("SwordTrail", 2.2f);
            trail.shadowCastingMode = ShadowCastingMode.Off;
            Save(root);
        }

        /// <summary>A soft halo along the blade, so a sword at rest stands out from the pale stage and shows whose it is.</summary>
        static void SwordGlow()
        {
            var root = new GameObject("SwordGlow");
            for (int i = 0; i < 8; i++)
            {
                ParticleSystem halo = Loop(root, "Halo " + i, "Soft", 1, 0.46f, 1.6f);
                halo.transform.localPosition = new Vector3(0, 0, 0.62f - 0.12f * i);
            }
            Save(root);
        }

        /// <summary>Qi streaming into a blade that waits overhead or behind for its strike. Runs until its emission is turned off.</summary>
        static void SwordGather()
        {
            var root = new GameObject("SwordGather");
            ParticleSystem core = Add(root, "Core", "Glow", 1.8f);
            ParticleSystem.MainModule main = core.main;
            main.startLifetime = 0.45f;
            main.startSpeed = 0;
            main.startSize = 2.6f;
            ParticleSystem.EmissionModule emission = core.emission;
            emission.rateOverTime = 7;
            NoShape(core);
            Grow(core, AnimationCurve.Linear(0, 1, 1, 0.25f));
            Fade(core, 0.4f, 0.7f);

            ParticleSystem stream = Add(root, "Stream", "Spark", 2);
            main = stream.main;
            main.startLifetime = 0.42f;
            main.startSpeed = -4.2f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.14f);
            emission = stream.emission;
            emission.rateOverTime = 60;
            ParticleSystem.ShapeModule shape = stream.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1.9f;
            shape.radiusThickness = 0.15f;
            var renderer = stream.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.10f;
            renderer.lengthScale = 1;
            Fade(stream, 0.3f);
            Save(root);
        }

        /// <summary>The moment a blade sets off. +Z is the way it goes.</summary>
        static void Launch()
        {
            var root = new GameObject("Launch");
            Flash(root, "Flash", "Glow", 0.22f, 3.2f, 0.4f, 1.1f);
            Flash(root, "Ring", "Shockwave", 0.34f, 3.4f, 0.12f, 1.2f, true);
            Streaks(root, "Rush", 18, 14, 9, 18, Qi, 0);
            Save(root);
        }

        static void Sparks()
        {
            var root = new GameObject("Sparks");
            Streaks(root, "Fixed Sparks", 28, 50, 3, 11, new Color(1f, 0.7f, 0.36f), 0.8f);
            ParticleSystem flash = Flash(root, "Flash", "Glow", 0.12f, 0.9f, 0.2f, 1f);
            SetColor(flash, Qi);
            Save(root);
        }

        /// <summary>Drawn at radius 1: scale the prefab to the body's radius.</summary>
        static void SpellBody()
        {
            var root = new GameObject("SpellBody");
            // The body itself is only a few pixels wide in the watch view: the halo and the comet tail are what people follow.
            Loop(root, "Halo", "Glow", 1, 7.5f, 1.3f);
            QiHeart(root);
            Save(root);
        }

        static void QiHeart(GameObject root)
        {
            Heart(root);
            for (int i = 0; i < 2; i++)
            {
                ParticleSystem swirl = Loop(root, "Swirl " + i, null, 1, 1f - 0.22f * i, 1.5f);
                var renderer = swirl.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = ModelMesh("SpellSwirl");
                renderer.alignment = ParticleSystemRenderSpace.Local;
                ParticleSystem.RotationOverLifetimeModule spin = swirl.rotationOverLifetime;
                spin.enabled = true;
                spin.separateAxes = true;
                spin.x = i == 0 ? 0.6f : -1.1f;
                spin.y = i == 0 ? 5.5f : -7f;
                spin.z = i == 0 ? 0.4f : 0.9f;
            }
            Comet(root, "Tail", 0.55f, 2.6f);
            ParticleSystem motes = Add(root, "Motes", "Glow", 1.6f);
            ParticleSystem.MainModule main = motes.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.16f);
            ParticleSystem.EmissionModule emission = motes.emission;
            emission.rateOverTime = 14;
            emission.rateOverDistance = 5;
            ParticleSystem.ShapeModule shape = motes.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.8f;
            Fade(motes);
        }

        static void SpellCast()
        {
            var root = new GameObject("SpellCast");
            CastCircle(root);
            Save(root);
        }

        static void CastCircle(GameObject root)
        {
            ParticleSystem circle = Flash(root, "Circle", "SpellCircle", 0.55f, 2.4f, 0.35f, 1.4f, true);
            ParticleSystem.RotationOverLifetimeModule spin = circle.rotationOverLifetime;
            spin.enabled = true;
            spin.z = 2.2f;
            Flash(root, "Flash", "Glow", 0.18f, 1.8f, 0.2f, 1f);
            ParticleSystem gather = Add(root, "Gather", "Glow", 1.6f);
            ParticleSystem.MainModule main = gather.main;
            main.loop = false;
            main.startLifetime = 0.35f;
            main.startSpeed = -3.5f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            Burst(gather, 26);
            ParticleSystem.ShapeModule shape = gather.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1.3f;
            shape.radiusThickness = 0.2f;
            Fade(gather);
        }

        /// <summary>Sized for the drafted 3 m burst.</summary>
        static void SpellBurst()
        {
            var root = new GameObject("SpellBurst");
            QiBurst(root);
            Save(root);
        }

        static void QiBurst(GameObject root)
        {
            Flash(root, "Wave", "Shockwave", 0.40f, 6.6f, 0.08f, 1f);
            Flash(root, "Wave Flat", "Shockwave", 0.50f, 6.6f, 0.05f, 1f, true).transform.localRotation = Quaternion.Euler(90, 0, 0);
            Flash(root, "Flash", "Glow", 0.16f, 4.5f, 0.5f, 1f);
            Streaks(root, "Shards", 60, 180, 6, 14, Qi, 0);
            Puffs(root, "Fixed Dust", 14, 0.9f, 1.4f, 2.4f, 3.2f);
        }

        static void TalismanTrigger()
        {
            var root = new GameObject("TalismanTrigger");
            Slip(root, "");
            Save(root);
        }

        /// <summary>The slip appears, its ink lights up and qi shoots out along +Z. suffix picks the paper.</summary>
        static void Slip(GameObject root, string suffix)
        {
            // The glowing ink floats just off both faces, because the caster sees the back of the slip.
            foreach (string part in new[] { "Fixed Paper", "Ink Front", "Ink Back" })
            {
                bool glow = part != "Fixed Paper";
                ParticleSystem slip = Add(root, part, null, 1);
                var renderer = slip.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = ModelMesh("Talisman");
                renderer.alignment = ParticleSystemRenderSpace.Local;
                renderer.sharedMaterial = glow ? Blended("TalismanInk" + suffix, 2) : Paper(suffix);
                ParticleSystem.MainModule main = slip.main;
                main.loop = false;
                main.startLifetime = 0.5f;
                main.startSpeed = 0;
                main.startSize = 3;
                Burst(slip, 1);
                NoShape(slip);
                // Particles skip the root rotation Unity gives an imported model, so stand the slip up here.
                slip.transform.localRotation = Quaternion.Euler(-90, 0, 0);
                if (glow) slip.transform.localPosition = new Vector3(0, 0, part == "Ink Front" ? 0.012f : -0.012f);
                Grow(slip, new AnimationCurve(new Keyframe(0, 0.4f), new Keyframe(0.15f, 1), new Keyframe(0.7f, 1), new Keyframe(1, 0)));
                if (!glow) SetColor(slip, Color.white);
            }
            Flash(root, "Flash", "Glow", 0.2f, 1.4f, 0.3f, 1f);
            Streaks(root, "Push", 22, 9, 7, 13, Qi, 0);
            Flash(root, "Wave", "Shockwave", 0.3f, 1.7f, 0.1f, 1f, true);
        }

        /// <summary>Slow cloud sea around and below the stage. Place it at the stage's origin.</summary>
        static void Mist()
        {
            var root = new GameObject("Mist");
            ParticleSystem mist = Add(root, "Fixed Clouds", null, 1);
            mist.GetComponent<ParticleSystemRenderer>().sharedMaterial = Blended("Mist", 1);
            SetColor(mist, new Color(0.86f, 0.92f, 0.95f, 0.4f));
            ParticleSystem.MainModule main = mist.main;
            main.prewarm = true;
            main.duration = 30;
            main.maxParticles = 140;
            main.startLifetime = 30;
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(16, 34);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            ParticleSystem.EmissionModule emission = mist.emission;
            emission.rateOverTime = 4;
            ParticleSystem.ShapeModule shape = mist.shape;
            shape.shapeType = ParticleSystemShapeType.Donut;
            shape.radius = 78;
            shape.donutRadius = 34;
            shape.scale = new Vector3(1, 1, 0.12f);
            shape.rotation = new Vector3(90, 0, 0);
            shape.position = new Vector3(0, -7, 0);
            ParticleSystem.VelocityOverLifetimeModule drift = mist.velocityOverLifetime;
            drift.enabled = true;
            drift.orbitalY = 0.01f;
            Sheet(mist);
            Fade(mist, 0.25f);
            Save(root);
        }

        // Building blocks ----------------------------------------------------

        static ParticleSystem Add(GameObject root, string name, string texture, float brightness)
        {
            var child = new GameObject(name);
            child.transform.SetParent(root.transform, false);
            var system = child.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.startColor = Qi;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Blended(texture ?? "Glow", brightness);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.maxParticleSize = 5;
            return system;
        }

        /// <summary>One lasting particle, used for things that stay with a body.</summary>
        static ParticleSystem Loop(GameObject root, string name, string texture, int count, float size, float brightness)
        {
            ParticleSystem system = Add(root, name, texture, brightness);
            ParticleSystem.MainModule main = system.main;
            main.startLifetime = 1000;
            main.startSpeed = 0;
            main.startSize = size;
            main.duration = 1000;
            Burst(system, count);
            NoShape(system);
            return system;
        }

        /// <summary>One particle that grows from `from` to full size and fades. Flat ones face +Z, the rest face the camera.</summary>
        static ParticleSystem Flash(GameObject root, string name, string texture, float seconds, float size, float from, float brightness, bool flat = false)
        {
            ParticleSystem system = Add(root, name, texture, brightness * 1.8f);
            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.startLifetime = seconds;
            main.startSpeed = 0;
            main.startSize = size;
            Burst(system, 1);
            NoShape(system);
            Grow(system, new AnimationCurve(new Keyframe(0, from, 0, 3), new Keyframe(1, 1, 0, 0)));
            Fade(system, 0);
            if (flat) system.GetComponent<ParticleSystemRenderer>().alignment = ParticleSystemRenderSpace.Local;
            return system;
        }

        /// <summary>Puffs of light left behind along the path, shrinking as they fade.</summary>
        static void Comet(GameObject root, string name, float seconds, float size)
        {
            ParticleSystem system = Add(root, name, "Glow", 1.6f);
            ParticleSystem.MainModule main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = seconds;
            main.startSpeed = 0;
            main.startSize = size;
            main.maxParticles = 300;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0;
            emission.rateOverDistance = 7;
            NoShape(system);
            Grow(system, AnimationCurve.Linear(0, 1, 1, 0.15f));
            Fade(system, 0, 0.7f);
        }

        static void Streaks(GameObject root, string name, int count, float angle, float slow, float fast, Color color, float gravity)
        {
            ParticleSystem system = Add(root, name, "Spark", 1.8f);
            SetColor(system, color);
            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(slow, fast);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            main.gravityModifier = gravity;
            Burst(system, count);
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = angle >= 90 ? ParticleSystemShapeType.Sphere : ParticleSystemShapeType.Cone;
            if (angle < 90) shape.angle = angle;
            shape.radius = 0.05f;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.06f;
            renderer.lengthScale = 1;
            Fade(system, 0);
        }

        static void Puffs(GameObject root, string name, int count, float seconds, float small, float large, float speed)
        {
            ParticleSystem system = Add(root, name, null, 1);
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial = Blended("Mist", 1);
            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(seconds * 0.6f, seconds);
            main.startSize = new ParticleSystem.MinMaxCurve(small, large);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f);
            Burst(system, count);
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.4f;
            Sheet(system);
            SetColor(system, new Color(0.8f, 0.86f, 0.88f));
            Fade(system, 0.1f, 0.4f);
        }

        static void SetColor(ParticleSystem system, Color color)
        {
            ParticleSystem.MainModule main = system.main;
            main.startColor = color;
        }

        static void NoShape(ParticleSystem system)
        {
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
        }

        static void Burst(ParticleSystem system, int count)
        {
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0, (short)count) });
        }

        static void Grow(ParticleSystem system, AnimationCurve curve)
        {
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, curve);
        }

        static void Pulse(ParticleSystem system, float low, float high)
        {
            var curve = new AnimationCurve(Enumerable.Range(0, 60).Select(i => new Keyframe(i / 59f, i % 2 == 0 ? low : high)).ToArray());
            Grow(system, curve);
        }

        static void Fade(ParticleSystem system, float fadeIn = 0.1f, float peak = 1)
        {
            var gradient = new Gradient();
            var alpha = fadeIn > 0
                ? new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(peak, fadeIn), new GradientAlphaKey(peak * 0.8f, 0.6f), new GradientAlphaKey(0, 1) }
                : new[] { new GradientAlphaKey(peak, 0), new GradientAlphaKey(peak * 0.8f, 0.35f), new GradientAlphaKey(0, 1) };
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, alpha);
            ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
        }

        /// <summary>Picks one of the four puffs in the Mist texture for each particle.</summary>
        static void Sheet(ParticleSystem system)
        {
            ParticleSystem.TextureSheetAnimationModule sheet = system.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = sheet.numTilesY = 2;
            sheet.frameOverTime = 0;
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0, 0.999f);
        }

        static Mesh ModelMesh(string name)
        {
            return AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Models/" + name + ".fbx").OfType<Mesh>().First();
        }

        /// <summary>Alpha blended rather than additive: the stage is pale, and added light would wash both sides' colours out to white.</summary>
        static UnityEngine.Material Blended(string texture, float brightness)
        {
            UnityEngine.Material material = Unlit(texture, texture + " x" + brightness, brightness);
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 0);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        static UnityEngine.Material Paper(string suffix)
        {
            UnityEngine.Material material = Unlit("TalismanPaper" + suffix, "TalismanPaper" + suffix, 1);
            material.SetFloat("_Cull", (float)CullMode.Off);
            return material;
        }

        static UnityEngine.Material Unlit(string texture, string name, float brightness)
        {
            string path = Root + "Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(path);
            if (!material)
            {
                material = new UnityEngine.Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/" + texture + ".png"));
            // Color properties are converted from gamma, so give the gamma value of the linear brightness.
            float gamma = Mathf.LinearToGammaSpace(brightness);
            material.SetColor("_BaseColor", new Color(gamma, gamma, gamma, 1));
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Applies the shader's own derived settings now, so Unity does not rewrite the file on a later save.</summary>
        static void Normalize(string path)
        {
            var material = AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(path);
            var editor = (MaterialEditor)UnityEditor.Editor.CreateEditor(material);
            editor.customShaderGUI.ValidateMaterial(material);
            Object.DestroyImmediate(editor);
            EditorUtility.SetDirty(material);
        }

        static void Save(GameObject root)
        {
            PrefabUtility.SaveAsPrefabAsset(root, Root + root.name + ".prefab");
            Object.DestroyImmediate(root);
        }
    }
}
