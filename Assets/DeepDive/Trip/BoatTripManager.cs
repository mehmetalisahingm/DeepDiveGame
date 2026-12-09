using System;
using System.Collections.Generic;
using DeepDive.Core.Contracts;
using UnityEngine;

namespace DeepDive.Trip
{
    // Host-only trip/progression authority for issue #66 (docs/plan/CONTRACTS.md "Sandal tamiri ve
    // yolculuk"). Separate from EconomyManager on purpose - repair is #62's, travel is #66's, and
    // CONTRACTS explicitly keeps BoatTripState apart from SessionState/DiveId. This class owns the
    // state and every transition; Mehmet's seat/boarding and fixed-route movement never write it
    // directly, they call BoatBoarding/BoatRouteProgress (Core.Contracts), which this class binds
    // itself to while it is the host - one trip authority, matching the P3 boat draft's "uc ayri
    // sandal otoritesi kurulmaz".
    //
    // Not yet wired to any real scene object: Utku's dock/anchor anchors and Mehmet's seat/movement
    // do not exist yet as of this commit (#75/#76 have no code). This class is deliberately usable
    // and fully tested without them - board/disembark/sail/arrive/return/dock only need ids and a
    // requestId, not a Transform - so it is ready the moment either seam is bound.
    [DisallowMultipleComponent]
    public sealed class BoatTripManager : MonoBehaviour
    {
        private const byte OpBoard = 1;
        private const byte OpDisembark = 2;
        private const byte OpStartRoute = 3;
        private const byte OpRequestReturn = 4;
        private const byte OpArrival = 5;
        private const byte OpManualDeparture = 6;
        private const byte OpManualAnchor = 7;
        private const byte OpManualReturn = 8;
        private const byte OpManualDock = 9;
        private const byte OpManualHelmSeat = 10;

        public event Action OnTripChanged;

        private readonly Dictionary<string, PlayerId> _seats = new Dictionary<string, PlayerId>();
        private readonly HashSet<PlayerId> _party = new HashSet<PlayerId>();
        private readonly Dictionary<(PlayerId, ulong, byte), TransactionResult> _processed =
            new Dictionary<(PlayerId, ulong, byte), TransactionResult>();

        private string _tripId = "";
        private string _routeId = "";
        private BoatTripPhase _phase = BoatTripPhase.Docked;
        private PlayerId _owner;
        private bool _hasOwner;
        private int _revision;
        private int _tripSequence;

        private Func<BoatRepairStatus> _repairStatus;
        // P4.3-C: which vehicle is the one at sea (the economy's fleet state). Null = the P3 rowboat, as before.
        private Func<string> _activeBoatId;
        private IBoatTripRouteCatalog _routeCatalog;
        private ISessionRoster _roster;
        private Func<string, bool> _outboundWeatherAllowed;
        private Func<PlayerId, bool> _helmDriverActive;
        private Func<BoatTripPhase, bool> _manualTransitionClearance;
        public bool ManualTripsEnabled => _manualTransitionClearance != null;

        // Kept as a thin interface rather than a direct EconomyManager/NetworkSession reference so
        // this class - and its tests - never need either component to exist.
        public interface ISessionRoster
        {
            bool IsConnected(PlayerId player);
        }

        // The one vehicle this trip authority serves right now. "" = no vehicle owned yet (nothing to board).
        public string ActiveBoatId => _activeBoatId != null ? (_activeBoatId() ?? string.Empty) : BoatTripIds.BoatId;

        public BoatTripState State => new BoatTripState(
            ActiveBoatId, _tripId, _routeId, _phase, SnapshotSeats(), SnapshotParty(), _owner, _hasOwner, _revision);

