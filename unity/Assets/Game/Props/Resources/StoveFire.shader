// The fire behind the gear room stove's bars: a box of it seen through the door, as layers each at its own depth. The brick back,
// flames, charred logs, smaller flames before them and the embers they lie in, in flat bands of colour. _Clock drives it, so that
// Reduce motion can hold it still.
Shader "SnowboardAnywhere/StoveFire"
{
    Properties { _Clock("Clock", Float) = 0 }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
        float _Clock;
        CBUFFER_END

        struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 toIt : TEXCOORD1; // from the eye, in the door's own right, up and in
        };

        Varyings Vertex(Attributes v)
        {
            Varyings o;
            float3 at = TransformObjectToWorld(v.positionOS), out_ = TransformObjectToWorldNormal(v.normalOS);
            float3 from = at - GetCameraPositionWS(), right = cross(out_, float3(0, 1, 0));
            o.positionCS = TransformWorldToHClip(at);
            o.uv = v.uv;
            o.toIt = float3(dot(from, right), from.y, -dot(from, out_));
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            static const float Door = 0.36; // m, its width and height

            float Hash(float2 p)
            {
                p = frac(p * float2(0.1031, 0.1030));
                p += dot(p, p.yx + 33.33);
                return frac((p.x + p.y) * p.x);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            float Edge(float at, float x) { float w = fwidth(x) + 1e-4; return smoothstep(at - w, at + w, x); }

            // tongues rising from y = `foot`, as high as `tall`; seed sets one sheet of them apart from the next
            void Flames(inout float3 c, float2 p, float foot, float tall, float seed, float t)
            {
                float x = p.x * 2 - 1, y = (p.y - foot) / tall;
                x += (Noise(float2(x * 2.2 + seed, y * 2.4 - t * 1.6)) - 0.5) * 0.55 * saturate(y + 0.15);
                // each tongue has its own height and narrows to a tip
                float wide = x * 3.3 + seed * 3.7, id = floor(wide), off = abs(frac(wide) - 0.5) * 2;
                float high = (0.55 + 0.55 * Noise(float2(id * 7.3 + seed, t * 1.1))) * (1 - 0.5 * x * x);
                float wider = wide * 0.5 + 0.37;
                float low = (0.42 + 0.35 * Noise(float2(floor(wider) * 5.1 + seed, t * 0.8))) * (1 - 0.4 * x * x);
                float reach = max(high * (1 - pow(off, 1.7)), low * (1 - pow(abs(frac(wider) - 0.5) * 2, 2.2)));
                float lick = Noise(float2(x * 5.5 + seed * 7, y * 2.6 - t * 2.6));
                float heat = (reach - y) * 0.85 + (lick - 0.5) * 0.34;
                heat *= step(-0.25, y);
                c = lerp(c, float3(0.72, 0.13, 0.02), Edge(0.04, heat));
                c = lerp(c, float3(1.00, 0.36, 0.05), Edge(0.15, heat));
                c = lerp(c, float3(1.00, 0.66, 0.14), Edge(0.33, heat));
                c = lerp(c, float3(1.00, 0.93, 0.58), Edge(0.60, heat));
            }

            // a round of charred wood from a to b: black and cracked, glowing in its cracks and under it
            void Burning(inout float3 c, float2 p, float2 a, float2 b, float r, float t)
            {
                float2 ab = b - a;
                float s = saturate(dot(p - a, ab) / dot(ab, ab));
                float2 off = p - a - ab * s;
                float d = length(off) + 0.012 * (Noise(p * 34) - 0.5), up = off.y / r;
                float in_ = 1 - Edge(r, d);
                float crack = Noise(float2(s * 15 + 3 * a.x, up * 3.2)), pulse = 0.7 + 0.3 * sin(t * 1.7 + s * 9 + a.y * 40);
                float3 wood = lerp(float3(0.085, 0.040, 0.026), float3(0.20, 0.095, 0.05), saturate(0.5 - up * 0.5) * 0.6);
                wood = lerp(wood, float3(0.95, 0.27, 0.04) * pulse, Edge(0.67, crack));
                wood = lerp(wood, float3(1.0, 0.45, 0.08) * pulse, Edge(0.55, -up) * 0.85);
                c = lerp(c, wood, in_);
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float t = _Clock;
                float2 shift = i.toIt.xy / max(i.toIt.z, 0.05) / Door;
                // the back of the box, lit from under
                float2 p = i.uv + shift * 0.26;
                float2 brick = float2(p.x * 4 + 0.5 * step(1, fmod(floor(p.y * 7) + 20, 2)), p.y * 7), in_ = abs(frac(brick) - 0.5);
                float joint = max(Edge(0.46, in_.x), Edge(0.42, in_.y));
                float lit = saturate(1.05 - p.y * 0.95) * (0.85 + 0.15 * Noise(float2(t * 3, 2)));
                float3 c = float3(0.24, 0.062, 0.022) * lit * (1 - 0.55 * joint) * (0.8 + 0.4 * Hash(floor(brick)));

                Flames(c, i.uv + shift * 0.19, 0.16, 0.74, 1.7, t);
                p = i.uv + shift * 0.14;
                Burning(c, p, float2(0.10, 0.30), float2(0.86, 0.36), 0.085, t);
                Flames(c, i.uv + shift * 0.11, 0.24, 0.50, 5.3, t * 1.12);
                p = i.uv + shift * 0.08;
                Burning(c, p, float2(0.02, 0.19), float2(0.62, 0.155), 0.088, t);
                Burning(c, p, float2(0.50, 0.14), float2(1.02, 0.21), 0.080, t);
                Flames(c, i.uv + shift * 0.05, 0.10, 0.27, 9.1, t * 1.25);

                // the bed of embers, each breathing in its own time
                p = i.uv + shift * 0.04;
                float2 coal = p * float2(15, 17), id = floor(coal);
                float bed = 1 - Edge(0.085 + 0.03 * Noise(float2(p.x * 9, 4)), p.y);
                coal.x += 0.5 * fmod(id.y, 2);
                id = floor(coal);
                float2 lump = frac(coal) - 0.5 - 0.34 * (float2(Hash(id + 3), Hash(id + 11)) - 0.5);
                float round_ = length(lump * (0.8 + 0.5 * Hash(id + 19))), warm = 0.5 + 0.5 * sin(t * (0.6 + Hash(id)) + 40 * Hash(id + 7));
                float3 ember = lerp(float3(0.10, 0.030, 0.018), lerp(float3(0.80, 0.16, 0.03), float3(1, 0.55, 0.12), warm), 1 - Edge(0.44,
                    round_));
                c = lerp(c, ember, bed);

                // a spark now and then
                for (int k = 0; k < 4; k++)
                {
                    float life = frac(t * 0.55 + k * 0.27), turn = floor(t * 0.55 + k * 0.27);
                    float2 at = float2(0.2 + 0.6 * Hash(float2(turn, k)) + 0.05 * sin(life * 9 + k), 0.2 + 0.85 * life);
                    c = lerp(c, float3(1, 0.78, 0.35), (1 - smoothstep(0.004, 0.010, length(i.uv + shift * 0.08 - at))) * (1 - life));
                }
                return half4(c, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment DepthFragment
            half DepthFragment(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
}
