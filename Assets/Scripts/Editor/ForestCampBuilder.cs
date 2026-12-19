using System.Collections.Generic;
using System.Linq;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Experimental.Rendering;
using Unity.Scripting.LifecycleManagement;
using ForestCamp.Audio;

namespace ForestCamp.EditorTools
{
    /// <summary>
    /// Builds the greybox level from code: Stalker ▸ Build Forest Camp Scene.
    /// Re-running it regenerates the scene, so layout tweaks live here and stay reviewable in git.
    /// </summary>
    [NoAutoStaticsCleanup] // editor-only build state, rebuilt on every run
    public static class ForestCampBuilder
    {
        const string ScenePath = "Assets/Scenes/ForestCamp.unity";
        const string GeneratedDir = "Assets/Generated";
        const float Half = 55f; // fence half-size

        // Lake hole in the ground (x/z rectangle).
        static readonly Rect Lake = new Rect(25f, -35f, 20f, 20f);

        static readonly Vector3 CampfirePos = new Vector3(0, 0, 0);
        static readonly Vector3 KeyCabinPos = new Vector3(-20, 0, 10);
        static readonly Vector3[] OtherCabins = { new Vector3(-26, 0, -12), new Vector3(16, 0, 16), new Vector3(-6, 0, 24) };
        static readonly float[] OtherCabinYaws = { 80f, -135f, 170f };
        static readonly Vector3 BusPos = new Vector3(-34, 0, -32);
        static readonly Vector3 TowerPos = new Vector3(24, 0, 34);
        static readonly Vector3 DockPos = new Vector3(35, 0, -15); // where the dock meets the shore
        static readonly Vector3 GatePos = new Vector3(0, 0, -Half);
        static readonly Vector3 PlayerSpawn = new Vector3(0, 0.1f, -48);
        static readonly Vector3 MonsterSpawn = new Vector3(-10, 0, 42);      // The Dead Camper
        static readonly Vector3 DrownedSpawn = new Vector3(29, 0, -10);     // north shore of the lake
        static readonly Vector3 WatcherSpawn = new Vector3(-42, 0, 4);      // west woods, standing among the trees
        static readonly Vector3 AntlerSpawn = new Vector3(42, 0, 46);       // north-east corner

        static Dictionary<string, Material> mats;

