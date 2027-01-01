Shader "Symbiotix/DonghuaEnergyDissolve"
{
    Properties
    {
        _MainTex ("Main Texture", 2D) = "white" {}
        _NoiseTex ("Noise Texture", 2D) = "white" {}
        [HDR] _Color ("Base HDR Color", Color) = (1, 0.35, 0.05, 1)
        [HDR] _EdgeColor ("Burn Edge HDR Color", Color) = (1, 0.92, 0.4, 1)
        _Dissolve ("Dissolve Amount", Range(0, 1)) = 0.0
        _EdgeWidth ("Burn Edge Width", Range(0.01, 0.3)) = 0.10
        _Intensity ("Intensity", Float) = 2.4
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "DonghuaEnergyDissolvePass"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                half4  color       : COLOR;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _NoiseTex_ST;
                half4  _Color;
                half4  _EdgeColor;
                float  _Dissolve;
                float  _EdgeWidth;
                float  _Intensity;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                half noise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, IN.uv + float2(_Time.y * 0.15, -_Time.y * 0.2)).r;

                half luma = max(tex.r, max(tex.g, tex.b));
                half cut = smoothstep(_Dissolve, _Dissolve + 0.05, noise);
                half edge = smoothstep(_Dissolve, _Dissolve + _EdgeWidth, noise) - smoothstep(_Dissolve + _EdgeWidth, _Dissolve + _EdgeWidth * 1.6, noise);

                half3 rgb = (_Color.rgb * luma * cut + _EdgeColor.rgb * edge * 2.5) * (half)_Intensity;
                half alpha = saturate(luma * cut * _Color.a * IN.color.a);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
