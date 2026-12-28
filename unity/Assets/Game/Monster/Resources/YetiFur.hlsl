// The yeti's hide, undercoat and long hair (YetiFur.shader). His coat is polygons, not strands: a short undercoat of shells
// close to the hide (Lengyel et al. 2001, "Real-Time Fur over Arbitrary Surfaces") and thousands of locks on cards over it,
// both cut out by alpha to coverage, so nothing blends or needs sorting. tools/yeti_model/build_yeti.py writes the vertices:
//     colour      rgb the square root of the albedo (linear), a the occlusion
//     UV0         the lock atlas, the undercoat's strands or the hide's creases
//     UV1         hair: x how far up it (0 root, 1 tip), y its length (m). hide: x smoothness, y how much relief
//     UV2         x a random share per lock, y the part of him it hangs on (YetiHair.Parts) + 0.99 * the snow it holds
// Every pass moves the hair with the same YetiVertex, so the shadow and the depth lie where the colour does.
#ifndef SNOWBOARDANYWHERE_YETI_FUR
#define SNOWBOARDANYWHERE_YETI_FUR

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"

#if defined(_COAT) || defined(_LOCKS)
#define YETI_HAIR
#endif

TEXTURE2D(_Locks); SAMPLER(sampler_Locks);
TEXTURE2D(_Strands); SAMPLER(sampler_Strands);
TEXTURE2D(_Hide); SAMPLER(sampler_Hide);

// each part's lag (YetiHair, world, a share of a lock's length), 0..1 how far he is out on the snow (what his coat
// carries, and its light on him), his own clock (s)
float4 _YetiLag[6];
float _YetiSnow;
float _YetiTime;
float _YetiSpeck; // 1 while he is drawn as a speck (YetiWarmUp): the hair moves in metres, which his scale does not shrink

// how far a lock's tip sags, and stirs in still air, as a share of its length
static const float SAG = 0.42, STIR = 0.035, FLUTTER = 0.16;
static const float3 SNOW = float3(0.83, 0.86, 0.94); // the terrain's typical snow (RiderSnowCover.hlsl)
// the sun is asked for this far toward it from the hair (m), so a lock is not in the shadow of the one it lies on
static const float SHADOW_LIFT = 0.07;
// out on the snow light comes at him from the whole sky and field and scatters on between his hairs, so in the fill the
// gaps and roots darken him less than in the sun, and he stays readable below the tone curve's toe (taste calls)
static const float FILL_HAIR = 1.25, FILL_HIDE = 1.8;
static const float RELIEF = 0.006, HIDE_TILE = 0.16; // m: the hide's creases, and a repeat of their texture

struct YetiAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
    float2 hair : TEXCOORD1;
    float2 lock_ : TEXCOORD2;
};

struct YetiVaryings
{
    float4 positionCS : SV_POSITION;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
    float4 hair : TEXCOORD1; // UV1, the lock's random share, the snow it holds
    float3 positionWS : TEXCOORD2;
    float4 normalWS : TEXCOORD3; // w: the fog
    float4 tangentWS : TEXCOORD4;
};

