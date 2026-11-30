// The far trees: one quad per tree turned about its trunk to face the camera, showing its species' cell of the atlas
// TreeSpike.cs bakes from the near meshes at load (TreeMesh.shader with _Atlas = 1).
Shader "SpikeTrees/TreeImpostor"
{
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Trees.hlsl"

        StructuredBuffer<TreeGpu> _Trees;
        StructuredBuffer<uint> _Visible;
        uint _Base;
        float _AtlasCells;
        TEXTURE2D(_TreeAtlas); SAMPLER(sampler_TreeAtlas);

        struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; uint iid : SV_InstanceID; };
        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };

        Varyings Vert(Attributes v)
        {
            Tree t = Unpack(_Trees[_Visible[_Base + v.iid]]);
            float2 toCam = _WorldSpaceCameraPos.xz - t.pos.xz;
            float d = length(toCam);
            float2 side = float2(toCam.y, -toCam.x) / max(d, 1e-3);
            float size = TreeSize(d), w = t.r * size * TreeWiden(d, t.grow), h = t.h * size;
            float3 p = t.pos + float3(side.x, 0, side.y) * v.positionOS.x * w + float3(0, v.positionOS.y * h, 0);
            Varyings o;
            o.positionCS = TransformWorldToHClip(p);
            o.uv = float2((t.species + v.uv.x) / _AtlasCells, v.uv.y);
            o.fog = ComputeFogFactor(o.positionCS.z);
            return o;
        }

        half4 Sample(Varyings i)
        {
            half4 c = SAMPLE_TEXTURE2D(_TreeAtlas, sampler_TreeAtlas, i.uv);
            clip(c.a - 0.5);
            return c;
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
            half4 Frag(Varyings i) : SV_Target { half4 c = Sample(i); return half4(MixFog(c.rgb, i.fog), 1); }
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
            half Frag(Varyings i) : SV_Target { Sample(i); return i.positionCS.z; }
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
            half4 Frag(Varyings i) : SV_Target { Sample(i); return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
}
