// The park's jumps per pixel (JumpShape.Pack's table, filled by TerrainLod): their exact slope, so a lip, a knuckle and
// the shoulders stay crisp where the chunks' 1 m vertex normals would round them over two metres (the chunks leave these
// edits out of their normals); the dye park crews spray: across the lip and the knuckle, so the shape
// reads in flat light, down the run-up to a rail or box, and beside a run-in where its speed check is; and the groomed
// lane each jump sits in, its in-run included.
#ifndef SBA_TERRAIN_PARK
#define SBA_TERRAIN_PARK

#define PARK_MAX 32 // TerrainLod.ParkMax
#define PARK_ROWS 15 // JumpShape.PackedLength / 4
#define PARK_PIECES 9 // JumpProfile.Pieces
// the tilt fades in over the bottom of the built snow (m of height): the drawn foot is the 1 m mesh's, so a hard switch
// to the exact slope along the exact foot would draw the mesh's triangles as a saw edge
#define PARK_FOOT 0.25
// the edges' radii (m): the kicker's, and the deck's and the landing's (JumpShape.KickerShoulder, DeckShoulder)
#define PARK_KICKER_SHOULDER 0.5
#define PARK_DECK_SHOULDER 0.8
// the sides and the takeoff's back are pushed snow, not groomed: how far their lumps lean the surface (slope) and how
// wide they are (m)
#define PARK_BACK 2 // the takeoff's back in JumpProfile's pieces
#define PARK_LUMP 0.3
#define PARK_LUMP_SIZE 1.1
// how fast the landing widens past the knuckle (m of half width per m along: JumpShape.LandingFan)
#define PARK_FAN 0.12
// the groomed lane's soft edge (m)
#define PARK_LANE_EDGE 1.5
// sprayed snow dye: what a full coat lets through of white snow (linear), the mid blue race and park crews use
#define PARK_DYE float3(0.025, 0.21, 0.6)

// spray: how far a band's edge wanders (share of its half width), how far droplets fall past it (m), and the sprayed
// strokes' half width, length and spacing down a jib's run-up (m)
#define SPRAY_WANDER 0.45
#define SPRAY_OVER 0.16
#define STROKE_HALF 0.09
#define STROKE_LONG 1.9
#define STROKE_EVERY 2.7
// the speed check's ticks: from the kicker's side out this far (m)
#define TICK_FROM 0.4
#define TICK_LONG 1.8
// no mark on a run-in lies farther than this from the line (m): the widest kicker's half, its tick and a margin
#define PARK_MARK_SIDE 7.0

float4 _ParkJumps[PARK_MAX * PARK_ROWS];
float _ParkJumpCount;

// height gained over u m of a piece whose grade starts at a (radians) and changes k radians a metre (JumpShape.Rise)
float ParkRise(float a, float k, float u)
{
    if (abs(k) < 1e-6) return tan(a) * u;
    return (log(cos(a)) - log(cos(a + k * u))) / k;
}

// precise: two cells must get one value for the corner they share, and the compiler's own reordering rounds them apart
float ParkHash(float2 p)
{
    precise float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    precise float h = frac((q.x + q.y) * q.z);
    return h;
}

// value noise 0..1 with one cell a unit, faded to its mean as a pixel grows from half a cell to a whole one, so it never
// shimmers; `pix` is the pixel in cells along each axis
float ParkNoise(float2 p, float2 pix)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float v = lerp(lerp(ParkHash(i), ParkHash(i + float2(1, 0)), f.x), lerp(ParkHash(i + float2(0, 1)), ParkHash(i + 1.0), f.x), f.y);
    return lerp(v, 0.5, smoothstep(0.5, 1.0, max(pix.x, pix.y)));
}

// a sprayed band `d` m from its middle and w its half width: at st (m along the line and across it), with a pixel of `pix`
// m the same two ways and `pd` across the band. Can paint, not a decal: the edge wanders and is soft, droplets fall past
// it, the coat is patchy. Far off it is a clean anti-aliased line of the same mean strength. x the cover, y the coat there.
float2 ParkSpray(float d, float w, float2 st, float2 pix, float pd)
{
    d = abs(d);
    if (d > w * (1.0 + SPRAY_WANDER) + SPRAY_OVER + pd) return 0.0;
    float wander = ParkNoise(st / 0.55, pix / 0.55) * 0.65 + ParkNoise(st / 0.16 + 17.0, pix / 0.16) * 0.35;
    float hw = w * (1.0 + SPRAY_WANDER * (2.0 * wander - 1.0));
    float we = max(hw, 0.5 * pd), soft = max(0.45 * w, 0.5 * pd);
    float cover = (1.0 - smoothstep(we - soft, we + soft, d)) * (hw / we);
    float coat = ParkNoise(st / 0.42 + 41.0, pix / 0.42) * 0.4 + ParkNoise(st / 0.13 + 7.0, pix / 0.13) * 0.35
        + ParkNoise(st / 0.03, pix / 0.03) * 0.25;
    float mist = saturate(1.0 - (d - hw) / SPRAY_OVER) * smoothstep(0.55, 0.85, ParkNoise(st / 0.018, pix / 0.018));
    cover = saturate(cover + 0.5 * mist * mist * (1.0 - smoothstep(0.02, 0.06, pd)));
    return float2(cover, lerp(0.35, 1.05, coat));
}

