using System.Collections.Generic;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Inventory;
using DeepDive.Network;
using DeepDive.World;
using NUnit.Framework;
using UnityEngine;

namespace DeepDive.P4.Tests
{
    // #403: the live boss as a host-validated recording target.
    public sealed class P403BossRecordingTests
    {
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
            RecorderViews.UnbindAll();
            RecordingWorldTargets.Clear();
            DiveContext.Unbind();
        }

        [Test]
        public void WorldKeysNeverCollideWithNetworkObjectOrRequestIds()
        {
            Assert.IsTrue(RecordingWorldTargets.IsWorldKey(BossRecordingSubject.Key));
            foreach (var networkObjectId in new ulong[] { 0, 1, 2, 1000, 1UL << 40, (1UL << 62) - 1 })
                Assert.IsFalse(RecordingWorldTargets.IsWorldKey(networkObjectId), $"NetworkObject id {networkObjectId}");
            // The bridge's own stop notices and request ids live at or above 2^63.
            Assert.IsFalse(RecordingWorldTargets.IsWorldKey(ulong.MaxValue));
            Assert.IsFalse(RecordingWorldTargets.IsWorldKey(1UL << 63));
        }

        [Test]
        public void OnlyARegisteredLiveTargetResolves()
        {
            Assert.IsFalse(RecordingWorldTargets.TryResolve(BossRecordingSubject.Key, out _), "nothing registered yet");

            var body = new GameObject("boss-body");
            created.Add(body);
            var boss = body.AddComponent<BossRecordingSubject>();
            // EditMode does not run OnEnable on AddComponent; the runtime body registers itself there.
            Assert.IsTrue(RecordingWorldTargets.Register(boss));
            Assert.IsTrue(RecordingWorldTargets.TryResolve(BossRecordingSubject.Key, out var target));
            Assert.AreSame(boss, target);
            Assert.AreEqual(DeepProgressionIds.BossId, boss.SubjectId);
            Assert.IsFalse(RecordingWorldTargets.TryResolve(RecordingWorldTargets.Key(2), out _), "an unknown key");

            Object.DestroyImmediate(body);
            Assert.IsFalse(RecordingWorldTargets.TryResolve(BossRecordingSubject.Key, out _), "a destroyed body");
        }

        [Test]
        public void ASecondBodyCannotTakeTheKeyOfALiveOne()
        {
            var a = NewBody("a");
            var b = NewBody("b");
            Assert.IsTrue(RecordingWorldTargets.Register(a));
            Assert.IsFalse(RecordingWorldTargets.Register(b));
            RecordingWorldTargets.Unregister(b);   // not the registered one: no effect
            Assert.IsTrue(RecordingWorldTargets.TryResolve(BossRecordingSubject.Key, out var target));
            Assert.AreSame(a, target);
        }

        [Test]
        public void OnlyTheLiveFightIsFilmable()
        {
            Assert.IsFalse(BossRecordingSubject.IsFilmable(new BossEncounterSnapshot(BossEncounterPhase.Locked, 0f, 24f, 1)));
            Assert.IsFalse(BossRecordingSubject.IsFilmable(new BossEncounterSnapshot(BossEncounterPhase.Available, 24f, 24f, 1)));
            Assert.IsTrue(BossRecordingSubject.IsFilmable(new BossEncounterSnapshot(BossEncounterPhase.Active, 24f, 24f, 2)));
            Assert.IsTrue(BossRecordingSubject.IsFilmable(new BossEncounterSnapshot(BossEncounterPhase.Active, 0.5f, 24f, 3)));
            // The kill alone earns nothing: a defeated boss waiting for the safe return is no longer the live fight.
            Assert.IsFalse(BossRecordingSubject.IsFilmable(new BossEncounterSnapshot(BossEncounterPhase.Active, 0f, 24f, 4)));
            Assert.IsFalse(BossRecordingSubject.IsFilmable(new BossEncounterSnapshot(BossEncounterPhase.Completed, 0f, 24f, 5)));
        }

