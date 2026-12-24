using System.IO;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Network;
using DeepDive.Session;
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
            if (phase == DayPhase.Finished) { result.demoFinishedSeen = true; result.demoFinishedMinute = minute; }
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
                    engine.GameMinutesPerRealSecond = 60f;
                    demoStage = 1; demoStageAt = now; return;
                case 1:
                    if (engine.DayNumber < 2) { if (now - demoStageAt > 40f) { result.errors.Add("demo day 1 never closed at 22:00"); demoStage = 99; } return; }
                    engine.GameMinutesPerRealSecond = DayProfile.Demo.GameMinutesPerRealSecond;
                    demoStage = 2; demoStageAt = now; return;
                case 2:
                    if (engine.IsFinished) { engine.GameMinutesPerRealSecond = 60f; demoStage = 3; demoStageAt = now; return; }
                    if (now - demoStageAt > 60f) { result.errors.Add($"demo stuck on day {engine.DayNumber} {engine.Phase}"); demoStage = 99; return; }
                    // Every mirror gets to see each day before the crew goes to bed again.
                    if (engine.Phase != DayPhase.Running || engine.State.ActivePlayers.Count < result.maxPlayers || now - demoStageAt < 2f * engine.DayNumber) return;
                    var bed = 0;
                    var today = engine.DayNumber;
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
                    result.demoHostDone = true;
                    demoStage = 4; return;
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
                !result.demoRanAfterFinish &&
                (!host || (result.demoPace && result.demoSaved && result.demoRefused && result.demoHostDone));
            if (!ok) result.errors.Add("demo days proof incomplete");
            return ok;
        }

        // A second launch of the host on the finished demo's own file: still the fifth morning, still not playable.
        private bool HostDemoReload()
        {
            var engine = adapter.GetComponent<DayNetworkBinding>()?.Engine;
            if (engine == null || adapter.Connection.Status != ConnectionStatus.Connected) return false;
            result.demoReloadNumber = engine.DayNumber;
            result.demoReloadHistory = engine.History.Count;
            result.demoReloadPhase = engine.Phase.ToString();
            result.passed = engine.IsFinished && engine.DayNumber == 5 && engine.History.Count == 4 &&
                engine.ClockMinute == DayProfile.Demo.StartMinute && result.errors.Count == 0;
            return true;
        }
    }
}
