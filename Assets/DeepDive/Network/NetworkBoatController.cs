using System;
using System.Collections.Generic;
using DeepDive.Core.Contracts;
using Unity.Netcode;
using UnityEngine;

namespace DeepDive.Network
{
    public interface IBoatRoutePathSource
    {
        bool TryGetRoute(string routeId, List<Vector3> points, out float outboundSeconds, out float inboundSeconds);
    }

    public interface IBoatApprovedWorldPositionSource
    {
        bool TryGetBoatWorldPosition(string boatId, out Vector3 position);
        bool TryGetPlayerWorldPosition(PlayerId player, out Vector3 position);
    }

    public static class BoatApprovedPositions
    {
        public static IBoatApprovedWorldPositionSource Source { get; private set; }

        public static void Bind(IBoatApprovedWorldPositionSource source) => Source = source;

        public static void Unbind(IBoatApprovedWorldPositionSource source)
        {
            if (ReferenceEquals(Source, source)) Source = null;
        }
    }

    public static class BoatRouteMath
    {
        public static float PathLength(IReadOnlyList<Vector3> points)
        {
            if (points == null || points.Count < 2) return 0f;
            var total = 0f;
            for (var i = 1; i < points.Count; i++) total += Vector3.Distance(points[i - 1], points[i]);
            return total;
        }

        public static float ResolveLegSpeed(IReadOnlyList<Vector3> points, float nominalSeconds, float fallbackSpeed = 4f)
        {
            var length = PathLength(points);
            if (length <= 0.001f || nominalSeconds <= 0.01f) return Mathf.Max(0.1f, fallbackSpeed);
            return Mathf.Max(0.1f, length / nominalSeconds);
        }
    }

    // Manual helm pose integration is shared by the host mover and EditMode tests.
    // The world callback must validate the whole oriented hull, not only its centre.
    public static class BoatManualMotion
    {
        public static bool TryGetProfile(BoatHullKind kind, out float forwardSpeed,
            out float reverseSpeed, out float acceleration, out float turnRate)
        {
            switch (kind)
            {
                case BoatHullKind.Rowboat: forwardSpeed = 2.5f; reverseSpeed = 1.25f; acceleration = 1.8f; turnRate = 75f; return true;
                case BoatHullKind.Motorboat: forwardSpeed = 5f; reverseSpeed = 2f; acceleration = 2.5f; turnRate = 60f; return true;
                case BoatHullKind.ResearchVessel: forwardSpeed = 6f; reverseSpeed = 2f; acceleration = 1.5f; turnRate = 40f; return true;
                default: forwardSpeed = reverseSpeed = acceleration = turnRate = 0f; return false;
            }
        }

