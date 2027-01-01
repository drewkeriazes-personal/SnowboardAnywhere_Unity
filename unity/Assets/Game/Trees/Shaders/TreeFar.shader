// U-45: the far tree LODs (TS trees/materials.ts farMaterial): LOD2, two crossed quads turned with the tree that show the
// impostor atlas's front and side views, and the impostors, one quad facing the camera that shows the nearest of the 8
// baked views. Albedo, normal and snow mask atlases baked from LOD0 by TreeKitGpu. Impostors thin past _TreeThin
// (BUG-081), grow for the stems past the stem reach (BUG-123) and widen far off, less next to an opening (BUG-142, U-46). Lit with URP's main light
// and ambient like the near LODs, so a tree keeps its colour across the swap. Alpha to coverage in a multisampled frame
// (_A2C, TreeRenderer.Multisampled), on albedo mips that keep each view's coverage at the cut (TreeKitBake).
Shader "Game/Trees/Far"
{
    Properties
    {
        _Lod ("LOD (2 crossed, 3 impostor)", Float) = 3
        _A2C ("Alpha to coverage", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "TreeKit.hlsl"
        #include "CoverShare.hlsl"

        StructuredBuffer<TreeGpu> _Trees;
        StructuredBuffer<uint> _Visible;
        uint _Base;
        float _Lod, _A2C;
        float _TreeHalfW[10];
        TEXTURE2D(_TreeImpAlbedo); SAMPLER(sampler_TreeImpAlbedo);
        TEXTURE2D(_TreeImpNormal); TEXTURE2D(_TreeImpSnow);

        // the cut is TreeKitBake.FarCut's, the share the albedo mips keep
        static const float ANGLES = 8.0, ROWS = 10.0, FAR_GAIN = 1.3, FAR_CUT = 0.4;

        struct Attributes { float3 positionOS : POSITION; float3 uvc : TEXCOORD0; uint iid : SV_InstanceID; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 tint : COLOR; float3 positionWS : TEXCOORD1;
            float4 lod : TEXCOORD2; // vis, isIn, yaw, fog
            float2 snow : TEXCOORD3; // load, ghost
        };

        Varyings Vert(Attributes v)
        {
            Tree t = UnpackTree(_Trees[_Visible[_Base + v.iid]]);
            Varyings o;
            float isIn, d = distance(t.pos, _TreeLodCam);
            o.lod.x = TreeLodVis(TreeBandOf((uint)_Lod), d, isIn);
            o.lod.y = isIn;
            float hw = _TreeHalfW[t.species] * t.r, col;
            float3 world;
            if (_Lod > 2.5)
            {
                float dxz = distance(t.pos.xz, _TreeLodCam.xz), keep = TreeKeep(dxz);
                // BUG-081: a tree whose share runs out fades out, and a thinned one grows to keep the canopy
                if (keep < 1.0) o.lod.x *= saturate((keep - t.thin) * 12.0 / max(keep, 1e-4));
                o.lod.x *= TreeStemVis(dxz, t.stem); // the stems hand over to the grown crowns
                float grow = TreeStemGrowth(dxz, t.grow) * TreeThinGrowth(dxz);
                hw *= grow * (t.lone ? 1.0 : TreeFatAt(t.pos, dxz)); // a lone tree has grown already (TreeLoneGrowth)
                float2 toCam = _WorldSpaceCameraPos.xz - t.pos.xz;
                float2 w = toCam / max(length(toCam), 1e-3);
                float3 right = float3(-w.y, 0, w.x); // Unity's camera right seen from that side
                world = t.pos + right * v.positionOS.x * hw + float3(0, v.positionOS.y * t.h * grow, 0);
                // the baked view nearest the camera's direction in the tree's frame (TreeKitGpu bakes view i from angle i/8 turns)
                col = fmod(floor((atan2(w.x, -w.y) + t.yaw) / 6.2831853 * ANGLES + 0.5) + 2.0 * ANGLES, ANGLES);
            }
            else
            {
                world = t.pos + TreeRotate(float3(v.positionOS.x * hw, v.positionOS.y * t.h, v.positionOS.z * hw), t.yaw);
                col = v.uvc.z;
            }
            o.uv = float2((col + v.uvc.x) / ANGLES, (t.species + v.uvc.y) / ROWS);
            o.tint = t.tint;
            o.lod.z = t.yaw;
            o.positionWS = world;
            o.positionCS = TransformWorldToHClip(world);
            o.lod.w = ComputeFogFactor(o.positionCS.z);
            o.snow = TreeSnowLoad(t.pos);
            if (o.lod.x <= 0.0) o.positionCS = float4(0, 0, -2, 1);
            return o;
        }

        // the atlas texel, or discard: cut out, a ghost's filled crown dithered in, the LOD crossfade. cover is the share of
        // the pixel alpha to coverage gives it: centred on the cut over one pixel's change in alpha (Golus), so a card a few
        // pixels wide covers what the alpha test did (LOD0's edge, which starts at the cut, thinned the far forest a half
        // pixel a side). Every pass cuts where cover does; a ghost's fill is drawn whole.
        float4 Clip(Varyings i, out float4 m, out float cover)
        {
            float4 a = SAMPLE_TEXTURE2D(_TreeImpAlbedo, sampler_TreeImpAlbedo, i.uv);
            m = SAMPLE_TEXTURE2D(_TreeImpSnow, sampler_TreeImpAlbedo, i.uv);
            cover = saturate((a.a - FAR_CUT) / max(fwidth(a.a), 1e-4) + 0.5);
            bool solid = _A2C > 0.5 ? cover > 0.0 : a.a >= FAR_CUT;
            if (!solid) cover = 1.0;
            if (!solid && (m.a < FAR_CUT || TreeBayer8(i.positionCS.xy) >= smoothstep(0.3, 0.8, i.snow.y * i.snow.x))) discard;
            if (TreeDitherOut(i.positionCS.xy, i.lod.x, i.lod.y)) discard;
            return float4(a.rgb, solid ? 1 : 0);
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask [_A2C]
            HLSLPROGRAM
            #pragma vertex LitVert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"

            struct LitVaryings { Varyings v; float sun : TEXCOORD9; };
            // the mountains' shade once a vertex: it hardly changes across a tree
            LitVaryings LitVert(Attributes v)
            {
                LitVaryings o;
                o.v = Vert(v);
                o.sun = MountainSun(o.v.positionWS);
                return o;
            }

            half4 Frag(LitVaryings lit) : SV_Target
            {
                Varyings i = lit.v;
                float4 m;
                float cover;
                float4 a = Clip(i, m, cover);
                float3 n = SAMPLE_TEXTURE2D(_TreeImpNormal, sampler_TreeImpAlbedo, i.uv).xyz * 2.0 - 1.0;
                n = normalize(TreeRotate(n, i.lod.z));
                Light sun = GetMainLight();
                sun.color *= lit.sun;
                float load = i.snow.x * (1.0 - _TreeSnow.y * saturate(dot(n.xz, sun.direction.xz) * 1.5) * (1.0 - i.snow.y));
                float cov = TreeFarSnow(m.r, m.g, load);
                cov = a.a > 0.5 ? lerp(cov, m.b, i.snow.y) : 1.0;
                cov = lerp(cov, 1.0, BareSeeThrough(i.positionWS - _WorldSpaceCameraPos));
                float3 needle = a.rgb * i.tint * FAR_GAIN;
                float3 alb = lerp(needle, TREE_SNOW_ALB, cov);
                float3 ns = normalize(lerp(n, float3(0, 1, 0), 0.6 * cov * (1.0 - 0.7 * i.snow.y)));
                float3 view = normalize(_WorldSpaceCameraPos - i.positionWS);
                float3 col = alb * (sun.color * saturate(dot(ns, sun.direction)) + SampleSH(ns) * lerp(1.0, TREE_SNOW_SHADE, cov))
                    + sun.color * TreeGGX(ns, sun.direction, view) * TREE_SPEC_K
                    + TreeNeedleExtra(needle, n, view, cov, SampleSH(float3(0, -1, 0)), sun.direction, sun.color);
                return half4(MixFog(col, i.lod.w), _A2C > 0.5 ? cover : 1.0);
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
            half DepthFrag(Varyings i) : SV_Target { float4 m; float c; Clip(i, m, c); return i.positionCS.z; }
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
            half4 NormalsFrag(Varyings i) : SV_Target { float4 m; float c; Clip(i, m, c); return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
}
