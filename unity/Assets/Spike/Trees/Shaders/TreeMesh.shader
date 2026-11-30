// The near trees: a species' stand-in mesh (TreeMeshes.cs) per instance from _Visible, drawn by Graphics.RenderMeshIndirect.
// Vertex colour alpha marks crown vertices (their xz scale with the crown radius; the trunk's with the height).
// Lit by the spike's own sun and ambient (TreeSpike.cs) so the impostor atlas, baked with the same light, matches.
Shader "SpikeTrees/TreeMesh"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Trees.hlsl"

        StructuredBuffer<TreeGpu> _Trees;
        StructuredBuffer<uint> _Visible;
        uint _Base;
        float _Atlas;
        float3 _TreeLightDir, _TreeSun, _TreeAmbient;

        struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; uint iid : SV_InstanceID; };
        struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : NORMAL; float4 color : COLOR; float fog : TEXCOORD0; float3 positionWS : TEXCOORD1; };

        Varyings Vert(Attributes v)
        {
            Tree t = Unpack(_Trees[_Visible[_Base + v.iid]]);
            float d = _Atlas > 0.5 ? 0.0 : distance(t.pos.xz, _WorldSpaceCameraPos.xz);
            float size = TreeSize(d), w = lerp(t.h, t.r * TreeWiden(d, t.grow), v.color.a) * size;
            float3 local = RotateY(float3(v.positionOS.x * w, v.positionOS.y * t.h * size, v.positionOS.z * w), t.yaw);
            float3 n = RotateY(normalize(v.normalOS * float3(1.0 / w, 1.0 / (t.h * size), 1.0 / w)), t.yaw);
            Varyings o;
            o.positionWS = t.pos + local;
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.normalWS = n;
            // snow on the upward faces of the crowns, broken up per tree; the TS per-tree tint, about 6%
            float tint = 0.94 + 0.12 * TreeHash(t.pos.xz + 0.37);
            float snow = saturate((n.y - 0.15) * 1.8) * v.color.a * (0.35 + 0.35 * TreeHash(t.pos.xz + local.xz));
            o.color = float4(lerp(v.color.rgb * tint, float3(0.82, 0.84, 0.88), snow), 1);
            o.fog = _Atlas > 0.5 ? 0.0 : ComputeFogFactor(o.positionCS.z);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma target 4.5
            // U-14's shadows pass (SpikeMeasure -tslike): the main light's shadow map, when URP renders one
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float shade = _Atlas > 0.5 ? 1.0 : MainLightRealtimeShadow(TransformWorldToShadowCoord(i.positionWS));
                float3 c = i.color.rgb * (_TreeAmbient * (0.75 + 0.25 * n.y) + _TreeSun * shade * saturate(dot(n, _TreeLightDir)));
                return half4(_Atlas > 0.5 ? c : MixFog(c, i.fog), 1);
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 ShadowVert(Attributes v) : SV_POSITION
            {
                Varyings o = Vert(v);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
#if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
#else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
#endif
                return cs;
            }
            half ShadowFrag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            half Frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            half4 Frag(Varyings i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
