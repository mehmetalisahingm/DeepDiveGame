using System.Collections.Generic;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Network;
using UnityEngine;

namespace DeepDive.P1.Lab
{
    // #354 explicit development walk (-p354-town-line): before the day's normal walk every player walks the whole town line
    // (ContinuousTownLayout.PedestrianLine) with owner input. Even slots go round it forwards (house -> east court -> store
    // -> west terrace -> pier, then home past the fish and recording buyers), odd slots backwards, so the walkers meet each
    // other head-on in both directions. Everyone keeps to their own right (the second pair a little further out, nearer the
    // middle on the narrow pier) and starts a second after the slot before. At the line's landmarks each walker stops and
    // captures its own view: the east court mast from where the south lane meets the court, the store door, the west beacon from the beach, the
    // harbour from the terrace, the town from the pier, the fish counter. With -p354-night 1 the host holds a LABELLED 22:00
    // clock fixture until every walker is home. No teleport, no speed change.
    public sealed partial class ProductDaySmokeDriver
    {
        private bool TownLineWalk => Arg("-p354-town-line") == "1";
        private bool TownLineNight => Arg("-p354-night") == "1";
        private bool townLineDone, townLineStarted, townLineClockSet;
        private int townLineSavedMinute = -1, townLineShotIndex, townLineFirst, townLineLast;
        private float townLineStartAt, townLineHold, townLineWalkStart, townLineMetres;
        private Vector3 townLineLastPos;
        private readonly Dictionary<int, (string Name, Vector3 Look)> townLineShots = new Dictionary<int, (string, Vector3)>();
        private readonly HashSet<string> townLineMet = new HashSet<string>();

        // True once this player is home again at the house door.
        private bool TownLineTick()
        {
            if (townLineDone) { TownLineMaybeRestore(); return true; }
            if (!townLineStarted)
            {
                townLineStarted = true;
                townLineStartAt = Time.realtimeSinceStartup + report.slot * 1.0f;
                if (Host && TownLineNight && !townLineClockSet) { townLineClockSet = true; TownLineClock(true); }
                BuildTownLineRoute();
            }
            if (Time.realtimeSinceStartup < townLineStartAt) { Stop(); return false; }
            NoteTownLineProgress();
            if (townLineHold > 0f)
            {
                Stop();
                var shot = townLineShots[townLineShotIndex];
                Aim(shot.Look);
                if (Time.realtimeSinceStartup < townLineHold) return false;
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    CaptureView(".town-line-" + shot.Name + (TownLineNight ? "-night" : "-day") + ".png");
                report.townLineFrames.Add($"{shot.Name} from={local.transform.position} t={Time.realtimeSinceStartup - townLineWalkStart:0.0}");
                townLineHold = 0f;
                townLineShots.Remove(townLineShotIndex);
            }
            var before = waypoint;
            if (!Follow())
            {
                if (waypoint != before && townLineShots.ContainsKey(waypoint - 1))
                { townLineShotIndex = waypoint - 1; townLineHold = Time.realtimeSinceStartup + 1.5f; }
                return false;
            }
            report.townLineWalks++;
            report.townLineSeconds = Time.realtimeSinceStartup - townLineWalkStart;
            report.townLineMetres = townLineMetres;
            report.townLineMet = townLineMet.Count;
            townLineDone = true; route = null;
            return true;
        }

