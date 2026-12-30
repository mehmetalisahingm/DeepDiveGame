using System.Collections.Generic;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Network;
using DeepDive.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeepDive.P4.Tests
{
    // #138 PR-1: walk the real DiveTestArea + #143 town the way a diver's CharacterController would.
    // Every sample on a route, at <= 0.25m spacing, must have:
    //   - a non-trigger floor under it (ray from y 9.8, 2.6m long);
    //   - a step to the previous sample <= stepOffset, or a surface slope <= slopeLimit;
    //   - room for the diver capsule lifted by skin+0.01 (walk surfaces themselves excluded).
    // A sample whose floor is below 8.0 ends the route only if the zone rules call it Sea.
    public sealed class ContinuousTownWalkTests
    {
        private const string DiverPrefabPath = "Assets/DeepDive/Network/Prefabs/NetworkDiver.prefab";

        // Written values, locked against the prefab by DiverControllerMatchesTheWrittenWalkLimits.
        private const float Radius = 0.35f;
        private const float Height = 1.8f;
        private const float CenterY = 0.9f;
        private const float SlopeLimit = 45f;
        private const float StepOffset = 0.3f;
        private const float Skin = 0.08f;

        private const float SampleSpacing = 0.25f;
        private const float RayStartY = 9.8f;
        private const float RayLength = 2.6f;
        private const float WalkY = ContinuousTownLayout.WalkSurfaceY;
        private const float WaterSurfaceY = 8.0f;

        // #153: the town's own pieces come from ContinuousTownLayout; only the scene-authored coast is named here.
        private static readonly string[] SceneWalkSurfaces = { "Beach_Platform", "Beach_Wade", "Shore_Ledge", "Shore_Ramp", "Dock_Town" };

        private static readonly string[] WalkSurfaces = SceneWalkSurfaces
            .Concat(ContinuousTownLayout.Slabs.Select(b => b.Name))
            .Concat(ContinuousTownLayout.Fills.Select(b => b.Name)).ToArray();

        private static readonly string[] FillNames = ContinuousTownLayout.Fills.Select(b => b.Name).ToArray();

        private static readonly string[] EdgeNames = ContinuousTownLayout.Edges.Select(b => b.Name).ToArray();

        private static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);
        private static Vector2 HomeLocal(float x, float z) => XZ(ContinuousTownLayout.HomeOrigin) + new Vector2(x, z);
        private static Vector2 Customer(Vector3 shop) => new Vector2(shop.x, shop.z + TownStorefront.CustomerSpot);

        // #249: the equipment shop (slot 0) is a real building with a door on the main street side, so its customer point is reached through
        // the door, not across its walls. The other three stalls are open counters.
        private static readonly Vector2 StoreDoorOutside = XZ(ContinuousTownLayout.EquipmentStoreDoorOutside);
        private static readonly Vector2 StoreDoorInside = XZ(ContinuousTownLayout.EquipmentStoreDoorInside);
        private static readonly Vector2 StoreAisleNear = XZ(ContinuousTownLayout.EquipmentStoreAisleNear);
        private static readonly Vector2 StoreAisleFar = XZ(ContinuousTownLayout.EquipmentStoreAisleFar);
        private static readonly Vector2 StreetMiddle = new Vector2(0f, StoreDoorOutside.y);
        private static readonly Vector2 FishDoorOutside = XZ(ContinuousTownLayout.FishShopDoorOutside);
        private static readonly Vector2 FishDoorInside = XZ(ContinuousTownLayout.FishShopDoorInside);

        private static Vector2[] ShopRoute(Vector2 from, int slot)
        {
            var customer = Customer(ContinuousTownLayout.StorefrontPositions[slot]);
            if (slot == 1)
            {
                // #357: the fish buyer is the fish shop on the east block, door on the main street, no table inside.
                var fishRoute = new List<Vector2> { from };
                if (from.y < FishDoorOutside.y - 1f) fishRoute.Add(StreetMiddle);
                fishRoute.AddRange(new[] { FishDoorOutside, FishDoorInside, customer });
                return fishRoute.ToArray();
            }
            if (slot != 0) return new[] { from, customer };
            var route = new List<Vector2> { from };
            if (from.y < StoreDoorOutside.y - 1f) route.Add(StreetMiddle);   // from the square: up through the gap between the stalls first
            route.AddRange(new[] { StoreDoorOutside, StoreDoorInside, StoreAisleNear, StoreAisleFar, customer });
            return route.ToArray();
        }

        private static readonly Vector2 HomeInside = HomeLocal(0f, -2f);
        private static readonly Vector2 Square = XZ(ContinuousTownLayout.TownSquareCenter) + new Vector2(0f, 5f);

        // Rota 36: house -> side corridor -> along the bed ends -> door -> approach -> square -> street
        // -> coast walk -> beach -> top of the wade -> down the wade into the sea.
        // From the street on, the points sit on the scene-authored coast (beach, wade) and stay written.
        private const int DoorWaypoint = 4;
        private const int SquareWaypoint = 6;
        private static readonly Vector2[] HomeToWater =
        {
            HomeInside, HomeLocal(-4.7f, -2f), HomeLocal(-4.7f, 5f), XZ(HomeEntrance.InsideLanding), XZ(ContinuousTownLayout.HomeRig.Door),
            XZ(ContinuousTownLayout.TownSquareCenter) + new Vector2(0f, -7f), Square, new Vector2(0f, -16f),
            new Vector2(0f, -12.5f), new Vector2(-6.5f, -11.2f), new Vector2(-6.5f, -5f)
        };

        // The branch: beach -> ledge -> dock (scene-authored).
        private static readonly Vector2[] BeachToDock =
        {
            new Vector2(0f, -12.5f), new Vector2(9f, -12.5f), new Vector2(9f, -9f), new Vector2(9f, -4f)
        };

        [Test]
        public void WorldSmokeReportSurvivesDestroyedOwnerAfterDisconnect()
        {
            // #207: NGO despawns the owner after a peer failure. Unity's destroyed object
            // retains a managed wrapper, so null-conditional navigation is not safe.
            Assert.AreEqual("missing", DeepDive.P1.Lab.ContinuousWorldSmokeDriver.PositionForReport(null));
            var go = new GameObject("P207-despawned-owner");
            DeepDive.Network.NetworkPlayer owner = null;
            try
            {
                owner = go.AddComponent<DeepDive.Network.NetworkPlayer>();
                Assert.AreNotEqual("missing", DeepDive.P1.Lab.ContinuousWorldSmokeDriver.PositionForReport(owner));
                Object.DestroyImmediate(go);
                Assert.AreEqual("missing", DeepDive.P1.Lab.ContinuousWorldSmokeDriver.PositionForReport(owner));
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void WorldSmokeMissingParticipantFailsBeforeMisleadingWaypointTimeout()
        {
            System.Func<int, int, int, bool> lost =
                DeepDive.P1.Lab.ContinuousWorldSmokeDriver.RequiredParticipantDisconnected;
            Assert.IsFalse(lost(0, 4, 3), "Lobby can still be connecting");
            Assert.IsFalse(lost(1, 4, 4), "All required peers are present");
            Assert.IsTrue(lost(1, 4, 3), "A lost peer invalidates the real walk");
            Assert.IsTrue(lost(2, 4, 3), "Dock phase cannot advance without the guest");
            Assert.IsTrue(lost(4, 4, 2), "Returning through water still requires four");
            Assert.IsFalse(lost(9, 4, 3), "Final shutdown may intentionally disconnect peers");
            Assert.IsFalse(lost(2, 1, 1), "Solo must remain valid");
        }

        [Test]
        public void WorldSmokeLostLocalOwnerWritesFailureInsteadOfTimingOut()
        {
            System.Func<int, bool, bool, bool, bool> lost =
                DeepDive.P1.Lab.ContinuousWorldSmokeDriver.OwnerLostDuringWorld;
            Assert.IsFalse(lost(0, true, false, false), "Lobby should still join");
            Assert.IsFalse(lost(2, false, false, false), "No owner has been observed yet");
            Assert.IsFalse(lost(2, true, true, false), "Real scene synchronization may despawn temporarily");
            Assert.IsFalse(lost(2, true, false, true), "Owner still present");
            Assert.IsTrue(lost(2, true, false, false), "Despawned owner must report FAIL now");
            Assert.IsTrue(lost(8, true, false, false), "Return leg still requires the owner");
            Assert.IsFalse(lost(9, true, false, false), "Normal final shutdown is not a travel error");
        }

        [Test]
        public void DiverControllerMatchesTheWrittenWalkLimits()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DiverPrefabPath);
            Assert.IsNotNull(prefab, "NetworkDiver prefab missing");
            var controller = prefab.GetComponent<CharacterController>();
            Assert.IsNotNull(controller, "NetworkDiver has no CharacterController");
            Assert.AreEqual(Height, controller.height, 1e-4f);
            Assert.AreEqual(Radius, controller.radius, 1e-4f);
            Assert.AreEqual(new Vector3(0f, CenterY, 0f), controller.center);
            Assert.AreEqual(SlopeLimit, controller.slopeLimit, 1e-4f);
            Assert.AreEqual(StepOffset, controller.stepOffset, 1e-4f);
            Assert.AreEqual(Skin, controller.skinWidth, 1e-4f);
        }

        [Test]
        public void RemoteDiverInterpolationKeepsTheStrictMotionGateUnchanged()
        {
            // QA #207 artifact 14224063376: owner 4 saw 1.519926 m
            // in 0.179919 s in a single render frame. The server remains
            // authoritative at 4 m/s; interpolate the visual owner snapshot
            // rather than raising the 1.5 m genuine QA movement limit.
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DiverPrefabPath);
            Assert.IsNotNull(prefab);
            var network = prefab.GetComponent<Unity.Netcode.Components.NetworkTransform>();
            Assert.IsNotNull(network);
            Assert.IsTrue(network.Interpolate);
            Assert.AreEqual(Unity.Netcode.Components.NetworkTransform.InterpolationTypes.Lerp,
                network.PositionInterpolationType);
            Assert.AreEqual(.5f, network.PositionMaxInterpolationTime, .0001f);
            Assert.AreEqual(.001f, network.PositionThreshold, .0001f,
                "the authoritative position sync threshold must stay strict");
            var controller = prefab.GetComponent<CharacterController>();
            Assert.AreEqual(Radius, controller.radius, 1e-4f);
            Assert.AreEqual(StepOffset, controller.stepOffset, 1e-4f);
        }

        [Test]
        public void TheHomeToWaterWalkHasGroundHeadroomAndWalkableSteps()
        {
            ContinuousTownScene.With(_ =>
            {
                Assert.IsTrue(WorldAnchors.TryGetPose(WorldAnchorIds.HomeDoor, out var door));
                Assert.AreEqual(HomeToWater[DoorWaypoint], new Vector2(door.position.x, door.position.z), "route passes the door anchor");

                var main = Walk(HomeToWater);
                Assert.IsEmpty(main.Failures, Report("home -> water", main));
                Assert.IsTrue(main.ReachedSea, "the wade must end in the sea");

                var branch = Walk(BeachToDock);
                Assert.IsEmpty(branch.Failures, Report("beach -> dock", branch));
                Assert.IsFalse(branch.ReachedSea, "the dock branch stays dry");
            }, furnitureProxies: true);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void EveryShopCustomerPointIsReachableFromTheSquare(int slot)
        {
            ContinuousTownScene.With(_ =>
            {
                var walk = Walk(ShopRoute(Square, slot));
                Assert.IsEmpty(walk.Failures, Report("square -> slot " + slot, walk));
                Assert.IsFalse(walk.ReachedSea);
            }, furnitureProxies: true);
        }

        // #157: each of the four actual home spawn anchors must be able to leave the house,
        // visit every physical service counter, reach the real dock and return to its own bed area.
        // Unlike an anchor-only assertion this uses the real floor, obstacle capsule and
        // CharacterController.Move. It is an EditMode geometry/locomotion gate, NOT 4-process proof.
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void EveryHomeSpawnCanWalkShopsDockAndReturnWithoutTeleport(int slot)
        {
            ContinuousTownScene.With(scene =>
            {
                Assert.IsTrue(WorldAnchors.TryFind(WorldAnchorIds.HomeSpawn(slot), out var anchor), "home spawn " + slot);
                Assert.IsTrue(WorldZoneField.TryFind(out var zones));
                Assert.AreEqual(PlayerZone.Home, zones.ResolveZone(anchor.transform.position));

                var start = XZ(anchor.transform.position);
                var route = new List<Vector2> { start, HomeInside };
                route.AddRange(HomeToWater.Skip(1).Take(SquareWaypoint)); // room corridor -> home door -> town square
                for (var shop = 0; shop < ContinuousTownLayout.StorefrontPositions.Length; shop++)
                {
                    if (shop == 0)
                    {
                        // The equipment store: up to the street, in through the door to the counter, and back out the same way.
                        route.AddRange(new[] { StreetMiddle, StoreDoorOutside, StoreDoorInside, StoreAisleNear, StoreAisleFar,
                            Customer(ContinuousTownLayout.StorefrontPositions[0]), StoreAisleFar, StoreAisleNear, StoreDoorInside, StoreDoorOutside, StreetMiddle });
                    }
                    else if (shop == 1)
                    {
                        // The fish shop: up to the street, east to its door, in to the counter and back out.
                        route.AddRange(new[] { StreetMiddle, FishDoorOutside, FishDoorInside, Customer(ContinuousTownLayout.StorefrontPositions[1]),
                            FishDoorInside, FishDoorOutside, StreetMiddle });
                    }
                    else route.Add(Customer(ContinuousTownLayout.StorefrontPositions[shop]));
                    route.Add(Square); // no jumps between distant customer points
                }
                route.Add(HomeToWater[SquareWaypoint + 1]); // main street -> coast
                route.Add(HomeToWater[SquareWaypoint + 2]); // physical beach
                route.AddRange(BeachToDock.Skip(1)); // authored ledge -> pier
                route.AddRange(BeachToDock.Reverse().Skip(1)); // walk back, not a scene teleport
                route.Add(HomeToWater[SquareWaypoint + 1]);
                route.AddRange(HomeToWater.Take(SquareWaypoint + 1).Reverse()); // square -> door -> room
                route.Add(start);

                Assert.AreEqual(PlayerZone.Town, zones.ResolveZone(ContinuousTownLayout.TownSquareCenter));
                Assert.AreEqual(PlayerZone.Coast, zones.ResolveZone(new Vector3(0f, WalkY, -12.5f)));
                Assert.AreEqual(PlayerZone.Dock, zones.ResolveZone(new Vector3(9f, WalkY, -9f)));
                foreach (var point in route)
                    Assert.AreNotEqual(PlayerZone.Unknown,
                        zones.ResolveZone(new Vector3(point.x, WalkY, point.y)),
                        "zone not bound at waypoint " + point);

                var waypoints = route.ToArray();
                var sampled = WalkWithRadius(Radius + Skin, waypoints);
                Assert.IsEmpty(sampled.Failures, Report("spawn " + slot + " dry full roundtrip", sampled));
                Assert.IsFalse(sampled.ReachedSea, "dock service loop should remain on dry ground");
                Assert.Greater(sampled.Samples, 300, "roundtrip must really traverse the town");

                var diver = new GameObject("Test_P157_Spawn" + slot + "_Roundtrip");
                SceneManager.MoveGameObjectToScene(diver, scene);
                try
                {
                    var controller = diver.AddComponent<CharacterController>();
                    controller.height = Height;
                    controller.radius = Radius;
                    controller.center = new Vector3(0f, CenterY, 0f);
                    controller.slopeLimit = SlopeLimit;
                    controller.stepOffset = StepOffset;
                    controller.skinWidth = Skin;
                    Physics.SyncTransforms();

                    var failures = new List<string>();
                    Drive(controller, zones, waypoints, failures, out var reachedSea);
                    Assert.IsFalse(reachedSea, "spawn " + slot + " fell into sea");
                    Assert.IsEmpty(failures, "spawn " + slot + ": " + string.Join("\n", failures.Take(20)));
                    Assert.Less(Vector2.Distance(XZ(diver.transform.position), start), 0.2f,
                        "spawn " + slot + " did not physically return home");
                }
                finally
                {
                    Object.DestroyImmediate(diver);
                }
            }, furnitureProxies: true);
        }

        [Test]
        public void CharacterControllerMovedAlongTheRouteNeverDropsBelowTheWalkSurface()
        {
            ContinuousTownScene.With(scene =>
            {
                Assert.IsTrue(WorldZoneField.TryFind(out var zones));
                var diver = new GameObject("Test_P46_WalkingDiver");
                SceneManager.MoveGameObjectToScene(diver, scene);
                try
                {
                    var cc = diver.AddComponent<CharacterController>();
                    cc.height = Height;
                    cc.radius = Radius;
                    cc.center = new Vector3(0f, CenterY, 0f);
                    cc.slopeLimit = SlopeLimit;
                    cc.stepOffset = StepOffset;
                    cc.skinWidth = Skin;

                    // Precondition: Move must actually sweep against the scene in EditMode.
                    diver.transform.position = ContinuousTownLayout.TownSquareCenter + Vector3.up * 0.5f;
                    Physics.SyncTransforms();
                    for (var i = 0; i < 60; i++) cc.Move(Vector3.down * 0.05f);
                    Assert.AreEqual(WalkY, diver.transform.position.y, 0.1f, "CharacterController.Move does not land on the square in EditMode");
                    Assert.IsTrue(cc.isGrounded, "CharacterController.Move reports no ground in EditMode");

                    var failures = new List<string>();
                    Drive(cc, zones, HomeToWater, failures, out var reachedSea);
                    Assert.IsTrue(reachedSea, "the controller must reach the sea down the wade");
                    Drive(cc, zones, BeachToDock, failures, out var dockSea);
                    Assert.IsFalse(dockSea);
                    Assert.IsEmpty(failures, string.Join("\n", failures.Take(20)));
                }
                finally
                {
                    Object.DestroyImmediate(diver);
                }
            }, furnitureProxies: true);
        }

        // ---- commit 5: the #143 gaps (plan section 2 a-d) and their fix ------------------------

        [TestCase(-6.5f, -11.3f, 0, TestName = "DiagonalBeachToShopApproachesStayOnGround(wade->slot0)")]
        [TestCase(-12f, -12.5f, 0, TestName = "DiagonalBeachToShopApproachesStayOnGround(hull->slot0)")]
        [TestCase(12.5f, -12.5f, 3, TestName = "DiagonalBeachToShopApproachesStayOnGround(fueltank->slot3)")]
        [TestCase(9f, -9f, 3, TestName = "DiagonalBeachToShopApproachesStayOnGround(ledge->slot3)")]
        public void DiagonalBeachToShopApproachesStayOnGround(float fromX, float fromZ, int slot)
        {
            ContinuousTownScene.With(_ =>
            {
                var walk = Walk(ShopRoute(new Vector2(fromX, fromZ), slot));
                Assert.IsEmpty(walk.Failures, Report($"({fromX}, {fromZ}) -> slot {slot}", walk));
                Assert.IsFalse(walk.ReachedSea);
            }, furnitureProxies: true);
        }

        // A recorded #143 regression coordinate (wade -> west shop diagonal), not a layout value: it stays written.
        [Test]
        public void TheOldFallPointAndItsApproachFromTheWadeAreOnGround()
        {
            ContinuousTownScene.With(_ =>
            {
                Assert.IsTrue(Physics.Raycast(new Vector3(-8.4f, RayStartY, -19.7f), Vector3.down, out var hit,
                    RayLength, ~0, QueryTriggerInteraction.Ignore), "the old fall point has no ground");
                Assert.AreEqual(WalkY, hit.point.y, 0.03f);
                var walk = Walk(new Vector2(-6.5f, -11.3f), new Vector2(-8.4f, -19.7f));
                Assert.IsEmpty(walk.Failures, Report("wade -> old fall point", walk));
            });
        }

        [Test]
        public void TheBeachBackEdgeIsClosedWallToWall()
        {
            ContinuousTownScene.With(_ =>
            {
                // The strip is Fill_BeachBack: its beach face, 5cm in, every 0.25m, its back face and 0.1m beyond;
                // across it wall to wall, 5cm in from each end.
                var fill = ContinuousTownLayout.FindBlock("Fill_BeachBack");
                var zs = new List<float> { fill.Max.z, fill.Max.z - 0.05f };
                for (var z = fill.Max.z - SampleSpacing; z >= fill.Min.z - 1e-4f; z -= SampleSpacing) zs.Add(z);
                zs.Add(fill.Min.z - 0.1f);
                var minX = fill.Min.x + 0.05f;
                var maxX = fill.Max.x - 0.05f;
                var xs = Mathf.CeilToInt((maxX - minX) / SampleSpacing);
                var failures = new List<string>();
                foreach (var z in zs)
                {
                    var open = new List<float>();
                    for (var i = 0; i <= xs; i++)
                    {
                        var x = Mathf.Min(minX + i * SampleSpacing, maxX);
                        var hasHit = Physics.Raycast(new Vector3(x, RayStartY, z), Vector3.down, out var hit,
                            RayLength, ~0, QueryTriggerInteraction.Ignore);
                        if (hasHit && Mathf.Abs(hit.point.y - WalkY) <= 0.03f) continue;
                        // South of (or on) the fill's back face a fence counts as closed too.
                        if (hasHit && z <= fill.Min.z + 1e-4f && hit.collider.name.StartsWith("Edge_")) continue;
                        open.Add(x);
                    }
                    if (open.Count > 0)
                        failures.Add($"z {z}: {open.Count} open samples, x {open.First():0.##}..{open.Last():0.##}");
                }
                Assert.IsEmpty(failures, string.Join("\n", failures));
            });
        }

        [Test]
        public void EveryOuterSlabEdgeIsFencedOrDropsIntoWater()
        {
            ContinuousTownScene.With(scene =>
            {
                var failures = new List<string>();
                var samples = 0;
                foreach (var edge in OuterEdges(scene))
                {
                    var count = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(edge.From, edge.To) / SampleSpacing));
                    var open = new List<Vector2>();
                    for (var i = 0; i <= count; i++)
                    {
                        samples++;
                        var onEdge = Vector2.Lerp(edge.From, edge.To, (float)i / count);
                        var outside = onEdge + edge.Outward * 0.1f;
                        if (HasWalkGround(outside)) continue;
                        if (edge.Water ? DropsIntoSwimVolume(outside) : FencedAt(onEdge + edge.Outward * 0.5f)) continue;
                        open.Add(outside);
                    }
                    if (open.Count > 0)
                        failures.Add($"{edge.Name} ({(edge.Water ? "water" : "fenced")}): {open.Count}/{count + 1} open, " +
                                     $"first ({open.First().x:0.##}, {open.First().y:0.##}) last ({open.Last().x:0.##}, {open.Last().y:0.##})");
                }
                Assert.Greater(samples, 500);
                Assert.IsEmpty(failures, failures.Count + " open edges\n" + string.Join("\n", failures));
            });
        }

        [Test]
        public void FillsAndEdgesStayOutOfSwimVolumeAndClearOfTheArenaWalls()
        {
            ContinuousTownScene.With(scene =>
            {
                var added = AddedPieces(scene);
                Assert.AreEqual(FillNames.Length + EdgeNames.Length, added.Count, FillNames.Length + " fills + " + EdgeNames.Length + " edges");
                CollectionAssert.AreEquivalent(FillNames.Concat(EdgeNames), added.Select(c => c.name));
                var swim = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SwimVolume>(true))
                    .Single().GetComponent<Collider>().bounds;
                var walls = new[] { "Wall_S", "Wall_W", "Wall_E" }
                    .Select(n => scene.GetRootGameObjects().Single(r => r.name == n).GetComponent<Collider>().bounds)
                    .ToArray();
                foreach (var piece in added)
                {
                    var b = piece.bounds;
                    Assert.IsFalse(piece.isTrigger, piece.name);
                    if (OverlapXZ(b, swim) > 0f)
                        Assert.GreaterOrEqual(b.min.y - swim.max.y, 0.05f - 1e-3f, piece.name + " vs SwimVolume");
                    foreach (var wall in walls)
                        if (OverlapXZ(b, wall) > 0f)
                            Assert.GreaterOrEqual(b.min.y - wall.max.y, 1.0f, piece.name + " vs arena wall");
                }
            });
        }

        [Test]
        public void FillsAreFlushAt8_4WithEveryNeighbourSeam()
        {
            ContinuousTownScene.With(scene =>
            {
                foreach (var name in FillNames)
                {
                    var fill = Piece(scene, name);
                    Assert.AreEqual(WalkY, fill.bounds.max.y, 1e-3f, name + " top");
                    Assert.AreEqual(WalkY - ContinuousTownLayout.FillThickness, fill.bounds.min.y, 1e-3f, name + " bottom");
                }
                // Each seam sampled 0.1m either side; both sides must read the same 8.4.
                var seams = FillSeams(scene);
                foreach (var name in FillNames)
                    Assert.IsTrue(seams.Any(s => s.fill == name), name + " meets no walk surface");
                foreach (var seam in seams)
                {
                    var count = Mathf.CeilToInt(Vector2.Distance(seam.a, seam.b) / SampleSpacing);
                    for (var i = 0; i <= count; i++)
                    {
                        var p = Vector2.Lerp(seam.a, seam.b, (float)i / count);
                        foreach (var side in new[] { -0.1f, 0.1f })
                        {
                            var q = p + seam.across * side;
                            Assert.IsTrue(Physics.Raycast(new Vector3(q.x, RayStartY, q.y), Vector3.down, out var hit,
                                RayLength, ~0, QueryTriggerInteraction.Ignore), $"no ground at seam ({q.x:0.##}, {q.y:0.##})");
                            if (hit.collider.GetComponentInParent<EquipmentStoreLayout>() != null || hit.collider.GetComponentInParent<ServiceBuildingLayout>() != null) continue;   // inside the store: its own floor and fixtures
                            Assert.AreEqual(WalkY, hit.point.y, 1e-3f, $"seam step at ({q.x:0.##}, {q.y:0.##}) on {hit.collider.name}");
                        }
                    }
                }
            });
        }

        [Test]
        public void NoEdgeSitsOnAWalkableSurfaceOrACustomerPoint()
        {
            ContinuousTownScene.With(scene =>
            {
                var root = scene.GetRootGameObjects().Single(r => r.name == ContinuousTownLayout.RootName);
                var surfaces = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Collider>(true))
                    .Where(c => !c.isTrigger && IsWalkSurface(c)).ToArray();
                Assert.AreEqual(WalkSurfaces.Length, surfaces.Length, "every walk surface present once");
                foreach (var name in EdgeNames)
                {
                    var edge = Piece(scene, name);
                    Assert.AreSame(root.transform, edge.transform.parent, name + " parent");
                    Assert.AreEqual(WalkY, edge.bounds.min.y, 1e-3f, name + " bottom");
                    Assert.AreEqual(WalkY + ContinuousTownLayout.EdgeHeight, edge.bounds.max.y, 1e-3f, name + " top");
                    if (name.EndsWith("West")) Assert.Less(edge.bounds.center.x, 0f, name + " is not on the west side");
                    if (name.EndsWith("East")) Assert.Greater(edge.bounds.center.x, 0f, name + " is not on the east side");
                    foreach (var surface in surfaces)
                        Assert.LessOrEqual(OverlapXZ(edge.bounds, surface.bounds), 1e-3f,
                            name + " stands on " + surface.name);
                    foreach (var shop in ContinuousTownLayout.StorefrontPositions)
                    {
                        var customer = new Vector3(shop.x, edge.bounds.center.y, Customer(shop).y);
                        Assert.GreaterOrEqual(Vector3.Distance(edge.bounds.ClosestPoint(customer), customer), 1f,
                            name + " crowds the customer point at x " + shop.x);
                    }
                }
            });
        }

        // HomePlot stops at z -42.5 while the house walls and the open facade reach -42.
        [Test]
        public void TheHouseFrontHasFloorAndNoEdgeTouchesTheHouse()
        {
            ContinuousTownScene.With(scene =>
            {
                // Between the side walls (0.125m in from their inner faces), from 0.1m inside the facade line
                // to 5cm short of HomePlot's front.
                var open = new List<string>();
                var minX = ContinuousTownLayout.FindBlock("HomeLeft").Max.x + 0.125f;
                var maxX = ContinuousTownLayout.FindBlock("HomeRight").Min.x - 0.125f;
                var nearZ = ContinuousTownLayout.HomeRig.Door.z - 0.1f;
                var farZ = ContinuousTownLayout.FindBlock("HomePlot").Max.z + 0.05f;
                var xs = Mathf.CeilToInt((maxX - minX) / SampleSpacing);
                var zs = Mathf.CeilToInt((nearZ - farZ) / SampleSpacing);
                for (var i = 0; i <= xs; i++)
                for (var j = 0; j <= zs; j++)
                {
                    var x = Mathf.Lerp(minX, maxX, (float)i / xs);
                    var z = Mathf.Lerp(nearZ, farZ, (float)j / zs);
                    if (!HasWalkGround(new Vector2(x, z))) open.Add($"({x:0.##}, {z:0.##})");
                }
                Assert.IsEmpty(open, open.Count + " samples inside the house front have no floor");

                var root = scene.GetRootGameObjects().Single(r => r.name == ContinuousTownLayout.RootName);
                var house = new List<(string name, Bounds bounds)>();
                var home = new Bounds();
                home.SetMinMax(ContinuousTownLayout.ZoneVolumes.HomeMin, ContinuousTownLayout.ZoneVolumes.HomeMax);
                house.Add(("Zone_Home", home));
                foreach (var wall in new[] { "HomeBack", "HomeLeft", "HomeRight" })
                    house.Add((wall, root.GetComponentsInChildren<Collider>(true).Single(c => c.name == wall).bounds));
                foreach (var name in EdgeNames)
                {
                    var edge = Piece(scene, name).bounds;
                    foreach (var (houseName, bounds) in house)
                        Assert.LessOrEqual(Overlap3D(edge, bounds), 1e-3f, name + " touches " + houseName);
                }
            });
        }

        // #153: a seam is the part of a fill face that another flat walk surface (town slab, other fill, or
        // scene-authored beach/ledge/dock) covers or meets, merged along the face and kept 0.1m in from its ends.
        private static List<(string fill, Vector2 a, Vector2 b, Vector2 across)> FillSeams(Scene scene)
        {
            var flat = ContinuousTownLayout.Slabs.Concat(ContinuousTownLayout.Fills)
                .Select(b => (name: b.Name, min: XZ(b.Min), max: XZ(b.Max)))
                .Concat(new[] { "Beach_Platform", "Shore_Ledge", "Dock_Town" }
                    .Select(n => SceneSurface(scene, n).bounds).Select((b, i) => (name: "scene" + i, min: XZ(b.min), max: XZ(b.max))))
                .ToList();
            const float eps = 1e-3f;
            const float inset = 0.1f;
            var seams = new List<(string, Vector2, Vector2, Vector2)>();
            foreach (var fill in ContinuousTownLayout.Fills)
            foreach (Face face in System.Enum.GetValues(typeof(Face)))
            {
                var edge = FaceEdge(fill.Name, XZ(fill.Min), XZ(fill.Max), face, false);
                var alongX = Mathf.Abs(edge.Outward.y) > 0f;     // north/south faces run along x
                var line = alongX ? edge.From.y : edge.From.x;
                var lo = alongX ? edge.From.x : edge.From.y;
                var hi = alongX ? edge.To.x : edge.To.y;
                var spans = new List<(float lo, float hi)>();
                foreach (var other in flat)
                {
                    if (other.name == fill.Name) continue;
                    var across = alongX ? (other.min.y, other.max.y) : (other.min.x, other.max.x);
                    if (line < across.Item1 - eps || line > across.Item2 + eps) continue;
                    var from = Mathf.Max(lo, alongX ? other.min.x : other.min.y);
                    var to = Mathf.Min(hi, alongX ? other.max.x : other.max.y);
                    if (to - from > eps) spans.Add((from, to));
                }
                foreach (var (from, to) in Merge(spans, eps))
                {
                    if (to - from <= 2f * inset) continue;
                    var a = alongX ? new Vector2(from + inset, line) : new Vector2(line, from + inset);
                    var b = alongX ? new Vector2(to - inset, line) : new Vector2(line, to - inset);
                    seams.Add((fill.Name, a, b, alongX ? Vector2.up : Vector2.right));
                }
            }
            return seams;
        }

        private static IEnumerable<(float lo, float hi)> Merge(List<(float lo, float hi)> spans, float eps)
        {
            var merged = new List<(float lo, float hi)>();
            foreach (var span in spans.OrderBy(s => s.lo))
            {
                if (merged.Count > 0 && span.lo <= merged[merged.Count - 1].hi + eps)
                    merged[merged.Count - 1] = (merged[merged.Count - 1].lo, Mathf.Max(merged[merged.Count - 1].hi, span.hi));
                else
                    merged.Add(span);
            }
            return merged;
        }

        private readonly struct OuterEdge
        {
            public readonly string Name;
            public readonly Vector2 From;
            public readonly Vector2 To;
            public readonly Vector2 Outward;
            public readonly bool Water;

            public OuterEdge(string name, Vector2 from, Vector2 to, Vector2 outward, bool water)
            {
                Name = name;
                From = from;
                To = to;
                Outward = outward;
                Water = water;
            }
        }

        private enum Face { North, South, West, East }

        // #153, plan section 2(c): every face of every town slab and fill must have walk ground outside it or be
        // fenced; interior faces pass on the ground test. The scene-authored coast keeps its written split:
        // the beach ends are fenced, the beach north, ledge east and dock faces drop into the water.
        private static readonly (string piece, Face face)[] SceneFencedFaces =
        {
            ("Beach_Platform", Face.West), ("Beach_Platform", Face.East)
        };

        private static readonly (string piece, Face face)[] SceneWaterFaces =
        {
            ("Beach_Platform", Face.North), ("Dock_Town", Face.North), ("Dock_Town", Face.West),
            ("Dock_Town", Face.East), ("Shore_Ledge", Face.East)
        };

        private static IEnumerable<OuterEdge> OuterEdges(Scene scene)
        {
            foreach (var block in ContinuousTownLayout.Slabs.Concat(ContinuousTownLayout.Fills))
            foreach (Face face in System.Enum.GetValues(typeof(Face)))
                yield return FaceEdge(block.Name, XZ(block.Min), XZ(block.Max), face, false);
            foreach (var (piece, face) in SceneFencedFaces)
            {
                var b = SceneSurface(scene, piece).bounds;
                yield return FaceEdge(piece, XZ(b.min), XZ(b.max), face, false);
            }
            foreach (var (piece, face) in SceneWaterFaces)
            {
                var b = SceneSurface(scene, piece).bounds;
                yield return FaceEdge(piece, XZ(b.min), XZ(b.max), face, true);
            }
        }

        private static OuterEdge FaceEdge(string piece, Vector2 min, Vector2 max, Face face, bool water)
        {
            var name = piece + "." + face;
            switch (face)
            {
                case Face.North: return new OuterEdge(name, new Vector2(min.x, max.y), new Vector2(max.x, max.y), Vector2.up, water);
                case Face.South: return new OuterEdge(name, new Vector2(min.x, min.y), new Vector2(max.x, min.y), Vector2.down, water);
                case Face.West: return new OuterEdge(name, new Vector2(min.x, min.y), new Vector2(min.x, max.y), Vector2.left, water);
                default: return new OuterEdge(name, new Vector2(max.x, min.y), new Vector2(max.x, max.y), Vector2.right, water);
            }
        }

        private static Collider SceneSurface(Scene scene, string name)
        {
            var surface = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Collider>(true))
                .SingleOrDefault(c => c.name == name && !c.isTrigger);
            Assert.IsNotNull(surface, name + " missing");
            return surface;
        }

        // Inside the equipment store the ground is the store's own floor (its counter and shelves are fixtures on it).
        private static bool HasWalkGround(Vector2 p) =>
            Physics.Raycast(new Vector3(p.x, RayStartY, p.y), Vector3.down, out var hit, RayLength, ~0,
                QueryTriggerInteraction.Ignore) &&
            (Mathf.Abs(hit.point.y - WalkY) <= 0.03f || hit.collider.GetComponentInParent<EquipmentStoreLayout>() != null || hit.collider.GetComponentInParent<ServiceBuildingLayout>() != null);

        private static bool FencedAt(Vector2 p)
        {
            var feet = new Vector3(p.x, WalkY, p.y);
            var lift = Skin + 0.01f;
            return Physics.OverlapCapsule(feet + Vector3.up * (lift + Radius), feet + Vector3.up * (lift + Height - Radius),
                    Radius, ~0, QueryTriggerInteraction.Ignore)
                .Any(c => c.name.StartsWith("Edge_"));
        }

        private static bool DropsIntoSwimVolume(Vector2 p) =>
            Physics.RaycastAll(new Vector3(p.x, RayStartY, p.y), Vector3.down, 40f, ~0, QueryTriggerInteraction.Collide)
                .Any(h => h.collider.GetComponent<SwimVolume>() != null);

        private static List<Collider> AddedPieces(Scene scene)
        {
            var root = scene.GetRootGameObjects().Single(r => r.name == ContinuousTownLayout.RootName);
            return root.GetComponentsInChildren<Collider>(true)
                .Where(c => c.name.StartsWith("Fill_") || c.name.StartsWith("Edge_")).ToList();
        }

        private static Collider Piece(Scene scene, string name)
        {
            var piece = AddedPieces(scene).SingleOrDefault(c => c.name == name);
            Assert.IsNotNull(piece, name + " missing");
            return piece;
        }

        private static float OverlapXZ(Bounds a, Bounds b) =>
            Mathf.Min(Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x),
                Mathf.Min(a.max.z, b.max.z) - Mathf.Max(a.min.z, b.min.z));

        // Shared faces read 0; only a real interpenetration is positive.
        private static float Overlap3D(Bounds a, Bounds b) =>
            Mathf.Min(OverlapXZ(a, b), Mathf.Min(a.max.y, b.max.y) - Mathf.Max(a.min.y, b.min.y));

        // ---- shared walk criterion -------------------------------------------------------------

        internal sealed class WalkResult
        {
            public readonly List<string> Failures = new List<string>();
            public bool ReachedSea;
            public int Samples;
        }

        [Test]
        public void SmokeDriverCoopShopAislesSplitAndExitTheFormerCornerTrap()
        {
            var door = ContinuousTownLayout.EquipmentStoreDoorInside;
            var counter = ContinuousTownLayout.StorefrontPositions[0] + Vector3.forward * 1.6f;
            var host = DeepDive.P1.Lab.TownStoreRoute.Next(door, counter, 0);
            var guest = DeepDive.P1.Lab.TownStoreRoute.Next(door, counter, 1);
            Assert.AreEqual(ContinuousTownLayout.EquipmentStoreAisleNear.x, host.x, 0.01f);
            Assert.AreEqual(2f * door.x - host.x, guest.x, 0.01f,
                "two real shoppers can take opposite sides of the center table");
            Assert.AreEqual(host.z, guest.z, 0.01f);
            // Exact coordinates observed in the failed 2-process world run.
            // Previously the stateless 0.4 m corner threshold oscillated here.
            var stuck = new Vector3(-11.98f, door.y, -24.25f);
            var leaving = DeepDive.P1.Lab.TownStoreRoute.Next(
                stuck, new Vector3(0f, door.y, -24f), 0);
            Assert.AreEqual(door.x, leaving.x, 0.01f);
            Assert.AreEqual(door.z, leaving.z, 0.01f);
        }

        [Test]
        public void FourPlayerSmokeShopWaitsOnlyForSomeoneInSamePhysicalAisle()
        {
            // #207: player0 leaving west, player2 entering west -> wait.
            // An east-aisle player must not block west entries, and a player
            // already outside the building must not keep the aisle occupied.
            var door = ContinuousTownLayout.EquipmentStoreDoorInside;
            var west = new Vector3(door.x - 1.0f, door.y, door.z - 2.0f);
            var east = new Vector3(door.x + 1.0f, door.y, door.z - 2.0f);
            var outside = new Vector3(door.x - 1.0f, door.y, door.z + 7.0f);
            Assert.IsTrue(DeepDive.P1.Lab.TownStoreRoute.InStore(west));
            Assert.IsTrue(DeepDive.P1.Lab.TownStoreRoute.InStore(east));
            Assert.IsFalse(DeepDive.P1.Lab.TownStoreRoute.InStore(outside));
            Assert.IsTrue(DeepDive.P1.Lab.TownStoreRoute.BlocksEntry(2, west));
            Assert.IsTrue(DeepDive.P1.Lab.TownStoreRoute.BlocksEntry(0, west));
            Assert.IsFalse(DeepDive.P1.Lab.TownStoreRoute.BlocksEntry(2, east));
            Assert.IsTrue(DeepDive.P1.Lab.TownStoreRoute.BlocksEntry(3, east));
            Assert.IsFalse(DeepDive.P1.Lab.TownStoreRoute.BlocksEntry(3, west));
            Assert.IsFalse(DeepDive.P1.Lab.TownStoreRoute.BlocksEntry(0, outside));
        }

        // #207, CI run 51028638168: three guests locked at the shared (0, -24) on the way home.
        [Test]
        public void FourPlayersWalkHomeInSeparateClearLanes()
        {
            var zs = new[] { -16f, -24f, DeepDive.P1.Lab.ContinuousWorldSmokeDriver.HomeDoorQueueZ };
            foreach (var z in zs)
            {
                for (var slot = 1; slot < 4; slot++)
                    Assert.GreaterOrEqual(DeepDive.P1.Lab.ContinuousWorldSmokeDriver.HomeStreetStop(slot, 4, z).x -
                        DeepDive.P1.Lab.ContinuousWorldSmokeDriver.HomeStreetStop(slot - 1, 4, z).x, 2f * (Radius + Skin), "two bodies fit side by side");
                Assert.AreEqual(0f, DeepDive.P1.Lab.ContinuousWorldSmokeDriver.HomeStreetStop(1, 2, z).x, .001f, "two players keep the old line");
            }
            ContinuousTownScene.With(scene =>
            {
                for (var slot = 0; slot < 4; slot++)
                {
                    var route = new List<Vector2> { new Vector2(-6.5f, -11.2f) };
                    route.AddRange(zs.Select(z => XZ(DeepDive.P1.Lab.ContinuousWorldSmokeDriver.HomeStreetStop(slot, 4, z))));
                    route.Add(XZ(HomeEntrance.InsideLanding));
                    var walk = WalkWithRadius(Radius + Skin, route.ToArray());
                    Assert.IsEmpty(walk.Failures, Report("home lane " + slot, walk));
                }
            }, furnitureProxies: true);
        }

        [Test]
        public void TheHouseDoorTakesOneReturningDiverAtATime()
        {
            var queue = DeepDive.P1.Lab.ContinuousWorldSmokeDriver.HomeDoorQueueZ;
            Vector3 Head(int slot) => DeepDive.P1.Lab.ContinuousWorldSmokeDriver.HomeStreetStop(slot, 4, queue);
            bool Taken(int me, int peer, Vector3 at) => DeepDive.P1.Lab.ContinuousWorldSmokeDriver.HomeDoorTaken(me, peer, at);
            var inDoor = HomeEntrance.InsideLanding + Vector3.forward;
            Assert.IsTrue(Taken(0, 3, inDoor)); Assert.IsTrue(Taken(3, 0, inDoor));
            Assert.IsFalse(Taken(0, 3, ContinuousTownLayout.HomeOrigin + new Vector3(4.95f, 0f, 5f)), "past the landing the door is free");
            // Everyone at the head of their lane at once: exactly the lowest slot goes.
            for (var me = 0; me < 4; me++)
                Assert.AreEqual(me != 0, Enumerable.Range(0, 4).Any(peer => peer != me && Taken(me, peer, Head(peer))), "slot " + me);
        }

        // #207, CI run 52538687333: all four stood round the shared corridor point (-4.7, -43) and none could reach it.
        [Test]
        public void TheCrewLeavesTheHouseInASpacedLine()
        {
            const float dt = .05f, speed = 4f;
            var path = new[] { HomeLocal(-4.7f, -2f), HomeLocal(-4.7f, 5f), XZ(HomeEntrance.InsideLanding), new Vector2(0f, -36f) };
            var at = Enumerable.Range(0, 4).Select(i => XZ(ContinuousTownLayout.HomeRig.Spawn(i))).ToArray();
            var next = new int[4];
            Vector3 World(Vector2 p) => new Vector3(p.x, WalkY, p.y);
            var nearest = float.PositiveInfinity;
            var time = 0f;
            for (; time < 30f && next.Any(n => n < path.Length); time += dt)
            {
                var seen = at.ToArray();
                for (var me = 0; me < 4; me++)
                {
                    if (next[me] >= path.Length) continue;
                    if (next[me] <= 2 && Enumerable.Range(0, 4).Any(peer => peer != me &&
                        DeepDive.P1.Lab.ContinuousWorldSmokeDriver.HomeExitHolds(me, World(seen[me]), peer, World(seen[peer])))) continue;
                    at[me] = Vector2.MoveTowards(at[me], path[next[me]], speed * dt);
                    if (Vector2.Distance(at[me], path[next[me]]) < .3f) next[me]++;
                }
                for (var a = 0; a < 4; a++)
                    for (var b = a + 1; b < 4; b++)
                        if (next[a] < path.Length && next[b] < path.Length) nearest = Mathf.Min(nearest, Vector2.Distance(at[a], at[b]));
            }
            Assert.IsTrue(next.All(n => n == path.Length), "everyone gets out: " + string.Join(",", next));
            Assert.Greater(nearest, 2f * Radius, "nobody walks through another diver");
            Assert.Less(time, 9f, "the line costs the last diver only a few seconds");
        }

        [Test]
        public void FourPlayersWalkOutInTheirOwnClearStreetLanes()
        {
            ContinuousTownScene.With(scene =>
            {
                for (var slot = 0; slot < 4; slot++)
                {
                    Vector2 Lane(float z) => XZ(DeepDive.P1.Lab.ContinuousWorldSmokeDriver.HomeStreetStop(slot, 4, z));
                    var walk = WalkWithRadius(Radius + Skin, XZ(HomeEntrance.InsideLanding), Lane(DeepDive.P1.Lab.ContinuousWorldSmokeDriver.HomeDoorQueueZ),
                        Lane(-24f), StreetMiddle, StoreDoorOutside, StreetMiddle, Lane(-24f), Lane(-16f), new Vector2(9f, -16f));   // as TownStoreRoute.Next steers
                    Assert.IsEmpty(walk.Failures, Report("outbound lane " + slot, walk));
                }
            }, furnitureProxies: true);
        }

        [Test]
        public void FourPlayerDockQueueLeavesTheCentreLaneOpenUntilFrontArrives()
        {
            // #207 real four-process evidence: player1 was still at (9.02,-6.37)
            // while slots 2/3 already stood across the pier entrance at z=-5.7.
            // Waiting rear players must stand off the centre line until the
            // first two have physically reached distinct pier endpoints.
            var left = DeepDive.P1.Lab.ContinuousWorldSmokeDriver.DockRearStage(2);
            var right = DeepDive.P1.Lab.ContinuousWorldSmokeDriver.DockRearStage(3);
            Assert.AreEqual(-9f, left.z, .001f);
            Assert.AreEqual(-9f, right.z, .001f);
            Assert.Less(left.x, 9f - 1f, "rear-left leaves centre lane clear");
            Assert.Greater(right.x, 9f + 1f, "rear-right leaves centre lane clear");
            Assert.Greater(left.x, ContinuousTownLayout.ZoneVolumes.DockMin.x + .35f);
            Assert.Less(right.x, ContinuousTownLayout.ZoneVolumes.DockMax.x - .35f);
            Assert.AreEqual(0.9f,
                DeepDive.P1.Lab.ContinuousWorldSmokeDriver.DockStop(1).x -
                DeepDive.P1.Lab.ContinuousWorldSmokeDriver.DockStop(0).x, .001f);
            Assert.IsTrue(DeepDive.P1.Lab.ContinuousWorldSmokeDriver.NearDockStop(0,
                new Vector3(8.58f, ContinuousTownLayout.WalkSurfaceY, -4.79f)),
                "host has already finished physical movement in the failed artifact");
            Assert.IsFalse(DeepDive.P1.Lab.ContinuousWorldSmokeDriver.NearDockStop(1,
                new Vector3(9.02f, ContinuousTownLayout.WalkSurfaceY, -6.37f)),
                "guest1 still physically approaching must not release rear row");
        }

        [Test]
        public void FourRealRepairProcessesQueueHomeExitAfterRejoinAndMidnight()
        {
            // In the failed repair artifact the winner rejoined as network id 4;
            // launch slot 2 is no longer a valid NGO owner ordering key.
            // Real crew members must exit the one narrow west hallway in turn.
            var door = ContinuousTownLayout.HomeRig.Door.z;
            Assert.IsTrue(DeepDive.P1.Lab.ProductDaySmokeDriver.MustYieldHomeExit(1, 0, door - 1f),
                "first guest waits until host actually clears the house");
            Assert.IsTrue(DeepDive.P1.Lab.ProductDaySmokeDriver.MustYieldHomeExit(3, 1, -49.69f),
                "rear guest waits for actual in-house front guest");
            Assert.IsTrue(DeepDive.P1.Lab.ProductDaySmokeDriver.MustYieldHomeExit(4, 3, -50.35f),
                "rejoined owner 4 queues behind owner 3");
            Assert.IsFalse(DeepDive.P1.Lab.ProductDaySmokeDriver.MustYieldHomeExit(1, 4, -49.74f),
                "later owner must not block the current leader");
            Assert.IsFalse(DeepDive.P1.Lab.ProductDaySmokeDriver.MustYieldHomeExit(4, 3, door + 2.1f),
                "release once the leader has walked clear of the real door");
        }

        [Test]
        public void RejoinedFourPlayerRepairWaitsForThePreviousRealPart()
        {
            Assert.IsTrue(DeepDive.P1.Lab.ProductDaySmokeDriver.MustWaitForRepairCorridor(true, 5, 4, 2, 1));
            Assert.IsFalse(DeepDive.P1.Lab.ProductDaySmokeDriver.MustWaitForRepairCorridor(true, 5, 4, 2, 3));
            Assert.IsFalse(DeepDive.P1.Lab.ProductDaySmokeDriver.MustWaitForRepairCorridor(true, 5, 4, 1, 1));
            Assert.IsFalse(DeepDive.P1.Lab.ProductDaySmokeDriver.MustWaitForRepairCorridor(true, 5, 2, 2, 1));
            Assert.IsFalse(DeepDive.P1.Lab.ProductDaySmokeDriver.MustWaitForRepairCorridor(false, 5, 4, 2, 1));
            Assert.IsFalse(DeepDive.P1.Lab.ProductDaySmokeDriver.MustWaitForRepairCorridor(true, 4, 4, 2, 1));
        }

        [Test]
        public void RepairRaceGuestsUseSeparatedPhysicalApproachLanes()
        {
            var first = DeepDive.P1.Lab.ProductDaySmokeDriver.RepairRaceLane(1);
            var second = DeepDive.P1.Lab.ProductDaySmokeDriver.RepairRaceLane(2);
            var observer = DeepDive.P1.Lab.ProductDaySmokeDriver.RepairRaceLane(3);
            Assert.Greater(Mathf.Abs(first - second), .7f);
            Assert.Greater(Mathf.Abs(second - observer), .7f);
        }

        [Test]
        public void MidnightCrewStaysAtTheMorningPlaceUntilTheExitQueueStarts()
        {
            for (var slot = 0; slot < 4; slot++)
                Assert.IsTrue(DeepDive.P1.Lab.ProductDaySmokeDriver.HoldsMorningPlace(4, ContinuousTownLayout.HomeRig.Spawn(slot).z), "slot " + slot);
            Assert.IsFalse(DeepDive.P1.Lab.ProductDaySmokeDriver.HoldsMorningPlace(4, -23f), "before midnight the guest still walks to its park point");
            Assert.IsFalse(DeepDive.P1.Lab.ProductDaySmokeDriver.HoldsMorningPlace(5, ContinuousTownLayout.HomeRig.Spawn(1).z), "phase 5 has its own exit queue");
        }

        [Test]
        public void RepairQueueClearsAPlayerPushedIntoTheDoor()
        {
            var door = ContinuousTownLayout.HomeRig.Door.z;
            Assert.IsTrue(DeepDive.P1.Lab.ProductDaySmokeDriver.ShouldClearRepairDoor(3, -.24f, door - .34f));
            Assert.IsTrue(DeepDive.P1.Lab.ProductDaySmokeDriver.ShouldClearRepairDoor(0, .14f, door + .29f));
            Assert.IsFalse(DeepDive.P1.Lab.ProductDaySmokeDriver.ShouldClearRepairDoor(3, 0f, door - 2f));
            Assert.IsFalse(DeepDive.P1.Lab.ProductDaySmokeDriver.ShouldClearRepairDoor(2, 0f, door));
        }

        [Test]
        public void SmokeDriverStoreExitClearsFarDisplayCornerBeforeTurningNorth()
        {
            var y = ContinuousTownLayout.WalkSurfaceY;
            var towardsStreet = new Vector3(0f, y, -24f);
            var far = ContinuousTownLayout.EquipmentStoreAisleFar;

            // #207 CI physical-world player0 timeout: waypoint 8, x=-11.31, z=-26.23.
            // The old 0.6 m test steered towards AisleNear from here, clipping the table.
            var blocked = new Vector3(-11.31f, y, -26.23f);
            var next = DeepDive.P1.Lab.TownStoreRoute.Next(blocked, towardsStreet, 0);
            Assert.AreEqual(far.x, next.x, 0.001f);
            Assert.AreEqual(far.z, next.z, 0.001f,
                "the actual four-process timeout position must clear the far aisle first");

            // Once safely west of the fixture, the driver must keep progressing north;
            // this is the existing real corridor, not a physics bypass or teleport.
            var cleared = new Vector3(far.x + 0.12f, y, far.z + 0.12f);
            var after = DeepDive.P1.Lab.TownStoreRoute.Next(cleared, towardsStreet, 0);
            Assert.AreEqual(ContinuousTownLayout.EquipmentStoreAisleNear.x, after.x, 0.001f);
            Assert.AreEqual(ContinuousTownLayout.EquipmentStoreAisleNear.z, after.z, 0.001f);

            // Both physical co-op lanes retain their distinct far-corner sides.
            var eastFar = new Vector3(2f * ContinuousTownLayout.EquipmentStoreDoorInside.x - far.x, y, far.z);
            var eastBlocked = new Vector3(eastFar.x - 0.59f, y, far.z + 0.22f);
            var eastNext = DeepDive.P1.Lab.TownStoreRoute.Next(eastBlocked, towardsStreet, 1);
            Assert.AreEqual(eastFar.x, eastNext.x, 0.001f);
            Assert.AreEqual(eastFar.z, eastNext.z, 0.001f);
        }

        // The smoke drivers steer with TownStoreRoute.Next; whatever line it draws between two places must be a walk the capsule can actually make
        // (door, aisle round the display table, no wall), in both directions.
        [Test]
        public void SmokeDriverStoreRouteIsWalkableBothWays()
        {
            ContinuousTownScene.With(_ => AssertSmokeDriverStoreRouteIsWalkable(), furnitureProxies: true);
        }

        private static void AssertSmokeDriverStoreRouteIsWalkable()
        {
            Vector3 At(float x, float z) => new Vector3(x, ContinuousTownLayout.WalkSurfaceY, z);
            var stand = ContinuousTownLayout.StorefrontPositions[0] + new Vector3(0f, 0f, 1.6f);
            var places = new (string name, Vector3 point)[]
            {
                ("home door", ContinuousTownLayout.HomeRig.Door), ("street lane south", At(0f, -36f)), ("street lane", At(0f, -24f)),
                ("square", new Vector3(Square.x, ContinuousTownLayout.WalkSurfaceY, Square.y)), ("beach", At(0f, -16f)), ("east of the cradle", At(9f, -16f)),
                ("west beach", At(-6.5f, -11.3f)), ("in the store, at the till", stand), ("in the fish shop, at the counter", ContinuousTownLayout.StorefrontPositions[1] + new Vector3(0f, 0f, 1.6f)), ("in the fish shop, second customer", ContinuousTownLayout.StorefrontPositions[1] + new Vector3(0.9f, 0f, 1.6f)), ("fish shop door", ContinuousTownLayout.FishShopDoorOutside), ("in the store, beside the till", At(-10f, -26.2f)), ("in the store, second customer", At(-9.1f, -26.2f)), ("in the store, in front of the table (east)", At(-9.2f, -23.85f)), ("in the store, in front of the table (west)", At(-10.8f, -23.85f)), ("east of the store", At(-3.0f, -24f)), ("fish buyer stand", At(10.1f, -27.3f)),
            };
            foreach (var a in places)
                foreach (var b in places)
                {
                    if (a.name == b.name) continue;
                    var inside = DeepDive.P1.Lab.TownStoreRoute.InStore(a.point) || DeepDive.P1.Lab.TownStoreRoute.InStore(b.point) || DeepDive.P1.Lab.TownStoreRoute.InFishShop(a.point) || DeepDive.P1.Lab.TownStoreRoute.InFishShop(b.point);
                    if (!inside) continue;   // only legs that start or end in the store are the helper's business
                    var path = new List<Vector2> { XZ(a.point) };
                    var p = a.point;
                    for (var i = 0; i < 1200 && Vector2.Distance(XZ(p), XZ(b.point)) > 0.3f; i++)
                    {
                        var next = DeepDive.P1.Lab.TownStoreRoute.Next(p, b.point);
                        var step = new Vector2(next.x - p.x, next.z - p.z);
                        if (step.magnitude < 0.01f) break;
                        step = step.normalized * Mathf.Min(0.25f, step.magnitude);
                        p = new Vector3(p.x + step.x, p.y, p.z + step.y);
                        path.Add(XZ(p));
                    }
                    Assert.LessOrEqual(Vector2.Distance(XZ(p), XZ(b.point)), 0.3f, a.name + " -> " + b.name + ": the steering reaches the target (stopped at " + p + ")");
                    var walk = Walk(path.ToArray());   // every 0.25 m step, so no chord cuts a corner the walker would not
                    Assert.IsEmpty(walk.Failures, a.name + " -> " + b.name + ": " + Report(a.name + " -> " + b.name, walk));
                }
        }

        internal static WalkResult Walk(params Vector2[] waypoints) => WalkWithRadius(Radius, waypoints);

        // #138 PR-2: the home corridors are checked with Radius + Skin, the clearance a real CharacterController
        // needs, because a bare-radius capsule still fits through a gap the controller cannot pass.
        internal static WalkResult WalkWithRadius(float radius, params Vector2[] waypoints)
        {
            Assert.IsTrue(WorldZoneField.TryFind(out var zones), "zone field missing");
            var result = new WalkResult();
            float? previous = null;
            for (var leg = 0; leg + 1 < waypoints.Length; leg++)
            {
                var a = waypoints[leg];
                var b = waypoints[leg + 1];
                var count = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / SampleSpacing));
                for (var i = leg == 0 ? 0 : 1; i <= count; i++)
                {
                    var p = Vector2.Lerp(a, b, (float)i / count);
                    result.Samples++;
                    if (!Physics.Raycast(new Vector3(p.x, RayStartY, p.y), Vector3.down, out var hit, RayLength,
                            ~0, QueryTriggerInteraction.Ignore))
                    {
                        result.Failures.Add($"missing ground ({p.x:0.##}, {p.y:0.##})");
                        previous = null;
                        continue;
                    }

                    var y = hit.point.y;
                    if (y < WaterSurfaceY)
                    {
                        if (zones.ResolveZone(hit.point) == PlayerZone.Sea)
                        {
                            result.ReachedSea = true;
                            return result;
                        }
                        result.Failures.Add($"below the walk surface but not sea ({p.x:0.##}, {p.y:0.##}) y={y:0.###} on {hit.collider.name}");
                        previous = null;
                        continue;
                    }

                    if (previous.HasValue && Mathf.Abs(y - previous.Value) > StepOffset &&
                        Vector3.Angle(hit.normal, Vector3.up) > SlopeLimit)
                        result.Failures.Add($"step ({p.x:0.##}, {p.y:0.##}) dy={y - previous.Value:0.###}");
                    previous = y;

                    var blockers = CapsuleBlockers(hit.point, radius);
                    if (blockers.Count > 0)
                        result.Failures.Add($"capsule ({p.x:0.##}, {p.y:0.##}) hits {string.Join(",", blockers)}");
                }
            }
            return result;
        }

        internal static List<string> CapsuleBlockers(Vector3 feet) => CapsuleBlockers(feet, Radius);

        internal static List<string> CapsuleBlockers(Vector3 feet, float radius)
        {
            var lift = Skin + 0.01f;
            var hits = Physics.OverlapCapsule(
                feet + Vector3.up * (lift + radius),
                feet + Vector3.up * (lift + Height - radius),
                radius, ~0, QueryTriggerInteraction.Ignore);
            return hits.Where(c => !IsWalkSurface(c)).Select(c => c.name).Distinct().OrderBy(n => n).ToList();
        }

        internal static bool IsWalkSurface(Collider collider) => WalkSurfaces.Contains(collider.name);

        internal static string Report(string label, WalkResult walk) =>
            $"{label}: {walk.Failures.Count} bad of {walk.Samples} samples\n" + string.Join("\n", walk.Failures.Take(30));

        // Steers a real CharacterController through the waypoints with Move(step + gravity*dt).
        internal static void Drive(CharacterController cc, IPlayerZoneSource zones, Vector2[] waypoints,
            List<string> failures, out bool reachedSea)
        {
            const float dt = 0.02f;
            const float speed = 4f;
            reachedSea = false;
            var t = cc.transform;
            t.position = new Vector3(waypoints[0].x, WalkY + Skin, waypoints[0].y);
            Physics.SyncTransforms();
            var vy = 0f;
            for (var w = 1; w < waypoints.Length; w++)
            {
                var target = waypoints[w];
                var guard = 0;
                while (true)
                {
                    var here = new Vector2(t.position.x, t.position.z);
                    var toTarget = target - here;
                    if (toTarget.magnitude <= 0.05f) break;
                    if (++guard > 2000)
                    {
                        failures.Add($"stuck at ({here.x:0.##}, {here.y:0.##}) heading to {target}");
                        return;
                    }
                    var step = Vector2.ClampMagnitude(toTarget, speed * dt);
                    vy = cc.isGrounded ? -1f : vy - 9.81f * dt;
                    cc.Move(new Vector3(step.x, vy * dt, step.y));

                    var feet = t.position;
                    if (zones.ResolveZone(feet) == PlayerZone.Sea)
                    {
                        reachedSea = true;
                        return;
                    }
                    if (!Physics.Raycast(feet + Vector3.up * 0.5f, Vector3.down, out var ground, 3f, ~0,
                            QueryTriggerInteraction.Ignore))
                        failures.Add($"controller over no ground at ({feet.x:0.##}, {feet.z:0.##}) y={feet.y:0.###}");
                    else if (ground.collider.name == "Beach_Wade" ? feet.y < ground.point.y - 0.05f : feet.y < WalkY - 0.05f)
                        failures.Add($"controller dropped to y={feet.y:0.###} at ({feet.x:0.##}, {feet.z:0.##}) over {ground.collider.name}");

                    var embedded = Physics.OverlapCapsule(
                            feet + Vector3.up * (Radius + 0.02f), feet + Vector3.up * (Height - Radius - 0.02f),
                            Radius - 0.02f, ~0, QueryTriggerInteraction.Ignore)
                        .Where(c => c != cc).Select(c => c.name).Distinct().ToArray();
                    if (embedded.Length > 0)
                        failures.Add($"controller embedded at ({feet.x:0.##}, {feet.z:0.##}) in {string.Join(",", embedded)}");
                }
            }
        }
    }
}
