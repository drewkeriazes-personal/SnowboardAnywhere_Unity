// Everything built that is drawn in real materials: buildings, lift towers, chairs, rails (World/Built/BuiltLook.Unity.cs).
// One material: a vertex says what it is made of. Lit by URP's PBR with the main light, its shadows, the
// ambient light, other lights and fog, with the sky in place of a reflection probe (World/Shaders/Surface.hlsl).
Shader "SnowboardAnywhere/Built"
{
    Properties
    {
        // where this level of an instanced piece fades in (x to y) and out (z to w), m (BuiltDetail.Band); all 0: no fade
        [HideInInspector] _Band ("Band", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Band;
        CBUFFER_END
        struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color
            : COLOR; float4 grid : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
        // the instance id reaches the fragment stage, which reads the instanced carriers' ambient (SH) per instance
        struct Varyings
        {
            float4 positionCS : SV_POSITION; float3 normalWS : NORMAL; float4 color : COLOR; float3 positionWS : TEXCOORD0; float fog
                : TEXCOORD1;
            float2 uv : TEXCOORD2; nointerpolation float2 fade : TEXCOORD3;
            // a wall's windows (Facade), all 0 on a mesh with no second uv
            nointerpolation float4 grid : TEXCOORD4;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // how far this copy has faded in and out, by its origin's distance from the camera; under 0 and over 1 past the band
        float2 Shares()
        {
            float away = distance(GetObjectToWorldMatrix()._m03_m13_m23, _WorldSpaceCameraPos);
            return float2(_Band.y > 0 ? (away - _Band.x) / (_Band.y - _Band.x) : 2,
                _Band.w > 0 ? (away - _Band.z) / (_Band.w - _Band.z) : -1);
        }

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
            o.fade = Shares();
            o.grid = v.grid;
            o.fog = ComputeFogFactor(o.positionCS.z);
            return o;
        }

        // the dither between two levels: an instanced piece's by its own distance, an object's by its LODGroup.
        // _BUILT_WHOLE has no band and no gaps to see through, as a discard anywhere turns off early depth for every pixel
        void Fade(Varyings i)
        {
        #if !defined(_BUILT_WHOLE)
            float d = InterleavedGradientNoise(i.positionCS.xy, 0);
            // exact opposites, so between them two levels draw every pixel once
            if (i.fade.x <= d || i.fade.y > d) discard;
        #endif
        #if defined(LOD_FADE_CROSSFADE)
            LODFadeCrossFade(i.positionCS);
        #endif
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
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local_fragment _BUILT_WHOLE
            #pragma multi_compile_fog
            // the main light from globals, not per-renderer data, which the carriers' instanced draws (LiftCarriers) do not have
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            // URP then adds a flat _GlossyEnvironmentColor for the reflection, which Frag swaps for the sky
            #define _ENVIRONMENTREFLECTIONS_OFF
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"
            #include "Assets/Game/World/Shaders/Surface.hlsl"

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Fade(i);
                // the photographed stones stand on end: a wall lays them down
                float2 laid = i.grid.x > 0 && (int)round(i.color.a * 255) >> 1 == SA_STONE ? i.uv.yx : i.uv;
                float3 normal = normalize(i.normalWS), view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                Built b = BuiltSurface(i.color, laid, i.positionWS, normal, distance(i.positionWS, _WorldSpaceCameraPos));
                float2 pixel = fwidth(i.uv);
                if (i.grid.x > 0)
                    BuiltWall(b, i.color, i.grid, i.uv, pixel, normal, view, _MainLightPosition.xyz);
                SurfaceData s = (SurfaceData)0;
                s.albedo = b.albedo;
                s.metallic = b.metallic;
                s.smoothness = 1 - b.roughness;
                s.occlusion = 1;
                s.alpha = 1;
                BRDFData brdf;
                InitializeBRDFData(s, brdf);
                half rim = Pow4(1 - saturate(dot(b.normal, view)));
                half3 c = EnvironmentBRDF(brdf, SampleSH(b.normal), Mirrored(reflect(-view, b.normal), b.roughness), rim) + b.glow;
                // UniversalFragmentPBR's sum, but the shadow map's soft filter only runs where the sun can reach
                Light sun = GetMainLight();
                UNITY_BRANCH
                if (dot(b.normal, sun.direction) > 0)
                {
                    UNITY_BRANCH
                    if (GetMainLightShadowFade(i.positionWS) < 1)
                        sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS), i.positionWS, half4(1, 1, 1, 1));
                    sun.color *= MountainSun(i.positionWS);
                    c += LightingPhysicallyBased(brdf, sun, b.normal, view);
                }
                return half4(MixFog(c, i.fog), 1);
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
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local_fragment _BUILT_WHOLE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            Varyings ShadowVert(Attributes v)
            {
                Varyings o = Vert(v);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
#if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
#else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
#endif
                o.positionCS = cs;
                return o;
            }
            half ShadowFrag(Varyings i) : SV_Target { Fade(i); return 0; }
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
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local_fragment _BUILT_WHOLE
            half Frag(Varyings i) : SV_Target { Fade(i); return i.positionCS.z; }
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
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local_fragment _BUILT_WHOLE
            half4 Frag(Varyings i) : SV_Target { Fade(i); return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
