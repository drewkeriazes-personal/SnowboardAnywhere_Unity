// The share of the direct sun, or the moon at night, that the cumulus leave at a place: one read of the map
// CloudShade.shader draws every few seconds, slid along with the wind between. TerrainHorizon.hlsl takes it into
// MountainSun and MountainSnow, which everything lit out of doors calls. SkyRig.Shade.cs sets it; with no sky, or none to
// throw it, _CloudShadeAt is 0 and nothing is read.
#ifndef SBA_CLOUD_SHADOW
#define SBA_CLOUD_SHADOW

TEXTURE2D(_CloudShade);    // 1 in the open; its rim is 1, so it is sun all round past the edge
float4 _CloudShadeAt;      // where a light ray crosses the clouds' floor (world xz) to uv: scale, offset, w 1 when on
float4 _CloudShadeLight;   // xy: m along x and z the ray goes for each m up; z the floor's world height

float CloudSun(float3 ws)
{
    float share = 1.0;
    UNITY_BRANCH if (_CloudShadeAt.w > 0.0)
    {
        float2 crossing = ws.xz + _CloudShadeLight.xy * (_CloudShadeLight.z - ws.y);
        share = SAMPLE_TEXTURE2D_LOD(_CloudShade, sampler_LinearClamp, crossing * _CloudShadeAt.x + _CloudShadeAt.yz, 0).r;
    }
    return share;
}

#endif
