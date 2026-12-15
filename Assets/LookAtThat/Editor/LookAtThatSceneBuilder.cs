// AI USAGE: Written with assistance from Claude (Anthropic, Claude Code).
// The team reviewed, tested and can explain this file.
// Editor-only: builds the whole demo scene from code so it is reproducible and diff-able.

using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.Rendering;

namespace LookAtThat.EditorTools
{
    /// <summary>
    /// Menu: Look At That > 1. Build Demo Scene / 2. Build Windows Player
    /// Batch:  Unity.exe -batchmode -projectPath . -executeMethod LookAtThat.EditorTools.LookAtThatSceneBuilder.BatchBuildAll
    ///
    /// Builds: an articulated mannequin (real bone hierarchy), an Animation Rigging rig
    /// (Multi-Aim on chest/neck/head/eyes + Two Bone IK per arm), the 7 proposal targets on
    /// pedestals, lighting, camera, HUD and evaluation systems.
    /// The avatar stands at the origin facing +Z; its right hand is on +X.
    /// </summary>
    public static class LookAtThatSceneBuilder
    {
        const string Root = "Assets/LookAtThat";
        public const string ScenePath = Root + "/Scenes/LookAtThat.unity";
        const string BuildPath = "Builds/Windows/LookAtThat.exe";

        static readonly Color Background = new Color(0.063f, 0.078f, 0.11f);

        // ------------------------------------------------------------------ entry points
        [MenuItem("Look At That/1. Build Demo Scene")]
        public static void BuildSceneMenu()
        {
            if (!UnityVersionGuard.Check()) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            ConfigureProject();
            BuildScene();
        }

        [MenuItem("Look At That/2. Build Windows Player")]
        public static void BuildPlayerMenu()
        {
            if (!UnityVersionGuard.Check()) return;
            BuildPlayer();
        }

        public static void BatchBuildScene() => Run(() => { ConfigureProject(); BuildScene(); });

        public static void BatchBuildAll() => Run(() =>
        {
            ConfigureProject();
            BuildScene();
            if (!BuildPlayer()) throw new System.Exception("Player build failed");
        });

