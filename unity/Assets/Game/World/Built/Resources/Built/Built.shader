// Everything built that is drawn in real materials: buildings, lift towers, chairs, rails (World/Built/BuiltLook.Unity.cs).
// One material, no properties: a vertex says what it is made of. Lit by URP's PBR with the main light, its shadows, the
// ambient light, other lights and fog, with the sky in place of a reflection probe (World/Shaders/Surface.hlsl).
Shader "SnowboardAnywhere/Built"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color
            : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        // the instance id reaches the fragment stage, which reads the instanced carriers' ambient (SH) per instance
        struct Varyings
        {
            float4 positionCS : SV_POSITION; float3 normalWS : NORMAL; float4 color : COLOR; float3 positionWS : TEXCOORD0; float fog
                : TEXCOORD1;
            float2 uv : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        Varyings Vert(Attributes v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            Varyings o;
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            o.positionWS = TransformObjectToWorld(v.positionOS);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.normalWS = TransformObjectToWorldNormal(v.normalOS);
            o.color = v.color;
            o.uv = v.uv;
            o.fog = ComputeFogFactor(o.positionCS.z);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            // the main light from globals, not per-renderer data, which the carriers' instanced draws (LiftCarriers) do not have
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            // URP then adds a flat _GlossyEnvironmentColor for the reflection, which Frag swaps for the sky
            #define _ENVIRONMENTREFLECTIONS_OFF
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Game/World/Shaders/Surface.hlsl"

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Built b = BuiltSurface(i.color, i.uv, i.positionWS, normalize(i.normalWS), distance(i.positionWS, _WorldSpaceCameraPos));
                InputData d = (InputData)0;
                d.positionWS = i.positionWS;
                d.normalWS = b.normal;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.fogCoord = i.fog;
                d.bakedGI = SampleSH(d.normalWS);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);
                SurfaceData s = (SurfaceData)0;
                s.albedo = b.albedo;
                s.metallic = b.metallic;
                s.smoothness = 1 - b.roughness;
                s.occlusion = 1;
                s.alpha = 1;
                half4 c = UniversalFragmentPBR(d, s);
                BRDFData brdf;
                InitializeBRDFData(s, brdf);
                half rim = Pow4(1 - saturate(dot(d.normalWS, d.viewDirectionWS)));
                half3 seen = Mirrored(reflect(-d.viewDirectionWS, d.normalWS), b.roughness);
                c.rgb += EnvironmentBRDFSpecular(brdf, rim) * (seen - _GlossyEnvironmentColor.rgb);
                return half4(MixFog(c.rgb, i.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 ShadowVert(Attributes v) : SV_POSITION
            {
                Varyings o = Vert(v);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
#if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
#else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
#endif
                return cs;
            }
            half ShadowFrag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            half Frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            half4 Frag(Varyings i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
