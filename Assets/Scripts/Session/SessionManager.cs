using System;
using System.Collections.Generic;
using DeepDive.Core.Contracts;
using UnityEngine;

namespace DeepDive.Session
{
    // Owns room roster and phase transitions (docs/plan/CONTRACTS.md: "Oturum asamalari | Mert |
    // Hazirlik/dalis/donus/sonuc durumu, hazir oyuncular ve gecis kosullari; gercek yuklemeyi
    // Mehmet'in ag servisi yurutur"). This class is the authority for the state it holds; it does
    // not decide connection admission (max 4 players etc. is Mehmet's P1-A, "Ag baglantisi").
    //
    // A null bridge is for isolated state-machine tests only. The game always assigns one.
    public class SessionManager : MonoBehaviour
    {
        public ISessionNetworkBridge Bridge;

        public event Action<SessionState> OnSessionStateChanged;
        public event Action<IReadOnlyDictionary<PlayerId, bool>> OnRosterChanged;

        public const int CampaignPartySize = 4;
        private SessionState _state;
        public int InitialRequiredPlayers { get; private set; } = 1;
        public bool CampaignStarted { get; private set; }
        public int RequiredPlayers => CampaignStarted ? 1 : InitialRequiredPlayers;
        public bool AllReady
        {
            get
            {
                if (_ready.Count < RequiredPlayers) return false;
                foreach (var ready in _ready.Values) if (!ready) return false;
                return true;
            }
        }
        private readonly Dictionary<PlayerId, bool> _ready = new Dictionary<PlayerId, bool>();
        private readonly HashSet<PlayerId> _disconnectedCrew = new HashSet<PlayerId>();

        public SessionState State => _state;
        public IReadOnlyDictionary<PlayerId, bool> Roster => _ready;

        public void Initialize(string sessionId, string regionId, int initialRequiredPlayers = 1)
        {
            InitialRequiredPlayers = Mathf.Clamp(initialRequiredPlayers, 1, CampaignPartySize);
            CampaignStarted = false;
            _state = SessionState.CreateLobby(sessionId, regionId);
            _ready.Clear();
            _disconnectedCrew.Clear();
            RaiseStateChanged();
            RaiseRosterChanged();
        }

        public SessionActionResult Join(PlayerId player)
        {
            if (Bridge != null && !Bridge.IsAuthority) return SessionActionResult.NotHost;
            if (_ready.ContainsKey(player))
                return SessionActionResult.AlreadyProcessed;

            if (_state.Phase != SessionPhase.Lobby) return SessionActionResult.WrongPhase;
            if (_ready.Count >= CampaignPartySize) return SessionActionResult.RoomFull;

            _disconnectedCrew.Remove(player);
            _ready[player] = false;
            RaiseRosterChanged();
            return SessionActionResult.Ok;
        }

        public SessionActionResult Leave(PlayerId player)
        {
            if (Bridge != null && !Bridge.IsAuthority) return SessionActionResult.NotHost;
            if (!_ready.Remove(player))
                return SessionActionResult.PlayerInactive;

            if (CampaignStarted) _disconnectedCrew.Add(player);
            RaiseRosterChanged();
            return SessionActionResult.Ok;
        }

        // Host-side roster primitive for the authenticated reconnect coordinator.
        // A disconnected roster entry is NOT proof of identity: the caller must
        // first validate the campaign ticket, exact seat and other state authorities.
        // Never expose this method as a client command or a normal Join fallback.
        public bool CanRestoreDisconnectedCrewMember(string campaignId, PlayerId previous, PlayerId replacement) =>
            (Bridge == null || Bridge.IsAuthority) && CampaignStarted &&
            !string.IsNullOrEmpty(campaignId) &&
            string.Equals(campaignId, _state.SessionId, StringComparison.Ordinal) &&
            !previous.Equals(replacement) && _disconnectedCrew.Contains(previous) &&
            !_disconnectedCrew.Contains(replacement) &&
            !_ready.ContainsKey(previous) && !_ready.ContainsKey(replacement) &&
            _ready.Count < CampaignPartySize;

        // Call on the host main thread after preflighting all other migration
        // authorities. Preserve campaign, phase and revision. In a lobby the
        // returning player must explicitly ready again, not inherit a stale vote.
        public bool TryRestoreDisconnectedCrewMember(string campaignId, PlayerId previous, PlayerId replacement)
        {
            if (!CanRestoreDisconnectedCrewMember(campaignId, previous, replacement)) return false;
            _ready.Add(replacement, false);
            _disconnectedCrew.Remove(previous);
            RaiseRosterChanged();
            return true;
        }

