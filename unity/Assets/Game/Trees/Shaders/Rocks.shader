// The instanced rocks (TS world/Rocks.ts's material), drawn by TreeRenderer as an extra kit per variant. The vertex stage
// places a rock from its instance (Rocks.cs Stage): scaled by type and size, spun by its yaw, tilted halfway to the slope.
// The fragment is the terrain's rock surface (TerrainRock.hlsl, triplanar in world space on the faceted normal) under a
// per-instance tint and the baked crevice shade, with snow on faces flat enough to hold it by the terrain's ledge rule;
// while it snows (_RockSnow.x) the cap creeps down the sides and favours the lee. The rock is lit as the terrain's rock is,
// the cap as the terrain's snow (TerrainSnow.hlsl), both under the ground's sky visibility and forest shade.
Shader "Game/Trees/Rocks"
{
    Properties
    {
        [NoScaleOffset] _RockAlb ("Rock albedo", 2D) = "grey" {}
        [NoScaleOffset] _RockNrm ("Rock normal (xy) and roughness (b)", 2D) = "bump" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "TreeKit.hlsl"

        StructuredBuffer<TreeGpu> _Trees;
        StructuredBuffer<uint> _Visible;
        uint _Base;
        float4 _TerrainPackOrigin;
        // the new snow on the caps 0..1, and the downwind direction (TS frame x, z)
        float3 _RockSnow;

        struct Attributes { float3 positionOS : POSITION; float4 color : COLOR; uint iid : SV_InstanceID; };
        struct Varyings { float4 positionCS : SV_POSITION; float3 ws : TEXCOORD0; float3 color : COLOR; float3 out_ : TEXCOORD1; };

        // The mesh and the placement are in the TS frame (y up, z south): RockShape.Place's matrix, then z flipped into Unity.
        // color: the baked shade times the instance's tint; out_: from the rock's centre (Unity), for the shadow bias
        Varyings Vert(Attributes v)
        {
            Tree t = UnpackTree(_Trees[_Visible[_Base + v.iid]]);
            // per type (outcrop, boulder, talus) in the variant bits: the scale along the rock's x, up and z, times its size
            float3 scale = t.variant == 0 ? float3(2.0, 1.4, 1.6) : t.variant == 1 ? float3(1.1, 1.0, 1.0) : float3(1.6, 0.6, 1.3);
            float3 p = TreeRotate(v.positionOS * scale * t.h, t.yaw);
            // the half tilt's x and z as signed 16-bit shares; the shortest turn from upright onto it
            float2 w = float2((int)(t.trimBits << 16) >> 16, (int)t.trimBits >> 16) / 32767.0;
            float c = sqrt(max(0.0, 1.0 - dot(w, w)));
            float3 a = float3(w.y, 0.0, -w.x);
            p = p * c + cross(a, p) + a * (dot(a, p) / (1.0 + c));
            Varyings o;
            o.out_ = float3(p.x, p.y, -p.z);
            o.ws = t.pos + o.out_;
            o.positionCS = TransformWorldToHClip(o.ws);
            // the tint as packed: a byte of 0.8..1.25 where a tree's is 0.85..1.15
            o.color = v.color.rgb * (0.8 + 1.5 * (t.tint - 0.85));
            return o;
        }

        // the face's own normal (Unity frame), toward the camera: the rocks are faceted
        float3 FaceNormal(float3 ws)
        {
            float3 n = normalize(cross(ddx(ws), ddy(ws)));
            return dot(n, _WorldSpaceCameraPos - ws) < 0.0 ? -n : n;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            static const float3 _RockTint = float3(0.135, 0.14, 0.15), _ScreeTint = float3(0.17, 0.172, 0.18);
            #include "Assets/Game/Terrain/Shaders/TerrainNoise.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainRock.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainSnow.hlsl"
            #include "Assets/Game/Terrain/Shaders/TerrainHorizon.hlsl"

            static const float3 CAP_ALB_FRESH = float3(0.97, 0.98, 1.0);

            half4 Frag(Varyings i) : SV_Target
            {
                // the surface maths runs in the TS frame, so the rock's grain lines up with the terrain's rock patches
                float3 o = _TerrainPackOrigin.xyz, wp = float3(i.ws.x + o.x, i.ws.y + o.z, -(i.ws.z + o.y));
                float3 toCam = _WorldSpaceCameraPos - i.ws;
                float3 face = FaceNormal(i.ws), ng = float3(face.x, face.y, -face.z);
                float3 rN; float rR;
                float dist = length(toCam);
                float3 rock = rockSurfaceG(wp, ng, dist, ddx(wp), ddy(wp), rN, rR) * i.color;
                // near-vertical faces stay bare; a fresh cap is brighter and smoother
                float amt = _RockSnow.x, lee = dot(rN.xz, _RockSnow.yz) * 0.18 * amt;
                float cap = smoothstep(lerp(0.74, 0.5, amt), lerp(0.9, 0.72, amt), rN.y + lee + (vnoise(wp * 1.7) - 0.5) * 0.14);
                cap *= smoothstep(0.25, 0.4, rN.y);
                // the day's cap is the terrain's own snow, so a low rock's cap matches the snow round it
                float3 alb = lerp(rock, lerp(snowTone(wp, dist, length(fwidth(wp))), CAP_ALB_FRESH, amt), cap);
                float rough = lerp(rR, lerp(0.55, 0.45, amt), cap);
                float3 nTs = normalize(lerp(rN, ng, cap * 0.7)), n = float3(nTs.x, nTs.y, -nTs.z);

                // the rock sees the sky and the canopy its ground does: the terrain snow's ambient occlusion and forest shade
                float2 pxy = float2(wp.x, -wp.z);
                float3 cov = coverForest(pxy, dist);
                float stand = cov.x * cov.y, aoT = skyVisibility(pxy, dist) * (1.0 - 0.28 * stand);
                float skyLeft = SkyLeft(i.ws, pxy, float3(0.0, 1.0, 0.0), stand);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                float2 share = MountainSnow(i.ws);
                float3 open = sun.color * sun.shadowAttenuation, col = open * share.x, v = normalize(toCam);
                float nlr = dot(n, sun.direction), nl = saturate(nlr), wrapNL = saturate((nlr + WRAP) / (1.0 + WRAP));
                // the cap lit as the terrain's snow: wrap and subsurface in the sun, the cool shade tint in the sky fill
                float3 irr = nl * col + max(wrapNL - nl, 0.0) * cap * SSS * open * share.y;
                float3 fill = SampleSH(n) * (aoT * skyLeft) * SkyTint(cap);
                irr += LampLight(i.ws, n);
                float3 c = alb * (irr * lerp(1.0, aoT, AO_DIRECT) + fill) + PI * col * nl * GGX(n, sun.direction, v, rough);
                return half4(c, 1); // linear light, no fog or haze: the atmosphere pass adds those, as for the terrain
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            Varyings ShadowVert(Attributes v)
            {
                Varyings o = Vert(v);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(o.ws, normalize(o.out_), _LightDirection));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = cs;
                return o;
            }
            half ShadowFrag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma target 4.5
            half DepthFrag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment NormalsFrag
            #pragma target 4.5
            half4 NormalsFrag(Varyings i) : SV_Target { return half4(FaceNormal(i.ws), 0); }
            ENDHLSL
        }
    }
}
