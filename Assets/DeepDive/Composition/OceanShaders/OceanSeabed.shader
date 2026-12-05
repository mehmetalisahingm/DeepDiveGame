Shader "DeepDive/Ocean Seabed"
{
    SubShader
    {
        Tags {"RenderType"="Opaque" "RenderPipeline"="UniversalPipeline"}
        Pass
        {
            Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "OceanCommon.hlsl"
            struct Attributes {float4 p:POSITION;float3 n:NORMAL;};
            struct Varyings {float4 p:SV_POSITION;float3 world:TEXCOORD0;float3 normal:TEXCOORD1;float fog:TEXCOORD2;};
            Varyings Vert(Attributes i){Varyings o;o.world=TransformObjectToWorld(i.p.xyz);o.p=TransformWorldToHClip(o.world);o.normal=TransformObjectToWorldNormal(i.n);o.fog=ComputeFogFactor(o.p.z);return o;}
            float TriplanarGrain(float3 p, float3 weights)
            {
                return dot(weights,float3(OceanNoise(p.yz),OceanNoise(p.xz),OceanNoise(p.xy)));
            }
            half4 Frag(Varyings i):SV_Target
            {
                float3 n=normalize(i.normal);float sand=saturate((n.y-.25)*2);
                // Triplanar grain avoids stretching the floor texture up the rock walls.
                float3 weights=pow(abs(n),4);weights/=max(.001,dot(weights,1));
                // Compute derivatives before divergent branches. Suppress subpixel
                // detail by projected footprint, not an abrupt camera-distance LOD.
                float footprint=length(fwidth(i.world));
                float coarse=TriplanarGrain(i.world*.7,weights);
                float midFade=1-smoothstep(.14,.5,footprint);
                float mid=.5;
                [branch]if(midFade>0)
                    mid=lerp(.5,TriplanarGrain(i.world*2.3,weights),midFade);
                float noise=coarse+mid*.35;
                float rippleFade=1-smoothstep(.08,.28,footprint);
                float ripple=0;
                [branch]if(sand>0 && rippleFade>0)
                    ripple=sin(i.world.x*11+OceanNoise(i.world.xz*.25)*6)*.035*rippleFade*sand;
                float fineFade=1-smoothstep(.006,.03,footprint);
                float fine=0;
                [branch]if(fineFade>0)
                    fine=(TriplanarGrain(i.world*65,weights)-.5)*.05*fineFade/(1+footprint*40);
                // Reuse coarse grain to distinguish warmer sediment pockets from
                // cool rock strata; no new sampling, material or geometry cost.
                float3 rock=lerp(float3(.15,.20,.19),float3(.22,.25,.23),coarse);
                float3 sediment=lerp(float3(.45,.39,.28),float3(.53,.47,.34),coarse);
                float3 albedo=lerp(rock,sediment,sand)*(.75+noise*.25)+ripple+fine;
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                float waterDepth=max(0,_OceanSurfaceY-i.world.y);
                float3 directTransmission=exp(-float3(.12,.065,.04)*waterDepth);
                float3 lit=albedo*(sun.color*saturate(dot(n,sun.direction))*sun.shadowAttenuation*directTransmission+
                    float3(.16,.20,.23)*lerp(.2,1,_OceanDaylight)*exp(-waterDepth*.045));
                return half4(MixFog(lit,i.fog),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags {"LightMode"="DepthOnly"} ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 Vert(float4 p:POSITION):SV_POSITION{return TransformObjectToHClip(p.xyz);}
            half4 Frag():SV_Target{return 0;}
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster" Tags {"LightMode"="ShadowCaster"} ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A {float4 p:POSITION;float3 n:NORMAL;};
            float4 Vert(A i):SV_POSITION
            {
                float3 p=ApplyShadowBias(TransformObjectToWorld(i.p.xyz),TransformObjectToWorldNormal(i.n),_LightDirection);
                float4 clip=TransformWorldToHClip(p);
                #if UNITY_REVERSED_Z
                clip.z=min(clip.z,UNITY_NEAR_CLIP_VALUE*clip.w);
                #else
                clip.z=max(clip.z,UNITY_NEAR_CLIP_VALUE*clip.w);
                #endif
                return clip;
            }
            half4 Frag():SV_Target{return 0;}
            ENDHLSL
        }
    }
}
