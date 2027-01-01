// URP Lit for what stands out of doors: the props, the SLOW banners and other people (PropLit*.mat,
// RiderLit.mat, and RiderGhost.mat for the menu's, who can fade). Lit's own
// surface and lighting, less the sun the mountains keep off (TerrainHorizon.hlsl), with any glow following the light there is.
// The materials are in Resources, so a player keeps the variants they use. Shadow, depth and normals are Lit's own passes;
// every pass has Lit's material buffer as it is, so the SRP Batcher takes it.
Shader "SnowboardAnywhere/OutdoorLit"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        [HDR] _EmissionColor("Glow in full daylight", Color) = (0,0,0)
        _EmissionMap("Glow", 2D) = "white" {}
        // Lit's slot for clear coat, which it leaves unused; RiderSnow.shader says indoors with it too
        _ClearCoatMask("Indoors", Range(0.0, 1.0)) = 0.0
        // its other one, unused there too
        _ClearCoatSmoothness("Smoothness from the albedo's alpha", Range(0.0, 1.0)) = 0.0
        [HideInInspector] _Surface("__surface", Float) = 0.0
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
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
            Blend[_SrcBlend][_DstBlend], [_SrcBlendAlpha][_DstBlendAlpha]
            ZWrite[_ZWrite]
            Cull[_Cull]

            HLSLPROGRAM
            #pragma vertex OutdoorVertex
            #pragma fragment OutdoorFragment
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT

            #pragma multi_compile_instancing
            #include_with_pragmas "Assets/Game/World/Shaders/OutdoorLit.hlsl"
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/SHADOWCASTER"
        UsePass "Universal Render Pipeline/Lit/DEPTHONLY"
        UsePass "Universal Render Pipeline/Lit/DEPTHNORMALS"
    }
}
