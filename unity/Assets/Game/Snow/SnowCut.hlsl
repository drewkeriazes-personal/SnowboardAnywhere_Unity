// What a board or a boot cut into the snow is lit by: the terrain's own snow light (TerrainSnow.hlsl), under the sky and
// the trees its ground sees, less what the cut's own walls take. The shadow map's 15 to 20 cm texels can't hold a 5 to
// 25 cm trench, so its shadow is worked out from the cross-section (horizon mapping, with one known horizon a side).
#ifndef SBA_SNOW_CUT
#define SBA_SNOW_CUT
#include "Assets/Game/Terrain/Shaders/TerrainNoise.hlsl"
#include "Assets/Game/Terrain/Shaders/TerrainSnow.hlsl"

float4 _TerrainPackOrigin;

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

// the ground's sky visibility and canopy shade at a world point, as the terrain takes them
float CutGround(float3 ws)
{
    float2 pxy = ws.xz + _TerrainPackOrigin.xy;
    float dist = distance(ws, _WorldSpaceCameraPos);
    float3 cov = coverForest(pxy, dist);
    return skyVisibility(pxy, dist) * (1.0 - 0.28 * cov.x * cov.y);
}

#endif
