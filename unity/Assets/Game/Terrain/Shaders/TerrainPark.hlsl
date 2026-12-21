// The park's jumps per pixel (JumpShape.Pack's table, filled by TerrainLod): their exact slope, so a lip, a knuckle and
// the shoulders stay crisp where the chunks' 1 m vertex normals would round them over two metres (the chunks leave these
// edits out of their normals); the dye lines park crews spray round the takeoff and across the knuckle, so the shape
// reads in flat light; and the groomed lane each jump sits in, its in-run included.
#ifndef SBA_TERRAIN_PARK
#define SBA_TERRAIN_PARK

#define PARK_MAX 32 // TerrainLod.ParkMax
#define PARK_ROWS 11 // JumpShape.PackedLength / 4
#define PARK_PIECES 6
// the tilt fades in over the bottom of the built snow (m of height): the drawn foot is the 1 m mesh's, so a hard switch
// to the exact slope along the exact foot would draw the mesh's triangles as a saw edge
#define PARK_FOOT 0.25
// the kicker's edge radius (m: JumpShape.KickerShoulder); the deck's is in the table
#define PARK_KICKER_SHOULDER 0.5
// how fast the landing widens past the knuckle (m of half width per m along: JumpShape.LandingFan)
#define PARK_FAN 0.12
// the groomed lane's soft edge (m)
#define PARK_LANE_EDGE 1.5
// sprayed snow dye: a mid blue (linear albedo), the colour race and park crews use
#define PARK_DYE float3(0.03, 0.16, 0.58)

float4 _ParkJumps[PARK_MAX * PARK_ROWS];
float _ParkJumpCount;

// height gained over u m of a piece whose grade starts at a (radians) and changes k radians a metre (JumpShape.Rise)
float ParkRise(float a, float k, float u)
{
    if (abs(k) < 1e-6) return tan(a) * u;
    return (log(cos(a)) - log(cos(a + k * u))) / k;
}

// a band of half width w round c, anti-aliased over a pixel of `pix` m; thinner than a pixel it fades rather than breaks up
float ParkBand(float x, float c, float w, float pix)
{
    float we = max(w, 0.5 * pix);
    return (1.0 - smoothstep(we - 0.5 * pix, we + 0.5 * pix, abs(x - c))) * (w / we);
}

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

// at pack point p (x east, y north), with pixels of `pix` m: the jumps' summed slope (dz/dx, dz/dy), 1 on built snow,
// (fading in over PARK_FOOT), the dye's cover (0..1), the groomed lane's (0..1) and its line's direction (pack x, y: the
// groomer drives the line, so its corduroy runs along it over the jumps too). JumpShape.Offset per jump, from its rows.
void ParkAt(float2 p, float pix, out float2 slope, out float built, out float dye, out float lane, out float2 laneDir)
{
    slope = 0.0; built = 0.0; dye = 0.0; lane = 0.0; laneDir = float2(0.0, 1.0);
    int n = (int)_ParkJumpCount;
    [loop] for (int j = 0; j < n; j++)
    {
        int r = j * PARK_ROWS;
        float4 o = _ParkJumps[r];      // start x, y; direction x, y
        float4 m = _ParkJumps[r + 1];  // hill's tan, kicker's half width, length, reach across
        float4 ln = _ParkJumps[r + 10]; // flare length; the lane's half width, from, to (m along)
        float2 d = p - o.xy;
        float s = dot(d, o.zw), t = d.x * o.w - d.y * o.z;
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
        float4 dl = _ParkJumps[r + 8]; // lip, knuckle (m along), half the band, where the kicker's edge lines start
        float4 wd = _ParkJumps[r + 9]; // deck's half width, kicker's and deck's wall slopes, shoulder radius
        float fu = saturate((s - dl.x) / ln.x);
        float b = fu * fu * (3.0 - 2.0 * fu), db = 6.0 * fu * (1.0 - fu) / ln.x;
        float fan = s > dl.y ? PARK_FAN : 0.0;
        float hw = lerp(m.y, wd.x, b) + fan * (s - dl.y), k = lerp(wd.y, wd.z, b);
        float sr = lerp(PARK_KICKER_SHOULDER, wd.w, b), dd, dk, dr;
        h -= ParkSide(abs(t) - hw, k, sr, dd, dk, dr);
        if (h <= 0.0) continue;
        float hs = along + dd * ((wd.x - m.y) * db + fan) - (dk * (wd.z - wd.y) + dr * (wd.w - PARK_KICKER_SHOULDER)) * db;
        float ht = -dd * sign(t);
        float2 g = float2(hs * o.z + ht * o.w, hs * o.w - ht * o.z);
        float fk = smoothstep(0.0, PARK_FOOT, h);
        slope += g * fk;
        built = max(built, fk);
        // the dye: across the lip's top and down both of the kicker's edges (a U round the takeoff), across the knuckle
        float onTop = 1.0 - smoothstep(hw - 0.5 * pix, hw + 0.5 * pix, abs(t));
        float acrossLip = ParkBand(s, dl.x - dl.z, dl.z, pix) * onTop;
        float edges = ParkBand(abs(t), m.y, dl.z, pix) * step(dl.w, s) * step(s, dl.x);
        float knuckle = ParkBand(s, dl.y, dl.z, pix) * onTop;
        dye = max(dye, max(max(acrossLip, edges), knuckle));
    }
}

#endif
