using DeepDive.Core.Contracts;
using DeepDive.Network;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using System.Collections;

namespace DeepDive.P1.Tests
{
    public class NetworkRulesTests
    {
        [Test] public void RepairFeedbackDoesNotClaimThatAFishWasCollected()
        {
            var repair=ActionFeedbackRules.Resolve(PlayerActionKind.Repair,PlayerActionResult.Accepted);
            Assert.AreEqual(PlayerFeedbackCue.RepairAccepted,repair.Cue);
            StringAssert.Contains("REPAIR",repair.Message);
            Assert.AreEqual("CATCH SECURED",ActionFeedbackRules.Resolve(PlayerActionKind.Pickup,PlayerActionResult.Accepted).Message);
            Assert.AreEqual("NO REPAIR TARGET",ActionFeedbackRules.Resolve(PlayerActionKind.Repair,PlayerActionResult.InvalidTarget).Message);
        }
        [Test] public void CampaignStartRequiresFourDistinctLiveSynchronizedPlayersIncludingHost()
        {
            var all = new[] { new PlayerId(0), new PlayerId(1), new PlayerId(2), new PlayerId(3) };
            Assert.IsTrue(CampaignStartNetworkRules.CanStart(all, 4, false, _ => true));
            Assert.IsFalse(CampaignStartNetworkRules.CanStart(all, 4, true, _ => true));
            Assert.IsFalse(CampaignStartNetworkRules.CanStart(all, 4, false, id => id.Value != 2));
            Assert.IsFalse(CampaignStartNetworkRules.CanStart(new[] { all[0], all[1], all[2] }, 4, false, _ => true));
            Assert.IsFalse(CampaignStartNetworkRules.CanStart(new[] { all[0], all[1], all[2], all[2] }, 4, false, _ => true));
            Assert.IsFalse(CampaignStartNetworkRules.CanStart(new[] { all[1], all[2], all[3], new PlayerId(4) }, 4, false, _ => true));
            Assert.IsFalse(CampaignStartNetworkRules.CanStart(all, 1, false, _ => true));
        }

        [TestCase(0, 0, 0, false)]
        [TestCase(1, 0, 0, true)]
        [TestCase(0, 1, 0, true)]
        [TestCase(0, 0, 1, true)]
        [TestCase(1, 1, 1, true)]
        public void SceneTransitionWaitsForAllJoinStages(int approvals, int poses, int deadlines, bool pending)
        {
            Assert.AreEqual(pending, CampaignStartNetworkRules.HasPendingJoin(approvals, poses, deadlines));
            var roster = new[] { new PlayerId(0), new PlayerId(1), new PlayerId(2), new PlayerId(3) };
            Assert.AreEqual(!pending, CampaignStartNetworkRules.CanStart(roster, 4,
                CampaignStartNetworkRules.HasPendingJoin(approvals, poses, deadlines), _ => true));
        }

