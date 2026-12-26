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
                importer.wrapMode = Path.GetFileName(path) is "FieldFrost.png" or "FieldPlates.png" ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            SwordTrail();
            SwordGlow();
            SwordGather();
            Launch();
            Sparks();
            Ward();
            Clash();
            Wound();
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
                ParticleSystem halo = Loop(root, "Halo " + i, "Soft", 1, 0.36f, 2.2f);
                halo.transform.localPosition = new Vector3(0, 0, 0.62f - 0.12f * i);
                if (i == 3) Shine(halo, 3.2f, 1.2f);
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
            Shine(Flash(root, "Flash", "Glow", 0.20f, 2.2f, 0.4f, 1.1f), 7, 9);
            Flash(root, "Ring", "Shockwave", 0.36f, 2.9f, 0.12f, 1.1f, true);
            Streaks(root, "Rush", 18, 14, 9, 18, Qi, 0);
            Save(root);
        }

        static void Sparks()
        {
            var root = new GameObject("Sparks");
            // Struck steel: a white-hot flash, a fan of sparks that fall and skip, and a few embers that hang on.
            Hot(Streaks(root, "Fixed Sparks", 46, 58, 4, 17, new Color(1f, 0.26f, 0.06f), 1.6f), 0.25f, 0.7f, 3.5f);
            Hot(Streaks(root, "Fixed Embers", 12, 90, 0.6f, 3, new Color(1f, 0.18f, 0.03f), 0.25f), 0.6f, 1.3f, 3);
            Shine(Flash(root, "Fixed Core", "Glow", 0.10f, 1.25f, 0.5f, 2.2f), 9, 26);
            Puffs(root, "Fixed Dust", 5, 0.7f, 0.35f, 0.8f, 1.6f);
            SetColor(root.transform.Find("Fixed Core").GetComponent<ParticleSystem>(), new Color(1f, 0.62f, 0.30f));
            SetColor(root.transform.Find("Fixed Dust").GetComponent<ParticleSystem>(), new Color(0.30f, 0.27f, 0.24f, 0.35f));
            ParticleSystem flash = Flash(root, "Flash", "Glow", 0.16f, 1.5f, 0.2f, 1f);
            SetColor(flash, Qi);
            Save(root);
        }

        /// <summary>A guard holds: a ward of tortoise shell flares up across the blow. +Z is where the blow came from.</summary>
        static void Ward()
        {
            var root = new GameObject("Ward");
            ParticleSystem shell = Flash(root, "Shell", "Ward", 0.38f, 2.1f, 0.6f, 1.15f, true);
            shell.transform.localPosition = new Vector3(0, 0, 0.15f);
            Flash(root, "Ring", "Shockwave", 0.24f, 2.6f, 0.2f, 0.7f, true);
            Shine(Flash(root, "Flash", "Glow", 0.10f, 1.3f, 0.5f, 1.2f), 8, 18);
            Star(root, 0.16f, 2.6f);
            Hot(Streaks(root, "Fixed Sparks", 54, 72, 5, 19, new Color(1f, 0.42f, 0.12f), 1.4f), 0.2f, 0.55f, 3.5f);
            Streaks(root, "Shards", 24, 80, 7, 15, Qi, 0);
            Save(root, "Assets/Art/Resources/Clashes/");
        }

        /// <summary>Two blades meet out in the field.</summary>
        static void Clash()
        {
            var root = new GameObject("Clash");
            Star(root, 0.14f, 2.0f);
            Flash(root, "Ring", "Shockwave", 0.24f, 1.7f, 0.2f, 0.8f);
            Shine(Flash(root, "Fixed Core", "Glow", 0.10f, 1.25f, 0.5f, 2.0f), 9, 20);
            SetColor(root.transform.Find("Fixed Core").GetComponent<ParticleSystem>(), new Color(1f, 0.66f, 0.36f));
            Hot(Streaks(root, "Fixed Sparks", 46, 70, 4, 17, new Color(1f, 0.26f, 0.06f), 1.6f), 0.25f, 0.7f, 3.5f);
            Save(root, "Assets/Art/Resources/Clashes/");
        }

        // White steel light: two crossed needles.
        static void Star(GameObject root, float seconds, float size)
        {
            for (int i = 0; i < 2; i++)
            {
                ParticleSystem needle = Flash(root, "Fixed Needle " + i, "Spark", seconds, size, 0.5f, 1.6f);
                SetColor(needle, new Color(1f, 0.93f, 0.82f));
                ParticleSystem.MainModule main = needle.main;
                main.startSize3D = true;
                main.startSizeX = 0.16f * size;
                main.startSizeY = i == 0 ? size : 0.6f * size;
                main.startSizeZ = 1;
                main.startRotation = i == 0 ? 0.9f : 0.9f + Mathf.PI / 2;
            }
        }

        /// <summary>A blade goes through someone. +Z is the way it went.</summary>
        static void Wound()
        {
            var root = new GameObject("Wound");
            Shine(Flash(root, "Flash", "Glow", 0.10f, 0.95f, 0.5f, 1.5f), 6, 10);
            ParticleSystem spray = Streaks(root, "Fixed Spray", 26, 24, 2, 11, new Color(0.30f, 0.012f, 0.010f), 1.1f);
            spray.GetComponent<ParticleSystemRenderer>().sharedMaterial = Blended("Spark", 1);
            ParticleSystem.MainModule main = spray.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
            Puffs(root, "Fixed Mist", 7, 0.55f, 0.5f, 1.1f, 2.4f);
            SetColor(root.transform.Find("Fixed Mist").GetComponent<ParticleSystem>(), new Color(0.20f, 0.015f, 0.012f, 0.55f));
            Streaks(root, "Rush", 14, 16, 8, 16, Qi, 0);
            Save(root);
        }

        static void Hot(ParticleSystem system, float shortest, float longest, float brightness)
        {
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial = Blended("Spark", brightness);
            ParticleSystem.MainModule main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(shortest, longest);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.055f);
        }

        /// <summary>Drawn at radius 1: scale the prefab to the body's radius.</summary>
        static void SpellBody()
        {
            var root = new GameObject("SpellBody");
            // The body itself is only a few pixels wide in the watch view: the halo and the comet tail are what people follow.
            Shine(Loop(root, "Halo", "Glow", 1, 6.5f, 0.8f), 9, 5);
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
            ParticleSystem circle = Flash(root, "Circle", "SpellCircle", 0.34f, 1.7f, 0.55f, 0.55f, true);
            ParticleSystem.RotationOverLifetimeModule spin = circle.rotationOverLifetime;
            spin.enabled = true;
            spin.z = 2.2f;
            Shine(Flash(root, "Flash", "Glow", 0.30f, 1.8f, 0.2f, 1f), 7, 8);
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
            Shine(Flash(root, "Flash", "Glow", 0.18f, 4.2f, 0.5f, 1f), 14, 34);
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

        /// <summary>What drifts over the stage: thin ground mist, dust in the light and a few dry leaves. Place it at the stage's origin.</summary>
        static void Mist()
        {
            var root = new GameObject("Mist");
            ParticleSystem mist = Add(root, "Fixed Mist", null, 1);
            mist.GetComponent<ParticleSystemRenderer>().sharedMaterial = Blended("Mist", 1);
            SetColor(mist, new Color(0.55f, 0.52f, 0.47f, 0.13f));
            Drift(mist, 70, 14, 7, 13, new Vector3(52, 1.2f, 52), new Vector3(0, 0.3f, 0), new Vector3(0.7f, 0, 0.3f));
            Sheet(mist);
            Fade(mist, 0.3f);

            ParticleSystem dust = Add(root, "Fixed Dust", "Glow", 1);
            SetColor(dust, new Color(1f, 0.80f, 0.52f, 0.55f));
            Drift(dust, 170, 9, 0.02f, 0.05f, new Vector3(38, 9, 38), new Vector3(0, 4.5f, 0), new Vector3(0.5f, 0.05f, 0.25f));
            Wander(dust, 0.35f, 0.3f);
            Fade(dust, 0.2f);

            ParticleSystem leaves = Add(root, "Fixed Leaves", null, 1);
            leaves.GetComponent<ParticleSystemRenderer>().sharedMaterial = Blended("Fallen", 0.42f);
            SetColor(leaves, Color.white);
            Drift(leaves, 42, 11, 0.10f, 0.19f, new Vector3(46, 7, 46), new Vector3(-6, 6, -3), new Vector3(1.5f, -0.75f, 0.7f));
            Wander(leaves, 1.1f, 0.35f);
            Sheet(leaves);
            var renderer = leaves.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            renderer.alignment = ParticleSystemRenderSpace.World;
            ParticleSystem.MainModule main = leaves.main;
            main.startRotation3D = true;
            main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0, 6.28f);
            ParticleSystem.RotationOverLifetimeModule spin = leaves.rotationOverLifetime;
            spin.enabled = spin.separateAxes = true;
            spin.x = new ParticleSystem.MinMaxCurve(-2.4f, 2.4f);
            spin.y = new ParticleSystem.MinMaxCurve(-1.6f, 1.6f);
            spin.z = new ParticleSystem.MinMaxCurve(-2, 2);
            Fade(leaves, 0.1f);
            Save(root);
        }

        static void Drift(ParticleSystem system, int count, float seconds, float small, float large, Vector3 room, Vector3 middle, Vector3 speed)
        {
            ParticleSystem.MainModule main = system.main;
            main.prewarm = true;
            main.duration = seconds;
            main.maxParticles = count;
            main.startLifetime = seconds;
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(small, large);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = count / seconds;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = room;
            shape.position = middle;
            ParticleSystem.VelocityOverLifetimeModule wind = system.velocityOverLifetime;
            wind.enabled = true;
            wind.x = speed.x;
            wind.y = speed.y;
            wind.z = speed.z;
        }

        static void Wander(ParticleSystem system, float strength, float often)
        {
            ParticleSystem.NoiseModule noise = system.noise;
            noise.enabled = true;
            noise.strength = strength;
            noise.frequency = often;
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

        static ParticleSystem Streaks(GameObject root, string name, int count, float angle, float slow, float fast, Color color, float gravity)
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
            return system;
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
            SetColor(system, new Color(0.36f, 0.34f, 0.31f, 0.8f));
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

        /// <summary>
        /// How each picture is drawn: how much it glows instead of covering what is behind it, how hot its dense parts are,
        /// how torn it is and how fine, and over how many metres it fades into a surface.
        /// </summary>
        static (float add, float core, float wisp, float size, float soft) Manner(string texture)
        {
            switch (texture)
            {
                case "Mist": return (0, 0, 0, 1, 0.8f);
                case "Fallen": return (0, 0, 0, 1, 0.02f);
                case "Spark": return (0.85f, 3f, 0, 1, 0.05f);
                case "Bolt": return (0.85f, 2.6f, 0, 1, 0.1f);
                case "Glow": return (0.80f, 1.6f, 0.25f, 2.2f, 0.5f);
                case "Soft": return (0.85f, 0.6f, 0.75f, 5f, 0.25f);
                case "SwordTrail": return (0.70f, 0.55f, 1f, 4.5f, 0.15f);
                case "Shockwave": return (0.75f, 0.9f, 0.95f, 2.4f, 0.4f);
                case "Swoosh": return (0.65f, 0.8f, 0.85f, 2.6f, 0.4f);
                case "Flame": return (0.70f, 1.6f, 0.60f, 4f, 0.2f);
                case "Ward": return (0.70f, 1.3f, 0.35f, 5f, 0.05f);
                case "SpellCircle": return (0.80f, 1.1f, 0.85f, 3.5f, 0.1f);
                default: return (0.70f, 1.2f, 0.35f, 6f, 0.05f);
            }
        }

        static UnityEngine.Material Blended(string texture, float brightness)
        {
            string path = Root + "Materials/" + texture + " x" + brightness + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(path);
            Shader shader = Shader.Find("MindSea/Qi");
            if (!material)
            {
                material = new UnityEngine.Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
                material.shaderKeywords = new string[0];
                material.SetOverrideTag("RenderType", "");
                material.renderQueue = -1;
            }
            var (add, core, wisp, size, soft) = Manner(texture);
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/" + texture + ".png"));
            foreach (var (name, value) in new[] { ("_Bright", brightness), ("_Add", add), ("_Core", core), ("_Wisp", wisp), ("_WispSize", size), ("_Soft", soft) }) material.SetFloat(name, value);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Lets every particle of a system light up what is around it, in its own colour.</summary>
        static ParticleSystem Shine(ParticleSystem system, float range, float intensity)
        {
            const string path = Root + "QiLight.prefab";
            var light = AssetDatabase.LoadAssetAtPath<Light>(path);
            if (!light)
            {
                var one = new GameObject("QiLight").AddComponent<Light>();
                one.type = LightType.Point;
                one.range = one.intensity = 1;
                one.shadows = LightShadows.None;
                light = PrefabUtility.SaveAsPrefabAsset(one.gameObject, path).GetComponent<Light>();
                Object.DestroyImmediate(one.gameObject);
            }
            ParticleSystem.LightsModule lights = system.lights;
            lights.enabled = true;
            lights.light = light;
            lights.ratio = 1;
            lights.maxLights = 1;
            lights.useParticleColor = lights.alphaAffectsIntensity = true;
            lights.sizeAffectsRange = false;
            lights.rangeMultiplier = range;
            lights.intensityMultiplier = intensity;
            return system;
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
            if (!material.shader.name.StartsWith("Universal")) return;
            var editor = (MaterialEditor)UnityEditor.Editor.CreateEditor(material);
            editor.customShaderGUI.ValidateMaterial(material);
            Object.DestroyImmediate(editor);
            EditorUtility.SetDirty(material);
        }

        static void Save(GameObject root, string folder = Root)
        {
            Directory.CreateDirectory(folder);
            PrefabUtility.SaveAsPrefabAsset(root, folder + root.name + ".prefab");
            Object.DestroyImmediate(root);
        }
    }
}
