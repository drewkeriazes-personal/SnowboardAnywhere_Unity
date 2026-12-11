// FEAT-431 (U-42): TS rockShader.ts ROCK_GLSL, cliff rock (triplanar) and talus (from above) from the CC0 photo sets in
// Textures/ (TS game/tools/prep_textures.py: albedo normalised to a mean linear luminance of 0.35, _nrm = OpenGL normal x, y
// in R, G and roughness in B). The _G forms only: the caller passes wp's screen derivatives, taken in uniform control flow,
// so these run inside FEAT-236's per-pixel branch. Positions and normals are in the TS frame (x east, y up, z south).
#ifndef SBA_TERRAIN_ROCK
#define SBA_TERRAIN_ROCK

TEXTURE2D(_RockAlb); SAMPLER(sampler_RockAlb);
TEXTURE2D(_RockNrm);
TEXTURE2D(_ScreeAlb); SAMPLER(sampler_ScreeAlb);
TEXTURE2D(_ScreeNrm);
#define ROCK_TEX_MEAN 0.35

float3 unpackNrm(float4 t) { float2 xy = t.rg * 2.0 - 1.0; return float3(xy, sqrt(max(0.0, 1.0 - dot(xy, xy)))); }

float3 rockSurfaceG(float3 wp, float3 ng, float dist, float3 dpx, float3 dpy, out float3 nW, out float rough)
{
    const float sc = 1.0 / 5.5; // one texture repeat per 5.5 m of cliff
    float3 w = pow(abs(ng), 4.0); w /= (w.x + w.y + w.z);
    float3 s = float3(ng.x >= 0.0 ? 1.0 : -1.0, ng.y >= 0.0 ? 1.0 : -1.0, ng.z >= 0.0 ? 1.0 : -1.0);
    // tangent frames: X face T = (0,0,-sx), B = +y; Y face T = (sy,0,0), B = -z; Z face T = (sz,0,0), B = +y
    float2 uvX = float2(-wp.z * s.x, wp.y) * sc, uvY = float2(wp.x * s.y, -wp.z) * sc + float2(0.37, 0.71), uvZ = float2(wp.x * s.z, wp.y) * sc + float2(0.53, 0.19);
    float2 gXx = float2(-dpx.z * s.x, dpx.y) * sc, gXy = float2(-dpy.z * s.x, dpy.y) * sc;
    float2 gYx = float2(dpx.x * s.y, -dpx.z) * sc, gYy = float2(dpy.x * s.y, -dpy.z) * sc;
    float2 gZx = float2(dpx.x * s.z, dpx.y) * sc, gZy = float2(dpy.x * s.z, dpy.y) * sc;
    float3 aX = SAMPLE_TEXTURE2D_GRAD(_RockAlb, sampler_RockAlb, uvX, gXx, gXy).rgb;
    float3 aY = SAMPLE_TEXTURE2D_GRAD(_RockAlb, sampler_RockAlb, uvY, gYx, gYy).rgb;
    float3 aZ = SAMPLE_TEXTURE2D_GRAD(_RockAlb, sampler_RockAlb, uvZ, gZx, gZy).rgb;
    float4 tX = SAMPLE_TEXTURE2D_GRAD(_RockNrm, sampler_RockAlb, uvX, gXx, gXy);
    float4 tY = SAMPLE_TEXTURE2D_GRAD(_RockNrm, sampler_RockAlb, uvY, gYx, gYy);
    float4 tZ = SAMPLE_TEXTURE2D_GRAD(_RockNrm, sampler_RockAlb, uvZ, gZx, gZy);
    float3 nX = unpackNrm(tX), nY = unpackNrm(tY), nZ = unpackNrm(tZ);
    float3 pert = w.x * float3(0.0, nX.y, -s.x * nX.x) + w.y * float3(s.y * nY.x, 0.0, -nY.y) + w.z * float3(s.z * nZ.x, nZ.y, 0.0);
    float near = 1.0 - smoothstep(180.0, 900.0, dist);
    nW = normalize(ng + pert * 1.15 * near);
    rough = lerp(0.85, 0.55 + 0.45 * (w.x * tX.b + w.y * tY.b + w.z * tZ.b), near);
    float3 alb = (w.x * aX + w.y * aY + w.z * aZ) / ROCK_TEX_MEAN;
    alb = lerp(1.0, alb, 0.25 + 0.75 * near);
    // macro variation that survives distance: strata bands that follow the slope, lichen, water streaks
    float strata = vnoise(float3(wp.x * 0.02, wp.y * 0.45 + vnoise(wp * 0.05) * 3.0, wp.z * 0.02));
    float lichen = smoothstep(0.58, 0.78, vnoise(wp * 0.35 + 7.3)) * smoothstep(0.3, 0.6, vnoise(wp * 1.7));
    float streak = smoothstep(0.55, 0.85, vnoise(float3(wp.x * 1.3, wp.y * 0.06, wp.z * 1.3))) * (1.0 - w.y);
    float3 tone = _RockTint.rgb * (0.8 + 0.4 * strata);
    tone = lerp(tone, tone * float3(1.25, 1.22, 0.95), lichen * 0.6);
    tone *= 1.0 - 0.45 * streak;
    return alb * tone;
}

float3 screeSurfaceG(float3 wp, float3 ng, float dist, float3 dpx, float3 dpy, out float3 nW, out float rough)
{
    float2 uv = float2(wp.x, -wp.z) / 3.2, gx = float2(dpx.x, -dpx.z) / 3.2, gy = float2(dpy.x, -dpy.z) / 3.2;
    float3 a = SAMPLE_TEXTURE2D_GRAD(_ScreeAlb, sampler_ScreeAlb, uv, gx, gy).rgb;
    float4 t = SAMPLE_TEXTURE2D_GRAD(_ScreeNrm, sampler_ScreeAlb, uv, gx, gy);
    float3 n = unpackNrm(t);
    float near = 1.0 - smoothstep(120.0, 600.0, dist);
    float3 t0 = normalize(float3(1.0, 0.0, 0.0) - ng * ng.x), b0 = normalize(cross(ng, t0));
    nW = normalize(ng + (t0 * n.x + b0 * n.y) * 1.2 * near);
    rough = lerp(0.9, 0.5 + 0.5 * t.b, near);
    float3 alb = lerp(1.0, a / ROCK_TEX_MEAN, 0.3 + 0.7 * near);
    return alb * _ScreeTint.rgb * (0.85 + 0.3 * vnoise(wp * 0.15));
}

// three.js BRDF_GGX (F0 0.04, F90 1), alpha = roughness^2; the terrain and the instanced rocks light their rock with it
float GGX(float3 n, float3 l, float3 v, float rough)
{
    float3 h = normalize(l + v);
    float nl = saturate(dot(n, l)), nv = saturate(dot(n, v)), nh = saturate(dot(n, h)), vh = saturate(dot(v, h));
    float a = max(rough, 0.0525); a *= a; float a2 = a * a;
    float fr = 0.04 + 0.96 * pow(1.0 - vh, 5.0);
    float vis = 0.5 / max(nl * sqrt(a2 + (1.0 - a2) * nv * nv) + nv * sqrt(a2 + (1.0 - a2) * nl * nl), 1e-6);
    float dd = nh * nh * (a2 - 1.0) + 1.0;
    return fr * vis * a2 / (PI * dd * dd);
}

#endif