        [Test] public void FourConcurrentReservationsRejectFifthAndReuseFreedSlot()
        {
            var policy = new AdmissionPolicy();
            for (ulong id = 0; id < 4; id++)
            { Assert.IsTrue(policy.TryReserve(id, true, true, out var slot, out _)); Assert.AreEqual((int)id, slot); }
            Assert.IsFalse(policy.TryReserve(4, true, true, out _, out var reason));
            Assert.AreEqual("RoomFull", reason);
            policy.Release(2);
            Assert.IsTrue(policy.TryReserve(5, true, true, out var reused, out _));
            Assert.AreEqual(2, reused); Assert.AreEqual(4, policy.Count);
        }
        [Test] public void ClosedDiveAndInvalidProtocolDoNotConsumeCapacity()
        {
            var policy = new AdmissionPolicy();
            Assert.IsFalse(policy.TryReserve(1, false, true, out _, out var phase));
            Assert.AreEqual("WrongPhase", phase);
            Assert.IsFalse(policy.TryReserve(2, true, false, out _, out var protocol));
            Assert.AreEqual("ProtocolMismatch", protocol); Assert.AreEqual(0, policy.Count);
        }
        [Test] public void SameConnectionDoesNotReserveTwiceAndNewSessionClearsIds()
        {
            var policy = new AdmissionPolicy();
            policy.TryReserve(0, true, true, out _, out _);
            policy.TryReserve(0, true, true, out _, out _);
            Assert.AreEqual(1, policy.Count);
            policy.Clear(); Assert.AreEqual(0, policy.Count); Assert.AreEqual(-1, policy.SlotOf(0));
            Assert.AreEqual(new PlayerId(0), new PlayerId(0));
        }
        [Test] public void ReconnectReservationRequiresSameCampaignAndSecretAndCannotStealLiveSlot()
        {
            var reservations = new CampaignReconnectReservations();
            reservations.Reset("campaign");
            Assert.IsTrue(reservations.TryRegister(2, 10, out var ticket));
            Assert.IsFalse(reservations.TryRegister(2, 11, out _));
            Assert.IsFalse(reservations.TryRegister(3, 10, out _));
            Assert.IsFalse(reservations.TryBegin("campaign", ticket, 11, 1, out _, out _));
            Assert.IsTrue(reservations.MarkDisconnected(10, 2));
            Assert.IsFalse(reservations.TryBegin("other", ticket, 11, 3, out _, out _));
            Assert.IsFalse(reservations.TryBegin("campaign", "not-a-ticket", 11, 3, out _, out _));
            Assert.IsTrue(reservations.TryBegin("campaign", ticket, 11, 3, out var slot, out var old));
            Assert.AreEqual(2, slot);
            Assert.AreEqual(10UL, old);
            Assert.IsFalse(reservations.TryBegin("campaign", ticket, 12, 4, out _, out _));
            Assert.IsFalse(reservations.TryCommit(2, 12, 4, out _));
            Assert.IsTrue(reservations.TryCommit(2, 11, 4, out var rotated));
            Assert.AreNotEqual(ticket, rotated);
            Assert.IsTrue(reservations.MarkDisconnected(11, 5));
            Assert.IsFalse(reservations.TryBegin("campaign", ticket, 12, 6, out _, out _));
            Assert.IsTrue(reservations.TryBegin("campaign", rotated, 12, 6, out _, out old));
            Assert.AreEqual(11UL, old);
        }

        [Test] public void ReconnectFailedAttemptCanRetryButExpiredSlotCannotBeReclaimed()
        {
            var reservations = new CampaignReconnectReservations();
            reservations.Reset("campaign");
            Assert.IsTrue(reservations.TryRegister(1, 10, out var ticket));
            Assert.IsTrue(reservations.MarkDisconnected(10, 10));
            Assert.IsTrue(reservations.TryBegin("campaign", ticket, 11, 11, out _, out _));
            Assert.IsFalse(reservations.Cancel(1, 12));
            Assert.IsTrue(reservations.Cancel(1, 11));
            Assert.IsTrue(reservations.TryBegin("campaign", ticket, 12, 12, out _, out _));
            Assert.IsFalse(reservations.TryCommit(1, 12, 28, out _));
            Assert.IsTrue(reservations.TryBegin("campaign", ticket, 13, 28, out _, out _));
            Assert.IsTrue(reservations.IsReserved(1, 129));
            Assert.IsFalse(reservations.ReleaseExpired(1, 129));
            Assert.IsFalse(reservations.TryBegin("campaign", ticket, 14, 130, out _, out _));
            Assert.IsTrue(reservations.ReleaseExpired(1, 130));
            Assert.IsTrue(reservations.TryRegister(1, 14, out _));
        }

        [Test] public void ReconnectReservationResetInvalidatesOldCampaignTickets()
        {
            var reservations = new CampaignReconnectReservations();
            reservations.Reset("first");
            Assert.IsTrue(reservations.TryRegister(0, 0, out var oldTicket));
            Assert.IsTrue(reservations.MarkDisconnected(0, 1));
            reservations.Reset("second");
            Assert.IsFalse(reservations.IsReserved(0, 2));
            Assert.IsTrue(reservations.TryRegister(0, 0, out var newTicket));
            Assert.IsTrue(reservations.MarkDisconnected(0, 3));
            Assert.IsFalse(reservations.TryBegin("second", oldTicket, 1, 4, out _, out _));
            Assert.IsTrue(reservations.TryBegin("second", newTicket, 1, 4, out _, out _));
        }

