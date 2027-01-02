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

// The share of a far tree's needles under snow at a load, from its baked masks: half is the cover at half a load, full at a whole
// one. Under the half it follows the near trees' own cover (TreeSnowCovOver), which starts late: a straight line would leave
// the far forest pale on a day when the trees beside you are dark.
float TreeFarSnow(float half01, float full, float load)
{
    return load < 0.5 ? half01 * pow(saturate(load * 2.0), 2.2) : lerp(half01, full, load * 2.0 - 1.0);
}

// the mean over many trees of TreeSnowLoad (TreeKit.hlsl) at world height up (m)
float TreeSnowMean(float up)
{
    float ghost = _TreeSnow.z * smoothstep(_TreeGhostZ.x, _TreeGhostZ.y, up);
    return max(saturate(_TreeSnow.x - _TreeStorm.x * (1.0 - _TreeStorm.y)), ghost);
}

#endif
