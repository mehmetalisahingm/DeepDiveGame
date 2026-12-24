using DeepDive.Core.Contracts;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Collections;

namespace DeepDive.Network
{
    // One host-side impulse, not a continuous upward input. Swimming keeps its
    // own vertical axes. The client cannot supply a jump height or velocity.
    public static class LandJumpRules
    {
        public const float Gravity = 9.81f;
        public const float GroundStickSpeed = -2f;
        public const float TerminalSpeed = -20f;
        public const double RequestLifetime = .15d;

        public static bool CanJump(LocomotionMode mode, bool grounded, bool handsBusy,
            bool dayLocked, float verticalVelocity) =>
            mode == LocomotionMode.Land && grounded && !handsBusy && !dayLocked &&
            verticalVelocity <= 0f;

        public static bool IsFresh(double requestedAt, double now) =>
            requestedAt >= 0d && now >= requestedAt &&
            now - requestedAt <= RequestLifetime && !double.IsInfinity(now);

        public static float StepVelocity(float current, bool grounded, bool jump, float height, float dt)
        {
            if (jump && grounded && current <= 0f && height > 0f && height <= 2f)
                return Mathf.Sqrt(2f * Gravity * height);
            return grounded && current <= 0f
                ? GroundStickSpeed : Mathf.Max(current - Gravity * dt, TerminalSpeed);
        }
    }

    public enum FootstepSurface : byte { None, Stone, Wood, Sand, WetSand }

    // Pure presentation cadence. Server supplies actual grounded travel;
    // never integrate keyboard input or a client's claimed contact.
    public static class FootstepRules
    {
        public const float StepDistance = .8f;
        public const double MinimumInterval = .18d;

        public static bool Advance(ref float accumulated, LocomotionMode mode, bool grounded,
            bool blocked, float travelled, double sinceLast)
        {
            if (mode != LocomotionMode.Land || !grounded || blocked ||
                !(travelled > .002f) || travelled > .35f || float.IsInfinity(travelled))
            { accumulated = 0f; return false; }
            accumulated = Mathf.Min(StepDistance, accumulated + travelled);
            if (accumulated < StepDistance || !(sinceLast >= MinimumInterval)) return false;
            accumulated = 0f;
            return true;
        }

        // Semantic authored names take precedence over shared placeholder
        // materials (town slabs currently reuse the beach material).
        public static FootstepSurface Classify(string objectName, string materialName, bool wetSand)
        {
            var name = objectName ?? "";
            var material = materialName ?? "";
            if (Contains(name, "Dock") || Contains(name, "Pier") || Contains(name, "Plank") ||
                Contains(name, "HomePlot") || Contains(name, "HomeFloor") || Contains(name, "Wood"))
                return FootstepSurface.Wood;
            if (Contains(name, "MainStreet") || Contains(name, "TownSquare") || Contains(name, "CoastWalk") ||
                Contains(name, "HouseApproach") || Contains(name, "EastLane") || Contains(name, "EastCourt") ||
                Contains(name, "WestWalk") || Contains(name, "Stone") || Contains(name, "Paving"))
                return FootstepSurface.Stone;
            if (Contains(name, "Beach") || Contains(name, "Shore") || Contains(name, "Sand") ||
                Contains(material, "Sand")) return wetSand ? FootstepSurface.WetSand : FootstepSurface.Sand;
            if (Contains(material, "Wood") || Contains(material, "Plank") || Contains(material, "Oak"))
                return FootstepSurface.Wood;
            return FootstepSurface.Stone;
        }

        private static bool Contains(string value, string token) =>
            value.IndexOf(token, System.StringComparison.OrdinalIgnoreCase) >= 0;

        // Atomic replicated pulse: low 3 bits encode surface, the rest a rolling sequence.
        public static uint NextPulse(uint previous, FootstepSurface surface) =>
            unchecked(((previous & ~7u) + 8u) | (uint)surface);
        public static FootstepSurface SurfaceOf(uint pulse) => (FootstepSurface)(pulse & 7u);
    }

