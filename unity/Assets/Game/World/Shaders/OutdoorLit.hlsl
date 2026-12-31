// OutdoorLit.shader's surface and light, for it and for the rope's own shader (Props/Resources/BoundaryRope.shader), which cuts
// and moves what this shades. Include with pragmas.
#ifndef SA_OUTDOOR_LIT_INCLUDED
#define SA_OUTDOOR_LIT_INCLUDED

// Lit's keywords that this game's pipeline can turn on
#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
#pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
#pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
#pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
#pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
#pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
#pragma multi_compile _ _CLUSTER_LIGHT_LOOP
#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

// the mountains' shade needs the fragment's world position in every variant
#define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
#include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
#include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"
#include "Assets/Game/Terrain/Shaders/LampLight.hlsl"

// how far down the albedo a copy's own colours are: the crowd's, one texture of everybody's (PeopleBake.cs). In the
// instanced variants only, so the SRP Batcher's have Lit's buffers and no more; a draw that gives none gets 0
#ifdef UNITY_INSTANCING_ENABLED
UNITY_INSTANCING_BUFFER_START(Copies)
    UNITY_DEFINE_INSTANCED_PROP(float, _PaletteRow)
UNITY_INSTANCING_BUFFER_END(Copies)
#endif

Varyings OutdoorVertex(Attributes input)
{
    Varyings output = LitPassVertex(input);
#ifdef UNITY_INSTANCING_ENABLED
    output.uv.y += UNITY_ACCESS_INSTANCED_PROP(Copies, _PaletteRow);
#endif
    return output;
}

// the light (URP units, luminance) that brings a glow out in full: a grey day's, so the open is under it only in a
// storm or with the sun gone. Under it the glow falls as the square of the light: falling only as fast as the light,
// it still left a banner in a ridge's shade nearly twice as bright as the snow, which it is darker than in the sun
#define FULL_LIGHT 0.7

// a glow stands for light coming through the cloth or the paint: the sky's from all round and the sun's or the
// moon's, not cut by the shadow map, as a banner's far side is in its own shadow
half DayLight(float3 positionWS)
{
    // the sky's mean from up and down: the probe's square terms do not vanish at a zero normal
    half3 sky = half3(unity_SHAr.w, unity_SHAg.w, unity_SHAb.w) - unity_SHC.rgb;
    half light = Luminance(sky) + Luminance(GetMainLight().color) * MountainSun(positionWS);
    half share = saturate(light / FULL_LIGHT);
    return max(share * share, _ClearCoatMask);
}

// Lit's LitPassFragment with the glow dimmed before the lighting and the mountains' share taken off after it
half4 OutdoorFragment(Varyings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    SurfaceData surfaceData;
    InitializeStandardLitSurfaceData(input.uv, surfaceData);
    surfaceData.smoothness = lerp(surfaceData.smoothness, surfaceData.alpha, _ClearCoatSmoothness);
    InputData inputData;
    InitializeInputData(input, surfaceData.normalTS, inputData);
    InitializeBakedGIData(input, inputData);
#ifdef _EMISSION
    surfaceData.emission *= DayLight(inputData.positionWS);
#endif
    half4 color = UniversalFragmentPBR(inputData, surfaceData);
    color.rgb = MountainShaded(color.rgb, inputData, surfaceData)
        + LampLight(inputData.positionWS, inputData.normalWS) * surfaceData.albedo * (1.0 - surfaceData.metallic);
    color.rgb = MixFog(color.rgb, inputData.fogCoord);
    return half4(color.rgb, OutputAlpha(color.a, IsSurfaceTypeTransparent(_Surface)));
}

#endif
