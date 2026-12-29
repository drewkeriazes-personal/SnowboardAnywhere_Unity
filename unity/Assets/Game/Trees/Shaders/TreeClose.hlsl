// The forward pass of the close trees (_CLOSE): what TreeNear.shader's Frag does to a card, and the snow lumps that are a mesh of
// their own. A close tree lays 10 to 20 layers over a pixel and most of them are clear there, so what a pixel does not show it
// does not work out: every derivative is taken first, and then a clear needle, a needle and a lump each take their own branch.
#ifndef GAME_TREE_CLOSE_INCLUDED
#define GAME_TREE_CLOSE_INCLUDED

static const float CAP_HIGH = 0.07; // how high the small lumps on a cap stand, m
// how steep a cap's side is as a share of its full dome's, in the middle and how much more at the edge; a lump narrower
// than the least reach (half widths) gets no steeper
static const float2 CAP_ROUND = float2(0.7, 0.8);
static const float CAP_LEAST_REACH = 0.35;

// half the width a pad's edge fades over: a pixel of lie (Frag takes its fwidth), here from the slopes of what it is made of
// by TreePadNoise's weights. noise and mound are slopes a metre, map and needles pixel steps
float CloseEdge(float3 rel1, float3 rel2, float3 noise, float3 mound, float2 map, float2 needles, float pad, float lump, float close)
{
    float k = TREE_PAD_K * pad, q = PAD_LUMP * lump;
    float2 lie = float2(dot(noise, rel1), dot(noise, rel2)) * sqrt(1.0 - k * k) + k * map;
    lie = lie * sqrt(1.0 - q * q) + q * float2(dot(mound, rel1), dot(mound, rel2)) - PAD_FRAY * pad * needles;
    return lerp(TREE_SNOW_EDGE, clamp(abs(lie.x) + abs(lie.y), 0.01, TREE_SNOW_EDGE), close * _TreeSnowPads);
}

