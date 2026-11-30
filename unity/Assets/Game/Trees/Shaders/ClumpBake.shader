// U-46: the clump bake (TS world/trees/clumps.ts bakeMat): a stand patch's LOD0 trees drawn orthographically into one tile
// of the clump atlases. Pass 0 the albedo with the stand's own shade low in a closed stand, 1 the crown normal (x right,
// y up, z toward the bake camera, as TS's frame) with the depth along the bake view in alpha, 2 the snow mask at a
// moderate and a heavy load, the height in the tree and the tree's id, 3 a tile's fill under the cutout (a raw colour).
Shader "Hidden/Game/Trees/ClumpBake"
{
    SubShader
    {
        Cull Off ZTest LEqual ZWrite On
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "TreeKit.hlsl"
        TEXTURE2D(_TreeAtlas); SAMPLER(sampler_TreeAtlas);
        float3 _BakeDir;  // the bake view direction (into the scene)
        float _Share, _DMax;
        float4 _Fill;

        struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; float2 holdRoot : TEXCOORD1; };
        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 color : COLOR; float3 n : TEXCOORD1; float3 w : TEXCOORD2; float3 hyi : TEXCOORD3; };

        Varyings Vert(Attributes v)
        {
            Varyings o;
            o.w = TransformObjectToWorld(v.positionOS);
            o.positionCS = TransformWorldToHClip(o.w);
            o.uv = v.uv; o.color = v.color.rgb;
            o.n = TransformObjectToWorldNormal(v.normalOS);
            float2 c = float2(UNITY_MATRIX_M._m03, -UNITY_MATRIX_M._m23); // the three.js x, z of the tree, as TS hashes it
            o.hyi = float3(v.holdRoot.x, v.positionOS.y, frac(sin(dot(c, float2(12.9898, 78.233))) * 43758.5453));
            return o;
        }
        float4 Cut(Varyings i) { float4 t = SAMPLE_TEXTURE2D(_TreeAtlas, sampler_TreeAtlas, i.uv); clip(t.a - 0.5); return t; }
        ENDHLSL

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float4 t = Cut(i);
                float ao = lerp(1.0, 0.5 + 0.5 * saturate(i.hyi.y), saturate(_Share * 1.3));
                return float4(t.rgb * i.color * ao, 1);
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
                Cut(i);
                float3 n = normalize(i.n);
                return float4(float3(n.x, n.y, -n.z) * 0.5 + 0.5, saturate(dot(i.w, _BakeDir) / _DMax * 0.5 + 0.5));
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
                Cut(i);
                float sn = TreeSnowNoise(i.w * 3.3);
                float3 gN = normalize(cross(ddx(i.w), ddy(i.w)));
                if (dot(gN, _BakeDir) > 0.0) gN = -gN;
                float up = 0.75 * gN.y + 0.25 * normalize(i.n).y;
                return float4(TreeSnowCov(up, i.hyi.x, i.hyi.y, sn, 0.5, 0.0, 1.0), TreeSnowCov(up, i.hyi.x, i.hyi.y, sn, 1.0, 0.0, 1.0), saturate(i.hyi.y), i.hyi.z);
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
