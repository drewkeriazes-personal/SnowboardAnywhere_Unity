// FEAT-438 (U-49): the track ribbon (TS world/Tracks.ts material). The lane mesh is in world space:
//   COLOR      tone (rgb, times _Snow) and alpha (the feathered lips, the fill-in)
//   TEXCOORD0  xyz the outward across vector, w the vertex's across offset: each vertex is held at least 1.5 mm per metre
//              of camera distance off the centre line, so a 1 cm carve line stays a stable thin line at range (FEAT-109)
//   TEXCOORD2  the across offset (m, - left), half the floor's width, the left and the right lip's height over the snow (m)
//   TEXCOORD3  xyz the snow's normal, w the vertex's height over the snow (m)
//   TEXCOORD4  how far the snow stands over the ribbon's straight run (m), the groomed (under 0: no ice here) and the canopy
//              share, how far a carve's slant opens the cut (m, + to the right)
// The floor is below the terrain, so each pixel's depth is pulled toward the camera (CutPull); nearer objects still cover it.
// The ribbon rides the deformation's soft sag like the terrain does. Lit as the snow or the ice it is cut into, with its walls'
// own shadow (SnowCut.hlsl): keep _Snow equal to the terrain's snow colour.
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
            #pragma multi_compile_fragment _ _TERRAIN_TERMS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "SnowDeform.hlsl"
            #include "SnowCut.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Snow;
            CBUFFER_END

            #define CUT_LIP 0.02 // m: the lip's top stands this far out from the wall

            struct A
            {
                float4 pos : POSITION; float3 nor : NORMAL; half4 col : COLOR; float4 spread : TEXCOORD0;
                float4 cut : TEXCOORD2, up : TEXCOORD3, ground : TEXCOORD4;
            };
            struct V
            {
                float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 nor : TEXCOORD1; half4 col : COLOR;
                float4 cut : TEXCOORD2, up : TEXCOORD3; float3 across : TEXCOORD4; float4 ground : TEXCOORD5;
            };

            V vert(A a)
            {
                V o;
                float3 ws = a.pos.xyz;
                float widen = max(0, 0.0015 * distance(ws, _WorldSpaceCameraPos) - a.spread.w), side = a.cut.x < 0 ? -1 : 1;
                ws += a.spread.xyz * widen;
                float sag = SnowDeformSagAt(ws);
                ws.y += sag;
                o.cs = TransformWorldToHClip(ws);
                o.ws = ws;
                o.nor = a.nor;
                o.col = a.col;
                // the offsets as drawn: a thin line held wide at range has its walls that much further out
                o.cut = float4(a.cut.x + side * widen, a.cut.y + widen, a.cut.zw);
                o.up = a.up;
                o.across = a.spread.xyz * side;
                // the terrain sags at its own vertices, a metre apart, so between them it hangs over the ribbon
                o.ground = float4(max(a.ground.x, 0) - 0.5 * sag, a.ground.yzw);
                return o;
            }

            half4 frag(V i, out float depth : SV_Depth) : SV_Target
            {
                float3 n = normalize(i.nor), up = normalize(i.up.xyz), across = normalize(i.across - up * dot(i.across, up));
                float3 eye = _WorldSpaceCameraPos - i.ws;
                float away = length(eye);
                eye /= away;
                float2 edges = i.cut.y + max(0.0, float2(-i.ground.w, i.ground.w));
                float pull = CutPull(i.ws, eye, up, across, i.cut.x, i.up.w, edges, i.ground.x) + 0.0015 * away;
                float4 pulled = TransformWorldToHClip(i.ws + eye * pull);
                depth = pulled.z / pulled.w;
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                float3 base = _Snow.rgb * i.col.rgb;
                if (!TERM_ON(TERM_TRACK_LIGHT)) // the perf run's plain light
                    return half4(base * (sun.color * sun.shadowAttenuation * saturate(dot(n, sun.direction)) + SampleSH(n)), i.col.a);

                float4 grain = 0.0;
                TERM_BRANCH if (TERM_ON(TERM_SNOW_DETAIL))
                {
                    grain = CutGrain(i.ws, across, i.cut.x, i.up.w);
                    n = normalize(n - (grain.xyz - n * dot(grain.xyz, n)));
                    base *= 1.0 + grain.w;
                }
                float ice = 0.0;
                TERM_BRANCH if (TERM_ON(TERM_SNOW_ICE) && i.ground.y >= 0.0) ice = CutIce(i.ws - up * i.up.w, up, i.ground.yz);
                base = CutIceColor(base, ice, i.up.w, i.cut.y, clamp(20.0 * grain.w, -1.0, 1.0));
                SnowSurface s;
                s.n = n; s.albedo = base; s.snow = s.shade = 1.0; s.wrap = WRAP; s.glint = 0.0;
                s.ice = ice * CutFloor(i.up.w); // the chips on the lips are dull
                s.rough = lerp(0.9 * lerp(0.6, 1.1, _TerrainFlat), 0.4, s.ice);
                float2 sky = CutGround(i.ws, up);
                s.ao = sky.x; s.open = sky.y;
                s.sunKeep = 1.0;
                TERM_BRANCH if (TERM_ON(TERM_TRENCH_SHADOW))
                {
                    float2 sun2 = float2(dot(sun.direction, across), dot(sun.direction, up));
                    float side = sun2.x < 0.0 ? -1.0 : 1.0, lip = i.cut.y + CUT_LIP;
                    // the walls' tops over this point, and how far across they are
                    float2 left = float2(lip + i.cut.x, i.cut.z - i.up.w), right = float2(lip - i.cut.x, i.cut.w - i.up.w);
                    float2 wall = side > 0.0 ? right : left;
                    s.sunKeep = lerp(CutSun(wall.y, max(wall.x, 0.0), float2(sun2.x * side, sun2.y)), 1.0, _SunDiffuse);
                    s.ao *= CutSky(left, right);
                }
                s.sun = 1.0;
                TERM_BRANCH if (TERM_ON(TERM_MOUNTAIN_SHADE)) s.sun = MountainSnow(i.ws);
                float3 c = SnowLight(s, sun, eye, i.ws);
                return half4(c, i.col.a);
            }
            ENDHLSL
        }
    }
}
