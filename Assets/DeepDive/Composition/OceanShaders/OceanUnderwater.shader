Shader "Hidden/DeepDive/Ocean Underwater"
{
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline"}
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "OceanCommon.hlsl"
            half4 Frag(Varyings input):SV_Target
            {
                float2 uv=input.texcoord;float depth=SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                float3 position = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float3 fromEye = position - _WorldSpaceCameraPos;
                float sceneDistance = length(fromEye);
                float3 ray = fromEye / max(sceneDistance, .001);
                float3 nearPoint = _WorldSpaceCameraPos + ray * _ProjectionParams.y;
                float level = _OceanSurfaceY + OceanHeight(nearPoint.xz);
                float boundary = level - nearPoint.y;
                float wet = smoothstep(-.028, .028, boundary);
                float surfaceDistance = ray.y > .001 ? max(0, (level - _WorldSpaceCameraPos.y) / ray.y) : 90;
                float path = min(min(90, sceneDistance), surfaceDistance);

                float2 distortion = float2(sin(uv.y * 38 + _OceanTime * .7), cos(uv.x * 33 + _OceanTime * .5));
                float3 scene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp,
                    uv + distortion * (.00085 * wet * saturate(path * .3))).rgb;
                // The depth at the middle of the water path gives a continuous
                // transition from warm shallows to blue, lower-light deep water.
                float3 middle = _WorldSpaceCameraPos + ray * (path * .5);
                float middleDepth = max(0, _OceanSurfaceY - middle.y);
                float shallows = 1 - smoothstep(1, 16, middleDepth);
                float3 extinction = lerp(float3(.080, .035, .020), float3(.104, .052, .036), shallows);
                float3 transmittance = exp(-extinction * path * lerp(1, 1.15, _OceanWind));
                float3 ambientWater = lerp(float3(.010, .061, .104), OceanShallowsTint(), shallows);
                float ambientLight = lerp(.14, 1, _OceanDaylight) * lerp(.62, 1, exp(-middleDepth * .055));
                ambientLight *= lerp(.78, 1.15, smoothstep(-.65, .55, ray.y));
                float3 water = scene * transmittance + ambientWater * ambientLight * (1 - transmittance);

                float3 airSun = normalize(_OceanSunDirection.xyz);
                float3 sun = -refract(-airSun, float3(0, 1, 0), .75);
                float daylight = _OceanDaylight * smoothstep(.03, .37, airSun.y) * lerp(1, .64, _OceanWind);
                float3 sunlight = lerp(float3(.33, .82, .93), float3(.75, .99, .83), shallows) *
                    saturate(.25 + _OceanSunColor.rgb * .5) * daylight;
                float receiverDepth = max(0, _OceanSurfaceY - position.y);
                float2 sunSlope = sun.xz / max(sun.y, .2);
                float2 projected = position.xz + sunSlope * receiverDepth;
                float footprint = length(fwidth(projected));
                float3 normal = cross(ddy(position), ddx(position));
                normal *= rsqrt(max(1e-12, dot(normal, normal)));
                normal *= dot(normal, -ray) < 0 ? -1 : 1;
                float receivingLight = saturate(dot(normal, sun)) * exp(-receiverDepth * .13);
                receivingLight *= lerp(.28, 1, smoothstep(0, .72, normal.y));
                receivingLight *= smoothstep(.12, .6, receiverDepth) * smoothstep(.4, 1.3, sceneDistance);
                receivingLight *= (1 - smoothstep(.12, .47, footprint)) * step(sceneDistance, surfaceDistance);
                [branch] if (wet > 0 && daylight * receivingLight > .002)
                {
                    float focus = OceanCaustic(projected, footprint);
                    water += focus * receivingLight * smoothstep(.002, .010, daylight * receivingLight) *
                        sunlight * transmittance * .31;
                }

                // Integrate light through the water with a few world-space samples,
                // aligned with the same refracted sun that lights the seabed.
                [branch] if (wet > 0 && path > .05 && daylight > .002)
                {
                    float shaft = 0;
                    [unroll] for (int i = 0; i < 3; i++)
                    {
                        float3 samplePoint = _WorldSpaceCameraPos + ray * (path * (i + .5) / 3);
                        float sampleDepth = max(0, _OceanSurfaceY - samplePoint.y);
                        float2 surfacePoint = samplePoint.xz + sunSlope * sampleDepth;
                        float brightness = OceanNoise(surfacePoint * .64 + _OceanTime * float2(.048, -.027));
                        shaft += smoothstep(.52, .84, brightness) * exp(-sampleDepth * .12);
                    }
                    float forwardScatter = lerp(.27, 1, pow(saturate(dot(ray, sun)), 5));
                    water += shaft * sunlight * forwardScatter * (1 - exp(-path * .13)) * .075;
                }
                float rim = 1 - smoothstep(.002, .022, abs(boundary));
                float3 result = lerp(scene, water, wet);
                result = lerp(result, result * .65 + float3(.06, .13, .14), rim * .35);
                return half4(result, 1);
            }
            ENDHLSL
        }
    }
}
