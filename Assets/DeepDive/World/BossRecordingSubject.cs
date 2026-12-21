using System.Collections.Generic;
using DeepDive.Core.Contracts;
using DeepDive.Network;
using Unity.Netcode;
using UnityEngine;

namespace DeepDive.World
{
    // #403: the live Warden of the Wreck as a real recording target. The boss has one host authority
    // (BossEncounterSessionBinding, health and phase) and a local body every peer builds at the same place
    // (DeepProgressionWorldRuntime). This component sits on that body and is the boss's filmable side only:
    // it owns no health, no phase and no reward.
    //
    //   - The client aims at the body's collider and sends Key (a reserved world key) in the bridge's
    //     ordinary targetId field; the host resolves the key from its own registry, never from the client.
    //   - The shot is judged on the host by the same framing, occlusion and light rules as a fish
    //     (RecordingSampling), against the host's own copy of the body.
    //   - Filmable only while the encounter is Active with health left: a locked or finished boss, a
    //     wall in between, or the kill on its own earns nothing. Seconds already earned survive the
    //     kill (IRecordingWindow), exactly as an event closing mid-take.
    //   - The take goes the normal way: ledger claim -> safe return -> RecordingResult -> clip.
    [DisallowMultipleComponent]
    public sealed class BossRecordingSubject : MonoBehaviour, IRecordingWorldTarget, IRecordingSubject, IRecordingWindow
    {
        public static readonly ulong Key = RecordingWorldTargets.Key(1);

        // The body is a capsule 1.7 m wide and 4.8 m tall (DeepProgressionWorldRuntime): the frame-fill measure
        // takes about its half height, so a diver a few metres off fills the frame the way a near fish does.
        public const float SubjectRadiusMetres = 1.6f;

        private RecordingQualityTable quality;
        private RecordingSession session;
        private string sessionDiveId = string.Empty;
        private IReadOnlyList<WaterBody> water;
        private readonly List<ulong> recorders = new List<ulong>();
        private readonly RaycastHit[] occlusionBuffer = new RaycastHit[8];

        public ulong WorldTargetKey => Key;
        public string SubjectId => DeepProgressionIds.BossId;

        // Read live on the host's own encounter mirror.
        public bool IsOpen => IsFilmable(BossEncounterRuntime.Snapshot);

        public static bool IsFilmable(BossEncounterSnapshot boss) =>
            boss.Phase == BossEncounterPhase.Active && boss.Health > 0f;

        public int OpenTakeCount => session == null ? 0 : session.OpenTakeCount;
        public float ValidSecondsFor(PlayerId player) => session == null ? 0f : session.ValidSecondsFor(player);
        public float Score01For(PlayerId player) => session == null ? 0f : session.Score01For(player);

        private static bool IsHost
        {
            get
            {
                var manager = NetworkManager.Singleton;
                return manager != null && manager.IsListening && manager.IsServer;
            }
        }

        private void OnEnable() => RecordingWorldTargets.Register(this);

        private void OnDisable()
        {
            RecordingWorldTargets.Unregister(this);
            session?.AbortAll();
            recorders.Clear();
        }

        private void OnDestroy()
        {
            if (quality != null) Destroy(quality);
        }

        public PlayerActionResult TryStartTake(PlayerId player, ulong requestId) =>
            TryStartTake(player, requestId, CameraTier.Basic);

        public PlayerActionResult TryStartTake(PlayerId player, ulong requestId, CameraTier tier)
        {
            if (!IsHost) return PlayerActionResult.Rejected;
            if (!EnsureSession()) return PlayerActionResult.InvalidTarget;
            var result = session.TryStart(DiveContext.Source, player, requestId, tier);
            SyncRecorder(player);
            return result;
        }

        public PlayerActionResult TryStopTake(PlayerId player, ulong requestId, out RecordingTake take)
        {
            take = default;
            if (!IsHost) return PlayerActionResult.Rejected;
            if (!EnsureSession()) return PlayerActionResult.InvalidTarget;
            var result = session.TryStop(DiveContext.Source, player, requestId, out take);
            SyncRecorder(player);
            return result;
        }

        // The boss outlives a dive, unlike a fish that despawns with it. A take, or a remembered request,
        // from the last dive must not reach the next one: the session starts over with every dive id.
        private bool EnsureSession()
        {
            if (session == null)
            {
                quality = ScriptableObject.CreateInstance<RecordingQualityTable>();
                quality.hideFlags = HideFlags.DontSave;
                session = new RecordingSession(DeepProgressionIds.BossId, quality.Tiers, this);
                var field = FindFirstObjectByType<WaterField>();
                water = field != null ? field.Bodies : null;
            }
            var dive = DiveContext.CurrentDiveId;
            if (!string.Equals(dive, sessionDiveId, System.StringComparison.Ordinal))
            {
                session.Reset();
                recorders.Clear();
                sessionDiveId = dive;
            }
            return true;
        }

        private void SyncRecorder(PlayerId player)
        {
            if (session.IsRecording(player))
            {
                if (!recorders.Contains(player.Value)) recorders.Add(player.Value);
            }
            else recorders.Remove(player.Value);
        }

        private void FixedUpdate()
        {
            if (session == null || recorders.Count == 0) return;
            if (!IsHost || !string.Equals(DiveContext.CurrentDiveId, sessionDiveId, System.StringComparison.Ordinal))
            {
                session.Reset();
                recorders.Clear();
                return;
            }

            var subject = transform.position;
            var light01 = RecordingCameraRules.Light01(RecordingLight.Resolve(RecordingLight.CampaignDay),
                WaterDepth.TryDepthAt(water, subject, out var depth) ? depth : 0f);
            RecordingSampling.Tick(session, recorders, quality.Framing, subject, SubjectRadiusMetres, light01,
                ~0, transform, occlusionBuffer, Time.fixedDeltaTime);
        }
    }
}
