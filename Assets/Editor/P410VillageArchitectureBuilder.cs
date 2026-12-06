using System.Linq;
using DeepDive.Composition;
using UnityEditor;
using UnityEngine;

namespace DeepDive.EditorTools
{
    public static class P410VillageArchitectureBuilder
    {
        [MenuItem("DeepDive/P4.10/Build village and shared home")]
        public static void BuildVillageAndHome()
        {
            P4SharedHouseBuilder.Build();
            Build();
        }

        [MenuItem("DeepDive/P4.10/Build village architecture")]
        public static void Build()
        {
            var root = new GameObject(TownDressing.ArchitectureName);
            try
            {
                EastHouse(root.transform);
                var cloth = P410VillageMeshes.Surface("MarketAwning", 28, 12, (u, v) =>
                {
                    var scallop = Mathf.Abs(Mathf.Sin(u * 8f * Mathf.PI));
                    return new Vector3((u - .5f) * 3.08f, .47f * v - .075f * Mathf.Sin(v * Mathf.PI)
                        - .075f * scallop * Mathf.Pow(1f - v, 9), .95f - 1.8f * v);
                });
                AddAwning(root.transform, "FishMarketAwning", 1, cloth, new Color(.22f, .42f, .46f));
                AddAwning(root.transform, "MediaAwning", 2, cloth, new Color(.62f, .45f, .26f));
                AddAwning(root.transform, "BoatVendorAwning", 3, cloth, new Color(.54f, .26f, .22f));
                CoastalRoute(root.transform);
                var path = P410EquipmentStoreBuilder.Folder + "/VillageArchitecture.prefab";
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log("P410_VILLAGE_ARCHITECTURE_BUILT " + path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
        }

        private static void EastHouse(Transform parent)
        {
            var block = ContinuousTownLayout.Structures.Single(x => x.Name == "MainBuilding_East");
            var roofBlock = ContinuousTownLayout.Structures.Single(x => x.Name == "TownRoof_East");
            var house = P410EquipmentStoreBuilder.Empty(parent, "EastHouse", block.Center);
            var plaster = Kit("MI_Plaster");
            var baseStone = Kit("MI_RockTrim");
            var timber = Kit("MI_WoodTrim");
            Cube(house, "LimePlaster", Vector3.zero, block.Size + Vector3.one * .02f, plaster);
            var footing = new Vector3(0f, -block.Size.y * .5f + .36f, 0f);
            Cube(house, "StoneFooting", footing, new Vector3(block.Size.x + .064f, .72f, block.Size.z + .064f), baseStone);
            Cube(house, "Eave", roofBlock.Center - block.Center, roofBlock.Size, timber);
            var roofHeight = roofBlock.Max.y - block.Center.y - .03f;
            P4SharedHouseBuilder.Fit(house, "Roof_RoundTiles_8x12", new Vector3(0f, roofHeight, 0f),
                new Vector3(8.15f, 1.84f, 9.04f), 0f, true);
            foreach (var end in new[] {-1f, 1f})
                P4SharedHouseBuilder.Fit(house, "Roof_Front_Brick8", new Vector3(0f, roofHeight, end * 4.38f),
                    new Vector3(7.85f, 1.84f, .26f), end < 0f ? 0f : 180f);
            P4SharedHouseBuilder.Fit(house, "Prop_Chimney", new Vector3(1.85f, roofHeight + .83f, -1.55f),
                new Vector3(.71f, 1.06f, .71f));
            Face(house, new Vector3(-block.Size.x * .5f - .035f, 0f, 0f), -90f, block.Size.z);
            Face(house, new Vector3(0f, 0f, block.Size.z * .5f + .035f), 0f, block.Size.x);
            Face(house, new Vector3(0f, 0f, -block.Size.z * .5f - .035f), 180f, block.Size.x);
        }

        private static void Face(Transform house, Vector3 center, float yaw, float width)
        {
            var face = P410EquipmentStoreBuilder.Empty(house, "Facade", center);
            face.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var timber = Kit("MI_WoodTrim");
            var stone = Kit("MI_RockTrim");
            var shutter = P4SharedHouseBuilder.Mat("VillageShutter", new Color(.17f, .34f, .36f), .25f);
            var glass = P4SharedHouseBuilder.Mat("VillageGlass", new Color(.24f, .36f, .40f), .44f);
            Cube(face, "LevelBand", new Vector3(0f, -.12f, 0f), new Vector3(width, .16f, .10f), timber);
            foreach (var side in new[] { -1f, 1f })
            {
                Cube(face, "CornerStone", new Vector3(side * (width / 2f - .13f), 0f, -.007f),
                    new Vector3(.25f, 5.08f, .069f), stone);
                foreach (var floor in new[] { -1.16f, 1.02f })
                    Window(face, new Vector3(side * width * .25f, floor, .026f), timber, stone, shutter, glass);
            }
        }

        private static void Window(Transform face, Vector3 center, Material timber, Material stone, Material shutter, Material glass)
        {
            var window = P410EquipmentStoreBuilder.Empty(face, "ShutteredWindow", center);
            Cube(window, "Frame", Vector3.zero, new Vector3(1.25f, 1.30f, .085f), timber);
            Cube(window, "Recess", new Vector3(0f, 0f, .046f), new Vector3(1.02f, 1.08f, .023f), glass);
            Cube(window, "Sill", new Vector3(0f, -.63f, .09f), new Vector3(1.43f, .12f, .21f), stone);
            Cube(window, "Mullion", new Vector3(0f, 0f, .067f), new Vector3(.048f, 1.09f, .027f), timber);
            Cube(window, "Crossbar", new Vector3(0f, .07f, .067f), new Vector3(1.04f, .048f, .027f), timber);
            foreach (var x in new[] { -.834f, .834f })
            {
                Cube(window, "Shutter", new Vector3(x, 0f, .019f), new Vector3(.415f, 1.2f, .054f), shutter);
                foreach (var y in new[] { -.32f, .32f })
                    Cube(window, "ShutterBrace", new Vector3(x, y, .055f), new Vector3(.41f, .074f, .035f), timber);
            }
        }

        private static void AddAwning(Transform parent, string name, int slot, Mesh mesh, Color color)
        {
            // The existing service anchors face +Z. The canopy sits above the sign
            // and leaves the full customer corridor open at player height.
            var anchor = ContinuousTownLayout.StorefrontPositions[slot];
            var root = P410EquipmentStoreBuilder.Empty(parent, name, anchor + new Vector3(0f, 3.17f, .83f));
            var fabric = P4SharedHouseBuilder.Mat(name, color, .08f);
            fabric.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            P410VillageMeshes.Place(root, "Canvas", Vector3.zero, mesh, fabric);
            var timber = Kit("MI_WoodTrim");
            var trim = P4SharedHouseBuilder.Mat("AwningHem", new Color(.75f, .64f, .47f), .15f);
            Cube(root, "FrontBar", new Vector3(0f, -.045f, .94f), new Vector3(3.12f, .045f, .047f), trim);
            Cube(root, "WallRail", new Vector3(0f, .47f, -.85f), new Vector3(3.16f, .075f, .075f), timber);
            foreach (var x in new[] { -1.37f, 1.37f })
            {
                Cube(root, "Arm", new Vector3(x, -.036f, .06f), new Vector3(.055f, .058f, 1.8f), timber);
                Cube(root, "Diagonal", new Vector3(x, -.21f, -.31f), new Vector3(.05f, .05f, .87f),
                    timber, new Vector3(-24f, 0f, 0f));
            }
        }

        private static void CoastalRoute(Transform parent)
        {
            var route = P410EquipmentStoreBuilder.Empty(parent, "CoastalRoute", Vector3.zero);
            const float ground = ContinuousTownLayout.WalkSurfaceY;
            var stone = Kit("MI_RockTrim");
            var wood = Kit("MI_WoodTrim");

            // Thin visual paving on the existing east street slab. The old
            // street paving sits 3 cm high, so it stays on top where they meet.
            for (var x = 5f; x <= 9f; x += 2f)
                for (var z = -21f; z <= -17f; z += 2f)
                    P4SharedHouseBuilder.Fit(route, "Floor_UnevenBrick", new Vector3(x, ground + .007f, z),
                        new Vector3(1.985f, .014f, 1.985f));
            foreach (var side in new[] { -1f, 1f })
                Cube(route, "HomeLaneStoneEdge", new Vector3(side * 3.04f, ground + .014f, -39f),
                    new Vector3(.24f, .025f, 5.7f), stone);

            // Desert sand gives way to a weathered board path across the dry
            // beach. Both pieces follow existing surfaces and leave the repair
            // area and the sloped ramp clear.
            var boardwalk = P410EquipmentStoreBuilder.Empty(route, "BeachBoardwalk", new Vector3(-.15f, ground, -14.1f));
            Deck(boardwalk, new Vector2(2.92f, 4.45f), "BeachBoardwalkSlats", wood);
            var pier = P410EquipmentStoreBuilder.Empty(route, "PierDeck", new Vector3(9f, ground, -5.25f));
            Deck(pier, new Vector2(1.94f, 3.45f), "PierDeckSlats", wood);
            var terrace = P410EquipmentStoreBuilder.Empty(route, "TerraceInset",
                new Vector3(-17.02f, WestShoreWalk.TerraceY, -.86f));
            Deck(terrace, new Vector2(2.24f, 4.6f), "TerraceDeckSlats", wood);

            // Weathered stone at the sides of the beach, beyond the approach,
            // ramp and boat-repair corridors.
            ShoreRock(route, "shore-rock-2", new Vector3(-12.5f, ground - .10f, -15.05f), .57f, 34f);
            ShoreRock(route, "shore-rock-4", new Vector3(-13.75f, ground - .13f, -15.1f), .65f, 117f);
            ShoreRock(route, "shore-rock-3", new Vector3(12.6f, ground - .12f, -12.65f), .62f, 64f);
            ShoreRock(route, "shore-rock-1", new Vector3(13.7f, ground - .11f, -13.2f), .55f, 166f);
        }

        private static void Deck(Transform parent, Vector2 size, string name, Material wood)
        {
            var slats = P410VillageMeshes.DeckSlats(name, size.x, size.y);
            P410VillageMeshes.Place(parent, "WeatheredPlanks", new Vector3(0f, .027f, 0f), slats, wood);
            foreach (var side in new[] { -1f, 1f })
                Cube(parent, "EdgeTrim", new Vector3(side * (size.x * .5f - .047f), .023f, 0f),
                    new Vector3(.094f, .027f, size.y), wood);
        }

        private static void ShoreRock(Transform parent, string id, Vector3 position, float scale, float yaw)
        {
            var path = "Assets/DeepDive/Art/Resources/ShoreKit/" + id + ".prefab";
            var resource = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var rock = (GameObject)PrefabUtility.InstantiatePrefab(resource, parent);
            rock.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            rock.transform.localScale = Vector3.one * scale;
            foreach (var collider in rock.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);
        }

        private static Material Kit(string name) => P410EquipmentStoreBuilder.Kit(name);

        private static void Cube(Transform parent, string name, Vector3 position, Vector3 size, Material material, Vector3? euler = null)
        {
            P410EquipmentStoreBuilder.Prim(parent, PrimitiveType.Cube, name, position, size, material, euler);
        }
    }
}
