// A built surface under the sun and the sky, for everything drawn with the shared surfaces (Surface.hlsl) and what is printed
// on them. The pass defines _ENVIRONMENTREFLECTIONS_OFF before it includes Lighting.hlsl: URP then adds a flat
// _GlossyEnvironmentColor for the reflection, which this swaps for the sky.
#ifndef SA_BUILT_LIT_INCLUDED
#define SA_BUILT_LIT_INCLUDED
#include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"
#include "Assets/Game/Terrain/Shaders/LampLight.hlsl"
#include "Assets/Game/World/Shaders/Surface.hlsl"

half3 BuiltLit(Built b, float3 positionWS, float3 view)
{
    SurfaceData s = (SurfaceData)0;
    s.albedo = b.albedo;
    s.metallic = b.metallic;
    s.smoothness = 1 - b.roughness;
    s.occlusion = 1;
    s.alpha = 1;
    BRDFData brdf;
    InitializeBRDFData(s, brdf);
    half rim = Pow4(1 - saturate(dot(b.normal, view)));
    half3 c = EnvironmentBRDF(brdf, SampleSH(b.normal), Mirrored(reflect(-view, b.normal), b.roughness), rim) + b.glow;
    // UniversalFragmentPBR's sum, but the shadow map's soft filter only runs where the sun can reach
    Light sun = GetMainLight();
    UNITY_BRANCH
    if (dot(b.normal, sun.direction) > 0)
    {
        UNITY_BRANCH
        if (GetMainLightShadowFade(positionWS) < 1)
            sun = GetMainLight(TransformWorldToShadowCoord(positionWS), positionWS, half4(1, 1, 1, 1));
        sun.color *= MountainSun(positionWS);
        c += LightingPhysicallyBased(brdf, sun, b.normal, view);
    }
    return c + brdf.diffuse * LampLight(positionWS, b.normal);
}
#endif
