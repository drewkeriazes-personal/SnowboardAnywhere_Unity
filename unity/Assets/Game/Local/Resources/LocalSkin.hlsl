// The local's skin, clothes and short hair (LocalSkin.shader), lit by the gear room's lamps. tools/local_model/build_local.py
// writes the vertices and the maps:
//     kit    colour: how much sky each point sees. UV0 the scene's atlas: _Color, _Normal, and _Mask (r occlusion, g smoothness,
//            b 0 grain .. 0.5 neither .. 1 weave, a skin)
//     hair   colour: rgb the square root of the albedo (linear), a how deep in the hair. UV0 the locks, root at the bottom
#ifndef SNOWBOARDANYWHERE_LOCAL_SKIN
#define SNOWBOARDANYWHERE_LOCAL_SKIN

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURE2D(_Color); SAMPLER(sampler_Color);
TEXTURE2D(_Normal); SAMPLER(sampler_Normal);
TEXTURE2D(_Mask); SAMPLER(sampler_Mask);
TEXTURE2D(_Weave); SAMPLER(sampler_Weave);
TEXTURE2D(_Locks); SAMPLER(sampler_Locks);

CBUFFER_START(UnityPerMaterial)
float _Weaves;
float _Metallic;
CBUFFER_END

// how far light creeps round skin past the edge of the lit side, red furthest: what keeps a face from looking like clay
static const half3 CREEP = half3(0.34, 0.13, 0.07);
// how far an eye used to the room takes a lamp's colour off a face: firelight alone would turn it orange
static const half USED_TO = 0.5;
// where the light starts to run out of screen (the room has no film curve): over it, colours close on 1 and keep their hue
static const half SHOULDER = 0.55;
static const half WEAVE = 0.8; // of the tiled map's slope, as the rider's (RiderKit.hlsl)
static const half HAIR_BRIGHT = 1.9; // the locks' picture is dark on average: the albedo is the vertices'

struct LocalAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
};

struct LocalVaryings
{
    float4 positionCS : SV_POSITION;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float3 normalWS : TEXCOORD2;
    float4 tangentWS : TEXCOORD3;
};

LocalVaryings LocalVertex(LocalAttributes v)
{
    LocalVaryings o;
    o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TransformObjectToWorldNormal(v.normalOS);
    o.tangentWS = float4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());
    o.color = v.color;
    o.uv = v.uv;
    return o;
}

half LocalCoverage(LocalVaryings i)
{
#ifdef _HAIR
    return saturate(SAMPLE_TEXTURE2D(_Locks, sampler_Locks, i.uv).a * 1.35);
#else
    return 1;
#endif
}

struct LocalSurface
{
    BRDFData brdf;
    float3 normal, view, along; // along: root to tip of a lock
    half3 albedo;
    half skin, gloss;
};

half3 LocalLight(LocalSurface s, Light l)
{
    half3 light = l.color * l.distanceAttenuation * l.shadowAttenuation;
    light = lerp(light, Luminance(light), USED_TO * s.skin);
    half facing = dot(s.normal, l.direction);
#ifdef _HAIR
    // Kajiya and Kay 1989, as the yeti's coat: a white highlight off the surface and a wide one in the hair's own colour
    half wrapped = saturate((facing + 0.3) / 1.3), along = dot(s.along, SafeNormalize(l.direction + s.view));
    half off = sqrt(saturate(1 - along * along));
    return light * wrapped * (s.albedo * wrapped + (0.035 * pow(off, 70) + 0.4 * s.albedo * pow(off, 16)) * s.gloss);
#else
    half lit = saturate(facing);
    half3 creep = s.skin * (saturate((facing + CREEP) / (1 + CREEP)) - lit);
    return light * (s.brdf.diffuse * (lit + creep) + lit * s.brdf.specular * DirectBRDFSpecular(s.brdf, s.normal, l.direction, s.view));
#endif
}

half4 LocalFragment(LocalVaryings i, bool front : SV_IsFrontFace) : SV_Target
{
    LocalSurface s = (LocalSurface)0;
    float3 n = normalize(i.normalWS), across = SafeNormalize(i.tangentWS.xyz), up = cross(n, across) * i.tangentWS.w;
    s.view = GetWorldSpaceNormalizeViewDir(i.positionWS);
    half occlusion, cover = 1, smoothness = 0.4, metallic = _Metallic;
#ifdef _HAIR
    half4 lock_ = SAMPLE_TEXTURE2D(_Locks, sampler_Locks, i.uv);
    cover = AlphaClip(saturate(lock_.a * 1.35), 0.5);
    occlusion = i.color.a;
    s.albedo = i.color.rgb * i.color.rgb * lock_.r * HAIR_BRIGHT * occlusion;
    s.along = SafeNormalize(up + n * (lock_.r - 0.5) * 0.3);
    s.normal = n;
    s.gloss = occlusion;
#else
    half4 mask = SAMPLE_TEXTURE2D(_Mask, sampler_Mask, i.uv), tile = SAMPLE_TEXTURE2D(_Weave, sampler_Weave, i.uv * _Weaves) * 2 - 1;
    half kind = mask.b * 2 - 1;
    half2 bump = UnpackNormal(SAMPLE_TEXTURE2D(_Normal, sampler_Normal, i.uv)).xy;
    bump += WEAVE * (tile.xy * max(kind, 0) + tile.zw * max(-kind, 0));
    n = front ? n : -n;
    s.normal = normalize(across * bump.x + up * bump.y + n * sqrt(max(0.01, 1 - dot(bump, bump))));
    s.albedo = SAMPLE_TEXTURE2D(_Color, sampler_Color, i.uv).rgb;
    s.skin = mask.a;
    occlusion = mask.r;
    smoothness = mask.g;
#endif
    half alpha = 1;
    InitializeBRDFData(s.albedo, metallic, 0, smoothness, alpha, s.brdf);

    InputData inputData = (InputData)0; // the name the light loop's macros read
    inputData.positionWS = i.positionWS;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
    half3 col = GlobalIllumination(s.brdf, SampleSH(s.normal), occlusion, i.positionWS, s.normal, s.view);
#if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        col += LocalLight(s, GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1))) * lerp(1, occlusion, 0.5);
    LIGHT_LOOP_END
#endif
    half most = max(col.r, max(col.g, col.b)), over = max(0, most - SHOULDER) / (1 - SHOULDER);
    col *= (min(most, SHOULDER) + (1 - SHOULDER) * (1 - exp(-over))) / max(most, 1e-4);
    return half4(col, cover);
}

#endif
