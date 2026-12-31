// FEAT-431 (U-42): the terrain's snow, rock, talus and groomed look, TS terrain/TerrainMaterial.ts ported to URP HLSL with
// FEAT-236's per-pixel cuts (rock and talus surfaces only where the noise threshold can pass, crystal glints only while a
// 4 cm cell is over a pixel). The snow relief takes its slope from analytic noise gradients (Shaders/TerrainNoise.hlsl), a
// third of TS's noise work. All surface maths runs in the TS frame (x east, y up, z south, pack metres), so the hashed
// noise puts every rock patch where the TS game draws it; lighting converts back to Unity's frame.
// Shading contract (U-56, #94): URP's main light with its shadows plus SampleSH ambient, linear light out, no fog, haze or
// tone mapping (the atmosphere pass does those). Three.js's Lambert divides by pi and URP's does not: the sun's colour
// arrives already divided by pi (SkyRig), so diffuse is albedo x colour as in U-41's shader, and the GGX and glint terms,
// which three.js does not divide, take pi back.
// Inputs (U-41, ChunkMesh.TerrainVertex): NORMAL; COLOR = pack mask on chunks of 8 m and finer (r rock, g scree, b groomed,
// a canopy; zero coarser); TEXCOORD0 chunk uv; TEXCOORD1 (level, spacing m, 1 on skirts); _TerrainPackOrigin (TerrainLod);
// TEXCOORD2 / TEXCOORD3 the mogul field's inputs on chunks up to 16 m (U-43, Moguls.hlsl: keep MogulShade and MogulDebug).
// Per-pixel pack data (TerrainLook): _TerrainCov0..2 / _TerrainCovRect (cover levels: forest, and rock on coarse chunks)
// and _TerrainAo / _TerrainAoRect (baked sky visibility).
// Globals others set (weather ones default 0, TS's clear day): _TerrainFlat (flat light, U-57), _TerrainSnowCover and
// _TerrainSnowLee (new snow, FEAT-105), _TerrainSkied (0 fresh corduroy .. 1 tracked out), _TerrainSpring (spring snow,
// 0 or 1), and from the trees (U-45)
// _TerrainTreeRect (pack rect holding drawn trees; outside it the ground carries the forest, as TS outside uTreeRect),
// _TerrainTreeReach (TS uLiftNear; the canopy lift starts there) and _TerrainStemReach (TS uStemReach); TerrainLook sets TS's
// High values. _TerrainClump
// (near, fade, rho, on): the clump impostors' band, where they carry the canopy. Past the real shadow map the drawn trees'
// shadows take the direct sun off (Shaders/TerrainTreeShade.hlsl: the shade map, the 4 m tree map, _TerrainTreeEnd).
// TEXCOORD2.y's fraction: how deep in a tree line's trench (TerrainMoguls.Vertex), for the trench walls' shade and the
// tracks on its floor. TEXCOORD5 (TerrainExposure): the scoured ridge (x, before its forest gate) and the talus apron (y,
// chunks of 8 m and finer), unioned into the rock and talus weights. TEXCOORD4 (TerrainTracks, chunks of 4 m and finer, else
// zero): the old tracks' travel direction
// (pack east, north; length the coherence) and density, drawn by Shaders/TerrainTracks.hlsl on skied snow within 70 m; its w,
// on every chunk, how much of a cliff the ground is, where the season's snow leaves the rock bare (Shaders/TerrainRockSnow.hlsl).
// TEXCOORD6 (TerrainLift, chunks without the mask): the canopy lift (m), raised past the trees' reach by Shaders/TerrainLift.hlsl
// in every pass but the shadows. _TerrainSnowpack (TerrainLook.SetSnowpack): the season's snowpack, through which the plants
// show far off (Shaders/TerrainSnowpack.hlsl).
// U-49's snow sag (Snow/SnowDeform.hlsl, keyword _SNOW_DEFORM, on while SnowDeform runs): the forward, depth and
// depth-normals vertices go through SnowSag (adds SnowDeformSagAt) and the forward pass tilts the normal with SnowDeformTilt.
// The day's ski lines on the open faces (Shaders/TerrainSkiLines.hlsl, SkiLineMap) dent and shade the snow, near and far.
// The mountains past the resort take their slope and their steep rock from the relief map (Shaders/TerrainRelief.hlsl).
// Perf (TerrainTerms.cs, `-perfTerms`): with _TERRAIN_TERMS on, each bit of _TerrainTermsOff switches one term off the way
// the TS perf run patched it out; with it off (every shipped frame) TERM_ON is the literal true and the terms compile as
// they always have, so the switch costs nothing.
// Debug: _LevelTint 1 tints LOD levels and draws the quad grid and chunk borders; _HideSkirts 1 drops the skirts (seam check).
Shader "SnowboardAnywhere/Terrain"
{
    Properties
    {
        [NoScaleOffset] _RockAlb ("Rock albedo", 2D) = "grey" {}
        [NoScaleOffset] _RockNrm ("Rock normal (xy) and roughness (b)", 2D) = "bump" {}
        [NoScaleOffset] _ScreeAlb ("Talus albedo", 2D) = "grey" {}
        [NoScaleOffset] _ScreeNrm ("Talus normal (xy) and roughness (b)", 2D) = "bump" {}
        _LevelTint ("Debug: LOD level tint and grid", Float) = 0
        _HideSkirts ("Debug: hide skirts", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Game/Snow/SnowDeform.hlsl"
        #include "Assets/Game/Trees/Shaders/ForestBare.hlsl"
        #include "Shaders/TerrainLift.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _LevelTint, _HideSkirts;
        CBUFFER_END
        float3 SnowSag(float3 ws)
        {
        #if defined(_SNOW_DEFORM)
            ws.y += SnowDeformSagAt(ws);
        #endif
            return ws;
        }
        // a chunk vertex in world space as every pass but the shadows draws it: lifted by its canopy far off, sagged by the snow
        float3 TerrainPos(float3 os, float lift) { return SnowSag(TerrainLiftAt(TransformObjectToWorld(os), lift, _WorldSpaceCameraPos)); }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _SNOW_DEFORM
            #pragma multi_compile_fragment _ _TERRAIN_TERMS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #include "Shaders/TerrainTerms.hlsl"

            // TS TerrainMaterial uniforms' values (three.js linear colours) and rockUniforms tints
            static const float3 _RockTint = float3(0.135, 0.14, 0.15), _ScreeTint = float3(0.17, 0.172, 0.18);
            #include "Moguls.hlsl" // U-43; declares _TerrainPackOrigin
            #include "Shaders/TerrainNoise.hlsl"
            #include "Shaders/TerrainTracks.hlsl"
            #include "Shaders/TerrainSkiLines.hlsl"
            #include "Shaders/TerrainRock.hlsl"
            #include "Shaders/TerrainRockSnow.hlsl" // with TerrainSnowpack.hlsl
            #include "Shaders/TerrainSnow.hlsl"
            #include "Shaders/TerrainForest.hlsl"
            #include "Shaders/TerrainRelief.hlsl"
            #include "Shaders/TerrainPark.hlsl"
            #include "Shaders/TerrainGroomed.hlsl"
            #include "Shaders/TerrainTreeShade.hlsl"
            #include "Shaders/TerrainHorizon.hlsl"
            #include "Shaders/TerrainDetail.hlsl"
            #define FOREST_LO 0.08
            #define FOREST_HI 0.45
            #define FOREST_DRAWN 0.7
            #define FOREST_DRAWN_FAR 0.92
            #define CANOPY_SUN lerp(StandSun(sun.direction.y), BARE_SUN, _ForestBare)
            #define TIMBER_MIX 0.97
            #define COVER_NEAR 300.0
            #define COVER_FULL 600.0
            #define TREE_ASPECT 2.5
            // a leafless stand (_ForestBare 1): a round crown's side over its plan area, (1 - crown base) / (2 crown ratio) for
            // bare hardwood; its crowns let most of the snow show through (BARE_OPACITY), and the sun reaches its twigs;
            // grey-brown twigs (the kit's hardwood twig range, Species.cs, linear) over the snow they never hide whole
            #define BARE_ASPECT 1.2
            #define BARE_SUN 0.8
            #define BARE_SNOW 0.4
            #define BARE_DARK float3(0.147, 0.117, 0.094)
            #define BARE_LIGHT float3(0.227, 0.184, 0.144)
            #define WORN_K 0.45
            #define TRK_BUSY 0.55

            float4 _TerrainTreeRect, _TerrainClump;
            float2 _TerrainSnowLee;
            float _TerrainSnowCover, _TerrainSkied, _TerrainSpring;

            struct A
            {
                float4 pos : POSITION; float3 nor : NORMAL; half4 mask : COLOR; float2 uv : TEXCOORD0; float3 lod : TEXCOORD1;
                float4 mogul : TEXCOORD2; float mogLine : TEXCOORD3; float4 track : TEXCOORD4; float4 expo : TEXCOORD5;
                float lift : TEXCOORD6;
            };
            struct V
            {
                float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 nor : TEXCOORD1; half4 mask : COLOR; float2 uv : TEXCOORD2;
                float3 lod : TEXCOORD3; float4 mogul : TEXCOORD4; float mogLine : TEXCOORD5; float4 track : TEXCOORD6;
                float4 expo : TEXCOORD7;
            };

            V vert(A a)
            {
                V o;
                o.ws = TerrainPos(a.pos.xyz, a.lift);
                o.cs = TransformWorldToHClip(o.ws);
                o.nor = TransformObjectToWorldNormal(a.nor);
                o.mask = a.mask;
                o.uv = a.uv;
                o.lod = a.lod;
                o.mogul = a.mogul;
                o.mogLine = a.mogLine;
                o.track = a.track;
                o.expo = a.expo;
                return o;
            }

            // Unity world to the TS frame (and back for directions: flip z)
            float3 ToTs(float3 ws) { float3 o = _TerrainPackOrigin.xyz; return float3(ws.x + o.x, ws.y + o.z, -(ws.z + o.y)); }

            half3 LevelHue(float l)
            {
                float h = frac(l * 0.137);
                return saturate(abs(frac(h + float3(0, 0.667, 0.333)) * 6 - 3) - 1);
            }

            half4 frag(V i) : SV_Target
            {
                if (_HideSkirts > 0.5 && i.lod.z > 0) discard;
                float3 wp = ToTs(i.ws), cam = ToTs(_WorldSpaceCameraPos);
                float3 ngW = normalize(float3(i.nor.x, i.nor.y, -i.nor.z));
                float dist = length(cam - wp);
                float2 pxy = float2(wp.x, -wp.z);
                float flatL = _TerrainFlat;
                float3 dWpX = ddx(wp), dWpY = ddy(wp);
                float pixM = length(fwidth(wp));
                // the park's jumps: the chunks' normals leave them out, so tilt by their exact slope here (the sim's
                // TerrainEdits.Tilt); the rock and snow-holding tests keep the natural ground's, so a kicker is never a cliff
                FarPixel farPix = FarPixelOf(float2(dWpX.x, -dWpX.z), float2(dWpY.x, -dWpY.z));
                float3 ngN = ngW;
                float2 parkG, parkDir; float3 dye; float parkBuilt, parkLane;
                ParkAt(pxy, float2(dWpX.x, -dWpX.z), float2(dWpY.x, -dWpY.z), parkG, parkBuilt, dye, parkLane, parkDir);
                if (parkBuilt > 0.0)
                {
                    float3 np = float3(ngW.x, -ngW.z, ngW.y); // pack frame
                    float3 tp = normalize(float3(np.x / np.z - parkG.x, np.y / np.z - parkG.y, 1.0));
                    ngW = float3(tp.x, tp.z, -tp.y);
                }

                // classes. U-41's chunks carry the mask on 8 m and finer; TS's chunk build unions it with steep faces
                // (exposure.ts, the threshold easing with the vertex spacing), and coarser chunks take rock and forest from
                // the cover levels: here both per pixel. The scoured ridges and talus aprons need the heights round a vertex,
                // so the chunk build carries them (TerrainExposure): the scour before its forest gate, applied here with the
                // forest this pixel draws, and the talus.
                float3 cov = 0.0;
                TERM_BRANCH if (TERM_ON(TERM_COVER_LEVELS)) cov = coverForest(pxy, dist);
                bool fine = i.lod.y < 8.5;
                float res = i.lod.y;
                float steepLo = 0.68 - 0.022 * log2(max(1.0, res));
                float slope = acos(saturate(ngN.y));
                float steep = smoothstep(steepLo, steepLo + 0.2, slope);
                // groomed park snow is no cliff, however steep a bank it lies on
                steep *= 1.0 - parkLane;
                float vForest = fine ? i.mask.a : cov.x * cov.y;
                // past the resort the relief map says how steep it is, from heights finer than the chunks', and once it decides
                // alone the near rock and scree, whose noise is finer than a pixel there, are not worked out
                float reliefK = 0.0, summerRock = cov.z * cov.y; float4 relief = 0.0;
                TERM_BRANCH if (TERM_ON(TERM_FAR_RELIEF)) reliefK = ReliefShare(pxy, dist);
                [branch] if (reliefK > 0.0) relief = ReliefAt(pxy, float2(dWpX.x, -dWpX.z), float2(dWpY.x, -dWpY.z), summerRock);
                float reliefOwn = 1.0 - reliefK * relief.w; // the share the chunk's own rock and scree keep
                float maskRock = fine ? i.mask.r : cov.z * cov.y, scour = i.expo.x * (1.0 - vForest), scree = max(i.mask.g, 0.9 * i.expo.y);
                float wRockV = RockUnderSnow(wp.y, ngN, i.track.w, slope, steepLo, maskRock, steep, scour, scree) * (reliefOwn > 0.0);
                float wScreeV = scree * (1.0 - wRockV) * (reliefOwn > 0.0);
                float wGroom = max(i.mask.b, parkLane) * (1.0 - wRockV);

                float3 snow = lerp(SNOW_SHADE, SNOW, 0.75) * 0.955; // the perf run's constant mid tone
                TERM_BRANCH if (TERM_ON(TERM_SNOW_TONE)) snow = snowTone(wp, dist, pixM); // ungroomed (TerrainSnow.hlsl)
                // groomed: even snow, corduroy down the run (the old tracks' travel direction on chunks of 4 m and finer, else the
                // smooth vertex normal's fall line), groomer passes; skiing wipes it out, spring sun softens it (FEAT-077)
                float4 cd = 0.0; float3 groomed = GROOMED;
                bool inPark = parkLane > 0.5; // a park lane's corduroy runs along its line
                float2 cordDir = inPark ? float2(parkDir.x, -parkDir.y) : ngW.xz / max(ngW.y, 0.1);
                // where riders all go one way the groomer went it too: the run's axis, not each bump's fall line
                float2 runDir = float2(i.track.x, -i.track.y);
                if (!inPark) cordDir = lerp(cordDir, dot(runDir, cordDir) < 0.0 ? -runDir : runDir, smoothstep(0.3, 0.6, length(runDir)));
                float lines = 1.0; // the groomed lines left: a board or a boot that went over them wiped them out
                [branch] if (wGroom > 0.001)
                {
                #if defined(_SNOW_DEFORM)
                    lines -= SnowDeformWorked(i.ws);
                #endif
                    float passTone = 0.5, seam = 0.0;
                    float cordF = inPark ? CORD_FREQ_PARK : CORD_FREQ;
                    TERM_BRANCH if (TERM_ON(TERM_CORDUROY)) cd = corduroy(wp, dWpX, dWpY, cordDir, cordF, inPark, passTone, seam);
                    else cd = float4(0.0, 0.0, 1.0, 0.0);
                    float cordK = lines * (1.0 - 0.85 * _TerrainSkied) * (1.0 - 0.5 * _TerrainSpring);
                    groomed *= (0.975 + 0.025 * passTone) * (0.97 + 0.03 * cd.x * cordK) * (1.0 - 0.05 * seam * cordK);
                }
                // a tree line's trench: its walls are in their own shade, a cool darker tone (darkest mid-wall, a little on the
                // floor below the banks) instead of shadowed. The depth is the fraction of the mogul input's path, taken against
                // the whole part with slack (an interpolated 2.0 can read 1.99999). Its floor is skied whatever the day.
                float worn = saturate((i.mogul.y - floor(i.mogul.y + 0.02)) / WORN_K);
                float skiedK = max(_TerrainSkied, smoothstep(0.5, 0.9, worn));
                // old tracks where riders go (TerrainTracks), and along a tree line's floor whatever the traffic says. Past
                // TRK_BUSY a busy groomer is scraped smooth rather than more cut up: no more tracks, shallower grooves, a touch
                // greyer and sleeker snow. trk: height (-1..0) and its gradient per m (TS frame x, z), faded, for the normal
                float trackFade = 1.0 - smoothstep(25.0, 70.0, dist);
                float trkDens = max(min(i.track.z, TRK_BUSY), 0.6 * smoothstep(0.5, 0.9, worn));
                float scrape = smoothstep(TRK_BUSY, 0.9, i.track.z) * _TerrainSkied * wGroom;
                float3 trk = 0.0;
                [branch] if (TERM_ON(TERM_OLD_TRACKS) && skiedK > 0.01 && trackFade > 0.0 && trkDens > 0.0)
                    trk = oldTracks(wp.xz, float2(i.track.x, -i.track.y), trkDens, 1.0 + 0.8 * _TerrainSpring)
                        * trackFade * (1.0 - 0.75 * scrape);
                groomed *= (1.0 + 0.035 * trk.x * _TerrainSkied) * (1.0 - 0.025 * scrape);
                snow *= 1.0 + 0.03 * trk.x * skiedK;
                // the day's ski lines, near and far: a groove up close, a thread a pixel wide across the valley
                SkiLineSnow groove = (SkiLineSnow)0;
                TERM_BRANCH if (TERM_ON(TERM_SKI_LINES))
                    groove = SkiLinesAt(pxy, float2(dWpX.x, -dWpX.z), float2(dWpY.x, -dWpY.z), float3(ngW.x, -ngW.z, ngW.y),
                        _MainLightPosition.xzy);
                float wallK = smoothstep(0.04, 0.4, worn) * (1.0 - 0.6 * smoothstep(0.8, 1.0, worn));
                snow *= lerp(1.0, float3(0.8, 0.85, 0.94), 0.6 * wallK);
                // spring snow is wet: warmer and a little darker
                groomed = lerp(groomed, groomed * SPRING_TINT, _TerrainSpring);
                snow = lerp(snow, snow * SPRING_TINT, _TerrainSpring);

                // snow up close: its relief (slope along TS x and z, added to the normal below) and the tone of its hollows;
                // untracked snow is soft lumps and crystals, skied snow broken clods, a groomer fine ribs, ice nearly bare
                float2 closeS = 0.0; float iceK = 0.0;
                float closeK = 1.0 - smoothstep(CLOSE_FROM, CLOSE_FAR, dist);
                [branch] if (closeK > 0.0)
                {
                    float2 dX = dWpX.xz, dY = dWpY.xz;
                    float closeT = 0.0, soft = lerp(1.0, GROOMED_CLOSE, wGroom), lump = 0.0;
                    float cut = max(skiedK * (1.0 - 0.5 * _TerrainSpring), 0.8 * groove.cover);
                    TERM_BRANCH if (TERM_ON(TERM_SNOW_ICE)) iceK = IcePatches(wp, IceShare(pxy, wp.y, ngN, vForest, wGroom)) * closeK;
                    TERM_BRANCH if (TERM_ON(TERM_SNOW_DETAIL))
                    {
                        float3 big = SnowDetail(wp.xz, dX, dY, 3.1, DETAIL_GRAIN);
                        float3 fine = SnowDetailTurned(wp.xz, dX, dY, 0.57, DETAIL_GRAIN);
                        lump = big.z;
                        cut = saturate(cut * (1.25 + 0.7 * lump));
                        closeS = big.xy * (0.2 * (1.0 - 0.8 * wGroom)) + fine.xy * ((0.2 - 0.06 * wGroom) * soft);
                        closeT = (0.025 * big.z) * (1.0 - wGroom) + 0.03 * soft * fine.z;
                        float cutK = cut * (1.0 - 0.75 * wGroom);
                        [branch] if (cutK > 0.02)
                        {
                            float3 clod = SnowDetail(wp.zx, dX.yx, dY.yx, 2.3, DETAIL_CLODS);
                            float3 bits = SnowDetailTurned(wp.xz, dX, dY, 0.83, DETAIL_CLODS);
                            closeS += (clod.yx * 0.5 + bits.xy * 0.32) * cutK;
                            closeT += (0.07 * clod.z + 0.05 * bits.z) * cutK;
                        }
                        [branch] if (iceK > 0.0)
                        {
                            float3 crust = SnowDetail(wp.xz, dX, dY, 2.7, DETAIL_ICE);
                            closeS = lerp(closeS, crust.xy * 0.16, 0.85 * iceK);
                            closeT = lerp(closeT, 0.03 * crust.z, iceK);
                        }
                    }
                    TERM_BRANCH if (TERM_ON(TERM_CORDUROY_RIBS) && wGroom > 0.001 && parkLane <= 0.5)
                    {
                        float2 across;
                        float3 rib = SnowRibs(wp.xz, dX, dY, cordDir, across);
                        float ribK = lines * soft * rib.z * wGroom * (1.0 - 0.6 * iceK) * saturate(1.15 - 0.9 * _TerrainSkied + 0.7 * lump)
                            * (1.0 - 0.5 * _TerrainSpring);
                        closeS += across * (rib.y * ribK);
                        closeT -= 0.16 * (rib.x - 0.3125) * ribK; // the grooves' own shade, about its mean
                    }
                    groomed *= 1.0 + closeT * closeK;
                    snow *= 1.0 + closeT * closeK;
                    groomed = lerp(groomed, ICE_ALBEDO, 0.8 * iceK);
                    snow = lerp(snow, ICE_ALBEDO, 0.8 * iceK);
                    closeS *= closeK;
                }

                // rock and talus poke through the snow: the weight against multi-scale noise. FEAT-236: their surfaces are
                // only worked out where the threshold can pass (the noise moves rock by at most +0.3, talus +0.35)
                float fineOct = 1.0 - smoothstep(60.0, 300.0, dist);
                float edge = 0.025 + 0.1 * smoothstep(150.0, 3000.0, dist);
                float holds = smoothstep(0.5, 0.64, ngN.y);
                float snowShift = _TerrainSnowCover * 0.3 * holds * (1.0 + 0.5 * dot(ngW.xz, _TerrainSnowLee));
                float3 rockN = ngW, rockAlb = 0.0; float rockR = 0.0, rockCov0 = 0.0, rockCov = 0.0;
                [branch] if (wRockV + 0.3 > 0.5 - edge)
                {
                    // with the rock noise off (the perf run), the threshold and the ledges take its mean
                    float bn = 0.5, ledgeN = 0.0;
                    TERM_BRANCH if (TERM_ON(TERM_ROCK_NOISE))
                    {
                        bn = vnoise(wp * 0.09) * 0.5 + vnoise(wp * 0.31 + 3.1) * 0.3 + lerp(0.5, vnoise(wp * 1.1 + 7.7), fineOct) * 0.2;
                        ledgeN = (vnoise(wp * 0.6) - 0.5) * 0.12;
                    }
                    rockAlb = 0.1;
                    TERM_BRANCH if (TERM_ON(TERM_ROCK_SURFACES)) rockAlb = rockSurfaceG(wp, ngW, dist, dWpX, dWpY, rockN, rockR);
                    rockCov0 = smoothstep(0.5 - edge, 0.5 + edge, wRockV + (bn - 0.5) * 0.6);
                    rockCov = smoothstep(0.5 - edge, 0.5 + edge, wRockV + (bn - 0.5) * 0.6 - snowShift);
                    // ledges and benches hold snow, decided by the rock's own detail normal
                    float ledge = smoothstep(lerp(0.8, 0.72, _TerrainSnowCover), lerp(0.93, 0.85, _TerrainSnowCover), rockN.y + ledgeN);
                    rockCov *= 1.0 - 0.9 * ledge;
                }
                [branch] if (reliefK > 0.0) ReliefRock(ReliefRockShare(relief, summerRock, pxy, farPix) * (1.0 - vForest),
                    1.0 - reliefOwn, _TerrainSnowCover, rockAlb, rockR, rockCov0, rockCov);
                snow = lerp(snow, float3(0.97, 0.98, 1.0), 0.7 * saturate(rockCov0 - rockCov)); // newly buried rock is fresh snow
                float3 screeN = ngW, screeAlb = 0.0; float screeR = 0.0, screeCov = 0.0;
                [branch] if (wScreeV * 0.65 + 0.35 > 0.5 - edge)
                {
                    screeAlb = 0.1;
                    TERM_BRANCH if (TERM_ON(TERM_ROCK_SURFACES)) screeAlb = screeSurfaceG(wp, ngW, dist, dWpX, dWpY, screeN, screeR);
                    float bn2 = 0.5;
                    TERM_BRANCH if (TERM_ON(TERM_ROCK_NOISE))
                        bn2 = vnoise(wp * 0.17 + 11.0) * 0.6 + lerp(0.5, vnoise(wp * 0.8 + 5.0), fineOct) * 0.4;
                    screeCov = smoothstep(0.5 - edge, 0.5 + edge, wScreeV * 0.65 + (bn2 - 0.5) * 0.7 - snowShift)
                        * (1.0 - rockCov) * reliefOwn;
                }
                float wSnow = 1.0 - rockCov - screeCov;
                // far off, ungroomed snow over a thin snowpack carries the plants poking through it, in patches
                float vegK = 0.0;
                TERM_BRANCH if (TERM_ON(TERM_PLANTS)) vegK = plantCover(wp, ngW, dist, wGroom, pixM);
                snow = lerp(snow, VEG_COL, vegK);
                float3 base = snow * wSnow + rockAlb * rockCov + screeAlb * screeCov;
                base = lerp(base, groomed, wGroom * wSnow);
                if (!TERM_ON(TERM_PLAIN_BASE)) base = 0.9; // the perf run's plain standard snow
                // U-43 (TS BUG-062): the mogul field colours the snow and tilts the geometric normal (Unity frame); the tilt is
                // added to the detail normal below, and its strength k eases the wrap light and the flat-light pull, as TS
                Light sun = GetMainLight(); // the perf run's shadow lookups off: lit everywhere
                TERM_BRANCH if (TERM_ON(TERM_SHADOW_LOOKUPS)) sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                float3 nMog = normalize(i.nor); half3 baseH = (half3)base;
                float3 sunSide = sun.direction * (1.0 - FlatPull()); // flat light leaves the bumps no sunny side
                float mogK = 0.0;
                TERM_BRANCH if (TERM_ON(TERM_MOGULS)) mogK = MogulShade(i.ws, i.mogul, i.mogLine, wSnow, dist, sunSide, nMog, baseH);
                SoftBumpShade(i.expo.zw, wSnow, sunSide, nMog, baseH); // a busy groomer's afternoon bumps
                base = baseH;
                float3 mogTilt = float3(nMog.x, nMog.y, -nMog.z) - ngN; // TS frame; nMog starts from the vertex's natural normal

                // forest: how much of this ground a viewer sees as canopy (FEAT-154 gap fraction), less what the drawn trees
                // already cover inside their reach; past COVER_NEAR the share comes per pixel from the cover levels (FEAT-153)
                float covK = cov.y * smoothstep(COVER_NEAR, COVER_FULL, dist);
                float forestV = lerp(vForest, cov.x, covK);
                float forestK = lerp(smoothstep(FOREST_LO, FOREST_HI, vForest), smoothstep(0.1, 0.9, cov.x), covK);
                float2 trd = min(pxy - _TerrainTreeRect.xy, _TerrainTreeRect.zw - pxy);
                float treeHere = smoothstep(0.0, 300.0, min(trd.x, trd.y));
                float drawnK = 1.0 - smoothstep(_TerrainTreeReach - 800.0, _TerrainTreeReach, dist);
                float viewMu = clamp(dot(ngW, normalize(cam - wp)), 0.12, 1.0);
                float rho = lerp(FOREST_DRAWN, FOREST_DRAWN_FAR, StemHandover(dist)) * treeHere * drawnK;
                // past the drawn trees the clump impostors carry the canopy, inside the pack's trees or not
                float4 cb = _TerrainClump;
                if (cb.w > 0.5) rho = lerp(rho, cb.z, smoothstep(cb.x - cb.y, cb.x + cb.y, dist) * drawnK);
                float sK = min(forestK, 0.999) * lerp(1.0, BARE_OPACITY, _ForestBare);
                float aspect = lerp(TREE_ASPECT, BARE_ASPECT, _ForestBare);
                float seen = 1.0 - pow(max((1.0 - sK) / (1.0 - rho * sK), 1e-6),
                    CLUMPING * (1.0 + aspect * sqrt(1.0 - viewMu * viewMu)) / viewMu);
                float packCov = covW(pxy, _TerrainCovRect[2]);
                seen *= lerp(1.0, FarCut(cov.x), covK * covW(pxy, _TerrainCovRect[1]) * (1.0 - packCov));
                float past = 1.0 - treeHere * drawnK, fd = past * seen;
                float2 toEye = normalize(cam.xz - wp.xz), grain = 0.0; // the perf run's timber crowns off: none
                TERM_BRANCH if (TERM_ON(TERM_TIMBER_CROWNS) && fd > 0.001) grain = CrownGrain(pxy, float2(toEye.x, -toEye.y), farPix);
                // the pack's own cover holds the runs, whose edges are cut lines; past it the forest thins out as it does
                [branch] if (fd > 0.001)
                    fd = past * lerp(BrokenCover(seen, pxy, wp.y, relief.xy, grain, farPix), seen, packCov);
                [branch] if (fd > 0.001) // FEAT-431: none of it where the ground shows no forest
                {
                    float2 tone = float2(grain.x, StandTone(wp, pxy, relief.xy, farPix));
                    float3 timber = FarNeedles(tone, TreeSnowMean(i.ws.y));
                    [branch] if (_ForestBare > 0.0)
                        timber = lerp(timber, lerp(lerp(BARE_DARK, BARE_LIGHT, saturate(0.5 + tone.x + tone.y)), snow, BARE_SNOW),
                            _ForestBare);
                    base = lerp(base, timber, fd * TIMBER_MIX);
                }
                // the park's dye lines, sprayed on the snow: under the tracks (their own meshes) and the canopy
                base *= lerp(1.0, dye, wSnow * (1.0 - fd));
                baseH = (half3)base; MogulDebug(i.mogul, baseH); base = baseH; // over everything, as TS ?debug=moguls
                float snowW = wSnow * (1.0 - fd);
                // the drawn trees' shadows past the real shadow map: none with light from all round, on the canopy or with the sun down
                float2 treeUV = covUV(pxy, _TerrainTreeMapRect);
                float4 treeG = float4(ddx(treeUV), ddy(treeUV));
                float shadeGate = smoothstep(_TerrainShadeNear.x, _TerrainShadeNear.y, dist);
                float treeShade = 0.0;
                [branch] if (TERM_ON(TERM_TREE_SHADE) && shadeGate > 0.0 && _SunDiffuse < 0.99 && fd < 0.99 && sun.direction.y >= 0.02)
                {
                    float pixGround = max(length(dWpX), length(dWpY));
                    float3 sunTs = float3(sun.direction.x, sun.direction.y, -sun.direction.z);
                    treeShade = treeShadeAt(pxy, length(wp.xz - cam.xz), pixGround, treeG, sunTs)
                        * shadeGate * (1.0 - fd) * (1.0 - _SunDiffuse);
                }
                // normal: drift relief (20, 7 and 3 m; the 20 m octave fades with distance), strong on ungroomed snow
                float reliefN = reliefK;
                float wS = wSnow * (1.0 - 0.85 * wGroom) * (1.0 - parkBuilt) * (1.0 - reliefN); // built snow is shaped smooth
                float3 bump = float3(0.0, 1.0, 0.0);
                [branch] if (TERM_ON(TERM_SNOW_BUMP) && wS > 0.0)
                {
                    float bigK = 1.0 - 0.75 * smoothstep(150.0, 600.0, dist);
                    float2 g = fbm2G(wp.xz * 0.05, pixM * 0.05) * (0.1 * bigK) + fbm2G(wp.xz * 0.14, pixM * 0.14) * 0.154;
                    [branch] if (pixM * 0.35 < 1.0) g += fbm2G(wp.xz * 0.35, pixM * 0.35) * 0.175 * (1.0 - smoothstep(0.5, 1.0, pixM * 0.35));
                    bump = normalize(float3(-g.x, 1.0, -g.y));
                }
                float3 t = normalize(cross(ngW, float3(0.0, 0.0, 1.0))), b = cross(t, ngW); // t about east, b about south
                float3 nn = normalize(lerp(ngW, normalize(t * bump.x + ngW * bump.y + b * bump.z), 0.8 * wS));
                if (wGroom > 0.001) // cd is zero off groomers (and its direction with it)
                {
                    float3 across = float3(cd.z, 0.0, cd.w);
                    across = normalize(across - ngW * dot(across, ngW));
                    float cordN = (parkLane > 0.5 ? CORD_N_PARK : 0.15) * lines * wGroom * wSnow * (1.0 - 0.85 * _TerrainSkied)
                        * (1.0 - 0.5 * _TerrainSpring);
                    nn = normalize(nn - across * cd.y * cordN);
                }
                // skied snow: the tracks' grooves (2.5 cm deep) dent it; chop (lumpy, cut-up powder) roughens the ungroomed
                // snow, less in spring when it has melted smooth, and a busy groomer's loose snow is pushed to its edges
                [branch] if (skiedK > 0.01)
                {
                    float3 tg = float3(trk.y, 0.0, trk.z) * 0.025 * skiedK * wSnow;
                    nn = normalize(nn - (tg - nn * dot(tg, nn)));
                    float sides = smoothstep(TRK_BUSY, 0.9, i.track.z) * _TerrainSkied
                        * smoothstep(0.1, 0.35, wGroom) * (1.0 - smoothstep(0.55, 0.9, wGroom));
                    float chop = skiedK * (1.0 - 0.7 * _TerrainSpring) * min(wS + 0.5 * sides * wSnow, 1.0)
                        * (1.0 - smoothstep(40.0, 120.0, dist));
                    [branch] if (TERM_ON(TERM_CHOP) && chop > 0.0)
                    {
                        // TS's chop height fbm2(q 0.9) 0.35 + fbm2(q 2.2) 0.15, its slope from the analytic gradients
                        float2 cg = fbm2G(wp.xz * 0.9, pixM * 0.9) * 0.315 + fbm2G(wp.xz * 2.2, pixM * 2.2) * 0.33;
                        float3 cb = normalize(float3(-cg.x, 1.0, -cg.y));
                        nn = normalize(lerp(nn, normalize(t * cb.x + nn * cb.y + b * cb.z), 0.6 * chop));
                    }
                }
                float3 tc = float3(closeS.x, 0.0, closeS.y) * wSnow;
                nn = normalize(nn - (tc - nn * dot(tc, nn)));
                float lineK = wSnow * (1.0 - 0.4 * wGroom); // packed snow takes a shallower track, and a line goes on across it
                float3 lt = float3(groove.rise.x, 0.0, -groove.rise.y) * lineK;
                nn = normalize(nn - (lt - nn * dot(lt, nn)));
                nn = normalize(nn + mogTilt);
            #if defined(_SNOW_DEFORM)
                float3 nU = SnowDeformTilt(i.ws, float3(nn.x, nn.y, -nn.z), wSnow); // U-49's sag slope, in the Unity frame
                nn = float3(nU.x, nU.y, -nU.z);
            #endif
                nn = normalize(nn * max(wSnow, 1e-3) + rockN * rockCov + screeN * screeCov);
                nn = normalize(lerp(nn, ReliefNormal(relief, ngW), reliefN));
                nn = normalize(nn + float3(toEye.x, 0.0, toEye.y) * (FAR_CROWN_SIDE * fd * lerp(1.0, BARE_OPACITY, _ForestBare)));
                nn = normalize(lerp(nn, float3(0.0, 1.0, 0.0), 0.6 * FlatPull() * wSnow * (1.0 - 0.6 * mogK))); // flat light loses the snow's shape
                float rough = lerp(0.9 * lerp(0.6, 1.1, flatL) * (1.0 - 0.2 * scrape) * wSnow
                    + rockR * rockCov + screeR * screeCov, 1.0, fd);
                rough = lerp(rough, 0.25, iceK * snowW);

                // baked sky visibility (a contrast curve, faded out by 5 km as TS's per-vertex ao) and shade under the canopy
                float sky = 1.0;
                TERM_BRANCH if (TERM_ON(TERM_SKY_VISIBILITY)) sky = skyVisibility(pxy, dist);
                float aoT = sky * (1.0 - 0.28 * lerp(1.0, BARE_OPACITY, _ForestBare) * forestV * (1.0 - fd));

                // lighting (Unity frame): sun with wrap and subsurface on snow (FEAT-047), GGX sheen, glints; hemisphere fill
                float3 n = float3(nn.x, nn.y, -nn.z), v = normalize(_WorldSpaceCameraPos - i.ws);
                // crystals sparkle most on untracked snow; plants and wet spring snow do not, nor does snow in flat light
                float glintW = snowW * smoothstep(32.0, 12.0, dist) * (1.0 - 0.6 * wGroom) * (1.0 - vegK)
                    * (1.0 - 0.6 * _TerrainSpring) * saturate(1.0 - 2.0 * flatL);
                float glint = 0.0;
                [branch] if (TERM_ON(TERM_GLINTS) && glintW > 0.01)
                {
                    float3 hv = normalize(sun.direction + v);
                    glint = SnowSparkle(wp.xz, dWpX.xz, dWpY.xz, float2(hv.x, -hv.z) / max(hv.y, 0.1) - nn.xz / max(nn.y, 0.1));
                }
                SnowSurface s;
                s.n = n; s.albedo = base; s.rough = rough; s.ao = aoT;
                s.open = SkyLeft(i.ws, pxy, float3(ngN.x, ngN.y, -ngN.z), forestV);
                s.snow = snowW; s.shade = wSnow;
                s.wrap = WRAP * (1.0 - 0.6 * mogK);
                s.sunKeep = lerp(1.0, CANOPY_SUN, fd) * (1.0 - 0.85 * treeShade);
                s.glint = glintW * glint * 9.0;
                s.ice = iceK * snowW;
                s.sun = 1.0;
                TERM_BRANCH if (TERM_ON(TERM_MOUNTAIN_SHADE)) s.sun = MountainSnow(i.ws);
                lineK *= 1.0 - fd;
                s.sun *= 1.0 - groove.shade * lineK * (1.0 - _SunDiffuse) * float2(1.0, 0.7);
                s.ao *= 1.0 - SKI_LINE_SKY * groove.cover * lineK;
                float3 c = SnowLight(s, sun, v, i.ws);

                if (_LevelTint > 0.5)
                {
                    c = c * 0.5 + LevelHue(i.lod.x) * 0.5;
                    float2 gq = i.uv * 32, w = fwidth(gq);
                    float2 q = abs(frac(gq + 0.5) - 0.5) / max(w, 1e-5);
                    c *= lerp(0.55, 1, saturate(min(q.x, q.y))); // quad grid
                    float2 e = min(i.uv, 1 - i.uv) / max(fwidth(i.uv), 1e-6);
                    c = lerp((float3)0, c, saturate(min(e.x, e.y) - 0.5)); // chunk border, dark
                }
                return half4(c, 1); // linear light, no fog or haze: the atmosphere pass (U-56) adds those and tone maps
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 vert(float4 pos : POSITION, float3 nor : NORMAL) : SV_POSITION
            {
                float4 cs = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(pos.xyz), TransformObjectToWorldNormal(nor), _LightDirection));
#if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
#else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
#endif
                return cs;
            }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }

        // the depth prepass URP runs when a feature needs normals (none does today): without this pass the terrain
        // was missing from _CameraDepthTexture (U-56's report; a Lit cube showed, the terrain read the far plane)
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile _ _SNOW_DEFORM
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            struct V { float4 cs : SV_POSITION; float3 nor : TEXCOORD0; float skirt : TEXCOORD1; };
            V vert(float4 pos : POSITION, float3 nor : NORMAL, float3 lod : TEXCOORD1, float lift : TEXCOORD6)
            {
                V o; o.cs = TransformWorldToHClip(TerrainPos(pos.xyz, lift)); o.nor = TransformObjectToWorldNormal(nor); o.skirt = lod.z;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                if (_HideSkirts > 0.5 && i.skirt > 0) discard;
                float3 n = normalize(i.nor);
            #if defined(_GBUFFER_NORMALS_OCT)
                return half4(PackFloat2To888(saturate(PackNormalOctQuadEncode(n) * 0.5 + 0.5)), 0);
            #else
                return half4(n, 0);
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _SNOW_DEFORM
            struct V { float4 cs : SV_POSITION; float skirt : TEXCOORD0; };
            V vert(float4 pos : POSITION, float3 lod : TEXCOORD1, float lift : TEXCOORD6)
            {
                V o; o.cs = TransformWorldToHClip(TerrainPos(pos.xyz, lift)); o.skirt = lod.z; return o;
            }
            // URP may render the depth texture as a colour target (a depth prepass, MSAA): the colour must be the depth, as
            // URP's own DepthOnlyFragment returns; "return 0" left _CameraDepthTexture at the far plane (U-56's report)
            float frag(V i) : SV_Target { if (_HideSkirts > 0.5 && i.skirt > 0) discard; return i.cs.z; }
            ENDHLSL
        }
    }
}
