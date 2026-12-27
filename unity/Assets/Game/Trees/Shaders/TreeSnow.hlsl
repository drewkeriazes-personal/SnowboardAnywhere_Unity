// The snow on the trees as TreeRenderer.SetBands gives it, for the trees (TreeKit.hlsl) and the far forest the terrain paints
// past them (TerrainForest.hlsl), so both whiten together.
#ifndef GAME_TREE_SNOW_INCLUDED
#define GAME_TREE_SNOW_INCLUDED

float3 _TreeSnow;  // load, melt, ghost
float2 _TreeStorm; // the storm's part of the load, and the share of it still on the trees (TreeSnowDay.Storm, Keep)
float2 _TreeGhostZ; // the snow-ghost band (Unity y)
static const float3 TREE_SNOW_ALB = float3(0.83, 0.86, 0.94);

// how far a crown seen from afar leans to the eye for the sun, against straight up: enough to darken a stand looked at into
// the sun and brighten one with the sun behind you
#define FAR_CROWN_SIDE 0.35

// the mean over many trees of TreeSnowLoad (TreeKit.hlsl) at world height up (m)
float TreeSnowMean(float up)
{
    float ghost = _TreeSnow.z * smoothstep(_TreeGhostZ.x, _TreeGhostZ.y, up);
    return max(saturate(_TreeSnow.x - _TreeStorm.x * (1.0 - _TreeStorm.y)), ghost);
}

#endif
