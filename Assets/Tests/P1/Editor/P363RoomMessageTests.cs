using System;
using DeepDive.Core.Contracts;
using DeepDive.Session;
using DeepDive.Session.UI;
using NUnit.Framework;

namespace DeepDive.P1.Tests
{
    // #363: the room panel speaks to the player, not in internal names.
    public sealed class P363RoomMessageTests
    {
        [Test]
        public void EveryConnectionStateAndRefusalHasWords()
        {
            foreach (ConnectionStatus status in Enum.GetValues(typeof(ConnectionStatus)))
                Assert.AreNotEqual(status.ToString(), SessionRoomUI.Readable(status));
            foreach (var code in new[] { "WrongPhase", "RoomFull", "ProtocolMismatch", "ConnectionTimeout", "HostDisconnected", "TransportFailure" })
                StringAssert.Contains(" ", SessionRoomUI.Readable(code), code);
            // #402: what a guest's menu really gets when the host's process is gone.
            Assert.AreEqual(SessionRoomUI.Readable("HostDisconnected"), SessionRoomUI.Readable(
                "[Disconnect Event][Client-1][TransportClientId-4294967296][ProtocolTimeout] Connection closed due to timed out."));
            Assert.IsEmpty(SessionRoomUI.Readable(SessionActionResult.Ok.ToString()));
            Assert.AreEqual("Kampanya icin 3/4 oyuncu.", SessionRoomUI.Readable("Kampanya icin 3/4 oyuncu."));
        }
    }
}
