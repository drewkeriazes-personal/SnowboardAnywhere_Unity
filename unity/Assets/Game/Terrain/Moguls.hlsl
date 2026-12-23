// FEAT-432 (U-43): the mogul field for the terrain shader, a line-for-line port of TS MOGUL_GLSL (game/src/terrain/Moguls.ts,
// the same field as Sim.Moguls.mogulHeightGrad) and of TerrainMaterial.ts's mogul colouring, bump normal and ?debug=moguls
// tint (FEAT-059, BUG-062). Inputs from ChunkMesh.TerrainVertex: TEXCOORD2 mogul = (raw amplitude off rock, draw path 0 none /
// 1 shader only / 2 bumps in the geometry too with the trench depth Terrain.shader reads in its fraction, downhill vector pack
// east, north with the slope as its length), TEXCOORD3 the tree line weight. Globals from TerrainLod: _MogulScale, _MogulCreep,
// _DebugMoguls, _TerrainPackOrigin.
// U-42: keep the two calls in Terrain.shader (MogulShade before lighting, MogulDebug on the albedo) when replacing the look;
// MogulShade's `k` is TS gMogK, the share by which TS also lowers its wrap light and flat-light normal pull on moguls.
#ifndef SBA_MOGULS_INCLUDED
#define SBA_MOGULS_INCLUDED

float _MogulScale, _MogulCreep, _DebugMoguls;
// Sim.MogulShape as offsets from Sim.MogulShape.Default (TerrainLod.MogulShapeGlobals), so a scene that never sets them
// draws the default field. MOG_SHAPE is (height - 1, variety - 0.3, skew, drop) and MOG_SHAPE2 (wander, shelf, tight):
// the field's own terms, 0 for the ported field. MOGUL_DEFAULT and MOGUL_DEFAULT2 are Default in those terms.
float4 _MogulShape;
float3 _MogulShape2;
static const float4 MOGUL_DEFAULT = float4(0.0, 0.1, 0.3, 0.0);
static const float3 MOGUL_DEFAULT2 = float3(0.15, 0.7, 0.7);
#define MOG_SHAPE (_MogulShape + MOGUL_DEFAULT)
#define MOG_SHAPE2 (_MogulShape2 + MOGUL_DEFAULT2)
float4 _TerrainPackOrigin;

