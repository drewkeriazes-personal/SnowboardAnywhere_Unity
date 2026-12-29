// The day's ski lines on open snow, each a real curve (SkiLineRider.cs) measured per pixel: SkiLineGrid.cs names the
// stretches near each cell, so a line is the same one from across the valley and underfoot. A groove is a Gaussian
// widened by the pixel's footprint across it: far off it is a pixel wide and weaker, smooth from pixel to pixel, so it does
// not shimmer. It is dark by its own shadow, so by how far across the sun it runs. Pack metres.
#ifndef SBA_TERRAIN_SKI_LINES
#define SBA_TERRAIN_SKI_LINES

Texture2D<float4> _SkiLineCells;  // up to four stretches: the first point's index x 16, plus the arcs in it; 0 is none
Texture2D<float4> _SkiLinePoints; // x, y from the grid's corner, the bow of the arc to the next, 16 widths plus the rank
float4 _SkiLineAt;                // the grid's corner, its cells across and up; 0 with no lines
float4 _SkiLineDay;               // the ranks that show: from, to; a groove's depth (m)

#define SKI_LINE_CELL 8.0
#define SKI_LINE_WIDE 1024
// m: half the width of a groove, as its Gaussian's deviation
#define SKI_LINE_HALF 0.2
// the widest a groove is blurred (as a deviation, m): inside the grid's reach of 4.5 m
#define SKI_LINE_BLUR 1.8
// a pixel this wide across a line starts to lose it, and this wide has. A turn's pixels are widest where it runs across the
// view, so a fade that starts any nearer leaves a far line as dashes, the parts that run to and from the eye
#define SKI_LINE_FADE float2(2.2, 3.6)
// the share of the snow's light a groove in full shade of itself loses, and what its walls hide of the sky
#define SKI_LINE_SHADE 0.6
#define SKI_LINE_SKY 0.2
// the least of it in shade, however the sun stands: the broken snow in the groove shades itself
#define SKI_LINE_BROKEN 0.55
// how a groove weakens as its pixel widens: 1 is its true share of the pixel, less keeps a far line for the eye to follow
#define SKI_LINE_THIN 0.45

struct SkiLineSnow
{
    float2 rise;  // the groove's slope, per m east and north
    float cover;  // how much of the pixel is groove, 0..1
    float shade;  // the share of the direct sun it keeps off the pixel
};

// the nearest arc of a stretch from its first point, a: signed distance to it, the unit normal the distance grows along, and
// its width
float SkiLineNearest(float2 p, uint first, uint arcs, float4 a, out float2 normal, out float width)
{
    float best = 1e6, off = 0.0, beyond = 0.0;
    normal = float2(1.0, 0.0); width = 0.0;
    [loop] for (uint k = 1; k <= arcs; k++)
    {
        uint i = first + k;
        float4 b = _SkiLinePoints.Load(int3(i % SKI_LINE_WIDE, i / SKI_LINE_WIDE, 0));
        float2 chord = b.xy - a.xy, q = p - a.xy;
        float perL = rsqrt(max(dot(chord, chord), 1e-6));
        float2 along = chord * perL, left = float2(-along.y, along.x);
        float t = dot(q, along) * perL, on = saturate(t), past = (t - on) / perL, bow = 4.0 * a.z;
        float away = dot(q, left) - bow * on * (1.0 - on); // off the arc: a parabola through the bow
        float lean = bow * (1.0 - 2.0 * on) * perL;
        float far = away * away / (1.0 + lean * lean) + past * past;
        if (far < best)
        {
            best = far; off = away; beyond = past;
            normal = left - along * lean;
            width = lerp(floor(a.w), floor(b.w), on) / 16.0;
        }
        a = b;
    }
    float perN = rsqrt(dot(normal, normal));
    normal *= perN;
    return beyond == 0.0 ? off * perN : sqrt(best) * (off < 0.0 ? -1.0 : 1.0);
}

// p, dx, dy: pack xy and its change over a pixel; up: the ground's normal and toSun the light, pack axes
SkiLineSnow SkiLinesAt(float2 p, float2 dx, float2 dy, float3 up, float3 toSun)
{
    SkiLineSnow o = (SkiLineSnow)0;
    float2 at = p - _SkiLineAt.xy, cell = floor(at / SKI_LINE_CELL);
    // a pixel this wide has lost a line whichever way it runs: its area over its diagonal is never more than its least width
    float area = dx.x * dy.y - dx.y * dy.x, lost = 2.0 * SKI_LINE_FADE.y;
    bool wide = area * area > lost * lost * (dot(dx, dx) + dot(dy, dy));
    float4 runs = 0.0;
    [branch] if (_SkiLineDay.y > _SkiLineDay.x && !wide && all(cell >= 0.0) && all(cell < _SkiLineAt.zw))
        runs = _SkiLineCells.Load(int3(cell, 0));
    [branch] if (runs.x > 0.0)
    {
        // how far a wall a metre high throws its shadow over this slope, east and north
        float facing = dot(up, toSun);
        float2 shadow = (toSun - up * facing).xy / max(facing, 0.12) * (facing > 0.0);
        float open = 1.0, lit = 1.0;
        [loop] for (int k = 0; k < 4; k++)
        {
            uint run = (uint)runs[k], first = run >> 4;
            if (run == 0) break;
            float4 a = _SkiLinePoints.Load(int3(first % SKI_LINE_WIDE, first / SKI_LINE_WIDE, 0));
            // the last riders' lines come in as the hour moves, and at the end of the day all are in
            float rank = frac(a.w), shown = step(_SkiLineDay.x, rank) * saturate((_SkiLineDay.y * 1.02 - rank) * 60.0);
            if (shown <= 0.0) continue; // before its arcs are walked: in the morning that is most of them
            float2 n; float width;
            float d = SkiLineNearest(at, first, run & 15u, a, n, width);
            float pixel = 0.5 * length(float2(dot(n, dx), dot(n, dy)));
            shown *= saturate((SKI_LINE_FADE.y - pixel) / (SKI_LINE_FADE.y - SKI_LINE_FADE.x)) * (width > 0.0);
            if (shown <= 0.0) continue;
            pixel = min(pixel, SKI_LINE_BLUR);
            float half0 = SKI_LINE_HALF * max(width, 0.05), var = half0 * half0 + pixel * pixel;
            float g = shown * pow(half0 / sqrt(var), SKI_LINE_THIN) * exp(-0.5 * d * d / var);
            float depth = _SkiLineDay.z * min(width, 1.0);
            o.rise += n * (depth * g * d / var);
            open *= 1.0 - g;
            float dark = clamp(depth * abs(dot(shadow, n)) / (2.0 * half0), SKI_LINE_BROKEN, 1.0);
            lit *= 1.0 - g * SKI_LINE_SHADE * dark;
        }
        o.cover = 1.0 - open;
        o.shade = 1.0 - lit;
    }
    return o;
}

#endif
