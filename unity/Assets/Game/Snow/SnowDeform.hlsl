// FEAT-438 (U-49): the snow deformation texture's shader side, TS game/src/world/Deform.ts DEFORM_GLSL. Include after
// URP's Core.hlsl. SnowDeform.cs renders the stamps of the tracks (and later the boot prints, U-51) top-down into a
// square window round the rider and sets these globals every frame:
//   _SnowDeform          RGBA8 with mips: r depression below the snow (m / SNOW_DEFORM_HEIGHT), g snow pushed up (same
//                        units), b how packed (0 fresh, 1 polished), a how much a board or a boot worked the snow over (1: no groomed
//                        lines left). Max blended, so the deepest cut wins.
//   _SnowDeformWin       the window in pack metres: south-west corner x (east), y (north), 1 / size, strength (0 = off)
//   _SnowDeformWorldWin  the same window in Unity world metres: corner x, z, 1 / size, strength
//   _SnowDeformPx        1 / resolution, texel size (m), the mip level whose texel is about SAG_TEXEL (1 m), 0
//   _SnowDeformHold      FEAT-152, a board set down in deep powder: its centre (Unity world x, z) and travel direction
//                        (unit x, z); _SnowDeformHoldK 0..1 how much of the sag is held back ahead of and beside it (0 off)
// Texture u runs east and v north from the window's south-west corner on every platform.
// The terrain (U-42) sinks each vertex by SnowDeformSagAt(ws) and tilts its normal with SnowDeformTilt; the sharp trench
// is the track ribbon (Tracks.shader), which rides the same sag.
#ifndef SNOW_DEFORM_INCLUDED
#define SNOW_DEFORM_INCLUDED

TEXTURE2D(_SnowDeform);
SAMPLER(sampler_SnowDeform);
float4 _SnowDeformWin, _SnowDeformWorldWin, _SnowDeformPx, _SnowDeformHold;
float _SnowDeformHoldK;

/// metres per 1.0 in the r and g channels
#define SNOW_DEFORM_HEIGHT 0.5
/// the sag fades to zero over this many metres inside the window edge
#define SNOW_DEFORM_EDGE_FADE 6.0
/// the sag is the stamp averaged over about this many metres (the mip read), the terrain's near vertex spacing
#define SNOW_DEFORM_SAG_TEXEL 1.0
/// FEAT-152: the held region, from HOLD_BACK m behind the board's centre (none) to HOLD_FRONT m ahead (all of it), out to
/// HOLD_R m from the centre, gone by HOLD_R + HOLD_FADE
#define SNOW_DEFORM_HOLD_BACK -0.4
#define SNOW_DEFORM_HOLD_FRONT 0.3
#define SNOW_DEFORM_HOLD_R 1.4
#define SNOW_DEFORM_HOLD_FADE 1.0

float2 SnowDeformUV(float3 ws) { return (ws.xz - _SnowDeformWorldWin.xy) * _SnowDeformWorldWin.z; }
float2 SnowDeformUVPack(float2 packXY) { return (packXY - _SnowDeformWin.xy) * _SnowDeformWin.z; }

/// 1 well inside the window, 0 at its edge and outside, times the strength
float SnowDeformFade(float2 uv)
{
    float2 e = min(uv, 1 - uv);
    return smoothstep(0, SNOW_DEFORM_EDGE_FADE * _SnowDeformWin.z, min(e.x, e.y)) * _SnowDeformWin.w;
}

/// FEAT-152: 1 where the sag applies, less ahead of and beside a board buried in deep powder. The sag is the stamp
/// blurred over about a metre, so it would open a dip round the nose and the boots; there it is held back, and it stays
/// behind and under the board where the trench is.
float SnowDeformHold(float2 uv)
{
    if (_SnowDeformHoldK <= 0) return 1;
    float2 d = uv / _SnowDeformWorldWin.z + _SnowDeformWorldWin.xy - _SnowDeformHold.xy;
    float h = smoothstep(SNOW_DEFORM_HOLD_BACK, SNOW_DEFORM_HOLD_FRONT, dot(d, _SnowDeformHold.zw))
        * (1 - smoothstep(SNOW_DEFORM_HOLD_R, SNOW_DEFORM_HOLD_R + SNOW_DEFORM_HOLD_FADE, length(d)));
    return 1 - _SnowDeformHoldK * h;
}

