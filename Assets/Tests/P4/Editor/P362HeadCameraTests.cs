using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Network;
using NUnit.Framework;
using UnityEngine;

namespace DeepDive.P4.Tests
{
    // #362: what the crew sees on the head of a diver who owns the head camera.
    public class P362HeadCameraTests
    {
        private GameObject diver;
        [TearDown] public void Clean() { if (diver != null) Object.DestroyImmediate(diver); }

        private HeadCameraRig Worn(out Transform head)
        {
            diver = Object.Instantiate(Resources.Load<DiverPresentationCatalog>(DiverPresentationCatalog.ResourceName).ThirdPersonRigPrefab);
            diver.transform.SetPositionAndRotation(new Vector3(3f, 8f, -12f), Quaternion.Euler(0f, 70f, 0f));
            head = diver.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head);
            return HeadCameraRig.Wear(head);
        }

        private static Bounds BoundsOf(Component root)
        {
            var parts = root.GetComponentsInChildren<Renderer>(true); var bounds = parts[0].bounds;
            foreach (var part in parts) bounds.Encapsulate(part.bounds);
            return bounds;
        }

        // The head bone is scaled x100 by its source file: the first version was a 10 m box floating 14 m above the diver.
        [Test]
        public void ItIsTheSizeOfAHeadAndSitsOnTheHead()
        {
            var rig = Worn(out var head); var bounds = BoundsOf(rig);
            Assert.That(Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z), Is.InRange(.2f, .5f));
            Assert.That(Vector3.Distance(bounds.center, head.position + Vector3.up * .15f), Is.LessThan(.1f));
        }

        [Test]
        public void TheLensLooksWhereTheFaceLooks()
        {
            var rig = Worn(out var head); var housing = rig.transform.Find("Housing").GetComponent<Renderer>().bounds.center;
            var ahead = housing - head.position; ahead.y = 0f;
            Assert.That(Vector3.Dot(ahead.normalized, diver.transform.forward), Is.GreaterThan(.95f));
        }

        [Test]
        public void ItFollowsATurningHead()
        {
            var rig = Worn(out var head); var housing = rig.transform.Find("Housing");
            var middle = housing.GetComponent<MeshFilter>().sharedMesh.bounds.center; var before = head.InverseTransformPoint(housing.TransformPoint(middle));
            head.rotation = Quaternion.AngleAxis(-55f, diver.transform.right) * head.rotation;
            Assert.That(Vector3.Distance(head.TransformPoint(before), housing.TransformPoint(middle)), Is.LessThan(.001f));
        }

        [Test]
        public void TheLampsAreDarkUntilItRecords()
        {
            var rig = Worn(out _);
            Assert.That(rig.RecLamps.Length, Is.GreaterThanOrEqualTo(2)); Assert.IsTrue(rig.RecLamps.All(l => l != null && !l.enabled));
            rig.ShowRecording(true); Assert.IsTrue(rig.RecLamps.All(l => l.enabled));
            rig.ShowRecording(false); Assert.IsTrue(rig.RecLamps.All(l => !l.enabled));
        }

        [Test]
        public void ItIsCosmeticAndCheapAndEveryMaterialIsThere()
        {
            var prefab = Resources.Load<HeadCameraRig>(HeadCameraRig.Resource);
            Assert.IsEmpty(prefab.GetComponentsInChildren<Collider>(true));
            var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            Assert.That(filters.Sum(f => f.sharedMesh.triangles.Length / 3), Is.LessThan(2000));   // up to four divers wear one
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true)) Assert.IsTrue(r.sharedMaterials.All(m => m != null), r.name);
        }

        [Test]
        public void TheStoreShowsItOnceBesideTheTillWithoutPuttingItInTheBasketFlow()
        {
            diver = new GameObject("shop"); var shop = diver.AddComponent<ServicePointAnchor>();
            shop.Configure(TownServiceCatalog.EquipmentShopId, ServicePointType.EquipmentShop, "equipment-shop", 2.5f, "equipment");
            var store = Object.Instantiate(Resources.Load<GameObject>("CityKit/EquipmentStore"), diver.transform).GetComponent<EquipmentStoreLayout>();
            var binding = EquipmentStoreShopBinding.Bind(shop, store); EquipmentStoreShopBinding.Bind(shop, store);
            var samples = store.GetComponentsInChildren<Transform>(true).Where(t => t.name == EquipmentStoreShopBinding.HeadCameraSampleName).ToArray();
            Assert.AreEqual(1, samples.Length);
            Assert.IsEmpty(samples[0].GetComponentsInChildren<Collider>(true)); Assert.IsEmpty(samples[0].GetComponentsInChildren<ShopShelfAnchor>(true));
            Assert.IsTrue(binding.IsCatalogOnlyItem(HeadCameraEquipment.Id));
            var bounds = BoundsOf(samples[0].GetComponentInChildren<HeadCameraRig>());
            Assert.That(bounds.min.y, Is.EqualTo(1.045f).Within(.02f), "it lies on the counter");
        }
    }
}
