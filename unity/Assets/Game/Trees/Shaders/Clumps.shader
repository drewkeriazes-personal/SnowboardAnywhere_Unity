// U-46: the far forest as clump impostors (TS world/trees/clumps.ts ClumpCanopy's material, FEAT-292). One camera-facing
// card per 64 m cell of forest in the clump band: it blends the two baked tiles either side of the view's elevation over the
// local slope, shears with the slope across the view, writes each texel's depth (only away from the camera where the
// platform has conservative depth, so a card behind a ridge still fails the early test) and stretches up far off as the
// impostors grow. Its trees thin one by one against the crown cover where each crown stands (CoverShare.hlsl), so runs,
// glades and stand edges cut through. Minified, a pixel belongs to one crown (the crown dither). Lit like the far trees:
// URP's main light and SH ambient. The TS shader's three.js frame becomes Unity's (z north): R = up x V, U = V x R.
Shader "Game/Trees/Clumps"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest+10" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "TreeKit.hlsl"
        #include "CoverShare.hlsl"
        #include "ForestBare.hlsl"
        #if defined(SHADER_API_D3D11) || defined(SHADER_API_VULKAN)
            #define CLUMP_CONSERVATIVE 1
            #if UNITY_REVERSED_Z
                #define CLUMP_DEPTH SV_DepthLessEqual
            #else
                #define CLUMP_DEPTH SV_DepthGreaterEqual
            #endif
        #else
            #define CLUMP_DEPTH SV_Depth
        #endif

        // per clump: Unity position, class row + height draw, slope (pack dz/dx, dz/dy), flip, tint
        struct ClumpGpu { float4 pos; float4 misc; };
        StructuredBuffer<ClumpGpu> _Clumps;
        TEXTURE2D(_ClumpAlbedo); SAMPLER(sampler_ClumpAlbedo);
        TEXTURE2D(_ClumpNormal); SAMPLER(sampler_ClumpNormal);
        TEXTURE2D(_ClumpSnow); SAMPLER(sampler_ClumpSnow);
        float4 _ClumpBand; // fade-in start, end, fade-out start, end (m)
        float _ClumpEls[5];
        float4 _ClumpFrames[5]; // xy the tile's vertical frame (m)
        float _ClumpShares[4];
        float _ClumpW, _ClumpDMax; // card width, the depth range the normal atlas holds (m)

        #define COLS 5
        #define ROWS 8
        #define TILE 192.0
        #define SEEDS 2
        #define W _ClumpW
        #define DMAX _ClumpDMax
        static const float HS_MIN = 0.75, HS_MAX = 1.25, STRETCH = 2.0, STRETCH_OVER = 3000.0;
        static const float FAR_GAIN = 2.1, SNOW_K = 0.9, THIN_FULL = 0.6, SPEC_K = 0.25 * 3.14159265;
        static const float CROWN_W = 5.0, CROWN_H = 16.0, CELL_PX = 2.4, TAPER = 0.8, GAP_TONE = 0.6, TONE_VAR = 0.35, SNOW_VAR = 1.0, SNOW_PEAK = 0.6;

        #ifdef CLUMP_CONSERVATIVE
            #define CLUMP_POS noperspective centroid float4 // D3D: conservative depth needs a centroid position
        #else
            #define CLUMP_POS float4
        #endif
        struct Varyings
        {
            CLUMP_POS positionCS : SV_POSITION;
            float2 card : TEXCOORD0;
            float4 tile : TEXCOORD1;   // i, t, row, hs
            float3 r : TEXCOORD2;
            float3 b : TEXCOORD3;
            float3 world : TEXCOORD4;
            float4 misc : TEXCOORD5;   // share, tint, flip, seed
            float4 lod : TEXCOORD6;    // vis, isIn, fog, -
            float2 snow : TEXCOORD7;   // load, ghost
        };

        Varyings Vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
        {
            ClumpGpu g = _Clumps[iid];
            float3 C = g.pos.xyz;
            const float2 quad[6] = { float2(0, 0), float2(1, 1), float2(1, 0), float2(0, 0), float2(0, 1), float2(1, 1) };
            float2 q = quad[vid];
            Varyings o;
            float d = distance(C, _TreeLodCam), isIn;
            o.lod.x = TreeLodVis(_ClumpBand, d, isIn);
            o.lod.y = isIn;
            o.snow = TreeSnowLoad(C);
            float3 toC = C - _WorldSpaceCameraPos;
            float3 V = normalize(toC);
            float3 n = normalize(float3(-g.misc.x, 1.0, -g.misc.y));
            float el = asin(saturate(dot(-V, n)));
            int i = 0;
            [unroll] for (int k = 1; k < COLS - 1; k++) if (el >= _ClumpEls[k]) i = k;
            float t = saturate((el - _ClumpEls[i]) / (_ClumpEls[i + 1] - _ClumpEls[i]));
            float3 Vh = float3(V.x, 0.0, V.z);
            Vh = length(Vh) > 1e-4 ? normalize(Vh) : float3(0.0, 0.0, 1.0);
            float3 R = normalize(cross(float3(0, 1, 0), Vh));
            float3 U = cross(V, R);
            float sR = dot(float3(g.misc.x, 0.0, g.misc.y), R);
            float2 fA = _ClumpFrames[i].xy, fB = _ClumpFrames[i + 1].xy;
            float vlo = min(fA.x, fB.x), vhi = max(fA.y, fB.y);
            float row = floor(g.pos.w);
            float hs = (HS_MIN + frac(g.pos.w) / 0.98 * (HS_MAX - HS_MIN)) * (1.0 + (STRETCH - 1.0) * smoothstep(_ClumpBand.y, _ClumpBand.y + STRETCH_OVER, d));
            float u = (q.x - 0.5) * W, v = lerp(vlo, vhi, q.y);
            float3 P = C + R * u + U * (v * hs) + float3(0.0, sR * u, 0.0);
            o.card = float2(u, v);
            o.tile = float4(i, t, row, hs);
            o.r = R; o.b = -Vh;
            o.misc = float4(_ClumpShares[(uint)row / SEEDS], g.misc.w, g.misc.z, frac(g.misc.w * 61.7 + g.pos.w * 0.37));
            o.world = P;
            o.positionCS = TransformWorldToHClip(P);
            o.lod.z = ComputeFogFactor(o.positionCS.z);
            o.lod.w = 0;
            #ifdef CLUMP_CONSERVATIVE
                // the same pixels, nearer by the farthest a texel of this card can sit in front of it
                float kNear = max(0.05, 1.0 - (DMAX * lerp(1.0, hs, 0.5) + 2.0) / max(length(toC), 1.0));
                o.positionCS = TransformWorldToHClip(_WorldSpaceCameraPos + (P - _WorldSpaceCameraPos) * kNear);
            #endif
            if (o.lod.x <= 0.0) o.positionCS = float4(0, 0, -2, 1);
            return o;
        }

        float3 Hash3(float2 p) { float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yxz + 33.33); return frac((q.xxy + q.yxx) * q.zyx); }

        // one octave of the crown dither: the crown cell holding card point cm at size 2^l, rows staggered, a lattice per clump
        void CrownCell(float2 cm, float l, float seed, out float3 h, out float ax, out float inC)
        {
            float2 cc = cm / (float2(CROWN_W, CROWN_H) * exp2(l));
            float crow = floor(cc.y);
            cc.x += 0.5 * (crow - 2.0 * floor(crow * 0.5)) + seed * 7.0; // GLSL mod
            h = Hash3(float2(floor(cc.x), crow) + float2(l * 37.0, seed * 113.0));
            float a = (frac(cc.x) - 0.5) * 2.0 / max(1.0 - TAPER * frac(cc.y), 0.2);
            inC = 1.0 - smoothstep(0.8, 1.15, abs(a));
            ax = clamp(a, -1.0, 1.0);
        }

        struct Texel { float3 alb; float3 needle; float3 n; float3 ns; float scov; float lit; float dk; float3 pt; };

        // the card's texel at this pixel, or discard (band crossfade, coverage, thinning to the local crown cover)
        Texel Shade(Varyings i, float3 sunDir)
        {
            float lb = TreeBayer8(i.positionCS.xy);
            float lc = lb + 0.5 / 64.0;
            if (i.lod.y > 0.5 ? lc < 1.0 - i.lod.x : lc >= i.lod.x) discard;
            int ti = (int)(i.tile.x + 0.5);
            float t = i.tile.y, row = i.tile.z;
            float2 fA = _ClumpFrames[ti].xy, fB = _ClumpFrames[ti + 1].xy;
            float uT = saturate(i.card.x * i.misc.z / W + 0.5);
            float vA = (i.card.y - fA.x) / (fA.y - fA.x), vB = (i.card.y - fB.x) / (fB.y - fB.x);
            float inA = step(0.0, vA) * step(vA, 1.0), inB = step(0.0, vB) * step(vB, 1.0);
            float ht = 0.5 / TILE;
            float2 uvA = float2((ti + lerp(ht, 1.0 - ht, uT)) / COLS, (row + lerp(ht, 1.0 - ht, saturate(vA))) / ROWS);
            float2 uvB = float2((ti + 1 + lerp(ht, 1.0 - ht, uT)) / COLS, (row + lerp(ht, 1.0 - ht, saturate(vB))) / ROWS);
            float2 gAx = ddx(uvA), gAy = ddy(uvA), gBx = ddx(uvB), gBy = ddy(uvB);
            float2 tx = (abs(gAx) + abs(gAy)) * float2(COLS * TILE, ROWS * TILE);
            float mk = smoothstep(0.7, 1.5, max(tx.x, tx.y));
            float lod = max(0.0, log2(max(fwidth(i.card.x), 1e-4) * (CELL_PX / CROWN_W)));
            float l0 = floor(lod);
            float3 hc; float ax, inC;
            CrownCell(float2(i.card.x, i.card.y * i.tile.w), lb < smoothstep(0.5, 1.0, lod - l0) ? l0 + 1.0 : l0, i.misc.w, hc, ax, inC);
            // blended while the atlas resolves its crowns; minified, a pixel takes one tile with the blend as its chance
            float kB = mk >= 1.0 ? step(lb, t - 1e-4) : t;
            float4 aA = 0, aB = 0;
            if (kB < 1.0) aA = SAMPLE_TEXTURE2D_GRAD(_ClumpAlbedo, sampler_ClumpAlbedo, uvA, gAx, gAy);
            if (kB > 0.0) aB = SAMPLE_TEXTURE2D_GRAD(_ClumpAlbedo, sampler_ClumpAlbedo, uvB, gBx, gBy);
            float wA = (1.0 - kB) * inA * aA.a, wB = kB * inB * aB.a;
            float cov = wA + wB;
            if (cov <= 0.5) discard;
            float wn = wB / max(cov, 1e-4);
            float4 ndA = SAMPLE_TEXTURE2D_GRAD(_ClumpNormal, sampler_ClumpNormal, uvA, gAx, gAy), smA = SAMPLE_TEXTURE2D_GRAD(_ClumpSnow, sampler_ClumpSnow, uvA, gAx, gAy);
            float4 ndB = SAMPLE_TEXTURE2D_GRAD(_ClumpNormal, sampler_ClumpNormal, uvB, gBx, gBy), smB = SAMPLE_TEXTURE2D_GRAD(_ClumpSnow, sampler_ClumpSnow, uvB, gBx, gBy);
            float4 nd = wn < 0.002 ? ndA : wn > 0.998 ? ndB : lerp(ndA, ndB, wn);
            float4 sm = wn < 0.002 ? smA : wn > 0.998 ? smB : lerp(smA, smB, wn);
            float3 albT = lerp(aA.rgb, aB.rgb, wn);
            // the crown's point: along the view ray by the baked depth
            float s = (nd.w * 2.0 - 1.0) * DMAX * lerp(1.0, i.tile.w, 0.5);
            float3 ray = normalize(i.world - _WorldSpaceCameraPos);
            Texel o;
            o.pt = i.world + ray * s;
            // thin to the local forest: a tree stays while its id is under the share here over the class's
            if (sm.a >= smoothstep(0.0, THIN_FULL, CoverShareAt(o.pt.xz) / i.misc.x)) discard;
            float3 nb = nd.xyz * 2.0 - 1.0;
            nb.x *= i.misc.z;
            float3 n = normalize(i.r * nb.x + float3(0, 1, 0) * nb.y + i.b * nb.z);
            float load = i.snow.x * (1.0 - _TreeSnow.y * saturate(dot(n.xz, sunDir.xz) * 1.5) * (1.0 - i.snow.y));
            float scov = (load < 0.5 ? sm.r * load * 2.0 : lerp(sm.r, sm.g, load * 2.0 - 1.0)) * SNOW_K;
            scov = lerp(scov, max(scov, sm.g), i.snow.y);
            float dk = mk;
            float heavy = smoothstep(0.45, 0.9, load);
            // a leafless crown is see-through: it shades its own far side and the gaps behind it by its opacity only
            float self = lerp(1.0, BARE_OPACITY, _ForestBare);
            scov = lerp(scov, clamp(scov * ((1.0 - 0.5 * SNOW_VAR) + SNOW_VAR * hc.x), 0.0, lerp(SNOW_PEAK, 1.0, heavy)) * lerp(inC, 1.0, 0.6 * heavy), dk);
            scov = lerp(scov, 1.0, BareSeeThrough(i.world - _WorldSpaceCameraPos));
            float gap = lerp(GAP_TONE, 1.0, 1.0 - self);
            o.needle = albT * i.misc.y * FAR_GAIN * float3(1.1, 1.0, 1.0) * lerp(1.0, ((1.0 - TONE_VAR) + 2.0 * TONE_VAR * hc.z) * lerp(gap, 1.0, inC), dk);
            o.alb = lerp(o.needle, TREE_SNOW_ALB, scov);
            // a crown this small is one soft shape to the sun, as an impostor's own small mips are: a full round side would leave
            // half of every crown black
            float3 nCell = normalize((i.r * ax + i.b * sqrt(max(1.0 - ax * ax, 0.05))) * FAR_CROWN_SIDE + float3(0.0, 1.0, 0.0));
            o.n = normalize(lerp(n, nCell, dk * self));
            o.ns = normalize(lerp(o.n, float3(0, 1, 0), 0.6 * scov));
            // the stand shades itself: a low sun reaches only the tops of a closed stand, or through a leafless one
            float lit = smoothstep(0.0, 0.85, sm.b + saturate(sunDir.y) * 1.4 - 0.25);
            lit = lerp(lit, step(hc.y, lit), 0.35 * dk);
            o.lit = lerp(1.0, lit, saturate(i.misc.x * 1.3) * self);
            o.scov = scov; o.dk = dk;
            return o;
        }

        float Depth(Varyings i, float3 pt)
        {
            float4 cp = TransformWorldToHClip(pt);
            float z = cp.z / cp.w;
            #ifdef CLUMP_CONSERVATIVE
                #if UNITY_REVERSED_Z
                    z = min(z, i.positionCS.z);
                #else
                    z = max(z, i.positionCS.z);
                #endif
            #endif
            return saturate(z);
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex LitVert
            #pragma fragment Frag
            #pragma target 5.0
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"

            struct LitVaryings { Varyings v; float sun : TEXCOORD9; };
            // the mountains' shade once a vertex: it hardly changes across a clump
            LitVaryings LitVert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                LitVaryings o;
                o.v = Vert(vid, iid);
                o.sun = MountainSun(o.v.world);
                return o;
            }

            half4 Frag(LitVaryings lit, out float depth : CLUMP_DEPTH) : SV_Target
            {
                Varyings i = lit.v;
                Light sun = GetMainLight();
                sun.color *= lit.sun;
                Texel x = Shade(i, sun.direction);
                float3 v = -normalize(i.world - _WorldSpaceCameraPos);
                float3 col = x.alb * (sun.color * saturate(dot(x.ns, sun.direction)) * x.lit + SampleSH(x.ns) * lerp(1.0, TREE_SNOW_SHADE, x.scov))
                    + sun.color * TreeGGX(x.ns, sun.direction, v) * SPEC_K * x.lit
                    + TreeNeedleExtra(x.needle, x.n, v, x.scov, SampleSH(float3(0, -1, 0)), sun.direction, sun.color);
                depth = Depth(i, x.pt);
                return half4(MixFog(col, i.lod.z), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma target 5.0
            half DepthFrag(Varyings i, out float depth : CLUMP_DEPTH) : SV_Target { Texel x = Shade(i, float3(0, 1, 0)); depth = Depth(i, x.pt); return depth; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment NormalsFrag
            #pragma target 5.0
            half4 NormalsFrag(Varyings i, out float depth : CLUMP_DEPTH) : SV_Target { Texel x = Shade(i, float3(0, 1, 0)); depth = Depth(i, x.pt); return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
}
