// The drawn trees' shadows on the snow past the real shadow map (port of TS terrain/TerrainMaterial.ts treeShadeMap and
// treeShadow): the shade map (Trees/TreeShade.cs, each tree's own shadow in three nested squares round the camera), and
// where it does not reach the 4 m map of where trees stand (Trees/TreeCover.cs), stepped toward the sun. Pack metres
// (x east, y north); directions in the TS frame. Needs TerrainSnow.hlsl's covW and covUV.
#ifndef TERRAIN_TREE_SHADE_INCLUDED
#define TERRAIN_TREE_SHADE_INCLUDED

TEXTURE2D_ARRAY(_TerrainShade); SAMPLER(sampler_TerrainShadeLinearClamp);
float4 _TerrainShadeRect[3]; // per layer: centre x, y, half-width, 1 once drawn
float _TerrainShadeTexel;    // the finest layer's texel (m)
float2 _TerrainShadeNear;    // m from the camera: the map fades in, full (the real shadow map's end)
float2 _TerrainTreeEnd;      // m, horizontal: where the drawn trees end, and their shadows with them
TEXTURE2D(_TerrainTreeMap); SAMPLER(sampler_TerrainTreeMap);
float4 _TerrainTreeMapRect;
float _TerrainTreeMapSize, _TerrainTreeShadowH;

#define TREE_SHADOW_MAX 48.0 // m: the 8 steps stay about a 4 m texel apart

// how much of a layer covers p: none until drawn, easing out over its edge's last 6 %
float shadeCov(float2 p, float4 r)
{
    if (r.w <= 0.0) return 0.0;
    float2 d = r.z - abs(p - r.xy);
    return smoothstep(0.0, r.z * 0.06, min(d.x, d.y));
}
float shadeAt(float2 p, float4 r, float layer)
{
    return SAMPLE_TEXTURE2D_ARRAY_LOD(_TerrainShade, sampler_TerrainShadeLinearClamp, (p - r.xy) / (2.0 * r.z) + 0.5, layer, 0).r;
}
// the layer whose texel is about this pixel's size on the ground, blending to the next at the change and stepping out to a
// coarser layer near a square's edge: (shade, how much of it the map covers)
float2 treeShadeMap(float2 p, float pixGround)
{
    float k = clamp(log2(max(pixGround / _TerrainShadeTexel, 1e-3)), 0.0, 2.0);
    float w0 = saturate(1.0 - k), w2 = saturate(k - 1.0), w1 = 1.0 - w0 - w2;
    float e0 = w0 * shadeCov(p, _TerrainShadeRect[0]); w1 += w0 - e0;
    float e1 = w1 * shadeCov(p, _TerrainShadeRect[1]); w2 += w1 - e1;
    float e2 = w2 * shadeCov(p, _TerrainShadeRect[2]);
    float s = 0.0;
    [branch] if (e0 > 0.0) s += e0 * shadeAt(p, _TerrainShadeRect[0], 0.0);
    [branch] if (e1 > 0.0) s += e1 * shadeAt(p, _TerrainShadeRect[1], 1.0);
    [branch] if (e2 > 0.0) s += e2 * shadeAt(p, _TerrainShadeRect[2], 2.0);
    return float2(s, e0 + e1 + e2);
}
// the snow down-sun of the 4 m map's trees. g: the map uv's screen gradients, taken outside any branch (the fetches sit in
// per-pixel control flow, where implicit derivatives are undefined)
float treeShadow(float2 p, float4 g, float3 sunTs)
{
    float w = covW(p, _TerrainTreeMapRect);
    if (w <= 0.0) return 0.0; // off the map: skip the 8 fetches
    float sunH = length(sunTs.xz);
    float2 toSun = float2(sunTs.x, -sunTs.z) / max(sunH, 1e-4);
    float len = min(_TerrainTreeShadowH * sunH / max(sunTs.y, 0.05), TREE_SHADOW_MAX);
    float acc = 0.0;
    [unroll] for (int i = 0; i < 8; i++)
    {
        float t = (i + 0.5) / 8.0;
        // a conifer's shadow narrows to its tip
        acc += SAMPLE_TEXTURE2D_GRAD(_TerrainTreeMap, sampler_TerrainTreeMap, covUV(p + toSun * len * t, _TerrainTreeMapRect), g.xy, g.zw).b
            * (1.0 - 0.75 * t);
    }
    return saturate(acc * 1.6) * w;
}
// how much of the direct sun the drawn trees take at p, before the caller's gates: the shade map, faded where the trees
// end, and past it the 4 m map once one of its cells is under about 2 to 3 pixels (nearer it is a soft smudge, not a tree)
float treeShadeAt(float2 p, float horiz, float pixGround, float4 treeG, float3 sunTs)
{
    float2 sm = treeShadeMap(p, pixGround);
    float cellPx = 1.0 / (_TerrainTreeMapSize * max(min(length(treeG.xy), length(treeG.zw)), 1e-9));
    float coarse = (1.0 - sm.y) * (1.0 - smoothstep(2.0, 3.0, cellPx));
    float s = sm.x * (1.0 - smoothstep(_TerrainTreeEnd.x, _TerrainTreeEnd.y, horiz));
    [branch] if (coarse > 0.001) s += coarse * treeShadow(p, treeG, sunTs);
    return s;
}

#endif
