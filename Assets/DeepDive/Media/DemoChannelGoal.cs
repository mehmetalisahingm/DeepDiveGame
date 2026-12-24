using System;
using System.Collections.Generic;
using System.Globalization;
using DeepDive.Core.Contracts;

namespace DeepDive.Media
{
    // #407 (Demo D04): the four-day demo's channel score. Pure: settled publications in, subscribers out, so a retry, a reload or a mirror
    // can only ever arrive at the same number. The full game's 10M goal (ChannelGoal, ChannelResultRules) is not touched by it.
    //  - A perfect (quality 4) clip is worth 820.000, a perfect boss clip 2.400.000 (#411: five different perfect subjects = 4.100.000,
    //    two and the boss = 4.040.000). Lower quality falls with its square, like the full game's views.
    //  - A subject counts once, and CountedPerDay publications count per day. The BEST valid total is what the channel has, so publishing
    //    more never lowers it and the order of publishing does not matter.
    public static class DemoChannelGoal
    {
        public const int TargetFollowers = 4000000;
        public const int PerfectClip = 820000;
        public const int PerfectBossClip = 2400000;
        public const int CountedPerDay = 2;

        public enum Verdict : byte { Waiting, Counted, SubjectAlreadyCounted, DayFull, NoValue }

        public static int Points(string subjectId, int quality)
        {
            if (string.IsNullOrWhiteSpace(subjectId)) return 0;
            var q = Math.Max(0, Math.Min(4, quality));
            return (subjectId == DeepProgressionIds.BossId ? PerfectBossClip : PerfectClip) / 16 * (q * q);
        }

        public static bool Reached(int followers) => followers >= TargetFollowers;

        public static int Total(IReadOnlyList<PublicationSave> publications)
        {
            var total = 0;
            foreach (var p in Best(publications)) total += Points(p.SubjectId, p.Quality);
            return total;
        }

        // Why a publication does or does not count right now (the PC and the result screen show it).
        public static Verdict VerdictOf(PublicationSave publication, IReadOnlyList<PublicationSave> publications) =>
            VerdictOf(publication, Best(publications));

        public static Verdict VerdictOf(PublicationSave publication, HashSet<PublicationSave> best)
        {
            if (publication == null || string.IsNullOrEmpty(publication.SettledId)) return Verdict.Waiting;
            if (best.Contains(publication)) return Verdict.Counted;
            if (Points(publication.SubjectId, publication.Quality) <= 0) return Verdict.NoValue;
            foreach (var p in best) if (p.SubjectId == publication.SubjectId) return Verdict.SubjectAlreadyCounted;
            return Verdict.DayFull;
        }

        // The publications of the best valid total. Subject by subject; the state is how many places each day has used
        // ((CountedPerDay + 1) ^ days, 81 for the demo).
        public static HashSet<PublicationSave> Best(IReadOnlyList<PublicationSave> publications)
        {
            var chosen = new HashSet<PublicationSave>();
            if (publications == null) return chosen;
            var days = DayProfile.Demo.LastDay;
            var subjects = new List<string>();
            var candidates = new List<PublicationSave[]>();   // per subject: the best publication of each day
            foreach (var p in publications)
            {
                if (p == null || string.IsNullOrEmpty(p.SettledId) || p.QueuedDay < 1 || p.QueuedDay > days ||
                    Points(p.SubjectId, p.Quality) <= 0) continue;
                var s = subjects.IndexOf(p.SubjectId);
                if (s < 0) { s = subjects.Count; subjects.Add(p.SubjectId); candidates.Add(new PublicationSave[days]); }
                var held = candidates[s][p.QueuedDay - 1];
                if (held == null || p.Quality > held.Quality) candidates[s][p.QueuedDay - 1] = p;
            }

            const int radix = CountedPerDay + 1;
            var states = 1;
            for (var d = 0; d < days; d++) states *= radix;
            var value = new int[states];
            for (var i = 1; i < states; i++) value[i] = -1;
            var picks = new List<int[]>();   // per subject and state: the day it was taken from + 1 (0 = not taken)
            foreach (var perDay in candidates)
            {
                var next = (int[])value.Clone();
                var pick = new int[states];
                for (var state = 0; state < states; state++)
                {
                    if (value[state] < 0) continue;
                    for (int d = 0, step = 1; d < days; d++, step *= radix)
                    {
                        if (perDay[d] == null || state / step % radix >= CountedPerDay) continue;
                        var gained = value[state] + Points(perDay[d].SubjectId, perDay[d].Quality);
                        if (gained <= next[state + step]) continue;
                        next[state + step] = gained;
                        pick[state + step] = d + 1;
                    }
                }
                value = next;
                picks.Add(pick);
            }

            var at = 0;
            for (var i = 1; i < states; i++) if (value[i] > value[at]) at = i;
            for (var s = picks.Count - 1; s >= 0; s--)
            {
                var day = picks[s][at];
                if (day == 0) continue;
                chosen.Add(candidates[s][day - 1]);
                at -= Power(radix, day - 1);
            }
            return chosen;
        }

        private static int Power(int value, int exponent)
        {
            var result = 1;
            for (var i = 0; i < exponent; i++) result *= value;
            return result;
        }

        // #404: what publishing this clip today would add, before it is published: the waiting publications count as if they were settled.
        public static string Preview(string subjectId, int quality, int day, IReadOnlyList<PublicationSave> publications)
        {
            var all = new List<PublicationSave>();
            foreach (var p in publications)
                all.Add(new PublicationSave { SubjectId = p.SubjectId, Quality = p.Quality, QueuedDay = p.QueuedDay, SettledId = "expected" });
            var before = Total(all);
            var candidate = new PublicationSave { SubjectId = subjectId, Quality = quality, QueuedDay = day, SettledId = "expected" };
            all.Add(candidate);
            var gain = Total(all) - before;
            return gain > 0 ? "BEKLENEN: +" + ChannelGoal.Format(gain) + " abone"
                : "PUAN KATMAZ: " + Text(VerdictOf(candidate, all)).Replace("sayilmadi: ", "");
        }

        // One line for the PC panel (ASCII like the rest of the IMGUI views).
        public static string Describe(int followers)
        {
            var percent = (Math.Max(0, followers) * 100.0 / TargetFollowers).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');
            return "KANAL  demo hedefi " + ChannelGoal.Format(TargetFollowers) + (Reached(followers) ? ": TAMAM" : ": %" + percent);
        }

        public static string Text(Verdict verdict) => verdict switch
        {
            Verdict.Counted => "sayildi",
            Verdict.SubjectAlreadyCounted => "sayilmadi: bu konuda daha iyi yayin var",
            Verdict.DayFull => "sayilmadi: o gunun " + CountedPerDay + " yayini dolu",
            Verdict.NoValue => "sayilmadi: kalite yok",
            _ => "sonuc bekleniyor"
        };
    }
}
