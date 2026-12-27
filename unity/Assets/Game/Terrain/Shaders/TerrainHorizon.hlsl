// The mountains' shade (HorizonMap, uploaded by MountainShade.Unity.cs): how much of the direct sun, or the moon at night,
// clears the ground between here and it. Every lit surface out of doors multiplies its main light's colour by it, so a
// ridge takes the direct light, the glints and the wrap, and leaves the sky's fill.
#ifndef SBA_TERRAIN_HORIZON
#define SBA_TERRAIN_HORIZON

TEXTURE2D(_MountainHorizon);  // the horizon toward the light, 0 level .. 1 straight up
float4 _MountainHorizonAt;    // world xz to uv: scale, offset
float4 _MountainLight;        // the light's elevation (radians), 1 / the soft edge's width, the shade's strength (0: none)

float MountainSun(float3 ws)
{
    UNITY_BRANCH if (_MountainLight.z <= 0.0) return 1.0;
    float2 uv = ws.xz * _MountainHorizonAt.xy + _MountainHorizonAt.zw;
    float top = SAMPLE_TEXTURE2D_LOD(_MountainHorizon, sampler_LinearClamp, uv, 0).r * HALF_PI;
    float up = saturate((_MountainLight.x - top) * _MountainLight.y + 0.5);
    return 1.0 - _MountainLight.z * (1.0 - up * up * (3.0 - 2.0 * up));
}

#ifdef UNIVERSAL_LIGHTING_INCLUDED
// UniversalFragmentPBR's colour less the share of the main light the mountains keep off
half3 MountainShaded(half3 color, InputData d, SurfaceData s)
{
    half kept = 1.0 - MountainSun(d.positionWS);
    UNITY_BRANCH if (kept <= 0.0) return color;
    BRDFData brdf;
    InitializeBRDFData(s, brdf);
    Light sun = GetMainLight(d, CalculateShadowMask(d), CreateAmbientOcclusionFactor(d, s));
    return max(0.0, color - kept * LightingPhysicallyBased(brdf, sun, d.normalWS, d.viewDirectionWS));
}
#endif

#endif