        // Binds here rather than in Awake/OnEnable: plain MonoBehaviours do not receive those Unity
        // lifecycle calls in the Editor outside Play mode (measured directly - AddComponent in an
        // EditMode test left enabled/activeInHierarchy both true but never invoked OnEnable), which
        // is also why EconomyManager leans on a lazily-called EnsureSubscribed() rather than trusting
        // Awake alone. Composition and every test call Configure explicitly, so binding here is the
        // one path that actually runs in both contexts.
        public void Configure(Func<BoatRepairStatus> repairStatus, ISessionRoster roster,
            Func<string> activeBoatId = null, IBoatTripRouteCatalog routeCatalog = null,
            Func<string, bool> outboundWeatherAllowed = null, Func<PlayerId, bool> helmDriverActive = null)
        {
            _repairStatus = repairStatus;
            _roster = roster;
            _activeBoatId = activeBoatId;
            _routeCatalog = routeCatalog;
            _outboundWeatherAllowed = outboundWeatherAllowed;
            _helmDriverActive = helmDriverActive;
            ClearHelmInputHistory();
            BoatBoarding.Bind(TryBoard, TryDisembark);
            BoatRouteProgress.Bind(ReportArrival);
            VehicleSwitchGate.Bind(SwitchBlockedReason);
        }

        // The active vehicle may only be swapped while it is docked and empty (P4.3-C): a moving boat or a seated player
        // would otherwise be left on a vehicle that is no longer the active one.
        private string SwitchBlockedReason() =>
            _phase != BoatTripPhase.Docked ? "TripActive" : _seats.Count > 0 ? "SeatsOccupied" : null;

        // Composition calls this before destroying the host object; tests call it in TearDown. Not
        // OnDestroy, for the same reason binding is not in OnEnable.
        public void Shutdown()
        {
            BoatBoarding.Unbind(TryBoard, TryDisembark);
            BoatRouteProgress.Unbind(ReportArrival);
            VehicleSwitchGate.Unbind(SwitchBlockedReason);
            _outboundWeatherAllowed = null;
            _helmDriverActive = null;
            _manualTransitionClearance = null;
            ClearHelmInputHistory();
        }

        private List<BoatSeatAssignment> SnapshotSeats()
        {
            var list = new List<BoatSeatAssignment>(_seats.Count);
            foreach (var pair in _seats) list.Add(new BoatSeatAssignment(pair.Key, pair.Value));
            return list;
        }

        private List<PlayerId> SnapshotParty() => new List<PlayerId>(_party);

        // ---- Boarding / disembarking --------------------------------------------------------

        // Docked or Anchored only (CONTRACTS point 5/7): a diver who left the boat at anchor must be
        // able to re-board for the trip back, but nobody boards or leaves while the boat is moving.
        private TransactionResult TryBoard(PlayerId player, string boatId, string seatId, ulong requestId)
        {
            var key = (player, requestId, OpBoard);
            if (_processed.TryGetValue(key, out var replayed)) return replayed;

            TransactionResult result;
            if (string.IsNullOrEmpty(ActiveBoatId) || !string.Equals(boatId, ActiveBoatId, StringComparison.Ordinal))
                result = TransactionResult.Reject(requestId, "InvalidTarget", _revision);
            else if (!BoatTripIds.IsSeat(seatId))
                result = TransactionResult.Reject(requestId, "InvalidTarget", _revision);
            else if (_phase != BoatTripPhase.Docked && _phase != BoatTripPhase.Anchored)
                result = TransactionResult.Reject(requestId, "WrongPhase", _revision);
            else if (_seats.ContainsKey(seatId))
                result = TransactionResult.Reject(requestId, "AlreadyProcessed", _revision);
            else if (IsSeated(player))
                result = TransactionResult.Reject(requestId, "AlreadyProcessed", _revision);
            else
            {
                _seats[seatId] = player;
                _party.Add(player);
                if (!_hasOwner) { _owner = player; _hasOwner = true; }
                _revision++;
                result = TransactionResult.Ok(requestId, _revision);
            }

            _processed[key] = result;
            if (result.Accepted) OnTripChanged?.Invoke();
            return result;
        }

