Shader "Hidden/ProjectScavenger/InkOutlineFullScreen"
{
    Properties
    {
        _OutlineColor("Ink Color", Color) = (0.20, 0.21, 0.25, 0.66)
        _OutlineThickness("Thickness (px)", Range(0.5, 3.0)) = 1.15
        _DepthThreshold("Depth Threshold", Range(0.01, 0.5)) = 0.08
        _NormalThreshold("Normal Crease Threshold", Range(0.2, 1.5)) = 1.05
        _NormalWeight("Normal Edge Weight", Range(0.0, 1.0)) = 0.65
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "InkOutlineFullScreen"

            ZWrite Off
            ZTest Always
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragInkOutline

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            float _ScavengerInkOutlineEnabled;

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                half _OutlineThickness;
                half _DepthThreshold;
                half _NormalThreshold;
                half _NormalWeight;
            CBUFFER_END

            bool IsSkyDepth(float rawDepth)
            {
                #if UNITY_REVERSED_Z
                    return rawDepth <= 0.00001;
                #else
                    return rawDepth >= 0.99999;
                #endif
            }

            half4 FragInkOutline(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                if (_ScavengerInkOutlineEnabled < 0.5)
                {
                    return half4(0.0h, 0.0h, 0.0h, 0.0h);
                }

                float2 uv = input.texcoord;
                float2 texel = _CameraDepthTexture_TexelSize.xy * (_OutlineThickness * 0.5);

                float2 uvTL = uv + float2(-texel.x,  texel.y);
                float2 uvBR = uv + float2( texel.x, -texel.y);
                float2 uvTR = uv + float2( texel.x,  texel.y);
                float2 uvBL = uv + float2(-texel.x, -texel.y);

                float rawC  = SampleSceneDepth(uv);
                float rawTL = SampleSceneDepth(uvTL);
                float rawBR = SampleSceneDepth(uvBR);
                float rawTR = SampleSceneDepth(uvTR);
                float rawBL = SampleSceneDepth(uvBL);

                bool skyC  = IsSkyDepth(rawC);
                bool skyTL = IsSkyDepth(rawTL);
                bool skyBR = IsSkyDepth(rawBR);
                bool skyTR = IsSkyDepth(rawTR);
                bool skyBL = IsSkyDepth(rawBL);

                if (skyC && skyTL && skyBR && skyTR && skyBL)
                {
                    return half4(0.0h, 0.0h, 0.0h, 0.0h);
                }

                float eyeC  = LinearEyeDepth(rawC,  _ZBufferParams);
                float eyeTL = LinearEyeDepth(rawTL, _ZBufferParams);
                float eyeBR = LinearEyeDepth(rawBR, _ZBufferParams);
                float eyeTR = LinearEyeDepth(rawTR, _ZBufferParams);
                float eyeBL = LinearEyeDepth(rawBL, _ZBufferParams);

                float3 nC = SampleSceneNormals(uv);
                float3 viewNormal = mul((float3x3)GetWorldToViewMatrix(), nC);
                float grazing = 1.0 + 3.5 * (1.0 - saturate(abs(viewNormal.z)));

                float minD0 = max(min(eyeTL, eyeBR), 0.1);
                float minD1 = max(min(eyeTR, eyeBL), 0.1);
                float dDiff0 = abs(eyeTL - eyeBR) / minD0;
                float dDiff1 = abs(eyeTR - eyeBL) / minD1;
                float depthEdgeRaw = sqrt(dDiff0 * dDiff0 + dDiff1 * dDiff1);
                float depthThresh = max((float)_DepthThreshold * grazing, 0.001);
                half depthEdge = (half)smoothstep(depthThresh * 0.7, depthThresh * 1.45, depthEdgeRaw);

                half normalEdge = 0.0h;
                if (!skyC && !skyTL && !skyBR && !skyTR && !skyBL)
                {
                    float3 nTL = SampleSceneNormals(uvTL);
                    float3 nBR = SampleSceneNormals(uvBR);
                    float3 nTR = SampleSceneNormals(uvTR);
                    float3 nBL = SampleSceneNormals(uvBL);

                    float3 dn0 = nTL - nBR;
                    float3 dn1 = nTR - nBL;
                    float nDiff = sqrt(dot(dn0, dn0) + dot(dn1, dn1));
                    normalEdge = (half)smoothstep((float)_NormalThreshold * 0.8, (float)_NormalThreshold * 1.35, nDiff) * _NormalWeight;
                }

                half edge = max(depthEdge, normalEdge);
                half distFade = (half)(1.0 - smoothstep(45.0, 95.0, eyeC));
                half alpha = saturate(edge * distFade) * _OutlineColor.a;

                return half4(_OutlineColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
