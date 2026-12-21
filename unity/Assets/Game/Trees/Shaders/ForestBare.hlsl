// How leafless the pack's forest reads, 0 evergreen .. 1 a winter hardwood forest (TerrainLook sets it once per pack from
// Clumps.BareStand), and how much of the light a leafless crown takes (TreeSpecies.CrownOpacity, bare hardwood). The
// terrain's far forest and the clump impostors both read them, so the two keep one tone across their handover.
#ifndef GAME_FOREST_BARE_INCLUDED
#define GAME_FOREST_BARE_INCLUDED

float _ForestBare;
#define BARE_OPACITY 0.4

#endif
