// The park's safety net: a see-through strip whose mesh is drawn by a filtered grid (Ben Golus, "The Best Darn Grid
// Shader (Yet)": a line never thinner than a pixel, faded to the cover it really has, and the whole grid to its mean once
// a pixel holds more than a cell), so far off it is the even veil a real net is, with nothing to shimmer.
// uv: metres along the net, up from its foot, and its height there; both sides, no depth write, lit by the sky and sun.
Shader "SnowboardAnywhere/ParkNet"
{
    Properties { _Color ("Color", Color) = (0.85, 0.1, 0.03, 1) }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"
            // the mesh's cell and its cord (m), the hem's width at the top and the foot
            #define CELL 0.06
            #define CORD 0.007
            #define HEM 0.025
            // gone by here (m): past it the net is a few pixels of tint, and this bounds the overdraw
            #define FADE_FROM 220.0
            #define FADE_TO 320.0
            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                return o;
            }

            // cover of cords `w` of a cell wide round each whole number of g
            float Cords(float2 g, float w)
            {
                float2 px = max(fwidth(g), 1e-5), dw = clamp(w, px, 0.5), aa = px * 1.5;
                float2 d = 1.0 - abs(frac(g) * 2.0 - 1.0);
                float2 c = (1.0 - smoothstep(dw - aa, dw + aa, d)) * saturate(w / dw);
                c = lerp(c, w, saturate(px * 2.0 - 1.0));
                return lerp(c.x, 1.0, c.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 m = i.uv.xy;
                float dist = distance(_WorldSpaceCameraPos, i.positionWS);
                float cover = Cords(float2(m.x + m.y, m.x - m.y) / (CELL * 1.41421), CORD / CELL);
                float edge = min(m.y, i.uv.z - m.y), pe = max(fwidth(m.y), 1e-5);
                cover = max(cover, (1.0 - smoothstep(HEM - 0.5 * pe, HEM + 0.5 * pe, edge)) * saturate(HEM / pe));
                Light sun = GetMainLight();
                sun.color *= MountainSun(i.positionWS);
                half3 light = SampleSH(half3(0, 1, 0)) + sun.color * (0.5 * saturate(sun.direction.y + 0.2));
                return half4(_Color.rgb * light, cover * (1.0 - smoothstep(FADE_FROM, FADE_TO, dist)));
            }
            ENDHLSL
        }
    }
}
