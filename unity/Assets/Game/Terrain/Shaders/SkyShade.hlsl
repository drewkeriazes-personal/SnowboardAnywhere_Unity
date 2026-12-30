// The sky that what stands on the snow hides from it, off the sky's fill alone and never off the sun: the rider, worked out
// here from his limbs and board; the trees, from the shade map's second channel (Trees/TreeShade.cs); and what is built, from
// a picture round the camera. The formulas are SkyShade.cs's and RiderShade.cs's (Sky/Model), which say what they mean.
// Needs TerrainTerms.hlsl.
#ifndef SBA_SKY_SHADE
#define SBA_SKY_SHADE

TEXTURE2D_ARRAY(_TerrainShade); SAMPLER(sampler_TerrainShadeLinearClamp);
float4 _TerrainShadeRect[3]; // per layer: centre x, y, half-width, 1 once drawn
float _SkyShadeTrees;        // 1 with the trees' shade on
TEXTURE2D(_SkyShadeBuilt);   // square root of the share, north up
float4 _SkyShadeBuiltAt;     // pack south-west corner, 1 / width, 1 when on
float4 _SkyShadeRider;       // his middle (Unity world), w: 1 when on
float4 _SkyShadeLimb[20];    // an end and the radius, then the other end; from his middle
float4 _SkyShadePlate[6];    // a board's middle (from his), then how far it reaches along and across
float _SkyShadePlates;
float _SkyShadeStrength;     // how many times life a faint shade is drawn under a grey sky
float _SunDiffuse;           // 0 in the sun, 1 where light comes from all round and nothing casts a shadow, between under a deck

#define SKY_RIDER_REACH 6.0
#define SKY_RIDER_FADE 3.6
#define SKY_BLUR 0.6
#define SKY_DARK 0.75
#define SKY_SOFT 0.04
#define SKY_RESTS 0.05
#define SKY_STANDS 0.15
// m from the camera the trees' shade fades out over: past it a patch is under the map's texel in a pixel
#define SKY_TREES_FROM 250.0
#define SKY_TREES_TO 400.0

// how much of a layer covers p: none until drawn, easing out over its edge's last 6 %
float shadeCov(float2 p, float4 r)
{
    if (r.w <= 0.0) return 0.0;
    float2 d = r.z - abs(p - r.xy);
    return smoothstep(0.0, r.z * 0.06, min(d.x, d.y));
}
float2 shadeAt(float2 p, float4 r, float layer)
{
    return SAMPLE_TEXTURE2D_ARRAY_LOD(_TerrainShade, sampler_TerrainShadeLinearClamp, (p - r.xy) / (2.0 * r.z) + 0.5, layer, 0).rg;
}

float SkyAtan(float y, float x) { return x > 0.0 ? atan(y / x) : PI + (x < 0.0 ? atan(y / x) : -0.5 * PI); } // y at least 0

float3 PlateCorner(float3 c, float3 up) { return normalize(c + up * max(0.0, SKY_SOFT - dot(c, up))); }
float PlateEdge(float3 a, float3 b, float3 up)
{
    float3 turn = cross(a, b);
    float s = length(turn);
    return SkyAtan(s, dot(a, b)) * dot(turn, up) / max(s, 1e-6);
}
float SkyPlate(float3 m, float3 up, float3 along, float3 across)
{
    float3 a = PlateCorner(m - along - across, up), b = PlateCorner(m + along - across, up);
    float3 c = PlateCorner(m + along + across, up), d = PlateCorner(m - along + across, up);
    float sum = PlateEdge(a, b, up) + PlateEdge(b, c, up) + PlateEdge(c, d, up) + PlateEdge(d, a, up);
    return abs(sum) / TWO_PI;
}
float PlateNearest(float3 m, float3 reach) { return clamp(-dot(m, reach) / max(dot(reach, reach), 1e-6), -1.0, 1.0); }
// how far a plate stands clear over the point: one that lies on the snow or in it hides nothing from the snow drawn over it
float PlateOver(float3 m, float3 up, float3 along, float3 across)
{
    float3 at = m + along * PlateNearest(m, along) + across * PlateNearest(m, across);
    return smoothstep(SKY_RESTS, SKY_STANDS, dot(at, up));
}

float SkyLimb(float3 a, float3 b, float3 up, float radius)
{
    a += up * max(0.0, -dot(a, up));
    b += up * max(0.0, -dot(b, up));
    float3 way = b - a;
    float len = max(length(way), 1e-4);
    way /= len;
    float s0 = dot(a, way), s1 = s0 + len;
    float3 foot = a - way * s0;
    float off = max(length(foot), radius), off2 = off * off;
    float d0 = off2 + s0 * s0, d1 = off2 + s1 * s1;
    float turned = SkyAtan(off * len, off2 + s0 * s1);
    float sum = dot(foot, up) * ((s1 / d1 - s0 / d0) / (2.0 * off2) + turned / (2.0 * off2 * off))
        - dot(way, up) * (1.0 / d1 - 1.0 / d0) * 0.5;
    return saturate(2.0 / PI * radius * off * sum);
}

