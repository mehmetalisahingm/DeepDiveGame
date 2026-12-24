using System;
using System.Collections.Generic;
using System.IO;
using DeepDive.Core.Contracts;
using DeepDive.Day;
using DeepDive.Economy;
using DeepDive.Inventory;
using DeepDive.Media;
using NUnit.Framework;
using UnityEngine;

namespace DeepDive.P4.Tests
{
    // #405 (Demo D01): the demo's own hours and pace, the 22:00 close, the fifth morning that never starts, and the full game left as it was.
    public sealed class P405DemoDayTests
    {
        private static readonly PlayerId Host = new PlayerId(0), Guest = new PlayerId(1);

        private sealed class Roster : IDayRoster
        {
            public readonly List<PlayerId> Active = new List<PlayerId> { Host };
            public IReadOnlyList<PlayerId> ActivePlayers() => Active;
        }

        private sealed class Hooks : IDayCloseHooks
        {
            public Func<bool> Write = () => true;
            public Action<int> Settle;
            public DayDiveClosure Dives = DayDiveClosure.None;
            public readonly List<string> Order = new List<string>();
            public void SettleAcceptedActions(string closeId) => Order.Add("accepted");
            public DayDiveClosure CloseOpenDives(string closeId) { Order.Add("dives"); return Dives; }
            public void SettleNextDayResults(string closeId, int day) { Order.Add("channel:" + day); Settle?.Invoke(day); }
            public bool Persist() { Order.Add("write"); return Write(); }
            public void BeginMorning(int dayNumber) => Order.Add("morning:" + dayNumber);
        }

        private string path;
        private readonly List<GameObject> roots = new List<GameObject>();

        [SetUp]
        public void Setup() => path = Path.Combine(Path.GetTempPath(), "DeepDive-P405", Guid.NewGuid().ToString("N") + ".json");

        [TearDown]
        public void Cleanup()
        {
            foreach (var root in roots) UnityEngine.Object.DestroyImmediate(root);
            roots.Clear();
            foreach (var suffix in new[] { "", ".bak", ".tmp" })
                if (File.Exists(path + suffix)) File.Delete(path + suffix);
        }

        private static (DayEngine engine, Roster roster, Hooks hooks) Demo()
        {
            var made = (engine: new DayEngine(), roster: new Roster(), hooks: new Hooks());
            made.engine.UseProfile(DayProfile.Demo);
            made.engine.Configure(made.roster, made.hooks, 17);
            return made;
        }

        private static void Sleep(DayEngine engine, ulong request)
        {
            Assert.IsTrue(engine.TryEnterBed(Host, DayIds.Bed0, request).Accepted);
            engine.CompleteMorning();
        }

        private static DayEngine Finished()
        {
            var (engine, _, _) = Demo();
            for (var day = 1; day <= 4; day++) Sleep(engine, (ulong)day);
            return engine;
        }

        private EconomySaveStore Store()
        {
            var root = new GameObject("P405");
            roots.Add(root);
            root.AddComponent<InventoryManager>();
            root.AddComponent<EconomyManager>();
            var store = root.AddComponent<EconomySaveStore>();
            store.SetPathForTests(path);
            Assert.IsTrue(store.LoadNow());
            return store;
        }

        [Test]
        public void TheDemoRunsNineToTwentyTwoAtThreeRealMinutesAnHour()
        {
            var (engine, _, _) = Demo();
            Assert.AreEqual(9 * 60, engine.ClockMinute);
            engine.Tick(3f * 60f);
            Assert.AreEqual(10 * 60, engine.State.ClockMinute, 1);
            engine.Tick(35f * 60f);   // 38 real minutes in: 21:40
            Assert.AreEqual(1, engine.DayNumber);
            Assert.AreEqual(21 * 60 + 40, engine.ClockMinute, 1);
            engine.Tick(61f);
            Assert.AreEqual(2, engine.DayNumber, "22:00 closes after 39 real minutes");
            Assert.AreEqual(DayCloseReason.Midnight, engine.LastSummary.Reason);
            Assert.AreEqual(9 * 60, engine.ClockMinute);
        }

