// The board's spray (pass 0), falling snow (pass 1, TS world/Snow.ts), the Outrun puffs (pass 2, TS world/Puffs.ts) and the
// ridges' blown snow (pass 3) and low drifting snow (pass 4), drawn by SnowVfxPass as camera-facing quads after the
// atmosphere pass. The Outrun puffs are the size of TS's points (gl_PointSize, with its pixel clamps). Every
// particle moves analytically from the clock: the CPU only writes spawn records (spray) or nothing at all (snow).
// The spray is lit: its puffs carry the light they let through from six sides (tools/vfx/snow_puffs.py), so a flat sprite
// shades as a lump for any sun, and glows when the sun is behind it. The bursts are flat, as TS's are,
// and so are the flakes under a grey sky.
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
        float4 _SA_CamUp;     // xyz the camera's up
        float4 _SA_Motion;    // xyz the camera's velocity (m/s), w 1 or Reduce motion's 0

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

        // how fast something at q from the camera moving at v crosses the picture there (m/s), and which way; 0 under Reduce
        // motion. What comes straight on spreads from the middle, so it streaks away from it
        float Smear(float3 q, float3 v, float3 right, float3 up, out float2 along)
        {
            v = (v - _SA_Motion.xyz) * _SA_Motion.w;
            float2 seen = float2(dot(v, right), dot(v, up))
                - float2(dot(q, right), dot(q, up)) * dot(v, _SA_CamFwd.xyz) / max(dot(q, _SA_CamFwd.xyz), 0.1);
            float speed = length(seen);
            along = speed > 0.01 ? seen / speed : float2(1.0, 0.0);
            return speed;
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
            #include "SnowPuff.hlsl"

            struct Rec { float3 p0; float3 v0; float4 t; float seed; float3 snow; };
            StructuredBuffer<Rec> _SA_Spray;
            float4 _SA_Line;      // xyz a point on the line ahead of the rider, w how much to keep clear of it
            float4 _SA_Rider;     // xyz his chest, kept clear with it
            float4 _SA_Ring;      // x the ring's next slot, y its size, z 1: newest first (SprayEmitter.Slot)

            //                                clump, cloud, grains, chip
            static const float Drag[4]    = { 3.0,  1.8,  1.6,  0.7 };   // air drag (1/s)
            static const float Settle[4]  = { 3.5,  0.7,  3.2,  7.0 };   // settling speed (m/s): dust falls slowly
            static const float Grow[4]    = { 1.2,  1.55, 1.4,  0.0 };   // sizes it gains over its life
            static const float Opacity[4] = { 0.7,  0.85, 0.95, 1.0 };
            static const float FadeFrom[4] = { 0.5, 0.25, 0.55, 0.7 };   // share of its life
            #define SHUTTER 0.012         // s of motion a grain smears over
            #define LINE_KEEP 0.03        // what is left of the spray right on those lines: many layers of it add up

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

            // the sun on the snow seen behind a grain: sunlit snow lights the grains in front of it from all round, and one left in a
            // tree's thin shadow reads as pepper there
            float SunBehind(float3 p, Rec r)
            {
                float3 dir = normalize(p - _SA_CamPos.xyz);
                float over = p.y - r.p0.y - dot(r.snow.xy, p.xz - r.p0.xz), falls = dot(r.snow.xy, dir.xz) - dir.y;
                float far = clamp(over / max(falls, 1e-3), 0.0, 40.0), sun = 0.0;
                // the ground bends away from the plane of the snow it left, so nearer and farther along the sight line too
                for (float k = 0.4; k < 3.0; k *= 1.5)
                    sun = max(sun, MainLightRealtimeShadow(TransformWorldToShadowCoord(p + dir * far * k)));
                return r.snow.z * sun;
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
                    float speed = Smear(q, r.v0 * decay + wind * (1.0 - decay) - float3(0.0, vt * (1.0 - decay), 0.0),
                        right, up, along);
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

                o.uv = float4(TileUv(r.seed, c), c);
                o.kind = float3(kind, frac(r.seed * 91.0), u);
                o.sun = SunInSprite(q, right, up, along);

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
                float sun = MainLightRealtimeShadow(TransformWorldToShadowCoord(ws));
                if (kind == GRAINS || kind == CHIP) sun = max(sun, SunBehind(p, r));
                o.look = float4(a, lerp(1e3, height / soft, near), lerp(1.0, smoothstep(-0.4, 1.1, height) * 0.6 + 0.4, near), sun);
                o.sky = _SA_Sky.rgb * SkyTint(1.0) * lerp(SkyOver(p), 1.0, SKY_KEEP);
                o.pos = mul(_SA_VP, float4(ws, 1.0));
                return o;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Snowfall"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Flake
            #pragma target 4.5
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "SnowPuff.hlsl"
            #define SHUTTER 0.02          // s of motion a flake smears over: a camera's 1/50
            #define LONGEST 0.05          // the longest streak, a share of the picture's height: longer ones read as rain
            StructuredBuffer<float4> _SA_Flakes; // xyz start in the box (0..1), w the flake's variation
            float4 _SA_Drift;                    // xy how far the wind has carried them (m), z the side of their box (m)
            float4 _SA_Flake;                    // x the smallest (m), y the biggest over it, z the slowest fall (m/s), w the fastest over

            struct F2F
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float2 look : TEXCOORD1; // opacity, length in widths
                nointerpolation float3 light : TEXCOORD2;
            };

            // under a blue sky a flake is the snow's own white in the sun, blue in a shadow. Thin, so it glows with the sun
            // behind it, and as it tumbles it flashes: seldom and slowly, or a sky full of them shimmers
            float3 FlakeLight(float3 p, float4 s, float t)
            {
                if (_SA_Sun.w < 0.5) return _SA_Color.rgb;
                float glow = pow(saturate(dot(normalize(p - _SA_CamPos.xyz), _SA_SunDir.xyz)), 3.0);
                float flash = pow(saturate(sin(t * (2.0 + 3.0 * s.w) + s.y * 60.0)), 40.0) * _SA_Motion.w;
                float lit = 1.0 + 0.9 * glow + (1.0 + 2.0 * glow) * flash;
                // in a tree's shadow it still takes what the sunlit snow all round throws back, or it reads as pepper
                float sun = MainLightRealtimeShadow(TransformWorldToShadowCoord(p));
                return SNOW * (_SA_Sun.rgb * lerp(0.5, lit, sun) + _SA_Sky.rgb * SkyTint(1.0) * 1.1);
            }

            F2F Vert(uint id : SV_VertexID)
            {
                F2F o;
                float4 s = _SA_Flakes[id / 6];
                float t = _SA_CamPos.w, fall = _SA_Flake.z + s.w * _SA_Flake.w;
                float box = _SA_Drift.z;
                float3 p = s.xyz * box + float3(_SA_Drift.x, -fall * t, _SA_Drift.y);
                float2 rate = float2(0.8, 0.7) + s.w, turn = t * rate + float2(s.w * 40.0, s.x * 30.0);
                p.xz += float2(sin(turn.x), cos(turn.y)) * 0.6; // flutter
                float3 v = float3(_SA_Wind.x + cos(turn.x) * rate.x * 0.6, -fall, _SA_Wind.y - sin(turn.y) * rate.y * 0.6);
                // wrap into the cube centred on the camera
                float3 corner = _SA_CamPos.xyz - box * 0.5, q = p - corner;
                p = corner + q - box * floor(q / box);
                float d = dot(p - _SA_CamPos.xyz, _SA_CamFwd.xyz);
                if (d < 0.4) { o.pos = float4(2, 2, 2, 1); o.uv = o.look = 0; o.light = 0; return o; }

                float px = _SA_View.y * 0.5 * _SA_View.z / d;                          // pixels a metre
                float width = (_SA_Flake.x + s.w * s.w * _SA_Flake.y) * px;            // mostly small, a few big ones
                float size = clamp(width, 1.5, 14.0) / px;
                float3 up = _SA_CamUp.xyz, right = normalize(cross(up, _SA_CamFwd.xyz));
                float2 along;
                float reach = min(Smear(p - _SA_CamPos.xyz, v, right, up, along) * SHUTTER, LONGEST * _SA_View.y / px);
                float thin = max(size / (1.0 + 0.25 * reach / size), 1.5 / px);        // a long streak is a fine line
                float2 c = Corners[id % 6], span = c * float2(thin + reach, thin);
                float2 at = along * span.x + float2(-along.y, along.x) * span.y;
                o.pos = mul(_SA_VP, float4(p + right * at.x + up * at.y, 1.0));
                o.uv = c;
                // fade near the camera (no giant blobs) and at the box edge (no popping); a streak is the same snow spread thin
                float a = smoothstep(0.4, 2.0, d) * (1.0 - smoothstep(box * 0.35, box * 0.5, d));
                if (_SA_Sun.w > 0.5) a *= saturate(width / 1.5);                       // fine ones dim past a pixel, or they shimmer
                o.look = float2(a / (1.0 + 0.12 * reach / thin), 1.0 + reach / thin);
                o.light = FlakeLight(p, s, t);
                return o;
            }

            float4 Flake(F2F i) : SV_Target
            {
                // round at both ends however long it is, and fainter toward them
                float2 q = abs(i.uv) * float2(i.look.y, 1.0);
                float taper = 1.0 - 0.7 * smoothstep(1.0, 3.0, i.look.y) * smoothstep(0.1, 0.5, abs(i.uv.x));
                q.x = max(q.x - 0.5 * (i.look.y - 1.0), 0.0);
                float a = smoothstep(0.5, 0.05, length(q)) * taper * i.look.x;
                clip(a - 0.01);
                return float4(Display(i.light), a);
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

        // snow blowing off the ridges (Ridges.cs): a thin torn sheet that leaves the lip and hugs the lee. Each crest is RIBBONS
        // ribbons down the wind, turned to the eye about it, that stay where they are while the streaks run down them
        Pass
        {
            Name "Ridges"
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Sheet
            #pragma target 4.5
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "SnowPuff.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"

            #define RIBBONS 8
            #define STEPS 8
            #define HALF_CELL 10.0        // m of crest either way (RidgeSnow.Cell)
            struct Crest { float3 at; float power; float2 toLeft; float2 toRight; float lee; float seed; };
            StructuredBuffer<Crest> _SA_Crests;

            struct R2F
            {
                float4 pos : SV_POSITION;
                float4 flow : TEXCOORD0;                  // m down the ribbon, share of it, across it -1..1, its width (m)
                float2 self : TEXCOORD1;                  // its seed, 1 seen side on to 0 end on
                float3 look : TEXCOORD2;                  // opacity with its gust, the sun past what shades it, the glow with it behind
            };

            R2F Vert(uint id : SV_VertexID)
            {
                R2F o = (R2F)0;
                o.pos = float4(2, 2, 2, 1);
                uint vert = id % (STEPS * 6), n = id / (STEPS * 6), k = n % RIBBONS;
                Crest r = _SA_Crests[n / RIBBONS];
                float3 lip = float3(r.at.x, r.at.z, r.at.y) - float3(_TerrainPackOrigin.x, _TerrainPackOrigin.z, _TerrainPackOrigin.y);
                float3 off = lip - _SA_CamPos.xyz;
                if (length(off) > 520.0 || dot(off, _SA_CamFwd.xyz) < -70.0) return o;      // whole crests, never one corner
                float seed = frac(sin(k * 78.23 + r.seed * 311.7) * 43758.5), other = frac(seed * 57.0);
                float2 way = _SA_Ridge.xy / max(length(_SA_Ridge.xy), 1e-3), left = float2(-way.y, way.x), c = Corners[vert % 6];
                float share = (vert / 6 + c.x + 0.5) / STEPS, reach = lerp(22.0, 55.0, seed), gone = reach * share;
                float aside = ((k + other) / RIBBONS * 2.0 - 1.0) * 1.15;
                float2 crest = (aside > 0.0 ? r.toLeft : r.toRight) * abs(aside);
                float wide = lerp(1.8, 7.0, share) * (0.7 + 0.6 * other);
                float3 p = lip;
                p.xz += left * aside * HALF_CELL + way * (crest.x + gone);
                // off the lip level, then down with the lee it hugs, not as steep
                p.y += crest.y + 0.2 * wide - min(r.lee, 0.7) * gone * 0.6 * share * (2.0 - share);

                Turned eye = TurnToEye(p, way);
                float dist = eye.dist, square = eye.square;         // 0 looking straight along it
                float a = 0.85 * r.power * _SA_Ridge.z * smoothstep(0.1, 0.45, square);
                a *= smoothstep(15.0, 45.0, dist) * (1.0 - smoothstep(330.0, 450.0, dist)) * exp(-_SA_Ridge.w * dist);
                // it comes in gusts
                a *= 0.15 + 0.85 * Gusting(r.at.xy + left * aside * HALF_CELL + way * gone, _SA_Blown.xy);
                float open = smoothstep(0.3, 0.9, square);
                wide *= lerp(2.6, 1.0, open);                        // end on they overlap into one veil
                p += eye.across * c.y * wide;
                o.pos = mul(_SA_VP, float4(p, 1.0));
                o.flow = float4(gone, share, c.y * 2.0, wide);
                o.self = float2(seed, open);
                o.look = float3(a, MainLightRealtimeShadow(TransformWorldToShadowCoord(p)) * MountainSun(lip), eye.glow);
                return o;
            }

            float4 Sheet(R2F i) : SV_Target
            {
                float run = i.flow.x - _SA_Blown.z, across = i.flow.z * i.flow.w, share = i.flow.y;
                float edge = saturate(1.0 - i.flow.z * i.flow.z);   // no rim of its own; past 1 at an MSAA edge
                float a = i.look.x * edge * edge * smoothstep(0.0, 0.04, share) * exp(-2.4 * share) * pow(1.0 - share * share, 2.0);
                clip(a - 0.003);
                float2 own = i.self.x * float2(97.0, 61.0);
                float streak = 0.62 * Streak(float2(run / 8.0, across / 0.9) + own) + 0.38 * Streak(float2(run / 2.6, across / 0.35) - own);
                // a veil at the lip, torn to streaks as it goes; end on the streaks lie behind one another and close up again
                float torn = lerp(smoothstep(0.2, 0.75, streak), smoothstep(0.35, 0.8, streak), saturate(share * 2.0));
                a *= lerp(0.3 + 0.2 * torn, torn, i.self.y);
                clip(a - 0.003);                                    // the gaps cost no blending
                // against the sky, thin snow takes the blue all round it, which the warm sun drowns in thick
                return Veil(LiftedSnow(i.look.y, i.look.z), a, float3(0.86, 0.96, 1.08));
            }
            ENDHLSL
        }

        // loose snow a gust drags over open ground (LowSnow.cs, which holds how strong and how high it is): each wisp is STRANDS
        // narrow ribbons down the wind, just over the drawn snow and winding a little, that stay where they are while the
        // streaks run down them. Turned to the eye they lie flat from above and stand up from the side. Each throws a soft shadow
        // on the snow down the sun from it: white on white, that is most of what the eye finds
        Pass
        {
            Name "Low"
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Drift
            #pragma target 4.5
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "SnowPuff.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"

            #define STRANDS 6             // Ridges.LowVertices: three shadows, then what throws them
            #define STEPS 5               // LowSnow.Steps
            #define APART 1.6             // m from one strand to the next
            #define SHADOW 0.45           // the most of the sun a strand keeps off the snow
            #define SHADOW_LIFT 0.03      // m a shadow lies over the snow
            struct Wisp { float3 at; float power; float up[STEPS + 1]; float tilt; float seed; };
            StructuredBuffer<Wisp> _SA_Wisps;
            float4 _SA_Low;               // x opacity, y the most its middle is over the snow (m), z the widest (m), w how far it winds (m)
            float4 _SA_LowReach;          // m from the camera: x, y it comes in over; z, w it goes out over
            float4 _SA_LowPace;           // x its share of the wind, y a wisp's length (m)

            struct L2F
            {
                float4 pos : SV_POSITION;
                float4 flow : TEXCOORD0;                  // m down the strand, share of it, across it -1..1, its width (m)
                float4 look : TEXCOORD1;                  // opacity, m over the snow, the sun past what shades it, the glow
                float3 self : TEXCOORD2;                  // its seed, 1 near to 0 far, 1 for a shadow
            };

            L2F Vert(uint id : SV_VertexID)
            {
                L2F o = (L2F)0;
                o.pos = float4(2, 2, 2, 1);
                uint vert = id % (STEPS * 6), n = id / (STEPS * 6), k = n % STRANDS % 3;
                bool shadow = n % STRANDS < 3;
                Wisp r = _SA_Wisps[n / STRANDS];
                float3 at = float3(r.at.x, r.at.z, r.at.y) - float3(_TerrainPackOrigin.x, _TerrainPackOrigin.z, _TerrainPackOrigin.y);
                float3 off = at - _SA_CamPos.xyz;
                if (length(off) > _SA_LowReach.w + _SA_LowPace.y || dot(off, _SA_CamFwd.xyz) < -_SA_LowPace.y) return o;   // whole wisps
                float seed = frac(sin(k * 78.23 + r.seed * 311.7) * 43758.5), other = frac(seed * 57.0), third = frac(seed * 131.0);
                float2 way = _SA_Ridge.xy / max(length(_SA_Ridge.xy), 1e-3), left = float2(-way.y, way.x), c = Corners[vert % 6];
                float node = vert / 6 + c.x + 0.5, share = node / STEPS, gone = _SA_LowPace.y * share, blown = _SA_Blown.z * _SA_LowPace.x;
                float winds = vnoise(float3((gone - blown) / 4.0, seed * 60.0, 0.5)) * 2.0 - 1.0;
                float aside = (k + other - 1.5) * APART + winds * _SA_Low.w;
                float2 along = way * (gone - 0.5 * _SA_LowPace.y);
                float over = _SA_Low.y * lerp(0.3, 1.0, third), wide = _SA_Low.z * lerp(0.4, 1.0, other);
                float3 p = at;
                p.xz += along + left * aside;
                p.y += r.up[(uint)(node + 0.5)] + r.tilt * aside + over;
                if (shadow)
                {
                    // where the sun lays it on the snow, and softer than what throws it
                    float2 down = _SA_SunDir.xz * over / max(_SA_SunDir.y, 0.2);
                    p.xz -= down;
                    p.y += SHADOW_LIFT - over - r.tilt * dot(down, left);
                    wide *= 1.4;
                }
                Turned eye = TurnToEye(p, way);
                if (shadow) eye.across = float3(left.x, r.tilt, left.y);
                float a = _SA_Low.x * r.power * _SA_Ridge.z * smoothstep(0.02, 0.12, eye.square) * exp(-_SA_Ridge.w * eye.dist);
                a *= smoothstep(_SA_LowReach.x, _SA_LowReach.y, eye.dist) * (1.0 - smoothstep(_SA_LowReach.z, _SA_LowReach.w, eye.dist));
                a *= Gusting(r.at.xy + along + left * aside, _SA_Blown.xy * _SA_LowPace.x);
                float3 side = eye.across * c.y * wide;
                p += side;
                p = lerp(p, _SA_CamPos.xyz, 0.015);                 // its depth only: the drawn snow bulges between the steps
                o.pos = mul(_SA_VP, float4(p, 1.0));
                o.flow = float4(gone, share, c.y * 2.0, wide);
                o.look = float4(a, shadow ? 1.0 : over + side.y - r.tilt * dot(side.xz, left),
                    MainLightRealtimeShadow(TransformWorldToShadowCoord(p)) * MountainSun(at), eye.glow);
                o.self = float3(seed, 1.0 - smoothstep(20.0, 50.0, eye.dist), shadow);
                return o;
            }

            float4 Drift(L2F i) : SV_Target
            {
                float edge = saturate(1.0 - i.flow.z * i.flow.z);   // no rim of its own; past 1 at an MSAA edge
                float a = i.look.x * edge * edge * sin(PI * saturate(i.flow.y)) * smoothstep(0.0, 0.05, i.look.y);
                clip(a - 0.003);
                float run = i.flow.x - _SA_Blown.z * _SA_LowPace.x, across = i.flow.z * i.flow.w;
                float2 own = i.self.x * float2(97.0, 61.0);
                float streak = 0.6 * Streak(float2(run / 2.4, across / 0.2) + own) + 0.4 * Streak(float2(run / 0.8, across / 0.09) - own);
                a *= lerp(0.45, smoothstep(0.35, 0.65, streak), i.self.y);     // far off the streaks are finer than a pixel: their mean
                clip(a - 0.003);
                // a shadow takes the sun off the snow there and leaves the sky's light
                UNITY_BRANCH if (i.self.z > 0.5)
                {
                    a *= SHADOW * i.look.z;
                    return float4(Display(SNOW * _SA_Sky.rgb * SkyTint(1.0)) * a, a);
                }
                return Veil(LiftedSnow(i.look.z, i.look.w), a, 1.0);
            }
            ENDHLSL
        }
    }
}
