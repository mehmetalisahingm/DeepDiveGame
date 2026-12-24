using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Day;
using DeepDive.Economy;
using DeepDive.Inventory;
using DeepDive.Media;
using NUnit.Framework;
using UnityEngine;

namespace DeepDive.P4.Tests
{
    // #407 (Demo D04): what the four days are worth, that a retry/reload/late click cannot change it, and the clean campaign after "start again".
    public sealed class P407DemoResultTests : ChannelAuthority.IRights
    {
        private static readonly PlayerId Host = new PlayerId(0), Guest = new PlayerId(1);
        private static readonly string[] Species = { "sea_bass", "tuna", "red_snapper", "grouper", "lanternfish" };

        private sealed class Hooks : IDayRoster, IDayCloseHooks
        {
            public Action<int> Settle = _ => { };
            public Func<bool> Write = () => true;
            public IReadOnlyList<PlayerId> ActivePlayers() => new[] { Host };
            public void SettleAcceptedActions(string closeId) { }
            public DayDiveClosure CloseOpenDives(string closeId) => DayDiveClosure.None;
            public void SettleNextDayResults(string closeId, int day) => Settle(day);
            public bool Persist() => Write();
            public void BeginMorning(int dayNumber) { }
        }

        private EconomyManager economy;
        private EconomySaveStore store;
        private string path;
        private ulong request;
        private readonly List<GameObject> roots = new List<GameObject>();

        public bool TryClaimForChannel(string id) => economy.TryClaimRecordingForChannel(id);
        public void ReleaseChannelClaim(string id) => economy.ReleaseChannelClaim(id);
        public bool CreditChannelIncome(string id, int amount) => economy.CreditChannelIncome(id, amount);

        [SetUp]
        public void Setup()
        {
            request = 0;
            path = Path.Combine(Path.GetTempPath(), "DeepDive-P407", Guid.NewGuid().ToString("N") + ".json");
        }

        [TearDown]
        public void Cleanup()
        {
            foreach (var root in roots) UnityEngine.Object.DestroyImmediate(root);
            roots.Clear();
            foreach (var suffix in new[] { "", ".bak", ".tmp" })
                if (File.Exists(path + suffix)) File.Delete(path + suffix);
            if (Directory.Exists(path + ".tmp")) Directory.Delete(path + ".tmp");
        }

        private (DayEngine day, ChannelAuthority channel, Hooks hooks) Boot(bool demo = true)
        {
            var root = new GameObject("P407");
            roots.Add(root);
            root.AddComponent<InventoryManager>();
            economy = root.AddComponent<EconomyManager>();
            store = root.AddComponent<EconomySaveStore>();
            store.SetPathForTests(path);
            Assert.IsTrue(store.LoadNow());
            var day = new DayEngine();
            var channel = new ChannelAuthority { DemoGoal = demo };
            var hooks = new Hooks { Settle = closing => channel.SettleThrough(closing), Write = () => store.SaveNow() };
            day.UseProfile(demo ? DayProfile.Demo : DayProfile.FullGame);
            day.Configure(hooks, hooks, 17);
            store.Day = day;
            channel.Configure(this, () => day.DayNumber, () => day.IsLocked, () => store.SaveNow());
            store.Media = channel;
            return (day, channel, hooks);
        }

        private TransactionResult Publish(ChannelAuthority channel, DayEngine day, string subject, int quality, string id = null, PlayerId? owner = null)
        {
            id = id ?? $"{subject}-{day.DayNumber}-{quality}";
            var who = owner ?? Host;
            channel.Submit(new ClipManifest(id, "rec-" + id, "dive", day.DayNumber, who, subject, quality, 12f, "h", 1000, true, true));
            return channel.TryPublish(who, id, "", ++request);
        }

        private void Sleep(DayEngine day)
        {
            Assert.IsTrue(day.TryEnterBed(Host, DayIds.Bed0, ++request).Accepted);
            day.CompleteMorning();
        }

        private static PublicationSave Settled(string subject, int quality, int day) => new PublicationSave
        { PublicationId = $"{subject}{quality}{day}", SubjectId = subject, Quality = quality, QueuedDay = day, SettledId = "s" };

