// What a cutter and a day's riding leave on a halfpipe's wall (ParkPipe.shader), worked out in metres on the unrolled pipe.
// From photos of LAAX's pipe, Breckenridge's and two others' under event lights: each pass of the cutter bows down the hill
// and keeps its own tone; its teeth groove the wall and chatter across it; boards scrape long arcs down to blue ice; crumbs
// lie where the wall starts. Each part fades to its mean before a pixel reaches its size, the broad ones last, so the wall
// keeps some form far off and nothing shimmers. Needs TerrainPark.hlsl.
#ifndef SBA_PARK_PIPE_SNOW
#define SBA_PARK_PIPE_SNOW

// the cutter: its teeth's grooves and its chatter (m apart, and how far they lean the surface), a pass's width, and how far
// down the hill a pass has bowed by the lip (m)
#define CUT_EVERY 0.24
#define CUT_LEAN 0.13
#define CHATTER_EVERY 0.13
#define CHATTER_LEAN 0.09
#define PASS_EVERY 1.9
#define PASS_BOW 1.6
// its arm's seam under the lip (m)
#define SEAM_UNDER 1.2
// crumbs: how far they lean the surface, on the wall and where it starts, and how far up the wall that is (m)
#define CRUMB_LEAN 0.06
#define FOOT_LEAN 0.3
#define FOOT_LONG 1.7

struct PipeSnowLook
{
    float2 lean;  // the surface's slope down the pipe and up the wall
    float relief; // its height, about -1..1: hollows see less light than ridges
    float tone;   // the snow's own tone, 1 the groomed snow's
    float ice;    // 0..1 scraped to blue ice
};

// 1 while a pixel of `pix` m is well under a pattern `every` m apart, 0 before it can shimmer
float PipeFine(float pix, float every) { return 1.0 - smoothstep(0.15, 0.42, pix / every); }