half4 Frag(LitVaryings lit) : SV_Target
{
    Varyings i = lit.v;
    float2 px = i.positionCS.xy;
    bool cap = IsCap(i), gone = TreeDitherOut(px, i.lod.x, i.lod.y);
    float3 rel1 = ddx(i.snowRel), rel2 = ddy(i.snowRel);
    float2 uv1 = ddx(i.uv), uv2 = ddy(i.uv), at = TreeCapPlace(i.color.gb);
    float capOut = length(at), capPx = max(fwidth(capOut), 1e-4);
    float4 tex = SAMPLE_TEXTURE2D(_TreeAtlas, sampler_TreeAtlas, i.uv);
    float4 det = SAMPLE_TEXTURE2D(_TreeDetail, sampler_TreeAtlas, i.uv);
    float needles = tex.g - SAMPLE_TEXTURE2D_BIAS(_TreeAtlas, sampler_TreeAtlas, i.uv, 3.0).g;
    float2 map = float2(ddx(det.a), ddy(det.a)), needlePx = float2(ddx(needles), ddy(needles));
    float3 view = _WorldSpaceCameraPos - i.positionWS;
    float far = length(view), close = 1.0 - smoothstep(TREE_PAD_FADE.x, TREE_PAD_FADE.y, far), kept = 1.0;
    view /= far;
    float3 gN = normalize(cross(rel1, rel2));
    if (dot(gN, view) < 0.0) gN = -gN;
    if (_TreeFadeK > 0.0)
    {
        kept = Kept(i);
        if (_A2C < 0.5) gone = gone || TreeIgn(px) < 1.0 - kept;
    }
    UNITY_BRANCH if (!gone && i.trim.x > 0.01) gone = TreeSnowNoise(i.snowRel * 2.3 + 11.0) < TreeTrimmed(i.trim);

    float ghost = i.snow.w, sn = 0.0, shed = 0.0, a = tex.a;
    UNITY_BRANCH if (i.snow.z > 0.001 && (ghost > 0.0 || i.shed.z > 0.0))
    {
        sn = TreeSnowNoise(i.snowRel * 3.3);
        shed = TreeShedK(i.shed, i.shedAll, i.snowRel, sn);
        a = TreeSnowAlpha(a, sn, ghost * (1.0 - shed) * i.snow.z);
    }
    // a card seen along its edge is a line, not a bough
    a *= lerp(1.0, smoothstep(0.03, 0.15, abs(dot(gN, view))), saturate(i.color.a) * close);
    a = _A2C > 0.5 ? smoothstep(0.5, 0.5 + fwidth(a), a) : step(0.5, a);

    // a derivative inside a branch is undefined, and the compiler moves one there when nothing before the branch reads it
    bool live = a > 0.0 && !gone && dot(float4(uv1, uv2) + float4(map, needlePx), 1.0) > -1e9;

    Light sun = GetMainLight();
    sun.color *= lit.sun; // what stands between the tree and the sun: a read here would find the tree's own cards
    float3 col = 0.0;
    UNITY_BRANCH if (cap)
    {
        float reach = gone ? 0.0 : TreeCapReach(at, i.snow.x, i.uv.y), snow = TreeCapOver(at, reach);
        // over a pixel at its edge
        a = _A2C > 0.5 ? smoothstep(0.0, 1.0, snow / capPx) : step(0.0, snow);
        UNITY_BRANCH if (a > 0.0)
        {
            // a small pad is as round as a full one, and each rounds off into its edge, darker there and between its lumps
            float in01 = smoothstep(0.0, 0.45, snow / max(reach, 1e-3));
            float4 mound = TreeSnowLumps(i.snowRel, length(abs(rel1) + abs(rel2)));
            float3 n = i.normalWS;
            n.xz *= (CAP_ROUND.x + CAP_ROUND.y * (1.0 - in01)) / max(reach, CAP_LEAST_REACH);
            n = TreeLumpNormal(normalize(n), CAP_HIGH * mound.yzw);
            float3 alb = TREE_SNOW_ALB * i.color.r * lerp(0.75, 1.0, in01) * lerp(0.88, 1.0, smoothstep(0.25, 0.6, mound.x));
            col = alb * (sun.color * (saturate(dot(n, sun.direction)) + TreeSnowBounce(n, sun.direction) * close)
                + SampleSH(n) * TREE_SNOW_SHADE) + sun.color * TreeGGX(n, sun.direction, view) * TREE_SPEC_K;
        }
    }
    else UNITY_BRANCH if (live)
    {
        // the snow's pads as in Frag, over a dusting: the lumps carry the rest
        float load = TreeDusting(i.snow.z), ghostK = ghost * (1.0 - shed), pad = TreePadOf(i.color.a, ghostK), lump = pad * close;
        float4 noise = TreeSnowNoiseSlope(i.snowRel * 3.3), mound = float4(0.5, 0.0, 0.0, 0.0);
        sn = noise.x;
        needles *= close;
        UNITY_BRANCH if (lump * load > 0.0) mound = TreeSnowLumps(i.snowRel, length(abs(rel1) + abs(rel2)));
        float lumps = TreePadNoise(TreePadLie(sn, det.a, pad), mound.x, PAD_LUMP * lump) - LUMP_GAP * lump * load;
        float lie = lumps - PAD_FRAY * pad * needles;
        float edge = CloseEdge(rel1, rel2, 3.3 * noise.yzw, mound.yzw, map, needlePx * close, pad, lump, close);
        float3 bent = TreeDetailNormal(normalize(i.normalWS), rel1, rel2, uv1, uv2, (det.rg * 255.0 - 128.0) / 127.0, _DetailK);
        float melt = _TreeSnow.y * saturate(dot(bent.xz, sun.direction.xz) * 1.5) * (1.0 - ghost);
        float l2 = load * (1.0 - melt) * (1.0 - shed), over = TreeSnowOver(i.snow.x, i.snow.y, lumps, l2, _SnowK);
        float3 alb = tex.rgb * i.color.rgb * max(0.2, 1.0 + NEEDLE_CONTRAST * needles);
        alb = lerp(alb, Luminance(alb), NEEDLE_GREY * close);
        float3 needle = alb, n = bent;
        float cov = 0.0;
        if (load > 0.001)
        {
            float light;
            cov = TreeNearSnow(0.75 * gN.y + 0.25 * bent.y, i.snow.x, i.snow.y, sn, lie, l2, ghostK, _SnowK, i.color.a, edge, bent.xz,
                light);
            light *= 1.0 - lump * (LUMP_SHADE * (1.0 - smoothstep(0.2, 0.6, mound.x)) + PAD_EDGE * (1.0 - saturate(over / PAD_ROUND)));
            cov *= smoothstep(0.2, 0.5, gN.y); // the dusting lies on top of a spray only
            cov = max(cov, ghostK * (1.0 - smoothstep(0.3, 0.5, tex.a)));
            alb = lerp(alb, TREE_SNOW_ALB * light, cov);
            n = normalize(lerp(bent, float3(0, 1, 0), 0.6 * cov * (1.0 - 0.7 * ghost)));
        }
        n = TreeLumpNormal(n, LUMP_HIGH * lump * cov * mound.yzw);
        col = TreeNearLit(alb, needle, n, bent, view, cov, close, sun, det.b);
    }
    a *= kept;
    if (gone || a <= 0.0) discard;
    return half4(MixFog(col, i.lod.w), a);
}

#endif
