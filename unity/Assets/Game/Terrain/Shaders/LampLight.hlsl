// The lamps beside lit runs (Props/ParkLamps.cs), read from the picture LampField.cs works out once: for the snow, the tracks,
// the rocks, the built things and the people alike. With no lamps, or by day, it is one test of a uniform.
#ifndef SA_LAMP_LIGHT_INCLUDED
#define SA_LAMP_LIGHT_INCLUDED

TEXTURE2D(_SA_LampMap);
float4 _SA_LampAt;    // uv = position.xz * .xy + .zw
float _SA_LampOn;     // 0 by day or without lamps, 1 at night

#define LAMP_COLOR float3(1.0, 0.95, 0.86)
// the share of light with no one way (lamps on both sides) that reaches a surface facing anywhere
#define LAMP_ROUND 0.25

// the lamps' light on a surface with this normal (Unity frame), to multiply by its albedo
float3 LampLight(float3 positionWS, float3 n)
{
    [branch] if (_SA_LampOn <= 0.0) return 0.0;
    float2 uv = positionWS.xz * _SA_LampAt.xy + _SA_LampAt.zw;
    if (any(uv != saturate(uv))) return 0.0;
    float4 l = SAMPLE_TEXTURE2D_LOD(_SA_LampMap, sampler_LinearClamp, uv, 0);
    return LAMP_COLOR * (_SA_LampOn * (max(dot(n, l.xyz), 0.0) + LAMP_ROUND * max(l.w - length(l.xyz), 0.0)));
}
#endif
