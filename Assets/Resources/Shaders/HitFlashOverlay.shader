Shader "Hidden/ProjectScavenger/HitFlashOverlay"
{
    Properties
    {
        _HitFlashIntensity ("Flash Intensity", Range(0, 1)) = 0
        _HitFlashRimColor ("Peak Rim Color", Color) = (1.75, 1.42, 0.95, 1.0)
        _HitFlashWarmColor ("Tail Warm Rim Color", Color) = (1.50, 0.68, 0.22, 1.0)
        _HitFlashBodyColor ("Body Lift Color", Color) = (1.0, 0.92, 0.80, 0.22)
        _HitFlashRimPower ("Rim Power", Range(0.5, 8.0)) = 2.2
        _HitFlashDirWS ("Hit Direction WS", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "HitFlashOverlay"
            Tags { "LightMode" = "HitFlashOverlay" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                half _HitFlashIntensity;
                half4 _HitFlashRimColor;
                half4 _HitFlashWarmColor;
                half4 _HitFlashBodyColor;
                half _HitFlashRimPower;
                half4 _HitFlashDirWS;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = (half3)TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half intensity = saturate(_HitFlashIntensity);
                if (intensity <= 0.001h)
                {
                    return half4(0.0h, 0.0h, 0.0h, 0.0h);
                }

                half3 normalWS = SafeNormalize(input.normalWS);
                half3 viewDirWS = (half3)GetWorldSpaceNormalizeViewDir(input.positionWS);
                half ndotv = saturate(abs(dot(normalWS, viewDirWS)));
                half rim = pow(saturate(1.0h - ndotv * 0.92h), _HitFlashRimPower);

                half dirWeight = 1.0h;
                half dirLenSq = dot(_HitFlashDirWS.xyz, _HitFlashDirWS.xyz);
                if (dirLenSq > 0.001h)
                {
                    half3 hitDir = _HitFlashDirWS.xyz * rsqrt(dirLenSq);
                    half facing = saturate(dot(normalWS, hitDir) * 0.5h + 0.5h);
                    dirWeight = lerp(0.72h, 1.25h, facing);
                }

                half colorMix = smoothstep(0.15h, 0.85h, intensity);
                half3 rimColor = lerp(_HitFlashWarmColor.rgb, _HitFlashRimColor.rgb, colorMix);

                half bodyAlpha = saturate(_HitFlashBodyColor.a) * intensity;
                half3 bodyRgb = _HitFlashBodyColor.rgb * bodyAlpha;
                half3 rimRgb = rimColor * (rim * intensity * dirWeight);

                return half4(bodyRgb + rimRgb, bodyAlpha);
            }
            ENDHLSL
        }
    }
}
