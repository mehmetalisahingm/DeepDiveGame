using DeepDive.Core.Contracts;
using DeepDive.Network;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DeepDive.Trip
{
    // Per-player network mirror of the shared BoatTripState. Trip rules remain in BoatTripManager;
    // this class only carries owner input plus presentation data to guests.
    [RequireComponent(typeof(NetworkObject))]
    public sealed class BoatTripPlayerSync : NetworkBehaviour
    {
        [Header("P3 Boat Presentation")]
        [SerializeField] private Material boatMaterial;

        public readonly NetworkVariable<FixedString32Bytes> TripId = new NetworkVariable<FixedString32Bytes>();
        public readonly NetworkVariable<FixedString32Bytes> RouteId = new NetworkVariable<FixedString32Bytes>();
        public readonly NetworkVariable<byte> Phase = new NetworkVariable<byte>();
        public readonly NetworkVariable<FixedString32Bytes> MySeatId = new NetworkVariable<FixedString32Bytes>();
        public readonly NetworkVariable<bool> AmOwner = new NetworkVariable<bool>();
        public readonly NetworkVariable<int> SeatedCount = new NetworkVariable<int>();
        public readonly NetworkVariable<int> HelmRevision = new NetworkVariable<int>();
        public readonly NetworkVariable<bool> ManualMode = new NetworkVariable<bool>();
        public readonly NetworkVariable<bool> ManualAnchorDeployed = new NetworkVariable<bool>();
        public readonly NetworkVariable<Vector3> ManualAnchorBottom = new NetworkVariable<Vector3>();

        public readonly NetworkVariable<Vector3> BoatWorldPosition = new NetworkVariable<Vector3>();
        public readonly NetworkVariable<float> BoatYaw = new NetworkVariable<float>();
        public readonly NetworkVariable<Vector3> BoatPlanarVelocity = new NetworkVariable<Vector3>();
        public readonly NetworkVariable<bool> BoatVisible = new NetworkVariable<bool>();

        public readonly NetworkVariable<ulong> LastRequestId = new NetworkVariable<ulong>();
        public readonly NetworkVariable<bool> LastAccepted = new NetworkVariable<bool>();
        public readonly NetworkVariable<FixedString32Bytes> LastReasonCode = new NetworkVariable<FixedString32Bytes>();

        public readonly NetworkVariable<byte> HullKind = new NetworkVariable<byte>();
        // Host-derived, persistent-day weather mirror. UI cannot choose or write this.
        public readonly NetworkVariable<bool> WindyDay = new NetworkVariable<bool>();

        private BoatHullPresentation hullPresentation;
        private ulong localRequestId;
        private ulong localHelmSequence;
        private double nextHelmSample;
        private GameObject boatVisual;
        private Material runtimeBoatMaterial;
        private LineRenderer anchorRope;
        private Material anchorRopeMaterial;

        public bool IsSeated => MySeatId.Value.Length > 0;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsOwner) EnsureBoatVisual();
        }

        public override void OnNetworkDespawn()
        {
            if (boatVisual != null) Destroy(boatVisual);
            if (runtimeBoatMaterial != null) Destroy(runtimeBoatMaterial);
            if (anchorRopeMaterial != null) Destroy(anchorRopeMaterial);
            anchorRope = null;
            anchorRopeMaterial = null;
            boatVisual = null;
            runtimeBoatMaterial = null;
            base.OnNetworkDespawn();
        }

        private void Update()
        {
            if (!IsSpawned || !IsOwner) return;

            EnsureBoatVisual();
            UpdateBoatVisual();

            if (Input.GetKeyDown(KeyCode.B)) RequestBoardNearestLocal();
            if (Input.GetKeyDown(KeyCode.G)) RequestDisembarkLocal();
            if (ManualMode.Value)
            {
                UpdateManualControls();
                return;
            }
            if (Input.GetKeyDown(KeyCode.O)) RequestStartRouteLocal(BoatTripIds.NearRouteId);
            if (Input.GetKeyDown(KeyCode.R)) RequestReturnLocal();
        }

        public void PublishManualMode(bool enabled)
        {
            if (IsServer) ManualMode.Value = enabled;
        }

        public void PublishManualAnchor(bool deployed, Vector3 bottom)
        {
            if (!IsServer) return;
            ManualAnchorBottom.Value = deployed ? bottom : Vector3.zero;
            ManualAnchorDeployed.Value = deployed;
        }

        private void UpdateManualControls()
        {
            var phase = (BoatTripPhase)Phase.Value;
            if (Application.isFocused && IsSeated && Input.GetKeyDown(KeyCode.U))
                RequestHelmSeatServerRpc(HelmRevision.Value, ++localRequestId);
            if (MySeatId.Value.ToString() != BoatTripManager.HelmSeatId) return;
            if (Application.isFocused)
            {
                if (Input.GetKeyDown(KeyCode.O) && phase == BoatTripPhase.Docked)
                    RequestManualPhaseLocal(BoatTripPhase.Outbound);
                if (Input.GetKeyDown(KeyCode.K) && (phase == BoatTripPhase.Outbound || phase == BoatTripPhase.Inbound))
                    RequestManualPhaseLocal(BoatTripPhase.Anchored);
                if (Input.GetKeyDown(KeyCode.R) && (phase == BoatTripPhase.Outbound || phase == BoatTripPhase.Anchored))
                    RequestManualPhaseLocal(BoatTripPhase.Inbound);
                if (Input.GetKeyDown(KeyCode.L) && phase == BoatTripPhase.Inbound)
                    RequestManualPhaseLocal(BoatTripPhase.Docked);
            }
            if (phase != BoatTripPhase.Outbound && phase != BoatTripPhase.Inbound) return;
            var now = Time.unscaledTimeAsDouble;
            if (now < nextHelmSample) return;
            nextHelmSample = now + .05d;
            // Loss of focus / released look capture sends neutral. Loss of network
            // packets instead lets the server's input lease expire.
            var active = Application.isFocused && Cursor.lockState == CursorLockMode.Locked;
            var throttle = active ? (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f) : 0f;
            var steering = active ? (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f) : 0f;
            SubmitHelmInputLocal(throttle, steering);
        }

        [ServerRpc(RequireOwnership = true)]
        private void RequestHelmSeatServerRpc(int revision, ulong requestId, ServerRpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || requestId == 0) return;
            var manager = FindFirstObjectByType<BoatTripManager>();
            if (manager == null || revision != manager.State.Revision) return;
            PublishResult(manager.TryClaimManualHelm(new PlayerId(OwnerClientId), requestId));
        }

        public void PublishTripState(BoatTripState state, PlayerId self)
        {
            if (!IsServer) return;

            HelmRevision.Value = state.Revision;
            TripId.Value = new FixedString32Bytes(state.TripId);
            RouteId.Value = new FixedString32Bytes(state.RouteId);
            Phase.Value = (byte)state.Phase;
            SeatedCount.Value = state.Seats != null ? state.Seats.Count : 0;
            AmOwner.Value = state.HasOwner && state.Owner.Equals(self);

            var seat = string.Empty;
            if (state.Seats != null)
            {
                foreach (var assignment in state.Seats)
                {
                    if (!assignment.Player.Equals(self)) continue;
                    seat = assignment.SeatId;
                    break;
                }
            }
            MySeatId.Value = new FixedString32Bytes(seat);
        }

        public void PublishBoatPose(Vector3 position, Quaternion rotation, bool visible, BoatHullKind hull = BoatHullKind.Rowboat)
        {
            if (!IsServer) return;
            BoatWorldPosition.Value = position;
            BoatYaw.Value = rotation.eulerAngles.y;
            BoatVisible.Value = visible;
            HullKind.Value = (byte)hull;
        }

        public void PublishBoatVelocity(Vector3 velocity)
        {
            if (IsServer) BoatPlanarVelocity.Value = velocity;
        }

        public void PublishWeather(bool windy)
        {
            if (IsServer) WindyDay.Value = windy;
        }

        public void PublishResult(TransactionResult result)
        {
            if (!IsServer || result.RequestId < LastRequestId.Value) return;
            LastReasonCode.Value = new FixedString32Bytes(result.ReasonCode);
            LastAccepted.Value = result.Accepted;
            LastRequestId.Value = result.RequestId;
        }

        // Compatibility entry point for any old caller that still passes a seat id. The client is
        // no longer allowed to choose the authoritative seat; the host resolves the nearest free one.
        public void RequestBoardLocal(string ignoredSeatId) => RequestBoardNearestLocal();

        public void RequestBoardNearestLocal()
        {
            if (!IsSpawned || !IsOwner) return;
            RequestBoardServerRpc(++localRequestId);
        }

        public void RequestDisembarkLocal()
        {
            if (!IsSpawned || !IsOwner) return;
            RequestDisembarkServerRpc(++localRequestId);
        }

        public void RequestStartRouteLocal(string routeId)
        {
            if (!IsSpawned || !IsOwner) return;
            RequestStartRouteServerRpc(new FixedString32Bytes(routeId), ++localRequestId);
        }

        public void RequestReturnLocal()
        {
            if (!IsSpawned || !IsOwner) return;
            RequestReturnServerRpc(++localRequestId);
        }

        // Explicit entry point for the upcoming manual movement controller.
        // The legacy route UI does not call it; there is no second moving authority.
        public void SubmitHelmInputLocal(float throttle, float steering)
        {
            if (!IsSpawned || !IsOwner ||
                MySeatId.Value.ToString() != BoatTripManager.HelmSeatId)
                return;
            SubmitHelmInputServerRpc(HelmRevision.Value, ++localHelmSequence, throttle, steering);
        }

        [ServerRpc(RequireOwnership = true, Delivery = RpcDelivery.Unreliable)]
        private void SubmitHelmInputServerRpc(int revision, ulong sequence, float throttle,
            float steering, ServerRpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId) return;
            var manager = FindFirstObjectByType<BoatTripManager>();
            if (manager == null) return;
            // Time and player identity come from the host, never from the packet.
            manager.TrySubmitHelmInput(new PlayerId(OwnerClientId), revision, sequence,
                throttle, steering, Time.unscaledTimeAsDouble);
        }

        // Explicit action entry point; the manual helm UI will call this only after
        // Composition enables the matching physical lifecycle.
        public void RequestManualPhaseLocal(BoatTripPhase target)
        {
            if (!IsSpawned || !IsOwner ||
                MySeatId.Value.ToString() != BoatTripManager.HelmSeatId)
                return;
            RequestManualPhaseServerRpc((byte)target, HelmRevision.Value, ++localRequestId);
        }

        [ServerRpc(RequireOwnership = true)]
        private void RequestManualPhaseServerRpc(byte target, int revision, ulong requestId,
            ServerRpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || requestId == 0) return;
            var manager = FindFirstObjectByType<BoatTripManager>();
            if (manager == null) return;
            if (revision != manager.State.Revision)
            {
                PublishResult(TransactionResult.Reject(requestId, "StaleRevision", manager.State.Revision));
                return;
            }

            var player = new PlayerId(OwnerClientId);
            var result = (BoatTripPhase)target switch
            {
                BoatTripPhase.Outbound => manager.TryManualDeparture(player, requestId),
                BoatTripPhase.Anchored => manager.TryManualAnchor(player, requestId),
                BoatTripPhase.Inbound => manager.TryManualReturn(player, requestId),
                BoatTripPhase.Docked => manager.TryManualDock(player, requestId),
                _ => TransactionResult.Reject(requestId, "InvalidTarget", manager.State.Revision)
            };
            PublishResult(result);
        }

        [ServerRpc(RequireOwnership = true)]
        private void RequestBoardServerRpc(ulong requestId, ServerRpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || requestId == 0) return;
            PublishResult(BoatBoardingPhysicalInteraction.TryBoardNearest(new PlayerId(OwnerClientId), requestId));
        }

        [ServerRpc(RequireOwnership = true)]
        private void RequestDisembarkServerRpc(ulong requestId, ServerRpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || requestId == 0) return;
            PublishResult(BoatBoardingPhysicalInteraction.TryDisembark(new PlayerId(OwnerClientId), requestId));
        }

        [ServerRpc(RequireOwnership = true)]
        private void RequestStartRouteServerRpc(FixedString32Bytes routeId, ulong requestId, ServerRpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || requestId == 0) return;
            var manager = FindFirstObjectByType<BoatTripManager>();
            if (manager == null)
            {
                PublishResult(TransactionResult.Reject(requestId, "InvalidState", 0));
                return;
            }
            PublishResult(manager.TryStartRoute(new PlayerId(OwnerClientId), routeId.ToString(), requestId));
        }

        [ServerRpc(RequireOwnership = true)]
        private void RequestReturnServerRpc(ulong requestId, ServerRpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || requestId == 0) return;
            var manager = FindFirstObjectByType<BoatTripManager>();
            if (manager == null)
            {
                PublishResult(TransactionResult.Reject(requestId, "InvalidState", 0));
                return;
            }
            PublishResult(manager.TryRequestReturn(new PlayerId(OwnerClientId), requestId));
        }

        private void EnsureBoatVisual()
        {
            if (!IsOwner || boatVisual != null) return;

            boatVisual = new GameObject("P3BoatVisual");
            hullPresentation = boatVisual.AddComponent<BoatHullPresentation>();
            hullPresentation.Initialize(ResolveBoatMaterial());
            hullPresentation.ApplyHullPresentation((BoatHullKind)HullKind.Value);
        }

        private Material ResolveBoatMaterial()
        {
            if (boatMaterial != null) return boatMaterial;
            if (runtimeBoatMaterial != null) return runtimeBoatMaterial;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;
            runtimeBoatMaterial = new Material(shader) { name = "P3BoatRuntimeMaterial" };
            return runtimeBoatMaterial;
        }

        private void UpdateBoatVisual()
        {
            if (boatVisual == null) return;
            hullPresentation.ApplyHullPresentation((BoatHullKind)HullKind.Value);
            boatVisual.SetActive(BoatVisible.Value);
            if (!BoatVisible.Value) return;
            boatVisual.transform.SetPositionAndRotation(
                BoatWorldPosition.Value,
                Quaternion.Euler(0f, BoatYaw.Value, 0f));
            UpdateAnchorRope();
        }

        private void UpdateAnchorRope()
        {
            var deployed = ManualMode.Value && ManualAnchorDeployed.Value &&
                (BoatTripPhase)Phase.Value == BoatTripPhase.Anchored;
            if (!deployed)
            {
                if (anchorRope != null) anchorRope.enabled = false;
                return;
            }

            if (!BoatHullSeatRules.TryGetDimensions((BoatHullKind)HullKind.Value, out var dimensions)) return;
            if (anchorRope == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (shader == null) return;
                var rope = new GameObject("ManualAnchorRope");
                rope.transform.SetParent(boatVisual.transform, false);
                anchorRope = rope.AddComponent<LineRenderer>();
                anchorRopeMaterial = new Material(shader) { name = "ManualAnchorRopeMaterial", color = new Color(.58f, .43f, .25f) };
                anchorRope.sharedMaterial = anchorRopeMaterial;
                anchorRope.useWorldSpace = true;
                anchorRope.positionCount = 2;
                anchorRope.startWidth = anchorRope.endWidth = .035f;
            }
            anchorRope.enabled = true;
            anchorRope.SetPosition(0, boatVisual.transform.TransformPoint(new Vector3(0f, .3f, dimensions.Length * .4f)));
            anchorRope.SetPosition(1, ManualAnchorBottom.Value);
        }

        // #327: a HUD with no controls that IMGUI called for layout, repaint and every input event, formatting its lines
        // each time (0.7 KB of garbage a frame in the world profile). It now skips the layout pass, draws on repaint only
        // and formats a line only when what it says changes. Same boxes, same text.
        private string phaseLine, seatLine, refusedLine;
        private (byte Phase, int Seated) phaseShown = (byte.MaxValue, -1);
        private (FixedString32Bytes Seat, bool Owner) seatShown;
        private FixedString32Bytes refusedShown;

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner) return;
            useGUILayout = false;
            if (Event.current.type != EventType.Repaint) return;
            var phase = (BoatTripPhase)Phase.Value;
            if (phaseLine == null || phaseShown != (Phase.Value, SeatedCount.Value))
            { phaseShown = (Phase.Value, SeatedCount.Value); phaseLine = $"SANDAL: {phase} ({SeatedCount.Value}/4)"; }
            GUI.Box(new Rect(20, 306, 300, 24), phaseLine);
            if (IsSeated)
            {
                if (seatLine == null || seatShown.Seat != MySeatId.Value || seatShown.Owner != AmOwner.Value)
                {
                    seatShown = (MySeatId.Value, AmOwner.Value);
                    seatLine = $"KOLTUK: {MySeatId.Value}" + (AmOwner.Value ? " (SEFER SORUMLUSU)" : string.Empty);
                }
                GUI.Box(new Rect(20, 334, 300, 24), seatLine);
            }
            if (ManualMode.Value)
            {
                GUI.Box(new Rect(20, 362, 440, 24), "B: bin | G: in | U: dumen koltugu | O: kalkis");
                GUI.Box(new Rect(20, 446, 440, 24), "W/S: gaz/geri | A/D: dumen | K: capa | R: don | L: yanas");
            }
            else GUI.Box(new Rect(20, 362, 300, 24), "B: bin | G: in | O: rotaya cik | R: donus");
            if (LastRequestId.Value > 0 && !LastAccepted.Value)
            {
                if (refusedLine == null || refusedShown != LastReasonCode.Value)
                { refusedShown = LastReasonCode.Value; refusedLine = $"SANDAL RED: {LastReasonCode.Value}"; }
                GUI.Box(new Rect(20, 390, 300, 24), refusedLine);
            }
            if (WindyDay.Value && phase == BoatTripPhase.Docked)
                GUI.Box(new Rect(20, 418, 440, 24), "RUZGAR: DERIN ROTA KAPALI - DONUS HER ZAMAN ACIK");
        }
    }
}