        [Test]
        public void TheDemoWarnsTwoHoursAndOneHourBeforeItsOwnClose()
        {
            var (engine, _, _) = Demo();
            var warnings = new List<int>();
            engine.OnWarning += warnings.Add;
            engine.GameMinutesPerRealSecond = 1f;
            engine.Tick(11 * 60 + 1);
            engine.Tick(60);
            CollectionAssert.AreEqual(new[] { 20 * 60, 21 * 60 }, warnings);
            Assert.AreEqual("", EconomyPlayerSync.DayWarning(DayProfile.Demo, 20 * 60 - 1));
            Assert.AreEqual("22:00 KAPANISINA 2 SAAT KALDI", EconomyPlayerSync.DayWarning(DayProfile.Demo, 20 * 60));
            Assert.AreEqual("22:00 KAPANISINA 1 SAAT: DON!", EconomyPlayerSync.DayWarning(DayProfile.Demo, 21 * 60));
        }

        [Test]
        public void SleepingEarlyShortensTheRealDayAndCarriesNoTimeOver()
        {
            var (engine, _, _) = Demo();
            engine.Tick(60f);
            Sleep(engine, 1);
            Assert.AreEqual(2, engine.DayNumber);
            Assert.AreEqual(9 * 60, engine.ClockMinute, "the unused hours are gone, the next day is a whole one");
            engine.Tick(38f * 60f);
            Assert.AreEqual(2, engine.DayNumber);
            engine.Tick(61f);
            Assert.AreEqual(3, engine.DayNumber);
        }

        [Test]
        public void AfterTheFourthCloseTheFifthMorningNeverStartsRunning()
        {
            var engine = Finished();
            Assert.AreEqual(5, engine.DayNumber);
            Assert.AreEqual(DayPhase.Finished, engine.Phase);
            Assert.IsTrue(engine.IsFinished);
            Assert.IsTrue(engine.IsLocked, "sales, publications and trips stay closed");
            engine.Tick(3600f);
            engine.CompleteMorning();
            Assert.AreEqual(9 * 60, engine.ClockMinute);
            Assert.AreEqual("DayClosing", engine.TryEnterBed(Host, DayIds.Bed0, 99).ReasonCode);
            engine.BeginClose(DayCloseReason.Midnight);
            Assert.AreEqual(4, engine.History.Count, "there is no fifth close");
        }

        [Test]
        public void TheFourthCloseSettlesItsPublicationsBeforeTheWriteAndTheMorning()
        {
            var (engine, _, hooks) = Demo();
            for (var day = 1; day <= 3; day++) Sleep(engine, (ulong)day);
            hooks.Order.Clear();
            Sleep(engine, 4);
            CollectionAssert.AreEqual(new[] { "accepted", "dives", "channel:4", "write", "morning:5" }, hooks.Order);
        }

        [Test]
        public void AFailedLastWriteDoesNotFinishTheDemo()
        {
            var (engine, _, hooks) = Demo();
            for (var day = 1; day <= 3; day++) Sleep(engine, (ulong)day);
            hooks.Write = () => false;
            engine.TryEnterBed(Host, DayIds.Bed0, 4);
            Assert.AreEqual(DayPhase.Summary, engine.Phase);
            Assert.AreEqual(4, engine.DayNumber);
            hooks.Write = () => true;
            Assert.IsTrue(engine.RetryClose());
            engine.CompleteMorning();
            Assert.IsTrue(engine.IsFinished);
            Assert.AreEqual(1, hooks.Order.FindAll(x => x == "channel:4").Count, "a retried write does not settle twice");
        }

        [Test]
        public void TeamsStillAtSeaAtTwentyTwoAreReportedOnceWithWhatTheyLost()
        {
            var (engine, roster, hooks) = Demo();
            roster.Active.Add(Guest);
            hooks.Dives = new DayDiveClosure(1, new[] { "catch-guest" });
            engine.GameMinutesPerRealSecond = 60f;
            engine.Tick(14f);
            Assert.AreEqual(1, engine.LastSummary.LostDivers);
            CollectionAssert.AreEqual(new[] { "catch-guest" }, engine.LastSummary.LostCaptureIds);
            Assert.AreEqual(1, hooks.Order.FindAll(x => x == "dives").Count);
        }

        [Test]
        public void APublicationAcceptedOnTheLastDayIsPaidOnTheFifthMorningAndALateOneIsRefused()
        {
            var (engine, _, hooks) = Demo();
            var rights = new Rights();
            var channel = new ChannelAuthority();
            channel.Configure(rights, () => engine.DayNumber, () => engine.IsLocked);
            hooks.Settle = day => channel.SettleThrough(day);
            for (var day = 1; day <= 3; day++) Sleep(engine, (ulong)day);
            foreach (var id in new[] { "in-time", "late" })
                channel.Submit(new ClipManifest(id, "rec-" + id, "dive-1", 4, Host, "sea_bass", 3, 12f, "h-" + id, 1000, true, true));
            Assert.IsTrue(channel.TryPublish(Host, "in-time", "son gun", 1).Accepted);
            Sleep(engine, 4);
            var paid = channel.Publications()[0];
            Assert.IsNotEmpty(paid.SettledId);
            Assert.AreEqual(5, paid.ResultDay);
            Assert.Greater(channel.Followers, 0);
            Assert.IsFalse(channel.TryPublish(Host, "late", "gec kaldi", 2).Accepted);
            Assert.AreEqual(1, channel.Publications().Count);
        }

