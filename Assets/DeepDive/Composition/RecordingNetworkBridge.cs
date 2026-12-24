using System.Collections.Generic;
using DeepDive.Core.Contracts;
using DeepDive.Network;
using DeepDive.Session;
using DeepDive.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeepDive.Composition
{
    // P3-A transport + owner UI for camera recording intent. The client may send only the
    // NetworkObject id it is aiming at; the host resolves the concrete IRecordingTarget before
    // the request reaches P3-B. Start locks that target for the whole recording and Stop never
    // performs a second raycast.
    [DisallowMultipleComponent]
    public sealed class RecordingNetworkBridge : MonoBehaviour
    {
        public const string RequestMessage = "deepdive/p3/recording-request-v2";
        public const string ResultMessage = "deepdive/p3/recording-result-v2";
        private const float TargetRange = 35f;
        private const ulong CollectedStopNotice = ulong.MaxValue;

        private readonly struct ActiveRecordingTarget
        {
            public readonly ulong NetworkObjectId;
            public readonly IRecordingTarget Target;
            public readonly double StartedAt;
            public readonly float MaxSeconds;
            public readonly bool HeadMounted;

            public ActiveRecordingTarget(ulong networkObjectId, IRecordingTarget target, double startedAt, float maxSeconds, bool headMounted)
            {
                NetworkObjectId = networkObjectId;
                Target = target;
                StartedAt = startedAt;
                MaxSeconds = maxSeconds;
                HeadMounted = headMounted;
            }
        }

        private SessionNetworkAdapter adapter;
        private NetworkManager manager;
        private CustomMessagingManager messages;
        private readonly Dictionary<ulong, ulong> lastRequestByPlayer = new Dictionary<ulong, ulong>();
        private readonly Dictionary<ulong, ActiveRecordingTarget> activeTargetByPlayer =
            new Dictionary<ulong, ActiveRecordingTarget>();

        private ulong localRequestSequence;
        private ulong localLastAppliedRequest;
        private ulong automaticStopSequence;
        private bool cameraMode;
        private bool headCameraMode;
        private bool localRecording;
        private ulong localRecordingTarget;
        private string localStatus = string.Empty;
        private float localStatusUntil;
        private string finishedStatus = string.Empty;
        private double recordingStartedAt;
        private RecordingCameraHud cameraHud;

        public bool IsRecordingLocal => localRecording;
        // Read-only host migration preflight. A live take must close before any
        // completed recording ownership can be rebound to another connection.
        public bool HasActiveRecording(PlayerId player) => activeTargetByPlayer.ContainsKey(player.Value);
        public string CurrentStatus => Time.unscaledTime < localStatusUntil ? localStatus : string.Empty;
        public float RecordingElapsedSeconds => localRecording
            ? (float)System.Math.Max(0, Time.unscaledTimeAsDouble - recordingStartedAt) : 0f;

        // Same owner intent used by keyboard input and opt-in multiplayer smoke tests.
        public void ToggleRecordingLocal()
        {
            var player = LocalPlayer();
            if (player == null || adapter.Session.State.Phase != SessionPhase.Dive) return;
            if (player.RepairHandsBusy) { ShowStatus("ONCE ONARIM PARCASINI BIRAK"); return; }
            if (localRecording && headCameraMode) { SubmitLocal(player); return; }
            headCameraMode = false;
            cameraMode = true;
            player.SetHeldEquipmentLocal(HeldEquipmentMode.Camera);
            SubmitLocal(player);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var session = FindFirstObjectByType<SessionNetworkAdapter>();
            if (session != null && session.GetComponent<RecordingNetworkBridge>() == null)
                session.gameObject.AddComponent<RecordingNetworkBridge>();
        }

        private void Awake()
        {
            adapter = GetComponent<SessionNetworkAdapter>();
            manager = GetComponent<NetworkManager>();
            if (adapter == null || manager == null) enabled = false;
        }

        private void OnEnable() => CatchObject.CollectedForPresentation += OnCatchCollected;
        private void OnDisable() => CatchObject.CollectedForPresentation -= OnCatchCollected;

        // The target is about to despawn after a successful, host-validated pickup.
        // Finalise any already-earned takes before World removes that exact object.
        private void OnCatchCollected(CatchObject caught, PlayerId collector, CaptureResult capture)
        {
            if (adapter == null || !adapter.IsAuthority || manager == null || !manager.IsServer ||
                caught == null || caught.NetworkObject == null || !caught.NetworkObject.IsSpawned ||
                adapter.Session.State.Phase != SessionPhase.Dive) return;
            var objectId = caught.NetworkObject.NetworkObjectId;
            Debug.Log($"P257_RECORDING_PICKUP target={objectId} active={activeTargetByPlayer.Count}");
            foreach (var entry in new List<KeyValuePair<ulong, ActiveRecordingTarget>>(activeTargetByPlayer))
                if (entry.Value.NetworkObjectId == objectId)
                    StopOnServer(entry.Key, entry.Value, CollectedStopNotice);
        }

        private void Update()
        {
            EnsureMessaging();
            if (manager == null || !manager.IsListening)
            {
                ResetLocalPresentation();
                localRequestSequence = localLastAppliedRequest = 0;
                lastRequestByPlayer.Clear();
                activeTargetByPlayer.Clear();
                automaticStopSequence = 0;
                return;
            }

            if (adapter.IsAuthority && adapter.Session.State.Phase == SessionPhase.Dive)
                StopExpiredRecordings();
            if (adapter.IsAuthority) PublishHints();

            var player = LocalPlayer();
            if (adapter.Session.State.Phase != SessionPhase.Dive)
            {
                if (player != null && (cameraMode || localRecording))
                    player.SetHeldEquipmentLocal(HeldEquipmentMode.None);
                ResetLocalPresentation();
                if (adapter.IsAuthority)
                {
                    foreach (var activePlayer in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None))
                        if (activePlayer.IsSpawned) activePlayer.SetRecordingPresentationServer(false);
                }
                activeTargetByPlayer.Clear();
                return;
            }
            if (player == null) { ResetLocalPresentation(); return; }

            if (Application.isFocused && Input.GetKeyDown(KeyCode.C))
            {
                if (localRecording)
                    ShowStatus("ONCE KAYDI DURDUR");
                else
                {
                    headCameraMode = false;
                    cameraMode = !cameraMode;
                    player.SetHeldEquipmentLocal(cameraMode ? HeldEquipmentMode.Camera : HeldEquipmentMode.Harpoon);
                    ShowStatus(cameraMode ? "KAMERA ACIK" : "KAMERA KAPALI");
                }
            }

            if (Application.isFocused && cameraMode && Input.GetKeyDown(KeyCode.R))
                ToggleRecordingLocal();
            if (Application.isFocused && Input.GetKeyDown(KeyCode.V) && !player.Seated.Value &&
                !player.Passive.Value && !player.RepairHandsBusy)
            {
                if (localRecording && !headCameraMode) ShowStatus("ONCE EL KAMERASINI DURDUR");
                else if (!player.HeadCameraOwned.Value) ShowStatus("KAFA KAMERASI GEREKLI");
                else
                {
                    headCameraMode = true;
                    cameraMode = false;
                    if (!localRecording) player.SetHeldEquipmentLocal(HeldEquipmentMode.Harpoon);
                    SubmitLocal(player);
                }
            }
            if (finishedStatus.Length > 0 && Time.unscaledTime >= localStatusUntil)
            {
                localStatus = finishedStatus;
                localStatusUntil = Time.unscaledTime + 4f;
                finishedStatus = string.Empty;
            }
            var visible = (cameraMode || localRecording || headCameraMode) && !player.Passive.Value && !player.RepairHandsBusy &&
                (headCameraMode ? player.HeadCameraOwned.Value : player.CurrentHeldEquipment == HeldEquipmentMode.Camera);
            if (visible)
            {
                if (cameraHud == null) cameraHud = gameObject.AddComponent<RecordingCameraHud>();
                cameraHud.Show(OwnerCamera(player), localRecording, RecordingElapsedSeconds,
                    headCameraMode ? HeadCameraEquipment.RecordingTier : player.CurrentCameraTier,
                    Time.unscaledTime < localStatusUntil ? localStatus :
                        localRecording ? RecordingFeedbackText.Live((RecordingFeedback)player.RecordingHint.Value) : string.Empty, headCameraMode);
            }
            else if (cameraHud != null) cameraHud.Hide();
        }

        private void ResetLocalPresentation()
        {
            if (cameraHud != null) cameraHud.Hide();
            cameraMode = headCameraMode = localRecording = false;
            recordingStartedAt = 0;
            localRecordingTarget = 0;
            localStatus = finishedStatus = string.Empty;
            localStatusUntil = 0;
        }

        public static bool CanReceiveRecordingResult(bool listening, bool diving, bool hasOwner, bool authority)
            => listening && diving && hasOwner && !authority;

        private void EnsureMessaging()
        {
            var current = manager != null ? manager.CustomMessagingManager : null;
            if (manager == null || !manager.IsListening || current == null)
            {
                UnregisterMessages();
                return;
            }
            if (ReferenceEquals(messages, current)) return;

            UnregisterMessages();
            messages = current;
            messages.RegisterNamedMessageHandler(RequestMessage, RequestReceived);
            messages.RegisterNamedMessageHandler(ResultMessage, ResultReceived);
        }

        private void UnregisterMessages()
        {
            if (messages == null) return;
            messages.UnregisterNamedMessageHandler(RequestMessage);
            messages.UnregisterNamedMessageHandler(ResultMessage);
            messages = null;
        }

        private NetworkPlayer LocalPlayer()
        {
            foreach (var player in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None))
                if (player.IsSpawned && player.IsOwner) return player;
            return null;
        }

        private static Camera OwnerCamera(NetworkPlayer player)
        {
            if (player == null) return null;
            var cameras = player.GetComponentsInChildren<Camera>(true);
            foreach (var camera in cameras)
                if (camera != null && camera.enabled) return camera;
            return cameras.Length > 0 ? cameras[0] : null;
        }

        private static bool TryAimTarget(NetworkPlayer player, out ulong targetId)
        {
            targetId = 0;
            var camera = OwnerCamera(player);
            if (camera == null) return false;
            var ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!EyeRay.Raycast(ray.origin, ray.direction, TargetRange, QueryTriggerInteraction.Ignore,
                    player.GetComponent<CharacterController>(), out var hit)) return false;
            var networkObject = hit.collider.GetComponentInParent<NetworkObject>();
            if (networkObject == null || !networkObject.IsSpawned || networkObject == player.NetworkObject)
                return false;
            if (!TryResolveRecordingTarget(networkObject, out _)) return false;
            targetId = networkObject.NetworkObjectId;
            return true;
        }

        private static bool TryResolveRecordingTarget(NetworkObject networkObject, out IRecordingTarget target)
        {
            target = null;
            if (networkObject == null) return false;
            var behaviours = networkObject.GetComponentsInChildren<MonoBehaviour>(true);
            foreach (var behaviour in behaviours)
            {
                if (behaviour is IRecordingTarget recordingTarget && IsUsableTarget(recordingTarget))
                {
                    target = recordingTarget;
                    return true;
                }
            }
            return false;
        }

        private static bool IsUsableTarget(IRecordingTarget target)
        {
            if (target == null) return false;
            return !(target is Object unityObject) || unityObject != null;
        }

        private void SubmitLocal(NetworkPlayer player)
        {
            var command = localRecording ? RecordingCommand.Stop : RecordingCommand.Start;
            var hasTarget = localRecording;
            var targetId = 0UL;
            if (command == RecordingCommand.Start)
                hasTarget = TryAimTarget(player, out targetId);

            var requestId = ++localRequestSequence;
            ShowStatus(command == RecordingCommand.Start ? "KAYIT ISTENDI" : "DURDURMA ISTENDI");

            if (adapter.IsAuthority)
            {
                HandleRequest(manager.LocalClientId, requestId, command, hasTarget, targetId, headCameraMode);
                return;
            }
            if (messages == null) return;

            using var writer = new FastBufferWriter(40, Allocator.Temp);
            writer.WriteValueSafe(requestId);
            writer.WriteValueSafe((byte)command);
            writer.WriteValueSafe(hasTarget);
            writer.WriteValueSafe(targetId);
            writer.WriteValueSafe(headCameraMode);
            messages.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer);
        }

        private void RequestReceived(ulong sender, FastBufferReader reader)
        {
            // NGO's named-message reader still includes its already-consumed name hash.
            if (!adapter.IsAuthority || reader.Length > 64 || !reader.TryBeginRead(19)) return;
            reader.ReadValueSafe(out ulong requestId);
            reader.ReadValueSafe(out byte commandByte);
            reader.ReadValueSafe(out bool hasTarget);
            reader.ReadValueSafe(out ulong targetId);
            reader.ReadValueSafe(out bool headMounted);
            HandleRequest(sender, requestId, (RecordingCommand)commandByte, hasTarget, targetId, headMounted);
        }

        private void HandleRequest(ulong sender, ulong requestId, RecordingCommand command,
            bool hasTarget, ulong targetId, bool headMounted)
        {
            if (requestId == 0 || requestId >= (1UL << 63)) return;
            lastRequestByPlayer.TryGetValue(sender, out var lastRequestId);
            var isRecording = activeTargetByPlayer.ContainsKey(sender);
            var result = RecordingRequestRules.Validate(requestId, lastRequestId, command, isRecording, hasTarget);
            if (result == PlayerActionResult.DuplicateRequest)
            {
                SendResult(sender, requestId, command, result);
                return;
            }
            lastRequestByPlayer[sender] = requestId;

            var state = adapter.Session.State;
            if (result == PlayerActionResult.Accepted &&
                (state.Phase != SessionPhase.Dive || string.IsNullOrWhiteSpace(state.DiveId)))
                result = PlayerActionResult.InvalidState;

            NetworkPlayer player = null;
            if (manager.ConnectedClients.TryGetValue(sender, out var connected) && connected.PlayerObject != null)
                player = connected.PlayerObject.GetComponent<NetworkPlayer>();

            if (isRecording && activeTargetByPlayer.TryGetValue(sender, out var activeTake))
                headMounted = activeTake.HeadMounted; // stop never changes the locked mode
            var tier = player == null ? CameraTier.None :
                headMounted ? HeadCameraEquipment.RecordingTier : player.CurrentCameraTier;
            if (result == PlayerActionResult.Accepted &&
                (player == null || !player.IsSpawned ||
                 (command == RecordingCommand.Start &&
                   (!PlayerPresentationRules.CanStartRecording(headMounted, player.HeadCameraOwned.Value,
                       player.CurrentCameraTier != CameraTier.None, player.CurrentHeldEquipment,
                       state.Phase == SessionPhase.Dive, player.Passive.Value, player.RepairHandsBusy) ||
                    (headMounted && (player.Seated.Value || DayLock.IsLocked)) ||
                    CameraRecordingLimits.MaxSeconds(tier) <= 0f))))
                result = PlayerActionResult.InvalidState;

            IRecordingTarget recordingTarget = null;
            var lockedNetworkObjectId = 0UL;
            if (result == PlayerActionResult.Accepted && command == RecordingCommand.Start)
            {
                if (!hasTarget || !manager.SpawnManager.SpawnedObjects.TryGetValue(targetId, out var targetObject) ||
                    targetObject == null || !targetObject.IsSpawned ||
                    (player != null && targetObject == player.NetworkObject) ||
                    !TryResolveRecordingTarget(targetObject, out recordingTarget))
                {
                    result = PlayerActionResult.InvalidTarget;
                }
                else
                {
                    lockedNetworkObjectId = targetId;
                }
            }
            else if (result == PlayerActionResult.Accepted && command == RecordingCommand.Stop)
            {
                if (!activeTargetByPlayer.TryGetValue(sender, out var locked) || !IsUsableTarget(locked.Target))
                    result = PlayerActionResult.InvalidTarget;
                else
                {
                    recordingTarget = locked.Target;
                    lockedNetworkObjectId = locked.NetworkObjectId;
                }
            }

            if (result == PlayerActionResult.Accepted)
            {
                // The host supplies the replicated tier from NetworkPlayer. No client-sent tier or
                // range value is trusted here; Utku's recording evaluator remains the validation authority.
                var candidate = new RecordingCandidate(requestId, state.DiveId, new PlayerId(sender), recordingTarget, tier);
                result = command == RecordingCommand.Start
                    ? RecordingEvaluation.TryStart(candidate)
                    : RecordingEvaluation.TryStop(candidate);
            }

            if (result == PlayerActionResult.Accepted)
            {
                if (command == RecordingCommand.Start)
                    activeTargetByPlayer[sender] = new ActiveRecordingTarget(lockedNetworkObjectId, recordingTarget,
                        Time.realtimeSinceStartupAsDouble, CameraRecordingLimits.MaxSeconds(tier), headMounted);
                else
                    activeTargetByPlayer.Remove(sender);
            }
            else if (command == RecordingCommand.Stop &&
                (result == PlayerActionResult.InvalidTarget || result == PlayerActionResult.InvalidState))
                activeTargetByPlayer.Remove(sender); // a destroyed target must not lock REC forever

            if (player != null && player.IsSpawned)
                player.SetRecordingPresentationServer(activeTargetByPlayer.TryGetValue(sender, out var remainingTake),
                    remainingTake.HeadMounted);

            SendResult(sender, requestId, command, result, 0, recordingTarget);
        }

        // Host: what each open take looks like right now, to its own player only.
        private void PublishHints()
        {
            foreach (var client in manager.ConnectedClients)
            {
                if (client.Value.PlayerObject == null || !client.Value.PlayerObject.TryGetComponent<NetworkPlayer>(out var player) || !player.IsSpawned) continue;
                var hint = activeTargetByPlayer.TryGetValue(client.Key, out var take) && IsUsableTarget(take.Target) &&
                    take.Target is IRecordingFeedbackSource source
                    ? (byte)source.LiveFeedbackFor(new PlayerId(client.Key)) : (byte)0;
                if (player.RecordingHint.Value != hint) player.RecordingHint.Value = hint;
            }
        }

        private void StopExpiredRecordings()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            foreach (var entry in new List<KeyValuePair<ulong, ActiveRecordingTarget>>(activeTargetByPlayer))
            {
                var owner = entry.Key;
                var take = entry.Value;
                var headUnavailable = take.HeadMounted && (DayLock.IsLocked ||
                    !manager.ConnectedClients.TryGetValue(owner, out var connection) || connection.PlayerObject == null ||
                    !connection.PlayerObject.TryGetComponent<NetworkPlayer>(out var diver) || !diver.IsSpawned ||
                    diver.Passive.Value || diver.Seated.Value || diver.RepairHandsBusy || !diver.HeadCameraOwned.Value);
                if (!headUnavailable && now - take.StartedAt < take.MaxSeconds) continue;
                StopOnServer(owner, take, 0);
            }
        }

        private void StopOnServer(ulong owner, ActiveRecordingTarget take, ulong notice)
        {
            var result = PlayerActionResult.InvalidTarget;
            var connected = manager.ConnectedClients.TryGetValue(owner, out var client);
            if (connected && IsUsableTarget(take.Target))
            {
                var id = ulong.MaxValue - ++automaticStopSequence;
                var candidate = new RecordingCandidate(id, adapter.Session.State.DiveId,
                    new PlayerId(owner), take.Target);
                result = RecordingEvaluation.TryStop(candidate);
            }
            activeTargetByPlayer.Remove(owner);
            Debug.Log($"P257_RECORDING_STOP owner={owner} target={take.NetworkObjectId} notice={notice} result={result} connected={connected}");
            if (connected && client.PlayerObject != null &&
                client.PlayerObject.TryGetComponent<NetworkPlayer>(out var player) && player.IsSpawned)
                player.SetRecordingPresentationServer(false);
            if (connected) SendResult(owner, notice, RecordingCommand.Stop, result, take.NetworkObjectId, take.Target);
        }

        private void SendResult(ulong receiver, ulong requestId, RecordingCommand command, PlayerActionResult result,
            ulong finishedTargetId = 0, IRecordingTarget filmed = null)
        {
            var quality = 0;
            var reason = RecordingFeedback.None;
            if (command == RecordingCommand.Stop && result == PlayerActionResult.Accepted && IsUsableTarget(filmed) &&
                filmed is IRecordingFeedbackSource source)
                source.LastTakeFor(new PlayerId(receiver), out quality, out reason);
            var active = activeTargetByPlayer.TryGetValue(receiver, out var locked);
            // Automatic stop notices must identify the take they closed. Otherwise
            // a delayed notice for fish A can clear a newer take on fish B.
            var targetId = active ? locked.NetworkObjectId : finishedTargetId;
            if (receiver == manager.LocalClientId)
            {
                if (ApplyLocalResult(requestId, command, result, active, targetId)) KeepTakeResult(command, result, quality, reason);
                return;
            }
            if (messages == null) return;

            using var writer = new FastBufferWriter(40, Allocator.Temp);
            writer.WriteValueSafe(requestId);
            writer.WriteValueSafe((byte)command);
            writer.WriteValueSafe((int)result);
            writer.WriteValueSafe(active);
            writer.WriteValueSafe(targetId);
            writer.WriteValueSafe((byte)quality);
            writer.WriteValueSafe((byte)reason);
            messages.SendNamedMessage(ResultMessage, receiver, writer);
        }

        private void ResultReceived(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId || adapter == null || manager == null ||
                !CanReceiveRecordingResult(manager.IsListening, adapter.Session.State.Phase == SessionPhase.Dive,
                    LocalPlayer() != null, adapter.IsAuthority) ||
                reader.Length > 64 || !reader.TryBeginRead(24)) return;
            reader.ReadValueSafe(out ulong requestId);
            reader.ReadValueSafe(out byte commandByte);
            reader.ReadValueSafe(out int resultInt);
            reader.ReadValueSafe(out bool active);
            reader.ReadValueSafe(out ulong targetId);
            reader.ReadValueSafe(out byte quality);
            reader.ReadValueSafe(out byte reason);
            if (ApplyLocalResult(requestId, (RecordingCommand)commandByte,
                (PlayerActionResult)resultInt, active, targetId))
                KeepTakeResult((RecordingCommand)commandByte, (PlayerActionResult)resultInt, quality, (RecordingFeedback)reason);
        }

        // #257: An automatic stop is not proof of a usable recording.
        // The host's real action result decides whether the camera may claim the take succeeded.
        public static string AutomaticStopStatus(bool caughtTarget, PlayerActionResult result)
        {
            if (result == PlayerActionResult.Accepted)
                return caughtTarget ? "AV ALINDI - KAYIT BITTI" : "KAYIT SURESI DOLDU";
            return caughtTarget ? "AV KAYDI OLUSTURULAMADI" : "SURE DOLDU - KAYIT GECERSIZ";
        }

        public static bool ShouldApplyAutomaticStop(bool currentlyRecording, ulong currentTargetId, ulong finishedTargetId)
            => !currentlyRecording || (finishedTargetId != 0 && currentTargetId == finishedTargetId);

        // #404: what the take was worth, shown after the line that says it ended.
        private void KeepTakeResult(RecordingCommand command, PlayerActionResult result, int quality, RecordingFeedback reason)
        {
            if (command != RecordingCommand.Stop || result != PlayerActionResult.Accepted) return;
            LastTakeText = finishedStatus = RecordingFeedbackText.Finished(quality, reason);
        }

        public string LastTakeText { get; private set; } = string.Empty;

        // False = an old notice that changed nothing.
        private bool ApplyLocalResult(ulong requestId, RecordingCommand command, PlayerActionResult result,
            bool active, ulong targetId)
        {
            var automatic = requestId == 0 || requestId == CollectedStopNotice;
            // Out-of-order reliable notifications from a previous take cannot
            // reset a new active take or force its equipment/owner HUD to stop.
            if (automatic && !ShouldApplyAutomaticStop(localRecording, localRecordingTarget, targetId)) return false;
            if (automatic) Debug.Log($"P257_RECORDING_NOTICE notice={requestId} result={result} active={active}");
            if (!automatic && requestId <= localLastAppliedRequest) return false;
            if (!automatic) localLastAppliedRequest = requestId;
            if (active && !localRecording) recordingStartedAt = Time.unscaledTimeAsDouble;
            else if (!active) recordingStartedAt = 0;
            localRecording = active;
            localRecordingTarget = active ? targetId : 0;

            var player = LocalPlayer();
            if (player != null && !headCameraMode)
                player.SetHeldEquipmentLocal(active || cameraMode ? HeldEquipmentMode.Camera : HeldEquipmentMode.Harpoon);
            if (!active && headCameraMode) headCameraMode = false;

            if (requestId == CollectedStopNotice && command == RecordingCommand.Stop)
                ShowStatus(AutomaticStopStatus(true, result));
            else if (requestId == 0 && command == RecordingCommand.Stop)
                ShowStatus(AutomaticStopStatus(false, result));
            else if (result == PlayerActionResult.Accepted)
                ShowStatus(command == RecordingCommand.Start ? "KAYIT BASLADI" : "KAYIT DURDU");
            else if (result == PlayerActionResult.InvalidTarget)
                ShowStatus("HEDEF YOK - canliyi ortala, 35 m icinde ol");
            else if (result == PlayerActionResult.DuplicateRequest)
                ShowStatus("ISTEK ZATEN ISLENDI");
            else if (result == PlayerActionResult.InvalidState)
                ShowStatus("SU AN KAYIT YAPILAMAZ");
            else
                ShowStatus("KAYIT REDDEDILDI");
            return true;
        }

        private void ShowStatus(string text)
        {
            localStatus = text ?? string.Empty;
            localStatusUntil = Time.unscaledTime + 1.25f;
            finishedStatus = string.Empty;
        }

        private void OnGUI()
        {
            if (adapter == null || adapter.Session.State.Phase != SessionPhase.Dive || LocalPlayer() == null || cameraMode || localRecording) return;
            GUI.Box(new Rect(Screen.width - 270, 18, 250, 26), "[C] KAMERA | [V] KAFA KAMERASI");
            if (Time.unscaledTime < localStatusUntil)
                GUI.Box(new Rect(Screen.width * .5f - 170, 118, 340, 28), localStatus);
        }

        private void OnDestroy()
        {
            UnregisterMessages();
            if (cameraHud != null) Destroy(cameraHud);
        }
    }
}
