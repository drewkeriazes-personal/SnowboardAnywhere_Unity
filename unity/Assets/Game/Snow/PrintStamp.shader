// FEAT-067 (U-51): the boot prints drawn into the snow deformation target (TS Deform.ts printStampMaterial), a copy of
// Stamp.shader that places each print from Bootprints' buffer. The hollow is packed, the rim is not.
Shader "Hidden/SnowboardAnywhere/PrintStamp"
{
    SubShader
    {
        Pass
        {
            BlendOp Max
            Blend One One
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SnowDeform.hlsl"
            #include "Bootprints.hlsl"
            struct V { float4 cs : SV_POSITION; float3 s : TEXCOORD0; };
            V vert(float4 pos : POSITION, float toe : TEXCOORD0, uint vid : SV_VertexID)
            {
                Print p = _Prints[vid / PRINT_VERTS];
                float off;
                float3 l = PrintLocal(p, pos.xyz, toe, off);
                l.y = 0;
                V o;
                o.cs = SnowStampClip(p.pos + PrintRotate(p.rot, l));
                float full = min(1, p.fill * 3);
                o.s = float3(off, pos.y < 0 ? 0.6 * full : 0, pos.y < 0 ? full : 0);
                return o;
            }
            half4 frag(V i) : SV_Target { return SnowStampColor(i.s.x, i.s.y, i.s.z); }
            ENDHLSL
        }
    }
}
