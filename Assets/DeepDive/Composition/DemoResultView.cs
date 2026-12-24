using System.Collections.Generic;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Media;
using DeepDive.Network;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeepDive.Composition
{
    // #407 (Demo D04): the fifth morning's result on every machine, and the host's "start again". The number is the host's own
    // (EconomyPlayerSync.DemoResultFollowers, written only once the last close is on disk); nothing here decides or counts anything.
    [DisallowMultipleComponent]
    public sealed class DemoResultView : MonoBehaviour
    {
        private const float HoldSeconds = 2f;

        private SessionNetworkAdapter adapter;
        private EconomyPlayerSync local;
        private float nextLookup, held;
        private bool hidden;
        private string error = "";
        private int shownRevision = int.MinValue;
        private readonly List<string> lines = new List<string>();

        // What this machine shows (-1 = no result yet).
        public int Followers => local != null && local.IsSpawned ? local.DemoResultFollowers.Value : -1;
        public bool Visible => Followers >= 0 && !hidden;

        public static string Title(int followers) => DemoChannelGoal.Reached(followers) ? "IYI SON - 4 MILYONA ULASTINIZ" : "KOTU SON - HEDEFE ULASILAMADI";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var session = FindFirstObjectByType<SessionNetworkAdapter>();
            if (session != null && session.GetComponent<DemoResultView>() == null)
                session.gameObject.AddComponent<DemoResultView>();
        }

        private void Awake() => adapter = GetComponent<SessionNetworkAdapter>();

        private void Update()
        {
            if (Time.unscaledTime >= nextLookup && (local == null || !local.IsSpawned))
            {
                nextLookup = Time.unscaledTime + 0.5f;
                local = null;
                foreach (var sync in FindObjectsByType<EconomyPlayerSync>(FindObjectsSortMode.None))
                    if (sync.IsSpawned && sync.IsOwner) { local = sync; break; }
            }
            if (Followers < 0) { hidden = false; held = 0f; error = ""; return; }
            if (Input.GetKeyDown(KeyCode.F3)) hidden = !hidden;
            // Held, not pressed: the cursor is captured in play, and a finished campaign is not replaced by one stray key.
            held = Visible && adapter.IsAuthority && Input.GetKey(KeyCode.Return) ? held + Time.unscaledDeltaTime : 0f;
            if (held < HoldSeconds) return;
            held = 0f;
            error = TryRestart(adapter) ? "" : "YENI KAYIT YAZILAMADI - ESKI KAYIT DURUYOR";
        }

        // Host only, only on a finished demo. The clean file is written first (the finished one stays as its .bak): if that fails nothing
        // changes. Then the room closes, so every authority, scene object and player starts over, and a new 4/4 lobby can be opened.
        public static bool TryRestart(SessionNetworkAdapter adapter)
        {
            if (adapter == null || !adapter.IsAuthority || !DayLock.IsFinished || DayProfile.Local != DayProfile.Demo) return false;
            var store = adapter.GetComponent<EconomySaveStore>();
            var media = adapter.GetComponent<MediaNetworkBinding>();
            if (store == null || !store.TryWriteNewCampaign(DayProfile.Demo)) return false;
            var clips = media != null ? media.Channel.Clips() : new List<ClipManifest>();
            adapter.LeaveRoom();
            store.LoadNow();
            foreach (var clip in clips)
            {
                try { RecordingMediaCaptureBinding.DeleteClipFile(clip.ClipId); }
                catch (System.Exception e) when (e is System.IO.IOException || e is System.UnauthorizedAccessException)
                { Debug.LogWarning("DEMO_RESTART_CLIP_KEPT " + e.Message); }
            }
            return true;
        }

        private void OnGUI()
        {
            if (!Visible) return;
            useGUILayout = false;
            if (Event.current.type != EventType.Repaint) return;
            var followers = Followers;
            if (shownRevision != MediaNetworkBinding.MirroredRevision)
            {
                shownRevision = MediaNetworkBinding.MirroredRevision;
                lines.Clear();
                var all = MediaNetworkBinding.Mirrored.Publications;
                var best = DemoChannelGoal.Best(all);
                for (var i = all.Count - 1; i >= 0 && lines.Count < 10; i--)
                    lines.Add($"Gun {all[i].QueuedDay}  {HomePcView.Label(all[i].SubjectId)}  Q{all[i].Quality}  -  " +
                        DemoChannelGoal.Text(DemoChannelGoal.VerdictOf(all[i], best)));
            }

            var good = DemoChannelGoal.Reached(followers);
            var width = Mathf.Min(560f, Screen.width - 24f);
            // Clear of the left column (its widest line ends at 460) whenever the window has the room.
            var left = Mathf.Min(Mathf.Max((Screen.width - width) * 0.5f, 470f), Screen.width - width - 12f);
            var box = new Rect(left, 206f, width, 148f + 19f * lines.Count);
            var old = GUI.color;
            GUI.color = new Color(0.05f, 0.11f, 0.15f, 0.94f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = good ? new Color(0.5f, 0.95f, 0.55f) : new Color(1f, 0.62f, 0.5f);
            GUI.Label(new Rect(box.x + 16f, box.y + 12f, width - 32f, 22f), Title(followers));
            GUI.DrawTexture(new Rect(box.x + 16f, box.y + 62f, (width - 32f) * Mathf.Clamp01(followers / (float)DemoChannelGoal.TargetFollowers), 10f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(box.x + 16f, box.y + 36f, width - 32f, 22f),
                ChannelGoal.Format(followers) + " / " + ChannelGoal.Format(DemoChannelGoal.TargetFollowers) + " abone");
            var y = box.y + 80f;
            foreach (var line in lines) { GUI.Label(new Rect(box.x + 16f, y, width - 32f, 20f), line); y += 19f; }
            GUI.Label(new Rect(box.x + 16f, y + 6f, width - 32f, 20f), adapter.IsAuthority
                ? "YENIDEN BASLA: ENTER'I 2 SN BASILI TUT" + (held > 0f ? $"  (%{held / HoldSeconds * 100f:0})" : "")
                : "Yeniden baslatmayi host yapar.");
            GUI.Label(new Rect(box.x + 16f, y + 28f, width - 32f, 20f), error.Length > 0 ? error : "F3: gizle / goster");
            GUI.color = old;
        }
    }
}
