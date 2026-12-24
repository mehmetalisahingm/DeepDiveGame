namespace DeepDive.Core.Contracts
{
    // #404 (Demo D06): why the frames of a running take do not count, or why a finished one is not better. Information for the player only:
    // the host's quality and payment decisions are made before this and never read it. Values are sent over the network: append, never insert.
    public enum RecordingFeedback : byte
    {
        None = 0, Good, TooDark, TooFar, TooClose, OffFrame, Blocked, TooSmall,
        TooShort,   // finished take only: stopped before the next quality step's time
        WeakShot    // finished take only: long enough, but small or off centre
    }

    // Host-side, on the thing being filmed (found through IRecordingTarget).
    public interface IRecordingFeedbackSource
    {
        RecordingFeedback LiveFeedbackFor(PlayerId player);
        // The player's last finished take here: 0..4, and what kept it from the next step.
        void LastTakeFor(PlayerId player, out int quality, out RecordingFeedback reason);
    }

    public static class RecordingFeedbackText
    {
        public static string Live(RecordingFeedback hint) => hint switch
        {
            RecordingFeedback.Good => "KADRAJ IYI",
            RecordingFeedback.TooDark => "COK KARANLIK - daha siga ya da daha iyi kamera",
            RecordingFeedback.TooFar => "COK UZAK - yaklas",
            RecordingFeedback.TooClose => "COK YAKIN - biraz uzaklas",
            RecordingFeedback.OffFrame => "KADRAJ DISI - hedefi ortala",
            RecordingFeedback.Blocked => "ONUNDE ENGEL VAR",
            RecordingFeedback.TooSmall => "KADRAJDA KUCUK - yaklas",
            _ => ""
        };

        public static string Finished(int quality, RecordingFeedback reason)
        {
            var why = reason switch
            {
                RecordingFeedback.TooDark => "cok karanlikti",
                RecordingFeedback.TooFar => "hedef uzakti",
                RecordingFeedback.TooClose => "hedef cok yakindi",
                RecordingFeedback.OffFrame => "hedef kadrajdan cikti",
                RecordingFeedback.Blocked => "onunde engel vardi",
                RecordingFeedback.TooSmall => "hedef kucuk kaldi",
                RecordingFeedback.TooShort => "erken durdu, daha uzun cek",
                RecordingFeedback.WeakShot => "zayif kadraj, yaklas ve ortala",
                _ => ""
            };
            if (quality <= 0) return "KAYIT SAYILMADI" + (why.Length > 0 ? ": " + why : "");
            return "KAYIT TAMAM - KALITE " + quality + "/4" + (quality < 4 && why.Length > 0 ? ": " + why : "");
        }
    }
}
