Shader "ProjectScavenger/CloudySkybox"
{
    Properties
    {
        _ZenithColor("Zenith Color", Color) = (0.18, 0.50, 0.92, 1)
        _HorizonColor("Horizon Color", Color) = (0.74, 0.89, 0.98, 1)
        _GroundColor("Ground Color", Color) = (0.80, 0.85, 0.90, 1)
        _CloudLitColor("Cloud Sunlit Color", Color) = (1.0, 0.99, 0.96, 1)
        _CloudShadeColor("Cloud Shade Color", Color) = (0.76, 0.84, 0.94, 1)
        _SunDiscColor("Sun Disc Color", Color) = (1.25, 1.18, 0.98, 1)
        _Exposure("Exposure", Range(0.5, 2.0)) = 1.08
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex VertSky
            #pragma fragment FragSky

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ScavengerCloudNoise.hlsl"

            float4 _ScavengerCloudParams; // x: enabled, y: scale, z: coverageThreshold, w: softness
            float4 _ScavengerCloudAnim;   // xy: windSpeed, zw: animatedPhase

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half4 _CloudLitColor;
                half4 _CloudShadeColor;
                half4 _SunDiscColor;
                half _Exposure;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 viewDir : TEXCOORD0;
            };

            Varyings VertSky(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.viewDir = input.positionOS.xyz;
                return output;
            }

            half4 FragSky(Varyings input) : SV_Target
            {
                float3 dir = normalize(input.viewDir);

                half zenithT = pow(saturate((half)dir.y), 0.58h);
                half3 skyCol = lerp(_HorizonColor.rgb, _ZenithColor.rgb, zenithT);

                float3 sunDir = normalize(_MainLightPosition.xyz);
                half sunCos = saturate((half)dot(dir, sunDir));
                half sunHalo = pow(sunCos, 18.0h) * 0.22h;
                half sunDisc = smoothstep(0.9985h, 0.9995h, sunCos);
                skyCol += _SunDiscColor.rgb * (sunHalo + sunDisc);

                if (dir.y > -0.02)
                {
                    float2 skyUV = dir.xz / max(dir.y + 0.14, 0.06) * 0.95 + _ScavengerCloudAnim.zw * 0.25;
                    float threshold = (_ScavengerCloudParams.x > 0.5) ? _ScavengerCloudParams.z : 0.52;
                    float softness = (_ScavengerCloudParams.x > 0.5) ? max(_ScavengerCloudParams.w, 0.04) : 0.07;

                    float density = SampleWarpedCloudDensity(skyUV);
                    float sunSide = SampleWarpedCloudDensity(skyUV + sunDir.xz * 0.045);

                    half cloudAlpha = (half)smoothstep(threshold - softness * 0.7, threshold + softness * 0.9, density);
                    half cloudShadeMask = (half)smoothstep(-0.08, 0.12, density - sunSide);
                    half3 cloudCol = lerp(_CloudLitColor.rgb, _CloudShadeColor.rgb, cloudShadeMask * 0.75h);

                    half horizonFade = (half)smoothstep(0.01, 0.22, dir.y);
                    skyCol = lerp(skyCol, cloudCol, cloudAlpha * horizonFade * 0.92h);
                }

                half groundMask = (half)smoothstep(0.02, -0.18, dir.y);
                skyCol = lerp(skyCol, _GroundColor.rgb, groundMask);

                return half4(skyCol * _Exposure, 1.0h);
            }
            ENDHLSL
        }
    }
}
