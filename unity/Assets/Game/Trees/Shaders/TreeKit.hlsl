// U-45: what the tree cull and the tree shaders share. The instance layout (TreeGpu.cs), the LOD bands and their dither
// crossfade, the far terms (BUG-081 thinning, BUG-123 crown growth past the stems, BUG-142 widening), the snow on the trees
// (FEAT-157) and the needle light extras, ported from TS world/trees/materials.ts and snow.ts. Unity frame: x east, y up,
// z north; the kit meshes are the TS ones with z flipped, so an instance turns by its yaw with the three.js matrix form.
#ifndef GAME_TREE_KIT_INCLUDED
#define GAME_TREE_KIT_INCLUDED

// 28 bytes: base (Unity), half h | half r, yaw 10 | species 4 | variant 2 | thin 8 | grow 8, tint rgb 8 each | stem draw 8,
// trim 4 x 8
struct TreeGpu { float3 pos; uint hr; uint bits; uint tint; uint trim; };

struct Tree
{
    float3 pos; float h; float r; float yaw; uint species; uint variant; float thin; float grow; float3 tint;
    float stem; // a generated stem's handover draw, 0..1 (TreeGpu.StemDraw); -1 on a detected crown
    float4 trim; // (t + 2 bare, hs, lean x, lean z in the instance's frame, m)
    bool lone; // a conifer on open snow (OpenCrowns.Lone)
    uint trimBits; // the same 32 bits as packed: an extra kit's own fields
};

// Kits that are not trees share the buffer under one species code, their mesh index in the thinning byte (TreeGpu.Extra):
// the rock variants first, then the shrub meshes
#define TREE_EXTRA_SPECIES 15u
#define TREE_ROCK_KITS 4u
#define TREE_EXTRA_KITS 21u
uint TreeExtraKit(TreeGpu g) { return (g.bits >> 16) & 255u; }

// the camera the bands are measured from (also in the shadow pass)
float3 _TreeLodCam;

#include "TreeLone.hlsl"

Tree UnpackTree(TreeGpu g)
{
    Tree t;
    t.pos = g.pos;
    t.h = f16tof32(g.hr & 0xffffu); t.r = f16tof32((g.hr >> 16) & 0x7fffu);
    t.lone = (g.hr >> 31) != 0u;
    t.yaw = (g.bits & 1023u) * (6.2831853 / 1024.0);
    t.species = (g.bits >> 10) & 15u; t.variant = (g.bits >> 14) & 3u;
    if (t.species < TREE_EXTRA_SPECIES)
    {
        float away = distance(t.pos, _TreeLodCam);
        float2 grown = t.lone ? TreeLoneGrowth(away) : TreeStandGrowth(away);
        t.r *= grown.x; t.h *= grown.y;
    }
    t.thin = ((g.bits >> 16) & 255u) / 256.0;
    t.grow = (g.bits >> 24) / 16.0;
    t.tint = 0.85 + 0.3 / 255.0 * float3(g.tint & 255u, (g.tint >> 8) & 255u, (g.tint >> 16) & 255u);
    uint stem = g.tint >> 24;
    t.stem = stem > 0u ? (stem - 0.5) / 255.0 : -1.0;
    t.trim = float4((g.trim & 255u) * (3.0 / 255.0), ((g.trim >> 8) & 255u) * (2.55 / 255.0),
        ((int)((g.trim >> 16) & 255u) - 128) * 0.02, ((int)(g.trim >> 24) - 128) * 0.02);
    t.trimBits = g.trim;
    return t;
}

// the box a tree's draw lies in, from the trunk's root under the ground to the impostor frame's top: halfW is the widest
// frame's half-width in crown radii (TreeKitGpu.HalfWMax), g the drawn growth and fat the far widening (both 1 near); the
// 2.5 m pad is the crown's lean over a tree line. The cull's frustum and occlusion tests lean on it
float2 TreeDrawSize(Tree t, float halfW, float g, float fat) { return float2(t.h * g, t.r * g * halfW * fat + 2.5); }
void TreeDrawBox(float3 pos, float2 size, out float3 lo, out float3 hi)
{
    lo = pos - float3(size.y, 1.5, size.y);
    hi = pos + float3(size.y, size.x * 1.04, size.y);
}

// the three.js rotation about +y (makeRotationY) the kit's instance matrix uses
float3 TreeRotate(float3 v, float a)
{
    float s = sin(a), c = cos(a);
    return float3(v.x * c + v.z * s, v.y, -v.x * s + v.z * c);
}