        private sealed class Rights : ChannelAuthority.IRights
        {
            public bool TryClaimForChannel(string recordingId) => true;
            public void ReleaseChannelClaim(string recordingId) { }
            public bool CreditChannelIncome(string settleId, int amount) => true;
        }

        [Test]
        public void AFinishedDemoComesBackFinishedFromDisk()
        {
            var store = Store();
            store.Day = Finished();
            Assert.IsTrue(store.SaveNow(), store.LastError);

            var again = new DayEngine();
            again.UseProfile(DayProfile.Demo);
            again.Configure(new Roster(), new Hooks(), 17);
            Store().Day = again;
            Assert.IsTrue(again.IsFinished);
            Assert.AreEqual(5, again.DayNumber);
            Assert.AreEqual(4, again.History.Count);
        }

        [Test]
        public void TheDemoRefusesHoursAndDaysItDoesNotHave()
        {
            var (engine, _, _) = Demo();
            Assert.IsFalse(engine.RestoreDay(new DaySaveData { DayNumber = 1, ClockMinute = 8 * 60 }));
            Assert.IsFalse(engine.RestoreDay(new DaySaveData { DayNumber = 1, ClockMinute = 22 * 60 }));
            Assert.IsFalse(engine.RestoreDay(new DaySaveData { DayNumber = 6, ClockMinute = 9 * 60 }));
            Assert.IsTrue(engine.RestoreDay(new DaySaveData { DayNumber = 4, ClockMinute = 21 * 60 + 59 }));
            Assert.AreEqual(DayPhase.Running, engine.Phase);
        }

        [Test]
        public void TheFullGameKeepsItsHoursItsPaceItsWarningsAndItsFifthDay()
        {
            var full = DayProfile.FullGame;
            Assert.AreEqual(new[] { 480, 1440, 1320, 1380, 0 },
                new[] { full.StartMinute, full.EndMinute, full.FirstWarningMinute, full.SecondWarningMinute, full.LastDay });
            Assert.AreEqual(0.8f, new DayEngine().GameMinutesPerRealSecond, 1e-6f);
            Assert.AreEqual("GECE YARISINA 2 SAAT KALDI", EconomyPlayerSync.DayWarning(full, 1320));
            Assert.AreEqual("GECE YARISINA 1 SAAT: DON!", EconomyPlayerSync.DayWarning(full, 1380));

            var engine = new DayEngine();
            engine.Configure(new Roster(), new Hooks(), 17);
            for (var day = 1; day <= 5; day++) Sleep(engine, (ulong)day);
            Assert.AreEqual(6, engine.DayNumber);
            Assert.AreEqual(DayPhase.Running, engine.Phase);
            // An old save from before the demo: 08:20 and 23:40 are ordinary full-game times.
            Assert.IsTrue(engine.RestoreDay(new DaySaveData { DayNumber = 9, ClockMinute = 8 * 60 + 20 }));
            Assert.IsTrue(engine.RestoreDay(new DaySaveData { DayNumber = 9, ClockMinute = 23 * 60 + 40 }));
        }

        [Test]
        public void OnlyTheDemoArgumentTurnsTheDemoOnAndItsSaveIsAnotherFile()
        {
            Assert.AreSame(DayProfile.FullGame, DayProfile.FromArguments(null));
            Assert.AreSame(DayProfile.FullGame, DayProfile.FromArguments(new[] { "game.exe", "-demolition" }));
            Assert.AreSame(DayProfile.Demo, DayProfile.FromArguments(new[] { "game.exe", "-demo" }));
            Assert.AreSame(DayProfile.Demo, DayProfile.FromCode(DayProfile.Demo.Code));
            Assert.AreSame(DayProfile.FullGame, DayProfile.FromCode(200));
            var store = Store();
            Assert.AreEqual("deepdive-campaign.json", store.FileNameFor(DayProfile.FullGame), "the existing campaign keeps its file");
            Assert.AreNotEqual(store.FileNameFor(DayProfile.FullGame), store.FileNameFor(DayProfile.Demo));
        }
    }
}
