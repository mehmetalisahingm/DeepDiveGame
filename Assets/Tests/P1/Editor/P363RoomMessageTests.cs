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
            Assert.IsEmpty(SessionRoomUI.Readable(SessionActionResult.Ok.ToString()));
            Assert.AreEqual("Kampanya icin 3/4 oyuncu.", SessionRoomUI.Readable("Kampanya icin 3/4 oyuncu."));
        }
    }
}
