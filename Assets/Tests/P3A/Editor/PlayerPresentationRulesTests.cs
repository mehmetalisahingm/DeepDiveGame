using DeepDive.Network;
using NUnit.Framework;
using UnityEngine;

namespace DeepDive.P3A.Tests
{
    public sealed class PlayerPresentationRulesTests
    {
        [Test]
        public void JumpPresentationUsesOnlyGroundContactAndHostVerticalMotion()
        {
            Assert.AreEqual(LandAirPhase.Rising, PlayerPresentationRules.ResolveLandAirPhase(LocomotionMode.Land, false, 2f));
            Assert.AreEqual(LandAirPhase.Falling, PlayerPresentationRules.ResolveLandAirPhase(LocomotionMode.Land, false, -2f));
            Assert.AreEqual(LandAirPhase.Falling, PlayerPresentationRules.ResolveLandAirPhase(LocomotionMode.Land, false, 0f));
            Assert.AreEqual(LandAirPhase.Grounded, PlayerPresentationRules.ResolveLandAirPhase(LocomotionMode.Land, true, -2f));
            Assert.AreEqual(LandAirPhase.Grounded, PlayerPresentationRules.ResolveLandAirPhase(LocomotionMode.Land, false, float.NaN));
            foreach(var mode in new[] { LocomotionMode.Surface, LocomotionMode.Underwater, LocomotionMode.Seated, LocomotionMode.Passive })
                Assert.AreEqual(LandAirPhase.Grounded, PlayerPresentationRules.ResolveLandAirPhase(mode, false, 2f));
        }

        [Test]
        public void OnlyHandHeldRecordingDrivesCameraGripAnimator()
        {
            Assert.IsTrue(PlayerPresentationRules.UsesHandRecordingPose(new PlayerPresentationState(LocomotionMode.Underwater,HeldEquipmentMode.Camera,true),false));
            Assert.IsFalse(PlayerPresentationRules.UsesHandRecordingPose(new PlayerPresentationState(LocomotionMode.Underwater,HeldEquipmentMode.Harpoon,true),true));
            Assert.IsFalse(PlayerPresentationRules.UsesHandRecordingPose(new PlayerPresentationState(LocomotionMode.Underwater,HeldEquipmentMode.Camera,true),true));
            Assert.IsFalse(PlayerPresentationRules.UsesHandRecordingPose(new PlayerPresentationState(LocomotionMode.Underwater,HeldEquipmentMode.Camera,false),false));
        }

        [Test]
        public void HeadCameraRecordingKeepsHarpoonButHandRecordingStillForcesCamera()
        {
            Assert.AreEqual(HeldEquipmentMode.Harpoon, PlayerPresentationRules.ResolveHeldEquipment(
                true, false, HeldEquipmentMode.Harpoon, true, false, true));
            Assert.AreEqual(HeldEquipmentMode.Camera, PlayerPresentationRules.ResolveHeldEquipment(
                true, false, HeldEquipmentMode.Harpoon, true, true, false));
            Assert.IsTrue(PlayerPresentationRules.CanStartRecording(true, true, false, HeldEquipmentMode.Harpoon, true, false, false));
            Assert.IsFalse(PlayerPresentationRules.CanStartRecording(true, false, true, HeldEquipmentMode.Harpoon, true, false, false));
            Assert.IsFalse(PlayerPresentationRules.CanStartRecording(false, true, true, HeldEquipmentMode.Harpoon, true, false, false));
            Assert.IsFalse(PlayerPresentationRules.CanStartRecording(true, true, false, HeldEquipmentMode.Harpoon, true, true, false));
            Assert.IsFalse(PlayerPresentationRules.CanStartRecording(true, true, false, HeldEquipmentMode.Harpoon, true, false, true));
        }

        [Test]
        public void PassiveOverridesSeatedAndEnvironment()
        {
            Assert.That(PlayerPresentationRules.ResolveLocomotion(EnvironmentLocomotion.Underwater, true, true),
                Is.EqualTo(LocomotionMode.Passive));
        }

        [Test]
        public void SeatedOverridesWaterWhenPlayerIsActive()
        {
            Assert.That(PlayerPresentationRules.ResolveLocomotion(EnvironmentLocomotion.Underwater, true, false),
                Is.EqualTo(LocomotionMode.Seated));
        }

