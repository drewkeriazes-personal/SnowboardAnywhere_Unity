// FEAT-438 (U-49): the track lanes drawn into the snow deformation target (TS Deform.ts laneStampMaterial). The lane mesh
// is in world space; TEXCOORD0 xyz = the outward across vector, TEXCOORD1 = (height offset off the snow m, packed 0..1,
// worked 0..1, how far out to push the vertex m) per vertex. Max blended, so overlapping
// passes keep the deepest cut and the highest lip in any order.
Shader "Hidden/SnowboardAnywhere/SnowStamp"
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SnowDeform.hlsl"
            struct V { float4 cs : SV_POSITION; float3 s : TEXCOORD0; };
            V vert(float4 pos : POSITION, float4 across : TEXCOORD0, float4 stamp : TEXCOORD1)
            {
                V o;
                o.cs = SnowStampClip(pos.xyz + across.xyz * stamp.w);
                o.s = stamp.xyz;
                return o;
            }
            half4 frag(V i) : SV_Target { return SnowStampColor(i.s.x, i.s.y, i.s.z); }
            ENDHLSL
        }
    }
}
