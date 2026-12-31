// The boundary rope and its posts: OutdoorLit's look on a tube while it is two pixels wide or more. A thinner one falls between
// the samples, flickers and breaks into dashes, so past that it is a line with soft edges, held at a pixel wide and as strong
// as the tube is wide once that is under one (phone-wire anti-aliasing: Persson, GPU Pro). AfterHazePass.cs draws the line, over the finished sky and haze; a camera
// with no such pass sees the tube all the way. The mesh (BoundaryRope.cs) carries:
//   TANGENT    xyz along the tube
//   TEXCOORD0  x the tube's radius (m)
Shader "SnowboardAnywhere/BoundaryRope"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        [HDR] _EmissionColor("Glow in full daylight", Color) = (0,0,0)
        _EmissionMap("Glow", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #pragma target 4.5
        #define _EMISSION // not a keyword: no material in the build asks for the variant
        #include_with_pragmas "Assets/Game/World/Shaders/OutdoorLit.hlsl"

        // pixels: a tube this wide is drawn as one
        #define TUBE 2.0

        // how many of the drawn pixels a metre across the view is, there
        float PixelsPerMetre(float3 positionWS)
        {
            float depth = abs(TransformWorldToView(positionWS).z);
            return 0.5 * _ScaledScreenParams.y * abs(UNITY_MATRIX_P[1][1]) / max(depth, 1e-3);
        }

        float PixelsWide(Varyings input) { return 2.0 * input.uv.x * PixelsPerMetre(input.positionWS); }
        ENDHLSL

        Pass
        {
            Name "Tube"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex OutdoorVertex
            #pragma fragment TubeFragment

            float _SA_AfterHaze; // 1: this camera draws the line

            half4 TubeFragment(Varyings input) : SV_Target
            {
                if (_SA_AfterHaze > 0.5 && PixelsWide(input) < TUBE) discard;
                return OutdoorFragment(input);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Line"
            Tags { "LightMode" = "SnowboardAfterHaze" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex LineVertex
            #pragma fragment LineFragment
            #include "Assets/Game/Sky/Shaders/Atmosphere.hlsl"

            // the tube's corners stand at most this much short of its sides: 1 / cos(36 deg), five sides seen corner on
            #define CORNERS 1.25
            // pixels the line is pulled toward the eye: hung low over snow seen at 6 deg, its lower pixel is still in front of it
            #define PULL 10.0

            struct LineVaryings
            {
                Varyings lit; // on the tube's axis
                noperspective float across : TEXCOORD11; // pixels from the axis
                float3 along : TEXCOORD12;
            };

            // the tube laid flat on the screen: its back faces are still culled, so one layer covers each pixel
            LineVaryings LineVertex(Attributes input)
            {
                LineVaryings output = (LineVaryings)0;
                float3 along = input.tangentOS.xyz, radial = input.normalOS - along * dot(input.normalOS, along);
                if (dot(radial, radial) < 0.25) return output; // a post's cap: no area
                radial = normalize(radial) * input.texcoord.x;
                input.positionOS.xyz -= radial;
                output.lit = OutdoorVertex(input);
                output.along = TransformObjectToWorldDir(along);

                float3 axis = output.lit.positionWS;
                float4 at = output.lit.positionCS;
                float2 size = _ScaledScreenParams.xy;
                // square to the line on the screen, the same at both its ends however near the eye one is
                float4 ahead = mul(UNITY_MATRIX_VP, float4(output.along, 0.0));
                float2 square = cross(at.xyw, ahead.xyw).xy / size;
                square /= max(length(square), 1e-12);
                // where this corner is between the tube's sides (-1 to 1)
                float4 out4 = mul(UNITY_MATRIX_VP, float4(TransformObjectToWorldDir(radial, false), 0.0));
                float2 corner = (out4.xy * at.w - at.xy * out4.w) / max(at.w * at.w, 1e-6) * 0.5 * size;
                float perMetre = PixelsPerMetre(axis);
                float reach = max(1.0, input.texcoord.x * perMetre + 0.5); // half the line and its soft edge
                output.across = CORNERS * reach * dot(corner, square) / (input.texcoord.x * perMetre);
                at.xy += square * output.across * 2.0 / size * at.w;

                float3 toEye = _WorldSpaceCameraPos - axis;
                float away = max(length(toEye), 1e-3);
                float4 pulled = TransformWorldToHClip(axis + toEye * min(PULL / (perMetre * away), 0.5));
                at.z = pulled.z / pulled.w * at.w;
                output.lit.positionCS = at;
                return output;
            }

            half4 LineFragment(LineVaryings input) : SV_Target
            {
                float wide = PixelsWide(input.lit);
                if (wide >= TUBE) discard;
                // the light of the tube's near side: a third of its width each
                float3 along = normalize(input.along), side = normalize(cross(along, _WorldSpaceCameraPos - input.lit.positionWS));
                float3 front = cross(side, along), light = 0.0;
                [unroll] for (int i = -1; i <= 1; i++)
                {
                    float u = i * (2.0 / 3.0);
                    input.lit.normalWS = side * u + front * sqrt(1.0 - u * u);
                    light += OutdoorFragment(input.lit).rgb / 3.0;
                }
                // its edges fall off over a pixel, so it adds up to its width across wherever it lies between them
                float cover = min(wide, 1.0) * saturate(0.5 * max(wide, 1.0) + 0.5 - abs(input.across));
                return half4(AtmoPicture(light, input.lit.positionWS - _WorldSpaceCameraPos), cover);
            }
            ENDHLSL
        }
    }
}
