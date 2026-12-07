using System.Collections.Generic;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Network;
using DeepDive.Session;
using DeepDive.Trip;
using DeepDive.World;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeepDive.Composition
{
    // P4.11/#360. World-side clearance for the existing host boat mover.
    // WaterField and DiveRegionField remain the authorities for authored extents.
    // The oriented footprint is conservative; it must fit one continuous WaterBody.
    // The current scene has a single sea body; do not bridge unverified gaps between bodies.
    public sealed class BoatNavigationClearance
    {
        public const float SideMargin = .1f;
        public const float SurfaceTolerance = .15f;
        public const float Draft = .35f;
        public const float AboveSurface = .45f;
        private readonly Collider[] overlaps = new Collider[64];
        private readonly RaycastHit[] seabedHits = new RaycastHit[64];

        public static bool FitsWater(IReadOnlyList<WaterBody> bodies, DiveRegionBounds region,
            BoatHullKind hull, Vector3 position, float yaw)
        {
            if (bodies == null || !region.IsValid ||
                !BoatHullSeatRules.TryGetDimensions(hull, out var dimensions) ||
                !Finite(position.x) || !Finite(position.y) || !Finite(position.z) || !Finite(yaw))
                return false;

            var rotation = Quaternion.Euler(0f, yaw, 0f);
            var halfWidth = dimensions.Width * .5f + SideMargin;
            var halfLength = dimensions.Length * .5f + SideMargin;
            var right = rotation * Vector3.right * halfWidth;
            var forward = rotation * Vector3.forward * halfLength;
            // Exact XZ extrema of the rotated rectangle (not a centre-only test).
            var xExtent = Mathf.Abs(right.x) + Mathf.Abs(forward.x);
            var zExtent = Mathf.Abs(right.z) + Mathf.Abs(forward.z);
            var minX = position.x - xExtent;
            var maxX = position.x + xExtent;
            var minZ = position.z - zExtent;
            var maxZ = position.z + zExtent;

            if (!region.Contains(minX, minZ) || !region.Contains(maxX, maxZ)) return false;
            for (var i = 0; i < bodies.Count; i++)
            {
                var body = bodies[i];
                if (Finite(body.SurfaceY) && Mathf.Abs(body.SurfaceY - position.y) <= SurfaceTolerance &&
                    minX >= body.MinX && maxX <= body.MaxX &&
                    minZ >= body.MinZ && maxZ <= body.MaxZ)
                    return true;
            }
            return false;
        }

        public bool CanOccupy(IReadOnlyList<WaterBody> bodies, DiveRegionBounds region,
            BoatHullKind hull, Vector3 position, float yaw)
        {
            if (!FitsWater(bodies, region, hull, position, yaw) ||
                !BoatHullSeatRules.TryGetDimensions(hull, out var dimensions)) return false;

            // Provisional physical clearance envelope: revisit draft/height against
            // each authored hull before enabling the product helm. Solid shoreline,
            // dock, shallow bottom and obstacles block; trigger water does not.
            var halfExtents = new Vector3(dimensions.Width * .5f + SideMargin,
                (Draft + AboveSurface) * .5f, dimensions.Length * .5f + SideMargin);
            var centre = position + Vector3.up * ((AboveSurface - Draft) * .5f);
            var count = Physics.OverlapBoxNonAlloc(centre, halfExtents, overlaps,
                Quaternion.Euler(0f, yaw, 0f), ~0, QueryTriggerInteraction.Ignore);
            if (count >= overlaps.Length) return false; // saturated query cannot prove clearance
            for (var i = 0; i < count; i++)
            {
                var hit = overlaps[i];
                if (hit == null) continue;
                // Attached passengers of the single active boat must not block its
                // own movement. Unseated divers and other solid objects still block.
                var passenger = hit.GetComponentInParent<NetworkPlayer>();
                if (passenger != null && passenger.IsSpawned && passenger.Seated.Value) continue;
                return false;
            }
            return true;
        }

        // A rope is only deployed when the host can resolve a real static bottom.
        // Network players, moving rigidbodies and triggers cannot become anchor targets.
        public bool TryFindAnchorBottom(Vector3 surfacePoint, out Vector3 bottom)
        {
            bottom = default;
            if (!Finite(surfacePoint.x) || !Finite(surfacePoint.y) || !Finite(surfacePoint.z)) return false;
            var count = Physics.RaycastNonAlloc(surfacePoint + Vector3.up * .2f, Vector3.down,
                seabedHits, DiveDepthBands.DeepMaxDepth + .2f, ~0, QueryTriggerInteraction.Ignore);
            if (count >= seabedHits.Length) return false;
            // RaycastNonAlloc is unordered. Select the nearest physical obstruction
            // BEFORE deciding whether it is a valid anchor target. Otherwise a rope
            // could pass through a diver, moving cargo or another network object.
            var nearest = float.PositiveInfinity;
            RaycastHit first = default;
            for (var i = 0; i < count; i++)
            {
                var hit = seabedHits[i];
                if (hit.collider == null || hit.distance >= nearest) continue;
                nearest = hit.distance;
                first = hit;
            }
            if (first.collider == null || first.rigidbody != null ||
                first.collider.GetComponentInParent<NetworkObject>() != null ||
                surfacePoint.y - first.point.y < .7f ||
                first.normal.y < .5f) return false;
            bottom = first.point;
            return true;
        }

        public static bool TryResolveAnchorRoute(BoatHullKind hull, float depth, out string route)
        {
            route = string.Empty;
            if (!DiveDepthBands.TryFind(depth, out var band) || depth < .7f) return false;
            if (band.Id == DiveDepthBands.ShallowId &&
                BoatHullSeatRules.TryGetDimensions(hull, out _))
                route = BoatTripIds.NearRouteId;
            else if (band.Id == DiveDepthBands.ReefId &&
                (hull == BoatHullKind.Motorboat || hull == BoatHullKind.ResearchVessel))
                route = BoatTripIds.ReefRouteId;
            else if (band.Id == DiveDepthBands.DeepId && hull == BoatHullKind.ResearchVessel)
                route = BoatTripIds.DeepRouteId;
            return route.Length != 0;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    // P3.3 runtime composition root. It owns no trip, repair, route or movement rules; it only
    // connects Mert's BoatTripManager, Utku's authored DiveRoutePath and Mehmet's host mover.
    [DisallowMultipleComponent]
    public sealed class BoatTripNetworkBinding : MonoBehaviour, BoatTripManager.ISessionRoster,
        IBoatRoutePathSource, IBoatTripRouteCatalog
    {
        private const float MirrorInterval = 0.1f;

        private SessionNetworkAdapter adapter;
        private NetworkManager networkManager;
        private EconomyManager economy;
        private BoatTripManager tripManager;
        private System.Func<string> activeVehicleProvider;
        private NetworkBoatController boatController;
        private bool bound;
        private double nextMirror;
        private WaterField manualWater;
        private DiveRegionField manualRegion;
        private readonly BoatNavigationClearance navigation = new BoatNavigationClearance();
        private bool manualMode;
        private Vector3 manualAnchorBottom;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var session = FindFirstObjectByType<SessionNetworkAdapter>();
            if (session == null) return;

            var binding = session.GetComponent<BoatTripNetworkBinding>();
            if (binding == null)
                session.gameObject.AddComponent<BoatTripNetworkBinding>();
            else
                binding.RefreshWorldRoute();
        }

        private void Awake()
        {
            adapter = GetComponent<SessionNetworkAdapter>();
            networkManager = GetComponent<NetworkManager>();
            if (adapter == null || networkManager == null) enabled = false;
        }

        private bool IsHost => adapter != null && networkManager != null &&
                               networkManager.IsListening && adapter.IsAuthority;

        private void Update()
        {
            if (!IsHost)
            {
                Unbind();
                return;
            }

            EnsureRuntimeObjects();
            if (economy == null || tripManager == null || boatController == null) return;
            Bind();
            if (!bound) return;

            tripManager.TryAutoRecallIfEmpty();
            boatController.ApplyTripState(tripManager.State);

            var now = Time.unscaledTimeAsDouble;
            if (now < nextMirror) return;
            nextMirror = now + MirrorInterval;
            PublishStateAndPose();
        }

        private void EnsureRuntimeObjects()
        {
            if (economy == null) economy = GetComponent<EconomyManager>();
            if (tripManager == null)
            {
                tripManager = GetComponent<BoatTripManager>();
                if (tripManager == null) tripManager = gameObject.AddComponent<BoatTripManager>();
            }

            if (boatController != null) return;
            var authorityObject = new GameObject("P3BoatAuthority");
            authorityObject.transform.SetParent(transform, false);
            boatController = authorityObject.AddComponent<NetworkBoatController>();
            boatController.Initialize(networkManager, this);
        }

        // P4.3 seam consumed by Mert's authoritative active-vehicle selection. This method owns no
        // unlock/ownership decision; it only applies the already-approved physical profile to
        // Mehmet's host mover. The authoritative trip state must already carry the same boatId so
        // clients never observe old-trip state paired with a newly selected hull.
        public bool ConfigureActiveVehiclePhysicalProfile(string boatId, BoatHullKind hullKind, string dockRouteId)
        {
            if (!IsHost) return false;
            EnsureRuntimeObjects();
            if (tripManager == null || tripManager.State.BoatId != boatId) return false;
            return boatController != null && boatController.ConfigureActiveVehicle(boatId, hullKind, dockRouteId);
        }

        private void RefreshWorldRoute()
        {
            if (!IsHost || boatController == null) return;
            manualWater = null;
            manualRegion = null;
            boatController.SetRoutePathSource(this);
            ApplyActiveVehiclePhysicalProfile();
            PublishStateAndPose();
        }

        private void Bind()
        {
            if (bound || economy == null || tripManager == null || boatController == null) return;

            activeVehicleProvider = () => economy.ActiveVehicleId;
            tripManager.Configure(() => economy.BoatRepair.Status, this, activeVehicleProvider, this,
                P45WorldConditions.CanDepart, IsLiveHelmDriver);
            ActiveVehicle.Bind(activeVehicleProvider);
            tripManager.OnTripChanged += PublishStateAndPose;
            economy.OnFleetChanged += HandleFleetChanged;
            networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            BoatBoardingPhysicalInteraction.Bind(TryBoardNearest, TryDisembark);
            boatController.SetRoutePathSource(this);
            bound = true;
            ApplyActiveVehiclePhysicalProfile();
            // Historical fixed-route scenarios are opt-in development evidence.
            // Ordinary hosts in both build types use the same manual controller.
            if (!UsesHistoricalRoutes(Debug.isDebugBuild, System.Environment.GetCommandLineArgs()))
            {
                manualMode = boatController.ConfigureManualHelm(tripManager.TryReadHelmInput, CanOccupyManualHull)
                    && tripManager.EnableManualTrips(ManualTransitionClearance);
                if (!manualMode) Debug.LogError("P411_MANUAL_HELM_INIT_FAILED");
            }
            PublishStateAndPose();
        }

        public static bool UsesHistoricalRoutes(bool developmentBuild, string[] arguments) =>
            developmentBuild && System.Array.IndexOf(arguments, "-p3-fixed-route-regression") >= 0;

        private void Unbind()
        {
            if (!bound && boatController == null) return;

            if (bound)
            {
                if (tripManager != null)
                {
                    tripManager.OnTripChanged -= PublishStateAndPose;
                    tripManager.Shutdown();
                }
                if (economy != null) economy.OnFleetChanged -= HandleFleetChanged;
                if (networkManager != null)
                    networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
                BoatBoardingPhysicalInteraction.Unbind(TryBoardNearest, TryDisembark);
                if (activeVehicleProvider != null) { ActiveVehicle.Unbind(activeVehicleProvider); activeVehicleProvider = null; }
            }

            bound = false;
            manualMode = false;
            manualAnchorBottom = default;
            manualWater = null;
            manualRegion = null;
            if (boatController != null)
            {
                boatController.Shutdown();
                Destroy(boatController.gameObject);
                boatController = null;
            }
        }

        private void HandleFleetChanged()
        {
            if (!bound) return;
            ApplyActiveVehiclePhysicalProfile();
            PublishStateAndPose();
        }

        private bool ApplyActiveVehiclePhysicalProfile()
        {
            if (!IsHost || economy == null || tripManager == null || boatController == null) return false;
            var boatId = economy.ActiveVehicleId;
            if (string.IsNullOrWhiteSpace(boatId)) return false;
            var vehicleClass = VehicleCatalog.ClassOf(boatId);
            if (!BoatHullSeatRules.TryFromVehicleClass(vehicleClass, out var hullKind)) return false;

            // Every route departs from the same canonical town berth. Physical hull spacing is applied
            // by NetworkBoatController along near WP_0 -> WP_1, never by mutating World route data.
            return ConfigureActiveVehiclePhysicalProfile(boatId, hullKind, BoatTripIds.NearRouteId);
        }

        private TransactionResult TryBoardNearest(PlayerId player, ulong requestId)
        {
            if (!bound || economy == null || boatController == null)
                return TransactionResult.Reject(requestId, "InvalidState", tripManager != null ? tripManager.State.Revision : 0);
            if (economy.BoatRepair.Status != BoatRepairStatus.Repaired)
                return TransactionResult.Reject(requestId, "BoatNotRepaired", tripManager.State.Revision);
            return boatController.TryBoardNearest(player, requestId);
        }

        private TransactionResult TryDisembark(PlayerId player, ulong requestId)
        {
            if (!bound || boatController == null)
                return TransactionResult.Reject(requestId, "InvalidState", tripManager != null ? tripManager.State.Revision : 0);

            // Inbound finishes with the hull facing shore. Before a docked player steps out, reset
            // the boat to the route's canonical outbound berth heading so the local stern offset
            // resolves exactly to Utku's Dock_Town_Anchor rather than to the seaward side.
            if (tripManager != null && tripManager.State.Phase == BoatTripPhase.Docked)
                boatController.SetRoutePathSource(this);

            return boatController.TryDisembark(player, requestId);
        }

        private void PublishStateAndPose()
        {
            if (!bound || tripManager == null || boatController == null || networkManager == null || !networkManager.IsServer)
                return;

            var state = tripManager.State;
            boatController.ApplyTripState(state);
            var visible = economy != null && economy.BoatRepair.Status == BoatRepairStatus.Repaired;
            var position = boatController.transform.position;
            var rotation = boatController.transform.rotation;

            var syncs = FindObjectsByType<BoatTripPlayerSync>(FindObjectsSortMode.None);
            for (var i = 0; i < syncs.Length; i++)
            {
                var sync = syncs[i];
                if (!sync.IsSpawned || !sync.IsServer) continue;
                sync.PublishManualMode(manualMode);
                sync.PublishManualAnchor(manualMode && state.Phase == BoatTripPhase.Anchored, manualAnchorBottom);
                sync.PublishTripState(state, new PlayerId(sync.OwnerClientId));
                sync.PublishWeather(P45WorldConditions.TodaysWeather == P45WeatherKind.Windy);
                sync.PublishBoatPose(position, rotation, visible, boatController.HullKind);
                sync.PublishBoatVelocity(visible ? boatController.ActualPlanarVelocity : Vector3.zero);
            }
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            if (!bound || tripManager == null) return;
            tripManager.HandlePlayerDisconnected(new PlayerId(clientId));
            PublishStateAndPose();
        }

        public bool IsConnected(PlayerId player) =>
            networkManager != null && networkManager.IsServer && networkManager.ConnectedClients.ContainsKey(player.Value);

        private bool CanOccupyManualHull(BoatHullKind hull, Vector3 position, float yaw)
        {
            if (!IsHost || !bound) return false;
            if (manualWater == null) manualWater = FindFirstObjectByType<WaterField>();
            if (manualRegion == null && !DiveRegionField.TryFind(out manualRegion)) return false;
            return manualWater != null && navigation.CanOccupy(manualWater.Bodies, manualRegion.Bounds,
                hull, position, yaw);
        }

        private bool ManualTransitionClearance(BoatTripPhase target)
        {
            if (!manualMode || boatController == null || !boatController.IsStoppedForManualAction)
                return false;
            var position = boatController.transform.position;
            var yaw = boatController.transform.eulerAngles.y;
            if (!CanOccupyManualHull(boatController.HullKind, position, yaw)) return false;
            if (target != BoatTripPhase.Docked && target != BoatTripPhase.Anchored) return true;
            if (!boatController.TryGetDockPose(out var berth, out var berthYaw)) return false;
            if (target == BoatTripPhase.Docked)
                return NetworkBoatController.IsWithinManualBerth(position, yaw, berth, berthYaw) &&
                    CanOccupyManualHull(boatController.HullKind, berth, berthYaw);
            // Keep anchor actions away from the berth and respect the fleet's
            // depth access and weather restrictions. Return never depends on weather.
            if (Vector3.Distance(position, berth) < 3f ||
                !BoatHullSeatRules.TryGetDimensions(boatController.HullKind, out var dimensions)) return false;
            var bow = position + boatController.transform.forward * (dimensions.Length * .4f);
            if (!navigation.TryFindAnchorBottom(bow, out var bottom) ||
                !BoatNavigationClearance.TryResolveAnchorRoute(boatController.HullKind, bow.y - bottom.y, out var route) ||
                !P45WorldConditions.CanDepart(route)) return false;
            manualAnchorBottom = bottom;
            return true;
        }

        private bool IsLiveHelmDriver(PlayerId player)
        {
            if (!IsHost || !networkManager.ConnectedClients.TryGetValue(player.Value, out var client) ||
                client.PlayerObject == null)
                return false;
            var diver = client.PlayerObject.GetComponent<NetworkPlayer>();
            return diver != null && diver.IsSpawned && diver.Seated.Value &&
                   !diver.Passive.Value && diver.Health.Value > 0f;
        }

        public bool TryGetDefinition(string routeId, out DiveRouteDefinition definition) =>
            DiveRoutePath.TryGetDefinition(routeId, out definition);

        public bool TryGetRoute(string routeId, List<Vector3> points, out float outboundSeconds, out float inboundSeconds)
        {
            outboundSeconds = 0f;
            inboundSeconds = 0f;
            if (points == null) return false;
            points.Clear();

            if (!DiveRoutePath.TryFind(routeId, out var route) || route == null || !route.IsUsable) return false;
            route.Refresh();
            var definition = route.ToDefinition();
            for (var i = 0; i < route.Waypoints.Count; i++) points.Add(route.Waypoints[i]);
            outboundSeconds = definition.OutboundSeconds;
            inboundSeconds = definition.InboundSeconds;
            return points.Count >= 2;
        }

        private void OnDisable() => Unbind();
        private void OnDestroy() => Unbind();
    }
}
