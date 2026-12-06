using System.Collections.Generic;
using System.IO;
using DeepDive.Composition;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeepDive.EditorTools
{
    // #259: bakes the shared house's dressing (Resources/CityKit/SharedHouse) from the Quaternius MegaKit modules, the Shore kit props and a few
    // procedural pieces. Frame: origin = ContinuousTownLayout.HomeOrigin (floor centre), the open front looks to +Z. The house shell (four wall
    // blocks, slab, roof slab) and the physical targets (beds, storage, PC, anchors) are the town's: this adds ONLY collider-free visuals over/inside
    // them, and the tests prove it (no collider, nothing in the walking lanes, nothing outside the plot).
    // DeepDive > P4.10 > Build shared house dressing, or -executeMethod DeepDive.EditorTools.P4SharedHouseBuilder.Build
    public static class P4SharedHouseBuilder
    {
        public const string PrefabPath = P410EquipmentStoreBuilder.Folder + "/SharedHouse.prefab";
        private const string ShoreFolder = "Assets/DeepDive/Art/Resources/ShoreKit/";
        private const string SuppliedFolder = "Assets/DeepDive/Art/Resources/SuppliedKit/";

        // The room, as the town builds it (HomeLeft/Right/Back are 0.35 m blocks centred on +-6 m).
        public const float Inner = 5.825f;      // inner face of the side and back walls
        public const float Outer = 6.175f;      // outer face
        public const float RoofUnder = 2.95f;   // underside of the flat roof slab
        public const float RoofTop = 3.25f;     // top of the flat roof slab
        public const float FrontZ = 6f;         // the open front line

        private static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();
        private static readonly List<Renderer> Panes = new List<Renderer>();
        private static readonly List<Renderer> Bulbs = new List<Renderer>();
        private static readonly List<Renderer> Screens = new List<Renderer>();
        private static readonly List<Light> Lamps = new List<Light>();

        [MenuItem("DeepDive/P4.10/Build shared house dressing")]
        public static void Build()
        {
            Cache.Clear(); Panes.Clear(); Bulbs.Clear(); Screens.Clear(); Lamps.Clear();
            Directory.CreateDirectory(P410EquipmentStoreBuilder.Folder + "/Materials");
            AssetDatabase.Refresh();
            var root = new GameObject("SharedHouse");
            try
            {
                Exterior(Group(root.transform, "Exterior"));
                Interior(Group(root.transform, "Interior"));
                Beds(Group(root.transform, "Beds"));
                PcCorner(Group(root.transform, "PcCorner"));
                var lighting = root.AddComponent<DressingLighting>();
                lighting.Panes = Panes.ToArray(); lighting.Bulbs = Bulbs.ToArray(); lighting.Screens = Screens.ToArray(); lighting.Lamps = Lamps.ToArray();
                lighting.PaneDay = WindowGlass();
                lighting.PaneNight = Mat("PaneNight", new Color(0.05f, 0.08f, 0.16f), 0.7f, new Color(0.02f, 0.04f, 0.1f));
                lighting.BulbOn = Mat("BulbOn", new Color(1f, 0.92f, 0.7f), 0.5f, new Color(2.2f, 1.75f, 1.1f));
                lighting.BulbOff = Mat("BulbOff", new Color(0.9f, 0.86f, 0.72f), 0.5f);
                lighting.ScreenDay = Mat("ScreenDay", new Color(0.1f, 0.35f, 0.45f), 0.6f, new Color(0.12f, 0.5f, 0.65f));
                lighting.ScreenNight = Mat("ScreenNight", new Color(0.25f, 0.75f, 0.9f), 0.6f, new Color(0.5f, 1.6f, 2.0f));
                lighting.LampIntensity = 2.1f;
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log("P259_HOUSE_BUILT " + PrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
        }

        // ---- helpers ------------------------------------------------------------------------------------------

        private static Transform Group(Transform parent, string name) => P410EquipmentStoreBuilder.Empty(parent, name, Vector3.zero);
        private static Material Kit(string name) => P410EquipmentStoreBuilder.Kit(name);

        internal static Material Mat(string name, Color color, float smoothness = 0.2f, Color? emission = null)
        {
            if (Cache.TryGetValue(name, out var cached)) return cached;
            var path = P410EquipmentStoreBuilder.Folder + "/Materials/Home_" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue) { material.EnableKeyword("_EMISSION"); material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; material.SetColor("_EmissionColor", emission.Value); }
            EditorUtility.SetDirty(material);
            Cache[name] = material;
            return material;
        }

        private static GameObject Prim(Transform parent, PrimitiveType type, string name, Vector3 position, Vector3 scale, Material material, Vector3? euler = null) =>
            P410EquipmentStoreBuilder.Prim(parent, type, name, position, scale, material, euler);

        private static GameObject Cube(Transform parent, string name, Vector3 position, Vector3 size, Material material, Vector3? euler = null) =>
            Prim(parent, PrimitiveType.Cube, name, position, size, material, euler);

        private static Material WindowGlass() =>
            Mat("PaneDay", new Color(.56f, .73f, .78f), .55f, new Color(.19f, .27f, .30f));

        // A model that is measured and then fitted: its renderer bounds are scaled (on a wrapper, never on the FBX root) to `size`, and its bottom
        // centre is put at `bottomCenter`. Used where the module's native size is not known (roof, chimney, props).
        internal static GameObject Fit(Transform parent, string model, Vector3 bottomCenter, Vector3 size, float yaw = 0f, bool longAlongZ = false)
        {
            var wrapper = new GameObject(model + "_Fit");
            wrapper.transform.SetParent(parent, false);
            var part = P410EquipmentStoreBuilder.Part(wrapper.transform, model, Vector3.zero, yaw);
            var bounds = Measure(wrapper.transform);
            if (longAlongZ && bounds.size.z < bounds.size.x)
            {
                part.transform.localRotation = Quaternion.Euler(0f, yaw + 90f, 0f) * AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DeepDive/Art/MegaKit/Models/" + model + ".fbx").transform.localRotation;
                bounds = Measure(wrapper.transform);
            }
            Debug.Log($"P259_MODEL {model} native size {bounds.size.x:0.00} x {bounds.size.y:0.00} x {bounds.size.z:0.00}");
            var scale = new Vector3(size.x / bounds.size.x, size.y / bounds.size.y, size.z > 0f ? size.z / bounds.size.z : size.x / bounds.size.x);
            wrapper.transform.localScale = scale;
            // bounds are in the (unscaled) parent frame: recentre so the bottom centre lands on the requested point
            wrapper.transform.localPosition = bottomCenter - new Vector3(bounds.center.x * scale.x, bounds.min.y * scale.y, bounds.center.z * scale.z);
            return wrapper;
        }

        private static Bounds Measure(Transform t)
        {
            var renderers = t.GetComponentsInChildren<Renderer>();
            var bounds = new Bounds(renderers[0].bounds.center, Vector3.zero);
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            // Fit is used in unrotated, unit-scale art groups. Measure relative
            // to the wrapper's origin, including when the group is in the town.
            bounds.center -= t.position;
            return bounds;
        }

        private static GameObject Shore(Transform parent, string id, Vector3 position, float yaw = 0f, float scale = 1f)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(ShoreFolder + id + ".prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one * scale;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            return go;
        }

        // ---- exterior -------------------------------------------------------------------------------------------

        private static void Exterior(Transform ex)
        {
            // Plaster skin over the three solid walls (the wall blocks keep the physics): 2 m modules, inner face flush with the block's outer face.
            var skin = Group(ex, "WallSkin");
            for (var i = -5; i <= 5; i += 2)
            {
                P410EquipmentStoreBuilder.Part(skin, "Wall_Plaster_Straight", new Vector3(-Outer - 0.09f, 0f, i), 90f);
                P410EquipmentStoreBuilder.Part(skin, "Wall_Plaster_Straight", new Vector3(Outer + 0.09f, 0f, i), -90f);
                P410EquipmentStoreBuilder.Part(skin, "Wall_Plaster_Straight", new Vector3(i, 0f, -Outer - 0.09f), 0f);
            }
            var wood = Kit("MI_WoodTrim");
            // Corner posts, a stone plinth and a cornice
            var frame = Group(ex, "Frame");
            foreach (var x in new[] { -1f, 1f })
                foreach (var z in new[] { -1f, 1f })
                    Cube(frame, "Post", new Vector3(x * 6.3f, 1.6f, z * 6.3f), new Vector3(0.34f, 3.3f, 0.34f), wood);
            Cube(frame, "PlinthBack", new Vector3(0f, 0.18f, -6.55f), new Vector3(13.0f, 0.36f, 0.3f), Kit("MI_RockTrim"));
            Cube(frame, "PlinthLeft", new Vector3(-6.55f, 0.18f, 0f), new Vector3(0.3f, 0.36f, 13.0f), Kit("MI_RockTrim"));
            Cube(frame, "PlinthRight", new Vector3(6.55f, 0.18f, 0f), new Vector3(0.3f, 0.36f, 13.0f), Kit("MI_RockTrim"));
            Cube(frame, "CorniceBack", new Vector3(0f, 3.12f, -6.45f), new Vector3(13.0f, 0.22f, 0.3f), wood);
            Cube(frame, "CorniceLeft", new Vector3(-6.45f, 3.12f, 0f), new Vector3(0.3f, 0.22f, 13.0f), wood);
            Cube(frame, "CorniceRight", new Vector3(6.45f, 3.12f, 0f), new Vector3(0.3f, 0.22f, 13.0f), wood);

            // Outside windows: a frame, a pane that follows the day, shutters and a flower box (side walls, over the skin)
            foreach (var z in new[] { -1.6f, 1.6f })
            {
                OutsideWindow(frame, new Vector3(-Outer - 0.5f, 1.75f, z), -90f);
                OutsideWindow(frame, new Vector3(Outer + 0.5f, 1.75f, z), 90f);
            }
            foreach (var x in new[] { -2.9f, 2.9f }) OutsideWindow(frame, new Vector3(x, 1.75f, -Outer - 0.5f), 180f);

            // Pitched tile roof on the flat slab, gables front and back
            var roof = Group(ex, "Roof");
            var eave = Fit(roof, "Roof_RoundTiles_8x12", new Vector3(0f, RoofTop - 0.02f, 0f), new Vector3(13.4f, 3.4f, 13.6f), 0f, true);
            var apex = RoofTop - 0.02f + 3.4f;
            Fit(roof, "Roof_Front_Brick8", new Vector3(0f, RoofTop - 0.02f, -6.55f), new Vector3(13.0f, 3.4f, 0.6f), 0f);
            Fit(roof, "Roof_Front_Brick8", new Vector3(0f, RoofTop - 0.02f, 6.55f), new Vector3(13.0f, 3.4f, 0.6f), 180f);
            // Chimney, sunk into the slope so it never floats
            var slopeAt = RoofTop + (apex - RoofTop) * (1f - 3.2f / 6.7f);
            Fit(roof, "Prop_Chimney", new Vector3(3.2f, slopeAt - 0.35f, -2.8f), new Vector3(1.0f, 2.0f, 1.0f));

            FrontFacade(Group(ex, "FrontFacade"));

            // Porch: fascia, posts, a sign and two lanterns over the doorway.
            var porch = Group(ex, "Porch");
            Cube(porch, "Fascia", new Vector3(0f, 2.98f, 6.02f), new Vector3(12.7f, 0.3f, 0.22f), wood);
            foreach (var x in new[] { -6.3f, 6.3f }) Cube(porch, "PorchPost", new Vector3(x, 1.6f, 6.3f), new Vector3(0.3f, 3.2f, 0.3f), wood);
            PorchRoof(porch);
            var sign = Mat("SignBoard", new Color(.12f, .26f, .30f), .22f);
            Cube(porch, "SignBack", new Vector3(0f, 2.58f, 6.20f), new Vector3(2.88f, .57f, .10f), wood);
            Cube(porch, "SignBoard", new Vector3(0f, 2.58f, 6.26f), new Vector3(2.73f, .44f, .05f), sign);
            var brass = Mat("Brass", new Color(.44f, .31f, .16f), .36f);
            foreach (var x in new[] { -1.30f, 1.30f })
                Prim(porch, PrimitiveType.Sphere, "SignRivet", new Vector3(x, 2.58f, 6.29f), Vector3.one * .045f, brass);
            var text = new GameObject("SignText");
            text.transform.SetParent(porch, false);
            text.transform.localPosition = new Vector3(0f, 2.58f, 6.30f);
            text.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // a TextMesh reads along +Z; this one is read from the street (looking -Z)
            var mesh = text.AddComponent<TextMesh>();
            mesh.text = "ORTAK EV";
            text.AddComponent<DepthTestedText>();
            mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center;
            mesh.characterSize = 0.039f; mesh.fontSize = 100; mesh.color = new Color(0.98f, 0.94f, 0.82f);
            foreach (var x in new[] { -4f, 4f }) Lantern(porch, new Vector3(x, 2.5f, 6.15f), 1.2f);

            // Outside the right wall: a bench and gear, the shore props that make it a fisher's house
            var props = Group(ex, "Props");
            Shore(props, "shore-prop-barrel", new Vector3(-6.95f, 0f, -3.2f), 20f);
            Shore(props, "shore-prop-bucket-fishes", new Vector3(-6.9f, 0f, -2.2f), 70f);
            Shore(props, "shore-prop-chest", new Vector3(6.95f, 0f, -3.4f), -10f);
            Shore(props, "shore-prop-anchor", new Vector3(6.9f, 0f, 3.4f), 120f, 0.8f);
        }

        private static void FrontFacade(Transform facade)
        {
            facade.localPosition = new Vector3(0f, 0f, FrontZ);
            const float half = HomeEntrance.HalfOpening;
            const float width = HomeEntrance.HalfFacade - half;
            const float height = HomeEntrance.FacadeHeight;
            const float clearance = HomeEntrance.OpeningHeight;
            var timber = Kit("MI_WoodTrim");
            var lime = Kit("MI_Plaster");
            var stone = Kit("MI_RockTrim");
            var doorPaint = Mat("DoorPaint", new Color(.16f, .34f, .35f), .30f);
            var panels = Mat("DoorPanels", new Color(.23f, .42f, .41f), .28f);
            var brass = Mat("Brass", new Color(.44f, .31f, .16f), .36f);
            Cube(facade, "PlasteredLintel", new Vector3(0f, (height + clearance) * .5f, 0f),
                new Vector3(half * 2f, height - clearance, HomeEntrance.Thickness), lime);
            Cube(facade, "DoorHeader", new Vector3(0f, clearance + .09f, .12f),
                new Vector3(half * 2f + .21f, .19f, .19f), timber);

            foreach (var side in new[] { -1f, 1f })
            {
                var wing = side * (half + width * .5f);
                Cube(facade, "PlasteredWall", new Vector3(wing, height * .5f, 0f),
                    new Vector3(width, height, HomeEntrance.Thickness), lime);
                Cube(facade, "StoneBase", new Vector3(wing, .34f, .13f), new Vector3(width, .68f, .10f), stone);
                Cube(facade, "InteriorFootboard", new Vector3(wing, .13f, -.14f),
                    new Vector3(width, .24f, .05f), timber);
                Cube(facade, "DoorJamb", new Vector3(side * (half + .074f), clearance * .5f, .025f),
                    new Vector3(.15f, clearance, .29f), timber);
                OutsideWindow(facade, new Vector3(wing, 1.68f, .175f), 0f);
                InsideWindow(facade, new Vector3(wing, 1.68f, -.155f), 180f);

                var hinge = Group(facade, side < 0f ? "LeftHinge" : "RightHinge");
                hinge.localPosition = new Vector3(side * half, 0f, .035f);
                var center = -side * half * .5f;
                Cube(hinge, "PaintedLeaf", new Vector3(center, clearance * .5f, 0f),
                    new Vector3(half - .039f, clearance - .056f, .098f), doorPaint);
                for (var panel = 0; panel < 3; panel++)
                {
                    var x = center + (panel - 1) * .665f;
                    foreach (var face in new[] { -1f, 1f })
                        Cube(hinge, "RaisedPanel", new Vector3(x, .77f, face * .054f),
                            new Vector3(.60f, 1.1f, .022f), panels);
                    Cube(hinge, "UpperWoodFrame", new Vector3(x, 1.84f, 0f),
                        new Vector3(.60f, .67f, .115f), timber);
                    foreach (var face in new[] { -1f, 1f })
                    {
                        var pane = Cube(hinge, "DoorGlass", new Vector3(x, 1.84f, face * .063f),
                            new Vector3(.49f, .54f, .020f), WindowGlass());
                        Panes.Add(pane.GetComponent<Renderer>());
                    }
                }
                foreach (var face in new[] { -1f, 1f })
                    Prim(hinge, PrimitiveType.Sphere, "BrassHandle", new Vector3(-side * (half - .17f), 1.34f, face * .10f),
                        new Vector3(.075f, .068f, .112f), brass);
                foreach (var y in new[] { .46f, 1.22f, 2.13f })
                    Prim(hinge, PrimitiveType.Cylinder, "HingeKnuckle", new Vector3(-side * .025f, y, .025f),
                        new Vector3(.07f, .09f, .07f), brass);
            }
        }

        private static void PorchRoof(Transform porch)
        {
            var timber = Kit("MI_WoodTrim");
            var copper = Mat("PorchTrim", new Color(.18f, .32f, .30f), .28f);
            var tile = Kit("MI_RoundTiles");
            Cube(porch, "SlopedPorchCover", new Vector3(0f, 3.18f, 6.56f), new Vector3(12.9f, .09f, 1.02f),
                tile, new Vector3(8f, 0f, 0f));
            Cube(porch, "PorchGutter", new Vector3(0f, 3.06f, 7.01f), new Vector3(12.92f, .12f, .15f), copper);
            foreach (var x in new[] { -6.1f, 6.1f })
                Cube(porch, "CornerBrace", new Vector3(x, 2.77f, 6.30f), new Vector3(.13f, .65f, .13f),
                    timber, new Vector3(0f, 0f, x < 0 ? -41f : 41f));
            Cube(porch, "AtticWindowStone", new Vector3(0f, 4.56f, 6.88f), new Vector3(1.28f, 1.12f, .16f), Kit("MI_RockTrim"));
            var glass = Cube(porch, "AtticWindowGlass", new Vector3(0f, 4.58f, 6.977f), new Vector3(1.02f, .86f, .04f), WindowGlass());
            Panes.Add(glass.GetComponent<Renderer>());
            Cube(porch, "AtticWindowCrossbar", new Vector3(0f, 4.58f, 7.005f), new Vector3(1.04f, .065f, .025f), copper);
            Cube(porch, "AtticWindowMullion", new Vector3(0f, 4.58f, 7.005f), new Vector3(.065f, .88f, .025f), copper);
            Cube(porch, "AtticWindowSill", new Vector3(0f, 3.98f, 6.95f), new Vector3(1.41f, .10f, .25f), timber);
        }

        private static void OutsideWindow(Transform parent, Vector3 position, float yaw)
        {
            var w = Group(parent, "OutsideWindow");
            w.localPosition = position;
            w.localRotation = Quaternion.Euler(0f, yaw, 0f);   // local +Z looks away from the house
            var wood = Kit("MI_WoodTrim");
            Cube(w, "FrameTop", new Vector3(0f, 0.65f, 0f), new Vector3(1.6f, 0.1f, 0.12f), wood);
            Cube(w, "FrameBottom", new Vector3(0f, -0.62f, 0f), new Vector3(1.6f, 0.1f, 0.12f), wood);
            foreach (var x in new[] { -0.75f, 0.75f }) Cube(w, "FrameSide", new Vector3(x, 0f, 0f), new Vector3(0.1f, 1.3f, 0.12f), wood);
            var pane = Cube(w, "Pane", new Vector3(0f, 0f, -0.03f), new Vector3(1.42f, 1.15f, 0.03f), WindowGlass());
            Panes.Add(pane.GetComponent<Renderer>());
            Cube(w, "MullionV", new Vector3(0f, 0f, 0.01f), new Vector3(0.05f, 1.2f, 0.05f), wood);
            Cube(w, "MullionH", new Vector3(0f, 0f, 0.01f), new Vector3(1.45f, 0.05f, 0.05f), wood);
            foreach (var x in new[] { -1f, 1f }) Cube(w, "Shutter", new Vector3(x * 1.0f, 0f, 0.02f), new Vector3(0.42f, 1.32f, 0.06f), Mat("Shutter", new Color(0.18f, 0.42f, 0.5f), 0.2f));
            Cube(w, "Sill", new Vector3(0f, -0.72f, 0.1f), new Vector3(1.9f, 0.07f, 0.26f), wood);
            Cube(w, "FlowerBox", new Vector3(0f, -0.86f, 0.16f), new Vector3(1.5f, 0.22f, 0.26f), wood);
            var green = Mat("Leaf", new Color(0.22f, 0.5f, 0.24f), 0.15f);
            var colours = new[] { new Color(0.92f, 0.3f, 0.35f), new Color(0.98f, 0.82f, 0.3f), new Color(0.96f, 0.96f, 0.92f) };
            for (var i = 0; i < 7; i++)
            {
                var x = -0.62f + i * 0.207f;
                Prim(w, PrimitiveType.Sphere, "Leaf", new Vector3(x, -0.7f, 0.16f), new Vector3(0.2f, 0.2f, 0.2f), green);
                Prim(w, PrimitiveType.Sphere, "Bloom", new Vector3(x, -0.62f, 0.2f), new Vector3(0.09f, 0.09f, 0.09f), Mat("Bloom" + (i % 3), colours[i % 3], 0.3f));
            }
        }

        private static void Lantern(Transform parent, Vector3 position, float intensity)
        {
            var lantern = Group(parent, "Lantern");
            lantern.localPosition = position;
            Cube(lantern, "Cap", new Vector3(0f, 0.2f, 0f), new Vector3(0.3f, 0.06f, 0.3f), Kit("MI_MetalOrnaments"));
            Cube(lantern, "Base", new Vector3(0f, -0.2f, 0f), new Vector3(0.26f, 0.05f, 0.26f), Kit("MI_MetalOrnaments"));
            var bulb = Prim(lantern, PrimitiveType.Sphere, "Bulb", Vector3.zero, new Vector3(0.3f, 0.34f, 0.3f), Mat("BulbOff", new Color(0.9f, 0.86f, 0.72f), 0.5f));
            Bulbs.Add(bulb.GetComponent<Renderer>());
            var light = new GameObject("LanternLight").AddComponent<Light>();
            light.transform.SetParent(lantern, false);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.78f, 0.45f);
            light.range = 7f;
            light.intensity = 0f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            Lamps.Add(light);
        }

        // ---- interior -----------------------------------------------------------------------------------------------

        private static void Interior(Transform inside)
        {
            var wood = Kit("MI_WoodTrim");
            var plaster = Kit("MI_Plaster");

            // Wood floor: the slab's top is the walking surface, the planks lie 2 cm above it
            var floor = Group(inside, "Floor");
            for (var x = -5; x <= 5; x += 2)
                for (var z = -5; z <= 5; z += 2) P410EquipmentStoreBuilder.Part(floor, "Floor_WoodDark", new Vector3(x, 0.02f, z));

            // Wainscot, plaster band, skirting along the three walls
            var walls = Group(inside, "WallFinish");
            var oak = Mat("Wainscot", new Color(.22f, .36f, .34f), .26f);
            var cream = Mat("Plaster", new Color(0.93f, 0.88f, 0.76f), 0.05f);
            const float run = 11.6f;
            foreach (var side in new[] { -1f, 1f })
            {
                Cube(walls, "Wainscot", new Vector3(side * (Inner - 0.03f), 0.55f, 0f), new Vector3(0.06f, 1.1f, run), oak);
                Cube(walls, "Rail", new Vector3(side * (Inner - 0.06f), 1.12f, 0f), new Vector3(0.1f, 0.06f, run), wood);
                Cube(walls, "Skirting", new Vector3(side * (Inner - 0.05f), 0.07f, 0f), new Vector3(0.1f, 0.14f, run), wood);
                Cube(walls, "Band", new Vector3(side * (Inner - 0.015f), 2.03f, 0f), new Vector3(0.03f, 1.84f, run), cream);
            }
            Cube(walls, "Wainscot", new Vector3(0f, 0.55f, -Inner + 0.03f), new Vector3(run, 1.1f, 0.06f), oak);
            Cube(walls, "Rail", new Vector3(0f, 1.12f, -Inner + 0.06f), new Vector3(run, 0.06f, 0.1f), wood);
            Cube(walls, "Skirting", new Vector3(0f, 0.07f, -Inner + 0.05f), new Vector3(run, 0.14f, 0.1f), wood);
            Cube(walls, "Band", new Vector3(0f, 2.03f, -Inner + 0.015f), new Vector3(run, 1.84f, 0.03f), cream);

            // Ceiling boards and beams
            var ceiling = Group(inside, "Ceiling");
            Cube(ceiling, "Boards", new Vector3(0f, RoofUnder - 0.01f, -0.1f), new Vector3(11.6f, 0.02f, 11.7f), Mat("Ceiling", new Color(0.78f, 0.62f, 0.42f), 0.15f));
            foreach (var z in new[] { -4.6f, -2.3f, 0f, 2.3f, 4.6f }) Cube(ceiling, "Beam", new Vector3(0f, RoofUnder - 0.1f, z), new Vector3(11.6f, 0.18f, 0.22f), oak);

            // Windows: three per side wall pair and the back wall, with curtains
            foreach (var z in new[] { -1.6f, 1.6f })
            {
                InsideWindow(inside, new Vector3(-Inner, 1.75f, z), 90f);
                InsideWindow(inside, new Vector3(Inner, 1.75f, z), -90f);
            }
            foreach (var x in new[] { -2.9f, 2.9f }) InsideWindow(inside, new Vector3(x, 1.75f, -Inner), 0f);

            var rugs = Group(inside, "Rugs");
            var textile = Mat("WovenKilim", Color.white, .04f);
            var texturePath = P410EquipmentStoreBuilder.Folder + "/Textures/CoastalKilim.png";
            if (AssetImporter.GetAtPath(texturePath) is TextureImporter importer &&
                (importer.wrapMode != TextureWrapMode.Clamp || importer.npotScale != TextureImporterNPOTScale.None || importer.anisoLevel != 8))
            {
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.anisoLevel = 8;
                importer.SaveAndReimport();
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (texture == null) throw new FileNotFoundException("The shared house kilim texture is required.", texturePath);
            textile.SetTexture("_BaseMap", texture);
            var kilim = P410VillageMeshes.Surface("Kilim", 1, 1,
                (u, v) => new Vector3((u - .5f) * 4.65f, 0f, (.5f - v) * 3.10f));
            P410VillageMeshes.Place(rugs, "WovenKilim", new Vector3(0f, .053f, -1.1f), kilim, textile);

            // Pendant lamps
            var lamps = Group(inside, "Lamps");
            foreach (var p in new[] { new Vector2(-2.6f, -1.2f), new Vector2(2.6f, -1.2f), new Vector2(0f, 3.45f) }) Pendant(lamps, new Vector3(p.x, RoofUnder - 0.18f, p.y));

            // Walls: framed chart, pennants and gear, lifebuoy, channel board, trophy-shelf brackets stay free for the development visual
            var decor = Group(inside, "WallDecor");
            Frame(decor, new Vector3(-Inner + 0.05f, 1.85f, 0f), 90f, 0.7f, 0.55f, Mat("ChartBlue", new Color(0.22f, 0.5f, 0.66f), 0.2f));
            Frame(decor, new Vector3(Inner - 0.05f, 1.85f, -4.6f), -90f, 0.8f, 0.6f, Mat("ChartFish", new Color(0.9f, 0.55f, 0.25f), 0.2f));
            GearWall(decor, new Vector3(-Inner + 0.05f, 0f, -3.8f), 90f);
            Lifebuoy(decor, new Vector3(Inner - 0.07f, 1.85f, 0f), -90f);
            Lounge(Group(inside, "Lounge"));

            // Corner pieces on the floor behind the beds' heads (kept out of the walking lanes)
            var corners = Group(inside, "Corners");
            Shore(corners, "shore-prop-barrel", new Vector3(-5.4f, 0f, 5.45f), 35f, 0.75f);
            Shore(corners, "shore-prop-chest", new Vector3(5.45f, 0f, 5.45f), -90f, 0.8f);
            Shore(corners, "shore-prop-bucket", new Vector3(-5.45f, 0f, -2.3f), 0f, 0.8f);
            // Storage top: the day's catch
            Shore(corners, "shore-prop-bucket-fishes", new Vector3(-3.9f, 1.6f, -3.55f), 25f, 0.6f);
        }

        private static void InsideWindow(Transform parent, Vector3 position, float yaw)
        {
            var w = Group(parent, "InsideWindow");
            w.localPosition = position;
            w.localRotation = Quaternion.Euler(0f, yaw, 0f);   // local +Z looks into the room
            var wood = Kit("MI_WoodTrim");
            Cube(w, "FrameTop", new Vector3(0f, 0.65f, 0.06f), new Vector3(1.6f, 0.1f, 0.1f), wood);
            Cube(w, "FrameBottom", new Vector3(0f, -0.62f, 0.06f), new Vector3(1.6f, 0.1f, 0.1f), wood);
            foreach (var x in new[] { -0.75f, 0.75f }) Cube(w, "FrameSide", new Vector3(x, 0f, 0.06f), new Vector3(0.1f, 1.3f, 0.1f), wood);
            var pane = Cube(w, "Pane", new Vector3(0f, 0f, 0.04f), new Vector3(1.42f, 1.15f, 0.02f), WindowGlass());
            Panes.Add(pane.GetComponent<Renderer>());
            Cube(w, "MullionV", new Vector3(0f, 0f, 0.075f), new Vector3(0.04f, 1.2f, 0.04f), wood);
            Cube(w, "MullionH", new Vector3(0f, 0f, 0.075f), new Vector3(1.45f, 0.04f, 0.04f), wood);
            Cube(w, "Sill", new Vector3(0f, -0.7f, 0.14f), new Vector3(1.8f, 0.05f, 0.2f), wood);
            // Curtains with a rod
            var cloth = Mat("Curtain", new Color(.76f, .66f, .53f), .05f);
            cloth.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            Cube(w, "Rod", new Vector3(0f, 0.78f, 0.13f), new Vector3(2.0f, 0.03f, 0.03f), Kit("MI_MetalOrnaments"));
            var drape = P410VillageMeshes.Surface("LinenCurtain", 24, 8, (u, v) =>
                new Vector3((u - .5f) * Mathf.Lerp(.44f, .36f, Mathf.Sin(v * Mathf.PI)),
                    (v - .5f) * 1.52f + .014f * Mathf.Cos(u * 6f * Mathf.PI),
                    .032f * Mathf.Cos(u * 8f * Mathf.PI) * Mathf.Lerp(1.15f, .66f, v)));
            foreach (var x in new[] { -0.86f, 0.86f })
            {
                P410VillageMeshes.Place(w, "LinenCurtain", new Vector3(x, .02f, .163f), drape, cloth);
                Cube(w, "CurtainTie", new Vector3(x, -.21f, .205f), new Vector3(.38f, .032f, .045f), wood);
            }
        }

        private static void Pendant(Transform parent, Vector3 top)
        {
            var lamp = Group(parent, "Pendant");
            lamp.localPosition = top;
            Prim(lamp, PrimitiveType.Cylinder, "Cord", new Vector3(0f, -0.1f, 0f), new Vector3(0.02f, 0.1f, 0.02f), Kit("MI_MetalOrnaments"));
            var shade = P410VillageMeshes.Vessel("EnamelPendant",
                new Vector2(.27f, -.33f), new Vector2(.26f, -.30f), new Vector2(.20f, -.265f),
                new Vector2(.145f, -.20f), new Vector2(.114f, -.17f), new Vector2(.11f, -.175f),
                new Vector2(.14f, -.211f), new Vector2(.195f, -.276f), new Vector2(.252f, -.312f), new Vector2(.267f, -.334f));
            P410VillageMeshes.Place(lamp, "EnamelShade", Vector3.zero, shade, Mat("Shade", new Color(.18f, .35f, .37f), .31f));
            var bulb = Prim(lamp, PrimitiveType.Sphere, "Bulb", new Vector3(0f, -0.36f, 0f), new Vector3(0.22f, 0.22f, 0.22f), Mat("BulbOff", new Color(0.9f, 0.86f, 0.72f), 0.5f));
            Bulbs.Add(bulb.GetComponent<Renderer>());
            var light = new GameObject("PendantLight").AddComponent<Light>();
            light.transform.SetParent(lamp, false);
            light.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.82f, 0.55f);
            light.range = 7.5f;
            light.intensity = 0f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            Lamps.Add(light);
        }

        private static void Frame(Transform parent, Vector3 position, float yaw, float width, float height, Material picture)
        {
            var frame = Group(parent, "Frame");
            frame.localPosition = position;
            frame.localRotation = Quaternion.Euler(0f, yaw, 0f);   // local +Z looks into the room
            var wood = Kit("MI_WoodTrim");
            Cube(frame, "Border", new Vector3(0f, 0f, 0f), new Vector3(width + 0.12f, height + 0.12f, 0.04f), wood);
            Cube(frame, "Picture", new Vector3(0f, 0f, 0.025f), new Vector3(width, height, 0.02f), picture);
            Cube(frame, "Sun", new Vector3(width * 0.25f, height * 0.2f, 0.04f), new Vector3(0.14f, 0.14f, 0.01f), Mat("Sun", new Color(0.98f, 0.86f, 0.4f), 0.1f));
            Cube(frame, "Wave", new Vector3(0f, -height * 0.28f, 0.04f), new Vector3(width * 0.9f, height * 0.18f, 0.01f), Mat("Wave", new Color(0.12f, 0.3f, 0.5f), 0.2f));
        }

        // Diving gear on pegs: mask, snorkel, fins, a tank
        private static void GearWall(Transform parent, Vector3 position, float yaw)
        {
            var gear = Group(parent, "GearWall");
            gear.localPosition = position;
            gear.localRotation = Quaternion.Euler(0f, yaw, 0f);   // local +Z looks into the room
            var wood = Kit("MI_WoodTrim");
            Cube(gear, "Board", new Vector3(0f, 1.7f, 0.03f), new Vector3(2.0f, 0.9f, 0.05f), Mat("Wainscot", new Color(0.46f, 0.31f, 0.19f), 0.25f));
            var rubber = Mat("Rubber", new Color(0.1f, 0.12f, 0.16f), 0.3f);
            var fin = Mat("Fin", new Color(0.95f, 0.65f, 0.15f), 0.3f);
            foreach (var x in new[] { -0.55f, -0.3f })
                Cube(gear, "Fin", new Vector3(x, 1.7f, 0.1f), new Vector3(0.18f, 0.7f, 0.05f), fin, new Vector3(0f, 0f, x < -0.4f ? 8f : -8f));
            Prim(gear, PrimitiveType.Cylinder, "Tank", new Vector3(0.45f, 1.45f, 0.14f), new Vector3(0.22f, 0.5f, 0.22f), Mat("Tank", new Color(0.7f, 0.76f, 0.8f), 0.6f));
            Prim(gear, PrimitiveType.Cylinder, "TankValve", new Vector3(0.45f, 1.98f, 0.14f), new Vector3(0.07f, 0.06f, 0.07f), Kit("MI_MetalOrnaments"));
            Cube(gear, "MaskFrame", new Vector3(0.05f, 1.85f, 0.1f), new Vector3(0.26f, 0.14f, 0.05f), rubber);
            Cube(gear, "MaskGlass", new Vector3(0.05f, 1.85f, 0.125f), new Vector3(0.2f, 0.09f, 0.01f), WindowGlass());
            Prim(gear, PrimitiveType.Cylinder, "Snorkel", new Vector3(0.05f, 1.62f, 0.1f), new Vector3(0.035f, 0.17f, 0.035f), rubber);
            foreach (var x in new[] { -0.9f, 0.9f }) Cube(gear, "Peg", new Vector3(x, 1.3f, 0.07f), new Vector3(0.04f, 0.04f, 0.1f), wood);
        }

        private static void Lifebuoy(Transform parent, Vector3 position, float yaw)
        {
            var buoy = Group(parent, "Lifebuoy");
            buoy.localPosition = position;
            buoy.localRotation = Quaternion.Euler(0f, yaw, 0f);   // local +Z looks into the room
            var white = Mat("BuoyWhite", new Color(0.96f, 0.96f, 0.94f), 0.25f);
            var red = Mat("BuoyRed", new Color(0.85f, 0.18f, 0.16f), 0.25f);
            Prim(buoy, PrimitiveType.Cylinder, "Ring", Vector3.zero, new Vector3(0.62f, 0.035f, 0.62f), white, new Vector3(90f, 0f, 0f));
            for (var i = 0; i < 4; i++)
            {
                var a = i * 90f * Mathf.Deg2Rad;
                Prim(buoy, PrimitiveType.Cube, "Band", new Vector3(Mathf.Cos(a) * 0.24f, Mathf.Sin(a) * 0.24f, 0.01f), new Vector3(0.14f, 0.14f, 0.06f), red, new Vector3(0f, 0f, i * 90f));
            }
            Prim(buoy, PrimitiveType.Cylinder, "Hub", new Vector3(0f, 0f, 0.012f), new Vector3(0.28f, 0.03f, 0.28f), Kit("MI_WoodTrim"), new Vector3(90f, 0f, 0f));
        }

        private static void Lounge(Transform lounge)
        {
            var cushion = P410VillageMeshes.RoundedBox("LoungeCushion", new Vector3(.49f, .43f, .18f), .077f);
            var ochre = Mat("LoungeOchre", new Color(.71f, .47f, .25f), .07f);
            var linen = Mat("LoungeLinen", new Color(.78f, .68f, .49f), .08f);
            var left = P410VillageMeshes.Place(lounge, "OchreCushion", new Vector3(-.65f, .74f, -5.01f), cushion, ochre);
            left.transform.localRotation = Quaternion.Euler(-14f, -10f, 12f);
            var right = P410VillageMeshes.Place(lounge, "LinenCushion", new Vector3(.63f, .72f, -5.04f), cushion, linen);
            right.transform.localRotation = Quaternion.Euler(-19f, 13f, -9f);

            var timber = Kit("MI_WoodTrim");
            var cabinet = Group(lounge, "SideTable");
            cabinet.localPosition = new Vector3(1.82f, 0f, -5.23f);
            Cube(cabinet, "Top", new Vector3(0f, .56f, 0f), new Vector3(.66f, .075f, .51f), timber);
            Cube(cabinet, "Shelf", new Vector3(0f, .18f, 0f), new Vector3(.61f, .047f, .46f), timber);
            foreach (var x in new[] { -.267f, .267f })
                foreach (var z in new[] { -.197f, .197f })
                    Cube(cabinet, "Leg", new Vector3(x, .27f, z), new Vector3(.059f, .54f, .059f), timber);
            var ceramic = Mat("SeaGlaze", new Color(.31f, .53f, .48f), .46f);
            var pitcher = P410VillageMeshes.Vessel("GlazedPitcher",
                new Vector2(.078f, 0f), new Vector2(.107f, .018f), new Vector2(.129f, .084f),
                new Vector2(.116f, .171f), new Vector2(.069f, .209f), new Vector2(.066f, .264f),
                new Vector2(.082f, .277f), new Vector2(.069f, .277f), new Vector2(.055f, .246f),
                new Vector2(.051f, .203f), new Vector2(.061f, .071f), new Vector2(0f, .041f));
            P410VillageMeshes.Place(cabinet, "GlazedPitcher", new Vector3(-.10f, .598f, -.025f), pitcher, ceramic);
            var book = Mat("TideNotebook", new Color(.32f, .42f, .41f), .18f);
            Cube(cabinet, "Notebook", new Vector3(.13f, .627f, .09f), new Vector3(.23f, .058f, .204f), book, new Vector3(0f, 14f, 0f));
            Cube(cabinet, "Pages", new Vector3(.13f, .628f, .092f), new Vector3(.216f, .033f, .199f), linen, new Vector3(0f, 14f, 0f));

            var panel = Group(lounge, "TideChart");
            panel.localPosition = new Vector3(-4.8f, 1.98f, -Inner + .065f);
            Cube(panel, "Frame", Vector3.zero, new Vector3(1.04f, .72f, .052f), timber);
            Cube(panel, "Paper", new Vector3(0f, 0f, .029f), new Vector3(.924f, .608f, .012f), linen);
            var ink = Mat("TideInk", new Color(.13f, .35f, .41f), .10f);
            for (var row = 0; row < 4; row++)
            {
                var y = -.18f + row * .115f;
                Cube(panel, "ChartRule", new Vector3(0f, y, .040f), new Vector3(.79f, .012f, .007f), ink);
                Cube(panel, "ChartMark", new Vector3(-.22f + row * .14f, y + .04f, .041f), new Vector3(.10f, .025f, .007f),
                    row % 2 == 0 ? ochre : ink);
            }
        }

        // ---- beds, PC corner -----------------------------------------------------------------------------------------

        private static readonly Color[] BedColours =
        {
            new Color(.25f, .42f, .54f), new Color(.36f, .47f, .31f), new Color(.71f, .48f, .27f), new Color(.56f, .27f, .27f)
        };
        public static readonly string[] BedColourNames = { "blue", "green", "orange", "red" };

        private static void Beds(Transform beds)
        {
            var pillow = Mat("Pillow", new Color(.88f, .83f, .72f), .06f);
            var blanketShape = P410VillageMeshes.RoundedBox("BedQuilt", new Vector3(1.23f, .106f, 1.31f), .051f);
            var foldShape = P410VillageMeshes.RoundedBox("BedQuiltFold", new Vector3(1.232f, .088f, .25f), .041f);
            var pillowShape = P410VillageMeshes.RoundedBox("BedPillow", new Vector3(.79f, .158f, .388f), .076f);
            var stitch = Mat("QuiltHem", new Color(.78f, .68f, .50f), .10f);
            for (var i = 0; i < ContinuousTownLayout.HomeRig.BedXs.Length; i++)
            {
                var bed = Group(beds, "BedDress_" + BedColourNames[i]);
                bed.localPosition = new Vector3(ContinuousTownLayout.HomeRig.BedXs[i], 0f, ContinuousTownLayout.HomeRig.BedLocalZ);
                var cloth = Mat("Blanket_" + BedColourNames[i], BedColours[i], 0.05f);
                // The bed is 1.25 x 2.05 m, top at 0.475 m; the head is the front (+Z) end, the foot faces the room
                P410VillageMeshes.Place(bed, "Blanket", new Vector3(0f, .529f, -.24f), blanketShape, cloth);
                P410VillageMeshes.Place(bed, "BlanketFold", new Vector3(0f, .554f, .422f), foldShape,
                    Mat("Fold_" + BedColourNames[i], BedColours[i] * .83f, .05f));
                var pillowObject = P410VillageMeshes.Place(bed, "Pillow", new Vector3(0f, .554f, .744f), pillowShape, pillow);
                pillowObject.transform.localRotation = Quaternion.Euler(0f, (i % 2 == 0 ? -1f : 1f) * 6f, 0f);
                foreach (var borderZ in new[] { -.66f, -.62f })
                    Cube(bed, "QuiltHem", new Vector3(0f, .582f, borderZ), new Vector3(1.10f, .004f, .012f), stitch);
                // A small number plate on the foot end so four players tell the beds apart
                Cube(bed, "Plate", new Vector3(0f, 0.36f, -1.04f), new Vector3(0.3f, 0.2f, 0.03f), cloth);
            }
        }

        private static void PcCorner(Transform pc)
        {
            var dark = Mat("PcDark", new Color(0.09f, 0.1f, 0.12f), 0.5f);
            var local = ContinuousTownLayout.HomeRig.PcLocal;      // centre of the PC block, top at y = 1.2
            var top = local.y + ContinuousTownLayout.HomeRig.PcSize.y * 0.5f;
            // The PC block is a plain wooden box: a desk top slab with a lip makes it read as a desk
            var timber = Kit("MI_WoodTrim");
            var desk = P410VillageMeshes.RoundedBox("WritingDeskTop", new Vector3(1.56f, .075f, .84f), .030f);
            P410VillageMeshes.Place(pc, "DeskTop", local + new Vector3(0f, top - local.y + .024f, 0f), desk, timber);
            var panel = Mat("DeskPanel", new Color(.19f, .29f, .29f), .27f);
            var brass = Mat("Brass", new Color(.44f, .31f, .16f), .36f);
            foreach (var x in new[] { -.35f, .35f })
            {
                Cube(pc, "DrawerFront", new Vector3(local.x + x, top - .15f, local.z + .358f), new Vector3(.631f, .216f, .037f), panel);
                Cube(pc, "DrawerHandle", new Vector3(local.x + x, top - .15f, local.z + .387f), new Vector3(.143f, .033f, .03f), brass);
            }
            top += 0.045f;
            Cube(pc, "MonitorBase", new Vector3(local.x, top + 0.01f, local.z - 0.06f), new Vector3(0.32f, 0.02f, 0.2f), dark);
            Cube(pc, "MonitorNeck", new Vector3(local.x, top + 0.14f, local.z - 0.06f), new Vector3(0.07f, 0.26f, 0.05f), dark);
            Cube(pc, "MonitorFrame", new Vector3(local.x, top + 0.5f, local.z - 0.06f), new Vector3(0.84f, 0.52f, 0.05f), dark);
            var screen = Cube(pc, "MonitorScreen", new Vector3(local.x, top + 0.5f, local.z - 0.03f), new Vector3(0.76f, 0.44f, 0.01f), Mat("ScreenDay", new Color(0.1f, 0.35f, 0.45f), 0.6f, new Color(0.12f, 0.5f, 0.65f)));
            Screens.Add(screen.GetComponent<Renderer>());
            Cube(pc, "Keyboard", new Vector3(local.x - .05f, top + .022f, local.z + .12f), new Vector3(.5f, .027f, .16f), dark);
            var caps = Mat("Keys", new Color(.67f, .68f, .63f), .27f);
            for (var row = 0; row < 3; row++)
                for (var key = 0; key < 10; key++)
                    Cube(pc, "Key", new Vector3(local.x - .255f + key * .045f, top + .044f, local.z + .075f + row * .040f),
                        new Vector3(.037f, .016f, .032f), caps);
            Cube(pc, "Mouse", new Vector3(local.x + 0.38f, top + 0.016f, local.z + 0.12f), new Vector3(0.07f, 0.03f, 0.11f), dark);
            var cup = P410VillageMeshes.Vessel("EnamelCup",
                new Vector2(.041f, 0f), new Vector2(.046f, .01f), new Vector2(.050f, .10f),
                new Vector2(.044f, .10f), new Vector2(.039f, .018f), new Vector2(0f, .013f));
            P410VillageMeshes.Place(pc, "EnamelCup", new Vector3(local.x - .55f, top + .014f, local.z + .085f),
                cup, Mat("Mug", new Color(.83f, .66f, .45f), .44f));
            Cube(pc, "Router", new Vector3(local.x - 0.5f, top + 0.05f, local.z - 0.12f), new Vector3(0.24f, 0.09f, 0.14f), dark);
            Cube(pc, "BookA", new Vector3(local.x + 0.55f, top + 0.04f, local.z - 0.15f), new Vector3(0.24f, 0.06f, 0.18f), Mat("BookRed", new Color(0.7f, 0.2f, 0.2f), 0.2f));
            Cube(pc, "BookB", new Vector3(local.x + 0.55f, top + 0.095f, local.z - 0.15f), new Vector3(0.22f, 0.05f, 0.16f), Mat("BookBlue", new Color(0.2f, 0.35f, 0.65f), 0.2f));
            // The channel board on the wall behind the corner, lit like the screen
            var board = Group(pc, "ChannelBoard");
            board.localPosition = new Vector3(4.75f, 2.0f, -Inner + 0.06f);
            Cube(board, "Border", Vector3.zero, new Vector3(1.4f, 0.62f, 0.05f), Kit("MI_WoodTrim"));
            var face = Cube(board, "Face", new Vector3(0f, 0f, 0.03f), new Vector3(1.28f, 0.5f, 0.02f), Mat("ScreenDay", new Color(0.1f, 0.35f, 0.45f), 0.6f, new Color(0.12f, 0.5f, 0.65f)));
            Screens.Add(face.GetComponent<Renderer>());
            var text = new GameObject("ChannelText");
            text.transform.SetParent(board, false);
            text.transform.localPosition = new Vector3(0f, 0f, 0.05f);
            text.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // read from inside the room (looking -Z)
            var mesh = text.AddComponent<TextMesh>();
            mesh.text = "KANAL";
            text.AddComponent<DepthTestedText>();
            mesh.anchor = TextAnchor.MiddleCenter; mesh.alignment = TextAlignment.Center;
            mesh.characterSize = 0.06f; mesh.fontSize = 100; mesh.color = new Color(0.96f, 0.98f, 1f);
        }
    }
}