float PlateWithin(float3 hit, float3 reach, float soft)
{
    float len = max(length(reach), 1e-4);
    return saturate((len - abs(dot(hit, reach)) / len) / soft + 0.5);
}
// how far a plate (m its middle, from the snow's point) stands before a point of a limb
float SkyBehind(float3 m, float3 up, float3 along, float3 across, float3 to, float radius)
{
    m += up * max(0.0, SKY_SOFT - dot(m, up));
    float3 face = cross(along, across);
    float into = dot(to, face), at = dot(m, face) / (abs(into) < 1e-6 ? 1e-6 : into);
    if (at <= 0.0 || at >= 1.0) return 0.0;
    float3 hit = to * at - m;
    float soft = 2.0 * (SKY_BLUR * radius * at + 0.001);
    return PlateWithin(hit, along, soft) * PlateWithin(hit, across, soft);
}

// the share of the sky the rider hides from the snow at p (from his middle), facing up
float RiderSky(float3 p, float3 up)
{
    float board = 0.0, open = 1.0, over[2] = { 0.0, 0.0 };
    int plates = (int)_SkyShadePlates;
    [unroll] for (int k = 0; k < 2; k++)
    {
        if (k >= plates) break;
        float3 m = _SkyShadePlate[k * 3].xyz - p, along = _SkyShadePlate[k * 3 + 1].xyz, across = _SkyShadePlate[k * 3 + 2].xyz;
        over[k] = PlateOver(m, up, along, across);
        [branch] if (over[k] > 0.0) board += over[k] * SkyPlate(m, up, along, across);
    }
    [loop] for (int i = 0; i < 10; i++)
    {
        float4 a = _SkyShadeLimb[i * 2];
        float3 from = a.xyz - p, to = _SkyShadeLimb[i * 2 + 1].xyz - p;
        float share = SkyLimb(from, to, up, a.w), hidden = 0.0;
        [unroll] for (int j = 0; j < 2; j++)
        {
            [branch] if (over[j] <= 0.0) continue;
            float3 m = _SkyShadePlate[j * 3].xyz - p, along = _SkyShadePlate[j * 3 + 1].xyz, across = _SkyShadePlate[j * 3 + 2].xyz;
            hidden += 0.5 * over[j] * (SkyBehind(m, up, along, across, lerp(from, to, 0.25), a.w)
                + SkyBehind(m, up, along, across, lerp(from, to, 0.75), a.w));
        }
        open *= 1.0 - share * (1.0 - min(1.0, hidden));
    }
    return (1.0 - saturate(1.0 - board) * open) * (1.0 - smoothstep(SKY_RIDER_FADE, SKY_RIDER_REACH, length(p)));
}

// What is left of the sky's fill at a point of snow (Unity world, its pack x and y, the ground's normal). stand: the forest's
// share there, whose own dimming the snow has already, so a closed stand gets no patches on top
float SkyLeft(float3 ws, float2 pxy, float3 up, float stand)
{
    if (!TERM_ON(TERM_SKY_SHADE)) return 1.0;
    float left = 1.0;
    [branch] if (_SkyShadeTrees > 0.0 && stand < 0.99)
    {
        float k = shadeCov(pxy, _TerrainShadeRect[0]) * (1.0 - smoothstep(SKY_TREES_FROM, SKY_TREES_TO, distance(ws, _WorldSpaceCameraPos)));
        [branch] if (k > 0.0)
        {
            float s = shadeAt(pxy, _TerrainShadeRect[0], 0.0).g;
            left -= s * s * k * saturate(1.0 - stand); // the crowns' own darkness is in the map
        }
    }
    float2 uv = (pxy - _SkyShadeBuiltAt.xy) * _SkyShadeBuiltAt.z;
    float2 rim = min(uv, 1.0 - uv);
    float inside = min(rim.x, rim.y);
    [branch] if (_SkyShadeBuiltAt.w > 0.0 && inside > 0.0)
    {
        float s = SAMPLE_TEXTURE2D_LOD(_SkyShadeBuilt, sampler_LinearClamp, uv, 0).r;
        left *= 1.0 - SKY_DARK * s * s * smoothstep(0.0, 0.1, inside);
    }
    float3 p = ws - _SkyShadeRider.xyz;
    [branch] if (_SkyShadeRider.w > 0.0 && dot(p, p) < SKY_RIDER_REACH * SKY_RIDER_REACH) left *= 1.0 - SKY_DARK * RiderSky(p, up);
    float hidden = 1.0 - left, strength = _SunDiffuse > 0.0 ? _SkyShadeStrength : 1.0; // in the sun, as in life
    return 1.0 - strength * hidden / (1.0 + max(0.0, strength - 1.0) * hidden / SKY_DARK); // SkyShade.Drawn
}

#endif
