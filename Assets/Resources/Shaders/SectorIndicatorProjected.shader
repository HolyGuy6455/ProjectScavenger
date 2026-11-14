Shader "Custom/SectorIndicatorProjected"
{
    Properties
    {
        _Radius ("Radius", Float) = 5.0
        _SectorAngle ("Sector Angle", Float) = 60.0
        _InnerRadius ("Inner Radius", Float) = 0.48
        _LockBlend ("Lock Blend", Range(0, 1)) = 0.0

        _IdleBorderColor ("Idle Border Color", Color) = (0.80, 0.95, 1.0, 0.80)
        _IdleFillColor ("Idle Fill Color", Color) = (0.65, 0.90, 1.0, 0.055)

        [HDR] _LockedBorderColor ("Locked Border Color", Color) = (1.55, 0.62, 0.14, 0.92)
        [HDR] _LockedGlowColor ("Locked Glow Color", Color) = (1.25, 0.45, 0.08, 0.34)
        _LockedFillColor ("Locked Fill Color", Color) = (1.0, 0.62, 0.25, 0.065)

        _ShadowBackingColor ("Shadow Backing Color", Color) = (0.03, 0.07, 0.11, 0.28)

        [HDR] _TargetLineColor ("Target Line Color", Color) = (1.45, 0.10, 0.12, 0.95)
        _TargetAngleRad ("Target Angle Rad", Float) = 0.0
        _TargetDistance ("Target Distance", Float) = 0.0
        _TargetLineAlpha ("Target Line Alpha", Range(0, 1)) = 0.0

        _BorderWidth ("Border Width", Float) = 0.028
        _RangeStep ("Range Step", Float) = 2.0
        _DashPeriod ("Dash Period", Float) = 0.28
        _FireProgress ("Fire Progress", Float) = -1.0
        _LaunchFlash ("Launch Flash", Range(0, 1)) = 0.0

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
            Name "SectorIndicatorProjected"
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
                float _Radius;
                float _SectorAngle;
                float _InnerRadius;
                float _LockBlend;

                half4 _IdleBorderColor;
                half4 _IdleFillColor;

                half4 _LockedBorderColor;
                half4 _LockedGlowColor;
                half4 _LockedFillColor;

                half4 _ShadowBackingColor;

                half4 _TargetLineColor;
                float _TargetAngleRad;
                float _TargetDistance;
                float _TargetLineAlpha;

                float _BorderWidth;
                float _RangeStep;
                float _DashPeriod;
                float _FireProgress;
                float _LaunchFlash;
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

                float radius = max(_Radius, 0.05);
                float2 planar = localPos.xz * (2.0 * radius);
                float dist = length(planar);
                float aa = clamp(fwidth(dist), 0.003, 0.06);

                bool isCircle = (_SectorAngle >= 359.0);
                float innerR = isCircle ? 0.0 : min(_InnerRadius, radius * 0.28);
                float theta = atan2(planar.x, planar.y);
                float absTheta = abs(theta);
                float halfAngleRad = radians(clamp(_SectorAngle, 1.0, 360.0) * 0.5);

                // Exact distance to the side boundary segment (from innerR to radius)
                float2 cs = float2(sin(halfAngleRad), cos(halfAngleRad));
                float2 q = float2(abs(planar.x), planar.y);
                float2 segA = cs * innerR;
                float2 segB = cs * radius;
                float2 ab = segB - segA;
                float tSeg = saturate(dot(q - segA, ab) / max(dot(ab, ab), 1e-5));
                float distToSideSeg = length(q - (segA + ab * tSeg));

                float signedAngularOut = isCircle ? -10.0 : ((absTheta <= halfAngleRad) ? -distToSideSeg : distToSideSeg);
                float insideAngle = isCircle ? 1.0 : (1.0 - smoothstep(-aa, aa, signedAngularOut));
                float radialInnerMask = isCircle ? 1.0 : smoothstep(innerR - aa, innerR + aa, dist);
                float radialOuterMask = 1.0 - smoothstep(radius - aa, radius + aa, dist);
                float insideSector = insideAngle * radialInnerMask * radialOuterMask;

                bool hasFireTimer = isCircle && (_FireProgress >= 0.0);
                float fireP = saturate(_FireProgress);
                float imminent = hasFireTimer ? smoothstep(0.70, 0.96, fireP) : 0.0;
                float flashBoost = isCircle ? saturate(_LaunchFlash) : 0.0;
                float effectiveLock = saturate(max(_LockBlend, max(imminent, flashBoost * 0.85)));

                float4 outColor = float4(0.0, 0.0, 0.0, 0.0);

                // ------------------------------------------------------------------
                // Layer A: Subtle Interior Radial Gradient Fill
                // ------------------------------------------------------------------
                float u = saturate((dist - innerR) / max(radius - innerR, 0.05));
                float fillGrad = lerp(0.14, 1.0, pow(u, 1.65)) + exp(-max(0.0, radius - dist) * 10.0) * 0.35;
                float4 fillColor = lerp((float4)_IdleFillColor, (float4)_LockedFillColor, effectiveLock);
                BlendOver(outColor, fillColor.rgb, fillColor.a * fillGrad * insideSector);

                // Shared border / tick colors
                float4 borderColor = lerp((float4)_IdleBorderColor, (float4)_LockedBorderColor, effectiveLock);
                float4 shadowBacking = (float4)_ShadowBackingColor;

                // ------------------------------------------------------------------
                // Layer B: Protractor Angle Ticks & Distance Scale Rings
                // ------------------------------------------------------------------
                float detailFade = smoothstep(0.65, 1.35, radius);
                float tickAlpha = 0.0;
                float ringAlpha = 0.0;

                if (detailFade > 0.001)
                {
                    float deg = degrees(absTheta);
                    float halfAngleDeg = degrees(halfAngleRad);

                    // 5-degree minor ticks along the outer rim (skip right next to side borders)
                    float nearest5 = round(deg / 5.0) * 5.0;
                    float arcDist5 = radians(abs(deg - nearest5)) * dist;
                    float minorRadial = smoothstep(radius - 0.12 - aa, radius - 0.12 + aa, dist)
                                      * (1.0 - smoothstep(radius - 0.010 - aa, radius - 0.010 + aa, dist));
                    float minorEdgeClear = isCircle ? 1.0 : smoothstep(1.8, 3.2, abs(nearest5 - halfAngleDeg));
                    float minorTick = (1.0 - smoothstep(0.008 - aa, 0.008 + aa, arcDist5)) * minorRadial * minorEdgeClear;

                    // 15-degree major ticks along the outer rim (plus accented 0-deg center tick)
                    float nearest15 = round(deg / 15.0) * 15.0;
                    float arcDist15 = radians(abs(deg - nearest15)) * dist;
                    float majorRadial = smoothstep(radius - 0.20 - aa, radius - 0.20 + aa, dist)
                                      * (1.0 - smoothstep(radius - 0.010 - aa, radius - 0.010 + aa, dist));
                    float majorEdgeClear = isCircle ? 1.0 : smoothstep(2.0, 4.5, abs(nearest15 - halfAngleDeg));
                    float centerBoost = (nearest15 < 0.5) ? 1.25 : 1.0;
                    float majorTick = (1.0 - smoothstep(0.0105 - aa, 0.0105 + aa, arcDist15)) * majorRadial * majorEdgeClear;

                    tickAlpha = max(minorTick * 0.38, majorTick * 0.64 * centerBoost) * insideSector * detailFade;

                    // Concentric world-meter range rings every _RangeStep (default 2m)
                    float stepM = max(_RangeStep, 0.5);
                    float nearestRing = round(dist / stepM) * stepM;
                    float validRing = step(innerR + 0.35, nearestRing) * step(nearestRing, radius - 0.32);
                    float ringDist = abs(dist - nearestRing);
                    float ringLine = (1.0 - smoothstep(0.0105 - aa, 0.0105 + aa, ringDist)) * validRing;
                    float centerEmphasis = lerp(0.32, 0.45, exp(-absTheta * 3.0));
                    ringAlpha = ringLine * centerEmphasis * insideSector * detailFade;
                }

                // Circle mode center impact crosshair + delicate inner ring
                float reticleAlpha = 0.0;
                float reticleR = min(0.18, radius * 0.16);
                if (isCircle)
                {
                    float reticleRing = 1.0 - smoothstep(0.011 - aa, 0.011 + aa, abs(dist - reticleR));
                    float crossLineX = (1.0 - smoothstep(0.009 - aa, 0.009 + aa, abs(planar.x))) * (1.0 - smoothstep(reticleR * 1.45 - aa, reticleR * 1.45 + aa, abs(planar.y)));
                    float crossLineY = (1.0 - smoothstep(0.009 - aa, 0.009 + aa, abs(planar.y))) * (1.0 - smoothstep(reticleR * 1.45 - aa, reticleR * 1.45 + aa, abs(planar.x)));
                    float centerGap = smoothstep(reticleR * 0.35 - aa, reticleR * 0.35 + aa, dist);
                    float reticleWeight = lerp(0.65, 0.80, hasFireTimer ? 1.0 : 0.0);
                    reticleAlpha = max(reticleRing * reticleWeight, max(crossLineX, crossLineY) * centerGap * 0.55);
                }

                // Circle mode center-converging grenade countdown timing ring + imminent fire glow
                float timingR = lerp(radius, reticleR, fireP);
                float dTiming = abs(dist - timingR);
                float timingHalfW = max(_BorderWidth * 0.46, 0.012);
                float timingSpawn = smoothstep(0.0, 0.035, fireP);

                float timingCore = 0.0;
                float timingWake = 0.0;
                float timingShadow = 0.0;
                float timingRingGlow = 0.0;
                float bullseyeGlow = 0.0;

                if (hasFireTimer)
                {
                    float timingStroke = 1.0 - smoothstep(timingHalfW - aa, timingHalfW + aa, dTiming);

                    // 4 cardinal compass pips aligned with center crosshair axes
                    float axisDist = min(abs(planar.x), abs(planar.y));
                    float pipAlong = 1.0 - smoothstep(0.038 - aa, 0.038 + aa, dTiming);
                    float pipWidth = 1.0 - smoothstep(0.009 - aa, 0.009 + aa, axisDist);
                    float pipMask = pipAlong * pipWidth * step(reticleR * 0.6, dist);

                    timingCore = max(timingStroke, pipMask * 0.90) * insideSector * timingSpawn;

                    // Subtle trailing feather on the outer side only (dist > timingR) to convey inward motion
                    float outerDelta = dist - timingR;
                    float wakeWidth = clamp((radius - reticleR) * 0.085, 0.06, 0.22);
                    timingWake = step(0.0, outerDelta)
                               * (1.0 - smoothstep(0.0, wakeWidth, outerDelta))
                               * exp(-outerDelta * (16.0 / max(wakeWidth, 0.06)))
                               * smoothstep(0.02, 0.12, fireP)
                               * insideSector;

                    timingShadow = (1.0 - smoothstep(timingHalfW + 0.003, timingHalfW + 0.030 + aa, dTiming))
                                 * insideSector * timingSpawn * 0.85;

                    // Imminent orange glow around shrinking ring
                    float ringGlowStrength = lerp(0.10, 1.15, imminent) * timingSpawn;
                    timingRingGlow = exp(-dTiming * 22.0) * (1.0 - smoothstep(0.04, 0.22, dTiming)) * insideSector * ringGlowStrength;
                }

                if (isCircle && (imminent > 0.001 || flashBoost > 0.001))
                {
                    float dReticle = abs(dist - reticleR);
                    float centerGlowAmt = saturate(max(imminent * smoothstep(0.72, 1.0, fireP), flashBoost));
                    bullseyeGlow = exp(-dReticle * 20.0) * (1.0 - smoothstep(0.05, 0.24, dReticle)) * insideSector * centerGlowAmt * 0.95;
                }

                float detailMask = saturate(max(tickAlpha, max(ringAlpha, reticleAlpha)));

                // ------------------------------------------------------------------
                // Layer C: Outer Dashed Arc, Corner Brackets, Side Rays & Inner Arc
                // ------------------------------------------------------------------
                float dOuter = abs(dist - radius);
                float dInner = abs(dist - innerR);
                float halfBorder = max(_BorderWidth, 0.005) * 0.5;

                // Symmetric integer-count dashes along outer arc (zero seam at +-180 deg)
                float arcSpan = isCircle ? TWO_PI : (2.0 * halfAngleRad);
                float dashPeriods = max(4.0, round((arcSpan * radius) / max(_DashPeriod, 0.08)));
                float dashWave = cos(absTheta * (dashPeriods / max(arcSpan * 0.5, 1e-4)) * PI);
                float dashPattern = lerp(0.18, 1.0, smoothstep(-0.14, 0.14, dashWave));

                // Solid corner caps on the outer ends of the sector arc
                float cornerCapAngle = min(radians(4.5), halfAngleRad * 0.25);
                float cornerCap = isCircle ? 0.0 : smoothstep(halfAngleRad - cornerCapAngle - radians(1.0), halfAngleRad - cornerCapAngle * 0.35, absTheta);
                float outerDashMask = max(dashPattern, cornerCap);

                float outerArcMask = (1.0 - smoothstep(halfBorder - aa, halfBorder + aa, dOuter)) * insideAngle * outerDashMask;
                float sideRayMask = isCircle ? 0.0 : (1.0 - smoothstep(halfBorder - aa, halfBorder + aa, distToSideSeg));
                float innerArcMask = (!isCircle && innerR > 0.05)
                    ? (1.0 - smoothstep(halfBorder * 0.72 - aa, halfBorder * 0.72 + aa, dInner)) * insideAngle * 0.74
                    : 0.0;

                // Distance to primary silhouette border (for backing shadow & orange lock-on glow)
                float outerArcDistClamped = (absTheta <= halfAngleRad) ? dOuter : length(q - segB);
                float minBorderDist = isCircle ? dOuter : min(outerArcDistClamped, distToSideSeg);

                // Micro-contrast dark backing halo behind borders & reticle/ticks for bright concrete legibility
                float sideShadow = isCircle ? 0.0 : (1.0 - smoothstep(halfBorder + 0.004, halfBorder + 0.034 + aa, distToSideSeg));
                float outerShadow = (1.0 - smoothstep(halfBorder + 0.004, halfBorder + 0.034 + aa, outerArcDistClamped)) * outerDashMask;
                float borderShadow = max(sideShadow, outerShadow);
                float innerShadow = (!isCircle && innerR > 0.05) ? (1.0 - smoothstep(halfBorder * 0.72, halfBorder * 0.72 + 0.024 + aa, dInner)) * insideAngle * 0.65 : 0.0;
                float totalShadow = saturate(max(max(max(borderShadow, innerShadow), detailMask * 0.75), timingShadow));
                BlendOver(outColor, shadowBacking.rgb, shadowBacking.a * totalShadow);

                // Protractor ticks, rings, and circle reticle
                BlendOver(outColor, borderColor.rgb, borderColor.a * detailMask);

                // Warm orange lock-on / imminent-fire glow halo around outer rim & side borders (visible without Bloom)
                if (effectiveLock > 0.001)
                {
                    float glowExtent = 1.0 - smoothstep(0.06, 0.26, minBorderDist);
                    float glowEnvelope = exp(-minBorderDist * 18.0) * glowExtent * effectiveLock * (1.0 + flashBoost * 0.30);
                    BlendOver(outColor, _LockedGlowColor.rgb, _LockedGlowColor.a * glowEnvelope);
                }

                float innerGlowEnvelope = max(timingRingGlow, bullseyeGlow);
                if (innerGlowEnvelope > 0.001)
                {
                    BlendOver(outColor, _LockedGlowColor.rgb, saturate(_LockedGlowColor.a * innerGlowEnvelope));
                }

                // Crisp primary border strokes
                float primaryStroke = saturate(max(max(outerArcMask, sideRayMask), innerArcMask));
                BlendOver(outColor, borderColor.rgb, borderColor.a * primaryStroke);

                // Converging grenade timing ring wake and crisp stroke
                if (hasFireTimer)
                {
                    float3 calmRgb = lerp(_IdleBorderColor.rgb, float3(1.0, 0.96, 0.90), 0.25);
                    float4 calmTimingColor = float4(calmRgb, max(_IdleBorderColor.a, 0.88));
                    float imminentSurge = lerp(1.0, 1.22, smoothstep(0.82, 1.0, fireP));
                    float4 hotTimingColor = float4(_LockedBorderColor.rgb * imminentSurge, max(_LockedBorderColor.a, 0.95));
                    float4 timingColor = lerp(calmTimingColor, hotTimingColor, smoothstep(0.62, 0.92, fireP));

                    float wakeAlpha = lerp(0.13, 0.22, imminent) * timingWake;
                    BlendOver(outColor, timingColor.rgb, wakeAlpha);
                    BlendOver(outColor, timingColor.rgb, timingColor.a * timingCore);
                }

                // ------------------------------------------------------------------
                // Layer D: Fading Red Target Direction Pointer Ray
                // ------------------------------------------------------------------
                if (!isCircle && _TargetLineAlpha > 0.001)
                {
                    float2 targetDir = float2(sin(_TargetAngleRad), cos(_TargetAngleRad));
                    float along = dot(planar, targetDir);
                    float perp = abs(planar.x * targetDir.y - planar.y * targetDir.x);

                    float rStart = innerR + 0.012;
                    float stopBeforeEnemy = max(rStart + 0.25, _TargetDistance - 0.55);
                    float rEnd = min(stopBeforeEnemy, min(_TargetDistance * 0.68, min(radius * 0.84, innerR + 3.0)));

                    float tRay = saturate((along - rStart) / max(rEnd - rStart, 0.05));
                    float halfW = lerp(0.018, 0.008, tRay);

                    float rayCore = (1.0 - smoothstep(halfW - aa, halfW + aa, perp))
                                  * smoothstep(rStart - aa, rStart + aa * 2.0, along)
                                  * (1.0 - smoothstep(rEnd - aa, rEnd + aa, along));
                    float rayFade = smoothstep(0.0, 0.05, tRay) * pow(1.0 - tRay, 1.35);

                    float rayHalo = exp(-perp * 48.0) * (1.0 - smoothstep(0.018, 0.09, perp))
                                  * smoothstep(rStart - 0.02, rStart + 0.05, along)
                                  * (1.0 - smoothstep(rEnd - 0.15, rEnd + 0.05, along))
                                  * pow(1.0 - tRay, 1.75) * 0.26;

                    // Tiny crisp anchor pip at the inner protractor edge pointing at the target
                    float pipDist = length(planar - targetDir * (innerR + 0.02));
                    float pipMask = 1.0 - smoothstep(0.028 - aa, 0.028 + aa, pipDist);

                    float pointerIntensity = saturate(max(rayCore * rayFade + rayHalo, pipMask * 0.92)) * _TargetLineAlpha;
                    if (pointerIntensity > 0.001)
                    {
                        float shadowUnderRay = saturate((1.0 - smoothstep(0.016, 0.048, perp))
                                             * smoothstep(rStart - 0.02, rStart + 0.05, along)
                                             * (1.0 - smoothstep(rEnd - 0.10, rEnd + 0.02, along))
                                             * pow(1.0 - tRay, 1.35)) * _TargetLineAlpha;
                        BlendOver(outColor, shadowBacking.rgb, shadowBacking.a * 0.75 * shadowUnderRay);
                        BlendOver(outColor, _TargetLineColor.rgb, _TargetLineColor.a * pointerIntensity);
                    }
                }

                outColor *= surfaceMask;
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