        [Test]
        public void TheIssuesTwoWaysToFourMillionAddUp()
        {
            Assert.AreEqual(4100000, DemoChannelGoal.Total(Species.Select((s, i) => Settled(s, 4, 1 + i / 2)).ToList()));
            Assert.AreEqual(4040000, DemoChannelGoal.Total(new List<PublicationSave>
                { Settled("tuna", 4, 1), Settled("grouper", 4, 2), Settled(DeepProgressionIds.BossId, 4, 4) }));
            Assert.IsTrue(DemoChannelGoal.Reached(4000000));
            Assert.IsFalse(DemoChannelGoal.Reached(3999999));
            StringAssert.StartsWith("IYI SON", DemoResultView.Title(4000000));
            StringAssert.StartsWith("KOTU SON", DemoResultView.Title(3999999));
        }

        [Test]
        public void WeakClipsMissTheGoal()
        {
            Assert.AreEqual(51250, DemoChannelGoal.Points("tuna", 1));
            Assert.AreEqual(205000, DemoChannelGoal.Points("tuna", 2));
            Assert.AreEqual(461250, DemoChannelGoal.Points("tuna", 3));
            Assert.AreEqual(1350000, DemoChannelGoal.Points(DeepProgressionIds.BossId, 3));
            Assert.AreEqual(0, DemoChannelGoal.Points("tuna", 0));
            Assert.AreEqual(0, DemoChannelGoal.Points("", 4));
            Assert.Less(DemoChannelGoal.Total(Species.Select((s, i) => Settled(s, 3, 1 + i / 2)).ToList()), DemoChannelGoal.TargetFollowers);
        }

        [Test]
        public void ASubjectCountsOnceAndADayCountsTwice()
        {
            var weak = Settled("tuna", 2, 1); var strong = Settled("tuna", 4, 2);
            var a = Settled("sea_bass", 4, 3); var b = Settled("grouper", 4, 3); var c = Settled("red_snapper", 1, 3);
            var all = new List<PublicationSave> { weak, strong, a, b, c, new PublicationSave { SubjectId = "lanternfish", Quality = 4, QueuedDay = 4 } };
            Assert.AreEqual(3 * 820000, DemoChannelGoal.Total(all));
            Assert.AreEqual(DemoChannelGoal.Verdict.SubjectAlreadyCounted, DemoChannelGoal.VerdictOf(weak, all));
            Assert.AreEqual(DemoChannelGoal.Verdict.Counted, DemoChannelGoal.VerdictOf(strong, all));
            Assert.AreEqual(DemoChannelGoal.Verdict.DayFull, DemoChannelGoal.VerdictOf(c, all));
            Assert.AreEqual(DemoChannelGoal.Verdict.Waiting, DemoChannelGoal.VerdictOf(all[5], all));
        }

        // The rule is "the best valid total", so it is checked against trying every subset.
        [Test]
        public void TheTotalIsTheBestValidOneAndNeverDrops()
        {
            var random = new System.Random(407);
            var subjects = Species.Concat(new[] { DeepProgressionIds.BossId }).ToArray();
            for (var round = 0; round < 150; round++)
            {
                var all = new List<PublicationSave>();
                var before = 0;
                for (var n = 0; n < 9; n++)
                {
                    all.Add(Settled(subjects[random.Next(subjects.Length)], random.Next(1, 5), random.Next(1, 5)));
                    var total = DemoChannelGoal.Total(all);
                    Assert.GreaterOrEqual(total, before);
                    before = total;
                }
                var best = 0;
                for (var mask = 0; mask < 1 << all.Count; mask++)
                {
                    var taken = all.Where((_, i) => (mask & 1 << i) != 0).ToList();
                    if (taken.GroupBy(p => p.SubjectId).Any(g => g.Count() > 1) || taken.GroupBy(p => p.QueuedDay).Any(g => g.Count() > 2)) continue;
                    best = Math.Max(best, taken.Sum(p => DemoChannelGoal.Points(p.SubjectId, p.Quality)));
                }
                Assert.AreEqual(best, before, "round " + round);
            }
        }

