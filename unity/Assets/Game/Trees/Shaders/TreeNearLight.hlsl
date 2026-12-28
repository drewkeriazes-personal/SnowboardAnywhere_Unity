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

// n bent by a height field (m) from its screen derivatives (Mikkelsen, bump mapping unparametrized surfaces)
float3 TreeLumpNormal(float3 n, float3 pos, float height)
{
    float3 dx = ddx(pos), dy = ddy(pos), rx = cross(dy, n), ry = cross(n, dx);
    float det = dot(dx, rx);
    float3 slope = sign(det) * (ddx(height) * rx + ddy(height) * ry);
    return normalize(max(abs(det), 1e-9) * n - slope);
}

#endif
