using System.Linq;
using DeepDive.Composition;
using NUnit.Framework;
using UnityEngine;

namespace DeepDive.P4.Tests
{
    // #354 (option A): the town line is made of the pieces that already exist, stays inside Mehmet's 130-150 m target from
    // the house door past the store to the pier, keeps every service and short way as it is, and no town dressing prop
    // stands in it (on the props' drawn bounds, the way P4TownDressingTests measures them).
    public sealed class P354TownLineTests
    {
        private const float G = ContinuousTownLayout.WalkSurfaceY;
        private static Vector3[] Out => ContinuousTownLayout.PedestrianLine.Outbound;
        private static Vector3[] Home => ContinuousTownLayout.PedestrianLine.Return;

        [Test]
        public void TheLineJoinsTheExistingPiecesWithoutNewServicePoints()
        {
            Assert.AreEqual(ContinuousTownLayout.HomeRig.Door, Out[0], "starts at the house door");
            Assert.AreEqual(ContinuousTownLayout.HomeRig.Door, Home[Home.Length - 1], "ends at the house door");
            Assert.AreEqual(Out[Out.Length - 1], Home[0], "home starts where out ends, on the pier");
            Assert.Greater(ContinuousTownLayout.PedestrianLine.StoreIndex, 0, "passes the equipment store door");
            Assert.Greater(ContinuousTownLayout.PedestrianLine.TerraceIndex, ContinuousTownLayout.PedestrianLine.StoreIndex, "then the west terrace");
            bool InLane(Vector3 p, float minZ, float maxZ) => p.x > ContinuousTownLayout.EastCourt.WestX && p.x < ContinuousTownLayout.EastCourt.CourtMinX && p.z > minZ && p.z < maxZ;
            Assert.IsTrue(Out.Any(p => InLane(p, ContinuousTownLayout.EastCourt.LaneSouthMinZ, ContinuousTownLayout.EastCourt.LaneSouthMaxZ)), "out by the south lane");
            // Since #357's fish shop covers the north lane's mouth on the square, the line goes in and out by the south lane.
            Assert.GreaterOrEqual(Out.Count(p => InLane(p, ContinuousTownLayout.EastCourt.LaneSouthMinZ, ContinuousTownLayout.EastCourt.LaneSouthMaxZ)), 4, "into the court and back out by the south lane");
            Assert.IsTrue(Out.Any(p => p.x > ContinuousTownLayout.EastCourt.CourtMinX), "goes into the east court");
            Assert.IsTrue(Out.Contains(WestShoreWalk.RampTop), "climbs the west walk");
            Assert.IsTrue(Home.Contains(ContinuousTownLayout.StorefrontPositions[1] + Vector3.forward * 1.7f), "home past the fish buyer");
            Assert.IsTrue(Home.Contains(ContinuousTownLayout.FishShopDoorOutside) && Home.Contains(ContinuousTownLayout.FishShopDoorInside), "through the fish shop door");
            Assert.IsTrue(Home.Contains(ContinuousTownLayout.StorefrontPositions[2] + Vector3.forward * 1.7f), "and the recording buyer");
        }

        [Test]
        public void HouseToStoreToPierIsWithinTheTarget()
        {
            var length = ContinuousTownLayout.PedestrianLine.Length(Out);
            Assert.That(length, Is.InRange(130f, 150f), "house door -> store -> pier (m)");
            Assert.Less(ContinuousTownLayout.PedestrianLine.Length(Home), length, "home is the short way");
        }

        [Test]
        public void NoDressingPropStandsInTheLine()
        {
            var prefab = Resources.Load<GameObject>(TownDressing.Resource);
            Assert.IsNotNull(prefab);
            var dressing = Object.Instantiate(prefab);
            try
            {
                foreach (Transform prop in dressing.transform.Find("Props"))
                {
                    var renderers = prop.GetComponentsInChildren<Renderer>().Where(r => r.bounds.min.y < G + 1.9f && r.bounds.max.y > G + 0.1f).ToArray();
                    if (renderers.Length == 0) continue;
                    var bounds = renderers[0].bounds;
                    foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                    foreach (var (name, line) in new[] { ("out", Out), ("home", Home) })
                        Assert.GreaterOrEqual(Distance(bounds, line), 0.6f, $"{prop.name} stands in the {name} line");
                }
            }
            finally { Object.DestroyImmediate(dressing); }
        }

        [Test]
        public void TheLandmarksAndTheNewLampsAreThere()
        {
            var dressing = Object.Instantiate(Resources.Load<GameObject>(TownDressing.Resource));
            try
            {
                var props = dressing.transform.Find("Props");
                foreach (var name in new[] { "LandmarkEastCourt", "LampSouthLane", "LampWestLanding" })
                    Assert.IsNotNull(props.Find(name), name);
                var mast = props.Find("LandmarkEastCourt");
                Assert.Greater(mast.GetComponentsInChildren<Renderer>().Max(r => r.bounds.max.y), G + 6f, "tall enough to stand out over the court");
                Assert.IsTrue(dressing.GetComponent<DressingLighting>().Lamps.Any(l => l.transform.IsChildOf(mast)), "lit at night");
            }
            finally { Object.DestroyImmediate(dressing); }
            // The west beacon stands outside the walk's rail, off the line.
            Assert.Less(WestShoreWalk.BeaconBase.x, WestShoreWalk.WalkMinX - 0.5f);
            Assert.Greater(Out.Min(p => Vector2.Distance(new Vector2(p.x, p.z), new Vector2(WestShoreWalk.BeaconBase.x, WestShoreWalk.BeaconBase.z))), 2.5f);
        }

        private static float Distance(Bounds b, Vector3[] line)
        {
            var best = float.MaxValue;
            for (var i = 0; i + 1 < line.Length; i++)
                for (var t = 0f; t <= 1.0001f; t += 0.01f)
                {
                    var p = Vector3.Lerp(line[i], line[i + 1], t);
                    var dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x);
                    var dz = Mathf.Max(b.min.z - p.z, 0f, p.z - b.max.z);
                    best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dz * dz));
                }
            return best;
        }
    }
}