float mogHash(int ix, int iy, int salt)
{
    uint h = (uint)ix * 374761393u + (uint)iy * 668265263u + (uint)salt * 1442695041u;
    h = (h ^ (h >> 13u)) * 1274126177u;
    h ^= h >> 16u;
    return float(h & 0xffffu) / 32767.5 - 1.0;
}
float mog01(int ix, int iy, int salt) { return 0.5 + 0.5 * mogHash(ix, iy, salt); }
// value noise and its slope: float3(v, dv/dx, dv/dy)
float3 mogJitter(float2 p, int salt)
{
    float2 f = p / 25.0;
    float2 i = floor(f);
    float2 r = f - i;
    float2 t = r * r * (3.0 - 2.0 * r);
    float2 dt = 6.0 * r * (1.0 - r) / 25.0;
    int ix = (int)i.x, iy = (int)i.y;
    float a = mogHash(ix, iy, salt), b = mogHash(ix + 1, iy, salt), c = mogHash(ix, iy + 1, salt), d = mogHash(ix + 1, iy + 1, salt);
    float lo = lerp(a, b, t.x), hi = lerp(c, d, t.x);
    return float3(lerp(lo, hi, t.y), lerp(b - a, d - c, t.y) * dt.x, (hi - lo) * dt.y);
}
float mogulSize(float slopeTan)
{
    float d = degrees(atan(abs(slopeTan)));
    return 0.550 + 0.830 * smoothstep(16.0, 32.0, d);
}
// FEAT-147: a pattern region's rider lines; reg = (bump spacing, lane width, order, phase), dom = (dominant every n-th line or 0, offset)
float2 mogLine(int2 rr, float4 reg, int2 dom, int i, float U)
{
    float m = float(i + dom.y), n = float(dom.x);
    bool isDom = dom.x > 0 && m - n * floor(m / n) < 0.5; // GLSL mod
    float loose = isDom ? 0.0 : 1.0 - reg.z;
    float lam = reg.x * (1.0 + 0.36 * loose * (mog01(rr.x * 97 + i, rr.y, 21) - 0.5));
    float phi = reg.w + float(i) * 3.14159265 + 2.2 * loose * (mog01(rr.x * 97 + i, rr.y, 22) - 0.5);
    float a = reg.y * (isDom ? 0.42 : 0.24 + 0.14 * mog01(rr.x * 97 + i, rr.y, 23));
    float kap = 6.2831853 / lam;
    float th = kap * U + phi;
    return float2(float(i) * reg.y + a * sin(th), a * kap * cos(th));
}
// one cell's field: float3(n, dn/dU, dn/dV); L: how much of the tree line's irregular pattern applies (FEAT-268)
// Sim.Moguls.shelfSaw: the shelf ramp at phase `ph`, float2(value, slope down the fall line)
float2 mogShelfSaw(float lam, float U, float ph, float shelfN)
{
    float p = U / lam + ph / 6.2831853, x = p - floor(p), size = shelfN * lam;
    float z = max(0.0, (x - 0.7) / 0.3);
    float dx = 1.0 - 6.0 * z * (1.0 - z) / 0.3;
    return float2(size * (x - z * z * (3.0 - 2.0 * z) - 0.35), size * dx / lam);
}
// one cell's field: float3(n, dn/dU, dn/dV), and in `shelf` the same for Sim.MogulShape's shelf (0 when shelfN is 0)
float3 mogCell(int2 rr, float U0, float V0, float L, float fadeP, float shelfK, float shelfN, out float3 shelf)
{
    float lam = 4.0 + 3.0 * mog01(rr.x, rr.y, 11);
    float U = U0, V = V0, uU = 1.0, vU = 0.0;
    // a tree line's bumps (and with Sim.MogulShape's wander any field's) sit off their even spacing
    float spacing = L * 0.300;
    if (MOG_SHAPE2.x > 0.0) spacing = min(0.300, spacing + MOG_SHAPE2.x);
    if (spacing > 0.0)
    {
        float p = 2.0 * U0 / lam, pm = floor(p), pf = p - pm, ps = pf * pf * (3.0 - 2.0 * pf), pd = 6.0 * pf * (1.0 - pf);
        int ipm = (int)pm;
        float sa = mogHash(rr.x * 97, rr.y * 89 + ipm, 32), sb = mogHash(rr.x * 97, rr.y * 89 + ipm + 1, 32);
        float oa = mogHash(rr.x * 97, rr.y * 89 + ipm, 33), ob = mogHash(rr.x * 97, rr.y * 89 + ipm + 1, 33);
        U = U0 + spacing * 0.5 * lam * lerp(sa, sb, ps);
        uU = 1.0 + spacing * (sb - sa) * pd;
        V = V0 + L * 1.200 * lerp(oa, ob, ps);
        vU = 2.0 * L * 1.200 * (ob - oa) * pd / lam;
    }
    float4 reg = float4(lam, lam * (0.62 + 0.2 * mog01(rr.x, rr.y, 12)), mog01(rr.x, rr.y, 13), 6.2831853 * mog01(rr.x, rr.y, 17));
    int2 dom = int2(mog01(rr.x, rr.y, 16) < 0.3 ? 0 : 3 + (int)floor(mog01(rr.x, rr.y, 14) * 2.999), (int)floor(mog01(rr.x, rr.y, 15) * 4.999));
    int i0 = (int)floor(V / reg.y);
    float2 la = mogLine(rr, reg, dom, i0, U), lb = mogLine(rr, reg, dom, i0 + 1, U);
    int j = i0;
    float2 lo = la, hi = lb;
    if (V < la.x) { j = i0 - 1; lo = mogLine(rr, reg, dom, i0 - 1, U); hi = la; }
    else if (V >= lb.x) { j = i0 + 1; lo = lb; hi = mogLine(rr, reg, dom, i0 + 2, U); }
    float g = hi.x - lo.x, gU = hi.y - lo.y;
    float t = clamp((V - lo.x) / g, 0.0, 1.0);
    float tU = -(lo.y + t * gU) / g, tV = 1.0 / g;
    float kb = U / lam, mb = floor(kb), f = kb - mb;
    int m = (int)mb;
    float sf = f * f * (3.0 - 2.0 * f), sfU = 6.0 * f * (1.0 - f) / lam;
    // Sim.MogulShape skew: the lane warped to t + c t (1 - t) per bump moves the crest off the middle
    float tw = t, twT = 1.0, twU = 0.0;
    if (MOG_SHAPE.z > 0.0)
    {
        float ca = MOG_SHAPE.z * mogHash(rr.x * 97 + j, rr.y * 89 + m, 35);
        float cz = MOG_SHAPE.z * mogHash(rr.x * 97 + j, rr.y * 89 + m + 1, 35);
        float c = lerp(ca, cz, sf);
        tw = t + c * t * (1.0 - t);
        twT = 1.0 + c * (1.0 - 2.0 * t);
        twU = t * (1.0 - t) * (cz - ca) * sfU;
    }
    // rounding can take s a hair below 0, where pow is undefined
    float s = max(sin(3.14159265 * tw), 1e-6);
    float sh = pow(s, 1.5), shW = 1.5 * sqrt(s) * 3.14159265 * cos(3.14159265 * tw);
    float shT = shW * twT, shU = shW * twU;
    // drop: the height down the fall line follows the lane's width further on where it narrows, so the downhill face is steep
    float gw = g, gwU = gU;
    if (MOG_SHAPE.w > 0.0)
    {
        float d = MOG_SHAPE.w * (0.6 + 0.4 * mog01(rr.x * 97 + j, rr.y, 37));
        float kap = 6.2831853 / lam, th = kap * U + reg.w + float(j) * 3.14159265;
        float uw = U + d * sin(th) / kap;
        float2 ld = mogLine(rr, reg, dom, j, uw), le = mogLine(rr, reg, dom, j + 1, uw);
        gw = le.x - ld.x;
        gwU = (le.y - ld.y) * (1.0 + d * cos(th));
    }
    float q = gw / (reg.y * 1.7);
    float wf = q >= 1.0 ? 1.0 : pow(q, 1.5), wfG = q >= 1.0 ? 0.0 : 1.5 * sqrt(q) / (reg.y * 1.7);
    // a shelf takes over the bump's shape down the fall line
    wf += (1.0 - wf) * shelfK * 0.5;
    wfG *= 1.0 - shelfK * 0.5;
    float vr = 0.300 + MOG_SHAPE.y + L * 0.150;
    float ka = 1.0 + vr * mogHash(rr.x * 97 + j, rr.y * 89 + m, 31), kz = 1.0 + vr * mogHash(rr.x * 97 + j, rr.y * 89 + m + 1, 31);
    if (L > 0.0)
    {
        ka *= 1.0 - L * 0.850 * smoothstep(-0.050, 0.050, fadeP - mog01(rr.x * 97 + j, rr.y * 89 + m, 34));
        kz *= 1.0 - L * 0.850 * smoothstep(-0.050, 0.050, fadeP - mog01(rr.x * 97 + j, rr.y * 89 + m + 1, 34));
    }
    float mult = lerp(ka, kz, sf);
    float multU = (kz - ka) * sfU;
    float nU = multU * wf * sh + mult * wfG * gwU * sh + mult * wf * (shT * tU + shU), nV = mult * wf * shT * tV;
    shelf = 0.0;
    if (shelfN > 0.0)
    {
        // Sim.Moguls.shelfCell: lips across the lane fading to nothing in the trough, alternate lanes half a bump apart
        float odd = float(((j % 2) + 2) % 2);
        float2 sw = mogShelfSaw(lam, U, reg.w + odd * 3.14159265 - 1.5707963, shelfN);
        float sU = sw.y * sh + sw.x * (shT * tU + shU), sV = sw.x * shT * tV;
        // each step takes its bump's size
        shelf = float3(mult * sw.x * sh, mult * (sU * uU + sV * vU) + multU * uU * sw.x * sh, mult * sV);
    }
    return float3(mult * wf * sh, nU * uU + nV * vU, nV);
}
// height and slope in one evaluation: float3(h, dh/dx, dh/dy), pack frame (Sim.Moguls.mogulHeightGrad)
float3 mogulHG(float2 pxy, float2 fall, float amp, float creep, float lineW)
{
    float l = length(fall);
    // FEAT-268: a tree line's bumps ease off with the pitch
    float steep = lineW > 0.0 ? smoothstep(15.0, 25.0, degrees(atan(l))) : 1.0;
    float size = mogulSize(l) * (1.0 + MOG_SHAPE.x) * (1.0 - lineW * 0.700 * (1.0 - steep)), a = min(amp, 1.0) * size;
    // Sim.Moguls.shelfPitch: a light touch on moderate pitches, all of it on the steep
    float shelfK = MOG_SHAPE2.y * (0.35 + 0.65 * smoothstep(22.0, 38.0, degrees(atan(l))));
    // Sim.MogulShape tight: the pattern shrinks by gT on the steep
    float gT = 1.0 / (1.0 - 0.4 * MOG_SHAPE2.z * smoothstep(25.0, 40.0, degrees(atan(l))));
    float shelfN = shelfK > 0.0 && size > 0.0 ? shelfK * l / size / gT : 0.0;
    float fadeP = 0.800 + -0.650 * steep;
    // FEAT-268 v3: and spread out along the fall line on the steep
    float sU = 1.0 / (1.0 + lineW * 0.300 * steep);
    float2 fd = l > 1e-6 ? fall / l : float2(1.0, 0.0);
    float3 ju = 0.8 * mogJitter(pxy, 1), jv = 0.8 * mogJitter(pxy, 2);
    // slopes of U and V in pack x, y, the warp included
    float2 gU = (fd + ju.yz) * sU * gT, gV = (float2(-fd.y, fd.x) + jv.yz) * gT;
    float2 g = pxy / 40.0 - 0.5;
    float2 gi = floor(g);
    float2 z = clamp((g - gi - 0.4) / 0.2, 0.0, 1.0);
    float2 w = z * z * (3.0 - 2.0 * z);
    float2 dw = 30.0 * z * (1.0 - z) / 40.0;
    float acc = 0.0, ww = 0.0, shH = 0.0;
    float2 shG = 0.0;
    float2 dacc = 0.0, dww = 0.0;
    [unroll] for (int c = 0; c < 4; c++)
    {
        float2 o = float2(float(c & 1), float(c >> 1));
        float2 wo = lerp(1.0 - w, w, o);
        float2 dwo = lerp(-dw, dw, o);
        float wc = wo.x * wo.y;
        float2 dwc = float2(dwo.x * wo.y, wo.x * dwo.y);
        // outside the 8 m blend bands a neighbour's weight and its slope are exactly 0: skip it
        if (wc <= 0.0 && dwc.x == 0.0 && dwc.y == 0.0) continue;
        float2 d = pxy - (gi + o + 0.5) * 40.0;
        int2 rr = (int2)floor((gi + o) / 2.0);
        float3 shelf;
        float U = (dot(d, fd) + creep + ju.x) * sU * gT, V = (-d.x * fd.y + d.y * fd.x + jv.x) * gT;
        float3 n = mogCell(rr, U, V, lineW, fadeP, shelfK, shelfN, shelf);
        // shelves blend linearly (the weights sum to 1) and stay out of the cap
        shH += wc * shelf.x;
        shG += dwc * shelf.x + wc * (shelf.y * gU + shelf.z * gV);
        float dev = n.x - 0.33;
        float2 dh = n.y * gU + n.z * gV;
        acc += wc * dev; ww += wc * wc;
        dacc += dwc * dev + wc * dh;
        dww += wc * dwc;
    }
    float rs = rsqrt(ww);
    float nn = 0.33 + acc * rs, k = 1.0;
    // the soft cap's knee rides up with the height spread
    float knee = 1.10 + MOG_SHAPE.y;
    if (nn > knee)
    {
        float d = (nn - knee) / 0.20;
        nn = knee + 0.20 * d / (1.0 + d);
        k = 1.0 / ((1.0 + d) * (1.0 + d));
    }
    return a * float3(nn + shH, k * rs * (dacc - acc * rs * rs * dww) + shG);
}

