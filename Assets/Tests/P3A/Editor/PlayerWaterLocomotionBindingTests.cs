using DeepDive.Composition;
using DeepDive.Network;
using DeepDive.World;
using NUnit.Framework;
using UnityEngine;

namespace DeepDive.Tests.P3A
{
    public sealed class PlayerWaterLocomotionBindingTests
    {
        [Test]
        public void ManualAnchorRespectsFleetDepthAccess()
        {
            Assert.IsTrue(BoatNavigationClearance.TryResolveAnchorRoute(BoatHullKind.Rowboat, 8f, out _));
            Assert.IsFalse(BoatNavigationClearance.TryResolveAnchorRoute(BoatHullKind.Rowboat, 8.1f, out _));
            Assert.IsTrue(BoatNavigationClearance.TryResolveAnchorRoute(BoatHullKind.Motorboat, 19f, out _));
            Assert.IsFalse(BoatNavigationClearance.TryResolveAnchorRoute(BoatHullKind.Motorboat, 20f, out _));
            Assert.IsTrue(BoatNavigationClearance.TryResolveAnchorRoute(BoatHullKind.ResearchVessel, 20f, out _));
            Assert.IsFalse(BoatNavigationClearance.TryResolveAnchorRoute(BoatHullKind.ResearchVessel, 36f, out _));
            Assert.IsFalse(BoatNavigationClearance.TryResolveAnchorRoute(BoatHullKind.Rowboat, .2f, out _));
        }

        [Test]
        public void ManualAnchorNeedsRealSolidBottomAndIgnoresTriggers()
        {
            var surface = new Vector3(1000f, 1000f, 1000f);
            var bottom = new GameObject("ManualAnchorBottomTest");
            try
            {
                bottom.transform.position = surface - Vector3.up * 4f;
                var collider = bottom.AddComponent<BoxCollider>();
                Physics.SyncTransforms();
                var clearance = new BoatNavigationClearance();
                Assert.IsTrue(clearance.TryFindAnchorBottom(surface, out var point));
                Assert.AreEqual(surface.y - 3.5f, point.y, .001f);
                collider.isTrigger = true;
                Physics.SyncTransforms();
                Assert.IsFalse(clearance.TryFindAnchorBottom(surface, out _));
            }
            finally
            {
                Object.DestroyImmediate(bottom);
                Physics.SyncTransforms();
            }
        }

        [TestCase(BoatHullKind.Rowboat)]
        [TestCase(BoatHullKind.Motorboat)]
        [TestCase(BoatHullKind.ResearchVessel)]
        public void BoatClearanceFitsEachHullInOpenWaterButNotAtRegionEdge(BoatHullKind hull)
        {
            var water = new[] { new WaterBody(-20f, 20f, -20f, 20f, 8f) };
            var region = new DiveRegionBounds(-10f, 10f, -10f, 10f);
            Assert.IsTrue(BoatNavigationClearance.FitsWater(water, region, hull, new Vector3(0f, 8f, 0f), 37f));
            Assert.IsFalse(BoatNavigationClearance.FitsWater(water, region, hull, new Vector3(9.9f, 8f, 0f), 0f));
        }

        [Test]
        public void BoatClearanceAccountsForYawAndFullHullNotOnlyCentre()
        {
            var water = new[] { new WaterBody(-2f, 2f, -8f, 8f, 8f) };
            var region = new DiveRegionBounds(-10f, 10f, -10f, 10f);
            var centre = new Vector3(0f, 8f, 0f);
            Assert.IsTrue(BoatNavigationClearance.FitsWater(water, region, BoatHullKind.Rowboat, centre, 0f));
            Assert.IsFalse(BoatNavigationClearance.FitsWater(water, region, BoatHullKind.Rowboat, centre, 90f));
            Assert.IsFalse(BoatNavigationClearance.FitsWater(water, region, BoatHullKind.ResearchVessel, centre, 0f));
        }

