// Groomed snow as the terrain and a halfpipe's mesh both draw it: its colour, the spring snow's tint and the corduroy. One
// home, so a pipe's deck runs on into the groomed snow beside it. Positions are in the TS frame; needs TerrainNoise.hlsl.
#ifndef SBA_TERRAIN_GROOMED
#define SBA_TERRAIN_GROOMED

#define GROOMED float3(0.97, 0.98, 1.0)
#define SPRING_TINT float3(0.975, 0.955, 0.925)
#define CORD_FREQ 3.3
#define PASS_W 4.2
// a park lane's corduroy: the finisher's fine ribs, about 7 cm apart and shallow, so they read up close and in low sun
// and fade out within a few metres (Commons: Wintersports terrain park P1391); the runs keep TS's 30 cm
#define CORD_FREQ_PARK 15.0
#define CORD_N_PARK 0.04

// corduroy across the fall line (TS corduroy): x ridge profile (faded by distance), y its slope, zw the across-slope
// direction (TS xz); passTone the groomer pass tone, seam its edge weight
// dx, dy: wp's screen derivatives (the ridges' fwidth from them, so this can run inside a branch); freq the ridges
// per m; exact: the direction as given, not snapped to 15 degree bins (a park lane's direction is one line, and
// blending two bins' ridges there beats into broad bands)
float4 corduroy(float3 wp, float3 dx, float3 dy, float2 fallDir, float freq, bool exact, out float passTone,
    out float seam)
{
    float nl = length(fallDir);
    float2 down = nl > 1e-4 ? fallDir / nl : float2(0.0, 1.0);
    float conf = lerp(0.35, 1.0, smoothstep(0.03, 0.08, nl));
    float a = atan2(-down.x, down.y);
    a = a - PI * floor(a / PI);
    const float bin = PI / 12.0;
    float k0 = floor(a / bin), t = smoothstep(0.25, 0.75, frac(a / bin));
    if (exact) { k0 = a / bin; t = 0.0; }
    float2 d0 = float2(cos(k0 * bin), sin(k0 * bin)), d1 = float2(cos((k0 + 1.0) * bin), sin((k0 + 1.0) * bin));
    float u0 = dot(wp.xz, d0), u1 = dot(wp.xz, d1);
    float u = lerp(u0, u1, t);
    float2 dir = lerp(d0, d1, t);
    float fu = abs(dot(dx.xz, dir)) + abs(dot(dy.xz, dir)); // fwidth(u)
    float aa = (1.0 - smoothstep(0.2, 0.55, fu * freq)) * conf;
    float s0, c0, s1, c1;
    sincos(u0 * freq * TWO_PI, s0, c0); sincos(u1 * freq * TWO_PI, s1, c1);
    float pu = u / PASS_W;
    passTone = hash3(float3(floor(pu), 3.0, 11.0));
    seam = smoothstep(0.93, 1.0, abs(frac(pu) - 0.5) * 2.0) * (1.0 - smoothstep(0.3, 1.2, fu / PASS_W * 8.0));
    return float4(lerp(s0, s1, t) * aa, lerp(c0, c1, t) * aa, normalize(dir));
}

#endif
