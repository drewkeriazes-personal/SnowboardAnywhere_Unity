// FEAT-443 (U-54): the piste overlay (TS RunsOverlay): run centre lines in their difficulty colour at 0.85 opacity, no
// fog. FEAT-054's depth pull: the view position is scaled by 1 - _DepthPull so the coarse far terrain does not swallow
// the lines, while a ridge in front still hides them. Transparent, so it writes no depth and needs no depth passes.
Shader "SnowboardAnywhere/RunLines"
{
    Properties
    {
        _Opacity ("Opacity", Float) = 0.85
        _DepthPull ("Depth pull", Float) = 0.005
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Opacity, _DepthPull;
            CBUFFER_END
            struct V { float4 cs : SV_POSITION; half4 col : COLOR; };
            V vert(float4 pos : POSITION, half4 col : COLOR)
            {
                V o;
                float3 vs = TransformWorldToView(TransformObjectToWorld(pos.xyz)) * (1 - _DepthPull);
                o.cs = TransformWViewToHClip(vs);
                o.col = col;
                return o;
            }
            half4 frag(V i) : SV_Target { return half4(i.col.rgb, _Opacity); }
            ENDHLSL
        }
    }
}
