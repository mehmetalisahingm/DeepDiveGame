using UnityEngine;
using DeepDive.Core.Contracts;
using DeepDive.Network;

namespace DeepDive.Composition
{
    // Shared by the optical camera boundary and the GPU surface. Never used by movement.
    public static class OceanVisualMath
    {
        public static float WaveHeight(Vector2 point,float time,float wind)
        {
            var shore=Mathf.SmoothStep(.16f,1,Mathf.InverseLerp(-12,-2,point.y));
            var strength=Mathf.Lerp(.55f,1,Mathf.Clamp01(wind));
            return shore*strength*(.105f*Mathf.Sin(Vector2.Dot(point,new Vector2(.48f,.19f))-time*1.15f)+
                .045f*Mathf.Sin(Vector2.Dot(point,new Vector2(-.25f,.73f))-time*1.7f)+
                .02f*Mathf.Sin(Vector2.Dot(point,new Vector2(1.4f,.7f))-time*2.15f));
        }
        // X: half beam, Y: half length, Z: speed-driven foam strength.
        // There is no wake on an invisible, stationary or invalidly sampled vessel.
        public static bool TryBoatWake(BoatHullKind hull, BoatTripPhase phase, Vector3 hostVelocity, out Vector3 profile)
        {
            profile = Vector3.zero;
            if (phase != BoatTripPhase.Outbound && phase != BoatTripPhase.Inbound ||
                !BoatHullSeatRules.TryGetDimensions(hull, out var size)) return false;
            var speed = new Vector2(hostVelocity.x, hostVelocity.z).magnitude;
            if (!(speed > .05f) || float.IsInfinity(speed)) return false;
            profile = new Vector3(size.Width * .5f, size.Length * .5f, Mathf.Clamp01(speed / 3.5f));
            return true;
        }

        // Hysteresis is presentation only. Initial observation and teleport
        // never emit a transition, and cooldown prevents repeated boundary chatter.
        public static bool TryWaterContact(LocomotionMode previous, LocomotionMode next,
            float displacement, float elapsed, out bool entering)
        {
            entering = PlayerPresentationRules.IsSwimming(next);
            var wasWet = PlayerPresentationRules.IsSwimming(previous);
            if (previous != LocomotionMode.Land && !wasWet ||
                next != LocomotionMode.Land && !entering) return false;
            return wasWet != entering && displacement >= 0f && displacement <= 2f && elapsed >= .65f;
        }

        public static float UnderwaterAudioMix(float eyeY, float waterY, bool insideFootprint)
        {
            if (!insideFootprint || float.IsNaN(eyeY) || float.IsInfinity(eyeY) ||
                float.IsNaN(waterY) || float.IsInfinity(waterY)) return 0f;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.08f, .35f, waterY - eyeY));
        }

        // Blend across a narrow band rather than switching all scene fog when
        // the camera crosses an 8cm threshold. No locomotion or depth authority.
        public static float AtmosphereWaterBlend(float eyeY, float waterY)
        {
            if (float.IsNaN(eyeY) || float.IsInfinity(eyeY) ||
                float.IsNaN(waterY) || float.IsInfinity(waterY)) return 0f;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .35f, waterY - eyeY));
        }

        // Restrained depth attenuation: leave the existing optical shader to
        // handle extinction and caustics, and retain a readable ambient floor.
        public static float AtmosphereAmbientScale(float depth)
        {
            if (float.IsNaN(depth) || float.IsInfinity(depth)) return 1f;
            return Mathf.Lerp(1f, .65f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 24f, depth)));
        }

        public static int ContactParticleCount(float wind) =>
            8 + Mathf.RoundToInt(8f * Mathf.Clamp01(wind));

        public static Mesh BuildSurface(int cells=192,float extent=1400)
        {
            cells=Mathf.Clamp(cells,16,240);
            var vertices=new Vector3[(cells+1)*(cells+1)];var uv=new Vector2[vertices.Length];
            var triangles=new int[cells*cells*6];var at=0;
            for(var z=0;z<=cells;z++)for(var x=0;x<=cells;x++)
            {
                var px=2f*x/cells-1;var pz=2f*z/cells-1;var i=z*(cells+1)+x;
                vertices[i]=new Vector3(Mathf.Sign(px)*Mathf.Pow(Mathf.Abs(px),2.3f)*extent,0,
                    Mathf.Sign(pz)*Mathf.Pow(Mathf.Abs(pz),2.3f)*extent);
                uv[i]=new Vector2((float)x/cells,(float)z/cells);
                if(x==cells||z==cells)continue;
                triangles[at++]=i;triangles[at++]=i+cells+1;triangles[at++]=i+1;
                triangles[at++]=i+1;triangles[at++]=i+cells+1;triangles[at++]=i+cells+2;
            }
            var mesh=new Mesh{name="Ocean visual grid (no physics)"};mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=triangles;
            mesh.RecalculateNormals();mesh.bounds=new Bounds(Vector3.zero,new Vector3(extent*2,2,extent*2));return mesh;
        }
    }
}
