using System;

namespace DeepDive.Core.Contracts
{
    // #405 (Demo D01): the hours, pace and length of a campaign. Everything that needs "when does the day start/end/warn" on the host asks
    // the running profile; guests are told which one the host runs (EconomyPlayerSync.DayProfileCode) and look the same numbers up here.
    // The full game is DayIds unchanged. Pure data: no clock, no save, no UnityEngine.
    public sealed class DayProfile
    {
        public const string DemoArgument = "-demo";

        // Replicated: never renumber.
        public readonly byte Code;
        public readonly string Id;
        public readonly int StartMinute;
        public readonly int EndMinute;
        public readonly int FirstWarningMinute;
        public readonly int SecondWarningMinute;
        public readonly float GameMinutesPerRealSecond;
        // The last day that is played. Its close leads to a morning whose clock never starts. 0 = the campaign has no last day.
        public readonly int LastDay;
        // A profile's campaign lives in its own file, so a demo can never overwrite a full-game save (or load one).
        public readonly string SaveFileName;

        private DayProfile(byte code, string id, int start, int end, int firstWarning, int secondWarning, float pace, int lastDay, string saveFileName)
        {
            Code = code;
            Id = id;
            StartMinute = start;
            EndMinute = end;
            FirstWarningMinute = firstWarning;
            SecondWarningMinute = secondWarning;
            GameMinutesPerRealSecond = pace;
            LastDay = lastDay;
            SaveFileName = saveFileName;
        }

        // 08:00-00:00 in 20 real minutes, endless; the store keeps its own file name.
        public static readonly DayProfile FullGame = new DayProfile(0, "full", DayIds.DayStartMinute, DayIds.DayEndMinute,
            DayIds.FirstWarningMinute, DayIds.SecondWarningMinute, (DayIds.DayEndMinute - DayIds.DayStartMinute) / (20f * 60f), 0, "");

        // 09:00-22:00, one game hour = 3 real minutes (39 real minutes for a day nobody cuts short by sleeping), four days.
        public static readonly DayProfile Demo = new DayProfile(1, "demo", 9 * 60, 22 * 60, 20 * 60, 21 * 60, 60f / (3f * 60f), 4,
            "deepdive-demo-campaign.json");

        public static DayProfile FromCode(byte code) => code == Demo.Code ? Demo : FullGame;

        public static DayProfile FromArguments(string[] args)
        {
            if (args != null)
                for (var i = 0; i < args.Length; i++)
                    if (string.Equals(args[i], DemoArgument, StringComparison.OrdinalIgnoreCase)) return Demo;
            return FullGame;
        }

        private static DayProfile _local;

        // What this process hosts, fixed for its lifetime. A guest follows the host's mirrored code, not this.
        public static DayProfile Local => _local ?? (_local = FromArguments(Environment.GetCommandLineArgs()));

        public bool IsOver(int dayNumber) => LastDay > 0 && dayNumber > LastDay;
    }
}
