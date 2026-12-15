using System;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = System.Random;

/// Builds the whole apartment demo scene from code: menu "Digital Roommate ▸ Build Demo Scene".
///
/// Two layers of geometry:
///  • LOGIC — invisible-to-change colliders, anchors and the walkable NavMesh. Same positions as the
///    midpoint build, so the behavior tree, world state and evaluation are unaffected.
///  • LOOK  — cosmetic meshes (no colliders) with generated textures, lights and the robot body.
public static class SceneBuilder
{
    public const string ScenePath = "Assets/Scenes/Apartment.unity";
    const string MatDir = "Assets/Generated/Materials";
    const string TexDir = "Assets/Generated/Textures";
    const int PlayerOnly = 1; // TransparentFX layer: ceiling + south walls, hidden from the overhead camera (cut-away view)

    [MenuItem("Digital Roommate/Build Demo Scene", priority = 0)]
    public static void Build()
    {
        Directory.CreateDirectory("Assets/Scenes");
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(TexDir);
        AssetDatabase.Refresh();

        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.runInBackground = true;
        // set on every build, since Look at That's scene builder renames the app to its own
        PlayerSettings.companyName = "CS6983 Group 1";
        PlayerSettings.productName = "Digital Roommate";
        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { AppIcon() }, IconKind.Any);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // ================================================================ textures + materials
        var tWood = Tex("oak_planks", 1024, OakPlanks);
        var tWalnut = Tex("walnut", 512, (u, v) => Grain(u, v, Hex("#5a3d29"), 0.22f));
        var tTableWood = Tex("table_wood", 512, (u, v) => Grain(u, v, Hex("#9b7350"), 0.18f));
        var tPlaster = Tex("plaster", 512, (u, v) => Noise(u, v, Hex("#e9e4dc"), 0.03f, 24f));
        var tSage = Tex("sage_wall", 512, (u, v) => Noise(u, v, Hex("#8fa58f"), 0.035f, 24f));
        var tTile = Tex("subway_tile", 512, SubwayTile);
        var tHall = Tex("hall_tile", 512, HallTile);
        var tFabric = Tex("fabric", 512, (u, v) => Weave(u, v, Hex("#4f6684")));
        var tCushion = Tex("fabric_light", 512, (u, v) => Weave(u, v, Hex("#c9b79c")));
        var tRug = Tex("rug", 1024, Rug);
        var tMarble = Tex("quartz", 1024, Marble);
        var tSky = Tex("window_sky", 512, Sky);
        var tArt1 = Tex("art_sun", 512, ArtSun);
        var tArt2 = Tex("art_waves", 512, ArtWaves);
        var tBooks = Tex("book_spines", 512, Books);
        var tScreen = Tex("monitor_code", 512, CodeScreen);
        AssetDatabase.Refresh();

        var mFloor = Mat("Floor", "#ffffff", 0.35f, tex: tWood, tiling: new Vector2(6.2f, 4.2f));
        var mHall = Mat("Hallway", "#ffffff", 0.3f, tex: tHall, tiling: new Vector2(4f, 3f));
        var mWall = Mat("Wall", "#ffffff", 0.05f, tex: tPlaster);
        var mAccent = Mat("AccentWall", "#ffffff", 0.05f, tex: tSage);
        var mCeiling = Mat("Ceiling", "#f3f1ec", 0.02f, emissive: 0.22f);
        var mTrim = Mat("Trim", "#f6f4f0", 0.25f);
        var mWalnut = Mat("Walnut", "#ffffff", 0.45f, tex: tWalnut);
        var mOak = Mat("TableWood", "#ffffff", 0.4f, tex: tTableWood);
        var mQuartz = Mat("Quartz", "#ffffff", 0.75f, tex: tMarble);
        var mCabinet = Mat("Cabinet", "#2f4858", 0.3f);
        var mTile = Mat("Backsplash", "#ffffff", 0.7f, tex: tTile, tiling: new Vector2(7f, 1f));
        var mSteel = Mat("Steel", "#b9c0c7", 0.85f, metal: 0.9f);
        var mBrass = Mat("Brass", "#c9a45c", 0.75f, metal: 0.9f);
        var mBlack = Mat("BlackMatte", "#1b1d21", 0.2f);
        var mGlass = Mat("BlackGlass", "#0c0e12", 0.95f);
        var mFabric = Mat("Fabric", "#ffffff", 0.05f, tex: tFabric);
        var mCushion = Mat("CushionLight", "#ffffff", 0.05f, tex: tCushion);
        var mPillow = Mat("PillowTerracotta", "#c4683f", 0.05f);
        var mRug = Mat("Rug", "#ffffff", 0.02f, tex: tRug);
        var mTerracotta = Mat("Terracotta", "#b9673f", 0.2f);
        var mLeaf = Mat("Leaf", "#3f7a4a", 0.35f);
        var mLeafDark = Mat("LeafDark", "#2c5c38", 0.35f);
        var mWindow = Mat("WindowSky", "#ffffff", 0.9f, tex: tSky, emissive: 1.2f, emissiveTex: tSky);
        var mArt1 = Mat("ArtSun", "#ffffff", 0.2f, tex: tArt1);
        var mArt2 = Mat("ArtWaves", "#ffffff", 0.2f, tex: tArt2);
        var mBooks = Mat("Books", "#ffffff", 0.2f, tex: tBooks);
        var mMonitor = Mat("MonitorScreen", "#ffffff", 0.9f, tex: tScreen, emissive: 0.9f, emissiveTex: tScreen);
        var mLampShade = Mat("LampShade", "#f2e6cf", 0.1f, emissive: 0.55f);
        var mBulb = Mat("CeilingLightGlow", "#ffeed6", 0.1f, emissive: 0.6f); // brighter blows out to a white oval in first person
        var mFridge = Mat("FridgeSteel", "#d4d9de", 0.8f, metal: 0.6f);
        var mPlayer = Mat("Player", "#d9a77f", 0.25f); // skin
        var mPlayerShirt = Mat("PlayerShirt", "#c4683f", 0.1f);
        var mPlayerPants = Mat("PlayerPants", "#2f3a4a", 0.1f);
        var mPlayerHair = Mat("PlayerHair", "#3b2a20", 0.2f);

        // robot
        var mShell = Mat("RobotShell", "#f4f6f8", 0.8f);
        var mJoint = Mat("RobotJoint", "#3a4250", 0.6f, metal: 0.5f);
        var mGraphite = Mat("RobotGraphite", "#23272e", 0.55f, metal: 0.3f);
        var mRubber = Mat("Rubber", "#15171a", 0.15f);
        var mFace = Mat("RobotFace", "#05080c", 0.95f);
        var mEye = Mat("RobotEye", "#7fe3ff", 0.5f, emissive: 3.0f);
        var mRingIdle = Mat("RingIdle", "#38bdf8", 0.5f, emissive: 2.2f);
        var mRingCarry = Mat("RingCarry", "#f5a65b", 0.5f, emissive: 2.2f);
        var mRingWash = Mat("RingWash", "#3fdc8a", 0.5f, emissive: 2.2f);
        var mRingFail = Mat("RingFail", "#ff2020", 0.5f, emissive: 1.6f);
        var mRingDone = Mat("RingDone", "#9be7c4", 0.5f, emissive: 1.4f);

        // cup
        var mCup = Mat("Cup", "#d9774a", 0.8f);
        var mCupClean = Mat("CupTopClean", "#f3efe6", 0.6f);
        var mCupDirty = Mat("CupTopDirty", "#2a170b", 0.9f);
        var mMarkClean = Mat("MarkerClean", "#3fdc8a", 0f, emissive: 1.6f);
        var mMarkDirty = Mat("MarkerDirty", "#ff5a4f", 0f, emissive: 1.6f);

        // ================================================================ lighting
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Hex("#9fb0c8") * 0.75f;
        RenderSettings.ambientEquatorColor = Hex("#a8957e") * 0.55f;
        RenderSettings.ambientGroundColor = Hex("#4a3b2e") * 0.45f;
        RenderSettings.skybox = null;

        var sun = new GameObject("Sun (window light)").AddComponent<Light>();
        sun.type = LightType.Directional; sun.color = Hex("#ffeed6"); sun.intensity = 1.15f;
        sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.8f; sun.shadowBias = 0.03f; sun.shadowNormalBias = 0.3f;
        sun.transform.rotation = Quaternion.Euler(50f, 212f, 0f);   // from the north-east windows into the room

        PointLight("Living Lamp Light", new Vector3(-5.35f, 1.45f, -3.45f), "#ffc58a", 1.6f, 5.5f, true);
        PointLight("Kitchen Pendant L", new Vector3(2.7f, 1.85f, 3.45f), "#ffd9a8", 1.1f, 3.6f, false);
        PointLight("Kitchen Pendant R", new Vector3(4.3f, 1.85f, 3.45f), "#ffd9a8", 1.1f, 3.6f, false);
        PointLight("Desk Lamp Light", new Vector3(-4.95f, 1.2f, 3.55f), "#ffe1b5", 0.9f, 2.6f, false);
        PointLight("Ceiling Light", new Vector3(0f, 2.25f, 0f), "#fff1de", 0.75f, 9f, false);
        PointLight("Hallway Light", new Vector3(4.4f, 2.2f, -5.6f), "#ffe7c4", 1.0f, 4f, false);

