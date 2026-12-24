using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Mindsea.Game.Editor
{
    /// <summary>
    /// Rebuilds the arena scene and its generated assets from code. Change this file rather than
    /// the scene, because the next build overwrites the scene.
    /// </summary>
    public static class SceneBuilder
    {
        const string Generated = "Assets/Generated";
        const string ScenePath = "Assets/Scenes/Arena.unity";

        [MenuItem("MindSea/Rebuild Arena Scene")]
        public static void Build()
        {
            Directory.CreateDirectory(Generated);
            Directory.CreateDirectory("Assets/Scenes");
            AssetDatabase.Refresh();
            UseUrp();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Lighting();
            Model("Stage", null);
            Model("Peaks", null);

            AnimatorController motions = Motions();
            var battle = new GameObject("Battle").AddComponent<Battle>();
            for (int side = 0; side < 2; side++) battle.pilots[side] = Pilot(side, motions);
            battle.lightSword = Weapon("LightSword", 0.10f);
            battle.heavySword = Weapon("HeavySword", 0.22f);
            battle.sparks = Sparks();
            battle.view = View();
            battle.hud = new GameObject("Hud").AddComponent<BattleHud>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("Arena scene rebuilt");
        }

        public static void BuildMac()
        {
            Build();
            var report = BuildPipeline.BuildPlayer(new[] { ScenePath }, "Builds/MindSea.app", BuildTarget.StandaloneOSX, BuildOptions.None);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        static void UseUrp()
        {
            const string path = Generated + "/Urp.asset";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (!pipeline)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, Generated + "/UrpRenderer.asset");
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                pipeline.shadowDistance = 60;
                pipeline.msaaSampleCount = 4;
                pipeline.supportsHDR = true;
                AssetDatabase.CreateAsset(pipeline, path);
            }
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
        }

        static void Lighting()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.93f, 0.82f);
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(38, -35, 0);

            var mist = new Color(0.66f, 0.76f, 0.82f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.007f;
            RenderSettings.fogColor = mist;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.68f, 0.76f);
            RenderSettings.ambientEquatorColor = new Color(0.46f, 0.52f, 0.54f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.26f, 0.25f);

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, Generated + "/Look.asset");
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1);
            bloom.intensity.Override(0.7f);
            profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.ACES);
            foreach (VolumeComponent part in profile.components) AssetDatabase.AddObjectToAsset(part, profile);
            var volume = new GameObject("Look").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        static GameObject Model(string name, Transform parent)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/" + name + ".fbx");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            instance.transform.SetParent(parent, false);
            return instance;
        }

        static AnimatorController Motions()
        {
            var controller = AnimatorController.CreateAnimatorControllerAtPath(Generated + "/Cultivator.controller");
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            var clips = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Models/Cultivator.fbx").OfType<AnimationClip>().Where(c => !c.name.StartsWith("__"));
            foreach (AnimationClip clip in clips)
            {
                AnimatorState state = machine.AddState(clip.name);
                state.motion = clip;
                if (clip.name == "Idle") machine.defaultState = state;
            }
            return controller;
        }

        static PilotView Pilot(int side, AnimatorController motions)
        {
            var root = new GameObject(side == 0 ? "Pilot A" : "Pilot B").AddComponent<PilotView>();
            GameObject model = Model("Cultivator", root.transform);
            root.animator = model.GetComponent<Animator>();
            root.animator.runtimeAnimatorController = motions;
            root.animator.applyRootMotion = false;
            root.body = model.GetComponentInChildren<SkinnedMeshRenderer>();
            return root;
        }

        static WeaponView Weapon(string name, float trailWidth)
        {
            var root = new GameObject(name).AddComponent<WeaponView>();
            Model(name, root.transform);
            root.trail = root.gameObject.AddComponent<TrailRenderer>();
            root.trail.time = 0.35f;
            root.trail.minVertexDistance = 0.08f;
            root.trail.widthCurve = AnimationCurve.Linear(0, trailWidth, 1, 0);
            root.trail.sharedMaterial = Glow();
            root.trail.shadowCastingMode = ShadowCastingMode.Off;
            root.gameObject.SetActive(false);
            return root;
        }

        static ParticleSystem Sparks()
        {
            var system = new GameObject("Sparks").AddComponent<ParticleSystem>();
            system.Stop();
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3, 11);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            main.startColor = new Color(1f, 0.85f, 0.5f);
            main.gravityModifier = 0.8f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 50;
            shape.radius = 0.02f;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.06f;
            renderer.sharedMaterial = Glow();
            return system;
        }

        static UnityEngine.Material Glow()
        {
            const string path = Generated + "/Glow.mat";
            var material = AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(path);
            if (material) return material;
            material = new UnityEngine.Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            material.SetColor("_BaseColor", Color.white * 2);
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 2);
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.One);
            material.SetInt("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static BattleCamera View()
        {
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.fieldOfView = 58;
            camera.farClipPlane = 600;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = RenderSettings.fogColor;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            camera.gameObject.AddComponent<AudioListener>();
            return camera.gameObject.AddComponent<BattleCamera>();
        }
    }
}
