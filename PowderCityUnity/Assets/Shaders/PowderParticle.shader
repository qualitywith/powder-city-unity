// PowderParticle.shader —— 粉末/粉尘粒子材质（URP，双面、软粒子、受光）
// 用于 ParticleSystem 的 Renderer 材质（Quad 或 Mesh）
// 特性：
//   · 软粒子（深度衰减，避免粒子与墙面的硬交线）
//   · 噪声边缘（云絮感）
//   · 受主光照明（SimpleLit 近似，让粉尘有体积光感）
Shader "PowderCity/PowderParticle"
{
    Properties
    {
        _MainTex ("Particle Texture", 2D) = "white" {}
        _NoiseTex ("Noise", 2D) = "gray" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _SoftDistance ("Soft Distance", Float) = 0.6
        _NoiseScale ("Noise Scale", Float) = 1.5
        _NoiseStrength ("Noise Strength", Range(0,1)) = 0.55
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "ParticleForward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex);   SAMPLER(sampler_MainTex);
            TEXTURE2D(_NoiseTex);  SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_CameraDepthTexture); SAMPLER(sampler_CameraDepthTexture);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4  _Color;
                float  _SoftDistance;
                float  _NoiseScale;
                half   _NoiseStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                float  fogFactor  : TEXCOORD1;
                float  eyeDepth   : TEXCOORD2;
                float  sceneDepth : TEXCOORD3;
                float3 normalWS   : TEXCOORD4;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.color = IN.color * _Color;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                OUT.eyeDepth = -TransformWorldToView(posWS).z;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                float4 screenPos = ComputeScreenPos(OUT.positionCS);
                // 采样屏幕深度（soft particles）
                float2 screenUV = screenPos.xy / screenPos.w;
                #if UNITY_REVERSED_Z
                    OUT.sceneDepth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, sampler_CameraDepthTexture, screenUV), _ZBufferParams);
                #else
                    OUT.sceneDepth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, sampler_CameraDepthTexture, screenUV), _ZBufferParams);
                #endif
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                // 基础形状
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                half noise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, IN.uv * _NoiseScale).r;

                // 云絮边缘：噪声削减 alpha
                half shape = tex.a * IN.color.a;
                shape *= lerp(1.0, noise, _NoiseStrength * 0.5);
                // 粒子中心比边缘更实
                half2 c = IN.uv - 0.5;
                shape *= saturate(1.0 - dot(c, c) * 2.5);

                // 软粒子衰减
                float depthDiff = IN.sceneDepth - IN.eyeDepth;
                half soft = saturate(depthDiff / max(0.001, _SoftDistance));

                half alpha = saturate(shape * soft);
                if (alpha < 0.005) discard;

                // 简单的受光：主光方向 + 法线
                Light mainLight = GetMainLight();
                half ndl = saturate(dot(normalize(IN.normalWS), mainLight.direction));
                half3 lit = IN.color.rgb * (0.55 + 0.55 * ndl * mainLight.color);

                lit = MixFog(lit, IN.fogFactor);
                return half4(lit, alpha);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
