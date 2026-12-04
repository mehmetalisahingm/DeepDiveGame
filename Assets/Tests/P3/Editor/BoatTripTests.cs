using System.Collections.Generic;
using DeepDive.Core.Contracts;
using DeepDive.Trip;
using DeepDive.Network;
using NUnit.Framework;
using UnityEngine;

namespace DeepDive.P3.Tests
{
    // Guards issue #66's own scope: BoatTripState/BoatTripManager only. Nothing here exercises
    // Mehmet's seat/movement or Utku's dock/route data - neither exists yet (#75/#76 have no code
    // as of this commit) - so every call goes through BoatBoarding/BoatRouteProgress exactly the
    // way their future real callers will, with a fake repair/roster underneath instead of a scene.
    public class BoatTripTests
    {
        private sealed class FakeRoster : BoatTripManager.ISessionRoster
        {
            private readonly HashSet<ulong> connected = new HashSet<ulong>();
            public void Connect(PlayerId player) => connected.Add(player.Value);
            public void Disconnect(PlayerId player) => connected.Remove(player.Value);
            public bool IsConnected(PlayerId player) => connected.Contains(player.Value);
        }

        private GameObject root;
        private BoatTripManager trip;
        private FakeRoster roster;
        private BoatRepairStatus repairStatus;
        private PlayerId alice, bob, carol, dave;
        private ulong nextRequestId;

        [TestCase(true, true, true, false, false, true)]
        [TestCase(false, true, true, false, false, false)]
        [TestCase(true, false, true, false, false, false)]
        [TestCase(true, true, false, false, false, false)]
        [TestCase(true, true, true, true, false, false)]
        [TestCase(true, true, true, false, true, false)]
        public void ManualBoatKeyboardRequiresLiveCapturedGameplayInput(bool keyboard,
            bool focused, bool captured, bool passive, bool busy, bool expected)
        {
            Assert.AreEqual(expected, ManualBoatInputRules.CanUseKeyboard(keyboard, focused, captured, passive, busy));
            Assert.AreEqual(expected ? 1f : 0f, ManualBoatInputRules.Axis(expected, true, false));
            Assert.AreEqual(expected ? -1f : 0f, ManualBoatInputRules.Axis(expected, false, true));
            Assert.AreEqual(0f, ManualBoatInputRules.Axis(expected, true, true));
        }

        [Test]
        public void PassengerPresentationUsesHostSpeedAndHullAndStopsAtRest()
        {
            Assert.IsTrue(BoatPassengerPresentationRules.TryProfile(BoatHullKind.Rowboat, BoatTripPhase.Outbound, true, Vector3.forward * 2.5f, out var row));
            Assert.IsTrue(BoatPassengerPresentationRules.TryProfile(BoatHullKind.ResearchVessel, BoatTripPhase.Inbound, true, -Vector3.forward * 6f, out var research));
            Assert.AreEqual(1f, row.x);
            Assert.AreEqual(1f, research.x);
            Assert.Greater(row.y, research.y);
            Assert.Greater(row.z, research.z);
            Assert.IsFalse(BoatPassengerPresentationRules.TryProfile(BoatHullKind.Motorboat, BoatTripPhase.Docked, true, Vector3.forward, out _));
            Assert.IsFalse(BoatPassengerPresentationRules.TryProfile(BoatHullKind.Motorboat, BoatTripPhase.Anchored, true, Vector3.forward, out _));
            Assert.IsFalse(BoatPassengerPresentationRules.TryProfile(BoatHullKind.Motorboat, BoatTripPhase.Outbound, false, Vector3.forward, out _));
            Assert.IsFalse(BoatPassengerPresentationRules.TryProfile(BoatHullKind.Motorboat, BoatTripPhase.Outbound, true, Vector3.zero, out _));
            Assert.IsFalse(BoatPassengerPresentationRules.TryProfile(BoatHullKind.Motorboat, BoatTripPhase.Outbound, true, new Vector3(float.NaN,0,0), out _));
        }

