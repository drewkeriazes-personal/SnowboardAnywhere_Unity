// A built wall's windows, corner trim, logs and railings, worked out from its uv (metres: u from its left end, v over the
// ground) and its grid (World/Built/Facade.cs), so a whole wall is two triangles. Every edge is filtered by the pixel's own
// size, so nothing shimmers far off. Written in what HLSL and OSL share: tools/built/preview.py compiles this same file.
#ifndef SA_FACADE_INCLUDED
#define SA_FACADE_INCLUDED

struct FacadeLook
{
    float3 albedo;
    float roughness;
    float3 glow;   // light from inside
    float covered; // how far the wall's own relief is hidden under trim or a pane
    float glass;
    float bulge;   // how far the wall's normal leans up (a log's round)
    float hole;    // 1: see through, between a railing's boards
};

// the share of a pixel `f` wide at x that lies between a and b
float FacadeSpan(float x, float f, float a, float b)
{
    return clamp((min(x + f * 0.5, b) - max(x - f * 0.5, a)) / f, 0.0, 1.0);
}

float FacadeRandom(float a, float b, float c)
{
    float s = sin(a * 12.9898 + b * 78.233 + c * 37.719) * 43758.5453;
    return s - floor(s);
}

// `fu`, `fv`: a pixel's size on the wall (m). bay, high, code, ends: the grid. `view` and `sun`: the ways to the eye and the
// light as (right along the wall, up, out of it). `dusk`: 0 by day to 1. `deep`: 0 draws the panes flat on the wall.
// trim, sash, leaf: the surrounds and corners, the window frames, the shutters and doors
FacadeLook FacadeAt(float3 wall, float roughness, float u, float v, float pixelU, float pixelV, float bay, float high, float code,
    float ends, float logs, float viewU, float viewY, float viewN, float sunU, float sunY, float sunN, float dusk, float deep,
    float3 trim, float3 sash, float3 leaf)
{
    FacadeLook o;
    o.albedo = wall;
    o.roughness = roughness;
    o.glow = wall * 0.0;
    o.covered = 0.0;
    o.glass = 0.0;
    o.bulge = 0.0;
    o.hole = 0.0;
    float fu = max(pixelU, 0.0005), fv = max(pixelV, 0.0005);
    float corner = floor(code / 256.0), kind = code - 16.0 * floor(code / 16.0);
    float count = floor(ends / 32.0), seed = ends - 32.0 * count;

    if (kind > 5.5 && kind < 6.5)
    {
        // a balcony's front: upright boards 11 cm wide with 6 cm between them, under a rail
        float at = u - 0.17 * floor(u / 0.17);
        float gap = lerp(FacadeSpan(at, fu, 0.11, 0.17), 0.35, smoothstep(0.06, 0.17, fu)) * FacadeSpan(v, fv, 0.15, high - 0.14);
        o.hole = gap > 0.5 && fu < 0.05 ? 1.0 : 0.0;
        o.albedo = wall * (1.0 - 0.75 * gap);
        return o;
    }

    if (logs > 0.5)
    {
        // round logs 28 cm high, pale chinking between them
        float t = v / 0.28;
        t = (t - floor(t)) * 0.28;
        float seen = 1.0 - smoothstep(0.08, 0.24, fv);
        float chink = lerp(0.125, FacadeSpan(t, fv, 0.0, 0.035), seen);
        o.bulge = (t / 0.28 - 0.55) * 1.4 * seen * (1.0 - chink);
        o.albedo = lerp(wall, wall * 0.4 + float3(0.12, 0.11, 0.095), chink);
    }

    if (corner > 0.5)
    {
        // boards (1) or quoins (2) up both ends of the wall
        float row = floor(v / 0.42);
        float wide = corner < 1.5 ? 0.16 : (row - 2.0 * floor(row * 0.5) < 0.5 ? 0.52 : 0.36);
        float seam = corner < 1.5 ? 0.0 : FacadeSpan(v - 0.42 * row, fv, 0.0, 0.03);
        float edge = clamp(FacadeSpan(u, fu, -1.0, wide) + FacadeSpan(u, fu, count * bay - wide, count * bay + 1.0), 0.0, 1.0);
        edge *= FacadeSpan(v, fv, 0.0, 1000.0);
        o.albedo = lerp(o.albedo, trim * (1.0 - 0.35 * seam), edge);
        o.covered = edge;
    }
    if (kind < 0.5 || v < 0.0) return o;

    float i = floor(u / bay), k = floor(v / high);
    float x = u - (i + 0.5) * bay, y = v - k * high;

    // the opening's half width, its foot and head over the floor (Facade.Opening has the same), its frame, the post in its
    // middle, the panes in its height and the surround's width
    float halfWide = 0.62, lo = 0.85, hi = 2.4, frame = 0.075, post = 0.05, rows = 3.0, around = 0.15, bar = 0.018, door = 0.0;
    if (kind > 1.5 && kind < 2.5)
    {
        halfWide = min(0.95, 0.5 * bay - 0.4);
        lo = 0.6;
        hi = 2.55;
        rows = 2.0;
        door = k < 0.5 && count > 3.5 && i > floor(count * 0.5) - 0.5 && i < floor(count * 0.5) + 0.5 ? 1.0 : 0.0;
        if (door > 0.5) { halfWide = min(halfWide, 0.85); lo = 0.02; }
    }
    else if (kind > 2.5 && kind < 3.5) { halfWide = 0.46; lo = 0.75; hi = 2.35; rows = 2.0; post = 0.0; around = 0.13; bar = 0.033; }
    else if (kind > 3.5 && kind < 4.5) { halfWide = 0.45; lo = 1.05; hi = 2.05; rows = 2.0; around = 0.11; }
    else if (kind > 6.5) { halfWide = 0.5 * bay - 0.6; lo = 0.45; hi = 9.0; rows = 2.0; post = 0.07; around = 0.2; }
    hi = min(hi, high - 0.42);
    float tall = max(hi - lo, 0.1), shutters = kind > 4.5 && kind < 5.5 ? 1.0 : 0.0;

    // where a pixel nears the size of a bay the wall is its own mean colour, by the parts' areas
    float mean = max(smoothstep(0.35, 0.9, fu / bay), smoothstep(0.35, 0.9, fv / high));

    // most of a wall is the plain wall between windows, and nothing below reaches it
    float beside = halfWide + (shutters > 0.5 ? 0.58 : around);
    if (mean <= 0.0 && (abs(x) - 0.5 * fu >= beside || y + 0.5 * fv <= lo - 0.18 || y - 0.5 * fv >= hi + 0.2))
    {
        o.roughness = lerp(roughness, 0.75, o.covered);
        o.bulge *= 1.0 - o.covered;
        return o;
    }

    float pick = FacadeRandom(i, k, seed), other = FacadeRandom(i + 17.0, k + 5.0, seed);
    float shareOpen = 2.0 * halfWide * tall / (bay * high);
    float shareTrim = 2.0 * (halfWide + around) * (tall + 0.3) / (bay * high) - shareOpen;
    float3 dark = float3(0.012, 0.017, 0.022);
    float3 seenFar = o.albedo * (1.0 - shareOpen - shareTrim) + trim * shareTrim + (dark * 0.7 + sash * 0.3) * shareOpen;

    // the surround, and the sill's shadow on the wall under it
    float reach = shutters > 0.5 ? around * 0.4 : around;
    float surround = FacadeSpan(x, fu, -halfWide - reach, halfWide + reach) * FacadeSpan(y, fv, lo - 0.1, hi + 0.2);
    float under = FacadeSpan(x, fu, -halfWide - reach, halfWide + reach) * FacadeSpan(y, fv, lo - 0.18, lo - 0.1) * (1.0 - door);
    float3 c = lerp(o.albedo * (1.0 - 0.35 * under), trim, surround);
    if (shutters > 0.5)
    {
        float side = FacadeSpan(abs(x), fu, halfWide + reach, halfWide + 0.58) * FacadeSpan(y, fv, lo - 0.05, hi + 0.05);
        float slat = y / 0.09 - floor(y / 0.09);
        c = lerp(c, leaf * (1.0 - 0.35 * lerp(slat, 0.5, smoothstep(0.02, 0.06, fv))), side);
        surround = max(surround, side);
    }

    // the pane stands back in the wall: where this eye ray meets its plane
    float back = 0.09 * deep, away = back / max(viewN, 0.12);
    float px = x - viewU * away, py = y - viewY * away;
    float open = FacadeSpan(x, fu, -halfWide, halfWide) * FacadeSpan(y, fv, lo, hi);
    float pane = FacadeSpan(px, fu, -halfWide, halfWide) * FacadeSpan(py, fv, lo, hi);
    c = lerp(c, trim * 0.3, open);

    // clear glass between the frame, the post and the bars
    float gv = FacadeSpan(py, fv, lo + frame, hi - frame);
    for (float r = 1.0; r < rows; r += 1.0) gv -= FacadeSpan(py, fv, lo + r * tall / rows - bar, lo + r * tall / rows + bar);
    if (door > 0.5) gv = FacadeSpan(py, fv, lo + 1.1, hi - 0.16);
    float glass = FacadeSpan(abs(px), fu, post, halfWide - frame * (1.0 + door)) * clamp(gv, 0.0, 1.0);

    // the wall's own shadow on the frame and on a blind
    float cast = back / max(sunN, 0.05);
    float sunlit = FacadeSpan(px + sunU * cast, fu + 0.02, -halfWide, halfWide) * FacadeSpan(py + sunY * cast, fv + 0.02, lo, hi);
    float shade = deep > 0.5 && sunN > 0.0 ? 0.55 + 0.45 * sunlit : 0.8;
    float3 room = other < 0.2 ? float3(0.17, 0.155, 0.13) * shade * (0.75 + 0.25 * (py - lo) / tall) : dark * (0.6 + other);
    float3 wood = door > 0.5 ? leaf : sash;
    c = lerp(c, lerp(wood * shade, room, glass), open * pane);

    // about a third of the rooms have their lights on, some brighter than others
    float3 lamp = float3(0.95, 0.5, 0.19) * dusk;
    float on = pick > 0.66 || door > 0.5 ? (0.4 + 0.6 * other) * (0.7 + 0.3 * (hi - py) / tall) : 0.0;
    float clear = glass * open * pane;
    o.glow = lerp(lamp * (on * clear), lamp * (0.24 * shareOpen), mean);
    o.albedo = lerp(c, seenFar, mean);
    o.covered = max(o.covered, max(surround, open)) * (1.0 - mean);
    o.glass = clear * (1.0 - mean);
    o.roughness = lerp(lerp(roughness, 0.75, o.covered), 0.05, o.glass);
    o.bulge *= 1.0 - o.covered;
    return o;
}
#endif