// bands (fade-in start, fade-in end, fade-out start, fade-out end), m from the camera to the tree's base
float4 _TreeBand0, _TreeBand1, _TreeBand2, _TreeBand3;
// the shrubs' one band, band 4: from the camera out to their reach
float4 _ShrubBand;
// LOD0 split at mid distance (TreeRenderer.midCards): bands 5, the full cards, and 6, one quad a branch card. Band 0
// stays LOD0 whole, for its shadow casters
float4 _TreeBandNear, _TreeBandMid;
// band 7, the close trees (TreeRenderer.closeTrees), and the species that have one, a bit each: the others' full cards start at
// the camera, where these take over from it
float4 _TreeBandClose;
float _TreeCloseKits;
bool TreeHasClose(uint species) { return (((uint)_TreeCloseKits >> species) & 1u) != 0u; }
float4 TreeNearBand(uint species)
{
    return TreeHasClose(species) ? float4(_TreeBandClose.zw, _TreeBandNear.zw) : _TreeBandNear;
}
// past this (m from the camera) a LOD0 tree casts its shadow as LOD1's cones (TreeRenderer.fullCasters)
float _TreeFullCasters;
// BUG-081: impostors thin past x (m); BUG-121 far edge (m); FEAT-373 lean fade (m)
float _TreeThin;
float2 _TreeFarEdge, _TreeLeanFar;
// the stems' handover to the crowns (TreeBands.StemFade): from, to (m), Forest density
float3 _TreeStemFade;

float4 TreeBandOf(uint lod)
{
    return lod == 0 ? _TreeBand0 : lod == 1 ? _TreeBand1 : lod == 2 ? _TreeBand2 : lod == 3 ? _TreeBand3 : lod == 4 ? _ShrubBand
        : lod == 5 ? _TreeBandNear : lod == 6 ? _TreeBandMid : _TreeBandClose;
}

// 0..1 visibility at distance d; isIn: on the fade-in edge (TS lodVis)
float TreeLodVis(float4 band, float d, out float isIn)
{
    float vin = saturate((d - band.x) / max(band.y - band.x, 1e-3));
    float vout = 1.0 - saturate((d - band.z) / max(band.w - band.z, 1e-3));
    isIn = d < 0.5 * (band.y + band.z) ? 1.0 : 0.0;
    return isIn > 0.5 ? vin : vout;
}

// BUG-081 / BUG-121: the share of impostors kept at d (horizontal), and the size a kept one grows to with its stems' growth
float TreeKeep(float d) { return (d <= _TreeThin ? 1.0 : _TreeThin * _TreeThin / (d * d)) * (1.0 - smoothstep(_TreeFarEdge.x, _TreeFarEdge.y, d)); }
// Past the generated stems the detected crowns stand in for them, handed over through _TreeStemFade (d horizontal):
// a crown's area grows by 1 + Forest x grow (its stand's stems over its crowns, BUG-123) times the handover, and each stem
// stays with chance 1 - the handover, so per stand the drawn canopy holds across the band
float TreeStemHandover(float d) { return smoothstep(_TreeStemFade.x, _TreeStemFade.y, d); }
float TreeStemGrowth(float d, float grow) { return sqrt(1.0 + _TreeStemFade.z * grow * TreeStemHandover(d)); }
// a stem's visibility by its draw: a ramp 1/12 of the share wide, centred on it so the mean over the draws is the share
// (the dither turns it into coverage); 1 on a crown and before the band, 0 past it
float TreeStemVis(float d, float stem)
{
    float keep = 1.0 - TreeStemHandover(d);
    return stem < 0.0 || keep >= 1.0 ? 1.0 : saturate((keep - stem) * 12.0 / max(keep, 1e-4) + 0.5);
}
float TreeThinGrowth(float d) { return max(1.0, d / _TreeThin); }

// BUG-142: far off an impostor widens up to 2.5 times by 2500 m, less next to an opening (CoverShare.hlsl TreeFatAt); the
// cull bounds it by the full width
float TreeFatMax(float d) { return 1.0 + 1.5 * smoothstep(400.0, 2500.0, d); }

