// The snow and terrain terms a perf run or a still can switch off, one bit each: TerrainTerm in TerrainTerms.cs holds the
// same values. The tracks and boot prints read the snow's bits too, so one switch covers every snow surface.
#ifndef SBA_TERRAIN_TERMS
#define SBA_TERRAIN_TERMS

#define TERM_SNOW_BUMP (1 << 0)
#define TERM_CORDUROY (1 << 1)
#define TERM_ROCK_SURFACES (1 << 2)
#define TERM_ROCK_NOISE (1 << 3)
#define TERM_SNOW_TONE (1 << 4)
#define TERM_GLINTS (1 << 5)
#define TERM_COVER_LEVELS (1 << 6)
#define TERM_MOGULS (1 << 7)
#define TERM_TIMBER_CROWNS (1 << 8)
#define TERM_SHADOW_LOOKUPS (1 << 9)
#define TERM_OLD_TRACKS (1 << 10)
#define TERM_CHOP (1 << 11)
#define TERM_PLANTS (1 << 12)
#define TERM_SKY_VISIBILITY (1 << 13)
#define TERM_PLAIN_BASE (1 << 14)
#define TERM_TREE_SHADE (1 << 15)
#define TERM_TRACK_LIGHT (1 << 16)
#define TERM_TRENCH_SHADOW (1 << 17)
#define TERM_SHADOW_EDGE (1 << 18)
#define TERM_SNOW_DETAIL (1 << 19)
#define TERM_CORDUROY_RIBS (1 << 20)
#define TERM_SNOW_ICE (1 << 21)
#define TERM_FAR_RELIEF (1 << 22)
#define TERM_MOUNTAIN_SHADE (1 << 23)
#define TERM_SKI_LINES (1 << 24)
#define TERM_SKY_SHADE (1 << 25)
#if defined(_TERRAIN_TERMS)
    int _TerrainTermsOff;
    #define TERM_ON(bit) ((_TerrainTermsOff & (bit)) == 0)
    #define TERM_BRANCH [branch]
#else
    #define TERM_ON(bit) true
    #define TERM_BRANCH // [branch] on a constant condition is fxc warning X3554
#endif

#endif
