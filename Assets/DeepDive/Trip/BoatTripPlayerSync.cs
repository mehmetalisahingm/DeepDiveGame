using DeepDive.Core.Contracts;
using DeepDive.Network;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DeepDive.Trip
{
    public static class BoatPassengerPresentationRules
    {
        // The effect consumes only the existing host motion mirror.
        public static bool TryProfile(BoatHullKind hull, BoatTripPhase phase, bool visible,
            Vector3 hostVelocity, out Vector3 profile)
        {
            profile = Vector3.zero;
            if (!visible || (phase != BoatTripPhase.Outbound && phase != BoatTripPhase.Inbound)) return false;
            var speed = new Vector2(hostVelocity.x, hostVelocity.z).magnitude;
            if (!(speed > .05f) || float.IsInfinity(speed)) return false;
            float maxSpeed, roll, pitch;
            switch (hull)
            {
                case BoatHullKind.Rowboat: maxSpeed = 2.5f; roll = .9f; pitch = .55f; break;
                case BoatHullKind.Motorboat: maxSpeed = 5f; roll = .65f; pitch = .4f; break;
                case BoatHullKind.ResearchVessel: maxSpeed = 6f; roll = .32f; pitch = .22f; break;
                default: return false;
            }
            var strength = Mathf.Clamp01(speed / maxSpeed);
            profile = new Vector3(strength, roll * strength, pitch * strength);
            return true;
        }

        public static Vector2 CameraOffset(Vector3 profile, float seconds, float yawRate, bool windy)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) ||
                float.IsNaN(yawRate) || float.IsInfinity(yawRate)) return Vector2.zero;
            var weather = windy ? 1.2f : 1f;
            var roll = Mathf.Sin(seconds * 2.1f) * profile.y * weather +
                Mathf.Clamp(yawRate / 75f, -1f, 1f) * profile.y * .5f;
            var pitch = Mathf.Sin(seconds * 2.7f + .7f) * profile.z * weather;
            return new Vector2(Mathf.Clamp(pitch, -.8f, .8f), Mathf.Clamp(roll, -1.5f, 1.5f));
        }
    }

    public static class ManualBoatInputRules
    {
        public static bool CanUseKeyboard(bool readKeyboard, bool focused, bool cursorCaptured,
            bool passive, bool repairHandsBusy) =>
            readKeyboard && focused && cursorCaptured && !passive && !repairHandsBusy;

        public static float Axis(bool active, bool positive, bool negative) =>
            active ? (positive ? 1f : 0f) - (negative ? 1f : 0f) : 0f;
    }

    // Per-player network mirror of the shared BoatTripState. Trip rules remain in BoatTripManager;
    // this class only carries owner input plus presentation data to guests.
    [DefaultExecutionOrder(200)] // after NetworkPlayer writes the absolute local look rotation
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
        private NetworkPlayer passengerPlayer;
        private Camera passengerCamera;
        private Quaternion cameraBase, cameraApplied;
        private bool cameraOffsetApplied, yawSampled;
        private float previousYaw;
        private Vector2 cameraOffset;
        private AudioSource travelAudio;
        private readonly AudioClip[] travelClips = new AudioClip[3];
        private BoatHullKind? soundHull;

        public bool IsSeated => MySeatId.Value.Length > 0;
        public bool IsAtHelm => MySeatId.Value.Equals(HelmSeat);
        private static readonly FixedString32Bytes HelmSeat = new FixedString32Bytes(BoatTripManager.HelmSeatId);

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsOwner)
            {
                EnsureBoatVisual();
                passengerPlayer = GetComponent<NetworkPlayer>();
            }
        }

        public override void OnNetworkDespawn()
        {
            ResetPassengerPresentation();
            if (travelAudio != null) Destroy(travelAudio);
            travelAudio = null; soundHull = null;
            for (var i = 0; i < travelClips.Length; i++)
            { if (travelClips[i] != null) Destroy(travelClips[i]); travelClips[i] = null; }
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
            // Programmatic controllers own their input stream while keyboard
            // polling is disabled. A live keyboard still sends neutral when
            // focus or cursor capture is lost.
            if (passengerPlayer == null || !passengerPlayer.ReadKeyboard) return;

            var active = ManualBoatInputRules.CanUseKeyboard(true, Application.isFocused,
                Cursor.lockState == CursorLockMode.Locked, passengerPlayer.Passive.Value, passengerPlayer.RepairHandsBusy);
            if (active)
            {
                if (Input.GetKeyDown(KeyCode.B)) RequestBoardNearestLocal();
                if (Input.GetKeyDown(KeyCode.G)) RequestDisembarkLocal();
            }
            if (ManualMode.Value) UpdateManualControls(active);
        }

        private void LateUpdate()
        {
            if (!IsSpawned || !IsOwner ||
                SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var hull = (BoatHullKind)HullKind.Value;
            if (!BoatPassengerPresentationRules.TryProfile(hull, (BoatTripPhase)Phase.Value,
                    BoatVisible.Value, BoatPlanarVelocity.Value, out var profile))
            {
                ResetPassengerPresentation();
                return;
            }
            UpdateTravelAudio(hull, profile.x);
            var dt = Mathf.Max(Time.unscaledDeltaTime, .001f);
            var yaw = BoatYaw.Value;
            var yawRate = yawSampled ? Mathf.Clamp(Mathf.DeltaAngle(previousYaw, yaw) / dt, -100f, 100f) : 0f;
            yawSampled = true; previousYaw = yaw;
            if (!IsSeated || passengerPlayer == null || !passengerPlayer.Seated.Value ||
                passengerPlayer.Passive.Value || passengerPlayer.RecordingPresentation.Value)
            {
                RestorePassengerCamera(); cameraOffset = Vector2.zero;
                return;
            }
            if (passengerCamera == null || !passengerCamera.isActiveAndEnabled)
            {
                RestorePassengerCamera();
                passengerCamera = null;
                foreach (var candidate in GetComponentsInChildren<Camera>(true))
                    if (candidate.isActiveAndEnabled && candidate.GetComponent<AudioListener>() != null)
                    { passengerCamera = candidate; break; }
            }
            if (passengerCamera == null) return;
            // NetworkPlayer writes its absolute look each frame. Restore only our own
            // previous write if no other component has supplied a newer orientation.
            RestorePassengerCamera();
            var target = BoatPassengerPresentationRules.CameraOffset(profile, Time.unscaledTime, yawRate, WindyDay.Value);
            cameraOffset = Vector2.Lerp(cameraOffset, target, 1f - Mathf.Exp(-dt * 7f));
            cameraBase = passengerCamera.transform.rotation;
            cameraApplied = cameraBase * Quaternion.Euler(cameraOffset.x, 0f, cameraOffset.y);
            passengerCamera.transform.rotation = cameraApplied;
            cameraOffsetApplied = true;
        }

        private void RestorePassengerCamera()
        {
            if (cameraOffsetApplied && passengerCamera != null &&
                Quaternion.Angle(passengerCamera.transform.rotation, cameraApplied) < .01f)
                passengerCamera.transform.rotation = cameraBase;
            cameraOffsetApplied = false;
        }

        private void ResetPassengerPresentation()
        {
            RestorePassengerCamera();
            cameraOffset = Vector2.zero; yawSampled = false;
            if (travelAudio != null && travelAudio.isPlaying) travelAudio.Stop();
        }

        private void OnDisable() => ResetPassengerPresentation();

        private void UpdateTravelAudio(BoatHullKind hull, float strength)
        {
            if (boatVisual == null || !boatVisual.activeInHierarchy) return;
            if (travelAudio == null)
            {
                // Exactly one positional loop for the visible shared boat per client.
                travelAudio = boatVisual.AddComponent<AudioSource>();
                travelAudio.playOnAwake = false; travelAudio.loop = true;
                travelAudio.spatialBlend = 1f; travelAudio.rolloffMode = AudioRolloffMode.Linear;
                travelAudio.minDistance = 3f; travelAudio.maxDistance = 22f;
                travelAudio.dopplerLevel = 0f;
            }
            if (soundHull != hull || travelAudio.clip == null)
            {
                travelAudio.Stop();
                var index = hull == BoatHullKind.Rowboat ? 0 : hull == BoatHullKind.Motorboat ? 1 : 2;
                if (travelClips[index] == null) travelClips[index] = MakeTravelLoop(hull);
                travelAudio.clip = travelClips[index];
                soundHull = hull;
            }
            travelAudio.pitch = Mathf.Lerp(.85f, 1.15f, strength);
            travelAudio.volume = Mathf.Lerp(.035f, .24f, strength) * (WindyDay.Value ? 1.1f : 1f);
            if (!travelAudio.isPlaying) travelAudio.Play();
        }

        private static AudioClip MakeTravelLoop(BoatHullKind hull)
        {
            // Original placeholder; periodic components have seamless loop boundaries.
            const int rate = 22050, seconds = 2;
            var samples = new float[rate * seconds];
            var frequency = hull == BoatHullKind.Rowboat ? 0f : hull == BoatHullKind.Motorboat ? 76f : 44f;
            var random = new System.Random(352 + (int)hull);
            var phases = new float[24];
            for (var i = 0; i < phases.Length; i++) phases[i] = (float)random.NextDouble() * Mathf.PI * 2f;
            for (var i = 0; i < samples.Length; i++)
            {
                var t = i / (float)rate;
                var wash = 0f;
                for (var band = 0; band < phases.Length; band++)
                    wash += Mathf.Sin(t * (37f + band * 13.5f) * Mathf.PI * 2f + phases[band]) / phases.Length;
                var pulse = .7f + .3f * Mathf.Sin(t * Mathf.PI * 2f * 1.5f);
                var engine = frequency > 0f ? Mathf.Sin(t * frequency * Mathf.PI * 2f) * .11f +
                    Mathf.Sin(t * frequency * Mathf.PI * 4f) * .045f : 0f;
                samples[i] = wash * pulse * .28f + engine;
            }
            var clip = AudioClip.Create("BoatTravel_" + hull, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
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

        private void UpdateManualControls(bool active)
        {
            var phase = (BoatTripPhase)Phase.Value;
            if (active && IsSeated && Input.GetKeyDown(KeyCode.U))
                RequestHelmSeatLocal();
            if (!IsAtHelm) return;
            if (active)
            {
                if (Input.GetKeyDown(KeyCode.O) && phase == BoatTripPhase.Docked)
                    RequestManualPhaseLocal(BoatTripPhase.Outbound);
                if (Input.GetKeyDown(KeyCode.K) && (phase == BoatTripPhase.Outbound || phase == BoatTripPhase.Inbound))
                    RequestManualPhaseLocal(BoatTripPhase.Anchored);
                if (Input.GetKeyDown(KeyCode.N) && (phase == BoatTripPhase.Outbound || phase == BoatTripPhase.Anchored))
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
            var throttle = ManualBoatInputRules.Axis(active, Input.GetKey(KeyCode.W), Input.GetKey(KeyCode.S));
            var steering = ManualBoatInputRules.Axis(active, Input.GetKey(KeyCode.D), Input.GetKey(KeyCode.A));
            SubmitHelmInputLocal(throttle, steering);
        }

        public void RequestHelmSeatLocal()
        {
            if (!IsSpawned || !IsOwner || !ManualMode.Value || !IsSeated || IsAtHelm) return;
            RequestHelmSeatServerRpc(HelmRevision.Value, ++localRequestId);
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

        public void SubmitHelmInputLocal(float throttle, float steering)
        {
            if (!IsSpawned || !IsOwner || !ManualMode.Value || !IsAtHelm) return;
            SubmitHelmInputServerRpc(HelmRevision.Value, ++localHelmSequence, throttle, steering);
        }

        [ServerRpc(RequireOwnership = true, Delivery = RpcDelivery.Unreliable)]
        private void SubmitHelmInputServerRpc(int revision, ulong sequence, float throttle,
            float steering, ServerRpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId) return;
            var manager = FindFirstObjectByType<BoatTripManager>();
            if (manager == null) return;
            // Use the same host clock as the physics tick. Unity's unscaled
            // frame time can be ahead of that tick and invalidate fresh input.
            manager.TrySubmitHelmInput(new PlayerId(OwnerClientId), revision, sequence,
                throttle, steering, Time.realtimeSinceStartupAsDouble);
        }

        public void RequestManualPhaseLocal(BoatTripPhase target)
        {
            if (!IsSpawned || !IsOwner || !ManualMode.Value || !IsAtHelm) return;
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
            if (ManualMode.Value && IsAtHelm)
            {
                var controls = phase switch
                {
                    BoatTripPhase.Docked => "Dümen  ·  O Kalkış  ·  G Karaya in",
                    BoatTripPhase.Anchored => "Dümen  ·  N Çapayı kaldır ve seyre dön",
                    BoatTripPhase.Inbound => "Dümen  ·  L İskeleye yanaş  ·  K Çapa",
                    _ => "Dümen  ·  N Dönüşe geç  ·  K Çapa"
                };
                GUI.Box(new Rect(20, 362, 440, 24), controls);
                if (phase == BoatTripPhase.Outbound || phase == BoatTripPhase.Inbound)
                    GUI.Box(new Rect(20, 446, 440, 24), "W / S  İleri ve geri  ·  A / D  Dümen");
            }
            else
                GUI.Box(new Rect(20, 362, 330, 24), !IsSeated ? "B Tekneye bin" :
                    ManualMode.Value ? "G İn  ·  U Boş dümen koltuğuna geç" : "G İn");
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
