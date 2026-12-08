using DeepDive.Composition;
using NUnit.Framework;
using UnityEngine;

namespace DeepDive.P4.Tests
{
    public sealed class P410VillageArtTests
    {
        [Test]
        public void HomeDoorBlocksWhenClosedAndStaysOpenForTheWholeCrossing()
        {
            var house = Object.Instantiate(Resources.Load<GameObject>(HomeDressing.Resource));
            var rig = new GameObject("HomeTestRig");
            try
            {
                var entrance = HomeEntrance.Install(rig.transform, house.transform, ContinuousTownLayout.HomeRig.DoorLocal);
                Assert.IsNotNull(entrance);
                Assert.AreEqual(4, entrance.GetComponentsInChildren<BoxCollider>().Length, "two wings, lintel and doorway slab");
                entrance.Advance(false, .01f);
                Assert.IsFalse(entrance.PassageOpen);
                Assert.IsTrue(HomeEntrance.IsInApproach(new Vector3(-1.2f, 0f, 3f)), "outside arrival");
                Assert.IsTrue(HomeEntrance.IsInApproach(new Vector3(1.2f, 0f, -3f)), "inside departure");
                Assert.IsFalse(HomeEntrance.IsInApproach(new Vector3(4.2f, 0f, 0f)), "waiting behind a side wall");
                entrance.Advance(true, .2f);
                Assert.IsTrue(entrance.PassageOpen);
                Assert.That(entrance.OpenAmount, Is.InRange(.05f, .95f));
                entrance.Advance(true, .3f);
                Assert.AreEqual(1f, entrance.OpenAmount);
                entrance.Advance(false, .9f);
                Assert.AreEqual(1f, entrance.OpenAmount, "hold after the last diver enters");
                entrance.Advance(false, .55f);
                Assert.IsTrue(entrance.PassageOpen, "closing swing cannot catch a player");
                entrance.Advance(true, .65f);
                Assert.AreEqual(1f, entrance.OpenAmount, "another diver reopens the door");
                entrance.Advance(false, 2.1f);
                Assert.AreEqual(0f, entrance.OpenAmount);
                Assert.IsFalse(entrance.PassageOpen);
            }
            finally
            {
                Object.DestroyImmediate(rig);
                Object.DestroyImmediate(house);
            }
        }

        [Test]
        public void MarketCanopiesClearPlayersAndStayAboveTheirServicePoints()
        {
            var prefab = Resources.Load<GameObject>("CityKit/" + TownDressing.ArchitectureName);
            Assert.IsNotNull(prefab);
            var village = Object.Instantiate(prefab);
            try
            {
                Assert.IsEmpty(village.GetComponentsInChildren<Collider>(true));
                var names = new[] { "FishMarketAwning", "MediaAwning", "BoatVendorAwning" };
                for (var index = 0; index < names.Length; index++)
                {
                    var canopy = village.transform.Find(names[index]);
                    Assert.IsNotNull(canopy, names[index]);
                    var counter = ContinuousTownLayout.StorefrontPositions[index + 1];
                    Assert.AreEqual(counter.x, canopy.position.x, .001f);
                    Assert.That(canopy.position.z, Is.InRange(counter.z, counter.z + 1f));
                    var renderers = canopy.GetComponentsInChildren<Renderer>();
                    Assert.IsNotEmpty(renderers);
                    foreach (var renderer in renderers)
                        Assert.Greater(renderer.bounds.min.y, counter.y + 2.1f, renderer.name);
                }
            }
            finally { Object.DestroyImmediate(village); }
        }

        [Test]
        public void TheKilimHasItsArtTextureAndStaysBelowFootClearance()
        {
            var prefab = Resources.Load<GameObject>(HomeDressing.Resource);
            Assert.IsNotNull(prefab);
            var house = Object.Instantiate(prefab);
            try
            {
                var rug = house.transform.Find("Interior/Rugs/WovenKilim");
                Assert.IsNotNull(rug);
                var renderer = rug.GetComponent<MeshRenderer>();
                Assert.IsNotNull(renderer);
                var texture = renderer.sharedMaterial.GetTexture("_BaseMap");
                Assert.IsNotNull(texture);
                Assert.AreEqual("CoastalKilim", texture.name);
                Assert.That(renderer.bounds.max.y, Is.InRange(0f, .12f));
            }
            finally { Object.DestroyImmediate(house); }
        }
    }
}
