// A halfpipe's snow (Props/PipeMesh.cs): groomed corduroy on the flat and the decks, as the terrain beside them; walls as a
// cutter and boards leave them (ParkPipeSnow.hlsl), lit in the shade by the sunny wall across; a blue line sprayed along each
// lip, ragged and running a little below, and faint strokes down the wall every few metres, by which a rider reads how far
// off it he is. All of it is worked out on the unrolled pipe in metres, so nothing smears on a wall near vertical. From
// photos of Breckenridge's 22 ft pipe, the Dew Tour's and LAAX's.
// SHEET: metres down the pipe, metres along the curve from its centre (over the lip and on across the deck), the height off
// the flat. The light is the terrain's snow's (Terrain.shader), its colour and gloss from the same functions.
Shader "SnowboardAnywhere/ParkPipe"
{
    Properties
    {
        _Pipe ("Lip along the curve, half the flat, wall height, length (m)", Vector) = (12, 2, 6.7, 150)
        _Down ("Down the pipe (world), half its width (m)", Vector) = (0, 0, 1, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Offset -1, -1 // the decks' edges lie on the terrain they run on into

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Pipe, _Down;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            static const float3 _RockTint = 0.0, _ScreeTint = 0.0; // TerrainRock's rock is not drawn here, only its GGX
            float4 _TerrainPackOrigin;
            float _TerrainSkied, _TerrainSpring;
            #include "Assets/Game/Snow/SnowDeform.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainNoise.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainRock.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainSnow.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainPark.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainGroomed.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"

            #include "Assets/Game/Props/Resources/ParkPipeSnow.hlsl"

            // snow scraped to ice, by what it leaves of the snow's colour
            #define ICE float3(0.62, 0.83, 1.0)
            // the flat's corduroy, wider and deeper than a park lane's: a cat packs it last, and LAAX's reads 30 m off
            #define CORD_FREQ_FLAT 10.5
            #define CORD_N_FLAT 0.08
            // the share of the sunlit wall's light that reaches the snow facing it, less the red that hard snow keeps, as ice
            // does. Nearer 0.3 by geometry, but the game's sky light counts some of it already; twice this matches the shade in
            // Breckenridge's own photo
            #define BOUNCE (0.07 * float3(0.62, 0.86, 1.0))
            // how much darker hollows are than ridges in light that comes from all round
            #define HOLLOW 0.16
            // the lip's line: half its width and how far under the edge its middle is; its runs' spacing and longest (m)
            #define LIP_HALF 0.13
            #define LIP_UNDER 0.06
            #define DRIP_EVERY 0.11
            #define DRIP_LONG 0.9
            // the strokes down the wall: how far apart and half their width (m)
            #define MARK_EVERY 15.0
            #define MARK_HALF 0.035

            struct A { float4 pos : POSITION; float3 nor : NORMAL; float3 sheet : TEXCOORD0; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 nor : TEXCOORD1; float3 sheet : TEXCOORD2; };

            V vert(A a)
            {
                V o;
                o.ws = TransformObjectToWorld(a.pos.xyz);
                o.cs = TransformWorldToHClip(o.ws);
                o.nor = TransformObjectToWorldNormal(a.nor);
                o.sheet = a.sheet;
                return o;
            }

            // Unity world to the TS frame, as Terrain.shader's
            float3 ToTs(float3 ws) { float3 o = _TerrainPackOrigin.xyz; return float3(ws.x + o.x, ws.y + o.z, -(ws.z + o.y)); }

            // what the dye leaves of the snow at `s` down the pipe and `under` m below the lip along the wall (above 0 on the deck)
            float3 Paint(float s, float under, float side, float wallLong, float2 pix)
            {
                float2 st = float2(s, under + side * 50.0); // each wall its own noise
                float3 tint = 1.0;
                float ends = smoothstep(-1.0, 0.0, s) * smoothstep(_Pipe.w + 1.0, _Pipe.w, s); // no paint on the ramps
                [branch] if (ends > 0.0 && under < DRIP_LONG + 0.5 && under > -0.6)
                {
                    float2 edge = ParkSpray(under - LIP_UNDER, LIP_HALF, st, pix, pix.y);
                    tint = ParkTint(float2(edge.x * ends, 0.75 * edge.y));
                    float cell = floor(s / DRIP_EVERY), h = ParkHash(float2(cell, side + 3.0)), h2 = ParkHash(float2(cell, side + 9.0));
                    float at = (cell + 0.25 + 0.5 * h2) * DRIP_EVERY, len = DRIP_LONG * h * h * h, half = 0.035;
                    float drip = smoothstep(half + pix.x, half - pix.x, abs(s - at)) * smoothstep(len + 0.1, 0.3 * len, under)
                        * step(0.0, under) * half * 2.0 / max(half * 2.0, pix.x);
                    tint = min(tint, ParkTint(float2(0.7 * drip * ends, 0.3)));
                }
                float mark = (floor(s / MARK_EVERY) + 0.5) * MARK_EVERY;
                [branch] if (abs(s - mark) < 0.6 + pix.x && under > 0.2 && under < wallLong)
                {
                    float2 spray = ParkSpray(s - mark, MARK_HALF, st.yx, pix.yx, pix.x);
                    spray.x *= smoothstep(0.3, 0.6, under) * smoothstep(wallLong, wallLong - 1.5, under)
                        * smoothstep(0.35, 0.65, ParkNoise(float2(under / 0.45, mark), pix.yx / 0.45)) * ends;
                    tint = min(tint, ParkTint(float2(spray.x, 0.4 * spray.y)));
                }
                return tint;
            }

            half4 frag(V i) : SV_Target
            {
                float3 wp = ToTs(i.ws), dX = ddx(wp), dY = ddy(wp);
                float3 ng = normalize(float3(i.nor.x, i.nor.y, -i.nor.z));
                float s = i.sheet.x, u = abs(i.sheet.y), side = i.sheet.y < 0.0 ? 0.0 : 1.0;
                float2 pix = max(fwidth(i.sheet.xy), 1e-4);
                float dist = distance(i.ws, _WorldSpaceCameraPos);
                float lip = _Pipe.x, under = lip - u, wallLong = lip - _Pipe.y;
                float onWall = smoothstep(_Pipe.y - 0.1, _Pipe.y + 0.1 + pix.y, u) * smoothstep(-pix.y, pix.y, under);
                float up = saturate(1.0 - under / wallLong); // 0 at the flat, 1 at the lip

                // the groomed snow, as Terrain.shader's in a park lane
                float3 down = normalize(float3(_Down.x, _Down.y, -_Down.z));
                float passTone, seam;
                float4 cd = corduroy(wp, dX, dY, down.xz, under > 0.0 ? CORD_FREQ_FLAT : CORD_FREQ_PARK, true, passTone, seam);
                float cordK = (1.0 - SnowDeformWorked(i.ws)) * (1.0 - 0.85 * _TerrainSkied) * (1.0 - 0.5 * _TerrainSpring);
                float3 snow = GROOMED * (0.975 + 0.025 * passTone) * (0.97 + 0.03 * cd.x * cordK) * (1.0 - 0.05 * seam * cordK);

                PipeSnowLook cutter = (PipeSnowLook)0;
                cutter.tone = 1.0;
                [branch] if (onWall > 0.0) cutter = PipeWall(s, u, up, wallLong, under, side, pix);
                float floorK = 1.0 - smoothstep(_Pipe.y - 0.1, _Pipe.y + 0.1 + pix.y, u); // the flat between the walls
                snow = lerp(snow, GROOMED * (0.96 + 0.05 * cd.x * cordK) * (1.0 - 0.10 * seam * cordK), floorK);
                float3 wall = GROOMED * cutter.tone * lerp(1.0, ICE, 0.08 + 0.7 * cutter.ice);
                float relief = lerp(cd.x * cordK * floorK, cutter.relief, onWall);
                float3 base = lerp(snow, wall, onWall) * (1.0 + lerp(0.06, 0.10, onWall) * relief);
                base = lerp(base, base * SPRING_TINT, _TerrainSpring);
                base *= Paint(s, under, side, wallLong, pix);

                // the normal: the corduroy across the pipe, the cut along it, and the walls' slight unevenness
                float3 across = normalize(cross(ng, down)), along = normalize(cross(across, ng));
                if (i.sheet.y < 0.0) across = -across;
                float3 ridge = normalize(float3(cd.z, 0.0, cd.w) - ng * dot(float3(cd.z, 0.0, cd.w), ng));
                float3 n = ng - ridge * cd.y * lerp(CORD_N_PARK, CORD_N_FLAT, floorK) * cordK * (1.0 - onWall)
                    - (along * cutter.lean.x - across * cutter.lean.y) * onWall;
                float2 lumps = fbm2G(float2(s, i.sheet.y) * 0.45, max(pix.x, pix.y) * 0.45) * 0.09 * onWall;
                n = normalize(n - along * lumps.x - across * sign(i.sheet.y + 1e-5) * lumps.y);
                float flatL = _TerrainFlat;
                n = normalize(lerp(n, float3(0.0, 1.0, 0.0), 0.6 * FlatPull()));
                float rough = 0.9 * lerp(0.6, 1.1, flatL) * (1.0 - onWall * (0.12 + 0.42 * cutter.ice));

                // the walls hide some of the sky from the floor and from each other
                float hidden = 1.0 - saturate(i.sheet.z / _Pipe.z);
                float sky = skyVisibility(float2(wp.x, -wp.z), dist) * (1.0 - 0.15 * hidden * smoothstep(-0.2, 0.6, under));
                float skyLeft = SkyLeft(i.ws, float2(wp.x, -wp.z), float3(ng.x, ng.y, -ng.z), 0.0);

                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                float2 share = MountainSnow(i.ws);
                float3 open = sun.color * (sun.shadowAttenuation * share.y);
                sun.color *= share.x;
                float3 nU = float3(n.x, n.y, -n.z), v = normalize(_WorldSpaceCameraPos - i.ws);
                float3 col = sun.color * sun.shadowAttenuation;
                float nlr = dot(nU, sun.direction), nl = saturate(nlr), wrapNL = saturate((nlr + WRAP) / (1.0 + WRAP));
                float3 irr = nl * col + max(wrapNL - nl, 0.0) * SSS * open;
                // the wall that faces the sun lights the one across from it, with the sun's own colour and shadow
                float3 downU = normalize(_Down.xyz), right = normalize(cross(float3(0.0, 1.0, 0.0), downU));
                float sunSide = dot(sun.direction, right) < 0.0 ? 1.0 : -1.0, off = dot(i.ws - TransformObjectToWorld(0.0), right);
                float3 lit = i.ws + right * (sunSide * 0.97 * _Down.w - off) + float3(0.0, 0.7 * _Pipe.z - i.sheet.z, 0.0);
                float3 litN = normalize(float3(0.0, 0.3, 0.0) - right * sunSide);
                float seen = saturate((_Down.w - sunSide * off) / (2.0 * _Down.w)) * saturate(0.5 + 0.5 * sunSide * dot(nU, right));
                float3 fill = SampleSH(nU) * (sky * skyLeft) * SkyTint(1.0)
                    + sun.color * saturate(dot(litN, sun.direction)) * MainLightRealtimeShadow(TransformWorldToShadowCoord(lit))
                    * (BOUNCE * seen * step(0.0, under));
                fill *= 1.0 + HOLLOW * clamp(relief, -1.5, 1.0);
                // ice shows the sky at a glancing angle
                float glance = pow(1.0 - saturate(dot(nU, v)), 5.0);
                float3 sheen = SampleSH(reflect(-v, nU)) * (sky * skyLeft) * (0.04 + 0.6 * glance) * cutter.ice * onWall;
                float3 c = (irr + LampLight(i.ws, nU)) * base * lerp(1.0, sky, AO_DIRECT) + PI * col * nl * GGX(nU, sun.direction, v, rough)
                    + fill * base + sheen;
                return half4(c, 1.0); // linear light: the atmosphere pass adds haze and tone maps
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 vert(float4 pos : POSITION, float3 nor : NORMAL) : SV_POSITION
            {
                float4 cs = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(pos.xyz),
                    TransformObjectToWorldNormal(nor), _LightDirection));
#if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
#else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
#endif
                return cs;
            }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            struct V { float4 cs : SV_POSITION; float3 nor : TEXCOORD0; };
            V vert(float4 pos : POSITION, float3 nor : NORMAL)
            {
                V o; o.cs = TransformObjectToHClip(pos.xyz); o.nor = TransformObjectToWorldNormal(nor); return o;
            }
            half4 frag(V i) : SV_Target
            {
                float3 n = normalize(i.nor);
            #if defined(_GBUFFER_NORMALS_OCT)
                return half4(PackFloat2To888(saturate(PackNormalOctQuadEncode(n) * 0.5 + 0.5)), 0);
            #else
                return half4(n, 0);
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(float4 pos : POSITION) : SV_POSITION { return TransformObjectToHClip(pos.xyz); }
            float frag(float4 cs : SV_POSITION) : SV_Target { return cs.z; } // the depth itself, as Terrain.shader's
            ENDHLSL
        }
    }
}