        static void Run(System.Action action)
        {
            if (!UnityVersionGuard.Check()) { EditorApplication.Exit(1); return; }
            try { action(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        // ------------------------------------------------------------------ project settings
        static void ConfigureProject()
        {
            PlayerSettings.productName = "Look At That";
            PlayerSettings.companyName = "CS6983 Group 1";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.allowFullscreenSwitch = true;
            try { PlayerSettings.SplashScreen.show = false; } catch { /* not allowed on some licences */ }

            // We use UnityEngine.Input (legacy Input Manager), not the Input System package.
            Object ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").FirstOrDefault();
            if (ps != null)
            {
                var so = new SerializedObject(ps);
                SerializedProperty p = so.FindProperty("activeInputHandler");
                if (p != null && p.intValue != 0) { p.intValue = 0; so.ApplyModifiedPropertiesWithoutUndo(); }
            }

            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.antiAliasing = 4;
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.shadowResolution = ShadowResolution.High;
                QualitySettings.shadowDistance = 25f;
                QualitySettings.vSyncCount = 1;
            }
            QualitySettings.SetQualityLevel(current, false);
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ scene
        public static void BuildScene()
        {
            Folder(Root); Folder(Root + "/Materials"); Folder(Root + "/Meshes"); Folder(Root + "/Textures"); Folder(Root + "/Scenes");
            Scene_ scene = new Scene_(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single));

            // materials
            Material mBody = Mat("Mannequin", new Color(0.86f, 0.87f, 0.9f), 0.45f);
            Material mJoint = Mat("MannequinJoint", new Color(0.5f, 0.55f, 0.63f), 0.5f);
            Material mEye = Mat("EyeWhite", new Color(0.97f, 0.97f, 0.97f), 0.85f);
            Material mPupil = Mat("Pupil", new Color(0.04f, 0.06f, 0.1f), 0.9f);
            Material mPedestal = Mat("Pedestal", new Color(0.16f, 0.19f, 0.25f), 0.35f);
            Material mPedestalTop = Mat("PedestalTop", new Color(0.24f, 0.29f, 0.38f), 0.5f);
            Material mPad = Mat("AvatarPad", new Color(0.1f, 0.2f, 0.45f), 0.3f, new Color(0.12f, 0.3f, 0.85f));
            Material mFloor = FloorMaterial();
            Material mLine = LineMaterial();

            // environment
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.4f, 0.46f, 0.58f);
            RenderSettings.ambientEquatorColor = new Color(0.2f, 0.23f, 0.3f);
            RenderSettings.ambientGroundColor = new Color(0.07f, 0.08f, 0.11f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.075f;
            RenderSettings.fogColor = Background;

            Light key = new GameObject("Key Light").AddComponent<Light>();
            key.type = LightType.Directional;
            key.transform.rotation = Quaternion.Euler(50f, 205f, 0f);
            key.color = new Color(1f, 0.96f, 0.9f);
            key.intensity = 1.15f;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.75f;

            Light rim = new GameObject("Rim Light").AddComponent<Light>();
            rim.type = LightType.Directional;
            rim.transform.rotation = Quaternion.Euler(22f, 20f, 0f);
            rim.color = new Color(0.45f, 0.62f, 1f);
            rim.intensity = 0.7f;
            rim.shadows = LightShadows.None;

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            Object.DestroyImmediate(floor.GetComponent<Collider>());
            floor.transform.localScale = new Vector3(1.6f, 1f, 1.6f);
            floor.GetComponent<MeshRenderer>().sharedMaterial = mFloor;

            Mesh cone = SaveMesh(ProceduralMeshes.Cone(0.11f, 0.3f, 48), "Cone");
            Mesh pyramid = SaveMesh(ProceduralMeshes.Pyramid(0.26f, 0.27f), "Pyramid");
            Mesh torus = SaveMesh(ProceduralMeshes.Torus(0.15f, 0.05f, 56, 24), "Torus");

            GameObject pad = MeshObject("AvatarPad", torus, mPad, false);
            pad.transform.position = new Vector3(0f, 0.004f, 0f);
            pad.transform.localScale = new Vector3(2.6f, 0.06f, 2.6f);
            pad.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            // digital human + rig
            Human h = BuildHuman(mBody, mJoint, mEye, mPupil);

            // targets (positions chosen so spatial references in the test set have one answer)
            Transform targets = new GameObject("Targets").transform;
            SceneTarget red = Target(targets, "red_sphere", "red", "sphere", new Color(0.93f, 0.25f, 0.22f), PrimitiveType.Sphere, null,
                new Vector3(0.42f, 1.15f, 0.48f), Vector3.one * 0.2f, Quaternion.identity, 1.05f, mPedestal, mPedestalTop);
            Target(targets, "blue_cube", "blue", "cube", new Color(0.25f, 0.47f, 0.98f), PrimitiveType.Cube, null,
                new Vector3(-0.45f, 1.10f, 0.46f), Vector3.one * 0.18f, Quaternion.Euler(0f, 20f, 0f), 1.01f, mPedestal, mPedestalTop);
            Target(targets, "yellow_cylinder", "yellow", "cylinder", new Color(0.98f, 0.8f, 0.18f), PrimitiveType.Cylinder, null,
                new Vector3(0.0f, 1.03f, 0.52f), new Vector3(0.14f, 0.11f, 0.14f), Quaternion.identity, 0.92f, mPedestal, mPedestalTop);
            Target(targets, "purple_cone", "purple", "cone", new Color(0.64f, 0.36f, 0.95f), null, cone,
                new Vector3(1.35f, 1.8f, 1.25f), Vector3.one, Quaternion.identity, 1.8f, mPedestal, mPedestalTop);
            Target(targets, "orange_torus", "orange", "torus", new Color(1f, 0.56f, 0.15f), null, torus,
                new Vector3(-1.15f, 0.05f, 1.85f), Vector3.one, Quaternion.identity, 0f, mPedestal, mPedestalTop);
            Target(targets, "green_pyramid", "green", "pyramid", new Color(0.25f, 0.82f, 0.42f), null, pyramid,
                new Vector3(-1.55f, 0.85f, 0.5f), Vector3.one, Quaternion.Euler(0f, 30f, 0f), 0.85f, mPedestal, mPedestalTop);
            Target(targets, "cyan_capsule", "cyan", "capsule", new Color(0.2f, 0.85f, 0.92f), PrimitiveType.Capsule, null,
                new Vector3(1.45f, 0.97f, -0.35f), Vector3.one * 0.12f, Quaternion.identity, 0.85f, mPedestal, mPedestalTop);

            // brain: controllers that move the rig goals
            var brain = new GameObject("DigitalHumanBrain");
            GazeController gaze = brain.AddComponent<GazeController>();
            gaze.eyeTarget = h.eyeTarget; gaze.headTarget = h.headTarget; gaze.bodyTarget = h.bodyTarget;
            gaze.character = h.root; gaze.head = h.head; gaze.leftEye = h.leftEye; gaze.rightEye = h.rightEye;
            gaze.leftEyeVisual = h.leftEyeVisual; gaze.rightEyeVisual = h.rightEyeVisual;

            ArmController armL = Arm(brain.transform, "LeftArmController", HandSide.Left, h.root, h.left);
            ArmController armR = Arm(brain.transform, "RightArmController", HandSide.Right, h.root, h.right);

            DigitalHumanController dh = brain.AddComponent<DigitalHumanController>();
            dh.character = h.root; dh.gaze = gaze; dh.leftArm = armL; dh.rightArm = armR;

            // camera
            var camGO = new GameObject("Main Camera") { tag = "MainCamera" };
            Camera cam = camGO.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            cam.fieldOfView = 45f;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 60f;
            cam.allowMSAA = true;
            cam.allowHDR = false;
            camGO.AddComponent<AudioListener>();
            OrbitCamera orbit = camGO.AddComponent<OrbitCamera>();
            orbit.pivot = new Vector3(0.05f, 1.1f, 0.6f);
            orbit.yaw = 198f;
            orbit.pitch = 13f;
            orbit.distance = 4.4f;

            // UI + tools
            var ui = new GameObject("UI");
            ObjectDragger dragger = ui.AddComponent<ObjectDragger>();
            dragger.cam = cam;
            DebugRays rays = ui.AddComponent<DebugRays>();
            rays.gaze = gaze; rays.leftArm = armL; rays.rightArm = armR; rays.lineMaterial = mLine;
            TargetMover mover = red.gameObject.AddComponent<TargetMover>();
            CommandConsole console = ui.AddComponent<CommandConsole>();
            console.human = dh; console.dragger = dragger; console.orbit = orbit; console.demoMover = mover; console.rays = rays; console.cam = cam;
            EvaluationRunner eval = ui.AddComponent<EvaluationRunner>();
            eval.human = dh; eval.console = console; eval.orbit = orbit; eval.gaze = gaze;
            console.evaluator = eval;

            EditorSceneManager.MarkSceneDirty(scene.value);
            EditorSceneManager.SaveScene(scene.value, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[LookAtThat] Scene built: " + ScenePath);
        }

        struct Scene_ { public UnityEngine.SceneManagement.Scene value; public Scene_(UnityEngine.SceneManagement.Scene s) { value = s; } }

        // ------------------------------------------------------------------ the digital human
        class ArmBones
        {
            public Transform upper, lower, hand, fingertip, fingers, ikTarget, ikHint;
        }

        class Human
        {
            public Transform root, head, leftEye, rightEye, leftEyeVisual, rightEyeVisual;
            public Transform eyeTarget, headTarget, bodyTarget;
            public ArmBones left, right;
        }

        static Human BuildHuman(Material body, Material joint, Material eyeWhite, Material pupil)
        {
            var h = new Human();
            var rootGO = new GameObject("DigitalHuman");
            h.root = rootGO.transform;
            Animator animator = rootGO.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            RigBuilder rigBuilder = rootGO.AddComponent<RigBuilder>();

            // spine chain (identity rotations: every bone's +Z is the avatar's forward)
            Transform hips = Bone("Hips", h.root, new Vector3(0f, 0.95f, 0f), Quaternion.identity);
            Transform spine = Bone("Spine", hips, new Vector3(0f, 1.07f, 0f), Quaternion.identity);
            Transform chest = Bone("Chest", spine, new Vector3(0f, 1.26f, 0f), Quaternion.identity);
            Transform neck = Bone("Neck", chest, new Vector3(0f, 1.46f, 0f), Quaternion.identity);
            h.head = Bone("Head", neck, new Vector3(0f, 1.56f, 0f), Quaternion.identity);
            h.leftEye = Bone("LeftEye", h.head, new Vector3(-0.036f, 1.665f, 0.098f), Quaternion.identity);
            h.rightEye = Bone("RightEye", h.head, new Vector3(0.036f, 1.665f, 0.098f), Quaternion.identity);

            Vis(PrimitiveType.Sphere, hips, Vector3.zero, Quaternion.identity, new Vector3(0.3f, 0.17f, 0.2f), body);
            Vis(PrimitiveType.Capsule, spine, new Vector3(0f, 0.09f, 0f), Quaternion.identity, new Vector3(0.25f, 0.13f, 0.17f), body);
            Vis(PrimitiveType.Sphere, chest, new Vector3(0f, 0.07f, 0f), Quaternion.identity, new Vector3(0.37f, 0.32f, 0.22f), body);
            Vis(PrimitiveType.Cylinder, neck, new Vector3(0f, 0.05f, 0f), Quaternion.identity, new Vector3(0.075f, 0.06f, 0.075f), joint);
            Vis(PrimitiveType.Sphere, h.head, new Vector3(0f, 0.09f, 0.01f), Quaternion.identity, new Vector3(0.2f, 0.24f, 0.22f), body);
            Vis(PrimitiveType.Sphere, h.head, new Vector3(0f, 0.025f, 0.045f), Quaternion.identity, new Vector3(0.13f, 0.1f, 0.12f), body); // jaw

            h.leftEyeVisual = Vis(PrimitiveType.Sphere, h.leftEye, Vector3.zero, Quaternion.identity, Vector3.one * 0.048f, eyeWhite).transform;
            h.rightEyeVisual = Vis(PrimitiveType.Sphere, h.rightEye, Vector3.zero, Quaternion.identity, Vector3.one * 0.048f, eyeWhite).transform;
            Vis(PrimitiveType.Sphere, h.leftEyeVisual, new Vector3(0f, 0f, 0.42f), Quaternion.identity, new Vector3(0.55f, 0.55f, 0.25f), pupil);
            Vis(PrimitiveType.Sphere, h.rightEyeVisual, new Vector3(0f, 0f, 0.42f), Quaternion.identity, new Vector3(0.55f, 0.55f, 0.25f), pupil);

            h.left = BuildArm("Left", -1f, chest, body, joint);
            h.right = BuildArm("Right", 1f, chest, body, joint);
            BuildLeg("Left", -1f, hips, body, joint);
            BuildLeg("Right", 1f, hips, body, joint);

            // rig goals live outside the character hierarchy (world-space objects the scripts move)
            Transform goals = new GameObject("RigGoals").transform;
            Vector3 ahead = new Vector3(0f, 1.6f, 2.5f);
            h.eyeTarget = Empty("EyeGoal", goals, ahead);
            h.headTarget = Empty("HeadGoal", goals, ahead);
            h.bodyTarget = Empty("BodyGoal", goals, ahead);
            foreach (ArmBones a in new[] { h.left, h.right })
            {
                string n = a == h.left ? "Left" : "Right";
                float side = a == h.left ? -1f : 1f;
                a.ikTarget = Empty(n + "HandGoal", goals, a.hand.position);
                a.ikTarget.rotation = a.hand.rotation;
                a.ikHint = Empty(n + "ElbowHint", goals, a.lower.position + new Vector3(side * 0.06f, 0f, -0.3f));
            }

            // Animation Rigging: evaluated top to bottom -> torso/neck/head/eyes first, then arm IK
            var rigGO = new GameObject("Rig");
            rigGO.transform.SetParent(h.root, false);
            Rig rig = rigGO.AddComponent<Rig>();
            rig.weight = 1f;
            rigBuilder.layers.Clear();
            rigBuilder.layers.Add(new RigLayer(rig, true));

            AddAim(rigGO.transform, "ChestAim", chest, h.bodyTarget, 0.35f, 35f, MultiAimConstraintData.WorldUpType.SceneUp);
            AddAim(rigGO.transform, "NeckAim", neck, h.headTarget, 0.45f, 50f, MultiAimConstraintData.WorldUpType.SceneUp);
            AddAim(rigGO.transform, "HeadAim", h.head, h.headTarget, 1f, 75f, MultiAimConstraintData.WorldUpType.SceneUp);
            AddAim(rigGO.transform, "LeftEyeAim", h.leftEye, h.eyeTarget, 1f, 32f, MultiAimConstraintData.WorldUpType.None);
            AddAim(rigGO.transform, "RightEyeAim", h.rightEye, h.eyeTarget, 1f, 32f, MultiAimConstraintData.WorldUpType.None);
            AddIK(rigGO.transform, "LeftArmIK", h.left);
            AddIK(rigGO.transform, "RightArmIK", h.right);
            return h;
        }

        static ArmBones BuildArm(string n, float side, Transform chest, Material body, Material joint)
        {
            var a = new ArmBones();
            Vector3 shoulder = new Vector3(side * 0.2f, 1.43f, 0f);
            Vector3 upperDir = new Vector3(side * 0.17f, -1f, 0.02f).normalized;
            Vector3 elbow = shoulder + upperDir * 0.28f;
            Vector3 lowerDir = new Vector3(side * 0.07f, -1f, 0.16f).normalized;
            Vector3 wrist = elbow + lowerDir * 0.25f;

            // arm bones: local +Z runs along the bone, local +Y is the thumb side
            a.upper = Bone(n + "UpperArm", chest, shoulder, Quaternion.LookRotation(upperDir, Vector3.forward));
            a.lower = Bone(n + "LowerArm", a.upper, elbow, Quaternion.LookRotation(lowerDir, Vector3.forward));
            a.hand = Bone(n + "Hand", a.lower, wrist, Quaternion.LookRotation(lowerDir, Vector3.forward));

            Vis(PrimitiveType.Sphere, a.upper, Vector3.zero, Quaternion.identity, Vector3.one * 0.105f, joint);
            Limb(a.upper, 0.28f, 0.085f, body);
            Vis(PrimitiveType.Sphere, a.lower, Vector3.zero, Quaternion.identity, Vector3.one * 0.078f, joint);
            Limb(a.lower, 0.25f, 0.07f, body);
            Vis(PrimitiveType.Sphere, a.hand, Vector3.zero, Quaternion.identity, Vector3.one * 0.058f, joint);

            const float palm = 0.085f, fingers = 0.08f;
            Vis(PrimitiveType.Cube, a.hand, new Vector3(0f, 0f, palm * 0.5f + 0.005f), Quaternion.identity, new Vector3(0.03f, 0.078f, palm), body);
            a.fingers = Vis(PrimitiveType.Cube, a.hand, new Vector3(0f, -0.012f, palm + fingers * 0.5f), Quaternion.identity, new Vector3(0.024f, 0.052f, fingers), body).transform;
            Vis(PrimitiveType.Capsule, a.hand, new Vector3(0f, 0.025f, palm + fingers * 0.5f + 0.004f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.019f, fingers * 0.5f + 0.006f, 0.019f), body); // index
            Vis(PrimitiveType.Capsule, a.hand, new Vector3(0f, 0.045f, 0.045f), Quaternion.Euler(55f, 0f, 0f), new Vector3(0.02f, 0.03f, 0.02f), body); // thumb
            a.fingertip = Bone(n + "Fingertip", a.hand, a.hand.TransformPoint(new Vector3(0f, 0f, palm + fingers)), a.hand.rotation);
            return a;
        }

        static void BuildLeg(string n, float side, Transform hips, Material body, Material joint)
        {
            Vector3 hip = new Vector3(side * 0.1f, 0.92f, 0f);
            Vector3 knee = new Vector3(side * 0.11f, 0.49f, 0.01f);
            Vector3 ankle = new Vector3(side * 0.115f, 0.085f, -0.01f);
            Transform upper = Bone(n + "UpperLeg", hips, hip, Quaternion.LookRotation(knee - hip, Vector3.forward));
            Transform lower = Bone(n + "LowerLeg", upper, knee, Quaternion.LookRotation(ankle - knee, Vector3.forward));
            Transform foot = Bone(n + "Foot", lower, ankle, Quaternion.identity);
            Limb(upper, (knee - hip).magnitude, 0.13f, body);
            Vis(PrimitiveType.Sphere, lower, Vector3.zero, Quaternion.identity, Vector3.one * 0.1f, joint);
            Limb(lower, (ankle - knee).magnitude, 0.1f, body);
            Vis(PrimitiveType.Sphere, foot, Vector3.zero, Quaternion.identity, Vector3.one * 0.075f, joint);
            Vis(PrimitiveType.Cube, foot, new Vector3(0f, -0.045f, 0.06f), Quaternion.identity, new Vector3(0.09f, 0.06f, 0.24f), body);
        }

        static void AddAim(Transform rig, string name, Transform constrained, Transform source, float weight, float limit, MultiAimConstraintData.WorldUpType up)
        {
            var go = new GameObject(name);
            go.transform.SetParent(rig, false);
            MultiAimConstraint c = go.AddComponent<MultiAimConstraint>();
            c.weight = weight;
            MultiAimConstraintData d = c.data;
            d.constrainedObject = constrained;
            var sources = new WeightedTransformArray(0);
            sources.Add(new WeightedTransform(source, 1f));
            d.sourceObjects = sources;
            d.aimAxis = MultiAimConstraintData.Axis.Z;
            d.upAxis = MultiAimConstraintData.Axis.Y;
            d.worldUpType = up;
            d.constrainedXAxis = true;
            d.constrainedYAxis = true;
            d.constrainedZAxis = true;
            d.maintainOffset = false;
            d.offset = Vector3.zero;
            d.limits = new Vector2(-limit, limit);
            c.data = d;
        }

        static void AddIK(Transform rig, string name, ArmBones a)
        {
            var go = new GameObject(name);
            go.transform.SetParent(rig, false);
            TwoBoneIKConstraint ik = go.AddComponent<TwoBoneIKConstraint>();
            ik.weight = 1f;
            TwoBoneIKConstraintData d = ik.data;
            d.root = a.upper;
            d.mid = a.lower;
            d.tip = a.hand;
            d.target = a.ikTarget;
            d.hint = a.ikHint;
            d.targetPositionWeight = 1f;
            d.targetRotationWeight = 1f;
            d.hintWeight = 1f;
            d.maintainTargetPositionOffset = false;
            d.maintainTargetRotationOffset = false;
            ik.data = d;
        }

        static ArmController Arm(Transform parent, string name, HandSide side, Transform character, ArmBones b)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            ArmController a = go.AddComponent<ArmController>();
            a.side = side;
            a.character = character;
            a.upperArm = b.upper; a.lowerArm = b.lower; a.hand = b.hand; a.fingertip = b.fingertip;
            a.ikTarget = b.ikTarget; a.ikHint = b.ikHint; a.fingersBlock = b.fingers;
            return a;
        }

        // ------------------------------------------------------------------ targets
        static SceneTarget Target(Transform parent, string id, string color, string shape, Color c, PrimitiveType? prim, Mesh mesh,
                                  Vector3 pos, Vector3 scale, Quaternion rot, float pedestalHeight, Material ped, Material pedTop)
        {
            Material mat = Mat("Target_" + id, c, 0.6f, c * 0.22f);
            GameObject go;
            if (prim.HasValue)
            {
                go = GameObject.CreatePrimitive(prim.Value);
                go.GetComponent<MeshRenderer>().sharedMaterial = mat;
                if (prim.Value == PrimitiveType.Cylinder)
                {   // the built-in cylinder uses a capsule collider; use the real cylinder shape for reach accuracy
                    Object.DestroyImmediate(go.GetComponent<Collider>());
                    var mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
                    mc.convex = true;
                }
            }
            else
            {
                go = MeshObject(id, mesh, mat, true);
            }
            go.name = id;
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = scale;

            SceneTarget st = go.AddComponent<SceneTarget>();
            st.id = id; st.colorWord = color; st.shapeWord = shape; st.labelColor = c;
            if (pedestalHeight > 0.01f) Pedestal(parent, new Vector3(pos.x, 0f, pos.z), pedestalHeight, ped, pedTop, id);
            return st;
        }

        static void Pedestal(Transform parent, Vector3 basePos, float height, Material m, Material top, string id)
        {
            GameObject column = Prim(PrimitiveType.Cylinder, "Pedestal_" + id, parent, m);
            column.transform.position = basePos + Vector3.up * (height * 0.5f);
            column.transform.localScale = new Vector3(0.1f, height * 0.5f, 0.1f);
            GameObject cap = Prim(PrimitiveType.Cylinder, "PedestalTop_" + id, parent, top);
            cap.transform.position = basePos + Vector3.up * (height - 0.008f);
            cap.transform.localScale = new Vector3(0.22f, 0.008f, 0.22f);
            GameObject foot = Prim(PrimitiveType.Cylinder, "PedestalFoot_" + id, parent, top);
            foot.transform.position = basePos + Vector3.up * 0.008f;
            foot.transform.localScale = new Vector3(0.24f, 0.008f, 0.24f);
        }

        // ------------------------------------------------------------------ helpers
        static Transform Bone(string name, Transform parent, Vector3 worldPos, Quaternion worldRot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(worldPos, worldRot);
            return t;
        }

        static Transform Empty(string name, Transform parent, Vector3 worldPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.position = worldPos;
            return t;
        }

        static GameObject Vis(PrimitiveType type, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = parent.name + "_" + type;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>Capsule running along the bone's +Z from its origin.</summary>
        static void Limb(Transform bone, float length, float thickness, Material mat)
            => Vis(PrimitiveType.Capsule, bone, new Vector3(0f, 0f, length * 0.5f), Quaternion.Euler(90f, 0f, 0f), new Vector3(thickness, length * 0.5f, thickness), mat);

        static GameObject Prim(PrimitiveType type, string name, Transform parent, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, true);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static GameObject MeshObject(string name, Mesh mesh, Material mat, bool convexCollider)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (convexCollider)
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                mc.convex = true;
            }
            return go;
        }

        static Material Mat(string name, Color c, float smoothness, Color? emission = null)
        {
            string path = $"{Root}/Materials/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = Shader.Find("Standard");
            m.color = c;
            m.SetFloat("_Glossiness", smoothness);
            m.SetFloat("_Metallic", 0f);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material FloorMaterial()
        {
            string texPath = Root + "/Textures/Grid.png";
            const int N = 256;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            Color bg = new Color(0.075f, 0.093f, 0.13f), major = new Color(0.2f, 0.33f, 0.58f), minor = new Color(0.11f, 0.15f, 0.22f);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    bool isMajor = x < 2 || y < 2;
                    bool isMinor = Mathf.Abs(x - N / 2) < 1 || Mathf.Abs(y - N / 2) < 1;
                    tex.SetPixel(x, y, isMajor ? major : isMinor ? minor : bg);
                }
            tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);
            var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 8;
            ti.mipmapEnabled = true;
            ti.SaveAndReimport();

            Material m = Mat("Floor", Color.white, 0.2f);
            m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            m.mainTextureScale = new Vector2(16f, 16f); // 16 m plane -> 1 m tiles, 0.5 m minor lines
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material LineMaterial()
        {
            string path = Root + "/Materials/Ray.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Sprites/Default"));
                AssetDatabase.CreateAsset(m, path);
            }
            return m;
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            string path = $"{Root}/Meshes/{name}.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // ------------------------------------------------------------------ player build
        public static bool BuildPlayer()
        {
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = BuildPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[LookAtThat] Build {report.summary.result}: {report.summary.outputPath} ({report.summary.totalSize / (1024f * 1024f):0.0} MB, {report.summary.totalErrors} errors)");
            return report.summary.result == BuildResult.Succeeded;
        }
    }
}