        private TransactionResult TryDisembark(PlayerId player, ulong requestId)
        {
            var key = (player, requestId, OpDisembark);
            if (_processed.TryGetValue(key, out var replayed)) return replayed;

            TransactionResult result;
            if (_phase != BoatTripPhase.Docked && _phase != BoatTripPhase.Anchored)
                result = TransactionResult.Reject(requestId, "WrongPhase", _revision);
            else if (!IsSeated(player))
                result = TransactionResult.Reject(requestId, "InvalidState", _revision);
            else
            {
                RemoveFromSeat(player);
                // Anchored: leaving the boat to dive does not leave the trip party (CONTRACTS point
                // 7 - the party is preserved at anchor). Docked: the trip is over for this player.
                if (_phase == BoatTripPhase.Docked) _party.Remove(player);
                ReassignOwnerIfNeeded(player);
                _revision++;
                result = TransactionResult.Ok(requestId, _revision);
            }

            _processed[key] = result;
            if (result.Accepted) OnTripChanged?.Invoke();
            return result;
        }

        private bool IsSeated(PlayerId player)
        {
            foreach (var pair in _seats) if (pair.Value.Equals(player)) return true;
            return false;
        }

        private void RemoveFromSeat(PlayerId player)
        {
            string found = null;
            foreach (var pair in _seats) if (pair.Value.Equals(player)) { found = pair.Key; break; }
            if (found != null) _seats.Remove(found);
        }

        private void ReassignOwnerIfNeeded(PlayerId leaving)
        {
            if (!_hasOwner || !_owner.Equals(leaving)) return;
            foreach (var member in _party)
            {
                if (member.Equals(leaving)) continue;
                if (_roster != null && !_roster.IsConnected(member)) continue;
                _owner = member; _hasOwner = true; return;
            }
            _hasOwner = false; _owner = default;
        }

        // P4.11/#360: the fore-left seat is the single manual helm. The original
        // trip owner can be any first boarder; it is not a steering credential.
        public const string HelmSeatId = BoatTripIds.Seat2;

        public bool TryGetHelmDriver(out PlayerId driver)
        {
            driver = default;
            if (string.IsNullOrEmpty(ActiveBoatId) || _roster == null ||
                !_seats.TryGetValue(HelmSeatId, out var candidate) || !_roster.IsConnected(candidate) ||
                (_helmDriverActive != null && !_helmDriverActive(candidate)))
                return false;
            driver = candidate;
            return true;
        }

        // Host-side input gate for the future manual movement path. No client-provided
        // seat or owner flag is trusted. Anchor release, live player health, packet
        // freshness and navigable water are additional checks at the movement boundary.
        public bool CanAcceptHelmInput(PlayerId player, float throttle, float steering)
        {
            // In manual mode only an active voyage may receive steering input.
            // Preserve legacy route regression behavior while that path remains enabled.
            if (DayLock.IsLocked || _phase == BoatTripPhase.Anchored ||
                (ManualTripsEnabled && _phase != BoatTripPhase.Outbound && _phase != BoatTripPhase.Inbound) ||
                !TryGetHelmDriver(out var driver) || !driver.Equals(player))
                return false;
            if (string.Equals(ActiveBoatId, VehicleIds.Rowboat, StringComparison.Ordinal) &&
                (_repairStatus == null || _repairStatus() != BoatRepairStatus.Repaired))
                return false;
            // Comparisons also reject NaN and both infinities; no clamping malformed input.
            return throttle >= -1f && throttle <= 1f && steering >= -1f && steering <= 1f;
        }

        // Manual input is ephemeral, never saved. A state revision invalidates old
        // commands, including delayed packets from a previous boarding or voyage.
        public const double HelmInputTimeoutSeconds = 0.5;
        private bool _helmHasSequence, _helmInputAvailable;
        private int _helmRevision;
        private PlayerId _helmDriver;
        private string _helmBoatId;
        private ulong _helmSequence;
        private double _helmReceivedAt;
        private float _helmThrottle, _helmSteering;

