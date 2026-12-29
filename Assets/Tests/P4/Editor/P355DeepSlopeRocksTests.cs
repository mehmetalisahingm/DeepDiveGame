using System.Linq;
using DeepDive.Composition;
using DeepDive.World;
using NUnit.Framework;
using UnityEngine;

namespace DeepDive.P4.Tests
{
    // #355: the deep slope's rock scatter keeps off the boss trail, arena, traces, deep fish homes and walls, and every
    // rock rests on the bed (neither floating nor swallowed) without a collider.
    public sealed class P355DeepSlopeRocksTests
    {
        [Test]
        public void EveryRockKeepsItsClearance()
        {
            var failures = new System.Collections.Generic.List<string>();
            for (var i = 0; i < DeepSlopeRocks.Placements.Length; i++)
            {
                var clearance = DeepSlopeRocks.Clearance(i, out var nearest);
                if (clearance < 0f) failures.Add($"rock {i} at ({DeepSlopeRocks.Placements[i].X}, {DeepSlopeRocks.Placements[i].Z}) {-clearance:0.00} m too close to {nearest}");
            }
            Assert.IsEmpty(failures, string.Join("; ", failures));
        }

        [Test]
        public void TheRocksDressTheDeepSlopeAndItsBasin()
        {
            Assert.GreaterOrEqual(DeepSlopeRocks.Placements.Length, 12);
            Assert.IsTrue(DeepSlopeRocks.Placements.All(p => p.Z >= 36f), "only the deep habitat, past the reef's deep edge");
            Assert.IsTrue(DeepSlopeRocks.Placements.Any(p => p.X < 0f) && DeepSlopeRocks.Placements.Any(p => p.X > 0f), "both flanks");
            Assert.IsTrue(DeepSlopeRocks.Placements.Any(p => p.Z > 56f), "the basin's edges too");
        }

        [Test]
        public void BuiltRocksRestOnTheBedWithoutColliders()
        {
            ContinuousTownScene.With(scene =>
            {
                DeepSlopeRocks.Build(scene);
                var root = scene.GetRootGameObjects().Single(r => r.name == DeepSlopeRocks.RootName);
                Assert.AreEqual(DeepSlopeRocks.Placements.Length, root.transform.childCount, "every rock built");
                Assert.IsEmpty(root.GetComponentsInChildren<Collider>(true), "collider-free");
                for (var i = 0; i < root.transform.childCount; i++)
                {
                    var rock = root.transform.GetChild(i);
                    var renderers = rock.GetComponentsInChildren<Renderer>(true);
                    var bounds = renderers[0].bounds;
                    foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                    Assert.IsTrue(renderers.All(r => r.sharedMaterials.All(m => m != null && m.name == "RK_RockDeep")), rock.name + " keeps the pale shore stone");
                    var bed = SeabedProfile.FloorHeight(bounds.center.x, bounds.center.z);
                    Assert.Less(bounds.min.y, bed + 0.05f, $"{rock.name} floats");
                    Assert.Greater(bounds.max.y, bed + 0.5f, $"{rock.name} is swallowed by the bed");
                }
            });
        }
    }
}