        var probe = new GameObject("Reflection Probe").AddComponent<ReflectionProbe>();
        probe.transform.position = new Vector3(0f, 1.3f, 0f);
        probe.size = new Vector3(12.4f, 2.6f, 8.4f); probe.boxProjection = true;
        probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing; probe.resolution = 256;
        probe.cullingMask = ~(1 << 2);

        // ================================================================ LOGIC + shell (walls/floor have colliders → NavMesh)
        var env = new GameObject("Environment");
        var surface = env.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;

        Box(env, "Floor", new Vector3(0, -0.05f, 0), new Vector3(12.4f, 0.1f, 8.4f), mFloor, false);
        Box(env, "Hallway Floor", new Vector3(4.4f, -0.05f, -5.6f), new Vector3(4f, 0.1f, 3f), mHall, false);
        const float h = 2.4f, t = 0.2f;
        Box(env, "Wall N", new Vector3(0, h / 2, 4.1f), new Vector3(12.4f, h, t), mWall);
        Box(env, "Wall W", new Vector3(-6.1f, h / 2, 0), new Vector3(t, h, 8.4f), mAccent);
        Box(env, "Wall E", new Vector3(6.1f, h / 2, 0), new Vector3(t, h, 8.4f), mWall);
        // south side (door gap x = 3.7 … 5.1) — tall walls only visible to you; the overhead view sees low stubs
        PlayerOnlyWall(env, "Wall S (left)", new Vector3(-1.2f, h / 2, -4.1f), new Vector3(9.8f, h, t), mWall, mTrim);
        PlayerOnlyWall(env, "Wall S (right)", new Vector3(5.65f, h / 2, -4.1f), new Vector3(1.1f, h, t), mWall, mTrim);
        Layer(Box(env, "Door Header", new Vector3(4.4f, h - 0.2f, -4.1f), new Vector3(1.4f, 0.4f, t), mWall), PlayerOnly);
        PlayerOnlyWall(env, "Hall Wall W", new Vector3(2.4f, h / 2, -5.6f), new Vector3(t, h, 3f), mWall, mTrim);
        PlayerOnlyWall(env, "Hall Wall E", new Vector3(6.4f, h / 2, -5.6f), new Vector3(t, h, 3f), mWall, mTrim);
        PlayerOnlyWall(env, "Hall Wall S", new Vector3(4.4f, h / 2, -7.1f), new Vector3(4.2f, h, t), mWall, mTrim);

        // furniture colliders: same boxes as before, but invisible — the visible furniture is built below
        Hidden(Box(env, "Kitchen Counter", new Vector3(3.6f, 0.45f, 3.65f), new Vector3(4.2f, 0.9f, 0.7f), mTrim));
        Hidden(Box(env, "Fridge", new Vector3(5.6f, 0.9f, 2.2f), new Vector3(0.7f, 1.8f, 0.9f), mTrim));
        Hidden(Box(env, "Desk", new Vector3(-4.2f, 0.375f, 3.55f), new Vector3(1.8f, 0.75f, 0.8f), mTrim));
        Hidden(Box(env, "Desk Chair", new Vector3(-4.2f, 0.25f, 2.75f), new Vector3(0.5f, 0.5f, 0.5f), mTrim));
        Hidden(Box(env, "Couch Seat", new Vector3(-3.6f, 0.22f, -3.45f), new Vector3(2.8f, 0.45f, 0.9f), mTrim));
        Hidden(Box(env, "Couch Back", new Vector3(-3.6f, 0.6f, -3.85f), new Vector3(2.8f, 0.8f, 0.2f), mTrim));
        Hidden(Box(env, "Coffee Table", new Vector3(-3.6f, 0.22f, -2.0f), new Vector3(1.3f, 0.45f, 0.65f), mTrim));
        // furniture that used to be visual only: the robot (and you) walked straight through it
        Hidden(Box(env, "Bookshelf", new Vector3(-5.82f, 0.9f, 0.9f), new Vector3(0.36f, 1.8f, 1.24f), mTrim));
        Hidden(Box(env, "TV Console", new Vector3(5.78f, 0.25f, -1.75f), new Vector3(0.4f, 0.5f, 1.8f), mTrim));
        Hidden(Box(env, "Plant (desk corner)", new Vector3(-5.6f, 0.5f, 3.65f), new Vector3(0.56f, 1.0f, 0.56f), mTrim));
        Hidden(Box(env, "Plant (living room)", new Vector3(-5.6f, 0.6f, -1.9f), new Vector3(0.66f, 1.2f, 0.66f), mTrim));
        Hidden(Box(env, "Plant (TV corner)", new Vector3(5.65f, 0.45f, -3.6f), new Vector3(0.5f, 0.9f, 0.5f), mTrim));
        Hidden(Box(env, "Floor Lamp", new Vector3(-5.35f, 0.8f, -3.45f), new Vector3(0.32f, 1.6f, 0.32f), mTrim));
        Hidden(Box(env, "Shoe Bench", new Vector3(5.95f, 0.22f, -5.6f), new Vector3(0.6f, 0.44f, 1.2f), mTrim));
        Hidden(Box(env, "Door (open)", new Vector3(3.8f, 1.03f, -4.75f), new Vector3(0.06f, 2.05f, 1.3f), mTrim));

        MakeAnchor(env, "sink", new Vector3(4.6f, 0.9f, 3.6f));
        MakeAnchor(env, "counter", new Vector3(2.4f, 0.9f, 3.55f));
        MakeAnchor(env, "desk", new Vector3(-3.7f, 0.75f, 3.4f));
        MakeAnchor(env, "coffee_table", new Vector3(-3.6f, 0.45f, -2.0f));
        MakeAnchor(env, "couch", new Vector3(-3.0f, 0.45f, -3.3f));

        // ================================================================ LOOK
        var look = new GameObject("Apartment (visuals)");

        // ceiling (you see it from inside; the overhead camera cuts it away)
        var ceil = C(PrimitiveType.Cube, look, "Ceiling", new Vector3(0, 2.45f, 0), new Vector3(12.4f, 0.1f, 8.4f), mCeiling);
        ceil.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off; Layer(ceil, PlayerOnly);
        var hallCeil = C(PrimitiveType.Cube, look, "Hall Ceiling", new Vector3(4.4f, 2.45f, -5.6f), new Vector3(4f, 0.1f, 3f), mCeiling);
        hallCeil.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off; Layer(hallCeil, PlayerOnly);
        // a trim rim around a dimmer glowing disc, so it reads as a light fixture
        var lampRim = C(PrimitiveType.Cylinder, look, "Ceiling Light Rim", new Vector3(0, 2.395f, 0), new Vector3(0.66f, 0.02f, 0.66f), mTrim);
        Layer(lampRim, PlayerOnly);
        var lamp0 = C(PrimitiveType.Cylinder, look, "Ceiling Light Disc", new Vector3(0, 2.37f, 0), new Vector3(0.52f, 0.01f, 0.52f), mBulb);
        Layer(lamp0, PlayerOnly);

        // baseboards
        C(PrimitiveType.Cube, look, "Baseboard N", new Vector3(0, 0.06f, 3.99f), new Vector3(12.2f, 0.12f, 0.02f), mTrim);
        C(PrimitiveType.Cube, look, "Baseboard W", new Vector3(-5.99f, 0.06f, 0), new Vector3(0.02f, 0.12f, 8.2f), mTrim);
        C(PrimitiveType.Cube, look, "Baseboard E", new Vector3(5.99f, 0.06f, 0), new Vector3(0.02f, 0.12f, 8.2f), mTrim);

        // windows on the north and east walls
        Window(look, new Vector3(-1.4f, 1.5f, 3.99f), new Vector2(2.2f, 1.25f), false, mWindow, mTrim);
        Window(look, new Vector3(5.99f, 1.5f, 0.45f), new Vector2(1.6f, 1.25f), true, mWindow, mTrim);

        // door frame + open door
        C(PrimitiveType.Cube, look, "Door Frame L", new Vector3(3.72f, 1.05f, -4.1f), new Vector3(0.06f, 2.1f, 0.24f), mTrim);
        C(PrimitiveType.Cube, look, "Door Frame R", new Vector3(5.08f, 1.05f, -4.1f), new Vector3(0.06f, 2.1f, 0.24f), mTrim);
        Layer(C(PrimitiveType.Cube, look, "Door Frame Top", new Vector3(4.4f, 2.12f, -4.1f), new Vector3(1.42f, 0.06f, 0.24f), mTrim), PlayerOnly);
        var door = C(PrimitiveType.Cube, look, "Door (open)", new Vector3(3.8f, 1.03f, -4.75f), new Vector3(0.05f, 2.05f, 1.3f), mWalnut);
        C(PrimitiveType.Sphere, look, "Door Knob", new Vector3(3.85f, 1.0f, -5.3f), Vector3.one * 0.06f, mBrass);