        [Test]
        public void TheLastDaysPublicationsAreInTheResultAndALateOneIsRefused()
        {
            var (day, channel, _) = Boot();
            for (var i = 0; i < 3; i++) { Assert.IsTrue(Publish(channel, day, Species[i], 4).Accepted); Sleep(day); }
            Assert.AreEqual(3 * 820000, channel.Followers);
            Assert.IsTrue(Publish(channel, day, Species[3], 4).Accepted);
            Assert.IsTrue(Publish(channel, day, Species[4], 4, owner: Guest).Accepted);   // two players, same evening
            Assert.AreEqual(3 * 820000, channel.Followers);
            Sleep(day);
            Assert.IsTrue(day.IsFinished);
            Assert.AreEqual(4100000, channel.Followers);
            Assert.AreEqual("DayClosing", Publish(channel, day, DeepProgressionIds.BossId, 4).ReasonCode);
            Assert.AreEqual(4100000, channel.Publications().Sum(p => p.FollowersGained));
        }

        [Test]
        public void ABetterClipOfTheSameSubjectAddsOnlyTheDifference()
        {
            var (day, channel, _) = Boot();
            Publish(channel, day, "tuna", 2); Sleep(day);
            Publish(channel, day, "tuna", 4); Sleep(day);
            Publish(channel, day, "tuna", 3); Sleep(day);
            Assert.AreEqual(820000, channel.Followers);
            CollectionAssert.AreEqual(new[] { 205000, 615000, 0 }, channel.Publications().Select(p => p.FollowersGained));
        }

        [Test]
        public void AFailedLastWriteNeitherFinishesTheDemoNorCountsTwice()
        {
            var (day, channel, hooks) = Boot();
            for (var i = 0; i < 3; i++) { Publish(channel, day, Species[i], 4); Sleep(day); }
            Publish(channel, day, Species[3], 4);
            hooks.Write = () => false;
            Assert.IsTrue(day.TryEnterBed(Host, DayIds.Bed0, ++request).Accepted);
            Assert.IsFalse(day.IsFinished);
            var balance = economy.SharedBalance;

            // The host dies here: the file still holds the fourth day with its publication waiting.
            var crashed = Boot();
            Assert.AreEqual(4, crashed.day.DayNumber);
            Assert.AreEqual(3 * 820000, crashed.channel.Followers);
            Assert.AreEqual(1, crashed.channel.QueuedCount(4));
            Sleep(crashed.day);
            Assert.IsTrue(crashed.day.IsFinished);
            Assert.AreEqual(4 * 820000, crashed.channel.Followers);
            Assert.AreEqual(balance, economy.SharedBalance, "paid once, as the close that was lost would have");
        }

        // #402: what a host that dies while it writes the fourth day, or a power cut right after it, can leave on the disk. The next host opens
        // the fourth evening with its two publications waiting, closes it once and ends with the result the first host would have had.
        [TestCase("half temp")]
        [TestCase("whole temp")]
        [TestCase("temp and backup only")]
        [TestCase("cut file")]
        [TestCase("empty file")]
        [TestCase("zeros")]
        public void AHostThatDiesInsideTheLastWriteEndsWithTheSameResult(string left)
        {
            var (day, channel, _) = Boot();
            for (var i = 0; i < 3; i++) { Publish(channel, day, Species[i], 4); Sleep(day); }
            Publish(channel, day, Species[3], 4);
            Publish(channel, day, Species[4], 4, owner: Guest);
            var before = File.ReadAllText(path);
            Sleep(day);
            var after = File.ReadAllText(path);
            var (followers, balance) = (channel.Followers, economy.SharedBalance);
            Assert.AreEqual(4100000, followers);

            void Leave(string file, string temp, string backup)
            {
                foreach (var (name, text) in new[] { (path, file), (path + ".tmp", temp), (path + ".bak", backup) })
                    if (text != null) File.WriteAllText(name, text); else if (File.Exists(name)) File.Delete(name);
            }
            var half = after.Substring(0, after.Length / 2);
            switch (left)
            {
                case "half temp": Leave(before, half, before); break;
                case "whole temp": Leave(before, after, before); break;
                case "temp and backup only": Leave(null, after, before); break;
                case "cut file": Leave(half, null, before); break;
                case "empty file": Leave("", null, before); break;
                default: Leave(new string('\0', after.Length), null, before); break;
            }

            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;   // a broken file is reported before its backup is opened
            var next = Boot();
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
            Assert.AreEqual(4, next.day.DayNumber);
            Assert.AreEqual(3 * 820000, next.channel.Followers);
            Assert.AreEqual(2, next.channel.QueuedCount(4));
            Sleep(next.day);
            Assert.IsTrue(next.day.IsFinished);
            Assert.AreEqual(followers, next.channel.Followers);
            Assert.AreEqual(balance, economy.SharedBalance);

            var again = Boot();
            Assert.IsTrue(again.day.IsFinished);
            Assert.AreEqual(followers, again.channel.Followers);
            Assert.AreEqual(balance, economy.SharedBalance);
            CollectionAssert.AllItemsAreUnique(again.channel.Publications().Select(p => p.SettledId));
        }

