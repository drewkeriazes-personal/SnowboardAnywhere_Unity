// FEAT-431 (U-42): TS rockShader.ts NOISE_GLSL, the same hash and value noise, so the rock and talus patches land where
// the TS game draws them (and where the TS rider's grip reads them, rockCover.ts). Positions are in the TS frame.
#ifndef SBA_TERRAIN_NOISE
#define SBA_TERRAIN_NOISE

float hash3(float3 p) { p = frac(p * 0.3183099 + float3(0.1, 0.2, 0.3)); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }

float vnoise(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(hash3(i), hash3(i + float3(1, 0, 0)), f.x), lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x), lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// vnoise and its x, y gradient in one evaluation (z held fixed): the snow relief's slope without TS's two extra finite
// difference taps per octave (FEAT-431's cut: 9 noise evaluations instead of 27)
float3 vnoiseD(float3 x)
{
    float3 i = floor(x), f = frac(x);
    float3 u = f * f * (3.0 - 2.0 * f);
    float2 du = 6.0 * f.xy * (1.0 - f.xy);
    float a = lerp(hash3(i), hash3(i + float3(0, 0, 1)), u.z);
    float b = lerp(hash3(i + float3(1, 0, 0)), hash3(i + float3(1, 0, 1)), u.z);
    float c = lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(0, 1, 1)), u.z);
    float d = lerp(hash3(i + float3(1, 1, 0)), hash3(i + float3(1, 1, 1)), u.z);
    float k = a - b - c + d;
    return float3(a + (b - a) * u.x + (c - a) * u.y + k * u.x * u.y, du * float2(b - a + k * u.y, c - a + k * u.x));
}

// TS fbm2
float fbm2(float2 p) { return 0.6 * vnoise(float3(p, 0.0)) + 0.3 * vnoise(float3(p * 2.1, 1.7)) + 0.1 * vnoise(float3(p * 4.3, 3.1)); }

// fbm2 with its gradient
float3 fbm2D(float2 p)
{
    float3 a = vnoiseD(float3(p, 0.0)), b = vnoiseD(float3(p * 2.1, 1.7)), c = vnoiseD(float3(p * 4.3, 3.1));
    return float3(0.6 * a.x + 0.3 * b.x + 0.1 * c.x, 0.6 * a.yz + 0.63 * b.yz + 0.43 * c.yz);
}

#endif
