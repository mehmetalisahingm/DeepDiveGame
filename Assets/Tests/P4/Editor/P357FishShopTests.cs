using System.Linq;
using DeepDive.Composition;
using DeepDive.Network;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;

namespace DeepDive.P4.Tests
{
    // #357: the fish shop prefab alone (Resources/CityKit/FishShop). Same street measures as the equipment store: a 2.6 m door four players pass
    // abreast, a step-free threshold, room for four to wait without blocking the counter or the door, a real controller walking street -> counter ->
    // street, and a modest budget. The sale itself is the existing FishBuyer service; nothing in the prefab sells.
    public sealed class P357FishShopTests
    {
        private const string PrefabResource = "CityKit/FishShop";
        private GameObject shop;

        [SetUp]
        public void SetUp()
        {
            var prefab = Resources.Load<GameObject>(PrefabResource);
            Assert.NotNull(prefab, "Resources/" + PrefabResource + " (build it with DeepDive > P4.10 > Build fish shop prefab)");
            shop = Object.Instantiate(prefab);
            shop.transform.position = Vector3.zero;
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown() { if (shop != null) Object.DestroyImmediate(shop); }

        private ServiceBuildingLayout Layout() => shop.GetComponent<ServiceBuildingLayout>();

        private static bool Free(Vector3 foot, float radius, float height)
        {
            var bottom = foot + Vector3.up * (radius + 0.02f);
            var top = foot + Vector3.up * (height - radius);
            return !Physics.CheckCapsule(bottom, top, radius, ~0, QueryTriggerInteraction.Ignore);
        }

        [Test]
        public void ItIsAnIsolatedPrefabWithNoNetworkOrServicePart()
        {
            Assert.IsNull(shop.GetComponentInChildren<NetworkObject>(true));
            Assert.IsNull(shop.GetComponentInChildren<ServicePointAnchor>(true), "the service point is the existing one in the scene");
            Assert.IsEmpty(shop.GetComponentsInChildren<Rigidbody>(true));
            var scripts = shop.GetComponentsInChildren<MonoBehaviour>(true).Select(s => s.GetType()).Distinct().ToArray();
            CollectionAssert.IsSubsetOf(scripts, new[] { typeof(ServiceBuildingLayout), typeof(DressingLighting), typeof(DepthTestedText) }, "data, lighting and readable signs only");
        }

        [Test]
        public void EveryAnchorIsSetAndTheClerkStandsBehindTheCounter()
        {
            var layout = Layout();
            Assert.IsNotNull(layout.Entrance); Assert.IsNotNull(layout.Threshold); Assert.IsNotNull(layout.CustomerPoint);
            Assert.IsNotNull(layout.ShopkeeperPoint); Assert.IsNotNull(layout.ExitPoint);
            Assert.AreEqual(4, layout.Waiting.Length, "a waiting spot for each of four players");
            Assert.AreEqual(1.7f, Vector3.Distance(layout.CustomerPoint.position, layout.ShopkeeperPoint.position), 0.01f, "customer = clerk + 1.7 m, like every town service");
            var counter = shop.transform.Find("Collision/Counter").GetComponent<BoxCollider>();
            Assert.Less(layout.CustomerPoint.position.z, counter.bounds.min.z, "customer in front of the counter");
            Assert.Greater(layout.ShopkeeperPoint.position.z, counter.bounds.max.z, "clerk behind it");
            Assert.IsTrue(Free(layout.CustomerPoint.position, 0.3f, 1.8f), "the customer point is free");
            Assert.IsTrue(Free(layout.ShopkeeperPoint.position, 0.3f, 1.8f), "the clerk's place is free");
        }

        [Test]
        public void TheDoorIsWideEnoughForFourAbreastAndTheThresholdIsFlush()
        {
            var layout = Layout();
            Assert.GreaterOrEqual(layout.OpeningWidth, 2.6f);
            Assert.GreaterOrEqual(layout.OpeningHeight, 2.4f);
            var z = layout.Threshold.position.z;
            foreach (var x in new[] { -0.9f, -0.3f, 0.3f, 0.9f }) Assert.IsTrue(Free(new Vector3(x, 0f, z), 0.3f, 1.8f), "x=" + x);
            Assert.IsFalse(Free(new Vector3(layout.OpeningWidth * 0.5f + 0.3f, 0f, z), 0.3f, 1.8f), "the wall stands right next to the opening");
            Assert.IsTrue(Physics.Raycast(new Vector3(0f, 1f, z), Vector3.down, out var doorway, 3f, ~0, QueryTriggerInteraction.Ignore));
            Assert.LessOrEqual(Mathf.Abs(doorway.point.y), 0.01f, "no step at the door");
            Assert.IsTrue(Physics.Raycast(new Vector3(0f, 1f, 4f), Vector3.down, out var inside, 3f, ~0, QueryTriggerInteraction.Ignore));
            Assert.LessOrEqual(Mathf.Abs(inside.point.y), 0.01f, "one floor level from door to counter");
        }

        [Test]
        public void FourPlayersWaitWithoutBlockingTheCounterOrTheDoor()
        {
            var layout = Layout();
            var spots = layout.Waiting.Select(w => w.position).Concat(new[] { layout.CustomerPoint.position }).ToArray();
            foreach (var spot in spots) Assert.IsTrue(Free(spot, 0.35f, 1.8f), "free: " + spot);
            for (var i = 0; i < spots.Length; i++)
                for (var j = i + 1; j < spots.Length; j++)
                    Assert.GreaterOrEqual(Vector2.Distance(new Vector2(spots[i].x, spots[i].z), new Vector2(spots[j].x, spots[j].z)), 0.9f, "two bodies never share a spot");
            // The door line (x within the opening, z up to 1.2 m inside) stays clear of every waiting spot
            foreach (var w in layout.Waiting) Assert.IsFalse(Mathf.Abs(w.position.x) < 0.9f && w.position.z < 1.6f, "a waiting spot blocks the door: " + w.position);
            // A 1.8 m wide passage runs between the two ice displays from the door to the counter
            Assert.IsFalse(Physics.CheckBox(new Vector3(0f, 1f, 3.2f), new Vector3(0.9f, 0.8f, 1.6f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore), "a 1.8 m passage door -> counter");
        }

        [Test]
        public void ARealCharacterControllerWalksFromTheStreetToTheCounterAndOut()
        {
            var layout = Layout();
            var street = GameObject.CreatePrimitive(PrimitiveType.Cube);
            street.name = "TestStreet";
            street.transform.position = new Vector3(0f, -0.1f, -8f);
            street.transform.localScale = new Vector3(30f, 0.2f, 15.4f);
            var player = new GameObject("walker");
            try
            {
                var controller = player.AddComponent<CharacterController>();
                controller.radius = 0.3f; controller.height = 1.8f; controller.center = new Vector3(0f, 0.9f, 0f); controller.stepOffset = 0.3f; controller.slopeLimit = 45f;
                player.transform.position = new Vector3(0.4f, 0.02f, -3f);
                Physics.SyncTransforms();
                bool WalkTo(Vector3 target)
                {
                    for (var i = 0; i < 600; i++)
                    {
                        var flat = new Vector3(target.x - player.transform.position.x, 0f, target.z - player.transform.position.z);
                        if (flat.magnitude < 0.15f) return true;
                        controller.Move(flat.normalized * Mathf.Min(0.1f, flat.magnitude) + Vector3.down * 0.02f);
                    }
                    return false;
                }
                Assert.IsTrue(WalkTo(new Vector3(0f, 0f, -0.9f)), "to the door; at " + player.transform.position);
                Assert.IsTrue(WalkTo(new Vector3(0f, 0f, 1.5f)), "through the door; at " + player.transform.position);
                Assert.IsTrue(WalkTo(layout.Waiting[0].position), "to a waiting spot; at " + player.transform.position);
                Assert.IsTrue(WalkTo(layout.CustomerPoint.position), "to the counter; at " + player.transform.position);
                Assert.IsTrue(WalkTo(new Vector3(2.0f, 0f, 3.2f)), "beside the east display; at " + player.transform.position);
                Assert.IsTrue(WalkTo(new Vector3(0f, 0f, 1.5f)), "to the door side; at " + player.transform.position);
                Assert.IsTrue(WalkTo(layout.ExitPoint.position), "out to the street; at " + player.transform.position);
                Assert.LessOrEqual(Mathf.Abs(player.transform.position.y), 0.12f, "the whole walk stayed on one level");
            }
            finally { Object.DestroyImmediate(player); Object.DestroyImmediate(street); }
        }

        [Test]
        public void ItIsDressedWithinABudgetAndLightsUpAtNight()
        {
            var renderers = shop.GetComponentsInChildren<Renderer>(true);
            var triangles = shop.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).Sum(f => f.sharedMesh.triangles.Length / 3)
                            + shop.GetComponentsInChildren<SkinnedMeshRenderer>(true).Sum(r => r.sharedMesh != null ? r.sharedMesh.triangles.Length / 3 : 0);
            var lights = shop.GetComponentsInChildren<Light>(true);
            TestContext.Out.WriteLine($"P357_FISH_SHOP_BUDGET renderers={renderers.Length} triangles={triangles} lights={lights.Length}");
            Assert.Greater(renderers.Length, 60, "counter, scale, two ice displays with fish, nets, buckets, board, awning");
            Assert.Less(renderers.Length, 420);
            Assert.Less(triangles, 200000);
            Assert.LessOrEqual(lights.Length, 3);
            Assert.IsTrue(lights.All(l => l.shadows == LightShadows.None));
            Assert.GreaterOrEqual(shop.GetComponentsInChildren<Transform>(true).Count(t => t.name.EndsWith("_OnIce")), 10, "the day's fish on both ice displays");
            var l = shop.GetComponent<DressingLighting>();
            l.Apply(1f);
            Assert.IsTrue(l.Lamps.All(x => x.enabled && x.intensity > 0f), "pendants on at night");
            Assert.IsTrue(l.Panes.All(p => p.sharedMaterial == l.PaneNight), "windows glow warm at night");
            l.Apply(0f);
            Assert.IsTrue(l.Lamps.All(x => !x.enabled), "and off by day");
            Assert.AreEqual("BALIKCI", shop.transform.Find("Shell/SignText").GetComponent<TextMesh>().text);
        }
    }
}
