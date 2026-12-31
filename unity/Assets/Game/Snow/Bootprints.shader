// FEAT-067 (U-51): the boot prints (TS Bootprints.ts material). Each copy of the print in the mesh is placed by
// Bootprints' buffer (Bootprints.hlsl). COLOR is a tint of _Snow (the rim is the snow, the walls and floor toward the blue
// shade) and the alpha (the outer ring blends into the snow, the fill-in fades it). The hollow is below the terrain, so
// its depth is pulled toward the camera by about its own depth (nearer objects still cover it), and it rides the
// deformation's soft sag. Lit as the snow it is pressed into, with its rim's own shadow (SnowCut.hlsl): keep
// _Snow equal to the terrain's snow colour.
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
            #pragma multi_compile_fragment _ _TERRAIN_TERMS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "SnowDeform.hlsl"
            #include "Bootprints.hlsl"
            #include "SnowCut.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Snow;
            CBUFFER_END

            struct A { float4 pos : POSITION; float3 nor : NORMAL; half4 col : COLOR; float toe : TEXCOORD0; };
            struct V
            {
                float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 nor : TEXCOORD1; half4 col : COLOR; float3 local : TEXCOORD2;
                float3 sun : TEXCOORD3;
            };

            V vert(A a, uint vid : SV_VertexID)
            {
                Print p = _Prints[vid / PRINT_VERTS];
                float off;
                float3 local = PrintLocal(p, a.pos.xyz, a.toe, off), ws = p.pos + PrintRotate(p.rot, local);
                ws.y += SnowDeformSagAt(ws);
                float3 vs = TransformWorldToView(ws);
                V o;
                o.cs = TransformWViewToHClip(vs);
                float4 biased = TransformWViewToHClip(vs + normalize(-vs) * (0.04 + p.depth * p.fill * 1.1 + 0.0015 * length(vs)));
                o.cs.z = biased.z / biased.w * o.cs.w;
                o.ws = ws;
                o.nor = PrintRotate(p.rot, a.nor);
                o.local = local;
                o.sun = PrintRotate(float4(-p.rot.xyz, p.rot.w), _MainLightPosition.xyz); // in the print's own frame
                o.col = half4(a.col.rgb, a.col.a * min(1, p.fill * 3));
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                float3 n = normalize(i.nor);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                float3 base = _Snow.rgb * i.col.rgb;
                if (!TERM_ON(TERM_TRACK_LIGHT)) // the perf run's plain light
                    return half4(base * (sun.color * sun.shadowAttenuation * saturate(dot(n, sun.direction)) + SampleSH(n)), i.col.a);

                SnowSurface s;
                s.n = n; s.albedo = base; s.snow = s.shade = 1.0; s.wrap = WRAP; s.glint = s.ice = 0.0;
                s.rough = 0.9 * lerp(0.6, 1.1, _TerrainFlat);
                float2 sky = CutGround(i.ws, float3(0.0, 1.0, 0.0)); // the hollow's own occlusion is in its vertex tint
                s.ao = sky.x; s.open = sky.y;
                s.sunKeep = 1.0;
                TERM_BRANCH if (TERM_ON(TERM_TRENCH_SHADOW))
                {
                    // toward the sun from here to the sole's edge, taken as an ellipse
                    float2 sole = float2(0.42, 1.0) * _PrintHL, p = i.local.xz / sole, e = i.sun.xz / (max(length(i.sun.xz), 1e-4) * sole);
                    float A = dot(e, e), B = dot(p, e), C = dot(p, p) - 1.0;
                    float reach = C < 0.0 ? (sqrt(B * B - A * C) - B) / A : 0.0;
                    s.sunKeep = lerp(CutSun(-i.local.y, reach, float2(length(i.sun.xz), i.sun.y)), 1.0, _SunDiffuse);
                }
                s.sun = 1.0;
                TERM_BRANCH if (TERM_ON(TERM_MOUNTAIN_SHADE)) s.sun = MountainSnow(i.ws);
                float3 c = SnowLight(s, sun, normalize(_WorldSpaceCameraPos - i.ws), i.ws);
                return half4(c, i.col.a);
            }
            ENDHLSL
        }
    }
}
