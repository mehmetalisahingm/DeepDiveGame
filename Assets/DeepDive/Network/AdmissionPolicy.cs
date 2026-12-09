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
        public bool TryReserve(ulong id, bool joinsAllowed, bool protocolMatches, out int slot, out string reason,
            Func<int, bool> reservedForReconnect = null)
        {
            slot = -1;
            reason = "";
            if (!protocolMatches) { reason = "ProtocolMismatch"; return false; }
            if (!joinsAllowed) { reason = "WrongPhase"; return false; }
            if (slots.TryGetValue(id, out slot)) return true;
            if (slots.Count >= MaxPlayers) { reason = "RoomFull"; return false; }
            for (slot = 0; slot < MaxPlayers; slot++)
                if (!slots.ContainsValue(slot) && (reservedForReconnect == null || !reservedForReconnect(slot)))
                { slots.Add(id, slot); return true; }
            slot = -1;
            reason = "RoomFull";
            return false;
        }

        // Only the authenticated reconnect coordinator may request an exact slot.
        internal bool TryReserveExact(ulong id, int slot)
        {
            if (slot < 0 || slot >= MaxPlayers || slots.ContainsKey(id) || slots.ContainsValue(slot)) return false;
            slots.Add(id, slot);
            return true;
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

        public bool TryCommit(int slot, ulong newConnection, double now, out string rotatedTicket) =>
            TryCommit(slot, newConnection, now, (_, __) => true, out rotatedTicket);

        // A failed migration must leave the previous credential and reservation
        // usable. Prepare the rotated secret before invoking the state transaction.
        internal bool TryCommit(int slot, ulong newConnection, double now,
            Func<ulong, ulong, bool> migrate, out string rotatedTicket)
        {
            rotatedTicket = null;
            if (!ValidSlot(slot) || !ValidTime(now) || migrate == null) return false;
            var entry = entries[slot];
            if (entry == null || !entry.Disconnected || entry.PendingConnection != newConnection ||
                now >= entry.Deadline || now >= entry.AttemptDeadline) return false;
            var nextSecret = NewSecret();
            var nextTicket = Convert.ToBase64String(nextSecret);
            if (!migrate(entry.OriginalPlayerId, newConnection)) return false;
            entry.Secret = nextSecret;
            entry.OriginalPlayerId = newConnection;
            entry.Disconnected = false;
            entry.PendingConnection = null;
            rotatedTicket = nextTicket;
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

        internal bool IsPending(int slot, ulong newConnection, double now)
        {
            if (!ValidSlot(slot) || !ValidTime(now)) return false;
            var entry = entries[slot];
            return entry != null && entry.Disconnected && entry.PendingConnection == newConnection &&
                now < entry.Deadline && now < entry.AttemptDeadline;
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

    // Host-side admission transaction. The transport must authenticate credentials
    // through a protected channel and quarantine reconnecting objects until scene
    // sync and ALL state authorities are ready. No raw-ticket NGO message here.
    public sealed class CampaignReconnectAdmission
    {
        private readonly AdmissionPolicy admission = new AdmissionPolicy();
        private readonly CampaignReconnectReservations reservations = new CampaignReconnectReservations();
        private readonly Dictionary<ulong, int> attempts = new Dictionary<ulong, int>();
        private readonly List<ulong> expired = new List<ulong>();
        private readonly List<ulong> pendingDisconnects = new List<ulong>();

        public int Count => admission.Count;
        public int SlotOf(ulong id) => admission.SlotOf(id);

        public void Reset(string campaignId)
        {
            attempts.Clear(); expired.Clear(); pendingDisconnects.Clear(); admission.Clear(); reservations.Reset(campaignId);
        }

        public bool TryReserveFresh(ulong id, bool joinsAllowed, bool protocolMatches, double now,
            out int slot, out string reason)
        {
            slot = -1; reason = "InvalidState";
            if (!ValidTime(now)) return false;
            CollectExpired(now);
            if (attempts.ContainsKey(id) || pendingDisconnects.Contains(id)) return false;
            return admission.TryReserve(id, joinsAllowed, protocolMatches, out slot, out reason,
                candidate => reservations.IsReserved(candidate, now));
        }

        public bool TryRegisterConnected(ulong id, out string ticket)
        {
            ticket = null;
            if (attempts.ContainsKey(id)) return false;
            return reservations.TryRegister(admission.SlotOf(id), id, out ticket);
        }

        public void Disconnect(ulong id, double now)
        {
            if (attempts.TryGetValue(id, out var slot))
            {
                reservations.Cancel(slot, id);
                attempts.Remove(id);
            }
            else reservations.MarkDisconnected(id, now);
            admission.Release(id);
        }

        public bool TryBegin(string campaignId, string authenticatedTicket, ulong id,
            bool protocolMatches, bool sceneLoading, double now, out int slot, out ulong previous)
        {
            slot = -1; previous = 0;
            if (!ValidTime(now) || !protocolMatches || sceneLoading) return false;
            CollectExpired(now);
            if (pendingDisconnects.Contains(id) || admission.SlotOf(id) >= 0 ||
                !reservations.TryBegin(campaignId, authenticatedTicket, id, now, out var reserved, out var original))
                return false;
            if (!admission.TryReserveExact(id, reserved))
            {
                reservations.Cancel(reserved, id);
                return false;
            }
            attempts.Add(id, reserved);
            slot = reserved; previous = original;
            return true;
        }

        public bool TryComplete(ulong id, bool sceneSynchronized, double now,
            Func<ulong, ulong, bool> migrate, out string rotatedTicket)
        {
            rotatedTicket = null;
            if (!ValidTime(now)) return false;
            // A late completion must not consume an expired quarantine silently.
            CollectExpired(now);
            if (!sceneSynchronized || migrate == null ||
                !attempts.TryGetValue(id, out var slot) || admission.SlotOf(id) != slot) return false;
            var committed = false;
            try
            {
                committed = reservations.TryCommit(slot, id, now, migrate, out rotatedTicket);
                return committed;
            }
            finally
            {
                attempts.Remove(id);
                if (!committed)
                {
                    reservations.Cancel(slot, id);
                    admission.Release(id);
                    QueueDisconnect(id);
                }
            }
        }

        // Return expired or rejected quarantine IDs so a transport adapter can disconnect
        // their actual connections before publishing any player object.
        public IReadOnlyList<ulong> Sweep(double now)
        {
            if (!ValidTime(now)) return new ulong[0];
            CollectExpired(now);
            var notices = pendingDisconnects.ToArray();
            pendingDisconnects.Clear();
            return notices;
        }

        // Admission methods also collect expirations, but only the explicit
        // transport sweep consumes the disconnect notices. An expired ID must
        // not be admitted again before its quarantine notice is drained.
        private void CollectExpired(double now)
        {
            expired.Clear();
            foreach (var pair in attempts)
                if (!reservations.IsPending(pair.Value, pair.Key, now)) expired.Add(pair.Key);
            foreach (var id in expired)
            {
                Disconnect(id, now);
                QueueDisconnect(id);
            }
            for (var slot = 0; slot < AdmissionPolicy.MaxPlayers; slot++)
                reservations.ReleaseExpired(slot, now);
        }

        private void QueueDisconnect(ulong id)
        {
            if (!pendingDisconnects.Contains(id)) pendingDisconnects.Add(id);
        }

        private static bool ValidTime(double now) => now >= 0d && !double.IsInfinity(now);
    }
}