        [TestCase(EnvironmentLocomotion.Land, LocomotionMode.Land)]
        [TestCase(EnvironmentLocomotion.Surface, LocomotionMode.Surface)]
        [TestCase(EnvironmentLocomotion.Underwater, LocomotionMode.Underwater)]
        public void ActiveLocomotionMapsEnvironment(EnvironmentLocomotion environment, LocomotionMode expected)
        {
            Assert.That(PlayerPresentationRules.ResolveLocomotion(environment, false, false), Is.EqualTo(expected));
        }

        [Test]
        public void FootstepCadenceUsesGroundTravelAndStopsOnJumpSwimOrSeat()
        {
            float travelled = 0f;
            for (var i = 0; i < 9; i++)
                Assert.IsFalse(FootstepRules.Advance(ref travelled, LocomotionMode.Land, true, false, .08f, 1d));
            Assert.IsTrue(FootstepRules.Advance(ref travelled, LocomotionMode.Land, true, false, .09f, 1d));
            Assert.AreEqual(0f, travelled);
            foreach (var mode in new[] { LocomotionMode.Surface, LocomotionMode.Underwater, LocomotionMode.Seated, LocomotionMode.Passive })
            {
                travelled = .79f;
                Assert.IsFalse(FootstepRules.Advance(ref travelled, mode, true, false, .1f, 1d));
                Assert.AreEqual(0f, travelled);
            }
            travelled = .79f;
            Assert.IsFalse(FootstepRules.Advance(ref travelled, LocomotionMode.Land, false, false, .1f, 1d));
            Assert.AreEqual(0f, travelled);
            Assert.IsFalse(FootstepRules.Advance(ref travelled, LocomotionMode.Land, true, false, 8f, 1d));
            Assert.IsFalse(FootstepRules.Advance(ref travelled, LocomotionMode.Land, true, false, float.NaN, 1d));
        }

        [Test]
        public void FootstepSurfaceNamesOverrideSharedPlaceholderMaterial()
        {
            Assert.AreEqual(FootstepSurface.Wood, FootstepRules.Classify("Dock_Town", "Sand", true));
            Assert.AreEqual(FootstepSurface.Wood, FootstepRules.Classify("HomePlot", "Sand", false));
            Assert.AreEqual(FootstepSurface.Stone, FootstepRules.Classify("MainStreet", "Sand", false));
            Assert.AreEqual(FootstepSurface.Sand, FootstepRules.Classify("Beach_Platform", "", false));
            Assert.AreEqual(FootstepSurface.WetSand, FootstepRules.Classify("Shore_Ramp", "", true));
            Assert.AreEqual(FootstepSurface.Stone, FootstepRules.Classify("Unknown", "", false));
        }

        [Test]
        public void FootstepPulseReplicatesSurfaceAndSequenceTogetherIncludingWrap()
        {
            var first = FootstepRules.NextPulse(0, FootstepSurface.Wood);
            var second = FootstepRules.NextPulse(first, FootstepSurface.Wood);
            Assert.AreNotEqual(first, second);
            Assert.AreEqual(FootstepSurface.Wood, FootstepRules.SurfaceOf(second));
            var wrapped = FootstepRules.NextPulse(uint.MaxValue, FootstepSurface.WetSand);
            Assert.AreEqual(FootstepSurface.WetSand, FootstepRules.SurfaceOf(wrapped));
        }

        [Test]
        public void LandJumpRequiresGroundedActivePlayerAndNeverAllowsDoubleJump()
        {
            Assert.IsTrue(LandJumpRules.CanJump(LocomotionMode.Land, true, false, false, -2f));
            Assert.IsFalse(LandJumpRules.CanJump(LocomotionMode.Land, false, false, false, -2f));
            Assert.IsFalse(LandJumpRules.CanJump(LocomotionMode.Land, true, false, false, 2f));
            Assert.IsFalse(LandJumpRules.CanJump(LocomotionMode.Land, true, true, false, -2f));
            Assert.IsFalse(LandJumpRules.CanJump(LocomotionMode.Land, true, false, true, -2f));
            foreach (var mode in new[] { LocomotionMode.Surface, LocomotionMode.Underwater, LocomotionMode.Seated, LocomotionMode.Passive })
                Assert.IsFalse(LandJumpRules.CanJump(mode, true, false, false, -2f));
        }