// at `s` m down the pipe and `u` along its curve from the middle, `up` 0..1 up the wall of `wallLong` m; pix the pixel in m
PipeSnowLook PipeWall(float s, float u, float up, float wallLong, float under, float side, float2 pix)
{
    PipeSnowLook o;
    float w = up * wallLong;
    float sc = s - PASS_BOW * up * up + side * 13.7;
    float2 pc = float2(pix.x + pix.y * 2.0 * PASS_BOW * up / wallLong, pix.y);

    // the cutter's passes
    float at = sc / PASS_EVERY, cell = floor(at), in01 = at - cell;
    float own = ParkHash(float2(cell, side + 1.0)), next = ParkHash(float2(cell + (in01 < 0.5 ? -1.0 : 1.0), side + 1.0));
    float rim = min(in01, 1.0 - in01) * PASS_EVERY, passFar = PipeFine(pc.x, 2.0 * PASS_EVERY);
    own = lerp(0.5, lerp(0.5 * (own + next), own, smoothstep(0.0, 0.08 + pc.x, rim)), passFar);
    float ledge = exp(-rim * rim / 0.0025) * PipeFine(pc.x, 0.3);
    o.tone = 0.95 + 0.07 * (own - 0.5) + 0.07 * (ParkNoise(float2(sc / 0.6, w / 6.0), pc / float2(0.6, 6.0)) - 0.5);

    // its teeth, deepest near the lip and worn away in patches
    float worn = ParkNoise(float2(sc / 2.3, w / 1.4), pc / float2(2.3, 1.4));
    float toothK = lerp(0.4, 1.0, up) * smoothstep(0.15, 0.6, worn) * PipeFine(pc.x, CUT_EVERY), toothS, toothC;
    sincos(TWO_PI * (sc + 0.10 * ParkNoise(float2(sc / 0.8, w / 3.0), pc / float2(0.8, 3.0))) / CUT_EVERY, toothS, toothC);
    // its chatter: short ripples across a pass, on some of them, thickest low on the wall
    float chatK = smoothstep(0.50, 0.72, ParkNoise(float2(at * 0.9 + 5.0, w / 2.6 + 31.0), pc / float2(PASS_EVERY, 2.6)))
        * smoothstep(0.35, 0.6, ParkNoise(float2(sc / 0.7, w / 0.5), pc / float2(0.7, 0.5)))
        * (1.0 - 0.6 * up) * PipeFine(pc.y + 0.3 * pc.x, CHATTER_EVERY), chatS, chatC;
    sincos(TWO_PI * (w + 0.3 * sc + 0.12 * ParkNoise(float2(sc / 0.25, w / 0.9), pc / float2(0.25, 0.9))) / CHATTER_EVERY, chatS, chatC);
    toothK *= 1.0 - 0.85 * chatK; // where it chatters the teeth's grooves are torn out
    o.lean = float2(toothC * toothK * CUT_LEAN + chatC * chatK * CHATTER_LEAN * 0.3, chatC * chatK * CHATTER_LEAN);
    o.relief = 0.3 * toothS * toothK + 0.2 * chatS * chatK - 0.25 * ledge;

    // glazed patches, long across the pipe's line where riders own most
    o.ice = 0.55 * smoothstep(0.50, 0.74, ParkNoise(float2(s / 6.0, w / 1.7 + 23.0 + side * 9.0), pix / float2(6.0, 1.7)) * 0.65
        + ParkNoise(float2(s / 1.1, w / 0.5 + 5.0), pix / float2(1.1, 0.5)) * 0.35);

    // boards' lines: arcs that leave the flat on a slant and turn up the wall, or come back down it, each scraped its own width
    float2 reach = float2(3.0, 5.2), every = float2(3.1, 4.3);
    [unroll] for (int k = 0; k < 2; k++)
    {
        float dir = k == 1 ? -1.0 : 1.0, left = 1.0 - up;
        float q = (s - dir * reach[k] * (1.0 - left * left)) / every[k] + side * 5.3, c = floor(q);
        float4 h = float4(ParkHash(float2(c, 20.0 + k)), ParkHash(float2(c, 30.0 + k)), ParkHash(float2(c, 40.0 + k)),
            ParkHash(float2(c, 50.0 + k)));
        float slope = 2.0 * reach[k] * left / wallLong, flatten = rsqrt(1.0 + slope * slope);
        float d = (q - c - 0.5 - 0.5 * (h.x - 0.5)) * every[k] * flatten, pd = (pix.x + slope * pix.y) * flatten;
        float half = lerp(0.035, 0.13, h.y * h.y) * lerp(1.5, 0.7, up), wide = max(half, 0.5 * pd);
        float from = 0.45 * h.z - 0.15, to = from + 0.4 + 0.6 * h.w;
        float run = smoothstep(from, from + 0.12, up) * smoothstep(to, to - 0.25, up) * step(0.25, h.w);
        float cover = smoothstep(wide + 0.02 + 0.5 * pd, wide - 0.02 - 0.5 * pd, abs(d)) * half / wide * run;
        float scrape = 0.6 * ParkNoise(float2(d / 0.05, w / 1.6 + c), float2(pd / 0.05, pix.y / 1.6))
            + 0.4 * ParkNoise(float2(d / 0.3 + c, w / 0.35), float2(pd / 0.3, pix.y / 0.35));
        float lip = exp(-(abs(d) - half) * (abs(d) - half) / 0.0012) * run * PipeFine(pd, 0.2);
        o.ice = max(o.ice, 0.75 * cover * smoothstep(0.15, 0.75, scrape));
        o.lean.x += sign(d) * (lip * 0.25 - cover * PipeFine(pd, 0.2) * 0.07);
        o.relief += 0.4 * lip - cover * (0.15 + 0.3 * scrape);
        o.tone += 0.03 * lip;
    }

    // crumbs, everywhere a little, and thick where neither the cutter nor the groomer finishes the snow
    float strip = 1.0 - smoothstep(0.3, 1.0, (w - 0.5 * ParkNoise(float2(s / 0.9, side), pix.xx / 0.9)) / FOOT_LONG);
    float2 g = float2(s, w) / 0.055, gf = pix / 0.055, b = float2(s, w) / 0.13 + 40.0, bf = pix / 0.13, big = 0.0;
    float2 fine = float2(ParkNoise(g, gf), ParkNoise(g + 31.5, gf)) - 0.5;
    [branch] if (strip > 0.0) big = float2(ParkNoise(b, bf), ParkNoise(b + 31.5, bf)) - 0.5;
    o.lean *= 1.0 - 0.8 * strip;
    o.lean += lerp(CRUMB_LEAN * fine * 2.0, FOOT_LEAN * (fine + big), strip);
    o.relief = lerp(o.relief, 0.5 * (fine.x + big.y), strip) + 0.15 * fine.x * (1.0 - strip);
    o.ice *= 1.0 - strip;

    float edge = under - SEAM_UNDER - 0.12 * (ParkNoise(float2(s / 3.0, side), pix / 3.0) - 0.5);
    o.relief -= exp(-edge * edge / 0.0016) * saturate(0.05 / pix.y);
    return o;
}

#endif
