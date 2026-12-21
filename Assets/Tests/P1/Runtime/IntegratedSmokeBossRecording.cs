using System.Collections.Generic;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Network;
using DeepDive.Session;
using DeepDive.World;
using Unity.Netcode;
using UnityEngine;

namespace DeepDive.P1.Lab
{
    // #403 (-p403-boss-recording, on top of -p4-boss-acceptance): the guest films the live boss through the product
    // bridge (owner camera ray -> world key -> host registry -> host-judged take), the crew then kills it and swims home,
    // and the host proves the take became one recording right and one real clip that plays and is published once.
    // Nothing here fakes a target, a duration or a quality: the money and the camera are a labelled seed only.
    public sealed partial class IntegratedSmokeDriver
    {
        public sealed partial class Result
        {
            public bool bossRecRoleResolved, bossRecRecorder, bossRecSeeded, bossRecAimed, bossRecStarted, bossRecStopped, bossRecQueued, bossRecClipReady,
                bossRecPlays, bossRecFarRefused, bossRecAtPc, bossRecPublishAccepted, bossRecRepublishRefused, bossRecPublishedOnce, bossRecHostDone;
            public float bossRecSeconds;
            public int bossRecQuality, bossRecJudgedQuality;   // Judged: the host's grade when the take stopped, before the safe return
            public float bossRecJudgedSeconds, bossRecJudgedScore;
            public string bossRecStopStatus = "", bossRecRepublishReason = "";
            public List<string> bossRecTrace = new List<string>();
        }

        private bool BossRecording => BossAcceptance && Arg("-p403-boss-recording") == "1";

        // Seconds the camera holds the boss, and the hold-fire window every process keeps after the fight opens.
        private const float BossFilmSeconds = 12f;
        private const float BossHoldFire = 17f;

        private bool bossRecCameraSeeded;
        private float bossActiveSince;
        private float bossRecStartedAt;
        private float bossRecNextAction;
        private int bossRecPublishStage;
        private ulong bossRecPublishRequest;

        private bool IsBossRecorder(NetworkPlayer local)
        {
            var guests = adapter.Session.Roster.Keys.Where(k => k.Value != 0).OrderBy(k => k.Value).ToArray();
            var recorder = guests.Length > 0 ? guests[0].Value : 0UL;
            return local.OwnerClientId == recorder;
        }

        private PlayerId BossRecorderId()
        {
            var guests = adapter.Session.Roster.Keys.Where(k => k.Value != 0).OrderBy(k => k.Value).ToArray();
            return guests.Length > 0 ? guests[0] : new PlayerId(0);
        }

        // The deep boss is about 30 m down: the P4.3 low-light rule leaves only the professional camera able to film it.
        private void SeedBossRecorderCamera(SessionState state)
        {
            if (bossRecCameraSeeded || state.Phase != SessionPhase.Prep || adapter.Connection.IsSceneLoading) return;
            bossRecCameraSeeded = true;
            var economy = adapter.GetComponent<EconomyManager>();
            var seed = economy.ExportSaveData("smoke", "smoke");
            // Filming and then killing the boss does not fit the starter tank: the first run's host waited out the 12 s take and
            // ran dry on the way home. The crew wears the shop's own first tube (+30 s); no oxygen rule is touched.
            var crew = adapter.Session.Roster.Keys.ToArray();
            seed.SharedBalance = 150 + 400 + 900 + 100 * crew.Length;
            economy.TryRestore(seed);
            var recorder = BossRecorderId();
            result.bossRecSeeded =
                economy.TryPurchase(recorder, EconomyManager.CameraBasicId, 40301).Accepted &&
                economy.TryPurchase(recorder, EconomyManager.CameraAdvancedId, 40302).Accepted &&
                economy.TryPurchase(recorder, EconomyManager.CameraProId, 40303).Accepted;
            var tubeRequest = 40310UL;
            foreach (var diver in crew) result.bossRecSeeded &= economy.TryPurchase(diver, "tube-1", tubeRequest++).Accepted;
            if (!result.bossRecSeeded) result.errors.Add("boss recorder camera seed rejected");
        }

        // Called by the arena step every frame while the process aims at the boss. True = this process may shoot now.
        private bool BossFilmingAllowsFire(NetworkPlayer local, BossEncounterSnapshot boss)
        {
            if (!BossRecording) return true;
            if (boss.Phase != BossEncounterPhase.Active || boss.Health <= 0f) return true;
            if (bossActiveSince == 0f) bossActiveSince = Time.realtimeSinceStartup;
            // Latched while the session is live: the roster is already empty when the result is judged.
            result.bossRecRoleResolved = true;
            result.bossRecRecorder = IsBossRecorder(local);
            if (result.bossRecRecorder) FilmBoss(local);
            return Time.realtimeSinceStartup - bossActiveSince >= BossHoldFire &&
                   (!IsBossRecorder(local) || result.bossRecStopped || bossRecStartedAt == 0f);
        }

