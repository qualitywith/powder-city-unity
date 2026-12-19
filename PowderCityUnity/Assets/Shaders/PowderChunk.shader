// PowderChunk.shader —— 预切割碎块材质（与 DissolveLit 类似，但碎块本身要有"边缘粉末感"）
// 简化版：直接用 URP/Lit + 这个 shader 的"棱角粉末化"：
//   · 根据物体空间位置噪声 + 顶点法线朝外程度，让碎块边缘呈现发白的粉末边
//   · 支持法线贴图 / 光滑度
Shader "PowderCity/ChunkLit"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (0.74,0.74,0.72,1)
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1.0
        _Metallic ("Metallic", Range(0,1)) = 0.0
        _Smoothness ("Smoothness", Range(0,1)) = 0.35
        _PowderNoise ("Noise", 2D) = "gray" {}
        _PowderEdgeColor ("Powder Edge Color", Color) = (0.90,0.88,0.84,1)
        _PowderEdgeWidth ("Powder Edge Width", Range(0,0.4)) = 0.12
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);     SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);     SAMPLER(sampler_BumpMap);
            TEXTURE2D(_PowderNoise); SAMPLER(sampler_PowderNoise);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half   _BumpScale;
                half   _Metallic;
                half   _Smoothness;
                half4  _PowderEdgeColor;
                float  _PowderEdgeWidth;
            CBUFFER_END

            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float4 tangentOS:TANGENT; float2 uv:TEXCOORD0; };
            struct Varyings  { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; float3 positionWS:TEXCOORD1; float3 normalWS:TEXCOORD2; float3 tangentWS:TEXCOORD3; float3 bitangentWS:TEXCOORD4; float3 positionOS:TEXCOORD5; float fogFactor:TEXCOORD6; };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);
                OUT.positionCS = p.positionCS; OUT.positionWS = p.positionWS;
                OUT.normalWS = n.normalWS; OUT.tangentWS = n.tangentWS; OUT.bitangentWS = n.bitangentWS;
                OUT.positionOS = IN.positionOS.xyz;
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogFactor = ComputeFogFactor(p.positionCS.z);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                half4 albedoTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half3 albedo = albedoTex.rgb * _BaseColor.rgb;

                // 碎块边缘的"未打磨粉末感"：用物体空间噪声 + 边缘衰减
                half noise = SAMPLE_TEXTURE2D(_PowderNoise, sampler_PowderNoise, IN.positionOS.xy * 2.1 + IN.positionOS.zz * 0.7).r;
                half edge = saturate((noise - (1.0 - _PowderEdgeWidth)) / max(0.001, _PowderEdgeWidth));
                albedo = lerp(albedo, _PowderEdgeColor.rgb, edge * 0.8);

                half4 normalSample = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv);
                half3 normalTS = UnpackNormalScale(normalSample, _BumpScale);
                half3x3 t2w = half3x3(IN.tangentWS, IN.bitangentWS, IN.normalWS);
                half3 normalWS = normalize(mul(normalTS, t2w));

                SurfaceData surface;
                surface.albedo = albedo;
                surface.metallic = _Metallic;
                surface.specular = half3(0,0,0);
                surface.smoothness = _Smoothness;
                surface.normalTS = normalTS;
                surface.emission = half3(0,0,0);
                surface.occlusion = 1.0;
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
                color.rgb = MixFog(color.rgb, IN.fogFactor);
                return half4(color.rgb, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex VertS
            #pragma fragment FragS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct V2 { float4 positionCS:SV_POSITION; };
            V2 VertS(Attributes IN)
            {
                V2 O;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(IN.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, _LightDirection));
                O.positionCS = cs;
                return O;
            }
            half4 FragS(V2 IN) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
