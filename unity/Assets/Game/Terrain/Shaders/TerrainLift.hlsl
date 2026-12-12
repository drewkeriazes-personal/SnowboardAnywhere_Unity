// The canopy lift (port of game/src/terrain/TerrainMaterial.ts, FEAT-153): past the drawn trees' reach (_TerrainTreeReach,
// TS uLiftNear) forested ground rises by its canopy (the chunk vertex's lift, TerrainLift.cs), fading in over LIFT_RAMP m,
// so a ridge far off keeps a treed skyline where no tree is drawn. The terrain's Forward, DepthOnly and DepthNormals
// passes move their vertices with it, so the depth texture is the drawn surface; the ShadowCaster does not, as TS (three.js
// draws shadows with its own depth material), and the lift starts kilometres past the shadows.
#ifndef SBA_TERRAIN_LIFT
#define SBA_TERRAIN_LIFT

#define LIFT_RAMP 2000.0
float _TerrainTreeReach;

// ws: the vertex in world space (m); cam: the camera's; lift: the vertex's lift (m)
float3 TerrainLiftAt(float3 ws, float lift, float3 cam)
{
    if (lift > 0.0) ws.y += lift * smoothstep(_TerrainTreeReach, _TerrainTreeReach + LIFT_RAMP, distance(cam, ws));
    return ws;
}

#endif