        [Test]
        public void LandJumpUsesOneBoundedImpulseAndReturnsToGround()
        {
            const float dt = .02f;
            var velocity = LandJumpRules.StepVelocity(-2f, true, true, .8f, dt);
            Assert.That(velocity, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * .8f)).Within(.001f));
            var y = velocity * dt;
            var peak = y;
            for (var i = 0; i < 100 && y > 0f; i++)
            {
                velocity = LandJumpRules.StepVelocity(velocity, false, true, .8f, dt);
                y += velocity * dt;
                peak = Mathf.Max(peak, y);
            }
            Assert.That(peak, Is.InRange(.75f, .9f));
            Assert.LessOrEqual(y, 0f);
            Assert.AreEqual(-2f, LandJumpRules.StepVelocity(velocity, true, false, .8f, dt));
        }

        [Test]
        public void LandJumpRejectsExpiredAndInvalidRequestTimes()
        {
            Assert.IsTrue(LandJumpRules.IsFresh(10d, 10.1d));
            Assert.IsFalse(LandJumpRules.IsFresh(10d, 10.2d));
            Assert.IsFalse(LandJumpRules.IsFresh(10d, 9d));
            Assert.IsFalse(LandJumpRules.IsFresh(-1d, 0d));
            Assert.IsFalse(LandJumpRules.IsFresh(double.NaN, 10d));
        }

        [Test]
        public void SurfaceBlocksUpwardInputButStillAllowsDiveInput()
        {
            var up = PlayerPresentationRules.FilterMoveInput(LocomotionMode.Surface, new Vector3(0f, 1f, 0f));
            var down = PlayerPresentationRules.FilterMoveInput(LocomotionMode.Surface, new Vector3(0f, -1f, 0f));

            Assert.That(up.y, Is.EqualTo(0f));
            Assert.That(down.y, Is.LessThan(0f));
        }

        [Test]
        public void UnderwaterAllowsVerticalInputAndLandDoesNot()
        {
            var underwater = PlayerPresentationRules.FilterMoveInput(LocomotionMode.Underwater, new Vector3(0f, 0.6f, 0f));
            var land = PlayerPresentationRules.FilterMoveInput(LocomotionMode.Land, new Vector3(0f, 0.6f, 0f));

            Assert.That(underwater.y, Is.GreaterThan(0f));
            Assert.That(land.y, Is.EqualTo(0f));
        }

        [Test]
        public void OnlyUnderwaterDrainsOxygen()
        {
            Assert.That(PlayerPresentationRules.DrainsOxygen(LocomotionMode.Underwater), Is.True);
            Assert.That(PlayerPresentationRules.DrainsOxygen(LocomotionMode.Surface), Is.False);
            Assert.That(PlayerPresentationRules.DrainsOxygen(LocomotionMode.Land), Is.False);
        }

        [Test]
        public void RecordingForcesCameraPassiveHidesAndStowIsPreserved()
        {
            Assert.That(PlayerPresentationRules.ResolveHeldEquipment(true, false, HeldEquipmentMode.Harpoon, true),
                Is.EqualTo(HeldEquipmentMode.Camera));
            Assert.That(PlayerPresentationRules.ResolveHeldEquipment(true, true, HeldEquipmentMode.Camera, true),
                Is.EqualTo(HeldEquipmentMode.None));
            Assert.That(PlayerPresentationRules.ResolveHeldEquipment(true, false, HeldEquipmentMode.None, false),
                Is.EqualTo(HeldEquipmentMode.None));
        }

        [Test]
        public void CameraCannotBePresentedUntilOwned()
        {
            Assert.That(PlayerPresentationRules.ResolveHeldEquipment(true, false,
                HeldEquipmentMode.Camera, false, cameraOwned: false), Is.EqualTo(HeldEquipmentMode.None));
            Assert.That(PlayerPresentationRules.ResolveHeldEquipment(true, false,
                HeldEquipmentMode.Harpoon, true, cameraOwned: false), Is.EqualTo(HeldEquipmentMode.None));
            Assert.That(PlayerPresentationRules.ResolveHeldEquipment(true, false,
                HeldEquipmentMode.Camera, false, cameraOwned: true), Is.EqualTo(HeldEquipmentMode.Camera));
        }

        [Test]
        public void HarpoonCannotFireWhileCameraIsHeld()
        {
            Assert.That(PlayerPresentationRules.CanUseHarpoon(true, false, LocomotionMode.Underwater,
                HeldEquipmentMode.Camera), Is.False);
            Assert.That(PlayerPresentationRules.CanUseHarpoon(true, false, LocomotionMode.Underwater,
                HeldEquipmentMode.Harpoon), Is.True);
        }

        [TestCase(LocomotionMode.Land, 0f, "Land_Idle")]
        [TestCase(LocomotionMode.Land, 0.8f, "Land_Walk")]
        [TestCase(LocomotionMode.Surface, 0f, "Water_Tread")]
        [TestCase(LocomotionMode.Surface, 0.8f, "Water_Surface")]
        [TestCase(LocomotionMode.Underwater, 0f, "Water_Underwater")]
        [TestCase(LocomotionMode.Underwater, 0.8f, "Water_Underwater")]
        public void AnimatorStateSeparatesIdleFromMovement(LocomotionMode mode, float speed, string expected)
        {
            Assert.That(PlayerPresentationRules.ResolveAnimatorStateName(mode, speed), Is.EqualTo(expected));
        }

        [Test]
        public void PresentationCatalogLoadsCommittedEquipmentAndToleratesLicensedRigBeingAbsent()
        {
            var catalog = Resources.Load<DiverPresentationCatalog>(DiverPresentationCatalog.ResourceName);

            Assert.That(catalog, Is.Not.Null, "P3.1 presentation catalog must load from Resources.");
            Assert.DoesNotThrow(() => { _ = catalog.ThirdPersonRigPrefab; },
                "A fresh checkout must not expose a broken Unity MissingReference when Mixamo FBX files are absent.");
            Assert.That(catalog.HarpoonPropPrefab, Is.Not.Null, "Merged HarpoonProp prefab reference is missing.");
            Assert.That(catalog.CameraPropPrefab, Is.Not.Null, "Merged CameraProp prefab reference is missing.");
        }

        [Test]
        public void CommittedPresentationAssetsAreInstantiableAndLicensedRigIsValidatedWhenAvailable()
        {
            var catalog = Resources.Load<DiverPresentationCatalog>(DiverPresentationCatalog.ResourceName);
            Assert.That(catalog, Is.Not.Null);

            GameObject rig = null;
            GameObject harpoon = null;
            GameObject camera = null;
            try
            {
                var rigPrefab = catalog.ThirdPersonRigPrefab;
                if (rigPrefab != null)
                    rig = Object.Instantiate(rigPrefab);

                harpoon = Object.Instantiate(catalog.HarpoonPropPrefab);
                camera = Object.Instantiate(catalog.CameraPropPrefab);

                Assert.That(FindDescendant(harpoon.transform, "GripPoint"), Is.Not.Null,
                    "HarpoonProp GripPoint is missing.");
                Assert.That(FindDescendant(camera.transform, "GripPoint"), Is.Not.Null,
                    "CameraProp GripPoint is missing.");

                if (rig == null) return; // Expected on CI/public checkout: Mixamo source FBX is intentionally omitted.

                Assert.That(rig.GetComponentInChildren<Animator>(true), Is.Not.Null,
                    "DiverCharacter must contain a usable Animator when the licensed source is installed.");
                Assert.That(rig.GetComponentsInChildren<Renderer>(true).Length, Is.GreaterThan(0),
                    "DiverCharacter must contain renderable human geometry when the licensed source is installed.");
                Assert.That(FindDescendant(rig.transform, "Socket_RightHand_Equipment"), Is.Not.Null,
                    "DiverCharacter right-hand equipment socket is missing.");
            }
            finally
            {
                if (rig != null) Object.DestroyImmediate(rig);
                if (harpoon != null) Object.DestroyImmediate(harpoon);
                if (camera != null) Object.DestroyImmediate(camera);
            }
        }

        private static Transform FindDescendant(Transform root, string name)
        {
            if (root == null) return null;
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == name) return child;
            return null;
        }
    }
}