        [Test]
        public void PassengerCameraIsBoundedAndWindAndTurningAffectIt()
        {
            Assert.IsTrue(BoatPassengerPresentationRules.TryProfile(BoatHullKind.Rowboat, BoatTripPhase.Outbound, true, Vector3.forward * 3f, out var profile));
            for (var i = 0; i < 200; i++)
            {
                var offset = BoatPassengerPresentationRules.CameraOffset(profile, i * .05f, 100f, true);
                Assert.That(offset.x, Is.InRange(-.8f, .8f));
                Assert.That(offset.y, Is.InRange(-1.5f, 1.5f));
            }
            Assert.Greater(BoatPassengerPresentationRules.CameraOffset(profile, 0f, 75f, false).y,
                BoatPassengerPresentationRules.CameraOffset(profile, 0f, -75f, false).y);
            Assert.AreEqual(Vector2.zero, BoatPassengerPresentationRules.CameraOffset(Vector3.zero, 1f, 75f, true));
        }

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("boat-trip-test");
            trip = root.AddComponent<BoatTripManager>();
            roster = new FakeRoster();
            repairStatus = BoatRepairStatus.Repaired;
            trip.Configure(() => repairStatus, roster);
            alice = new PlayerId(1); bob = new PlayerId(2); carol = new PlayerId(3); dave = new PlayerId(4);
            foreach (var p in new[] { alice, bob, carol, dave }) roster.Connect(p);
            nextRequestId = 1;
        }

        [TearDown]
        public void Cleanup()
        {
            if (trip != null) trip.Shutdown();
            if (root != null) Object.DestroyImmediate(root);
        }

        private ulong NextId() => nextRequestId++;

        private TransactionResult Board(PlayerId player, string seatId) =>
            BoatBoarding.TryBoard(player, BoatTripIds.BoatId, seatId, NextId());

        [Test]
        public void HelmBelongsOnlyToConnectedForeLeftSeatNotTripOwner()
        {
            Assert.IsFalse(trip.TryGetHelmDriver(out _));
            Assert.IsTrue(Board(alice, BoatTripIds.Seat0).Accepted);
            Assert.IsTrue(Board(bob, BoatTripIds.Seat1).Accepted);
            Assert.IsTrue(Board(carol, BoatTripIds.Seat2).Accepted);
            Assert.IsTrue(Board(dave, BoatTripIds.Seat3).Accepted);
            Assert.AreEqual(alice, trip.State.Owner);
            Assert.IsTrue(trip.TryGetHelmDriver(out var driver));
            Assert.AreEqual(carol, driver);
            Assert.IsTrue(trip.CanAcceptHelmInput(carol, 1f, -1f));
            foreach (var passenger in new[] { alice, bob, dave })
                Assert.IsFalse(trip.CanAcceptHelmInput(passenger, 1f, 0f));
            roster.Disconnect(carol);
            Assert.IsFalse(trip.CanAcceptHelmInput(carol, 1f, 0f));
            trip.HandlePlayerDisconnected(carol);
            Assert.IsFalse(trip.TryGetHelmDriver(out _));
            Assert.IsFalse(trip.CanAcceptHelmInput(dave, 1f, 0f));
        }

