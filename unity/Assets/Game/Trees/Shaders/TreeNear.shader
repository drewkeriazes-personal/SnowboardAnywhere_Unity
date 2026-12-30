// U-45: the near tree LODs, LOD0 branch cards and LOD1 cones (TS trees/materials.ts treeMaterial on the kit meshes), drawn
// by Graphics.RenderMeshIndirect from TreeCull's buckets. Per vertex the kit's bent normal, atlas uv, colour, snowHold,
// kRoot and kCore; per instance the tree. The vertex stage keeps a widened crown's trunk at its natural width (FEAT-298),
// works the glade trim (FEAT-303) and the lean over a tree line (FEAT-373), sinks the trunk's base (BUG-177) and sways
// LOD0 in the wind; the fragment dithers the LOD crossfade, thins trimmed boughs, fades see-through trees (U-60's hook),
// lays the snow (FEAT-157) less what a rider shook off (FEAT-217, U-47) and lights the needles with URP's main light
// (shaded by what stands between the tree and the sun, never by the tree itself: StandSun) and ambient. Back faces keep the
// bent normal.
// The atlas's detail map bends that normal by the needles' relief, weights the sun through them by their translucency and
// leads the snow along the branches. The rider sweeps boughs aside and shakes the tree (TreeNudge.hlsl).
// _CLOSE: the trees within a few metres (SpireShapes.Close). Their boughs hang lower under a load, the needles keep a dusting
// and the snow is a mesh of its own (KitMesh.SnowCap), raised and widened here by the load.
// _SHRUB (TS treeMaterial's shrub program): the shrub and young conifer meshes and fir's LOD1 in the shrub band (_Lod 4), with
// no core, trim, root, shed or ghosts; per instance the snow line, the mound and the drift, which lay snow round the
// stems where they leave the snowpack and over a half-buried mat or sapling.
Shader "Game/Trees/Near"
{
    Properties
    {
        [NoScaleOffset] _TreeAtlas ("Atlas", 2D) = "white" {}
        [NoScaleOffset] _TreeDetail ("Atlas detail (normal rg, translucency b, snow a)", 2D) = "bump" {}
        _DetailK ("Detail relief", Float) = 0.6
        _ThroughK ("Translucency over the cards' mean (1 / mean)", Float) = 1
        _Lod ("LOD (0 cards, 1 cones, 4 shrubs, 5 cards to the mid edge, 6 one-quad cards past it, 7 close trees)", Float) = 0
        _WindK ("Wind", Float) = 1
        _SnowK ("Snow amount", Float) = 1
        _A2C ("Alpha to coverage", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "TreeKit.hlsl"
        #include "TreeFade.hlsl"
        #include "TreeNudge.hlsl"
        #include "TreeNearLight.hlsl"

        StructuredBuffer<TreeGpu> _Trees;
        StructuredBuffer<uint> _Visible;
        uint _Base;
        float _Lod, _WindK, _SnowK, _A2C, _DetailK, _ThroughK;
        float _TreeKitCore, _TreeTrimK, _TreeWindTime;
        TEXTURE2D(_TreeAtlas); SAMPLER(sampler_TreeAtlas);
        TEXTURE2D(_TreeDetail);
        // FEAT-217 (TreeSnowShed): the shaken trees nearest the rider, two a tree: (base x, z (Unity), the share of the near
        // side's snow gone, the contact height over the drawn base) and (the near side's direction x, z, the share all round,
        // the share bare all round above the contact height: a tree that let go of its upper crown by itself)
        float4 _TreeShed[16];
        float _TreeShedN;
        #define SHRUB_DRIFT_MAX 0.255

        struct Attributes
        {
            float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR;
            float3 holdRootKind : TEXCOORD1; float4 core : TEXCOORD2; uint iid : SV_InstanceID;
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1;
            float4 color : COLOR;    // and how snow lies on this part (KitMesh.Kind), less with distance
            float3 positionWS : TEXCOORD2; float3 snowRel : TEXCOORD3;
            float4 lod : TEXCOORD4;  // vis, isIn, the share dropped to see through, fog
            float4 snow : TEXCOORD5; // hold (a cap: how far its lump has grown), height in the tree, load, ghost
            float2 trim : TEXCOORD6; // low, bare
            float4 shed : TEXCOORD7; // FEAT-217: near side xz, share gone, contact height; a shrub: snow line, mound, drift m, height m
            float2 shedAll : TEXCOORD8; // and how much of it is all round the tree, and bare above the contact height
        #ifdef _CLOSE
            float2 cut : SV_ClipDistance0; // under 0 no pixel can show: a bough trimmed away, a lump past its snow
        #endif
        };

        // FEAT-217 TS treeSnowShed: the shaken tree based at o, if any
        void TreeShedOf(float3 o, out float4 shed, out float2 all)
        {
            shed = 0; all = 0;
            for (int k = 0; k < 8; k++)
            {
                if (k >= (int)_TreeShedN) break;
                float4 a = _TreeShed[2 * k];
                float2 d = o.xz - a.xy;
                if (dot(d, d) < 0.04) { float4 b = _TreeShed[2 * k + 1]; shed = float4(b.xy, a.zw); all = b.zw; break; }
            }
        }

        // FEAT-217: a shaken tree is bare where its snow fell: the near side, from a little under the contact height to about
        // 2.5 m over it (the shaken boughs above let go too), soft at the edges and broken up by the noise; after a slam into
        // the trunk, every side top to bottom; a tree that let go by itself, all round from the contact height up. 0..1, the
        // share of the fragment's snow gone
        float TreeShedK(float4 shed, float2 all, float3 rel, float sn)
        {
            if (shed.z <= 0.0) return 0.0;
            float rl = length(rel.xz);
            float side = rl > 0.05 ? smoothstep(-0.25, 0.45, dot(rel.xz / rl, shed.xy)) : 0.6;
            float dy = rel.y - shed.w;
            float band = smoothstep(-1.4, -0.4, dy) * (1.0 - smoothstep(1.6, 3.0, dy + 0.6 * sn));
            float top = smoothstep(-0.6, 0.4, dy + 0.4 * sn);
            return saturate(shed.z * 1.6) * lerp(lerp(side * band, 1.0, all.x), top, all.y);
        }

        // FEAT-303 TS TRIM_GLSL: (low, up) at kY m above the base of a kH m tree with trim (t, bare, hs)
        float2 TrimLowUp(float3 tr, float kH, float kY)
        {
            float h1 = min(4.2 * tr.z, lerp(0.65, 0.75, tr.y) * kH);
            float h0 = min(2.8 * tr.z, lerp(0.45, 0.55, tr.y) * kH);
            return tr.x * float2(1.0 - smoothstep(h0, h1, kY), smoothstep(h1 - 0.6, h1 + 0.4, kY) * (1.0 - smoothstep(h1 + 2.0, h1 + 5.0, kY)));
        }

        // the noise (0..1) under which a trimmed bough (low, bare) is gone
        float TreeTrimmed(float2 trim) { return lerp(0.9, 1.3, trim.y) * trim.x; }

        // FEAT-373 TS LEAN_GLSL: the crown's line side reaches in over a narrow tree line
        float2 LeanCrown(float2 xz, float2 ax, float ta, float y, float3 tr, float2 ln, float kH, float s, float camD)
        {
            float y0 = max(4.8, min(4.2 * tr.z, lerp(0.65, 0.75, tr.y) * kH) - 0.2);
            if (y <= y0 || camD >= _TreeLeanFar.y) return xz;
            float L = length(ln);
            float2 u = ln / L, dd = xz - ax;
            float fu = dot(dd, u);
            if (fu <= 0.0) return xz;
            float g = smoothstep(y0, y0 + 3.0, y) * (1.0 - smoothstep(_TreeLeanFar.x, _TreeLeanFar.y, camD));
            L /= s;
            return xz + u * (min(fu * L / 0.5, L) * g * smoothstep(ta, 2.0 * ta + 0.05, length(dd)));
        }

        Varyings Vert(Attributes v)
        {
            Tree t = UnpackTree(_Trees[_Visible[_Base + v.iid]]);
            Varyings o;
            float camD = distance(t.pos, _TreeLodCam), isIn;
            o.lod.x = TreeLodVis((uint)_Lod == 5u ? TreeNearBand(t.species) : TreeBandOf((uint)_Lod), camD, isIn);
            o.lod.y = isIn;
            float3 p = v.positionOS, P = v.positionOS;
            o.trim = 0;
        #ifndef _SHRUB
            float4 kCore = v.core;
            if (_TreeKitCore > 0.5 && kCore.x > 0.0)
            {
                float kw = clamp(t.r / max(t.h, 1e-4) / kCore.x, 0.5, 3.0);
                float2 kAx = P.y * kCore.zw, kD = p.xz - kAx;
                float kr = length(kD), ka = kCore.y;
                if (kr > 1e-5 && abs(kw - 1.0) > 1e-3)
                {
                    float kn = kr < ka ? kr / kw : ka / kw + (kr - ka) * (1.0 - ka / kw) / (1.0 - ka);
                    p.xz = kAx + kD * (kn / kr);
                }
            }
            float kBare = step(1.5, t.trim.x);
            float3 kTrim = float3(t.trim.x - 2.0 * kBare, kBare, t.trim.y);
            if (kTrim.x * _TreeTrimK > 0.0)
            {
                o.trim.y = kBare;
                float2 kLU = TrimLowUp(float3(kTrim.x * _TreeTrimK, kTrim.yz), t.h, P.y * t.h);
                if (kLU.x > 0.0 || kLU.y > 0.0)
                {
                    float2 tAx = P.y * kCore.zw, tD = p.xz - tAx;
                    float tr = length(tD), ta = max(kCore.y, 0.05);
                    if (tr > ta)
                    {
                        p.xz = tAx + tD * ((ta + (tr - ta) * (1.0 - 0.92 * kLU.x) * (1.0 + 0.5 * kLU.y)) / tr);
                        o.trim.x = kLU.x * smoothstep(ta, lerp(2.0 * ta + 0.05, 1.3 * ta + 0.02, kBare), tr);
                    }
                }
                if (t.trim.z != 0.0 || t.trim.w != 0.0) p.xz = LeanCrown(p.xz, P.y * kCore.zw, max(kCore.y, 0.05), P.y * t.h, kTrim, t.trim.zw, t.h, t.r, camD);
            }
            p.y -= v.holdRootKind.y * 1.5 / t.h; // BUG-177: TRUNK_ROOT m into the ground
        #endif
            {
                float ph = dot(float2(t.pos.x, -t.pos.z), float2(0.071, 0.113));
                float sw = _WindK * P.y * P.y * (0.4 + length(P.xz));
                p.x += sw * 0.02 * sin(_TreeWindTime * 1.3 + ph);
                p.z -= sw * 0.015 * sin(_TreeWindTime * 1.7 + ph * 1.3);
            }
            float3 rel = TreeRotate(p * float3(t.r, t.h, t.r), t.yaw);
            // the snow reads its place on the bough at rest, so it swings with it
            o.snowRel = rel;
            float2 load = TreeSnowLoad(t.pos);
        #ifdef _SHRUB
            if (TreeNudgeNear(t.pos, t.r)) rel += TreeNudge(t.pos + rel, rel); // rooted in the ground
        #else
            // a bough's root is the trunk beside it; the trunk itself only sways
            float3 arm = v.holdRootKind.z > -0.5 ? TreeRotate(float3(p.x - P.y * v.core.z, 0, p.z - P.y * v.core.w) * t.r, t.yaw) : (float3)0;
            float3 rest = rel;
            TreeShedOf(t.pos, o.shed, o.shedAll);
        #ifdef _CLOSE
            float form = TreeCloseForm(camD), held = load.x * (1.0 - TreeShedK(o.shed, o.shedAll, rest, 0.5));
            rel.y -= BOUGH_SAG * form * held * length(arm);
        #endif
            if (v.holdRootKind.z > -0.5 && TreeNudgeNear(t.pos, t.r)) rel += TreeNudge(t.pos + rest, arm);
            if (_TreeShakeN > 0.5) rel += TreeShake(t.pos, t.h, rest, arm);
        #endif
            o.positionWS = t.pos + rel;
            o.normalWS = TreeRotate(normalize(v.normalOS / float3(t.r, t.h, t.r)), t.yaw);
            float hold = v.holdRootKind.x;
        #ifdef _CLOSE
            o.cut = float2(1.0 - TreeTrimmed(o.trim), 1.0);
            if (v.holdRootKind.z > 1.5)
            {
                // the sun side melts back, but for the rime on a snow ghost
                held *= 1.0 - _TreeSnow.y * saturate(dot(o.normalWS.xz, _MainLightPosition.xz) * 1.5) * (1.0 - load.y);
                hold = TreeCapGrown(v.uv.y, held);
                o.cut.y = TreeCapCut(TreeCapPlace(v.color.gb), hold);
                o.positionWS.y += TreeCapLift(v.uv.x * form, hold, t.r);
                o.normalWS.xz *= form;
            }
        #endif
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.uv = v.uv;
            o.color = float4(v.color.rgb * t.tint, v.holdRootKind.z);
        #ifdef _CLOSE
            if (v.holdRootKind.z > 1.5) o.color.rgb = v.color.rgb; // a shade and a place, no colour
        #endif
        #ifndef _CLOSE
            o.color.a *= 1.0 - smoothstep(TREE_PAD_FADE.x, TREE_PAD_FADE.y, camD);
        #endif
            o.snow = float4(hold, P.y, load);
            o.lod.z = TreeFadeDrop(TreeFade(t.pos, t.h, t.r, P.y), distance(t.pos.xz, _WorldSpaceCameraPos.xz), t.r,
                v.holdRootKind.z < -0.5);
        #ifdef _SHRUB
            // the snow line and mound as bytes of 0..1, the drift as a byte of 0..SHRUB_DRIFT_MAX m (Shrubs.cs)
            float3 shrub = float3(t.trimBits & 255u, (t.trimBits >> 8) & 255u, (t.trimBits >> 16) & 255u) / 255.0;
            shrub.z *= SHRUB_DRIFT_MAX;
            o.shed = float4(shrub, t.h);
            o.shedAll = 0.0;
            // no snow ghosts in the shrub layer; a half-buried mat or sapling holds the mound's snow
            o.snow.z = max(o.snow.z, shrub.y);
            o.snow.w = 0;
            // the see-through fade is for crowns that hide the rider: only a shrub with over 2.5 m above the snow
            if ((1.0 - shrub.x) * t.h < 2.5) o.lod.z = 0;
        #endif
            o.lod.w = ComputeFogFactor(o.positionCS.z);
            if (o.lod.x <= 0.0) o.positionCS = float4(0, 0, -2, 1); // outside its band: collapse
            return o;
        }

        // the share left of a fragment that hides the rider or hangs on the chase lens
        float Kept(Varyings i) { return TreeFadeKept(i.lod.z, distance(i.positionWS, _WorldSpaceCameraPos)); }

    #ifdef _CLOSE
        bool IsCap(Varyings i) { return i.color.a > 1.5; }
    #endif

        // the crossfade, the trim's thinning, the see-through fade and the alpha test; the atlas alpha (with a ghost's fill,
        // less where it was shaken off) and the share of the snow shaken off
        float Clip(Varyings i, float2 px, bool fade, out float4 tex, out float sn, out float shed)
        {
            if (TreeDitherOut(px, i.lod.x, i.lod.y)) discard;
            sn = TreeSnowNoise(i.snowRel * 3.3);
            if (i.trim.x > 0.01 && TreeSnowNoise(i.snowRel * 2.3 + 11.0) < TreeTrimmed(i.trim)) discard;
            if (fade && _TreeFadeK > 0.0 && TreeIgn(px) < 1.0 - Kept(i)) discard;
            tex = SAMPLE_TEXTURE2D(_TreeAtlas, sampler_TreeAtlas, i.uv);
        #ifdef _SHRUB
            shed = 0.0;
        #else
            shed = i.snow.z > 0.001 ? TreeShedK(i.shed, i.shedAll, i.snowRel, sn) : 0.0;
        #endif
        #ifdef _CLOSE
            if (IsCap(i))
            {
                float2 at = TreeCapPlace(i.color.gb);
                return 0.5 + TreeCapOver(at, TreeCapReach(at, i.snow.x, i.uv.y));
            }
        #endif
            return i.snow.z > 0.001 ? TreeSnowAlpha(tex.a, sn, i.snow.w * (1.0 - shed) * i.snow.z) : tex.a;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask [_A2C]
            HLSLPROGRAM
            #pragma vertex LitVert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_local _ _SHRUB _CLOSE
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"

            // the pads up close: the share of their noise that is lumps, how much the needles fray their edge, how far over it they
            // bridge a gap (both in the noise), how much their edge darkens, and how far in from it they are full white
            static const float PAD_LUMP = 0.6, PAD_FRAY = 0.5, PAD_BRIDGE = 0.1, PAD_EDGE = 0.2, PAD_ROUND = 0.3;
            // between lumps: how far the snow sinks (m) and darkens, and how much less of a deep load's snow lies there
            static const float LUMP_HIGH = 0.09, LUMP_SHADE = 0.25, LUMP_GAP = 0.2;
            // the needles up close: how much their painted light and dark is raised, and how far toward grey they go (their wax)
            static const float NEEDLE_CONTRAST = 2.5, NEEDLE_GREY = 0.3;

            struct LitVaryings { Varyings v; float sun : TEXCOORD9; };

            // the share of the sun another tree, a building or a lift leaves a tree at height y (0..1) of it
            float StandSun(Tree t, float y)
            {
                float3 at = TreeShadePoint(t.pos, t.h, t.r, y * t.h, _MainLightPosition.xyz);
                float fade = GetMainLightShadowFade(at), lit = 1.0;
                UNITY_BRANCH if (fade < 1.0) lit = MainLightRealtimeShadow(TransformWorldToShadowCoord(at));
                return lerp(lit, 1.0, fade);
            }

            // once a vertex: the mountains' shade hardly changes across a tree, and the stand's changes with the height
            LitVaryings LitVert(Attributes v)
            {
                LitVaryings o;
                o.v = Vert(v);
                o.sun = MountainSun(o.v.positionWS) * StandSun(UnpackTree(_Trees[_Visible[_Base + v.iid]]), saturate(v.positionOS.y));
                return o;
            }

            // the light off a fragment: alb with its share cov under snow, the needles' own colour, and the lumps' normal n over the
            // card's, bent; through is the card's translucency
            float3 TreeNearLit(float3 alb, float3 needle, float3 n, float3 bent, float3 view, float cov, float close, Light sun,
                float through)
            {
                float3 sky = SampleSH(n), bounce = sun.color * TreeSnowBounce(n, sun.direction) * close;
                return alb * (sun.color * saturate(dot(n, sun.direction)) + sky * lerp(1.0, TREE_SNOW_SHADE, cov) + bounce)
                    + TREE_WAX * close * (1.0 - cov) * (sky + bounce)
                    + sun.color * TreeGGX(n, sun.direction, view) * TREE_SPEC_K
                    + TreeNeedleExtra(needle, bent, view, cov, SampleSH(float3(0, -1, 0)), sun.direction, sun.color, through * _ThroughK);
            }

        #ifdef _CLOSE
            #include "TreeClose.hlsl"
        #else
            half4 Frag(LitVaryings lit) : SV_Target
            {
                Varyings i = lit.v;
                float4 tex; float sn, shed;
                float a = Clip(i, i.positionCS.xy, _A2C < 0.5, tex, sn, shed);
                float4 det = SAMPLE_TEXTURE2D(_TreeDetail, sampler_TreeAtlas, i.uv);
                float3 view = _WorldSpaceCameraPos - i.positionWS;
                float far = length(view), close = 1.0 - smoothstep(TREE_PAD_FADE.x, TREE_PAD_FADE.y, far);
                view /= far;
                // the snow's pads: the noise led by the card's snow map, the needles fraying its edge, cut over a pixel up close
                float load = i.snow.z, ghost = i.snow.w, ghostK = ghost * (1.0 - shed), pad = TreePadOf(i.color.a, ghostK);
                // most trees in view stand past the pads' fade, where all of this comes to nothing: they skip its reads and noises
                float needles = 0.0, lump = pad * close, softA = 0.0, lumps = sn, lie = sn;
                float4 mound = float4(0.5, 0.0, 0.0, 0.0);
                float2 softX = 8.0 * ddx(i.uv), softY = 8.0 * ddy(i.uv); // three mips down
                float px = length(fwidth(i.snowRel));
                UNITY_BRANCH if (close > 0.0)
                {
                    float4 soft = SAMPLE_TEXTURE2D_GRAD(_TreeAtlas, sampler_TreeAtlas, i.uv, softX, softY);
                    needles = (tex.g - soft.g) * close;
                    softA = soft.a;
                    UNITY_BRANCH if (lump * load > 0.0) mound = TreeSnowLumps(i.snowRel, px);
                    lumps = TreePadNoise(TreePadLie(sn, det.a, pad), mound.x, PAD_LUMP * lump) - LUMP_GAP * lump * load;
                    lie = lumps - PAD_FRAY * pad * needles;
                }
                float edge = lerp(TREE_SNOW_EDGE, clamp(fwidth(lie), 0.01, TREE_SNOW_EDGE), close * _TreeSnowPads);
                float3 gN = normalize(cross(ddx(i.snowRel), ddy(i.snowRel)));
                if (dot(gN, view) < 0.0) gN = -gN;
                float3 bent = TreeDetailNormal(normalize(i.normalWS), i.positionWS, i.uv, (det.rg * 255.0 - 128.0) / 127.0, _DetailK);
                // what stands between the tree and the sun is in lit.sun: a read here would find the tree's own cards
                Light sun = GetMainLight();
                sun.color *= lit.sun;
                float l2 = load * (1.0 - _TreeSnow.y * saturate(dot(bent.xz, sun.direction.xz) * 1.5) * (1.0 - ghost)) * (1.0 - shed);
                float over = TreeSnowOver(i.snow.x, i.snow.y, lumps, l2, _SnowK);
                // a deep pad bridges the gaps between its twigs, inside the spray's own outline
                a = max(a, lump * step(0.001, load) * smoothstep(0.0, 0.3, gN.y) * smoothstep(0.0, 2.0 * PAD_BRIDGE, over)
                    * smoothstep(0.1, 0.45, softA));
                // a card seen along its edge is a line, not a bough
                a *= lerp(1.0, smoothstep(0.03, 0.15, abs(dot(gN, view))), saturate(i.color.a) * close);
                if (_A2C > 0.5)
                {
                    a = smoothstep(0.5, 0.5 + fwidth(a), a);
                    if (_TreeFadeK > 0.0) a *= Kept(i);
                    if (a <= 0.0) discard;
                }
                else clip(a - 0.5);
                float3 alb = tex.rgb * i.color.rgb * max(0.2, 1.0 + NEEDLE_CONTRAST * needles);
                alb = lerp(alb, Luminance(alb), NEEDLE_GREY * close);
                float3 needle = alb;
                float cov = 0.0;
                if (load > 0.001)
                {
                    float light;
                    cov = TreeNearSnow(0.75 * gN.y + 0.25 * bent.y, i.snow.x, i.snow.y, sn, lie, l2, ghostK, _SnowK,
                        i.color.a, edge, bent.xz, light);
                    light *= 1.0 - lump * (LUMP_SHADE * (1.0 - smoothstep(0.2, 0.6, mound.x))
                        + PAD_EDGE * (1.0 - saturate(over / PAD_ROUND)));
                    cov = max(cov, ghostK * (1.0 - smoothstep(0.3, 0.5, tex.a)));
                    alb = lerp(alb, TREE_SNOW_ALB * light, cov);
                }
            #ifdef _SHRUB
                {
                    // the snow drifted round it where it comes out of the snowpack (25 cm on a mat, a few cm on a thin
                    // stem), and on a buried mat or sapling the mound over it, a few dark tips showing through
                    float sn2 = TreeSnowNoise(i.snowRel * 4.1 + 7.0);
                    float above = (i.snow.y - i.shed.x) * i.shed.w;
                    float drift = 1.0 - smoothstep(0.2 * i.shed.z, i.shed.z * (0.5 + 0.5 * sn2), above);
                    float mound = smoothstep(0.35, 0.7, i.shed.y * (0.7 + 0.6 * sn2));
                    float c = max(drift, mound);
                    if (c > cov) { cov = c; alb = lerp(needle, TREE_SNOW_ALB * (0.9 + 0.1 * sn2), c); }
                }
            #endif
                float3 n = cov > 0.0 ? normalize(lerp(bent, float3(0, 1, 0), 0.6 * cov * (1.0 - 0.7 * ghost))) : bent;
                n = TreeLumpNormal(n, LUMP_HIGH * lump * cov * mound.yzw);
                float3 col = TreeNearLit(alb, needle, n, bent, view, cov, close, sun, det.b);
                return half4(MixFog(col, i.lod.w), a);
            }
        #endif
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
            #pragma target 4.5
            #pragma multi_compile_local _ _SHRUB _CLOSE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            // how much wider a stand-in cone casts than it draws: at this the snow behind a stand is as dark as under the cards
            #define STAND_IN_WIDE 1.5
            Varyings ShadowVert(Attributes v)
            {
                Varyings o = Vert(v);
                // the shadow switches at the middle of each band edge, but for the cones that stand in for LOD0 past
                // _TreeFullCasters: the cull queues those once, whatever their band
                float3 foot = _Trees[_Visible[_Base + v.iid]].pos;
                bool standIn = _Lod == 1.0 && distance(foot, _TreeLodCam) >= _TreeFullCasters;
                if (o.lod.x < 0.5 && !standIn) { o.positionCS = float4(0, 0, -2, 1); return o; }
                o.lod.x = 1; o.lod.y = 1;
                if (standIn)
                {
                    o.positionWS.xz = lerp(foot.xz, o.positionWS.xz, STAND_IN_WIDE);
                    o.normalWS = 0; // no normal bias: it would shrink a cone by most of a far texel, and no tree reads its own shadow
                }
                float4 cs = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = cs;
                return o;
            }
            half ShadowFrag(Varyings i) : SV_Target
            {
                float4 tex; float sn, shed;
                clip(Clip(i, i.positionCS.xy, false, tex, sn, shed) - 0.5);
                return 0;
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
            #pragma target 4.5
            #pragma multi_compile_local _ _SHRUB _CLOSE
            half DepthFrag(Varyings i) : SV_Target
            {
                float4 tex; float sn, shed;
                clip(Clip(i, i.positionCS.xy, true, tex, sn, shed) - 0.5);
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment NormalsFrag
            #pragma target 4.5
            #pragma multi_compile_local _ _SHRUB _CLOSE
            half4 NormalsFrag(Varyings i) : SV_Target
            {
                float4 tex; float sn, shed;
                clip(Clip(i, i.positionCS.xy, true, tex, sn, shed) - 0.5);
                return half4(NormalizeNormalPerPixel(i.normalWS), 0);
            }
            ENDHLSL
        }
    }
}