        // ---------- kitchen (north-east)
        C(PrimitiveType.Cube, look, "Cabinets", new Vector3(3.6f, 0.44f, 3.67f), new Vector3(4.2f, 0.78f, 0.64f), mCabinet);
        C(PrimitiveType.Cube, look, "Toe Kick", new Vector3(3.6f, 0.04f, 3.72f), new Vector3(4.2f, 0.08f, 0.56f), mBlack);
        C(PrimitiveType.Cube, look, "Countertop", new Vector3(3.6f, 0.87f, 3.64f), new Vector3(4.26f, 0.06f, 0.74f), mQuartz);
        for (int i = 0; i < 7; i++)
        {
            float x = 1.8f + i * 0.6f;
            C(PrimitiveType.Cube, look, $"Door Gap {i}", new Vector3(x - 0.3f, 0.47f, 3.348f), new Vector3(0.012f, 0.7f, 0.01f), mBlack);
            C(PrimitiveType.Cube, look, $"Handle {i}", new Vector3(x - 0.05f, 0.7f, 3.335f), new Vector3(0.14f, 0.018f, 0.02f), mSteel);
        }
        C(PrimitiveType.Cube, look, "Backsplash", new Vector3(3.6f, 1.2f, 3.995f), new Vector3(4.2f, 0.6f, 0.01f), mTile);
        C(PrimitiveType.Cube, look, "Upper Cabinets", new Vector3(2.85f, 1.9f, 3.82f), new Vector3(2.7f, 0.75f, 0.36f), mCabinet);
        C(PrimitiveType.Cube, look, "Range Hood", new Vector3(3.45f, 1.62f, 3.78f), new Vector3(0.75f, 0.18f, 0.44f), mSteel);
        // sink
        C(PrimitiveType.Cube, look, "Sink Rim", new Vector3(4.6f, 0.902f, 3.65f), new Vector3(0.74f, 0.006f, 0.52f), mSteel);
        C(PrimitiveType.Cube, look, "Sink Basin", new Vector3(4.6f, 0.906f, 3.65f), new Vector3(0.64f, 0.004f, 0.42f), mJoint);
        C(PrimitiveType.Cylinder, look, "Faucet Post", new Vector3(4.6f, 1.06f, 3.95f), new Vector3(0.045f, 0.16f, 0.045f), mSteel);
        Rot(C(PrimitiveType.Cylinder, look, "Faucet Spout", new Vector3(4.6f, 1.2f, 3.84f), new Vector3(0.035f, 0.12f, 0.035f), mSteel), 90f, 0, 0);
        // cooktop
        C(PrimitiveType.Cube, look, "Cooktop", new Vector3(3.42f, 0.902f, 3.65f), new Vector3(0.62f, 0.006f, 0.5f), mGlass);
        foreach (var off in new[] { new Vector2(-0.15f, -0.12f), new Vector2(0.15f, -0.12f), new Vector2(-0.15f, 0.12f), new Vector2(0.15f, 0.12f) })
            C(PrimitiveType.Cylinder, look, "Burner", new Vector3(3.42f + off.x, 0.906f, 3.65f + off.y), new Vector3(0.17f, 0.002f, 0.17f), mJoint);
        // pendants
        foreach (var x in new[] { 2.7f, 4.3f })
        {
            C(PrimitiveType.Cylinder, look, "Pendant Cord", new Vector3(x, 2.17f, 3.45f), new Vector3(0.01f, 0.25f, 0.01f), mBlack);
            C(PrimitiveType.Cylinder, look, "Pendant Shade", new Vector3(x, 1.9f, 3.45f), new Vector3(0.26f, 0.06f, 0.26f), mBrass);
            C(PrimitiveType.Sphere, look, "Pendant Bulb", new Vector3(x, 1.83f, 3.45f), Vector3.one * 0.08f, mBulb);
        }
        // fridge
        C(PrimitiveType.Cube, look, "Fridge Body", new Vector3(5.6f, 0.95f, 2.2f), new Vector3(0.7f, 1.9f, 0.9f), mFridge);
        C(PrimitiveType.Cube, look, "Fridge Split", new Vector3(5.244f, 1.3f, 2.2f), new Vector3(0.01f, 0.012f, 0.88f), mJoint);
        C(PrimitiveType.Cube, look, "Fridge Handle Top", new Vector3(5.23f, 1.6f, 1.85f), new Vector3(0.025f, 0.45f, 0.03f), mSteel);
        C(PrimitiveType.Cube, look, "Fridge Handle Bottom", new Vector3(5.23f, 0.95f, 1.85f), new Vector3(0.025f, 0.45f, 0.03f), mSteel);
        // counter decor (away from the cup's spots)
        Plant(look, new Vector3(5.35f, 0.9f, 3.78f), 0.45f, mTerracotta, mLeaf, mLeafDark, 3);
        C(PrimitiveType.Cylinder, look, "Kettle", new Vector3(3.95f, 0.99f, 3.82f), new Vector3(0.16f, 0.09f, 0.16f), mSteel);
        C(PrimitiveType.Cube, look, "Cutting Board", new Vector3(1.75f, 0.91f, 3.85f), new Vector3(0.35f, 0.02f, 0.25f), mOak);

        // ---------- desk corner (north-west)
        C(PrimitiveType.Cube, look, "Desk Top", new Vector3(-4.2f, 0.73f, 3.55f), new Vector3(1.8f, 0.04f, 0.8f), mWalnut);
        foreach (var o in new[] { new Vector2(-0.85f, -0.35f), new Vector2(0.85f, -0.35f), new Vector2(-0.85f, 0.35f), new Vector2(0.85f, 0.35f) })
            C(PrimitiveType.Cube, look, "Desk Leg", new Vector3(-4.2f + o.x, 0.355f, 3.55f + o.y), new Vector3(0.04f, 0.71f, 0.04f), mBlack);
        C(PrimitiveType.Cube, look, "Monitor", new Vector3(-4.45f, 1.08f, 3.82f), new Vector3(0.72f, 0.42f, 0.03f), mBlack);
        C(PrimitiveType.Cube, look, "Monitor Screen", new Vector3(-4.45f, 1.08f, 3.803f), new Vector3(0.68f, 0.38f, 0.005f), mMonitor);
        C(PrimitiveType.Cube, look, "Monitor Stand", new Vector3(-4.45f, 0.82f, 3.86f), new Vector3(0.05f, 0.2f, 0.05f), mBlack);
        C(PrimitiveType.Cube, look, "Monitor Foot", new Vector3(-4.45f, 0.755f, 3.84f), new Vector3(0.24f, 0.01f, 0.16f), mBlack);
        C(PrimitiveType.Cube, look, "Keyboard", new Vector3(-4.45f, 0.757f, 3.5f), new Vector3(0.44f, 0.015f, 0.14f), mJoint);
        C(PrimitiveType.Cube, look, "Mouse", new Vector3(-4.05f, 0.757f, 3.5f), new Vector3(0.06f, 0.02f, 0.1f), mJoint);
        C(PrimitiveType.Cylinder, look, "Desk Lamp Base", new Vector3(-4.95f, 0.76f, 3.75f), new Vector3(0.14f, 0.01f, 0.14f), mBlack);
        Rot(C(PrimitiveType.Cylinder, look, "Desk Lamp Arm", new Vector3(-4.95f, 0.98f, 3.7f), new Vector3(0.02f, 0.22f, 0.02f), mBlack), -12f, 0, 0);
        Rot(C(PrimitiveType.Cylinder, look, "Desk Lamp Head", new Vector3(-4.95f, 1.2f, 3.6f), new Vector3(0.12f, 0.06f, 0.12f), mLampShade), 20f, 0, 0);
        C(PrimitiveType.Cube, look, "Notebook", new Vector3(-3.55f, 0.757f, 3.72f), new Vector3(0.22f, 0.015f, 0.3f), mPillow);
        // office chair (collider box stays where it was)
        C(PrimitiveType.Cube, look, "Chair Seat", new Vector3(-4.2f, 0.47f, 2.75f), new Vector3(0.5f, 0.07f, 0.48f), mGraphite);
        C(PrimitiveType.Cube, look, "Chair Back", new Vector3(-4.2f, 0.82f, 2.5f), new Vector3(0.46f, 0.55f, 0.05f), mGraphite);
        C(PrimitiveType.Cylinder, look, "Chair Post", new Vector3(-4.2f, 0.25f, 2.75f), new Vector3(0.05f, 0.2f, 0.05f), mSteel);
        for (int i = 0; i < 5; i++)
        {
            var leg = C(PrimitiveType.Cube, look, "Chair Foot", new Vector3(-4.2f, 0.04f, 2.75f), new Vector3(0.05f, 0.03f, 0.5f), mBlack);
            leg.transform.rotation = Quaternion.Euler(0, i * 72f, 0);
        }
        Plant(look, new Vector3(-5.6f, 0f, 3.65f), 1.0f, mTerracotta, mLeaf, mLeafDark, 7);

        // bookshelf + art on the sage accent wall
        Bookshelf(look, new Vector3(-5.82f, 0f, 0.9f), mWalnut, mBooks);
        Art(look, new Vector3(-5.985f, 1.5f, -1.0f), new Vector2(1.2f, 0.85f), true, mArt1, mWalnut);
        var art2 = Art(look, new Vector3(-3.6f, 1.55f, -3.985f), new Vector2(1.6f, 0.7f), false, mArt2, mWalnut);
        Layer(art2, PlayerOnly);