        [Test] public void ReconnectAdmissionProtectsReservedSlotAndCommitsMigrationOnce()
        {
            var gate = new CampaignReconnectAdmission();
            gate.Reset("campaign");
            for (ulong id = 0; id < 4; id++)
                Assert.IsTrue(gate.TryReserveFresh(id, true, true, 0d, out _, out _));
            Assert.IsTrue(gate.TryRegisterConnected(2, out var ticket));
            gate.Disconnect(2, 10d);
            Assert.IsFalse(gate.TryReserveFresh(9, true, true, 11d, out _, out var reason));
            Assert.AreEqual("RoomFull", reason);
            Assert.IsFalse(gate.TryBegin("campaign", ticket, 9, false, false, 11d, out _, out _));
            Assert.IsFalse(gate.TryBegin("campaign", ticket, 9, true, true, 11d, out _, out _));
            Assert.IsTrue(gate.TryBegin("campaign", ticket, 9, true, false, 11d, out var slot, out var previous));
            Assert.AreEqual(2, slot);
            Assert.AreEqual(2UL, previous);
            var calls = 0;
            Assert.IsFalse(gate.TryComplete(9, false, 12d, (old, next) => { calls++; return true; }, out _));
            Assert.AreEqual(0, calls);
            Assert.IsFalse(gate.TryComplete(9, true, 12d, (old, next) => { calls++; return false; }, out _));
            Assert.AreEqual(-1, gate.SlotOf(9));
            Assert.IsTrue(gate.TryBegin("campaign", ticket, 10, true, false, 13d, out slot, out _));
            Assert.IsTrue(gate.TryComplete(10, true, 14d, (old, next) =>
            { calls++; Assert.AreEqual(2UL, old); Assert.AreEqual(10UL, next); return true; }, out var rotated));
            Assert.AreEqual(2, calls);
            Assert.AreEqual(2, gate.SlotOf(10));
            Assert.AreEqual(4, gate.Count);
            Assert.AreNotEqual(ticket, rotated);
            Assert.IsFalse(gate.TryComplete(10, true, 14d, (old, next) => { calls++; return true; }, out _));
            Assert.AreEqual(2, calls);
        }

