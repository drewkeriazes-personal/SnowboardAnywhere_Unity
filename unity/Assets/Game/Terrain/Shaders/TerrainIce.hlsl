// Where the snow is ice, as the sim has it under a board (SnowIce.cs), so a hard patch is seen before it is ridden. Needs
// URP's Core.hlsl for the sampler.
#ifndef SBA_TERRAIN_ICE
#define SBA_TERRAIN_ICE

// x the lowest ground (pack z), y one over the mountain's height, z the night's refreeze, w new snow over it
float4 _SnowIceGround;
// x the day's warmth in the shade at the bottom, y how much more full sun gives; what a closed stand takes: z of that sun,
// w of the refreeze
float4 _SnowIceDay;
TEXTURE2D(_SnowStand);  // the pack's canopy grid, row 0 north
float4 _SnowStandRect;  // its min and max corner (pack m)

// how closed the canopy is over p (pack m), 0..1; 0 off the grid (PackReader.CanopyAt)
float SnowStand(float2 p)
{
    float4 r = _SnowStandRect;
    float2 uv = float2(p.x - r.x, r.w - p.y) / max(r.zw - r.xy, 1e-3);
    return all(uv == saturate(uv)) ? SAMPLE_TEXTURE2D_LOD(_SnowStand, sampler_LinearClamp, uv, 0).r : 0.0;
}

// the share of the snow that is ice at p (pack m) and height z (SnowIce.Share). n: the unit normal, TS frame
float IceShare(float2 p, float z, float3 n, float canopy, float groomed)
{
    float stand = SnowStand(p);
    float fall = length(n.xz), shade = saturate(0.5 - 0.5 * n.z / max(0.2, fall)), steep = saturate((fall - 0.25) / 0.4);
    float e = saturate((z - _SnowIceGround.x) * _SnowIceGround.y), trees = saturate((canopy - 0.15) / 0.3);
    float scoured = e * e * (1.0 - trees) * (0.6 + 0.4 * steep) * (1.0 - 0.6 * shade) * (1.0 - 0.7 * groomed);
    float sun = _SnowIceDay.y * (1.0 - _SnowIceDay.z * stand), refreeze = _SnowIceGround.z * (1.0 - _SnowIceDay.w * stand);
    float slush = saturate(1.4 * _SnowIceDay.x * (0.35 + 0.65 * sun * (1.0 - shade)) * (1.0 - 0.75 * e) - 0.25);
    return saturate(max(refreeze, 0.8 * scoured) * (1.0 - _SnowIceGround.w)) * (1.0 - slush);
}

#endif
