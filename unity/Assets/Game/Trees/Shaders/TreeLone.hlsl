// How much wider (x) and taller (y) a conifer alone on open snow (TreeCell.Lone) is drawn d metres from the camera: the same in
// every LOD and in its shadow. A crown a few pixels wide melts into the bright snow round it, where the same crown in a stand
// stands against its neighbours. Half of it goes again across a valley, or the trees in a glade there close it up
#ifndef GAME_TREE_LONE_INCLUDED
#define GAME_TREE_LONE_INCLUDED

float2 TreeLoneGrowth(float d)
{
    return 1.0 + float2(1.3, 0.5) * smoothstep(400.0, 1200.0, d) * (1.0 - 0.5 * smoothstep(1800.0, 2800.0, d));
}

#endif
