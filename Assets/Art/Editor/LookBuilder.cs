using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mindsea.Art.Editor
{
    /// <summary>
    /// Builds the looks a creation can choose, in Assets/Art/Resources/Looks/[kind]/[name].prefab.
    /// Looks differ by shape. Colour still comes from the game's tint, so it always shows whose side it is.
    /// Looks.txt in the same folder describes them for the creating agent: keep the two in step.
    /// </summary>
    public static partial class EffectBuilder
    {
        const string LookRoot = "Assets/Art/Resources/Looks/";

        static void Looks()
        {
            Sword("light", "流光", "LightSword");
            Sword("light", "竹青", "Looks/LightBamboo");
            Sword("light", "霜刃", "Looks/LightFrost");
            Sword("light", "月轮", "Looks/LightMoon");
            Sword("light", "游影", "Looks/LightShade");
            Sword("light", "阴", "Looks/LightYin");
            Sword("light", "阳", "Looks/LightYang");
            Sword("heavy", "玄铁", "HeavySword");
            Sword("heavy", "赤铜", "Looks/HeavyCopper");
            Sword("heavy", "陨星", "Looks/HeavyMeteor");
            Sword("heavy", "山碑", "Looks/HeavyStele");

            Spell("灵团", QiHeart, null, null);
            Spell("焰", FlameBody, FlameCast, FlameBurst);
            Spell("霜", FrostBody, FrostCast, FrostBurst);
            Spell("雷", ThunderBody, ThunderCast, ThunderBurst);
            Spell("风", WindBody, WindCast, WindBurst);
            Spell("掌", PalmBody, PalmCast, PalmBurst);

            Talisman("雷", "", null);
            Talisman("风", "Wind", root => Spin(Flash(root, "Gust", "Swoosh", 0.45f, 2.6f, 0.3f, 1.2f, true), -9));
            Talisman("御", "Guard", root => Spin(Flash(root, "Ward", "SpellCircle", 0.8f, 1.5f, 0.7f, 1.2f, true), 1.2f));
            Talisman("火", "Fire", root => Tongues(root, "Flames", 18, 0.35f, 0.9f, 0.35f));
            Talisman("影", "Shadow", root =>
            {
                Puffs(root, "Fixed Gloom", 12, 0.8f, 0.7f, 1.3f, 1.6f);
                SetColor(root.transform.Find("Fixed Gloom").GetComponent<ParticleSystem>(), new Color(0.07f, 0.05f, 0.11f));
            });
        }

        static void Sword(string kind, string name, string model)
        {
            var root = new GameObject(name);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/" + model + ".fbx");
            var sword = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            sword.transform.SetParent(root.transform, false);
            Mindsea.Game.Editor.ArenaLook.Forge(sword);
            SaveLook(root, kind);
        }

        static void Spell(string name, Action<GameObject> body, Action<GameObject> cast, Action<GameObject> burst)
        {
            var root = new GameObject(name);
            Shine(Loop(root, "Halo", "Glow", 1, 6.5f, 0.8f), 9, 5);
            body(root);
            SaveLook(root, "spell-body");

            root = new GameObject(name);
            CastCircle(root);
            cast?.Invoke(root);
            SaveLook(root, "spell-cast");

            root = new GameObject(name);
            if (burst == null) QiBurst(root); else burst(root);
            SaveLook(root, "spell-burst");
        }

        static void Talisman(string name, string suffix, Action<GameObject> flourish)
        {
            var root = new GameObject(name);
            Slip(root, suffix);
            flourish?.Invoke(root);
            SaveLook(root, "talisman");
        }

        // Fire ----------------------------------------------------------------

        static void FlameBody(GameObject root)
        {
            Heart(root);
            ParticleSystem fire = Tongues(root, "Flames", 0, 0.35f, 2.6f, 0.35f);
            ParticleSystem.MainModule main = fire.main;
            main.loop = true;
            ParticleSystem.EmissionModule emission = fire.emission;
            emission.rateOverTime = 26;
            emission.rateOverDistance = 5;
        }

        static void FlameCast(GameObject root)
        {
            Tongues(root, "Flames", 26, 1.0f, 0.75f, 0.15f);
        }

        static void FlameBurst(GameObject root)
        {
            Flash(root, "Wave", "Shockwave", 0.35f, 6.6f, 0.08f, 0.8f);
            Shine(Flash(root, "Flash", "Glow", 0.18f, 4.5f, 0.5f, 1f), 14, 34);
            ParticleSystem fire = Tongues(root, "Flames", 54, 0.6f, 1.9f, 0.2f);
            ParticleSystem.MainModule main = fire.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 6.5f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
            Slow(fire, 0.12f);
            Streaks(root, "Embers", 40, 180, 4, 10, Qi, 0.3f);
            Puffs(root, "Fixed Smoke", 14, 1.3f, 1.4f, 2.6f, 3f);
            SetColor(root.transform.Find("Fixed Smoke").GetComponent<ParticleSystem>(), new Color(0.20f, 0.19f, 0.20f));
        }

        /// <summary>Upright tongues of fire that rise from a sphere.</summary>
        static ParticleSystem Tongues(GameObject root, string name, int count, float radius, float size, float spread)
        {
            ParticleSystem fire = Add(root, name, "Flame", 1.9f);
            ParticleSystem.MainModule main = fire.main;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0, spread);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.55f, size);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);
            main.gravityModifier = -0.35f;
            Burst(fire, count);
            Ball(fire, radius);
            Sheet(fire);
            Grow(fire, new AnimationCurve(new Keyframe(0, 0.45f), new Keyframe(0.3f, 1), new Keyframe(1, 0.35f)));
            Fade(fire, 0.12f);
            return fire;
        }

        // Ice -----------------------------------------------------------------

        static void FrostBody(GameObject root)
        {
            Heart(root);
            Comet(root, "Tail", 0.45f, 2.0f);
            ParticleSystem shards = Shards(root, "Shards", 9, 1.1f, 2.0f);
            ParticleSystem.MainModule main = shards.main;
            main.loop = true;
            main.duration = main.startLifetime.constantMax;
            main.startLifetime = main.duration = 1000;
            main.startSpeed = 0;
            Ball(shards, 0.8f);
            ParticleSystem.VelocityOverLifetimeModule orbit = shards.velocityOverLifetime;
            orbit.enabled = true;
            orbit.orbitalY = 3.2f;
            ParticleSystem snow = Add(root, "Fixed Snow", "Frost", 1.2f);
            SetColor(snow, new Color(0.92f, 0.97f, 1f));
            main = snow.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1f);
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f);
            main.gravityModifier = 0.06f;
            ParticleSystem.EmissionModule emission = snow.emission;
            emission.rateOverTime = 8;
            emission.rateOverDistance = 3;
            Ball(snow, 1.6f);
            Fade(snow);
        }

        static void FrostCast(GameObject root)
        {
            Solid(Flash(root, "Spikes", null, 0.34f, 1.5f, 0.3f, 1f, true), "IceBurst", 1.3f);
        }

        static void FrostBurst(GameObject root)
        {
            // Spikes shoot out, stand for a moment, then crumble.
            ParticleSystem spikes = Solid(Flash(root, "Spikes", null, 0.70f, 6.2f, 0.2f, 1f, true), "IceBurst", 1.25f);
            Grow(spikes, new AnimationCurve(new Keyframe(0, 0.2f, 0, 12), new Keyframe(0.13f, 0.96f, 1, 0.1f), new Keyframe(1, 1, 0, 0)));
            Flash(root, "Wave", "Shockwave", 0.24f, 6.2f, 0.15f, 0.45f);
            Flash(root, "Frost Flat", "Frost", 0.60f, 6.2f, 0.25f, 0.4f, true).transform.localRotation = Quaternion.Euler(90, 0, 0);
            Shine(Flash(root, "Flash", "Glow", 0.16f, 4f, 0.5f, 1f), 14, 34);
            Shards(root, "Shards", 46, 0.25f, 0.75f);
            Puffs(root, "Fixed Cold", 16, 1.2f, 1.4f, 2.4f, 3f);
        }

        static ParticleSystem Shards(GameObject root, string name, int count, float small, float large)
        {
            ParticleSystem shards = Add(root, name, null, 1);
            var renderer = shards.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = ModelMesh("IceShard");
            renderer.alignment = ParticleSystemRenderSpace.Local;
            renderer.sharedMaterial = Crystal();
            ParticleSystem.MainModule main = shards.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3, 9);
            main.startSize = new ParticleSystem.MinMaxCurve(small, large);
            main.startRotation3D = true;
            main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0, 6.28f);
            main.gravityModifier = count > 20 ? 0.9f : 0;
            Burst(shards, count);
            Ball(shards, 0.4f);
            Grow(shards, count > 20 ? new AnimationCurve(new Keyframe(0, 1), new Keyframe(0.6f, 1), new Keyframe(1, 0)) : AnimationCurve.Constant(0, 1, 1));
            return shards;
        }

        // Thunder -------------------------------------------------------------

        static void ThunderBody(GameObject root)
        {
            Heart(root);
            ParticleSystem arcs = Bolts(root, "Arcs", 0, 3.5f, 6.5f, 0.05f, 0.12f);
            ParticleSystem.MainModule main = arcs.main;
            main.loop = true;
            ParticleSystem.EmissionModule emission = arcs.emission;
            emission.rateOverTime = 26;
            ParticleSystem trail = Bolts(root, "Crackle", 0, 2.5f, 5f, 0.12f, 0.30f);
            main = trail.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            emission = trail.emission;
            emission.rateOverDistance = 4;
        }

        static void ThunderCast(GameObject root)
        {
            Bolts(root, "Arcs", 6, 1.0f, 2.1f, 0.08f, 0.26f);
        }

        static void ThunderBurst(GameObject root)
        {
            Flash(root, "Wave", "Shockwave", 0.30f, 6.6f, 0.08f, 0.9f);
            Shine(Flash(root, "Flash", "Glow", 0.14f, 6f, 0.6f, 1.2f), 14, 34);
            ParticleSystem bolts = Bolts(root, "Bolts", 10, 3f, 6f, 0.08f, 0.22f);
            ParticleSystem.EmissionModule emission = bolts.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0, 9), new ParticleSystem.Burst(0.10f, 7), new ParticleSystem.Burst(0.22f, 5), new ParticleSystem.Burst(0.36f, 3) });
            Streaks(root, "Sparks", 70, 180, 7, 16, Qi, 0);
            Puffs(root, "Fixed Dust", 8, 0.9f, 1.2f, 2.0f, 2.5f);
        }

        static ParticleSystem Bolts(GameObject root, string name, int count, float small, float large, float shortest, float longest)
        {
            ParticleSystem bolts = Add(root, name, "Bolt", 2.6f);
            ParticleSystem.MainModule main = bolts.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(shortest, longest);
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(small, large);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f);
            Burst(bolts, count);
            NoShape(bolts);
            Sheet(bolts);
            Fade(bolts, 0);
            return bolts;
        }

        // Wind ----------------------------------------------------------------

        static void WindBody(GameObject root)
        {
            Heart(root);
            for (int i = 0; i < 3; i++)
            {
                ParticleSystem gust = Loop(root, "Gust " + i, "Swoosh", 1, 6.2f - 1.3f * i, 1.7f);
                gust.transform.localRotation = Quaternion.Euler(i * 62, i * 40, 0);
                gust.GetComponent<ParticleSystemRenderer>().alignment = ParticleSystemRenderSpace.Local;
                Spin(gust, i == 1 ? 13 : -11);
            }
            ParticleSystem wake = Add(root, "Wake", "Swoosh", 1.5f);
            ParticleSystem.MainModule main = wake.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.5f;
            main.startSpeed = 0;
            main.startSize = 6;
            main.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f);
            ParticleSystem.EmissionModule emission = wake.emission;
            emission.rateOverTime = 0;
            emission.rateOverDistance = 1.6f;
            NoShape(wake);
            Spin(wake, -10);
            Grow(wake, AnimationCurve.Linear(0, 0.5f, 1, 1));
            Fade(wake, 0, 0.6f);
        }

        static void WindCast(GameObject root)
        {
            Spin(Flash(root, "Gust", "Swoosh", 0.55f, 3.2f, 0.4f, 1.4f, true), -10);
        }

        static void WindBurst(GameObject root)
        {
            for (int i = 0; i < 3; i++)
            {
                ParticleSystem gust = Flash(root, "Gust " + i, "Swoosh", 0.55f + 0.12f * i, 6.8f - 1.2f * i, 0.15f, 1.2f, true);
                gust.transform.localRotation = Quaternion.Euler(90 + (i - 1) * 40, i * 60, 0);
                gust.transform.localPosition = new Vector3(0, (i - 1) * 0.5f, 0);
                Spin(gust, i == 1 ? 12 : -14);
            }
            Spin(Flash(root, "Vortex", "Swoosh", 0.65f, 6.6f, 0.15f, 1.3f), -13);
            Flash(root, "Wave", "Shockwave", 0.40f, 6.6f, 0.08f, 0.5f);
            Streaks(root, "Lines", 46, 180, 8, 16, Qi, 0);
            Puffs(root, "Fixed Dust", 22, 1.1f, 1.4f, 2.8f, 5f);
        }

        // Palm ----------------------------------------------------------------

        static void PalmBody(GameObject root)
        {
            Solid(Loop(root, "Hand", null, 1, 6.0f, 1.0f), "Palm", 1.5f);
            Comet(root, "Tail", 0.4f, 2.4f);
        }

        static void PalmCast(GameObject root)
        {
            Solid(Flash(root, "Hand", null, 0.34f, 1.5f, 0.5f, 1f, true), "Palm", 1.0f);
        }

        // The hand pushes on through the place it hit and is torn to wisps.
        static void PalmBurst(GameObject root)
        {
            ParticleSystem hand = Solid(Flash(root, "Hand", null, 0.60f, 4.7f, 0.62f, 1f, true), "Palm", 1.25f);
            ParticleSystem.VelocityOverLifetimeModule push = hand.velocityOverLifetime;
            push.enabled = true;
            push.space = ParticleSystemSimulationSpace.Local;
            push.x = push.y = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Constant(0, 1, 0));
            push.z = new ParticleSystem.MinMaxCurve(9, new AnimationCurve(new Keyframe(0, 1, 0, -3), new Keyframe(0.6f, 0.05f, 0, 0), new Keyframe(1, 0)));
            Flash(root, "Wave", "Shockwave", 0.24f, 6.6f, 0.15f, 0.45f);
            Flash(root, "Wave Flat", "Shockwave", 0.45f, 6.6f, 0.05f, 0.7f, true).transform.localRotation = Quaternion.Euler(90, 0, 0);
            Shine(Flash(root, "Flash", "Glow", 0.10f, 2.6f, 0.5f, 1f), 14, 34);
            Streaks(root, "Lines", 30, 40, 9, 18, Qi, 0);
            Puffs(root, "Fixed Dust", 24, 1.1f, 1.6f, 2.8f, 4.5f);
        }

        /// <summary>Draws the particle as a thing of qi with a real body, such as a hand, instead of a picture.</summary>
        static ParticleSystem Solid(ParticleSystem system, string model, float brightness)
        {
            string path = Root + "Materials/Spirit x" + brightness + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(path);
            if (!material) AssetDatabase.CreateAsset(material = new UnityEngine.Material(Shader.Find("MindSea/Spirit")), path);
            material.SetFloat("_Bright", brightness);
            EditorUtility.SetDirty(material);
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = ModelMesh(model);
            renderer.alignment = ParticleSystemRenderSpace.Local;
            renderer.sharedMaterial = material;
            return system;
        }

        // Shared ----------------------------------------------------------------

        static void Heart(GameObject root)
        {
            Pulse(Loop(root, "Core", "Glow", 1, 2.6f, 1.4f), 0.92f, 1.08f);
            SetColor(Loop(root, "Fixed Heart", "Glow", 1, 1.1f, 1.5f), new Color(0.95f, 1f, 1f));
        }

        static void Ball(ParticleSystem system, float radius)
        {
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;
        }

        static ParticleSystem Spin(ParticleSystem system, float speed)
        {
            ParticleSystem.RotationOverLifetimeModule spin = system.rotationOverLifetime;
            spin.enabled = true;
            spin.z = speed;
            return system;
        }

        static void Slow(ParticleSystem system, float drag)
        {
            ParticleSystem.LimitVelocityOverLifetimeModule limit = system.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 0.5f;
            limit.dampen = drag;
        }

        /// <summary>Lit, so the facets of a shard show.</summary>
        static UnityEngine.Material Crystal()
        {
            const string path = Root + "Materials/Crystal.mat";
            var material = AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(path);
            if (!material)
            {
                material = new UnityEngine.Material(Shader.Find("Universal Render Pipeline/Particles/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", new Color(1.15f, 1.15f, 1.15f, 1));
            material.SetFloat("_Smoothness", 0.85f);
            material.SetFloat("_Metallic", 0);
            EditorUtility.SetDirty(material);
            return material;
        }

        static void SaveLook(GameObject root, string kind)
        {
            Directory.CreateDirectory(LookRoot + kind);
            PrefabUtility.SaveAsPrefabAsset(root, LookRoot + kind + "/" + root.name + ".prefab");
            UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
