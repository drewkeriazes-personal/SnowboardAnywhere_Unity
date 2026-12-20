// The rider's clothes in the wind of its own speed: every vertex moves by the sway mask (the colour stream's R, RigMesh:
// 1 at the hem, cuffs and hood, the whole top's share on the jacket, 0 at the attachments and on anything unmarked) times
// the flap RiderView works out from the speed and the fit (WindTune, so the shader holds no tuning). The same function
// runs in every pass that draws the rider (lit, shadow, depth, depth normals), so the shadow and the screen-space
// occlusion move with the cloth. The wave's phase is in object space, so the flapping pattern stays on the body as it
// turns and keeps its precision far from the pack origin.
#ifndef SNOWBOARDANYWHERE_RIDER_WIND
#define SNOWBOARDANYWHERE_RIDER_WIND

// xyz: downwind (world, against the rider's velocity) times the full flap (m); w: the wave's phase, the view's own clock
// times the rate, so a still draws the same flutter every run. RiderSnow reads the global RiderView sets; a ghost's
// material declares its own in its per-material buffer (define RIDER_WIND_PER_MATERIAL before including) so the SRP
// Batcher keeps batching it.
#ifndef RIDER_WIND_PER_MATERIAL
float4 _RiderWind;
#endif

// `v` kept out of the surface (never against its normal `n`, so cloth never goes into what it covers) and off the board
// (never down in the world: the deck and the snow are below the rider): the nearest such offset, the projection onto the
// two half-spaces' intersection (v itself, onto one plane, or along their shared line)
float3 RiderWindKeepOut(float3 v, float3 n)
{
    float vn = dot(v, n);
    if (vn >= 0.0 && v.y >= 0.0) return v;
    float3 edge = cross(n, float3(0, 1, 0));
    float ll = dot(edge, edge);
    float3 best = ll > 1e-8 ? dot(v, edge) / ll * edge : float3(0, 0, 0);
    float3 surface = v - vn * n;
    if (surface.y >= 0.0 && dot(v - surface, v - surface) < dot(v - best, v - best)) best = surface;
    float3 level = float3(v.x, 0, v.z);
    if (dot(level, n) >= 0.0 && dot(v - level, v - level) < dot(v - best, v - best)) best = level;
    return best;
}

// `positionOS` moved by the wind, `mask` (0..1) of the full flap: two sines at unrelated rates read as gusts, from none to
// 1.5 times the flap downwind. One direction for every vertex, so pieces that meet (a sleeve in the shoulder, the hood on
// the back, the collar on the neck) move as one where their masks agree; only the keep-out reads the normal.
float3 RiderWindOffset(float3 positionOS, float3 normalOS, float mask)
{
    float full = length(_RiderWind.xyz);
    float amp = full * saturate(mask);
    if (amp <= 0.0) return positionOS;
    float3 dir = _RiderWind.xyz / full;
    float3 n = TransformObjectToWorldNormal(normalOS);
    float t = _RiderWind.w;
    float flap = 0.7 * sin(dot(positionOS, float3(9.1, 5.3, 7.7)) + t * 13.0)
               + 0.3 * sin(dot(positionOS, float3(-6.1, 11.9, 3.7)) + t * 21.7);
    float3 off = RiderWindKeepOut(amp * 0.75 * (1.0 + flap) * dir, n);
    return positionOS + TransformWorldToObjectDir(off, false);
}

#endif