        public bool TrySubmitHelmInput(PlayerId player, int revision, ulong sequence,
            float throttle, float steering, double hostNow)
        {
            if (revision != _revision || sequence == 0 || !ValidHelmClock(hostNow) ||
                !CanAcceptHelmInput(player, throttle, steering))
                return false;

            var sameContext = _helmHasSequence && _helmRevision == revision &&
                _helmDriver.Equals(player) && string.Equals(_helmBoatId, ActiveBoatId, StringComparison.Ordinal);
            if (sameContext && (sequence <= _helmSequence || hostNow < _helmReceivedAt))
                return false;

            _helmHasSequence = _helmInputAvailable = true;
            _helmRevision = revision;
            _helmDriver = player;
            _helmBoatId = ActiveBoatId;
            _helmSequence = sequence;
            _helmReceivedAt = hostNow;
            _helmThrottle = throttle;
            _helmSteering = steering;
            return true;
        }

        // Consumers must re-read on every host movement tick. No valid sample means
        // neutral controls, not the last held throttle. The replay watermark survives expiry.
        public bool TryReadHelmInput(double hostNow, out float throttle, out float steering)
        {
            throttle = steering = 0f;
            if (!_helmInputAvailable || !ValidHelmClock(hostNow) ||
                _helmRevision != _revision ||
                !string.Equals(_helmBoatId, ActiveBoatId, StringComparison.Ordinal) ||
                hostNow < _helmReceivedAt || hostNow - _helmReceivedAt >= HelmInputTimeoutSeconds ||
                !CanAcceptHelmInput(_helmDriver, _helmThrottle, _helmSteering))
            {
                _helmInputAvailable = false;
                return false;
            }

            throttle = _helmThrottle;
            steering = _helmSteering;
            return true;
        }

        private static bool ValidHelmClock(double value) =>
            value >= 0d && !double.IsInfinity(value);

        private void ClearHelmInputHistory()
        {
            _helmHasSequence = _helmInputAvailable = false;
            _helmBoatId = null;
            _helmSequence = 0;
        }

        // Opt-in only when the single physical mover can confirm safe departure,
        // stopped anchoring and real berth arrival. Never trust a client pose.
        public bool EnableManualTrips(Func<BoatTripPhase, bool> transitionClearance)
        {
            if (transitionClearance == null || ManualTripsEnabled ||
                _phase != BoatTripPhase.Docked || _seats.Count != 0)
                return false;
            _manualTransitionClearance = transitionClearance;
            ClearHelmInputHistory();
            return true;
        }

        public TransactionResult TryClaimManualHelm(PlayerId player, ulong requestId)
        {
            if (!ManualTripsEnabled || requestId == 0)
                return TransactionResult.Reject(requestId, "InvalidState", _revision);
            var key = (player, requestId, OpManualHelmSeat);
            if (_processed.TryGetValue(key, out var replayed)) return replayed;
            TransactionResult result;
            if (DayLock.IsLocked || _roster == null || !_roster.IsConnected(player) ||
                (_helmDriverActive != null && !_helmDriverActive(player)) ||
                !IsSeated(player) || _seats.ContainsKey(HelmSeatId))
                result = TransactionResult.Reject(requestId, "InvalidState", _revision);
            else if ((_phase == BoatTripPhase.Outbound || _phase == BoatTripPhase.Inbound) &&
                     !_manualTransitionClearance(BoatTripPhase.Inbound))
                result = TransactionResult.Reject(requestId, "UnsafeBoatPose", _revision);
            else
            {
                RemoveFromSeat(player);
                _seats[HelmSeatId] = player;
                _helmInputAvailable = false;
                _revision++;
                result = TransactionResult.Ok(requestId, _revision);
            }
            _processed[key] = result;
            if (result.Accepted) OnTripChanged?.Invoke();
            return result;
        }

