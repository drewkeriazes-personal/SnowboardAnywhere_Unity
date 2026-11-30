// FEAT-438 (U-49): the track ribbon (TS world/Tracks.ts material). The lane mesh is in world space:
//   COLOR      tone (rgb, times _Snow) and alpha (the feathered lips, the fill-in)
//   TEXCOORD0  xyz the outward across vector, w the vertex's across offset: each vertex is held at least 1.5 mm per metre
//              of camera distance off the centre line, so a 1 cm carve line stays a stable thin line at range (FEAT-109)
// The floor is below the terrain, so the depth is pulled 9 cm (plus 1.5 mm per metre) toward the camera; nearer objects
// still cover it. The ribbon rides the deformation's soft sag like the terrain does. Lit like Terrain.shader (main light
// with shadows plus SampleSH, linear, no fog): keep _Snow equal to the terrain's snow colour.
Shader "SnowboardAnywhere/Tracks"
{
    Properties
    {
        _Snow ("Snow", Color) = (0.95, 0.96, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "SnowDeform.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Snow;
            CBUFFER_END

            struct A { float4 pos : POSITION; float3 nor : NORMAL; half4 col : COLOR; float4 spread : TEXCOORD0; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 nor : TEXCOORD1; half4 col : COLOR; };

            V vert(A a)
            {
                V o;
                float3 ws = a.pos.xyz;
                ws += a.spread.xyz * max(0, 0.0015 * distance(ws, _WorldSpaceCameraPos) - a.spread.w);
                ws.y += SnowDeformSagAt(ws);
                float3 vs = TransformWorldToView(ws);
                o.cs = TransformWViewToHClip(vs);
                float4 biased = TransformWViewToHClip(vs + normalize(-vs) * (0.09 + 0.0015 * length(vs)));
                o.cs.z = biased.z / biased.w * o.cs.w;
                o.ws = ws;
                o.nor = a.nor;
                o.col = a.col;
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                float3 n = normalize(i.nor);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half3 c = _Snow.rgb * i.col.rgb * (sun.color * sun.shadowAttenuation * saturate(dot(n, sun.direction)) + SampleSH(n));
                return half4(c, i.col.a);
            }
            ENDHLSL
        }
    }
}