        // If the input lease is invalid or the water check fails, fail closed: keep
        // the last approved pose and clear velocity immediately. Neutral throttle
        // with a valid input lease instead brakes smoothly.
        public static bool TryStep(BoatHullKind hull, Vector3 position, float yaw, float speed,
            bool inputValid, float throttle, float steering, float deltaTime,
            Func<BoatHullKind, Vector3, float, bool> canOccupy,
            out Vector3 nextPosition, out float nextYaw, out float nextSpeed)
        {
            nextPosition = position;
            nextYaw = yaw;
            nextSpeed = 0f;
            if (!inputValid || canOccupy == null ||
                !TryGetProfile(hull, out var forward, out var reverse, out var acceleration, out var turnRate) ||
                !Finite(position.x) || !Finite(position.y) || !Finite(position.z) ||
                !Finite(yaw) || !Finite(speed) || !Finite(deltaTime) || deltaTime <= 0f || deltaTime > .1f ||
                !(throttle >= -1f && throttle <= 1f && steering >= -1f && steering <= 1f))
                return false;

            var target = throttle >= 0f ? throttle * forward : throttle * reverse;
            var velocity = Mathf.MoveTowards(Mathf.Clamp(speed, -reverse, forward), target, acceleration * deltaTime);
            var yawDelta = steering * turnRate * deltaTime *
                Mathf.Clamp01(Mathf.Abs(velocity) / .5f) * Mathf.Sign(velocity);
            // Check intermediate poses as well as the destination. A narrow blocked
            // interval must not be skipped just because the end point is in water.
            var travel = velocity * deltaTime;
            var samples = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(travel) / .05f, Mathf.Abs(yawDelta) / 1f)));
            var previous = position;
            for (var i = 1; i <= samples; i++)
            {
                var angle = yaw + yawDelta * (i - .5f) / samples;
                var candidate = previous + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * (travel / samples);
                if (!canOccupy(hull, candidate, Mathf.Repeat(yaw + yawDelta * i / samples, 360f)))
                    return false;
                previous = candidate;
            }

            nextPosition = previous;
            nextYaw = Mathf.Repeat(yaw + yawDelta, 360f);
            nextSpeed = velocity;
            return true;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    public static class BoatSeatLayoutRules
    {
        public static readonly IReadOnlyList<string> SeatIds = new[]
        {
            BoatTripIds.Seat0, BoatTripIds.Seat1, BoatTripIds.Seat2, BoatTripIds.Seat3
        };

        // P3 compatibility snapshot. Runtime P4 placement uses BoatHullSeatRules so larger hulls
        // keep these same stable ids while scaling their physical footprint.
        public static readonly IReadOnlyList<Vector3> LocalSeatOffsets = new[]
        {
            new Vector3(-0.55f, 0.35f, -0.9f),
            new Vector3( 0.55f, 0.35f, -0.9f),
            new Vector3(-0.55f, 0.35f,  0.8f),
            new Vector3( 0.55f, 0.35f,  0.8f)
        };

        public static bool IsValid()
        {
            if (SeatIds.Count != 4 || LocalSeatOffsets.Count != 4) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < SeatIds.Count; i++)
                if (!BoatTripIds.IsSeat(SeatIds[i]) || !seen.Add(SeatIds[i])) return false;
            return seen.Count == 4;
        }

        // Hull proximity must not depend on which seats are occupied: two aft passengers
        // cannot prevent the next divers on the same dock from using the free fore seats.
        public static int ResolveBoardingSeat(Vector3 player, IReadOnlyList<Vector3> seats,
            IReadOnlyList<bool> occupied, float range, Vector3? dockAccess = null)
        {
            if (seats == null || occupied == null || seats.Count != occupied.Count || range <= 0f) return -1;
            var nearHull = dockAccess.HasValue && Vector3.Distance(player, dockAccess.Value) <= range;
            var best = -1;
            var bestDistance = float.PositiveInfinity;
            for (var i = 0; i < seats.Count; i++)
            {
                var distance = Vector3.Distance(player, seats[i]);
                if (!dockAccess.HasValue) nearHull |= distance <= range;
                if (occupied[i] || distance >= bestDistance) continue;
                best = i;
                bestDistance = distance;
            }
            return nearHull ? best : -1;
        }
    }

    // Host-only physical authority for whichever progression vehicle Mert selects. The GameObject
    // itself is not a second NetworkObject; its approved pose is mirrored through the existing trip
    // sync while seated NetworkPlayers keep their server-authoritative NetworkTransform.
    [DisallowMultipleComponent]
    public sealed class NetworkBoatController : MonoBehaviour, IBoatApprovedWorldPositionSource
    {
        // P3 compatibility constants for the repaired rowboat.
        public const float HullWidth = 2.4f;
        public const float HullLength = 5f;

        [SerializeField, Min(0.25f)] private float boardingRange = 2.75f;
        [SerializeField, Min(0.1f)] private float fallbackMoveSpeed = 4f;
        [SerializeField, Min(1f)] private float turnDegreesPerSecond = 120f;
        [SerializeField, Min(0.02f)] private float waypointTolerance = 0.2f;

        private readonly Dictionary<PlayerId, string> boundSeats = new Dictionary<PlayerId, string>();
        private readonly List<Vector3> path = new List<Vector3>();
        private NetworkManager networkManager;
        private IBoatRoutePathSource routeSource;
        private BoatTripState state;
        private int appliedRevision = int.MinValue;
        private int waypointIndex;
        private bool routeActive;
        private bool arrivalPending;
        private ulong arrivalRequestId;
        private float nextArrivalRetry;
        private BoatTripPhase arrivalPhase;
        private float legSpeed;
        private float outboundSeconds = 8f;
        private float inboundSeconds = 8f;
        private string activeBoatId = BoatTripIds.BoatId;
        private string dockRouteId = BoatTripIds.NearRouteId;
        private BoatHullKind hullKind = BoatHullKind.Rowboat;
        private float manualSpeed;
        private ManualHelmReader manualHelmReader;
        private Func<BoatHullKind, Vector3, float, bool> manualWaterCheck;

        public delegate bool ManualHelmReader(double hostNow, out float throttle, out float steering);

        public string BoatId => activeBoatId;
        public BoatHullKind HullKind => hullKind;
        public BoatTripState AppliedState => state;
        public float CurrentLegSpeed => manualHelmReader != null ? Mathf.Abs(manualSpeed) : legSpeed;
        public Vector3 ActualPlanarVelocity { get; private set; }
        public bool IsHostAuthority => networkManager != null && networkManager.IsServer;

        // Opt-in only after a real world validator and the manual trip lifecycle
        // are supplied by Composition. Existing route tests retain their mover.
        public bool ConfigureManualHelm(ManualHelmReader reader,
            Func<BoatHullKind, Vector3, float, bool> waterCheck)
        {
            if (!IsHostAuthority || state.Phase != BoatTripPhase.Docked ||
                boundSeats.Count != 0 || reader == null || waterCheck == null)
                return false;
            manualHelmReader = reader;
            manualWaterCheck = waterCheck;
            manualSpeed = 0f;
            routeActive = arrivalPending = false;
            path.Clear();
            return true;
        }

        public bool TryGetDockPose(out Vector3 position, out float yaw)
        {
            position = default;
            yaw = 0f;
            if (!IsHostAuthority || routeSource == null) return false;
            var points = new List<Vector3>();
            if (!routeSource.TryGetRoute(dockRouteId, points, out _, out _) || points.Count < 2) return false;
            ApplyDockOffset(points);
            var forward = Vector3.ProjectOnPlane(points[1] - points[0], Vector3.up);
            if (forward.sqrMagnitude <= .0001f) return false;
            position = points[0];
            yaw = Quaternion.LookRotation(forward.normalized, Vector3.up).eulerAngles.y;
            return true;
        }

        public bool IsStoppedForManualAction => manualHelmReader != null && Mathf.Abs(manualSpeed) <= .05f;

        public static bool IsWithinManualBerth(Vector3 position, float yaw, Vector3 berth, float berthYaw)
        {
            return Vector3.Distance(position, berth) <= .25f &&
                   Mathf.Abs(Mathf.DeltaAngle(yaw, berthYaw)) <= 10f;
        }

        public void Initialize(NetworkManager manager, IBoatRoutePathSource source)
        {
            networkManager = manager;
            routeSource = source;
            BoatApprovedPositions.Bind(this);
            SnapToDockRouteStart();
        }

        // Physical/network configuration seam only. Mert decides whether a switch is owned/valid
        // and which stable boatId is active. If a valid switch arrives here, old seats and movement
        // are normalized first so no player can remain attached to the previous hull.
        public bool ConfigureActiveVehicle(string boatId, BoatHullKind nextHullKind, string nextDockRouteId)
        {
            if (!IsHostAuthority || string.IsNullOrWhiteSpace(boatId) || string.IsNullOrWhiteSpace(nextDockRouteId) ||
                !BoatHullSeatRules.TryGetDimensions(nextHullKind, out _))
                return false;

            var changed = !string.Equals(activeBoatId, boatId, StringComparison.Ordinal) || hullKind != nextHullKind ||
                          !string.Equals(dockRouteId, nextDockRouteId, StringComparison.Ordinal);
            if (!changed) return true;

            ReleaseAllPlayers();
            manualSpeed = 0f;
            ActualPlanarVelocity = Vector3.zero;
            routeActive = false;
            arrivalPending = false;
            path.Clear();
            state = default;
            appliedRevision = int.MinValue;
            activeBoatId = boatId;
            hullKind = nextHullKind;
            dockRouteId = nextDockRouteId;
            SnapToDockRouteStart();
            return true;
        }

        public void Shutdown()
        {
            ReleaseAllPlayers();
            BoatApprovedPositions.Unbind(this);
            manualSpeed = 0f;
            ActualPlanarVelocity = Vector3.zero;
            manualHelmReader = null;
            manualWaterCheck = null;
            routeActive = false;
            arrivalPending = false;
            path.Clear();
            networkManager = null;
            routeSource = null;
        }

        public void SetRoutePathSource(IBoatRoutePathSource source)
        {
            routeSource = source;
            if (!IsHostAuthority) return;
            if (IsMovingPhase(state.Phase)) BeginRouteIfReady(true);
            else if (state.Phase == BoatTripPhase.Docked) SnapToDockRouteStart();
        }

        public void ApplyTripState(BoatTripState next)
        {
            if (!IsHostAuthority || !string.Equals(next.BoatId, activeBoatId, StringComparison.Ordinal)) return;
            if (next.Revision == appliedRevision) return;

            var previousPhase = state.Phase;
            if (previousPhase != next.Phase)
            {
                manualSpeed = 0f;
                ActualPlanarVelocity = Vector3.zero;
            }
            state = next;
            appliedRevision = next.Revision;
            SyncSeatBindings(next);

            if (IsMovingPhase(next.Phase) && next.Phase != previousPhase)
                BeginRouteIfReady(true);
            else if (!IsMovingPhase(next.Phase))
            {
                routeActive = false;
                arrivalPending = false;
                path.Clear();
                if (next.Phase == BoatTripPhase.Docked) SnapToDockRouteStart();
            }
        }

        public TransactionResult TryBoardNearest(PlayerId player, ulong requestId)
        {
            if (!IsHostAuthority || requestId == 0)
                return TransactionResult.Reject(requestId, "InvalidState", state.Revision);
            if (state.Phase != BoatTripPhase.Docked && state.Phase != BoatTripPhase.Anchored)
                return TransactionResult.Reject(requestId, "WrongPhase", state.Revision);
            if (!TryGetPlayer(player, out var networkPlayer))
                return TransactionResult.Reject(requestId, "InvalidTarget", state.Revision);
            if (networkPlayer.RepairHandsBusy) return TransactionResult.Reject(requestId, "HandsBusy", state.Revision);

            var positions = new Vector3[BoatSeatLayoutRules.SeatIds.Count];
            var occupied = new bool[positions.Length];
            for (var i = 0; i < BoatSeatLayoutRules.SeatIds.Count; i++)
            {
                var seatId = BoatSeatLayoutRules.SeatIds[i];
                if (!BoatHullSeatRules.TryResolveLocalOffset(hullKind, seatId, out var localOffset))
                    return TransactionResult.Reject(requestId, "InvalidTarget", state.Revision);
                positions[i] = transform.TransformPoint(localOffset);
                occupied[i] = IsSeatOccupied(seatId);
            }
            Vector3? dockAccess = null;
            if (manualHelmReader != null && state.Phase == BoatTripPhase.Docked &&
                BoatHullSeatRules.TryGetDimensions(hullKind, out var dimensions))
                dockAccess = transform.TransformPoint(DockAccess(dimensions));
            var bestIndex = BoatSeatLayoutRules.ResolveBoardingSeat(networkPlayer.transform.position,
                positions, occupied, boardingRange, dockAccess);
            if (bestIndex < 0) return TransactionResult.Reject(requestId, "OutOfRange", state.Revision);
            return BoatBoarding.TryBoard(player, activeBoatId, BoatSeatLayoutRules.SeatIds[bestIndex], requestId);
        }

        public TransactionResult TryDisembark(PlayerId player, ulong requestId)
        {
            if (!IsHostAuthority || requestId == 0)
                return TransactionResult.Reject(requestId, "InvalidState", state.Revision);
            return BoatBoarding.TryDisembark(player, requestId);
        }

        private void FixedUpdate()
        {
            if (!IsHostAuthority) return;
            var before = transform.position;

            if (manualHelmReader != null)
            {
                if (IsMovingPhase(state.Phase)) AdvanceManualHelm(Time.fixedDeltaTime);
                else manualSpeed = 0f;
                SampleActualVelocity(before, Time.fixedDeltaTime);
                KeepSeatedPlayersAttached();
                return; // Never fall back to the automatic mover in manual mode.
            }

            if (IsMovingPhase(state.Phase) && !routeActive && !arrivalPending)
                BeginRouteIfReady(false);

            if (routeActive) AdvanceRoute(Time.fixedDeltaTime);
            else if (arrivalPending && Time.unscaledTime >= nextArrivalRetry) ReportArrival();

            SampleActualVelocity(before, Time.fixedDeltaTime);
            KeepSeatedPlayersAttached();
        }

        private void SampleActualVelocity(Vector3 before, float dt)
        {
            ActualPlanarVelocity = IsMovingPhase(state.Phase) && dt > 0f
                ? Vector3.ProjectOnPlane(transform.position - before, Vector3.up) / dt
                : Vector3.zero;
        }

        private void LateUpdate()
        {
            if (IsHostAuthority) KeepSeatedPlayersAttached();
        }

        private void AdvanceManualHelm(float deltaTime)
        {
            var inputValid = manualHelmReader(Time.realtimeSinceStartupAsDouble, out var throttle, out var steering);
            if (BoatManualMotion.TryStep(hullKind, transform.position, transform.eulerAngles.y, manualSpeed,
                inputValid, throttle, steering, deltaTime, manualWaterCheck,
                out var position, out var yaw, out var velocity))
                transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            manualSpeed = velocity;
        }

        private void BeginRouteIfReady(bool force)
        {
            if (manualHelmReader != null) return;
            if (!IsHostAuthority || !IsMovingPhase(state.Phase) || routeSource == null || string.IsNullOrEmpty(state.RouteId)) return;
            if (!force && (routeActive || arrivalPending)) return;

            path.Clear();
            if (!routeSource.TryGetRoute(state.RouteId, path, out outboundSeconds, out inboundSeconds) || path.Count < 2)
            {
                path.Clear();
                return;
            }

            ApplyDockOffset(path);
            if (state.Phase == BoatTripPhase.Inbound) path.Reverse();
            var duration = state.Phase == BoatTripPhase.Outbound ? outboundSeconds : inboundSeconds;
            legSpeed = BoatRouteMath.ResolveLegSpeed(path, duration, fallbackMoveSpeed);

            waypointIndex = 0;
            while (waypointIndex < path.Count - 1 && Vector3.Distance(transform.position, path[waypointIndex]) <= waypointTolerance)
                waypointIndex++;

            arrivalPhase = state.Phase == BoatTripPhase.Outbound ? BoatTripPhase.Anchored : BoatTripPhase.Docked;
            routeActive = true;
            arrivalPending = false;
        }

        private void AdvanceRoute(float deltaTime)
        {
            if (waypointIndex >= path.Count)
            {
                ArmArrival();
                return;
            }

            var target = path[waypointIndex];
            var delta = target - transform.position;
            var maxStep = legSpeed * Mathf.Max(0f, deltaTime);
            if (delta.sqrMagnitude <= maxStep * maxStep)
            {
                transform.position = target;
                waypointIndex++;
                if (waypointIndex >= path.Count) ArmArrival();
                return;
            }

            transform.position = Vector3.MoveTowards(transform.position, target, maxStep);
            var planar = Vector3.ProjectOnPlane(delta, Vector3.up);
            if (planar.sqrMagnitude > 0.0001f)
            {
                var desired = Quaternion.LookRotation(planar.normalized, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation, desired, Mathf.Max(0f, turnDegreesPerSecond) * Mathf.Max(0f, deltaTime));
            }
        }

        private void ArmArrival()
        {
            routeActive = false;
            arrivalPending = true;
            arrivalRequestId = arrivalRequestId == 0 ? 1UL : arrivalRequestId + 1UL;
            nextArrivalRetry = 0f;
            ReportArrival();
        }

        private void ReportArrival()
        {
            if (!arrivalPending) return;
            var result = BoatRouteProgress.ReportArrival(activeBoatId, arrivalPhase, arrivalRequestId);
            if (result.Accepted)
            {
                arrivalPending = false;
                return;
            }
            nextArrivalRetry = Time.unscaledTime + 0.25f;
        }

        private void SnapToDockRouteStart()
        {
            if (!IsHostAuthority || routeSource == null || string.IsNullOrWhiteSpace(dockRouteId)) return;
            var scratch = new List<Vector3>();
            if (!routeSource.TryGetRoute(dockRouteId, scratch, out outboundSeconds, out inboundSeconds) || scratch.Count == 0)
                return;
            ApplyDockOffset(scratch);
            transform.position = scratch[0];
            if (scratch.Count > 1)
            {
                var forward = Vector3.ProjectOnPlane(scratch[1] - scratch[0], Vector3.up);
                if (forward.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            }
        }

        private void ApplyDockOffset(List<Vector3> points)
        {
            if (points == null || points.Count < 2) return;
            var offset = BoatHullSeatRules.DockOffsetMeters(hullKind);
            if (offset <= 0f) return;
            var forward = Vector3.ProjectOnPlane(points[1] - points[0], Vector3.up);
            if (forward.sqrMagnitude <= 0.0001f) return;
            points[0] += forward.normalized * offset;
        }

        private void SyncSeatBindings(BoatTripState next)
        {
            var desired = new Dictionary<PlayerId, string>();
            if (next.Seats != null)
            {
                for (var i = 0; i < next.Seats.Count; i++)
                    if (BoatTripIds.IsSeat(next.Seats[i].SeatId))
                        desired[next.Seats[i].Player] = next.Seats[i].SeatId;
            }

            var released = new List<PlayerId>();
            foreach (var pair in boundSeats)
                if (!desired.ContainsKey(pair.Key)) released.Add(pair.Key);
            for (var i = 0; i < released.Count; i++) ReleasePlayer(released[i]);

            foreach (var pair in desired)
            {
                boundSeats[pair.Key] = pair.Value;
                if (TryGetPlayer(pair.Key, out var player)) player.SetSeatedServer(true);
            }

            KeepSeatedPlayersAttached();
        }

        private void KeepSeatedPlayersAttached()
        {
            foreach (var pair in boundSeats)
            {
                if (!TryGetPlayer(pair.Key, out var player) ||
                    !BoatHullSeatRules.TryResolveLocalOffset(hullKind, pair.Value, out var localOffset))
                    continue;
                var worldPosition = transform.TransformPoint(localOffset);
                player.Teleport(new Pose(worldPosition, transform.rotation));
            }
        }

        private void ReleasePlayer(PlayerId playerId)
        {
            if (!boundSeats.Remove(playerId, out var seatId)) return;
            if (!TryGetPlayer(playerId, out var player)) return;
            player.SetSeatedServer(false);

            BoatHullSeatRules.TryGetDimensions(hullKind, out var dimensions);
            var localExit = state.Phase == BoatTripPhase.Docked
                ? DockAccess(dimensions)
                // Step off just outside the hull, not a hull-width fraction away from its centre.
                // On the research vessel the old 0.85 * width offset put the diver beyond the
                // 2.75 m boarding radius, making a legitimate anchor re-board impossible.
                : new Vector3(dimensions.Width * 0.5f + 0.55f, 0f, dimensions.Length * 0.1f);
            if (manualHelmReader != null && state.Phase == BoatTripPhase.Docked &&
                BoatHullSeatRules.TryResolveLocalOffset(hullKind, seatId, out var seat))
            {
                localExit.x = Mathf.Sign(seat.x) * .48f;
                if (seat.z > 0f) localExit.z -= .85f;
            }
            var exitPosition = transform.TransformPoint(localExit);
            player.Teleport(new Pose(exitPosition, transform.rotation));
        }

        private static Vector3 DockAccess(BoatHullDimensions hull) =>
            new Vector3(0f, Mathf.Max(.4f, hull.SeatHeight), -Mathf.Max(3.3f, hull.Length * .66f));

        private void ReleaseAllPlayers()
        {
            var players = new List<PlayerId>(boundSeats.Keys);
            for (var i = 0; i < players.Count; i++) ReleasePlayer(players[i]);
            boundSeats.Clear();
        }

        private bool TryGetPlayer(PlayerId playerId, out NetworkPlayer player)
        {
            player = null;
            if (networkManager == null || !networkManager.ConnectedClients.TryGetValue(playerId.Value, out var client) || client.PlayerObject == null)
                return false;
            player = client.PlayerObject.GetComponent<NetworkPlayer>();
            return player != null;
        }

        private bool IsSeatOccupied(string seatId)
        {
            if (state.Seats == null) return false;
            for (var i = 0; i < state.Seats.Count; i++)
                if (string.Equals(state.Seats[i].SeatId, seatId, StringComparison.Ordinal)) return true;
            return false;
        }

        public bool TryGetBoatWorldPosition(string boatId, out Vector3 position)
        {
            if (IsHostAuthority && string.Equals(boatId, activeBoatId, StringComparison.Ordinal))
            {
                position = transform.position;
                return true;
            }
            position = default;
            return false;
        }

        public bool TryGetPlayerWorldPosition(PlayerId player, out Vector3 position)
        {
            if (IsHostAuthority && IsPartyMember(player) && TryGetPlayer(player, out var networkPlayer))
            {
                position = networkPlayer.transform.position;
                return true;
            }
            position = default;
            return false;
        }

        private bool IsPartyMember(PlayerId player)
        {
            if (state.Party == null) return false;
            for (var i = 0; i < state.Party.Count; i++)
                if (state.Party[i].Equals(player)) return true;
            return false;
        }

        private static bool IsMovingPhase(BoatTripPhase phase) =>
            phase == BoatTripPhase.Outbound || phase == BoatTripPhase.Inbound;
    }
}
