using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepDive.Composition;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeepDive.EditorTools
{
    // #358: the trade street's frontages. The equipment store and the fish shop already have a front (door, awning, sign), the two service stalls
    // are bare green boxes, and every wall that FACES the street (the stores' side walls, the stalls' backs and inner sides) was a blank plane.
    // This bakes Resources/CityKit/StreetFronts in WORLD coordinates from the layout constants, collider-free (visual only, nothing a walker or the
    // route audit can touch): shuttered windows with a pane that glows warm at night, window boxes, a wall lantern, a blade sign at 3 m that reads
    // along the street (EKIPMAN / BALIKCI / KAYIT / TEKNE), and a different roof line and colour for each of the four buildings. Panes, bulbs and
    // lanterns follow the shared day through the existing DressingLighting. TownDressing.Place instantiates it next to the village architecture.
    // DeepDive > P4.10 > Build street fronts, or -executeMethod DeepDive.EditorTools.P358StreetFrontsBuilder.Build
    public static class P358StreetFrontsBuilder
    {
        public const string PrefabPath = P410EquipmentStoreBuilder.Folder + "/StreetFronts.prefab";
        private const float G = ContinuousTownLayout.WalkSurfaceY;
        // The supplied stall body (SuppliedKitImport "ShopBuilding"): 4.3 x 4.5 x 4.3 m, centred 2.8 m behind the service point.
        private const float StallWidth = 4.3f, StallHeight = 4.5f, StallDepth = 4.3f, StallBackOffset = 2.8f;

        private static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();
        private static readonly List<Renderer> Panes = new List<Renderer>(), Bulbs = new List<Renderer>();
        private static readonly List<Light> Lamps = new List<Light>();

        [MenuItem("DeepDive/P4.10/Build street fronts")]
        public static void Build()
        {
            Cache.Clear(); Panes.Clear(); Bulbs.Clear(); Lamps.Clear();
            Directory.CreateDirectory(P410EquipmentStoreBuilder.Folder + "/Materials");
            AssetDatabase.Refresh();
            var root = new GameObject("StreetFronts");
            try
            {
                var store = ContinuousTownLayout.StorefrontPositions[0];
                var fish = ContinuousTownLayout.StorefrontPositions[1];
                var recording = ContinuousTownLayout.StorefrontPositions[2];
                var vendor = ContinuousTownLayout.StorefrontPositions[3];

                // the stores' street-facing side walls: measured from the real prefabs placed as the town places them
                var storeWall = OuterWall(P410EquipmentStoreBuilder.PrefabPath, store + ContinuousTownLayout.EquipmentStoreOffset, ContinuousTownLayout.EquipmentStoreYaw, true);
                var fishWall = OuterWall(P357FishShopBuilder.PrefabPath, fish + ContinuousTownLayout.FishShopOffset, ContinuousTownLayout.FishShopYaw, false);
                var frontZ = store.z + ContinuousTownLayout.EquipmentStoreOffset.z;   // the front wall's outer line (street side), both shops

                var equip = new Palette(new Color(.62f, .27f, .2f), new Color(.2f, .36f, .52f), new Color(.8f, .66f, .36f));
                var fishing = new Palette(new Color(.16f, .46f, .5f), new Color(.88f, .5f, .18f), new Color(.8f, .85f, .8f));
                var recPal = new Palette(new Color(.6f, .42f, .2f), new Color(.34f, .22f, .12f), new Color(.92f, .78f, .5f));
                var venPal = new Palette(new Color(.5f, .16f, .2f), new Color(.14f, .22f, .38f), new Color(.86f, .72f, .4f));

                // equipment store, east wall (outward +X): front-corner blade sign "EKIPMAN", two ground windows beside the existing one (z -24.85), three upper ones
                var east = Empty(root.transform, "EquipmentSideWall", new Vector3(storeWall, G, frontZ), 90f);   // local +Z = outward, local +X = along the street towards -Z... see below
                SideWall(east, equip, "EKIPMAN", Sign.Plate, new[] { 1.35f, 5.9f }, new[] { 1.1f, 3.9f, 6.7f }, 8.6f);
                // fish shop, west wall (outward -X)
                var west = Empty(root.transform, "FishSideWall", new Vector3(fishWall, G, frontZ), -90f);
                SideWall(west, fishing, "BALIKCI", Sign.Fish, new[] { 1.35f, 5.9f }, new[] { 1.1f, 3.9f, 6.7f }, 8.0f);

                Stall(root.transform, "RecordingStall", recording, recPal, "KAYIT", Sign.Reel, -1f, true);
                Stall(root.transform, "VendorStall", vendor, venPal, "TEKNE", Sign.Wheel, 1f, false);

                var lighting = root.AddComponent<DressingLighting>();
                lighting.Panes = Panes.ToArray(); lighting.Bulbs = Bulbs.ToArray(); lighting.Lamps = Lamps.ToArray();
                lighting.PaneDay = Mat("PaneDay", new Color(.56f, .73f, .78f), .55f, new Color(.19f, .27f, .30f));
                lighting.PaneNight = Mat("PaneNight", new Color(1f, .82f, .5f), .4f, new Color(1.5f, 1.08f, .5f));
                lighting.BulbOn = Mat("BulbOn", new Color(1f, .92f, .7f), .5f, new Color(2.2f, 1.75f, 1.1f));
                lighting.BulbOff = Mat("BulbOff", new Color(.9f, .86f, .72f), .5f);
                lighting.LampIntensity = 1.3f;
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"P358_STREET_FRONTS_BUILT {PrefabPath} storeWallX={storeWall:0.###} fishWallX={fishWall:0.###} frontZ={frontZ:0.###} panes={Panes.Count} lamps={Lamps.Count}");
            }
            finally { Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
        }

        private readonly struct Palette
        {
            public readonly Color Shutter, Accent, Trim;
            public Palette(Color shutter, Color accent, Color trim) { Shutter = shutter; Accent = accent; Trim = trim; }
        }

        private enum Sign { Plate, Fish, Reel, Wheel }

        // The x of the shop's street-side outer wall, from its plaster wall modules as placed in the world (east wall max.x for the store, west wall min.x for the fish shop).
        private static float OuterWall(string prefabPath, Vector3 origin, float yaw, bool eastWall)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            var shop = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            shop.transform.SetPositionAndRotation(origin, Quaternion.Euler(0f, yaw, 0f));
            try
            {
                var walls = shop.GetComponentsInChildren<Renderer>(true).Where(r => r.name.StartsWith("Wall_Plaster") || r.transform.parent.name.StartsWith("Wall_Plaster")).ToArray();
                if (walls.Length == 0) throw new FileNotFoundException("P358_NO_WALLS " + prefabPath);
                return eastWall ? walls.Max(r => r.bounds.max.x) : walls.Min(r => r.bounds.min.x);
            }
            finally { Object.DestroyImmediate(shop); }
        }

        // ---- the two stores' side walls -------------------------------------------------------------------------
        // `wall` is at the wall's outer face, its +Z points out into the street and its local +X points to world -Z (east wall yaw 90) or +Z (west wall yaw -90):
        // so along-wall offsets s grow from the front corner towards the back of the shop in both cases... for the west wall they grow towards +Z, which we
        // undo by negating below; `depth` is the signed distance from the front line to the service point (the clerk), used only to size the wall.
        private static void SideWall(Transform wall, Palette p, string text, Sign sign, float[] groundS, float[] upperS, float length)
        {
            // Offsets along the wall measured from the front corner; positive = into the shop (towards -Z in world for both walls).
            // east wall (yaw 90): local +X -> world -Z? A +90 yaw maps local +X to world -Z, so +s goes deeper. West wall (yaw -90): local +X -> world +Z, so flip.
            var flip = Mathf.Abs(wall.localEulerAngles.y - 270f) < 1f ? -1f : 1f;
            foreach (var s in groundS) Window(wall, "GroundWindow", new Vector3(flip * s, 1.55f, 0f), 1.0f, 1.25f, p, true);
            foreach (var s in upperS) Window(wall, "UpperWindow", new Vector3(flip * s, 3.12f + 1.45f, 0f), 0.95f, 1.2f, p, false);
            // a belt course between the storeys and a plinth in the accent colour: the side no longer reads as one plane
            Cube(wall, "BeltCourse", new Vector3(flip * length * .5f, 3.12f, .03f), new Vector3(length + .05f, .14f, .1f), Mat("Trim_" + text, p.Trim, .2f));
            Cube(wall, "Plinth", new Vector3(flip * length * .5f, .22f, .03f), new Vector3(length + .05f, .44f, .1f), Kit("MI_RockTrim"));
            // wall lantern beside the first window, a blade sign over the front corner
            Lantern(wall, new Vector3(flip * 2.45f, 2.55f, .1f));
            Blade(wall, new Vector3(flip * .55f, 4.1f, .1f), p, text, sign);
        }

        private static void Window(Transform parent, string name, Vector3 center, float w, float h, Palette p, bool box)
        {
            var win = Empty(parent, name, center);
            var wood = Kit("MI_WoodTrim");
            Cube(win, "Frame", new Vector3(0f, 0f, .035f), new Vector3(w + .16f, h + .16f, .07f), wood);
            var pane = Cube(win, "Glow", new Vector3(0f, 0f, .075f), new Vector3(w, h, .02f), Mat("PaneDay", new Color(.56f, .73f, .78f), .55f, new Color(.19f, .27f, .30f)));
            Panes.Add(pane.GetComponent<Renderer>());
            Cube(win, "Mullion", new Vector3(0f, 0f, .095f), new Vector3(.045f, h, .03f), wood);
            Cube(win, "Transom", new Vector3(0f, h * .12f, .095f), new Vector3(w, .045f, .03f), wood);
            var shutter = Mat("Shutter_" + ColorUtility.ToHtmlStringRGB(p.Shutter), p.Shutter, .2f);
            foreach (var side in new[] { -1f, 1f })
            {
                Cube(win, "Shutter", new Vector3(side * (w * .5f + .22f), 0f, .06f), new Vector3(.38f, h + .1f, .05f), shutter);
                foreach (var y in new[] { -h * .28f, h * .28f }) Cube(win, "ShutterSlat", new Vector3(side * (w * .5f + .22f), y, .095f), new Vector3(.34f, .05f, .03f), wood);
            }
            Cube(win, "Sill", new Vector3(0f, -h * .5f - .1f, .12f), new Vector3(w + .4f, .09f, .24f), Kit("MI_RockTrim"));
            if (box)
            {
                Cube(win, "WindowBox", new Vector3(0f, -h * .5f - .28f, .14f), new Vector3(w + .1f, .22f, .22f), wood);
                var leaf = Mat("Leaf", new Color(.2f, .45f, .22f), .3f);
                for (var i = -2; i <= 2; i++) Prim(win, PrimitiveType.Sphere, "Plant", new Vector3(i * w * .19f, -h * .5f - .1f, .14f), new Vector3(.2f, .2f + (i % 2 == 0 ? .08f : 0f), .2f), leaf);
            }
        }

        private static void Lantern(Transform parent, Vector3 pos)
        {
            var lamp = Empty(parent, "WallLantern", pos);
            var metal = Kit("MI_MetalOrnaments");
            Cube(lamp, "Bracket", new Vector3(0f, .12f, .12f), new Vector3(.05f, .05f, .26f), metal);
            Cube(lamp, "Cage", new Vector3(0f, 0f, .26f), new Vector3(.2f, .3f, .2f), metal);
            var bulb = Prim(lamp, PrimitiveType.Sphere, "Bulb", new Vector3(0f, 0f, .26f), new Vector3(.17f, .17f, .17f), Mat("BulbOff", new Color(.9f, .86f, .72f), .5f));
            Bulbs.Add(bulb.GetComponent<Renderer>());
            var light = new GameObject("LanternLight").AddComponent<Light>();
            light.transform.SetParent(lamp, false);
            light.transform.localPosition = new Vector3(0f, 0f, .5f);
            light.type = LightType.Point; light.color = new Color(1f, .8f, .55f); light.range = 5.5f; light.intensity = 0f;
            light.shadows = LightShadows.None; light.enabled = false;
            Lamps.Add(light);
        }

        // A blade sign hung from an arm that stands out 1.1 m from the wall, 4 m up (lowest edge 2.5 m): readable along the street from either end, well above head height.
        private static void Blade(Transform parent, Vector3 pos, Palette p, string text, Sign sign)
        {
            var root = Empty(parent, "BladeSign_" + text, pos);
            var metal = Kit("MI_MetalOrnaments");
            Cube(root, "Arm", new Vector3(0f, .0f, .6f), new Vector3(.07f, .07f, 1.2f), metal);
            Cube(root, "Brace", new Vector3(0f, -.32f, .3f), new Vector3(.05f, .05f, .8f), metal, new Vector3(-26f, 0f, 0f));
            foreach (var x in new[] { -.28f, .28f }) Cube(root, "Chain", new Vector3(x, -.3f, .95f), new Vector3(.025f, .55f, .025f), metal);
            var hang = Empty(root, "Hanging", new Vector3(0f, -.6f, .95f));
            var face = Mat("SignFace_" + ColorUtility.ToHtmlStringRGB(p.Accent), p.Accent, .3f);
            switch (sign)
            {
                case Sign.Fish:   // a flat orange fish, like the one at the fish shop door but turned to read along the street
                    Prim(hang, PrimitiveType.Sphere, "Body", Vector3.zero, new Vector3(.12f, .55f, 1.0f), face);
                    Cube(hang, "Tail", new Vector3(0f, 0f, .62f), new Vector3(.09f, .5f, .3f), face, new Vector3(35f, 0f, 0f));
                    Cube(hang, "Fin", new Vector3(0f, .3f, -.05f), new Vector3(.08f, .28f, .3f), face, new Vector3(-30f, 0f, 0f));
                    Prim(hang, PrimitiveType.Sphere, "EyeL", new Vector3(-.065f, .06f, -.34f), Vector3.one * .07f, Mat("Eye", Color.black, .5f));
                    Prim(hang, PrimitiveType.Sphere, "EyeR", new Vector3(.065f, .06f, -.34f), Vector3.one * .07f, Mat("Eye", Color.black, .5f));
                    hang.localPosition = new Vector3(0f, -.75f, .95f);
                    break;
                case Sign.Wheel:  // a ship's wheel
                    var dark = Mat("WheelWood", new Color(.3f, .18f, .1f), .3f);
                    var ring = Prim(hang, PrimitiveType.Cylinder, "Rim", Vector3.zero, new Vector3(.9f, .04f, .9f), face, new Vector3(0f, 0f, 90f));
                    Prim(hang, PrimitiveType.Cylinder, "Hub", Vector3.zero, new Vector3(.2f, .09f, .2f), dark, new Vector3(0f, 0f, 90f));
                    for (var i = 0; i < 4; i++) Cube(hang, "Spoke", Vector3.zero, new Vector3(.06f, .06f, 1.05f), dark, new Vector3(i * 45f, 0f, 0f));
                    hang.localPosition = new Vector3(0f, -.75f, .95f);
                    break;
                case Sign.Reel:   // a film reel: disc with holes read as a circle with a dark hub
                    Prim(hang, PrimitiveType.Cylinder, "Reel", Vector3.zero, new Vector3(.8f, .05f, .8f), face, new Vector3(0f, 0f, 90f));
                    Prim(hang, PrimitiveType.Cylinder, "Hub", new Vector3(0f, 0f, 0f), new Vector3(.2f, .075f, .2f), Mat("ReelHub", new Color(.1f, .08f, .06f), .3f), new Vector3(0f, 0f, 90f));
                    foreach (var a in new[] { 0f, 72f, 144f, 216f, 288f })
                        Prim(hang, PrimitiveType.Cylinder, "Hole", new Vector3(0f, Mathf.Cos(a * Mathf.Deg2Rad) * .26f, Mathf.Sin(a * Mathf.Deg2Rad) * .26f), new Vector3(.14f, .08f, .14f), Mat("ReelHub", new Color(.1f, .08f, .06f), .3f), new Vector3(0f, 0f, 90f));
                    hang.localPosition = new Vector3(0f, -.75f, .95f);
                    break;
                default:          // a plate with the name on both faces
                    Cube(hang, "Plate", Vector3.zero, new Vector3(.1f, .62f, 1.5f), face);
                    Cube(hang, "PlateRim", Vector3.zero, new Vector3(.12f, .68f, 1.56f), Mat("Trim_" + text, p.Trim, .2f));
                    break;
            }
            // the name on both faces of the blade (readable from either end of the street); the plate shows it, the others carry it below the shape
            var textY = sign == Sign.Plate ? 0f : -.62f;
            if (sign != Sign.Plate)
            {
                // a caption board under the shape: it also hides the far face's text, so each face reads once
                Cube(hang, "Caption", new Vector3(0f, textY, 0f), new Vector3(.08f, .3f, 1.35f), face);
                Cube(hang, "CaptionRim", new Vector3(0f, textY, 0f), new Vector3(.1f, .35f, 1.4f), Mat("Trim_" + text, p.Trim, .2f));
            }
            var onFace = sign == Sign.Plate ? new Color(.97f, .93f, .8f) : new Color(.12f, .08f, .05f);
            foreach (var side in new[] { -1f, 1f })
                Text(hang, "Name", new Vector3(side * .075f, textY, 0f), side > 0 ? -90f : 90f, text, .03f, onFace);
        }

        // ---- the stalls --------------------------------------------------------------------------------------------

        // `inner` is the side towards the middle of the street (-1: stalls on the east side look west). The back (south) wall and that inner side get windows,
        // a plaque and a lantern; the roof gets its own line: a gable for the recording stall, a flat parapet with finials for the vendor.
        private static void Stall(Transform root, string name, Vector3 anchor, Palette p, string text, Sign sign, float inner, bool gable)
        {
            var stall = Empty(root, name, anchor);
            var backZ = -StallBackOffset - StallDepth * .5f - .02f;   // the body's far (south) face, relative to the service point
            var innerX = inner * (StallWidth * .5f + .02f);
            // back wall: faces -Z; local frame yaw 180 so +Z of the frame points out
            var back = Empty(stall, "Back", new Vector3(0f, 0f, backZ), 180f);
            back.localPosition = new Vector3(0f, 0f, backZ);
            Window(back, "BackWindowL", new Vector3(-1.1f, 1.7f, 0f), .9f, 1.15f, p, true);
            Window(back, "BackWindowR", new Vector3(1.1f, 1.7f, 0f), .9f, 1.15f, p, true);
            Window(back, "BackWindowUp", new Vector3(0f, 3.4f, 0f), .9f, .8f, p, false);
            Door(back, new Vector3(0f, 0f, 0f), p);
            Lantern(back, new Vector3(-.0f, 2.75f, .05f));
            Plaque(back, new Vector3(0f, 4.1f, .05f), p, text);
            // inner side wall (towards the street's middle): faces inner*X
            var side = Empty(stall, "Side", new Vector3(innerX, 0f, -StallBackOffset), inner > 0f ? 90f : -90f);
            Window(side, "SideWindowA", new Vector3(-.85f, 1.7f, 0f), .8f, 1.1f, p, true);
            Window(side, "SideWindowB", new Vector3(.85f, 1.7f, 0f), .8f, 1.1f, p, false);
            Cube(side, "BeltCourse", new Vector3(0f, 2.9f, .03f), new Vector3(StallDepth + .06f, .12f, .09f), Mat("Trim_" + text, p.Trim, .2f));
            Cube(side, "Plinth", new Vector3(0f, .2f, .03f), new Vector3(StallDepth + .06f, .4f, .09f), Kit("MI_RockTrim"));
            Blade(side, new Vector3((gable ? inner : -inner) * (StallDepth * .5f - .5f), 3.9f, .08f), p, text, sign);   // hangs over the street's middle; the two stalls stagger (front corner / back corner) so their signs do not overlap seen end-on
            Roof(stall, p, gable);
        }

        private static void Door(Transform parent, Vector3 pos, Palette p)
        {
            var door = Empty(parent, "ServiceDoor", pos);
            var wood = Kit("MI_WoodTrim");
            Cube(door, "Frame", new Vector3(0f, 1.05f, .04f), new Vector3(1.2f, 2.1f, .08f), wood);
            Cube(door, "Leaf", new Vector3(0f, 1.0f, .09f), new Vector3(.98f, 1.95f, .05f), Mat("Door_" + ColorUtility.ToHtmlStringRGB(p.Shutter), p.Shutter, .25f));
            Cube(door, "Step", new Vector3(0f, .05f, .22f), new Vector3(1.4f, .1f, .36f), Kit("MI_RockTrim"));
            Prim(door, PrimitiveType.Sphere, "Handle", new Vector3(.33f, 1.0f, .14f), Vector3.one * .07f, Kit("MI_MetalOrnaments"));
        }

        private static void Plaque(Transform parent, Vector3 pos, Palette p, string text)
        {
            var plaque = Empty(parent, "Plaque", pos);
            Cube(plaque, "Board", new Vector3(0f, 0f, .05f), new Vector3(1.9f, .5f, .08f), Mat("SignFace_" + ColorUtility.ToHtmlStringRGB(p.Accent), p.Accent, .3f));
            Cube(plaque, "Rim", new Vector3(0f, 0f, .035f), new Vector3(2.02f, .62f, .06f), Mat("Trim_" + text, p.Trim, .2f));
            Text(plaque, "Name", new Vector3(0f, 0f, .105f), 180f, text, .055f, new Color(.97f, .93f, .8f));
        }

        private static void Roof(Transform stall, Palette p, bool gable)
        {
            var roof = Empty(stall, "RoofLine", new Vector3(0f, StallHeight, -StallBackOffset));
            var tile = Mat("RoofTile_" + (gable ? "g" : "f"), gable ? new Color(.74f, .34f, .2f) : new Color(.22f, .26f, .32f), .2f);
            if (gable)
            {
                // ridge along Z: two slabs leaning together over the flat roof, with a ridge cap
                const float half = StallWidth * .5f + .35f;
                var run = Mathf.Sqrt(half * half + 1.1f * 1.1f);
                foreach (var side in new[] { -1f, 1f })
                    Cube(roof, "Slope", new Vector3(side * half * .5f, .55f + .1f, 0f), new Vector3(run, .12f, StallDepth + .5f), tile, new Vector3(0f, 0f, side * -Mathf.Atan2(1.1f, half) * Mathf.Rad2Deg));
                Cube(roof, "Ridge", new Vector3(0f, 1.2f, 0f), new Vector3(.2f, .14f, StallDepth + .55f), Kit("MI_WoodTrim"));
                // stepped plaster gable ends close the triangles under the slopes
                var plaster = Kit("MI_Plaster");
                foreach (var z in new[] { -1f, 1f })
                    for (var i = 0; i < 3; i++)
                        Cube(roof, "GableStep", new Vector3(0f, .16f + i * .34f, z * (StallDepth * .5f + .02f)), new Vector3(StallWidth * (.98f - i * .3f), .34f, .1f), plaster);
            }
            else
            {
                Cube(roof, "Parapet", new Vector3(0f, .2f, 0f), new Vector3(StallWidth + .5f, .4f, StallDepth + .5f), tile);
                foreach (var x in new[] { -1f, 1f })
                    foreach (var z in new[] { -1f, 1f })
                    {
                        Cube(roof, "Finial", new Vector3(x * (StallWidth * .5f + .15f), .65f, z * (StallDepth * .5f + .15f)), new Vector3(.22f, .5f, .22f), Kit("MI_RockTrim"));
                        Prim(roof, PrimitiveType.Sphere, "FinialBall", new Vector3(x * (StallWidth * .5f + .15f), .98f, z * (StallDepth * .5f + .15f)), Vector3.one * .2f, Mat("Brass", p.Trim, .5f));
                    }
            }
        }

        // ---- helpers ------------------------------------------------------------------------------------------------

        private static Material Mat(string name, Color color, float smoothness = .2f, Color? emission = null)
        {
            if (Cache.TryGetValue(name, out var cached)) return cached;
            var path = P410EquipmentStoreBuilder.Folder + "/Materials/Front_" + name + ".mat";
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
        private static GameObject Cube(Transform parent, string name, Vector3 position, Vector3 size, Material material, Vector3? euler = null) =>
            P410EquipmentStoreBuilder.Prim(parent, PrimitiveType.Cube, name, position, size, material, euler);
        private static GameObject Prim(Transform parent, PrimitiveType type, string name, Vector3 position, Vector3 size, Material material, Vector3? euler = null) =>
            P410EquipmentStoreBuilder.Prim(parent, type, name, position, size, material, euler);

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
    }
}
