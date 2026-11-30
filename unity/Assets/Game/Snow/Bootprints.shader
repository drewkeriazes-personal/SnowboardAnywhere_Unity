// FEAT-067 (U-51): the boot prints (TS Bootprints.ts material). Each copy of the print in the mesh is placed by
// Bootprints' buffer (Bootprints.hlsl). COLOR is a tint of _Snow (the rim is the snow, the walls and floor toward the blue
// shade) and the alpha (the outer ring blends into the snow, the fill-in fades it). The hollow is below the terrain, so
// its depth is pulled toward the camera by about its own depth (nearer objects still cover it), and it rides the
// deformation's soft sag. Lit like Tracks.shader: keep _Snow equal to the terrain's snow colour.
Shader "SnowboardAnywhere/Bootprints"
{
    Properties
    {
        _Snow ("Snow", Color) = (0.95, 0.96, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+1" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "SnowDeform.hlsl"
            #include "Bootprints.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Snow;
            CBUFFER_END

            struct A { float4 pos : POSITION; float3 nor : NORMAL; half4 col : COLOR; float toe : TEXCOORD0; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 nor : TEXCOORD1; half4 col : COLOR; };

            V vert(A a, uint vid : SV_VertexID)
            {
                Print p = _Prints[vid / PRINT_VERTS];
                float off;
                float3 ws = p.pos + PrintRotate(p.rot, PrintLocal(p, a.pos.xyz, a.toe, off));
                ws.y += SnowDeformSagAt(ws);
                float3 vs = TransformWorldToView(ws);
                V o;
                o.cs = TransformWViewToHClip(vs);
                float4 biased = TransformWViewToHClip(vs + normalize(-vs) * (0.04 + p.depth * p.fill * 1.1 + 0.0015 * length(vs)));
                o.cs.z = biased.z / biased.w * o.cs.w;
                o.ws = ws;
                o.nor = PrintRotate(p.rot, a.nor);
                o.col = half4(a.col.rgb, a.col.a * min(1, p.fill * 3));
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
