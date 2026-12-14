// The time trial ghost's particles, halo, trail and Fire's flames and glow: unlit, the vertex colour times _Color, soft
// toward the edge of the UV square (a round puff on a particle quad; across its width on the trail, whose UV v is 0.5),
// or with _Shape 1 a flame: a flickering teardrop, wide at the base and licking up to a point. _SrcBlend / _DstBlend
// pick additive (the glows) or alpha blending (shadow, smoke, slush). _OnSnow 1 rides the snow's sag (SnowDeform.hlsl),
// as the track ribbon does. It fades near the camera (GhostFade.hlsl).
Shader "SnowboardAnywhere/GhostGlow"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _SrcBlend ("Src blend", Float) = 5
        _DstBlend ("Dst blend", Float) = 1
        _FadeNear ("Fade near (m)", Float) = 0.6
        _FadeFar ("Fade far (m)", Float) = 2.5
        _Shape ("Shape (0 puff, 1 flame)", Float) = 0
        _OnSnow ("Rides the snow's sag", Float) = 0
        _Bare ("Lasting path: 0 none, 1 Fire's burn, 2 Ice's glaze, 3 Ice's snow piles", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "GhostFade.hlsl"
            #include "../../Snow/SnowDeform.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _SrcBlend;
            float _DstBlend;
            float _FadeNear;
            float _FadeFar;
            float _Shape;
            float _OnSnow;
            float _Bare;
            CBUFFER_END

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), u.x), u.y);
            }

            // the snow melted off to the ground: wet dark soil, rocks and flattened grass in the middle, a rim of grey
            // slush at the edges (uv.x 0 and 1), lit by the main light so it darkens with the day
            half4 BareGround(float2 uv, float3 ws)
            {
                float age = uv.y;
                float across = abs(uv.x * 2 - 1);
                float2 p = ws.xz;
                float n = Noise(p * 0.9) * 0.6 + Noise(p * 3.1) * 0.4;
                float g = Noise(p * 0.35 + 17.3) * 0.7 + Noise(p * 6.0) * 0.3;
                half3 soil = lerp(half3(0.10, 0.075, 0.055), half3(0.17, 0.13, 0.09), Noise(p * 7.0));
                half3 rock = lerp(half3(0.26, 0.25, 0.24), half3(0.38, 0.37, 0.35), Noise(p * 4.0));
                half3 grass = lerp(half3(0.24, 0.22, 0.10), half3(0.36, 0.32, 0.15), Noise(p * 9.0));
                half3 c = soil;
                c = lerp(c, grass, smoothstep(0.55, 0.7, g));
                c = lerp(c, rock, smoothstep(0.62, 0.7, n));
                // slush and the wet dark edge where the snow gives way
                float rim = smoothstep(0.62, 0.86, across + (Noise(p * 2.3) - 0.5) * 0.25);
                // singed: soot over the soil, blackest in a ragged band inside the slush rim
                float soot = smoothstep(0.35, 0.75, across + (Noise(p * 4.1) - 0.5) * 0.3) * (1 - rim);
                c = lerp(c, half3(0.035, 0.03, 0.03), soot * 0.85 + 0.25 * Noise(p * 11.0));
                c = lerp(c, half3(0.52, 0.56, 0.6), rim);
                Light sun = GetMainLight();
                half3 lit = c * (sun.color * 0.85 + half3(0.35, 0.38, 0.45));
                // burning for its first second, then glowing embers fading out over the next three
                float burning = 1 - saturate(age / 1.0);
                float embers = (1 - saturate((age - 1.0) / 3.0)) * step(0.7, Noise(p * 5.0 + 3.1));
                float flick = 0.75 + 0.25 * sin(_Time.y * 23 + p.x * 3 + p.y * 2);
                half3 fire = lerp(half3(1.0, 0.35, 0.05), half3(1.0, 0.85, 0.35), Noise(p * 3.0 + _Time.y * 2)) * 2.2;
                lit += fire * (burning * (1 - rim) * flick + embers * 0.6 * (1 - burning));
                float alpha = 1 - smoothstep(0.88, 1.0, across + (Noise(p * 3.7) - 0.5) * 0.12);
                return half4(lit, alpha);
            }

            // Ice's glaze: blue-white sheet ice, streaked, with a glint toward the sun and frost crusted at its edges
            half4 Glaze(float2 uv, float3 ws)
            {
                float across = abs(uv.x * 2 - 1);
                float2 p = ws.xz;
                float streak = Noise(p * float2(0.6, 4.0)) * 0.6 + Noise(p * 9.0) * 0.4;
                half3 c = lerp(half3(0.55, 0.72, 0.86), half3(0.78, 0.9, 0.98), streak);
                Light sun = GetMainLight();
                float3 v = normalize(GetWorldSpaceViewDir(ws));
                float3 h = normalize(sun.direction + v);
                float glint = pow(saturate(h.y), 120) * 3 + pow(saturate(h.y), 12) * 0.25;
                float frost = smoothstep(0.6, 0.9, across + (Noise(p * 3.3) - 0.5) * 0.3);
                c = lerp(c, half3(0.93, 0.96, 1.0), frost);
                half3 lit = c * (sun.color * 0.8 + half3(0.35, 0.4, 0.5)) + sun.color * glint * (1 - frost);
                float alpha = (1 - smoothstep(0.9, 1.0, across + (Noise(p * 3.7) - 0.5) * 0.1)) * 0.92;
                return half4(lit, alpha);
            }

            // Ice's snow piles: fresh snow, lit by its normal (either winding faces up)
            half4 Pile(float3 n, float3 ws)
            {
                n = normalize(n);
                n *= n.y < 0 ? -1 : 1;
                Light sun = GetMainLight();
                float nl = saturate(dot(n, sun.direction));
                half3 snow = half3(0.93, 0.95, 0.98) * (0.1 + Noise(ws.xz * 8.0) * 0.06 + 0.9);
                half3 lit = snow * (sun.color * nl * sun.shadowAttenuation * 0.9 + half3(0.42, 0.47, 0.58));
                return half4(lit, 1);
            }
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1;
                float fog : TEXCOORD2; float3 normalWS : TEXCOORD3;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS);
                if (_OnSnow > 0) o.positionWS.y += SnowDeformSagAt(o.positionWS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.color = v.color * _Color;
                o.uv = v.uv;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if (_Bare > 0)
                {
                    half4 b = _Bare > 2.5 ? Pile(i.normalWS, i.positionWS)
                        : _Bare > 1.5 ? Glaze(i.uv, i.positionWS) : BareGround(i.uv, i.positionWS);
                    return half4(MixFog(b.rgb, i.fog), b.a * i.color.a);
                }
                float2 q = i.uv * 2 - 1;
                half3 rgb = i.color.rgb;
                if (_Shape > 0)
                {
                    // a flame: narrower toward the top (uv.y 1), swaying more the higher it reaches, hotter at its core
                    float up = i.uv.y;
                    float sway = sin(up * 7 + _Time.y * 11 + i.positionWS.x * 3) * 0.18 * up;
                    q.x = (q.x - sway) / lerp(0.9, 0.18, up);
                    q.y = q.y * 0.85 + 0.1;
                    rgb += half3(0.35, 0.25, 0.1) * saturate(1 - dot(q, q) * 2);
                }
                half soft = saturate(1 - dot(q, q));
                half alpha = i.color.a * soft * soft * GhostCameraFade(i.positionWS, _FadeNear, _FadeFar);
                return half4(MixFog(rgb, i.fog), alpha);
            }
            ENDHLSL
        }
    }
}