        // The boss is judged by the fish's own sampler: framing, occlusion, the open window and the light.
        [Test]
        public void AWellFramedBossBanksSecondsOnlyInTheOpenWindowAndInSight()
        {
            var boss = new Vector3(0f, 0f, 6f);
            var window = new Window { IsOpen = true };
            var session = Start(window, CameraTier.Professional, out var player, out var recorders);
            var tuning = ScriptableObject.CreateInstance<RecordingQualityTable>();
            created.Add(tuning);

            Tick(session, recorders, tuning, boss, 1f, 50);
            var open = session.ValidSecondsFor(player);
            Assert.Greater(open, 0.9f, "facing the boss 6 m away in good light");

            window.IsOpen = false;
            Tick(session, recorders, tuning, boss, 1f, 50);
            Assert.AreEqual(open, session.ValidSecondsFor(player), 1e-4f, "the window shut: earned seconds stay, none added");

            window.IsOpen = true;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(wall);
            wall.transform.position = new Vector3(0f, 0f, 3f);
            wall.transform.localScale = new Vector3(6f, 6f, 0.3f);
            Physics.SyncTransforms();
            Tick(session, recorders, tuning, boss, 1f, 50);
            Assert.AreEqual(open, session.ValidSecondsFor(player), 1e-4f, "a wall between the camera and the boss");
        }

        // At the boss's depth (about 30 m) the light is about 0.35 of daylight: the existing P4.3 low-light rule lets
        // only the professional camera bank seconds there. Pinned so a balance change to it is a deliberate one (D05).
        [Test]
        public void TheDeepBossNeedsTheLowLightCamera()
        {
            var light = RecordingCameraRules.Light01(new DaylightState(1f, 1f, 1f, 1f), 30f);
            Assert.Less(light, RecordingCameraRules.BasicMinLight);
            var tuning = ScriptableObject.CreateInstance<RecordingQualityTable>();
            created.Add(tuning);
            var boss = new Vector3(0f, 0f, 6f);

            var basic = Start(null, CameraTier.Basic, out var p1, out var r1);
            Tick(basic, r1, tuning, boss, light, 50);
            Assert.AreEqual(0f, basic.ValidSecondsFor(p1), "a basic or head camera sees too little down there");

            RecorderViews.UnbindAll();
            var pro = Start(null, CameraTier.Professional, out var p2, out var r2);
            Tick(pro, r2, tuning, boss, light, 50);
            Assert.Greater(pro.ValidSecondsFor(p2), 0.9f);
        }

        [Test]
        public void ABossRecordingQueuesLikeAnyPaidSubject()
        {
            var root = new GameObject("economy");
            created.Add(root);
            root.AddComponent<InventoryManager>();
            var economy = root.AddComponent<EconomyManager>();
            var alice = new PlayerId(1);
            Assert.AreEqual(PlayerActionResult.Accepted, economy.TryQueueRecordingTurnIn(
                new RecordingResult("boss-take", "dive-1", alice, DeepProgressionIds.BossId, 3, 7f)));
            Assert.AreEqual(1, economy.PendingCountFor(alice, TurnInKind.Recording));
            Assert.AreEqual(PlayerActionResult.DuplicateRequest, economy.TryQueueRecordingTurnIn(
                new RecordingResult("boss-take", "dive-1", alice, DeepProgressionIds.BossId, 3, 7f)), "one take, one right");
        }

        private BossRecordingSubject NewBody(string name)
        {
            var body = new GameObject(name);
            created.Add(body);
            return body.AddComponent<BossRecordingSubject>();
        }

        private static RecordingSession Start(IRecordingWindow window, CameraTier tier, out PlayerId player,
            out List<ulong> recorders)
        {
            DiveContext.Bind(new Dive());
            player = new PlayerId(7);
            RecorderViews.Bind(player, new View());
            var tiers = ScriptableObject.CreateInstance<RecordingQualityTable>();
            var session = new RecordingSession(DeepProgressionIds.BossId, tiers.Tiers, window);
            Object.DestroyImmediate(tiers);
            Assert.AreEqual(PlayerActionResult.Accepted, session.TryStart(DiveContext.Source, player, 1, tier));
            recorders = new List<ulong> { player.Value };
            return session;
        }

        private static void Tick(RecordingSession session, List<ulong> recorders, RecordingQualityTable tuning,
            Vector3 boss, float light01, int ticks)
        {
            var buffer = new RaycastHit[8];
            for (var i = 0; i < ticks; i++)
                RecordingSampling.Tick(session, recorders, tuning.Framing, boss, BossRecordingSubject.SubjectRadiusMetres,
                    light01, ~0, null, buffer, 0.02f);
        }

        private sealed class Window : IRecordingWindow
        {
            public bool IsOpen { get; set; }
        }

        private sealed class Dive : IDiveContext
        {
            public bool IsDiveActive => true;
            public string CurrentDiveId => "dive-403";
        }

        private sealed class View : IRecorderView
        {
            public bool IsActive => true;
            public Vector3 EyePosition => Vector3.zero;
            public Vector3 EyeForward => Vector3.forward;
            public float VerticalFieldOfViewDegrees => 60f;
        }
    }
}
