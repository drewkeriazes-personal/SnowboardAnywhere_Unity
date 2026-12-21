// How leafless the pack's forest reads, 0 evergreen .. 1 a winter hardwood forest (TerrainLook sets it once per pack from
// Clumps.BareStand), and how much of the light a leafless crown takes (TreeSpecies.CrownOpacity, bare hardwood). The
// terrain's far forest and the clump impostors both read them, so the two keep one tone across their handover.
#ifndef GAME_FOREST_BARE_INCLUDED
#define GAME_FOREST_BARE_INCLUDED

float _ForestBare;
#define BARE_OPACITY 0.4

// How much of a far leafless crown reads as the snow behind its twigs, along `toCrown` (camera to crown): none at eye
// level, where the next stand or the sky is behind it, all the light it lets through from about 7 degrees down; and only
// once a crown is a few pixels (past about 1 km), so a near tree keeps its own twigs. The impostors and clumps draw it as
// snow cover, so a bare stand from the air is a grey-brown haze over white. The snow it shows lies in the same twigs'
// shadows, so it is (1 - opacity) of (1 - opacity) light.
float BareSeeThrough(float3 toCrown)
{
    float d = length(toCrown);
    return (1.0 - BARE_OPACITY) * (1.0 - BARE_OPACITY) * _ForestBare * smoothstep(0.01, 0.12, -toCrown.y / max(d, 1e-3)) * smoothstep(700.0, 2000.0, d);
}

#endif
