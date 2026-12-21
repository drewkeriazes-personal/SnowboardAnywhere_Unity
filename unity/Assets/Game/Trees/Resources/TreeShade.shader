// The tree shade map's pass (TreeShade.cs; port of TS world/TreeShade.ts): each tree's shadow as one quad with a cone's
// outline (the crown-base disc joined to the tip's shadow), laid from the trunk away from the sun and stretched by the
// ground's slope, drawn from above into one layer of the map. R is how much of the direct sun the shadow takes; where
// shadows overlap the darkest wins. Pack metres (x east, y north, z up); no camera, the clip space is the layer's square.
Shader "Hidden/SnowboardAnywhere/TreeShade"
{
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            BlendOp Max
            Blend One One
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

            // the longest shadow, in tree heights (the sun about 7 degrees up)
            #define COT_MAX 8.0

            // two per tree: (x, y, height, crown radius), (kit species, ground dz/dx, dz/dy, 0)
            StructuredBuffer<float4> _ShadeTrees;
            float4 _ShadeSun;   // unit, toward the sun
            float4 _ShadeLevel; // the layer's centre x, y, half-width and texel (m)
            float _ShadeBase[16], _ShadeDark[16]; // per kit species: crown base (share of the height), darkness

            // x along the shadow from behind the trunk to past the tip, y across it
            static const float2 Corners[6] = { float2(0, -1), float2(1, -1), float2(1, 1), float2(0, -1), float2(1, 1), float2(0, 1) };

            struct V
            {
                float4 cs : SV_POSITION;
                float2 p : TEXCOORD0;     // m from the trunk, along the shadow and across it, unstretched
                float3 shape : TEXCOORD1; // crown radius, the crown-base disc's centre and the tip along the shadow (m)
                float dark : TEXCOORD2;
                float k : TEXCOORD3;      // the slope's stretch along the shadow
            };

            V vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                float4 t = _ShadeTrees[iid * 2], c = _ShadeTrees[iid * 2 + 1];
                float2 corner = Corners[vid];
                float3 s = _ShadeSun.xyz;
                float sunH = length(s.xy);
                float2 away = -s.xy / max(sunH, 1e-4);
                float2 side = float2(-away.y, away.x);
                float cot = min(sunH / max(s.z, 1e-3), COT_MAX);
                int sp = (int)(c.x + 0.5);
                float h = t.z, r = t.w;
                // on a slope the shadow stretches along its length by tan(e) / (tan(e) + the ground's rise away from the sun):
                // shorter on a slope facing the sun, longer on one turned away
                float tanE = s.z / max(sunH, 1e-4);
                float rise = dot(c.yz, away);
                float k = min(tanE / max(tanE + rise, 1e-3), COT_MAX / max(cot, 1e-3));
                float a0 = _ShadeBase[sp] * h * cot * k, a1 = h * cot * k;
                float pad = _ShadeLevel.w;
                float aMin = min(0.0, a0 - r * k) - pad, aMax = max(a1, a0 + r * k) + pad, b = r + pad;
                float2 q = float2(lerp(aMin, aMax, corner.x), corner.y * b);
                float2 xy = t.xy + away * q.x + side * q.y;
                V o;
                // the shape is drawn unstretched, so the disc stays round in the frame stretched by k
                o.p = float2(q.x / k, q.y);
                o.shape = float3(r, a0 / k, a1 / k);
                o.dark = _ShadeDark[sp];
                o.k = k;
                float2 ndc = (xy - _ShadeLevel.xy) / _ShadeLevel.z;
            #if UNITY_UV_STARTS_AT_TOP
                ndc.y = -ndc.y; // so the terrain's v = 0.5 + (y - centre) / width reads north up on every API
            #endif
                o.cs = float4(ndc, 0.5, 1.0);
                return o;
            }

            // signed distance to a cone's shadow: the disc of radius r at a0 joined to the tip at a1 (Quilez's uneven capsule,
            // tip radius 0)
            float sdCone(float2 p, float r, float a0, float a1)
            {
                float2 q = float2(abs(p.y), p.x - a0);
                float hh = a1 - a0;
                if (hh <= r) return length(q) - r;
                float b = r / hh, a = sqrt(1.0 - b * b);
                float k = dot(q, float2(-b, a));
                if (k < 0.0) return length(q) - r;
                if (k > a * hh) return length(q - float2(0.0, hh));
                return dot(q, float2(a, b)) - r;
            }

            float4 frag(V i) : SV_Target
            {
                float d = sdCone(i.p, i.shape.x, i.shape.y, i.shape.z) * min(i.k, 1.0);
                return float4(i.dark * (1.0 - smoothstep(-0.5, 0.5, d / _ShadeLevel.w)), 0.0, 0.0, 1.0);
            }
            ENDHLSL
        }
    }
}
