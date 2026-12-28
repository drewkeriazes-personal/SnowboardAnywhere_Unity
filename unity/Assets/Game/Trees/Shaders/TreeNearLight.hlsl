// The light on a tree up close: where to ask whether another stand or a ridge shades it, the light sunlit snow throws back
// up under its boughs, the needles' wax in the sky's light, and the snow on a bough as a lump rather than paint.
#ifndef GAME_TREE_NEAR_LIGHT_INCLUDED
#define GAME_TREE_NEAR_LIGHT_INCLUDED

// Where the sun reaches the crown from, y m up a tree at base: from the trunk toward the sun (l) until past the crown's side
// or over its tip. Asked there, the shadow map answers for what stands beyond the tree. Asked on the boughs, it answers
// for the tree's own cards, which leaves a crown's far side near black
float3 TreeShadePoint(float3 base, float h, float r, float y, float3 l)
{
    float side = (1.3 * r + 0.5) / max(length(l.xz), 1e-3), top = (max(h - y, 0.0) + 0.5) / max(l.y, 1e-3);
    return base + float3(0.0, y, 0.0) + l * min(side, top);
}

// the share of the sun that comes up off the snow round the tree to a surface facing n: the snow gives back 0.8 of the sun
// on it, and the crown's own boughs hide about half
float TreeSnowBounce(float3 n, float3 l) { return 0.8 * 0.5 * saturate(l.y) * (0.5 - 0.5 * n.y); }

// a needle's wax gives back this much of the sky's light uncoloured, so shaded needles are grey green, not black
static const float TREE_WAX = 0.04;

// TreeSnowNoise with its slope (yzw a unit of x), from the same eight corners
float4 TreeSnowNoiseSlope(float3 x)
{
    float3 i = floor(x), f = frac(x), u = f * f * (3.0 - 2.0 * f), du = 6.0 * f * (1.0 - f);
    float4 near = float4(TreeSnowHash(i), TreeSnowHash(i + float3(1, 0, 0)),
        TreeSnowHash(i + float3(0, 1, 0)), TreeSnowHash(i + float3(1, 1, 0)));
    float4 far = float4(TreeSnowHash(i + float3(0, 0, 1)), TreeSnowHash(i + float3(1, 0, 1)),
        TreeSnowHash(i + float3(0, 1, 1)), TreeSnowHash(i + float3(1, 1, 1)));
    float4 c = lerp(near, far, u.z), z = far - near;
    float2 r = lerp(c.xz, c.yw, u.x), rz = lerp(z.xz, z.yw, u.x);
    return float4(lerp(r.x, r.y, u.y), du * float3(lerp(c.y - c.x, c.w - c.z, u.y), r.y - r.x, lerp(rz.x, rz.y, u.y)));
}

// The lumps snow lies in on a bough, of two sizes (17 and 8 cm) turned from each other so they fall in no rows: x 0..1, yzw
// its slope a metre. at is the place on the tree at rest (m), px a pixel's width there (m): a lump the pixels can't show
// keeps its place but not its slope, which would sparkle
static const float LUMP_WIDE = 6.0, LUMP_SMALL = 13.0;
static const float3x3 LUMP_TURN = float3x3(0, 0.8, 0.6, -0.8, 0.36, -0.48, -0.6, -0.48, 0.64);
float4 TreeSnowLumps(float3 at, float px)
{
    float4 wide = TreeSnowNoiseSlope(at * LUMP_WIDE), small = TreeSnowNoiseSlope(mul(LUMP_TURN, at) * LUMP_SMALL);
    float2 seen = 1.0 - smoothstep(0.1, 0.4, px * float2(LUMP_WIDE, LUMP_SMALL));
    return float4(lerp(wide.x, small.x, 0.4), 0.6 * LUMP_WIDE * seen.x * wide.yzw + 0.2 * LUMP_SMALL * seen.y * mul(small.yzw, LUMP_TURN));
}

// n on snow whose height falls away by slope (m a m)
float3 TreeLumpNormal(float3 n, float3 slope) { return normalize(n - (slope - n * dot(slope, n))); }

#endif
