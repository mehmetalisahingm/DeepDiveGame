using System.Collections.Generic;
using DeepDive.Core.Contracts;
using DeepDive.Session;
using DeepDive.Composition;
using Unity.Collections;
using Unity.Netcode;
using NUnit.Framework;
using UnityEngine;

namespace DeepDive.P1.Tests
{
    public class SessionIntegrationTests
    {
        private sealed class Bridge : ISessionNetworkBridge
        {
            public bool IsAuthority { get; set; } = true;
            public bool Accept = true;
            public bool RequestSceneLoad(SessionState state) => Accept;
        }
        private GameObject root;
        private SessionManager session;
        private Bridge bridge;
        [SetUp] public void SetUp()
        {
            root = new GameObject("session-test"); session = root.AddComponent<SessionManager>();
            bridge = new Bridge(); session.Bridge = bridge;
            session.Initialize("room", "DiveTestArea"); session.Join(new PlayerId(0));
        }
        [TearDown] public void TearDown() => Object.DestroyImmediate(root);

        [Test] public void ProductCampaignRequiresFourRealReadyPlayersOnlyForInitialStart()
        {
            session.Initialize("product", "DiveTestArea", SessionManager.CampaignPartySize);
            for (ulong id = 0; id < 3; id++)
            {
                session.Join(new PlayerId(id));
                session.SetReady(new PlayerId(id), true);
            }
            Assert.AreEqual(SessionActionResult.CrewIncomplete, session.BeginPrep());
            Assert.IsFalse(session.CampaignStarted);
            Assert.AreEqual(0, session.State.Revision);
            session.Join(new PlayerId(3));
            Assert.AreEqual(SessionActionResult.PlayerInactive, session.BeginPrep());
            session.SetReady(new PlayerId(3), true);
            bridge.Accept = false;
            Assert.AreEqual(SessionActionResult.SceneLoadFailed, session.BeginPrep());
            Assert.IsFalse(session.CampaignStarted);
            bridge.Accept = true;
            Assert.AreEqual(SessionActionResult.Ok, session.BeginPrep());
            Assert.IsTrue(session.CampaignStarted);
            Assert.AreEqual(SessionActionResult.WrongPhase, session.BeginPrep());
            session.BeginDive("dive"); session.BeginReturn(); session.CompleteReturn();
            session.Leave(new PlayerId(3));
            for (ulong id = 0; id < 3; id++) session.SetReady(new PlayerId(id), true);
            Assert.AreEqual(SessionActionResult.Ok, session.BeginPrep());
        }

        [Test] public void ProductLobbyPolicyAndRemoteRosterUseSameRequirement()
        {
            Assert.AreEqual(4, SessionNetworkAdapter.ResolveInitialPartySize(new string[0], false));
            Assert.AreEqual(1, SessionNetworkAdapter.ResolveInitialPartySize(new string[0], true));
            Assert.AreEqual(1, SessionNetworkAdapter.ResolveInitialPartySize(new[] { "-p411-dev-lobby" }, false));
            Assert.AreEqual(1, SessionNetworkAdapter.ResolveInitialPartySize(new[] { "-p46-day-role", "host", "-p1-report", "report.json" }, false));
            Assert.AreEqual(4, SessionNetworkAdapter.ResolveInitialPartySize(new[] { "-p46-day-role", "host" }, false));
            bridge.IsAuthority = false;
            session.ApplyRemoteSnapshot(SessionState.CreateLobby("product", "DiveTestArea"),
                new Dictionary<PlayerId, bool> { [new PlayerId(0)] = true }, 4, false);
            Assert.IsFalse(session.AllReady);
            Assert.AreEqual(4, session.RequiredPlayers);
        }

