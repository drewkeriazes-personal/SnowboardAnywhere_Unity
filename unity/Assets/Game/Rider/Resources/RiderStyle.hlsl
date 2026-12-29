// The player rider's style on top of URP's PBR (RiderSnow.shader): a cool tint on the ambient (so the shadowed side reads
// blue as on snow, and the sun's share and every other light, the Fire ghost's, stay as they were), a soft band at the
// terminator, a rim on the lit side, and the baked occlusion from the colour stream (G = 1 - occ, RigMesh: the crotch,
// the armpits, the neck under the helmet). The constants are taste calls (FEAT-734): the rim's power is GhostBody's.
#ifndef SNOWBOARDANYWHERE_RIDER_STYLE
#define SNOWBOARDANYWHERE_RIDER_STYLE
#include "Assets/Game/Terrain/Shaders/LampLight.hlsl"

static const half3 RIDER_SHADOW_TINT = half3(0.9, 0.94, 1.06);
static const half RIDER_BAND = 0.08, RIDER_RIM = 0.25, RIDER_RIM_POWER = 2.5, RIDER_AO_DIRECT = 0.5;

// before the lighting: the baked occlusion on the indirect light and the tint
void RiderStyleBefore(inout InputData d, inout SurfaceData s, half ao)
{
    s.occlusion *= ao;
    d.bakedGI *= RIDER_SHADOW_TINT;
}

// after the lighting: the band and the rim from the main light only, the lamps beside a lit run, then half the occlusion
// on the direct light
half3 RiderStyleAfter(half3 color, InputData d, SurfaceData s, half ao)
{
    Light sun = GetMainLight(d.shadowCoord, d.positionWS, d.shadowMask);
    half3 lit = sun.color * (sun.shadowAttenuation * sun.distanceAttenuation * MountainSun(d.positionWS));
    half nl = dot(d.normalWS, sun.direction);
    // half-Lambert (GhostBody's wrap) minus Lambert: light only round the terminator
    half band = max(0, (nl * 0.5h + 0.5h) - saturate(nl));
    half rim = pow(1 - saturate(dot(d.normalWS, d.viewDirectionWS)), RIDER_RIM_POWER) * saturate(nl + 0.25h);
    color += lit * (RIDER_BAND * band * s.albedo + RIDER_RIM * rim);
    color += LampLight(d.positionWS, d.normalWS) * s.albedo;
    return color * lerp(1, ao, RIDER_AO_DIRECT);
}

#endif
