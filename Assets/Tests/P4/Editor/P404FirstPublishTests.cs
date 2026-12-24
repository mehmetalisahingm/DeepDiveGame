using System.Collections.Generic;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Media;
using DeepDive.Network;
using DeepDive.World;
using NUnit.Framework;

namespace DeepDive.P4.Tests
{
    // #404 (Demo D06): the first-publish guide, the reason a take is weak, and what a clip would add before it is published.
    public sealed class P404FirstPublishTests
    {
        private static readonly PlayerId Diver = new PlayerId(1), Other = new PlayerId(2);
        private static readonly QualityTier[] Tiers =
            { new QualityTier("B", 0.25f, 2f), new QualityTier("S", 0.5f, 4f), new QualityTier("G", 0.7f, 6f), new QualityTier("P", 0.85f, 9f) };

        private static RecordingTake Take(int quality, float seconds, float score = 1f) =>
            new RecordingTake("dive", Diver, "tuna", quality, seconds, score);

        private static (int quality, RecordingFeedback reason) Finish(RecordingTake take, params (RecordingSampleRejection why, float seconds)[] lost)
        {
            var tracker = new RecordingFeedbackTracker();
            tracker.Begin(Diver);
            foreach (var (why, seconds) in lost) tracker.Note(Diver, RecordingSample.Reject(why), seconds);
            tracker.Finish(Diver, take, Tiers);
            tracker.LastFor(Diver, out var quality, out var reason);
            return (quality, reason);
        }

        [Test]
        public void AWeakTakeNamesWhatWentWrong()
        {
            Assert.AreEqual((0, RecordingFeedback.TooShort), Finish(Take(0, 1f)));
            Assert.AreEqual((0, RecordingFeedback.TooDark), Finish(Take(0, 0f), (RecordingSampleRejection.TooDark, 6f), (RecordingSampleRejection.OffFrame, 1f)));
            Assert.AreEqual((1, RecordingFeedback.OffFrame), Finish(Take(1, 3f), (RecordingSampleRejection.OffFrame, 2f)));
            Assert.AreEqual((2, RecordingFeedback.WeakShot), Finish(Take(2, 9f, 0.6f)));
            Assert.AreEqual((4, RecordingFeedback.None), Finish(Take(4, 9f), (RecordingSampleRejection.TooFar, 30f)));
            // A blink off frame is not why a two-second take is short.
            Assert.AreEqual((1, RecordingFeedback.TooShort), Finish(Take(1, 2f), (RecordingSampleRejection.OffFrame, 0.2f)));
        }

        [Test]
        public void LiveHintsBelongToTheirOwnTakeAndEndWithIt()
        {
            var tracker = new RecordingFeedbackTracker();
            tracker.Begin(Diver); tracker.Begin(Other);
            tracker.Note(Diver, RecordingSample.Reject(RecordingSampleRejection.TooFar), 1f);
            tracker.Note(Other, RecordingSample.Valid(1f, 3f, 0f, 0.5f), 1f);
            Assert.AreEqual(RecordingFeedback.TooFar, tracker.LiveFor(Diver));
            Assert.AreEqual(RecordingFeedback.Good, tracker.LiveFor(Other));
            tracker.Finish(Diver, Take(0, 0f), Tiers);
            Assert.AreEqual(RecordingFeedback.None, tracker.LiveFor(Diver));
            tracker.Begin(Diver);   // the next take starts clean
            tracker.Finish(Diver, Take(0, 1f), Tiers);
            tracker.LastFor(Diver, out _, out var reason);
            Assert.AreEqual(RecordingFeedback.TooShort, reason);
        }

        [Test]
        public void EveryReasonHasWordsForThePlayer()
        {
            foreach (RecordingSampleRejection why in System.Enum.GetValues(typeof(RecordingSampleRejection)))
            {
                if (why == RecordingSampleRejection.None || why == RecordingSampleRejection.InvalidInput) continue;
                var hint = RecordingFeedbackTracker.Of(RecordingSample.Reject(why));
                Assert.IsNotEmpty(RecordingFeedbackText.Live(hint), why.ToString());
                StringAssert.StartsWith("KAYIT SAYILMADI: ", RecordingFeedbackText.Finished(0, hint));
            }
            Assert.AreEqual("KAYIT TAMAM - KALITE 4/4", RecordingFeedbackText.Finished(4, RecordingFeedback.None));
            StringAssert.Contains("erken durdu", RecordingFeedbackText.Finished(2, RecordingFeedback.TooShort));
        }

        [Test]
        public void TheGuideWalksFromTheFirstCatchToTheFirstPublishedVideo()
        {
            var media = new MediaSaveData();
            string Next(bool swimming = false, bool camera = false, int bag = 0, int pending = 0, int balance = 0) =>
                FirstPublishGuide.Next(true, media, swimming, camera, bag, pending, balance);
            StringAssert.Contains("ILK HEDEF", Next());
            StringAssert.Contains("ZIPKIN", Next(swimming: true));
            StringAssert.Contains("CANTADA", Next(bag: 1));
            StringAssert.Contains("TESLIM", Next(pending: 1));
            StringAssert.Contains("ILK HEDEF", Next(balance: 149));
            StringAssert.Contains("kamera al", Next(balance: 150));
            StringAssert.Contains("KAMERA HAZIR", Next(camera: true));
            StringAssert.Contains("R:", Next(swimming: true, camera: true));
            media.Clips.Add(new ClipSave { ClipId = "weak", Quality = 0 });
            StringAssert.Contains("KAMERA HAZIR", Next(camera: true));
            media.Clips.Add(new ClipSave { ClipId = "good", Quality = 2 });
            StringAssert.Contains("PC", Next(camera: true));
            media.Publications.Add(new PublicationSave { PublicationId = "p", SettledId = "" });
            StringAssert.Contains("Yataga", Next(camera: true));
            media.Publications[0].SettledId = "s";
            Assert.IsEmpty(Next(camera: true));
            Assert.IsEmpty(FirstPublishGuide.Next(false, media, false, false, 0, 0, 0));
        }

        [Test]
        public void SafetyAndCurrentWorkStayAheadOfTheGuide()
        {
            Assert.AreEqual("now", FirstSessionObjectiveView.Choose("now", true, "later"));
            Assert.AreEqual("later", FirstSessionObjectiveView.Choose("now", false, "later"));
            Assert.AreEqual("now", FirstSessionObjectiveView.Choose("now", false, ""));
        }

        [Test]
        public void ThePcSaysWhatAClipWouldAddBeforeItIsPublished()
        {
            var published = new List<PublicationSave>
            {
                new PublicationSave { SubjectId = "tuna", Quality = 4, QueuedDay = 1, SettledId = "s" },
                new PublicationSave { SubjectId = "grouper", Quality = 4, QueuedDay = 2 },   // waiting for tonight
                new PublicationSave { SubjectId = "sea_bass", Quality = 4, QueuedDay = 2 }
            };
            StringAssert.Contains("820.000", DemoChannelGoal.Preview("lanternfish", 4, 3, published));
            StringAssert.Contains("daha iyi yayin", DemoChannelGoal.Preview("tuna", 3, 3, published));
            StringAssert.Contains("dolu", DemoChannelGoal.Preview("lanternfish", 4, 2, published));
            StringAssert.StartsWith("PUAN KATMAZ", DemoChannelGoal.Preview("", 0, 3, published));
            Assert.IsEmpty(published[1].SettledId ?? "");
        }
    }
}
