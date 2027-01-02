// The tree shade map's passes (TreeShade.cs). Pass 1: the sky each crown hides from the snow under and round it (G), for
// Terrain/Shaders/SkyShade.hlsl. Pass 0 (port of TS world/TreeShade.ts): each tree's shadow as one quad with a cone's
// outline (the crown-base disc joined to the tip's shadow), laid from the trunk away from the sun and stretched by the
// ground's slope, drawn from above into one layer of the map. R is how much of the direct sun the shadow takes; where
// shadows overlap the darkest wins. Pack metres (x east, y north, z up); no camera, the clip space is the layer's square.
Shader "Hidden/SnowboardAnywhere/TreeShade"
{
    SubShader
    {
        Pass
        {
            Name "SunShade"
            ColorMask R
            Cull Off ZWrite Off ZTest Always
            BlendOp Max
            Blend One One
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

            #include "Assets/Game/Trees/Shaders/TreeLone.hlsl"

            // the longest shadow, in tree heights (the sun about 7 degrees up)
            #define COT_MAX 8.0

            // two per tree: (x, y, height, crown radius), (kit species, ground dz/dx, dz/dy, 1 for a lone tree)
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
                // a shadow grows with its tree. The layer's centre is where the camera was at this draw, to a texel; the layer then
                // holds until the camera is TreeShadeLayers.Recentre of its half-width away, so the growth lags by up to that
                float range = distance(t.xy, _ShadeLevel.xy);
                float2 grown = c.w > 0.5 ? TreeLoneGrowth(range) : TreeStandGrowth(range);
                float h = t.z * grown.y, r = t.w * grown.x;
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

        Pass
        {
            Name "SkyShade"
            ColorMask G
            Cull Off ZWrite Off ZTest Always
            BlendOp Max
            Blend One One
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

            StructuredBuffer<float4> _ShadeTrees; // as the pass above
            float4 _ShadeLevel;
            float _ShadeBase[16], _ShadeDark[16];
            float2 _ShadeCrown; // SkyShade.CrownDark, CrownReach

            static const float2 Corners[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) };

            struct V
            {
                float4 cs : SV_POSITION;
                float2 p : TEXCOORD0;                     // m from the trunk
                nointerpolation float4 shape : TEXCOORD1; // crown radius, its base and tip over the trunk's foot (m), darkness
                nointerpolation float2 slope : TEXCOORD2;
            };

            V vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                float4 t = _ShadeTrees[iid * 2], c = _ShadeTrees[iid * 2 + 1];
                int sp = (int)(c.x + 0.5);
                V o;
                o.p = Corners[vid] * (t.w * _ShadeCrown.y);
                o.shape = float4(t.w, _ShadeBase[sp] * t.z, t.z, _ShadeDark[sp] * _ShadeCrown.x);
                o.slope = c.yz;
                float2 ndc = (t.xy + o.p - _ShadeLevel.xy) / _ShadeLevel.z;
            #if UNITY_UV_STARTS_AT_TOP
                ndc.y = -ndc.y;
            #endif
                o.cs = float4(ndc, 0.5, 1.0);
                return o;
            }

            // SkyShade.Tree (Sky/Model/SkyShade.cs)
            float Tree(float off, float r, float bottom, float top)
            {
                float r2 = r * r, o2 = off * off, b2 = bottom * bottom, s = o2 + b2;
                float under = 0.5 * (1.0 - (s - r2) / sqrt(max((s + r2) * (s + r2) - 4.0 * r2 * o2, 1e-6)));
                if (off <= r || top <= bottom) return under;
                float cone = (asin(r / off) - acos(sqrt((o2 - r2) / (o2 + top * top))) * r / sqrt(r2 + top * top)) / PI;
                float past = (off - r) * (off - r);
                return under + cone * past / (past + b2 + 1e-6) * (1.0 - bottom / top);
            }

            float4 frag(V i) : SV_Target
            {
                float r = max(i.shape.x, 0.05), off = length(i.p), far = r * _ShadeCrown.y;
                float rise = dot(i.slope, i.p); // the snow uphill of the trunk stands nearer the crown
                float share = Tree(off, r, max(i.shape.y - rise, 0.0), max(i.shape.z - rise, 0.0));
                share *= i.shape.w * (1.0 - smoothstep(0.5 * far, far, off));
                return float4(0.0, sqrt(saturate(share)), 0.0, 1.0); // the root, so its faint end has fine steps in 8 bits
            }
            ENDHLSL
        }
    }
}
