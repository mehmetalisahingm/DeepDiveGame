using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace DeepDive.Network
{
    public sealed class AdmissionPolicy
    {
        public const int MaxPlayers = 4;
        private readonly Dictionary<ulong, int> slots = new Dictionary<ulong, int>();
        public int Count => slots.Count;

        // Reserve during approval, not only after connection: simultaneous joins count too.
        public bool TryReserve(ulong id, bool joinsAllowed, bool protocolMatches, out int slot, out string reason)
        {
            slot = -1;
            reason = "";
            if (!protocolMatches) { reason = "ProtocolMismatch"; return false; }
            if (!joinsAllowed) { reason = "WrongPhase"; return false; }
            if (slots.TryGetValue(id, out slot)) return true;
            if (slots.Count >= MaxPlayers) { reason = "RoomFull"; return false; }
            for (slot = 0; slot < MaxPlayers; slot++)
                if (!slots.ContainsValue(slot)) { slots.Add(id, slot); return true; }
            return false;
        }

        public int SlotOf(ulong id) => slots.TryGetValue(id, out var slot) ? slot : -1;
        public void Release(ulong id) => slots.Remove(id);
        public void Clear() => slots.Clear();
    }

    // P4.11 #363: in-memory reservation ledger for the SAME live host campaign.
    // Not a durable account identity. Never persist tokens, print them, or accept
    // a claimed transport id as proof of identity. Transport and state migration
    // must complete before committing a reservation. Not wired to admission yet.
    public sealed class CampaignReconnectReservations
    {
        public const double ReservationSeconds = 120d;
        public const double AttemptSeconds = 15d;
        private readonly Entry[] entries = new Entry[AdmissionPolicy.MaxPlayers];
        private string campaignId;

        private sealed class Entry
        {
            public ulong OriginalPlayerId;
            public byte[] Secret;
            public bool Disconnected;
            public double Deadline;
            public ulong? PendingConnection;
            public double AttemptDeadline;
        }

        public void Reset(string sessionId)
        {
            campaignId = sessionId;
            Array.Clear(entries, 0, entries.Length);
        }

        public bool TryRegister(int slot, ulong playerId, out string ticket)
        {
            ticket = null;
            if (string.IsNullOrEmpty(campaignId) || !ValidSlot(slot) || entries[slot] != null ||
                ContainsConnection(playerId)) return false;
            var secret = NewSecret();
            entries[slot] = new Entry { OriginalPlayerId = playerId, Secret = secret };
            ticket = Convert.ToBase64String(secret);
            return true;
        }

        public bool MarkDisconnected(ulong playerId, double now)
        {
            if (!ValidTime(now)) return false;
            foreach (var entry in entries)
            {
                if (entry == null || entry.OriginalPlayerId != playerId || entry.Disconnected) continue;
                entry.Disconnected = true;
                entry.Deadline = now + ReservationSeconds;
                return true;
            }
            return false;
        }

        public bool TryBegin(string sessionId, string ticket, ulong newConnection, double now,
            out int slot, out ulong previousPlayerId)
        {
            slot = -1;
            previousPlayerId = 0;
            if (!ValidTime(now) || string.IsNullOrEmpty(campaignId) ||
                !string.Equals(campaignId, sessionId, StringComparison.Ordinal) ||
                string.IsNullOrEmpty(ticket) || ticket.Length != 44 || ContainsConnection(newConnection)) return false;
            byte[] secret;
            try { secret = Convert.FromBase64String(ticket); }
            catch (FormatException) { return false; }
            if (secret.Length != 32) return false;
            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (entry == null || !entry.Disconnected || now >= entry.Deadline ||
                    (entry.PendingConnection.HasValue && now < entry.AttemptDeadline) ||
                    !MatchesSecret(entry.Secret, secret)) continue;
                entry.PendingConnection = newConnection;
                entry.AttemptDeadline = Math.Min(now + AttemptSeconds, entry.Deadline);
                slot = i;
                previousPlayerId = entry.OriginalPlayerId;
                return true;
            }
            return false;
        }

        public bool TryCommit(int slot, ulong newConnection, double now, out string rotatedTicket)
        {
            rotatedTicket = null;
            if (!ValidSlot(slot) || !ValidTime(now)) return false;
            var entry = entries[slot];
            if (entry == null || !entry.Disconnected || entry.PendingConnection != newConnection ||
                now >= entry.Deadline || now >= entry.AttemptDeadline) return false;
            // Call only after the state migration transaction and scene sync succeeded.
            entry.Secret = NewSecret();
            entry.OriginalPlayerId = newConnection;
            entry.Disconnected = false;
            entry.PendingConnection = null;
            rotatedTicket = Convert.ToBase64String(entry.Secret);
            return true;
        }

        public bool Cancel(int slot, ulong newConnection)
        {
            if (!ValidSlot(slot) || entries[slot] == null ||
                entries[slot].PendingConnection != newConnection) return false;
            entries[slot].PendingConnection = null;
            return true;
        }

        public bool IsReserved(int slot, double now)
        {
            if (!ValidSlot(slot) || !ValidTime(now)) return false;
            var entry = entries[slot];
            return entry != null && (!entry.Disconnected || now < entry.Deadline);
        }

        public bool ReleaseExpired(int slot, double now)
        {
            if (!ValidSlot(slot) || !ValidTime(now)) return false;
            var entry = entries[slot];
            if (entry == null || !entry.Disconnected || now < entry.Deadline) return false;
            entries[slot] = null;
            return true;
        }

        private bool ContainsConnection(ulong playerId)
        {
            foreach (var entry in entries)
                if (entry != null && (entry.OriginalPlayerId == playerId || entry.PendingConnection == playerId))
                    return true;
            return false;
        }

        private static bool ValidSlot(int slot) => slot >= 0 && slot < AdmissionPolicy.MaxPlayers;
        private static bool ValidTime(double now) => now >= 0d && !double.IsInfinity(now);
        private static byte[] NewSecret()
        {
            var bytes = new byte[32];
            using (var generator = RandomNumberGenerator.Create()) generator.GetBytes(bytes);
            return bytes;
        }

        private static bool MatchesSecret(byte[] left, byte[] right)
        {
            var difference = 0;
            for (var i = 0; i < 32; i++) difference |= left[i] ^ right[i];
            return difference == 0;
        }
    }
}
