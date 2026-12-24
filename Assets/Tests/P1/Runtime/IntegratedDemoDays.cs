using System.IO;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Network;
using DeepDive.Session;
using DeepDive.Session.UI;
using UnityEngine;

namespace DeepDive.P1.Lab
{
    // #405 (-p405-demo-days, with the real -demo argument): day 1 closes by its own clock at 22:00 while everybody is at sea, days 2-4 close by
    // sleep, and the fifth morning must stay put on every process. LABELLED fixture: the host raises the clock's pace after checking the
    // profile's own, and the beds are entered through HomeBedInteraction instead of being walked to (as -p4-day does).
    public sealed partial class IntegratedSmokeDriver
    {
        private int demoStage;
        private float demoStageAt;
        private ulong demoRequest = 4050;

        private bool DemoDrop => Arg("-p402-demo-drop") == "1";
        private int demoDropStage;
        private float demoDropAt, demoGoneAt;

        // #402: one guest really leaves in the middle of day 3 and comes back; the crew goes on from the same day.
        // The room takes joins in the lobby phase only: the first try is refused, the host brings the room to the lobby, the next try gets in.
        private void DemoDropTick(ushort port)
        {
            var now = Time.realtimeSinceStartup;
            var connection = adapter.Connection;
            if (demoDropStage == 0 && result.demoDays.LastOrDefault() == 3) { demoDropStage = 1; demoDropAt = now; }
            else if (demoDropStage == 1 && now - demoDropAt > 1f) { demoDropStage = 2; adapter.LeaveRoom(); }
            else if (demoDropStage == 2 && connection.Status == ConnectionStatus.Offline && now - demoDropAt > 4f)
            { demoDropStage = 3; demoDropAt = now; adapter.JoinRoom("127.0.0.1", port); }
            else if (demoDropStage == 3 && connection.Status == ConnectionStatus.Offline && now - demoDropAt > 3f)
            {
                if (connection.LastError.Length > 0) result.demoRejoinRefusal = SessionRoomUI.Readable(connection.LastError);
                demoDropAt = now; adapter.JoinRoom("127.0.0.1", port);
            }
            else if (demoDropStage == 3 && connection.Status == ConnectionStatus.Connected &&
                FindObjectsByType<EconomyPlayerSync>(FindObjectsSortMode.None).Any(s => s.IsSpawned && s.IsOwner && s.DayNumber.Value == 3))
            { demoDropStage = 4; result.demoGuestReturned = true; }
        }

        private void ObserveDemo()
        {
            var local = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).FirstOrDefault(p => p.IsOwner && p.IsSpawned);
            var sync = local != null ? local.GetComponent<EconomyPlayerSync>() : null;
            if (sync == null || !sync.IsSpawned || sync.DayProfileCode.Value != DayProfile.Demo.Code) return;
            result.demoProfileSeen = true;
            var day = sync.DayNumber.Value;
            var minute = sync.DayClockMinute.Value;
            var phase = (DayPhase)sync.DayPhaseValue.Value;
            if (result.demoFirstMinute < 0) result.demoFirstMinute = minute;
            result.demoHighestMinute = Mathf.Max(result.demoHighestMinute, minute);
            if (EconomyPlayerSync.DayWarning(DayProfile.Demo, minute).Length > 0 && phase == DayPhase.Running) result.demoWarningSeen = true;
            if (result.demoDays.Count == 0 || result.demoDays[result.demoDays.Count - 1] != day) result.demoDays.Add(day);
            var summary = sync.SummaryDayNumber.Value;
            if (summary > 0 && (result.demoSummaries.Count == 0 || result.demoSummaries[result.demoSummaries.Count - 1] != summary))
            {
                result.demoSummaries.Add(summary);
                result.demoReasons.Add(sync.SummaryReason.Value);
                if (summary == 1) result.demoLostDivers = sync.SummaryLostDivers.Value;
            }
            if (phase == DayPhase.Finished)
            {
                result.demoFinishedSeen = true;
                result.demoFinishedMinute = minute;
                // #407: a number that changes after it was first shown would be a wrong result screen, even for a moment.
                var shown = sync.DemoResultFollowers.Value;
                if (shown >= 0 && result.demoResult >= 0 && shown != result.demoResult) result.errors.Add($"demo result changed {result.demoResult} -> {shown}");
                if (shown >= 0) result.demoResult = shown;
                result.demoResultVisible |= adapter.GetComponent<DemoResultView>()?.Visible == true;
            }
            else if (sync.DemoResultFollowers.Value >= 0) result.errors.Add("demo result shown before the last close");
            else if (day > DayProfile.Demo.LastDay && phase == DayPhase.Running) result.demoRanAfterFinish = true;
        }

