// U-50: the board's spray (pass 0, TS world/Spray.ts), falling snow (pass 1, TS world/Snow.ts) and the Outrun puffs
// (pass 2, TS world/Puffs.ts), drawn by SnowVfxPass
// as camera-facing quads the size of TS's points (gl_PointSize, with its pixel clamps), after the atmosphere pass. Every
// particle moves analytically from the clock: the CPU only writes spawn records (spray) or nothing at all (snow).
// TS's particles are unlit and unfogged and tone mapped by three.js (ACES filmic at the exposure, then sRGB), so this does
// that too and writes the display value back as linear, as SkyAtmosphere.shader does. No depth write (they are soft
// transparents, and nothing should see them in the depth or normals textures).
Shader "Hidden/SnowboardAnywhere/SnowParticles"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        ZWrite Off ZTest LEqual Cull Off Blend SrcAlpha OneMinusSrcAlpha

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        float4x4 _SA_VP;      // GPU view projection of the camera
        float4 _SA_CamPos;    // xyz camera, w the clock (s)
        float4 _SA_CamFwd;    // xyz camera forward
        float4 _SA_View;      // x, y target size (px), z projection[1][1]
        float4 _SA_Color;     // rgb the particles' light (linear, TS units), w the exposure
        float4 _SA_Wind;      // xy wind (Unity x, z; m/s)

        struct V2F { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float alpha : TEXCOORD1; float kind : TEXCOORD2; };

        // TS three.js ACESFilmicToneMapping (SkyAtmosphere.shader AtmoDisplay without its sRGB encode)
        float3 Rrt(float3 v) { return (v * (v + 0.0245786) - 0.000090537) / (v * (0.983729 * v + 0.432951) + 0.238081); }
        float3 Display(float3 c)
        {
            c *= _SA_Color.w / 0.6;
            float3 a = Rrt(float3(dot(float3(0.59719, 0.35458, 0.04823), c), dot(float3(0.07600, 0.90834, 0.01566), c), dot(float3(0.02840, 0.13383, 0.83777), c)));
            float3 o = float3(dot(float3(1.60475, -0.53108, -0.07367), a), dot(float3(-0.10208, 1.10813, -0.00605), a), dot(float3(-0.00327, -0.07276, 1.07602), a));
            return saturate(o); // three.js then encodes sRGB; URP's final write does the same to this linear value
        }

        static const float2 Corners[6] = { float2(-0.5, -0.5), float2(0.5, -0.5), float2(0.5, 0.5), float2(-0.5, -0.5), float2(0.5, 0.5), float2(-0.5, 0.5) };

        // a quad of px pixels across around world point p (TS gl_PointSize)
        V2F Quad(float3 p, float px, uint corner)
        {
            V2F o;
            float2 c = Corners[corner];
            o.pos = mul(_SA_VP, float4(p, 1.0));
            o.pos.xy += c * px * 2.0 / _SA_View.xy * o.pos.w;
            o.uv = c;
            o.alpha = 0; o.kind = 0;
            return o;
        }

        V2F Hidden() { V2F o = (V2F)0; o.pos = float4(2, 2, 2, 1); return o; }
        ENDHLSL

        Pass
        {
            Name "Spray"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            struct Rec { float3 p0; float3 v0; float4 t; float seed; };
            StructuredBuffer<Rec> _SA_Spray;

            V2F Vert(uint id : SV_VertexID)
            {
                Rec r = _SA_Spray[id / 6];
                float t = _SA_CamPos.w - r.t.x, life = r.t.y;
                if (life <= 0.0 || t < 0.0 || t > life) return Hidden();
                float kind = r.t.w, u = t / life;
                float k = lerp(3.0, 1.8, kind);     // air drag (1/s)
                float vt = lerp(3.5, 0.7, kind);    // settling speed (m/s): snow dust falls slowly
                float e = (1.0 - exp(-k * t)) / k;
                float3 p = r.p0 + r.v0 * e - float3(0.0, vt * (t - e), 0.0) + float3(_SA_Wind.x, 0.0, _SA_Wind.y) * (t - e) * kind;
                // a cloud billows and drifts a little on its own
                p.xz += kind * 0.25 * t * float2(sin(r.seed * 6.28 + t * 1.3), cos(r.seed * 9.4 + t * 1.1));
                float d = max(0.1, dot(p - _SA_CamPos.xyz, _SA_CamFwd.xyz));
                float size = r.t.z * (1.0 + lerp(1.2, 2.5, kind) * u); // grows over its life, a cloud most
                V2F o = Quad(p, clamp(size * _SA_View.y * 0.5 * _SA_View.z / d, 1.0, 256.0), id % 6);
                // fade in fast, out over the second half; a cloud thins as it grows; no giant blobs across the lens
                o.alpha = smoothstep(0.0, 0.06, u) * (1.0 - smoothstep(lerp(0.5, 0.3, kind), 1.0, u)) * lerp(0.7, 0.35, kind) / (1.0 + 2.0 * kind * u);
                o.alpha *= smoothstep(0.3, 1.5, d);
                o.kind = kind;
                return o;
            }

            float4 Frag(V2F i) : SV_Target
            {
                float a = smoothstep(0.5, lerp(0.15, 0.04, i.kind), length(i.uv)) * i.alpha;
                clip(a - 0.01);
                return float4(Display(_SA_Color.rgb), a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Snowfall"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #define BOX 60.0
            StructuredBuffer<float4> _SA_Flakes; // xyz start in the box (0..1), w the flake's variation

            V2F Vert(uint id : SV_VertexID)
            {
                float4 s = _SA_Flakes[id / 6];
                float t = _SA_CamPos.w;
                float fall = 1.1 + s.w * 0.9; // m/s
                float3 p = s.xyz * BOX + float3(_SA_Wind.x, -fall, _SA_Wind.y) * t;
                p.x += sin(t * (0.8 + s.w) + s.w * 40.0) * 0.6; // flutter
                p.z += cos(t * (0.7 + s.w) + s.x * 30.0) * 0.6;
                // wrap into the cube centred on the camera
                float3 corner = _SA_CamPos.xyz - BOX * 0.5, q = p - corner;
                p = corner + q - BOX * floor(q / BOX);
                float d = dot(p - _SA_CamPos.xyz, _SA_CamFwd.xyz);
                float scale = _SA_View.y * 0.5 * _SA_View.z;
                V2F o = Quad(p, clamp((0.07 + s.w * 0.05) * scale / max(d, 0.1), 1.5, 16.0), id % 6);
                // fade near the camera (no giant blobs) and at the box edge (no popping)
                o.alpha = smoothstep(0.4, 2.0, d) * (1.0 - smoothstep(BOX * 0.35, BOX * 0.5, d));
                return o;
            }

            float4 Frag(V2F i) : SV_Target
            {
                float a = smoothstep(0.5, 0.15, length(i.uv)) * i.alpha * 0.9;
                clip(a - 0.01);
                return float4(Display(_SA_Color.rgb), a);
            }
            ENDHLSL
        }

        // the Outrun bursts (TS world/Puffs.ts PointsMaterial): coloured, drag per burst against a 3 m/s^2 fall, a fixed
        // 0.45 size attenuated as three.js does (no projection term, so TS's pixels at any fov), no fade: gone at the end
        // of its life. The closed form of TS's per-frame step is PuffRing.At.
        Pass
        {
            Name "Puffs"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            struct Puff { float3 p0; float3 v0; float3 color; float born; float life; float drag; };
            StructuredBuffer<Puff> _SA_Puffs;

            struct P2F { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 color : TEXCOORD1; };

            P2F Vert(uint id : SV_VertexID)
            {
                P2F o = (P2F)0;
                Puff r = _SA_Puffs[id / 6];
                float t = _SA_CamPos.w - r.born;
                if (t < 0.0 || t >= r.life) { o.pos = float4(2, 2, 2, 1); return o; }
                float k = max(r.drag, 1e-3), e = (1.0 - exp(-k * t)) / k;
                float3 p = r.p0 + r.v0 * e - float3(0.0, 3.0 / k * (t - e), 0.0);
                float d = max(0.1, dot(p - _SA_CamPos.xyz, _SA_CamFwd.xyz));
                V2F q = Quad(p, clamp(0.45 * _SA_View.y * 0.5 / d, 1.0, 256.0), id % 6);
                o.pos = q.pos; o.uv = q.uv; o.color = r.color;
                return o;
            }

            float4 Frag(P2F i) : SV_Target
            {
                // TS's soft canvas texture: opaque at the middle, 0.7 halfway out, clear at the edge; opacity 0.9, alpha test 0.05
                float r = length(i.uv) * 2.0;
                float a = (r < 0.5 ? lerp(1.0, 0.7, r * 2.0) : lerp(0.7, 0.0, saturate(r * 2.0 - 1.0))) * 0.9;
                clip(a - 0.05);
                return float4(Display(_SA_Color.rgb * i.color), a);
            }
            ENDHLSL
        }
    }
}