        [Test] public void CommandDecodesAfterTransportHeaderAndRejectsTruncatedPayload()
        {
            using var writer = new FastBufferWriter(64, Allocator.Temp);
            writer.WriteValueSafe(123UL);
            writer.WriteValueSafe(7U); writer.WriteValueSafe((byte)1);
            writer.WriteValueSafe(true); writer.WriteValueSafe(3);
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            reader.ReadValueSafe(out ulong _);
            Assert.IsTrue(SessionCommand.TryRead(reader, out var sequence, out var kind, out var ready, out var revision));
            Assert.AreEqual(7U, sequence); Assert.AreEqual(1, kind);
            Assert.IsTrue(ready); Assert.AreEqual(3, revision);
            reader.Seek(9);
            Assert.IsFalse(SessionCommand.TryRead(reader, out _, out _, out _, out _));
        }

        [Test] public void WorldScenePersistsAcrossTheWholeDailySessionIncludingLobby()
        {
            Assert.AreEqual(SessionNetworkAdapter.DiveScene,
                SessionNetworkAdapter.SceneForPhase(SessionPhase.Lobby));
            Assert.AreEqual(SessionNetworkAdapter.DiveScene,
                SessionNetworkAdapter.SceneForPhase(SessionPhase.Prep));
            Assert.AreEqual(SessionNetworkAdapter.DiveScene,
                SessionNetworkAdapter.SceneForPhase(SessionPhase.Dive));
            Assert.AreEqual(SessionNetworkAdapter.DiveScene,
                SessionNetworkAdapter.SceneForPhase(SessionPhase.Return));
        }

        [Test] public void SceneLoadRejectionDoesNotConsumePhaseOrRevision()
        {
            session.SetReady(new PlayerId(0), true);
            bridge.Accept = false;
            Assert.AreEqual(SessionActionResult.SceneLoadFailed, session.BeginPrep());
            Assert.AreEqual(SessionPhase.Lobby, session.State.Phase);
            Assert.AreEqual(0, session.State.Revision);
            bridge.Accept = true;
            Assert.AreEqual(SessionActionResult.Ok, session.BeginPrep());
            bridge.Accept = false;
            Assert.AreEqual(SessionActionResult.SceneLoadFailed, session.BeginDive("dive"));
            Assert.AreEqual(SessionPhase.Prep, session.State.Phase);
            Assert.AreEqual("", session.State.DiveId);
        }
        [Test] public void EveryPlayerMustBeReadyAndReturnResetsEveryone()
        {
            session.Join(new PlayerId(1)); session.SetReady(new PlayerId(0), true);
            Assert.AreEqual(SessionActionResult.PlayerInactive, session.BeginPrep());
            session.SetReady(new PlayerId(1), true);
            Assert.AreEqual(SessionActionResult.Ok, session.BeginPrep());
            Assert.AreEqual(SessionActionResult.Ok, session.BeginDive("one"));
            Assert.AreEqual(SessionActionResult.WrongPhase, session.Join(new PlayerId(2)));
            session.BeginReturn(); session.CompleteReturn();
            Assert.AreEqual(SessionPhase.Lobby, session.State.Phase);
            Assert.IsFalse(session.Roster[new PlayerId(0)]);
            Assert.IsFalse(session.Roster[new PlayerId(1)]);
            Assert.AreEqual("", session.State.DiveId);
            Assert.AreEqual(4, session.State.Revision);
        }
        [Test] public void ClientCannotMutateAuthoritativeState()
        {
            session.SetReady(new PlayerId(0), true); bridge.IsAuthority = false;
            Assert.AreEqual(SessionActionResult.NotHost, session.BeginPrep());
            Assert.AreEqual(SessionActionResult.NotHost, session.SetReady(new PlayerId(0), false));
            Assert.AreEqual(SessionActionResult.NotHost, session.Leave(new PlayerId(0)));
            Assert.AreEqual(SessionActionResult.NotHost, session.Join(new PlayerId(1)));
            Assert.AreEqual(0, session.State.Revision);
        }
        [Test] public void AuthenticatedCrewRestoreKeepsLiveDiveAndRejectsDuplicateOrForeignCampaign()
        {
            var original = new PlayerId(1);
            var replacement = new PlayerId(9);
            session.Join(original);
            session.SetReady(new PlayerId(0), true);
            session.SetReady(original, true);
            Assert.AreEqual(SessionActionResult.Ok, session.BeginPrep());
            Assert.AreEqual(SessionActionResult.Ok, session.BeginDive("dive"));
            Assert.AreEqual(SessionActionResult.Ok, session.Leave(original));
            var state = session.State;
            Assert.AreEqual(SessionActionResult.WrongPhase, session.Join(replacement));
            Assert.IsFalse(session.TryRestoreDisconnectedCrewMember("other", original, replacement));
            Assert.IsFalse(session.TryRestoreDisconnectedCrewMember("room", original, new PlayerId(0)));
            Assert.IsFalse(session.TryRestoreDisconnectedCrewMember("room", new PlayerId(7), replacement));
            Assert.IsFalse(session.TryRestoreDisconnectedCrewMember("room", original, original));
            bridge.IsAuthority = false;
            Assert.IsFalse(session.TryRestoreDisconnectedCrewMember("room", original, replacement));
            bridge.IsAuthority = true;
            Assert.IsTrue(session.CanRestoreDisconnectedCrewMember("room", original, replacement));
            var changes = 0;
            session.OnRosterChanged += _ => changes++;
            Assert.IsTrue(session.TryRestoreDisconnectedCrewMember("room", original, replacement));
            Assert.IsFalse(session.Roster.ContainsKey(original));
            Assert.IsFalse(session.Roster[replacement]);
            Assert.AreEqual(state.Revision, session.State.Revision);
            Assert.AreEqual(state.Phase, session.State.Phase);
            Assert.AreEqual(state.DiveId, session.State.DiveId);
            Assert.AreEqual(state.SessionId, session.State.SessionId);
            Assert.IsTrue(session.CampaignStarted);
            Assert.IsFalse(session.TryRestoreDisconnectedCrewMember("room", original, new PlayerId(10)));
            Assert.AreEqual(1, changes);
        }

