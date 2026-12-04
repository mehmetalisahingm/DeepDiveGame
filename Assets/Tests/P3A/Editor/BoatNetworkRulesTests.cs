using System.Collections.Generic;
using DeepDive.Core.Contracts;
using DeepDive.Network;
using DeepDive.Trip;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DeepDive.Tests.P3A
{
    public class BoatNetworkRulesTests
    {
        private const string DiverPrefabPath = "Assets/DeepDive/Network/Prefabs/NetworkDiver.prefab";
        private const string BoatControllerPath = "Assets/DeepDive/Network/NetworkBoatController.cs";

        private static bool OpenWater(BoatHullKind hull, Vector3 position, float yaw) => true;

        [TestCase(BoatHullKind.Rowboat)]
        [TestCase(BoatHullKind.Motorboat)]
        [TestCase(BoatHullKind.ResearchVessel)]
        public void ManualHullProfilesLimitForwardAndReverse(BoatHullKind hull)
        {
            Assert.IsTrue(BoatManualMotion.TryGetProfile(hull, out var forward, out var reverse,
                out var acceleration, out var turnRate));
            Assert.Greater(forward, reverse);
            Assert.Greater(acceleration, 0f);
            Assert.Greater(turnRate, 0f);
            var pos = Vector3.zero;
            var yaw = 0f;
            var speed = 0f;
            for (var i = 0; i < 400; i++)
                Assert.IsTrue(BoatManualMotion.TryStep(hull, pos, yaw, speed, true, 1f, 0f, .02f,
                    OpenWater, out pos, out yaw, out speed));
            Assert.AreEqual(forward, speed, .0001f);
            Assert.Greater(pos.z, 0f);
            for (var i = 0; i < 400; i++)
                Assert.IsTrue(BoatManualMotion.TryStep(hull, pos, yaw, speed, true, -1f, 0f, .02f,
                    OpenWater, out pos, out yaw, out speed));
            Assert.AreEqual(-reverse, speed, .0001f);
        }

        [Test]
        public void ManualSteeringTurnsAndMovesWithoutChangingWaterHeight()
        {
            var start = new Vector3(0f, 8f, 0f);
            Assert.IsTrue(BoatManualMotion.TryStep(BoatHullKind.Motorboat, start, 359f, 3f,
                true, 1f, 1f, .1f, OpenWater, out var pos, out var yaw, out var speed));
            Assert.Greater(yaw, 0f);
            Assert.Less(yaw, 10f);
            Assert.AreEqual(start.y, pos.y, .0001f);
            Assert.Greater(pos.z, 0f);
            Assert.Greater(speed, 3f);
        }

        [Test]
        public void ManualNeutralBrakesButExpiredInputStopsImmediately()
        {
            var hull = BoatHullKind.Rowboat;
            Assert.IsTrue(BoatManualMotion.TryStep(hull, Vector3.zero, 0f, 2f, true,
                0f, 0f, .1f, OpenWater, out var pos, out var yaw, out var speed));
            Assert.That(speed, Is.InRange(0.01f, 1.99f));
            Assert.IsFalse(BoatManualMotion.TryStep(hull, pos, yaw, speed, false,
                1f, 1f, .1f, OpenWater, out var stopped, out var stopYaw, out speed));
            Assert.AreEqual(pos, stopped);
            Assert.AreEqual(yaw, stopYaw);
            Assert.AreEqual(0f, speed);
        }

        [Test]
        public void ManualSweepCannotSkipAnIntermediateBlockedPose()
        {
            var probes = 0;
            bool WaterCheck(BoatHullKind hull, Vector3 position, float yaw)
            {
                probes++;
                return position.z < .12f || position.z > .25f;
            }
            Assert.IsFalse(BoatManualMotion.TryStep(BoatHullKind.Motorboat, Vector3.zero, 0f, 5f,
                true, 1f, 0f, .1f, WaterCheck, out var pos, out var angle, out var speed));
            Assert.Greater(probes, 1);
            Assert.AreEqual(Vector3.zero, pos);
            Assert.AreEqual(0f, angle);
            Assert.AreEqual(0f, speed);
        }

        [Test]
        public void ManualRotationAlsoChecksHullClearanceBeforeCommittingPose()
        {
            Assert.IsFalse(BoatManualMotion.TryStep(BoatHullKind.ResearchVessel, Vector3.zero, 0f, 4f,
                true, 1f, 1f, .1f, (hull, position, yaw) => yaw < 2f,
                out var pos, out var angle, out var speed));
            Assert.AreEqual(Vector3.zero, pos);
            Assert.AreEqual(0f, angle);
            Assert.AreEqual(0f, speed);
        }

        [Test]
        public void ManualMotionRejectsMissingWorldValidatorAndMalformedInput()
        {
            var hull = BoatHullKind.Rowboat;
            Assert.IsFalse(BoatManualMotion.TryStep(hull, Vector3.zero, 0f, 0f, true,
                1f, 0f, .02f, null, out _, out _, out _));
            Assert.IsFalse(BoatManualMotion.TryStep(hull, Vector3.zero, 0f, 0f, true,
                float.NaN, 0f, .02f, OpenWater, out _, out _, out _));
            Assert.IsFalse(BoatManualMotion.TryStep(hull, Vector3.zero, 0f, 0f, true,
                1f, 0f, 1f, OpenWater, out _, out _, out _));
        }

        [Test]
        public void ManualBerthRequiresNearPositionAndCorrectHeading()
        {
            var berth = new Vector3(9f, 8f, -.4f);
            Assert.IsTrue(NetworkBoatController.IsWithinManualBerth(berth + Vector3.right * .1f, 359f, berth, 0f));
            Assert.IsFalse(NetworkBoatController.IsWithinManualBerth(berth + Vector3.right, 0f, berth, 0f));
            Assert.IsFalse(NetworkBoatController.IsWithinManualBerth(berth, 180f, berth, 0f));
        }

        [Test]
        public void NearRouteLengthAndNominalDurationProduceExpectedSpeed()
        {
            var points = new List<Vector3>
            {
                new Vector3(9f, 8f, -0.4f),
                new Vector3(9f, 8f, 3.5f),
                new Vector3(9f, 8f, 8.5f)
            };

            Assert.AreEqual(8.9f, BoatRouteMath.PathLength(points), 0.0001f);
            Assert.AreEqual(1.1125f, BoatRouteMath.ResolveLegSpeed(points, 8f), 0.0001f);
        }

        [Test]
        public void InvalidNominalDurationFallsBackToConfiguredSpeed()
        {
            var points = new[] { Vector3.zero, Vector3.forward };
            Assert.AreEqual(4f, BoatRouteMath.ResolveLegSpeed(points, 0f, 4f), 0.0001f);
        }

        [Test]
        public void P3BoatHasExactlyFourStableSeatIds()
        {
            Assert.IsTrue(BoatSeatLayoutRules.IsValid());
            CollectionAssert.AreEqual(
                new[] { BoatTripIds.Seat0, BoatTripIds.Seat1, BoatTripIds.Seat2, BoatTripIds.Seat3 },
                BoatSeatLayoutRules.SeatIds);
            Assert.AreEqual(4, BoatSeatLayoutRules.LocalSeatOffsets.Count);
        }

        [Test]
        public void PhysicalInteractionSeamBindsAndUnbindsExactHandlers()
        {
            TransactionResult Board(PlayerId player, ulong requestId) => TransactionResult.Ok(requestId, 1);
            TransactionResult Exit(PlayerId player, ulong requestId) => TransactionResult.Ok(requestId, 2);

            BoatBoardingPhysicalInteraction.Bind(Board, Exit);
            try
            {
                Assert.IsTrue(BoatBoardingPhysicalInteraction.IsBound);
                Assert.IsTrue(BoatBoardingPhysicalInteraction.TryBoardNearest(new PlayerId(1), 10).Accepted);
                Assert.IsTrue(BoatBoardingPhysicalInteraction.TryDisembark(new PlayerId(1), 11).Accepted);
            }
            finally
            {
                BoatBoardingPhysicalInteraction.Unbind(Board, Exit);
            }

            Assert.IsFalse(BoatBoardingPhysicalInteraction.IsBound);
        }

        [Test]
        public void NetworkDiverPrefabCarriesBoatTripSync()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DiverPrefabPath);
            Assert.IsNotNull(prefab, "NetworkDiver prefab missing");
            Assert.IsNotNull(prefab.GetComponent<BoatTripPlayerSync>(),
                "BoatTripPlayerSync must be authored on the NGO player prefab before spawn");
        }

        [Test]
        public void BoatSeatAuthorityUsesNetworkPlayerTeleportInsteadOfRawTransformWrites()
        {
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(BoatControllerPath);
            Assert.IsNotNull(script, "NetworkBoatController source missing");
            StringAssert.Contains("player.Teleport(new Pose(worldPosition, transform.rotation))", script.text);
            StringAssert.Contains("player.Teleport(new Pose(exitPosition, transform.rotation))", script.text);
            StringAssert.DoesNotContain("player.transform.SetPositionAndRotation", script.text,
                "CharacterController can overwrite raw transform seat writes; use NetworkPlayer.Teleport");
        }

        [Test]
        public void BoardingRangeIncludesDockClearanceMargin()
        {
            var go = new GameObject("BoatControllerTest");
            try
            {
                var controller = go.AddComponent<NetworkBoatController>();
                var serialized = new SerializedObject(controller);
                var range = serialized.FindProperty("boardingRange");
                Assert.IsNotNull(range);
                Assert.AreEqual(2.75f, range.floatValue, 0.0001f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void FourPassengersCanBoardFromTheSameDryDockWhenAftSeatsFillFirst()
        {
            var seats = new Vector3[4];
            for (var i = 0; i < seats.Length; i++)
            {
                Assert.IsTrue(BoatHullSeatRules.TryResolveLocalOffset(BoatHullKind.Rowboat, BoatSeatLayoutRules.SeatIds[i], out var offset));
                seats[i] = new Vector3(9f, 8f, -0.4f) + offset;
            }
            var occupied = new bool[4];
            for (var passenger = 0; passenger < 4; passenger++)
            {
                var chosen = BoatSeatLayoutRules.ResolveBoardingSeat(new Vector3(8.6f, 8.48f, -3.6f), seats, occupied, 2.75f);
                Assert.That(chosen, Is.InRange(0, 3), "The same legitimate dock must serve all four seats");
                Assert.IsFalse(occupied[chosen]);
                occupied[chosen] = true;
            }
            Assert.AreEqual(-1, BoatSeatLayoutRules.ResolveBoardingSeat(new Vector3(8.6f, 8.48f, -3.6f), seats, occupied, 2.75f));
            Assert.AreEqual(-1, BoatSeatLayoutRules.ResolveBoardingSeat(new Vector3(9f, 8.48f, -12f), seats, new bool[4], 2.75f),
                "Being on the beach far from the boat still cannot board");
        }
    }
}