        private void FilmBoss(NetworkPlayer local)
        {
            var bridge = adapter.GetComponent<RecordingNetworkBridge>();
            if (bridge == null || result.bossRecStopped || Time.realtimeSinceStartup < bossRecNextAction) return;

            if (bridge.IsRecordingLocal)
            {
                if (!result.bossRecStarted)
                {
                    result.bossRecStarted = true;
                    bossRecStartedAt = Time.realtimeSinceStartup;
                    result.bossRecTrace.Add($"started t={Time.realtimeSinceStartup - sceneStarted:0.0} eye={local.RecordingEyePosition}");
                }
                if (Time.realtimeSinceStartup - bossRecStartedAt < BossFilmSeconds) return;
                bossRecNextAction = Time.realtimeSinceStartup + 0.75f;
                bridge.ToggleRecordingLocal();
                return;
            }

            if (result.bossRecStarted)
            {
                // The host answered the stop (or closed the take itself): the take is over.
                result.bossRecStopped = true;
                result.bossRecStopStatus = bridge.CurrentStatus;
                result.bossRecTrace.Add($"stopped t={Time.realtimeSinceStartup - sceneStarted:0.0} status={result.bossRecStopStatus}");
                local.SetHeldEquipmentLocal(HeldEquipmentMode.Harpoon);
                return;
            }

            // The product bridge sends what the owner camera's centre ray hits. Wait until that ray really meets the boss
            // body (the previous frame's view can still point elsewhere), then press record exactly as a player does.
            var camera = local.GetComponentInChildren<Camera>(true);
            if (camera == null || !Physics.Raycast(camera.ViewportPointToRay(new Vector3(.5f, .5f, 0f)),
                    out var hit, 35f, ~0, QueryTriggerInteraction.Ignore) ||
                hit.collider.GetComponentInParent<BossRecordingSubject>() == null) return;
            if (!result.bossRecAimed)
            {
                result.bossRecAimed = true;
                result.bossRecTrace.Add($"aimed t={Time.realtimeSinceStartup - sceneStarted:0.0} hit={hit.collider.name} d={hit.distance:0.0}");
            }
            bossRecNextAction = Time.realtimeSinceStartup + 0.75f;
            bridge.ToggleRecordingLocal();
        }

        // Host: the take must become exactly one recording right and one real clip; the recorder publishes it once.
        private void HostBossRecordingChecks()
        {
            if (!BossRecording || !adapter.IsAuthority || result.bossRecHostDone) return;
            var phase = adapter.Session.State.Phase;
            var recorder = BossRecorderId();
            var director = adapter.GetComponent<RecordingWorldBinding>()?.Binding?.Director;
            if (phase == SessionPhase.Dive && director != null &&
                director.TryGetBestClaim(recorder, DeepProgressionIds.BossId, out var claim))
            {
                result.bossRecJudgedQuality = claim.Quality;
                result.bossRecJudgedSeconds = claim.ValidSeconds;
                result.bossRecJudgedScore = claim.Score01;
            }
            if (phase != SessionPhase.Return && phase != SessionPhase.Lobby) return;

            var economy = adapter.GetComponent<EconomyManager>();
            foreach (var item in economy.PendingTurnIns())
            {
                if (item.Kind != TurnInKind.Recording || item.SubjectId != DeepProgressionIds.BossId ||
                    !item.Carrier.Equals(recorder) || item.Quality < 1) continue;
                result.bossRecQueued = true;
                result.bossRecQuality = item.Quality;
                result.bossRecSeconds = item.ValidDurationSeconds;
            }

            var media = adapter.GetComponent<MediaNetworkBinding>();
            if (media == null) return;
            var clips = media.Channel.Clips().Where(c => c.SubjectId == DeepProgressionIds.BossId && c.Owner.Equals(recorder)).ToArray();
            var ready = clips.FirstOrDefault(c => c.MediaReady && c.SafeReturned);
            if (!string.IsNullOrEmpty(ready.ClipId))
            {
                if (!result.bossRecClipReady)
                    result.bossRecTrace.Add($"clip {ready.ClipId} quality={ready.Quality} seconds={ready.DurationSeconds:0.0} bytes={ready.SizeBytes}");
                result.bossRecClipReady = true;
                result.bossRecPlays |= ClipPlayback.CanPlay(ready.ClipId) && ClipPlayback.TryPlay(ready.ClipId);
            }

            var published = media.Channel.Publications().Count(p => p.SubjectId == DeepProgressionIds.BossId);
            result.bossRecPublishedOnce = published == 1;
            if (published > 1) result.errors.Add($"boss clip published {published} times");
            // Leave the guest's second publish time to reach the host and be refused before the room moves on.
            if (result.bossRecQueued && result.bossRecClipReady && result.bossRecPlays && published == 1)
            {
                if (bossRecPublishStage == 0) { bossRecPublishStage = 1; bossRecNextAction = Time.realtimeSinceStartup + 4f; }
                else if (Time.realtimeSinceStartup >= bossRecNextAction) result.bossRecHostDone = true;
            }
        }