YetiVaryings YetiVertex(YetiAttributes v)
{
    YetiVaryings o;
    float3 p = TransformObjectToWorld(v.positionOS.xyz);
    float3 n = TransformObjectToWorldNormal(v.normalOS);
    float3 along = 0;
#ifdef YETI_HAIR
    float t = v.hair.x, reach = t * t * v.hair.y * (1 - _YetiSpeck);
    float3 lag = _YetiLag[clamp((int)v.lock_.y, 0, 5)].xyz;
    // the breeze and the shiver of his own speed; the phase is per lock, so neighbours do not move as one sheet
    float w = _YetiTime, own = v.lock_.x * 6.2832;
    float3 stir = float3(sin(w * 2.1 + own + p.x * 1.7), 0, sin(w * 1.7 + own * 1.3 + p.z * 1.9));
    float3 shiver = float3(sin(w * 17 + own * 3), sin(w * 13 + own * 5), sin(w * 15 + own * 7)) * length(lag);
    float3 bend = float3(0, -SAG, 0) + lag + STIR * stir + FLUTTER * shiver;
    bend -= n * min(dot(bend, n), 0); // never into him
    along = bend * reach;
    // it swings about its root, so what it goes sideways it loses in reach
    along -= n * (0.35 * reach * saturate(dot(along, along) / max(reach * reach, 1e-8)));
#endif
    p += along;
    o.positionWS = p;
    o.positionCS = TransformWorldToHClip(p);
    o.color = v.color;
    o.uv = v.uv;
    o.hair = float4(v.hair, v.lock_.x, saturate(frac(v.lock_.y) / 0.99) * _YetiSnow);
    o.normalWS = float4(n, ComputeFogFactor(o.positionCS.z));
    o.tangentWS = float4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());
    return o;
}

// the hair's coverage at a fragment, 0.5 its edge; the lock texture's other channels come with it
float YetiCoverage(YetiVaryings i, out float4 map)
{
#if defined(_LOCKS)
    map = SAMPLE_TEXTURE2D(_Locks, sampler_Locks, i.uv);
    return saturate(map.a * 1.35);
#elif defined(_COAT)
    map = SAMPLE_TEXTURE2D(_Strands, sampler_Strands, i.uv);
    return saturate(0.5 + 2.5 * (map.r - 0.9 * i.hair.x)); // a strand is there up to its own height
#else
    map = 0;
    return 1;
#endif
}

float YetiCut(YetiVaryings i, out float4 map)
{
    float a = YetiCoverage(i, map);
#ifdef YETI_HAIR
    a = AlphaClip(a, 0.5);
#endif
    return a;
}

struct YetiSurface
{
    float3 albedo, fill, normal, along, view; // fill: the albedo the ambient sees, its occlusion in it
    float smooth, occlusion, thin, isHair;
};

// one light on him: wrapped into the hair, its two highlights down the strands (Kajiya and Kay 1989, a white one off the
// surface and a wide one tinted by the hair) and the glow through thin tips toward it; plain on the hide
float3 YetiLight(YetiSurface s, float3 toLight, float3 light)
{
    float facing = dot(s.normal, toLight);
    float3 h = SafeNormalize(toLight + s.view);
#ifdef YETI_HAIR
    float wrapped = saturate((facing + 0.35) / 1.35);
    float along = dot(s.along, h), off = sqrt(saturate(1 - along * along));
    float3 shine = (0.05 * pow(off, 60) + 0.35 * s.albedo * pow(off, 14)) * wrapped;
    float through = pow(saturate(dot(-s.view, toLight)), 3) * s.thin;
    return light * (s.albedo * wrapped * wrapped + shine * s.smooth + s.albedo * through * 1.1);
#else
    float gloss = exp2(1 + 9 * s.smooth), lit = saturate(facing);
    float fresnel = 0.04 + 0.96 * pow(1 - saturate(dot(s.view, h)), 5);
    return light * lit * (s.albedo + fresnel * (gloss + 2) / 8 * pow(saturate(dot(s.normal, h)), gloss));
#endif
}

float3 HideNormal(YetiVaryings i, float3 n)
{
    const float e = 1.0 / 512;
    float h = SAMPLE_TEXTURE2D(_Hide, sampler_Hide, i.uv).r;
    float2 slope = float2(SAMPLE_TEXTURE2D(_Hide, sampler_Hide, i.uv + float2(e, 0)).r,
        SAMPLE_TEXTURE2D(_Hide, sampler_Hide, i.uv + float2(0, e)).r) - h;
    slope *= 0.55 * i.hair.y * RELIEF / (e * HIDE_TILE);
    float3 across = SafeNormalize(i.tangentWS.xyz), up = cross(n, across) * i.tangentWS.w;
    return normalize(n - slope.x * across - slope.y * up);
}