        [Test]
        public void AReloadedResultIsTheSameAndIsNotTakenFromAnEditedNumber()
        {
            var (day, channel, _) = Boot();
            for (var i = 0; i < 4; i++) { Publish(channel, day, Species[i], i == 0 ? 2 : 4); Sleep(day); }
            var expected = channel.Followers;
            var balance = economy.SharedBalance;
            File.WriteAllText(path, File.ReadAllText(path).Replace("\"Followers\": " + expected, "\"Followers\": 9999999"));
            StringAssert.Contains("9999999", File.ReadAllText(path));
            var again = Boot();
            Assert.IsTrue(again.day.IsFinished);
            Assert.AreEqual(expected, again.channel.Followers);
            Assert.AreEqual(balance, economy.SharedBalance);
            Assert.AreEqual(0, again.channel.SettleThrough(4));
        }

        [Test]
        public void StartingAgainOpensAnEmptyFirstDayAndKeepsTheOldFileBeside()
        {
            var (day, channel, _) = Boot();
            economy.TryCreditReward("r", 500);
            for (var i = 0; i < 4; i++) { Publish(channel, day, Species[i], 1); Sleep(day); }
            Assert.IsTrue(store.TryWriteNewCampaign(DayProfile.Demo));
            Assert.IsTrue(store.LoadNow());   // the same process, authorities still bound
            Assert.AreEqual(1, day.DayNumber);
            Assert.IsFalse(day.IsFinished);
            Assert.AreEqual(0, channel.Followers + channel.ClipCount + channel.Publications().Count + economy.SharedBalance);
            StringAssert.Contains("demo", DemoChannelGoal.Describe(0));
            Assert.AreEqual(4, JsonUtility.FromJson<EconomySaveData>(File.ReadAllText(store.BackupPath)).Day.SummaryHistory.Count);
            var fresh = Boot();
            Assert.AreEqual(1, fresh.day.DayNumber);
            Assert.AreEqual(DayProfile.Demo.StartMinute, fresh.day.ClockMinute);
            Assert.AreEqual(0, fresh.channel.Followers);
            Assert.IsTrue(Publish(fresh.channel, fresh.day, Species[0], 1).Accepted);
        }

        [Test]
        public void AFailedStartAgainLeavesTheFinishedDemoAlone()
        {
            var (day, channel, _) = Boot();
            for (var i = 0; i < 4; i++) { Publish(channel, day, Species[i], 1); Sleep(day); }
            var before = File.ReadAllText(path);
            Directory.CreateDirectory(path + ".tmp");   // the temp file cannot be written
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            Assert.IsFalse(store.TryWriteNewCampaign(DayProfile.Demo));
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
            Assert.AreEqual(before, File.ReadAllText(path));
            Assert.IsTrue(day.IsFinished);
        }

        [Test]
        public void TheFullGamesChannelIsUntouched()
        {
            var (day, channel, _) = Boot(demo: false);
            Publish(channel, day, "tuna", 4);
            Sleep(day);
            ChannelResultRules.Evaluate(4, true, 0, out var views, out var followers, out _);
            Assert.AreEqual(followers, channel.Followers);
            Assert.AreEqual(views, channel.Publications()[0].Views);
            Assert.IsFalse(channel.ExportMirror().DemoGoal);
        }
    }
}
