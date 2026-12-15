// The rider's clothes in the wind of its own speed: every vertex moves by the sway mask (the colour stream's R, RigMesh:
// 1 at the hem, cuffs and hood, 0 at the attachment rings and on anything unmarked) times an amplitude that grows with
// the apparent wind. The same function runs in every pass that draws the rider (lit, shadow, depth, depth normals), so
// the shadow and the screen-space occlusion move with the cloth. The wave's phase is in object space, so the flapping
// pattern stays on the body as it turns and keeps its precision far from the pack origin.
#ifndef SNOWBOARDANYWHERE_RIDER_WIND
#define SNOWBOARDANYWHERE_RIDER_WIND

// xyz: the apparent wind (world, m/s, minus the rider's velocity); w: the view's own clock (s), so a still draws the
// same flutter every run. RiderSnow reads the global RiderView sets; a ghost's material declares its own in its
// per-material buffer (define RIDER_WIND_PER_MATERIAL before including) so the SRP Batcher keeps batching it.
#ifndef RIDER_WIND_PER_MATERIAL
float4 _RiderWind;
#endif

// at most 3 cm of flap, none below a walk (2 m/s) and all of it from 20 m/s
static const float RIDER_WIND_AMP = 0.03, RIDER_WIND_FROM = 2.0, RIDER_WIND_FULL = 20.0;

// `positionOS` moved by the wind, `mask` (0..1) of the full flap: two sines at unrelated rates read as gusts, along a
// blend of the wind and the surface normal (billowing), plus a steady half amplitude trailing downwind
float3 RiderWindOffset(float3 positionOS, float3 normalOS, float mask)
{
    float speed = length(_RiderWind.xyz);
    float amp = RIDER_WIND_AMP * smoothstep(RIDER_WIND_FROM, RIDER_WIND_FULL, speed) * saturate(mask);
    if (amp <= 0.0) return positionOS;
    float3 dir = _RiderWind.xyz / speed;
    float3 n = TransformObjectToWorldNormal(normalOS);
    float t = _RiderWind.w;
    float flap = 0.7 * sin(dot(positionOS, float3(9.1, 5.3, 7.7)) + t * 13.0)
               + 0.3 * sin(dot(positionOS, float3(-6.1, 11.9, 3.7)) + t * 21.7);
    float3 along = SafeNormalize(0.6 * dir + 0.4 * n);
    return positionOS + TransformWorldToObjectDir(amp * (flap * along + 0.5 * dir), false);
}

#endif
