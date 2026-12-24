// The one material of everything built: what a surface looks like from its number, its tint and its uv in metres
// (World/Built/BuiltSurface.cs), and what metal and glass mirror. tools/built/preview.py does the same in Blender: change both.
#ifndef SA_SURFACE_INCLUDED
#define SA_SURFACE_INCLUDED

TEXTURE2D_ARRAY(_SA_BuiltAlbedo);
SAMPLER(sampler_SA_BuiltAlbedo);
TEXTURE2D_ARRAY(_SA_BuiltNormal);
// x repeats a metre (0: no texture), y metallic, z relief, w roughness
float4 _SA_BuiltLook[16];
// the sky's table (SkyAtmosphere.shader Sky), the sun's direction, and w: how far the table is the sky now (0 at night and
// under cloud, when the ambient light is)
TEXTURE2D(_SA_SkyView);
float4 _SA_MirrorSun;

#define SA_GLASS 11
#define SA_SNOW 12
// past the first the relief starts to fade, past the second it is gone and not read (m)
#define SA_RELIEF_NEAR 50.0
#define SA_RELIEF_FAR 160.0

struct Built { half3 albedo; half metallic; half roughness; float3 normal; };

// `code`: the vertex colour's alpha, twice the surface's number plus one where snow is kept off it
Built BuiltSurface(float4 tint, float2 uv, float3 position, float3 normal, float away)
{
    int code = (int)round(tint.a * 255);
    int k = clamp(code >> 1, 0, SA_SNOW);
    float4 look = _SA_BuiltLook[k];
    Built b;
    b.albedo = tint.rgb;
    b.metallic = look.y;
    b.roughness = look.w;
    b.normal = normal;
    // the derivatives are taken outside the branches, where every pixel of a quad has them
    float3 px = ddx(position), py = ddy(position);
    float2 st = uv * look.x, sx = ddx(st), sy = ddy(st);
    if (k < SA_GLASS && look.x > 0)
    {
        half4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_SA_BuiltAlbedo, sampler_SA_BuiltAlbedo, st, k, sx, sy);
        half3 tone = a.rgb / 0.35; // every albedo is evened to this brightness, so the tint is the colour seen
        b.albedo *= tone;
        // chipped paint: alpha 0 is the bare steel under it
        b.albedo = lerp(tone * 0.13, b.albedo, a.a);
        b.metallic = lerp(0.2, b.metallic, a.a);
        half near = 1 - smoothstep(SA_RELIEF_NEAR, SA_RELIEF_FAR, away);
        half4 r = half4(0.5, 0.5, 0.6, 1);
        if (near > 0) r = SAMPLE_TEXTURE2D_ARRAY_GRAD(_SA_BuiltNormal, sampler_SA_BuiltAlbedo, st, k, sx, sy);
        b.roughness = min(1, look.w * lerp(0.6, r.b, near));
        half2 lean = (r.rg * 2 - 1) * look.z * near;
        float side = sx.x * sy.y - sy.x * sx.y < 0 ? -1 : 1;
        float3 across = SafeNormalize((px * sy.y - py * sx.y) * side), along = SafeNormalize((py * sx.x - px * sy.x) * side);
        b.normal = normalize(normal * sqrt(saturate(1 - dot(lean, lean))) + across * lean.x + along * lean.y);
        // a dusting on what faces up, settling first in the hollows
        if ((code & 1) == 0)
        {
            half snow = smoothstep(0.55, 0.85, normal.y + 0.25 * (1 - dot(tone, half3(0.21, 0.72, 0.07))));
            b.albedo = lerp(b.albedo, half3(0.82, 0.86, 0.92), snow);
            b.roughness = lerp(b.roughness, 0.85, snow);
            b.metallic *= 1 - snow;
        }
    }
    return b;
}

// what a surface mirrors: the sky's own table over the horizon, sunlit snow under it, blurring to the ambient light as it
// roughens. URP has no reflection probe of this sky.
half3 Mirrored(float3 toward, half roughness)
{
    float e = asin(clamp(toward.y, -1.0, 1.0)) / HALF_PI;
    float2 h = toward.xz, sun = _SA_MirrorSun.xz;
    float c = dot(h, h) > 1e-8 && dot(sun, sun) > 1e-8 ? dot(normalize(h), normalize(sun)) : 0;
    float2 uv = float2(acos(clamp(c, -1.0, 1.0)) / PI, 0.5 + 0.5 * sqrt(saturate(e)));
    half3 sky = SAMPLE_TEXTURE2D_LOD(_SA_SkyView, sampler_LinearClamp, uv, 0).rgb;
    half3 snow = 0.85 * (SampleSH(float3(0, 1, 0)) + _MainLightColor.rgb * saturate(_MainLightPosition.y));
    half3 flatLight = SampleSH(toward);
    // a rough surface sees sky and snow at once near the horizon: with a crisp one, a lift tower turns from blue to grey at eye level
    half blur = min(1, 2 * roughness * roughness);
    half3 sharp = lerp(flatLight, lerp(snow, sky, smoothstep(-0.03 - blur, 0.02 + blur, toward.y)), _SA_MirrorSun.w);
    // weathered zinc (about 0.45) mirrors a quarter of it, as URP's own probe blur would; glass (0.06) all of it
    return lerp(sharp, flatLight, smoothstep(0, 0.7, roughness));
}
#endif
