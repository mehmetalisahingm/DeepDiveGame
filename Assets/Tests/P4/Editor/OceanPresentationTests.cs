using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Network;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeepDive.P4.Tests
{
    public sealed class OceanPresentationTests
    {
        [Test]
        public void UnderwaterPassExcludesMirroredCamerasButKeepsWaterlineAndCapture()
        {
            Assert.IsFalse(OceanUnderwaterFeature.ShouldRender(CameraType.Reflection, 6f, 8f));
            Assert.IsFalse(OceanUnderwaterFeature.ShouldRender(CameraType.Game, 9f, 8f));
            Assert.IsTrue(OceanUnderwaterFeature.ShouldRender(CameraType.Game, 8.3f, 8f));
            Assert.IsTrue(OceanUnderwaterFeature.ShouldRender(CameraType.Game, 5f, 8f));
            Assert.IsTrue(OceanUnderwaterFeature.ShouldRender(CameraType.SceneView, 5f, 8f));
            Assert.IsFalse(OceanUnderwaterFeature.ShouldRender(CameraType.Game, float.NaN, 8f));
        }

        [Test]
        public void WaterContactIsBoundedAndDoesNotTreatSeatingOrTeleportAsSplash()
        {
            Assert.IsTrue(OceanVisualMath.TryWaterContact(LocomotionMode.Land, LocomotionMode.Surface, .4f, 1f, out var entering));
            Assert.IsTrue(entering);
            Assert.IsTrue(OceanVisualMath.TryWaterContact(LocomotionMode.Underwater, LocomotionMode.Land, .5f, 1f, out entering));
            Assert.IsFalse(entering);
            Assert.IsFalse(OceanVisualMath.TryWaterContact(LocomotionMode.Surface, LocomotionMode.Underwater, .3f, 1f, out _));
            Assert.IsFalse(OceanVisualMath.TryWaterContact(LocomotionMode.Seated, LocomotionMode.Surface, .3f, 1f, out _));
            Assert.IsFalse(OceanVisualMath.TryWaterContact(LocomotionMode.Land, LocomotionMode.Surface, 3f, 1f, out _));
            Assert.IsFalse(OceanVisualMath.TryWaterContact(LocomotionMode.Land, LocomotionMode.Surface, .2f, .2f, out _));
        }

        [Test]
        public void UnderwaterAudioFollowsRealFootprintAndSmoothDepthAndWindBoundsParticles()
        {
            Assert.AreEqual(0f, OceanVisualMath.UnderwaterAudioMix(7f, 8f, false));
            Assert.AreEqual(0f, OceanVisualMath.UnderwaterAudioMix(8.2f, 8f, true));
            Assert.That(OceanVisualMath.UnderwaterAudioMix(8f, 8f, true), Is.InRange(.001f, .99f));
            Assert.AreEqual(1f, OceanVisualMath.UnderwaterAudioMix(7f, 8f, true));
            Assert.AreEqual(0f, OceanVisualMath.UnderwaterAudioMix(float.NaN, 8f, true));
            Assert.AreEqual(8, OceanVisualMath.ContactParticleCount(-1f));
            Assert.AreEqual(16, OceanVisualMath.ContactParticleCount(2f));
        }

        [Test]
        public void AtmosphereBlendChangesContinuouslyAcrossWaterline()
        {
            Assert.AreEqual(0f, OceanVisualMath.AtmosphereWaterBlend(8.1f, 8f));
            Assert.AreEqual(0f, OceanVisualMath.AtmosphereWaterBlend(8f, 8f));
            Assert.AreEqual(1f, OceanVisualMath.AtmosphereWaterBlend(7.5f, 8f));
            Assert.AreEqual(0f, OceanVisualMath.AtmosphereWaterBlend(float.NaN, 8f));
            var prior = 0f;
            for (var i = 0; i <= 50; i++)
            {
                var value = OceanVisualMath.AtmosphereWaterBlend(8f - i * .01f, 8f);
                Assert.That(value, Is.GreaterThanOrEqualTo(prior));
                Assert.That(value - prior, Is.LessThan(.05f));
                prior = value;
            }
        }

        [Test]
        public void AtmosphereDepthAttenuationKeepsShallowsReadableAndDeepAmbientBounded()
        {
            Assert.AreEqual(1f, OceanVisualMath.AtmosphereAmbientScale(-2f));
            Assert.AreEqual(1f, OceanVisualMath.AtmosphereAmbientScale(0f));
            Assert.That(OceanVisualMath.AtmosphereAmbientScale(6f), Is.GreaterThan(.9f));
            Assert.That(OceanVisualMath.AtmosphereAmbientScale(12f), Is.InRange(.8f, .85f));
            Assert.That(OceanVisualMath.AtmosphereAmbientScale(80f), Is.EqualTo(.65f).Within(.0001f));
            Assert.AreEqual(1f, OceanVisualMath.AtmosphereAmbientScale(float.PositiveInfinity));
        }

        [Test]
        public void BoatWakeUsesHullSizeAndActualHostVelocity()
        {
            Assert.IsTrue(OceanVisualMath.TryBoatWake(BoatHullKind.Rowboat, BoatTripPhase.Outbound, Vector3.forward, out var small));
            Assert.IsTrue(OceanVisualMath.TryBoatWake(BoatHullKind.ResearchVessel, BoatTripPhase.Inbound, -Vector3.forward * 4f, out var large));
            Assert.Greater(large.x, small.x);
            Assert.Greater(large.y, small.y);
            Assert.Greater(large.z, small.z);
            Assert.LessOrEqual(large.z, 1f);
        }

        [Test]
        public void BoatWakeStopsAtRestAnchorDockAndInvalidVelocity()
        {
            Assert.IsFalse(OceanVisualMath.TryBoatWake(BoatHullKind.Rowboat, BoatTripPhase.Outbound, Vector3.zero, out _));
            Assert.IsFalse(OceanVisualMath.TryBoatWake(BoatHullKind.Rowboat, BoatTripPhase.Docked, Vector3.forward, out _));
            Assert.IsFalse(OceanVisualMath.TryBoatWake(BoatHullKind.Rowboat, BoatTripPhase.Anchored, Vector3.forward, out _));
            Assert.IsFalse(OceanVisualMath.TryBoatWake(BoatHullKind.Rowboat, BoatTripPhase.Inbound, new Vector3(float.NaN, 0f, 0f), out _));
        }

        [Test]
        public void WavesStayFiniteAndBoundedAcrossCoastAndOpenWater()
        {
            for(var wind=0;wind<=1;wind++)for(var time=0;time<120;time++)for(var z=-16;z<90;z+=3)
            {
                var h=OceanVisualMath.WaveHeight(new Vector2(z*.31f,z),time*.37f,wind);
                Assert.That(h,Is.InRange(-.1701f,.1701f));Assert.That(float.IsNaN(h),Is.False);
            }
        }
        [Test]
        public void WaveAnimationChangesWithTimeAndWindButHasNoRandomAuthority()
        {
            var p=new Vector2(4,28);var h=OceanVisualMath.WaveHeight(p,3,1);
            Assert.That(OceanVisualMath.WaveHeight(p,3,1),Is.EqualTo(h));
            Assert.That(Mathf.Abs(OceanVisualMath.WaveHeight(p,4,1)-h),Is.GreaterThan(.001f));
            Assert.That(Mathf.Abs(OceanVisualMath.WaveHeight(p,3,0)),Is.LessThan(Mathf.Abs(h)));
        }
        [Test]
        public void AdaptiveGridCoversTheHorizonWithoutExceeding16BitIndices()
        {
            var mesh=OceanVisualMath.BuildSurface();
            try
            {
                Assert.That(mesh.vertexCount,Is.LessThan(65535));
                Assert.That(mesh.bounds.size.x,Is.GreaterThan(2500));Assert.That(mesh.bounds.size.y,Is.GreaterThan(.34f));
                Assert.That(mesh.triangles.Max(),Is.LessThan(mesh.vertexCount));
                Assert.That(mesh.normals.All(n=>n.y>.99f),Is.True);
            }finally{Object.DestroyImmediate(mesh);}
        }
        [Test]
        public void OceanResourcesAndDepthColorPassAreActuallyBoundToTheShippingRenderer()
        {
            foreach(var name in new[]{"OceanSurface","OceanSky","OceanUnderwater","OceanParticles","OceanSeabed"})
            {var material=Resources.Load<Material>(name);Assert.That(material,Is.Not.Null,name);Assert.That(material.shader.isSupported,Is.True,name);}
            var pipeline=AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/P0RenderPipeline.asset");
            Assert.That(pipeline.supportsCameraDepthTexture,Is.True);Assert.That(pipeline.supportsCameraOpaqueTexture,Is.True);
            var renderer=AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/P0Renderer.asset");
            var feature=renderer.rendererFeatures.OfType<OceanUnderwaterFeature>().Single();
            Assert.That(feature.isActive,Is.True);Assert.That(feature.passMaterial,Is.EqualTo(Resources.Load<Material>("OceanUnderwater")));
        }
        [TestCase(LocomotionMode.Land)]
        [TestCase(LocomotionMode.Seated)]
        [TestCase(LocomotionMode.Passive)]
        public void SurfaceEyeNeverLiftsDrySeatedOrPassivePlayers(LocomotionMode mode)
        {Assert.That(SurfaceCameraRules.Lift(mode,8,8),Is.Zero);}
        [Test]
        public void EyesRiseContinuouslyThroughTheRealLineAndReturnToNormalAtDepth()
        {
            Assert.That(SurfaceCameraRules.Lift(LocomotionMode.Underwater,7.5f,8),Is.Zero);
            var lower=SurfaceCameraRules.Lift(LocomotionMode.Underwater,7.8f,8);
            var surface=SurfaceCameraRules.Lift(LocomotionMode.Surface,8,8);
            Assert.That(lower,Is.GreaterThan(0).And.LessThan(surface));
            Assert.That(6.2f+1.55f+surface,Is.GreaterThan(8));
            Assert.That(SurfaceCameraRules.Lift(LocomotionMode.Surface,8,float.NaN),Is.Zero);
        }
        [Test]
        public void WadingUpTheRampReturnsToTheDryEyeWithoutA35CmStep()
        {
            var prior=SurfaceCameraRules.Lift(LocomotionMode.Surface,8,8);
            for(var top=8.01f;top<9.85f;top+=.01f)
            {
                var lift=SurfaceCameraRules.Lift(top<9.8f?LocomotionMode.Surface:LocomotionMode.Land,top,8);
                Assert.That(Mathf.Abs(lift-prior),Is.LessThan(.02f));prior=lift;
            }
            Assert.That(prior,Is.Zero);
        }
    }
}