// the 8 x 8 Bayer matrix of the crossfade (BUG-178: thresholds mid-cell)
float TreeBayer2(float2 a) { a = floor(a); return frac(dot(a, float2(0.5, a.y * 0.75))); }
float TreeBayer8(float2 a) { return TreeBayer2(0.25 * a) * 0.0625 + TreeBayer2(0.5 * a) * 0.25 + TreeBayer2(a); }
bool TreeDitherOut(float2 px, float vis, float isIn)
{
    float lb = TreeBayer8(px) + 0.5 / 64.0;
    return isIn > 0.5 ? lb < 1.0 - vis : lb >= vis;
}

// ---------------------------------------------------------------- FEAT-157 snow on the trees

#include "TreeSnow.hlsl"
static const float3 TREE_SNOW_SHADE = float3(0.80, 0.93, 1.22);

// Hash.position01 (FEAT-475, #77): the float bits of a pack x, y through Hash.avalanche twice, 0..1 in 2^-24 steps,
// so the load here is bit for bit the one TreeSnowDay.LoadAt gives the brush (o.xz is pack x, y while the origin is
// the pack centre)
uint TreeSnowAvalanche(uint h)
{
    h = (h ^ (h >> 15)) * 0x85ebca6bu;
    h = (h ^ (h >> 13)) * 0xc2b2ae35u;
    return h ^ (h >> 16);
}
uint TreeSnowHashBits(float2 xy)
{
    uint h = TreeSnowAvalanche(asuint(xy.x) + 0x9e3779b9u);
    return TreeSnowAvalanche(h ^ asuint(xy.y)) >> 8;
}

// the tree's load and ghost share from its base. The storm's part sheds at the tree's own rate, Keep^(0.7 .. 1.3), from a
// second draw off the hash (13 h mod 1 in integer bits, so it is TreeSnowDay.ShedRate's exactly): some trees go bare first
float2 TreeSnowLoad(float3 o)
{
    uint bits = TreeSnowHashBits(o.xz);
    float h = bits / 16777216.0;
    float g = _TreeSnow.z * smoothstep(_TreeGhostZ.x, _TreeGhostZ.y, o.y + (h - 0.5) * 50.0);
    float rate = 0.7 + 0.6 * (((bits * 13u) & 0xFFFFFFu) / 16777216.0);
    float load = _TreeSnow.x - _TreeStorm.x * (1.0 - pow(_TreeStorm.y, rate));
    return float2(max(saturate(load * (0.85 + 0.3 * h)), g), g);
}