        // Recorder: the request the home PC sends. From the shore the host must refuse it; at the physical PC (walked to, no
        // teleport) the first is queued and the second refused because the clip is already published, not for any other reason.
        private void GuestPublishBossClip(NetworkPlayer local)
        {
            if (!BossRecording || local == null || !IsBossRecorder(local) || adapter.IsAuthority) return;
            var phase = adapter.Session.State.Phase;
            if (phase != SessionPhase.Return && phase != SessionPhase.Lobby) return;
            var mine = MediaNetworkBinding.Mirrored.Clips?.FirstOrDefault(c => c.SubjectId == DeepProgressionIds.BossId &&
                c.OwnerPlayerId == local.OwnerClientId && c.MediaReady && c.SafeReturned);
            if (mine == null) return;

            switch (bossRecPublishStage)
            {
                case 0:
                    AskBossPublish(mine.ClipId, "uzaktan", 1);
                    break;
                case 1:
                    if (!BossPublishAnswered("far")) return;
                    result.bossRecFarRefused = !MediaNetworkBinding.LastResultAccepted && MediaNetworkBinding.LastResultReason == "NotAtPc";
                    bossRecPublishStage = 2;
                    break;
                case 2:
                    if (!result.bossRecAtPc) return;   // WalkBossRecorderToPc
                    AskBossPublish(mine.ClipId, "Batigin Bekcisi", 3);
                    break;
                case 3:
                    if (!BossPublishAnswered("publish")) return;
                    result.bossRecPublishAccepted = MediaNetworkBinding.LastResultAccepted;
                    AskBossPublish(mine.ClipId, "Batigin Bekcisi tekrar", 4);
                    break;
                case 4:
                    if (!BossPublishAnswered("republish")) return;
                    result.bossRecRepublishReason = MediaNetworkBinding.LastResultReason;
                    result.bossRecRepublishRefused = !MediaNetworkBinding.LastResultAccepted &&
                                                     result.bossRecRepublishReason == "PublicationAlreadyQueued";
                    bossRecPublishStage = 5;
                    break;
            }
        }

        private void AskBossPublish(string clipId, string title, int next)
        {
            bossRecPublishRequest = MediaNetworkBinding.RequestPublish(clipId, title);
            if (bossRecPublishRequest != 0) bossRecPublishStage = next;
        }

        private bool BossPublishAnswered(string step)
        {
            if (MediaNetworkBinding.LastResultRequest != bossRecPublishRequest) return false;
            result.bossRecTrace.Add($"{step} accepted={MediaNetworkBinding.LastResultAccepted} reason={MediaNetworkBinding.LastResultReason}");
            return true;
        }

        // Input step: the recorder walks the real shore -> town -> home route. True = this step drove the input.
        private bool WalkBossRecorderToPc(NetworkPlayer local, NetworkPlayer[] players, SessionPhase phase)
        {
            if (!BossRecording || adapter.IsAuthority || bossRecPublishStage < 2 || !IsBossRecorder(local) ||
                (phase != SessionPhase.Return && phase != SessionPhase.Lobby)) return false;
            if (!WalkHomeAfterDive(local, players)) return true;
            var pc = FindFirstObjectByType<HomePcAnchor>();
            if (pc == null) return false;
            var to = pc.transform.position - local.transform.position; to.y = 0f;
            if (to.magnitude > 1.9f)
            {
                local.SubmitLocalInput(Vector3.forward, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 0f);
                return true;
            }
            if (!result.bossRecAtPc)
                result.bossRecTrace.Add($"at pc t={Time.realtimeSinceStartup - sceneStarted:0.0} panel={HomePcView.PanelOpen}");
            result.bossRecAtPc = true;
            local.SubmitLocalInput(Vector3.zero, 0f);
            return true;
        }

        private bool BossRecordingPassed(bool host)
        {
            if (!result.bossRecRoleResolved) return false;
            if (host)
                return !result.bossRecRecorder && result.bossRecSeeded && result.bossRecQueued && result.bossRecClipReady &&
                       result.bossRecPlays && result.bossRecPublishedOnce && result.bossRecHostDone;
            return !result.bossRecRecorder || (result.bossRecAimed && result.bossRecStarted && result.bossRecStopped &&
                                               result.bossRecFarRefused && result.bossRecAtPc &&
                                               result.bossRecPublishAccepted && result.bossRecRepublishRefused);
        }
    }
}
