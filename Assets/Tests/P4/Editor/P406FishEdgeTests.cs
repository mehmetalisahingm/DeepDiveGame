using System;
using System.Collections.Generic;
using System.Linq;
using DeepDive.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DeepDive.P4.Tests
{
    // #406: a chased fish at the edge of its habitat used to turn for home and flee again every other step, 39-47
    // times a second, and the shaking went into the recorded clip. Replays of the real host rule on the real homes and
    // bounds, with divers that hold a filming distance or press on; not playtest proof.
    public sealed class P406FishEdgeTests
    {
        private const float Dt = 0.02f;
        private const float DiverSpeed = 3f;
        private const float Seconds = 30f;
        private const float WorstTurnsPerSecond = 4f;

        private sealed class BoxWater : IWaterBounds
        {
            private readonly Bounds box = new Bounds(new Vector3(0f, -9.5f, 25f), new Vector3(30f, 35f, 80f));
            public bool Contains(Vector3 point) => box.Contains(point);
        }

        private sealed class Row
        {
            public string Species, Label;
            public int WorstSecond, Total, Outside, Still;
            public float Escaped;
        }

        [Test]
        public void AChasedFishDoesNotShakeAtTheEdgeOfItsHabitat()
        {
            var rows = Chases().ToArray();
            var report = string.Join("\n", rows.GroupBy(r => r.Species).Select(g =>
                $"{g.Key}: worst {g.Max(r => r.WorstSecond)}/s, mean {g.Average(r => r.Total / Seconds):0.00}/s, still {g.Max(r => r.Still)}, " +
                $"away share {g.Average(r => r.Escaped):P0}"));
            Debug.Log("P406_FISH_EDGE\n" + report);
            Assert.IsEmpty(rows.Where(r => r.Outside > 0).Select(r => r.Label), "left the habitat");
            var shaking = rows.Where(r => r.WorstSecond > WorstTurnsPerSecond).Select(r => $"{r.Label}: {r.WorstSecond}/s").ToArray();
            Assert.IsEmpty(shaking, $"{shaking.Length}/{rows.Length} chases shake\n{string.Join("\n", shaking.Take(20))}\n--\n{report}");
        }

        private static IEnumerable<Row> Chases()
        {
            for (var i = 0; i < P411FiveSpeciesRoster.Homes.Length; i++)
            {
                var id = P411FiveSpeciesRoster.SpeciesIds[i / 3];
                var tuning = AssetDatabase.LoadAssetAtPath<SpeciesDefinition>(
                    $"Assets/DeepDive/World/Fish/Species/{P411FiveSpeciesRoster.VisualNames[i / 3]}.asset").Swim;
                if (tuning.Style == SwimStyle.Lurker) continue; // runs to its rock and holds
                var home = P411FiveSpeciesRoster.Homes[i];
                for (var a = 0; a < 8; a++)
                    foreach (var height in new[] { 0f, 2f })
                        foreach (var keep in new[] { 0f, 2f, 3.5f })
                        {
                            var from = home + Quaternion.Euler(0f, a * 45f, 0f) * Vector3.forward * 3f + Vector3.up * height;
                            yield return Chase(id, $"{id} {home} from {a * 45} up {height} keep {keep}", home, tuning, from, keep, i * 100 + a);
                        }
            }
        }

        private static Row Chase(string id, string label, Vector3 home, SwimTuning tuning, Vector3 diver, float keep, int seed)
        {
            var bounds = new HabitatWaterBounds(new BoxWater(), home);
            var motion = new FishMotion(tuning, home, new System.Random(seed));
            var row = new Row { Species = id, Label = label };
            var threats = new List<Vector3> { diver };
            var turns = new Queue<int>();
            var at = home;
            var last = Vector3.zero;
            var frames = Mathf.RoundToInt(Seconds / Dt);
            var outOfReach = 0;
            for (var f = 0; f < frames; f++)
            {
                var gap = at - diver;
                if (gap.magnitude > keep)
                    diver += Vector3.ClampMagnitude(gap.normalized * (gap.magnitude - keep), DiverSpeed * Dt);
                threats[0] = diver;
                var next = motion.Step(at, threats, Dt, bounds);
                var move = next - at;
                if (move == Vector3.zero) row.Still++;
                else
                {
                    if (Vector3.Dot(move, last) < 0f) { row.Total++; turns.Enqueue(f); }
                    last = move;
                }
                while (turns.Count > 0 && f - turns.Peek() >= Mathf.RoundToInt(1f / Dt)) turns.Dequeue();
                row.WorstSecond = Math.Max(row.WorstSecond, turns.Count);
                if (!bounds.Contains(next)) row.Outside++;
                if (!motion.IsFleeing) outOfReach++;
                at = next;
            }
            row.Escaped = (float)outOfReach / frames;
            return row;
        }
    }
}
