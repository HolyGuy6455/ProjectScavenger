Shader "ProjectScavenger/UI/WorldHealthBarMinimal"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(Geometry)]
        _RectSize ("Rect Size (px)", Vector) = (128, 22, 0, 0)
        _BarSize ("Bar Size (px)", Vector) = (114, 8.5, 0, 0)
        _CornerRadius ("Corner Radius (px)", Range(0, 12)) = 2.0
        _FrontOffset ("Front Bar Offset (px)", Vector) = (-1.5, 1.6, 0, 0)
        _BackplateOffset ("Backplate Offset (px)", Vector) = (1.7, -1.9, 0, 0)

        [Header(Palette)]
        _BackplateColor ("Backplate Color", Color) = (0.055, 0.070, 0.102, 0.96)
        _FillColor ("Fill Color", Color) = (1.0, 0.354, 0.477, 1.0)
        _TrailColor ("Trail Color", Color) = (1.0, 0.961, 0.902, 0.95)
        _TickColor ("Tick Color", Color) = (0.06, 0.075, 0.105, 0.72)

        [Header(Runtime State)]
        _FillAmount ("Fill Amount", Range(0, 1)) = 1.0
        _TrailAmount ("Trail Amount", Range(0, 1)) = 1.0
        _SegmentCount ("Segment Count", Float) = 4.0
        _MajorStep ("Major Tick Step", Float) = 4.0
        _FlashAmount ("Hit Flash Amount", Range(0, 1)) = 0.0
        _PulseAmount ("Low HP Pulse Amount", Range(0, 1)) = 0.0

        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float4 _ClipRect;
            float4 _MainTex_ST;

            float4 _RectSize;
            float4 _BarSize;
            float _CornerRadius;
            float4 _FrontOffset;
            float4 _BackplateOffset;

            fixed4 _BackplateColor;
            fixed4 _FillColor;
            fixed4 _TrailColor;
            fixed4 _TickColor;

            float _FillAmount;
            float _TrailAmount;
            float _SegmentCount;
            float _MajorStep;
            float _FlashAmount;
            float _PulseAmount;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color * _Color;
                return OUT;
            }

            float SdRoundedBox(float2 p, float2 halfSize, float radius)
            {
                radius = min(radius, min(halfSize.x, halfSize.y));
                float2 q = abs(p) - halfSize + radius;
                return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - radius;
            }

            float4 AlphaOver(float4 fg, float4 bg)
            {
                float outA = fg.a + bg.a * (1.0 - fg.a);
                float3 outRGB = (outA > 1e-5)
                    ? (fg.rgb * fg.a + bg.rgb * bg.a * (1.0 - fg.a)) / outA
                    : float3(0.0, 0.0, 0.0);
                return float4(outRGB, outA);
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 rectSize = max(_RectSize.xy, float2(4.0, 4.0));
                float2 barSize = min(max(_BarSize.xy, float2(4.0, 4.0)), rectSize);

                // Pixel coordinates centered at the middle of the rect (Y-up).
                float2 p = (IN.texcoord.xy - 0.5) * rectSize;
                float aa = clamp(max(fwidth(p.x), fwidth(p.y)), 0.55, 1.75);

                float2 barHalf = barSize * 0.5;
                float r = clamp(_CornerRadius, 0.0, min(barHalf.x, barHalf.y));
                float flash = saturate(_FlashAmount);

                // Layer 1: Solid dark offset backplate (100% max-HP reference + hard drop-plate).
                float2 bp = p - _BackplateOffset.xy;
                float dBack = SdRoundedBox(bp, barHalf, r);
                float backMask = 1.0 - smoothstep(-aa * 0.5, aa * 0.5, dBack);
                float3 backRGB = lerp(_BackplateColor.rgb, float3(1.0, 0.96, 0.92), flash * 0.22);
                float4 backCol = float4(backRGB, _BackplateColor.a * backMask);

                // Layer 2: Borderless active front bar with NO empty track rectangle.
                float2 fp = p - _FrontOffset.xy;
                float dFront = SdRoundedBox(fp, barHalf, r);
                float frontMask = 1.0 - smoothstep(-aa * 0.5, aa * 0.5, dFront);

                float barWidth = max(barHalf.x * 2.0, 1e-4);
                float u = saturate((fp.x + barHalf.x) / barWidth);
                float v = saturate((fp.y + barHalf.y) / max(barHalf.y * 2.0, 1e-4));
                float topDist = barHalf.y - fp.y;

                // Start completely transparent so depleted HP reveals the backplate cleanly.
                float4 frontCol = float4(0.0, 0.0, 0.0, 0.0);

                // Delayed damage trail (straight right edge cut).
                float trailAmt = saturate(max(_TrailAmount, _FillAmount));
                float trailEndX = -barHalf.x + trailAmt * barWidth;
                float trailCutMask = (1.0 - smoothstep(-aa * 0.5, aa * 0.5, fp.x - trailEndX)) * step(0.001, trailAmt);
                frontCol = AlphaOver(float4(_TrailColor.rgb, _TrailColor.a * trailCutMask), frontCol);

                // Main health fill with flat-modern vertical sheen and crisp leading edge.
                float fillAmt = saturate(_FillAmount);
                float fillEndX = -barHalf.x + fillAmt * barWidth;
                float fillCutMask = (1.0 - smoothstep(-aa * 0.5, aa * 0.5, fp.x - fillEndX)) * step(0.001, fillAmt);

                float sheen = lerp(0.90, 1.06, v);
                float topHighlight = (1.0 - smoothstep(0.0, 1.25, topDist)) * 0.08;
                float3 fillRGB = saturate(_FillColor.rgb * sheen + topHighlight);

                // Low-HP pulse lift.
                float3 pulseLift = saturate(fillRGB * 1.24 + float3(0.18, 0.05, 0.05));
                fillRGB = lerp(fillRGB, pulseLift, saturate(_PulseAmount) * 0.65);

                // 1px leading edge highlight when partially filled.
                float edgeDist = abs(fp.x - fillEndX);
                float partialMask = smoothstep(0.008, 0.025, fillAmt) * (1.0 - smoothstep(0.985, 0.998, fillAmt));
                float leadingEdge = (1.0 - smoothstep(0.0, 1.15, edgeDist)) * partialMask;
                fillRGB = lerp(fillRGB, float3(1.0, 1.0, 1.0), leadingEdge * 0.35);

                frontCol = AlphaOver(float4(fillRGB, _FillColor.a * fillCutMask), frontCol);

                // Dynamic HP segment ticks drawn only on active fill/trail pixels.
                float activePresence = max(fillCutMask, trailCutMask);
                if (_SegmentCount > 1.01 && activePresence > 0.001)
                {
                    float segPos = u * _SegmentCount;
                    float nearestIdx = round(segPos);
                    if (nearestIdx > 0.5 && nearestIdx < _SegmentCount - 0.5)
                    {
                        float tickPixelDist = abs(segPos - nearestIdx) * barWidth / _SegmentCount;
                        float majorStep = max(_MajorStep, 1.0);
                        float modVal = fmod(nearestIdx, majorStep);
                        bool isMajor = (modVal < 0.01 || abs(modVal - majorStep) < 0.01);

                        float tickHalfW = isMajor ? 0.72 : 0.45;
                        float tickMask = 1.0 - smoothstep(tickHalfW - aa * 0.35, tickHalfW + aa * 0.35, tickPixelDist);
                        float tickStrength = (isMajor ? _TickColor.a : _TickColor.a * 0.74) * activePresence;
                        frontCol.rgb = lerp(frontCol.rgb, _TickColor.rgb, tickMask * tickStrength);
                    }
                }

                // Hit flash over active front bar.
                frontCol.rgb = lerp(frontCol.rgb, float3(1.0, 1.0, 1.0), flash * 0.75 * saturate(frontCol.a));
                frontCol.a *= frontMask;

                float4 finalCol = AlphaOver(frontCol, backCol);

                // Respect CanvasGroup / vertex alpha without tinting backplate/trail RGB.
                finalCol.a *= IN.color.a;

                #ifdef UNITY_UI_CLIP_RECT
                finalCol.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(finalCol.a - 0.001);
                #endif

                return finalCol;
            }
            ENDCG
        }
    }
}