        public TransactionResult TryManualDeparture(PlayerId player, ulong requestId) =>
            TryManualTransition(player, requestId, OpManualDeparture, BoatTripPhase.Outbound);

        public TransactionResult TryManualAnchor(PlayerId player, ulong requestId) =>
            TryManualTransition(player, requestId, OpManualAnchor, BoatTripPhase.Anchored);

        public TransactionResult TryManualReturn(PlayerId player, ulong requestId) =>
            TryManualTransition(player, requestId, OpManualReturn, BoatTripPhase.Inbound);

        public TransactionResult TryManualDock(PlayerId player, ulong requestId) =>
            TryManualTransition(player, requestId, OpManualDock, BoatTripPhase.Docked);

        private TransactionResult TryManualTransition(PlayerId player, ulong requestId, byte operation,
            BoatTripPhase target)
        {
            if (!ManualTripsEnabled || requestId == 0)
                return TransactionResult.Reject(requestId, "InvalidState", _revision);
            var key = (player, requestId, operation);
            if (_processed.TryGetValue(key, out var replayed)) return replayed;
            if (DayLock.IsLocked) return TransactionResult.Reject(requestId, "DayClosing", _revision);

            var allowed = target == BoatTripPhase.Outbound ? _phase == BoatTripPhase.Docked :
                target == BoatTripPhase.Anchored ? _phase == BoatTripPhase.Outbound || _phase == BoatTripPhase.Inbound :
                target == BoatTripPhase.Inbound ? _phase == BoatTripPhase.Anchored || _phase == BoatTripPhase.Outbound :
                _phase == BoatTripPhase.Inbound;
            TransactionResult result;
            if (!allowed)
                result = TransactionResult.Reject(requestId, "WrongPhase", _revision);
            else if (!TryGetHelmDriver(out var driver) || !driver.Equals(player))
                result = TransactionResult.Reject(requestId, "InvalidState", _revision);
            else if (target == BoatTripPhase.Outbound &&
                (string.Equals(ActiveBoatId, VehicleIds.Rowboat, StringComparison.Ordinal) &&
                    (_repairStatus == null || _repairStatus() != BoatRepairStatus.Repaired)))
                result = TransactionResult.Reject(requestId, "BoatNotRepaired", _revision);
            else if (target == BoatTripPhase.Outbound && _outboundWeatherAllowed != null &&
                !_outboundWeatherAllowed(BoatTripIds.NearRouteId))
                result = TransactionResult.Reject(requestId, "WeatherRestricted", _revision);
            else if (target == BoatTripPhase.Inbound && !AllPartyAboard())
                result = TransactionResult.Reject(requestId, "DiversOutside", _revision);
            else if (!_manualTransitionClearance(target))
                result = TransactionResult.Reject(requestId, "UnsafeBoatPose", _revision);
            else
            {
                if (target == BoatTripPhase.Outbound)
                {
                    _tripSequence++;
                    _tripId = $"{ActiveBoatId}-trip-{_tripSequence}";
                    // A manual voyage has no selected fixed waypoint route.
                    _routeId = "";
                }
                if (target == BoatTripPhase.Docked)
                {
                    _tripId = "";
                    _routeId = "";
                }
                _phase = target;
                _revision++;
                _helmInputAvailable = false;
                result = TransactionResult.Ok(requestId, _revision);
            }
            _processed[key] = result;
            if (result.Accepted) OnTripChanged?.Invoke();
            return result;
        }

        private bool AllPartyAboard()
        {
            foreach (var member in _party)
                if (!IsSeated(member)) return false;
            return true;
        }

        // ---- Route: only the trip owner starts or calls for return -------------------------

