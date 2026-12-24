using System.Collections.Generic;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Media;
using DeepDive.Network;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeepDive.Composition
{
    // The shared home PC as a physical target (#102). Identity only; all state is the channel's.
    [DisallowMultipleComponent]
    public sealed class HomePcAnchor : MonoBehaviour
    {
        private const string HomeSceneName = "PrepArea";
        public const string PcName = "HomeSharedPc";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }

        // DiveTestArea's PC is built by HomeSceneSetup.EnsureRig on the home-pc anchor (#138 PR-2), so it shares
        // the rig's single all-or-nothing anchor decision. Only PrepArea's legacy PC is still authored here.
        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == HomeSceneName) EnsureLegacyPc(scene);
        }

        // PrepArea: placed opposite the shared storage (Mehmet's rig keeps the beds on the far wall and the
        // storage at -3.9,-3.55); primitive until the home art replaces it, like the rest of the P4 rig.
        public static void EnsureLegacyPc(Scene scene) =>
            EnsurePc(scene, new Pose(new Vector3(3.9f, 0.6f, -3.55f), Quaternion.identity));

        public static void EnsurePc(Scene scene, Pose pose)
        {
            if (!scene.IsValid() || !scene.isLoaded || HomeSceneSetup.FindRoot(scene, PcName) != null) return;
            var pc = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pc.name = PcName;
            SceneManager.MoveGameObjectToScene(pc, scene);
            pc.transform.SetPositionAndRotation(pose.position, pose.rotation);
            pc.transform.localScale = new Vector3(1.4f, 1.2f, 0.7f);
            var material = Resources.Load<Material>("DevVisuals/Dev_Wood");
            if (material != null) pc.GetComponent<Renderer>().sharedMaterial = material;
            pc.AddComponent<HomePcAnchor>();
        }
    }

    // P4/#278: pure view-only summary of host-settled publications.
    // Only a previously observed queued publication may trigger a new celebration;
    // a reconnect, reload, or historical mirror never creates a fake fresh result.
    public readonly struct ChannelSettlementCard
    {
        public readonly int Count;
        public readonly string Title;
        public readonly int Views;
        public readonly int FollowersGained;
        public readonly int Income;
        public readonly int FollowersBefore;
        public readonly int FollowersAfter;

        public ChannelSettlementCard(int count, string title, int views, int gained, int income, int before, int after)
        {
            Count = count;
            Title = title;
            Views = views;
            FollowersGained = gained;
            Income = income;
            FollowersBefore = before;
            FollowersAfter = after;
        }
    }

    public static class ChannelSettlementFeedbackRules
    {
        public static HashSet<string> Pending(MediaSaveData snapshot)
        {
            var pending = new HashSet<string>(System.StringComparer.Ordinal);
            if (snapshot?.Publications == null) return pending;
            foreach (var publication in snapshot.Publications)
                if (publication != null && !string.IsNullOrEmpty(publication.PublicationId) &&
                    string.IsNullOrEmpty(publication.SettledId))
                    pending.Add(publication.PublicationId);
            return pending;
        }

        // A mirrored settlement can precede disk persistence. DayNumber and SummaryDayNumber
        // are broadcast only after DayEngine.TryPersistAndAdvance successfully saves the close.
        // Retain previously observed queued IDs until that durable day acknowledgement arrives.
        public static ChannelSettlementCard NewlyPersisted(MediaSaveData snapshot,
            ISet<string> previouslyQueued, int followersBefore, int dayNumber, int lastSummaryDay)
        {
            if (snapshot?.Publications == null || previouslyQueued == null ||
                lastSummaryDay < 1 || dayNumber != lastSummaryDay + 1)
                return default;
            var eligible = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (var publication in snapshot.Publications)
                if (publication != null && publication.QueuedDay > 0 &&
                    publication.QueuedDay <= lastSummaryDay &&
                    previouslyQueued.Contains(publication.PublicationId))
                    eligible.Add(publication.PublicationId);
            return NewlySettled(snapshot, eligible, followersBefore);
        }

        public static ChannelSettlementCard NewlySettled(MediaSaveData snapshot, ISet<string> previouslyQueued, int followersBefore)
        {
            if (snapshot?.Publications == null || previouslyQueued == null || previouslyQueued.Count == 0)
                return default;

            var count = 0;
            long views = 0, gained = 0, income = 0;
            string title = "";
            foreach (var publication in snapshot.Publications)
            {
                if (publication == null || string.IsNullOrEmpty(publication.PublicationId) ||
                    !previouslyQueued.Contains(publication.PublicationId) ||
                    string.IsNullOrEmpty(publication.SettledId) ||
                    publication.SettledId != ChannelIds.SettleId(publication.PublicationId))
                    continue;
                count++;
                if (count == 1) title = publication.Title ?? "";
                views += System.Math.Max(0, publication.Views);
                gained += System.Math.Max(0, publication.FollowersGained);
                income += System.Math.Max(0, publication.Income);
            }

            if (count == 0) return default;
            return new ChannelSettlementCard(count, title,
                (int)System.Math.Min(int.MaxValue, views),
                (int)System.Math.Min(int.MaxValue, gained),
                (int)System.Math.Min(int.MaxValue, income),
                System.Math.Max(0, followersBefore),
                System.Math.Max(0, snapshot.Followers));
        }
    }

    // Pure state machine: mirror revisions may arrive before the durable day-close acknowledgement.
    // Never consume queued IDs or emit a success card on an uncommitted in-memory settlement.
    public sealed class ChannelSettlementFeedbackTracker
    {
        private readonly HashSet<string> queued = new HashSet<string>(System.StringComparer.Ordinal);
        private int observedRevision = -1;
        private int followersBefore;
        private bool initialized;

        public void Reset()
        {
            queued.Clear();
            observedRevision = -1;
            followersBefore = 0;
            initialized = false;
        }

        public ChannelSettlementCard Observe(MediaSaveData snapshot, int revision, int dayNumber, int lastSummaryDay)
        {
            if (snapshot == null || revision < 0 || dayNumber <= 0)
            {
                Reset();
                return default;
            }
            if (!initialized)
            {
                initialized = true;
                observedRevision = revision;
                followersBefore = snapshot.Followers;
                queued.UnionWith(ChannelSettlementFeedbackRules.Pending(snapshot));
                return default; // reconnect/reload/late-join cannot celebrate history
            }

            if (revision != observedRevision)
            {
                if (queued.Count == 0) followersBefore = snapshot.Followers;
                queued.UnionWith(ChannelSettlementFeedbackRules.Pending(snapshot));
                observedRevision = revision;
            }

            // Recheck even when the media revision has NOT changed: the successful day
            // acknowledgement may arrive later than the prematurely mirrored settlement.
            var card = ChannelSettlementFeedbackRules.NewlyPersisted(
                snapshot, queued, followersBefore, dayNumber, lastSummaryDay);
            if (card.Count > 0)
            {
                queued.Clear();
                queued.UnionWith(ChannelSettlementFeedbackRules.Pending(snapshot));
                followersBefore = snapshot.Followers;
            }
            return card;
        }
    }

    // The PC screen (#102): archive list, clip details/preview, title + publish, and the shared channel feed.
    // Shows only what the host mirrored (MediaNetworkBinding.Mirrored) and sends publish requests; the host
    // decides everything (owner, commercial right, PC proximity). No world or fish position is on this screen.
    [DisallowMultipleComponent]
    public sealed class HomePcView : MonoBehaviour
    {
        private const float ShowRange = 4f;
        public const int ArchivePageSize = 9;
        private int archivePage;

        public static bool PanelOpen { get; private set; }
        public static string Selected { get; private set; } = "";

        private HomePcAnchor pc;
        private NetworkPlayer local;
        private float nextLookup;
        private string title = "";
        private string status = "";
        private readonly ChannelSettlementFeedbackTracker settlementTracker = new ChannelSettlementFeedbackTracker();
        private ChannelSettlementCard latestSettlement;
        private float settlementCardUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var session = FindFirstObjectByType<SessionNetworkAdapter>();
            if (session != null && session.GetComponent<HomePcView>() == null)
                session.gameObject.AddComponent<HomePcView>();
        }

        private void Update()
        {
            if (Time.unscaledTime >= nextLookup || pc == null || local == null)
            {
                nextLookup = Time.unscaledTime + 0.5f;
                pc = FindFirstObjectByType<HomePcAnchor>();
                local = null;
                foreach (var p in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None))
                    if (p.IsSpawned && p.IsOwner) { local = p; break; }
            }
            PanelOpen = pc != null && local != null && Vector3.Distance(local.transform.position, pc.transform.position) <= ShowRange;
            ObserveSettledPublications();
        }

        private void ObserveSettledPublications()
        {
            if (!MediaNetworkBinding.HasMirror)
            {
                settlementTracker.Reset();
                settlementCardUntil = 0f;
                return;
            }

            // Host-acknowledged day/summary state, not a speculative media revision,
            // proves that the atomic day-close save actually succeeded.
            var sync = local != null ? local.GetComponent<EconomyPlayerSync>() : null;
            if (sync == null) return;
            var card = settlementTracker.Observe(MediaNetworkBinding.Mirrored,
                MediaNetworkBinding.MirroredRevision, sync.DayNumber.Value, sync.SummaryDayNumber.Value);
            if (card.Count == 0) return;
            latestSettlement = card;
            settlementCardUntil = Time.unscaledTime + 9f;
        }

        private void DrawSettlementCard()
        {
            if (local == null || Time.unscaledTime >= settlementCardUntil) return;
            var width = Mathf.Min(560f, Screen.width - 24f);
            if (width < 280f || Screen.height < 150f) return;
            var x = (Screen.width - width) * 0.5f;
            var y = Screen.height - 120f;
            var oldColor = GUI.color;
            GUI.color = new Color(0.08f, 0.18f, 0.23f, 0.94f);
            GUI.DrawTexture(new Rect(x, y, width, 102f), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.86f, 0.49f);
            GUI.Label(new Rect(x + 12f, y + 7f, width - 24f, 23f),
                latestSettlement.Count == 1 ? "YAYIN SONUCU KESINLESTI" :
                latestSettlement.Count + " YAYININ SONUCU KESINLESTI");
            GUI.color = Color.white;
            GUI.Label(new Rect(x + 12f, y + 30f, width - 24f, 24f),
                latestSettlement.Count == 1 ? latestSettlement.Title :
                "Birlikte yayinlanan kliplerin toplu sonucu");
            GUI.Label(new Rect(x + 12f, y + 52f, width - 24f, 22f),
                latestSettlement.Views + " izlenme   +" + latestSettlement.FollowersGained +
                " takipci   +" + latestSettlement.Income + " kredi");
            GUI.Label(new Rect(x + 12f, y + 77f, width - 24f, 20f),
                "Kanal: " + latestSettlement.FollowersBefore + " > " + latestSettlement.FollowersAfter +
                " takipci  |  Sonuc host tarafindan dogrulandi");
            GUI.color = oldColor;
        }

        public static void Select(string clipId) => Selected = clipId ?? "";

        // The old fixed-height loop permanently hid every clip after the first ten.
        // Newest-first pages expose the entire host mirror without changing rights.
        public static int ArchivePageCount(int clipCount) =>
            clipCount <= 0 ? 1 : 1 + (clipCount - 1) / ArchivePageSize;

        public static int ArchiveIndex(int clipCount, int page, int row)
        {
            if (clipCount <= 0 || page < 0 || page >= ArchivePageCount(clipCount) ||
                row < 0 || row >= ArchivePageSize) return -1;
            var index = clipCount - 1 - page * ArchivePageSize - row;
            return index >= 0 ? index : -1;
        }

        public static string ArchiveBudgetLabel(IReadOnlyList<ClipSave> clips)
        {
            decimal bytes = 0;
            if (clips != null)
                foreach (var clip in clips)
                    if (clip != null && clip.SizeBytes > 0) bytes += clip.SizeBytes;
            var used = (bytes / (1024m * 1024m)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            return "ARSIV " + (clips?.Count ?? 0) + "/" + ChannelAuthority.MaxArchivedClips +
                " | " + used + "/" + (ChannelAuthority.MaxArchivedBytes / (1024L * 1024)) + " MiB";
        }

        private void OnGUI()
        {
            DrawSettlementCard();
            if (!PanelOpen || local == null) return;
            var me = local.OwnerClientId;
            var data = MediaNetworkBinding.Mirrored;
            var published = new HashSet<string>();
            foreach (var p in data.Publications) published.Add(p.ClipId);

            var box = new Rect(Screen.width * 0.5f - 330f, 60f, 660f, 420f);
            GUI.Box(box, $"EV PC  -  arsiv {data.Clips.Count} klip  |  kanal: {data.Followers} takipci");

            GUI.Label(new Rect(box.x + 10, box.y + 24, 320, 20),
                MediaNetworkBinding.HasMirror ? ArchiveBudgetLabel(data.Clips) : "ARSIV: HOST VERISI BEKLENIYOR");
            var pages = ArchivePageCount(data.Clips.Count);
            archivePage = Mathf.Clamp(archivePage, 0, pages - 1);
            var y = box.y + 44;
            for (var row = 0; row < ArchivePageSize; row++)
            {
                var index = ArchiveIndex(data.Clips.Count, archivePage, row);
                if (index < 0) break;
                var clip = data.Clips[index];
                var mine = clip.OwnerPlayerId == me;
                var tag = published.Contains(clip.ClipId) ? " [yayinda]" : clip.Quality >= 1 && clip.SafeReturned && clip.MediaReady ? "" : " [ticari degil]";
                if (clip.SpecimenKind == (byte)SpecimenProofKind.FilmAndCatch) tag += " [av+cekim]";
                if (GUI.Button(new Rect(box.x + 10, y, 320, 20),
                        $"{(mine ? "*" : " ")} gun {clip.DayNumber}  {Label(clip.SubjectId)}  {clip.DurationSeconds:0}s  Q{clip.Quality}{tag}"))
                    Select(clip.ClipId);
                y += 22;
            }

            if (pages > 1)
            {
                if (archivePage > 0 && GUI.Button(new Rect(box.x + 10, box.y + 242, 90, 22), "YENIYE")) archivePage--;
                GUI.Label(new Rect(box.x + 110, box.y + 244, 120, 20), (archivePage + 1) + "/" + pages);
                if (archivePage + 1 < pages && GUI.Button(new Rect(box.x + 240, box.y + 242, 90, 22), "ESKIYE")) archivePage++;
            }

            var selected = data.Clips.Find(c => c.ClipId == Selected);
            if (selected != null)
            {
                var dx = box.x + 340;
                GUI.Label(new Rect(dx, box.y + 24, 310, 20), $"SECILI: {Label(selected.SubjectId)} (gun {selected.DayNumber})");
                GUI.Label(new Rect(dx, box.y + 44, 310, 20), $"cekim: P{selected.OwnerPlayerId}  sure {selected.DurationSeconds:0.0}s  kalite {selected.Quality}" +
                    (selected.SpecimenKind == (byte)SpecimenProofKind.FilmAndCatch ? $"  av {selected.SpecimenWeightGrams / 1000f:0.0} kg" : ""));
                if (ClipPlayback.CanPlay(selected.ClipId))
                {
                    if (GUI.Button(new Rect(dx, box.y + 66, 150, 22), "OYNAT")) ClipPlayback.TryPlay(selected.ClipId);
                }
                else GUI.Label(new Rect(dx, box.y + 66, 310, 20), "Oynatici henuz bagli degil (#100).");

                if (selected.OwnerPlayerId == me && !published.Contains(selected.ClipId))
                {
                    if (data.DemoGoal && local.TryGetComponent<EconomyPlayerSync>(out var today))
                        GUI.Label(new Rect(dx, box.y + 174, 310, 20),
                            DemoChannelGoal.Preview(selected.SubjectId, selected.Quality, today.DayNumber.Value, data.Publications));
                    GUI.Label(new Rect(dx, box.y + 96, 60, 20), "Baslik");
                    title = GUI.TextField(new Rect(dx + 50, box.y + 96, 260, 20), title, ChannelIds.MaxTitleLength);
                    if (GUI.Button(new Rect(dx, box.y + 122, 150, 24), "YAYINLA"))
                    {
                        MediaNetworkBinding.RequestPublish(selected.ClipId, title);
                        status = "istek gonderildi";
                    }
                }
            }
            if (MediaNetworkBinding.LastResultRequest != 0)
                status = MediaNetworkBinding.LastResultAccepted ? "YAYIN SIRAYA ALINDI (sonuc yarin sabah)" : Friendly(MediaNetworkBinding.LastResultReason);
            GUI.Label(new Rect(box.x + 340, box.y + 152, 310, 20), status);

            // #255: the shared goal and where the channel stands (the host's follower count, as mirrored).
            var goal = ChannelGoal.Of(data.Followers);
            GUI.Label(new Rect(box.x + 10, box.y + 270, 380, 20), data.DemoGoal ? DemoChannelGoal.Describe(data.Followers) : ChannelGoal.Describe(data.Followers));
            // This bar describes only progress TO THE NEXT MILESTONE. The
            // 10M percentage displayed at left stays honest and linear.
            // Unlike the old 10M-only meter, this moves visibly from the
            // very first earned followers without pretending 10M is close.
            var reached = data.DemoGoal ? DemoChannelGoal.Reached(data.Followers) : goal.Reached;
            GUI.Label(new Rect(box.x + 400, box.y + 256, 250, 18),
                data.DemoGoal ? DemoDaysLeft(local.GetComponent<EconomyPlayerSync>()) : goal.Reached ? "HEDEF TAMAM" :
                "SONRAKI ESIK: " + ChannelGoal.Format(goal.NextMilestone));
            GUI.Box(new Rect(box.x + 400, box.y + 274, 250, 12), GUIContent.none);
            var barColor = GUI.color;
            GUI.color = reached ? new Color(0.45f, 0.95f, 0.45f) : new Color(0.35f, 0.8f, 0.95f);
            GUI.DrawTexture(new Rect(box.x + 401, box.y + 275, 248f * (data.DemoGoal ? Mathf.Clamp01(data.Followers / (float)DemoChannelGoal.TargetFollowers) : goal.MilestoneRatio), 10), Texture2D.whiteTexture);
            GUI.color = barColor;
            GUI.Label(new Rect(box.x + 400, box.y + 288, 250, 17),
                data.DemoGoal ? (reached ? "4 milyon asildi" : ChannelGoal.Format(DemoChannelGoal.TargetFollowers - data.Followers) + " abone kaldi") :
                goal.Reached ? "10 milyon asildi" :
                ChannelGoal.Format(goal.RemainingToNext) + " takipci kaldi");
            y = box.y + 308;
            var best = data.DemoGoal ? DemoChannelGoal.Best(data.Publications) : null;
            for (var i = data.Publications.Count - 1; i >= 0 && y < box.y + 410; i--, y += 20)
            {
                var p = data.Publications[i];
                var result = string.IsNullOrEmpty(p.SettledId) ? "sonuc bekleniyor" : $"{p.Views} izlenme, +{p.FollowersGained} takipci, +{p.Income} kredi" +
                             (p.EvidencePercent > 100 ? $"  (av+cekim %{p.EvidencePercent})" : "") +
                             (best != null ? "  " + DemoChannelGoal.Text(DemoChannelGoal.VerdictOf(p, best)) : "");
                GUI.Label(new Rect(box.x + 10, y, 640, 20), $"\"{p.Title}\"  (P{p.OwnerPlayerId}, gun {p.QueuedDay})  -  {result}");
            }
        }

        private static string DemoDaysLeft(EconomyPlayerSync sync)
        {
            if (sync == null) return "";
            var left = DayProfile.Demo.LastDay - sync.DayNumber.Value + 1;
            return left <= 0 ? "DEMO BITTI" : left == 1 ? "SON GUN" : "KALAN GUN: " + left;
        }

        internal static string Label(string subjectId) => subjectId == "sea_bass" ? "Levrek"
            : subjectId == "tuna" ? "Ton baligi" : subjectId == "red_snapper" ? "Kirmizi mercan"
            : subjectId == "grouper" ? "Orfoz" : subjectId == "lanternfish" ? "Fener baligi"
            : subjectId == "event_bioluminescence" ? "Biyoluminesans" : subjectId == DeepProgressionIds.BossId ? "Batigin Bekcisi" : string.IsNullOrEmpty(subjectId) ? "bos kadraj" : subjectId;

        private static string Friendly(string reason) => reason switch
        {
            "NotAtPc" => "PC'DEN UZAKSIN",
            "NotOwner" => "BU KLIP SENIN DEGIL",
            "NotPublishable" => "BU KLIP YAYINLANAMAZ",
            "MediaNotReady" => "MEDYA HAZIR DEGIL",
            "PublicationAlreadyQueued" => "ZATEN YAYINDA",
            "RightsConsumed" => "BU KAYIT NPC'YE SATILDI",
            "DayClosing" => "GUN KAPANIYOR",
            "SaveFailed" => "KAYIT HATASI",
            _ => "YAYIN REDDEDILDI"
        };
    }
}
