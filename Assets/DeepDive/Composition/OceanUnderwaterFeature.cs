using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeepDive.Composition
{
    // Uses URP 17's own RenderGraph-compatible fullscreen implementation.
    public sealed class OceanUnderwaterFeature : FullScreenPassRendererFeature
    {
        public static bool ShouldRender(CameraType type, float eyeY, float surfaceY)
        {
            // A mirrored camera is physically below the sea but renders the
            // above-water reflection. Do not tint it or run the fullscreen pass.
            return type != CameraType.Reflection &&
                !float.IsNaN(eyeY) && !float.IsInfinity(eyeY) &&
                !float.IsNaN(surfaceY) && !float.IsInfinity(surfaceY) &&
                eyeY <= surfaceY + .4f;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer,ref RenderingData data)
        {
            var ocean=OceanPresentation.Active;
            var camera = data.cameraData.camera;
            if(ocean==null || !ocean.IsReady || camera==null ||
                !ShouldRender(camera.cameraType,camera.transform.position.y,ocean.SurfaceY))return;
            base.AddRenderPasses(renderer,ref data);
        }
    }
}