/// the soft sag (m, <= 0): the depression averaged over about SNOW_DEFORM_SAG_TEXEL metres by the mipmap, less the hold
float SnowDeformSag(float2 uv)
{
    return -SAMPLE_TEXTURE2D_LOD(_SnowDeform, sampler_SnowDeform, uv, _SnowDeformPx.z).r * SNOW_DEFORM_HEIGHT * SnowDeformHold(uv);
}

/// its slope (d/d east, d/d north) by central differences SNOW_DEFORM_SAG_TEXEL apart
float2 SnowDeformSagSlope(float2 uv)
{
    float o = SNOW_DEFORM_SAG_TEXEL * _SnowDeformWin.z;
    float dx = SnowDeformSag(uv + float2(o, 0)) - SnowDeformSag(uv - float2(o, 0));
    float dz = SnowDeformSag(uv + float2(0, o)) - SnowDeformSag(uv - float2(0, o));
    return float2(dx, dz) / (2 * SNOW_DEFORM_SAG_TEXEL);
}

/// the sag (m) to add to a world point's height, faded at the window edge; 0 with the deformation off
float SnowDeformSagAt(float3 ws)
{
    if (_SnowDeformWin.w <= 0) return 0;
    float2 uv = SnowDeformUV(ws);
    return SnowDeformSag(uv) * SnowDeformFade(uv);
}

/// a world normal tilted by the sag's slope (the vertex normals do not see the displacement); `snowW` 0..1 the snow's
/// share of the surface (TS scales the tilt by it, so rock keeps its own normal)
float3 SnowDeformTilt(float3 ws, float3 n, float snowW)
{
    if (_SnowDeformWin.w <= 0) return n;
    float2 uv = SnowDeformUV(ws);
    float2 s = SnowDeformSagSlope(uv) * SnowDeformFade(uv) * snowW;
    return normalize(float3(n.x - s.x, n.y, n.z - s.y));
}

/// 0..1: how much a board or a boot has worked the snow over here, which wipes the groomer's lines out
float SnowDeformWorked(float3 ws)
{
    if (_SnowDeformWin.w <= 0) return 0;
    float2 uv = SnowDeformUV(ws);
    if (any(uv != saturate(uv))) return 0;
    return SAMPLE_TEXTURE2D_LOD(_SnowDeform, sampler_SnowDeform, uv, 0).a * SnowDeformFade(uv);
}

// ---- for stamp shaders (Stamp.shader; U-51's boot prints): drawn into the window by SnowDeform with BlendOp Max
float4 _SnowStampWin; // world x, z of the window's south-west corner, 1 / size

/// a world point to the deformation target's clip space (straight down, u east, v north)
float4 SnowStampClip(float3 ws)
{
    float2 uv = (ws.xz - _SnowStampWin.xy) * _SnowStampWin.z;
    float4 cs = float4(uv * 2 - 1, 0.5, 1);
#if UNITY_UV_STARTS_AT_TOP
    cs.y = -cs.y; // a render target's v = 0 is its first row, the top of clip space on these APIs
#endif
    return cs;
}

/// a stamp texel: `offset` the height off the snow (m, - below, + pushed up), `packed` and `worked` 0..1
half4 SnowStampColor(float offset, float packed, float worked)
{
    return half4(saturate(-offset / SNOW_DEFORM_HEIGHT), saturate(offset / SNOW_DEFORM_HEIGHT), saturate(packed), saturate(worked));
}

#endif