        public TransactionResult TryStartRoute(PlayerId player, string routeId, ulong requestId)
        {
            if (ManualTripsEnabled) return TransactionResult.Reject(requestId, "ManualHelmOnly", _revision);
            var key = (player, requestId, OpStartRoute);
            if (_processed.TryGetValue(key, out var replayed)) return replayed;
            // A departure is new travel: refused while the day is closing (P4.1), not cached.
            if (DayLock.IsLocked) return TransactionResult.Reject(requestId, "DayClosing", _revision);

            TransactionResult result;
            if (_phase != BoatTripPhase.Docked)
                result = TransactionResult.Reject(requestId, "WrongPhase", _revision);
            else if (!TryResolveRoute(routeId, out var route))
                result = TransactionResult.Reject(requestId, "InvalidTarget", _revision);
            else if (_seats.Count == 0)
                // Checked before ownership: with nobody aboard there is no meaningful owner to
                // compare the caller against, and "no passengers" is the more useful answer anyway.
                result = TransactionResult.Reject(requestId, "NoPassengers", _revision);
            else if (!_hasOwner || !_owner.Equals(player))
                result = TransactionResult.Reject(requestId, "InvalidState", _revision);
            else if (string.IsNullOrEmpty(ActiveBoatId) ||
                     (string.Equals(ActiveBoatId, VehicleIds.Rowboat, StringComparison.Ordinal) && _repairStatus != null && _repairStatus() != BoatRepairStatus.Repaired))
                // The rowboat needs its repair; a bought boat is owned only after the rowboat was, so it needs nothing more.
                result = TransactionResult.Reject(requestId, "BoatNotRepaired", _revision);
            else if (route.RequiredVehicleClass == VehicleClass.None ||
                     (byte)VehicleCatalog.ClassOf(ActiveBoatId) < (byte)route.RequiredVehicleClass)
                result = TransactionResult.Reject(requestId, "RequirementMissing", _revision);
            else if (_outboundWeatherAllowed != null && !_outboundWeatherAllowed(route.RouteId))
                // Only new departure. Inbound/return can never be denied by weather.
                result = TransactionResult.Reject(requestId, "WeatherRestricted", _revision);
            else
            {
                _tripSequence++;
                _tripId = $"{ActiveBoatId}-trip-{_tripSequence}";
                _routeId = route.RouteId;
                _phase = BoatTripPhase.Outbound;
                _revision++;
                result = TransactionResult.Ok(requestId, _revision);
            }

            _processed[key] = result;
            if (result.Accepted) OnTripChanged?.Invoke();
            return result;
        }

        private bool TryResolveRoute(string routeId, out DiveRouteDefinition route)
        {
            if (_routeCatalog != null) return _routeCatalog.TryGetDefinition(routeId, out route);

            // Legacy P3 tests/embedders that have not composed World yet keep their one near route.
            // P4 reef/deep are never duplicated here: once a catalog is supplied, World is canonical.
            if (string.Equals(routeId, BoatTripIds.NearRouteId, StringComparison.Ordinal))
            {
                route = new DiveRouteDefinition(BoatTripIds.NearRouteId, string.Empty, string.Empty, 0f, 0f,
                    VehicleClass.Rowboat);
                return true;
            }

            route = default;
            return false;
        }

        public TransactionResult TryRequestReturn(PlayerId player, ulong requestId)
        {
            if (ManualTripsEnabled) return TransactionResult.Reject(requestId, "ManualHelmOnly", _revision);
            var key = (player, requestId, OpRequestReturn);
            if (_processed.TryGetValue(key, out var replayed)) return replayed;

            TransactionResult result;
            if (!_hasOwner || !_owner.Equals(player))
                result = TransactionResult.Reject(requestId, "InvalidState", _revision);
            else if (_phase != BoatTripPhase.Anchored)
                result = TransactionResult.Reject(requestId, "WrongPhase", _revision);
            else
            {
                _phase = BoatTripPhase.Inbound;
                _revision++;
                result = TransactionResult.Ok(requestId, _revision);
            }

            _processed[key] = result;
            if (result.Accepted) OnTripChanged?.Invoke();
            return result;
        }