// a normal `n` leant by a bump whose own normal on level snow is `N`, in the surface's own frame (t east, b north along it)
float3 MogulTilt(float3 N, float3 n)
{
    float3 t = normalize(cross(n, float3(0.0, 0.0, 1.0))), b = cross(t, n);
    return normalize(t * N.x + n * N.y + b * N.z);
}

// A groomed run's afternoon bumps (Sim.AfternoonBumps): the mesh has their height, `packed` their slope as
// TerrainMoguls.SoftSlope wrote it (zero on a chunk without any). Lit as the moguls are, the side facing away from the sun
// a little darker.
void SoftBumpShade(float2 packed, float wSnow, float3 sunDir, inout float3 n, inout half3 alb)
{
    if (packed.x < 0.002) return;
    float2 slope = (packed * 255.0 - 128.0) * (0.5 / 127.0) * wSnow;
    float3 N = normalize(float3(-slope.x, 1.0, -slope.y));
    alb *= (half)(1.0 + 0.22 * dot(N.xz, sunDir.xz));
    n = MogulTilt(N, n);
}

// TerrainMaterial.ts's colouring (BUG-062): the field once per pixel, faded out past 900 to 1600 m where the 4 to 7 m pattern
// would shimmer. `alb` (the snow colour) takes the bump's own shading: troughs a little darker and bluer, crests brighter and
// warmer, the side facing away from the sun cooler and darker, the face a rider coming downhill rides into slightly darker;
// `n` (world normal) tilts by the bump's slope. `wSnow` the snow's share, `sunDir` world toward the sun. Returns TS gMogK.
float MogulShade(float3 ws, float4 mogul, float lineW, float wSnow, float dist, float3 sunDir, inout float3 n, inout half3 alb)
{
    float A = mogul.x * _MogulScale * wSnow * (1.0 - smoothstep(900.0, 1600.0, dist));
    float K = smoothstep(0.05, 0.5, A);
    if (A <= 0.005) return K;
    float2 pf = mogul.zw;
    float3 mf = mogulHG(ws.xz + _TerrainPackOrigin.xy, pf, A, _MogulCreep, lineW);
    float3 N = normalize(float3(-mf.y, 1.0, -mf.z)); // Unity world: x east, z north
    float T = saturate(mf.x / (A * mogulSize(length(pf)) * max(1.0 + MOG_SHAPE.x, 1e-4))); // height=0 is a flat field
    float sunK = dot(N.xz, sunDir.xz);
    float pl = length(pf);
    float frontK = -dot(N.xz, pl > 1e-4 ? pf / pl : float2(0.0, 1.0));
    float lum = 1.0 + K * (0.14 * (T - 0.5) + 0.22 * sunK - 0.06 * frontK);
    float warmth = saturate(0.5 + (T - 0.5) + 0.8 * sunK);
    float3 hue = lerp(float3(0.955, 0.98, 1.035), float3(1.015, 1.0, 0.985), warmth);
    alb *= (half3)(lum * lerp(1.0, hue, K));
    n = MogulTilt(N, n);
    return K;
}

// TS ?debug=moguls: the amplitude as a tint, green where the bumps are in the geometry, red where the shader alone draws
// them, faint magenta on chunks too coarse for either
void MogulDebug(float4 mogul, inout half3 alb)
{
    if (_DebugMoguls < 0.5) return;
    half3 pathCol = mogul.y > 1.5 ? half3(0.1, 0.9, 0.2) : half3(1.0, 0.25, 0.1);
    alb = lerp(alb, pathCol, 0.8 * smoothstep(0.0, 0.5, mogul.x * _MogulScale));
    if (mogul.y < 0.5) alb = lerp(alb, half3(0.9, 0.3, 0.9), 0.2);
}
#endif
