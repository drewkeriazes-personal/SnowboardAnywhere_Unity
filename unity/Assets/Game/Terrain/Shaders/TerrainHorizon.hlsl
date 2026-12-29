// The mountains' shade (HorizonMap, uploaded by MountainShade.Unity.cs): how much of the direct sun, or the moon at night,
// clears the ground between here and it. Every lit surface out of doors multiplies its main light's colour by it, so a
// ridge takes the direct light and leaves the sky's fill. Snow takes both shares: its scattered light goes more slowly.
// The clouds' shade (CloudShadow.hlsl) is in the same answer, whether or not the mountains' is on.
#ifndef SBA_TERRAIN_HORIZON
#define SBA_TERRAIN_HORIZON

#include "Assets/Game/Sky/Shaders/CloudShadow.hlsl"

TEXTURE2D(_MountainHorizon);  // the horizon toward the light, 0 level .. 1 straight up
float4 _MountainHorizonAt;    // world xz to uv: scale, offset
float4 _MountainLight;        // the light's elevation (radians), its radius: half the soft edge, the shade's strength (0: none)

// radians: how far under the horizon the light can be and still scatter into the snow. The snow's wrap lights a rounded
// lee slope past where the sun leaves it, so with the direct light's sharp edge the shade would start as a cut line there
#define SCATTER_FADE 0.105 // 6 degrees

// the shares of the light the snow gets: x the direct sun, y what is scattered into it (wrap and subsurface)
float2 MountainSnow(float3 ws)
{
    float2 share = CloudSun(ws);
    UNITY_BRANCH if (_MountainLight.z > 0.0)
    {
        float2 uv = ws.xz * _MountainHorizonAt.xy + _MountainHorizonAt.zw;
        float top = SAMPLE_TEXTURE2D_LOD(_MountainHorizon, sampler_LinearClamp, uv, 0).r * HALF_PI;
        float2 from = -float2(_MountainLight.y, SCATTER_FADE);
        share *= 1.0 - _MountainLight.z * (1.0 - smoothstep(from, _MountainLight.y, _MountainLight.x - top));
    }
    return share;
}

float MountainSun(float3 ws) { return MountainSnow(ws).x; }

#ifdef UNIVERSAL_LIGHTING_INCLUDED
// UniversalFragmentPBR's colour less the share of the main light the mountains and the clouds keep off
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
