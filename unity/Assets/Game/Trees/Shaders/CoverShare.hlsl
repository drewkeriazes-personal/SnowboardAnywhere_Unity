// U-46: the crown cover round a point (TS world/trees/coverShare.ts COVER_SHARE_GLSL), for the impostors' BUG-142 widening
// and the clumps' thinning. TreeCover binds the finest three cover levels, coarsest first, as _TreeCov0..2 (R the forest
// share, G the near forest, B the drawn trees where _TreeCovB says the level has them), with _TreeCovRect in Unity x, z
// (the pack rect less the WorldFrame origin; row 0 north, so v runs from the north edge), _TreeCovLod the mip for about
// 12 m and _TreeCovBlend the fade inside a level's edges. Before TreeCover binds, every rect is far off: no data.
#ifndef GAME_COVER_SHARE_INCLUDED
#define GAME_COVER_SHARE_INCLUDED

#include "ForestBare.hlsl"

Texture2D _TreeCov0, _TreeCov1, _TreeCov2;
SamplerState sampler_TreeCovLinearClamp;
float4 _TreeCovRect[3];
float3 _TreeCovLod, _TreeCovB;
float _TreeCovBlend;

float CovW(float2 p, float4 r) { float2 d = min(p - r.xy, r.zw - p); return smoothstep(0.0, _TreeCovBlend, min(d.x, d.y)); }
float2 CovUV(float2 p, float4 r) { return float2((p.x - r.x) / (r.z - r.x), (r.w - p.y) / (r.w - r.y)); }
// a level's crown cover: its B (the drawn trees) where it has them, else its forest share R (CoverShare.cs ShareOf, ShareOfB)
float LevelShare(float4 t, float hasB)
{
    float tt = saturate((t.r - 0.02) / 0.73);
    return hasB > 0.5 ? min(t.b * 0.6, 0.5) : tt * tt * (3.0 - 2.0 * tt) * 0.5;
}
// how much of p the bound levels cover (0: no data, so a 0 share can be told from none)
float CoverKnown(float2 p) { return max(CovW(p, _TreeCovRect[0]), max(CovW(p, _TreeCovRect[1]), CovW(p, _TreeCovRect[2]))); }
// crown cover 0..0.5 round p (Unity x, z), finest level first
float CoverShareAt(float2 p)
{
    float w2 = CovW(p, _TreeCovRect[2]);
    float f2 = w2 > 0.0 ? LevelShare(_TreeCov2.SampleLevel(sampler_TreeCovLinearClamp, CovUV(p, _TreeCovRect[2]), _TreeCovLod.z), _TreeCovB.z) : 0.0;
    if (w2 >= 1.0) return f2;
    float w1 = CovW(p, _TreeCovRect[1]);
    float f1 = w1 > 0.0 ? LevelShare(_TreeCov1.SampleLevel(sampler_TreeCovLinearClamp, CovUV(p, _TreeCovRect[1]), _TreeCovLod.y), _TreeCovB.y) : 0.0;
    if (w1 >= 1.0) return lerp(f1, f2, w2);
    float w0 = CovW(p, _TreeCovRect[0]);
    float f0 = w0 > 0.0 ? LevelShare(_TreeCov0.SampleLevel(sampler_TreeCovLinearClamp, CovUV(p, _TreeCovRect[0]), _TreeCovLod.x), _TreeCovB.x) : 0.0;
    float f = f0 * w0, c = w0;
    f = lerp(f, f1, w1); c = lerp(c, 1.0, w1);
    f = lerp(f, f2, w2); c = lerp(c, 1.0, w2);
    return c > 1e-4 ? f / c : 0.0;
}

// BUG-142 (TS materials.ts fatTree): far off an impostor widens up to 2.5 times by 2500 m, but where the least crown cover at
// the tree and 15 m round it is open only to 1.75, so the trees along a run or a glade keep its cut line; no cover data is
// not an opening; a leafless crown is see-through, so it widens by its opacity's share of that
float TreeFatAt(float3 o, float d)
{
    float k = smoothstep(400.0, 2500.0, d);
    if (k > 0.0)
    {
        float2 p = o.xz, e = float2(15.0, 0.0);
        float c = min(CoverShareAt(p), min(min(CoverShareAt(p + e), CoverShareAt(p - e)), min(CoverShareAt(p + e.yx), CoverShareAt(p - e.yx))));
        k *= lerp(1.0, lerp(0.5, 1.0, smoothstep(0.02, 0.08, c)), CoverKnown(p));
    }
    return 1.0 + 1.5 * k * lerp(1.0, BARE_OPACITY, _ForestBare);
}

#endif