        [Test]
        public void BoatClearanceRejectsWrongHeightMissingWaterAndInvalidNumbers()
        {
            var water = new[] { new WaterBody(-10f, 10f, -10f, 10f, 8f) };
            var region = new DiveRegionBounds(-10f, 10f, -10f, 10f);
            var hull = BoatHullKind.Rowboat;
            Assert.IsFalse(BoatNavigationClearance.FitsWater(water, region, hull, new Vector3(0f, 9f, 0f), 0f));
            Assert.IsFalse(BoatNavigationClearance.FitsWater(null, region, hull, new Vector3(0f, 8f, 0f), 0f));
            Assert.IsFalse(BoatNavigationClearance.FitsWater(water, region, hull, new Vector3(0f, 8f, 0f), float.NaN));
            Assert.IsFalse(BoatNavigationClearance.FitsWater(water, default, hull, new Vector3(0f, 8f, 0f), 0f));
        }

        [Test]
        public void BoatClearanceRejectsGapBetweenWaterBodies()
        {
            var water = new[] {
                new WaterBody(-10f, -.1f, -10f, 10f, 8f),
                new WaterBody(.1f, 10f, -10f, 10f, 8f)
            };
            Assert.IsFalse(BoatNavigationClearance.FitsWater(water, new DiveRegionBounds(-10f, 10f, -10f, 10f),
                BoatHullKind.Rowboat, new Vector3(0f, 8f, 0f), 0f));
        }

        [Test]
        public void BoatClearanceBlocksSolidPierButIgnoresTriggerWater()
        {
            var centre = new Vector3(1000f, 1000f, 1000f);
            var water = new[] { new WaterBody(980f, 1020f, 980f, 1020f, centre.y) };
            var region = new DiveRegionBounds(980f, 1020f, 980f, 1020f);
            var clearance = new BoatNavigationClearance();
            var obstacle = new GameObject("BoatClearanceTestPier");
            try
            {
                obstacle.transform.position = centre + Vector3.right;
                var collider = obstacle.AddComponent<BoxCollider>();
                collider.size = Vector3.one;
                Physics.SyncTransforms();
                Assert.IsFalse(clearance.CanOccupy(water, region, BoatHullKind.Rowboat, centre, 0f));
                collider.isTrigger = true;
                Physics.SyncTransforms();
                Assert.IsTrue(clearance.CanOccupy(water, region, BoatHullKind.Rowboat, centre, 0f));
            }
            finally
            {
                Object.DestroyImmediate(obstacle);
                Physics.SyncTransforms();
            }
        }

        [Test]
        public void BuildProbe_ConvertsCharacterControllerToWorldCapsule()
        {
            var go = new GameObject("P3_WATER_PROBE_TEST");
            try
            {
                go.transform.position = new Vector3(3f, 2f, -4f);
                go.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                go.transform.localScale = new Vector3(2f, 3f, 4f);

                var controller = go.AddComponent<CharacterController>();
                controller.center = new Vector3(0.2f, 0.9f, 0f);
                controller.radius = 0.35f;
                controller.height = 1.8f;

                var probe = PlayerWaterLocomotionBinding.BuildProbe(go.transform, controller);

                AssertVector(go.transform.position, probe.Position);
                AssertVector(go.transform.TransformVector(controller.center), probe.CenterOffsetWorld);
                AssertVector(go.transform.up.normalized, probe.Up);
                Assert.That(probe.Radius, Is.EqualTo(1.4f).Within(0.0001f));
                Assert.That(probe.Height, Is.EqualTo(5.4f).Within(0.0001f));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void BuildProbe_ClampsHeightToCapsuleDiameter()
        {
            var go = new GameObject("P3_WATER_PROBE_SHORT_TEST");
            try
            {
                var controller = go.AddComponent<CharacterController>();
                controller.center = Vector3.up;
                controller.radius = 0.8f;
                controller.height = 1f;

                var probe = PlayerWaterLocomotionBinding.BuildProbe(go.transform, controller);

                Assert.That(probe.Radius, Is.EqualTo(0.8f).Within(0.0001f));
                Assert.That(probe.Height, Is.EqualTo(1.6f).Within(0.0001f));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void BindingRunsBeforeDefaultPlayerFixedUpdate()
        {
            var attributes = typeof(PlayerWaterLocomotionBinding)
                .GetCustomAttributes(typeof(DefaultExecutionOrder), false);

            Assert.That(attributes, Has.Length.EqualTo(1));
            Assert.That(((DefaultExecutionOrder)attributes[0]).order, Is.LessThan(0));
        }

        private static void AssertVector(Vector3 expected, Vector3 actual)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(0.0001f),
                $"expected {expected} but got {actual}");
        }
    }
}
