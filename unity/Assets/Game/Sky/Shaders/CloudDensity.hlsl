// The cumulus: how much cloud there is at a point (TS world/Clouds.ts density). One home for the clouds drawn
// (SkyClouds.shader) and the shade they throw (CloudShade.shader), so a shadow lies under its own cloud. Positions are in
// TS's three.js world (x east, y up as metres above the sea, z south); the noise textures are CloudNoise's.
// CloudShade.cs is the CPU's twin: a change here is made there too (CloudShadeMapTests holds them together).
#ifndef SBA_CLOUD_DENSITY
#define SBA_CLOUD_DENSITY

#define BASE 4700.0
#define TOP 6300.0
#define DETAIL_MEAN 0.473 // the mean of the detail noise

TEXTURE3D(_SA_CloudBase); SAMPLER(sampler_SA_CloudBase);
TEXTURE3D(_SA_CloudDetail); SAMPLER(sampler_SA_CloudDetail);
float4 _SA_CloudParams; // x wind time (s), y coverage, z march steps

float RemapTs(float v, float a, float b, float c, float d) { return c + (v - a) / (b - a) * (d - c); }

float3 CloudWind() { return float3(_SA_CloudParams.x * 7.0, 0.0, _SA_CloudParams.x * 2.5); }

// the clouds' form before the fine noise wears its edges; h: 0 at their floor, 1 at the top
float CloudForm(float3 p, out float h)
{
    h = (p.y - BASE) / (TOP - BASE);
    if (h <= 0.0 || h >= 1.0) return 0.0;
    float cover = _SA_CloudParams.y;
    float3 w = CloudWind();
    // weather: where clouds are (very low frequency), and how tall they get there
    float2 q = (p.xz + w.xz * 0.5) * 0.00007;
    float wx = SAMPLE_TEXTURE3D_LOD(_SA_CloudBase, sampler_SA_CloudBase, float3(q.x, 0.37, q.y), 0).g;
    float cov = saturate(RemapTs(wx, 1.0 - cover - 0.08, 1.0 - cover + 0.22, 0.0, 1.0));
    if (cov <= 0.0) return 0.0;
    float topH = 0.45 + 0.55 * cov; // bigger towers where coverage is high
    float grad = smoothstep(0.0, 0.07, h) * (1.0 - smoothstep(topH * 0.55, topH, h));
    float2 b = SAMPLE_TEXTURE3D_LOD(_SA_CloudBase, sampler_SA_CloudBase, (p + w) * 0.00032, 0).rg;
    float shape = RemapTs(b.r, b.g - 1.0, 1.0, 0.0, 1.0) * grad;
    return saturate(RemapTs(shape, 1.0 - cov, 1.0, 0.0, 1.0)) * cov;
}

float CloudWorn(float c, float h, float detail)
{
    detail = lerp(DETAIL_MEAN, detail, smoothstep(0.08, 0.28, c)); // carves the cloud, but leaves no specks out past its edge
    float m = lerp(detail, 1.0 - detail, saturate(h * 4.0)); // wispy base, billowy top
    return saturate(RemapTs(c, m * 0.45, 1.0, 0.0, 1.0));
}

float CloudDetail(float3 p)
{
    return SAMPLE_TEXTURE3D_LOD(_SA_CloudDetail, sampler_SA_CloudDetail, (p + CloudWind() * 1.6) * 0.0022, 0).r;
}

#endif