        public SessionActionResult SetReady(PlayerId player, bool ready)
        {
            if (Bridge != null && !Bridge.IsAuthority) return SessionActionResult.NotHost;
            if (_state.Phase != SessionPhase.Lobby)
                return SessionActionResult.WrongPhase;
            if (!_ready.ContainsKey(player))
                return SessionActionResult.PlayerInactive;

            _ready[player] = ready;
            RaiseRosterChanged();
            return SessionActionResult.Ok;
        }

        // First product campaign start requires a complete crew. Later daily
        // lobby transitions do not re-create the campaign or strand remaining crew.
        public SessionActionResult BeginPrep()
        {
            if (Bridge != null && !Bridge.IsAuthority) return SessionActionResult.NotHost;
            if (_state.Phase != SessionPhase.Lobby)
                return SessionActionResult.WrongPhase;
            if (_ready.Count < RequiredPlayers)
                return RequiredPlayers > 1 ? SessionActionResult.CrewIncomplete : SessionActionResult.PlayerInactive;
            if (!AllReady) return SessionActionResult.PlayerInactive;

            var next = _state;
            next.Phase = SessionPhase.Prep;
            var result = Advance(next);
            if (result == SessionActionResult.Ok)
            {
                CampaignStarted = true;
                RaiseRosterChanged();
            }
            return result;
        }

        // Prep -> Dive.
        public SessionActionResult BeginDive(string diveId)
        {
            if (_state.Phase != SessionPhase.Prep)
                return SessionActionResult.WrongPhase;

            var next = _state;
            next.Phase = SessionPhase.Dive;
            next.DiveId = diveId;
            return Advance(next);
        }

        // Dive -> Return.
        public SessionActionResult BeginReturn()
        {
            if (_state.Phase != SessionPhase.Dive)
                return SessionActionResult.WrongPhase;

            var next = _state;
            next.Phase = SessionPhase.Return;
            return Advance(next);
        }

        // Return -> Lobby. Clears DiveId and resets ready flags for the next round.
        public SessionActionResult CompleteReturn()
        {
            if (_state.Phase != SessionPhase.Return)
                return SessionActionResult.WrongPhase;

            var next = _state;
            next.Phase = SessionPhase.Lobby;
            next.DiveId = string.Empty;
            var result = Advance(next);
            if (result != SessionActionResult.Ok) return result;
            foreach (var player in new List<PlayerId>(_ready.Keys))
                _ready[player] = false;

            RaiseRosterChanged();
            return SessionActionResult.Ok;
        }

        // Applies a state received from the network authority (non-host clients). Does not
        // request a scene load back through the bridge; the authority already did that.
        public void ApplyRemoteState(SessionState remoteState)
        {
            if (remoteState.Revision < _state.Revision)
                return;

            _state = remoteState;
            OnSessionStateChanged?.Invoke(_state);
        }

        public void ApplyRemoteSnapshot(SessionState state, IReadOnlyDictionary<PlayerId, bool> roster,
            int initialRequiredPlayers = 1, bool campaignStarted = false)
        {
            if (Bridge != null && Bridge.IsAuthority) return;
            if (state.Revision < _state.Revision || roster.Count > CampaignPartySize ||
                initialRequiredPlayers < 1 || initialRequiredPlayers > CampaignPartySize) return;
            InitialRequiredPlayers = initialRequiredPlayers;
            CampaignStarted = campaignStarted;
            _ready.Clear();
            foreach (var pair in roster) _ready.Add(pair.Key, pair.Value);
            ApplyRemoteState(state);
            RaiseRosterChanged();
        }

        private SessionActionResult Advance(SessionState next)
        {
            if (Bridge != null && !Bridge.IsAuthority) return SessionActionResult.NotHost;
            next.Revision++;
            if (Bridge != null && !Bridge.RequestSceneLoad(next)) return SessionActionResult.SceneLoadFailed;
            _state = next;
            RaiseStateChanged();
            return SessionActionResult.Ok;
        }

        private void RaiseStateChanged() => OnSessionStateChanged?.Invoke(_state);
        private void RaiseRosterChanged() => OnRosterChanged?.Invoke(_ready);
    }
}
