// U-45: the impostor bake (TS trees/materials.ts bakeMaterial): a species' LOD0 drawn into one tile of the far atlases.
// Pass 0 the unlit albedo (atlas x vertex colour), 1 the crown normal in the tree's own frame, 2 the snow mask (the near
// shader's cover at a moderate load in r, a heavy one in g, on a snow ghost in b, alpha the ghost's filled-in crown),
// 3 a tile's fill under the cutout (a raw colour, so the mips do not fringe).
Shader "Hidden/Game/Trees/Bake"
{
    SubShader
    {
        Cull Off ZTest LEqual ZWrite On
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "TreeKit.hlsl"
        TEXTURE2D(_TreeAtlas); SAMPLER(sampler_TreeAtlas);
        float _R;
        float3 _BakeView;
        float4 _Fill;

        struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; float2 holdRoot : TEXCOORD1; };
        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 color : COLOR; float3 n : TEXCOORD1; float3 w : TEXCOORD2; float2 hy : TEXCOORD3; };

        Varyings Vert(Attributes v)
        {
            Varyings o;
            o.w = TransformObjectToWorld(v.positionOS);
            o.positionCS = TransformWorldToHClip(o.w);
            o.uv = v.uv; o.color = v.color.rgb;
            o.n = normalize(float3(v.normalOS.x / _R, v.normalOS.y, v.normalOS.z / _R)); // the mesh is scaled (R, 1, R) to its natural shape
            o.hy = float2(v.holdRoot.x, v.positionOS.y);
            return o;
        }
        ENDHLSL

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float4 t = SAMPLE_TEXTURE2D(_TreeAtlas, sampler_TreeAtlas, i.uv);
                clip(t.a - 0.5);
                return float4(t.rgb * i.color, 1);
            }
            ENDHLSL
        }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_TreeAtlas, sampler_TreeAtlas, i.uv).a - 0.5);
                return float4(normalize(i.n) * 0.5 + 0.5, 1);
            }
            ENDHLSL
        }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float4 t = SAMPLE_TEXTURE2D(_TreeAtlas, sampler_TreeAtlas, i.uv);
                float sn = TreeSnowNoise(i.w * (15.0 * 3.3)); // as a 15 m tree's
                clip(TreeSnowAlpha(t.a, sn, 1.0) - 0.5);
                float3 gN = normalize(cross(ddx(i.w), ddy(i.w)));
                if (dot(gN, _BakeView) < 0.0) gN = -gN;
                float up = 0.75 * gN.y + 0.25 * normalize(i.n).y, gap = t.a < 0.5 ? 1.0 : 0.0;
                return float4(TreeSnowCov(up, i.hy.x, i.hy.y, sn, 0.5, 0.0, 1.0), TreeSnowCov(up, i.hy.x, i.hy.y, sn, 1.0, 0.0, 1.0),
                    max(TreeSnowCov(up, i.hy.x, i.hy.y, sn, 1.0, 1.0, 1.0), gap), 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            ZTest Always ZWrite Off
            HLSLPROGRAM
            #pragma vertex FillVert
            #pragma fragment FillFrag
            float4 FillVert(uint id : SV_VertexID) : SV_POSITION
            {
                float2 uv = float2((id << 1) & 2, id & 2);
                return float4(uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
            }
            float4 FillFrag() : SV_Target { return _Fill; }
            ENDHLSL
        }
    }
}