        [Test] public void CrewRestoreRequiresStartedCampaignAndCannotOverfillOrCrossReset()
        {
            var original = new PlayerId(1);
            var replacement = new PlayerId(9);
            session.Join(original);
            session.Leave(original);
            Assert.IsFalse(session.TryRestoreDisconnectedCrewMember("room", original, replacement));
            session.Join(original);
            session.SetReady(new PlayerId(0), true);
            session.SetReady(original, true);
            session.BeginPrep(); session.BeginDive("dive"); session.BeginReturn(); session.CompleteReturn();
            session.Leave(original);
            for (ulong id = 2; id <= 4; id++) session.Join(new PlayerId(id));
            Assert.AreEqual(4, session.Roster.Count);
            Assert.IsFalse(session.TryRestoreDisconnectedCrewMember("room", original, replacement));
            session.Leave(new PlayerId(4));
            Assert.IsTrue(session.TryRestoreDisconnectedCrewMember("room", original, replacement));
            Assert.IsFalse(session.Roster[replacement]);
            Assert.IsFalse(session.AllReady);
            session.Leave(replacement);
            session.Initialize("new-room", "DiveTestArea");
            session.Join(new PlayerId(0));
            session.SetReady(new PlayerId(0), true);
            session.BeginPrep();
            Assert.IsFalse(session.TryRestoreDisconnectedCrewMember("new-room", replacement, new PlayerId(10)));
        }

        [Test] public void RemoteRosterReplacesDisconnectedPlayersAndRejectsOldRevision()
        {
            bridge.IsAuthority = false;
            var state = SessionState.CreateLobby("room", "DiveTestArea"); state.Revision = 4;
            session.ApplyRemoteSnapshot(state, new Dictionary<PlayerId, bool> { [new PlayerId(1)] = true });
            Assert.IsFalse(session.Roster.ContainsKey(new PlayerId(0)));
            Assert.IsTrue(session.Roster[new PlayerId(1)]);
            state.Revision = 3;
            session.ApplyRemoteSnapshot(state, new Dictionary<PlayerId, bool>());
            Assert.AreEqual(1, session.Roster.Count);
        }
    }
}