        // ---------- living area (south-west)
        C(PrimitiveType.Cube, look, "Rug", new Vector3(-3.4f, 0.006f, -2.3f), new Vector3(3.6f, 0.012f, 2.6f), mRug);
        Couch(look, new Vector3(-3.6f, 0f, -3.45f), mFabric, mCushion, mPillow, mBlack);
        // coffee table
        C(PrimitiveType.Cube, look, "Coffee Table Top", new Vector3(-3.6f, 0.43f, -2.0f), new Vector3(1.3f, 0.04f, 0.65f), mOak);
        C(PrimitiveType.Cube, look, "Coffee Table Shelf", new Vector3(-3.6f, 0.12f, -2.0f), new Vector3(1.2f, 0.025f, 0.55f), mOak);
        foreach (var o in new[] { new Vector2(-0.6f, -0.28f), new Vector2(0.6f, -0.28f), new Vector2(-0.6f, 0.28f), new Vector2(0.6f, 0.28f) })
            C(PrimitiveType.Cube, look, "Coffee Table Leg", new Vector3(-3.6f + o.x, 0.21f, -2.0f + o.y), new Vector3(0.04f, 0.42f, 0.04f), mBlack);
        C(PrimitiveType.Cube, look, "Magazine", new Vector3(-4.05f, 0.455f, -1.95f), new Vector3(0.24f, 0.01f, 0.3f), mArt1);
        C(PrimitiveType.Cube, look, "Books (shelf)", new Vector3(-3.3f, 0.165f, -2.0f), new Vector3(0.3f, 0.07f, 0.22f), mBooks);
        // floor lamp
        C(PrimitiveType.Cylinder, look, "Floor Lamp Base", new Vector3(-5.35f, 0.015f, -3.45f), new Vector3(0.3f, 0.015f, 0.3f), mBlack);
        C(PrimitiveType.Cylinder, look, "Floor Lamp Pole", new Vector3(-5.35f, 0.75f, -3.45f), new Vector3(0.025f, 0.75f, 0.025f), mBrass);
        C(PrimitiveType.Cylinder, look, "Floor Lamp Shade", new Vector3(-5.35f, 1.55f, -3.45f), new Vector3(0.42f, 0.16f, 0.42f), mLampShade);
        Plant(look, new Vector3(-5.6f, 0f, -1.9f), 1.2f, mTerracotta, mLeaf, mLeafDark, 9);
        // TV wall (east)
        C(PrimitiveType.Cube, look, "TV Console", new Vector3(5.78f, 0.25f, -1.75f), new Vector3(0.4f, 0.5f, 1.8f), mWalnut);
        C(PrimitiveType.Cube, look, "TV", new Vector3(5.965f, 1.3f, -1.75f), new Vector3(0.04f, 0.72f, 1.26f), mGlass);
        Plant(look, new Vector3(5.65f, 0f, -3.6f), 0.9f, mTerracotta, mLeaf, mLeafDark, 6);
        Plant(look, new Vector3(5.78f, 0.5f, -1.0f), 0.35f, mTerracotta, mLeaf, mLeafDark, 3);

        // hallway
        C(PrimitiveType.Cube, look, "Hall Runner", new Vector3(4.4f, 0.006f, -5.7f), new Vector3(1.1f, 0.012f, 2.2f), mRug);
        C(PrimitiveType.Cube, look, "Shoe Bench", new Vector3(5.95f, 0.22f, -5.6f), new Vector3(0.6f, 0.44f, 1.2f), mOak);

        // ================================================================ dining table (movable: carved obstacle)
        var table = new GameObject("Dining Table");
        table.transform.position = new Vector3(2.6f, 0f, -1.0f);
        C(PrimitiveType.Cylinder, table, "Top", new Vector3(2.6f, 0.75f, -1.0f), new Vector3(1.2f, 0.025f, 1.2f), mOak);
        C(PrimitiveType.Cylinder, table, "Pedestal", new Vector3(2.6f, 0.37f, -1.0f), new Vector3(0.12f, 0.37f, 0.12f), mBlack);
        C(PrimitiveType.Cylinder, table, "Base", new Vector3(2.6f, 0.02f, -1.0f), new Vector3(0.55f, 0.02f, 0.55f), mBlack);
        C(PrimitiveType.Cylinder, table, "Vase", new Vector3(2.6f, 0.86f, -0.62f), new Vector3(0.1f, 0.09f, 0.1f), mTerracotta);
        C(PrimitiveType.Sphere, table, "Flowers", new Vector3(2.6f, 1.0f, -0.62f), new Vector3(0.2f, 0.14f, 0.2f), mLeaf);
        var tcol = table.AddComponent<BoxCollider>(); tcol.center = new Vector3(0, 0.39f, 0); tcol.size = new Vector3(1.05f, 0.78f, 1.05f);
        table.AddComponent<Prop>();
        var obst = table.AddComponent<NavMeshObstacle>();
        obst.shape = NavMeshObstacleShape.Box; obst.center = new Vector3(0, 0.4f, 0); obst.size = new Vector3(1.2f, 0.8f, 1.2f);
        obst.carving = true; obst.carveOnlyStationary = false;
        MakeAnchor(table, "table", new Vector3(2.6f, 0.78f, -1.0f));

        // ================================================================ cup (a mug)
        var cupGo = new GameObject("Cup");
        var cup = cupGo.AddComponent<Cup>();
        var cupRb = cupGo.AddComponent<Rigidbody>(); cupRb.isKinematic = true; cupRb.useGravity = false;
        cupGo.transform.position = new Vector3(2.4f, 0.9f, 3.55f);
        var cupBody = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cupBody.name = "Body"; cupBody.transform.SetParent(cupGo.transform, false);
        cupBody.transform.localPosition = new Vector3(0, 0.05f, 0); cupBody.transform.localScale = new Vector3(0.09f, 0.05f, 0.09f);
        cupBody.GetComponent<Renderer>().sharedMaterial = mCup;
        cupBody.GetComponent<Collider>().isTrigger = true;
        var top = C(PrimitiveType.Cylinder, cupGo, "Top", Vector3.zero, new Vector3(0.078f, 0.002f, 0.078f), mCupClean);
        top.transform.localPosition = new Vector3(0, 0.094f, 0);
        foreach (var (p, s) in new[] { (new Vector3(0.062f, 0.075f, 0), new Vector3(0.03f, 0.012f, 0.018f)),
                                       (new Vector3(0.062f, 0.025f, 0), new Vector3(0.03f, 0.012f, 0.018f)),
                                       (new Vector3(0.074f, 0.05f, 0), new Vector3(0.012f, 0.058f, 0.018f)) })
            C(PrimitiveType.Cube, cupGo, "Handle", Vector3.zero, s, mCup).transform.localPosition = p;
        var marker = C(PrimitiveType.Sphere, cupGo, "Status Marker", Vector3.zero, Vector3.one * 0.07f, mMarkClean);
        marker.transform.localPosition = new Vector3(0, 0.45f, 0);
        cup.topRenderer = top.GetComponent<Renderer>(); cup.markerRenderer = marker.GetComponent<Renderer>(); cup.marker = marker.transform;
        cup.cleanTop = mCupClean; cup.dirtyTop = mCupDirty; cup.cleanMarker = mMarkClean; cup.dirtyMarker = mMarkDirty;

        // ================================================================ roommate robot
        var rm = new GameObject("Roommate (robot)");
        rm.transform.position = new Vector3(-0.5f, 0f, 0.5f);
        var agent = rm.AddComponent<NavMeshAgent>();
        agent.radius = 0.3f; agent.height = 1.8f; agent.speed = 1.8f; agent.angularSpeed = 720f; agent.acceleration = 10f;
        agent.stoppingDistance = 0.05f; agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        agent.enabled = false;
        var rb = rm.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
        var trig = rm.AddComponent<CapsuleCollider>(); trig.isTrigger = true; trig.center = new Vector3(0, 1.0f, 0); trig.radius = 0.24f; trig.height = 1.6f;

