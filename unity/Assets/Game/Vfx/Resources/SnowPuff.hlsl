// Snow in the air as lit sprites: the board's spray and the ridges' blown snow (SnowParticles.shader) shade the same.
// Six-way lighting: tools/vfx/snow_puffs.py bakes how much light each puff lets through from each side. The light and the
// albedo are the terrain's (TerrainSnow.hlsl).
#ifndef SBA_SNOW_PUFF
#define SBA_SNOW_PUFF
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "../../Terrain/Shaders/TerrainNoise.hlsl"
#include "../../Terrain/Shaders/TerrainSnow.hlsl"

TEXTURE2D(_SA_PuffsA); SAMPLER(sampler_SA_PuffsA);
TEXTURE2D(_SA_PuffsB);
float4 _TerrainPackOrigin; // xy pack metres of Unity's x and z 0
float4 _SA_Sun;       // rgb the sun's light, over pi as URP's main light is; w 1 when it lights the falling flakes
float4 _SA_SunDir;    // xyz toward the sun
float4 _SA_Sky;       // rgb the sky's light, over pi
float4 _SA_Ridge;     // xy the wind over the ridges (m/s), z the snow it lifts, w the air's extinction (1/m)
float4 _SA_Blown;     // xy how far that wind has blown (m east, north), z in all

#define CLUMP 0
#define CLOUD 1
#define GRAINS 2
#define CHIP 3
#define SCATTERED 0.45        // sun that reaches a puff through the rest of the wall, a share of the sun
#define SKY_KEEP 0.55         // of the sky the snow under it misses, what the air just over it has back

// 0..1: the settled snow a gust lifts at pack xy, in patches the wind carries on (blown: m east and north so far)
float Gusting(float2 at, float2 blown) { return smoothstep(0.25, 0.7, vnoise(float3((at - blown) / 18.0, 0.5))); }

