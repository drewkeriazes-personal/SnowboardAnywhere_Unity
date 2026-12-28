// FEAT-155 see-through trees, the hook U-60 drives: TS world/TreeFade.ts's vertex function on Unity's frame. A tree whose
// silhouette covers the run between the rider and the look-ahead points, and stands in front of it, fades; one within
// about 1 m of the board's path over the next half second stays solid. U-60 sets the globals each frame (TS
// TreeFade.update); with _TreeFadeK 0 (the default) nothing fades and the cost is one branch.
#ifndef GAME_TREE_FADE_INCLUDED
#define GAME_TREE_FADE_INCLUDED

float3 _TreeFadeRider, _TreeFadeAhead, _TreeFadeAheadSlow, _TreeFadeNext;
float _TreeFadeK;

// a point in the camera's view plane: (x, y) over the distance, and the distance
float3 TreeFadeView(float3 p) { float3 v = TransformWorldToView(p); float d = max(-v.z, 0.05); return float3(v.xy / d, -v.z); }

float TreeFadeSegs(float2 p1, float2 q1, float2 p2, float2 q2, out float t)
{
    float2 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
    float a = dot(d1, d1), e = dot(d2, d2), f = dot(d2, r), s = 0.0;
    t = 0.0;
    if (e < 1e-10) { s = a > 1e-10 ? saturate(-dot(d1, r) / a) : 0.0; }
    else if (a < 1e-10) { t = saturate(f / e); }
    else
    {
        float c = dot(d1, r), b = dot(d1, d2), den = a * e - b * b;
        s = den > 1e-12 ? saturate((b * f - c * e) / den) : 0.0;
        t = (b * s + f) / e;
        if (t < 0.0) { t = 0.0; s = saturate(-c / a); }
        else if (t > 1.0) { t = 1.0; s = saturate((b - c) / a); }
    }
    return length(p1 + d1 * s - (p2 + d2 * t));
}

float TreeFadeRun(float3 tb, float3 tt, float crown, float3 r, float3 e)
{
    float t;
    float gap = TreeFadeSegs(tb.xy, tt.xy, r.xy, e.xy, t);
    float rd = lerp(r.z, e.z, t);
    float zt = max(tb.z, 0.3);
    float gapM = gap * zt - crown - 0.75 * zt / rd;
    return (1.0 - smoothstep(0.0, 0.75, gapM)) * (1.0 - smoothstep(rd - 2.0, rd - 0.25, tb.z - crown));
}

// 0 (solid) .. 1 (fully faded) for a tree with base `base`, height h, crown radius crown, at local height localY (0..1)
float TreeFade(float3 base, float h, float crown, float localY)
{
    if (_TreeFadeK <= 0.0) return 0.0;
    float3 tb = TreeFadeView(base), tt = TreeFadeView(base + float3(0.0, h, 0.0));
    float f = 0.0;
    if (tb.z + crown > 0.3)
    {
        float3 r = TreeFadeView(_TreeFadeRider);
        float cw = crown * 0.8;
        f = max(TreeFadeRun(tb, tt, cw, r, TreeFadeView(_TreeFadeAhead)), TreeFadeRun(tb, tt, cw, r, TreeFadeView(_TreeFadeAheadSlow)));
    }
    float2 pn = _TreeFadeNext.xz - _TreeFadeRider.xz;
    float tn = saturate(dot(base.xz - _TreeFadeRider.xz, pn) / max(dot(pn, pn), 1e-4));
    float dk = length(base.xz - (_TreeFadeRider.xz + pn * tn));
    f *= smoothstep(1.0, 3.0, dk);
    f *= lerp(0.7, 1.0, smoothstep(0.15, 0.4, localY));
    return f * _TreeFadeK;
}

// m from the chase lens: a bough is gone at the first, solid past the second. A crown the lens is inside, its trunk even
// behind the camera, would else hang across the whole picture
static const float2 TREE_LENS = float2(1.5, 3.0);

// the share of a tree faded by `fade` that is dropped, its trunk `level` m from the lens on the level: a quarter is left, so
// the rider can tell a tree is there, but only of the trunk once the lens is in or beside the crown
float TreeFadeDrop(float fade, float level, float crown, bool trunk)
{
    float beside = 1.0 - smoothstep(crown + 2.0, crown + 5.0, level);
    return trunk ? 0.75 * fade : lerp(0.75 * fade, saturate(fade / 0.7), beside); // TreeFade gives the low boughs 0.7 at most
}

// the share of a fragment kept, `lens` m from the camera on a tree that drops `drop`
float TreeFadeKept(float drop, float lens)
{
    return (1.0 - drop) * (1.0 - _TreeFadeK * (1.0 - smoothstep(TREE_LENS.x, TREE_LENS.y, lens)));
}

// Jimenez's interleaved gradient noise, for the faded share's discard
float TreeIgn(float2 a) { a = floor(a); return frac(52.9829189 * frac(dot(a, float2(0.06711056, 0.00583715)))); }

#endif
