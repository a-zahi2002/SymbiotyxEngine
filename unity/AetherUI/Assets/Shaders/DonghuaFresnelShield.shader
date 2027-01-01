Shader "Symbiotix/DonghuaFresnelShield"
{
    Properties
    {
        _MainTex ("Pattern Texture", 2D) = "white" {}
        [HDR] _Color ("HDR Barrier Color", Color) = (0.18, 0.85, 1.0, 0.85)
        _FresnelPower ("Fresnel Power", Range(0.5, 6.0)) = 2.6
        _PulseSpeed ("Pulse Speed", Float) = 3.0
        _Intensity ("HDR Intensity", Float) = 2.5
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "DonghuaFresnelShieldPass"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS    : TEXCOORD0;
                float3 viewDirWS   : TEXCOORD1;
                float2 uv          : TEXCOORD2;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4  _Color;
                float  _FresnelPower;
                float  _PulseSpeed;
                float  _Intensity;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(posWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceViewDir(posWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 N = normalize(IN.normalWS);
                float3 V = normalize(IN.viewDirWS);
                float ndotv = abs(dot(N, V));
                float fresnel = pow(saturate(1.0 - ndotv), _FresnelPower);

                half4 pat = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(_Time.y * 0.08, _Time.y * 0.05));
                half patLuma = max(pat.r, max(pat.g, pat.b));

                half pulse = 0.85 + 0.25 * sin(_Time.y * _PulseSpeed + IN.uv.y * 12.0);
                half energy = saturate((half)fresnel * 1.35 + patLuma * 0.45) * pulse;

                half3 rgb = _Color.rgb * energy * (half)_Intensity;
                half alpha = saturate(energy * _Color.a);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