    [RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(CharacterController))]
    public sealed class NetworkPlayer : NetworkBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float walkSpeed = 4f;
        [SerializeField] private float swimSpeed = 3f;
        [SerializeField, Range(.2f, 2f)] private float jumpHeight = .8f;

        [Header("P2 Diver")]
        [SerializeField] private float maxOxygen = 120f;
        [SerializeField] private float oxygenDrainPerSecond = 1f;
        [SerializeField, Range(0.05f, 0.9f)] private float lowOxygenFraction = 0.2f;
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float harpoonRange = 22f;
        [SerializeField] private float harpoonDamage = 1f;
        [SerializeField] private float harpoonCooldown = 0.65f;
        [SerializeField] private float pickupRange = 2.5f;
        [SerializeField] private float pickupCooldown = 0.2f;

        [Header("P3 Town Interaction")]
        [SerializeField] private float serviceInteractionRange = 3.25f;
        [SerializeField] private float serviceInteractionCooldown = 0.2f;

        [Header("P2 Feedback")]
        [Tooltip("Optional pre-wired low oxygen source. If omitted, lowOxygenClip gets a local runtime source for the owner.")]
        [SerializeField] private AudioSource lowOxygenLoop;
        [SerializeField] private AudioSource feedbackAudioSource;
        [SerializeField] private AudioClip lowOxygenClip;
        [SerializeField] private AudioClip harpoonShotClip;
        [SerializeField] private AudioClip hitConfirmClip;
        [SerializeField] private AudioClip pickupConfirmClip;

        [Header("View")]
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Renderer bodyRenderer;
        [SerializeField] private PlayerPresentationView presentationView;

        public readonly NetworkVariable<bool> Swimming = new NetworkVariable<bool>();
        public readonly NetworkVariable<uint> FootstepPulse = new NetworkVariable<uint>();
        public readonly NetworkVariable<byte> LandAirPresentation = new NetworkVariable<byte>();
        public readonly NetworkVariable<float> Oxygen = new NetworkVariable<float>();
        public readonly NetworkVariable<float> OxygenCapacity = new NetworkVariable<float>();
        public readonly NetworkVariable<float> Health = new NetworkVariable<float>();
        public readonly NetworkVariable<bool> Passive = new NetworkVariable<bool>();
        public readonly NetworkVariable<bool> Seated = new NetworkVariable<bool>();
        public readonly NetworkVariable<byte> Locomotion = new NetworkVariable<byte>();
        public readonly NetworkVariable<byte> HeldEquipment = new NetworkVariable<byte>();
        public readonly NetworkVariable<bool> RecordingPresentation = new NetworkVariable<bool>();
        public readonly NetworkVariable<bool> HeadCameraOwned = new NetworkVariable<bool>();
        public readonly NetworkVariable<bool> RecordingHeadMounted = new NetworkVariable<bool>();
        // #404: how the host judges this player's running take right now (RecordingFeedback). Only the owner is told.
        public readonly NetworkVariable<byte> RecordingHint = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<byte> EquippedCameraTier = new NetworkVariable<byte>();
        public readonly NetworkVariable<byte> EquippedFinsLevel = new NetworkVariable<byte>();
        public readonly NetworkVariable<byte> EquippedBagLevel = new NetworkVariable<byte>();
        public readonly NetworkVariable<byte> EquippedHarpoonLevel = new NetworkVariable<byte>();
        public readonly NetworkVariable<byte> AssignedCrewRole = new NetworkVariable<byte>();
        public readonly NetworkVariable<Vector3> CurrentDriftVelocity = new NetworkVariable<Vector3>();
        public readonly NetworkVariable<byte> CurrentCrewWarning = new NetworkVariable<byte>();
        public readonly NetworkVariable<byte> TeamPingKind = new NetworkVariable<byte>();
        public readonly NetworkVariable<Vector3> TeamPingWorldPosition = new NetworkVariable<Vector3>();
        public readonly NetworkVariable<double> TeamPingExpiresAt = new NetworkVariable<double>();
        public readonly NetworkVariable<ulong> LastActionRequestId = new NetworkVariable<ulong>();
        public readonly NetworkVariable<int> LastActionResult = new NetworkVariable<int>();
        public readonly NetworkVariable<byte> LastActionKind = new NetworkVariable<byte>();
        public readonly NetworkVariable<int> RepairPartIndex = new NetworkVariable<int>(-1);
        public readonly NetworkVariable<FixedString32Bytes> SelectedShopItem = new NetworkVariable<FixedString32Bytes>();
        private ServicePointAnchor selectedShop;
        public void ClearShopSelectionServer()
        {
            if (!IsServer) return;
            SelectedShopItem.Value = default;
            selectedShop = null;
        }
        public void CancelShopSelectionLocal()
        {
            if (!IsSpawned || !IsOwner) return;
            CancelShopSelectionRpc();
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void CancelShopSelectionRpc() => ClearShopSelectionServer();
        public readonly NetworkVariable<bool> RepairPlaced = new NetworkVariable<bool>();
        public readonly NetworkVariable<int> RepairHits = new NetworkVariable<int>();
        public readonly NetworkVariable<uint> RepairStroke = new NetworkVariable<uint>();
        public bool RepairHandsBusy => RepairPartIndex.Value >= 0;

        public bool ReadKeyboard { get; set; } = true;
        public LocomotionMode CurrentLocomotion => (LocomotionMode)Locomotion.Value;
        public HeldEquipmentMode CurrentHeldEquipment => (HeldEquipmentMode)HeldEquipment.Value;
        public CameraTier CurrentCameraTier => (CameraTier)EquippedCameraTier.Value;
        public CameraTier CurrentRecordingTier => RecordingHeadMounted.Value ? HeadCameraEquipment.RecordingTier : CurrentCameraTier;
        public CrewRole CurrentCrewRole => CrewRoleEffectRules.IsValid((CrewRole)AssignedCrewRole.Value)
            ? (CrewRole)AssignedCrewRole.Value : CrewRole.None;
        public CrewWarningKind CurrentWarning => (CrewWarningKind)CurrentCrewWarning.Value;
        public PlayerEquipmentCapabilities EquipmentCapabilities => new PlayerEquipmentCapabilities(
            CurrentCameraTier, EquippedFinsLevel.Value, EquippedBagLevel.Value, EquippedHarpoonLevel.Value, HeadCameraOwned.Value);
        public PlayerPresentationState PresentationState =>
            new PlayerPresentationState(CurrentLocomotion, RepairHandsBusy
                ? (RepairPlaced.Value ? HeldEquipmentMode.RepairHammer : HeldEquipmentMode.RepairPart)
                : CurrentHeldEquipment, RecordingPresentation.Value);

        private readonly ServerInputBuffer input = new ServerInputBuffer();
        private readonly ServerActionGate actionGate = new ServerActionGate();
        private CharacterController controller;
        private NetworkTransform networkTransform;
        private NetworkSession session;
        private DiverVitalsState vitals;
        private Material bodyMaterial;
        private uint sequence;
        private ulong actionSequence;
        private ulong observedActionRequestId;
        private float actionMessageUntil;
        private float shotFeedbackUntil;
        private string actionMessage = "";
        private PlayerFeedbackCue actionCue;
        private float yaw;
        private float pitch;
        private float gravityVelocity;
        private double jumpRequestedAt = -1d;
        private float stepTravel;
        private double lastStepAt = -100d;
        private uint observedFootstep;
        private readonly RaycastHit[] stepHits = new RaycastHit[16];
        private AudioSource footstepAudio;
        private readonly AudioClip[] footstepClips = new AudioClip[5];
        private ParticleSystem footstepParticles;
        private double nextInputTime;
        private EnvironmentLocomotion environmentLocomotion = EnvironmentLocomotion.Land;
        private bool externalEnvironmentBound;
        private bool cameraOwned;
        private HeldEquipmentMode requestedEquipment = HeldEquipmentMode.Harpoon;
        private Vector3 lastPresentationPosition;
        private float visualWaterSurface=float.NaN;
        private Vector3 cameraRest;
        private bool cameraRestBound;
        private bool visualBoatSeated;
        public const float BoatSeatedVisualOffset = -.52f;
        public bool VisualBoatSeated => visualBoatSeated;
        public void SetVisualBoatSeated(bool value)
        { visualBoatSeated=value; UpdateWaterEye(); }
        public float WaterViewLift=>controller!=null && !Seated.Value && !Passive.Value
            ? SurfaceCameraRules.Lift(CurrentLocomotion,transform.position.y+
                (controller.center.y+controller.height*.5f)*transform.lossyScale.y,visualWaterSurface):0;
        public void SetVisualWaterSurface(float surface)
        {visualWaterSurface=surface;UpdateWaterEye();}
        private void UpdateWaterEye()
        {
            if(viewCamera==null)return;
            if(!cameraRestBound){cameraRest=viewCamera.transform.localPosition;cameraRestBound=true;}
            viewCamera.transform.localPosition=cameraRest+Vector3.up*(visualBoatSeated ? BoatSeatedVisualOffset : WaterViewLift);
        }

        public Vector3 RecordingEyePosition {get{UpdateWaterEye();return viewCamera != null ? viewCamera.transform.position : transform.position + Vector3.up * 1.55f;}}
        public float RecordingFieldOfView => viewCamera != null ? viewCamera.fieldOfView : 60f;
        public Vector3 RecordingForwardServer
        {
            get
            {
                if (!IsServer) return Vector3.zero;
                var frame = input.Read(Time.realtimeSinceStartupAsDouble);
                return Quaternion.Euler(frame.Pitch, frame.Yaw, 0f) * Vector3.forward;
            }
        }

        public override void OnNetworkSpawn()
        {
            // NGO can reuse this behaviour after a room restart. Do not show a
            // successful pickup/hit message or shot reticle from the previous life.
            ResetTransientActionFeedback();
            controller = GetComponent<CharacterController>();
            networkTransform = GetComponent<NetworkTransform>();
            session = NetworkManager.GetComponent<NetworkSession>();
            vitals = new DiverVitalsState(maxOxygen, maxHealth, oxygenDrainPerSecond, lowOxygenFraction);
            controller.enabled = IsServer;
            NetworkObject.DestroyWithScene = false;
            yaw = transform.eulerAngles.y;
            lastPresentationPosition = transform.position;
            stepTravel = 0f; lastStepAt = -100d;
            observedFootstep = FootstepPulse.Value;

            if (presentationView == null) presentationView = GetComponent<PlayerPresentationView>();
            if (presentationView == null) presentationView = gameObject.AddComponent<PlayerPresentationView>();
            presentationView.BindFallback(bodyRenderer);

            if (IsServer)
            {
                actionGate.Reset();
                LandAirPresentation.Value = (byte)LandAirPhase.Grounded;
                ClearShopSelectionServer();
                Seated.Value = false;
                RecordingPresentation.Value = false;
                EquippedCameraTier.Value = (byte)CameraTier.None;
                HeadCameraOwned.Value = false;
                RecordingHeadMounted.Value = false;
                EquippedFinsLevel.Value = 0;
                EquippedBagLevel.Value = 0;
                EquippedHarpoonLevel.Value = 0;
                AssignedCrewRole.Value = (byte)CrewRole.None;
                CurrentDriftVelocity.Value = Vector3.zero;
                CurrentCrewWarning.Value = (byte)CrewWarningKind.None;
                TeamPingKind.Value = (byte)CrewPingKind.None;
                TeamPingWorldPosition.Value = Vector3.zero;
                TeamPingExpiresAt.Value = 0d;
                environmentLocomotion = EnvironmentLocomotion.Land;
                externalEnvironmentBound = false;
                cameraOwned = false;
                requestedEquipment = HeldEquipmentMode.Harpoon;
                PublishVitals();
                PublishPresentationServer();
                LastActionRequestId.Value = 0;
                LastActionResult.Value = (int)PlayerActionResult.Accepted;
                LastActionKind.Value = 0;
            }

            if (viewCamera != null)
            {
                viewCamera.enabled = IsOwner;
                var listener = viewCamera.GetComponent<AudioListener>();
                if (listener != null) listener.enabled = IsOwner;
            }

            EnsureFeedbackAudio();
            if (lowOxygenLoop != null)
            {
                lowOxygenLoop.loop = true;
                lowOxygenLoop.playOnAwake = false;
                if (!IsOwner && lowOxygenLoop.isPlaying) lowOxygenLoop.Stop();
            }

            if (bodyRenderer != null)
            {
                bodyMaterial = bodyRenderer.material;
                bodyMaterial.color = Color.HSVToRGB((OwnerClientId * 0.23f) % 1f, 0.65f, 0.95f);
                if (IsOwner) bodyRenderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
            if (GetComponent<RepairCarryView>() == null) gameObject.AddComponent<RepairCarryView>();
            // First-session guidance is owner-only, local, and has no network/save authority.
            if (IsOwner && GetComponent<FirstSessionObjectiveView>() == null)
                gameObject.AddComponent<FirstSessionObjectiveView>();
            session.Register(this);
        }

        private void Update()
        {
            if (!IsSpawned) return;
            UpdateWaterEye();
            UpdatePresentationView();
            ObserveFootstep();
            if (!IsOwner) return;

            UpdateLowOxygenFeedback();
            ObserveActionFeedback();
            if (!ReadKeyboard) return;

            if (Input.GetKeyDown(KeyCode.F1)) SetLookCaptured(Cursor.lockState != CursorLockMode.Locked);
            if (Input.GetKeyDown(KeyCode.Escape)) SetLookCaptured(false);
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                yaw += Input.GetAxisRaw("Mouse X") * 2f;
                pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 2f, -85f, 85f);
                if (Application.isFocused && !Passive.Value)
                {
                    if (Input.GetKeyDown(KeyCode.Space) && CurrentLocomotion == LocomotionMode.Land)
                        SubmitJumpLocal();
                    if (Input.GetMouseButtonDown(0))
                    {
                        if (RepairPlaced.Value) SubmitRepairHammerLocal();
                        else if (!RepairHandsBusy && CurrentHeldEquipment == HeldEquipmentMode.Harpoon) SubmitHarpoonLocal();
                    }
                    if (Input.GetKeyDown(KeyCode.Q) && RepairHandsBusy) SubmitRepairCancelLocal();
                    if (Input.GetKeyDown(KeyCode.E)) SubmitPickupLocal();
                    if (Input.GetKeyDown(KeyCode.F)) SubmitServiceInteractionLocal();
                    if (Input.GetKeyDown(KeyCode.Alpha1)) SetHeldEquipmentLocal(HeldEquipmentMode.Harpoon);
                    if (Input.GetKeyDown(KeyCode.Alpha2)) SetHeldEquipmentLocal(HeldEquipmentMode.Camera);
                    // G is reserved for boat disembark; use Y for interest pings.
                    if (Input.GetKeyDown(KeyCode.Y)) SubmitTeamPingLocal(CrewPingKind.Interest);
                    if (Input.GetKeyDown(KeyCode.H)) SubmitTeamPingLocal(CrewPingKind.Danger);
                    if (Input.GetKeyDown(KeyCode.T)) SubmitTeamPingLocal(CrewPingKind.Return);
                }
            }

            if (Time.unscaledTimeAsDouble < nextInputTime) return;
            nextInputTime = Time.unscaledTimeAsDouble + 1.0 / 30;
            var move = Vector3.zero;
            if (!Passive.Value && Cursor.lockState == CursorLockMode.Locked && Application.isFocused)
            {
                move.x = (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0);
                move.z = (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0);
                move.y = (Input.GetKey(KeyCode.Space) ? 1 : 0) - (Input.GetKey(KeyCode.LeftControl) ? 1 : 0);
            }
            SubmitLocalInput(move, yaw, pitch);
        }

        public void SetLookCaptured(bool captured)
        {
            if (!IsOwner) return;
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
        }

        public void SubmitRepairHammerLocal() => SubmitRepairLocal(BoatRepairCommand.Hammer);
        public void SubmitRepairCancelLocal() => SubmitRepairLocal(BoatRepairCommand.Cancel);
        private void SubmitRepairLocal(BoatRepairCommand command)
        {
            if (!IsSpawned || !IsOwner || !NetworkManager.IsConnectedClient) return;
            var request = ++actionSequence;
            if (IsServer) HandleRepair(command, request);
            else RepairRpc((byte)command, request);
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void RepairRpc(byte command, ulong request) => HandleRepair((BoatRepairCommand)command, request);

        private void HandleRepair(BoatRepairCommand command, ulong request)
        {
            if (!IsServer) return;
            var gate = actionGate.TryAccept(request, PlayerActionKind.Repair, Time.realtimeSinceStartupAsDouble, .05);
            if (gate != PlayerActionResult.Accepted) { PublishAction(request, PlayerActionKind.Repair, gate); return; }
            var index = RepairPartIndex.Value;
            if (command != BoatRepairCommand.Cancel && command != BoatRepairCommand.Hammer)
            { PublishAction(request, PlayerActionKind.Repair, PlayerActionResult.InvalidTarget); return; }
            if (command == BoatRepairCommand.Hammer && (!TryRepairSlotAim(out var aimed) || aimed != index))
            { PublishAction(request, PlayerActionKind.Repair, PlayerActionResult.InvalidTarget); return; }
            var result = BoatRepairActions.Request(new PlayerId(OwnerClientId), command, index, request);
            if (command == BoatRepairCommand.Hammer && result.Accepted) RepairStroke.Value++;
            PublishAction(request, PlayerActionKind.Repair, result.Accepted ? PlayerActionResult.Accepted : PlayerActionResult.Rejected);
        }

        public bool TryRepairSlotAim(out int index)
        {
            index = -1;
            if (!IsServer) return false;
            var frame = input.Read(Time.realtimeSinceStartupAsDouble);
            var origin = RecordingEyePosition;
            var hits = Physics.RaycastAll(origin, Quaternion.Euler(frame.Pitch, frame.Yaw, 0f) * Vector3.forward,
                pickupRange, ~0, QueryTriggerInteraction.Collide);
            var collider = PickupRaycastRules.SelectFirstPickupOrBlocker(hits, controller);
            var slot = collider != null ? FindTarget<IBoatRepairSlot>(collider) : null;
            if (slot == null) return false;
            index = slot.PartIndex; return true;
        }

        public void PublishRepairWork(int part, bool placed, int hits)
        {
            if (!IsServer) return;
            RepairPartIndex.Value = part; RepairPlaced.Value = placed; RepairHits.Value = hits;
        }

        // Kept for P1 callers/tests; P2 adds pitch so host can authoritatively raycast harpoon/pickup.
        public void SubmitLocalInput(Vector3 move, float lookYaw) => SubmitLocalInput(move, lookYaw, pitch);

        public void SubmitLocalInput(Vector3 move, float lookYaw, float lookPitch)
        {
            if (!IsSpawned || !IsOwner || !NetworkManager.IsConnectedClient) return;
            yaw = lookYaw;
            pitch = lookPitch;
            var frame = new PlayerInputFrame { Sequence = ++sequence, Move = move, Yaw = lookYaw, Pitch = lookPitch };
            if (IsServer) input.Accept(frame, Time.realtimeSinceStartupAsDouble);
            else MoveRpc(frame);
        }

        public void SubmitJumpLocal()
        {
            if (!IsSpawned || !IsOwner || !NetworkManager.IsConnectedClient ||
                CurrentLocomotion != LocomotionMode.Land) return;
            if (IsServer) RequestJumpServer();
            else JumpRpc();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void JumpRpc() => RequestJumpServer();

        private void RequestJumpServer()
        {
            if (!IsSpawned || !IsServer || session == null || session.IsSceneLoading ||
                controller == null || !controller.enabled ||
                !LandJumpRules.CanJump(CurrentLocomotion, controller.isGrounded,
                    RepairHandsBusy, DayLock.IsLocked, gravityVelocity)) return;
            jumpRequestedAt = Time.realtimeSinceStartupAsDouble;
        }

        public void SubmitHarpoonLocal()
        {
            if (!IsSpawned || !IsOwner || !NetworkManager.IsConnectedClient ||
                CurrentHeldEquipment != HeldEquipmentMode.Harpoon) return;
            shotFeedbackUntil = Time.unscaledTime + 0.14f;
            PlayOneShot(harpoonShotClip);
            var requestId = ++actionSequence;
            if (IsServer) HandleHarpoon(requestId);
            else HarpoonRpc(requestId);
        }

        public void SubmitPickupLocal()
        {
            if (!IsSpawned || !IsOwner || !NetworkManager.IsConnectedClient) return;
            var requestId = ++actionSequence;
            if (IsServer) HandlePickup(requestId);
            else PickupRpc(requestId);
        }

        public void SubmitServiceInteractionLocal()
        {
            if (!IsSpawned || !IsOwner || !NetworkManager.IsConnectedClient) return;
            var requestId = ++actionSequence;
            if (IsServer) HandleServiceInteraction(requestId);
            else ServiceInteractionRpc(requestId);
        }

        public void SetHeldEquipmentLocal(HeldEquipmentMode mode)
        {
            if (!IsSpawned || !IsOwner || !NetworkManager.IsConnectedClient) return;
            if (IsServer) ApplyHeldEquipmentRequestServer(mode);
            else SetHeldEquipmentRpc((byte)mode);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
        private void MoveRpc(PlayerInputFrame frame) => input.Accept(frame, Time.realtimeSinceStartupAsDouble);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void HarpoonRpc(ulong requestId) => HandleHarpoon(requestId);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void PickupRpc(ulong requestId) => HandlePickup(requestId);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ServiceInteractionRpc(ulong requestId) => HandleServiceInteraction(requestId);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SetHeldEquipmentRpc(byte mode) => ApplyHeldEquipmentRequestServer((HeldEquipmentMode)mode);

        private void FixedUpdate()
        {
            if (IsSpawned && IsServer && session != null && session.IsSceneLoading)
            {
                ClearShopSelectionServer();
                LandAirPresentation.Value = (byte)LandAirPhase.Grounded;
                stepTravel = 0f;
                jumpRequestedAt = -1d;
                gravityVelocity = 0f;
            }
            if (!IsSpawned || !IsServer || session == null || session.IsSceneLoading) return;
            var now = Time.realtimeSinceStartupAsDouble;
            var frame = input.Read(now);
            if (SelectedShopItem.Value.Length > 0 && (selectedShop == null || session.DiveActive ||
                Passive.Value || Seated.Value || RepairHandsBusy || DayLock.IsLocked ||
                !CanKeepShopSelection(transform.position))) ClearShopSelectionServer();
            transform.rotation = Quaternion.Euler(0, frame.Yaw, 0);

            if (!externalEnvironmentBound)
            {
                // Compatibility fallback until Utku's P3.1 World classifier is bound by Composition.
                // Once SetEnvironmentLocomotionServer is called, this legacy query stops being an authority.
                environmentLocomotion = SwimVolume.Contains(transform.position + Vector3.up * 0.9f)
                    ? EnvironmentLocomotion.Underwater
                    : EnvironmentLocomotion.Land;
            }

            var locomotion = PlayerPresentationRules.ResolveLocomotion(environmentLocomotion, Seated.Value, Passive.Value);
            Locomotion.Value = (byte)locomotion;
            Swimming.Value = PlayerPresentationRules.IsSwimming(locomotion);
            HeldEquipment.Value = (byte)PlayerPresentationRules.ResolveHeldEquipment(
                session.DiveActive, Passive.Value, requestedEquipment, RecordingPresentation.Value, cameraOwned, RecordingHeadMounted.Value);

            var oxygenSeconds = Time.fixedDeltaTime *
                CrewRoleEffectRules.ResolveOxygenDrainMultiplier(CurrentCrewRole);
            vitals.Tick(oxygenSeconds,
                session.DiveActive && PlayerPresentationRules.DrainsOxygen(locomotion));
            PublishVitals();

            var jump = LandJumpRules.IsFresh(jumpRequestedAt, now) &&
                LandJumpRules.CanJump(locomotion, controller.isGrounded, RepairHandsBusy,
                    DayLock.IsLocked, gravityVelocity);
            jumpRequestedAt = -1d; // consume once, even if the state changed
            var move = PlayerPresentationRules.FilterMoveInput(locomotion, frame.Move);
            move = Quaternion.Euler(0, frame.Yaw, 0) * move;
            var swimming = PlayerPresentationRules.IsSwimming(locomotion);
            var effectiveSwimSpeed = P4EquipmentEffectRules.ResolveSwimSpeed(swimSpeed, EquippedFinsLevel.Value);
            var velocity = move * (swimming ? effectiveSwimSpeed : walkSpeed);
            if (swimming)
            {
                velocity += CrewEnvironmentRules.SanitizeCurrent(CurrentDriftVelocity.Value);
                gravityVelocity = 0;
            }
            else if (locomotion == LocomotionMode.Land)
            {
                gravityVelocity = LandJumpRules.StepVelocity(gravityVelocity, controller.isGrounded,
                    jump, jumpHeight, Time.fixedDeltaTime);
                velocity.y = gravityVelocity;
            }
            else
            {
                gravityVelocity = 0;
                velocity = Vector3.zero;
            }
            var beforeMove = transform.position;
            var groundedBefore = controller.isGrounded;
            var collision = controller.Move(velocity * Time.fixedDeltaTime);
            UpdateFootstepServer(locomotion, groundedBefore && controller.isGrounded && !jump,
                Vector3.ProjectOnPlane(transform.position - beforeMove, Vector3.up).magnitude, now);
            if (locomotion == LocomotionMode.Land && (collision & CollisionFlags.Above) != 0 && gravityVelocity > 0f)
                gravityVelocity = 0f;
            LandAirPresentation.Value = (byte)PlayerPresentationRules.ResolveLandAirPhase(
                CurrentLocomotion, controller.isGrounded && !jump, gravityVelocity);
        }

        private void UpdateFootstepServer(LocomotionMode mode, bool grounded, float travelled, double now)
        {
            if (!FootstepRules.Advance(ref stepTravel, mode, grounded,
                Passive.Value || Seated.Value || RepairHandsBusy || DayLock.IsLocked, travelled, now - lastStepAt)) return;
            var bounds = controller.bounds;
            var origin = new Vector3(bounds.center.x, bounds.min.y + .3f, bounds.center.z);
            var count = Physics.RaycastNonAlloc(origin, Vector3.down, stepHits, .65f, ~0, QueryTriggerInteraction.Ignore);
            if (count >= stepHits.Length) return;
            RaycastHit best = default;
            var nearest = float.PositiveInfinity;
            for (var i = 0; i < count; i++)
            {
                var hit = stepHits[i];
                if (hit.collider == null || hit.normal.y < .5f || hit.distance >= nearest ||
                    hit.collider.GetComponentInParent<NetworkPlayer>() != null) continue;
                best = hit; nearest = hit.distance;
            }
            if (best.collider == null) return;
            var renderer = best.collider.GetComponent<Renderer>();
            var material = renderer != null ? renderer.sharedMaterial : null;
            // Use the existing visual water reference only for shore/sand;
            // the authoritative locomotion gate still prevents swimming footsteps.
            var wet = !float.IsNaN(visualWaterSurface) && !float.IsInfinity(visualWaterSurface) &&
                best.point.y <= visualWaterSurface + .35f;
            var surface = FootstepRules.Classify(best.collider.name, material != null ? material.name : "", wet);
            lastStepAt = now;
            FootstepPulse.Value = FootstepRules.NextPulse(FootstepPulse.Value, surface);
        }

        private void ObserveFootstep()
        {
            var pulse = FootstepPulse.Value;
            if (pulse == observedFootstep) return;
            observedFootstep = pulse; // no replay/backlog on join or packet coalescing
            if (CurrentLocomotion != LocomotionMode.Land || Passive.Value || Seated.Value ||
                SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var surface = FootstepRules.SurfaceOf(pulse);
            var index = (int)surface;
            if (index < 1 || index >= footstepClips.Length) return;
            if (footstepAudio == null)
            {
                var source = new GameObject("SurfaceFootstepAudio");
                source.transform.SetParent(transform, false);
                footstepAudio = source.AddComponent<AudioSource>();
                footstepAudio.playOnAwake = false;
                footstepAudio.spatialBlend = 1f;
                footstepAudio.rolloffMode = AudioRolloffMode.Linear;
                footstepAudio.minDistance = 1.2f;
                footstepAudio.maxDistance = 14f;
            }
            if (footstepClips[index] == null) footstepClips[index] = MakeFootstepClip(surface);
            footstepAudio.pitch = 1f + ((pulse >> 3) % 5) * .035f - .07f;
            footstepAudio.PlayOneShot(footstepClips[index], IsOwner ? .48f : .62f);
            if (surface == FootstepSurface.Sand || surface == FootstepSurface.WetSand)
                EmitFootstepParticles(surface);
        }

        private void EmitFootstepParticles(FootstepSurface surface)
        {
            if (footstepParticles == null)
            {
                var material = Resources.Load<Material>("OceanParticles");
                if (material == null) return;
                var child = new GameObject("SurfaceFootstepParticles");
                child.transform.SetParent(transform, false);
                footstepParticles = child.AddComponent<ParticleSystem>();
                var main = footstepParticles.main;
                main.playOnAwake = false; main.loop = true;
                main.startLifetime = .35f; main.startSize = .045f;
                main.startSpeed = 0f; main.maxParticles = 24;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.gravityModifier = .5f;
                var emission = footstepParticles.emission; emission.enabled = false;
                var shape = footstepParticles.shape; shape.enabled = false;
                var renderer = footstepParticles.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
                footstepParticles.Play();
            }
            var tint = surface == FootstepSurface.WetSand ? new Color(.62f,.82f,.86f,.55f) : new Color(.78f,.65f,.43f,.45f);
            var origin = transform.position + Vector3.up * .04f;
            for (var i = 0; i < 5; i++)
            {
                var angle = i * 2.39996f;
                var spread = new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
                footstepParticles.Emit(new ParticleSystem.EmitParams
                {
                    position = origin + spread * .12f,
                    velocity = spread * .35f + Vector3.up * .35f,
                    startColor = tint
                }, 1);
            }
        }

        private static AudioClip MakeFootstepClip(FootstepSurface surface)
        {
            // Small original synthesized placeholders, one lazy clip per surface per player.
            const int rate = 22050;
            var samples = new float[rate / 5];
            var random = new System.Random(353 + (int)surface);
            var low = 0f;
            var decay = surface == FootstepSurface.Wood ? 27f : surface == FootstepSurface.Stone ? 38f : 19f;
            var resonance = surface == FootstepSurface.Wood ? 185f : surface == FootstepSurface.Stone ? 320f : 90f;
            for (var i = 0; i < samples.Length; i++)
            {
                var t = i / (float)rate;
                var noise = (float)(random.NextDouble() * 2d - 1d);
                low = Mathf.Lerp(low, noise, surface == FootstepSurface.Sand ? .35f : .12f);
                var impact = Mathf.Sin(t * resonance * 2f * Mathf.PI) * Mathf.Exp(-t * 60f);
                var texture = surface == FootstepSurface.Stone ? noise * .6f :
                    surface == FootstepSurface.Wood ? low * .6f :
                    surface == FootstepSurface.WetSand ? low * .85f + noise * .1f : low * .65f;
                samples[i] = (texture + impact * .32f) * Mathf.Min(1f,t*250f) * Mathf.Exp(-t*decay);
            }
            var clip = AudioClip.Create("Footstep_" + surface, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public void SetEnvironmentLocomotionServer(EnvironmentLocomotion mode)
        {
            if (!IsServer) return;
            if (mode != EnvironmentLocomotion.Land && mode != EnvironmentLocomotion.Surface &&
                mode != EnvironmentLocomotion.Underwater) return;
            externalEnvironmentBound = true;
            environmentLocomotion = mode;
            PublishPresentationServer();
        }

        public void ReleaseEnvironmentLocomotionServer()
        {
            if (!IsServer) return;
            externalEnvironmentBound = false;
        }

        // Mert owns role selection/save/UI. This is the host-only effect seam he calls after
        // validating a town role choice or restoring the saved role. It replaces the role; it
        // never adds a modifier to the previous one.
        public bool ApplyCrewRoleServer(CrewRole role)
        {
            if (!IsServer || !CrewRoleEffectRules.IsValid(role)) return false;
            if (session != null && session.DiveActive) return false;
            var next = (byte)role;
            if (AssignedCrewRole.Value == next) return false;
            AssignedCrewRole.Value = next;
            return true;
        }

        // Utku owns the current/weather read model. Composition samples it on the host and writes
        // only this sanitized result; clients never author a drift vector or warning.
        public void SetCrewEnvironmentServer(Vector3 driftMetresPerSecond, CrewWarningKind warning)
        {
            if (!IsServer) return;
            CurrentDriftVelocity.Value = CrewEnvironmentRules.SanitizeCurrent(driftMetresPerSecond);
            CurrentCrewWarning.Value = warning == CrewWarningKind.LocalCurrent ||
                                       warning == CrewWarningKind.Windy ||
                                       warning == CrewWarningKind.ReturnRecommended
                ? (byte)warning
                : (byte)CrewWarningKind.None;
        }

        public void ClearCrewEnvironmentServer() =>
            SetCrewEnvironmentServer(Vector3.zero, CrewWarningKind.None);

        public void SubmitTeamPingLocal(CrewPingKind kind)
        {
            if (!IsSpawned || !IsOwner || kind == CrewPingKind.None) return;
            if (IsServer) HandleTeamPing(kind);
            else TeamPingRpc((byte)kind);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TeamPingRpc(byte kind) => HandleTeamPing((CrewPingKind)kind);

        private void HandleTeamPing(CrewPingKind kind)
        {
            if (!IsServer || session == null || !session.DiveActive ||
                (kind != CrewPingKind.Return && kind != CrewPingKind.Interest && kind != CrewPingKind.Danger))
                return;

            // Position is the server transform. No client-supplied coordinates exist in this path.
            TeamPingKind.Value = (byte)kind;
            TeamPingWorldPosition.Value = transform.position;
            var lifetime = CrewRoleEffectRules.ResolvePingLifetime(20f, CurrentCrewRole);
            TeamPingExpiresAt.Value = NetworkManager.ServerTime.Time + lifetime;
        }

        public bool TryGetActiveTeamPing(out CrewPingKind kind, out Vector3 worldPosition)
        {
            kind = (CrewPingKind)TeamPingKind.Value;
            worldPosition = TeamPingWorldPosition.Value;
            if (kind == CrewPingKind.None || NetworkManager == null || !NetworkManager.IsListening ||
                TeamPingExpiresAt.Value <= NetworkManager.ServerTime.Time)
            {
                kind = CrewPingKind.None;
                worldPosition = default;
                return false;
            }
            return true;
        }

        public void SetSeatedServer(bool seated)
        {
            if (!IsServer) return;
            Seated.Value = seated;
            if (seated)
            {
                input.ClearMotion();
                jumpRequestedAt = -1d;
                gravityVelocity = 0f;
            }
            PublishPresentationServer();
        }

        public void SetRecordingPresentationServer(bool active, bool headMounted = false)
        {
            if (!IsServer) return;
            if (active && (headMounted ? !HeadCameraOwned.Value : !cameraOwned))
            {
                RecordingHeadMounted.Value = false;
                RecordingPresentation.Value = false;
                if (requestedEquipment == HeldEquipmentMode.Camera && !cameraOwned)
                    requestedEquipment = HeldEquipmentMode.Harpoon;
                PublishPresentationServer();
                return;
            }

            RecordingHeadMounted.Value = active && headMounted;
            RecordingPresentation.Value = active;
            if (active && !headMounted) requestedEquipment = HeldEquipmentMode.Camera;
            PublishPresentationServer();
        }

        private void ApplyHeldEquipmentRequestServer(HeldEquipmentMode mode)
        {
            if (!IsServer) return;
            if (RepairHandsBusy) return;
            if (mode != HeldEquipmentMode.None && mode != HeldEquipmentMode.Harpoon && mode != HeldEquipmentMode.Camera)
                return;
            if (mode == HeldEquipmentMode.Camera && !cameraOwned) return;
            requestedEquipment = mode;
            PublishPresentationServer();
        }

        private void PublishPresentationServer()
        {
            if (!IsServer) return;
            var locomotion = PlayerPresentationRules.ResolveLocomotion(environmentLocomotion, Seated.Value, Passive.Value);
            Locomotion.Value = (byte)locomotion;
            Swimming.Value = PlayerPresentationRules.IsSwimming(locomotion);
            if (locomotion != LocomotionMode.Land)
                LandAirPresentation.Value = (byte)LandAirPhase.Grounded;
            var diveActive = session != null && session.DiveActive;
            HeldEquipment.Value = (byte)PlayerPresentationRules.ResolveHeldEquipment(
                diveActive, Passive.Value, requestedEquipment, RecordingPresentation.Value, cameraOwned, RecordingHeadMounted.Value);
        }

        private void UpdatePresentationView()
        {
            if (presentationView == null) return;
            var delta = transform.position - lastPresentationPosition;
            lastPresentationPosition = transform.position;
            var planar = Vector3.ProjectOnPlane(delta, Vector3.up).magnitude;
            var effectiveSwimSpeed = P4EquipmentEffectRules.ResolveSwimSpeed(swimSpeed, EquippedFinsLevel.Value);
            var referenceSpeed = PlayerPresentationRules.IsSwimming(CurrentLocomotion) ? effectiveSwimSpeed : walkSpeed;
            var normalizedSpeed = Time.deltaTime > 0.0001f
                ? Mathf.Clamp01(planar / Time.deltaTime / Mathf.Max(0.01f, referenceSpeed))
                : 0f;
            presentationView.Apply(IsOwner, PresentationState, normalizedSpeed);
        }

        private void HandleHarpoon(ulong requestId)
        {
            if (!IsServer) return;
            if (RepairHandsBusy) { PublishAction(requestId, PlayerActionKind.Harpoon, PlayerActionResult.InvalidState); return; }
            var kind = PlayerActionKind.Harpoon;
            var effectiveCooldown = CrewRoleEffectRules.ResolveHarpoonCooldown(
                P4EquipmentEffectRules.ResolveHarpoonCooldown(harpoonCooldown, EquippedHarpoonLevel.Value),
                CurrentCrewRole);
            var result = actionGate.TryAccept(requestId, kind,
                Time.realtimeSinceStartupAsDouble, effectiveCooldown);
            if (result != PlayerActionResult.Accepted)
            {
                PublishAction(requestId, kind, result);
                return;
            }
            if (session == null || !PlayerPresentationRules.CanUseHarpoon(session.DiveActive, Passive.Value,
                    CurrentLocomotion, CurrentHeldEquipment))
            {
                PublishAction(requestId, kind, PlayerActionResult.InvalidState);
                return;
            }

            var frame = input.Read(Time.realtimeSinceStartupAsDouble);
            var origin = RecordingEyePosition;
            var direction = Quaternion.Euler(frame.Pitch, frame.Yaw, 0f) * Vector3.forward;
            var effectiveRange = CrewRoleEffectRules.ResolveHarpoonRange(
                P4EquipmentEffectRules.ResolveHarpoonRange(harpoonRange, EquippedHarpoonLevel.Value),
                CurrentCrewRole);
            if (!EyeRay.Raycast(origin, direction, Mathf.Max(0.1f, effectiveRange), QueryTriggerInteraction.Ignore, controller, out var hit))
            {
                PublishAction(requestId, kind, PlayerActionResult.InvalidTarget);
                return;
            }

            var target = FindTarget<IHarpoonTarget>(hit.collider);
            var effectiveDamage = CrewRoleEffectRules.ResolveHarpoonDamage(
                P4EquipmentEffectRules.ResolveHarpoonDamage(harpoonDamage, EquippedHarpoonLevel.Value),
                CurrentCrewRole);
            result = target == null
                ? PlayerActionResult.InvalidTarget
                : target.TryApplyHarpoonHit(new HarpoonHit(new PlayerId(OwnerClientId), requestId, Mathf.Max(0f, effectiveDamage)));
            PublishAction(requestId, kind, result);
            Debug.DrawRay(origin, direction * hit.distance, result == PlayerActionResult.Accepted ? Color.green : Color.yellow, 0.4f);
        }

        private void HandlePickup(ulong requestId)
        {
            if (!IsServer) return;
            var kind = PlayerActionKind.Pickup;
            var result = actionGate.TryAccept(requestId, kind,
                Time.realtimeSinceStartupAsDouble, pickupCooldown);
            if (result != PlayerActionResult.Accepted)
            {
                PublishAction(requestId, kind, result);
                return;
            }
            if (session == null || !PickupRaycastRules.CanPickup(session.Status == ConnectionStatus.Connected,
                    session.IsSceneLoading, Passive.Value, DayLock.IsLocked, session.DiveActive, repairPart: true))
            {
                PublishAction(requestId, kind, PlayerActionResult.InvalidState);
                return;
            }

            var frame = input.Read(Time.realtimeSinceStartupAsDouble);
            var origin = RecordingEyePosition;
            var direction = Quaternion.Euler(frame.Pitch, frame.Yaw, 0f) * Vector3.forward;
            // BoatPartAnchor uses a trigger so E-pickup must include triggers. Resolve the full hit stack so
            // ambient trigger volumes (notably SwimVolume) cannot consume the ray before a real pickup target,
            // while non-trigger geometry still acts as a hard line-of-sight blocker.
            var hits = Physics.RaycastAll(origin, direction, Mathf.Max(0.1f, pickupRange), ~0, QueryTriggerInteraction.Collide);
            var pickupCollider = PickupRaycastRules.SelectFirstPickupOrBlocker(hits, controller);
            if (pickupCollider == null)
            {
                PublishAction(requestId, kind, PlayerActionResult.InvalidTarget);
                return;
            }

            var playerId = new PlayerId(OwnerClientId);
            var repairSlot = FindTarget<IBoatRepairSlot>(pickupCollider);
            if (repairSlot != null)
            {
                var placed = BoatRepairActions.Request(playerId, BoatRepairCommand.Place, repairSlot.PartIndex, requestId);
                PublishAction(requestId, PlayerActionKind.Repair, placed.Accepted ? PlayerActionResult.Accepted : PlayerActionResult.Rejected);
                return;
            }
            var catchTarget = FindTarget<ICatchPickupTarget>(pickupCollider);
            if (catchTarget != null)
            {
                result = !RepairHandsBusy && PickupRaycastRules.CanPickup(session.Status == ConnectionStatus.Connected,
                    session.IsSceneLoading, Passive.Value, DayLock.IsLocked, session.DiveActive, repairPart: false)
                    ? catchTarget.TryPickup(playerId, requestId)
                    : PlayerActionResult.InvalidState;
            }
            else
            {
                var boatPart = FindTarget<IBoatPartPickupTarget>(pickupCollider);
                if (boatPart == null || !BoatRepairParts.IsPart(boatPart.PartId))
                {
                    result = PlayerActionResult.InvalidTarget;
                }
                else
                {
                    kind = PlayerActionKind.Repair;
                    var index = 0;
                    while (index < BoatRepairParts.All.Count && BoatRepairParts.All[index] != boatPart.PartId) index++;
                    var transaction = BoatRepairActions.Request(playerId, BoatRepairCommand.Grab, index, requestId);
                    result = transaction.Accepted
                        ? PlayerActionResult.Accepted
                        : transaction.ReasonCode switch
                        {
                            "InvalidState" => PlayerActionResult.InvalidState,
                            "InvalidTarget" => PlayerActionResult.InvalidTarget,
                            _ => PlayerActionResult.Rejected
                        };
                }
            }

            PublishAction(requestId, kind, result);
        }

        private bool CanKeepShopSelection(Vector3 feet)
        {
            if (selectedShop == null) return false;
            var store = selectedShop.GetComponent<EquipmentStoreAreaAnchor>();
            return store != null && store.StoreRoot != null
                ? store.ContainsCustomer(feet)
                : (feet - selectedShop.WorldPosition).sqrMagnitude <= 25f;
        }

        private void HandleServiceInteraction(ulong requestId)
        {
            if (!IsServer) return;
            var kind = PlayerActionKind.ServiceInteraction;
            var result = actionGate.TryAccept(requestId, kind,
                Time.realtimeSinceStartupAsDouble, serviceInteractionCooldown);
            if (result != PlayerActionResult.Accepted)
            {
                PublishAction(requestId, kind, result);
                return;
            }

            if (session == null || session.DiveActive || Passive.Value)
            {
                PublishAction(requestId, kind, PlayerActionResult.InvalidState);
                return;
            }

            var frame = input.Read(Time.realtimeSinceStartupAsDouble);
            var origin = RecordingEyePosition;
            var direction = Quaternion.Euler(frame.Pitch, frame.Yaw, 0f) * Vector3.forward;
            if (!EyeRay.Raycast(origin, direction, Mathf.Max(0.1f, serviceInteractionRange),
                    QueryTriggerInteraction.Collide, controller, out var hit))
            {
                PublishAction(requestId, kind, PlayerActionResult.InvalidTarget);
                return;
            }

            var shelf = hit.collider.GetComponentInParent<ShopShelfAnchor>();
            if (shelf != null)
            {
                var available = !session.IsSceneLoading && !Seated.Value && !RepairHandsBusy &&
                    !DayLock.IsLocked && !RecordingPresentation.Value;
                result = shelf.CanSelect(transform.position, available)
                    ? PlayerActionResult.Accepted : PlayerActionResult.InvalidTarget;
                if (result == PlayerActionResult.Accepted)
                {
                    selectedShop = shelf.Shop;
                    SelectedShopItem.Value = new FixedString32Bytes(shelf.ItemId);
                }
                PublishAction(requestId, kind, result);
                return;
            }
            var cashier = hit.collider.GetComponentInParent<EquipmentStoreCashierTarget>();
            var target = cashier != null ? cashier.Shop : hit.collider.GetComponentInParent<ServicePointAnchor>();
            if (target == null)
            {
                PublishAction(requestId, kind, PlayerActionResult.InvalidTarget);
                return;
            }

            var definition = target.Definition;
            // On an authored store, the player actually aims at the cash
            // counter inside the building, not the old street service marker.
            // Same host gate, real eye ray and no new purchase authority.
            var interactionPosition = cashier != null ? cashier.transform.position : target.WorldPosition;
            result = ServiceInteractionRules.Validate(definition, transform.position, interactionPosition,
                hasClearLineOfSight: true);
            if (result == PlayerActionResult.Accepted)
                result = ServiceInteractionAuthority.TryInteract(new PlayerId(OwnerClientId), definition, requestId);

            PublishAction(requestId, kind, result);
        }

        private static T FindTarget<T>(Collider collider) where T : class
        {
            if (collider == null) return null;
            var behaviours = collider.GetComponentsInParent<MonoBehaviour>(true);
            foreach (var behaviour in behaviours)
                if (behaviour is T target) return target;
            return null;
        }

        private void PublishAction(ulong requestId, PlayerActionKind kind, PlayerActionResult result)
        {
            if (requestId < LastActionRequestId.Value) return;
            // Request id is written last so owner-side observation sees the matching kind/result.
            LastActionKind.Value = (byte)kind;
            LastActionResult.Value = (int)result;
            LastActionRequestId.Value = requestId;
        }

        // Mert owns purchase/loadout state; Mehmet owns the diver stat effect. This method is
        // host-only, player-scoped and always recomputes from serialized base values. Duplicate
        // loadout delivery or save/load restoration therefore cannot stack any P4 equipment bonus.
        public bool ApplyLoadoutServer(LoadoutState loadout, EquipmentDefinition[] equippedDefinitions)
        {
            if (!IsServer || vitals == null || loadout.PlayerId.Value != OwnerClientId) return false;
            if (session != null && session.DiveActive) return false;

            var player = new PlayerId(OwnerClientId);
            var resolvedOxygen = DiverEquipmentRules.ResolveMaxOxygen(maxOxygen, player, loadout, equippedDefinitions);
            var capabilities = DiverEquipmentRules.ResolveCapabilities(player, loadout, equippedDefinitions);

            var nextCameraTier = (byte)capabilities.CameraTier;
            var nextFinsLevel = LevelByte(capabilities.FinsLevel);
            var nextBagLevel = LevelByte(capabilities.BagLevel);
            var nextHarpoonLevel = LevelByte(capabilities.HarpoonLevel);
            var capabilitiesChanged = HeadCameraOwned.Value != capabilities.HasHeadCamera ||
                                      EquippedCameraTier.Value != nextCameraTier ||
                                      EquippedFinsLevel.Value != nextFinsLevel ||
                                      EquippedBagLevel.Value != nextBagLevel ||
                                      EquippedHarpoonLevel.Value != nextHarpoonLevel;

            EquippedCameraTier.Value = nextCameraTier;
            EquippedFinsLevel.Value = nextFinsLevel;
            EquippedBagLevel.Value = nextBagLevel;
            EquippedHarpoonLevel.Value = nextHarpoonLevel;
            cameraOwned = capabilities.HasCamera;
            HeadCameraOwned.Value = capabilities.HasHeadCamera;

            if ((!RecordingHeadMounted.Value && !cameraOwned) ||
                (RecordingHeadMounted.Value && !HeadCameraOwned.Value))
            {
                RecordingPresentation.Value = false;
                RecordingHeadMounted.Value = false;
            }
            if (!cameraOwned && requestedEquipment == HeldEquipmentMode.Camera)
                requestedEquipment = HeldEquipmentMode.Harpoon;

            var oxygenChanged = vitals.SetMaxOxygen(resolvedOxygen, refill: true);
            PublishVitals();
            return oxygenChanged || capabilitiesChanged;
        }

        private static byte LevelByte(int level) => (byte)Mathf.Clamp(level, 0, byte.MaxValue);

        public bool ApplyDamageServer(float amount)
        {
            if (!IsServer || vitals == null || session == null || !session.DiveActive) return false;
            var changed = vitals.ApplyDamage(amount);
            PublishVitals();
            return changed;
        }

        public void ResetForDiveServer()
        {
            if (!IsServer || vitals == null) return;
            vitals.Reset();
            actionGate.Reset();
            LandAirPresentation.Value = (byte)LandAirPhase.Grounded;
            jumpRequestedAt = -1d;
            gravityVelocity = 0f;
            Seated.Value = false;
            RecordingPresentation.Value = false;
            RecordingHeadMounted.Value = false;
            requestedEquipment = HeldEquipmentMode.Harpoon;
            PublishVitals();
            PublishPresentationServer();
        }

        private void PublishVitals()
        {
            if (!IsServer || vitals == null) return;
            Oxygen.Value = vitals.Oxygen;
            OxygenCapacity.Value = vitals.MaxOxygen;
            Health.Value = vitals.Health;
            Passive.Value = vitals.Passive;
            if (Passive.Value)
            {
                input.ClearMotion();
                jumpRequestedAt = -1d;
            }
            PublishPresentationServer();
        }

        private void EnsureFeedbackAudio()
        {
            if (!IsOwner) return;

            if (feedbackAudioSource == null)
            {
                feedbackAudioSource = gameObject.AddComponent<AudioSource>();
                feedbackAudioSource.playOnAwake = false;
                feedbackAudioSource.loop = false;
                feedbackAudioSource.spatialBlend = 0f;
            }

            if (lowOxygenLoop == null && lowOxygenClip != null)
            {
                lowOxygenLoop = gameObject.AddComponent<AudioSource>();
                lowOxygenLoop.playOnAwake = false;
                lowOxygenLoop.loop = true;
                lowOxygenLoop.spatialBlend = 0f;
                lowOxygenLoop.clip = lowOxygenClip;
            }
            else if (lowOxygenLoop != null && lowOxygenLoop.clip == null && lowOxygenClip != null)
            {
                lowOxygenLoop.clip = lowOxygenClip;
            }
        }

        private void PlayOneShot(AudioClip clip)
        {
            if (!IsOwner || clip == null) return;
            EnsureFeedbackAudio();
            if (feedbackAudioSource != null) feedbackAudioSource.PlayOneShot(clip);
        }

        private void UpdateLowOxygenFeedback()
        {
            if (!IsOwner) return;
            if (lowOxygenLoop == null || lowOxygenLoop.clip == null)
            {
                EnsureFeedbackAudio();
                if (lowOxygenLoop == null || lowOxygenLoop.clip == null) return;
            }

            var capacity = OxygenCapacity.Value > 0f ? OxygenCapacity.Value : Mathf.Max(1f, maxOxygen);
            var warning = !Passive.Value && Oxygen.Value > 0f && Oxygen.Value <= capacity * lowOxygenFraction;
            if (warning && !lowOxygenLoop.isPlaying) lowOxygenLoop.Play();
            else if (!warning && lowOxygenLoop.isPlaying) lowOxygenLoop.Stop();
        }

        private void ObserveActionFeedback()
        {
            if (LastActionRequestId.Value == 0 || LastActionRequestId.Value == observedActionRequestId) return;
            observedActionRequestId = LastActionRequestId.Value;

            var feedback = ActionFeedbackRules.Resolve((PlayerActionKind)LastActionKind.Value,
                (PlayerActionResult)LastActionResult.Value);
            actionCue = feedback.Cue;
            actionMessage = feedback.Message;
            actionMessageUntil = Time.unscaledTime + feedback.DurationSeconds;

            if (feedback.Cue == PlayerFeedbackCue.HarpoonHit) PlayOneShot(hitConfirmClip);
            else if (feedback.Cue == PlayerFeedbackCue.PickupAccepted) PlayOneShot(pickupConfirmClip);
        }

        // #327: this HUD has no controls, yet IMGUI called it for layout, repaint and every input event and it formatted
        // its two lines on each (0.9 KB of garbage a frame in the world profile). It now skips the layout pass, draws on
        // repaint only and formats a line only when a number it shows changes. Same boxes, same text.
        private string oxygenLine, healthLine;
        private (int Value, int Capacity, int Percent) oxygenShown = (-1, -1, -1), healthShown = (-1, -1, -1);

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner) return;
            useGUILayout = false;
            if (Event.current.type != EventType.Repaint) return;
            var capacity = OxygenCapacity.Value > 0f ? OxygenCapacity.Value : Mathf.Max(1f, maxOxygen);
            var oxygenRatio = Mathf.Clamp01(Oxygen.Value / capacity);
            var healthRatio = Mathf.Clamp01(Health.Value / Mathf.Max(1f, maxHealth));
            // The same rounding as the "0" format strings, so the cached text is the text the old code built.
            var oxygenNow = (Round(Oxygen.Value), Round(capacity), Round(oxygenRatio * 100f));
            if (oxygenLine == null || oxygenNow != oxygenShown)
            { oxygenShown = oxygenNow; oxygenLine = $"O2 {Oxygen.Value:0}/{capacity:0} ({oxygenRatio * 100f:0}%)"; }
            var healthNow = (Round(Health.Value), Round(maxHealth), Round(healthRatio * 100f));
            if (healthLine == null || healthNow != healthShown)
            { healthShown = healthNow; healthLine = $"HEALTH {Health.Value:0}/{maxHealth:0} ({healthRatio * 100f:0}%)"; }
            GUI.Box(new Rect(20, 20, 230, 24), oxygenLine);
            GUI.Box(new Rect(20, 48, 230, 24), healthLine);
            var lowOxygenWarning = !Passive.Value && Oxygen.Value > 0f &&
                                   Oxygen.Value <= capacity * lowOxygenFraction;
            if (lowOxygenWarning)
                GUI.Box(new Rect(20, 78, 230, 28), "LOW OXYGEN - RETURN");
            if (CurrentWarning != CrewWarningKind.None)
                GUI.Box(new Rect(20, lowOxygenWarning ? 110 : 76, 230, 24),
                    CurrentWarning == CrewWarningKind.LocalCurrent
                        ? "UYARI: AKINTI"
                        : CurrentWarning == CrewWarningKind.Windy ? "UYARI: RUZGARLI"
                        : "UYARI: DONUS ONERILI");

            var centerX = Screen.width * 0.5f;
            var centerY = Screen.height * 0.5f;
            GUI.Label(new Rect(centerX - 8, centerY - 12, 30, 30), "+");
            if (Time.unscaledTime < shotFeedbackUntil)
            {
                GUI.Label(new Rect(centerX - 28, centerY - 12, 24, 24), "<");
                GUI.Label(new Rect(centerX + 12, centerY - 12, 24, 24), ">");
            }
            if (Time.unscaledTime < actionMessageUntil && actionCue == PlayerFeedbackCue.HarpoonHit)
                GUI.Label(new Rect(centerX - 8, centerY - 12, 30, 30), "X");

            if (Passive.Value)
                GUI.Box(new Rect(centerX - 150, centerY + 45, 300, 40), "PASSIVE - DIVE ENDED FOR YOU");
            if (Time.unscaledTime < actionMessageUntil && !string.IsNullOrEmpty(actionMessage))
                GUI.Box(new Rect(centerX - 90, centerY + 90, 180, 28), actionMessage);
        }

        // Matches the "0" custom format (round half away from zero) for the change test above.
        private static int Round(float value) => (int)System.Math.Round(value, System.MidpointRounding.AwayFromZero);

        private void LateUpdate()
        {
            if (IsSpawned && IsOwner && viewCamera != null)
                viewCamera.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
        }

        public void Teleport(Pose pose)
        {
            if (!IsServer) return;
            input.ClearMotion();
            LandAirPresentation.Value = (byte)LandAirPhase.Grounded;
            stepTravel = 0f;
            jumpRequestedAt = -1d;
            gravityVelocity = 0;
            controller.enabled = false;
            networkTransform.Teleport(pose.position, pose.rotation, Vector3.one);
            controller.enabled = true;
            lastPresentationPosition = pose.position;
        }

        // Presentation-only: no request, inventory, movement or network state writes.
        // Used at BOTH session boundaries so an old feedback window never survives.
        private void ResetTransientActionFeedback()
        {
            observedActionRequestId = 0;
            actionMessage = "";
            actionCue = default;
            actionMessageUntil = 0f;
            shotFeedbackUntil = 0f;
        }

        public override void OnNetworkDespawn()
        {
            ResetTransientActionFeedback();
            stepTravel = 0f;
            if (footstepAudio != null) { footstepAudio.Stop(); Destroy(footstepAudio.gameObject); }
            if (footstepParticles != null) { footstepParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); Destroy(footstepParticles.gameObject); }
            footstepAudio = null; footstepParticles = null;
            for (var i = 0; i < footstepClips.Length; i++)
            { if (footstepClips[i] != null) Destroy(footstepClips[i]); footstepClips[i] = null; }
            if (session != null) session.Unregister(this);
            if (IsOwner)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (lowOxygenLoop != null && lowOxygenLoop.isPlaying) lowOxygenLoop.Stop();
                if (feedbackAudioSource != null && feedbackAudioSource.isPlaying) feedbackAudioSource.Stop();
            }
            if (bodyMaterial != null) Destroy(bodyMaterial);
        }
    }
}
