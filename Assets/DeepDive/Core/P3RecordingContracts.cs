using System;

namespace DeepDive.Core.Contracts
{
    // Network transport still distinguishes start/stop, but RecordingCandidate itself is the
    // host-resolved recording context: it never carries client-owned duration or a raw target id.
    public enum RecordingCommand : byte
    {
        Start = 1,
        Stop = 2
    }

    // P3-B owns the concrete implementation (RecordingSubject). Composition resolves this
    // component from the authoritative target NetworkObject before the candidate reaches the
    // recording rule layer. Keeping the target as a component contract prevents target identity
    // from becoming a client-trusted scalar.
    public interface IRecordingTarget
    {
    }

    // #403: a filmable thing that is not its own NetworkObject. The live boss is one host authority on the
    // session object (BossEncounterSessionBinding); every peer builds the same local body at the same place.
    // Such a target carries a fixed key from the reserved range below. The client sends that key in the SAME
    // targetId field a NetworkObject id travels in (wire format unchanged), and the host resolves it only from
    // its own registry, never from anything the client claims about the target.
    public interface IRecordingWorldTarget : IRecordingTarget
    {
        ulong WorldTargetKey { get; }
    }

    public static class RecordingWorldTargets
    {
        // NetworkObject ids count up from 1 and request ids stay below 2^63; bit 62 marks a world key.
        public const ulong KeyFlag = 1UL << 62;

        private static readonly System.Collections.Generic.Dictionary<ulong, IRecordingWorldTarget> Targets =
            new System.Collections.Generic.Dictionary<ulong, IRecordingWorldTarget>();

        public static bool IsWorldKey(ulong id) => (id & KeyFlag) != 0 && id < (1UL << 63);

        public static ulong Key(uint localId) => KeyFlag | localId;

        public static bool Register(IRecordingWorldTarget target)
        {
            if (target == null || !IsWorldKey(target.WorldTargetKey)) return false;
            if (Targets.TryGetValue(target.WorldTargetKey, out var existing) && !ReferenceEquals(existing, target) &&
                IsAlive(existing)) return false;
            Targets[target.WorldTargetKey] = target;
            return true;
        }

        public static void Unregister(IRecordingWorldTarget target)
        {
            if (target != null && Targets.TryGetValue(target.WorldTargetKey, out var existing) &&
                ReferenceEquals(existing, target))
                Targets.Remove(target.WorldTargetKey);
        }

        public static bool TryResolve(ulong key, out IRecordingTarget target)
        {
            target = null;
            if (!IsWorldKey(key) || !Targets.TryGetValue(key, out var found) || !IsAlive(found)) return false;
            target = found;
            return true;
        }

        public static void Clear() => Targets.Clear();

        // A destroyed Unity component compares equal to null only through UnityEngine.Object's operator.
        private static bool IsAlive(IRecordingWorldTarget target) =>
            target != null && (!(target is UnityEngine.Object unityObject) || unityObject != null);
    }

    public readonly struct RecordingCandidate
    {
        public readonly ulong RequestId;
        public readonly string DiveId;
        public readonly PlayerId PlayerId;
        public readonly IRecordingTarget Target;
        public readonly CameraTier CameraTier;

        public RecordingCandidate(ulong requestId, string diveId, PlayerId playerId, IRecordingTarget target,
            CameraTier cameraTier = CameraTier.None)
        {
            RequestId = requestId;
            DiveId = diveId ?? string.Empty;
            PlayerId = playerId;
            Target = target;
            CameraTier = cameraTier;
        }
    }

    // Composition seam for P3-B's RecordingDirector. Start/Stop are
    // deliberately separate: the host owns elapsed time, and Stop must reuse the target locked at
    // Start instead of performing a second raycast. Director owns the IsPayable check and
    // only settles the resulting ledger after DiveSummary; Composition must not pay on Stop.
    public interface IRecordingEvaluationSink
    {
        PlayerActionResult TryStart(RecordingCandidate candidate);
        PlayerActionResult TryStop(RecordingCandidate candidate);
    }

    public static class RecordingEvaluation
    {
        public static IRecordingEvaluationSink Sink { get; private set; }

        public static void Bind(IRecordingEvaluationSink sink)
        {
            Sink = sink ?? throw new ArgumentNullException(nameof(sink));
        }

        public static void Unbind(IRecordingEvaluationSink sink)
        {
            if (ReferenceEquals(Sink, sink)) Sink = null;
        }

        public static PlayerActionResult TryStart(RecordingCandidate candidate) =>
            Sink == null ? PlayerActionResult.InvalidState : Sink.TryStart(candidate);

        public static PlayerActionResult TryStop(RecordingCandidate candidate) =>
            Sink == null ? PlayerActionResult.InvalidState : Sink.TryStop(candidate);
    }

    // Pure transport gate. requestId is consumed per player by the bridge; this helper only
    // validates request ordering/state before the host resolves IRecordingTarget and calls P3-B.
    public static class RecordingRequestRules
    {
        public static PlayerActionResult Validate(ulong requestId, ulong lastRequestId,
            RecordingCommand command, bool isRecording, bool hasTarget)
        {
            if (requestId == 0 || requestId <= lastRequestId)
                return PlayerActionResult.DuplicateRequest;
            if (command != RecordingCommand.Start && command != RecordingCommand.Stop)
                return PlayerActionResult.Rejected;

            if (command == RecordingCommand.Start)
            {
                if (isRecording) return PlayerActionResult.InvalidState;
                if (!hasTarget) return PlayerActionResult.InvalidTarget;
            }
            else if (!isRecording)
            {
                return PlayerActionResult.InvalidState;
            }

            return PlayerActionResult.Accepted;
        }
    }
}
