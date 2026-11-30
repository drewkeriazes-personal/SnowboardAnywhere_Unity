// FEAT-067 (U-51): the boot print shaders' shared part (TS Bootprints.ts and Deform.ts printStampMaterial). The mesh is
// Bootprints.Max copies of one print (Bootprints.V vertices each, heights in metres at a 5 cm nominal depth, toe +z, the
// boot's right +x); copy i is placed by _Prints[i], so the instance is SV_VertexID / V.
#ifndef BOOTPRINTS_INCLUDED
#define BOOTPRINTS_INCLUDED

#define PRINT_VERTS 121
#define PRINT_NOMINAL 0.05

struct Print { float3 pos; float depth; float4 rot; float fill; float kick; float2 smear; };
StructuredBuffer<Print> _Prints;
float _PrintHL;

float3 PrintRotate(float4 q, float3 v) { return v + 2 * cross(q.xyz, cross(q.xyz, v) + q.w * v); }

/// a template vertex of print p in its own frame: the nominal hollow scaled to the print's depth as it fills in, snow
/// kicked up at the toe, the downhill side drawn out along the smear. `offset` the height off the snow (m)
float3 PrintLocal(Print p, float3 pos, float toe, out float offset)
{
    offset = pos.y * p.depth * p.fill / PRINT_NOMINAL + toe * p.kick * p.fill * 0.035;
    float2 xz = pos.xz;
    float sl = length(p.smear);
    if (sl > 1e-4) xz += p.smear * saturate(dot(pos.xz, p.smear / sl) / _PrintHL);
    return float3(xz.x, offset, xz.y);
}

#endif