        private void HostDemo(SessionState state)
        {
            var engine = adapter.GetComponent<DayNetworkBinding>()?.Engine;
            if (engine == null) return;
            var now = Time.realtimeSinceStartup;
            switch (demoStage)
            {
                case 0:
                    if (state.Phase != SessionPhase.Dive || adapter.Connection.IsSceneLoading ||
                        now - sceneStarted < 5f || engine.State.ActivePlayers.Count < result.maxPlayers) return;
                    result.demoPace = engine.Profile == DayProfile.Demo && Mathf.Approximately(engine.GameMinutesPerRealSecond, 1f / 3f);
                    DemoPublish(1);
                    if (DemoDrop) DemoGuestCamera();
                    engine.GameMinutesPerRealSecond = 60f;
                    demoStage = 1; demoStageAt = now; return;
                case 1:
                    if (engine.DayNumber < 2) { if (now - demoStageAt > 40f) { result.errors.Add("demo day 1 never closed at 22:00"); demoStage = 99; } return; }
                    engine.GameMinutesPerRealSecond = DayProfile.Demo.GameMinutesPerRealSecond;
                    demoStage = 2; demoStageAt = now; return;
                case 2:
                    if (engine.IsFinished) { engine.GameMinutesPerRealSecond = 60f; demoStage = 3; demoStageAt = now; return; }
                    if (now - demoStageAt > (DemoDrop ? 80f : 60f)) { result.errors.Add($"demo stuck on day {engine.DayNumber} {engine.Phase}"); demoStage = 99; return; }
                    // Every mirror gets to see each day before the crew goes to bed again.
                    if (DemoDrop && engine.DayNumber == 3 && !result.demoGuestReturned)
                    {
                        if (engine.State.ActivePlayers.Count < result.maxPlayers)
                        { demoDropAt = now; if (demoGoneAt == 0f) demoGoneAt = now; }
                        else if (demoDropAt > 0f && now - demoDropAt > 3f)
                        { result.demoGuestReturned = true; demoStageAt = now - 4f; result.demoGuestGear += " -> " + DemoGuestGear(); }   // the waits below start again: two seconds a day
                        return;
                    }
                    if (engine.Phase != DayPhase.Running || engine.State.ActivePlayers.Count < result.maxPlayers || now - demoStageAt < 2f * engine.DayNumber) return;
                    var bed = 0;
                    var today = engine.DayNumber;
                    DemoPublish(today);
                    foreach (var id in engine.State.ActivePlayers)
                        if (engine.DayNumber == today) HomeBedInteraction.TryEnterBed(id, DayIds.Beds[bed++], demoRequest++);
                    return;
                case 3:   // a raised pace and four real seconds: a running clock would be hours past nine by now
                    if (now - demoStageAt < 4f) return;
                    var store = adapter.GetComponent<EconomySaveStore>();
                    var disk = JsonUtility.FromJson<EconomySaveData>(File.ReadAllText(store.SavePath));
                    result.demoSaved = disk.HasDay && disk.Day.DayNumber == 5 && disk.Day.ClockMinute == DayProfile.Demo.StartMinute &&
                        disk.Day.SummaryHistory.Count == 4 && disk.Day.ClosedCloseIds.Count == 4;
                    result.demoRefused = DayLock.IsLocked && DayLock.IsFinished &&
                        !HomeBedInteraction.TryEnterBed(new PlayerId(0), DayIds.Bed0, demoRequest++).Accepted &&
                        engine.DayNumber == 5 && engine.ClockMinute == DayProfile.Demo.StartMinute;
                    var channel = adapter.GetComponent<MediaNetworkBinding>().Channel;
                    result.demoLatePublishRefused = ClipArchive.TrySubmit(DemoClip("late", new PlayerId(0), "lanternfish", 4, 4)) == ClipArchiveOutcome.Added &&
                        channel.TryPublish(new PlayerId(0), "demo-late", "", demoRequest++).ReasonCode == "DayClosing";
                    result.demoHostDone = true;
                    demoStage = 4; return;
            }
        }

