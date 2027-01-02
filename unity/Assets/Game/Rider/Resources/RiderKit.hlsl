// The textured rider's surface (RiderSnow.shader with _RIDER_KIT; the materials are RiderKit.cs's): one texture set for the
// whole kit, built by tools/rider_model (kit_bake.py). Its colour is the cloth's fixed one, and alpha how much of the
// outfit's colour is added to it (seams, folds and stitching in both), so an edge between the two never fringes and the
// stitching reads the same in white and in black; the tabs and marks add the accent colour instead. A small tiled map puts
// the weave, or the grain of leather and moulded plastic, over the baked normal; its mips fade it out with distance.
//
// Lit's own per-material buffer is kept so the SRP Batcher batches the rider: _SpecColor is the accent, _DetailAlbedoMap_ST.x
// how often the tiled map repeats, _ClearCoatMask 1 for a rider indoors (no wind, no snow).
#ifndef SNOWBOARDANYWHERE_RIDER_KIT
#define SNOWBOARDANYWHERE_RIDER_KIT

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

// the wind's mask and the snow's cover are for a rider outdoors; RiderSnow.mat leaves this at 1
#define RIDER_OUTDOORS (1 - _ClearCoatMask)

// a menu rider fading in or out (AttractGhosts.cs): the outfit colour's alpha as the share of his pixels drawn, a dither that
// keeps him opaque, so his far side never shows through. Everyone else's alpha is 1, which draws them all
void RiderFade(float4 positionCS)
{
    if (InterleavedGradientNoise(positionCS.xy, 0) >= _BaseColor.a) discard;
}

static const half KIT_DETAIL = 0.8; // of the tiled map's slope; tools/rider_model/render_rider.py has the same number

// a person's second tone (RiderRigPeople.cs): x is how far into it, 0.5 on its edge, which is drawn a pixel wide at any
// distance, and y how dark it is against the colour picked; (0, 0) is one colour all over
half RiderTone(float2 tone)
{
    float inside = saturate((tone.x - 0.5) / max(fwidth(tone.x), 1e-4) + 0.5);
    return lerp(1, tone.y, tone.x > 0.01 ? inside : 0);
}

// RiderKit_Mask: r occlusion, g smoothness, b 0 grain .. 0.5 neither .. 1 weave, a the accent's share. Returns the occlusion
half RiderKitSurface(float2 uv, inout SurfaceData s, float2 tone)
{
    half4 cloth = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
    half4 mask = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uv);
    half4 tile = SAMPLE_TEXTURE2D(_DetailNormalMap, sampler_DetailNormalMap, uv * _DetailAlbedoMap_ST.x) * 2 - 1;
    s.albedo = cloth.rgb + cloth.a * lerp(_BaseColor.rgb * RiderTone(tone), _SpecColor.rgb, mask.a);
    // the lens is the one slot with any metal: it shines as RiderView.SetLens says, everything else as its mask
    s.smoothness = lerp(mask.g, _Smoothness, saturate(cloth.a) * step(0.01, _Metallic));
    s.metallic = _Metallic * cloth.a; // the lens; the goggles' frame is not
    half kind = mask.b * 2 - 1;
    half2 n = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv)).xy;
    n += KIT_DETAIL * (tile.xy * max(kind, 0) + tile.zw * max(-kind, 0));
    s.normalTS = half3(n, sqrt(max(0.01, 1 - dot(n, n))));
    return mask.r;
}

#endif
