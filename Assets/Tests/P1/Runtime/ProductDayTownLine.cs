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
        private float townLineStartAt, townLineHold, townLineWalkStart, townLineMetres, townLineNextTrace, townLineHomeSince;
        // The walk is a measurement before the day: it has its own cap, and the day's step budget starts when it ends.
        private const float TownLineCap = 300f;
        private Vector3 townLineLastPos;
        private readonly Dictionary<int, (string Name, Vector3 Look)> townLineShots = new Dictionary<int, (string, Vector3)>();
        private readonly HashSet<string> townLineMet = new HashSet<string>();

        // True once this player has walked the line, is back in the house and every other walker is too.
        private bool TownLineTick()
        {
            if (townLineDone) { TownLineMaybeRestore(); return true; }
            if (!townLineStarted)
            {
                townLineStarted = true;
                townLineStartAt = Time.realtimeSinceStartup + report.slot * 1.0f;
                stageDeadline = Time.realtimeSinceStartup + TownLineCap;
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
            if (route != null && !Follow())
            {
                if (waypoint != before && townLineShots.ContainsKey(waypoint - 1))
                { townLineShotIndex = waypoint - 1; townLineHold = Time.realtimeSinceStartup + 1.5f; }
                // Home at the door: the walk's time, distance and meetings are taken here.
                if (waypoint > townLineLast && report.townLineSeconds <= 0f)
                {
                    report.townLineSeconds = Time.realtimeSinceStartup - townLineWalkStart;
                    report.townLineMetres = townLineMetres;
                    report.townLineMet = townLineMet.Count;
                }
                return false;
            }
            route = null; Stop();
            // Back inside by the corridor. The day starts once every walker is in the house (or after 150 s), so the walk
            // is measured on its own and nobody is still on the line while the repair begins on the beach.
            if (townLineHomeSince <= 0f) townLineHomeSince = Time.realtimeSinceStartup;
            var allIn = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).Where(x => x.IsSpawned).All(x => x.transform.position.z < -42.5f);
            if (!allIn && Time.realtimeSinceStartup - townLineHomeSince < 150f) return false;
            report.townLineWalks++;
            report.townLineFrames.Add($"home allIn={allIn} waited={Time.realtimeSinceStartup - townLineHomeSince:0.0}");
            stageDeadline = Time.realtimeSinceStartup + 170f;   // the day's normal step budget, from here
            townLineDone = true;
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
                [new Vector3(22.1f, ContinuousTownLayout.WalkSurfaceY, -32.4f)] = ("east-mast", new Vector3(24f, ContinuousTownLayout.WalkSurfaceY + 5.5f, -28f)),
                [ContinuousTownLayout.EquipmentStoreDoorOutside] = ("store", new Vector3(-10f, ContinuousTownLayout.WalkSurfaceY + 2.2f, -22f)),
                [new Vector3(-9.6f, ContinuousTownLayout.WalkSurfaceY, -14.2f)] = ("west-beacon", WestShoreWalk.BeaconBase + Vector3.up * 4.5f),
                [ContinuousTownLayout.PedestrianLine.TerraceStop] = ("terrace", new Vector3(9f, ContinuousTownLayout.WalkSurfaceY + 1f, -4f)),
                [new Vector3(9f, ContinuousTownLayout.WalkSurfaceY, -4f)] = ("pier", new Vector3(0f, ContinuousTownLayout.WalkSurfaceY + 3f, -26f)),
                [ContinuousTownLayout.StorefrontPositions[1] + Vector3.forward * 1.7f] = ("fish", ContinuousTownLayout.StorefrontPositions[1] + Vector3.up * 1.2f)
            };
            var right = 0.4f + (report.slot / 2) * 0.5f;
            // Out of the house by its side corridors (even slots west, odd slots east), clear of the beds.
            var corridor = report.slot % 2 == 0 ? -4.7f : 4.7f;
            // #400's entrance: through the inside landing, square to the doorway, never diagonally past the facade wings.
            var points = new List<Vector3> { H(corridor, -2f), H(corridor, 5f), HomeEntrance.InsideLanding };
            townLineFirst = points.Count;
            for (var i = 0; i < raw.Count; i++)
            {
                var a = raw[Mathf.Max(0, i - 1)];
                var b = raw[Mathf.Min(raw.Count - 1, i + 1)];
                var d = new Vector2(b.x - a.x, b.z - a.z);
                var dir = d.sqrMagnitude > 1e-4f ? d.normalized : Vector2.zero;
                // The pier is 2 m wide: keep nearer the middle there. Along the square's south edge and in the south lane the
                // line runs beside the fence, so there everyone keeps to it (single file).
                var offset = raw[i].z > -9.6f && raw[i].x > 7f ? Mathf.Min(right, 0.3f)
                    : raw[i].z < -34.4f && raw[i].x > 2f && raw[i].x < 20f ? Mathf.Min(right, 0.15f)
                    // At the buyers' customer points the counters are 1.7 m ahead: no wide berth there.
                    : raw[i].z < -26f && raw[i].z > -31f && Mathf.Abs(raw[i].x) < 6f ? Mathf.Min(right, 0.3f)
                    // At the two shop doors everyone keeps to the line: TownStoreRoute turns a walker that drifts south of
                    // the equipment store's door line back to the door, so a sideways berth there sends it to and fro.
                    : NearShopDoor(raw[i]) ? 0f : right;
                var p = raw[i];
                // Narrow it wherever a diver would not fit off the line: a building corner, a fence, the unrepaired hull on
                // the cradle (a runtime collider the route audit does not see).
                var from = points[points.Count - 1];
                while (offset > 0.05f && !TownLinePathFree(from, new Vector3(p.x + dir.y * offset, p.y, p.z - dir.x * offset))) offset -= 0.3f;
                offset = Mathf.Max(0f, offset);
                points.Add(new Vector3(p.x + dir.y * offset, p.y, p.z - dir.x * offset));
                if (looks.TryGetValue(raw[i], out var look) && !townLineShots.Values.Any(s => s.Name == look.Item1))
                    townLineShots[points.Count - 1] = look;
            }
            townLineLast = points.Count - 1;
            // Back in by the same corridor to this slot's own spawn point, so nobody waits on another's spot.
            var spawn = ContinuousTownLayout.HomeRig.SpawnLocal[report.slot];
            points.Add(HomeEntrance.InsideLanding); points.Add(H(corridor, 5f)); points.Add(H(corridor, spawn.z)); points.Add(ContinuousTownLayout.HomeRig.Spawn(report.slot));
            route = points; waypoint = 0;
            report.townLineFrames.Add($"start slot={report.slot} forward={forward} night={SharedDaylight.Night():0.00} points={points.Count}");
        }

        private static bool NearShopDoor(Vector3 p) =>
            Vector2.Distance(new Vector2(p.x, p.z), new Vector2(ContinuousTownLayout.EquipmentStoreDoorOutside.x, ContinuousTownLayout.EquipmentStoreDoorOutside.z)) < 7.5f ||
            Vector2.Distance(new Vector2(p.x, p.z), new Vector2(ContinuousTownLayout.FishShopDoorOutside.x, ContinuousTownLayout.FishShopDoorOutside.z)) < 4f;

        // ... and all the way to it from the point before, every half metre.
        private static bool TownLinePathFree(Vector3 from, Vector3 to)
        {
            var steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(new Vector2(from.x, from.z), new Vector2(to.x, to.z)) / 0.5f));
            for (var k = 1; k <= steps; k++)
            {
                var q = Vector3.Lerp(from, to, k / (float)steps);
                if (!TownLineFree(q)) return false;
            }
            return true;
        }

        // A diver's capsule (0.4 m, a little padded) fits standing here: nothing solid but the floor.
        private static bool TownLineFree(Vector3 feet) =>
            !Physics.CheckCapsule(feet + Vector3.up * 0.5f, feet + Vector3.up * 1.5f, 0.45f, ~0, QueryTriggerInteraction.Ignore);

        // Distance walked along the line (from the house door on), and every other walker passed within 1.5 m.
        private void NoteTownLineProgress()
        {
            if (local == null) return;
            var p = local.transform.position;
            if (waypoint >= townLineFirst + 1 && townLineWalkStart <= 0f) { townLineWalkStart = Time.realtimeSinceStartup; townLineLastPos = p; }
            if (townLineWalkStart > 0f && Time.realtimeSinceStartup >= townLineNextTrace)
            {
                townLineNextTrace = Time.realtimeSinceStartup + 5f;
                report.townLineTrace.Add($"t={Time.realtimeSinceStartup - townLineWalkStart:0} wp={waypoint} at=({p.x:0.0},{p.z:0.0})");
            }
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
