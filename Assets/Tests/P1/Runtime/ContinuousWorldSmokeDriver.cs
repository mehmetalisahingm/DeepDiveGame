using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Network;
using DeepDive.Session;
using DeepDive.Trip;
using DeepDive.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeepDive.P1.Lab
{
    // Development-build, command-line opt-in. Uses the product spawn provider, input RPCs,
    // service interaction and physical bed request. Never moves a transform or calls Teleport.
    public sealed class ContinuousWorldSmokeDriver : MonoBehaviour
    {
        private const string ProgressMessage = "test/p46/world-progress";
        [Serializable] private sealed class Report
        {
            public bool passed, homeSpawn, shopOpened, dockReached, swam, pcOpened, slept, morningHome, earlySleepSummary, reloadClean;
            public bool manualBoat, helmAboard, helmDrove, helmReturned, helmMap, helmLanded, helmStopped, helmDisconnected, helmRecovered;
            public Vector3 helmBerth;
            public List<Vector3> helmStops = new List<Vector3>();
            public int players, worldLoads, completedStep, firstDay, morningDay;
            // #326: which pier-end stop this player took (0/1 far row, 2/3 near row), when it got there and how.
            public int dockIndex = -1;
            public float dockSeconds;
            public Vector3 dockArrivalPosition;
            public List<string> travelSamples = new List<string>();
            public string dockMode = "";
            public float distance, largestTravelStep;
            public string position, phase;
            public string bedRay="",bedAnswer="";
            public float bedDistance;
            public int bedAttempts;
            public bool inBed;
            public List<string> trace = new List<string>(), errors = new List<string>();
        }
        private readonly Report report = new Report();
        private readonly Dictionary<ulong, int> progress = new Dictionary<ulong, int>();
        private SessionNetworkAdapter adapter;
        private NetworkManager manager;
        private CustomMessagingManager messages;
        private NetworkPlayer local;
        private int expected, slot, step, waypoint, firstDay;
        private string output;
        private float deadline, nextReport, waitUntil, aimAt, nextTrace, nextBedRetry;
        private Vector3 previous;
        private bool tracking, finished, leaving, dockRearWaiting;
        // #326 (-p326-dock-rush): no side staging for the rear slots and no waiting for the front row; everyone walks
        // straight to the pier end. With -p326-dock-fixed each keeps its slot's stop (the old layout, to reproduce the
        // jam); otherwise a diver reaching the pier root takes the farthest stop not already taken by someone ahead of
        // it on the pier, as people fill a narrow jetty from its end, so a standing pair never seals the far row.
        private static bool DockRush => Arg("-p326-dock-rush") == "1";
        private static bool DockFixed => Arg("-p326-dock-fixed") == "1";
        // Everyone first gathers on the sand short of the ledge and all leave together once the four are there; with
        // -p326-dock-reverse the two bound for the far row (fixed slots 0/1) leave 1.5 s after the other two, the order
        // that sealed the far row in #207's four-process artifact.
        private static bool DockReverse => Arg("-p326-dock-reverse") == "1";
        private static Vector3 DockGather(int playerSlot) => P(7.9f + 0.75f * playerSlot, -13.2f);
        // Leaving the gather spots together, two lanes onto the ledge (west for the two western spots, east for the
        // others), the inner diver of each pair in front and the outer 1.2 m behind, so no two divers ever head for the
        // same point before the pier. Which stop each then takes is ClaimDockStop's.
        private static Vector3 DockLane(int playerSlot) => P(playerSlot < 2 ? 8.45f : 9.55f,
            playerSlot == 1 || playerSlot == 2 ? -9.0f : -10.2f);
        private float dockReleaseAt, dockGatherSince;
        private bool dockClaimed;
        private float dockStepStart;
        private bool sawWorldOwner;
        private List<Vector3> route;
        private bool manualHelm, helmDisconnect;
        private float nextHelmCheck, coastCheckUntil, coastDistanceLimit;
        private Vector3 coastCheckPose;
        private float helmBerthYaw;
        private int helmLeg;

        private static string Arg(string key, string fallback = "")
        {
            var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, key);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Arg("-p46-world-role").Length == 0) return;
            if (Arg("-p46-mute") == "1") AudioListener.volume = 0f;
            var go = new GameObject(nameof(ContinuousWorldSmokeDriver));
            DontDestroyOnLoad(go); go.AddComponent<ContinuousWorldSmokeDriver>();
        }

        private IEnumerator Start()
        {
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
            output = Arg("-p1-report"); expected = int.Parse(Arg("-p46-world-count", "2"));
            manualHelm = Arg("-p411-helm-check") == "1";
            helmDisconnect = manualHelm && Arg("-p411-helm-disconnect") == "1";
            slot = int.Parse(Arg("-p46-world-slot", "0"));
            deadline = Time.realtimeSinceStartup + 230f;
            SceneManager.sceneLoaded += SceneLoaded;
            Application.logMessageReceived += Log;
            yield return null; yield return null;
            adapter = FindFirstObjectByType<SessionNetworkAdapter>();
            manager = adapter.GetComponent<NetworkManager>();
            var port = ushort.Parse(Arg("-p46-world-port", "19777"));
            // Optional explicit host is for *actual separate-computer* regression.
            // Default remains localhost for existing 1/2/4 runner; no network authority changes.
            var started = slot == 0 ? adapter.CreateRoom(port) :
                adapter.JoinRoom(Arg("-p46-world-host", "127.0.0.1"), port);
            if (!started) Fail("Could not start session: " + adapter.Connection.LastError);
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == ContinuousTownLayout.SceneName) report.worldLoads++;
        }

        private void Update()
        {
            if (finished || adapter == null) return;
            if (Time.realtimeSinceStartup > deadline)
            { RecordTravelSample("timeout"); Fail($"Timed out at step {step} waypoint {waypoint} position={PositionForReport(local)} target={(route != null && waypoint < route.Count ? route[waypoint].ToString() : "none")} bedRay={report.bedRay} bedAnswer={report.bedAnswer} inBed={report.inBed} attempts={report.bedAttempts}"); return; }
            if (leaving)
            {
                if (adapter.Connection.Status == ConnectionStatus.Offline) Finish();
                return;
            }
            // In a continuous-world test a disappearing connection after a live
            // owner has joined is a failure, not a waypoint timeout. Final host
            // shutdown is already handled by the 'leaving' path / step 9.
            if (sawWorldOwner && step > 0 && step < 9 &&
                adapter.Connection.Status == ConnectionStatus.Offline)
            {
                Fail($"Connection lost during world travel at step {step} waypoint {waypoint}");
                return;
            }
            if (adapter.Connection.Status != ConnectionStatus.Connected || adapter.Connection.IsSceneLoading) return;
            if (messages == null && manager.CustomMessagingManager != null)
            {
                messages = manager.CustomMessagingManager;
                if (adapter.IsAuthority) messages.RegisterNamedMessageHandler(ProgressMessage, ProgressReceived);
            }
            var players = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).Where(p => p.IsSpawned).ToArray();
            report.players = Math.Max(report.players, players.Length);
            local = players.FirstOrDefault(p => p.IsOwner);
            if (OwnerLostDuringWorld(step, sawWorldOwner, adapter.Connection.IsSceneLoading, local != null))
            {
                Fail($"Local owner despawned during world travel at step {step} waypoint {waypoint}: connected={manager.ConnectedClientsIds.Count}/{expected}");
                return;
            }
            if (local == null) return;
            if (SceneManager.GetActiveScene().name == ContinuousTownLayout.SceneName)
                sawWorldOwner = true;
            local.ReadKeyboard = false;
            var state = adapter.Session.State;
            var sync = local.GetComponent<EconomyPlayerSync>();
            if (step == 0 && state.Revision == 0)
            {
                if (adapter.Session.Roster.TryGetValue(new PlayerId(local.OwnerClientId), out var ready) && !ready)
                    adapter.ToggleReady();
                if (adapter.IsAuthority && adapter.Session.Roster.Count == expected && adapter.Session.Roster.Values.All(r => r))
                    adapter.AdvancePhase();
                return;
            }
            if (SceneManager.GetActiveScene().name != ContinuousTownLayout.SceneName) return;
            // #207: once all players have entered the continuous world, a missing
            // peer is an immediate regression failure. Do not misreport the next
            // AllAt phase barrier as a dock / waypoint collision timeout.
            if (adapter.IsAuthority && RequiredParticipantDisconnected(step, expected, manager.ConnectedClientsIds.Count) &&
                !(helmDisconnect && report.helmAboard && manager.ConnectedClientsIds.Count == expected - 1))
            {
                Fail($"Required player disconnected at step {step} waypoint {waypoint}: connected={manager.ConnectedClientsIds.Count}/{expected} ids={string.Join(",", manager.ConnectedClientsIds)}");
                return;
            }
            if (step == 0)
            {
                var home = ContinuousTownLayout.HomeRig.Spawn(slot);
                report.homeSpawn = Vector3.Distance(local.transform.position, home) < 0.7f;
                // Scene completion and the authoritative spawn transform can arrive on adjacent ticks.
                if (!report.homeSpawn)
                {
                    if (waitUntil == 0) waitUntil = Time.realtimeSinceStartup + 5f;
                    if (Time.realtimeSinceStartup > waitUntil) Fail("Product spawn is outside home slot " + slot);
                    return;
                }
                firstDay = sync.DayNumber.Value;
                report.firstDay = firstDay;
                if (int.TryParse(Arg("-p46-world-reload-day"), out var reloadDay))
                {
                    var summary = adapter.GetComponent<DayNetworkBinding>().Engine.LastSummary;
                    report.reloadClean = firstDay == reloadDay && summary != null && summary.DayNumber == reloadDay - 1 &&
                        summary.Reason == DayCloseReason.EarlySleep;
                    Finish(); return;
                }
                previous = local.transform.position; tracking = true;
                waitUntil = Time.realtimeSinceStartup + slot * 2f;
                SetRoute(Outward()); SetStep(1);
            }
            if (!manualHelm || step < 2) Track(sync);
            if (finished) return;
            if (Time.realtimeSinceStartup >= nextTrace)
            {
                nextTrace = Time.realtimeSinceStartup + 5f;
                Debug.Log($"P46_WORLD_TRAVEL step={step} waypoint={waypoint} position={local.transform.position} swimming={local.Swimming.Value}");
                RecordTravelSample("travel");
            }
            if (Time.realtimeSinceStartup >= nextReport)
            {
                nextReport = Time.realtimeSinceStartup + 0.25f;
                if (adapter.IsAuthority) progress[local.OwnerClientId] = step;
                else if (messages != null)
                {
                    using var writer = new FastBufferWriter(4, Allocator.Temp);
                    writer.WriteValueSafe(step);
                    messages.SendNamedMessage(ProgressMessage, NetworkManager.ServerClientId, writer);
                }
            }
            switch (step)
            {
                case 1:
                    if (Time.realtimeSinceStartup < waitUntil) { Stop(); return; }
                    if (dockStepStart <= 0f) dockStepStart = Time.realtimeSinceStartup;
                    if (DockRush && expected == 4 && route != null && waypoint == route.Count - 2 && !DockReleased()) { Stop(); return; }
                    if (DockRush && !dockClaimed && route != null && waypoint == route.Count - 1) ClaimDockStop();
                    if (!Follow()) return;
                    if (DockRush) report.dockSeconds = Time.realtimeSinceStartup - dockStepStart;
                    report.dockArrivalPosition = local.transform.position;
                    RecordTravelSample("dock-arrival");
                    report.dockReached = !local.Swimming.Value &&
                        Mathf.Abs(local.transform.position.y - ContinuousTownLayout.WalkSurfaceY) < 0.2f;
                    if (!report.dockReached) { Fail("Dock endpoint is not dry ground"); return; }
                    SetStep(2); break;
                case 2:
                    Stop();
                    if (adapter.IsAuthority && AllAt(2) && state.Phase == SessionPhase.Prep) adapter.AdvancePhase();
                    if (state.Phase == SessionPhase.Dive)
                    {
                        if (manualHelm) { CheckManualHelm(); break; }
                        // #326: with stops taken on the pier, the stop (not the slot) orders both the departure and the
                        // spot in the water, so the first to leave takes the eastern spot and nobody squeezes between two.
                        var row = report.dockIndex >= 0 ? report.dockIndex : slot;
                        SetRoute(new[] { P(9f, -9f), P(9f, -12.5f), P(9f, -16f), P(0f, -16f), P(-6.5f, -11.2f),
                            P(-6.5f, -8.7f), new Vector3(-7.6f + row * 0.75f, 6f, -5f) });
                        // On the 2m-wide pier the rear row leaves first, so it cannot trap
                        // the front row. No actor is placed outside the authored dock.
                        waitUntil = Time.realtimeSinceStartup + (expected - 1 - row) * 2f;
                        SetStep(3);
                    }
                    break;
                case 3:
                    if (Time.realtimeSinceStartup < waitUntil) { Stop(); return; }
                    report.swam |= local.Swimming.Value;
                    if (!Follow()) return;
                    if (!report.swam) { Fail("Water route never entered swimming"); return; }
                    SetStep(4); break;
                case 4:
                    Stop();
                    if (adapter.IsAuthority && AllAt(4) && state.Phase == SessionPhase.Dive) adapter.AdvancePhase();
                    if (state.Phase == SessionPhase.Return)
                    {
                        SetRoute(Homeward()); waitUntil = Time.realtimeSinceStartup + slot * 2f; SetStep(5);
                    }
                    break;
                case 5:
                    if (Time.realtimeSinceStartup < waitUntil) { Stop(); return; }
                    if (!Follow()) return;
                    Stop();
                    report.pcOpened |= HomePcView.PanelOpen;
                    if (!report.pcOpened) return;
                    SetStep(6); break;
                case 6:
                    Stop();
                    if (adapter.IsAuthority && AllAt(6) && state.Phase == SessionPhase.Return) adapter.AdvancePhase();
                    if (state.Phase == SessionPhase.Lobby && state.Revision >= 4)
                    {
                        var bed = Bed();
                        var exit=new Vector3(bed.ExitPose.position.x,ContinuousTownLayout.WalkSurfaceY,bed.ExitPose.position.z);
                        // The exit row is also the waiting sleepers' eye-to-bed ray.
                        // Walk the lane south of it, then turn north at one's own bed
                        // (the already exercised product-day HuntFirst approach).
                        // Four players use independent bed approaches. The return step finishes
                        // at distinct southern home slots, and sending everyone through
                        // the shared east corridor caused physical body blocking in CI.
                        // Keep the proven one/two-player route untouched.
                        if (expected == 4)
                        {
                            // The scaled bed's exit pose is almost at the server's
                            // interaction limit. The failed CI guest was 3.21 m
                            // away while repeated genuine H requests were rejected.
                            // Walk closer on the same clear lane; do not extend range.
                            var bedCentre = bed.WorldPosition;
                            bedCentre.y = exit.y;
                            var bedStand = Vector3.MoveTowards(exit, bedCentre, .5f);
                            SetRoute(new[] { H(2f + slot * .8f, -2.4f),
                                new Vector3(exit.x, exit.y, exit.z - .9f), bedStand });
                        }
                        else
                            SetRoute(new[] { H(4.95f, -2.5f),
                                new Vector3(H(4.95f, 0).x, exit.y, exit.z - .9f),
                                exit - Vector3.forward * .9f, exit });
                        // Four bodies converging on the identical narrow corridor waypoint
                        // can physically block one another. Stage bed approaches from the
                        // already-authored distinct return slots; keep real movement/raycast.
                        // Solo and two-player acceptance retain their existing timing.
                        waitUntil = Time.realtimeSinceStartup + (expected == 4 ? slot * 6f : 0f);
                        SetStep(7);
                    }
                    break;
                case 7:
                    if (Time.realtimeSinceStartup < waitUntil) { Stop(); return; }
                    if (!Follow()) { aimAt=0; return; }
                    Aim(Bed().GetComponent<Collider>().bounds.center);
                    if (aimAt == 0) aimAt = Time.realtimeSinceStartup + 0.8f;
                    if (Time.realtimeSinceStartup < aimAt) return;
                    var bedTarget=Bed().GetComponent<Collider>().bounds.center;
                    var bedEye=local.RecordingEyePosition;
                    report.bedRay=Physics.Raycast(bedEye,bedTarget-bedEye,out var bedHit,
                        HomePlayerInteractionBinding.InteractionRange,~0,QueryTriggerInteraction.Collide)?bedHit.collider.name:"none";
                    report.bedDistance=Vector3.Distance(local.transform.position,Bed().WorldPosition);
                    HomeStatusField.SetValue(adapter.GetComponent<HomePlayerInteractionBinding>(),"");
                    typeof(HomePlayerInteractionBinding).GetMethod("SendRequest", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(adapter.GetComponent<HomePlayerInteractionBinding>(), new object[] { (byte)1 });
                    report.bedAttempts++;
                    nextBedRetry = Time.realtimeSinceStartup + 1.25f;
                    SetStep(8); break;
                case 8:
                    report.inBed=local.Seated.Value;
                    var bedAnswer=HomeStatusField.GetValue(adapter.GetComponent<HomePlayerInteractionBinding>()) as string;
                    if(!string.IsNullOrEmpty(bedAnswer))report.bedAnswer=bedAnswer;
                    // A first H request can be rejected while the host is still receiving
                    // the owner's view direction. Re-aim and issue a NEW genuine H request
                    // only for InvalidTarget, never fake sleep or bypass the server ray.
                    // The existing overall deadline still bounds every retry.
                    if (!local.Seated.Value && bedAnswer == "ETKILESIM HEDEFI YOK" &&
                        Time.realtimeSinceStartup >= nextBedRetry)
                    {
                        // Another body or a delayed host correction may have
                        // moved this owner out of reach after the first attempt.
                        // Walk back to the real stand rather than sending the
                        // same invalid ray until the existing deadline expires.
                        if (expected == 4 && Vector3.Distance(local.transform.position, Bed().WorldPosition) > 2.9f)
                        {
                            var exit = Bed().ExitPose.position;
                            exit.y = ContinuousTownLayout.WalkSurfaceY;
                            var centre = Bed().WorldPosition;
                            centre.y = exit.y;
                            SetRoute(new[] { Vector3.MoveTowards(exit, centre, .5f) });
                            waitUntil = 0;
                            SetStep(7);
                            return;
                        }
                        Aim(Bed().GetComponent<Collider>().bounds.center);
                        HomeStatusField.SetValue(adapter.GetComponent<HomePlayerInteractionBinding>(), "");
                        typeof(HomePlayerInteractionBinding).GetMethod("SendRequest", BindingFlags.Instance | BindingFlags.NonPublic)
                            .Invoke(adapter.GetComponent<HomePlayerInteractionBinding>(), new object[] { (byte)1 });
                        report.bedAttempts++;
                        nextBedRetry = Time.realtimeSinceStartup + 1.25f;
                    }
                    report.slept |= local.Seated.Value || HomePlayerInteractionBinding.TryGetBed(local.OwnerClientId, out _);
                    // The last/solo H request can synchronously complete the morning before the
                    // next frame. The authoritative early-sleep summary proves that acceptance.
                    report.earlySleepSummary = sync.SummaryDayNumber.Value == firstDay &&
                        sync.SummaryReason.Value == (byte)DayCloseReason.EarlySleep;
                    report.slept |= report.earlySleepSummary;
                    // Bed placement and the explicit new-day placement are the only permitted position discontinuities.
                    if (sync.DayNumber.Value <= firstDay || local.Seated.Value || DayLock.IsLocked || !report.earlySleepSummary) return;
                    report.morningDay = sync.DayNumber.Value;
                    report.morningHome = Vector3.Distance(local.transform.position, ContinuousTownLayout.HomeRig.Spawn(slot)) < 0.7f;
                    if (!report.morningHome) { Fail("Morning did not return to the reserved home slot"); return; }
                    SetStep(9); break;
                case 9:
                    Stop();
                    if (adapter.IsAuthority && AllAt(9))
                    {
                        if (waitUntil == 0 || waitUntil < Time.realtimeSinceStartup - 10f) waitUntil = Time.realtimeSinceStartup + 2f;
                        if (Time.realtimeSinceStartup >= waitUntil) { leaving = true; adapter.LeaveRoom(); }
                    }
                    else if (!adapter.IsAuthority) { /* host shutdown finishes the run below */ }
                    break;
            }
        }

        // #295/#326: capture the current peer positions and target on every existing
        // five-second trace tick, at dock arrival and on timeout. No input or physics
        // is changed, and a failed run retains the same acceptance thresholds.
        private void RecordTravelSample(string reason)
        {
            var target = route != null && waypoint >= 0 && waypoint < route.Count
                ? route[waypoint].ToString("F3") : "none";
            var peers = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None)
                .Where(p => p.IsSpawned)
                .OrderBy(p => p.OwnerClientId)
                .Select(p => $"{p.OwnerClientId}:{p.transform.position.ToString("F3")}:swim={p.Swimming.Value}:seated={p.Seated.Value}");
            var sample = $"P46_WORLD_EVIDENCE reason={reason} t={Time.realtimeSinceStartup:F2} step={step} waypoint={waypoint} " +
                $"position={PositionForReport(local)} target={target} dockIndex={report.dockIndex} peers=[{string.Join(";", peers)}]";
            report.travelSamples.Add(sample);
            Debug.Log(sample);
        }

        private void LateUpdate()
        {
            if (!finished && adapter != null && step == 9 && !adapter.IsAuthority && adapter.Connection.Status == ConnectionStatus.Offline) Finish();
        }

        private void Track(EconomyPlayerSync sync)
        {
            if (!tracking) return;
            var delta = Vector3.Distance(previous, local.transform.position);
            previous = local.transform.position;
            if (step >= 8 || local.Seated.Value || sync.DayNumber.Value > firstDay) return;
            report.distance += delta;
            report.largestTravelStep = Mathf.Max(report.largestTravelStep, delta);
            if (delta > 1.5f) Fail("Unexpected movement discontinuity: " + delta);
            if (report.worldLoads != 1) Fail("World reloaded during daily travel: " + report.worldLoads);
        }

        private void ProgressReceived(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out int value);
            if (manager.ConnectedClients.ContainsKey(sender) && value >= 0 && value <= 9) progress[sender] = value;
        }
        // Strict world-smoke fail-fast: never reinterpret a missing peer as success
        // or change the required player count / 1.5m movement limit.
        public static bool RequiredParticipantDisconnected(int step, int expectedCount, int connectedCount) =>
            step > 0 && step < 9 && connectedCount < expectedCount;
        // One peer can lose its own NetworkPlayer while NGO is shutting down.
        // The test must still write a truthful per-process FAIL report.
        public static bool OwnerLostDuringWorld(int step, bool ownerSeen, bool sceneLoading, bool ownerPresent) =>
            step > 0 && step < 9 && ownerSeen && !sceneLoading && !ownerPresent;
        private bool AllAt(int value) => manager.ConnectedClientsIds.Count ==
            (value == 9 && helmDisconnect ? expected - 1 : expected) &&
            manager.ConnectedClientsIds.All(id => progress.TryGetValue(id, out var p) && p >= value);
        private void SetStep(int value)
        {
            step = value; report.completedStep = value;aimAt=0;
            report.trace.Add(value + " " + adapter.Session.State.Phase + " " + local.transform.position);
            Debug.Log("P46_WORLD_STEP " + report.trace.Last());
        }
        private bool homeDoorWaiting, homeDoorEntered, homeExitWaiting;
        private void SetRoute(IEnumerable<Vector3> points) { route = points.ToList(); waypoint = 0; }
        private static Vector3 P(float x, float z) => new Vector3(x, ContinuousTownLayout.WalkSurfaceY, z);
        private static Vector3 H(float x, float z) => ContinuousTownLayout.HomeOrigin + new Vector3(x, 0f, z);
        private IEnumerable<Vector3> Outward()
        {
            yield return H(-4.7f, -2f); yield return H(-4.7f, 5f); yield return HomeEntrance.InsideLanding;
            // Side by side on the street, in the lanes of the way home.
            yield return HomeStreetStop(slot, expected, HomeDoorQueueZ); yield return HomeStreetStop(slot, expected, -24f);
            // Stop in front of the real equipment store and send the same F request as keyboard input.
            // Separate standing spots let arrivals and departures pass each other at the counter.
            var shop = ContinuousTownLayout.StorefrontPositions[0] +
                Vector3.right * ((slot - (expected - 1) * 0.5f) * 0.9f);
            yield return shop + new Vector3(0f, 0f, 2.8f);
            yield return shop + new Vector3(0f, 0f, 2f);
            yield return shop + new Vector3(0f, 0f, 2.8f);
            yield return HomeStreetStop(slot, expected, -24f); yield return HomeStreetStop(slot, expected, -16f);
            // The S1 broken rowboat occupies the direct center beach crossing. Walk past its east end.
            yield return P(9f, -16f); yield return DockRush && expected == 4 ? DockGather(slot) : P(9f, -12.5f);
            // #207 four-process artifact 14173737944: rear slots 2/3 reached the
            // narrow pier before slot 1 and physically blocked its passage.
            // Stage rear slots on *opposite dry edges* of the authored dock,
            // leaving the centre approach open for slots 0/1. Solo/two-player
            // routes and the genuine physical walk are unchanged.
            yield return DockRush && expected == 4 ? DockLane(slot)
                : expected == 4 && slot >= 2 ? DockRearStage(slot) : P(9f, -9f);
            yield return DockStop(slot);
        }
        private IEnumerable<Vector3> Homeward()
        {
            yield return P(-6.5f, -8.7f); yield return P(-6.5f, -11.2f);
            // Return west of the cradle; do not cut through its collision hull at x=0, z=-12.5.
            // #207 (CI run 51028638168): three guests walked to the same (0, -24), met 0.74-0.77 m apart, 0.37-0.59 m from
            // it, and stood there until the timeout: none could get within 0.3 m. Four divers now walk home side by side.
            yield return HomeStreetStop(slot, expected, -16f); yield return HomeStreetStop(slot, expected, -24f);
            yield return HomeStreetStop(slot, expected, HomeDoorQueueZ);
            yield return HomeEntrance.InsideLanding; yield return H(4.95f, 5f);
            if (expected == 4)
            {
                // #207: host reached its final home stop but a peer remained
                // at waypoint 8. Park off the approach lane instead of walking
                // along the occupied row. This is a route hypothesis, not a
                // proven fix to gameplay collision or network transport.
                yield return H(4.95f, -.8f);
                yield return HomeReturnApproach(slot);
                yield return HomeReturnStop(slot);
            }
            else
            {
                yield return H(4.95f, -2.5f);
                yield return HomeReturnStop(slot);
            }
        }
        public const float HomeDoorQueueZ = -36f;
        // Lanes 0.9 m apart (a diver is 0.7 m wide), centred on the street. One or two players keep the old centre line.
        public static Vector3 HomeStreetStop(int playerSlot, int players, float z) =>
            P(players == 4 ? (playerSlot - 1.5f) * .9f : 0f, z);
        // The house has one door, so the lanes meet there. A diver waits in its own lane while someone is between the queue
        // line and the inside landing, or while a lower slot still stands at the head of its lane.
        public static bool HomeDoorTaken(int playerSlot, int peerSlot, Vector3 peer)
        {
            var landing = HomeEntrance.InsideLanding;
            if (Mathf.Abs(peer.x - landing.x) < 1.8f && peer.z < HomeDoorQueueZ - .5f && peer.z > landing.z - .8f) return true;
            var head = HomeStreetStop(peerSlot, 4, HomeDoorQueueZ);
            return peerSlot < playerSlot && Vector2.Distance(new Vector2(peer.x, peer.z), new Vector2(head.x, head.z)) < .5f;
        }
        private bool HomeDoorBusy()
        {
            foreach (var p in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None))
                if (p.IsSpawned && p != local && HomeDoorTaken(slot, (int)p.OwnerClientId, p.transform.position)) return true;
            return false;
        }
        // #207, CI run 52538687333: the way out starts with corridor points all four share. Everyone reached (-4.7, -43) together and
        // stood 0.31-0.66 m from it, each holding the others outside the 0.3 m arrival distance, until the timeout. The crew now
        // walks out by slot, each at least HomeExitGap behind every lower slot. Waiting for a free corridor instead was safe but cost
        // the last diver 25 s on CI (run 52554737046).
        public const float HomeExitGap = 2f;
        // Metres walked from the eastern beds along the corridor to the door; past the door nobody is held up any more.
        public static float HomeExitProgress(Vector3 position)
        {
            var home = ContinuousTownLayout.HomeOrigin;
            float x = position.x - home.x, z = position.z - home.z;
            if (position.z > HomeEntrance.InsideLanding.z + .6f) return float.PositiveInfinity;
            if (x < -4f) return 6.2f + Mathf.Clamp(z + 2f, 0f, 7f);
            return z < 2f ? Mathf.Clamp(1.5f - x, 0f, 6.2f) : 13.2f + Mathf.Max(0f, x + 4.7f);
        }
        public static bool HomeExitHolds(int playerSlot, Vector3 position, int peerSlot, Vector3 peer) =>
            peerSlot < playerSlot && HomeExitProgress(peer) < HomeExitProgress(position) + HomeExitGap;
        private bool HomeExitBusy()
        {
            foreach (var p in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None))
                if (p.IsSpawned && p != local && HomeExitHolds(slot, local.transform.position, (int)p.OwnerClientId, p.transform.position)) return true;
            return false;
        }
        public static Vector3 HomeReturnStop(int playerSlot) => H(2f + playerSlot * .8f, -2.4f);
        public static Vector3 HomeReturnApproach(int playerSlot) => H(2f + playerSlot * .8f, -.8f);

        // Bounds: continuous-world Zone_Dock x=[7,11]. The 0.7 m edge inset
        // keeps the player's 0.35 m radius inside the authored walk surface.
        public static Vector3 DockRearStage(int playerSlot) => P(playerSlot == 2 ? 7.7f : 10.3f, -9f);
        public static Vector3 DockStop(int playerSlot) => P(8.55f + (playerSlot % 2) * 0.9f,
            -4.5f - (playerSlot / 2) * 1f);
        public static bool NearDockStop(int playerSlot, Vector3 position)
        {
            var stop = DockStop(playerSlot);
            return Vector2.Distance(new Vector2(position.x, position.z), new Vector2(stop.x, stop.z)) < 0.48f;
        }
        // Holds at the gather spot until all four stand at theirs (or 40 s), then leaves; reversed, slots 0/1 1.5 s later.
        private bool DockReleased()
        {
            var now = Time.realtimeSinceStartup;
            if (dockReleaseAt > 0f) return now >= dockReleaseAt;
            if (dockGatherSince <= 0f) dockGatherSince = now;
            var players = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).Where(p => p.IsSpawned).ToArray();
            // Counted: at a gather spot, or already past it towards the pier (a diver arriving last finds the others gone).
            var gathered = players.Count(p =>
                Enumerable.Range(0, expected).Any(i => Vector2.Distance(new Vector2(p.transform.position.x, p.transform.position.z),
                    new Vector2(DockGather(i).x, DockGather(i).z)) < 0.6f) ||
                (p.transform.position.z > -12.6f && Mathf.Abs(p.transform.position.x - 9f) < 2.2f)) >= expected;
            if (!gathered && now - dockGatherSince < 40f) return false;
            dockReleaseAt = now + (DockReverse && slot < 2 ? 1.5f : 0f);
            Debug.Log($"P326_DOCK_RELEASE slot={slot} gathered={gathered} waited={now - dockGatherSince:0.0} reverse={DockReverse}");
            return now >= dockReleaseAt;
        }

        // Which pier-end stop this diver walks to, re-decided every frame until it is within 0.6 m of it, as people on a
        // narrow jetty sort themselves out: those on the pier or the ledge (z > -9.6) are ranked by how near the end they
        // are (level within 0.2 m: lower slot first); the front pair takes the far row and the next pair the near row, and
        // within a pair the western diver takes the western stop, so a pair never crosses. Every process ranks from the
        // same replicated positions, so a clash from two slightly different snapshots does not outlast the next frame.
        private void ClaimDockStop()
        {
            if (DockFixed) { dockClaimed = true; report.dockIndex = slot; report.dockMode = "fixed"; return; }
            var me = local.transform.position;
            var target = route[route.Count - 1];
            if (report.dockIndex >= 0 && Vector2.Distance(new Vector2(me.x, me.z), new Vector2(target.x, target.z)) < 0.6f)
            { dockClaimed = true; return; }
            var onPier = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None)
                .Where(p => p.IsSpawned && (p == local || (p.transform.position.z > -9.6f && Mathf.Abs(p.transform.position.x - 9f) < 2.2f)))
                .ToList();
            onPier.Sort((x, y) =>
            {
                var dz = y.transform.position.z - x.transform.position.z;
                if (Mathf.Abs(dz) > 0.2f) return dz > 0f ? 1 : -1;
                return x.OwnerClientId.CompareTo(y.OwnerClientId);
            });
            var rank = onPier.IndexOf(local);
            var pairStart = rank - rank % 2;
            var mate = rank % 2 == 0 ? pairStart + 1 : pairStart;
            var west = mate >= onPier.Count || onPier[mate] == local || me.x <= onPier[mate].transform.position.x;
            var row = Mathf.Min(pairStart / 2, 1);
            var index = row * 2 + (west ? 0 : 1);
            if (mate < onPier.Count && onPier[mate] != local && Mathf.Abs(me.x - onPier[mate].transform.position.x) < 0.05f)
                index = row * 2 + (local.OwnerClientId < onPier[mate].OwnerClientId ? 0 : 1);
            if (index != report.dockIndex)
            {
                Debug.Log($"P326_DOCK_CLAIM slot={slot} rank={rank} stop={index} at={me}");
                report.dockIndex = index;
                report.dockMode = "far-first rank=" + rank;
                route[route.Count - 1] = DockStop(index);
            }
        }

        private bool FrontRowDocked()
        {
            var players = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None);
            // Slots 0 and 1 are the host and first guest in this fixed 4-process
            // smoke scenario. A missing or still-moving peer is never a PASS.
            for (var front = 0; front <= 1; front++)
            {
                var avatar = players.FirstOrDefault(p => p.IsSpawned && p.OwnerClientId == (ulong)front);
                if (avatar == null || !NearDockStop(front, avatar.transform.position)) return false;
            }
            return true;
        }
        private HomeInteractionAnchor Bed() => FindObjectsByType<HomeInteractionAnchor>(FindObjectsSortMode.None)
            .Single(b => b.Kind == HomeInteractionKind.Bed && b.BedId == DayIds.Beds[slot]);

        private bool Follow()
        {
            if (waypoint >= route.Count) return true;
            // Rear divers wait at their real side staging marks, not in the
            // middle of the pier. Do not let either re-enter until both front
            // players have physically reached their own dock endpoints.
            if (step == 1 && expected == 4 && slot >= 2 && waypoint == route.Count - 1 && !DockRush)
            {
                if (!FrontRowDocked())
                {
                    if (!dockRearWaiting)
                        Debug.Log($"P207_DOCK_QUEUE_WAIT slot={slot} stage={local.transform.position} frontNotAtStops");
                    dockRearWaiting = true;
                    Stop();
                    return false;
                }
                if (dockRearWaiting)
                    Debug.Log($"P207_DOCK_QUEUE_RELEASE slot={slot} position={local.transform.position}");
                dockRearWaiting = false;
            }
            // #207: out of the house in a spaced line (see HomeExitHolds); waypoint 2 is the inside landing.
            if (step == 1 && expected == 4 && waypoint <= 2)
            {
                if (HomeExitBusy())
                {
                    if (!homeExitWaiting) Debug.Log($"P207_HOME_EXIT_HOLD slot={slot} waypoint={waypoint} at={local.transform.position}");
                    homeExitWaiting = true; Stop(); return false;
                }
                homeExitWaiting = false;
            }
            // #207: single file through the house door on the way home (see HomeDoorTaken).
            if (step == 5 && expected == 4 && waypoint == 5 && !homeDoorEntered)
            {
                if (HomeDoorBusy())
                {
                    if (!homeDoorWaiting) Debug.Log($"P207_HOME_DOOR_WAIT slot={slot} at={local.transform.position}");
                    homeDoorWaiting = true; Stop(); return false;
                }
                Debug.Log($"P207_HOME_DOOR_ENTER slot={slot} waited={homeDoorWaiting} at={local.transform.position}");
                homeDoorEntered = true;
            }
            var target = route[waypoint];
            var heading = target - local.transform.position;
            var flat = new Vector2(heading.x, heading.z).magnitude;
            // Dry-route y is a floor datum, not a command to swim above the water surface.
            // Only the explicit final submerged waypoint requires its target depth.
            var needsDepth = step == 3 && waypoint == route.Count - 1;
            var tolerance=step==7 && waypoint==route.Count-1?.08f:.3f;
            if (flat < tolerance && (!needsDepth || Mathf.Abs(heading.y) < 0.5f))
            {
                // The request is aim/range validated by the host; no service id or reward fixture.
                if (step == 1 && waypoint == 6)
                {
                    Aim(ContinuousTownLayout.StorefrontPositions[0] + Vector3.up);
                    if (aimAt == 0) aimAt = Time.realtimeSinceStartup + 0.7f;
                    if (Time.realtimeSinceStartup < aimAt) return false;
                    local.SubmitServiceInteractionLocal();
                    if (!local.GetComponent<EconomyPlayerSync>().ShopOpen) return false;
                    report.shopOpened = true; aimAt = 0;
                }
                waypoint++; return waypoint >= route.Count;
            }
            // A fresh campaign now has the real broken hull on the dry beach. Keep the
            // original waypoint/service assertions, but walk around that solid hull just
            // like the physical-repair driver instead of steering straight through it.
            var repair = BoatRepairNetworkBinding.Instance;
            if (!local.Swimming.Value && repair != null && repair.Blocking)
            {
                heading = repair.NextAround(local.transform.position, target) - local.transform.position;
                flat = new Vector2(heading.x, heading.z).magnitude;
            }
            // #207: the aisle round the display table takes one diver. Lanes 0/2 share the west aisle and 1/3 the east one, so
            // with four players one could walk in while another walks out of the same aisle and the two capsules locked face
            // to face (player0 leaving at (-11.65, -26.30), player2 entering at (-12.00, -25.67), 0.72 m apart). A diver
            // about to enter waits outside, as a person would, while someone is still inside on its side of the table.
            if (!local.Swimming.Value && !TownStoreRoute.InStore(local.transform.position) && TownStoreRoute.InStore(target) &&
                SameAisleOccupied())
            { Stop(); return false; }
            // #249: the equipment shop is a building with one door: steer through the door and the aisle, but count arrival at the real waypoint.
            if (!local.Swimming.Value)
            {
                var steer = TownStoreRoute.Next(local.transform.position, target, slot);
                if (steer != target) { heading = steer - local.transform.position; flat = new Vector2(heading.x, heading.z).magnitude; }
            }
            var yaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
            var move = Vector3.forward;
            if (local.Swimming.Value)
            {
                // Climbing out of the sea must use the actual wade slope and upward input.
                move.y = Mathf.Clamp(heading.y, -1f, 1f);
                if (flat < 0.15f) move.z = 0f;
            }
            // Retain the submerged route's existing input, but ease into dry
            // waypoints so slow 4-process frames cannot repeatedly overshoot
            // the short home/store turns. Do not change the movement QA gate.
            var throttle = local.Swimming.Value ? Mathf.Min(1f, Mathf.Max(flat, Mathf.Abs(heading.y)))
                : TownStoreRoute.ApproachThrottle(flat);
            local.SubmitLocalInput(move.normalized * throttle, yaw, 0f);
            return false;
        }
        private void Stop() => local.SubmitLocalInput(Vector3.zero, 0f, 0f);

        // The check walks the product dock route first and then uses the same
        // boarding, phase and throttle calls as the keyboard.
        private void CheckManualHelm()
        {
            var trip = local.GetComponent<BoatTripPlayerSync>();
            if (trip == null || !trip.BoatVisible.Value) return;
            if (!trip.ManualMode.Value)
            {
                Fail("An ordinary campaign did not enable the manual helm");
                return;
            }
            report.manualBoat = true;
            if (Time.realtimeSinceStartup < nextHelmCheck) return;
            nextHelmCheck = Time.realtimeSinceStartup + .05f;
            var pose = trip.BoatWorldPosition.Value;
            var phase = (BoatTripPhase)trip.Phase.Value;
            var speed = trip.BoatPlanarVelocity.Value.magnitude;
            var atRest = speed < .04f;

            if (!report.helmAboard)
            {
                if (!trip.IsSeated)
                {
                    if (helmDisconnect && trip.SeatedCount.Value < slot) return;
                    trip.RequestBoardNearestLocal();
                    nextHelmCheck += .5f;
                    return;
                }
                if (trip.SeatedCount.Value != expected) return;
                report.helmAboard = true;
                report.helmBerth = pose;
                helmBerthYaw = trip.BoatYaw.Value;
            }

            var forward = Quaternion.Euler(0f, helmBerthYaw, 0f) * Vector3.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            var relative = pose - report.helmBerth;
            if (phase == BoatTripPhase.Docked && !report.helmDrove)
            {
                if (trip.IsAtHelm)
                {
                    trip.RequestManualPhaseLocal(BoatTripPhase.Outbound);
                    nextHelmCheck += .5f;
                }
                return;
            }
            if (phase != BoatTripPhase.Docked && Vector3.Dot(relative, forward) > 8f)
                report.helmDrove = true;
            if (helmDisconnect && CheckHelmDisconnect(trip, pose, speed, phase)) return;
            if (phase == BoatTripPhase.Inbound) report.helmReturned = true;
            if (phase == BoatTripPhase.Docked && report.helmReturned)
            {
                if (trip.IsSeated)
                {
                    trip.RequestDisembarkLocal();
                    nextHelmCheck += .5f;
                    return;
                }
                report.helmLanded = !local.Swimming.Value && local.transform.position.y > 8.25f;
                report.helmMap = HelmMapMatches(pose);
                if (report.helmLanded && report.helmMap) SetStep(9);
                return;
            }

            if (!trip.IsAtHelm)
            {
                trip.SubmitHelmInputLocal(-1f, 1f);
                return;
            }

            if (!helmDisconnect && phase == BoatTripPhase.Outbound && helmLeg == 1 && !report.helmStopped &&
                (coastCheckUntil > 0f || (Vector3.Dot(relative, forward) > 6f && speed > .3f)))
            {
                // Stop sending while throttle is held. The host lease must brake
                // independently of a client's neutral sample.
                if (coastCheckUntil == 0f)
                {
                    coastCheckUntil = Time.realtimeSinceStartup + .85f;
                    coastCheckPose = pose;
                    BoatManualMotion.TryGetProfile((BoatHullKind)trip.HullKind.Value, out var maxSpeed, out _, out _, out _);
                    // A final valid command may remain active for its entire
                    // lease; allow one mirror interval before measuring from it.
                    coastDistanceLimit = maxSpeed * ((float)BoatTripManager.HelmInputTimeoutSeconds + .1f) + .05f;
                }
                if (Time.realtimeSinceStartup < coastCheckUntil) return;
                var drift = Vector3.Distance(pose, coastCheckPose);
                if (!atRest || drift > coastDistanceLimit)
                {
                    Fail($"The helm did not stop safely when input expired. Speed={speed:F3} drift={drift:F3}/{coastDistanceLimit:F3}");
                    return;
                }
                report.helmStopped = true;
            }
            if (phase == BoatTripPhase.Outbound)
            {
                var target = report.helmBerth + (helmLeg == 0 ? forward * 4.5f :
                    helmLeg == 1 ? forward * 9f + right * 2.2f : forward * 13f + right * 2.2f);
                if (helmLeg < 3 && PilotToward(trip, pose, target, false, .55f))
                {
                    report.helmStops.Add(pose);
                    helmLeg++;
                }
                if (helmLeg == 3 && atRest)
                {
                    trip.RequestManualPhaseLocal(BoatTripPhase.Inbound);
                    nextHelmCheck += .5f;
                }
                return;
            }
            if (phase != BoatTripPhase.Inbound) return;

            var reverseTarget = report.helmBerth + (helmLeg == 3 ? forward * 9f + right * 2f :
                helmLeg == 4 ? forward * 4f : Vector3.zero);
            if (PilotToward(trip, pose, reverseTarget, true, helmLeg >= 5 ? .15f : .4f))
            {
                if (helmLeg < 5) helmLeg++;
                else if (atRest)
                {
                    Debug.Log($"P411_HELM_DOCK pose={pose:F3} berth={report.helmBerth:F3} yaw={trip.BoatYaw.Value:F2} " +
                        $"berthYaw={helmBerthYaw:F2} last={trip.LastReasonCode.Value}");
                    trip.RequestManualPhaseLocal(BoatTripPhase.Docked);
                    nextHelmCheck += .5f;
                }
            }
        }

        private static bool PilotToward(BoatTripPlayerSync trip, Vector3 pose, Vector3 target, bool reverse, float tolerance)
        {
            var heading = Vector3.ProjectOnPlane(target - pose, Vector3.up);
            var distance = heading.magnitude;
            if (distance <= tolerance)
            {
                trip.SubmitHelmInputLocal(0f, 0f);
                return true;
            }
            var headingYaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg + (reverse ? 180f : 0f);
            var error = Mathf.DeltaAngle(trip.BoatYaw.Value, headingYaw);
            var sign = reverse ? -1f : 1f;
            var throttle = Mathf.Clamp(distance * .3f, .08f, Mathf.Abs(error) > 35f ? .35f : .85f);
            trip.SubmitHelmInputLocal(sign * throttle, sign * Mathf.Clamp(error / 25f, -1f, 1f));
            return false;
        }

        private bool CheckHelmDisconnect(BoatTripPlayerSync trip, Vector3 pose, float speed, BoatTripPhase phase)
        {
            if (phase != BoatTripPhase.Outbound) return false;
            if (trip.SeatedCount.Value == expected)
            {
                if (!trip.IsAtHelm || !report.helmDrove || speed <= .3f) return false;
                if (slot == 0) { Fail("The guest did not take the helm for the disconnect check"); return true; }
                report.helmDisconnected = true;
                leaving = true;
                adapter.LeaveRoom();
                return true;
            }
            if (trip.SeatedCount.Value != expected - 1) return true;
            if (coastCheckUntil == 0f)
            {
                coastCheckUntil = Time.realtimeSinceStartup + .85f;
                coastCheckPose = pose;
            }
            if (Time.realtimeSinceStartup < coastCheckUntil) return true;
            if (speed >= .04f || Vector3.Distance(pose, coastCheckPose) > .45f)
            { Fail("The boat continued moving after the driver disconnected"); return true; }
            report.helmStopped = true;
            if (adapter.IsAuthority && !trip.IsAtHelm)
            {
                trip.RequestHelmSeatLocal();
                nextHelmCheck += .5f;
                return true;
            }
            report.helmRecovered = FindObjectsByType<BoatTripPlayerSync>(FindObjectsSortMode.None)
                .Any(peer => peer.IsSpawned && peer.OwnerClientId == NetworkManager.ServerClientId && peer.IsAtHelm);
            if (report.helmRecovered) SetStep(9);
            return true;
        }

        private static bool HelmMapMatches(Vector3 pose)
        {
            if (!DiveRegionField.TryFind(out var region) || !region.TryWorldToMap(pose, out var map)) return false;
            var icons = BoatMapView.LastIcons;
            return icons.Any(icon => icon.IconId == BoatMapPresenter.DockIconId) &&
                DiveRouteAnchors.AnchorPoints.All(id => icons.Any(icon => icon.IconId == id)) &&
                icons.Any(icon => icon.IconId == BoatTripIds.BoatId &&
                    Vector2.Distance(map, new Vector2(icon.MapX, icon.MapZ)) < .002f);
        }
        private bool SameAisleOccupied()
        {
            return FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).Any(p => p != local && p.IsSpawned &&
                TownStoreRoute.BlocksEntry(slot, p.transform.position));
        }
        private void Aim(Vector3 target)
        {
            var direction = target - local.GetComponentInChildren<Camera>(true).transform.position;
            local.SubmitLocalInput(Vector3.zero, Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg,
                -Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg);
        }
        private void Log(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error) report.errors.Add(message);
        }
        private static readonly FieldInfo HomeStatusField=typeof(HomePlayerInteractionBinding)
            .GetField("statusMessage",BindingFlags.Instance|BindingFlags.NonPublic);
        // A disconnected owner can be a destroyed Unity object with a live C# wrapper.
        // `player?.transform` only checks managed null and can throw before the failure report is written.
        public static string PositionForReport(NetworkPlayer player) =>
            player != null ? player.transform.position.ToString() : "missing";
        private void Fail(string reason) { report.errors.Add(reason); Finish(); }
        private void Finish()
        {
            if (finished) return;
            finished = true;
            report.position = PositionForReport(local);
            report.phase = adapter != null && adapter.Session != null ? adapter.Session.State.Phase.ToString() : "missing";
            report.passed = step == 9 && report.players == expected && report.worldLoads == 1 && report.homeSpawn &&
                report.shopOpened && report.dockReached && report.swam && report.pcOpened && report.slept && report.morningHome &&
                report.distance > 120f && report.errors.Count == 0;
            if (Arg("-p46-world-reload-day").Length > 0)
                report.passed = report.reloadClean && report.homeSpawn && report.players == 1 && report.worldLoads == 1 && report.errors.Count == 0;
            if (manualHelm)
                report.passed = step == 9 && report.players == expected && report.worldLoads == 1 && report.homeSpawn &&
                    report.dockReached && report.manualBoat && report.helmAboard && report.helmDrove && report.helmReturned &&
                    report.helmLanded && report.helmMap && report.errors.Count == 0 &&
                    (report.helmStops.Count == 0 || (report.helmStops.Count == 3 && report.helmStopped));
            if (helmDisconnect)
                report.passed = report.players == expected && report.worldLoads == 1 && report.homeSpawn && report.dockReached &&
                    report.manualBoat && report.helmAboard && report.errors.Count == 0 &&
                    (report.helmDisconnected || (step == 9 && report.helmStopped && report.helmRecovered));
            File.WriteAllText(output, JsonUtility.ToJson(report, true));
            Debug.Log("P46_WORLD_RESULT passed=" + report.passed);
            Application.Quit(report.passed ? 0 : 1);
        }
    }
}
