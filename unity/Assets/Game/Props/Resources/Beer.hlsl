// A mug of beer in the gear room (BeerMug.cs): the shape is real, the light is cel: every lamp falls in hard steps, and a highlight
// is on or off. Everything is worked out from the place in the mug's own space (m, the yeti's size), so it needs no textures.
#ifndef SNOWBOARDANYWHERE_BEER
#define SNOWBOARDANYWHERE_BEER

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

CBUFFER_START(UnityPerMaterial)
float _Head; // 1 the foam, 0 the beer
CBUFFER_END

struct BeerAttributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
struct BeerVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS : TEXCOORD1;
    float3 own : TEXCOORD2;
    float3 ownView : TEXCOORD3; // to the eye, in the mug's space
};

BeerVaryings BeerVertex(BeerAttributes v)
{
    BeerVaryings o;
    o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TransformObjectToWorldNormal(v.normalOS);
    o.own = v.positionOS.xyz;
    o.ownView = TransformWorldToObject(GetCameraPositionWS()) - v.positionOS.xyz;
    return o;
}

float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

// a hard edge at `at`, a pixel wide whatever the distance
half Step(float at, float x, float w) { return smoothstep(at - w, at + w, x); }
half Edge(float at, float x) { return Step(at, x, max(fwidth(x), 1e-4)); }

struct Cel { half3 diffuse, glint; };

// the lamps in three steps, and their glints with a hard rim; `tight` how small a glint is
Cel CelLight(float3 positionWS, float4 positionCS, float3 n, float3 view, float tight)
{
    Cel c;
    c.diffuse = SampleSH(n);
    c.glint = 0;
    float soft = max(length(fwidth(n)), 1e-3); // a step's edge: out here, since the loop may not take derivatives
    InputData inputData = (InputData)0; // the name the light loop's macros read
    inputData.positionWS = positionWS;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
#if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light l = GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1));
        half3 light = l.color * l.distanceAttenuation * l.shadowAttenuation;
        float facing = dot(n, l.direction) * 0.5 + 0.5;
        c.diffuse += light * (0.16 + 0.34 * Step(0.48, facing, soft * 0.5) + 0.38 * Step(0.76, facing, soft * 0.5));
        float shine = saturate(dot(n, SafeNormalize(l.direction + view)));
        c.glint += light * Step(tight, shine, soft * 0.1);
    LIGHT_LOOP_END
#endif
    return c;
}

// the lamps' colour kept, their sum held where the picture still has steps in it
half3 Held(half3 light) { half m = max(light.r, max(light.g, light.b)); return light * (min(m, 1.05) / max(m, 1e-3)); }

// ---------------------------------------------------------------- the beer

// one sheet of bubbles rising in threads: (pale, dark rim) at `at`, metres round the glass and up it
half2 Threads(float2 at, float wide, float speed, float few)
{
    float column = floor(at.x / wide), luck = Hash(float2(column, few));
    if (luck > few) return 0;
    float gap = wide * lerp(0.75, 1.5, Hash(float2(column, 3.1)));
    float rise = at.y - _Time.y * speed * lerp(0.7, 1.3, Hash(float2(column, 7.7)));
    float row = floor(rise / gap), one = Hash(float2(column, row));
    float grown = saturate((at.y + 0.15) / 0.26);
    float r = lerp(0.0016, 0.0046, grown) * lerp(0.6, 1.15, one) * (one > 0.18);
    float2 off = float2((frac(at.x / wide) - 0.5) * wide, (frac(rise / gap) - 0.5) * gap);
    off.x -= wide * 0.22 * (Hash(float2(row, column)) - 0.5) + 0.0016 * sin(at.y * 60 + luck * 30);
    float d = length(off), px = max(fwidth(at.y), 1e-4);
    half in_ = 1 - smoothstep(r - px, r + px, d), core = 1 - smoothstep(r * 0.66 - px, r * 0.66 + px, d);
    half shine = 1 - smoothstep(r * 0.30 - px, r * 0.30 + px, length(off - r * float2(-0.30, 0.34)));
    half fade = saturate(r / px); // under a pixel it goes, and does not glitter
    return half2(saturate(core * 0.35 + shine), in_ - core) * fade;
}

