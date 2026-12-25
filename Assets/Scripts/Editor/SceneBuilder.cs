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
            battle.lightSword = Weapon("LightSword", 1);
            battle.heavySword = Weapon("HeavySword", 1.8f);
            battle.sparks = Effect("Sparks");
            battle.spellBody = Effect("SpellBody");
            battle.spellCast = Effect("SpellCast");
            battle.spellBurst = Effect("SpellBurst");
            battle.talismanTrigger = Effect("TalismanTrigger");
            battle.launch = Effect("Launch");
            PrefabUtility.InstantiatePrefab(Effect("Mist"));
            battle.vein = Vein();
            battle.threats = new GameObject("Threats").AddComponent<ThreatView>();
            battle.threats.arrow = Picture("ThreatArrow");
            battle.threats.ring = Picture("ThreatRing");
            battle.view = View();
            var sounds = new GameObject("Sounds").AddComponent<Sounds>();
            sounds.clips = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Sound" }).Select(id => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(id)))
                .Select(clip => new Sounds.Named { name = clip.name, clip = clip }).OrderBy(c => c.name).ToArray();
            battle.hud = new GameObject("Hud").AddComponent<BattleHud>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("Arena scene rebuilt");
        }

        /// <summary>To Builds/MindSea.app, or to the path after -out, for when that game is still open.</summary>
        public static void BuildMac()
        {
            Build();
            string[] args = System.Environment.GetCommandLineArgs();
            int given = System.Array.IndexOf(args, "-out");
            string app = given < 0 ? "Builds/MindSea.app" : args[given + 1];
            var report = BuildPipeline.BuildPlayer(new[] { ScenePath }, app, BuildTarget.StandaloneOSX, BuildOptions.None);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
            else if (Directory.Exists(Forge) && !(Run("/bin/cp", "-R", Forge, app + "/Contents/Resources/Data/StreamingAssets/Forge") && Run("/usr/bin/codesign", "--force", "--sign", "-", app))) EditorApplication.Exit(1);
        }

        // The unpacked release of mindsea-forge, not in git. It goes in after the build, because Unity's
        // import would drop its hidden files and the right to run it. The app is then signed again.
        const string Forge = "Forge";

        static bool Run(string program, params string[] arguments)
        {
            using (var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(program, "\"" + string.Join("\" \"", arguments) + "\"") { UseShellExecute = false }))
            {
                process.WaitForExit();
                return process.ExitCode == 0;
            }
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
            pipeline.mainLightShadowmapResolution = 4096;
            pipeline.shadowCascadeCount = 4;
            EditorUtility.SetDirty(pipeline);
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
            controller.AddLayer(new AnimatorControllerLayer { name = "Arms", defaultWeight = 0, avatarMask = Arms(controller), stateMachine = new AnimatorStateMachine { name = "Arms", hideFlags = HideFlags.HideInHierarchy } });
            AnimatorStateMachine arms = controller.layers[1].stateMachine;
            AssetDatabase.AddObjectToAsset(arms, controller);
            var clips = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Models/Cultivator.fbx").OfType<AnimationClip>().Where(c => !c.name.StartsWith("__"));
            foreach (AnimationClip clip in clips)
            {
                AnimatorState state = (ArmClips.Contains(clip.name) ? arms : machine).AddState(clip.name);
                state.motion = clip;
                if (clip.name == "Idle") machine.defaultState = state;
            }
            return controller;
        }

        static readonly string[] ArmClips = { "Raise", "Draw" };

        static AvatarMask Arms(AnimatorController controller)
        {
            Transform model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/Cultivator.fbx").transform;
            Transform[] bones = model.GetComponentsInChildren<Transform>();
            var mask = new AvatarMask { name = "Arms", transformCount = bones.Length };
            for (int i = 0; i < bones.Length; i++)
            {
                mask.SetTransformPath(i, AnimationUtility.CalculateTransformPath(bones[i], model));
                mask.SetTransformActive(i, bones[i].GetComponentsInParent<Transform>(true).Any(t => t.name.StartsWith("upperarm_")));
            }
            AssetDatabase.AddObjectToAsset(mask, controller);
            return mask;
        }

        static PilotView Pilot(int side, AnimatorController motions)
        {
            var root = new GameObject(side == 0 ? "Pilot A" : "Pilot B").AddComponent<PilotView>();
            GameObject model = Model(side == 0 ? "Cultivator" : "ElderCultivator", root.transform);
            root.animator = model.GetComponent<Animator>();
            root.animator.runtimeAnimatorController = motions;
            root.animator.applyRootMotion = false;
            root.body = model.GetComponentInChildren<SkinnedMeshRenderer>();
            return root;
        }

        static WeaponView Weapon(string name, float trailWidth)
        {
            var root = new GameObject(name).AddComponent<WeaponView>();
            root.model = Model(name, root.transform);
            root.trail = ((GameObject)PrefabUtility.InstantiatePrefab(Effect("SwordTrail"), root.transform)).GetComponent<TrailRenderer>();
            root.trail.widthMultiplier *= trailWidth;
            PrefabUtility.InstantiatePrefab(Effect("SwordGlow"), root.transform);
            root.gather = (GameObject)PrefabUtility.InstantiatePrefab(Effect("SwordGather"), root.transform);
            root.gameObject.SetActive(false);
            return root;
        }

        static VeinView Vein()
        {
            var root = new GameObject("Vein").AddComponent<VeinView>();
            root.shell = Shape(PrimitiveType.Sphere, "Vein Shell", root.transform);
            root.floor = Shape(PrimitiveType.Quad, "Vein Floor", root.transform);
            root.floor.transform.rotation = Quaternion.Euler(90, 0, 0);
            return root;
        }

        static Renderer Shape(PrimitiveType type, string shader, Transform parent)
        {
            GameObject shape = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.name = shader;
            shape.transform.SetParent(parent, false);
            var material = new UnityEngine.Material(Shader.Find("MindSea/" + shader));
            AssetDatabase.CreateAsset(material, Generated + "/" + shader + ".mat");
            var renderer = shape.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        static Texture Picture(string name) => AssetDatabase.LoadAssetAtPath<Texture>("Assets/Art/Effects/Textures/" + name + ".png");

        static GameObject Effect(string name) => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Effects/" + name + ".prefab");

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
