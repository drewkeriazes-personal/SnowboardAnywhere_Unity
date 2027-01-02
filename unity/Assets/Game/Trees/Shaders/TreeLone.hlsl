// How much wider (x) and taller (y) a tree is drawn d metres from the camera, the same in every LOD and in the far shadows. Real
// trees read bigger than the map's from a few hundred metres (docs/dev/trees.md > Growing with distance); within 60 m, where the
// rider threads them, they are the map's size
#ifndef GAME_TREE_LONE_INCLUDED
#define GAME_TREE_LONE_INCLUDED

// a conifer alone on open snow (TreeCell.Lone): past 400 m its crown is a few pixels wide and melts into the bright snow round
// it, so it widens further. Across a valley half goes again, or the trees in a glade there close it up
float2 TreeLoneGrowth(float d)
{
    float2 grown = float2(0.6, 0.8) * smoothstep(60.0, 280.0, d);
    grown.x += 0.7 * smoothstep(400.0, 1200.0, d);
    return 1.0 + grown * (1.0 - 0.5 * smoothstep(1800.0, 2800.0, d));
}

// a tree in a stand or along its edge: less, and none left where the impostors' own widening has taken over (TreeFatAt)
float2 TreeStandGrowth(float d)
{
    return 1.0 + float2(0.2, 0.35) * smoothstep(60.0, 280.0, d) * (1.0 - smoothstep(1000.0, 1800.0, d));
}

#endif