        // #406, reported and not judged: the camera the guest bought before the drop, and what the same person owns after coming back (a new
        // client id). LABELLED fixture: the money; the purchase is the shop's own.
        private void DemoGuestCamera()
        {
            var economy = adapter.GetComponent<EconomyManager>();
            var seed = economy.ExportSaveData("p406", "p406");
            seed.SharedBalance = 150;
            var guest = adapter.Session.Roster.Keys.Where(k => k.Value != 0).OrderBy(k => k.Value).First();
            if (!economy.TryRestore(seed) || !economy.TryPurchase(guest, EconomyManager.CameraBasicId, demoRequest++).Accepted) result.errors.Add("guest camera");
            result.demoGuestGear = DemoGuestGear();
        }

        private string DemoGuestGear()
        {
            var economy = adapter.GetComponent<EconomyManager>();
            return string.Join(" ", adapter.Session.Roster.Keys.Where(k => k.Value != 0).OrderBy(k => k.Value)
                .Select(k => $"client{k.Value}=[{string.Join("+", economy.LoadoutFor(k))}]"));
        }

        private bool DemoDropper => Arg("-p1-integrated") == "rejoin";
        private bool DemoGood => Arg("-p407-demo-good") == "1";
        private int DemoExpected => DemoGood ? 4100000 : 666250;

        private static ClipManifest DemoClip(string id, PlayerId owner, string subject, int quality, int day) =>
            new ClipManifest("demo-" + id, "rec-demo-" + id, "demo-dive", day, owner, subject, quality, 12f, "hash-" + id, 900000, true, true);

        // LABELLED fixture: finished clips are handed to the real archive and published through the real channel, without filming them or
        // walking to the PC. Good: five perfect subjects, two of them on the last day. Bad: weak clips, a repeat and a third one in a day.
        private void DemoPublish(int day)
        {
            var good = new[] { ("sea_bass", 4, 1), ("tuna", 4, 2), ("red_snapper", 4, 3), ("grouper", 4, 4), ("lanternfish", 4, 4) };
            var bad = new[] { ("sea_bass", 1, 1), ("sea_bass", 2, 2), ("tuna", 2, 3), ("grouper", 1, 4), ("red_snapper", 2, 4), ("lanternfish", 1, 4) };
            var channel = adapter.GetComponent<MediaNetworkBinding>().Channel;
            var owners = adapter.Session.Roster.Keys.OrderBy(k => k.Value).ToArray();
            var index = 0;
            foreach (var (subject, quality, on) in DemoGood ? good : bad)
            {
                index++;
                if (on != day) continue;
                var owner = owners[index % owners.Length];
                var id = $"{day}-{index}";
                if (ClipArchive.TrySubmit(DemoClip(id, owner, subject, quality, day)) != ClipArchiveOutcome.Added ||
                    !channel.TryPublish(owner, "demo-" + id, "", demoRequest++).Accepted) result.errors.Add("demo publish " + id);
            }
        }

