// The UI over the camera colour in sRGB, as a browser composites its page over the game's canvas (SrgbPanelPass.cs).
// _SA_Ui is the panel's texture: sRGB values, premultiplied (UI Toolkit with forceGammaRendering into a UNorm target).
// The camera colour is display-linear (GoggleLens.shader), so LinearToSRGB gives what the canvas shows; the sum goes back
// to linear for URP's final sRGB write.
Shader "Hidden/SnowboardAnywhere/SrgbPanel"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "Composite"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D(_SA_Ui);

            float4 Frag(Varyings i) : SV_Target
            {
                float4 ui = SAMPLE_TEXTURE2D_LOD(_SA_Ui, sampler_PointClamp, i.texcoord, 0);
                // bilinear: at a render scale other than 1 the scene is smaller or larger than the UI
                float3 scene = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, i.texcoord, 0).rgb;
                return float4(SRGBToLinear(ui.rgb + LinearToSRGB(saturate(scene)) * (1.0 - ui.a)), 1);
            }
            ENDHLSL
        }
    }
}
