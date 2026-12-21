// The season's snowpack and the plants that show through it far off (port of game/src/sim/Snowpack.ts SNOWPACK_GLSL and
// game/src/terrain/TerrainMaterial.ts's BUG-081 term). _TerrainSnowpack = (base, fresh, sun, override or -1) as
// TerrainLook.SetSnowpack packs a Sim.SnowpackState; the constants are Sim.Snowpack's, and TerrainFarLookTests holds this
// file to it on the GPU. Positions and normals are in the TS frame (x east, y up, z south).
#ifndef SBA_TERRAIN_SNOWPACK
#define SBA_TERRAIN_SNOWPACK
#include "TerrainNoise.hlsl"

float4 _TerrainSnowpack;

// the snowpack depth (m) at height z on ground with normal n: open ground, no canopy interception (Sim.Snowpack's stand 0),
// as this term only shows past the drawn trees on open far ground
float snowpackDepth(float z, float3 n)
{
    if (_TerrainSnowpack.w >= 0.0) return _TerrainSnowpack.w;
    float s = length(n.xz);
    float k = min(1.0, s / 0.35); // ASPECT_SLOPE
    float south = s > 1e-4 ? n.z / s : 0.0; // the normal leans south (+z) on a south-facing slope
    float sw = max(0.0, south) * k, nw = max(0.0, -south) * k;
    float ek = clamp(0.35 + 1.18 * (z - 2450.0) / 1000.0, 0.2, 1.25); // K_LO, K_PER_KM, Z_LO, K_MIN, K_MAX
    return max(0.0, _TerrainSnowpack.x * ek * (1.0 - _TerrainSnowpack.z * sw + 0.1 * nw)) + _TerrainSnowpack.y; // NORTH 0.1
}

// open ground far off (sage, grass and low shrub on the sun slopes) shows through where the snowpack is thinner than it
// stands (VEG_LO..VEG_HI m), from VEG_NEAR m (full by VEG_FULL; nearer, the shrub instances show it), at most VEG_MAX of a
// pixel (the snow between the plants stays white)
#define VEG_LO 0.25
#define VEG_HI 1.0
#define VEG_NEAR 900.0
#define VEG_FULL 2200.0
#define VEG_MAX 0.6
#define VEG_COL float3(0.17, 0.15, 0.115)

// how much of the snow at wp the plants take (0..VEG_MAX), in patches: 40 m stands and 12 m clumps, the clumps fading once
// a pixel (pix, m) is wider than a few metres. None near the rider or on groomed snow (groom 0..1).
float plantCover(float3 wp, float3 n, float dist, float groom, float pix)
{
    float far = smoothstep(VEG_NEAR, VEG_FULL, dist);
    if (far <= 0.0 || groom >= 1.0) return 0.0;
    float patch = vnoise(wp * 0.025 + 1.7) * 0.6 + lerp(0.5, vnoise(wp * 0.08 + 4.2), 1.0 - smoothstep(3.0, 9.0, pix)) * 0.4;
    return (1.0 - smoothstep(VEG_LO, VEG_HI, snowpackDepth(wp.y, n))) * far * (1.0 - groom) * smoothstep(0.2, 0.8, patch) * VEG_MAX;
}

#endif
