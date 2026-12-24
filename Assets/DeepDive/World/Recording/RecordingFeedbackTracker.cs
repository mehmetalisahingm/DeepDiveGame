using System;
using System.Collections.Generic;
using DeepDive.Core.Contracts;

namespace DeepDive.World
{
    // #404: remembers how the frames of each open take were judged, so the player can be told what to change. It only listens to the samples
    // the session already used; quality, duration and payment are RecordingSession's alone.
    public sealed class RecordingFeedbackTracker
    {
        private sealed class Notes
        {
            public RecordingFeedback Live, Reason;
            public int Quality;
            public readonly float[] Lost = new float[Enum.GetValues(typeof(RecordingFeedback)).Length];
        }

        private readonly Dictionary<ulong, Notes> notes = new Dictionary<ulong, Notes>();

        public static RecordingFeedback Of(RecordingSample sample) => sample.IsValid ? RecordingFeedback.Good : sample.Rejection switch
        {
            RecordingSampleRejection.TooDark => RecordingFeedback.TooDark,
            RecordingSampleRejection.TooFar => RecordingFeedback.TooFar,
            RecordingSampleRejection.TooClose => RecordingFeedback.TooClose,
            RecordingSampleRejection.OffFrame => RecordingFeedback.OffFrame,
            RecordingSampleRejection.Occluded => RecordingFeedback.Blocked,
            RecordingSampleRejection.TooSmall => RecordingFeedback.TooSmall,
            _ => RecordingFeedback.None
        };

        public void Begin(PlayerId player) => notes[player.Value] = new Notes();

        public void Note(PlayerId player, RecordingSample sample, float seconds)
        {
            if (!notes.TryGetValue(player.Value, out var n)) return;
            n.Live = Of(sample);
            if (n.Live != RecordingFeedback.Good && n.Live != RecordingFeedback.None && seconds > 0f) n.Lost[(int)n.Live] += seconds;
        }

        public void Finish(PlayerId player, RecordingTake take, IReadOnlyList<QualityTier> tiers)
        {
            if (!notes.TryGetValue(player.Value, out var n)) return;
            n.Live = RecordingFeedback.None;
            n.Quality = take.Quality;
            n.Reason = Explain(take, tiers, n.Lost);
        }

        public RecordingFeedback LiveFor(PlayerId player) => notes.TryGetValue(player.Value, out var n) ? n.Live : RecordingFeedback.None;

        public void LastFor(PlayerId player, out int quality, out RecordingFeedback reason)
        {
            notes.TryGetValue(player.Value, out var n);
            quality = n?.Quality ?? 0;
            reason = n?.Reason ?? RecordingFeedback.None;
        }

        // What kept the take from the next step: missing time first (blaming the most common bad frame when those frames would have been
        // enough to reach it), otherwise how the good frames looked.
        private static RecordingFeedback Explain(RecordingTake take, IReadOnlyList<QualityTier> tiers, float[] lost)
        {
            if (tiers == null || take.Quality >= tiers.Count) return RecordingFeedback.None;
            var missing = tiers[take.Quality].MinValidSeconds - take.ValidSeconds;
            if (missing <= 0f) return RecordingFeedback.WeakShot;
            var worst = 0; var total = 0f;
            for (var i = 0; i < lost.Length; i++) { total += lost[i]; if (lost[i] > lost[worst]) worst = i; }
            return total > 0f && total >= missing ? (RecordingFeedback)worst : RecordingFeedback.TooShort;
        }
    }
}
