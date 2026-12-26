using System.Collections.Generic;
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
            ArenaLook.Forget();
            made.Clear();
            ArenaLook.Light();
            ArenaLook.Grade();
            ArenaLook.Dress(Model("Stage", null));
            GameObject peaks = Model("Peaks", null);
            ArenaLook.Dress(peaks);
            // They stand too far off to shade the stage, and drawing them into the shadow map cost 3 ms.
            foreach (Renderer part in peaks.GetComponentsInChildren<Renderer>()) part.shadowCastingMode = ShadowCastingMode.Off;

            var battle = new GameObject("Battle").AddComponent<Battle>();
            battle.people = Everybody();
            battle.lightSword = Weapon("LightSword", 1);
            battle.heavySword = Weapon("HeavySword", 1.8f);
            battle.stone = Weapon("Stone", 1.6f);
            battle.stone.rolls = true;
            battle.sparks = Effect("Sparks");
            battle.wound = Effect("Wound");
            battle.robes = new[] { new Color(0.036f, 0.092f, 0.125f).gamma, new Color(0.185f, 0.030f, 0.021f).gamma };
            battle.rims = new[] { new Color(0.10f, 0.52f, 0.75f), new Color(0.95f, 0.25f, 0.07f) };
            battle.spellBody = Effect("SpellBody");
            battle.spellCast = Effect("SpellCast");
            battle.spellBurst = Effect("SpellBurst");
            battle.talismanTrigger = Effect("TalismanTrigger");
            battle.launch = Effect("Launch");
            PrefabUtility.InstantiatePrefab(Effect("Mist"));
            battle.vein = Vein();
            battle.fields = Fields();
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

        /// <summary>To Builds/MindSea.app, or to the path after -out, for when that game is still open. With -filmable it can film itself, see FilmCommand; that one is for tests.</summary>
        public static void BuildMac()
        {
            Build();
            string[] args = System.Environment.GetCommandLineArgs();
            int given = System.Array.IndexOf(args, "-out");
            string app = given < 0 ? "Builds/MindSea.app" : args[given + 1];
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath }, locationPathName = app, target = BuildTarget.StandaloneOSX,
                extraScriptingDefines = System.Array.IndexOf(args, "-filmable") < 0 ? null : new[] { "MINDSEA_FILM" },
            });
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
            pipeline.supportsCameraDepthTexture = true;
            pipeline.upscalingFilter = UpscalingFilterSelection.FSR;     // see BattleCamera.Fit
            var drawing = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Generated + "/UrpRenderer.asset");
            drawing.renderingMode = RenderingMode.ForwardPlus;      // blades, clashes and spells all light the one big floor
            EditorUtility.SetDirty(drawing);
            ArenaLook.Corners(drawing);
            EditorUtility.SetDirty(pipeline);
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
        }

        static GameObject Model(string name, Transform parent)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/" + name + ".fbx");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            instance.transform.SetParent(parent, false);
            return instance;
        }

        // Flight is one blend of poses for the whole body. Whatever the arms do lies over it, from the waist up.
        static AnimatorController Motions(string who)
        {
            var controller = AnimatorController.CreateAnimatorControllerAtPath(Generated + "/" + who + ".controller");
            controller.AddParameter("Sideways", AnimatorControllerParameterType.Float);
            controller.AddParameter("Ahead", AnimatorControllerParameterType.Float);
            var clips = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Models/" + who + ".fbx").OfType<AnimationClip>().Where(c => !c.name.StartsWith("__")).ToDictionary(c => c.name);
            controller.layers[0].stateMachine.defaultState = controller.CreateBlendTreeInController("Move", out BlendTree move, 0);
            move.blendType = BlendTreeType.FreeformDirectional2D;
            move.blendParameter = "Sideways";
            move.blendParameterY = "Ahead";
            foreach (var (name, way) in new[] { ("Idle", Vector2.zero), ("Fly", Vector2.up), ("FlyBack", Vector2.down), ("FlyLeft", Vector2.left), ("FlyRight", Vector2.right) }) move.AddChild(clips[name], way);
            foreach (string name in new[] { "Defeat", "Down" }) controller.layers[0].stateMachine.AddState(name).motion = clips[name];
            // The legs join in for the moment of a strike, but keep to the flight while a blade only gathers.
            string[] acts = { "Cast", "Sweep", "Chop", "Lift", "Whirl", "Spell", "Hit", "HitRight" };
            Layer(controller, who, "Torso", clips, acts.Concat(new[] { "Talisman", "Raise", "Draw" }), Trunk);
            Layer(controller, who, "Legs", clips, acts, t => t.name.StartsWith("thigh") || t.name.StartsWith("shin") || t.name.StartsWith("foot"));
            return controller;
        }

        static bool Trunk(Transform bone) => bone.GetComponentsInParent<Transform>(true).Any(t => t.name == "spine") && !bone.name.StartsWith("hair") && !bone.name.StartsWith("cape");

        static void Layer(AnimatorController controller, string who, string name, Dictionary<string, AnimationClip> clips, IEnumerable<string> states, System.Func<Transform, bool> part)
        {
            Transform model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/" + who + ".fbx").transform;
            Transform[] bones = model.GetComponentsInChildren<Transform>();
            var mask = new AvatarMask { name = name, transformCount = bones.Length };
            for (int i = 0; i < bones.Length; i++)
            {
                mask.SetTransformPath(i, AnimationUtility.CalculateTransformPath(bones[i], model));
                mask.SetTransformActive(i, part(bones[i]));
            }
            AssetDatabase.AddObjectToAsset(mask, controller);
            var machine = new AnimatorStateMachine { name = name, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(machine, controller);
            foreach (string state in states) machine.AddState(state).motion = clips[state];
            controller.AddLayer(new AnimatorControllerLayer { name = name, defaultWeight = 0, avatarMask = mask, stateMachine = machine });
        }

        // One prefab for each person, so that only the two who fight are on the stage.
        static Person[] Everybody()
        {
            Directory.CreateDirectory(Generated + "/People");
            return People.All.Select(p =>
            {
                var root = new GameObject(p.Id).AddComponent<PilotView>();
                GameObject model = Model(p.Id, root.transform);
                ArenaLook.Clothe(model);
                (root.grin, root.light, root.room, root.heavy) = (0.1f, p.Light, p.Room, p.Heavy);
                root.animator = model.GetComponent<Animator>();
                root.animator.runtimeAnimatorController = Motions(p.Id);
                root.animator.applyRootMotion = false;
                root.body = model.GetComponentInChildren<SkinnedMeshRenderer>();
                ((SkinnedMeshRenderer)root.body).meshLodSelectionBias = 2;       // simpler than Unity would choose: no difference seen in a fight, 1 ms saved
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root.gameObject, Generated + "/People/" + p.Id + ".prefab");
                Object.DestroyImmediate(root.gameObject);
                return new Person { id = p.Id, name = p.Name, view = saved.GetComponent<PilotView>() };
            }).ToArray();
        }

        static WeaponView Weapon(string name, float trailWidth)
        {
            var root = new GameObject(name).AddComponent<WeaponView>();
            root.model = name == "Stone" ? StoneModel.Make(root.transform, Generated) : Model(name, root.transform);
            ArenaLook.Forge(root.model);
            root.trail = ((GameObject)PrefabUtility.InstantiatePrefab(Effect("SwordTrail"), root.transform)).GetComponent<TrailRenderer>();
            root.trail.widthMultiplier *= trailWidth;
            PrefabUtility.InstantiatePrefab(Effect("SwordGlow"), root.transform);
            root.gather = (GameObject)PrefabUtility.InstantiatePrefab(Effect("SwordGather"), root.transform);
            root.beacon = root.gameObject.AddComponent<SwordLight>();
            root.beacon.blade = Shape(PrimitiveType.Quad, "Sword Light", root.transform);
            root.beacon.thread = Shape(PrimitiveType.Quad, "Sword Light", root.transform);
            root.beacon.mark = Shape(PrimitiveType.Quad, "Sword Mark", root.transform);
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

        static FieldView Fields()
        {
            var root = new GameObject("Fields").AddComponent<FieldView>();
            for (int side = 0; side < 2; side++)
            {
                var one = root.sides[side] = new FieldView.Side();
                one.shell = Shape(PrimitiveType.Sphere, "Field Shell", root.transform);
                one.seal = Shape(PrimitiveType.Quad, "Field Seal", root.transform);
                one.shell.enabled = one.seal.enabled = false;
                foreach (var (material, slot, picture) in new[] { (one.shell.sharedMaterial, "_Frost", "FieldFrost"), (one.shell.sharedMaterial, "_Plates", "FieldPlates"), (one.seal.sharedMaterial, "_Seals", "FieldSeals") })
                {
                    material.SetTexture(slot, AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Effects/Textures/" + picture + ".png"));
                    EditorUtility.SetDirty(material);
                }
                one.sparks = Motes(root.transform, "Sparks", "Spark x2", FieldView.Count);
                var streaks = one.sparks.GetComponent<ParticleSystemRenderer>();
                streaks.renderMode = ParticleSystemRenderMode.Stretch;
                streaks.velocityScale = 0.09f;
                streaks.lengthScale = 1.5f;
                one.flakes = Motes(root.transform, "Flakes", "Frost x1.2", FieldView.Count);
                one.mist = Motes(root.transform, "Mist", "Mist x1", FieldView.Puffs);
                ParticleSystem.TextureSheetAnimationModule sheet = one.mist.textureSheetAnimation;
                sheet.enabled = true;
                sheet.numTilesX = sheet.numTilesY = 2;
                sheet.startFrame = new ParticleSystem.MinMaxCurve(0, 1);
                sheet.frameOverTime = 0;
                one.threads = new TrailRenderer[FieldView.Threads];
                for (int i = 0; i < one.threads.Length; i++)
                {
                    TrailRenderer thread = one.threads[i] = new GameObject("Thread").AddComponent<TrailRenderer>();
                    thread.transform.SetParent(root.transform, false);
                    thread.sharedMaterial = AssetDatabase.LoadAssetAtPath<UnityEngine.Material>("Assets/Art/Effects/Materials/Gale x1.5.mat");
                    thread.time = 0.42f;
                    thread.minVertexDistance = 0.10f;
                    thread.generateLightingData = true;     // the picture of torn air asks which way it faces
                    thread.shadowCastingMode = ShadowCastingMode.Off;
                    thread.emitting = false;
                }
            }
            return root;
        }

        static ParticleSystem Motes(Transform parent, string name, string material, int count)
        {
            var motes = new GameObject(name).AddComponent<ParticleSystem>();
            motes.transform.SetParent(parent, false);
            ParticleSystem.MainModule main = motes.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count;
            ParticleSystem.EmissionModule emission = motes.emission;
            emission.enabled = false;
            var drawn = motes.GetComponent<ParticleSystemRenderer>();
            drawn.sharedMaterial = AssetDatabase.LoadAssetAtPath<UnityEngine.Material>("Assets/Art/Effects/Materials/" + material + ".mat");
            drawn.shadowCastingMode = ShadowCastingMode.Off;
            drawn.maxParticleSize = 5;
            return motes;
        }

        static readonly System.Collections.Generic.HashSet<string> made = new System.Collections.Generic.HashSet<string>();     // several swords share one

        static Renderer Shape(PrimitiveType type, string shader, Transform parent)
        {
            GameObject shape = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.name = shader;
            shape.transform.SetParent(parent, false);
            string path = Generated + "/" + shader + ".mat";
            var material = made.Contains(path) ? AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(path) : new UnityEngine.Material(Shader.Find("MindSea/" + shader));
            if (made.Add(path)) AssetDatabase.CreateAsset(material, path);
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
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            camera.gameObject.AddComponent<AudioListener>();
            return camera.gameObject.AddComponent<BattleCamera>();
        }
    }
}