        // two legs (hip → thigh → knee → shin → ankle → foot); RobotRig walks them with the NavMesh agent
        L(C(PrimitiveType.Cube, rm, "Pelvis", Vector3.zero, new Vector3(0.36f, 0.12f, 0.22f), mGraphite), new Vector3(0, 0.84f, 0));
        var ring = L(C(PrimitiveType.Cylinder, rm, "Status Ring", Vector3.zero, new Vector3(0.5f, 0.014f, 0.42f), mRingIdle), new Vector3(0, 0.9f, 0));
        Transform hipL = null, hipR = null, kneeL = null, kneeR = null, ankleL = null, ankleR = null;
        foreach (var side in new[] { -1, 1 })
        {
            string s = side < 0 ? "L" : "R";
            var hipT = new GameObject($"Hip {s}").transform; hipT.SetParent(rm.transform, false); hipT.localPosition = new Vector3(side * 0.13f, 0.84f, 0);
            L(C(PrimitiveType.Sphere, hipT.gameObject, $"Hip Joint {s}", Vector3.zero, Vector3.one * 0.13f, mJoint), Vector3.zero);
            L(C(PrimitiveType.Cylinder, hipT.gameObject, $"Thigh {s}", Vector3.zero, new Vector3(0.11f, 0.2f, 0.11f), mShell), new Vector3(0, -0.2f, 0));
            var kneeT = new GameObject($"Knee {s}").transform; kneeT.SetParent(hipT, false); kneeT.localPosition = new Vector3(0, -0.4f, 0);
            L(C(PrimitiveType.Sphere, kneeT.gameObject, $"Knee Joint {s}", Vector3.zero, Vector3.one * 0.1f, mJoint), Vector3.zero);
            L(C(PrimitiveType.Cylinder, kneeT.gameObject, $"Shin {s}", Vector3.zero, new Vector3(0.09f, 0.2f, 0.09f), mShell), new Vector3(0, -0.2f, 0));
            var ankleT = new GameObject($"Ankle {s}").transform; ankleT.SetParent(kneeT, false); ankleT.localPosition = new Vector3(0, -0.4f, 0);
            L(C(PrimitiveType.Sphere, ankleT.gameObject, $"Ankle Joint {s}", Vector3.zero, Vector3.one * 0.075f, mJoint), Vector3.zero);
            L(C(PrimitiveType.Cube, ankleT.gameObject, $"Foot {s}", Vector3.zero, new Vector3(0.12f, 0.06f, 0.25f), mGraphite), new Vector3(0, -0.045f, 0.05f));
            L(C(PrimitiveType.Cube, ankleT.gameObject, $"Sole {s}", Vector3.zero, new Vector3(0.125f, 0.015f, 0.255f), mRubber), new Vector3(0, -0.07f, 0.05f));
            if (side < 0) { hipL = hipT; kneeL = kneeT; ankleL = ankleT; } else { hipR = hipT; kneeR = kneeT; ankleR = ankleT; }
        }
        // torso
        L(C(PrimitiveType.Capsule, rm, "Torso Shell", Vector3.zero, new Vector3(0.5f, 0.34f, 0.38f), mShell), new Vector3(0, 1.1f, 0));
        L(C(PrimitiveType.Cube, rm, "Chest Panel", Vector3.zero, new Vector3(0.24f, 0.16f, 0.02f), mFace), new Vector3(0, 1.14f, 0.185f));
        var chestLight = L(C(PrimitiveType.Cube, rm, "Chest Light", Vector3.zero, new Vector3(0.16f, 0.018f, 0.01f), mRingIdle), new Vector3(0, 1.1f, 0.197f));
        L(C(PrimitiveType.Cylinder, rm, "Neck", Vector3.zero, new Vector3(0.08f, 0.06f, 0.08f), mJoint), new Vector3(0, 1.45f, 0));
        // head with screen face
        var head = new GameObject("Head").transform; head.SetParent(rm.transform, false); head.localPosition = new Vector3(0, 1.62f, 0);
        L(C(PrimitiveType.Sphere, head.gameObject, "Head Shell", Vector3.zero, new Vector3(0.36f, 0.27f, 0.32f), mShell), Vector3.zero);
        L(C(PrimitiveType.Cube, head.gameObject, "Face Screen", Vector3.zero, new Vector3(0.26f, 0.13f, 0.03f), mFace), new Vector3(0, 0, 0.145f));
        var eyeL = L(C(PrimitiveType.Sphere, head.gameObject, "Eye L", Vector3.zero, new Vector3(0.04f, 0.05f, 0.01f), mEye), new Vector3(-0.055f, 0.005f, 0.162f));
        var eyeR = L(C(PrimitiveType.Sphere, head.gameObject, "Eye R", Vector3.zero, new Vector3(0.04f, 0.05f, 0.01f), mEye), new Vector3(0.055f, 0.005f, 0.162f));
        L(C(PrimitiveType.Cylinder, head.gameObject, "Antenna", Vector3.zero, new Vector3(0.012f, 0.06f, 0.012f), mJoint), new Vector3(0.08f, 0.17f, -0.02f));
        var antTip = L(C(PrimitiveType.Sphere, head.gameObject, "Antenna Tip", Vector3.zero, Vector3.one * 0.035f, mRingIdle), new Vector3(0.08f, 0.24f, -0.02f));
        L(C(PrimitiveType.Cylinder, head.gameObject, "Ear L", Vector3.zero, new Vector3(0.08f, 0.02f, 0.08f), mGraphite), new Vector3(-0.18f, 0, 0)).transform.localRotation = Quaternion.Euler(0, 0, 90);
        L(C(PrimitiveType.Cylinder, head.gameObject, "Ear R", Vector3.zero, new Vector3(0.08f, 0.02f, 0.08f), mGraphite), new Vector3(0.18f, 0, 0)).transform.localRotation = Quaternion.Euler(0, 0, 90);

        // right arm (the working arm): shoulder → upper arm → elbow → telescoping forearm → gripper
        var shoulder = new GameObject("Right Shoulder").transform; shoulder.SetParent(rm.transform, false); shoulder.localPosition = new Vector3(0.29f, 1.3f, 0.02f);
        L(C(PrimitiveType.Sphere, rm, "Right Shoulder Joint", Vector3.zero, Vector3.one * 0.13f, mJoint), shoulder.localPosition);
        var upper = C(PrimitiveType.Cylinder, rm, "Right Upper Arm", Vector3.zero, new Vector3(0.075f, 0.24f, 0.075f), mShell).transform;
        var sleeve = C(PrimitiveType.Cylinder, rm, "Right Forearm", Vector3.zero, new Vector3(0.07f, 0.24f, 0.07f), mShell).transform;
        var rod = C(PrimitiveType.Cylinder, rm, "Right Forearm Rod", Vector3.zero, new Vector3(0.035f, 0.24f, 0.035f), mSteel).transform;
        var elbow = C(PrimitiveType.Sphere, rm, "Right Elbow", Vector3.zero, Vector3.one * 0.09f, mJoint).transform;
        var hand = new GameObject("Right Hand (attach point)").transform; hand.SetParent(rm.transform, false); hand.localPosition = new Vector3(0.32f, 0.8f, 0.2f);
        L(C(PrimitiveType.Sphere, hand.gameObject, "Wrist", Vector3.zero, Vector3.one * 0.07f, mJoint), Vector3.zero);
        L(C(PrimitiveType.Cube, hand.gameObject, "Palm", Vector3.zero, new Vector3(0.12f, 0.03f, 0.06f), mGraphite), new Vector3(0, -0.03f, 0.02f));
        var fA = L(C(PrimitiveType.Cube, hand.gameObject, "Finger A", Vector3.zero, new Vector3(0.015f, 0.075f, 0.03f), mGraphite), new Vector3(-0.055f, -0.075f, 0.04f));
        var fB = L(C(PrimitiveType.Cube, hand.gameObject, "Finger B", Vector3.zero, new Vector3(0.015f, 0.075f, 0.03f), mGraphite), new Vector3(0.055f, -0.075f, 0.04f));
        // dummy for the old stretch-arm field
        var armStub = new GameObject("Arm (unused)").transform; armStub.SetParent(rm.transform, false);

        // left arm (idle, same solver)
        var lShoulder = new GameObject("Left Shoulder").transform; lShoulder.SetParent(rm.transform, false); lShoulder.localPosition = new Vector3(-0.29f, 1.3f, 0.02f);
        L(C(PrimitiveType.Sphere, rm, "Left Shoulder Joint", Vector3.zero, Vector3.one * 0.13f, mJoint), lShoulder.localPosition);
        var lUpper = C(PrimitiveType.Cylinder, rm, "Left Upper Arm", Vector3.zero, new Vector3(0.075f, 0.24f, 0.075f), mShell).transform;
        var lSleeve = C(PrimitiveType.Cylinder, rm, "Left Forearm", Vector3.zero, new Vector3(0.07f, 0.24f, 0.07f), mShell).transform;
        var lRod = C(PrimitiveType.Cylinder, rm, "Left Forearm Rod", Vector3.zero, new Vector3(0.035f, 0.24f, 0.035f), mSteel).transform;
        var lElbow = C(PrimitiveType.Sphere, rm, "Left Elbow", Vector3.zero, Vector3.one * 0.09f, mJoint).transform;
        var lHand = new GameObject("Left Hand").transform; lHand.SetParent(rm.transform, false);
        L(C(PrimitiveType.Sphere, lHand.gameObject, "Wrist", Vector3.zero, Vector3.one * 0.07f, mJoint), Vector3.zero);
        L(C(PrimitiveType.Cube, lHand.gameObject, "Palm", Vector3.zero, new Vector3(0.12f, 0.03f, 0.06f), mGraphite), new Vector3(0, -0.03f, 0.02f));

        var body = rm.AddComponent<RoommateBody>();
        body.agent = agent; body.shoulder = shoulder; body.arm = armStub; body.hand = hand;
        body.upperArm = upper; body.foreArmSleeve = sleeve; body.foreArmRod = rod; body.elbow = elbow;
        var rig = rm.AddComponent<RobotRig>();
        rig.body = body; rig.head = head; rig.eyeL = eyeL.transform; rig.eyeR = eyeR.transform;
        rig.hipL = hipL; rig.hipR = hipR; rig.kneeL = kneeL; rig.kneeR = kneeR; rig.ankleL = ankleL; rig.ankleR = ankleR;
        rig.leftShoulder = lShoulder; rig.leftUpper = lUpper; rig.leftSleeve = lSleeve; rig.leftRod = lRod; rig.leftElbow = lElbow; rig.leftHand = lHand;
        rig.fingerA = fA.transform; rig.fingerB = fB.transform;
        rig.statusLights = new[] { ring.GetComponent<Renderer>(), chestLight.GetComponent<Renderer>(), antTip.GetComponent<Renderer>() };
        rig.idleMat = mRingIdle; rig.carryMat = mRingCarry; rig.washMat = mRingWash; rig.failMat = mRingFail; rig.doneMat = mRingDone;
        var smart = rm.AddComponent<StateDrivenBrain>(); smart.body = body; smart.cup = cup; smart.enabled = false;
        var scripted = rm.AddComponent<ScriptedBrain>(); scripted.body = body; scripted.cup = cup; scripted.enabled = false;
        var rmStart = new GameObject("Roommate Start").transform; rmStart.position = new Vector3(-0.5f, 0, 0.5f);