        [Test] public void ReconnectAdmissionExpiresQuarantineWithoutOpeningReservedSlotEarly()
        {
            var gate = new CampaignReconnectAdmission();
            gate.Reset("campaign");
            for (ulong id = 0; id < 4; id++)
                Assert.IsTrue(gate.TryReserveFresh(id, true, true, 0d, out _, out _));
            Assert.IsTrue(gate.TryRegisterConnected(1, out var ticket));
            gate.Disconnect(1, 10d);
            Assert.IsTrue(gate.TryBegin("campaign", ticket, 9, true, false, 11d, out _, out _));
            CollectionAssert.AreEqual(new[] { 9UL }, gate.Sweep(26d));
            Assert.AreEqual(-1, gate.SlotOf(9));
            Assert.IsFalse(gate.TryReserveFresh(12, true, true, 27d, out _, out _));
            Assert.IsTrue(gate.TryBegin("campaign", ticket, 10, true, false, 28d, out _, out _));
            gate.Disconnect(10, 29d);
            Assert.IsTrue(gate.TryReserveFresh(12, true, true, 130d, out var slot, out _));
            Assert.AreEqual(1, slot);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReconnectExpiryNoticeSurvivesAdmissionChecksUntilTransportSweep(bool retryFirst)
        {
            var gate = new CampaignReconnectAdmission();
            gate.Reset("campaign");
            for (ulong id = 0; id < 4; id++)
                Assert.IsTrue(gate.TryReserveFresh(id, true, true, 0d, out _, out _));
            Assert.IsTrue(gate.TryRegisterConnected(1, out var ticket));
            gate.Disconnect(1, 10d);
            Assert.IsTrue(gate.TryBegin("campaign", ticket, 9, true, false, 11d, out _, out _));

            if (retryFirst)
                Assert.IsTrue(gate.TryBegin("campaign", ticket, 10, true, false, 26d, out _, out _));
            else
                Assert.IsFalse(gate.TryReserveFresh(12, true, true, 26d, out _, out _));

            Assert.AreEqual(-1, gate.SlotOf(9));
            Assert.IsFalse(gate.TryBegin("campaign", ticket, 9, true, false, 26d, out _, out _));
            Assert.IsEmpty(gate.Sweep(double.NaN));
            CollectionAssert.AreEqual(new[] { 9UL }, gate.Sweep(26d));
            Assert.IsEmpty(gate.Sweep(26d));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReconnectRejectedCompletionQueuesDisconnectAndPreservesOriginalTicket(bool expired)
        {
            var gate = new CampaignReconnectAdmission();
            gate.Reset("campaign");
            Assert.IsTrue(gate.TryReserveFresh(1, true, true, 0d, out _, out _));
            Assert.IsTrue(gate.TryRegisterConnected(1, out var ticket));
            gate.Disconnect(1, 10d);
            Assert.IsTrue(gate.TryBegin("campaign", ticket, 9, true, false, 11d, out _, out _));

            var now = expired ? 26d : 12d;
            var calls = 0;
            Assert.IsFalse(gate.TryComplete(9, true, now, (_, __) => { calls++; return false; }, out var rotated));
            Assert.IsNull(rotated);
            Assert.AreEqual(expired ? 0 : 1, calls);
            Assert.AreEqual(-1, gate.SlotOf(9));
            Assert.IsFalse(gate.TryReserveFresh(9, true, true, now, out _, out _));
            Assert.IsFalse(gate.TryBegin("campaign", ticket, 9, true, false, now, out _, out _));
            CollectionAssert.AreEqual(new[] { 9UL }, gate.Sweep(now));
            Assert.IsEmpty(gate.Sweep(now));
            Assert.IsTrue(gate.TryBegin("campaign", ticket, 10, true, false, now + 1d, out _, out _));
            Assert.IsTrue(gate.TryComplete(10, true, now + 2d, (_, __) => true, out var next));
            Assert.AreNotEqual(ticket, next);
        }

        [Test] public void InvalidInputCannotPoisonPositionOrConsumeSequence()
        {
            var buffer = new ServerInputBuffer();
            Assert.IsFalse(buffer.Accept(new PlayerInputFrame { Sequence = 1, Move = new Vector3(float.NaN, 0, 0) }, 1));
            Assert.IsFalse(buffer.Accept(new PlayerInputFrame { Sequence = 1, Yaw = float.PositiveInfinity }, 1));
            Assert.IsTrue(buffer.Accept(new PlayerInputFrame { Sequence = 1, Move = Vector3.one * 50, Yaw = 721 }, 1));
            Assert.That(buffer.Read(1).Move.magnitude, Is.EqualTo(1).Within(0.001));
            Assert.That(buffer.Read(1).Yaw, Is.EqualTo(1).Within(0.001));
        }
        [Test] public void ReorderedDuplicateAndStaleInputDoNotExtendMovement()
        {
            var buffer = new ServerInputBuffer();
            Assert.IsTrue(buffer.Accept(new PlayerInputFrame { Sequence = 5, Move = Vector3.forward }, 1));
            Assert.IsFalse(buffer.Accept(new PlayerInputFrame { Sequence = 4, Move = Vector3.back }, 1.2));
            Assert.IsFalse(buffer.Accept(new PlayerInputFrame { Sequence = 5, Move = Vector3.back }, 1.2));
            Assert.AreEqual(Vector3.forward, buffer.Read(1.2).Move);
            Assert.AreEqual(Vector3.zero, buffer.Read(1.26).Move);
        }
        [Test] public void SequenceWrapAndTeleportInputClearWork()
        {
            var buffer = new ServerInputBuffer();
            Assert.IsTrue(buffer.Accept(new PlayerInputFrame { Sequence = uint.MaxValue }, 0));
            Assert.IsTrue(buffer.Accept(new PlayerInputFrame { Sequence = 0, Move = Vector3.up }, 0));
            buffer.ClearMotion(); Assert.AreEqual(Vector3.zero, buffer.Read(0).Move);
            Assert.IsFalse(buffer.Accept(new PlayerInputFrame { Sequence = uint.MaxValue }, 0));
        }
        [UnityTest] public IEnumerator RotatedWaterVolumeUsesLocalShapeAndUnregisters()
        {
            yield return new EnterPlayMode();
            var water = new GameObject("test-water");
            try
            {
                var box = water.AddComponent<BoxCollider>(); box.size = new Vector3(2, 2, 10);
                water.AddComponent<SwimVolume>();
                water.transform.SetPositionAndRotation(new Vector3(10, 0, 10), Quaternion.Euler(0, 45, 0));
                Assert.IsTrue(SwimVolume.Contains(water.transform.TransformPoint(new Vector3(0, 0, 4))));
                Assert.IsFalse(SwimVolume.Contains(water.transform.TransformPoint(new Vector3(2, 0, 0))));
                water.SetActive(false); Assert.IsFalse(SwimVolume.Contains(water.transform.position));
            }
            finally { Object.DestroyImmediate(water); }
            yield return new ExitPlayMode();
        }
    }
}