half3 BeerColor(BeerVaryings i, Cel cel, float3 n, float3 view)
{
    float facing = saturate(dot(n, view));
    float turn = atan2(i.own.z, i.own.x), up = i.own.y;
    // you look through more of it at the sides and low down
    float deep = 1 - facing * 0.75 + 0.30 * saturate(-up / 0.15) - 0.35 * saturate((up - 0.02) / 0.09);
    // the cut panels bend what is behind them: the bands run up and down in scallops, one a panel
    deep += 0.11 * cos(turn * 10) + 0.03 * sin(turn * 3 + up * 30);
    half3 c = lerp(half3(0.98, 0.56, 0.055), half3(0.86, 0.34, 0.018), Edge(0.34, deep));
    c = lerp(c, half3(0.52, 0.150, 0.008), Edge(0.72, deep));
    c = lerp(c, half3(1.0, 0.74, 0.22), 0.75 * (1 - Edge(-0.131, up))); // light caught in the foot
    float2 in_ = i.ownView.xz / max(length(i.ownView), 1e-3);
    float side = dot(in_, float2(-sin(turn), cos(turn)));
    half2 b = 0;
    b = max(b, Threads(float2(turn * 0.124, up), 0.0155, 0.050, 0.55));
    b = max(b, 0.8 * Threads(float2(turn * 0.124 - side * 0.035 + 0.3, up), 0.0110, 0.038, 0.45));
    b = max(b, 0.6 * Threads(float2(turn * 0.124 - side * 0.075 + 0.7, up), 0.0080, 0.030, 0.50));
    c = lerp(c, half3(1.0, 0.86, 0.50), b.x);
    c = lerp(c, c * half3(0.62, 0.48, 0.40), 0.75 * b.y);
    // it is lit through, by the fire and the window, more than on its face
    return c * (0.34 + 0.62 * Held(cel.diffuse));
}

// ---------------------------------------------------------------- the head

// bubbles packed side by side: (how far in from the wall between two, which one)
float2 Packed(float2 p)
{
    float2 cell = floor(p), f = frac(p);
    float a = 8, b = 8, id = 0;
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            float2 k = float2(x, y), at = k + 0.15 + 0.7 * float2(Hash(cell + k), Hash(cell + k + 19.7)) - f;
            float d = dot(at, at);
            if (d < a) { b = a; a = d; id = Hash(cell + k + 5.3); }
            else b = min(b, d);
        }
    return float2(sqrt(b) - sqrt(a), id);
}

half3 HeadColor(BeerVaryings i, Cel cel, float3 n)
{
    float turn = atan2(i.own.z, i.own.x), out_ = length(i.own.xz);
    float top = saturate(TransformWorldToObjectNormal(n).y);
    float2 at = top > 0.6 ? i.own.xz : float2(turn * 0.13, i.own.y);
    // big bubbles where it meets the beer, fine as cream above
    float low = saturate((0.128 - i.own.y) / 0.02) * (out_ < 0.13);
    float2 big = Packed(at / 0.0105), fine = Packed(at / 0.0048);
    float px = fwidth(at.x) + fwidth(at.y);
    half wall = (1 - smoothstep(0.05, 0.16, big.x)) * saturate(0.006 / px - 0.5) * lerp(0.30 * (big.y > 0.62), 1, low);
    wall = max(wall, 0.35 * (1 - smoothstep(0.06, 0.2, fine.x)) * saturate(0.0022 / px - 0.5));
    half3 c = lerp(half3(0.95, 0.88, 0.70), half3(0.93, 0.72, 0.38), low * 0.6);
    c *= lerp(1, half3(0.80, 0.66, 0.45), wall);
    half3 light = Held(cel.diffuse);
    half level = max(light.r, max(light.g, light.b));
    return c * lerp(half3(0.95, 0.72, 0.45), 1, saturate(level)) * (0.20 + 0.80 * light); // its shade is the beer's warmth
}

half4 BeerFragment(BeerVaryings i) : SV_Target
{
    float3 n = normalize(i.normalWS), view = GetWorldSpaceNormalizeViewDir(i.positionWS);
    Cel cel = CelLight(i.positionWS, i.positionCS, n, view, 0.995);
    return half4(_Head > 0.5 ? HeadColor(i, cel, n) : BeerColor(i, cel, n, view), 1);
}

// ---------------------------------------------------------------- the glass

half4 GlassFragment(BeerVaryings i) : SV_Target
{
    float3 n = normalize(i.normalWS), view = GetWorldSpaceNormalizeViewDir(i.positionWS);
    Cel cel = CelLight(i.positionWS, i.positionCS, n, view, 0.982);
    float rim = 1 - saturate(dot(n, view));
    half foot = 1 - Edge(-0.158, i.own.y), handle = Edge(0.1455, length(i.own.xz));
    // solid glass: clear face on, a dark line inside a pale one at its edge
    half pale = Edge(0.66, rim), dark = Edge(0.50, rim) - pale;
    half3 light = Held(cel.diffuse);
    half solid = max(foot, handle);
    half3 c = lerp(half3(0.70, 0.80, 0.76), half3(0.90, 0.97, 0.94), pale) * (0.25 + 0.85 * light);
    c = lerp(c, half3(0.16, 0.15, 0.12) * (0.3 + light), dark * solid);
    c = lerp(c, half3(0.90, 0.48, 0.10) * (0.3 + 0.6 * light), foot * (1 - pale) * 0.6); // the beer seen down in the foot
    half a = lerp(0.05, 0.16, solid) + 0.42 * pale + 0.38 * dark * solid + 0.30 * foot;
    half glint = saturate(max(cel.glint.r, max(cel.glint.g, cel.glint.b)) * 1.6);
    c = lerp(c, normalize(cel.glint + 0.35) * 1.75, glint);
    return half4(c, saturate(max(a, glint * 0.92)));
}

#endif
