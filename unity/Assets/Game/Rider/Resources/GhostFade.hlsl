// The time trial ghost's fade near the camera (GhostBody.shader, GhostGlow.shader): a fragment closer than _FadeNear m
// is gone, one past _FadeFar m is whole, so riding through the ghost never fills the screen.
#ifndef GHOST_FADE_INCLUDED
#define GHOST_FADE_INCLUDED
half GhostCameraFade(float3 positionWS, float fadeNear, float fadeFar)
{
    return smoothstep(fadeNear, fadeFar, distance(positionWS, _WorldSpaceCameraPos));
}
#endif
