// The park's jumps per pixel (JumpShape.Pack's table, filled by TerrainLod): their exact slope, so a lip, a knuckle and
// a table's edges stay sharp where the chunks' 1 m vertex normals would round them over two metres (the chunks leave
// these edits out of their normals), and the dye lines park crews spray across the lip, the knuckle and the end of the
// sweet spot, and along the table's edges, so the shape reads in flat light.
#ifndef SBA_TERRAIN_PARK
#define SBA_TERRAIN_PARK

#define PARK_MAX 32 // TerrainLod.ParkMax
#define PARK_ROWS 9 // JumpShape.PackedLength / 4
#define PARK_PIECES 6
#define PARK_TAN_SIDE 0.7002075 // tan(JumpShape.SideDeg)
// the tilt fades in over the bottom of the built snow (m of height): the drawn foot is the 1 m mesh's, so a hard switch
// to the exact slope along the exact foot would draw the mesh's triangles as a saw edge
#define PARK_FOOT 0.25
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

// at pack point p (x east, y north), with pixels of `pix` m: the jumps' summed slope (dz/dx, dz/dy), 1 on built snow,
// (fading in over PARK_FOOT), and the dye's cover (0..1). JumpShape.Offset per jump, from its packed rows.
void ParkAt(float2 p, float pix, out float2 slope, out float built, out float dye)
{
    slope = 0.0; built = 0.0; dye = 0.0;
    int n = (int)_ParkJumpCount;
    [loop] for (int j = 0; j < n; j++)
    {
        int r = j * PARK_ROWS;
        float4 o = _ParkJumps[r];     // start x, y; direction x, y
        float4 m = _ParkJumps[r + 1]; // hill's tan, half width, length, reach across
        float2 d = p - o.xy;
        float s = dot(d, o.zw), t = d.x * o.w - d.y * o.z;
        if (s <= 0.0 || s >= m.z || abs(t) >= m.w) continue;
        int i = 0;
        [unroll] for (int q = 1; q < PARK_PIECES; q++) if (s >= _ParkJumps[r + 2 + q].x) i = q;
        float4 pc = _ParkJumps[r + 2 + i]; // start, height, grade, grade change per m
        float u = s - pc.x;
        float along = tan(pc.z + pc.w * u) + m.x;
        float h = pc.y + ParkRise(pc.z, pc.w, u) + m.x * s;
        float side = abs(t) - m.y;
        if (side > 0.0) h -= side * PARK_TAN_SIDE;
        if (h <= 0.0) continue;
        float2 g = along * o.zw;
        if (side > 0.0) { float k = PARK_TAN_SIDE * sign(t); g += float2(-k * o.w, k * o.z); }
        float k = smoothstep(0.0, PARK_FOOT, h);
        slope += g * k;
        built = max(built, k);
        float4 dl = _ParkJumps[r + 8]; // lip, knuckle, sweet spot's end (m along), half the band
        float top = 1.0 - smoothstep(m.y - 0.5 * pix, m.y + 0.5 * pix, abs(t));
        float across = max(max(ParkBand(s, dl.x - dl.w, dl.w, pix), ParkBand(s, dl.y, dl.w, pix)), ParkBand(s, dl.z, dl.w, pix));
        float table = step(dl.x, s) * step(s, dl.y);
        dye = max(dye, max(across * top, ParkBand(abs(t), m.y - dl.w, dl.w, pix) * table));
    }
}

#endif
