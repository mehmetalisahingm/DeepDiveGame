using DeepDive.Composition;
using NUnit.Framework;
using UnityEngine;

namespace DeepDive.P4.Tests
{
    public sealed class P410VillageArtTests
    {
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