        [Test]
        public void HelmRejectsInvalidAxesAndUnrepairedBoat()
        {
            Assert.IsTrue(Board(alice, BoatTripIds.Seat2).Accepted);
            Assert.IsTrue(trip.CanAcceptHelmInput(alice, 0f, 0f));
            foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1.01f, -1.01f })
            {
                Assert.IsFalse(trip.CanAcceptHelmInput(alice, invalid, 0f));
                Assert.IsFalse(trip.CanAcceptHelmInput(alice, 0f, invalid));
            }
            repairStatus = BoatRepairStatus.InProgress;
            Assert.IsFalse(trip.CanAcceptHelmInput(alice, 1f, 0f));
        }

        [Test]
        public void AnchoredBoatAndReleasedDriverRejectHelmInput()
        {
            Assert.IsTrue(Board(alice, BoatTripIds.Seat2).Accepted);
            Assert.IsTrue(trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId()).Accepted);
            Assert.IsTrue(BoatRouteProgress.ReportArrival(BoatTripIds.BoatId, BoatTripPhase.Anchored, NextId()).Accepted);
            Assert.IsFalse(trip.CanAcceptHelmInput(alice, 1f, 0f));
            Assert.IsTrue(BoatBoarding.TryDisembark(alice, NextId()).Accepted);
            Assert.IsFalse(trip.TryGetHelmDriver(out _));
            trip.ResetToDocked();
            Assert.IsFalse(trip.CanAcceptHelmInput(alice, 1f, 0f));
        }

        [Test]
        public void HelmInputExpiresWithoutRefreshingAndRejectsReplayedSequence()
        {
            Assert.IsTrue(Board(alice, BoatTripIds.Seat2).Accepted);
            Assert.IsTrue(Board(bob, BoatTripIds.Seat3).Accepted);
            var revision = trip.State.Revision;
            Assert.IsTrue(trip.TrySubmitHelmInput(alice, revision, 2, .75f, -.25f, 10d));
            Assert.IsFalse(trip.TrySubmitHelmInput(bob, revision, 3, 1f, 1f, 10.1d));
            Assert.IsFalse(trip.TrySubmitHelmInput(alice, revision, 1, 1f, 1f, 10.1d));
            Assert.IsTrue(trip.TryReadHelmInput(10.2d, out var throttle, out var steering));
            Assert.AreEqual(.75f, throttle);
            Assert.AreEqual(-.25f, steering);
            Assert.IsFalse(trip.TryReadHelmInput(10.5d, out throttle, out steering));
            Assert.AreEqual(0f, throttle);
            Assert.AreEqual(0f, steering);
            Assert.IsFalse(trip.TrySubmitHelmInput(alice, revision, 2, 1f, 0f, 10.6d));
            Assert.IsTrue(trip.TrySubmitHelmInput(alice, revision, 3, 0f, 0f, 10.6d));
            Assert.IsTrue(trip.TryReadHelmInput(10.7d, out throttle, out steering));
            Assert.AreEqual(0f, throttle);
        }

        [Test]
        public void HelmInputCannotCrossASeatAssignmentOrPhaseRevision()
        {
            Assert.IsTrue(Board(alice, BoatTripIds.Seat2).Accepted);
            var oldRevision = trip.State.Revision;
            Assert.IsTrue(trip.TrySubmitHelmInput(alice, oldRevision, 1, 1f, 0f, 20d));
            Assert.IsTrue(BoatBoarding.TryDisembark(alice, NextId()).Accepted);
            Assert.IsTrue(Board(alice, BoatTripIds.Seat2).Accepted);
            Assert.IsFalse(trip.TryReadHelmInput(20.1d, out _, out _));
            Assert.IsFalse(trip.TrySubmitHelmInput(alice, oldRevision, 2, 1f, 0f, 20.1d));
            Assert.IsTrue(trip.TrySubmitHelmInput(alice, trip.State.Revision, 3, 1f, 0f, 20.2d));
            Assert.IsTrue(trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId()).Accepted);
            Assert.IsFalse(trip.TryReadHelmInput(20.3d, out _, out _));
            Assert.IsTrue(trip.TrySubmitHelmInput(alice, trip.State.Revision, 4, 1f, 0f, 20.4d));
            Assert.IsTrue(BoatRouteProgress.ReportArrival(BoatTripIds.BoatId, BoatTripPhase.Anchored, NextId()).Accepted);
            Assert.IsFalse(trip.TryReadHelmInput(20.5d, out _, out _));
        }

        [Test]
        public void HelmInputStopsOnPassiveDriverOrLostConnectionAndRejectsInvalidHostClock()
        {
            var live = true;
            trip.Configure(() => repairStatus, roster, helmDriverActive: _ => live);
            Assert.IsTrue(Board(alice, BoatTripIds.Seat2).Accepted);
            var revision = trip.State.Revision;
            Assert.IsFalse(trip.TrySubmitHelmInput(alice, revision, 1, 1f, 0f, double.NaN));
            Assert.IsFalse(trip.TrySubmitHelmInput(alice, revision, 1, 1f, 0f, double.PositiveInfinity));
            Assert.IsFalse(trip.TrySubmitHelmInput(alice, revision, 0, 1f, 0f, 30d));
            Assert.IsTrue(trip.TrySubmitHelmInput(alice, revision, 1, 1f, 0f, 30d));
            Assert.IsFalse(trip.TrySubmitHelmInput(alice, revision, 2, 1f, 0f, 29d));
            live = false;
            Assert.IsFalse(trip.TryReadHelmInput(30.1d, out var throttle, out var steering));
            Assert.AreEqual(0f, throttle);
            Assert.AreEqual(0f, steering);
            Assert.IsFalse(trip.TrySubmitHelmInput(alice, revision, 2, 1f, 0f, 30.1d));
            live = true;
            Assert.IsFalse(trip.TryReadHelmInput(30.2d, out _, out _));
            Assert.IsTrue(trip.TrySubmitHelmInput(alice, revision, 2, 1f, 0f, 30.2d));
            roster.Disconnect(alice);
            Assert.IsFalse(trip.TryReadHelmInput(30.3d, out _, out _));
        }

        [Test]
        public void ManualHelmRejectsDockedAndAnchoredInputAndRequiresFreshVoyageRevision()
        {
            Assert.IsTrue(trip.EnableManualTrips(_ => true));
            Assert.IsTrue(Board(alice, BoatTripIds.Seat2).Accepted);
            var dockedRevision = trip.State.Revision;
            Assert.IsFalse(trip.TrySubmitHelmInput(alice, dockedRevision, 1, 1f, 0f, 10d));
            Assert.IsFalse(trip.TryReadHelmInput(10d, out _, out _));

            Assert.IsTrue(trip.TryManualDeparture(alice, NextId()).Accepted);
            var outboundRevision = trip.State.Revision;
            Assert.IsFalse(trip.TrySubmitHelmInput(alice, dockedRevision, 2, 1f, 0f, 10.1d));
            Assert.IsTrue(trip.TrySubmitHelmInput(alice, outboundRevision, 2, 1f, 0f, 10.1d));
            Assert.IsTrue(trip.TryReadHelmInput(10.2d, out _, out _));

            Assert.IsTrue(trip.TryManualAnchor(alice, NextId()).Accepted);
            Assert.IsFalse(trip.TryReadHelmInput(10.3d, out _, out _));
            Assert.IsFalse(trip.TrySubmitHelmInput(alice, trip.State.Revision, 3, 1f, 0f, 10.3d));
            Assert.IsTrue(trip.TryManualReturn(alice, NextId()).Accepted);
            Assert.IsFalse(trip.TryReadHelmInput(10.4d, out _, out _));
            Assert.IsTrue(trip.TrySubmitHelmInput(alice, trip.State.Revision, 4, 1f, 0f, 10.4d));

            Assert.IsTrue(trip.TryManualDock(alice, NextId()).Accepted);
            Assert.IsFalse(trip.TryReadHelmInput(10.5d, out _, out _));
            Assert.IsFalse(trip.TrySubmitHelmInput(alice, trip.State.Revision, 5, 1f, 0f, 10.5d));
        }

        [Test]
        public void ManualTripRequiresPhysicalClearanceAndOnlyTheHelmDriver()
        {
            var safe = false;
            Assert.IsFalse(trip.EnableManualTrips(null));
            Assert.IsTrue(trip.EnableManualTrips(_ => safe));
            Assert.IsFalse(trip.EnableManualTrips(_ => true));
            Assert.IsTrue(Board(alice, BoatTripIds.Seat0).Accepted);
            Assert.IsTrue(Board(bob, BoatTripIds.Seat2).Accepted);
            Assert.IsFalse(trip.TryManualDeparture(alice, NextId()).Accepted);
            Assert.IsFalse(trip.TryManualDeparture(bob, NextId()).Accepted);
            Assert.AreEqual(BoatTripPhase.Docked, trip.State.Phase);
            safe = true;
            repairStatus = BoatRepairStatus.InProgress;
            Assert.IsFalse(trip.TryManualDeparture(bob, NextId()).Accepted);
            repairStatus = BoatRepairStatus.Repaired;
            var request = NextId();
            var started = trip.TryManualDeparture(bob, request);
            Assert.IsTrue(started.Accepted);
            Assert.AreEqual(started.Revision, trip.TryManualDeparture(bob, request).Revision);
            Assert.AreEqual(BoatTripPhase.Outbound, trip.State.Phase);
            Assert.IsEmpty(trip.State.RouteId);
            Assert.IsNotEmpty(trip.State.TripId);
        }

        [Test]
        public void ManualAnchorAndReturnRequireSafePoseAndAllDiversAboard()
        {
            var safe = true;
            Assert.IsTrue(trip.EnableManualTrips(_ => safe));
            Assert.IsTrue(Board(alice, BoatTripIds.Seat2).Accepted);
            Assert.IsTrue(Board(bob, BoatTripIds.Seat1).Accepted);
            Assert.IsTrue(trip.TryManualDeparture(alice, NextId()).Accepted);
            safe = false;
            Assert.IsFalse(trip.TryManualAnchor(alice, NextId()).Accepted);
            Assert.AreEqual(BoatTripPhase.Outbound, trip.State.Phase);
            safe = true;
            Assert.IsTrue(trip.TryManualAnchor(alice, NextId()).Accepted);
            Assert.IsFalse(trip.CanAcceptHelmInput(alice, 1f, 0f));
            Assert.IsTrue(BoatBoarding.TryDisembark(bob, NextId()).Accepted);
            Assert.AreEqual("DiversOutside", trip.TryManualReturn(alice, NextId()).ReasonCode);
            Assert.IsTrue(Board(bob, BoatTripIds.Seat1).Accepted);
            Assert.IsTrue(trip.TryManualReturn(alice, NextId()).Accepted);
            Assert.AreEqual(BoatTripPhase.Inbound, trip.State.Phase);
            safe = false;
            Assert.IsFalse(trip.TryManualDock(alice, NextId()).Accepted);
            safe = true;
            Assert.IsTrue(trip.TryManualDock(alice, NextId()).Accepted);
            Assert.AreEqual(BoatTripPhase.Docked, trip.State.Phase);
            Assert.IsEmpty(trip.State.TripId);
        }

        [Test]
        public void ManualTripCannotBeAdvancedByLegacyRouteOrAutoRecall()
        {
            Assert.IsFalse(trip.TryManualDeparture(alice, NextId()).Accepted);
            Assert.IsTrue(trip.EnableManualTrips(_ => true));
            Assert.IsTrue(Board(alice, BoatTripIds.Seat2).Accepted);
            Assert.IsFalse(trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId()).Accepted);
            Assert.IsTrue(trip.TryManualDeparture(alice, NextId()).Accepted);
            Assert.IsFalse(BoatRouteProgress.ReportArrival(BoatTripIds.BoatId, BoatTripPhase.Anchored, NextId()).Accepted);
            Assert.IsTrue(trip.TryManualAnchor(alice, NextId()).Accepted);
            Assert.IsFalse(trip.TryRequestReturn(alice, NextId()).Accepted);
            roster.Disconnect(alice);
            trip.HandlePlayerDisconnected(alice);
            Assert.IsFalse(trip.TryAutoRecallIfEmpty());
            Assert.AreEqual(BoatTripPhase.Anchored, trip.State.Phase);
            Assert.IsFalse(trip.TryManualReturn(alice, NextId()).Accepted);
            trip.ResetToDocked();
            Assert.IsTrue(trip.ManualTripsEnabled);
            Assert.AreEqual(BoatTripPhase.Docked, trip.State.Phase);
        }

        [Test]
        public void ManualTripAllowsDirectReturnWithoutAnchoringAndReanchoringInbound()
        {
            Assert.IsTrue(trip.EnableManualTrips(_ => true));
            Assert.IsTrue(Board(alice, BoatTripIds.Seat2).Accepted);
            Assert.IsTrue(trip.TryManualDeparture(alice, NextId()).Accepted);
            Assert.IsFalse(trip.TryManualDock(alice, NextId()).Accepted);
            Assert.IsTrue(trip.TryManualReturn(alice, NextId()).Accepted);
            Assert.IsTrue(trip.TryManualAnchor(alice, NextId()).Accepted);
            Assert.IsTrue(trip.TryManualReturn(alice, NextId()).Accepted);
            Assert.IsTrue(trip.TryManualDock(alice, NextId()).Accepted);
        }

        [Test]
        public void ManualHelmSeatCanBeClaimedAtRestAfterDriverDisconnect()
        {
            var stopped = true;
            Assert.IsTrue(trip.EnableManualTrips(_ => stopped));
            Assert.IsTrue(Board(alice, BoatTripIds.Seat0).Accepted);
            Assert.IsTrue(trip.TryClaimManualHelm(alice, NextId()).Accepted);
            Assert.IsTrue(Board(bob, BoatTripIds.Seat3).Accepted);
            Assert.IsFalse(trip.TryClaimManualHelm(bob, NextId()).Accepted);
            Assert.IsTrue(trip.TryManualDeparture(alice, NextId()).Accepted);
            roster.Disconnect(alice);
            trip.HandlePlayerDisconnected(alice);
            stopped = false;
            Assert.IsFalse(trip.TryClaimManualHelm(bob, NextId()).Accepted);
            stopped = true;
            Assert.IsTrue(trip.TryClaimManualHelm(bob, NextId()).Accepted);
            Assert.IsTrue(trip.TryGetHelmDriver(out var driver));
            Assert.AreEqual(bob, driver);
            Assert.AreEqual(1, trip.State.Seats.Count);
        }

        [Test]
        public void BoardingSetsSeatPartyAndFirstBoarderAsOwner()
        {
            var result = Board(alice, BoatTripIds.Seat0);
            Assert.IsTrue(result.Accepted);
            Assert.AreEqual(BoatTripPhase.Docked, trip.State.Phase);
            Assert.AreEqual(1, trip.State.Seats.Count);
            Assert.AreEqual(alice, trip.State.Seats[0].Player);
            Assert.IsTrue(trip.State.HasOwner);
            Assert.AreEqual(alice, trip.State.Owner);
        }

        [Test]
        public void BoardingAnUnknownSeatIsRejected()
        {
            var result = Board(alice, "seat-does-not-exist");
            Assert.IsFalse(result.Accepted);
            Assert.AreEqual("InvalidTarget", result.ReasonCode);
            Assert.AreEqual(0, trip.State.Seats.Count);
        }

        [Test]
        public void ASeatAlreadyTakenRefusesASecondPlayer()
        {
            Board(alice, BoatTripIds.Seat0);
            var result = Board(bob, BoatTripIds.Seat0);
            Assert.IsFalse(result.Accepted);
            Assert.AreEqual("AlreadyProcessed", result.ReasonCode);
            Assert.AreEqual(alice, trip.State.Seats[0].Player);
        }

        [Test]
        public void APlayerCannotTakeASecondSeat()
        {
            Board(alice, BoatTripIds.Seat0);
            var result = Board(alice, BoatTripIds.Seat1);
            Assert.IsFalse(result.Accepted);
            Assert.AreEqual("AlreadyProcessed", result.ReasonCode);
            Assert.AreEqual(1, trip.State.Seats.Count);
        }

        [Test]
        public void AllFourSeatsFillAndAFifthPlayerIsRefused()
        {
            Assert.IsTrue(Board(alice, BoatTripIds.Seat0).Accepted);
            Assert.IsTrue(Board(bob, BoatTripIds.Seat1).Accepted);
            Assert.IsTrue(Board(carol, BoatTripIds.Seat2).Accepted);
            Assert.IsTrue(Board(dave, BoatTripIds.Seat3).Accepted);
            roster.Connect(new PlayerId(5));
            var fifth = BoatBoarding.TryBoard(new PlayerId(5), BoatTripIds.BoatId, BoatTripIds.Seat0, NextId());
            Assert.IsFalse(fifth.Accepted);
            Assert.AreEqual(4, trip.State.Seats.Count);
        }

        [Test]
        public void RepeatingTheSameRequestIdReplaysWithoutASecondEffect()
        {
            var requestId = NextId();
            var first = BoatBoarding.TryBoard(alice, BoatTripIds.BoatId, BoatTripIds.Seat0, requestId);
            var second = BoatBoarding.TryBoard(alice, BoatTripIds.BoatId, BoatTripIds.Seat0, requestId);
            Assert.IsTrue(first.Accepted);
            Assert.AreEqual(first.Revision, second.Revision);
            Assert.AreEqual(1, trip.State.Seats.Count);
        }

        [Test]
        public void StartingTheRouteRequiresTheOwnerARepairedBoatAndAtLeastOnePassenger()
        {
            var noPassengers = trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId());
            Assert.IsFalse(noPassengers.Accepted);
            Assert.AreEqual("NoPassengers", noPassengers.ReasonCode);

            Board(alice, BoatTripIds.Seat0);
            var notOwner = trip.TryStartRoute(bob, BoatTripIds.NearRouteId, NextId());
            Assert.IsFalse(notOwner.Accepted);
            Assert.AreEqual("InvalidState", notOwner.ReasonCode);

            repairStatus = BoatRepairStatus.InProgress;
            var notRepaired = trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId());
            Assert.IsFalse(notRepaired.Accepted);
            Assert.AreEqual("BoatNotRepaired", notRepaired.ReasonCode);

            repairStatus = BoatRepairStatus.Repaired;
            var ok = trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId());
            Assert.IsTrue(ok.Accepted);
            Assert.AreEqual(BoatTripPhase.Outbound, trip.State.Phase);
            Assert.IsNotEmpty(trip.State.TripId);
        }

        [Test]
        public void BoardingAndDisembarkingAreClosedWhileUnderway()
        {
            Board(alice, BoatTripIds.Seat0);
            trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId());
            Assert.AreEqual(BoatTripPhase.Outbound, trip.State.Phase);

            var boardWhileMoving = Board(bob, BoatTripIds.Seat1);
            Assert.IsFalse(boardWhileMoving.Accepted);
            Assert.AreEqual("WrongPhase", boardWhileMoving.ReasonCode);

            var disembarkWhileMoving = BoatBoarding.TryDisembark(alice, NextId());
            Assert.IsFalse(disembarkWhileMoving.Accepted);
            Assert.AreEqual("WrongPhase", disembarkWhileMoving.ReasonCode);
        }

        [Test]
        public void ArrivalOnlyAdvancesTheMatchingLegAndOnlyForTheRealBoat()
        {
            Board(alice, BoatTripIds.Seat0);
            trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId());

            var wrongBoat = BoatRouteProgress.ReportArrival("not-a-real-boat", BoatTripPhase.Anchored, NextId());
            Assert.IsFalse(wrongBoat.Accepted);
            Assert.AreEqual(BoatTripPhase.Outbound, trip.State.Phase);

            var wrongLeg = BoatRouteProgress.ReportArrival(BoatTripIds.BoatId, BoatTripPhase.Docked, NextId());
            Assert.IsFalse(wrongLeg.Accepted);
            Assert.AreEqual("WrongPhase", wrongLeg.ReasonCode);

            var anchored = BoatRouteProgress.ReportArrival(BoatTripIds.BoatId, BoatTripPhase.Anchored, NextId());
            Assert.IsTrue(anchored.Accepted);
            Assert.AreEqual(BoatTripPhase.Anchored, trip.State.Phase);
        }

        // The heart of the anchor rules (CONTRACTS point 7): diving off the boat at anchor keeps the
        // trip party intact, re-boarding for the way back works, and only the owner can call it in.
        [Test]
        public void AtAnchorADiverCanLeaveAndReturnWithoutLeavingTheTripParty()
        {
            Board(alice, BoatTripIds.Seat0);
            Board(bob, BoatTripIds.Seat1);
            trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId());
            BoatRouteProgress.ReportArrival(BoatTripIds.BoatId, BoatTripPhase.Anchored, NextId());

            var offBoard = BoatBoarding.TryDisembark(bob, NextId());
            Assert.IsTrue(offBoard.Accepted);
            Assert.AreEqual(1, trip.State.Seats.Count); // bob's seat freed, alice (still aboard) remains
            CollectionAssert.Contains(trip.State.Party, bob); // still party at anchor

            var reboard = Board(bob, BoatTripIds.Seat1);
            Assert.IsTrue(reboard.Accepted);

            var notOwner = trip.TryRequestReturn(bob, NextId());
            Assert.IsFalse(notOwner.Accepted);
            Assert.AreEqual("InvalidState", notOwner.ReasonCode);

            var callBack = trip.TryRequestReturn(alice, NextId());
            Assert.IsTrue(callBack.Accepted);
            Assert.AreEqual(BoatTripPhase.Inbound, trip.State.Phase);

            var docked = BoatRouteProgress.ReportArrival(BoatTripIds.BoatId, BoatTripPhase.Docked, NextId());
            Assert.IsTrue(docked.Accepted);
            Assert.AreEqual(BoatTripPhase.Docked, trip.State.Phase);
            Assert.AreEqual("", trip.State.TripId);
        }

        [Test]
        public void OwnershipPassesToAConnectedPassengerOnDisconnectAndClearsWithNoneLeft()
        {
            Board(alice, BoatTripIds.Seat0);
            Board(bob, BoatTripIds.Seat1);
            Assert.AreEqual(alice, trip.State.Owner);

            roster.Disconnect(alice);
            trip.HandlePlayerDisconnected(alice);
            Assert.IsTrue(trip.State.HasOwner);
            Assert.AreEqual(bob, trip.State.Owner);
            Assert.AreEqual(1, trip.State.Seats.Count); // only bob remains seated, alice's freed

            roster.Disconnect(bob);
            trip.HandlePlayerDisconnected(bob);
            Assert.IsFalse(trip.State.HasOwner);
            Assert.AreEqual(0, trip.State.Party.Count);
        }

        [Test]
        public void AnEmptyAnchoredBoatRecallsItselfOnceAndOnlyOnce()
        {
            Board(alice, BoatTripIds.Seat0);
            trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId());
            BoatRouteProgress.ReportArrival(BoatTripIds.BoatId, BoatTripPhase.Anchored, NextId());

            Assert.IsFalse(trip.TryAutoRecallIfEmpty()); // alice is still party

            BoatBoarding.TryDisembark(alice, NextId());
            roster.Disconnect(alice);
            trip.HandlePlayerDisconnected(alice); // leaves the party for good (not just the seat)

            Assert.IsTrue(trip.TryAutoRecallIfEmpty());
            Assert.AreEqual(BoatTripPhase.Inbound, trip.State.Phase);
            Assert.IsFalse(trip.TryAutoRecallIfEmpty()); // already inbound, not anchored: no second call
        }

        [Test]
        public void StartingTheRouteTwiceNeverOpensASecondTrip()
        {
            Board(alice, BoatTripIds.Seat0);
            var first = trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId());
            var second = trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId());
            Assert.IsTrue(first.Accepted);
            Assert.IsFalse(second.Accepted);
            Assert.AreEqual("WrongPhase", second.ReasonCode);
        }

        [Test]
        public void ResetToDockedMatchesWhatAFreshCampaignLoadMustLookLike()
        {
            Board(alice, BoatTripIds.Seat0);
            Board(bob, BoatTripIds.Seat1);
            trip.TryStartRoute(alice, BoatTripIds.NearRouteId, NextId());
            BoatRouteProgress.ReportArrival(BoatTripIds.BoatId, BoatTripPhase.Anchored, NextId());

            trip.ResetToDocked();

            var state = trip.State;
            Assert.AreEqual(BoatTripPhase.Docked, state.Phase);
            Assert.AreEqual(0, state.Seats.Count);
            Assert.AreEqual(0, state.Party.Count);
            Assert.IsFalse(state.HasOwner);
            Assert.AreEqual("", state.TripId);
        }

        [Test]
        public void UnboundSeamsRefuseRatherThanThrow()
        {
            // Nothing bound yet: this is the state a client (no BoatTripManager) or a scene before
            // Composition wires it would be in. Neither seam may throw or silently no-op-accept.
            trip.Shutdown();

            var board = BoatBoarding.TryBoard(alice, BoatTripIds.BoatId, BoatTripIds.Seat0, 1);
            Assert.IsFalse(board.Accepted);
            Assert.AreEqual("InvalidState", board.ReasonCode);

            var arrival = BoatRouteProgress.ReportArrival(BoatTripIds.BoatId, BoatTripPhase.Anchored, 1);
            Assert.IsFalse(arrival.Accepted);
        }
    }
}
