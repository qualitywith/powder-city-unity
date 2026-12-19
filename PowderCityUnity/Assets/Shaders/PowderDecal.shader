// PowderDecal.shader —— 粉末切口 / 粉尘贴花（透明 Quad 贴片版）
// 用法：Quad 网格（DecalPowder.cs 生成），MeshRenderer，透明混合，沿法线偏移 1cm。
// 特性：噪声边缘（颗粒感）、径向渐变、_DecalColor 与 _DecalAlpha 由脚本逐张设置、Billboard 关闭。
Shader "PowderCity/DecalPowder"
{
    Properties
    {
        _BaseMap ("Powder Mask", 2D) = "white" {}
        _NoiseMap ("Noise", 2D) = "gray" {}
        _DecalColor ("Powder Color", Color) = (0.72,0.70,0.66,1)
        _DecalAlpha ("Alpha", Range(0,1)) = 1.0
        _EdgeNoiseScale ("Edge Noise Scale", Float) = 4.0
        _EdgeSoftness ("Edge Softness", Range(0.01,1)) = 0.35
        _RimColor ("Rim Color", Color) = (0.95,0.93,0.88,1)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "DecalQuad"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);  SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NoiseMap); SAMPLER(sampler_NoiseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _DecalColor;
                half   _DecalAlpha;
                float  _EdgeNoiseScale;
                half   _EdgeSoftness;
                half4  _RimColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float  fogFactor  : TEXCOORD1;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float2 c = uv - 0.5;

                // 径向遮罩：中心 1 → 边缘 0
                float radial = saturate(1.0 - dot(c, c) * 4.0);

                // 噪声扰动边缘 → 颗粒状切口
                half n = SAMPLE_TEXTURE2D(_NoiseMap, sampler_NoiseMap, uv * _EdgeNoiseScale).r;
                float mask = radial + (n - 0.5) * _EdgeSoftness * 1.6;
                mask = smoothstep(0.0, _EdgeSoftness * 2.0, mask);

                // 形状贴图（细长条 / 圆点 / 粉斑）
                half baseMask = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).r;

                half alpha = saturate(mask * baseMask) * _DecalAlpha;
                if (alpha < 0.01) discard;

                // 边缘偏亮、中心偏实色
                half rim = saturate(mask * 1.5) * (1.0 - mask);
                half3 col = lerp(_DecalColor.rgb, _RimColor.rgb, rim * 0.6);

                col = MixFog(col, IN.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
