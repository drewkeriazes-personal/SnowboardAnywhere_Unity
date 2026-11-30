// FEAT-430 (U-41): TerrainTools.SeamCheck's depth texture probe. A quad in front of the camera, drawn after the opaques,
// paints green where _CameraDepthTexture holds something nearer than the far plane and red where it reads the far plane.
Shader "Hidden/SnowboardAnywhere/DepthProbe"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            ZTest Always
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            float4 vert(float4 pos : POSITION) : SV_POSITION { return TransformObjectToHClip(pos.xyz); }
            half4 frag(float4 cs : SV_POSITION) : SV_Target
            {
                float d = SampleSceneDepth(cs.xy / _ScaledScreenParams.xy);
#if UNITY_REVERSED_Z
                bool near = d > 0;
#else
                bool near = d < 1;
#endif
                return near ? half4(0, 1, 0, 1) : half4(1, 0, 0, 1);
            }
            ENDHLSL
        }
    }
}