float4 YetiFragment(YetiVaryings i) : SV_Target
{
    float4 map;
    float cover = YetiCut(i, map);
    YetiSurface s;
    float3 n = normalize(i.normalWS.xyz);
    s.view = GetWorldSpaceNormalizeViewDir(i.positionWS);
    s.albedo = i.color.rgb * i.color.rgb;
    s.occlusion = i.color.a;
#ifdef YETI_HAIR
    float t = i.hair.x;
    #ifdef _LOCKS
    float shade = (0.42 + 0.95 * map.r) * (0.58 + 0.45 * map.g), root = 0.34 + 0.68 * pow(saturate(t), 0.7);
    #else
    float shade = 0.55 + 0.45 * map.g, root = 0.24 + 0.42 * t;
    #endif
    s.occlusion = 0.3 + 0.7 * s.occlusion;
    float3 open = s.albedo * (0.45 + 0.9 * shade * root) * s.occlusion * FILL_HAIR;
    s.albedo *= shade * root * s.occlusion;
    // snow lies on what looks up and clings to the ends
    float snow = saturate((i.hair.w * (0.35 + 0.65 * t) * (0.45 + 0.75 * saturate(n.y)) - 0.62 + 0.5 * map.r) * 3) * 0.85;
    s.albedo = lerp(s.albedo, SNOW * (0.6 + 0.4 * root), snow);
    s.occlusion *= 0.55 + 0.45 * root;
    s.fill = lerp(s.albedo * s.occlusion, lerp(open, s.albedo, snow), _YetiSnow);
    s.along = SafeNormalize(cross(n, i.tangentWS.xyz) * i.tangentWS.w + n * (map.r - 0.5) * 0.3);
    s.normal = n;
    s.smooth = (1 - snow) * i.color.a;
    s.thin = saturate(t * 1.2 - 0.2) * (1 - 0.6 * snow);
#else
    s.normal = HideNormal(i, n);
    s.along = 0;
    s.smooth = i.hair.x;
    s.thin = 0;
    s.albedo *= 0.4 + 0.6 * s.occlusion;
    s.fill = s.albedo * lerp(s.occlusion, FILL_HIDE, _YetiSnow);
#endif
    InputData inputData = (InputData)0; // the name the light loop's macros read
    inputData.positionWS = i.positionWS;
    inputData.normalWS = s.normal;
    inputData.viewDirectionWS = s.view;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);

    Light sun = GetMainLight();
    float3 at = i.positionWS;
#ifdef YETI_HAIR
    at += sun.direction * SHADOW_LIFT;
#endif
#if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
    sun = GetMainLight(ComputeScreenPos(i.positionCS), at, 1);
#else
    sun = GetMainLight(TransformWorldToShadowCoord(at), at, 1);
#endif
    sun.color *= MountainSun(at);
    float ao = 1;
#if defined(_SCREEN_SPACE_OCCLUSION)
    // the darker of it and his own, as URP has it, but his own is in the fill
    ao = min(1, SampleAmbientOcclusion(inputData.normalizedScreenSpaceUV) / max(s.occlusion, 0.05));
#endif
    float3 col = s.fill * SampleSH(s.normal) * ao;
    col += YetiLight(s, sun.direction, sun.color * sun.shadowAttenuation * lerp(1, s.occlusion, 0.5));
#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
    #if USE_CLUSTER_LIGHT_LOOP
    for (uint k = 0; k < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); k++)
    {
        Light far_ = GetAdditionalLight(k, i.positionWS, half4(1, 1, 1, 1));
        col += YetiLight(s, far_.direction, far_.color * far_.shadowAttenuation);
    }
    #endif
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light lamp = GetAdditionalLight(lightIndex, at, half4(1, 1, 1, 1));
        col += YetiLight(s, lamp.direction, lamp.color * lamp.distanceAttenuation * lamp.shadowAttenuation);
    LIGHT_LOOP_END
#endif
    return float4(MixFog(col, i.normalWS.w), cover);
}

#endif