        // ================================================================ you
        var player = new GameObject("You (Player)");
        player.transform.SetPositionAndRotation(new Vector3(-1.8f, 0f, -1.4f), Quaternion.Euler(0, 55f, 0));
        var cc = player.AddComponent<CharacterController>(); cc.height = 1.8f; cc.radius = 0.3f; cc.center = new Vector3(0, 0.9f, 0);
        // a simple person made of primitives, same height as the 1.8 m CharacterController.
        // Ignore Raycast layer (2): hidden from your own camera, visible in the overhead view.
        PlayerPart(player, PrimitiveType.Capsule, "Torso", new Vector3(0, 1.17f, 0), new Vector3(0.40f, 0.34f, 0.24f), mPlayerShirt);
        PlayerPart(player, PrimitiveType.Capsule, "Arm L", new Vector3(-0.26f, 1.12f, 0), new Vector3(0.11f, 0.30f, 0.11f), mPlayerShirt);
        PlayerPart(player, PrimitiveType.Capsule, "Arm R", new Vector3(0.26f, 1.12f, 0), new Vector3(0.11f, 0.30f, 0.11f), mPlayerShirt);
        PlayerPart(player, PrimitiveType.Capsule, "Leg L", new Vector3(-0.1f, 0.42f, 0), new Vector3(0.14f, 0.42f, 0.14f), mPlayerPants);
        PlayerPart(player, PrimitiveType.Capsule, "Leg R", new Vector3(0.1f, 0.42f, 0), new Vector3(0.14f, 0.42f, 0.14f), mPlayerPants);
        PlayerPart(player, PrimitiveType.Sphere, "Head", new Vector3(0, 1.66f, 0), Vector3.one * 0.24f, mPlayer);
        PlayerPart(player, PrimitiveType.Sphere, "Hair", new Vector3(0, 1.71f, -0.02f), new Vector3(0.25f, 0.17f, 0.25f), mPlayerHair);
        PlayerPart(player, PrimitiveType.Sphere, "Nose", new Vector3(0, 1.66f, 0.12f), Vector3.one * 0.05f, mPlayer); // shows which way you face
        var camGo = new GameObject("Your Eyes (Camera)"); camGo.tag = "MainCamera";
        camGo.transform.SetParent(player.transform, false); camGo.transform.localPosition = new Vector3(0, 1.62f, 0);
        camGo.transform.localRotation = Quaternion.Euler(10f, 0, 0);
        var pcam = camGo.AddComponent<Camera>(); pcam.fieldOfView = 70f; pcam.nearClipPlane = 0.05f;
        pcam.cullingMask = ~(1 << 2); pcam.clearFlags = CameraClearFlags.SolidColor; pcam.backgroundColor = Hex("#0b0f17");
        pcam.allowMSAA = true; pcam.allowHDR = true;
        camGo.AddComponent<AudioListener>();
        var pc = player.AddComponent<PlayerController>(); pc.cam = camGo.transform;
        var perc = player.AddComponent<PlayerPerception>(); perc.cam = pcam; perc.cup = cup;
        var home = new GameObject("Player Home Spot").transform; home.SetPositionAndRotation(new Vector3(-1.8f, 0f, -1.4f), Quaternion.Euler(0, 55f, 0));
        var hall = new GameObject("Hallway Spot").transform; hall.SetPositionAndRotation(new Vector3(4.4f, 0f, -6.2f), Quaternion.Euler(0, 0, 0));

        // ================================================================ observer / presenter camera (cut-away)
        var oc = new GameObject("Observer Camera").AddComponent<Camera>();
        oc.transform.position = new Vector3(0f, 11.8f, -9.0f);
        oc.transform.LookAt(new Vector3(0f, 0f, -0.4f));
        oc.fieldOfView = 50f; oc.clearFlags = CameraClearFlags.SolidColor; oc.backgroundColor = Hex("#0b0f17");
        oc.cullingMask = ~(1 << PlayerOnly);
        oc.allowMSAA = true; oc.allowHDR = true;
        oc.enabled = false;