        [MenuItem("Stalker/Build Forest Camp Scene")]
        static void BuildFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) Build();
        }

        /// <summary>Non-interactive entry point (also used by automation).</summary>
        public static void Build()
        {
            Directory.CreateDirectory(GeneratedDir);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateMaterials();

            SetupLighting();
            var level = new GameObject("Level").transform;
            BuildGround(level);
            BuildFence(level, out var gate);
            BuildCampfire(level);
            var keyCabin = BuildCabin(level, KeyCabinPos, 20f);
            var batterySpots = new List<Vector3> { CampfirePos + new Vector3(3.2f, 0.75f, 1.4f) };
            for (int i = 0; i < OtherCabins.Length; i++)
            {
                var cabin = BuildCabin(level, OtherCabins[i], OtherCabinYaws[i]);
                batterySpots.Add(PorchSpot(cabin, -0.4f, 0.12f)); // on the porch
            }
            BuildBus(level);
            var towerTop = BuildWatchtower(level);
            var dockEnd = BuildDock(level);
            BuildTrees(level);

            var gm = new GameObject("GameManager").AddComponent<GameManager>();
            new GameObject("Ambient Audio").AddComponent<AmbientAudio>();

            BuildKey("Key - Cabin", PorchSpot(keyCabin, 0f, 0.6f), "Cabin");
            BuildKey("Key - Dock", dockEnd + Vector3.up * 0.6f, "Dock");
            BuildKey("Key - Bus", BusPos + Quaternion.Euler(0, 25f, 0) * new Vector3(2.6f, 0.6f, 1.5f), "Bus");
            BuildKey("Key - Watchtower", towerTop + Vector3.up * 0.6f, "Watchtower");

            foreach (var spot in batterySpots) BuildBattery(spot);

            var player = BuildPlayer(out var flashlight, out var volume);
            BuildAtmosphere(player.transform);
            BuildCreatures(player, flashlight);
            BuildCompanion(player);

            var tension = new GameObject("Tension").AddComponent<TensionEffect>();
            SetRef(tension, "volume", volume);

            var ui = new GameObject("UI").AddComponent<GameUI>();
            SetRef(ui, "player", player);
            SetRef(ui, "flashlight", flashlight);

            BakeNavMesh(level.gameObject);
            BuildWaterVolume();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("[ForestCampBuilder] Built " + ScenePath);
        }

        // ---------------- lighting / atmosphere ----------------

        static void SetupLighting()
        {
            var fogColor = new Color(0.24f, 0.27f, 0.33f); // lighter cold fog: shapes stay readable, it still feels like night
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.22f, 0.24f, 0.3f); // brighter night so the player can see
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.032f;
            RenderSettings.fogColor = fogColor;
            RenderSettings.sun = null;

            // Faint cold moonlight so silhouettes read against the fog.
            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.55f, 0.65f, 0.9f);
            moon.intensity = 0.8f;
            moon.shadows = LightShadows.Soft;
            moon.transform.rotation = Quaternion.Euler(35f, -40f, 0f);
        }

        // ---------------- level geometry ----------------

        static void BuildGround(Transform parent)
        {
            var root = Group(parent, "Ground");
            const float e = 62f; // ground half-size (a bit beyond the fence)
            // Four slabs around the lake hole.
            Slab(root, "Ground W", -e, Lake.xMin, -e, e);
            Slab(root, "Ground E", Lake.xMax, e, -e, e);
            Slab(root, "Ground S", Lake.xMin, Lake.xMax, -e, Lake.yMin);
            Slab(root, "Ground N", Lake.xMin, Lake.xMax, Lake.yMax, e);

            var lakeRoot = Group(root, "Lake");
            Box(lakeRoot, "Lake Bed", new Vector3(Lake.center.x, -2.5f, Lake.center.y), new Vector3(Lake.width, 1f, Lake.height), "Mud");
            var water = Box(lakeRoot, "Water", new Vector3(Lake.center.x, -0.35f, Lake.center.y), new Vector3(Lake.width, 0.02f, Lake.height), "Water");
            Object.DestroyImmediate(water.GetComponent<Collider>());

            // No shore walls: the lake is open for swimming (see WaterVolume / PlayerController).
            // The water volume lives outside "Level" so the NavMesh bake ignores it.
        }

        static void Slab(Transform parent, string name, float x0, float x1, float z0, float z1)
        {
            Box(parent, name, new Vector3((x0 + x1) / 2, -0.5f, (z0 + z1) / 2), new Vector3(x1 - x0, 1f, z1 - z0), "Ground");
        }

        /// <summary>Swimmable water: from the lake bed up to the surface.</summary>
        static void BuildWaterVolume()
        {
            const float surface = -0.35f, bed = -2f;
            var go = new GameObject("Lake Water Volume");
            go.transform.position = new Vector3(Lake.center.x, (surface + bed) / 2f, Lake.center.y);
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(Lake.width, surface - bed, Lake.height);
            go.AddComponent<WaterVolume>();
        }

        static void BuildFence(Transform parent, out ExitGate gate)
        {
            var root = Group(parent, "Perimeter Fence");
            const float height = 3.2f, gateHalf = 3f;
            // Each side as a solid-ish board fence (tall enough that you can't see far past it).
            FenceRun(root, new Vector3(-Half, 0, -Half), new Vector3(-gateHalf, 0, -Half), height);
            FenceRun(root, new Vector3(gateHalf, 0, -Half), new Vector3(Half, 0, -Half), height);
            FenceRun(root, new Vector3(-Half, 0, Half), new Vector3(Half, 0, Half), height);
            FenceRun(root, new Vector3(-Half, 0, -Half), new Vector3(-Half, 0, Half), height);
            FenceRun(root, new Vector3(Half, 0, -Half), new Vector3(Half, 0, Half), height);

            // Gate: two posts, an arch board, two door leaves hinged on the posts.
            var gateGo = new GameObject("Exit Gate");
            gateGo.transform.SetParent(root, false);
            gateGo.transform.position = GatePos;
            Box(gateGo.transform, "Post L", new Vector3(-gateHalf - 0.2f, 2.2f, 0), new Vector3(0.5f, 4.4f, 0.5f), "Wood");
            Box(gateGo.transform, "Post R", new Vector3(gateHalf + 0.2f, 2.2f, 0), new Vector3(0.5f, 4.4f, 0.5f), "Wood");
            Box(gateGo.transform, "Arch Sign", new Vector3(0, 4.3f, 0), new Vector3(gateHalf * 2 + 1.4f, 0.7f, 0.25f), "WoodDark");

            var left = new GameObject("Door L").transform;
            left.SetParent(gateGo.transform, false);
            left.localPosition = new Vector3(-gateHalf, 0, 0);
            Box(left, "Leaf", new Vector3(gateHalf / 2, 1.5f, 0), new Vector3(gateHalf - 0.05f, 3f, 0.15f), "Metal");
            var right = new GameObject("Door R").transform;
            right.SetParent(gateGo.transform, false);
            right.localPosition = new Vector3(gateHalf, 0, 0);
            Box(right, "Leaf", new Vector3(-gateHalf / 2, 1.5f, 0), new Vector3(gateHalf - 0.05f, 3f, 0.15f), "Metal");

            // Small lamp on the gate: red while locked, green when open. Also helps the player find the exit.
            var lamp = new GameObject("Lock Light").AddComponent<Light>();
            lamp.transform.SetParent(gateGo.transform, false);
            lamp.transform.localPosition = new Vector3(0, 3.6f, 0.6f);
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.15f, 0.1f);
            lamp.range = 7f;
            lamp.intensity = 40f; // candela

            // Exit trigger sits just outside the fence.
            var trigger = gateGo.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0, 1.5f, -3f);
            trigger.size = new Vector3(gateHalf * 2, 3f, 2f);

            gate = gateGo.AddComponent<ExitGate>();
            SetRef(gate, "leftDoor", left);
            SetRef(gate, "rightDoor", right);
            SetRef(gate, "lockLight", lamp);

            // Dead-end pocket outside the gate so the world doesn't just end.
            Box(root, "Outside Wall", new Vector3(0, 1.5f, -Half - 7f), new Vector3(20f, 3f, 0.5f), "WoodDark");
        }

        static void FenceRun(Transform parent, Vector3 a, Vector3 b, float height)
        {
            Vector3 dir = b - a;
            float len = dir.magnitude;
            var run = new GameObject("Fence").transform;
            run.SetParent(parent, false);
            run.position = (a + b) / 2;
            run.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            Box(run, "Boards", new Vector3(0, height / 2, 0), new Vector3(0.12f, height, len), "WoodDark");
            for (float d = -len / 2; d <= len / 2 + 0.01f; d += 4f)
                Box(run, "Post", new Vector3(0, height / 2 + 0.2f, d), new Vector3(0.3f, height + 0.4f, 0.3f), "Wood");
        }

        static void BuildCampfire(Transform parent)
        {
            var root = Group(parent, "Campfire");
            root.position = CampfirePos;
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI * 2 / 10;
                var s = Prim(PrimitiveType.Sphere, root, "Stone", new Vector3(Mathf.Cos(a) * 1.1f, 0.1f, Mathf.Sin(a) * 1.1f), new Vector3(0.45f, 0.3f, 0.4f), "Stone");
                Object.DestroyImmediate(s.GetComponent<Collider>());
            }
            var ash = Prim(PrimitiveType.Cylinder, root, "Ash", new Vector3(0, 0.02f, 0), new Vector3(1.8f, 0.02f, 1.8f), "Ash");
            Object.DestroyImmediate(ash.GetComponent<Collider>());
            // Log benches around the fire.
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI / 2 + 0.4f;
                var log = Prim(PrimitiveType.Cylinder, root, "Log Bench", new Vector3(Mathf.Cos(a) * 3.5f, 0.25f, Mathf.Sin(a) * 3.5f), new Vector3(0.5f, 1.3f, 0.5f), "Wood");
                log.transform.rotation = Quaternion.Euler(0, -a * Mathf.Rad2Deg, 90f);
            }
            var ember = new GameObject("Embers").AddComponent<Light>();
            ember.transform.SetParent(root, false);
            ember.transform.localPosition = new Vector3(0, 0.4f, 0);
            ember.type = LightType.Point;
            ember.color = new Color(1f, 0.35f, 0.1f);
            ember.range = 7f;
            ember.intensity = 45f; // candela
        }

        /// <summary>
        /// A cabin: the downloaded "Worn Shed" model (Assets/Art/Scenery/Shed.fbx) with mesh colliders.
        /// Its door is closed, so things are left on the covered porch at the front-left (local -Z side).
        /// Returns the cabin root; use PorchSpot() for positions on the porch.
        /// </summary>
        static Transform BuildCabin(Transform parent, Vector3 pos, float yaw)
        {
            var root = Group(parent, "Cabin");
            root.position = pos;
            root.rotation = Quaternion.Euler(0, yaw, 0);
            var visual = Instantiate("Assets/Art/Scenery/Shed.fbx", root);
            visual.transform.localScale = Vector3.one * 0.01f; // the model is in centimetres
            SceneryMaterials(visual, "Shed", 0.5f);
            foreach (var mf in visual.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }
            foreach (var t in root.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
            return root;
        }

        /// <summary>A point on a cabin's porch floor, raised by 'height'. lateral moves along the porch.</summary>
        static Vector3 PorchSpot(Transform cabin, float lateral, float height)
        {
            Physics.SyncTransforms();
            Vector3 above = cabin.TransformPoint(new Vector3(-2.2f + lateral, 1.8f, -0.9f)); // below the porch roof
            float y = Physics.Raycast(above, Vector3.down, out RaycastHit hit, 5f) ? hit.point.y : cabin.position.y;
            return new Vector3(above.x, y + height, above.z);
        }

        /// <summary>The downloaded "Abandoned School Bus" model, with a box collider around its body.</summary>
        static void BuildBus(Transform parent)
        {
            var root = Group(parent, "Broken Bus");
            root.position = BusPos;
            root.rotation = Quaternion.Euler(0, 25f, 0);
            var visual = Instantiate("Assets/Art/Scenery/Bus.fbx", root);
            visual.transform.localScale = Vector3.one * 1.05f;
            SceneryMaterials(visual, "Bus", 0.55f);
            // Collider from the model's bounds, in the root's local space.
            var b = new Bounds();
            bool first = true;
            foreach (var r in visual.GetComponentsInChildren<Renderer>())
            {
                var lb = new Bounds(root.InverseTransformPoint(r.bounds.center), Vector3.zero);
                foreach (var c in new[] { r.bounds.min, r.bounds.max }) lb.Encapsulate(root.InverseTransformPoint(c));
                if (first) { b = lb; first = false; } else b.Encapsulate(lb);
            }
            var box = root.gameObject.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = new Vector3(b.size.x * 0.9f, b.size.y, b.size.z * 0.95f);
            foreach (var t in root.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
        }

        /// <summary>
        /// The downloaded "Wooden Watchtower" (Assets/Art/Scenery/Watchtower.fbx): a lattice tower with a
        /// cabin on top, reached by its ladder (LadderClimb). Returns the cabin floor centre.
        /// Model measurements (its own units): cabin floor top ~163.5, cabin walls at +-18,
        /// ladder rails at x 6..16 on the z = 4 plane, hatch around (12, 12).
        /// </summary>
        static Vector3 BuildWatchtower(Transform parent)
        {
            const float s = 0.075f; // ~15 m tower, cabin floor at ~12.3 m, cabin 2.7 m wide
            var root = Group(parent, "Watchtower");
            root.position = TowerPos;
            var visual = Instantiate("Assets/Art/Scenery/Watchtower.fbx", root);
            visual.transform.localScale = Vector3.one * s;
            SceneryMaterials(visual, "Watchtower", 0.5f);
            foreach (var mf in visual.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;

            // The model's floor is open at the hatch and single-sided, so add a solid floor and walls.
            float floorTop = 163.5f * s, half = 18f * s;
            var floor = new GameObject("Cabin Floor").AddComponent<BoxCollider>();
            floor.transform.SetParent(root, false);
            floor.center = new Vector3(0, floorTop - 0.1f, 0);
            floor.size = new Vector3(half * 2f, 0.2f, half * 2f);
            InvisibleWall(root, TowerPos + new Vector3(half, floorTop + 1f, 0), new Vector3(0.1f, 2f, half * 2f));
            InvisibleWall(root, TowerPos + new Vector3(-half, floorTop + 1f, 0), new Vector3(0.1f, 2f, half * 2f));
            InvisibleWall(root, TowerPos + new Vector3(0, floorTop + 1f, half), new Vector3(half * 2f, 2f, 0.1f));
            InvisibleWall(root, TowerPos + new Vector3(0, floorTop + 1f, -half), new Vector3(half * 2f, 2f, 0.1f));

            Transform Point(string name, Vector3 local)
            {
                var t = new GameObject(name).transform;
                t.SetParent(root, false);
                t.localPosition = local;
                return t;
            }
            var ladder = root.gameObject.AddComponent<LadderClimb>();
            SetRef(ladder, "bottom", Point("Ladder Bottom", new Vector3(11f * s, 0.05f, -6f * s)));
            SetRef(ladder, "top", Point("Ladder Top Exit", new Vector3(-6f * s, floorTop + 0.05f, -6f * s)));
            SetRef(ladder, "hatch", Point("Ladder Hatch", new Vector3(11f * s, floorTop + 0.05f, 9f * s)));

            foreach (var t in root.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
            return TowerPos + new Vector3(-6f * s, floorTop, 6f * s);
        }

        /// <summary>
        /// The downloaded "Simple Wooden Pier" over the lake, hut end out on the water.
        /// An invisible deck collider (top at y = 0) is what you walk on. Returns the far end's deck surface.
        /// </summary>
        static Vector3 BuildDock(Transform parent)
        {
            const float s = 0.55f;               // model is 24 m long; this makes ~13 m
            const float len = 13f, width = 2.6f;
            var root = Group(parent, "Lake Dock");
            var start = DockPos + new Vector3(0, 0, 0.6f);

            var deck = new GameObject("Deck Collider").AddComponent<BoxCollider>();
            deck.transform.SetParent(root, false);
            deck.transform.position = start + new Vector3(0, -0.1f, -len / 2);
            deck.size = new Vector3(width, 0.2f, len);

            // Model: deck top at 2.75 model units, hut at its +Z end -> turn it to point out into the lake (-Z).
            var pivot = Group(root, "Pier Model");
            pivot.position = start + new Vector3(0, -2.75f * s, -len / 2);
            pivot.rotation = Quaternion.Euler(0, 180f, 0);
            var visual = Instantiate("Assets/Art/Scenery/Dock.fbx", pivot);
            visual.transform.localScale = Vector3.one * s;
            SceneryMaterials(visual, "Dock", 0.5f);

            foreach (var t in root.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
            return start + new Vector3(0, 0, -len + 1.6f);
        }

        static void BuildTrees(Transform parent)
        {
            var root = Group(parent, "Trees");
            var rng = new System.Random(1337);
            var clear = new List<(Vector3 p, float r)>
            {
                (CampfirePos, 9f), (KeyCabinPos, 7f), (BusPos, 8f), (TowerPos, 9f), (TowerPos + new Vector3(-8f, 0, 0), 4f), (GatePos, 9f),
                (MonsterSpawn, 3f), (DrownedSpawn, 3f), (WatcherSpawn, 3f), (AntlerSpawn, 3f),
                (PlayerSpawn, 5f), (new Vector3(DockPos.x, 0, DockPos.z + 2f), 5f),
            };
            foreach (var c in OtherCabins) clear.Add((c, 6.5f));

            int placed = 0, attempts = 0;
            while (placed < 320 && attempts < 5000)
            {
                attempts++;
                float x = (float)(rng.NextDouble() * 2 - 1) * (Half - 2f);
                float z = (float)(rng.NextDouble() * 2 - 1) * (Half - 2f);
                var p = new Vector3(x, 0, z);
                if (x > Lake.xMin - 2f && x < Lake.xMax + 2f && z > Lake.yMin - 2f && z < Lake.yMax + 2f) continue;
                bool blocked = false;
                foreach (var (cp, r) in clear)
                    if ((Flat(p) - Flat(cp)).sqrMagnitude < r * r) { blocked = true; break; }
                if (blocked) continue;

                // Keep a minimum spacing so the NavMesh stays connected.
                foreach (Transform t in root)
                    if ((Flat(t.position) - p).sqrMagnitude < 2.6f * 2.6f) { blocked = true; break; }
                if (blocked) continue;

                float scale = 0.85f + (float)rng.NextDouble() * 0.45f;
                BuildTree(root, p, scale, (float)rng.NextDouble() * 360f, rng.Next(TreeModels.Length));
                placed++;
            }
        }

        // "Pine" is the downloaded Sketchfab model (Assets/Art/Scenery); DeadTree is ours.
        static readonly string[] TreeModels = { "Pine", "Pine", "Pine", "Pine", "Pine", "DeadTree" };

        static void BuildTree(Transform parent, Vector3 pos, float scale, float yaw, int variant)
        {
            string model = TreeModels[variant % TreeModels.Length];
            bool downloaded = model == "Pine";
            if (downloaded) scale *= 0.6f; // the downloaded pine is 15.7 m tall; this makes them ~8-11 m
            // Keep the FBX's own import rotation: place and turn a pivot above it instead.
            var tree = new GameObject(model);
            tree.transform.SetParent(parent, false);
            var visual = Instantiate(downloaded ? "Assets/Art/Scenery/Pine.fbx" : $"Assets/Art/Props/{model}.fbx", tree.transform);
            tree.transform.position = pos;
            tree.transform.rotation = Quaternion.Euler(0, yaw, 0);
            tree.transform.localScale = Vector3.one * scale;
            if (downloaded) SceneryMaterials(visual, "Pine", 0.45f);
            else RemapMaterials(tree, "Tree_");
            // Trunk collider only (0.25 m in world units): branches are above head height.
            var col = tree.AddComponent<CapsuleCollider>();
            col.radius = 0.25f / scale;
            col.height = 5f / scale;
            col.center = new Vector3(0, 2.5f / scale, 0);
            foreach (var t in tree.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
        }

        // ---------------- actors ----------------

        static void BuildKey(string name, Vector3 pos, string landmark)
        {
            var key = new GameObject(name);
            key.transform.position = pos;
            var shaft = Prim(PrimitiveType.Cube, key.transform, "Shaft", new Vector3(0, 0, 0), new Vector3(0.05f, 0.05f, 0.35f), "Brass");
            Object.DestroyImmediate(shaft.GetComponent<Collider>());
            var ring = Prim(PrimitiveType.Cylinder, key.transform, "Bow", new Vector3(0, 0, 0.22f), new Vector3(0.16f, 0.02f, 0.16f), "Brass");
            ring.transform.localRotation = Quaternion.Euler(0, 0, 90f);
            Object.DestroyImmediate(ring.GetComponent<Collider>());
            var bit = Prim(PrimitiveType.Cube, key.transform, "Bit", new Vector3(0, -0.06f, -0.14f), new Vector3(0.04f, 0.1f, 0.06f), "Brass");
            Object.DestroyImmediate(bit.GetComponent<Collider>());

            var col = key.AddComponent<SphereCollider>();
            col.radius = 0.9f;
            col.isTrigger = true;
            var pickup = key.AddComponent<KeyPickup>();
            var so = new SerializedObject(pickup);
            so.FindProperty("landmark").stringValue = landmark;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Faint glint so a key can be spotted in the flashlight beam / up close.
            var glint = new GameObject("Glint").AddComponent<Light>();
            glint.transform.SetParent(key.transform, false);
            glint.type = LightType.Point;
            glint.color = new Color(1f, 0.85f, 0.5f);
            glint.range = 2.5f;
            glint.intensity = 6f; // candela
        }

        static void BuildBattery(Vector3 pos)
        {
            var go = new GameObject("Battery");
            go.transform.position = pos;
            var cell = Prim(PrimitiveType.Cylinder, go.transform, "Cell", Vector3.zero, new Vector3(0.09f, 0.07f, 0.09f), "Battery");
            Object.DestroyImmediate(cell.GetComponent<Collider>());
            var cap = Prim(PrimitiveType.Cylinder, go.transform, "Cap", new Vector3(0, 0.08f, 0), new Vector3(0.04f, 0.015f, 0.04f), "Metal");
            Object.DestroyImmediate(cap.GetComponent<Collider>());
            var col = go.AddComponent<SphereCollider>();
            col.radius = 0.8f;
            col.isTrigger = true;
            go.AddComponent<BatteryPickup>();
            var glint = new GameObject("Glint").AddComponent<Light>();
            glint.transform.SetParent(go.transform, false);
            glint.transform.localPosition = Vector3.up * 0.2f;
            glint.type = LightType.Point;
            glint.color = new Color(0.5f, 1f, 0.7f);
            glint.range = 2f;
            glint.intensity = 4f; // candela
        }

        /// <summary>Low drifting mist that follows the player, and fireflies over the lake.</summary>
        static void BuildAtmosphere(Transform player)
        {
            var soft = SoftParticleTexture();

            var mist = new GameObject("Ground Mist").AddComponent<ParticleSystem>();
            mist.transform.SetParent(player, false);
            mist.transform.localPosition = new Vector3(0, 0.3f, 0);
            var main = mist.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 16f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.55f, 0.62f, 0.75f, 0.2f);
            main.maxParticles = 120;
            main.prewarm = true;
            var emission = mist.emission;
            emission.rateOverTime = 8f;
            var shape = mist.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(44f, 0.6f, 44f);
            var fade = mist.colorOverLifetime;
            fade.enabled = true;
            fade.color = FadeInOut();
            var mistRenderer = mist.GetComponent<ParticleSystemRenderer>();
            mistRenderer.sharedMaterial = ParticleMaterial("Mist", soft, false);
            mistRenderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;

            var flies = new GameObject("Fireflies").AddComponent<ParticleSystem>();
            flies.transform.position = new Vector3(Lake.center.x, 1.2f, Lake.center.y);
            var fm = flies.main;
            fm.loop = true;
            fm.prewarm = true;
            fm.startLifetime = new ParticleSystem.MinMaxCurve(4f, 8f);
            fm.startSpeed = 0.1f;
            fm.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.24f);
            fm.startColor = new Color(0.85f, 1f, 0.45f, 1f);
            fm.maxParticles = 80;
            var fe = flies.emission;
            fe.rateOverTime = 12f;
            var fs = flies.shape;
            fs.shapeType = ParticleSystemShapeType.Box;
            fs.scale = new Vector3(Lake.width + 8f, 2.5f, Lake.height + 8f);
            var noise = flies.noise;
            noise.enabled = true;
            noise.strength = 0.6f;
            noise.frequency = 0.4f;
            var blink = flies.colorOverLifetime;
            blink.enabled = true;
            blink.color = FadeInOut();
            flies.GetComponent<ParticleSystemRenderer>().sharedMaterial = ParticleMaterial("Firefly", soft, true);
        }

        static ParticleSystem.MinMaxGradient FadeInOut()
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            return new ParticleSystem.MinMaxGradient(g);
        }

        /// <summary>Round soft blob used by mist and fireflies.</summary>
        static Texture2D SoftParticleTexture()
        {
            string path = GeneratedDir + "/T_SoftParticle.asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex != null) return tex;
            const int n = 64;
            tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "SoftParticle" };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                float a = Mathf.Clamp01(1f - d);
                tex.SetPixel(x, y, new Color(1, 1, 1, a * a));
            }
            tex.Apply();
            AssetDatabase.CreateAsset(tex, path);
            return tex;
        }

        static Material ParticleMaterial(string name, Texture2D tex, bool additive)
        {
            string path = $"{GeneratedDir}/M_Particle_{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", tex);
            mat.SetFloat("_Surface", 1f);                       // transparent
            mat.SetFloat("_Blend", additive ? 2f : 0f);         // additive or alpha
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static PlayerController BuildPlayer(out Flashlight flashlight, out Volume volume)
        {
            var go = new GameObject("Player");
            go.transform.position = PlayerSpawn;
            go.transform.rotation = Quaternion.identity; // facing north, into the camp
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0, 0.9f, 0);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 50f;

            var pivot = new GameObject("Camera Pivot").transform;
            pivot.SetParent(go.transform, false);
            pivot.localPosition = new Vector3(0, 1.6f, 0);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(pivot, false);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 70f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 120f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
            camGo.AddComponent<AudioListener>();
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;

            var lightGo = new GameObject("Flashlight");
            lightGo.transform.SetParent(camGo.transform, false);
            lightGo.transform.localPosition = new Vector3(0.25f, -0.25f, 0.2f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = new Color(1f, 0.93f, 0.8f);
            light.range = 30f;
            light.spotAngle = 52f;
            light.innerSpotAngle = 22f;
            light.intensity = 700f; // candela (URP physical light units)
            light.shadows = LightShadows.Soft;
            flashlight = lightGo.AddComponent<Flashlight>();

            var player = go.AddComponent<PlayerController>();
            SetRef(player, "cameraPivot", pivot);
            SetRef(go.AddComponent<PlayerAudio>(), "flashlight", flashlight);
            SetRef(go.AddComponent<DeathCamera>(), "cameraTransform", camGo.transform);

            volume = BuildVolume();
            return player;
        }

        static Volume BuildVolume()
        {
            string path = GeneratedDir + "/ForestCampVolume.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.32f);
            vignette.smoothness.Override(0.5f);
            vignette.color.Override(Color.black);
            var grain = profile.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Medium3);
            grain.intensity.Override(0.15f);
            var aberration = profile.Add<ChromaticAberration>(true);
            aberration.intensity.Override(0f);
            var color = profile.Add<ColorAdjustments>(true);
            color.saturation.Override(-45f);
            color.postExposure.Override(0.8f);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var go = new GameObject("Post Processing");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10;
            volume.sharedProfile = profile;
            return volume;
        }

        /// <summary>How each creature differs. Everything else lives in MonsterAI / MonsterAnimator defaults.</summary>
        class CreatureSpec
        {
            public string Name, Model, WakeMessage;
            public Vector3 Spawn;
            public int WakeAtKeys;
            public float Height, Radius, EyeHeight;
            public float Patrol, Investigate, Chase;
            public float SightRange = 22f, SprintHear = 14f, WalkHear = 4f, LoseSightGrace = 1.5f;
            public CreatureAudio.Voice Voice;
            public float StepStride = 1.1f;
            public bool Ambush, FreezesWhenLit, HideWhileDormant, Jerky, StumpPose;
            public MonsterAnimator.Gait Gait = MonsterAnimator.Gait.Biped;
            public float Stride = 28f, HeadTilt;
            public float TerritoryRadius;
            public Vector3[] Route;
            public Vector3[] EmergePoints;

            // Rigged, downloaded creatures (null ModelPath = our Blender model in Assets/Art/Monsters).
            public string ModelPath;
            public float ModelScale = 1f, ModelYaw = 180f;
            public string KeepMesh;                           // keep only this mesh (and its skeleton) from a multi-character file
            public Dictionary<string, string> Textures;      // material name -> texture path
            public Color Tint = Color.white;
            public bool FaceWhenStill;
            public string[] ArmsDown;                         // arm bone, elbow bone pairs to pose hanging down (no-animation models)
        }

        static void BuildCreatures(PlayerController player, Flashlight flashlight)
        {
            // Wide route over the whole camp, shared by the creatures that roam everywhere.
            Vector3[] camp =
            {
                MonsterSpawn, TowerPos + new Vector3(-8, 0, -4), OtherCabins[1] + new Vector3(4, 0, -6),
                new Vector3(20, 0, -10), DockPos + new Vector3(-6, 0, 6), new Vector3(10, 0, -32),
                new Vector3(-12, 0, -38), BusPos + new Vector3(7, 0, 6), OtherCabins[0] + new Vector3(4, 0, 6),
                KeyCabinPos + new Vector3(6, 0, 4), CampfirePos + new Vector3(5, 0, -5), new Vector3(-40, 0, 20),
                new Vector3(-30, 0, 44), new Vector3(42, 0, 10),
            };
            Vector3 lakeCenter = new Vector3(Lake.center.x, 0, Lake.center.y);

            var specs = new[]
            {
                new CreatureSpec
                {
                    // Always hunting. Low-poly zombie (Sketchfab "Free Standard": kept out of git, see README).
                    Name = "The Dead Camper", Spawn = MonsterSpawn, WakeAtKeys = 0,
                    ModelPath = "Assets/Art/LocalOnly/Zombie/Zombie.fbx", KeepMesh = "lpMale_zombie_B", ModelYaw = 0f, ModelScale = 1.1f,
                    Textures = new Dictionary<string, string> { { "peopleColors", "Assets/Art/LocalOnly/Zombie/world_people_colors.png" } },
                    Tint = new Color(0.55f, 0.6f, 0.55f),
                    Height = 2f, Radius = 0.35f, EyeHeight = 1.75f, Patrol = 1.6f, Investigate = 2.8f, Chase = 4.2f,
                    Voice = CreatureAudio.Voice.Counselor, StepStride = 1.0f, Route = camp,
                },
                new CreatureSpec
                {
                    Name = "The Drowned", Spawn = DrownedSpawn, WakeAtKeys = 1,
                    WakeMessage = "Something climbed out of the lake.",
                    ModelPath = "Assets/Art/Characters/MissGalaxy/MissGalaxy.fbx", ModelYaw = 0f, ModelScale = 1.05f,
                    Textures = new Dictionary<string, string> { { "Miss Galaxy", "Assets/Art/Characters/MissGalaxy/Miss_Galaxy.png" } },
                    Tint = new Color(0.45f, 0.55f, 0.6f), // cold, waterlogged
                    Height = 2.1f, Radius = 0.35f, EyeHeight = 1.85f, Patrol = 1.2f, Investigate = 2.2f, Chase = 3.2f,
                    SprintHear = 16f, WalkHear = 5f, Voice = CreatureAudio.Voice.Drowned, StepStride = 0.9f, HideWhileDormant = true,
                    TerritoryRadius = 26f,
                    // Shore spots around the lake; it climbs out at the one furthest from the player.
                    EmergePoints = new[] { DrownedSpawn, new Vector3(20, 0, -30), new Vector3(36, 0, -39), new Vector3(48, 0, -24) },
                    Route = new[]
                    {
                        new Vector3(20, 0, -10), new Vector3(20, 0, -38), new Vector3(35, 0, -41), new Vector3(50, 0, -38),
                        new Vector3(50, 0, -12), new Vector3(35, 0, -9), lakeCenter + new Vector3(-14, 0, 8),
                    },
                },
                new CreatureSpec
                {
                    // Stands motionless among the trees, always turning to face you; glides at you if you walk close.
                    Name = "The Watcher", Spawn = WatcherSpawn, WakeAtKeys = 2,
                    WakeMessage = "Someone is standing in the trees, watching. Don't walk near her. Crouch.",
                    ModelPath = "Assets/Art/Characters/AnimeGirl/AnimeGirl.fbx", ModelYaw = 180f, ModelScale = 1.15f,
                    Textures = new Dictionary<string, string>
                    {
                        { "hair", "Assets/Art/Characters/AnimeGirl/hair_white_2D_View.png" },
                        { "hair shadow", "Assets/Art/Characters/AnimeGirl/hairshadow.png" },
                        { "top", "Assets/Art/Characters/AnimeGirl/top_2D_View.png" },
                        { "bot", "Assets/Art/Characters/AnimeGirl/bot_2D_View.png" },
                    },
                    Tint = new Color(0.26f, 0.26f, 0.3f), // greyed out so she is a pale shape in the dark, not a bright figure
                    ArmsDown = new[] { "Left arm", "Left elbow", "Right arm", "Right elbow" },
                    Height = 1.8f, Radius = 0.35f, EyeHeight = 1.65f, Patrol = 2.2f, Investigate = 3.2f, Chase = 5.2f,
                    LoseSightGrace = 0.8f, Voice = CreatureAudio.Voice.Counselor, StepStride = 99f, // glides: no footsteps
                    SightRange = 18f, Ambush = true, FaceWhenStill = true,
                    Route = new[]
                    {
                        WatcherSpawn, new Vector3(-30, 0, 30), new Vector3(-14, 0, 12), new Vector3(-40, 0, -20),
                        new Vector3(-18, 0, -26), new Vector3(8, 0, 40), new Vector3(-48, 0, 40),
                    },
                },
                new CreatureSpec
                {
                    Name = "Antler Hollow", Model = "AntlerHollow", Spawn = AntlerSpawn, WakeAtKeys = 3,
                    WakeMessage = "Antlers in the fog. It can't move while your light is on it.",
                    Height = 3.3f, Radius = 0.35f, EyeHeight = 2.65f, Patrol = 2.3f, Investigate = 3.6f, Chase = 4.8f,
                    Voice = CreatureAudio.Voice.Antler, StepStride = 1.2f,
                    SightRange = 28f, FreezesWhenLit = true, HideWhileDormant = true, Jerky = true, Stride = 34f, HeadTilt = 10f,
                    Route = camp,
                },
            };

            var creatures = new GameObject("Creatures").transform;
            var lake = new GameObject("Lake Center").transform;
            lake.SetParent(creatures, false);
            lake.position = lakeCenter;
            foreach (var spec in specs) BuildCreature(spec, creatures, player, flashlight, lake);
        }

        static MonsterAI BuildCreature(CreatureSpec c, Transform parent, PlayerController player, Flashlight flashlight, Transform lake)
        {
            var go = new GameObject(c.Name);
            go.transform.SetParent(parent, false);
            go.transform.position = c.Spawn;

            // Pivot that turns the model to face the agent's +Z (our Blender models face -Z after import).
            var model = new GameObject("Model");
            model.transform.SetParent(go.transform, false);
            model.transform.localRotation = Quaternion.Euler(0, c.ModelYaw, 0);
            bool rigged = c.ModelPath != null;
            var inst = Instantiate(c.ModelPath ?? $"Assets/Art/Monsters/{c.Model}.fbx", model.transform);
            inst.transform.localScale = Vector3.one * c.ModelScale;
            if (c.KeepMesh != null) IsolateCharacter(inst, c.KeepMesh);
            if (c.ArmsDown != null) PoseArmsDown(inst, c.ArmsDown);
            if (c.Textures != null) CharacterMaterials(inst, c.Name, c.Textures, c.Tint);
            else RemapMaterials(model, "Creature_");
            Animator animator = rigged ? AddLoopingAnimator(inst, c.ModelPath, c.Name) : null;

            var col = go.AddComponent<CapsuleCollider>();
            col.height = c.Height;
            col.radius = c.Radius;
            col.center = new Vector3(0, c.Height / 2, 0);

            var eyes = new GameObject("Eyes").transform;
            eyes.SetParent(go.transform, false);
            eyes.localPosition = new Vector3(0, c.EyeHeight, 0.2f);

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.45f;
            agent.height = c.Height;
            agent.acceleration = 14f;
            agent.angularSpeed = 360f;
            agent.stoppingDistance = 0.3f;
            agent.autoBraking = false;
            agent.enabled = false; // MonsterAI.Start enables it once the NavMesh is loaded

            var route = new GameObject(c.Name + " Route").transform;
            route.SetParent(parent, false);
            var points = new List<Transform>();
            for (int i = 0; i < c.Route.Length; i++)
            {
                var p = new GameObject("Point " + i).transform;
                p.SetParent(route, false);
                p.position = c.Route[i];
                points.Add(p);
            }

            var ai = go.AddComponent<MonsterAI>();
            var so = new SerializedObject(ai);
            so.FindProperty("displayName").stringValue = c.Name;
            so.FindProperty("wakeMessage").stringValue = c.WakeMessage ?? "";
            so.FindProperty("wakeAtKeys").intValue = c.WakeAtKeys;
            so.FindProperty("player").objectReferenceValue = player;
            so.FindProperty("flashlight").objectReferenceValue = flashlight;
            so.FindProperty("eyes").objectReferenceValue = eyes;
            so.FindProperty("patrolSpeed").floatValue = c.Patrol;
            so.FindProperty("investigateSpeed").floatValue = c.Investigate;
            so.FindProperty("chaseSpeed").floatValue = c.Chase;
            so.FindProperty("sightRange").floatValue = c.SightRange;
            so.FindProperty("sprintHearRange").floatValue = c.SprintHear;
            so.FindProperty("walkHearRange").floatValue = c.WalkHear;
            so.FindProperty("loseSightGrace").floatValue = c.LoseSightGrace;
            so.FindProperty("ambush").boolValue = c.Ambush;
            so.FindProperty("freezesWhenLit").boolValue = c.FreezesWhenLit;
            if (c.TerritoryRadius > 0f)
            {
                so.FindProperty("territoryCenter").objectReferenceValue = lake;
                so.FindProperty("territoryRadius").floatValue = c.TerritoryRadius;
            }
            if (c.EmergePoints != null)
            {
                var emerge = so.FindProperty("emergePoints");
                emerge.arraySize = c.EmergePoints.Length;
                for (int i = 0; i < c.EmergePoints.Length; i++)
                {
                    var e = new GameObject("Emerge " + i).transform;
                    e.SetParent(route, false);
                    e.position = c.EmergePoints[i];
                    emerge.GetArrayElementAtIndex(i).objectReferenceValue = e;
                }
            }
            var arr = so.FindProperty("patrolPoints");
            arr.arraySize = points.Count;
            for (int i = 0; i < points.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            var anim = go.AddComponent<MonsterAnimator>();
            var aso = new SerializedObject(anim);
            aso.FindProperty("model").objectReferenceValue = model.transform;
            aso.FindProperty("gait").enumValueIndex = (int)c.Gait;
            aso.FindProperty("strideAngle").floatValue = c.Stride;
            aso.FindProperty("headTilt").floatValue = c.HeadTilt;
            aso.FindProperty("jerky").boolValue = c.Jerky;
            aso.FindProperty("animateLimbs").boolValue = !rigged;
            aso.FindProperty("stumpPose").boolValue = c.StumpPose;
            aso.FindProperty("hideWhileDormant").boolValue = c.HideWhileDormant;
            aso.FindProperty("riseDepth").floatValue = c.Height + 0.2f;
            aso.ApplyModifiedPropertiesWithoutUndo();

            if (rigged)
            {
                var rig = go.AddComponent<RiggedCreatureAnimator>();
                var rso = new SerializedObject(rig);
                rso.FindProperty("animator").objectReferenceValue = animator;
                rso.FindProperty("facePlayerWhenStill").boolValue = c.FaceWhenStill;
                rso.ApplyModifiedPropertiesWithoutUndo();
            }

            var audio = go.AddComponent<CreatureAudio>();
            var auso = new SerializedObject(audio);
            auso.FindProperty("voice").enumValueIndex = (int)c.Voice;
            auso.FindProperty("stride").floatValue = c.StepStride;
            auso.ApplyModifiedPropertiesWithoutUndo();
            return ai;
        }

        /// <summary>
        /// URP materials for a downloaded model: for each material X on its renderers, uses
        /// Assets/Art/Scenery/Textures/{model}/X_baseColor.* and X_normal.*. 'darken' tints the colour map
        /// down so the model sits in the game's dark silhouette look.
        /// </summary>
        static void SceneryMaterials(GameObject root, string model, float darken)
        {
            string texDir = $"Assets/Art/Scenery/Textures/{model}";
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                var list = r.sharedMaterials;
                for (int i = 0; i < list.Length; i++)
                {
                    if (list[i] == null) continue;
                    string matName = list[i].name;
                    string key = $"Scenery_{model}_{matName}";
                    if (!mats.TryGetValue(key, out var mat))
                    {
                        string path = $"{GeneratedDir}/M_{key}.mat";
                        mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (mat == null)
                        {
                            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                            AssetDatabase.CreateAsset(mat, path);
                        }
                        var baseTex = FindTexture(texDir, matName + "_baseColor");
                        var normal = FindTexture(texDir, matName + "_normal");
                        mat.SetTexture("_BaseMap", baseTex);
                        mat.SetColor("_BaseColor", new Color(darken, darken, darken * 1.05f, 1f));
                        mat.SetFloat("_Smoothness", matName.Contains("Glass") ? 0.6f : 0.1f);
                        if (normal != null)
                        {
                            mat.SetTexture("_BumpMap", normal);
                            mat.EnableKeyword("_NORMALMAP");
                        }
                        // Leaf cards (the pine) need alpha cut-out and both sides drawn.
                        bool cutout = baseTex != null && AssetDatabase.GetAssetPath(baseTex).EndsWith(".png") && !matName.Contains("Glass")
                                      && GraphicsFormatUtility.HasAlphaChannel(baseTex.graphicsFormat);
                        mat.SetFloat("_AlphaClip", cutout ? 1f : 0f);
                        mat.SetFloat("_Cutoff", 0.5f);
                        mat.SetFloat("_Cull", cutout ? 0f : 2f);
                        if (cutout) mat.EnableKeyword("_ALPHATEST_ON"); else mat.DisableKeyword("_ALPHATEST_ON");
                        EditorUtility.SetDirty(mat);
                        mats[key] = mat;
                    }
                    list[i] = mat;
                }
                r.sharedMaterials = list;
            }
        }

        static Texture2D FindTexture(string dir, string baseName)
        {
            foreach (var ext in new[] { ".png", ".jpeg", ".jpg" })
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + baseName + ext);
                if (t != null) return t;
            }
            return null;
        }

        /// <summary>From a file holding several characters, keep one mesh and the skeleton it is bound to; centre it.</summary>
        static void IsolateCharacter(GameObject inst, string keepMesh)
        {
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            SkinnedMeshRenderer keep = null;
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>()) if (smr.name == keepMesh) keep = smr;
            if (keep == null) throw new System.Exception($"No mesh '{keepMesh}' in {inst.name}");
            Transform rigRoot = keep.rootBone;
            while (rigRoot.parent != inst.transform) rigRoot = rigRoot.parent;
            foreach (Transform child in inst.transform.Cast<Transform>().ToList())
                if (child != keep.transform && child != rigRoot) Object.DestroyImmediate(child.gameObject);
            // Move so the character's hips sit over the creature's origin.
            Vector3 hips = inst.transform.InverseTransformPoint(keep.rootBone.position);
            inst.transform.localPosition -= inst.transform.localRotation * Vector3.Scale(new Vector3(hips.x, 0f, hips.z), inst.transform.localScale);
        }

        /// <summary>Rotates each arm bone so the arm hangs down beside the body (for models delivered in a T/A-pose).</summary>
        static void PoseArmsDown(GameObject inst, string[] pairs)
        {
            var bones = inst.GetComponentsInChildren<Transform>();
            Transform Bone(string n) => System.Array.Find(bones, b => b.name == n);
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                Transform arm = Bone(pairs[i]), elbow = Bone(pairs[i + 1]);
                if (arm == null || elbow == null) continue;
                Vector3 current = elbow.position - arm.position;
                Vector3 side = Vector3.ProjectOnPlane(current, Vector3.up).normalized * 0.15f; // keep a little gap from the body
                Vector3 target = Vector3.down + side;
                arm.rotation = Quaternion.FromToRotation(current, target) * arm.rotation;
            }
        }

        /// <summary>URP materials for a rigged character: textures by material name, tinted toward the night palette.</summary>
        static void CharacterMaterials(GameObject root, string creature, Dictionary<string, string> textures, Color tint)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                var list = r.sharedMaterials;
                for (int i = 0; i < list.Length; i++)
                {
                    if (list[i] == null) continue;
                    string matName = list[i].name;
                    string key = $"Character_{creature.Replace(" ", "")}_{matName.Replace(" ", "")}";
                    if (!mats.TryGetValue(key, out var mat))
                    {
                        string path = $"{GeneratedDir}/M_{key}.mat";
                        mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (mat == null)
                        {
                            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                            AssetDatabase.CreateAsset(mat, path);
                        }
                        Texture2D tex = textures.TryGetValue(matName, out var texPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(texPath) : null;
                        mat.SetTexture("_BaseMap", tex);
                        mat.SetColor("_BaseColor", tex != null ? tint : new Color(0.03f, 0.03f, 0.035f)); // untextured parts go dark
                        mat.SetFloat("_Smoothness", 0.15f);
                        bool cutout = tex != null && texPath.EndsWith(".png") && GraphicsFormatUtility.HasAlphaChannel(tex.graphicsFormat);
                        mat.SetFloat("_AlphaClip", cutout ? 1f : 0f);
                        mat.SetFloat("_Cutoff", 0.4f);
                        mat.SetFloat("_Cull", cutout ? 0f : 2f);
                        if (cutout) mat.EnableKeyword("_ALPHATEST_ON"); else mat.DisableKeyword("_ALPHATEST_ON");
                        EditorUtility.SetDirty(mat);
                        mats[key] = mat;
                    }
                    list[i] = mat;
                }
                r.sharedMaterials = list;
            }
        }

        /// <summary>Animator playing the model's first clip on loop (none if the model has no clips).</summary>
        static Animator AddLoopingAnimator(GameObject inst, string modelPath, string creature)
        {
            AnimationClip clip = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(modelPath))
                if (o is AnimationClip c && !c.name.StartsWith("__preview")) { clip = c; break; }
            if (clip == null) return null;
            string path = $"{GeneratedDir}/AC_{creature.Replace(" ", "")}.controller";
            AssetDatabase.DeleteAsset(path);
            var controller = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPathWithClip(path, clip);
            var animator = inst.GetComponent<Animator>();
            if (animator == null) animator = inst.AddComponent<Animator>(); // (no ?? on Unity objects)
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            return animator;
        }

        /// <summary>
        /// The friend: Alleyana (local-only asset, like the zombie). Skipped with a warning if the file
        /// isn't there, so a fresh clone of the repo still builds.
        /// </summary>
        static void BuildCompanion(PlayerController player)
        {
            const string path = "Assets/Art/LocalOnly/Alleyana/Alleyana.fbx";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                Debug.LogWarning("[ForestCampBuilder] No companion model at " + path + "; building without the friend.");
                return;
            }
            var go = new GameObject("Friend (Alleyana)");
            go.transform.position = PlayerSpawn + new Vector3(1.5f, 0, -2f);
            var model = new GameObject("Model");
            model.transform.SetParent(go.transform, false);
            model.transform.localRotation = Quaternion.Euler(0, 180f, 0); // exported facing away
            var inst = Instantiate(path, model.transform);
            inst.transform.localScale = Vector3.one * 10.6f; // the file is ~16 cm tall -> ~1.7 m
            const string tex = "Assets/Art/LocalOnly/Alleyana/mn_vonr_00_";
            CharacterMaterials(inst, "Alleyana", new Dictionary<string, string>
            {
                { "mn_vonr_00_upper_mi", tex + "upper_d.png" }, { "mn_vonr_00_upper_mi_a", tex + "upper_d.png" },
                { "mn_vonr_00_upper1_mi", tex + "upper1_d.png" }, { "mn_vonr_00_body_mi", tex + "body_d.png" },
                { "mn_vonr_00_face_mi", tex + "face_d.png" }, { "mn_vonr_00_hair_msk_mi", tex + "hair_d.png" },
                { "mn_vonr_00_hair_trn_mi", tex + "hair_d.png" },
            }, new Color(0.6f, 0.6f, 0.62f)); // a bit dimmer so the flashlight doesn't blow her out
            var animator = AddLoopingAnimator(inst, path, "Alleyana");

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.3f;
            agent.height = 1.7f;
            agent.acceleration = 16f;
            agent.angularSpeed = 540f;
            agent.stoppingDistance = 0.5f;
            agent.enabled = false; // Companion.Start enables it once the NavMesh is loaded
            var friend = go.AddComponent<Companion>();
            SetRef(friend, "animator", animator);
        }

        static GameObject Instantiate(string assetPath, Transform parent)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (asset == null) throw new System.IO.FileNotFoundException("Run the Blender scripts in Tools/Blender first", assetPath);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            return go;
        }

        /// <summary>Swap the FBX's imported materials for our URP materials with the same name (prefix + name).</summary>
        static void RemapMaterials(GameObject root, string prefix)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                var list = r.sharedMaterials;
                for (int i = 0; i < list.Length; i++)
                    if (list[i] != null && mats.TryGetValue(prefix + list[i].name, out var m)) list[i] = m;
                r.sharedMaterials = list;
            }
        }

        // ---------------- navmesh ----------------

        static void BakeNavMesh(GameObject level)
        {
            var surface = level.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();

            string path = GeneratedDir + "/ForestCampNavMesh.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(surface.navMeshData, path);
            SetRef(surface, "m_NavMeshData", surface.navMeshData);
        }

        // ---------------- helpers ----------------

        static void CreateMaterials()
        {
            mats = new Dictionary<string, Material>();
            void M(string name, Color c, float smooth = 0.1f, Color? emission = null)
            {
                string path = $"{GeneratedDir}/M_{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    AssetDatabase.CreateAsset(mat, path);
                }
                mat.SetColor("_BaseColor", c);
                mat.SetFloat("_Smoothness", smooth);
                if (emission.HasValue)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emission.Value);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                EditorUtility.SetDirty(mat);
                mats[name] = mat;
            }
            // Silhouette palette: near-black shapes against a cold blue fog, few accents.
            M("Ground", new Color(0.07f, 0.08f, 0.09f));
            M("Mud", new Color(0.03f, 0.03f, 0.03f));
            M("Water", new Color(0.015f, 0.02f, 0.028f), 0.2f); // low smoothness: dark water, not a mirror of the grey sky
            M("Bark", new Color(0.05f, 0.04f, 0.03f));
            M("Wood", new Color(0.13f, 0.11f, 0.09f));
            M("WoodDark", new Color(0.07f, 0.06f, 0.05f));
            M("Roof", new Color(0.05f, 0.05f, 0.055f));
            M("Stone", new Color(0.16f, 0.16f, 0.17f));
            M("Ash", new Color(0.05f, 0.04f, 0.04f), 0f, new Color(0.3f, 0.07f, 0.01f));
            M("Metal", new Color(0.08f, 0.08f, 0.09f), 0.3f);
            M("BusPaint", new Color(0.2f, 0.16f, 0.07f), 0.2f);
            M("Glass", new Color(0.03f, 0.035f, 0.04f), 0.9f);
            M("Rubber", new Color(0.02f, 0.02f, 0.02f));
            M("Brass", new Color(0.85f, 0.65f, 0.25f), 0.8f, new Color(0.3f, 0.22f, 0.06f));
            M("Battery", new Color(0.15f, 0.4f, 0.25f), 0.5f, new Color(0.05f, 0.25f, 0.12f));
            // Trees (names match the Blender materials in Tools/Blender/build_props.py).
            M("Tree_Needles", new Color(0.025f, 0.035f, 0.03f));
            M("Tree_Bark", new Color(0.05f, 0.04f, 0.03f));
            M("Tree_DeadWood", new Color(0.09f, 0.085f, 0.08f));
            // Creatures (names match Tools/Blender/build_monsters.py).
            M("Creature_Silhouette", new Color(0.02f, 0.02f, 0.025f), 0.05f);
            M("Creature_Rag", new Color(0.05f, 0.04f, 0.035f));
            M("Creature_Mask", new Color(0.4f, 0.38f, 0.34f), 0.3f);
            M("Creature_Bone", new Color(0.7f, 0.66f, 0.58f), 0.2f);
            M("Creature_Pale", new Color(0.2f, 0.24f, 0.22f), 0.45f);
            M("Creature_Hair", new Color(0.01f, 0.01f, 0.012f), 0.7f);
            M("Creature_Bark", new Color(0.05f, 0.04f, 0.03f));
            M("Creature_Eye", new Color(1f, 0.5f, 0.15f), 0f, new Color(2.5f, 1.1f, 0.25f));
            M("Invisible", Color.clear);
        }

        static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 localPos, Vector3 localScale, string mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mats[mat];
            return go;
        }

        static GameObject Box(Transform parent, string name, Vector3 localPos, Vector3 size, string mat)
        {
            var go = Prim(PrimitiveType.Cube, parent, name, localPos, size, mat);
            go.isStatic = true;
            return go;
        }

        static void InvisibleWall(Transform parent, Vector3 pos, Vector3 size)
        {
            var go = new GameObject("Invisible Wall");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.AddComponent<BoxCollider>().size = size;
            go.isStatic = true;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

        static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[ForestCampBuilder] {target.GetType().Name} has no field '{field}'");
                return;
            }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void AddToBuildSettings()
        {
            var list = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path != ScenePath) list.Add(s);
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
