// PowderDissolve.shader —— URP 可破坏建筑外壳材质
// 特性：
//   · 在 _DissolvePoint（物体空间）周围 _DissolveRadius 半径内做"粉末化溶解"：
//     用世界噪声干扰阈值，边缘呈颗粒状消散，不是干净的球面切口
//   · 溶解边缘带白色粉末高光
//   · 支持 NormalMap / Smoothness / Metallic（PBR）
// 配合 C# 的 MaterialPropertyBlock 使用：
//   _DissolvePoint = 命中点(物体空间)，_DissolveRadius = 粉化半径，_DissolveAmount = 累计溶解量
Shader "PowderCity/DissolveLit"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (0.74,0.74,0.72,1)
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1.0
        _Metallic ("Metallic", Range(0,1)) = 0.0
        _Smoothness ("Smoothness", Range(0,1)) = 0.35
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        _DissolveNoise ("Noise Tex", 2D) = "gray" {}
        _NoiseScale ("Noise Scale", Float) = 1.6

        _DissolvePoint ("Dissolve Point (Object Space)", Vector) = (0,0,0,0)
        _DissolveRadius ("Dissolve Radius", Float) = 0.5
        _DissolveAmount ("Dissolve Amount", Range(0,1)) = 0.0
        _EdgeColor ("Powder Edge Color", Color) = (0.95,0.93,0.88,1)
        _EdgeWidth ("Edge Width", Range(0.001,0.3)) = 0.06
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);       SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);       SAMPLER(sampler_BumpMap);
        TEXTURE2D(_OcclusionMap);  SAMPLER(sampler_OcclusionMap);
        TEXTURE2D(_DissolveNoise); SAMPLER(sampler_DissolveNoise);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4  _BaseColor;
            half   _BumpScale;
            half   _Metallic;
            half   _Smoothness;
            float4 _DissolvePoint;
            float  _DissolveRadius;
            float  _DissolveAmount;
            half4  _EdgeColor;
            float  _EdgeWidth;
            float  _NoiseScale;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float4 tangentOS  : TANGENT;
            float2 uv         : TEXCOORD0;
        };

        struct Varyings
        {
            float4 positionCS  : SV_POSITION;
            float2 uv          : TEXCOORD0;
            float3 positionWS  : TEXCOORD1;
            float3 normalWS    : TEXCOORD2;
            float3 tangentWS   : TEXCOORD3;
            float3 bitangentWS : TEXCOORD4;
            float3 positionOS  : TEXCOORD5;
            float  fogFactor   : TEXCOORD6;
        };

        // 单个顶点变换（ShadowCaster / DepthOnly 也会用到）
        float DissolveDistance(float3 posOS)
        {
            return distance(posOS, _DissolvePoint.xyz);
        }
        ENDHLSL

        // ------------------------------------------------------------
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);
                OUT.positionCS = p.positionCS;
                OUT.positionWS = p.positionWS;
                OUT.normalWS = n.normalWS;
                OUT.tangentWS = n.tangentWS;
                OUT.bitangentWS = n.bitangentWS;
                OUT.positionOS = IN.positionOS.xyz;
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogFactor = ComputeFogFactor(p.positionCS.z);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                // ---------- 粉末化溶解 ----------
                if (_DissolveAmount > 0.0001)
                {
                    float d = DissolveDistance(IN.positionOS.xyz);
                    // 世界尺度噪声：让边缘颗粒化
                    float3 np = IN.positionOS.xyz * _NoiseScale;
                    half noise = SAMPLE_TEXTURE2D(_DissolveNoise, sampler_DissolveNoise, np.xy + np.z * 0.37).r;
                    float edge = d - noise * _DissolveRadius * 0.55;
                    float threshold = _DissolveRadius * _DissolveAmount;

                    // 边缘带：溶解阈值附近留一条亮粉末边
                    float edgeBand = threshold - edge;
                    if (edgeBand < 0.0) discard;                       // 已溶解
                    // 噪声挖出孔隙，让边缘不整齐
                    half holes = step(noise * 0.65, _DissolveAmount * 0.6);
                    if (holes < 0.5 && edgeBand < _EdgeWidth * _DissolveRadius * 2.0) discard;
                }

                // ---------- PBR ----------
                half4 albedoTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half3 albedo = albedoTex.rgb * _BaseColor.rgb;

                half4 normalSample = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv);
                half3 normalTS = UnpackNormalScale(normalSample, _BumpScale);
                half3x3 tangentToWorld = half3x3(IN.tangentWS, IN.bitangentWS, IN.normalWS);
                half3 normalWS = normalize(mul(normalTS, tangentToWorld));

                half occ = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, IN.uv).r;

                SurfaceData surface;
                surface.albedo = albedo;
                surface.metallic = _Metallic;
                surface.specular = half3(0,0,0);
                surface.smoothness = _Smoothness;
                surface.normalTS = normalTS;
                surface.emission = half3(0,0,0);
                surface.occlusion = occ;
                surface.alpha = 1.0;
                surface.clearCoatMask = 0.0;
                surface.clearCoatSmoothness = 0.0;

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(IN.positionWS, 1.0), IN.fogFactor);
                inputData.vertexLighting = half3(0,0,0);
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1,1,1,1);

                half4 color = UniversalFragmentPBR(inputData, surface);

                // 溶解边缘的粉末高光
                if (_DissolveAmount > 0.0001)
                {
                    float d = DissolveDistance(IN.positionOS.xyz);
                    float threshold = _DissolveRadius * _DissolveAmount;
                    half band = saturate(1.0 - (threshold - d) / max(0.001, _EdgeWidth * _DissolveRadius * 2.0));
                    color.rgb = lerp(color.rgb, _EdgeColor.rgb, band * 0.85);
                }

                color.rgb = MixFog(color.rgb, IN.fogFactor);
                return half4(color.rgb, 1.0);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex VertShadow
            #pragma fragment FragShadow
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
            };

            ShadowVaryings VertShadow(Attributes IN)
            {
                ShadowVaryings OUT;
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDir = normalize(_LightPosition - positionWS);
            #else
                float3 lightDir = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDir));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                OUT.positionCS = positionCS;
                OUT.positionOS = IN.positionOS.xyz;
                return OUT;
            }

            half4 FragShadow(ShadowVaryings IN) : SV_Target
            {
                // 已溶解的部分不投影
                if (_DissolveAmount > 0.0001)
                {
                    float d = DissolveDistance(IN.positionOS);
                    if (d < _DissolveRadius * _DissolveAmount) discard;
                }
                return 0;
            }
            ENDHLSL
        }

        // ------------------------------------------------------------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex VertDepth
            #pragma fragment FragDepth

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
            };

            DepthVaryings VertDepth(Attributes IN)
            {
                DepthVaryings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.positionOS = IN.positionOS.xyz;
                return OUT;
            }

            half4 FragDepth(DepthVaryings IN) : SV_Target
            {
                if (_DissolveAmount > 0.0001)
                {
                    float d = DissolveDistance(IN.positionOS);
                    if (d < _DissolveRadius * _DissolveAmount) discard;
                }
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
