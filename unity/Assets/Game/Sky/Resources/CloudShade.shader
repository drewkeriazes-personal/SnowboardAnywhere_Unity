// The shade the cumulus throw, as a small map round the camera (CloudShadePass): each texel is a point on the clouds'
// floor, and holds the share of the light that comes through the clouds along the light's way to it. Read by
// Shaders/CloudShadow.hlsl. The look's numbers come from CloudShade.cs.
Shader "Hidden/SnowboardAnywhere/CloudShade"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "CloudShade"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Assets/Game/Sky/Shaders/CloudDensity.hlsl"

            float4 _SA_CloudSunDir; // toward the light, three.js world
            float4 _SA_ShadeMap;    // xy the map's middle (pack x, y), z its side (m), w its side in texels
            float4 _SA_ShadeLook;   // x the most taken, y extinction (1/m), z the steps, w the share of the map it eases out over

            float4 Frag(Varyings i) : SV_Target
            {
                float2 q = i.positionCS.xy / _SA_ShadeMap.w - 0.5; // row 0 is v 0
                float rim = 1.0 - 2.0 / _SA_ShadeMap.w;            // whole sun by the last texel, which the clamp repeats
                float away = smoothstep(rim - _SA_ShadeLook.w, rim, 2.0 * max(abs(q.x), abs(q.y)));
                if (away >= 1.0) return 1.0;
                float2 at = _SA_ShadeMap.xy + q * _SA_ShadeMap.z;
                float3 s = _SA_CloudSunDir.xyz, floorAt = float3(at.x, BASE, -at.y);
                float dy = (TOP - BASE) / _SA_ShadeLook.z, depth = 0.0;
                [loop] for (int k = 0; k < (int)_SA_ShadeLook.z; k++)
                {
                    float h, c = CloudForm(floorAt + s * ((k + 0.5) * dy / s.y), h);
                    // the fine noise is finer than a texel, and dots the edges: its mean wears them evenly
                    if (c > 0.0) depth += CloudWorn(c, h, DETAIL_MEAN);
                }
                float taken = _SA_ShadeLook.x * (1.0 - exp(-depth * _SA_ShadeLook.y * dy / s.y));
                return 1.0 - taken * (1.0 - away);
            }
            ENDHLSL
        }
    }
}
