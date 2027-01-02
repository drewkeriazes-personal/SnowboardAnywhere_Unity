// The player rider's materials (TS world/RiderModel.ts defaultMaterials with world/SnowCover.ts's addSnowCover): URP
// Lit's own forward pass with the snow cover (RiderSnowCover.hlsl) applied to the surface before the lighting, so the
// covered gear takes the snow's colour, smoothness, metal and normal and is lit as the snow round it. Lit's per-material
// buffer is kept as it is (the cover and the wind are global), so the SRP Batcher still batches it. Every pass moves the
// clothes in the wind first (RiderWind.hlsl); the shadow, depth and depth-normals passes are Lit's own, redeclared only
// to put that in front of their vertex functions, and the menu riders' fade (RiderFade) in front of the depth ones' fragment
// functions. The lit pass adds the rider's style round the PBR (RiderStyle.hlsl).
// _RIDER_KIT (RiderKit.mat) dresses the modelled rider in its texture set (RiderKit.hlsl).
Shader "SnowboardAnywhere/RiderSnow"
{
    Properties
    {
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _OcclusionStrength("Occlusion", Range(0.0, 1.0)) = 1.0
        [Toggle(_RIDER_KIT)] _RiderKit("Textured kit", Float) = 0.0
        [Normal] _BumpMap("Kit normal", 2D) = "bump" {}
        _MetallicGlossMap("Kit mask (r AO, g smooth, b cloth, a accent)", 2D) = "white" {}
        _DetailNormalMap("Kit tiled weave (rg) and grain (ba)", 2D) = "grey" {}
        _DetailAlbedoMap("Kit weave repeats (tiling x)", 2D) = "grey" {}
        _SpecColor("Kit accent", Color) = (0.2,0.2,0.2,1)
        _ClearCoatMask("Indoors", Range(0.0, 1.0)) = 0.0
        [HideInInspector] _Surface("__surface", Float) = 0.0
        [HideInInspector] _Cutoff("__cutoff", Float) = 0.5
        [HideInInspector] _Cull("__cull", Float) = 2.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite[_ZWrite]
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex RiderLitVertex
            #pragma fragment RiderLitFragment
            #pragma shader_feature_local _RIDER_KIT

            // URP Lit's pipeline and Unity keywords (Lit.shader's ForwardLit), so the rider is lit as before
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_fragment _ LIGHTMAP_BICUBIC_SAMPLING
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile _ USE_LEGACY_LIGHTMAPS
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            // the cover needs the fragment's world position in every variant
            #define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
            #ifdef _RIDER_KIT
                #define _NORMALMAP 1
            #endif
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            #include "RiderSnowCover.hlsl"
            #include "RiderWind.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"
            #include "RiderStyle.hlsl"
            #include "RiderKit.hlsl"

            struct RiderAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 texcoord : TEXCOORD0;
                float2 staticLightmapUV : TEXCOORD1;
                float2 dynamicLightmapUV : TEXCOORD2;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // Lit's varyings, and a person's second tone after them (the kit's only: everyone else keeps Lit's own)
            struct RiderVaryings
            {
                Varyings lit;
            #ifdef _RIDER_KIT
                float2 tone : TEXCOORD11;
            #endif
            };

            // Lit's LitPassVertex on the vertex moved by the wind. The code-built rider's meshes have no UVs and its _BaseMap
            // is white at scale 1, offset 0 (RiderSnow.mat), so the UV carries the colour stream to the fragment (y: 1 - the
            // baked occlusion) without a Varyings of our own; the textured rider's occlusion is in its mask instead.
            RiderVaryings RiderLitVertex(RiderAttributes v)
            {
                Attributes a;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, a);
                a.positionOS = float4(RiderWindOffset(v.positionOS.xyz, v.normalOS, v.color.r * RIDER_OUTDOORS, v.color.a), 1);
                a.normalOS = v.normalOS;
                a.tangentOS = v.tangentOS;
            #ifdef _RIDER_KIT
                a.texcoord = v.texcoord;
            #else
                a.texcoord = v.color.rg;
            #endif
                a.staticLightmapUV = v.staticLightmapUV;
                a.dynamicLightmapUV = v.dynamicLightmapUV;
                RiderVaryings o;
                o.lit = LitPassVertex(a);
            #ifdef _RIDER_KIT
                o.tone = v.staticLightmapUV; // the rider has no lightmap
            #endif
                return o;
            }

            // Lit's LitPassFragment with the snow cover applied to the surface and the normal before the lighting, and the
            // rider's style (RiderStyle.hlsl) round the lighting
            void RiderLitFragment(RiderVaryings all, out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                Varyings input = all.lit;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                RiderFade(input.positionCS);
                SurfaceData surfaceData;
                InitializeStandardLitSurfaceData(input.uv, surfaceData);
                half baked = input.uv.y;
            #ifdef _RIDER_KIT
                baked = RiderKitSurface(input.uv, surfaceData, all.tone);
            #endif
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(input.positionCS);
            #endif
                InputData inputData;
                InitializeInputData(input, surfaceData.normalTS, inputData);
                SETUP_DEBUG_TEXTURE_DATA(inputData, UNDO_TRANSFORM_TEX(input.uv, _BaseMap));
            #if defined(_DBUFFER)
                ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
            #endif
                float cover = SnowCoverAt(input.positionWS) * RIDER_OUTDOORS;
                // snow over the gear is not shaded by the folds under it
                half ao = lerp(baked, 1, cover);
                if (cover > 0)
                {
                    surfaceData.albedo = lerp(surfaceData.albedo, SNOW_COVER_ALBEDO, cover);
                    surfaceData.smoothness = lerp(surfaceData.smoothness, SNOW_COVER_SMOOTHNESS, cover);
                    surfaceData.metallic = lerp(surfaceData.metallic, 0, cover);
                    inputData.normalWS = normalize(lerp(inputData.normalWS, _RiderSnowN, cover));
                }
                InitializeBakedGIData(input, inputData);
                RiderStyleBefore(inputData, surfaceData, ao);
                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MountainShaded(color.rgb, inputData, surfaceData);
                color.rgb = RiderStyleAfter(color.rgb, inputData, surfaceData, ao);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = OutputAlpha(color.a, IsSurfaceTypeTransparent(_Surface));
                outColor = color;
            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        // URP 17 Lit's ShadowCaster with the wind in front of ShadowPassVertex
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex RiderShadowVertex
            #pragma fragment ShadowPassFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            #include "RiderWind.hlsl"
            #include "RiderKit.hlsl"

            struct RiderAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 texcoord : TEXCOORD0;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings RiderShadowVertex(RiderAttributes v)
            {
                Attributes a;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, a);
                a.positionOS = float4(RiderWindOffset(v.positionOS.xyz, v.normalOS, v.color.r * RIDER_OUTDOORS, v.color.a), 1);
                a.normalOS = v.normalOS;
                a.texcoord = v.texcoord;
                return ShadowPassVertex(a);
            }
            ENDHLSL
        }

        // URP 17 Lit's DepthOnly with the wind in front of DepthOnlyVertex (its own input takes the normal Lit's lacks)
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex RiderDepthVertex
            #pragma fragment RiderDepthFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            #include "RiderWind.hlsl"
            #include "RiderKit.hlsl"

            struct RiderAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 texcoord : TEXCOORD0;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings RiderDepthVertex(RiderAttributes v)
            {
                Attributes a;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, a);
                a.position = float4(RiderWindOffset(v.positionOS.xyz, v.normalOS, v.color.r * RIDER_OUTDOORS, v.color.a), 1);
                a.texcoord = v.texcoord;
                return DepthOnlyVertex(a);
            }

            half RiderDepthFragment(Varyings input) : SV_TARGET
            {
                RiderFade(input.positionCS);
                return DepthOnlyFragment(input);
            }
            ENDHLSL
        }

        // URP 17 Lit's DepthNormals with the wind in front of DepthNormalsVertex
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex RiderDepthNormalsVertex
            #pragma fragment RiderDepthNormalsFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            #include "RiderWind.hlsl"
            #include "RiderKit.hlsl"

            struct RiderAttributes
            {
                float4 positionOS : POSITION;
                float4 tangentOS : TANGENT;
                float2 texcoord : TEXCOORD0;
                float3 normal : NORMAL;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings RiderDepthNormalsVertex(RiderAttributes v)
            {
                Attributes a;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, a);
                a.positionOS = float4(RiderWindOffset(v.positionOS.xyz, v.normal, v.color.r * RIDER_OUTDOORS, v.color.a), 1);
                a.tangentOS = v.tangentOS;
                a.texcoord = v.texcoord;
                a.normal = v.normal;
                return DepthNormalsVertex(a);
            }

            void RiderDepthNormalsFragment(Varyings input, out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                RiderFade(input.positionCS);
                DepthNormalsFragment(input, outNormalWS
                #ifdef _WRITE_RENDERING_LAYERS
                    , outRenderingLayers
                #endif
                );
            }
            ENDHLSL
        }
    }
}
