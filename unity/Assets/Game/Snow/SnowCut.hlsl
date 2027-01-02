// What a board or a boot cut into the snow is lit by: the terrain's own snow light (TerrainSnow.hlsl), under the sky and
// the trees its ground sees, less what the cut's own walls take. The shadow map's 15 to 20 cm texels can't hold a 5 to
// 25 cm trench, so its shadow is worked out from the cross-section (horizon mapping, with one known horizon a side).
#ifndef SBA_SNOW_CUT
#define SBA_SNOW_CUT
#include "Assets/Game/Terrain/Shaders/TerrainNoise.hlsl"
#include "Assets/Game/Terrain/Shaders/TerrainSnow.hlsl"
#include "Assets/Game/Terrain/Shaders/TerrainGroomed.hlsl"
#include "Assets/Game/Terrain/Shaders/TerrainDetail.hlsl"

float4 _TerrainPackOrigin;
// the player's board or skis as drawn (SnowTracks.SetBoard): world to deck (x across, y up, z along), the other ski's the same,
// and half its length, half its width, how far along its middle is (m), 0 with none, and 1 where there is another ski
float4x4 _TrackBoardFrom, _TrackSkiFrom;
float4 _TrackBoardHalf;

// how far a wall's shadow eases at its edge: a base (m) and a share of the wall's height, as snow scatters light into it
#define CUT_SOFT 0.004
#define CUT_SOFT_SHARE 0.12
// what is left of the sun in a wall's shadow, through and between the snow walls
#define CUT_LEFT 0.12
// the share of the light a cut's snow walls hand on to each other: what the sky they hide gives back
#define CUT_BOUNCE 0.62

// How much of the sun reaches a point `reach` m across from a wall top standing `wall` m over it. sun2: the sun's direction
// across the cut (toward that wall, above 0) and up from the snow
float CutSun(float wall, float reach, float2 sun2)
{
    float over = wall - reach * sun2.y / max(sun2.x, 0.02);
    float soft = CUT_SOFT + CUT_SOFT_SHARE * max(wall, 0.0);
    return lerp(1.0, CUT_LEFT, smoothstep(-soft, soft, over) * smoothstep(0.0, 0.05, sun2.x));
}

// how much of the sky fill is left between two walls: x and y each wall's reach and height over the point (m)
float CutSky(float2 left, float2 right)
{
    float2 up = max(float2(left.y, right.y), 0.0), away = max(float2(left.x, right.x), 0.002);
    float2 open = away / sqrt(away * away + up * up);
    float seen = 0.5 * (open.x + open.y);
    return seen / (1.0 - CUT_BOUNCE * (1.0 - seen));
}

// m: the least a track's depth is pulled toward the eye, and how far past the snow in front of it the floor is
#define CUT_PULL 0.09
#define CUT_CLEAR 0.02
// m: how far the terrain's triangles can stand over the height the track was laid on
#define CUT_TERRAIN 0.02
// the lowest a sight line runs to the snow (the sine) that the floor is pulled out for in full
#define CUT_GRAZING 0.2

// m: how far past the snow the floor comes under his own board, which is under a deck lying on it
#define CUT_UNDER 0.002
// m: the deck's top over its base, and how much further out its nose and tail are than its waist
#define BOARD_TOP 0.022
#define BOARD_FLARE 0.025

// Whether the sight line from a track's point, `high` m over the snow, meets the board at `board` as drawn, round ends and all, where the
// board is not under the snow: there the snow as drawn hides it, and the track goes on. `flare`: how far out past its waist (m)
bool BehindOne(float4x4 board, float3 ws, float3 eye, float3 up, float high, float flare)
{
    float3 from = mul(board, float4(ws, 1.0)).xyz, way = mul((float3x3)board, eye);
    float2 t = (float2(0.0, BOARD_TOP) - from.y) / (abs(way.y) < 0.001 ? 0.001 : way.y); // at its base and its top
    float4 at = abs(float4(from.xz + way.xz * t.x, from.xz + way.xz * t.y) - float4(0.0, _TrackBoardHalf.z, 0.0, _TrackBoardHalf.z));
    at.yw = max(at.yw - (_TrackBoardHalf.x - _TrackBoardHalf.y), 0.0);
    bool2 meets = float2(length(at.xy), length(at.zw)) < _TrackBoardHalf.y + flare;
    bool2 seen = high + t * dot(eye, up) > -CUT_TERRAIN;
    return (meets.x && t.x > 0.0 && seen.x) || (meets.y && t.y > 0.0 && seen.y);
}

// behind the board, or either ski
bool BehindBoard(float3 ws, float3 eye, float3 up, float high, float flare)
{
    if (_TrackBoardHalf.x <= 0.0) return false;
    return BehindOne(_TrackBoardFrom, ws, eye, up, high, flare)
        || (_TrackBoardHalf.w > 0.0 && BehindOne(_TrackSkiFrom, ws, eye, up, high, flare));
}