        private void BuildTownLineRoute()
        {
            var forward = report.slot % 2 == 0;
            var raw = forward
                ? ContinuousTownLayout.PedestrianLine.Outbound.Concat(ContinuousTownLayout.PedestrianLine.Return.Skip(1)).ToList()
                : ContinuousTownLayout.PedestrianLine.Return.Reverse().Concat(ContinuousTownLayout.PedestrianLine.Outbound.Reverse().Skip(1)).ToList();
            // What to look at when standing on a landmark point, whichever way the line is walked.
            var looks = new Dictionary<Vector3, (string, Vector3)>
            {
                [new Vector3(21.2f, ContinuousTownLayout.WalkSurfaceY, -32.7f)] = ("east-mast", new Vector3(24f, ContinuousTownLayout.WalkSurfaceY + 5.5f, -28f)),
                [ContinuousTownLayout.EquipmentStoreDoorOutside] = ("store", new Vector3(-10f, ContinuousTownLayout.WalkSurfaceY + 2.2f, -22f)),
                [new Vector3(-8.4f, ContinuousTownLayout.WalkSurfaceY, -14.2f)] = ("west-beacon", WestShoreWalk.BeaconBase + Vector3.up * 4.5f),
                [ContinuousTownLayout.PedestrianLine.TerraceStop] = ("terrace", new Vector3(9f, ContinuousTownLayout.WalkSurfaceY + 1f, -4f)),
                [new Vector3(9f, ContinuousTownLayout.WalkSurfaceY, -4f)] = ("pier", new Vector3(0f, ContinuousTownLayout.WalkSurfaceY + 3f, -26f)),
                [ContinuousTownLayout.StorefrontPositions[1] + Vector3.forward * 1.7f] = ("fish", ContinuousTownLayout.StorefrontPositions[1] + Vector3.up * 1.2f)
            };
            var right = 0.4f + (report.slot / 2) * 0.5f;
            var points = new List<Vector3> { H(-4.7f + report.slot * 0.3f, -2f), H(-4.7f + report.slot * 0.3f, 5f) };
            townLineFirst = points.Count;
            for (var i = 0; i < raw.Count; i++)
            {
                var a = raw[Mathf.Max(0, i - 1)];
                var b = raw[Mathf.Min(raw.Count - 1, i + 1)];
                var d = new Vector2(b.x - a.x, b.z - a.z);
                var dir = d.sqrMagnitude > 1e-4f ? d.normalized : Vector2.zero;
                // The pier is 2 m wide and the terrace ramp 2.9 m: keep nearer the middle there.
                var offset = raw[i].z > -9.6f && raw[i].x > 7f ? Mathf.Min(right, 0.3f) : right;
                var p = raw[i];
                points.Add(new Vector3(p.x + dir.y * offset, p.y, p.z - dir.x * offset));
                if (looks.TryGetValue(raw[i], out var look) && !townLineShots.Values.Any(s => s.Name == look.Item1))
                    townLineShots[points.Count - 1] = look;
            }
            townLineLast = points.Count - 1;
            route = points; waypoint = 0;
            report.townLineFrames.Add($"start slot={report.slot} forward={forward} night={SharedDaylight.Night():0.00} points={points.Count}");
        }

        // Distance walked along the line (from the house door on), and every other walker passed within 1.5 m.
        private void NoteTownLineProgress()
        {
            if (local == null) return;
            var p = local.transform.position;
            if (waypoint >= townLineFirst + 1 && townLineWalkStart <= 0f) { townLineWalkStart = Time.realtimeSinceStartup; townLineLastPos = p; }
            if (townLineWalkStart > 0f && waypoint <= townLineLast)
            {
                townLineMetres += new Vector2(p.x - townLineLastPos.x, p.z - townLineLastPos.z).magnitude;
                townLineLastPos = p;
            }
            foreach (var other in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None))
                if (other.IsSpawned && other != local && Vector3.Distance(other.transform.position, p) < 1.5f && p.z > -41f)
                    townLineMet.Add($"client{other.OwnerClientId}@{Mathf.RoundToInt(p.x / 5f) * 5},{Mathf.RoundToInt(p.z / 5f) * 5}");
        }

        // The host puts the clock back once its own walk is done and every walker is back by the house (z < -38).
        private void TownLineMaybeRestore()
        {
            if (!Host || !TownLineNight || townLineSavedMinute < 0) return;
            if (FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).Any(x => x.IsSpawned && x.transform.position.z > -38f)) return;
            TownLineClock(false);
        }

        private void TownLineClock(bool night)
        {
            var engine = adapter.GetComponent<DayNetworkBinding>()?.Engine;
            if (engine == null) return;
            var saved = engine.ExportDay();
            if (night && townLineSavedMinute < 0) { townLineSavedMinute = saved.ClockMinute; saved.ClockMinute = 22 * 60; engine.RestoreDay(saved); }
            else if (!night && townLineSavedMinute >= 0) { saved.ClockMinute = townLineSavedMinute; townLineSavedMinute = -1; engine.RestoreDay(saved); }
        }
    }
}
