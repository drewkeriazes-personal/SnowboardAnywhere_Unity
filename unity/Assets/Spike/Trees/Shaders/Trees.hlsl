// Shared by TreeCull.compute and the tree shaders: the instance layout (Forest.cs TreeGpu) and the distance terms the TS
// trees/materials.ts shaders apply (BUG-081 thinning, BUG-123 crown growth, BUG-142 widening far off).
#ifndef SPIKE_TREES_INCLUDED
#define SPIKE_TREES_INCLUDED

struct TreeGpu { float3 pos; uint bits; };

struct Tree { float3 pos; float h; float r; uint species; float yaw; float grow; };

Tree Unpack(TreeGpu g)
{
    Tree t;
    t.pos = g.pos;
    t.h = (g.bits & 1023u) * 0.05;
    t.r = ((g.bits >> 10) & 511u) * 0.04;
    t.species = (g.bits >> 19) & 15u;
    t.yaw = ((g.bits >> 23) & 31u) * (6.2831853 / 32.0);
    t.grow = (g.bits >> 28) * 0.5;
    return t;
}

// x: where the impostors start to thin (m), y: where the generated stems stop, z, w: the trees' far fade
float4 _TreeBands;

float TreeHash(float2 p)
{
    uint2 q = (uint2)(int2)floor(p * 10.0);
    uint h = q.x * 0x27d4eb2du ^ q.y * 0x165667b1u;
    h = (h ^ (h >> 15)) * 0x85ebca6bu;
    h = (h ^ (h >> 13)) * 0xc2b2ae35u;
    return (h ^ (h >> 16)) / 4294967296.0;
}

// the share of trees kept at d (BUG-081): all to the thin start, then (thin / d)^2, to none over the far fade
float TreeKeep(float d)
{
    return (d <= _TreeBands.x ? 1.0 : _TreeBands.x * _TreeBands.x / (d * d)) * (1.0 - smoothstep(_TreeBands.z, _TreeBands.w, d));
}

// a thinned tree grows by d / thin so the canopy holds (BUG-081)
float TreeSize(float d) { return max(1.0, d / _TreeBands.x); }

// the crown width factor: past the stems the crowns grow to stand in for them (BUG-123), and far off they widen (BUG-142,
// 1 to 2 from 400 to 2500 m: the TS 2.5 inside closed stands, 1.75 by openings, without the cover lookup)
float TreeWiden(float d, float grow)
{
    float g = lerp(1.0, sqrt(1.0 + grow), smoothstep(_TreeBands.y, _TreeBands.y * 1.5, d));
    return g * lerp(1.0, 2.0, smoothstep(400.0, 2500.0, d));
}

float3 RotateY(float3 v, float a)
{
    float s = sin(a), c = cos(a);
    return float3(v.x * c + v.z * s, v.y, -v.x * s + v.z * c);
}

#endif
