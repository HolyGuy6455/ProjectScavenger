Shader "Custom/RectIndicatorProjected"
{
    Properties
    {
        _Width ("Width", Float) = 2.4
        _Length ("Length", Float) = 12.0

        [HDR] _BorderColor ("Border Color", Color) = (1.85, 0.22, 0.14, 0.96)
        _FillColor ("Fill Color", Color) = (1.0, 0.18, 0.12, 0.24)
        _ShadowBackingColor ("Shadow Backing Color", Color) = (0.02, 0.05, 0.09, 0.76)

        _BorderWidth ("Border Width", Float) = 0.055
        _Progress ("Progress", Range(0, 1)) = 0.0
        _LaunchFlash ("Launch Flash", Range(0, 1)) = 0.0
        _ChevronPhase ("Chevron Phase", Float) = 0.0
        _Alpha ("Alpha", Range(0, 1)) = 1.0

        _StencilRef ("Stencil Ref", Int) = 0
        _StencilReadMask ("Stencil Read Mask", Int) = 3
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-10"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }

        Pass
        {
            Name "RectIndicatorProjected"
            Tags { "LightMode" = "UniversalForward" }

            Cull Front
            ZWrite Off
            ZTest Off
            Blend One OneMinusSrcAlpha

            Stencil
            {
                Ref [_StencilRef]
                ReadMask [_StencilReadMask]
                Comp Equal
                Pass Keep
            }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Width;
                float _Length;

                half4 _BorderColor;
                half4 _FillColor;
                half4 _ShadowBackingColor;

                float _BorderWidth;
                float _Progress;
                float _LaunchFlash;
                float _ChevronPhase;
                float _Alpha;

                int _StencilRef;
                int _StencilReadMask;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            float SampleDeviceDepth(float2 uv, out bool isSky)
            {
                float rawDepth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    isSky = (rawDepth <= 1e-5);
                    return rawDepth;
                #else
                    isSky = (rawDepth >= 1.0 - 1e-5);
                    return lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                #endif
            }

            void BlendOver(inout float4 dst, float3 srcRgb, float srcAlpha)
            {
                srcAlpha = saturate(srcAlpha);
                dst.rgb = srcRgb * srcAlpha + dst.rgb * (1.0 - srcAlpha);
                dst.a = srcAlpha + dst.a * (1.0 - srcAlpha);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float alphaScale = saturate(_Alpha);
                if (alphaScale <= 0.001)
                {
                    discard;
                }

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);

                bool isSkyCenter = false;
                float centerDepth = SampleDeviceDepth(screenUV, isSkyCenter);
                if (isSkyCenter)
                {
                    discard;
                }

                float3 worldPos = ComputeWorldSpacePosition(screenUV, centerDepth, UNITY_MATRIX_I_VP);
                float3 localPos = TransformWorldToObject(worldPos);

                // Clip pixels outside the unit projection cube [-0.5, 0.5]^3
                float boundsClip = 0.5 - max(abs(localPos.x), max(abs(localPos.y), abs(localPos.z)));
                clip(boundsClip);

                float heightFade = 1.0 - smoothstep(0.32, 0.50, abs(localPos.y));

                // Reconstruct world normal using silhouette-safe 5-tap depth deltas
                float2 texel = _CameraDepthTexture_TexelSize.xy;
                bool skyL, skyR, skyD, skyU;
                float dL = SampleDeviceDepth(screenUV + float2(-texel.x, 0.0), skyL);
                float dR = SampleDeviceDepth(screenUV + float2(texel.x, 0.0), skyR);
                float dD = SampleDeviceDepth(screenUV + float2(0.0, -texel.y), skyD);
                float dU = SampleDeviceDepth(screenUV + float2(0.0, texel.y), skyU);

                float3 posL = skyL ? worldPos : ComputeWorldSpacePosition(screenUV + float2(-texel.x, 0.0), dL, UNITY_MATRIX_I_VP);
                float3 posR = skyR ? worldPos : ComputeWorldSpacePosition(screenUV + float2(texel.x, 0.0), dR, UNITY_MATRIX_I_VP);
                float3 posD = skyD ? worldPos : ComputeWorldSpacePosition(screenUV + float2(0.0, -texel.y), dD, UNITY_MATRIX_I_VP);
                float3 posU = skyU ? worldPos : ComputeWorldSpacePosition(screenUV + float2(0.0, texel.y), dU, UNITY_MATRIX_I_VP);

                float3 dxL = worldPos - posL;
                float3 dxR = posR - worldPos;
                float3 dyD = worldPos - posD;
                float3 dyU = posU - worldPos;

                float lenL = skyL ? 1e20 : dot(dxL, dxL);
                float lenR = skyR ? 1e20 : dot(dxR, dxR);
                float lenD = skyD ? 1e20 : dot(dyD, dyD);
                float lenU = skyU ? 1e20 : dot(dyU, dyU);

                float3 dPdx = (lenL < lenR) ? dxL : dxR;
                float3 dPdy = (lenD < lenU) ? dyD : dyU;

                float3 normalWS = cross(dPdx, dPdy);
                float nLenSq = dot(normalWS, normalWS);
                normalWS = (nLenSq > 1e-12) ? (normalWS * rsqrt(nLenSq)) : float3(0.0, 1.0, 0.0);

                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(worldPos);
                if (dot(normalWS, viewDirWS) < 0.0)
                {
                    normalWS = -normalWS;
                }

                float slopeFade = smoothstep(0.28, 0.58, normalWS.y);
                float surfaceMask = heightFade * slopeFade;
                if (surfaceMask <= 0.001)
                {
                    discard;
                }

                float width = max(_Width, 0.2);
                float length = max(_Length, 0.5);
                float px = localPos.x * width;
                float pz = (localPos.z + 0.5) * length;
                float u = saturate(localPos.z + 0.5);

                float aa = clamp(max(fwidth(px), fwidth(pz)), 0.003, 0.06);
                float distX = width * 0.5 - abs(px);
                float distZ = min(pz, length - pz);
                float distToEdge = min(distX, distZ);

                float halfBorder = max(_BorderWidth, 0.008) * 0.5;
                float insideRect = smoothstep(-aa, aa, distToEdge);
                float innerMask = smoothstep(halfBorder + 0.02, halfBorder + 0.08, distToEdge);

                float progress = saturate(_Progress);
                float flash = saturate(_LaunchFlash);
                float imminent = max(smoothstep(0.70, 0.98, progress), flash);

                float4 outColor = float4(0.0, 0.0, 0.0, 0.0);
                float4 shadowBacking = (float4)_ShadowBackingColor;
                float3 borderRgb = _BorderColor.rgb * (1.0 + flash * 0.45 + smoothstep(0.75, 1.0, progress) * 0.20);

                // 1. Base danger fill + dark smoked backing
                float rimBand = (1.0 - smoothstep(0.0, 0.26, max(0.0, distToEdge))) * exp(-max(0.0, distToEdge) * 5.0);
                BlendOver(outColor, float3(0.10, 0.03, 0.02), (0.12 + 0.10 * rimBand) * insideRect);
                float fillProfile = lerp(0.55, 1.0, rimBand);
                BlendOver(outColor, _FillColor.rgb, _FillColor.a * fillProfile * insideRect);

                // 2. Forward-filling charge progress bar (u <= _Progress)
                float progressPos = progress * length;
                float progressFillMask = (1.0 - smoothstep(progressPos - aa, progressPos + aa, pz)) * insideRect;
                if (progressFillMask > 0.001)
                {
                    float3 chargedRgb = lerp(_FillColor.rgb, borderRgb, 0.28);
                    BlendOver(outColor, chargedRgb, (0.20 + 0.16 * progress + 0.18 * flash) * progressFillMask);
                }

                float barVisibility = smoothstep(0.01, 0.06, progress) * (1.0 - smoothstep(0.96, 1.0, progress) * (1.0 - flash));
                if (barVisibility > 0.001)
                {
                    float dBar = abs(pz - progressPos);
                    float barHalfW = max(halfBorder * 0.9, 0.022);
                    float barShadow = (1.0 - smoothstep(barHalfW + 0.015 - aa, barHalfW + 0.015 + aa, dBar)) * insideRect * barVisibility;
                    float barStroke = (1.0 - smoothstep(barHalfW - aa, barHalfW + aa, dBar)) * insideRect * barVisibility;
                    float barGlow = exp(-dBar * 12.0) * (1.0 - smoothstep(0.05, 0.26, dBar)) * insideRect * barVisibility * (0.45 + 0.45 * imminent);
                    BlendOver(outColor, shadowBacking.rgb, shadowBacking.a * 0.8 * barShadow);
                    BlendOver(outColor, borderRgb, saturate(barStroke * 0.95 + barGlow));
                }

                // 3. Scrolling forward chevrons (>>>)
                float chevronCoord = (pz - abs(px) * 0.65) / 1.4 - _ChevronPhase;
                float chevronDist = abs(frac(chevronCoord) - 0.5);
                float chevronAA = max(aa / 1.4, 0.004);
                float chevronStroke = (1.0 - smoothstep(0.065 - chevronAA, 0.065 + chevronAA, chevronDist))
                                    * smoothstep(0.08, 0.22, distX)
                                    * innerMask;
                if (chevronStroke > 0.001)
                {
                    float chevronBacking = (1.0 - smoothstep(0.085 - chevronAA, 0.085 + chevronAA, chevronDist))
                                         * smoothstep(0.08, 0.22, distX)
                                         * innerMask;
                    BlendOver(outColor, shadowBacking.rgb, shadowBacking.a * 0.45 * chevronBacking);
                    BlendOver(outColor, borderRgb, (0.42 + 0.28 * progress + 0.25 * flash) * chevronStroke);
                }

                // 4. Crisp rectangular outer border + dark dual-stroke casing
                float absEdge = abs(distToEdge);
                float edgeScope = smoothstep(-aa - 0.03, aa, distToEdge + halfBorder);
                float borderCrisp = (1.0 - smoothstep(halfBorder + 0.014 - aa, halfBorder + 0.014 + aa, absEdge)) * edgeScope;
                float borderSoft = (1.0 - smoothstep(halfBorder + 0.014, halfBorder + 0.042 + aa, absEdge)) * edgeScope;
                float borderShadow = saturate(borderCrisp * 0.95 + borderSoft * 0.28);
                BlendOver(outColor, shadowBacking.rgb, shadowBacking.a * borderShadow);

                if (imminent > 0.001)
                {
                    float glowEnv = exp(-absEdge * 16.0) * (1.0 - smoothstep(0.05, 0.24, absEdge)) * edgeScope * imminent;
                    BlendOver(outColor, borderRgb, glowEnv * 0.55);
                }

                float borderStroke = (1.0 - smoothstep(halfBorder - aa, halfBorder + aa, absEdge)) * edgeScope;
                BlendOver(outColor, borderRgb, _BorderColor.a * borderStroke);

                outColor *= surfaceMask * alphaScale;
                if (outColor.a < 0.002)
                {
                    discard;
                }

                return half4(outColor);
            }
            ENDHLSL
        }
    }
}
