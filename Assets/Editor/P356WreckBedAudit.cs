using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepDive.Composition;
using DeepDive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeepDive.Editor
{
    // #356 (Utku): read-only measurement of the deep wreck trail on the real scene, against the rendered sea-bed meshes
    // (rays onto their colliders), not the analytic SeabedProfile the pieces are placed with:
    // - each debris piece: every mesh vertex's height over the bed under it, the deepest buried and how far the bottom
    //   band (lowest 10 cm of the piece) floats, the bed slope and the analytic-versus-mesh difference at its foot;
    // - the sight line from each stop of TrailWithStops to the next at a diver's eye (1.2 m over the bed);
    // - the corridor from the reef's deep edge to beyond the arena on a 0.5 m grid: holes (no bed under a point) and
    //   steps (neighbours more than 0.4 m apart), the "sharp edges".
    // Nothing is saved; the scene is closed unsaved.
    public static class P356WreckBedAudit
    {
        public const string OutputPath = "docs/reports/evidence/p356-wreck-bed/wreck-bed.json";
        private const float Grid = 0.5f, StepLimit = 0.4f, BottomBand = 0.10f;
        private static readonly string[] BedNames = { "Seabed_Shallow", "Seabed_Reef", "Seabed_Deep" };

        [Serializable] public sealed class Piece
        {
            public int index; public string id; public Vector3 position;
            public float deepestBuried, bottomFloat, slopeDegrees, analyticMinusMesh, highestOverBed, height;
            public int vertices, bottomVertices, bottomFloatingOver5cm;
        }
        [Serializable] public sealed class Sight { public int from, to; public float distance; public bool clear; public string blockedBy; }
        [Serializable] public sealed class Defect { public Vector2 xz; public string kind; public float value; }
        [Serializable] public sealed class Audit
        {
            public List<Piece> pieces = new List<Piece>();
            public List<Sight> sights = new List<Sight>();
            public int gridPoints, holes, steps;
            public List<Defect> defects = new List<Defect>();
        }

        public static void Run()
        {
            var audit = new Audit();
            var scene = EditorSceneManager.OpenScene(P4RouteAudit.ScenePath, OpenSceneMode.Additive);
            try
            {
                ContinuousTownLayout.Build(scene);
                BossTrailVisuals.Build(scene);
                Physics.SyncTransforms();
                var beds = scene.GetRootGameObjects().Where(r => BedNames.Contains(r.name))
                    .SelectMany(r => r.GetComponentsInChildren<Collider>(true)).ToArray();
                if (beds.Length == 0) throw new InvalidOperationException("P356_NO_BED");

                var root = scene.GetRootGameObjects().First(r => r.name == BossTrailVisuals.RootName);
                for (var i = 0; i < root.transform.childCount; i++)
                {
                    var piece = root.transform.GetChild(i);
                    var result = new Piece { index = i, id = BossTrailVisuals.PieceIds[i], position = piece.position, deepestBuried = float.MaxValue };
                    var heights = new List<(float World, float OverBed)>();
                    foreach (var filter in piece.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (filter.sharedMesh == null) continue;
                        foreach (var v in filter.sharedMesh.vertices)
                        {
                            var w = filter.transform.TransformPoint(v);
                            if (!Bed(beds, w.x, w.z, out var bedY, out _)) continue;
                            heights.Add((w.y, w.y - bedY));
                        }
                    }
                    result.vertices = heights.Count;
                    if (heights.Count > 0)
                    {
                        result.deepestBuried = -heights.Min(h => h.OverBed);
                        result.highestOverBed = heights.Max(h => h.OverBed);
                        result.height = heights.Max(h => h.World) - heights.Min(h => h.World);
                        var lowest = heights.Min(h => h.World);
                        var bottom = heights.Where(h => h.World <= lowest + BottomBand).ToList();
                        result.bottomVertices = bottom.Count;
                        result.bottomFloat = bottom.Max(h => h.OverBed);
                        result.bottomFloatingOver5cm = bottom.Count(h => h.OverBed > 0.05f);
                    }
                    if (Bed(beds, piece.position.x, piece.position.z, out var footY, out var normal))
                    {
                        result.slopeDegrees = Vector3.Angle(normal, Vector3.up);
                        result.analyticMinusMesh = SeabedProfile.FloorHeight(piece.position.x, piece.position.z) - footY;
                    }
                    audit.pieces.Add(result);
                }

                var stops = DeepEncounterWorld.TrailWithStops();
                for (var i = 0; i + 1 < stops.Count; i++)
                {
                    var a = Eye(beds, stops[i]);
                    var b = Eye(beds, stops[i + 1]);
                    var blocked = Physics.Linecast(a, b, out var hit, ~0, QueryTriggerInteraction.Ignore);
                    audit.sights.Add(new Sight { from = i, to = i + 1, distance = Vector3.Distance(a, b), clear = !blocked, blockedBy = blocked ? hit.collider.name : "" });
                }

                // The corridor: reef's deep edge (z 34) to beyond the arena (z 64.5), across the trail (x -12 .. 12).
                var cols = Mathf.RoundToInt(24f / Grid) + 1;
                var rows = Mathf.RoundToInt(30.5f / Grid) + 1;
                var height = new float?[cols, rows];
                for (var c = 0; c < cols; c++)
                for (var r = 0; r < rows; r++)
                {
                    var x = -12f + c * Grid; var z = 34f + r * Grid;
                    audit.gridPoints++;
                    if (Bed(beds, x, z, out var y, out _)) height[c, r] = y;
                    else { audit.holes++; audit.defects.Add(new Defect { xz = new Vector2(x, z), kind = "hole" }); }
                }
                for (var c = 0; c < cols; c++)
                for (var r = 0; r < rows; r++)
                {
                    if (!height[c, r].HasValue) continue;
                    foreach (var (dc, dr) in new[] { (1, 0), (0, 1) })
                    {
                        if (c + dc >= cols || r + dr >= rows || !height[c + dc, r + dr].HasValue) continue;
                        var step = Mathf.Abs(height[c, r].Value - height[c + dc, r + dr].Value);
                        if (step <= StepLimit) continue;
                        audit.steps++;
                        if (audit.defects.Count < 200)
                            audit.defects.Add(new Defect { xz = new Vector2(-12f + c * Grid, 34f + r * Grid), kind = dc == 1 ? "step-x" : "step-z", value = step });
                    }
                }

                Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
                File.WriteAllText(OutputPath, JsonUtility.ToJson(audit, true));
                foreach (var p in audit.pieces)
                    Debug.Log($"P356_PIECE {p.index} {p.id} at={p.position} buried={p.deepestBuried:0.00} top={p.highestOverBed:0.00} height={p.height:0.00} bottomFloat={p.bottomFloat:0.00} floating5cm={p.bottomFloatingOver5cm}/{p.bottomVertices} slope={p.slopeDegrees:0.0} analytic-mesh={p.analyticMinusMesh:0.00}");
                foreach (var s in audit.sights)
                    Debug.Log($"P356_SIGHT {s.from}->{s.to} d={s.distance:0.0} clear={s.clear} {s.blockedBy}");
                Debug.Log($"P356_CORRIDOR points={audit.gridPoints} holes={audit.holes} steps={audit.steps}");
                Debug.Log("P356_WRITTEN " + OutputPath);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        // The rendered bed under (x, z): a ray straight down onto the sea-bed colliders only.
        private static bool Bed(Collider[] beds, float x, float z, out float y, out Vector3 normal)
        {
            y = 0f; normal = Vector3.up;
            var ray = new Ray(new Vector3(x, 30f, z), Vector3.down);
            var best = float.MaxValue;
            foreach (var bed in beds)
            {
                if (!bed.Raycast(ray, out var hit, 100f) || hit.distance >= best) continue;
                best = hit.distance; y = hit.point.y; normal = hit.normal;
            }
            return best < float.MaxValue;
        }

        private static Vector3 Eye(Collider[] beds, Vector3 stop)
        {
            var y = Bed(beds, stop.x, stop.z, out var bedY, out _) ? bedY : stop.y;
            return new Vector3(stop.x, Mathf.Max(stop.y, y + 1.2f), stop.z);
        }
    }
}
