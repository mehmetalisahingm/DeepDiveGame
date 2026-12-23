using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DeepDive.Network;
using Unity.Netcode;
using UnityEngine;

namespace DeepDive.P1.Lab
{
    /// <summary>
    /// #207: every real-process QA player writes where it sees each diver, next to its report. Read-only: it sends
    /// nothing, moves nothing and decides no result. Laying the host's file beside a client's shows whether a jump
    /// happened on the host or only in that client's view (tools/Measure-P207-PoseTrace.ps1). The processes share one
    /// machine, so the UTC column aligns them without the network clock that is itself under suspicion.
    /// </summary>
    [DefaultExecutionOrder(490)] // Just before the smoke drivers, which measure travel in Update as well.
    public sealed class PlayerPoseTrace : MonoBehaviour
    {
        private const double MinimumGap = 1d / 60d;
        private const double Heartbeat = 1d;
        private const float MovedMetres = .001f;
        public const string Header = "utc,frame,serverTime,localTime,host,networkObject,owner,mine,seated,x,y,z";

        private struct Last { public Vector3 Position; public double At; }
        private readonly Dictionary<ulong, Last> last = new Dictionary<ulong, Last>();
        private StreamWriter writer;
        private double sampledAt = double.NegativeInfinity, flushedAt;

        private static string Arg(string key)
        {
            var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, key);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : "";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var report = Arg("-p1-report");
            if (report.Length == 0 || (Arg("-p46-day-role").Length == 0 && Arg("-p46-world-role").Length == 0)) return;
            var go = new GameObject(nameof(PlayerPoseTrace)); DontDestroyOnLoad(go);
            go.AddComponent<PlayerPoseTrace>().Open(report + ".poses.csv");
        }

        private void Open(string path)
        {
            // Evidence only: a trace that cannot be written must not change the test's own result.
            try { writer = new StreamWriter(path, false); writer.WriteLine(Header); }
            catch (IOException e) { Debug.LogWarning("P207_POSE_TRACE unavailable: " + e.Message); }
        }

        private void Update()
        {
            var manager = NetworkManager.Singleton;
            if (writer == null || manager == null || !manager.IsListening || manager.SpawnManager == null) return;
            var now = Time.realtimeSinceStartupAsDouble;
            if (now - sampledAt < MinimumGap) return;
            sampledAt = now;
            foreach (var spawned in manager.SpawnManager.SpawnedObjectsList)
            {
                if (spawned == null || !spawned.TryGetComponent<NetworkPlayer>(out var player)) continue;
                var position = player.transform.position;
                if (last.TryGetValue(spawned.NetworkObjectId, out var before) && now - before.At < Heartbeat &&
                    Vector3.Distance(before.Position, position) < MovedMetres) continue;
                last[spawned.NetworkObjectId] = new Last { Position = position, At = now };
                writer.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "{0:F4},{1},{2:F4},{3:F4},{4},{5},{6},{7},{8},{9:F4},{10:F4},{11:F4}",
                    (DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds, Time.frameCount, manager.ServerTime.Time,
                    manager.LocalTime.Time, manager.IsServer ? 1 : 0, spawned.NetworkObjectId, spawned.OwnerClientId,
                    spawned.IsOwner ? 1 : 0, player.Seated.Value ? 1 : 0, position.x, position.y, position.z));
            }
            // The world runner kills a waiting host outright, so the file cannot rely on a clean exit.
            if (now - flushedAt < .5d) return;
            flushedAt = now; writer.Flush();
        }

        private void OnDestroy() { writer?.Dispose(); writer = null; }
    }
}