float TreeSnowHash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float TreeSnowNoise(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(TreeSnowHash(i), TreeSnowHash(i + float3(1, 0, 0)), f.x), lerp(TreeSnowHash(i + float3(0, 1, 0)), TreeSnowHash(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(TreeSnowHash(i + float3(0, 0, 1)), TreeSnowHash(i + float3(1, 0, 1)), f.x), lerp(TreeSnowHash(i + float3(0, 1, 1)), TreeSnowHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}
// half the width, in the noise, that the snow's edge fades over; the near trees cut it finer up close
static const float TREE_SNOW_EDGE = 0.12;

// how far the noise n stands over the snow's edge on a fragment: over 0 there is snow
float TreeSnowOver(float hold, float y, float n, float load, float k) { return load * hold * (1.1 - 0.3 * y) * k * 1.35 - 1.0 + n; }

// 0..1 snow on a fragment (TS treeSnowCov): over from TreeSnowOver, frostN the noise a snow ghost's crust takes
float TreeSnowCovOver(float up, float over, float edge, float frostN, float load, float ghost, float k)
{
    float drape = k >= 1.0 ? load : 0.0;
    float face = smoothstep(-0.3 * drape, 0.5 - 0.2 * drape, up);
    float cov = face * smoothstep(-edge, edge, over);
    return max(cov, ghost * load * smoothstep(-0.1, 0.25, frostN + 0.3 * up));
}
float TreeSnowCov(float up, float hold, float y, float n, float load, float ghost, float k)
{
    return TreeSnowCovOver(up, TreeSnowOver(hold, y, n, load, k), TREE_SNOW_EDGE, n, load, ghost, k);
}

// ---------------------------------------------------------------- where the snow lies on a tree up close

float _TreeSnowPads; // 1: in pads along the branches and down one side of the trunks; 0 (unset): round patches everywhere
// the snow map's weight in the noise (SnowCatch.MapShare)
static const float TREE_PAD_K = 0.75;
// the side of a trunk the snow sticks to: into the calm wind the flakes fall on (FallingSnow.CalmWind), Unity x, z
static const float2 TREE_WINDWARD = float2(-0.8944272, 0.4472136);
// from here to there (m from the camera) the pads and the trunks' side turn into the round patches the far trees wear
static const float2 TREE_PAD_FADE = float2(20.0, 70.0);

// the round noise n led by the card's snow map a, with k its weight: spread as n is, so as much snow lies (SnowCatch.Blend)
float TreePadNoise(float n, float a, float k) { return saturate(0.5 + k * (a - 0.5) + sqrt(1.0 - k * k) * (n - 0.5)); }

// ---------------------------------------------------------------- the snow caps of the close trees (SpireShapes.Close)

// how far a lump of snow has grown, 0 at the load it starts at and with no load, 1 at a full one: wide first, then slower
float TreeCapGrown(float start, float load) { return pow(saturate((load - start) / max(1.0 - start, 0.3)), 0.4); }
// how far (m) a lump stands over its spray: deep is in crown radii, a big tree's no deeper than one this wide (m) would hold
static const float CAP_RADIUS = 2.2, CAP_LEAST = 0.015;
float TreeCapLift(float deep, float grown, float r) { return CAP_LEAST + deep * min(r, CAP_RADIUS) * grown; }
// a grown lump's radius in the lump's own half widths, and how much of that its lobes come and go by: at most 0.994, inside the
// mesh, whose edge is 1 or more from the middle (SpireShapes.Close), so a lump never ends in the mesh's straight edge
static const float CAP_WIDE = 0.7, CAP_LOBE = 0.84;
// a lump's place in a cap's colour (green and blue, 0..1) reaches this many half widths from its middle (SpireShapes LumpReach)
static const float CAP_REACH = 1.25;
float2 TreeCapPlace(float2 gb) { return (gb * 2.0 - 1.0) * CAP_REACH; }
// how far a lump's snow reaches the way of at, in half widths. The noise is read by the way alone, so the edge is one line round
// the middle: no hole can open inside it. Each lump has its own, from the load it starts at
float TreeCapReach(float2 at, float grown, float start)
{
    float2 way = at / max(length(at), 1e-3);
    float n = 0.6 * TreeSnowNoise(float3(way * 1.5 + 7.0, start * 90.0)) + 0.4 * TreeSnowNoise(float3(way * 3.7 + 17.0, start * 90.0));
    return grown * CAP_WIDE * (1.0 + CAP_LOBE * (n - 0.5));
}
// over 0 there is snow at a place on a lump: a little inside its reach, so a lump that has not started has no point of it
float TreeCapOver(float2 at, float reach) { return reach - length(at) - 0.01; }
// under 0, straight between a lump's corners, nothing of it can show: at is a corner's place. A straight line between two corners
// of the rings (five sides or more) passes the middle at 0.8 or more of what their lengths say
static const float CAP_CORNER = 1.25;
float TreeCapCut(float2 at, float grown) { return grown * CAP_WIDE * (1.0 + 0.5 * CAP_LOBE) * CAP_CORNER - length(at); }
// the load a close tree's sprays keep as dusting on their needles: the caps carry the rest
float TreeDusting(float load) { return 0.45 * load; }
// how far a loaded bough hangs lower, m a metre from the trunk
static const float BOUGH_SAG = 0.05;
// what is left of the caps' height and the boughs' sag at d m: they sink toward LOD0's flat boughs before it takes over
float TreeCloseForm(float d) { return lerp(1.0, 0.35, smoothstep(0.8 * _TreeBandClose.z, 0.5 * (_TreeBandClose.z + _TreeBandClose.w), d)); }

// how open a trunk stands to the wind at a point, from its hold (KitParts.TUBE_HOLD on a bare one): boughs shelter it
float TreeTrunkOpen(float hold) { return smoothstep(0.12, 0.18, hold); }

// snow blown on to a trunk, s 1 facing the wind .. -1 behind: a thin line at first, half the trunk wide in deep snow
float TreeTrunkSnow(float s, float n, float load, float edge)
{
    return smoothstep(0.1, 0.5, s) * smoothstep(-edge, edge, 0.5 * s + 0.6 * n - (1.0 - 0.65 * load)) * saturate(8.0 * load);
}

// 0..1 snow on a near tree's fragment: TreeSnowCov, with the snow where the part's kind (KitMesh.Kind, faded with distance)
// puts it, and its light 0..1: a pad is brightest along the top of its branch and falls into blue shade between two, so
// deep snow still reads as branches. A snow ghost keeps its crust all over. lie is the noise led by the card's snow map
// (TreePadLie), edge half the width its edge fades over
float TreePadOf(float kind, float ghost) { return saturate(kind) * (1.0 - ghost) * _TreeSnowPads; }
float TreePadLie(float n, float map, float pad) { return TreePadNoise(n, map, TREE_PAD_K * pad); }
float TreeNearSnow(float up, float hold, float y, float n, float lie, float load, float ghost, float k, float kind, float edge,
    float2 normalXZ, out float light)
{
    float pad = TreePadOf(kind, ghost);
    float cov = TreeSnowCovOver(up, TreeSnowOver(hold, y, lie, load, k), edge, n, load, ghost, k);
    cov *= lerp(1.0, saturate(20.0 * load), pad); // a shaken bough is bare to the stem, where the map is highest
    light = lerp(0.88 + 0.12 * n, 0.66 + 0.34 * smoothstep(0.2, 0.85, lie), pad);
    float trunk = saturate(-kind) * (1.0 - ghost) * _TreeSnowPads;
    return lerp(cov, TreeTrunkSnow(dot(normalXZ, TREE_WINDWARD), n, load, edge) * TreeTrunkOpen(hold), trunk);
}
float TreeSnowAlpha(float a, float n, float ghost) { return saturate(a * (1.0 + 2.0 * ghost) + 0.3 * ghost * n); }

// three's GGX specular (F0 0.04, roughness 0.92), times n.l
float TreeGGX(float3 n, float3 l, float3 v)
{
    const float a = 0.92 * 0.92, a2 = a * a;
    float3 h = normalize(l + v);
    float nl = saturate(dot(n, l)), nv = clamp(abs(dot(n, v)), 1e-3, 1.0), nh = saturate(dot(n, h)), vh = saturate(dot(v, h));
    float f = 0.04 + 0.96 * exp2((-5.55473 * vh - 6.98316) * vh);
    float gv = nl * sqrt(a2 + (1.0 - a2) * nv * nv), gl = nv * sqrt(a2 + (1.0 - a2) * nl * nl);
    float dd = nh * nh * (a2 - 1.0) + 1.0;
    return f * (0.5 / max(gv + gl, 1e-6)) * a2 / (3.14159265 * dd * dd) * nl;
}

// what the needles add to the light (TS treeNeedleExtra, in Unity's light units: no 1/pi): the snow under the crown
// lights its underside, and the sun behind the needles shows through them, by through (the card's translucency over the
// cards' mean: 1 on average, more through thin needles, none through stems and bark; 1 where no map is drawn)
float3 TreeNeedleExtra(float3 alb, float3 n, float3 v, float cov, float3 ground, float3 sunDir, float3 sunColor, float through)
{
    float3 fill = ground * float3(0.85, 1.0, 1.05) * 0.35 * saturate(0.6 - 0.6 * n.y);
    float back = pow(saturate(dot(-v, sunDir)), 4.0) * smoothstep(0.0, 0.15, sunDir.y) * through;
    return alb * (fill + sunColor * float3(0.9, 1.15, 0.5) * 0.35 * back) * (1.0 - cov);
}
float3 TreeNeedleExtra(float3 alb, float3 n, float3 v, float cov, float3 ground, float3 sunDir, float3 sunColor)
{
    return TreeNeedleExtra(alb, n, v, cov, ground, sunDir, sunColor, 1.0);
}

// the card detail map's relief on the soft crown normal n: the tangent frame from the screen derivatives of the
// position and the uv (no mesh tangents: the cards keep the bent normal on both faces); d is the map's normal, -1..1
float3 TreeDetailNormal(float3 n, float3 dp1, float3 dp2, float2 du1, float2 du2, float2 d, float k)
{
    float3 r1 = cross(dp2, n), r2 = cross(n, dp1);
    float3 t = r1 * du1.x + r2 * du2.x, b = r1 * du1.y + r2 * du2.y;
    float s = rsqrt(max(max(dot(t, t), dot(b, b)), 1e-20));
    return normalize(n + k * s * (t * d.x + b * d.y));
}
float3 TreeDetailNormal(float3 n, float3 pos, float2 uv, float2 d, float k)
{
    return TreeDetailNormal(n, ddx(pos), ddy(pos), ddx(uv), ddy(uv), d, k);
}

// SPEC_K: the share of the direct specular the trees keep (pi: three's GGX against Unity's diffuse units)
static const float TREE_SPEC_K = 0.25 * 3.14159265;

#endif
