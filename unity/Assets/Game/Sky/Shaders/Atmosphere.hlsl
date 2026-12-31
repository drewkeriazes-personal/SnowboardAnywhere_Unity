// The tone mapping and the haze of the full-screen atmosphere pass (SkyAtmosphere.shader), for it and for what is drawn
// after it and so must take them itself (AfterHazePass.cs). SkyRig and AtmospherePass set the values, as globals.
#ifndef SA_ATMOSPHERE_INCLUDED
#define SA_ATMOSPHERE_INCLUDED

float4 _SA_Atmo[10];
float4 _SA_SunDisc;    // rgb the disc's radiance, w the exposure
float4 _SA_AtmoParams; // x pack z of Unity y 0
float4 _SA_Glow;         // rgb the haze's colour toward the sun (display), w the most of it
float4 _SA_GlowShape;    // x how soon it comes with depth, y the lobe's g, z m: the haze is thin nearer than this

// TS scattering.ts toDisplay / three.js ACESFilmicToneMapping + sRGB
float3 Rrt(float3 v) { return (v * (v + 0.0245786) - 0.000090537) / (v * (0.983729 * v + 0.432951) + 0.238081); }
float3 AtmoDisplay(float3 c)
{
    c *= _SA_SunDisc.w / 0.6;
    float3 a = Rrt(float3(dot(float3(0.59719, 0.35458, 0.04823), c), dot(float3(0.07600, 0.90834, 0.01566), c), dot(float3(0.02840, 0.13383, 0.83777), c)));
    float3 o = float3(dot(float3(1.60475, -0.53108, -0.07367), a), dot(float3(-0.10208, 1.10813, -0.00605), a), dot(float3(-0.00327, -0.07276, 1.07602), a));
    return LinearToSRGB(saturate(o));
}

float AtmoLayer(float d0, float k, float ref, float y0, float y1, float t)
{
    // optical depth of an exponential layer d0 * exp(-(y - ref) * k) along a straight segment
    float a = clamp(-(y0 - ref) * k, -80.0, 80.0);
    float dy = (y1 - y0) * k;
    if (abs(dy) < 1e-4) return d0 * t * exp(a);
    float b = clamp(-(y1 - ref) * k, -80.0, 80.0);
    return d0 * t * (exp(a) - exp(b)) / dy;
}

float3 AtmoHorizon(float3 rd)
{
    float2 h = rd.xz, s = _SA_Atmo[1].xz;
    float hl = length(h), sl = length(s);
    float c = (hl > 1e-5 && sl > 1e-5) ? dot(h, s) / (hl * sl) : 0.0;
    float a = acos(clamp(c, -1.0, 1.0)) * (4.0 / 3.14159265);
    int i = (int)min(floor(a), 3.0);
    return lerp(_SA_Atmo[2 + i].rgb, _SA_Atmo[3 + i].rgb, a - (float)i);
}

float HazeDepth(float y0, float y1, float t)
{
    return AtmoLayer(_SA_Atmo[0].x, _SA_Atmo[0].y, _SA_Atmo[0].z, y0, y1, t) * (t / max(t + _SA_GlowShape.z, 1e-3)) + AtmoLayer(_SA_Atmo[8].x, _SA_Atmo[8].y, _SA_Atmo[8].z, y0, y1, t);
}

// the sun scattered on through the haze (Henyey-Greenstein, 1 at the sun and 0 from square to it): warm, and
// never darker than what is there
float3 HazeGlow(float3 d, float3 rd, float depth)
{
    float c = dot(rd, _SA_Atmo[1].xyz), g = _SA_GlowShape.y;
    if (_SA_Glow.w <= 0.0 || c <= 0.0) return d;
    float a = (1.0 - g) * (1.0 - g), b = 1.0 + g * g;
    float square = pow(abs(a / b), 1.5), lobe = (pow(abs(a / (b - 2.0 * g * c)), 1.5) - square) / (1.0 - square);
    return lerp(d, max(d, _SA_Glow.rgb), _SA_Glow.w * (1.0 - exp(-_SA_GlowShape.x * lobe * depth)));
}

float3 AtmoApply(float3 col, float3 ray, float y0)
{
    float t = length(ray);
    if (t < 1e-3) return col;
    float3 rd = ray / t;
    float y1 = y0 + ray.y;
    float3 odA = _SA_Atmo[7].rgb * (_SA_Atmo[0].w * AtmoLayer(1.0, _SA_Atmo[7].w, 0.0, y0, y1, t));
    float odH = HazeDepth(y0, y1, t);
    float3 T = exp(-(odA + odH));
    float wH = odH / (odH + dot(odA, 0.3333) + 1e-6);
    float3 sky = AtmoHorizon(rd);
    float3 inscat = lerp(sky, lerp(sky, _SA_Atmo[9].rgb, _SA_Atmo[9].w), wH);
    return HazeGlow(col * T + inscat * (1.0 - T), rd, odH);
}

// a surface's radiance as the picture has it: tone mapped, then hazed over the way to it from the eye
float3 AtmoPicture(float3 radiance, float3 ray)
{
    return SRGBToLinear(saturate(AtmoApply(AtmoDisplay(radiance), ray, _WorldSpaceCameraPos.y + _SA_AtmoParams.x)));
}

#endif