// what boards leave of the paint where they cross it: scrubbed into streaks along the line, thin in its middle and full at
// its sides; `mid` is 1 on the line and 0 at the sides
float ParkWear(float2 st, float2 pix, float mid)
{
    float2 cell = float2(1.3, 0.24), fine = float2(0.7, 0.07), hair = float2(0.35, 0.025);
    float streak = ParkNoise(st / cell, pix / cell) * 0.4 + ParkNoise(st / fine + 9.0, pix / fine) * 0.35
        + ParkNoise(st / hair + 3.0, pix / hair) * 0.25;
    return 1.0 - 0.85 * mid * smoothstep(0.25, 0.7, streak);
}

// white snow through a coat of dye: it soaks in, so a thin coat is pale blue and a thick one deep (Beer-Lambert)
float3 ParkTint(float2 spray) { return lerp(1.0, pow(PARK_DYE, spray.y), saturate(spray.x)); }

// the drop d m out past the top's edge: a roll of radius r to the wall's slope k, then the wall (JumpShape.Side); dd, dk
// and dr its change with d, k and r
float ParkSide(float d, float k, float r, out float dd, out float dk, out float dr)
{
    dd = 0.0; dk = 0.0; dr = 0.0;
    if (d <= 0.0) return 0.0;
    if (d < r * k) { dd = d / r; dr = -d * d / (2.0 * r * r); return d * d / (2.0 * r); }
    dd = k; dk = d - r * k; dr = -0.5 * k * k;
    return d * k - 0.5 * r * k * k;
}

// the slope of the lumps a cat leaves on the sides it pushes up, -1..1 each way: two sizes of soft clods
float2 ParkLumps(float2 p, float2 pix)
{
    float2 o = 0.0;
    float cell = PARK_LUMP_SIZE;
    for (int i = 0; i < 2; i++, cell *= 0.37)
    {
        float2 q = p / cell, f = pix / cell;
        o += (float2(ParkNoise(q, f), ParkNoise(q + 31.5, f)) * 2.0 - 1.0) * (i == 0 ? 0.6 : 0.4);
        p = float2(0.8 * p.x - 0.6 * p.y, 0.6 * p.x + 0.8 * p.y); // off the first size's grid
    }
    return o;
}

// the marks sprayed on the run-in: strokes in line with a rail or box and a line across its uphill end, or a jump's speed
// check ticks either side of the lane. mk: strokes from, to (m along), the ticks', the end line's half width
float3 ParkMarks(float4 mk, float kickerHalf, float2 st, float2 pix)
{
    float s = st.x, t = abs(st.y);
    float2 k;
    float3 tint = 1.0;
    if (mk.w > 0.0 && s > mk.x - 1.0 && s < 1.0 && t < mk.w + 0.5)
    {
        float c = (floor((s - mk.x) / STROKE_EVERY) + 0.5) * STROKE_EVERY + mk.x;
        float ends = s - c;
        float inRun = smoothstep(0.08 + pix.x, -0.08 - pix.x, abs(ends) - 0.5 * STROKE_LONG) * step(mk.x, s) * step(s, mk.y);
        k = ParkSpray(st.y, STROKE_HALF, st, pix, pix.y);
        tint = ParkTint(float2(k.x * inRun, k.y));
        float over = smoothstep(0.1 + pix.y, -0.1 - pix.y, t - mk.w);
        k = ParkSpray(s + 0.25, 0.12, st, pix, pix.x);
        tint = min(tint, ParkTint(float2(k.x * over, k.y)));
    }
    float from = kickerHalf + TICK_FROM;
    if (abs(s - mk.z) < 1.0 && t > from - 0.5 && t < from + TICK_LONG + 0.5)
    {
        float over = smoothstep(0.1 + pix.y, -0.1 - pix.y, abs(t - from - 0.5 * TICK_LONG) - 0.5 * TICK_LONG);
        k = ParkSpray(s - mk.z, 0.14, st, pix, pix.x);
        tint = min(tint, ParkTint(float2(k.x * over, k.y)));
    }
    return tint;
}

