using System;
using System.Collections.Generic;
using System.Linq;
using DeepDive.Core.Contracts;
using DeepDive.Network;
using DeepDive.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeepDive.Composition
{
    // P4.6-A: a deterministic, non-networked town blockout in the SAME scene as the coast.
    // All clients author exactly the same terrain on load; no additional scene/NetworkObject
    // authority is introduced. The P3 beach, water, routes and authored service IDs stay intact.
    // This is a foundation, not proof of the P4.6 four-player/three-day acceptance.
    public static class ContinuousTownLayout
    {
        public const string SceneName = "DiveTestArea";
        public const string RootName = "P46_ContinuousTown";
        public static readonly Vector3 HomeOrigin = new Vector3(0f, 8.4f, -48f);
        public const float WalkSurfaceY = 8.4f;
        public const float SlabThickness = 0.6f;
        // #138 fills stop 5cm above SwimVolume's top (8.0) and 1.05m above the arena walls (7.0).
        public const float FillThickness = 0.35f;
        // Taller than stepOffset (0.3) and nobody can jump, so an edge fence cannot be climbed.
        public const float EdgeHeight = 1.2f;

        public static readonly Vector3[] StorefrontPositions =
        {
            new Vector3(-10f, WalkSurfaceY, -29f),
            // #357: the fish buyer (slot 1) is the enterable fish shop on the east block now, mirroring the equipment store; the harbour
            // vendor's stall (slot 3) took the fish stall's old place. Service ids and slots are unchanged, only these two positions swapped.
            new Vector3(10.1f, WalkSurfaceY, -29f),
            new Vector3(3.4f, WalkSurfaceY, -29f),
            new Vector3(-3.3f, WalkSurfaceY, -29f)
        };

        // #249: the real, enterable equipment store (Resources/CityKit/EquipmentStore) replaces the equipment stall. It is placed as a child of the
        // equipment service anchor (slot 0) so Mehmet's EquipmentStoreShopBinding binds its shelves and till: the shopkeeper point is the anchor, the
        // customer point stays the town's usual 1.7 m (+Z) in front of it, and the door faces +Z, towards the main street and the beach.
        public const string EquipmentStoreResource = "CityKit/EquipmentStore";
        public const string EquipmentStoreName = "EquipmentStore";
        public static readonly Vector3 EquipmentStoreOffset = new Vector3(0f, 0f, 7.15f);   // anchor -> store origin (the front wall's outer line)
        public const float EquipmentStoreYaw = 180f;
        // Where a walker enters: one point on the street in front of the door, one just inside (world, on the walk surface).
        public static readonly Vector3 EquipmentStoreDoorOutside = new Vector3(-10f, WalkSurfaceY, -19.6f);
        public static readonly Vector3 EquipmentStoreDoorInside = new Vector3(-10f, WalkSurfaceY, -23.2f);
        // From the door to the counter round the display table in the middle of the shop (the aisle on its east side, 1.9 m from the axis).
        public static readonly Vector3 EquipmentStoreAisleNear = new Vector3(-11.9f, WalkSurfaceY, -23.85f);
        public static readonly Vector3 EquipmentStoreAisleFar = new Vector3(-11.9f, WalkSurfaceY, -26.45f);

        // #296: the side street from the square to the store door. The straight line between them hugs the store's north-east
        // corner (x -4.7, z -21.5), where walkers rubbed it and two going opposite ways jammed; this way keeps 1.6 m off it.
        // The dressing paves it and lights the corner; walkers and tests follow it.
        public static readonly Vector3[] StoreStreet =
        {
            new Vector3(0f, WalkSurfaceY, -29f), new Vector3(-2.5f, WalkSurfaceY, -24f), new Vector3(-3.2f, WalkSurfaceY, -20f),
            EquipmentStoreDoorOutside
        };

        // #357: the real fish shop (Resources/CityKit/FishShop), a child of the fish buyer service point like the equipment store is of its own:
        // the clerk stands on the anchor, the customer 1.7 m in front (+Z), the 2.6 m door faces the main street.
        public const string FishShopResource = "CityKit/FishShop";
        public const string FishShopName = "FishShop";
        public static readonly Vector3 FishShopOffset = new Vector3(0f, 0f, 7.15f);
        public const float FishShopYaw = 180f;
        public static readonly Vector3 FishShopDoorOutside = new Vector3(10.1f, WalkSurfaceY, -19.6f);
        public static readonly Vector3 FishShopDoorInside = new Vector3(10.1f, WalkSurfaceY, -23.2f);

        public const string AnchorsName = "Anchors";
        public const string ZonesName = "Zones";
        public static readonly Vector3 TownSquareCenter = new Vector3(0f, WalkSurfaceY, -29f);

        // #138: the home rig's placement, the single source of the home anchors. Since PR-2 the DiveTestArea
        // rig (HomeSceneSetup beds/storage, HomePcAnchor PC) reads those anchors and keeps no copy; PrepArea
        // keeps its own legacy values. Positions are local to HomeOrigin.
        public static class HomeRig
        {
            // #138 PR-2: 1.05m between beds (>= 2 x (radius + skin) = 0.86) and 1.75m side corridors.
            public static readonly float[] BedXs = { -3.45f, -1.15f, 1.15f, 3.45f };
            public const float BedLocalY = 0.3f;
            public const float BedLocalZ = 3.45f;
            public const float BedYaw = 180f;
            public static readonly Vector3 BedSize = new Vector3(1.25f, 0.35f, 2.05f);
            public static readonly Vector3 StorageLocal = new Vector3(-3.9f, 0.8f, -3.55f);
            public static readonly Vector3 StorageSize = new Vector3(1.35f, 1.6f, 0.75f);
            public static readonly Vector3 PcLocal = new Vector3(3.9f, 0.6f, -3.55f);
            public static readonly Vector3 PcSize = new Vector3(1.4f, 1.2f, 0.7f);
            // The open facade line (north end of HomeLeft/HomeRight); faces out of the house (+z).
            public static readonly Vector3 DoorLocal = new Vector3(0f, 0f, 6f);
            // The clear middle of the room: >= 1.57m to the beds, >= 1.3m to storage/PC, >= 4m to a wall.
            public static readonly Vector3[] SpawnLocal =
            {
                new Vector3(-1.5f, 0f, -1.5f),
                new Vector3(1.5f, 0f, -1.5f),
                // Keep >= one diver diameter from the middle beds' exit poses.
                new Vector3(-1.5f, 0f, -0.25f),
                new Vector3(1.5f, 0f, -0.25f)
            };

            public static Vector3 Bed(int index) => HomeOrigin + new Vector3(BedXs[index], BedLocalY, BedLocalZ);
            public static Vector3 Storage => HomeOrigin + StorageLocal;
            public static Vector3 Pc => HomeOrigin + PcLocal;
            public static Vector3 Door => HomeOrigin + DoorLocal;
            public static Vector3 Spawn(int index) => HomeOrigin + SpawnLocal[index];
        }

        // #138 zone volumes (world min/max). Data only: WorldZoneField reads them, physics never does.
        public static class ZoneVolumes
        {
            public static readonly Vector3 HomeMin = new Vector3(-5.825f, 7.9f, -53.825f);
            public static readonly Vector3 HomeMax = new Vector3(5.825f, 11.4f, -42f);
            public static readonly Vector3 DockMin = new Vector3(7f, 7.9f, -11f);
            public static readonly Vector3 DockMax = new Vector3(11f, 13f, -3.5f);
            public static readonly Vector3 TownMin = new Vector3(-15.75f, 7.9f, -55.8f);
            // #301: reaches east over the east neighbourhood (nothing else is walkable east of the arena wall).
            public static readonly Vector3 TownMax = new Vector3(26.75f, 13f, -14.75f);
            // #302: west and north far enough to hold the west shore walk and its terrace. Water still resolves to Sea first.
            public static readonly Vector3 CoastMin = new Vector3(-20.5f, 4.5f, -14.75f);
            public static readonly Vector3 CoastMax = new Vector3(15f, 13f, 2.5f);
        }

        // #301: a small neighbourhood east of the square. Two lanes leave the square through openings in its east fence,
        // run round the east building (north of it and south of it) and meet in a court behind it, so a walker can go
        // out by one lane and come back by the other. Lanes 3.5 m and the court 5 m wide: two divers pass, four do not jam.
        public static class EastCourt
        {
            public const float LaneNorthMinZ = -24.5f, LaneNorthMaxZ = -21f;
            public const float LaneSouthMinZ = -35.5f, LaneSouthMaxZ = -32f;
            public const float CourtMinX = 21.5f, CourtMaxX = 26.5f;
            public const float WestX = 14f;
            // Where a walker stands in each lane mouth, in the court and on the far side of the building. The north lane is
            // 3 m clear between the fence (z -21) and the building face (z -24), the south lane 3.5 m.
            public static readonly Vector3 NorthMouth = new Vector3(13f, WalkSurfaceY, -22.5f);
            public static readonly Vector3 SouthMouth = new Vector3(13f, WalkSurfaceY, -33.75f);
            public static readonly Vector3 NorthLane = new Vector3(18f, WalkSurfaceY, -22.5f);
            public static readonly Vector3 SouthLane = new Vector3(18f, WalkSurfaceY, -33.75f);
            public static readonly Vector3 CourtNorth = new Vector3(24f, WalkSurfaceY, -22.5f);
            public static readonly Vector3 CourtMiddle = new Vector3(24f, WalkSurfaceY, -28f);
            public static readonly Vector3 CourtSouth = new Vector3(24f, WalkSurfaceY, -33.75f);
            // The loop as walked: out by the north lane, round the court, back by the south lane.
            public static readonly Vector3[] Loop = { NorthMouth, NorthLane, CourtNorth, CourtMiddle, CourtSouth, SouthLane, SouthMouth };
        }

        // #354 (option A, Mehmet 4 Dec): one walkable town line through the pieces that already exist, with no new
        // coordinates for the scene, the home or the service anchors. Out of the house, round the east neighbourhood
        // (#301) back into the main street, along it into the store side street (#296) to the equipment store door, out of
        // the beach's west fence onto the west walk (#302) and up to its terrace for the view over the harbour, back down
        // and across the beach south of the repair cradle onto the pier. Home again the short way past the fish and the
        // recording buyers. It is a line to walk, not a gate: every short way stays open. Walkers and tests follow it.
        public static class PedestrianLine
        {
            public static readonly Vector3 TerraceStop = new Vector3(-16.45f, WestShoreWalk.TerraceY, -4.05f);   // the terrace's near edge, over the harbour

            // Every leg keeps the town dressing's own placement rule (1.1 m + the prop's radius off a route) and 0.6 m off the
            // props' drawn bounds. Since #357's fish shop stands on the east block, the east court's north lane no longer
            // opens onto the square: the line goes into the court and back by the south lane (the mast is the turn), north
            // up route e's own x 0.8 to the main street, the store side street (#296) and the store door, from there the
            // shopping route's leg (b) towards the beach and the west walk (#302), then across the beach 1.15 m south of
            // the unrepaired hull to the pier.
            public static readonly Vector3[] Outbound =
            {
                HomeRig.Door, P(0f, -36f), P(3.2f, -35.4f), P(13.4f, -35.4f),
                P(16f, -34.6f), P(19.5f, -34.6f), P(22.1f, -32.4f), P(22.1f, -30.5f),   // the south lane into the court, to the mast
                P(19.5f, -33.6f), P(16f, -33.6f), P(13.4f, -34.4f),                       // and back out
                P(0.8f, -34.4f), P(0.8f, -20.6f), P(-3.2f, -19.7f), EquipmentStoreDoorOutside,   // north of the store door line
                P(-6f, -16f), P(-9.6f, -14.2f), P(-13f, -13.25f),
                WestShoreWalk.LandingPoint, WestShoreWalk.RampFoot, WestShoreWalk.RampTop, TerraceStop,
                WestShoreWalk.RampTop, WestShoreWalk.RampFoot, WestShoreWalk.LandingPoint, P(-13f, -13.25f),
                P(0.3f, -15.9f), P(7.8f, -15.9f),   // the beach 1.15 m south of the unrepaired hull on the cradle
                P(8.6f, -12.6f), P(9f, -9f), P(9f, -4f)
            };

            // Index of the store door in Outbound: home -> store -> pier is the walk Mehmet's 130-150 m / 35-40 s target reads.
            public static int StoreIndex => System.Array.IndexOf(Outbound, EquipmentStoreDoorOutside);
            public static int TerraceIndex => System.Array.IndexOf(Outbound, TerraceStop);

            // Home past the fish buyer (inside #357's fish shop, through its door and back out, the way route c goes) and the
            // recording buyer.
            public static readonly Vector3[] Return =
            {
                P(9f, -4f), P(9f, -9f), P(9f, -12.5f),
                FishShopDoorOutside, FishShopDoorInside, StorefrontPositions[1] + Vector3.forward * 1.7f,   // the fish buyer's counter
                FishShopDoorInside, FishShopDoorOutside,
                P(2.6f, -19.6f), P(2.6f, -26.2f), StorefrontPositions[2] + Vector3.forward * 1.7f,   // the recording buyer's
                P(0.5f, -27.3f), P(0f, -36f), HomeRig.Door
            };

            public static float Length(Vector3[] line, int from = 0, int to = -1)
            {
                if (to < 0) to = line.Length - 1;
                var length = 0f;
                for (var i = from + 1; i <= to; i++)
                    length += Vector2.Distance(new Vector2(line[i - 1].x, line[i - 1].z), new Vector2(line[i].x, line[i].z));
                return length;
            }

            private static Vector3 P(float x, float z) => new Vector3(x, WalkSurfaceY, z);
        }

        public enum BlockMaterial { Sand, Building }

        // #153: one built cube, world center and size. Build() creates exactly these rows in list order;
        // tests derive their walk surfaces, edges and seams from them instead of keeping a second copy.
        public readonly struct TownBlock
        {
            public readonly string Name;
            public readonly Vector3 Center;
            public readonly Vector3 Size;
            public readonly BlockMaterial Material;
            public readonly bool HasCollider;

            public TownBlock(string name, Vector3 center, Vector3 size, BlockMaterial material, bool hasCollider)
            {
                Name = name;
                Center = center;
                Size = size;
                Material = material;
                HasCollider = hasCollider;
            }

            public Vector3 Min => Center - Size * 0.5f;
            public Vector3 Max => Center + Size * 0.5f;
        }

        // Walk slabs. The old south wall ends at y=7 while dry beach is y=8.4, so the sidewalk crosses
        // ABOVE the wall without touching it or altering arena physics. A 0.6m-thick slab has top exactly
        // at 8.4, flush with Beach_Platform.
        public static readonly IReadOnlyList<TownBlock> Slabs = new[]
        {
            Slab("CoastWalk", new Vector2(0f, -16.25f), new Vector2(7.5f, 7.0f)),
            // Players approach the west/east shop plots diagonally from the beach. The
            // narrow old street left both approaches above empty space at z=-18..-22.
            Slab("MainStreet", new Vector2(0f, -22f), new Vector2(22f, 13f)),
            Slab("TownSquare", new Vector2(0f, -29f), new Vector2(28f, 14f)),
            Slab("HouseApproach", new Vector2(0f, -40f), new Vector2(7.5f, 12f)),
            Slab("HomePlot", new Vector2(0f, -49f), new Vector2(15f, 13f)),
            // #301 east neighbourhood, flush with the square at 8.4.
            SlabMinMax("EastLaneNorth", EastCourt.WestX, EastCourt.CourtMinX, EastCourt.LaneNorthMinZ, EastCourt.LaneNorthMaxZ),
            SlabMinMax("EastLaneSouth", EastCourt.WestX, EastCourt.CourtMinX, EastCourt.LaneSouthMinZ, EastCourt.LaneSouthMaxZ),
            SlabMinMax("EastCourt", EastCourt.CourtMinX, EastCourt.CourtMaxX, EastCourt.LaneSouthMinZ, EastCourt.LaneNorthMaxZ),
            // The east building stands on its own plot between the lanes, so the lanes have no open side under it.
            SlabMinMax("EastBuildingPlot", EastCourt.WestX, EastCourt.CourtMinX, EastCourt.LaneSouthMaxZ, EastCourt.LaneNorthMinZ)
        };

        // Physical facades outside the square's pedestrian area. No collider is placed over the paths or
        // shop customer marks; service range remains host-validated. Home has an open front so the player
        // can enter from the square on foot; all home targets (beds/storage/PC) stand on the anchors built
        // below (HomeSceneSetup).
        public static readonly IReadOnlyList<TownBlock> Structures = new[]
        {
            // (The west backdrop block stood where the equipment store is now: the real store replaces it.)
            new TownBlock("MainBuilding_East", new Vector3(18f, 11.0f, -28f), new Vector3(7f, 5.2f, 8f), BlockMaterial.Building, true),
            new TownBlock("TownRoof_East", new Vector3(18f, 13.65f, -28f), new Vector3(8f, 0.4f, 9f), BlockMaterial.Sand, false),
            new TownBlock("HomeBack", HomeOrigin + new Vector3(0f, 1.5f, -6f), new Vector3(12f, 3f, 0.35f), BlockMaterial.Building, true),
            new TownBlock("HomeLeft", HomeOrigin + new Vector3(-6f, 1.5f, 0f), new Vector3(0.35f, 3f, 12f), BlockMaterial.Building, true),
            new TownBlock("HomeRight", HomeOrigin + new Vector3(6f, 1.5f, 0f), new Vector3(0.35f, 3f, 12f), BlockMaterial.Building, true),
            new TownBlock("HomeRoof", HomeOrigin + new Vector3(0f, 3.1f, -0.2f), new Vector3(12f, 0.3f, 12f), BlockMaterial.Sand, false)
        };

        // #138 (plan section 4): close the 0.75m strip behind the beach, the street's missing shoulders and
        // the strip in front of the home plot. Additions only: no slab, house, anchor or locked value moves.
        public static readonly IReadOnlyList<TownBlock> Fills = new[]
        {
            Fill("Fill_BeachBack", new Vector2(0f, -15.125f), new Vector2(29.5f, 0.75f)),
            Fill("Fill_StreetWest", new Vector2(-12.5f, -18.75f), new Vector2(3f, 6.5f)),
            Fill("Fill_StreetEast", new Vector2(12.5f, -18.75f), new Vector2(3f, 6.5f)),
            // HomePlot ends at z -42.5 but the house walls and open facade run to -42: floor that strip.
            Fill("Fill_HomeFront", new Vector2(0f, -42.25f), new Vector2(15f, 0.5f))
        };

        // Fences on every outer town edge that drops into the void. The water-side edges (beach north,
        // wade/ramp sides, dock, ledge) stay open on purpose: they step down into the sea.
        public static readonly IReadOnlyList<TownBlock> Edges = BuildEdges();

        private static TownBlock[] BuildEdges()
        {
            var edges = new List<TownBlock>();
            // Written for the west side as (minX, maxX, minZ, maxZ); mirror -1 is the east side.
            foreach (var mirror in new[] { 1f, -1f })
            {
                var side = mirror > 0 ? "West" : "East";
                if (mirror > 0)
                {
                    // #302: the west fence opens onto the west shore walk (WestShoreWalk), z -14.5 .. -12.
                    edges.Add(Edge("Edge_Beach" + side + "South", mirror, -15.05f, -14.75f, -15.8f, WestShoreWalk.OpeningMinZ));
                    edges.Add(Edge("Edge_Beach" + side + "North", mirror, -15.05f, -14.75f, WestShoreWalk.OpeningMaxZ, -11.0f));
                }
                else edges.Add(Edge("Edge_Beach" + side, mirror, -15.05f, -14.75f, -15.8f, -11.0f));
                edges.Add(Edge("Edge_BackFillSouth" + side, mirror, -14.75f, -14.0f, -15.8f, -15.5f));
                if (mirror > 0)
                {
                    // West: the equipment store (z -30.16 .. -21.54, its own walls) stands on this edge; the fence runs up to it on both sides.
                    edges.Add(Edge("Edge_Town" + side + "South", mirror, -14.3f, -14.0f, -36.3f, -30.4f));
                    edges.Add(Edge("Edge_Town" + side + "North", mirror, -14.3f, -14.0f, -21.3f, -15.5f));
                }
                else
                {
                    // #301: the east fence opens onto the two lanes; between them the east building (on its plot) closes the side.
                    edges.Add(Edge("Edge_Town" + side + "North", mirror, -14.3f, -14.0f, EastCourt.LaneNorthMaxZ, -15.5f));
                    edges.Add(Edge("Edge_Town" + side + "South", mirror, -14.3f, -14.0f, -36.3f, EastCourt.LaneSouthMinZ));
                }
                edges.Add(Edge("Edge_SquareSouth" + side, mirror, -14.3f, -3.75f, -36.3f, -36.0f));
                edges.Add(Edge("Edge_Approach" + side, mirror, -4.05f, -3.75f, -42.0f, -36.0f));
                // Outside the facade line (z -42), so the house front stays open between the walls.
                edges.Add(Edge("Edge_PlotNorth" + side, mirror, -7.8f, -3.75f, -42.0f, -41.7f));
                edges.Add(Edge("Edge_Plot" + side, mirror, -7.8f, -7.5f, -55.8f, -41.7f));
            }
            edges.Add(Edge("Edge_PlotSouth", 1f, -7.8f, 7.8f, -55.8f, -55.5f));
            // #301: the neighbourhood's outer sides drop into the void.
            edges.Add(Edge("Edge_EastLaneNorthOuter", 1f, EastCourt.WestX + 0.3f, EastCourt.CourtMaxX + 0.3f, EastCourt.LaneNorthMaxZ, EastCourt.LaneNorthMaxZ + 0.3f));
            edges.Add(Edge("Edge_EastCourtEast", 1f, EastCourt.CourtMaxX, EastCourt.CourtMaxX + 0.3f, EastCourt.LaneSouthMinZ - 0.3f, EastCourt.LaneNorthMaxZ + 0.3f));
            edges.Add(Edge("Edge_EastLaneSouthOuter", 1f, EastCourt.WestX, EastCourt.CourtMaxX + 0.3f, EastCourt.LaneSouthMinZ - 0.3f, EastCourt.LaneSouthMinZ));
            return edges.ToArray();
        }

        // Build order: slabs, structures, fills, edges.
        public static IEnumerable<TownBlock> AllBlocks => Slabs.Concat(Structures).Concat(Fills).Concat(Edges);

        public static TownBlock FindBlock(string name)
        {
            foreach (var block in AllBlocks)
                if (block.Name == name) return block;
            throw new ArgumentException("no town block " + name, nameof(name));
        }

        private static TownBlock Slab(string name, Vector2 xz, Vector2 size) =>
            new TownBlock(name,
                new Vector3(xz.x, WalkSurfaceY - SlabThickness / 2f, xz.y),
                new Vector3(size.x, SlabThickness, size.y), BlockMaterial.Sand, true);

        private static TownBlock SlabMinMax(string name, float minX, float maxX, float minZ, float maxZ) =>
            Slab(name, new Vector2((minX + maxX) / 2f, (minZ + maxZ) / 2f), new Vector2(maxX - minX, maxZ - minZ));

        private static TownBlock Fill(string name, Vector2 xz, Vector2 size) =>
            new TownBlock(name,
                new Vector3(xz.x, WalkSurfaceY - FillThickness / 2f, xz.y),
                new Vector3(size.x, FillThickness, size.y), BlockMaterial.Sand, true);

        // Stands on the void side of a walk edge, from the walk surface up EdgeHeight.
        private static TownBlock Edge(string name, float mirror, float minX, float maxX, float minZ, float maxZ) =>
            new TownBlock(name,
                new Vector3(mirror * (minX + maxX) / 2f, WalkSurfaceY + EdgeHeight / 2f, (minZ + maxZ) / 2f),
                new Vector3(maxX - minX, EdgeHeight, maxZ - minZ), BlockMaterial.Building, true);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == SceneName) Build(scene);
        }

        // Idempotent for reconnects and editor test calls. World layout does not move
        // NetworkPlayer/Boat state; it only positions scenery and existing shop anchors.
        public static void Build(Scene scene)
        {
            if (!scene.IsValid() || scene.name != SceneName) return;
            var root = FindRoot(scene, RootName);
            if (root != null) return;

            root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            var parent = root.transform;
            var sand = MaterialFromScene(scene, "Beach_Platform");
            var building = MaterialFromScene(scene, "Wall_S") ?? sand;

            foreach (var block in AllBlocks)
                Block(parent, block.Name, block.Center, block.Size,
                    block.Material == BlockMaterial.Building ? building : sand, block.HasCollider);

            BuildAnchors(parent);
            SuppliedTownArt.Town(parent);
            TownDressing.Place(parent);   // #171: fences, paving, lamps and props over the bare blocks (visual only)
            WestShoreWalk.Build(scene);   // #302: the walk off the beach's west fence opening, built with the town it joins
            ShoreRampApron.Build(scene);   // #297: a sloped side join from the beach onto the dock ramp
            BuildZones(scene, parent);

            var services = FindRoot(scene, "TownServices");
            if (services == null)
            {
                Debug.LogError("P46_TOWN_SERVICES_MISSING: authored NPC anchors required");
                return;
            }
            var anchors = services.GetComponentsInChildren<ServicePointAnchor>(true);
            int moved = 0;
            foreach (var anchor in anchors)
            {
                var id = anchor.Definition.ServiceId;
                int slot = id switch
                {
                    "shop-equipment" => 0,
                    "buyer-fish" => 1,
                    "buyer-recording" => 2,
                    "vendor-vehicle" => 3,
                    _ => -1
                };
                if (slot < 0) continue;
                anchor.transform.SetPositionAndRotation(StorefrontPositions[slot], Quaternion.identity);
                moved++;
            }
            if (moved != StorefrontPositions.Length)
                Debug.LogError($"P46_SHOP_ANCHORS_INCOMPLETE moved={moved}/{StorefrontPositions.Length}");
            foreach (var anchor in anchors)
            {
                if (anchor.Definition.ServiceId == "shop-equipment") PlaceEquipmentStore(anchor);
                else if (anchor.Definition.ServiceId == "buyer-fish") PlaceFishShop(anchor);
            }

            Debug.Log($"P46_CONTINUOUS_TOWN_READY shops={moved} home={HomeOrigin} scene={scene.name}");
        }

        // Idempotent. The store is a child of the equipment anchor, so a store that is already there (an authored one, or a second Build) is kept.
        private static void PlaceEquipmentStore(ServicePointAnchor anchor)
        {
            if (anchor.GetComponentInChildren<EquipmentStoreLayout>(true) != null) return;
            var prefab = Resources.Load<GameObject>(EquipmentStoreResource);
            if (prefab == null)
            {
                Debug.LogError("P410_STORE_MISSING " + EquipmentStoreResource);
                return;
            }
            var store = UnityEngine.Object.Instantiate(prefab, anchor.transform);
            store.name = EquipmentStoreName;
            store.transform.localPosition = EquipmentStoreOffset;
            store.transform.localRotation = Quaternion.Euler(0f, EquipmentStoreYaw, 0f);
            // The clerk's old colour plate hangs 2.9 m up: inside the store it would float under the ceiling.
            var oldSign = anchor.transform.Find("Sign");
            if (oldSign != null) foreach (var r in oldSign.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        }

        // Idempotent, like the store: an existing building under the fish buyer is kept.
        private static void PlaceFishShop(ServicePointAnchor anchor)
        {
            if (anchor.GetComponentInChildren<ServiceBuildingLayout>(true) != null) return;
            var prefab = Resources.Load<GameObject>(FishShopResource);
            if (prefab == null)
            {
                Debug.LogError("P357_FISH_SHOP_MISSING " + FishShopResource);
                return;
            }
            var shop = UnityEngine.Object.Instantiate(prefab, anchor.transform);
            shop.name = FishShopName;
            shop.transform.localPosition = FishShopOffset;
            shop.transform.localRotation = Quaternion.Euler(0f, FishShopYaw, 0f);
            var oldSign = anchor.transform.Find("Sign");
            if (oldSign != null) foreach (var r in oldSign.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        }

        // Empty transforms: no collider, renderer or NetworkObject. HomeSceneSetup consumes
        // beds/storage/PC; SessionNetworkAdapter consumes the home spawns for entry and mornings.
        private static void BuildAnchors(Transform parent)
        {
            var anchors = new GameObject(AnchorsName).transform;
            anchors.SetParent(parent, false);
            Anchor(anchors, WorldAnchorIds.HomeRoot, HomeOrigin, 0f);
            Anchor(anchors, WorldAnchorIds.HomeDoor, HomeRig.Door, 0f);
            for (var i = 0; i < WorldAnchorIds.HomeBedCount; i++)
                Anchor(anchors, WorldAnchorIds.HomeBed(i), HomeRig.Bed(i), HomeRig.BedYaw);
            Anchor(anchors, WorldAnchorIds.HomeStorage, HomeRig.Storage, 0f);
            Anchor(anchors, WorldAnchorIds.HomePc, HomeRig.Pc, 0f);
            for (var i = 0; i < WorldAnchorIds.HomeSpawnCount; i++)
                Anchor(anchors, WorldAnchorIds.HomeSpawn(i), HomeRig.Spawn(i), 0f);
            Anchor(anchors, WorldAnchorIds.TownSquare, TownSquareCenter, 0f);
            for (var i = 0; i < WorldAnchorIds.TownServiceSlotCount; i++)
                Anchor(anchors, WorldAnchorIds.TownServiceSlot(i), StorefrontPositions[i], 0f);
        }

        private static void Anchor(Transform parent, string id, Vector3 position, float yaw)
        {
            var go = new GameObject(id);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<WorldAnchor>().Configure(id);
        }

        // Zone volumes plus the field that reads them. Sea comes only from the scene's one WaterField;
        // without it nothing is Sea, and there is no second water path.
        private static void BuildZones(Scene scene, Transform parent)
        {
            var zones = new GameObject(ZonesName);
            zones.transform.SetParent(parent, false);
            Zone(zones.transform, "Zone_Home", PlayerZone.Home, ZoneVolumes.HomeMin, ZoneVolumes.HomeMax);
            Zone(zones.transform, "Zone_Dock", PlayerZone.Dock, ZoneVolumes.DockMin, ZoneVolumes.DockMax);
            Zone(zones.transform, "Zone_Town", PlayerZone.Town, ZoneVolumes.TownMin, ZoneVolumes.TownMax);
            Zone(zones.transform, "Zone_Coast", PlayerZone.Coast, ZoneVolumes.CoastMin, ZoneVolumes.CoastMax);

            WaterField water = null;
            var waterCount = 0;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var field in root.GetComponentsInChildren<WaterField>(true))
            {
                water = field;
                waterCount++;
            }
            if (waterCount != 1)
            {
                Debug.LogError($"P46_ZONE_WATER_MISSING fields={waterCount} scene={scene.name}");
                water = null;
            }
            zones.AddComponent<WorldZoneField>().Configure(water);
        }

        private static void Zone(Transform parent, string name, PlayerZone zone, Vector3 min, Vector3 max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = (min + max) * 0.5f;
            go.AddComponent<WorldZoneVolume>().Configure(zone, max - min);
        }

        private static GameObject FindRoot(Scene scene, string name)
        {
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == name) return root;
            return null;
        }

        private static Material MaterialFromScene(Scene scene, string objectName)
        {
            var go = FindRoot(scene, objectName);
            return go == null ? null : go.GetComponent<Renderer>()?.sharedMaterial;
        }

        private static void Block(Transform parent, string name, Vector3 position, Vector3 scale,
            Material material, bool keepCollider)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, true);
            go.transform.position = position;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;
            if (!keepCollider)
            {
                var collider = go.GetComponent<Collider>();
                if (collider != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(collider);
                    else UnityEngine.Object.DestroyImmediate(collider);
                }
            }
        }
    }
}
