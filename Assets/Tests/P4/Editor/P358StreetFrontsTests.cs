using System.Linq;
using DeepDive.Composition;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;

namespace DeepDive.P4.Tests
{
    // #358: the trade street's frontages (Resources/CityKit/StreetFronts, baked in world coordinates by DeepDive > P4.10 > Build street fronts).
    // It is a look: no collider, no body, no network object, so no walk, route or service range can change; its windows and lanterns follow the
    // shared day through DressingLighting; blade signs hang above head height; and it stands where the layout's own buildings stand.
    public sealed class P358StreetFrontsTests
    {
        private const float G = ContinuousTownLayout.WalkSurfaceY;
        private GameObject fronts;

        [SetUp]
        public void SetUp()
        {
            var prefab = Resources.Load<GameObject>("CityKit/" + TownDressing.FrontsName);
            Assert.NotNull(prefab, "Resources/CityKit/StreetFronts (build it with DeepDive > P4.10 > Build street fronts)");
            fronts = Object.Instantiate(prefab);
        }

        [TearDown]
        public void TearDown() { if (fronts != null) Object.DestroyImmediate(fronts); }

        [Test]
        public void ItIsOnlyALookWithNoColliderBodyOrNetworkObject()
        {
            Assert.IsEmpty(fronts.GetComponentsInChildren<Collider>(true));
            Assert.IsEmpty(fronts.GetComponentsInChildren<Rigidbody>(true));
            Assert.IsNull(fronts.GetComponentInChildren<NetworkObject>(true));
            var scripts = fronts.GetComponentsInChildren<MonoBehaviour>(true).Select(s => s.GetType()).Distinct().ToArray();
            CollectionAssert.IsSubsetOf(scripts, new[] { typeof(DressingLighting), typeof(DepthTestedText) });
        }

        [Test]
        public void EveryBuildingOfTheStreetGetsItsOwnFront()
        {
            foreach (var name in new[] { "EquipmentSideWall", "FishSideWall", "RecordingStall", "VendorStall" })
                Assert.IsNotNull(fronts.transform.Find(name), name);
            // each building reads by name from along the street
            var names = fronts.GetComponentsInChildren<TextMesh>(true).Select(t => t.text).Distinct().ToArray();
            CollectionAssert.IsSupersetOf(names, new[] { "EKIPMAN", "BALIKCI", "KAYIT", "TEKNE" });
        }

        [Test]
        public void WindowsAndLanternsFollowTheSharedDay()
        {
            var lighting = fronts.GetComponent<DressingLighting>();
            Assert.GreaterOrEqual(lighting.Panes.Length, 16, "windows on both stores' street walls and both stalls");
            Assert.AreEqual(4, lighting.Lamps.Length, "one lantern per building front: a budget of four realtime lights");
            lighting.Apply(0f);
            Assert.AreSame(lighting.PaneDay, lighting.Panes[0].sharedMaterial);
            Assert.IsFalse(lighting.Lamps[0].enabled, "no lantern light by day");
            lighting.Apply(1f);
            Assert.AreSame(lighting.PaneNight, lighting.Panes[0].sharedMaterial, "the windows glow warm at night");
            Assert.IsTrue(lighting.Lamps.All(l => l.enabled && l.intensity > 0f));
            lighting.Apply(0f);
            Assert.IsFalse(lighting.Lamps[0].enabled);
        }

        [Test]
        public void BladeSignsHangAboveHeadHeight()
        {
            var blades = fronts.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("BladeSign_")).ToArray();
            Assert.AreEqual(4, blades.Length);
            foreach (var blade in blades)
                foreach (var renderer in blade.GetComponentsInChildren<Renderer>(true))
                    Assert.GreaterOrEqual(renderer.bounds.min.y, G + 2.3f, blade.name + "/" + renderer.name + " must clear a walking player");
        }

        [Test]
        public void ItStandsOnTheTradeStreetAndTheStalls()
        {
            var bounds = fronts.GetComponentsInChildren<Renderer>(true).Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            var street = new Bounds(new Vector3(0f, G + 4f, -27f), new Vector3(30f, 14f, 20f));
            Assert.IsTrue(street.Contains(bounds.min) && street.Contains(bounds.max), "inside the square/street block: " + bounds);
            Assert.Less(bounds.size.y, 12f);
        }

        [Test]
        public void TownDressingPlacesItOnceUnderTheDressing()
        {
            var town = new GameObject("town");
            try
            {
                var dressing = TownDressing.Place(town.transform);
                Assert.IsNotNull(dressing);
                Assert.IsNotNull(dressing.transform.Find(TownDressing.FrontsName), "placed with the village architecture");
                Assert.AreSame(dressing, TownDressing.Place(town.transform), "idempotent");
                Assert.AreEqual(1, dressing.GetComponentsInChildren<Transform>(true).Count(t => t.name == TownDressing.FrontsName));
            }
            finally { Object.DestroyImmediate(town); }
        }
    }
}
