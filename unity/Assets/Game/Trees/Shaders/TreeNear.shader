// U-45: the near tree LODs, LOD0 branch cards and LOD1 cones (TS trees/materials.ts treeMaterial on the kit meshes), drawn
// by Graphics.RenderMeshIndirect from TreeCull's buckets. Per vertex the kit's bent normal, atlas uv, colour, snowHold,
// kRoot and kCore; per instance the tree. The vertex stage keeps a widened crown's trunk at its natural width (FEAT-298),
// works the glade trim (FEAT-303) and the lean over a tree line (FEAT-373), sinks the trunk's base (BUG-177) and sways
// LOD0 in the wind; the fragment dithers the LOD crossfade, thins trimmed boughs, fades see-through trees (U-60's hook),
// lays the snow (FEAT-157) and lights the needles with URP's main light and ambient. Back faces keep the bent normal.
Shader "Game/Trees/Near"
{
    Properties
    {
        [NoScaleOffset] _TreeAtlas ("Atlas", 2D) = "white" {}
        _Lod ("LOD (0 cards, 1 cones)", Float) = 0
        _WindK ("Wind", Float) = 1
        _SnowK ("Snow amount", Float) = 1
        _A2C ("Alpha to coverage", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "TreeKit.hlsl"
        #include "TreeFade.hlsl"

        StructuredBuffer<TreeGpu> _Trees;
        StructuredBuffer<uint> _Visible;
        uint _Base;
        float _Lod, _WindK, _SnowK, _A2C;
        float _TreeKitCore, _TreeTrimK, _TreeWindTime;
        TEXTURE2D(_TreeAtlas); SAMPLER(sampler_TreeAtlas);

        struct Attributes
        {
            float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR;
            float2 holdRoot : TEXCOORD1; float4 core : TEXCOORD2; uint iid : SV_InstanceID;
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 color : COLOR; float3 normalWS : TEXCOORD1;
            float3 positionWS : TEXCOORD2; float3 snowRel : TEXCOORD3;
            float4 lod : TEXCOORD4;  // vis, isIn, see-through fade, fog
            float4 snow : TEXCOORD5; // hold, height in the tree, load, ghost
            float2 trim : TEXCOORD6; // low, bare
        };

        // FEAT-303 TS TRIM_GLSL: (low, up) at kY m above the base of a kH m tree with trim (t, bare, hs)
        float2 TrimLowUp(float3 tr, float kH, float kY)
        {
            float h1 = min(4.2 * tr.z, lerp(0.65, 0.75, tr.y) * kH);
            float h0 = min(2.8 * tr.z, lerp(0.45, 0.55, tr.y) * kH);
            return tr.x * float2(1.0 - smoothstep(h0, h1, kY), smoothstep(h1 - 0.6, h1 + 0.4, kY) * (1.0 - smoothstep(h1 + 2.0, h1 + 5.0, kY)));
        }

        // FEAT-373 TS LEAN_GLSL: the crown's line side reaches in over a narrow tree line
        float2 LeanCrown(float2 xz, float2 ax, float ta, float y, float3 tr, float2 ln, float kH, float s, float camD)
        {
            float y0 = max(4.8, min(4.2 * tr.z, lerp(0.65, 0.75, tr.y) * kH) - 0.2);
            if (y <= y0 || camD >= _TreeLeanFar.y) return xz;
            float L = length(ln);
            float2 u = ln / L, dd = xz - ax;
            float fu = dot(dd, u);
            if (fu <= 0.0) return xz;
            float g = smoothstep(y0, y0 + 3.0, y) * (1.0 - smoothstep(_TreeLeanFar.x, _TreeLeanFar.y, camD));
            L /= s;
            return xz + u * (min(fu * L / 0.5, L) * g * smoothstep(ta, 2.0 * ta + 0.05, length(dd)));
        }

        Varyings Vert(Attributes v)
        {
            Tree t = UnpackTree(_Trees[_Visible[_Base + v.iid]]);
            Varyings o;
            float camD = distance(t.pos, _TreeLodCam), isIn;
            o.lod.x = TreeLodVis(TreeBandOf((uint)_Lod), camD, isIn);
            o.lod.y = isIn;
            float3 p = v.positionOS, P = v.positionOS;
            float4 kCore = v.core;
            if (_TreeKitCore > 0.5 && kCore.x > 0.0)
            {
                float kw = clamp(t.r / max(t.h, 1e-4) / kCore.x, 0.5, 3.0);
                float2 kAx = P.y * kCore.zw, kD = p.xz - kAx;
                float kr = length(kD), ka = kCore.y;
                if (kr > 1e-5 && abs(kw - 1.0) > 1e-3)
                {
                    float kn = kr < ka ? kr / kw : ka / kw + (kr - ka) * (1.0 - ka / kw) / (1.0 - ka);
                    p.xz = kAx + kD * (kn / kr);
                }
            }
            o.trim = 0;
            float kBare = step(1.5, t.trim.x);
            float3 kTrim = float3(t.trim.x - 2.0 * kBare, kBare, t.trim.y);
            if (kTrim.x * _TreeTrimK > 0.0)
            {
                o.trim.y = kBare;
                float2 kLU = TrimLowUp(float3(kTrim.x * _TreeTrimK, kTrim.yz), t.h, P.y * t.h);
                if (kLU.x > 0.0 || kLU.y > 0.0)
                {
                    float2 tAx = P.y * kCore.zw, tD = p.xz - tAx;
                    float tr = length(tD), ta = max(kCore.y, 0.05);
                    if (tr > ta)
                    {
                        p.xz = tAx + tD * ((ta + (tr - ta) * (1.0 - 0.92 * kLU.x) * (1.0 + 0.5 * kLU.y)) / tr);
                        o.trim.x = kLU.x * smoothstep(ta, lerp(2.0 * ta + 0.05, 1.3 * ta + 0.02, kBare), tr);
                    }
                }
                if (t.trim.z != 0.0 || t.trim.w != 0.0) p.xz = LeanCrown(p.xz, P.y * kCore.zw, max(kCore.y, 0.05), P.y * t.h, kTrim, t.trim.zw, t.h, t.r, camD);
            }
            p.y -= v.holdRoot.y * 1.5 / t.h; // BUG-177: TRUNK_ROOT m into the ground
            {
                float ph = dot(float2(t.pos.x, -t.pos.z), float2(0.071, 0.113));
                float sw = _WindK * P.y * P.y * (0.4 + length(P.xz));
                p.x += sw * 0.02 * sin(_TreeWindTime * 1.3 + ph);
                p.z -= sw * 0.015 * sin(_TreeWindTime * 1.7 + ph * 1.3);
            }
            float3 rel = TreeRotate(p * float3(t.r, t.h, t.r), t.yaw);
            o.positionWS = t.pos + rel;
            o.snowRel = rel;
            o.normalWS = TreeRotate(normalize(v.normalOS / float3(t.r, t.h, t.r)), t.yaw);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.uv = v.uv;
            o.color = v.color.rgb * t.tint;
            o.snow = float4(v.holdRoot.x, P.y, TreeSnowLoad(t.pos));
            o.lod.z = TreeFade(t.pos, t.h, t.r, P.y);
            o.lod.w = ComputeFogFactor(o.positionCS.z);
            if (o.lod.x <= 0.0) o.positionCS = float4(0, 0, -2, 1); // outside its band: collapse
            return o;
        }

        // the crossfade, the trim's thinning, the see-through fade and the alpha test; the atlas alpha (with a ghost's fill)
        float Clip(Varyings i, float2 px, bool fade, out float4 tex, out float sn)
        {
            if (TreeDitherOut(px, i.lod.x, i.lod.y)) discard;
            sn = TreeSnowNoise(i.snowRel * 3.3);
            if (i.trim.x > 0.01 && TreeSnowNoise(i.snowRel * 2.3 + 11.0) < lerp(0.9, 1.3, i.trim.y) * i.trim.x) discard;
            if (fade && i.lod.z > 0.001 && TreeIgn(px) < i.lod.z * 0.75) discard;
            tex = SAMPLE_TEXTURE2D(_TreeAtlas, sampler_TreeAtlas, i.uv);
            return i.snow.z > 0.001 ? TreeSnowAlpha(tex.a, sn, i.snow.w * i.snow.z) : tex.a;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask [_A2C]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float4 tex; float sn;
                float a = Clip(i, i.positionCS.xy, _A2C < 0.5, tex, sn);
                if (_A2C > 0.5)
                {
                    a = smoothstep(0.5, 0.5 + fwidth(a), a);
                    if (a <= 0.0) discard;
                    a *= 1.0 - i.lod.z * 0.75;
                }
                else clip(a - 0.5);
                float3 alb = tex.rgb * i.color, needle = alb;
                float3 bent = normalize(i.normalWS), view = normalize(_WorldSpaceCameraPos - i.positionWS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float cov = 0.0, load = i.snow.z, ghost = i.snow.w;
                if (load > 0.001)
                {
                    float3 gN = normalize(cross(ddx(i.snowRel), ddy(i.snowRel)));
                    if (dot(gN, view) < 0.0) gN = -gN;
                    float l2 = load * (1.0 - _TreeSnow.y * saturate(dot(bent.xz, sun.direction.xz) * 1.5) * (1.0 - ghost));
                    cov = TreeSnowCov(0.75 * gN.y + 0.25 * bent.y, i.snow.x, i.snow.y, sn, l2, ghost, _SnowK);
                    cov = max(cov, ghost * (1.0 - smoothstep(0.3, 0.5, tex.a)));
                    alb = lerp(alb, TREE_SNOW_ALB * (0.88 + 0.12 * sn), cov);
                }
                float3 n = cov > 0.0 ? normalize(lerp(bent, float3(0, 1, 0), 0.6 * cov * (1.0 - 0.7 * ghost))) : bent;
                float shade = sun.shadowAttenuation * sun.distanceAttenuation;
                float3 col = alb * (sun.color * saturate(dot(n, sun.direction)) * shade + SampleSH(n) * lerp(1.0, TREE_SNOW_SHADE, cov))
                    + sun.color * TreeGGX(n, sun.direction, view) * TREE_SPEC_K * shade
                    + TreeNeedleExtra(needle, bent, view, cov, SampleSH(float3(0, -1, 0)), sun.direction, sun.color);
                return half4(MixFog(col, i.lod.w), a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma target 4.5
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            Varyings ShadowVert(Attributes v)
            {
                Varyings o = Vert(v);
                // the shadow switches at the middle of each band edge
                if (o.lod.x < 0.5) { o.positionCS = float4(0, 0, -2, 1); return o; }
                o.lod.x = 1; o.lod.y = 1;
                float4 cs = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = cs;
                return o;
            }
            half ShadowFrag(Varyings i) : SV_Target
            {
                float4 tex; float sn;
                clip(Clip(i, i.positionCS.xy, false, tex, sn) - 0.5);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma target 4.5
            half DepthFrag(Varyings i) : SV_Target
            {
                float4 tex; float sn;
                clip(Clip(i, i.positionCS.xy, true, tex, sn) - 0.5);
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment NormalsFrag
            #pragma target 4.5
            half4 NormalsFrag(Varyings i) : SV_Target
            {
                float4 tex; float sn;
                clip(Clip(i, i.positionCS.xy, true, tex, sn) - 0.5);
                return half4(NormalizeNormalPerPixel(i.normalWS), 0);
            }
            ENDHLSL
        }
    }
}
