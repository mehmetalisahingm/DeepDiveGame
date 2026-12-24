using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DeepDive.Core.Contracts;
using DeepDive.Network;
using DeepDive.P1.Lab;
using DeepDive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeepDive.Editor
{
    // #406: the demo's film numbers, from the game's own scene, swim rules, light and quality table. Run it again after changing any of them:
    //   Unity -batchmode -nographics -quit -executeMethod DeepDive.Editor.P406DemoBalanceProbe.Run
    // film.csv: 200 simulated takes per subject, way of filming and hand (FilmTable). light.csv: which camera sees each fish home at each hour.
    public static class P406DemoBalanceProbe
    {
        public const string Folder = "docs/reports/evidence/p406-balance";
        private const string ScenePath = "Assets/DeepDive/World/Scenes/DiveTestArea.unity";
        private const int Takes = 200;
        private static readonly int[] Hours = { 9 * 60, 12 * 60, 18 * 60, 19 * 60 + 30, 20 * 60, 20 * 60 + 30, 21 * 60, 22 * 60 };

        private sealed class Subject
        {
            public string Name;
            public SwimTuning Swim;
            public Vector3 Home;
            public float Radius, Depth, Distance = FilmDiver.FilmDistance;
            public RecordingQualityTable Table;
        }

        public static void Run()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var water = new FilmTable.BoxWater(Find<SwimVolume>().Select(v => v.GetComponent<BoxCollider>().bounds));
            var bodies = Find<WaterField>()[0].Bodies;
            float Depth(Vector3 at) => WaterDepth.TryDepthAt(bodies, at, out var d) ? d : 0f;
            var still = new SwimTuning(0.0001f, 0.0001f, 0f, 0.0001f);
            var subjects = Find<RecordingSubject>().OrderBy(s => s.name, System.StringComparer.Ordinal).Select(s =>
            {
                var data = new SerializedObject(s);
                var fish = s.GetComponent<FishActor>();
                return new Subject
                {
                    Name = fish != null ? fish.Species.SpeciesId : "event (stands still)", Swim = fish != null ? fish.Species.Swim : still,
                    Home = s.transform.position, Depth = Depth(s.transform.position), Radius = data.FindProperty("subjectRadiusMetres").floatValue,
                    Table = (RecordingQualityTable)data.FindProperty("quality").objectReferenceValue, Distance = fish != null ? FilmDiver.FilmDistance : 4.5f
                };
            }).ToList();
            // The boss is not a subject on this branch. The draft #416 films it with the code's default table and a 1.6 m radius.
            subjects.Add(new Subject { Name = "boss (draft #416)", Swim = still, Home = BossPosition(), Radius = 1.6f, Distance = 5f,
                Depth = Depth(BossPosition()), Table = ScriptableObject.CreateInstance<RecordingQualityTable>() });
            Directory.CreateDirectory(Folder);

            var film = new StringBuilder("subject,way,hand,camera,takes,started,q1_or_better,q2_or_better,q3_or_better,q4,q3_best_stop,q4_best_stop,median_score,median_valid_s,median_distance_m,median_sharp_turns_per_s,median_fish_net_m\n");
            foreach (var group in subjects.GroupBy(s => s.Name))
                foreach (var tactic in group.First().Swim.FleeRadius > 0f ? new[] { FilmTactic.Below, FilmTactic.Chase, FilmTactic.Shot } : new[] { FilmTactic.Chase })
                    foreach (var hand in FilmTable.Hands)
                    {
                        var homes = group.ToArray();
                        var tier = homes[0].Depth > 20f ? CameraTier.Professional : CameraTier.Basic;
                        var all = Enumerable.Range(0, Takes).Select(i =>
                        {
                            var s = homes[i % homes.Length];
                            // A shot fish hangs where it died: the same take of a fish that does not swim.
                            var dead = tactic == FilmTactic.Shot;
                            return FilmTable.Film(dead ? still : s.Swim, s.Home, s.Radius, s.Depth, water, s.Table, dead ? FilmTactic.Chase : tactic, tier, hand.Late, hand.Shake, i, s.Distance);
                        }).ToArray();
                        var started = all.Where(o => o.Started).ToArray();
                        film.AppendLine(string.Join(",", group.Key, tactic, hand.Name, tier, Takes, Share(all, o => o.Started),
                            Share(all, o => o.Quality >= 1), Share(all, o => o.Quality >= 2), Share(all, o => o.Quality >= 3), Share(all, o => o.Quality >= 4),
                            Share(all, o => o.BestStop >= 3), Share(all, o => o.BestStop >= 4), Median(started, o => o.Score), Median(started, o => o.Valid),
                            Median(started, o => o.Distance), Median(started, o => o.TurnsPerSecond), Median(started, o => o.Travelled)));
                    }
            File.WriteAllText(Path.Combine(Folder, "film.csv"), film.ToString());

            var light = new StringBuilder("subject,depth_m," + string.Join(",", Hours.Select(h => $"{h / 60:00}:{h % 60:00}")) + "\n");
            foreach (var s in subjects)
                light.AppendLine(string.Join(",", s.Name, N(s.Depth), string.Join(",", Hours.Select(h =>
                {
                    var l = RecordingCameraRules.Light01(DaylightModel.Evaluate(h, DayPhase.Running, 17), s.Depth);
                    return N(l) + (RecordingCameraRules.IsLitEnough(CameraTier.Basic, l) ? " basic" : RecordingCameraRules.IsLitEnough(CameraTier.Professional, l) ? " pro" : " none");
                }))));
            File.WriteAllText(Path.Combine(Folder, "light.csv"), light.ToString());
            Debug.Log("P406_BALANCE_DONE\n" + film + "\n" + light);
        }

        private static Vector3 BossPosition() => DeepEncounterWorld.BossPosition;
        private static T[] Find<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        private static string N(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        private static string Share(FilmTable.Outcome[] all, System.Func<FilmTable.Outcome, bool> which) => N(all.Count(which) / (float)all.Length);
        private static string Median(IEnumerable<FilmTable.Outcome> takes, System.Func<FilmTable.Outcome, float> value)
        {
            var sorted = takes.Select(value).OrderBy(v => v).ToArray();
            return sorted.Length == 0 ? "" : N(sorted[sorted.Length / 2]);
        }
    }
}
