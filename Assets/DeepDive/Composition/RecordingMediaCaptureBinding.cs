using System;
using System.Collections.Generic;
using System.IO;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Media;
using DeepDive.Network;
using DeepDive.Session;
using DeepDive.World;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DeepDive.Composition
{
    // P4.2-A (#100): P3's host-authoritative recording becomes a real local frame-sequence clip.
    // The client never mints metadata: World chooses the payable/best take and only a safely-returned
    // RecordingResult receives a persistent recordingId and can enter Mert's ClipArchive.
    [DisallowMultipleComponent]
    public sealed class RecordingMediaCaptureBinding : MonoBehaviour
    {
        private const int Width = 640, Height = 360, JpegQuality = 65, MaxFrames = 300;
        private const double FrameInterval = 0.2; // 5 fps prototype footage.

        private sealed class Active
        {
            public PlayerId Player;
            public string DiveId;
            public double StartedAt, NextFrameAt;
            public float MaxSeconds;
            public readonly List<ClipFramePacket> Frames = new List<ClipFramePacket>();
        }

        private sealed class Pending
        {
            public int DayNumber, FrameCount;
            public string DiveId;
            public float Duration;
            public List<ClipFramePacket> Frames;
            public byte[] Encoded;
            public string Hash;
        }

        private sealed class Playing
        {
            public string ClipId;
            public ClipFileData Data;
            public Texture2D Texture;
            public double StartedAt;
            public int Frame = -1;
        }

        private SessionNetworkAdapter adapter;
        private NetworkManager manager;
        private RecordingWorldBinding world;
        private RecordingDiveBinding observed;
        private DayNetworkBinding day;
        private ExplorationNetworkBinding exploration;
        private readonly Dictionary<ulong, Active> active = new Dictionary<ulong, Active>();
        private readonly Dictionary<string, Pending> pending = new Dictionary<string, Pending>(StringComparer.Ordinal);
        private readonly Dictionary<string, RecordingResult> waiting = new Dictionary<string, RecordingResult>(StringComparer.Ordinal);
        private readonly HashSet<string> submitted = new HashSet<string>(StringComparer.Ordinal);

        private GameObject captureCameraObject;
        private Camera captureCamera;
        private RenderTexture captureTarget;
        private Texture2D readback;
        private Playing playing;
        private Func<string, bool> canPlay;
        private Func<string, bool> play;
        private double nextRetry;
        private string mediaSessionId;
        private readonly List<string> discardKeys = new List<string>();
        private readonly HashSet<string> queuedKeys = new HashSet<string>(StringComparer.Ordinal);
        private bool warnedHeadless;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var session = FindFirstObjectByType<SessionNetworkAdapter>();
            if (session != null && session.GetComponent<RecordingMediaCaptureBinding>() == null)
                session.gameObject.AddComponent<RecordingMediaCaptureBinding>();
        }

        private void Awake()
        {
            adapter = GetComponent<SessionNetworkAdapter>();
            manager = GetComponent<NetworkManager>();
            world = GetComponent<RecordingWorldBinding>();
            day = GetComponent<DayNetworkBinding>();
            exploration = GetComponent<ExplorationNetworkBinding>();
            if (adapter == null || manager == null) enabled = false;
        }

        private void OnEnable()
        {
            canPlay = CanPlay;
            play = TryPlay;
            ClipPlayback.Bind(canPlay, play);
            RefreshHooks();
        }

        private void Update()
        {
            RefreshHooks();
            TickPlayback();
            if (adapter == null || manager == null || !manager.IsListening || !adapter.IsAuthority || !manager.IsServer)
            {
                active.Clear();
                return;
            }

            var sessionId = adapter.Session.State.SessionId;
            if (!string.Equals(mediaSessionId, sessionId, StringComparison.Ordinal))
            {
                if (mediaSessionId != null) { active.Clear(); pending.Clear(); waiting.Clear(); submitted.Clear(); }
                mediaSessionId = sessionId;
            }
            TickCaptures();
            if (waiting.Count > 0 && ClipArchive.SubmitHandler != null && Time.realtimeSinceStartupAsDouble >= nextRetry)
            {
                nextRetry = Time.realtimeSinceStartupAsDouble + 0.5;
                foreach (var result in new List<RecordingResult>(waiting.Values)) TrySubmit(result);
            }
            PruneSettledFootage();
        }

        // Host-only narrow pre-settlement migration. Active recordings and archived
        // commercial rights are deliberately excluded, not guessed or duplicated.
        // Invoke only with authenticated, isolated identities and the same live dive.
        // Composition entry point for the isolated reconnect transaction.
        // Neither this method nor its helpers admit a network connection.
        public bool TryRebindDisconnectedDiverState(string diveId, PlayerId previous, PlayerId replacement)
        {
            var economy = GetComponent<EconomyManager>();
            var bridge = GetComponent<RecordingNetworkBridge>();
            if (economy == null || bridge == null || bridge.HasActiveRecording(previous) ||
                bridge.HasActiveRecording(replacement)) return false;
            return TryRebindCompletedFootage(diveId, previous, replacement,
                () => economy.TryRebindDisconnectedPlayer(previous, replacement));
        }

        public bool TryRebindCompletedFootage(string diveId, PlayerId previous, PlayerId replacement) =>
            TryRebindCompletedFootage(diveId, previous, replacement, () => true);

        private bool TryRebindCompletedFootage(string diveId, PlayerId previous, PlayerId replacement,
            Func<bool> commitCompanionState)
        {
            if (adapter == null || manager == null || !adapter.IsAuthority || !manager.IsServer ||
                adapter.Session.State.Phase != SessionPhase.Dive || adapter.Session.State.DiveId != diveId ||
                adapter.Session.Roster.ContainsKey(previous) || adapter.Session.Roster.ContainsKey(replacement) ||
                previous.Equals(replacement) || DayLock.IsLocked || commitCompanionState == null ||
                active.ContainsKey(previous.Value) || active.ContainsKey(replacement.Value)) return false;
            if (observed == null || observed.Director == null || !observed.IsActive) return false;
            if (exploration == null) exploration = GetComponent<ExplorationNetworkBinding>();
            if (exploration == null) return false;
            foreach (var result in waiting.Values)
                if (result.PlayerId.Equals(previous) || result.PlayerId.Equals(replacement)) return false;

            var oldPrefix = Key(diveId, previous, "");
            var newPrefix = Key(diveId, replacement, "");
            var moves = new List<(string Old, string New)>();
            foreach (var pair in pending)
            {
                if (pair.Value.DiveId != diveId) continue;
                if (pair.Key.StartsWith(newPrefix, StringComparison.Ordinal)) return false;
                if (pair.Key.StartsWith(oldPrefix, StringComparison.Ordinal))
                    moves.Add((pair.Key, newPrefix + pair.Key.Substring(oldPrefix.Length)));
            }

            return observed.Director.TryRebindUnsettledTakes(diveId, previous, replacement, () =>
            {
                // All collision checks precede mutation. No file writes or new
                // recording IDs: move existing frame references, not copies.
                if (!exploration.TryRebindRecordingPositions(diveId, previous, replacement)) return false;
                foreach (var move in moves)
                {
                    var media = pending[move.Old];
                    pending.Remove(move.Old);
                    pending.Add(move.New, media);
                }
                // A false persistence result restores the original media keys
                // and original observation context before the ledger can move.
                // This callback is synchronous; neither identity is exposed to
                // gameplay during the operation.
                var committed = false;
                try { committed = commitCompanionState(); return committed; }
                finally
                {
                    if (!committed)
                    {
                        foreach (var move in moves)
                        {
                            var media = pending[move.New];
                            pending.Remove(move.New);
                            pending.Add(move.Old, media);
                        }
                        if (!exploration.TryRebindRecordingPositions(diveId, replacement, previous))
                            Debug.LogError("Reconnect recording context rollback failed");
                    }
                }
            });
        }

        private void PruneSettledFootage()
        {
            if (observed == null || pending.Count == 0) return;
            queuedKeys.Clear();
            foreach (var result in waiting.Values) queuedKeys.Add(Key(result.DiveId, result.PlayerId, result.SubjectId));
            discardKeys.Clear();
            foreach (var entry in pending)
                if (!queuedKeys.Contains(entry.Key) && !observed.CanStillSettleDive(entry.Value.DiveId))
                    discardKeys.Add(entry.Key);
            foreach (var key in discardKeys) pending.Remove(key);
        }

        private void RefreshHooks()
        {
            if (world == null) world = GetComponent<RecordingWorldBinding>();
            if (day == null) day = GetComponent<DayNetworkBinding>();
            if (exploration == null) exploration = GetComponent<ExplorationNetworkBinding>();
            var next = world != null ? world.Binding : null;
            if (ReferenceEquals(next, observed)) return;
            if (observed != null)
            {
                observed.TakeRegistered -= OnTakeRegistered;
                observed.RecordingQueued -= OnRecordingQueued;
            }
            observed = next;
            if (observed != null)
            {
                observed.TakeRegistered += OnTakeRegistered;
                observed.RecordingQueued += OnRecordingQueued;
            }
        }

        private void TickCaptures()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            var live = new HashSet<ulong>();
            var players = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None);
            for (var i = 0; i < players.Length; i++)
            {
                var player = players[i];
                if (!player.IsSpawned || !player.IsServer) continue;
                var owner = player.OwnerClientId;
                live.Add(owner);

                var shouldRecord = player.RecordingPresentation.Value && adapter.Session.State.Phase == SessionPhase.Dive &&
                                   !string.IsNullOrWhiteSpace(adapter.Session.State.DiveId);
                if (!shouldRecord)
                {
                    // If TakeRegistered did not consume it synchronously during the stop, it was non-payable/rejected.
                    active.Remove(owner);
                    continue;
                }

                if (!active.TryGetValue(owner, out var capture))
                {
                    capture = new Active
                    {
                        Player = new PlayerId(owner), DiveId = adapter.Session.State.DiveId,
                        StartedAt = now, NextFrameAt = now,
                        MaxSeconds = CameraRecordingLimits.MaxSeconds(player.CurrentRecordingTier)
                    };
                    active[owner] = capture;
                }
                if (capture.DiveId != adapter.Session.State.DiveId) { active.Remove(owner); continue; }
                if (capture.MaxSeconds > 0f && now - capture.StartedAt < capture.MaxSeconds &&
                    capture.Frames.Count < MaxFrames && now >= capture.NextFrameAt)
                {
                    CaptureFrame(capture, player, now);
                    capture.NextFrameAt = now + FrameInterval;
                }
            }
            foreach (var owner in new List<ulong>(active.Keys)) if (!live.Contains(owner)) active.Remove(owner);
        }

        private void OnTakeRegistered(RecordingTake take)
        {
            if (adapter == null || !adapter.IsAuthority || !active.TryGetValue(take.PlayerId.Value, out var capture) ||
                capture.DiveId != take.DiveId) return;

            var now = Math.Min(Time.realtimeSinceStartupAsDouble, capture.StartedAt + capture.MaxSeconds);
            var player = FindPlayer(take.PlayerId);
            if (player != null && capture.Frames.Count < MaxFrames) CaptureFrame(capture, player, now);
            active.Remove(take.PlayerId.Value);
            if (capture.Frames.Count == 0) return; // Headless/graphics failure: never persist fake footage.

            pending[Key(take.DiveId, take.PlayerId, take.SubjectId)] = new Pending
            {
                DayNumber = CurrentDay(), DiveId = take.DiveId, FrameCount = capture.Frames.Count,
                Duration = Mathf.Max(0.05f, (float)(now - capture.StartedAt)),
                Frames = capture.Frames
            };
        }

        private void OnRecordingQueued(RecordingResult result)
        {
            if (adapter == null || !adapter.IsAuthority || string.IsNullOrWhiteSpace(result.RecordingId) || submitted.Contains(result.RecordingId)) return;
            // TakeRegistered precedes settlement. No frames means no real clip,
            // so don't retry an impossible headless/no-footage result forever.
            if (!pending.ContainsKey(Key(result.DiveId, result.PlayerId, result.SubjectId))) return;
            waiting[result.RecordingId] = result;
            TrySubmit(result);
        }

        private void TrySubmit(RecordingResult result)
        {
            if (submitted.Contains(result.RecordingId)) { waiting.Remove(result.RecordingId); return; }
            var key = Key(result.DiveId, result.PlayerId, result.SubjectId);
            if (!pending.TryGetValue(key, out var media) || (media.Encoded == null &&
                (media.Frames == null || media.Frames.Count == 0)))
            { waiting.Remove(result.RecordingId); return; }

            // #101 ordering seam: RecordingMediaCaptureBinding and ExplorationNetworkBinding both consume
            // RecordingQueued. Media must not archive an Empty-by-default manifest merely because its handler
            // ran first. TryResolve false means "not processed yet"; true includes terminal Empty/kind-only.
            if (exploration == null) exploration = GetComponent<ExplorationNetworkBinding>();
            if (exploration == null || !exploration.TryResolveRecordingWorldContext(result.RecordingId, out var worldContext)) return;

            try
            {
                media.Encoded ??= RecordingClipFile.Encode(Width, Height, media.Duration, media.Frames);
                // Keep the immutable encoded payload for IO retries, not a second copy of every JPEG.
                media.Frames = null;
                media.Hash ??= RecordingClipFile.Sha256Hex(media.Encoded);
                if (!RecordingClipFile.TryBuildManifest(result, media.DayNumber, media.Duration, media.Hash,
                        media.Encoded.LongLength, out var baseManifest)) return;

                var manifest = new ClipManifest(baseManifest.ClipId, baseManifest.RecordingId, baseManifest.DiveId,
                    baseManifest.DayNumber, baseManifest.Owner, baseManifest.SubjectId, baseManifest.Quality,
                    baseManifest.DurationSeconds, baseManifest.ContentHash, baseManifest.SizeBytes,
                    baseManifest.MediaReady, baseManifest.SafeReturned, worldContext, baseManifest.Specimen);

                var path = PathFor(manifest.ClipId);
                if (string.IsNullOrEmpty(path)) return;
                Directory.CreateDirectory(ClipRoot);
                if (!File.Exists(path) || new FileInfo(path).Length != media.Encoded.LongLength)
                {
                    var temp = path + ".tmp";
                    File.WriteAllBytes(temp, media.Encoded);
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(temp, path);
                }

                var outcome = ClipArchive.TrySubmit(manifest);
                if (outcome == ClipArchiveOutcome.Added || outcome == ClipArchiveOutcome.AlreadyArchived)
                {
                    submitted.Add(result.RecordingId);
                    waiting.Remove(result.RecordingId);
                    pending.Remove(key);
                    Debug.Log($"P4_MEDIA_CLIP archived clip={manifest.ClipId} recording={result.RecordingId} frames={media.FrameCount} bytes={media.Encoded.Length} specimen={manifest.Specimen.Kind}:{manifest.Specimen.WeightGrams}g");
                }
                else if (outcome == ClipArchiveOutcome.ArchiveFull)
                {
                    waiting.Remove(result.RecordingId);
                    pending.Remove(key);
                    DeleteQuietly(path);
                }
            }
            catch (IOException e) { Debug.LogWarning("P4 media clip write failed: " + e.Message); }
            catch (UnauthorizedAccessException e) { Debug.LogWarning("P4 media clip access failed: " + e.Message); }
            catch (ArgumentException e)
            {
                // Structurally invalid frames are not an IO retry: no hash,
                // manifest or channel right may be minted for unplayable media.
                // Retrying the same corrupt capture every 0.5s cannot fix it.
                waiting.Remove(result.RecordingId);
                pending.Remove(key);
                Debug.LogWarning("P4 media clip invalid; not archived: " + e.Message);
            }
        }

        private bool CaptureFrame(Active capture, NetworkPlayer player, double now)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                if (!warnedHeadless) { warnedHeadless = true; Debug.Log("P4_MEDIA_CAPTURE disabled on Null graphics device."); }
                return false;
            }
            if (!EnsureCaptureObjects()) return false;
            var forward = player.RecordingForwardServer;
            if (forward.sqrMagnitude < 0.001f) return false;

            var sourceCameras = player.GetComponentsInChildren<Camera>(true);
            // The host sees remote divers in third person. A clip rendered from a remote
            // diver's eye would otherwise render the inside of that same diver's body.
            var ownerRenderers = player.GetComponentsInChildren<Renderer>(true);
            var ownerRenderingOff = new bool[ownerRenderers.Length];
            for (var i = 0; i < ownerRenderers.Length; i++) ownerRenderingOff[i] = ownerRenderers[i].forceRenderingOff;
            var old = RenderTexture.active;
            try
            {
                for (var i = 0; i < ownerRenderers.Length; i++) ownerRenderers[i].forceRenderingOff = true;
                if (sourceCameras.Length > 0) captureCamera.CopyFrom(sourceCameras[0]);
                captureCamera.enabled = false;
                captureCamera.cullingMask &= ~(1 << 5); // Owner viewfinder belongs on screen, not in the archived footage.
                captureCamera.targetTexture = captureTarget;
                captureCamera.fieldOfView = Mathf.Clamp(player.RecordingFieldOfView, 20f, 120f);
                captureCamera.aspect = Width / (float)Height;
                captureCamera.transform.SetPositionAndRotation(player.RecordingEyePosition, Quaternion.LookRotation(forward.normalized, Vector3.up));

                captureCamera.Render();
                RenderTexture.active = captureTarget;
                readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                readback.Apply(false, false);
                var jpeg = readback.EncodeToJPG(JpegQuality);
                if (jpeg == null || jpeg.Length == 0) return false;
                capture.Frames.Add(new ClipFramePacket((float)(now - capture.StartedAt), jpeg));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("P4 media frame capture failed: " + e.Message);
                return false;
            }
            finally
            {
                RenderTexture.active = old;
                for (var i = 0; i < ownerRenderers.Length; i++)
                    if (ownerRenderers[i] != null) ownerRenderers[i].forceRenderingOff = ownerRenderingOff[i];
            }
        }

        private bool EnsureCaptureObjects()
        {
            if (captureCamera == null)
            {
                captureCameraObject = new GameObject("P4HostClipCaptureCamera") { hideFlags = HideFlags.HideAndDontSave };
                captureCamera = captureCameraObject.AddComponent<Camera>();
                captureCamera.enabled = false;
            }
            if (captureTarget == null)
            {
                captureTarget = new RenderTexture(Width, Height, 16, RenderTextureFormat.ARGB32)
                    { name = "P4ClipCaptureRT", hideFlags = HideFlags.HideAndDontSave };
                if (!captureTarget.Create()) return false;
            }
            if (readback == null)
                readback = new Texture2D(Width, Height, TextureFormat.RGB24, false)
                    { name = "P4ClipReadback", hideFlags = HideFlags.HideAndDontSave };
            return true;
        }

        private NetworkPlayer FindPlayer(PlayerId id)
        {
            var players = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None);
            for (var i = 0; i < players.Length; i++) if (players[i].IsSpawned && players[i].OwnerClientId == id.Value) return players[i];
            return null;
        }

        private int CurrentDay()
        {
            if (day == null) day = GetComponent<DayNetworkBinding>();
            return day?.Engine != null ? Mathf.Max(1, day.Engine.State.DayNumber) : 1;
        }

        private static string Key(string dive, PlayerId player, string subject) => (dive ?? "") + "|" + player.Value + "|" + (subject ?? "");
        private static string ClipRoot => Path.Combine(Application.persistentDataPath, "DeepDiveClips");
        private static string PathFor(string clipId) => string.IsNullOrWhiteSpace(clipId) || clipId != Path.GetFileName(clipId) || clipId.Length > 80
            ? string.Empty : Path.Combine(ClipRoot, clipId + ".ddclip");

        private bool CanPlay(string clipId)
        {
            var path = PathFor(clipId);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                var size = new FileInfo(path).Length;
                foreach (var clip in MediaNetworkBinding.Mirrored.Clips ?? new List<ClipSave>())
                    if (clip.ClipId == clipId && clip.SizeBytes > 0 && clip.SizeBytes != size) return false;
                return RecordingClipFile.IsSupportedFileSize(size);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private bool TryPlay(string clipId)
        {
            var path = PathFor(clipId);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                // A corrupt local file must not allocate arbitrary memory before the codec can reject it.
                using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (!RecordingClipFile.TryReadPayload(stream, out var bytes)) return false;
                if (!RecordingClipFile.TryDecode(bytes, out var data)) return false;
                foreach (var clip in MediaNetworkBinding.Mirrored.Clips ?? new List<ClipSave>())
                {
                    if (clip.ClipId != clipId) continue;
                    if (clip.SizeBytes > 0 && clip.SizeBytes != bytes.LongLength) return false;
                    if (!string.IsNullOrWhiteSpace(clip.ContentHash) && !string.Equals(clip.ContentHash,
                            RecordingClipFile.Sha256Hex(bytes), StringComparison.OrdinalIgnoreCase)) return false;
                    break;
                }
                StopPlayback();
                playing = new Playing
                {
                    ClipId = clipId, Data = data,
                    Texture = new Texture2D(data.Width, data.Height, TextureFormat.RGB24, false),
                    StartedAt = Time.unscaledTimeAsDouble
                };
                LoadFrame(0);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private void TickPlayback()
        {
            if (playing == null || playing.Data.Frames.Count == 0) return;
            var elapsed = (float)(Time.unscaledTimeAsDouble - playing.StartedAt);
            if (elapsed > playing.Data.DurationSeconds + 0.25f) { StopPlayback(); return; }
            var index = playing.Frame;
            for (var i = Mathf.Max(0, playing.Frame); i < playing.Data.Frames.Count; i++)
            {
                if (playing.Data.Frames[i].TimeSeconds > elapsed) break;
                index = i;
            }
            if (index >= 0 && index != playing.Frame) LoadFrame(index);
        }

        private void LoadFrame(int index)
        {
            if (playing == null || index < 0 || index >= playing.Data.Frames.Count) return;
            if (playing.Texture.LoadImage(playing.Data.Frames[index].JpegBytes, false)) playing.Frame = index;
        }

        private void OnGUI()
        {
            if (playing?.Texture == null) return;
            var w = Mathf.Min(760f, Screen.width * 0.72f);
            var h = w * Height / Width;
            var rect = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            GUI.Box(new Rect(rect.x - 8, rect.y - 34, rect.width + 16, rect.height + 70), "KAYIT OYNATMA  " + playing.ClipId);
            GUI.DrawTexture(rect, playing.Texture, ScaleMode.ScaleToFit, false);
            if (GUI.Button(new Rect(rect.xMax - 90, rect.yMax + 8, 90, 24), "KAPAT")) StopPlayback();
        }

        private void StopPlayback()
        {
            if (playing?.Texture != null) Destroy(playing.Texture);
            playing = null;
        }

        // #255: only called by PendingMediaDeletes AFTER a successful campaign save.
        // Do not swallow filesystem errors: Flush must keep the clip id queued so a
        // locked/denied file can be deleted after the next successful save.
        // File.Delete is already idempotent for a missing file.
        public static void DeleteClipFile(string clipId)
        {
            var path = PathFor(clipId);
            if (string.IsNullOrEmpty(path)) throw new IOException("Invalid archived clip id");
            File.Delete(path);
        }

        private static void DeleteQuietly(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void OnDisable()
        {
            if (observed != null)
            {
                observed.TakeRegistered -= OnTakeRegistered;
                observed.RecordingQueued -= OnRecordingQueued;
                observed = null;
            }
            ClipPlayback.Unbind(canPlay);
            active.Clear(); pending.Clear(); waiting.Clear(); submitted.Clear();
            mediaSessionId = null;
            StopPlayback();
            if (readback != null) Destroy(readback);
            if (captureTarget != null) { captureTarget.Release(); Destroy(captureTarget); }
            if (captureCameraObject != null) Destroy(captureCameraObject);
            readback = null; captureTarget = null; captureCamera = null; captureCameraObject = null;
        }
    }
}