        private bool DemoPassed(bool host, int expected)
        {
            var ok = result.demoProfileSeen && result.demoFirstMinute >= DayProfile.Demo.StartMinute &&
                result.demoFirstMinute < DayProfile.Demo.StartMinute + 60 && result.demoHighestMinute <= DayProfile.Demo.EndMinute &&
                result.demoWarningSeen && result.demoDays.SequenceEqual(new[] { 1, 2, 3, 4, 5 }) &&
                result.demoSummaries.SequenceEqual(new[] { 1, 2, 3, 4 }) &&
                result.demoReasons.SequenceEqual(new[] { (int)DayCloseReason.Midnight, (int)DayCloseReason.EarlySleep, (int)DayCloseReason.EarlySleep, (int)DayCloseReason.EarlySleep }) &&
                result.demoLostDivers == expected && result.demoFinishedSeen && result.demoFinishedMinute == DayProfile.Demo.StartMinute &&
                !result.demoRanAfterFinish && result.demoResult == DemoExpected && result.demoResultVisible &&
                (!DemoDrop || (!host && !DemoDropper) || result.demoGuestReturned) &&
                (!DemoDrop || !DemoDropper || result.demoRejoinRefusal.Contains("seferde")) &&
                (!host || (result.demoLatePublishRefused && result.demoPace && result.demoSaved && result.demoRefused && result.demoHostDone));
            if (!ok) result.errors.Add("demo days proof incomplete");
            return ok;
        }

        private int demoReloadStage;
        private float demoReloadAt;

        // A second launch of the host on the finished demo's own file: still the fifth morning, the same result. Then the host starts again:
        // the room closes, and the next room opens day 1 of an empty campaign.
        private bool HostDemoReload()
        {
            var binding = adapter.GetComponent<DayNetworkBinding>();
            var engine = binding != null ? binding.Engine : null;
            var now = Time.realtimeSinceStartup;
            var sync = FindObjectsByType<EconomyPlayerSync>(FindObjectsSortMode.None).FirstOrDefault(s => s.IsSpawned && s.IsOwner);
            var store = adapter.GetComponent<EconomySaveStore>();
            switch (demoReloadStage)
            {
                case 0:
                    if (engine == null || sync == null || sync.DemoResultFollowers.Value < 0 || adapter.Connection.Status != ConnectionStatus.Connected) return false;
                    result.demoReloadNumber = engine.DayNumber;
                    result.demoReloadHistory = engine.History.Count;
                    result.demoReloadPhase = engine.Phase.ToString();
                    result.demoReloadResult = sync.DemoResultFollowers.Value;
                    if (!engine.IsFinished || engine.DayNumber != 5 || engine.History.Count != 4 || engine.ClockMinute != DayProfile.Demo.StartMinute)
                        result.errors.Add("finished demo did not come back");
                    demoReloadAt = now; demoReloadStage = 1;
                    if (Arg("-p407-hold").Length > 0) demoReloadAt += 15f;   // time to photograph the window
                    return false;
                case 1:
                    if (now < demoReloadAt + 1f) return false;
                    if (!DemoResultView.TryRestart(adapter)) { result.errors.Add("restart refused"); return true; }
                    demoReloadAt = now; demoReloadStage = 2; return false;
                case 2:
                    if (now - demoReloadAt > 20f) { result.errors.Add("restart never reached a new room"); return true; }
                    if (now - demoReloadAt < 3f || adapter.Connection.Status != ConnectionStatus.Offline ||
                        !adapter.CreateRoom((ushort)(int.Parse(Arg("-p1-port")) + 1))) return false;
                    demoReloadStage = 3; return false;
                default:
                    if (now - demoReloadAt > 20f) { result.errors.Add("the new campaign did not open"); return true; }
                    if (engine == null || sync == null || engine.Phase != DayPhase.Running || adapter.Connection.Status != ConnectionStatus.Connected ||
                        sync.DayNumber.Value != 1 || MediaNetworkBinding.HostFollowers != 0) return false;
                    var disk = JsonUtility.FromJson<EconomySaveData>(File.ReadAllText(store.SavePath));
                    result.demoRestarted = engine.History.Count == 0 && engine.ClockMinute == DayProfile.Demo.StartMinute &&
                        sync.DemoResultFollowers.Value == -1 && adapter.GetComponent<EconomyManager>().SharedBalance == 0 &&
                        adapter.GetComponent<MediaNetworkBinding>().Channel.Publications().Count == 0 &&
                        disk.Day.DayNumber == 1 && disk.Media.Publications.Count == 0 && disk.SharedBalance == 0 && File.Exists(store.BackupPath);
                    result.passed = result.demoRestarted && result.errors.Count == 0;
                    return true;
            }
        }
    }
}
