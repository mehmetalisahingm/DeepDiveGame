using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Day;
using DeepDive.Economy;
using DeepDive.Inventory;
using DeepDive.Media;
using DeepDive.Network;
using DeepDive.Session;
using DeepDive.Session.UI;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace DeepDive.P1.Lab
{
    // #402: the host dies while it writes the demo's fourth day. One real host process on its own campaign file; tools/Test-P402-HostCrash.ps1
    // prepares the files, opens what is left again and compares. The last close is the longest there is: 22:00 by the clock, the crew at sea,
    // a catch already brought to safety.
    // LABELLED fixtures: finished clips handed to the real archive (as -p405-demo-days), the catch put in the bag, a faster clock.
    // -p402-crash <mode> -p1-report <report.json> -demo -p411-dev-lobby [-p402-port <port>] [-p402-crew <players>] [-p402-hold <s>]
    //   play   sleep through every day that is left (-p402-stop 4: publish the fourth day's clips and stop there)
    //   sea    the same, but the last day closes at sea
    //   kill   sea, and the process kills itself -p402-delay microseconds after its close's -p402-write th write has begun
    //   open   the process kills itself in the first write after the room opens
    //   quit   the game is closed at sea on the last day
    //   leave  the host leaves the room at sea on the last day, opens a new one and plays on
    //   guest  joins and reports what its screen shows
    //   friend in the room when the host dies: back to the menu, into the room opened next (-p402-next <port>), then as guest
    public sealed class P402HostCrashProbe : MonoBehaviour
    {
        [Serializable]
        public sealed class Report
        {
            public bool done, armed;
            public string mode = "", error = "";
            public string openedPhase = "", phase = "", lostAt = "", lostText = "";
            public int openedDay, openedFollowers, openedBalance, openedQueued, openedCatches;   // what came back from the disk
            public int day, followers, balance, settled, catches, history, closeIds, writes, shown = -1;
        }

        private static readonly (string Subject, int Day)[] Clips = { ("sea_bass", 1), ("tuna", 2), ("red_snapper", 3), ("grouper", 4), ("lanternfish", 4) };

        private readonly Report report = new Report();
        private SessionNetworkAdapter adapter;
        private ulong request = 40200;
        private volatile int writes;
        private volatile bool watching;

        private static string Arg(string key, string fallback = "")
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, key);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            // Never without a report path: that argument is what gives the run its own campaign file.
            if (Arg("-p402-crash").Length == 0 || Arg("-p1-report").Length == 0) return;
            var go = new GameObject("P402HostCrashProbe");
            DontDestroyOnLoad(go);
            go.AddComponent<P402HostCrashProbe>();
        }

        private DayEngine Engine => adapter.GetComponent<DayNetworkBinding>()?.Engine;
        private EconomyManager Economy => adapter.GetComponent<EconomyManager>();
        private ChannelAuthority Channel => adapter.GetComponent<MediaNetworkBinding>().Channel;
        private bool Steady => adapter.Connection.Status == ConnectionStatus.Connected && !adapter.Connection.IsSceneLoading;
        private int Catches => Economy.PendingTurnIns().Count(p => p.Kind == TurnInKind.Catch);

        private IEnumerator Start()
        {
            AudioListener.volume = 0f;
            Application.runInBackground = true; QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
            report.mode = Arg("-p402-crash");
            yield return null; yield return null;
            adapter = FindFirstObjectByType<SessionNetworkAdapter>();
            var run = report.mode == "guest" || report.mode == "friend" ? Guest() : Host();
            var limit = Time.realtimeSinceStartup + 75f;
            while (true)
            {
                if (Time.realtimeSinceStartup > limit) { Finish("time, day " + Engine?.DayNumber + " " + Engine?.Phase); yield break; }
                bool more;
                try { more = run.MoveNext(); }
                catch (Exception e) { Finish(e.ToString()); yield break; }
                if (!more) break;
                yield return run.Current;
            }
            Finish(report.error);
        }

        private IEnumerator Host()
        {
            var port = ushort.Parse(Arg("-p402-port", "19200"));
            if (report.mode == "open") Watch(1);
            var open = Open(port);
            while (open.MoveNext()) yield return open.Current;
            if (report.mode == "open") { for (var t = 0f; t < 6f; t += Time.unscaledDeltaTime) yield return null; report.error = "nothing was written"; yield break; }

            while (!Engine.IsFinished)
            {
                var today = Engine.DayNumber;
                Publish(today);
                if (today == DayProfile.Demo.LastDay)
                {
                    if (Arg("-p402-stop") == "4") yield break;
                    if (report.mode != "play")
                    {
                        var sea = AtSea();
                        while (sea.MoveNext()) yield return sea.Current;
                        if (report.mode == "quit") { report.armed = true; yield break; }
                        if (report.mode == "leave")
                        {
                            adapter.LeaveRoom();
                            while (adapter.Connection.Status != ConnectionStatus.Offline) yield return null;
                            for (var t = 0f; t < 2f; t += Time.unscaledDeltaTime) yield return null;
                            report.mode = "play"; report.armed = true;
                            open = Open((ushort)(port + 100));
                            while (open.MoveNext()) yield return open.Current;
                            continue;
                        }
                        Watch(report.mode == "kill" ? int.Parse(Arg("-p402-write", "1")) : 0);
                        Engine.GameMinutesPerRealSecond = 400f;
                    }
                }
                if (Engine.Phase == DayPhase.Running && !watching)
                {
                    var free = 0;
                    foreach (var id in Engine.State.ActivePlayers.ToArray())
                    {
                        var bed = HomeBedInteraction.TryEnterBed(id, DayIds.Beds[free++], ++request);
                        if (!bed.Accepted) { report.error = "bed: " + bed.ReasonCode; yield break; }
                    }
                }
                while (Engine.DayNumber == today || Engine.Phase == DayPhase.Morning) yield return null;
            }
            for (var t = 0f; t < float.Parse(Arg("-p402-hold", "0.5")); t += Time.unscaledDeltaTime) yield return null;
            report.writes = writes;
        }

        private IEnumerator Open(ushort port)
        {
            if (adapter == null || !adapter.CreateRoom(port)) { report.error = "no room"; yield break; }
            var crew = int.Parse(Arg("-p402-crew", "1"));
            while (!Steady || Engine == null || DayLock.StateProvider == null || adapter.Session.Roster.Count < crew || Engine.State.ActivePlayers.Count < crew) yield return null;
            for (var t = 0f; t < .5f; t += Time.unscaledDeltaTime) yield return null;
            report.openedDay = Engine.DayNumber; report.openedPhase = Engine.Phase.ToString();
            report.openedFollowers = Channel.Followers; report.openedBalance = Economy.SharedBalance;
            report.openedQueued = Channel.Publications().Count(p => string.IsNullOrEmpty(p.SettledId)); report.openedCatches = Catches;
        }

        private void Publish(int day)
        {
            var me = new PlayerId(0);
            foreach (var (subject, on) in Clips)
            {
                var id = "p402-" + subject;
                if (on != day || Channel.TryGetClip(id, out _)) continue;
                var clip = new ClipManifest(id, "rec-" + id, "p402-dive", day, me, subject, 4, 12f, "hash-" + id, 900000, true, true);
                if (ClipArchive.TrySubmit(clip) != ClipArchiveOutcome.Added || !Channel.TryPublish(me, id, "", ++request).Accepted) report.error = "publish " + id;
            }
        }

        private IEnumerator AtSea()
        {
            adapter.ToggleReady();
            while (!adapter.Session.AllReady) yield return null;
            foreach (var phase in new[] { SessionPhase.Prep, SessionPhase.Dive })
            {
                adapter.AdvancePhase();
                while (adapter.Session.State.Phase != phase || !Steady) yield return null;
            }
            for (var t = 0f; t < 1f; t += Time.unscaledDeltaTime) yield return null;
            var bag = adapter.GetComponent<InventoryManager>();
            var me = new PlayerId(0);
            if (bag.TryAddCatch(me, new CaptureResult("p402-catch", adapter.Session.State.DiveId, "tuna", 1200, 0)) != InventoryActionResult.Ok) report.error = "catch";
            if (report.mode != "quit" && report.mode != "leave" && bag.TryMarkSafeReturn(me) != InventoryActionResult.Ok) report.error = "safe return";
        }

        // A thread, because the main thread is the one that writes: it sees the temp file appear, counts it and, at the wanted one, ends the
        // process the way a crash does - no OnApplicationQuit, no OnDisable, no last save. kill = 0 only counts.
        private void Watch(int kill)
        {
            var temp = Arg("-p1-report") + ".campaign.json.tmp";
            var delay = int.Parse(Arg("-p402-delay", "0"));
            var self = Process.GetCurrentProcess();
            report.armed = true;
            Write();
            watching = true;
            new Thread(() =>
            {
                var there = false;
                while (watching)
                {
                    var now = File.Exists(temp);
                    if (now && !there && ++writes == kill)
                    {
                        var clock = Stopwatch.StartNew();
                        while (clock.ElapsedTicks * 1000000L / Stopwatch.Frequency < delay) { }
                        self.Kill();
                    }
                    there = now;
                }
            }) { IsBackground = true }.Start();
        }

        private IEnumerator Guest()
        {
            if (!adapter.JoinRoom("127.0.0.1", ushort.Parse(Arg("-p402-port", "19200")))) { report.error = "no join"; yield break; }
            if (report.mode == "friend")
            {
                while (!Steady) yield return null;
                // The room's roster reaches a guest a moment after the connection does; until then the button does nothing.
                for (var wait = 0f; adapter.Session.State.Phase == SessionPhase.Lobby && !Ready(); wait -= Time.unscaledDeltaTime)
                {
                    if (wait <= 0f) { adapter.ToggleReady(); wait = 1f; }
                    yield return null;
                }
                while (adapter.Connection.Status != ConnectionStatus.Offline) yield return null;
                report.lostAt = DateTime.Now.ToString("o"); report.lostText = SessionRoomUI.Readable(adapter.Connection.LastError);
                for (var t = 0f; t < 2f; t += Time.unscaledDeltaTime) yield return null;
                if (!adapter.JoinRoom("127.0.0.1", ushort.Parse(Arg("-p402-next")))) { report.error = "no second join"; yield break; }
            }
            var screen = adapter.GetComponent<DemoResultView>();
            while (!Steady || screen == null || !screen.Visible) yield return null;
            var sync = FindObjectsByType<EconomyPlayerSync>(FindObjectsSortMode.None).First(s => s.IsOwner && s.IsSpawned);
            report.shown = screen.Followers; report.day = sync.DayNumber.Value; report.phase = ((DayPhase)sync.DayPhaseValue.Value).ToString();
        }

        private bool Ready() => adapter.Connection.LocalPlayerId is PlayerId me && adapter.Session.Roster.TryGetValue(me, out var ready) && ready;

        private void Write() => File.WriteAllText(Arg("-p1-report"), JsonUtility.ToJson(report, true));

        private void Finish(string error)
        {
            watching = false;
            report.error = error ?? "";
            report.done = report.error.Length == 0;
            if (report.mode != "guest" && report.mode != "friend" && adapter != null && Engine != null)
            {
                report.day = Engine.DayNumber; report.phase = Engine.Phase.ToString(); report.history = Engine.History.Count;
                report.followers = Channel.Followers; report.balance = Economy.SharedBalance; report.catches = Catches;
                report.settled = Channel.Publications().Select(p => p.SettledId).Where(id => !string.IsNullOrEmpty(id)).Distinct().Count();
                report.closeIds = Engine.ExportDay().ClosedCloseIds.Distinct().Count();
            }
            Write();
            Debug.Log("P402_DONE " + JsonUtility.ToJson(report));
            Application.Quit(report.done ? 0 : 1);
            enabled = false;
        }
    }
}