// how torn a ribbon of it is at p: vnoise on a plane, for half its price. It fills more of the screen than anything else here
float Streak(float2 p)
{
    float2 i = floor(p), f = p - i, u = f * f * (3.0 - 2.0 * f);
    float a = hash3(float3(i, 0.0)), b = hash3(float3(i + float2(1, 0), 0.0));
    float c = hash3(float3(i + float2(0, 1), 0.0)), d = hash3(float3(i + 1.0, 0.0));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// that snow in the light: sun 0..1 past what shades it, glow with the sun behind it
float3 LiftedSnow(float sun, float glow)
{
    return SNOW * (_SA_Sun.rgb * sun * (0.6 + 1.6 * glow + SCATTERED * SSS) + _SA_Sky.rgb * SkyTint(1.0));
}

#define HEADROOM 2.5          // how many times over the display's white sunlit snow in the air is

// thin snow in the air for Blend One OneMinusSrcAlpha. Tone mapped first and faded after, it lost what the tone map had
// clipped, so a thin veil only greyed the sky. A share a of it is still HEADROOM times as bright as that, up to white, and
// hides less than it adds, though not so little that many layers of it burn out. thin: its tint where thinnest
float4 Veil(float3 light, float a, float3 thin)
{
    float bright = 1.0 - pow(1.0 - saturate(a), HEADROOM);
    return float4(Display(light) * lerp(thin, 1.0, bright) * bright, lerp(a, bright, 0.5));
}

// a ribbon's middle turned to the eye about the wind: across it (unit), how side on it is seen, how far off, the sun's glow
struct Turned { float3 across; float square, dist, glow; };
Turned TurnToEye(float3 p, float2 way)
{
    Turned o;
    float3 q = p - _SA_CamPos.xyz, across;
    o.dist = length(q);
    across = cross(float3(way.x, 0.0, way.y), q / max(o.dist, 1e-3));
    o.square = length(across);
    o.across = across / max(o.square, 1e-3);
    o.glow = pow(saturate(dot(q / max(o.dist, 1e-3), _SA_SunDir.xyz)), 3.0);
    return o;
}

struct S2F
{
    float4 pos : SV_POSITION;
    float4 uv : TEXCOORD0;                     // xy within its tile, zw the quad's own -0.5..0.5
    nointerpolation float4 sun : TEXCOORD1;    // xyz toward the sun in the sprite's frame, w its glow
    nointerpolation float3 kind : TEXCOORD2;   // kind, tile, age as a share of its life
    float4 look : TEXCOORD3;                   // opacity, height over the snow (in soft edges), light left so far
                                               // down the wall, the sun past what shades it
    nointerpolation float3 sky : TEXCOORD4;
};

// the open sky over p, as the snow under it has it (TerrainSnow.hlsl skyVisibility, near)
float SkyOver(float3 p)
{
    float2 uv = (p.xz + _TerrainPackOrigin.xy - _TerrainAoRect.xy) / (_TerrainAoRect.zw - _TerrainAoRect.xy);
    float ao = SAMPLE_TEXTURE2D_LOD(_TerrainAo, sampler_TerrainAo, uv, 0).r;
    return all(uv == saturate(uv)) ? pow(max(ao, 1e-4), AO_POW) : 1.0;
}

// where the sun stands in a sprite turned to `along`, and how much the dust between glows with it behind
float4 SunInSprite(float3 q, float3 right, float3 up, float2 along)
{
    float3 s = _SA_SunDir.xyz;
    float2 flat = float2(dot(s, right), dot(s, up));
    float glow = pow(saturate(dot(normalize(q), s)), 3.0);  // snow dust scatters most of the light forward
    return float4(dot(flat, along), dot(flat, float2(-along.y, along.x)), -dot(s, _SA_CamFwd.xyz), glow);
}

// the sheets' tile for a seed, at corner c
float2 TileUv(float seed, float2 c)
{
    uint tile = (uint)(frac(seed * 37.0) * 16.0);
    return (float2(tile % 4, tile / 4) + float2(c.x + 0.5, 0.5 - c.y)) * 0.25;
}

float4 Frag(S2F i) : SV_Target
{
    uint kind = (uint)i.kind.x;
    float4 A = SAMPLE_TEXTURE2D(_SA_PuffsA, sampler_SA_PuffsA, i.uv.xy);
    float4 B = SAMPLE_TEXTURE2D(_SA_PuffsB, sampler_SA_PuffsA, i.uv.xy);
    float3 s = i.sun.xyz, w = s * s;
    float glow = i.sun.w, a, lit, sky;
    if (kind == CLOUD || kind == CLUMP)
    {
        // an old puff is haze: no edge of its own
        float2 q = i.uv.zw * 2.0;
        a = lerp(A.a, saturate(1.0 - dot(q, q)) * (0.25 + 0.75 * A.a), saturate(i.kind.z * 2.0));
        // six-way lighting: how much of the sun gets through from the sides it stands on
        lit = w.x * (s.x > 0.0 ? A.r : A.g) + w.y * (s.y > 0.0 ? A.b : B.r) + w.z * (s.z > 0.0 ? B.g : B.b);
        // thin snow lets a sun behind it through and glows; thick snow keeps it
        lit = lit * (1.1 + 2.2 * glow * (1.0 - 0.8 * A.a)) * i.look.z;
        sky = 0.95 + 0.4 * A.b;
    }
    else if (kind == GRAINS)
    {
        a = B.a;
        // each grain is its own small crystal: now and then one flashes
        float2 cell = floor(i.uv.zw * 7.0);
        float turn = frac(sin(dot(cell, float2(12.99, 78.23)) + i.kind.y * 311.7) * 43758.5);
        lit = 1.0 + 0.9 * glow + 5.0 * pow(saturate(sin(_SA_CamPos.w * (5.0 + 9.0 * turn) + turn * 60.0)), 40.0);
        sky = 1.1;
    }
    else
    {
        // a chip: a sliver with two faces, one of which catches the sun now and then as it tumbles
        float2 q = i.uv.zw * 2.0;
        a = saturate(min(1.0 - abs(q.x) - 0.5 * q.y, q.y + 0.5 + 0.7 * (i.kind.y - 0.5) * q.x) * 4.0);
        float turn = sin(_SA_CamPos.w * (9.0 + 14.0 * i.kind.y) + i.kind.y * 40.0);
        lit = (q.x + q.y * 0.5 > 0.2 * turn ? 1.0 : 0.75) + 6.0 * pow(saturate(turn), 24.0) + 1.5 * glow;
        sky = 1.0;     // as bright as the snow behind it, and brighter when it flashes
    }
    a *= i.look.x * smoothstep(0.0, 1.0, i.look.y);
    clip(a - 0.004);
    // the terrain's snow in the terrain's light: its albedo, its blue where the sun has come through snow, its tint in shade
    float3 sun = _SA_Sun.rgb * (lit + SCATTERED * i.look.z * SSS);
    float3 c = SNOW * (sun * i.look.w + i.sky * sky * (0.5 + 0.5 * i.look.z));
    return float4(Display(c), a);
}
#endif