        // ================================================================ controller
        var ctl = new GameObject("Demo Controller");
        ctl.AddComponent<RenderQuality>();
        ctl.AddComponent<WorldState>();
        var dc = ctl.AddComponent<DemoController>();
        dc.surface = surface; dc.body = body; dc.stateDriven = smart; dc.scripted = scripted; dc.cup = cup;
        dc.table = table.transform; dc.roommateStart = rmStart; dc.player = pc; dc.playerHome = home; dc.hallway = hall;
        dc.playerCam = pcam; dc.observerCam = oc;
        var eval = ctl.AddComponent<EvalRunner>();
        var hud = ctl.AddComponent<DemoHUD>(); hud.dc = dc; hud.eval = eval;
        ctl.AddComponent<DemoCapture>();
        // language layer (merged from Look at That)
        var console = ctl.AddComponent<RoommateConsole>(); console.dc = dc; console.hud = hud;
        var cmdEval = ctl.AddComponent<CommandEvalRunner>(); cmdEval.console = console;
        hud.commandEval = cmdEval;

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("[Digital Roommate] Demo scene built at " + ScenePath + " — press Play.");
    }

    [MenuItem("Digital Roommate/Open Eval Results Folder", priority = 20)]
    static void OpenResults()
    {
        var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "EvalResults"));
        Directory.CreateDirectory(dir);
        EditorUtility.RevealInFinder(dir);
    }

    // ================================================================ furniture helpers
    static void Couch(GameObject parent, Vector3 c, Material frame, Material cushion, Material pillow, Material legs)
    {
        C(PrimitiveType.Cube, parent, "Couch Base", c + new Vector3(0, 0.2f, 0.02f), new Vector3(2.8f, 0.24f, 0.9f), frame);
        C(PrimitiveType.Cube, parent, "Couch Back", c + new Vector3(0, 0.6f, -0.38f), new Vector3(2.8f, 0.6f, 0.2f), frame);
        C(PrimitiveType.Cube, parent, "Couch Arm L", c + new Vector3(-1.32f, 0.42f, 0.02f), new Vector3(0.18f, 0.36f, 0.9f), frame);
        C(PrimitiveType.Cube, parent, "Couch Arm R", c + new Vector3(1.32f, 0.42f, 0.02f), new Vector3(0.18f, 0.36f, 0.9f), frame);
        for (int i = 0; i < 3; i++)
        {
            float x = -0.82f + i * 0.82f;
            C(PrimitiveType.Cube, parent, "Seat Cushion", c + new Vector3(x, 0.38f, 0.08f), new Vector3(0.8f, 0.13f, 0.7f), frame);
            Rot(C(PrimitiveType.Cube, parent, "Back Cushion", c + new Vector3(x, 0.66f, -0.22f), new Vector3(0.78f, 0.42f, 0.14f), frame), -10f, 0, 0);
        }
        Rot(C(PrimitiveType.Cube, parent, "Pillow 1", c + new Vector3(-1.0f, 0.6f, -0.08f), new Vector3(0.4f, 0.36f, 0.12f), pillow), -12f, 12f, 4f);
        Rot(C(PrimitiveType.Cube, parent, "Pillow 2", c + new Vector3(0.98f, 0.6f, -0.08f), new Vector3(0.4f, 0.36f, 0.12f), cushion), -12f, -10f, -4f);
        Rot(C(PrimitiveType.Cube, parent, "Throw", c + new Vector3(0.55f, 0.46f, 0.15f), new Vector3(0.5f, 0.02f, 0.6f), cushion), 0, 8f, 0);
        foreach (var o in new[] { new Vector2(-1.3f, -0.38f), new Vector2(1.3f, -0.38f), new Vector2(-1.3f, 0.42f), new Vector2(1.3f, 0.42f) })
            C(PrimitiveType.Cylinder, parent, "Couch Leg", c + new Vector3(o.x, 0.04f, o.y), new Vector3(0.05f, 0.04f, 0.05f), legs);
    }

    static void Bookshelf(GameObject parent, Vector3 p, Material wood, Material books)
    {
        var g = new GameObject("Bookshelf"); g.transform.SetParent(parent.transform, false); g.transform.position = p;
        C(PrimitiveType.Cube, g, "Side A", p + new Vector3(0, 0.9f, -0.6f), new Vector3(0.34f, 1.8f, 0.03f), wood);
        C(PrimitiveType.Cube, g, "Side B", p + new Vector3(0, 0.9f, 0.6f), new Vector3(0.34f, 1.8f, 0.03f), wood);
        C(PrimitiveType.Cube, g, "Back", p + new Vector3(-0.16f, 0.9f, 0), new Vector3(0.02f, 1.8f, 1.2f), wood);
        for (int i = 0; i < 5; i++)
        {
            float y = 0.04f + i * 0.43f;
            C(PrimitiveType.Cube, g, "Shelf", p + new Vector3(0, y, 0), new Vector3(0.34f, 0.025f, 1.2f), wood);
            if (i < 4)
            {
                float len = 0.75f + (i % 2) * 0.25f;
                C(PrimitiveType.Cube, g, "Books", p + new Vector3(0.01f, y + 0.16f, -0.58f + len / 2 + 0.02f), new Vector3(0.26f, 0.3f, len), books);
            }
        }
    }

    static GameObject Art(GameObject parent, Vector3 p, Vector2 size, bool onWestWall, Material art, Material frame)
    {
        var g = new GameObject("Wall Art"); g.transform.SetParent(parent.transform, false); g.transform.position = p;
        var fs = onWestWall ? new Vector3(0.03f, size.y + 0.08f, size.x + 0.08f) : new Vector3(size.x + 0.08f, size.y + 0.08f, 0.03f);
        var asz = onWestWall ? new Vector3(0.01f, size.y, size.x) : new Vector3(size.x, size.y, 0.01f);
        var aoff = onWestWall ? new Vector3(0.02f, 0, 0) : new Vector3(0, 0, 0.02f);
        C(PrimitiveType.Cube, g, "Frame", p, fs, frame);
        var a = C(PrimitiveType.Cube, g, "Canvas", p + aoff, asz, art);
        if (!onWestWall) a.transform.rotation = Quaternion.Euler(0, 180f, 0);
        return g;
    }

    static void Window(GameObject parent, Vector3 p, Vector2 size, bool onEastWall, Material glass, Material trim)
    {
        var g = new GameObject("Window"); g.transform.SetParent(parent.transform, false); g.transform.position = p;
        Vector3 S(float a, float b, float d) => onEastWall ? new Vector3(d, b, a) : new Vector3(a, b, d);
        Vector3 O(float a, float b) => onEastWall ? new Vector3(0, b, a) : new Vector3(a, b, 0);
        var gl = C(PrimitiveType.Cube, g, "Glass (sky)", p, S(size.x, size.y, 0.01f), glass);
        gl.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        if (onEastWall) gl.transform.rotation = Quaternion.Euler(0, 90f, 0);
        if (onEastWall) gl.transform.localScale = new Vector3(size.x, size.y, 0.01f);
        float f = 0.07f;
        C(PrimitiveType.Cube, g, "Frame Top", p + O(0, size.y / 2), S(size.x + f, f, 0.06f), trim);
        C(PrimitiveType.Cube, g, "Frame Bottom", p + O(0, -size.y / 2), S(size.x + f * 2, f, 0.12f), trim);
        C(PrimitiveType.Cube, g, "Frame L", p + O(-size.x / 2, 0), S(f, size.y, 0.06f), trim);
        C(PrimitiveType.Cube, g, "Frame R", p + O(size.x / 2, 0), S(f, size.y, 0.06f), trim);
        C(PrimitiveType.Cube, g, "Mullion", p, S(0.035f, size.y, 0.04f), trim);
        C(PrimitiveType.Cube, g, "Transom", p + O(0, size.y * 0.18f), S(size.x, 0.03f, 0.04f), trim);
    }

    static void Plant(GameObject parent, Vector3 p, float height, Material pot, Material leaf, Material leafDark, int leaves)
    {
        var g = new GameObject("Plant"); g.transform.SetParent(parent.transform, false); g.transform.position = p;
        float potH = Mathf.Max(0.12f, height * 0.28f), potR = Mathf.Max(0.12f, height * 0.26f);
        C(PrimitiveType.Cylinder, g, "Pot", p + Vector3.up * potH / 2, new Vector3(potR, potH / 2, potR), pot);
        var rng = new Random((int)(p.x * 100 + p.z * 37));
        for (int i = 0; i < leaves; i++)
        {
            float a = (float)(i * 2.4 + rng.NextDouble());
            float r = (float)rng.NextDouble() * potR * 0.6f;
            float y = potH + (height - potH) * (0.35f + 0.6f * (float)rng.NextDouble());
            float s = height * (0.22f + 0.12f * (float)rng.NextDouble());
            var lf = C(PrimitiveType.Sphere, g, "Leaf", p + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r), new Vector3(s, s * 0.45f, s * 0.75f), i % 2 == 0 ? leaf : leafDark);
            lf.transform.rotation = Quaternion.Euler((float)rng.NextDouble() * 50 - 25, a * Mathf.Rad2Deg, (float)rng.NextDouble() * 40 - 20);
        }
    }

    static void PlayerOnlyWall(GameObject env, string name, Vector3 pos, Vector3 size, Material m, Material stub)
    {
        Layer(Box(env, name, pos, size, m), PlayerOnly);
        // low stub so the cut-away overhead view still shows where the wall is
        var s = C(PrimitiveType.Cube, env, name + " (stub)", new Vector3(pos.x, 0.15f, pos.z), new Vector3(size.x, 0.3f, size.z), stub);
        s.layer = 0;
    }

    static void PointLight(string name, Vector3 p, string hex, float intensity, float range, bool shadows)
    {
        var l = new GameObject(name).AddComponent<Light>();
        l.type = LightType.Point; l.color = Hex(hex); l.intensity = intensity; l.range = range;
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None; l.renderMode = LightRenderMode.ForcePixel;
        l.transform.position = p;
    }

    // ================================================================ procedural textures
    static Texture2D Tex(string name, int size, Func<float, float, Color> f)
    {
        string path = $"{TexDir}/{name}.png";
        var t = new Texture2D(size, size, TextureFormat.RGB24, false);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = f((x + 0.5f) / size, (y + 0.5f) / size);
        t.SetPixels(px); t.Apply();
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.wrapMode = TextureWrapMode.Repeat; imp.mipmapEnabled = true; imp.anisoLevel = 8; imp.sRGBTexture = true;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static float Fbm(float x, float y, int oct = 4)
    {
        float s = 0, a = 0.5f, f = 1;
        for (int i = 0; i < oct; i++) { s += a * Mathf.PerlinNoise(x * f + 17.3f * i, y * f + 9.1f * i); a *= 0.5f; f *= 2f; }
        return s / 0.9375f;
    }

    static Color Noise(float u, float v, Color c, float amt, float freq) => c * (1f - amt + 2f * amt * Fbm(u * freq, v * freq));

    static Color Grain(float u, float v, Color c, float amt)
    {
        float g = Mathf.Sin((u * 3f + Fbm(u * 4f, v * 30f) * 2.5f) * 40f) * 0.5f + 0.5f;
        return c * (1f - amt + amt * g) * (0.92f + 0.16f * Fbm(u * 8f, v * 8f));
    }

    static Color OakPlanks(float u, float v)
    {
        const int rows = 5;                           // 1 m tile → 20 cm planks
        int row = Mathf.FloorToInt(v * rows);
        float rv = v * rows - row;
        var r = new Random(row * 7919 + 13);
        float offset = (float)r.NextDouble();
        float uu = u + offset; float seg = Mathf.Floor(uu * 1.0f); float fu = uu - seg;
        var r2 = new Random(row * 31 + (int)seg * 101);
        float tone = 0.93f + 0.12f * (float)r2.NextDouble();
        var baseC = Color.Lerp(Hex("#a9805a"), Hex("#b98f63"), (float)r2.NextDouble()) * tone;
        float grain = Mathf.Sin((fu * 6f + Fbm(fu * 3f + seg, rv * 2f + row) * 3f) * 30f) * 0.5f + 0.5f;
        var c = baseC * (0.94f + 0.06f * grain) * (0.94f + 0.12f * Fbm(u * 30f, v * 6f));
        float edge = Mathf.Min(rv, 1f - rv) * 0.2f * 1024f / rows;  // px to long edge
        float seam = Mathf.Min(fu, 1f - fu) * 1024f;
        if (edge < 1.2f || seam < 1.5f) c *= 0.55f;
        return c;
    }

    static Color SubwayTile(float u, float v)
    {
        const int rowsN = 8, cols = 4;
        int row = Mathf.FloorToInt(v * rowsN);
        float uu = u * cols + (row % 2) * 0.5f;
        float fu = uu - Mathf.Floor(uu), fv = v * rowsN - row;
        bool grout = fu < 0.025f || fu > 0.975f || fv < 0.05f || fv > 0.95f;
        if (grout) return Hex("#b9b6ae");
        float bevel = Mathf.Min(Mathf.Min(fu, 1 - fu) * 2f, Mathf.Min(fv, 1 - fv)) * 6f;
        return Hex("#f2f2ee") * (0.9f + 0.1f * Mathf.Clamp01(bevel)) * (0.97f + 0.06f * Fbm(u * 20, v * 20));
    }

    static Color HallTile(float u, float v)
    {
        int cx = Mathf.FloorToInt(u * 2), cy = Mathf.FloorToInt(v * 2);
        float fu = u * 2 - cx, fv = v * 2 - cy;
        if (fu < 0.01f || fv < 0.01f) return Hex("#3b3d41");
        var c = ((cx + cy) % 2 == 0) ? Hex("#cfcac1") : Hex("#3f4a55");
        return c * (0.93f + 0.1f * Fbm(u * 12, v * 12));
    }

    static Color Weave(float u, float v, Color c)
    {
        float w = (Mathf.Sin(u * 512f * 1.4f) * Mathf.Sin(v * 512f * 1.4f)) * 0.5f + 0.5f;
        return c * (0.88f + 0.1f * w) * (0.92f + 0.14f * Fbm(u * 10, v * 10));
    }

    static Color Rug(float u, float v)
    {
        var cream = Hex("#e8dcc6"); var rust = Hex("#b5573a"); var navy = Hex("#2c3e57"); var mustard = Hex("#d4a24a");
        float bx = Mathf.Min(u, 1 - u), by = Mathf.Min(v, 1 - v), b = Mathf.Min(bx, by);
        Color c;
        if (b < 0.04f) c = navy;
        else if (b < 0.06f) c = cream;
        else if (b < 0.075f) c = rust;
        else
        {
            float du = Mathf.Abs((u * 6f) % 1f - 0.5f), dv = Mathf.Abs((v * 4f) % 1f - 0.5f);
            float d = du + dv;
            c = d < 0.18f ? rust : d < 0.24f ? mustard : d < 0.3f ? navy : cream;
        }
        return c * (0.88f + 0.14f * Fbm(u * 60, v * 60, 2));
    }

    static Color Marble(float u, float v)
    {
        float n = Fbm(u * 3f, v * 3f, 5);
        float vein = Mathf.Abs(Mathf.Sin((u * 4f + v * 2f + n * 4f) * Mathf.PI));
        vein = Mathf.Pow(1f - vein, 18f);
        return Color.Lerp(Hex("#f1efea"), Hex("#8c8a86"), vein * 0.6f) * (0.97f + 0.05f * Fbm(u * 40, v * 40));
    }

    static Color Sky(float u, float v)
    {
        v = 1f - v; // cube front face is sampled upside-down
        var c = Color.Lerp(Hex("#f6d7b0"), Hex("#7fb2e5"), Mathf.SmoothStep(0.15f, 0.95f, v));
        float cloud = Mathf.Clamp01((Fbm(u * 3f, v * 6f) - 0.55f) * 4f) * Mathf.SmoothStep(0.3f, 0.8f, v);
        c = Color.Lerp(c, Color.white, cloud * 0.7f);
        // distant skyline
        float bx = Mathf.Floor(u * 22f); var r = new Random((int)bx * 13 + 5);
        float bh = 0.12f + 0.22f * (float)r.NextDouble();
        if (v < bh) c = Color.Lerp(Hex("#6b7a8f"), Hex("#8696aa"), (float)r.NextDouble()) * (((u * 22f * 6f) % 1f < 0.3f && (v * 40f) % 1f < 0.4f) ? 1.25f : 1f);
        return c;
    }

    static Color ArtSun(float u, float v)
    {
        var bg = Hex("#efe4d0");
        float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.62f, 0.58f));
        if (d < 0.22f) return Hex("#d9774a");
        if (v < 0.32f + 0.05f * Mathf.Sin(u * 7f)) return Hex("#2f4858");
        if (v < 0.4f + 0.04f * Mathf.Sin(u * 5f + 1f)) return Hex("#8fa58f");
        return bg * (0.95f + 0.07f * Fbm(u * 30, v * 30));
    }

    static Color ArtWaves(float u, float v)
    {
        var cols = new[] { Hex("#2f4858"), Hex("#38bdf8"), Hex("#e8dcc6"), Hex("#d4a24a"), Hex("#b5573a") };
        float w = v * 5f + Mathf.Sin(u * 9f) * 0.35f + Mathf.Sin(u * 3.1f + 2f) * 0.25f;
        return cols[Mathf.Clamp(Mathf.FloorToInt(w), 0, 4)] * (0.95f + 0.07f * Fbm(u * 30, v * 30));
    }

    static Color Books(float u, float v)
    {
        var pal = new[] { Hex("#b5573a"), Hex("#2f4858"), Hex("#d4a24a"), Hex("#4f6684"), Hex("#8fa58f"), Hex("#e8dcc6"), Hex("#5a3d29") };
        float x = u * 28f; int i = Mathf.FloorToInt(x); var r = new Random(i * 97 + 3);
        float hgt = 0.7f + 0.3f * (float)r.NextDouble();
        if (v > hgt) return Hex("#3a2a1e");
        var c = pal[r.Next(pal.Length)];
        float fx = x - i;
        if (fx < 0.06f) c *= 0.6f;
        if (Mathf.Abs(v - hgt * 0.8f) < 0.015f) c = Color.Lerp(c, Hex("#e8d9a8"), 0.7f);
        return c;
    }

    static Color CodeScreen(float u, float v)
    {
        v = 1f - v;
        var bg = Hex("#0d1622");
        int line = Mathf.FloorToInt((1 - v) * 22f); float fv = (1 - v) * 22f - line;
        if (fv < 0.25f || fv > 0.7f) return bg;
        var r = new Random(line * 17 + 1);
        float indent = 0.06f + 0.05f * r.Next(4), len = indent + 0.15f + 0.55f * (float)r.NextDouble();
        if (u < indent || u > len) return bg;
        var pal = new[] { Hex("#38bdf8"), Hex("#f5a65b"), Hex("#c9d4df"), Hex("#7ee787") };
        int tok = Mathf.FloorToInt(u * 14f); var r2 = new Random(line * 31 + tok);
        return pal[r2.Next(pal.Length)] * 0.9f;
    }

    // ================================================================ basic helpers
    static Color Hex(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }

    static Material Mat(string name, string hex, float gloss = 0.15f, float metal = 0f, Texture2D tex = null, Vector2? tiling = null,
                        float emissive = 0f, Texture2D emissiveTex = null)
    {
        string path = $"{MatDir}/{name}.mat";
        AssetDatabase.DeleteAsset(path);
        var m = new Material(Shader.Find("Standard")) { color = Hex(hex) };
        m.SetFloat("_Glossiness", gloss);
        m.SetFloat("_Metallic", metal);
        if (tex) { m.mainTexture = tex; if (tiling.HasValue) m.mainTextureScale = tiling.Value; }
        if (emissive > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Hex(hex) * emissive);
            if (emissiveTex) m.SetTexture("_EmissionMap", emissiveTex);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static GameObject Box(GameObject parent, string name, Vector3 pos, Vector3 size, Material m, bool prop = true)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name; g.transform.SetParent(parent.transform, false);
        g.transform.position = pos; g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = m;
        if (prop)
        {
            g.AddComponent<Prop>();
            var mod = g.AddComponent<NavMeshModifier>();
            mod.overrideArea = true; mod.area = 1; // Not Walkable: the robot walks around furniture, never over it
        }
        g.isStatic = true;
        return g;
    }

    static GameObject Hidden(GameObject g) { g.GetComponent<Renderer>().enabled = false; return g; }

    static GameObject Layer(GameObject g, int layer)
    {
        foreach (var tr in g.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = layer;
        return g;
    }

    /// Cosmetic primitive (collider removed). pos is world-space.
    static GameObject C(PrimitiveType type, GameObject parent, string name, Vector3 pos, Vector3 scale, Material m)
    {
        var g = GameObject.CreatePrimitive(type);
        g.name = name; g.transform.SetParent(parent.transform, false);
        g.transform.position = pos; g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = m;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        return g;
    }

    static Anchor MakeAnchor(GameObject parent, string id, Vector3 placeWorld)
    {
        var go = new GameObject($"Anchor: {id}");
        go.transform.SetParent(parent.transform, false);
        go.transform.position = placeWorld;
        var a = go.AddComponent<Anchor>(); a.id = id; a.place = go.transform;
        return a;
    }

    static GameObject L(GameObject g, Vector3 localPos) { g.transform.localPosition = localPos; return g; }

    static void PlayerPart(GameObject player, PrimitiveType type, string name, Vector3 localPos, Vector3 scale, Material m)
    {
        var g = L(C(type, player, name, Vector3.zero, scale, m), localPos);
        g.layer = 2;
    }

    /// App icon: the robot's cyan status ring around an orange cup, on the scene's dark background.
    static Texture2D AppIcon()
    {
        Color bg = Hex("#0b0f17"), ring = Hex("#38bdf8"), cup = Hex("#f5a65b");
        var t = Tex("AppIcon", 256, (u, v) =>
        {
            float dx = u - 0.5f, dy = v - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
            if (Mathf.Abs(r - 0.38f) < 0.035f) return ring;
            if (u > 0.36f && u < 0.60f && v > 0.30f && v < 0.62f) return cup;           // cup body
            float hx = u - 0.60f, hy = v - 0.46f, hr = Mathf.Sqrt(hx * hx + hy * hy);
            if (u > 0.60f && hr > 0.055f && hr < 0.09f) return cup;                      // handle
            return bg;
        });
        var imp = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t));
        imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport();
        return t;
    }
    static GameObject Rot(GameObject g, float x, float y, float z) { g.transform.rotation = Quaternion.Euler(x, y, z) * g.transform.rotation; return g; }
}

/// Auto-builds the scene the first time the project is opened, then opens it.
[InitializeOnLoad]
static class DigitalRoommateAutoSetup
{
    static DigitalRoommateAutoSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists(SceneBuilder.ScenePath))
            {
                if (SessionState.GetBool("dr_autobuilt", false)) return;
                SessionState.SetBool("dr_autobuilt", true);
                SceneBuilder.Build();
            }
            else if (string.IsNullOrEmpty(EditorSceneManager.GetActiveScene().path))
            {
                EditorSceneManager.OpenScene(SceneBuilder.ScenePath);
            }
        };
    }
}
