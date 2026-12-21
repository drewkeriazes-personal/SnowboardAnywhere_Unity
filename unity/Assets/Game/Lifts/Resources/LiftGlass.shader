// BUG-058: the rider's gondola cabin windows, TS's MeshStandardMaterial({ color 0x6f8fa8, transparent, opacity 0.22,
// roughness 0.06, metalness 0.3, DoubleSide, depthWrite false }): tinted, see-through and a little glossy, lit by URP's
// PBR with the main light, ambient from the probes and fog. Both sides, no depth write, blended over what is behind.
// The line's cabins draw it instanced (LiftCarriers), so it takes the main light and reflections from Forward+'s
// globals as Lift.shader does, and the instance id reaches the fragment stage for the per-instance ambient.
Shader "SnowboardAnywhere/LiftGlass"
{
    Properties
    {
        _Color ("Color (alpha the opacity)", Color) = (0.435, 0.561, 0.659, 0.22)
        _Metallic ("Metallic", Float) = 0.3
        _Smoothness ("Smoothness (1 - three.js roughness)", Float) = 0.94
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
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Metallic, _Smoothness;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float3 normalWS : NORMAL; float3 positionWS : TEXCOORD0; float fog : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                InputData d = (InputData)0;
                d.positionWS = i.positionWS;
                d.normalWS = normalize(front ? i.normalWS : -i.normalWS); // both sides lit as their own face
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.fogCoord = i.fog;
                d.bakedGI = SampleSH(d.normalWS);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);
                SurfaceData s = (SurfaceData)0;
                s.albedo = _Color.rgb;
                s.metallic = _Metallic;
                s.smoothness = _Smoothness;
                s.occlusion = 1;
                s.alpha = _Color.a;
                half4 c = UniversalFragmentPBR(d, s);
                return half4(MixFog(c.rgb, i.fog), _Color.a);
            }
            ENDHLSL
        }
    }
}
