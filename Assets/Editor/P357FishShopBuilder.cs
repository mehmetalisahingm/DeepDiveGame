using System.Collections.Generic;
using System.IO;
using DeepDive.Composition;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeepDive.EditorTools
{
    // #357: bakes the enterable fish shop (Resources/CityKit/FishShop) from the Quaternius MegaKit modules (CC0), the supplied fish models and a few
    // procedural pieces: a scale and a till on the counter, two ice displays with the day's fish, nets and buckets, a chalk board, hanging lamps
    // that light at night. Same frame as the equipment store: origin at the ground centre of the FRONT wall's outer line, street at -Z, the shop
    // body to +Z (8 m wide x 8 m deep), door centred on X = 0, floor flush with the street. It is placed as a child of the EXISTING fish buyer
    // service point (ContinuousTownLayout), so the sale stays the FishBuyer service the host already runs; nothing here sells or pays.
    // DeepDive > P4.10 > Build fish shop prefab, or -executeMethod DeepDive.EditorTools.P357FishShopBuilder.Build
    public static class P357FishShopBuilder
    {
        public const string PrefabPath = P410EquipmentStoreBuilder.Folder + "/FishShop.prefab";
        private const string Fish = "Assets/DeepDive/Art/Resources/SuppliedKit/";

        public const float Width = 8f, Depth = 8f, Storey = 3.12f;
        public const float OpeningWidth = 2.6f, OpeningHeight = 2.6f;
        public const float WallOuter = -0.31f, WallInner = 0.09f;
        public const float CounterZ = 6.35f, CounterLength = 3.6f, CounterDepth = 0.7f;   // front 0.5 m from the customer point, back 0.4 m from the clerk
        public const float CustomerZ = 5.45f, KeeperZ = 7.15f;
        public const float DisplayX = 3.3f, DisplayZ0 = 1.8f, DisplayZ1 = 4.6f, DisplayDepth = 0.9f;

        private static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();
        private static readonly List<Renderer> Panes = new List<Renderer>(), Bulbs = new List<Renderer>();
        private static readonly List<Light> Lamps = new List<Light>();

        [MenuItem("DeepDive/P4.10/Build fish shop prefab")]
        public static void Build()
        {
            Cache.Clear(); Panes.Clear(); Bulbs.Clear(); Lamps.Clear();
            Directory.CreateDirectory(P410EquipmentStoreBuilder.Folder + "/Materials");
            AssetDatabase.Refresh();
            var root = new GameObject("FishShop");
            try
            {
                Shell(root.transform);
                Interior(root.transform);
                Collision(root.transform);
                Lights(root.transform);
                Anchors(root.transform);
                var lighting = root.AddComponent<DressingLighting>();
                lighting.Panes = Panes.ToArray(); lighting.Bulbs = Bulbs.ToArray(); lighting.Lamps = Lamps.ToArray();
                lighting.PaneDay = Mat("PaneDay", new Color(0.62f, 0.8f, 0.95f), 0.6f, new Color(0.3f, 0.42f, 0.55f));
                lighting.PaneNight = Mat("PaneNight", new Color(1f, 0.82f, 0.5f), 0.4f, new Color(1.6f, 1.15f, 0.55f));   // warm shop light at night
                lighting.BulbOn = Mat("BulbOn", new Color(1f, 0.92f, 0.7f), 0.5f, new Color(2.2f, 1.75f, 1.1f));
                lighting.BulbOff = Mat("BulbOff", new Color(0.9f, 0.86f, 0.72f), 0.5f);
                lighting.LampIntensity = 1.6f;
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log("P357_FISH_SHOP_BUILT " + PrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
        }

        // ---- helpers --------------------------------------------------------------------------------------------

        private static Material Mat(string name, Color color, float smoothness = 0.2f, Color? emission = null)
        {
            if (Cache.TryGetValue(name, out var cached)) return cached;
            var path = P410EquipmentStoreBuilder.Folder + "/Materials/Fish_" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue) { material.EnableKeyword("_EMISSION"); material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; material.SetColor("_EmissionColor", emission.Value); }
            else material.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(material);
            Cache[name] = material;
            return material;
        }

        private static Material Kit(string name) => P410EquipmentStoreBuilder.Kit(name);
        private static Transform Empty(Transform parent, string name, Vector3 position, float yaw = 0f) => P410EquipmentStoreBuilder.Empty(parent, name, position, yaw);
        private static GameObject Part(Transform parent, string model, Vector3 position, float yaw = 0f, Vector3? scale = null) => P410EquipmentStoreBuilder.Part(parent, model, position, yaw, scale);
        private static GameObject Cube(Transform parent, string name, Vector3 position, Vector3 size, Material material, Vector3? euler = null) =>
            P410EquipmentStoreBuilder.Prim(parent, PrimitiveType.Cube, name, position, size, material, euler);
        private static GameObject Prim(Transform parent, PrimitiveType type, string name, Vector3 position, Vector3 size, Material material, Vector3? euler = null) =>
            P410EquipmentStoreBuilder.Prim(parent, type, name, position, size, material, euler);

        private static void Box(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.AddComponent<BoxCollider>().size = size;
        }

        private static void Text(Transform parent, string name, Vector3 position, float yaw, string value, float size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = value;
            mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center;
            mesh.characterSize = size; mesh.fontSize = 100; mesh.color = color;
            go.AddComponent<DepthTestedText>();
        }

        // A supplied fish model laid on its side on the ice, fitted to `length` metres; colliders and every behaviour stripped (it is a look).
        private static void LayFish(Transform parent, string id, Vector3 position, float length, float yaw)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Fish + id + ".prefab");
            if (asset == null) throw new FileNotFoundException("P357_FISH_MODEL_MISSING " + id);
            var wrapper = new GameObject(id + "_OnIce").transform;
            wrapper.SetParent(parent, false);
            var fish = (GameObject)PrefabUtility.InstantiatePrefab(asset, wrapper);
            foreach (var c in fish.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var a in fish.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            fish.transform.localRotation = Quaternion.Euler(0f, 0f, 90f) * fish.transform.localRotation;   // on its side
            var renderers = fish.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            var longest = Mathf.Max(bounds.size.x, bounds.size.z);
            var scale = length / Mathf.Max(0.01f, longest);
            wrapper.localScale = Vector3.one * scale;
            wrapper.localRotation = Quaternion.Euler(0f, yaw, 0f);
            // rest its lowest point on the ice
            wrapper.localPosition = position - new Vector3(0f, (bounds.min.y - wrapper.position.y) * scale, 0f);
        }

        // ---- shell ----------------------------------------------------------------------------------------------

        private static void Shell(Transform root)
        {
            var shell = Empty(root, "Shell", Vector3.zero);
            const float half = Width * 0.5f;                       // 4
            const float piece = (Width - OpeningWidth) * 0.5f;     // 2.7 m of front wall each side of the opening
            const float module = piece * 0.5f;                     // two 1.35 m modules per side
            var sx = new Vector3(module / 2f, 1f, 1f);

            // Ground floor front: a display window and a plain module each side of the 2.6 m door
            Part(shell, "Wall_Plaster_Window_Wide_Flat", new Vector3(-half + module * 0.5f, 0f, 0f), 0f, sx);
            Part(shell, "Wall_Plaster_Straight", new Vector3(-half + module * 1.5f, 0f, 0f), 0f, sx);
            Part(shell, "Wall_Plaster_Straight", new Vector3(half - module * 1.5f, 0f, 0f), 0f, sx);
            Part(shell, "Wall_Plaster_Window_Wide_Flat", new Vector3(half - module * 0.5f, 0f, 0f), 0f, sx);
            foreach (var side in new[] { -1f, 1f })
            {
                Part(shell, "Window_Wide_Flat1", new Vector3(side * (half - module * 0.5f), 0f, 0f), 0f, sx);
                // A pane just inside each display window: pale by day, warm at night (the shop's light reaching the street)
                var pane = Cube(shell, "WindowGlow", new Vector3(side * (half - module * 0.5f), 1.45f, 0.12f), new Vector3(module * 0.82f, 1.15f, 0.02f), Mat("PaneDay", new Color(0.62f, 0.8f, 0.95f), 0.6f, new Color(0.3f, 0.42f, 0.55f)));
                Panes.Add(pane.GetComponent<Renderer>());
            }
            var bandHeight = Storey - OpeningHeight;
            Part(shell, "Wall_Plaster_Straight", new Vector3(0f, OpeningHeight, 0f), 0f, new Vector3(OpeningWidth / 2f, bandHeight / Storey, 1f));
            Cube(shell, "Lintel", new Vector3(0f, OpeningHeight - 0.09f, -0.11f), new Vector3(OpeningWidth + 0.3f, 0.18f, 0.5f), Kit("MI_WoodTrim"));
            foreach (var side in new[] { -1f, 1f })
                Cube(shell, "Jamb" + (side < 0 ? "L" : "R"), new Vector3(side * (OpeningWidth * 0.5f + 0.06f), OpeningHeight * 0.5f, -0.11f), new Vector3(0.12f, OpeningHeight, 0.46f), Kit("MI_WoodTrim"));

            // Striped awning over the front and the sign board above it
            var stripeA = Mat("AwningBlue", new Color(0.16f, 0.4f, 0.62f), 0.15f);
            var stripeB = Mat("AwningWhite", new Color(0.93f, 0.93f, 0.9f), 0.15f);
            for (var i = 0; i < 8; i++)
                Cube(shell, "Awning", new Vector3(-half + 0.5f + i, 2.78f, -0.75f), new Vector3(1.0f, 0.05f, 1.0f), i % 2 == 0 ? stripeA : stripeB, new Vector3(-16f, 0f, 0f));
            Cube(shell, "SignBoard", new Vector3(0f, Storey + 0.5f, -0.4f), new Vector3(2.8f, 0.7f, 0.12f), Mat("Sign", new Color(0.12f, 0.3f, 0.48f), 0.3f));
            Text(shell, "SignText", new Vector3(0f, Storey + 0.5f, -0.48f), 0f, "BALIKCI", 0.062f, new Color(0.97f, 0.93f, 0.8f));
            // A wooden fish hanging from a bracket beside the door, readable from along the street
            var bracket = Empty(shell, "FishSign", new Vector3(OpeningWidth * 0.5f + 0.5f, 2.35f, -0.65f));
            Cube(bracket, "Arm", new Vector3(0f, 0.25f, 0.25f), new Vector3(0.06f, 0.06f, 0.6f), Kit("MI_MetalOrnaments"));
            Prim(bracket, PrimitiveType.Sphere, "Body", new Vector3(0f, 0f, 0f), new Vector3(0.08f, 0.32f, 0.7f), Mat("SignFish", new Color(0.85f, 0.55f, 0.2f), 0.3f));
            Cube(bracket, "Tail", new Vector3(0f, 0f, 0.42f), new Vector3(0.06f, 0.3f, 0.2f), Mat("SignFish", new Color(0.85f, 0.55f, 0.2f), 0.3f), new Vector3(45f, 0f, 0f));

            // Sides and back (2 m modules), wood floor, ceiling
            for (var i = 0; i < 4; i++)
            {
                Part(shell, i == 1 ? "Wall_Plaster_Window_Wide_Flat" : "Wall_Plaster_Straight", new Vector3(-half, 0f, 1f + 2f * i), 90f);
                Part(shell, i == 1 ? "Wall_Plaster_Window_Wide_Flat" : "Wall_Plaster_Straight", new Vector3(half, 0f, 1f + 2f * i), -90f);
            }
            for (var i = -1; i <= 2; i++) Part(shell, "Wall_Plaster_Straight", new Vector3(-1f + 2f * i - 0f, 0f, Depth), 180f);
            for (var x = -3; x <= 3; x += 2)
                for (var z = 1; z <= 7; z += 2) Part(shell, "Floor_WoodDark", new Vector3(x, 0f, z));
            Cube(shell, "Ceiling", new Vector3(0f, Storey - 0.1f, Depth * 0.5f), new Vector3(Width - 0.1f, 0.2f, Depth - 0.1f), Kit("MI_Plaster"));

            // Upper storey (closed): windows to the street, plain elsewhere
            for (var i = -1; i <= 2; i++)
            {
                var x = -1f + 2f * i - 0f;
                Part(shell, "Wall_Plaster_Window_Wide_Flat", new Vector3(x - 1f + 1f, Storey, 0f));
                Part(shell, "Window_Wide_Flat1", new Vector3(x, Storey, 0f));
                Part(shell, "Wall_Plaster_Straight", new Vector3(x, Storey, Depth), 180f);
            }
            for (var i = 0; i < 4; i++)
            {
                Part(shell, "Wall_Plaster_Straight", new Vector3(-half, Storey, 1f + 2f * i), 90f);
                Part(shell, "Wall_Plaster_Straight", new Vector3(half, Storey, 1f + 2f * i), -90f);
            }
            foreach (var x in new[] { -half, half })
                foreach (var z in new[] { -0.1f, Depth + 0.1f })
                {
                    Part(shell, "Corner_Exterior_Wood", new Vector3(x, 0f, z));
                    Part(shell, "Corner_Exterior_Wood", new Vector3(x, Storey, z));
                }
            // Roof: the tile module fitted to the 8 m building (ridge front to back), gables front and back
            P4SharedHouseBuilder.Fit(shell, "Roof_RoundTiles_8x12", new Vector3(0f, Storey * 2f - 0.02f, Depth * 0.5f), new Vector3(Width + 0.8f, 3.0f, Depth + 0.6f), 0f, true);
            P4SharedHouseBuilder.Fit(shell, "Roof_Front_Brick8", new Vector3(0f, Storey * 2f - 0.02f, -0.1f), new Vector3(Width + 0.4f, 3.0f, 0.5f), 0f);
            P4SharedHouseBuilder.Fit(shell, "Roof_Front_Brick8", new Vector3(0f, Storey * 2f - 0.02f, Depth + 0.1f), new Vector3(Width + 0.4f, 3.0f, 0.5f), 180f);
        }

        // ---- interior -------------------------------------------------------------------------------------------

        private static void Interior(Transform root)
        {
            var inside = Empty(root, "Interior", Vector3.zero);
            var wood = Kit("MI_WoodTrim");
            var ice = Mat("Ice", new Color(0.86f, 0.95f, 1f), 0.85f, new Color(0.08f, 0.12f, 0.16f));
            var steel = Mat("Steel", new Color(0.7f, 0.74f, 0.78f), 0.7f);

            // Counter across the back: wooden body, zinc top, the scale on the left, the till box on the right
            var counter = Empty(inside, "Counter", new Vector3(0f, 0f, CounterZ));
            Cube(counter, "Body", new Vector3(0f, 0.48f, 0f), new Vector3(CounterLength, 0.96f, CounterDepth), wood);
            Cube(counter, "Top", new Vector3(0f, 0.98f, 0f), new Vector3(CounterLength + 0.1f, 0.05f, CounterDepth + 0.1f), steel);
            var scale = Empty(counter, "Scale", new Vector3(-1.1f, 1.0f, 0f));
            Cube(scale, "Base", new Vector3(0f, 0.06f, 0f), new Vector3(0.42f, 0.12f, 0.34f), Mat("ScaleBody", new Color(0.86f, 0.2f, 0.18f), 0.4f));
            Cube(scale, "Pan", new Vector3(0f, 0.14f, 0f), new Vector3(0.46f, 0.02f, 0.38f), steel);
            Prim(scale, PrimitiveType.Cylinder, "Dial", new Vector3(0f, 0.38f, 0.17f), new Vector3(0.3f, 0.02f, 0.3f), Mat("Dial", new Color(0.97f, 0.97f, 0.93f), 0.5f), new Vector3(90f, 0f, 0f));
            Cube(scale, "Needle", new Vector3(0.03f, 0.42f, 0.155f), new Vector3(0.015f, 0.12f, 0.005f), Mat("Needle", new Color(0.1f, 0.1f, 0.1f), 0.3f), new Vector3(0f, 0f, -25f));
            Cube(scale, "Post", new Vector3(0f, 0.25f, 0.17f), new Vector3(0.05f, 0.22f, 0.05f), steel);
            Cube(counter, "Till", new Vector3(1.15f, 1.12f, 0.05f), new Vector3(0.42f, 0.24f, 0.32f), Mat("Till", new Color(0.2f, 0.22f, 0.26f), 0.5f));
            Cube(counter, "Paper", new Vector3(0.3f, 1.01f, -0.1f), new Vector3(0.5f, 0.01f, 0.35f), Mat("Paper", new Color(0.92f, 0.88f, 0.78f), 0.1f));

            // Two ice displays along the side walls with the day's fish on them
            var fishIds = new[] { "SeaBass", "RedSnapper", "Tuna", "Grouper", "CoastalFish" };
            foreach (var side in new[] { -1f, 1f })
            {
                var display = Empty(inside, side < 0 ? "IceDisplayWest" : "IceDisplayEast", new Vector3(side * DisplayX, 0f, (DisplayZ0 + DisplayZ1) * 0.5f));
                var length = DisplayZ1 - DisplayZ0;
                Cube(display, "Body", new Vector3(0f, 0.38f, 0f), new Vector3(DisplayDepth, 0.76f, length), wood);
                Cube(display, "Lip", new Vector3(-side * (DisplayDepth * 0.5f - 0.02f), 0.86f, 0f), new Vector3(0.05f, 0.18f, length), steel);
                Cube(display, "Ice", new Vector3(0f, 0.82f, 0f), new Vector3(DisplayDepth - 0.1f, 0.1f, length - 0.1f), ice, new Vector3(0f, 0f, side * 8f));
                for (var i = 0; i < 5; i++)
                {
                    var z = -length * 0.5f + 0.35f + i * (length - 0.7f) / 4f;
                    LayFish(display, fishIds[(i + (side < 0 ? 0 : 2)) % fishIds.Length], new Vector3(0f, 0.88f, z), 0.55f, 90f + side * 10f);
                }
                Cube(display, "PriceTag", new Vector3(-side * (DisplayDepth * 0.5f + 0.01f), 0.62f, 0f), new Vector3(0.02f, 0.14f, 0.5f), Mat("Paper", new Color(0.92f, 0.88f, 0.78f), 0.1f));
            }

            // Behind the counter: buckets and a crate on the floor, a net and a hanging rope on the back wall
            foreach (var x in new[] { -2.6f, 2.6f })
            {
                Prim(inside, PrimitiveType.Cylinder, "Bucket", new Vector3(x, 0.22f, 7.45f), new Vector3(0.36f, 0.22f, 0.36f), Mat("Bucket", new Color(0.35f, 0.5f, 0.62f), 0.4f));
                Prim(inside, PrimitiveType.Cylinder, "BucketIce", new Vector3(x, 0.45f, 7.45f), new Vector3(0.32f, 0.01f, 0.32f), ice);
            }
            Part(inside, "Prop_Crate", new Vector3(3.2f, 0f, 7.35f), 10f, Vector3.one * 0.55f);
            var net = Empty(inside, "Net", new Vector3(0f, 1.9f, Depth - 0.12f));
            var netMat = Mat("Net", new Color(0.4f, 0.32f, 0.2f), 0.1f);
            for (var i = 0; i < 9; i++) Cube(net, "Strand", new Vector3(-1.6f + i * 0.4f, 0f, 0f), new Vector3(0.02f, 1.1f, 0.02f), netMat);
            for (var i = 0; i < 5; i++) Cube(net, "Strand", new Vector3(0f, -0.5f + i * 0.25f, 0f), new Vector3(3.3f, 0.02f, 0.02f), netMat);
            Prim(net, PrimitiveType.Sphere, "Float", new Vector3(-1.2f, -0.6f, -0.05f), new Vector3(0.14f, 0.14f, 0.14f), Mat("Float", new Color(0.95f, 0.45f, 0.15f), 0.4f));
            Prim(net, PrimitiveType.Sphere, "Float", new Vector3(0.9f, -0.62f, -0.05f), new Vector3(0.14f, 0.14f, 0.14f), Mat("Float", new Color(0.95f, 0.45f, 0.15f), 0.4f));

            // Chalk board by the door (a look; the price comes from the host's sale)
            var board = Empty(inside, "ChalkBoard", new Vector3(-(Width * 0.5f - 0.12f), 1.7f, 1.0f), 90f);
            Cube(board, "Frame", Vector3.zero, new Vector3(1.1f, 0.8f, 0.05f), wood);
            Cube(board, "Slate", new Vector3(0f, 0f, 0.03f), new Vector3(1.0f, 0.7f, 0.02f), Mat("Slate", new Color(0.12f, 0.16f, 0.14f), 0.2f));
            Text(board, "BoardText", new Vector3(0f, 0.08f, 0.05f), 180f, "GUNUN AVI\nTEZGAHA GETIR", 0.028f, new Color(0.92f, 0.92f, 0.88f));
            Cube(inside, "DoorMat", new Vector3(0f, 0.02f, 0.9f), new Vector3(2.0f, 0.02f, 1.1f), Mat("DoorMat", new Color(0.18f, 0.32f, 0.42f), 0.1f));
        }

        // ---- collision, lights, anchors ----------------------------------------------------------------------------

        private static void Collision(Transform root)
        {
            var c = Empty(root, "Collision", Vector3.zero);
            const float half = Width * 0.5f;
            const float piece = (Width - OpeningWidth) * 0.5f;
            const float thick = WallInner - WallOuter;
            const float wallMid = (WallInner + WallOuter) * 0.5f;
            const float reach = half - WallOuter;
            Box(c, "Floor", new Vector3(0f, -0.1f, Depth * 0.5f), new Vector3(Width + 0.8f, 0.2f, Depth + 0.8f));
            Box(c, "FrontLeft", new Vector3(-reach + (piece + (reach - half)) * 0.5f, Storey * 0.5f, wallMid), new Vector3(piece + (reach - half), Storey, thick));
            Box(c, "FrontRight", new Vector3(reach - (piece + (reach - half)) * 0.5f, Storey * 0.5f, wallMid), new Vector3(piece + (reach - half), Storey, thick));
            Box(c, "Lintel", new Vector3(0f, (OpeningHeight + Storey) * 0.5f, wallMid), new Vector3(OpeningWidth, Storey - OpeningHeight, thick));
            Box(c, "Back", new Vector3(0f, Storey * 0.5f, Depth - wallMid), new Vector3(reach * 2f, Storey, thick));
            Box(c, "Left", new Vector3(-half + wallMid, Storey * 0.5f, Depth * 0.5f), new Vector3(thick, Storey, Depth));
            Box(c, "Right", new Vector3(half - wallMid, Storey * 0.5f, Depth * 0.5f), new Vector3(thick, Storey, Depth));
            Box(c, "Counter", new Vector3(0f, 0.5f, CounterZ), new Vector3(CounterLength + 0.1f, 1.0f, CounterDepth + 0.1f));
            foreach (var side in new[] { -1f, 1f })
                Box(c, side < 0 ? "IceDisplayWest" : "IceDisplayEast", new Vector3(side * DisplayX, 0.45f, (DisplayZ0 + DisplayZ1) * 0.5f), new Vector3(DisplayDepth, 0.9f, DisplayZ1 - DisplayZ0));
        }

        private static void Lights(Transform root)
        {
            var lights = Empty(root, "Lights", Vector3.zero);
            foreach (var z in new[] { 2.4f, 5.4f })
            {
                var lamp = Empty(lights, "Pendant", new Vector3(0f, Storey - 0.2f, z));
                Prim(lamp, PrimitiveType.Cylinder, "Cord", new Vector3(0f, -0.12f, 0f), new Vector3(0.02f, 0.12f, 0.02f), Kit("MI_MetalOrnaments"));
                Prim(lamp, PrimitiveType.Cylinder, "Shade", new Vector3(0f, -0.3f, 0f), new Vector3(0.55f, 0.07f, 0.55f), Mat("Shade", new Color(0.16f, 0.4f, 0.62f), 0.3f));
                var bulb = Prim(lamp, PrimitiveType.Sphere, "Bulb", new Vector3(0f, -0.4f, 0f), new Vector3(0.22f, 0.22f, 0.22f), Mat("BulbOff", new Color(0.9f, 0.86f, 0.72f), 0.5f));
                Bulbs.Add(bulb.GetComponent<Renderer>());
                // A dim daylight fill is always on (the store has the same); the warm pendant light joins at night through DressingLighting
                var light = new GameObject("PendantLight").AddComponent<Light>();
                light.transform.SetParent(lamp, false);
                light.transform.localPosition = new Vector3(0f, -0.55f, 0f);
                light.type = LightType.Point; light.color = new Color(1f, 0.85f, 0.62f); light.range = 6.5f;
                light.intensity = 0f; light.shadows = LightShadows.None; light.enabled = false;
                Lamps.Add(light);
            }
            var fill = new GameObject("DayFill").AddComponent<Light>();
            fill.transform.SetParent(lights, false);
            fill.transform.localPosition = new Vector3(0f, Storey - 0.5f, 4f);
            fill.type = LightType.Point; fill.color = new Color(1f, 0.95f, 0.85f); fill.range = 7f; fill.intensity = 0.6f; fill.shadows = LightShadows.None;
        }

        private static void Anchors(Transform root)
        {
            var anchors = Empty(root, "Anchors", Vector3.zero);
            var layout = root.gameObject.AddComponent<ServiceBuildingLayout>();
            layout.Entrance = Empty(anchors, "Entrance", new Vector3(0f, 0f, WallOuter - 0.05f));
            layout.Threshold = Empty(anchors, "Threshold", new Vector3(0f, 0f, (WallOuter + WallInner) * 0.5f));
            layout.CustomerPoint = Empty(anchors, "CustomerPoint", new Vector3(0f, 0f, CustomerZ));
            layout.ShopkeeperPoint = Empty(anchors, "ShopkeeperPoint", new Vector3(0f, 0f, KeeperZ), 180f);
            layout.ExitPoint = Empty(anchors, "ExitPoint", new Vector3(0f, 0f, -1.2f), 180f);
            // Four waiting spots on the free floor between the displays, off the door line and the counter front
            layout.Waiting = new[]
            {
                Empty(anchors, "Waiting0", new Vector3(-1.5f, 0f, 2.6f)), Empty(anchors, "Waiting1", new Vector3(1.5f, 0f, 2.6f)),
                Empty(anchors, "Waiting2", new Vector3(-1.5f, 0f, 4.0f)), Empty(anchors, "Waiting3", new Vector3(1.5f, 0f, 4.0f))
            };
            layout.OpeningWidth = OpeningWidth;
            layout.OpeningHeight = OpeningHeight;
        }
    }
}
