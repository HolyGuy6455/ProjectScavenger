Shader "ProjectScavenger/FlatCharacter"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _EmissionMap("Emission Map", 2D) = "white" {}
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 0)
        _SunTint("Sunlit Tint", Color) = (1.07, 1.03, 0.92, 1)
        _ShadowTint("Shade Tint", Color) = (0.2735849, 0.24610986, 0.2026077, 1)
        _ShadeResponse("Shade Response", Range(0.0, 1.0)) = 0.85
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_EmissionMap);
        SAMPLER(sampler_EmissionMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _EmissionColor;
            half4 _SunTint;
            half4 _ShadowTint;
            half _ShadeResponse;
            half _Cull;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull [_Cull]
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex VertForward
            #pragma fragment FragForward

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ScavengerCloudNoise.hlsl"

            float _ScavengerGlobalOverrideEnabled;
            float _ScavengerIndoorMode;
            half4 _ScavengerSunTint;
            half4 _ScavengerShadowTint;
            float4 _ScavengerCloudParams;
            float4 _ScavengerCloudAnim;
            half _ScavengerCloudStrength;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings VertForward(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = (half)ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 FragForward(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 baseCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                half3 emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb * _EmissionColor.rgb;

                if (_ScavengerGlobalOverrideEnabled < 0.5)
                {
                    return half4(baseCol * _SunTint.rgb + emission, 1.0h);
                }

                if (_ScavengerIndoorMode > 0.5)
                {
                    // Readable dark silhouette base even in unlit corners
                    half3 baseShadeTint = max(_ScavengerShadowTint.rgb * 1.15h, half3(0.28h, 0.32h, 0.40h));
                    float3 rawLight = float3(0.0, 0.0, 0.0);

                    #if defined(_ADDITIONAL_LIGHTS)
                        InputData inputData = (InputData)0;
                        inputData.positionWS = input.positionWS;
                        inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                        uint pixelLightCount = GetAdditionalLightsCount();
                        LIGHT_LOOP_BEGIN(pixelLightCount)
                            Light light = GetAdditionalLight(lightIndex, input.positionWS, half4(1.0h, 1.0h, 1.0h, 1.0h));
                            float att = min(light.distanceAttenuation, 2.5) * (float)light.shadowAttenuation;
                            rawLight += (float3)light.color * att;
                        LIGHT_LOOP_END
                    #endif

                    float lum = dot(rawLight, float3(0.299, 0.587, 0.114));
                    float stepped = smoothstep(0.05, 0.18, lum) * 0.45 + smoothstep(0.40, 0.62, lum) * 0.55;
                    float3 boostF = (lum > 0.0005) ? rawLight * ((stepped * min(lum * 0.55 + 0.65, 1.55)) / max(lum, 0.0005)) : float3(0.0, 0.0, 0.0);
                    boostF = boostF / (1.0 + boostF * 0.35);
                    half3 lightBoost = min((half3)boostF, half3(2.0h, 2.0h, 2.0h));

                    half3 indoorCol = baseCol * (baseShadeTint + lightBoost * _ShadeResponse) + emission;
                    indoorCol = MixFog(indoorCol, input.fogFactor);
                    return half4(indoorCol, 1.0h);
                }

                Light mainLight = GetMainLight();

                half cloudShadow = 0.0h;
                if (_ScavengerCloudParams.x > 0.5)
                {
                    float2 sunProj = input.positionWS.xz - input.positionWS.y * (mainLight.direction.xz / max(abs(mainLight.direction.y), 0.2));
                    float2 cloudUV = sunProj / max(_ScavengerCloudParams.y, 1.0) + _ScavengerCloudAnim.zw;
                    float cloudDensity = SampleWarpedCloudDensity(cloudUV);
                    cloudShadow = (half)smoothstep(_ScavengerCloudParams.z - _ScavengerCloudParams.w, _ScavengerCloudParams.z + _ScavengerCloudParams.w, cloudDensity);
                }

                half buildingLit = 1.0h;
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE) || defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float3 probeBase = input.positionWS + mainLight.direction * 2.2;
                    half s0 = (half)MainLightRealtimeShadow(TransformWorldToShadowCoord(probeBase + float3( 0.45, 0.0,  0.45)));
                    half s1 = (half)MainLightRealtimeShadow(TransformWorldToShadowCoord(probeBase + float3(-0.45, 0.0,  0.45)));
                    half s2 = (half)MainLightRealtimeShadow(TransformWorldToShadowCoord(probeBase + float3( 0.45, 0.0, -0.45)));
                    half s3 = (half)MainLightRealtimeShadow(TransformWorldToShadowCoord(probeBase + float3(-0.45, 0.0, -0.45)));
                    buildingLit = smoothstep(0.15h, 0.85h, (s0 + s1 + s2 + s3) * 0.25h);
                #endif

                half rawLit = buildingLit * (1.0h - cloudShadow * _ScavengerCloudStrength);
                half unitLit = lerp(1.0h, rawLit, _ShadeResponse);

                half3 litCol = baseCol * _ScavengerSunTint.rgb;
                half3 liftedBase = lerp(baseCol, max(baseCol, half3(0.70h, 0.73h, 0.78h)), 0.14h);
                half3 shdCol = liftedBase * _ScavengerShadowTint.rgb;

                half3 finalCol = lerp(shdCol, litCol, unitLit) + emission;
                finalCol = MixFog(finalCol, input.fogFactor);
                return half4(finalCol, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex ShadowPassVert
            #pragma fragment ShadowPassFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowPassVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                return output;
            }

            half4 ShadowPassFrag(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex DepthOnlyVert
            #pragma fragment DepthOnlyFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthOnlyVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half DepthOnlyFrag(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_fragment _ _WRITE_RENDERING_LAYERS

            #if defined(_WRITE_RENDERING_LAYERS)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthNormalsVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));
                return output;
            }

            void DepthNormalsFrag(
                Varyings input,
                out half4 outNormalWS : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                    , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                #if defined(_GBUFFER_NORMALS_OCT)
                    float3 normalWS = normalize(input.normalWS);
                    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                    float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                    half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
                    outNormalWS = half4(packedNormalWS, 0.0h);
                #else
                    float3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                    outNormalWS = half4((half3)normalWS, 0.0h);
                #endif

                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
}
