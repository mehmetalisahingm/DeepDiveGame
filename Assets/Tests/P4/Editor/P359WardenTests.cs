using System;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Network;
using DeepDive.World;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeepDive.P4.Tests
{
    // #359: the Warden's model, poses, voice and which of the boss's states they may show.
    public sealed class P359WardenTests
    {
        private GameObject instance;
        private WardenRig rig;

        [SetUp]
        public void Build()
        {
            instance = Object.Instantiate(WardenRig.Load());
            rig = instance.GetComponent<WardenRig>();
        }

        [TearDown]
        public void Clear() => Object.DestroyImmediate(instance);

        private void Pose(WardenCue cue, float progress = 0f, float time = 1.4f) => rig.Apply(WardenPose.Evaluate(cue, progress, time));
        private Vector3 Claw => rig.ClawFore.TransformPoint(0f, 0f, 1.9f);
        private Vector3 Anchor => rig.AnchorFore.TransformPoint(0f, 0f, 1.7f);

        [Test]
        public void TheModelIsCompleteAndNeverBlocksAHarpoon()
        {
            Assert.IsTrue(rig.IsComplete);
            Assert.IsEmpty(instance.GetComponentsInChildren<Collider>(true));
            Assert.IsEmpty(instance.GetComponentsInChildren<Rigidbody>(true));
            Assert.IsEmpty(instance.GetComponentsInChildren<NetworkObject>(true));
            var filters = instance.GetComponentsInChildren<MeshFilter>(true);
            Assert.IsTrue(filters.All(f => f.sharedMesh != null));
            Assert.LessOrEqual(filters.Sum(f => Enumerable.Range(0, f.sharedMesh.subMeshCount).Sum(s => (int)f.sharedMesh.GetIndexCount(s) / 3)), 7000);
            foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
            {
                Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode, r.name);
                Assert.IsTrue(r.sharedMaterials.All(m => m != null && m.shader.name == "Universal Render Pipeline/Lit"), r.name);
            }
        }

        // The harpoon and the camera still judge the capsule (1.7 x 4.8 m), so the drawn body has to be where the capsule is.
        [Test]
        public void TheBodyFillsTheTargetThatIsReallyHit()
        {
            Pose(WardenCue.Alert);
            var bounds = rig.Body.Find("Torso").GetComponent<Renderer>().bounds;
            bounds.Encapsulate(rig.Body.Find("Hull").GetComponent<Renderer>().bounds);
            Assert.That(bounds.min.y, Is.InRange(-2.4f, -1.2f));
            Assert.That(bounds.max.y, Is.InRange(1.9f, 2.9f));
            Assert.That(bounds.center.x, Is.InRange(-.2f, .2f));
            Assert.That(bounds.size.x, Is.InRange(1.7f, 2.7f));
        }

        [Test]
        public void EachWindUpMovesItsOwnLimb()
        {
            Pose(WardenCue.Alert); Vector3 claw = Claw, anchor = Anchor; var body = rig.Body.localPosition.y;
            Pose(WardenCue.Slam, 1f);
            Assert.Greater(Claw.y, claw.y + 1f, "slam: the claw goes up"); Assert.Less(Anchor.y, anchor.y);
            Pose(WardenCue.Sweep, 1f);
            Assert.Greater(Anchor.y, anchor.y + .3f, "sweep: the anchor is drawn back and up"); Assert.Less(Claw.y, claw.y);
            Pose(WardenCue.Lantern, 1f);
            Assert.Less(rig.Body.localPosition.y, body - .5f, "lantern: the whole body crouches");

            var slam = WardenPose.Evaluate(WardenCue.Slam, 1f, 0f); var sweep = WardenPose.Evaluate(WardenCue.Sweep, 1f, 0f); var lantern = WardenPose.Evaluate(WardenCue.Lantern, 1f, 0f);
            Assert.IsTrue(slam.ClawGlow > 1f && slam.AnchorGlow == 0f);
            Assert.IsTrue(sweep.AnchorGlow > 1f && sweep.ClawGlow == 0f);
            Assert.IsTrue(lantern.Lantern > slam.Lantern && lantern.ClawGlow == 0f && lantern.AnchorGlow == 0f);
        }

        // Progress 1 is the host's damage moment: nothing strikes before it, and the blow is through right after.
        [Test]
        public void TheBlowFallsAtProgressOneAndNotBefore()
        {
            Pose(WardenCue.Slam, 1f); var up = Claw.y;
            Pose(WardenCue.Slam, .9f); Assert.Greater(Claw.y, 1f, "still raised just before");
            Pose(WardenCue.Slam, 1f + WardenPose.StrikeShare); Assert.Less(Claw.y, up - 2.5f, "down right after");
            Assert.AreEqual(WardenPose.Evaluate(WardenCue.Slam, 0f, 2f).ClawPitch, WardenPose.Evaluate(WardenCue.Alert, 0f, 2f).ClawPitch, 1e-3f, "starts from the alert body");
        }

        [Test]
        public void TheCoreShowsOnlyWhenExposed()
        {
            var exposed = WardenPose.Evaluate(WardenCue.Exposed, 0f, 0f);
            Assert.AreEqual(1f, exposed.Plates);
            foreach (WardenCue cue in Enum.GetValues(typeof(WardenCue)))
                if (cue != WardenCue.Exposed) Assert.Less(WardenPose.Evaluate(cue, 1f, 0f).Plates, .6f, cue.ToString());
        }

        // On the real sloping bed, turned any way, in every state: the feet reach the sand and end where they were planted.
        [Test]
        public void EveryFootStandsOnTheRealBedInEveryStateAndHeading()
        {
            instance.transform.position = DeepEncounterWorld.BossPosition;
            foreach (WardenCue cue in Enum.GetValues(typeof(WardenCue)))
                for (var yaw = 0; yaw < 360; yaw += 45)
                {
                    instance.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    Pose(cue, 1f);
                    for (var leg = 0; leg < WardenRig.Legs; leg++)
                    {
                        var foot = instance.transform.TransformPoint(rig.FootRest[leg]);
                        foot.y = SeabedProfile.FloorHeight(foot.x, foot.z);
                        rig.PlaceLeg(leg, foot);
                        var end = rig.Lowers[leg].TransformPoint(0f, 0f, WardenRig.LowerLeg);
                        Assert.Less(Vector3.Distance(end, foot), .12f, $"{cue} yaw {yaw} leg {leg}");
                    }
                }
        }

        [Test]
        public void TheHostsPhaseDecidesWhatMayBeShown()
        {
            WardenCue Cue(BossEncounterPhase phase, float health, float distance, bool bound = false, WardenCue attack = WardenCue.Patrol) =>
                WardenView.Resolve(new BossEncounterSnapshot(phase, health, 24f, 1), distance, bound, new WardenCueState(attack, .5f)).Cue;
            Assert.AreEqual(WardenCue.Patrol, Cue(BossEncounterPhase.Available, 24f, 30f));
            Assert.AreEqual(WardenCue.Alert, Cue(BossEncounterPhase.Available, 24f, 8f), "it warns before the fight");
            Assert.AreEqual(WardenCue.Alert, Cue(BossEncounterPhase.Active, 24f, 3f), "no attack source: no attack is played");
            Assert.AreEqual(WardenCue.Slam, Cue(BossEncounterPhase.Active, 24f, 3f, true, WardenCue.Slam));
            Assert.AreEqual(WardenCue.Exposed, Cue(BossEncounterPhase.Active, 24f, 3f, true, WardenCue.Exposed));
            Assert.AreEqual(WardenCue.Alert, Cue(BossEncounterPhase.Available, 24f, 3f, true, WardenCue.Slam), "an idle boss cannot attack");
            Assert.AreEqual(WardenCue.Defeated, Cue(BossEncounterPhase.Active, 0f, 3f, true, WardenCue.Slam), "nor a beaten one");
        }

        [Test]
        public void ItStandsInSightFromTheThirdTraceUntilItIsBeaten()
        {
            bool Shows(BossEncounterPhase phase, DeepProgressionStage stage) => WardenView.Shows(new BossEncounterSnapshot(phase, 24f, 24f, 1), stage);
            Assert.IsFalse(Shows(BossEncounterPhase.Locked, DeepProgressionStage.Locked));
            Assert.IsFalse(Shows(BossEncounterPhase.Locked, DeepProgressionStage.Rumor), "the traces come first");
            Assert.IsTrue(Shows(BossEncounterPhase.Locked, DeepProgressionStage.Trace));
            Assert.IsTrue(Shows(BossEncounterPhase.Available, DeepProgressionStage.Discovery));
            Assert.IsTrue(Shows(BossEncounterPhase.Active, DeepProgressionStage.Discovery));
            Assert.IsFalse(Shows(BossEncounterPhase.Completed, DeepProgressionStage.Discovery));
        }

        [Test]
        public void OnlyTheOwnerCanTakeTheCueSourceAway()
        {
            var owner = new object();
            WardenCues.Bind(owner, () => new WardenCueState(WardenCue.Sweep, .25f));
            try
            {
                WardenCues.Unbind(new object());
                Assert.IsTrue(WardenCues.TryRead(out var state));
                Assert.AreEqual(WardenCue.Sweep, state.Cue);
            }
            finally { WardenCues.Unbind(owner); }
            Assert.IsFalse(WardenCues.TryRead(out _));
        }

        [Test]
        public void EverySoundIsAudibleAndTheWindUpsDiffer()
        {
            foreach (WardenSounds.Id id in Enum.GetValues(typeof(WardenSounds.Id)))
            {
                var data = WardenSounds.Samples(id);
                Assert.IsTrue(data.All(v => !float.IsNaN(v) && Mathf.Abs(v) <= 1f), id.ToString());
                Assert.Greater(Mathf.Sqrt(data.Average(v => v * v)), .03f, id + " is nearly silent");
                Assert.Less(Mathf.Abs(data[data.Length - 1]), .05f, id + " ends with a click");
            }
            float Crossings(WardenSounds.Id id) { var d = WardenSounds.Samples(id); return d.Skip(1).Where((v, i) => v > 0f != d[i] > 0f).Count() / (float)d.Length; }
            var rates = new[] { Crossings(WardenSounds.Id.Slam), Crossings(WardenSounds.Id.Sweep), Crossings(WardenSounds.Id.Lantern) };
            for (var a = 0; a < 3; a++) for (var b = a + 1; b < 3; b++)
                Assert.Greater(Mathf.Max(rates[a], rates[b]) / Mathf.Min(rates[a], rates[b]), 1.25f, $"{a} and {b} sit in the same register");
        }
    }
}
