// The gear room's wood, stone and iron: the built world's own surfaces (World/Shaders/Surface.hlsl) under lamps with shadows.
// Built.shader lights them by the sun and mirrors the mountain's sky, and has no shadows from a lamp.
Shader "SnowboardAnywhere/GearRoomLit"
{
    Properties
    {
        // half the width, the front, the back and the eaves (m), and the ridge: what its corners are darkened by
        _Room ("Room", Vector) = (3.5, -3.2, 3, 2.47)
        _Ridge ("Ridge", Float) = 3.9
        // as every material of the room has it (PropMaterial.Indoors)
        [HideInInspector] _ClearCoatMask ("Indoors", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Room;
        float _Ridge;
        float _ClearCoatMask;
        CBUFFER_END
        struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION; float3 normalWS : NORMAL; float4 color : COLOR; float3 positionWS : TEXCOORD0;
            float2 uv : TEXCOORD1; float3 positionOS : TEXCOORD2;
        };

        Varyings Vert(Attributes v)
        {
            Varyings o;
            o.positionWS = TransformObjectToWorld(v.positionOS);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.positionOS = v.positionOS;
            o.normalWS = TransformObjectToWorldNormal(v.normalOS);
            o.color = v.color;
            o.uv = v.uv;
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
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Game/World/Shaders/Surface.hlsl"

            // the share of its light a point keeps beside a wall it stands square to, `d` m from it: half in the corner itself
            half Beside(float d, float facing)
            {
                d = max(d, 0);
                return lerp(1, 0.5 + 0.5 * d / sqrt(d * d + 0.12), saturate(1 - abs(facing)));
            }

            half Corners(float3 p, float3 n)
            {
                float2 slope = normalize(float2(_Ridge - _Room.w, _Room.x));
                float roof = dot(float2(abs(p.x), p.y - _Ridge), -slope);
                half k = Beside(p.y, n.y) * Beside(_Room.x - abs(p.x), n.x) * Beside(p.z - _Room.y, n.z) * Beside(_Room.z - p.z, n.z);
                return k * Beside(roof, dot(float2(p.x < 0 ? -n.x : n.x, n.y), slope));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 normal = normalize(i.normalWS);
                Built b = BuiltSurface(i.color, i.uv, i.positionWS, normal, distance(i.positionWS, _WorldSpaceCameraPos));
                half corner = Corners(i.positionOS, normal);
                SurfaceData s = (SurfaceData)0;
                s.albedo = b.albedo * lerp(1, corner, 0.5);
                s.metallic = b.metallic;
                s.smoothness = 1 - b.roughness;
                s.occlusion = corner;
                s.alpha = 1;
                InputData d = (InputData)0;
                d.positionWS = i.positionWS;
                d.positionCS = i.positionCS;
                d.normalWS = b.normal;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.bakedGI = SampleSH(b.normal);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);
                return half4(UniversalFragmentPBR(d, s).rgb, 1);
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
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;
            float4 ShadowVert(Attributes v) : SV_POSITION
            {
                float3 at = TransformObjectToWorld(v.positionOS), n = TransformObjectToWorldNormal(v.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 toward = normalize(_LightPosition - at);
            #else
                float3 toward = _LightDirection;
            #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(at, n, toward)));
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
            half Frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
}
