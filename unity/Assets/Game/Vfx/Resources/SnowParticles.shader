// The board's spray (pass 0), falling snow (pass 1, TS world/Snow.ts) and the Outrun puffs
// (pass 2, TS world/Puffs.ts), drawn by SnowVfxPass as camera-facing quads the size of TS's points (gl_PointSize, with its pixel clamps), after the atmosphere pass. Every
// particle moves analytically from the clock: the CPU only writes spawn records (spray) or nothing at all (snow).
// The spray is lit: its puffs carry the light they let through from six sides (tools/vfx/snow_puffs.py), so a flat sprite
// shades as a lump for any sun, and glows when the sun is behind it. The flakes and the bursts are flat, as TS's are.
// TS's particles are unfogged and tone mapped by three.js (ACES filmic at the exposure, then sRGB), so this does
// that too and writes the display value back as linear, as SkyAtmosphere.shader does. No depth write (they are soft
// transparents, and nothing should see them in the depth or normals textures).
Shader "Hidden/SnowboardAnywhere/SnowParticles"
{
    Properties
    {
        [NoScaleOffset] _SA_PuffsA("Puffs: light from the right, left and above; opacity", 2D) = "black" {}
        [NoScaleOffset] _SA_PuffsB("Puffs: light from below, before and behind; the grains", 2D) = "black" {}
    }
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
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Terrain/Shaders/TerrainNoise.hlsl"
            #include "../../Terrain/Shaders/TerrainSnow.hlsl"

            struct Rec { float3 p0; float3 v0; float4 t; float seed; float3 snow; };
            StructuredBuffer<Rec> _SA_Spray;
            TEXTURE2D(_SA_PuffsA); SAMPLER(sampler_SA_PuffsA);
            TEXTURE2D(_SA_PuffsB);
            float4 _TerrainPackOrigin; // xy pack metres of Unity's x and z 0
            float4 _SA_CamUp;     // xyz the camera's up
            float4 _SA_Sun;       // rgb the sun's light, over pi as URP's main light is
            float4 _SA_SunDir;    // xyz toward the sun
            float4 _SA_Sky;       // rgb the sky's light, over pi
            float4 _SA_Line;      // xyz a point on the line ahead of the rider, w how much to keep clear of it
            float4 _SA_Rider;     // xyz his chest, kept clear with it
            float4 _SA_Ring;      // x the ring's next slot, y its size, z 1: newest first (SprayEmitter.Slot)
            float4 _SA_Motion;    // xyz the camera's velocity (m/s), w 1 or Reduce motion's 0

            #define CLUMP 0
            #define CLOUD 1
            #define GRAINS 2
            #define CHIP 3
            //                                clump, cloud, grains, chip
            static const float Drag[4]    = { 3.0,  1.8,  1.6,  0.7 };   // air drag (1/s)
            static const float Settle[4]  = { 3.5,  0.7,  3.2,  7.0 };   // settling speed (m/s): dust falls slowly
            static const float Grow[4]    = { 1.2,  1.55, 1.4,  0.0 };   // sizes it gains over its life
            static const float Opacity[4] = { 0.7,  0.85, 0.95, 1.0 };
            static const float FadeFrom[4] = { 0.5, 0.25, 0.55, 0.7 };   // share of its life
            #define SCATTERED 0.45        // sun that reaches a puff through the rest of the wall, a share of the sun
            #define SKY_KEEP 0.55         // of the sky the snow under it misses, what the air just over it has back
            #define SHUTTER 0.012         // s of motion a grain smears over
            #define LINE_KEEP 0.03        // what is left of the spray right on those lines: many layers of it add up

            struct S2F
            {
                float4 pos : SV_POSITION;
                float4 uv : TEXCOORD0;                     // xy within its tile, zw the quad's own -0.5..0.5
                nointerpolation float4 sun : TEXCOORD1;    // xyz toward the sun in the sprite's frame, w its glow
                nointerpolation float3 kind : TEXCOORD2;   // kind, tile, age as a share of its life
                float4 look : TEXCOORD3;                   // opacity, height over the snow (in soft edges), light left so far
                                                           // down the wall, the sun past what shades it
                nointerpolation float3 sky : TEXCOORD4;
            };

            uint Slot(uint i)
            {
                uint head = (uint)_SA_Ring.x, n = (uint)_SA_Ring.y;
                return _SA_Ring.z > 0.5 ? (head + 2 * n - 1 - i) % n : (head + i) % n;
            }

            // 1 clear of the sight line from the eye to a point, LINE_KEEP on it, nearer than the point
            float Sight(float3 at, float3 p, float size)
            {
                float3 to = at - _SA_CamPos.xyz, q = p - _SA_CamPos.xyz;
                float far = length(to);
                float3 dir = to / max(far, 1e-3);
                float along = dot(q, dir), aside = length(q - dir * along), clearR = 0.25 + 0.07 * max(along, 0.0);
                float on = (1.0 - smoothstep(clearR, clearR + size, aside)) * (1.0 - smoothstep(far - 0.8, far, along));
                return 1.0 - (1.0 - LINE_KEEP) * on * _SA_Line.w;
            }

            // the open sky over p, as the snow under it has it (TerrainSnow.hlsl skyVisibility, near)
            float SkyOver(float3 p)
            {
                float2 uv = (p.xz + _TerrainPackOrigin.xy - _TerrainAoRect.xy) / (_TerrainAoRect.zw - _TerrainAoRect.xy);
                float ao = SAMPLE_TEXTURE2D_LOD(_TerrainAo, sampler_TerrainAo, uv, 0).r;
                return all(uv == saturate(uv)) ? pow(max(ao, 1e-4), AO_POW) : 1.0;
            }

            S2F Vert(uint id : SV_VertexID)
            {
                S2F o = (S2F)0;
                o.pos = float4(2, 2, 2, 1);
                Rec r = _SA_Spray[Slot(id / 6)];
                float t = _SA_CamPos.w - r.t.x, life = r.t.y;
                if (life <= 0.0 || t < 0.0 || t > life) return o;
                uint kind = (uint)(r.t.w + 0.5);
                float u = t / life, k = Drag[kind], vt = Settle[kind];
                float decay = exp(-k * t), e = (1.0 - decay) / k;
                float drift = kind == CLOUD ? 1.0 : 0.0;
                float3 wind = float3(_SA_Wind.x, 0.0, _SA_Wind.y) * (kind == CHIP ? 0.0 : lerp(0.4, 1.0, drift));
                float3 p = r.p0 + r.v0 * e - float3(0.0, vt * (t - e), 0.0) + wind * (t - e);
                // a cloud billows and drifts a little on its own
                p.xz += drift * 0.25 * t * float2(sin(r.seed * 6.28 + t * 1.3), cos(r.seed * 9.4 + t * 1.1));
                float3 q = p - _SA_CamPos.xyz;
                float d = dot(q, _SA_CamFwd.xyz);
                if (d < 0.1) return o;
                // it opens fast off the edge, then slowly
                float grown = 1.0 + Grow[kind] * sqrt(u), size = r.t.z * grown;
                float px = _SA_View.y * 0.5 * _SA_View.z / d;         // pixels a metre
                float small = saturate(size * px / 1.5);              // under 1.5 pixels it dims instead of shrinking
                size = max(size, 1.5 / px);

                float3 up = _SA_CamUp.xyz, right = normalize(cross(up, _SA_CamFwd.xyz));
                float2 along; float reach = 0.0;
                if (kind == GRAINS || kind == CHIP)
                {
                    // smeared along its motion across the eye while the shutter is open
                    float3 v = (r.v0 * decay + wind * (1.0 - decay) - float3(0.0, vt * (1.0 - decay), 0.0) - _SA_Motion.xyz) * _SA_Motion.w;
                    float2 seen = float2(dot(v, right), dot(v, up));
                    float speed = length(seen);
                    along = speed > 0.01 ? seen / speed : float2(1.0, 0.0);
                    reach = min(speed * SHUTTER, kind == CHIP ? 6.0 * size : 0.8 * size);
                }
                else
                {
                    float turn = r.seed * 6.2832 + (r.seed - 0.5) * 1.2 * t;
                    along = float2(cos(turn), sin(turn));
                }
                float2 c = Corners[id % 6], span = c * float2(size + reach, size);
                float2 at = along * span.x + float2(-along.y, along.x) * span.y;
                float3 ws = p + right * at.x + up * at.y;

                uint tile = (uint)(frac(r.seed * 37.0) * 16.0);
                float2 cell = float2(tile % 4, tile / 4);
                o.uv = float4((cell + float2(c.x + 0.5, 0.5 - c.y)) * 0.25, c);
                o.kind = float3(kind, frac(r.seed * 91.0), u);

                float3 s = _SA_SunDir.xyz;
                float2 flat = float2(dot(s, right), dot(s, up));
                float glow = pow(saturate(dot(normalize(q), s)), 3.0);  // snow dust scatters most of the light forward
                o.sun = float4(dot(flat, along), dot(flat, float2(-along.y, along.x)), -dot(s, _SA_CamFwd.xyz), glow);

                // fade in fast, out late; a cloud thins as it opens; no blobs across the lens
                float a = smoothstep(0.0, 0.05, u) * (1.0 - smoothstep(FadeFrom[kind], 1.0, u)) * Opacity[kind] * small;
                a /= (kind == CLOUD ? pow(grown, 0.9) : 1.0) + 0.5 * reach / size;   // the same snow over more air
                a *= smoothstep(0.5, kind == CHIP ? 1.2 : 3.2, d);
                a *= min(Sight(_SA_Line.xyz, p, size), Sight(_SA_Rider.xyz, p, size));
                if (a < 0.02) return o;
                // the snow it left as a plane, near where it left it: past that the ground may bend away from the plane
                float2 gone = ws.xz - r.p0.xz;
                float height = ws.y - (r.p0.y - 0.05) - dot(r.snow.xy, gone);
                float near = r.snow.z * (1.0 - smoothstep(1.5, 3.5, length(p.xz - r.p0.xz)));
                float soft = kind == CLOUD ? 0.35 * size : 0.03;
                o.look = float4(a, lerp(1e3, height / soft, near), lerp(1.0, smoothstep(-0.4, 1.1, height) * 0.6 + 0.4, near),
                    MainLightRealtimeShadow(TransformWorldToShadowCoord(ws)));
                o.sky = _SA_Sky.rgb * SHADE_TINT * lerp(SkyOver(p), 1.0, SKY_KEEP);
                o.pos = mul(_SA_VP, float4(ws, 1.0));
                return o;
            }

            float4 Frag(S2F i) : SV_Target
            {
                uint kind = (uint)i.kind.x;
                float4 A = SAMPLE_TEXTURE2D(_SA_PuffsA, sampler_SA_PuffsA, i.uv.xy);
                float4 B = SAMPLE_TEXTURE2D(_SA_PuffsB, sampler_SA_PuffsA, i.uv.xy);
                float3 s = i.sun.xyz, w = s * s;
                float glow = i.sun.w, a, lit, sky;
                if (kind == CLOUD || kind == CLUMP)
                {
                    // an old puff is haze: no edge of its own
                    float2 q = i.uv.zw * 2.0;
                    a = lerp(A.a, saturate(1.0 - dot(q, q)) * (0.25 + 0.75 * A.a), saturate(i.kind.z * 2.0));
                    // six-way lighting: how much of the sun gets through from the sides it stands on
                    lit = w.x * (s.x > 0.0 ? A.r : A.g) + w.y * (s.y > 0.0 ? A.b : B.r) + w.z * (s.z > 0.0 ? B.g : B.b);
                    // thin snow lets a sun behind it through and glows; thick snow keeps it
                    lit = lit * (1.1 + 2.2 * glow * (1.0 - 0.8 * A.a)) * i.look.z;
                    sky = 0.95 + 0.4 * A.b;
                }
                else if (kind == GRAINS)
                {
                    a = B.a;
                    lit = 0.7 + 0.9 * glow;
                    sky = 1.0;
                }
                else
                {
                    // a chip: a sliver with two faces, one of which catches the sun now and then as it tumbles
                    float2 q = i.uv.zw * 2.0;
                    a = saturate(min(1.0 - abs(q.x) - 0.5 * q.y, q.y + 0.5 + 0.7 * (i.kind.y - 0.5) * q.x) * 4.0);
                    float turn = sin(_SA_CamPos.w * (9.0 + 14.0 * i.kind.y) + i.kind.y * 40.0);
                    lit = (q.x + q.y * 0.5 > 0.2 * turn ? 0.7 : 0.15) + 6.0 * pow(saturate(turn), 24.0) + 1.5 * glow;
                    sky = 0.6;     // ice is darker than the snow behind it, until it flashes
                }
                a *= i.look.x * smoothstep(0.0, 1.0, i.look.y);
                clip(a - 0.004);
                // the terrain's snow in the terrain's light: its albedo, its blue where the sun has come through snow, its tint in shade
                float3 sun = _SA_Sun.rgb * (lit + SCATTERED * i.look.z * SSS);
                float3 c = SNOW * (sun * i.look.w + i.sky * sky * (0.5 + 0.5 * i.look.z));
                return float4(Display(c), a);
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