        // Called through BoatRouteProgress by Mehmet's host-authoritative movement once it physically
        // reaches the anchor (Outbound -> Anchored) or the dock (Inbound -> Docked). This class does
        // not second-guess the arrival itself - that would be a second movement authority - only
        // whether it is valid for the phase the trip is actually in.
        private TransactionResult ReportArrival(string boatId, BoatTripPhase reachedPhase, ulong requestId)
        {
            if (ManualTripsEnabled) return TransactionResult.Reject(requestId, "ManualHelmOnly", _revision);
            // Movement authority reports, not a player action - keyed on the boat, not a PlayerId, so
            // a default PlayerId(0) here never collides with a real player's own idempotency keys
            // because the op byte is unique to this method.
            var key = (default(PlayerId), requestId, OpArrival);
            if (_processed.TryGetValue(key, out var replayed)) return replayed;

            TransactionResult result;
            if (string.IsNullOrEmpty(ActiveBoatId) || !string.Equals(boatId, ActiveBoatId, StringComparison.Ordinal))
                result = TransactionResult.Reject(requestId, "InvalidTarget", _revision);
            else if (reachedPhase == BoatTripPhase.Anchored && _phase == BoatTripPhase.Outbound)
            {
                _phase = BoatTripPhase.Anchored;
                _revision++;
                result = TransactionResult.Ok(requestId, _revision);
            }
            else if (reachedPhase == BoatTripPhase.Docked && _phase == BoatTripPhase.Inbound)
            {
                _phase = BoatTripPhase.Docked;
                _tripId = "";
                _revision++;
                result = TransactionResult.Ok(requestId, _revision);
            }
            else result = TransactionResult.Reject(requestId, "WrongPhase", _revision);

            _processed[key] = result;
            if (result.Accepted) OnTripChanged?.Invoke();
            return result;
        }

        // ---- Disconnects and the empty boat --------------------------------------------------

        // CONTRACTS point 6/7: ownership passes to a living passenger on disconnect, never blocks the
        // rest of the party. Call from Composition's roster-changed handler (host only).
        public void HandlePlayerDisconnected(PlayerId player)
        {
            if (!_party.Contains(player) && !IsSeated(player)) return;
            RemoveFromSeat(player);
            _party.Remove(player);
            ReassignOwnerIfNeeded(player);
            _revision++;
            OnTripChanged?.Invoke();
        }

        // CONTRACTS point 8: an empty boat recalls itself once no active trip diver remains, and a
        // repeated call never creates a second boat. "Empty" here means nobody is seated AND nobody
        // is still out at anchor as a live party member with the trip open - i.e. the whole party has
        // disconnected or disembarked with nobody left to sail it back. Host calls this on a tick;
        // it is a no-op except in that exact situation.
        public bool TryAutoRecallIfEmpty()
        {
            if (ManualTripsEnabled) return false;
            if (_phase != BoatTripPhase.Anchored) return false;
            if (_party.Count > 0) return false;
            _phase = BoatTripPhase.Inbound;
            _revision++;
            OnTripChanged?.Invoke();
            return true;
        }

        // ---- Save/load --------------------------------------------------------------------

        // CONTRACTS: "Yeniden acilista hareket halindeki seferi restore etme... sandal iskelede,
        // koltuklar bostur." Trip state is intentionally never serialized (EconomySaveData already
        // covers the one thing that DOES persist - repair progress, i.e. whether the near route is
        // unlocked at all) - so a fresh instance, or an explicit reset on load, is already correct by
        // construction. This method exists so the load path has something explicit to call rather
        // than relying on "a new scene never had passengers".
        public void ResetToDocked()
        {
            _seats.Clear();
            _party.Clear();
            _tripId = "";
            _routeId = "";
            _phase = BoatTripPhase.Docked;
            _hasOwner = false;
            _owner = default;
            _revision++;
            OnTripChanged?.Invoke();
        }
    }
}