// at pack point p (x east, y north; dpx, dpy its change to the next pixel across and down): the jumps' summed slope
// (dz/dx, dz/dy), 1 on built snow (fading in over PARK_FOOT), what the dye leaves of the snow's colour (1: no dye), the
// groomed lane's cover (0..1) and its line's direction (pack x, y: the groomer drives the line, so its corduroy runs along
// it over the jumps too). JumpShape.Offset per jump, from its rows.
void ParkAt(float2 p, float2 dpx, float2 dpy, out float2 slope, out float built, out float3 dye, out float lane, out float2 laneDir)
{
    slope = 0.0; built = 0.0; dye = 1.0; lane = 0.0; laneDir = float2(0.0, 1.0);
    int n = (int)_ParkJumpCount;
    [loop] for (int j = 0; j < n; j++)
    {
        int r = j * PARK_ROWS;
        float4 o = _ParkJumps[r];      // start x, y; direction x, y
        float4 m = _ParkJumps[r + 1];  // hill's tan, kicker's half width, length, reach across
        float4 ln = _ParkJumps[r + 13]; // flare length; the lane's half width, from, to (m along)
        float2 d = p - o.xy;
        float s = dot(d, o.zw), t = d.x * o.w - d.y * o.z;
        if (abs(t) >= max(ln.y, PARK_MARK_SIDE) || s >= ln.w) continue; // most pixels are off a feature's line: out first
        // a pixel's size along the line and across it: down a hill seen at a glancing angle they differ many times over
        float2 sp = float2(abs(dot(dpx, o.zw)) + abs(dot(dpy, o.zw)), abs(dpx.x * o.w - dpx.y * o.z) + abs(dpy.x * o.w - dpy.y * o.z));
        [branch] if (s < 1.0 && abs(t) < PARK_MARK_SIDE)
        {
            float4 mk = _ParkJumps[r + 14];
            [branch] if ((mk.w > 0.0 && s > mk.x - 1.0) || abs(s - mk.z) < 1.0) dye = min(dye, ParkMarks(mk, m.y, float2(s, t), sp));
        }
        if (s <= ln.z || s >= ln.w || abs(t) >= ln.y) continue;
        float laneIn = min(min(s - ln.z, ln.w - s), ln.y - abs(t));
        float lk = smoothstep(0.0, PARK_LANE_EDGE, laneIn);
        if (lk > lane) { lane = lk; laneDir = o.zw; }
        if (s <= 0.0 || s >= m.z || abs(t) >= m.w) continue;
        int i = 0;
        [unroll] for (int q = 1; q < PARK_PIECES; q++) if (s >= _ParkJumps[r + 2 + q].x) i = q;
        float4 pc = _ParkJumps[r + 2 + i]; // start, height, grade, grade change per m
        float u = s - pc.x;
        float along = tan(pc.z + pc.w * u) + m.x;
        float h = pc.y + ParkRise(pc.z, pc.w, u) + m.x * s;
        float4 dl = _ParkJumps[r + 11]; // lip, knuckle (m along), half the band, the corners' length
        float4 wd = _ParkJumps[r + 12]; // deck's half width, kicker's and deck's wall slopes
        float fu = saturate((s - _ParkJumps[r + 5].x) / ln.x); // from the foot of the takeoff's back
        float b = fu * fu * (3.0 - 2.0 * fu), db = 6.0 * fu * (1.0 - fu) / ln.x;
        float fan = s > dl.y ? PARK_FAN : 0.0;
        float hw = lerp(m.y, wd.x, b) + fan * (s - dl.y), k = lerp(wd.y, wd.z, b);
        float sr = lerp(PARK_KICKER_SHOULDER, PARK_DECK_SHOULDER, b), dd, dk, dr;
        h -= ParkSide(abs(t) - hw, k, sr, dd, dk, dr);
        if (h <= 0.0) continue;
        float hs = along + dd * ((wd.x - m.y) * db + fan) - (dk * (wd.z - wd.y) + dr * (PARK_DECK_SHOULDER - PARK_KICKER_SHOULDER)) * db;
        float ht = -dd * sign(t);
        float2 g = float2(hs * o.z + ht * o.w, hs * o.w - ht * o.z);
        float fk = smoothstep(0.0, PARK_FOOT, h);
        float pushed = i == PARK_BACK ? 1.0 : smoothstep(0.3, 1.0, dd);
        [branch] if (pushed > 0.0) g += ParkLumps(float2(s, t), sp) * (PARK_LUMP * pushed);
        slope += g * fk;
        built = max(built, fk);
        // the dye: a line across the lip's top with a short leg up the hill at each corner, and one across the knuckle
        float onTop = 1.0 - smoothstep(hw - 0.5 * sp.y, hw + 0.5 * sp.y, abs(t));
        // the noise only where there is paint: most of a jump has none
        float reach = dl.z * (1.0 + SPRAY_WANDER) + dl.z + SPRAY_OVER + sp.x;
        bool painted = onTop > 0.0 && ((s > dl.x - dl.w - 0.3 - reach && s < dl.x + reach) || abs(s - dl.y) < reach);
        [branch] if (!painted) continue;
        float2 st = float2(s, t);
        float mid = 1.0 - smoothstep(0.35, 0.8, abs(t) / hw);
        float2 lip = ParkSpray(s - dl.x + dl.z, dl.z, st, sp, sp.x), knuckle = ParkSpray(s - dl.y, dl.z, st, sp, sp.x);
        float2 leg = ParkSpray(abs(t) - hw + dl.z, dl.z * 0.8, st, sp, sp.y);
        lip.y *= ParkWear(st, sp, mid);
        knuckle.y *= ParkWear(st, sp, 0.4 * mid);
        leg.x *= step(s, dl.x) * smoothstep(dl.x - dl.w - 0.3, dl.x - dl.w + 0.3, s);
        dye = min(dye, lerp(1.0, min(min(ParkTint(lip), ParkTint(leg)), ParkTint(knuckle)), onTop));
    }
}

#endif