// How far (m) toward the eye to take the depth of a track's point `high` m over the snow, `off` m across it. The snow as
// drawn has no hole in it, so it covers the floor unless that is taken out along the sight line to where the line leaves
// the snow: through the track's own opening (`open2`: its left and right edge, m), and not behind the board, which it would
// draw over. `over`: how far (m) the snow as drawn stands over the ribbon's straight run. `range`: the more of it that depth
// needs at this distance (m)
float CutPull(float3 ws, float3 eye, float3 up, float3 across, float off, float high, float2 open2, float over, float range)
{
    float rise = max(dot(eye, up), CUT_GRAZING), below = max(-high, 0.0);
    float leaves = off + below * dot(eye, across) / rise;
    float past = max(leaves - open2.y, -open2.x - leaves);
    float reach = (below + over + CUT_TERRAIN) / rise;
    // looked down on, CUT_PULL along the line stands the floor over the deck, so behind the board it only comes level with the
    // snow. Where that shows the floor and not the plain snow, the whole of the board's outline can be kept clear
    float most = CUT_PULL + range, level = (below + over + CUT_UNDER) / rise;
    if (BehindBoard(ws, eye, up, high, level < most ? BOARD_FLARE : 0.0)) return min(most, level);
    return max(CUT_PULL, CUT_CLEAR + reach * (1.0 - smoothstep(0.02, 0.06, past))) + range;
}

// 1 on a cut's floor and low on its walls, 0 at the snow's height
float CutFloor(float high) { return smoothstep(0.0, -0.012, high); }

// The cut's own grain at a world point `high` m over the snow, `off` m across it: fine lines the length of the floor where
// the base slid, broken snow on the walls and lips. xyz the slope to take off the normal (Unity), w the tone about 0
float4 CutGrain(float3 ws, float3 across, float off, float high)
{
    float near = 1.0 - smoothstep(CLOSE_FROM, CLOSE_FAR, distance(ws, _WorldSpaceCameraPos)), cut = CutFloor(high);
    float2 p = ws.xz + _TerrainPackOrigin.xy, line2 = float2(off, 0.06 * vnoise(float3(p * 0.2, 5.0)));
    float3 slid = SnowDetail(line2, ddx(line2), ddy(line2), 0.45, DETAIL_GRAIN);
    float3 loose = SnowDetail(p, ddx(p), ddy(p), 0.83, DETAIL_CLODS);
    return float4(across * (0.28 * slid.x * cut) + float3(loose.x, 0.0, loose.y) * (0.4 * (1.0 - cut)),
        0.05 * slid.z * cut + 0.06 * loose.z * (1.0 - cut)) * near;
}

// The ice the terrain draws at a world point on the snow, 0 to 1, so a patch runs on through the cut. cover: the ground's
// groomed and canopy shares
float CutIce(float3 ws, float3 up, float2 cover)
{
    float close = 1.0 - smoothstep(CLOSE_FROM, CLOSE_FAR, distance(ws, _WorldSpaceCameraPos));
    float3 wp = float3(ws.x + _TerrainPackOrigin.x, ws.y + _TerrainPackOrigin.z, -(ws.z + _TerrainPackOrigin.y));
    float ice = 0.0;
    [branch] if (close > 0.0)
        ice = close * IcePatches(wp, IceShare(float2(wp.x, -wp.z), wp.y, float3(up.x, up.y, -up.z), cover.y, cover.x));
    return ice;
}

// The colour of a cut where it runs over `ice`: the base leaves the ice a little paler with fine white scratches along it
// (scratch -1..1), an edge a thin white line, and the lips are white chips
float3 CutIceColor(float3 snow, float ice, float high, float halfWidth, float scratch)
{
    float knife = 1.0 - smoothstep(0.02, 0.1, halfWidth);
    float frost = lerp(0.6, lerp(0.35 + 0.35 * scratch, 0.85, knife), CutFloor(high));
    return lerp(snow, lerp(ICE_ALBEDO, SNOW, frost), ice);
}

// what the ground at a world point sees of the sky, as the terrain has it: x under the hills and the canopy (SnowSurface.ao),
// y past what stands near it (open)
float2 CutGround(float3 ws, float3 up)
{
    float2 pxy = ws.xz + _TerrainPackOrigin.xy;
    float dist = distance(ws, _WorldSpaceCameraPos);
    float3 cov = coverForest(pxy, dist);
    float stand = cov.x * cov.y;
    return float2(skyVisibility(pxy, dist) * (1.0 - 0.28 * stand), SkyLeft(ws, pxy, up, stand));
}

#endif
