using System.Collections.Generic;
using System.Linq;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Media;
using DeepDive.Network;
using DeepDive.P1.Lab;
using DeepDive.World;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeepDive.P4.Tests
{
    // #406: the arithmetic that lets four divers reach the demo's 4 million in four days. Not a playtest result; the real session is #410's.
    // A price, light, swim or quality change that breaks one of these does not have to be wrong, but the demo's goal then needs a new answer:
    // docs/reports/P406-DEMO-BALANCE-20261224.md has the table and the assumptions.
    public sealed class P406DemoBalanceTests
    {
        private const string ScenePath = "Assets/DeepDive/World/Scenes/DiveTestArea.unity";
        private const string Event = "event_bioluminescence";
        private static readonly string[] ShallowFish = { "sea_bass", "tuna", "red_snapper", "grouper" };

        // Two counted publications a day, in the order given.
        private static int Followers(params (string Subject, int Quality)[] clips) => DemoChannelGoal.Total(clips.Select((c, i) =>
            new PublicationSave { SubjectId = c.Subject, Quality = c.Quality, QueuedDay = 1 + i / DemoChannelGoal.CountedPerDay, SettledId = "s" + i }).ToList());

        [Test]
        public void TheFirstCameraAloneCanReachTheGoalOnTheThirdDay()
        {
            var clips = ShallowFish.Append(Event).Select(s => (s, 4)).ToArray();
            Assert.LessOrEqual((clips.Length + 1) / DemoChannelGoal.CountedPerDay, 3, "days");
            Assert.IsTrue(DemoChannelGoal.Reached(Followers(clips)), "four shallow fish and the event, all perfect");
        }

        [Test]
        public void ACrewWithoutPerfectFishClipsNeedsTheBossAndHasTheDaysForIt()
        {
            var fish = ShallowFish.Append("lanternfish").Select(s => (s, 3)).Append((Event, 4)).ToArray();
            Assert.IsFalse(DemoChannelGoal.Reached(Followers(fish)), "good fish clips alone are not enough");
            var withBoss = fish.Append((DeepProgressionIds.BossId, 3)).ToArray();
            Assert.LessOrEqual(withBoss.Length, DayProfile.Demo.LastDay * DemoChannelGoal.CountedPerDay, "publications the four days count");
            Assert.IsTrue(DemoChannelGoal.Reached(Followers(withBoss)), "a good boss clip closes the gap");
        }

        [Test]
        public void TwoFishBuyTheFirstCameraAndOneDaysCatchBuysTheBossCameraAndATube()
        {
            // The working assumption of BalanceNarrowPassTests: 4 ordinary fish at 120 per diver and day.
            const int fishPrice = 120, crewDay = 4 * 4 * fishPrice;
            var economy = new GameObject("p406").AddComponent<EconomyManager>();
            try
            {
                P4EquipmentCatalog.Apply(economy);
                int Price(string id) { Assert.IsTrue(economy.TryGetEquipmentDefinition(id, out var d), id); return d.Price; }
                Assert.LessOrEqual(Price(EconomyManager.CameraBasicId), 2 * fishPrice);
                Assert.LessOrEqual(Price(EconomyManager.CameraBasicId) + Price(EconomyManager.CameraAdvancedId) + Price(EconomyManager.CameraProId) + Price("tube-1"), crewDay);
            }
            finally { Object.DestroyImmediate(economy.gameObject); }
        }

        // Real scene homes, real depths, real flee rules: an ordinary hand (FilmTable: 0.2 s late, 4 degrees of shake) that keeps after a fish
        // must come home with a good clip, or the goal above has no fish to stand on.
        [Test]
        public void AnOrdinaryHandFilmsEveryFishWellAtNoonWithTheCameraItsDepthNeeds()
        {
            var before = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            var opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                List<T> All<T>() where T : Component => scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>()).ToList();
                var water = new FilmTable.BoxWater(All<SwimVolume>().Select(v => v.GetComponent<BoxCollider>())
                    .Select(b => new Bounds(b.transform.TransformPoint(b.center), Vector3.Scale(b.size, b.transform.lossyScale))));
                var bodies = All<WaterField>()[0].Bodies;
                var fish = All<FishActor>();
                CollectionAssert.IsSubsetOf(ShallowFish.Append("lanternfish"), fish.Select(f => f.Species.SpeciesId));
                foreach (var group in fish.GroupBy(f => f.Species.SpeciesId))
                {
                    var tier = group.Key == "lanternfish" ? CameraTier.Professional : CameraTier.Basic;
                    var good = 0;
                    const int takes = 30;
                    for (var i = 0; i < takes; i++)
                    {
                        var one = group.ElementAt(i % group.Count());
                        var subject = new SerializedObject(one.GetComponent<RecordingSubject>());
                        Assert.IsTrue(WaterDepth.TryDepthAt(bodies, one.transform.position, out var depth), one.name);
                        var take = FilmTable.Film(one.Species.Swim, one.transform.position, subject.FindProperty("subjectRadiusMetres").floatValue, depth, water,
                            (RecordingQualityTable)subject.FindProperty("quality").objectReferenceValue, FilmTactic.Chase, tier, 0.2f, 4f, i);
                        if (take.Quality >= 3) good++;
                    }
                    Assert.GreaterOrEqual(good, takes * 3 / 4, group.Key + " filmed with " + tier);
                }
            }
            finally
            {
                if (before.IsValid() && before.isLoaded) SceneManager.SetActiveScene(before);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void TheFirstCameraWorksUntilEightInTheEveningAndTheBossNeedsTheThirdAllDay()
        {
            bool Sees(CameraTier tier, int hour, float depth) =>
                RecordingCameraRules.IsLitEnough(tier, RecordingCameraRules.Light01(DaylightModel.Evaluate(hour * 60, DayPhase.Running, 17), depth));
            var bossDepth = 8f - DeepEncounterWorld.BossPosition.y;   // the surface is at y 8
            Assert.IsTrue(Sees(CameraTier.Basic, 9, 13f) && Sees(CameraTier.Basic, 20, 13f), "every shallow and reef fish");
            Assert.IsFalse(Sees(CameraTier.Basic, 21, 4f), "the first camera is blind after dusk");
            Assert.IsFalse(Sees(CameraTier.Advanced, 12, bossDepth));
            Assert.IsTrue(Sees(CameraTier.Professional, 12, bossDepth) && Sees(CameraTier.Professional, 21, bossDepth));
        }
    }
}
