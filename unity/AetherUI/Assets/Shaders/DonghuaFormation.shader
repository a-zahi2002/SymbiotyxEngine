Shader "Symbiotix/DonghuaFormation"
{
    Properties
    {
        _MainTex ("Formation Texture", 2D) = "white" {}
        _NoiseTex ("Energy Noise", 2D) = "white" {}
        [HDR] _Color ("HDR Element Color", Color) = (1, 0.82, 0.28, 1)
        _Reveal ("Sequential Reveal (0..1)", Range(0, 1)) = 1.0
        _SpinSpeed ("Spin Speed", Float) = 0.6
        _PulseSpeed ("Pulse Speed", Float) = 3.0
        _Intensity ("HDR Intensity", Float) = 2.6
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "DonghuaFormationPass"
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
                float  _Reveal;
                float  _SpinSpeed;
                float  _PulseSpeed;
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
                float2 centered = IN.uv - 0.5;
                float angle = _Time.y * _SpinSpeed;
                float s = sin(angle);
                float c = cos(angle);
                float2 rotUV = float2(centered.x * c - centered.y * s, centered.x * s + centered.y * c) + 0.5;

                // Polar angle 0..1 for sequential rune lighting around the circle
                float polar = (atan2(centered.y, centered.x) + PI) / (2.0 * PI);
                float revealMask = smoothstep(_Reveal, _Reveal - 0.08, polar);
                if (_Reveal >= 0.99) revealMask = 1.0;

                // Circular edge mask so quad corners never show
                float dist = length(centered) * 2.0;
                float circleMask = 1.0 - smoothstep(0.92, 1.0, dist);

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, rotUV);
                half noise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, rotUV * 1.5 + float2(0.0, _Time.y * 0.25)).r;

                half luma = max(tex.r, max(tex.g, tex.b));
                half pulse = 0.82 + 0.28 * sin(_Time.y * _PulseSpeed + dist * 6.0);
                half coreHot = pow(luma, 2.0) * 1.4;

                half3 rgb = (_Color.rgb * luma + half3(1.0, 1.0, 1.0) * coreHot * 0.35) * (0.75 + 0.5 * noise) * pulse * (half)_Intensity;
                half alpha = saturate(luma * (half)revealMask * (half)circleMask * _Color.a * IN.color.a);

                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
