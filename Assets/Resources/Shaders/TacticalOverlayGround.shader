Shader "Custom/TacticalOverlayGround"
{
    Properties
    {
        _FillColor ("Fill Color", Color) = (0.45, 0.95, 0.45, 0.16)
        _EdgeColor ("Edge Color", Color) = (0.58, 1.0, 0.52, 0.72)
        _EdgeWidth ("Edge Width", Range(0.01, 0.5)) = 0.10
        _HalfAngleRad ("Half Angle Rad", Float) = 1.0472
        _Mode ("Mode (0=Cone, 1=Ring, 2=Ripple)", Float) = 0
        _Alpha ("Alpha", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-9"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }

        Pass
        {
            Name "TacticalOverlayGround"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha

            Stencil
            {
                Ref 0
                ReadMask 2
                Comp Equal
                Pass Keep
            }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FillColor;
                half4 _EdgeColor;
                float _EdgeWidth;
                float _HalfAngleRad;
                float _Mode;
                float _Alpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 localXZ : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.localXZ = input.positionOS.xz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                if (_Alpha <= 0.001) discard;

                if (_Mode < 0.5)
                {
                    float r = length(input.localXZ);
                    float outerDist = (1.0 - input.uv.x) * max(r, 0.05);
                    float fwOuter = max(fwidth(input.uv.x) * max(r, 0.05), 0.005);
                    float outerEdge = 1.0 - smoothstep(max(0.0, _EdgeWidth - fwOuter), _EdgeWidth + fwOuter, outerDist);

                    float sideEdge = 0.0;
                    if (_HalfAngleRad < 3.13)
                    {
                        float ang = atan2(abs(input.localXZ.x), input.localXZ.y);
                        float sideDist = max(0.0, (_HalfAngleRad - ang) * r);
                        sideEdge = 1.0 - smoothstep(max(0.0, _EdgeWidth - fwOuter), _EdgeWidth + fwOuter, sideDist);
                    }

                    float edge = saturate(max(outerEdge, sideEdge));
                    float fillAlpha = _FillColor.a * lerp(1.0, 0.55, saturate(input.uv.x));
                    half4 col = lerp(half4(_FillColor.rgb, fillAlpha), _EdgeColor, edge);
                    col.a *= _Alpha;
                    return col;
                }
                else
                {
                    float d = length(input.uv);
                    if (d > 1.0) discard;

                    float fw = max(fwidth(d) * 1.5, 0.01);
                    float band = (_Mode < 1.5) ? max(0.05, _EdgeWidth) : max(0.14, _EdgeWidth * 1.8);
                    float outerAA = 1.0 - smoothstep(1.0 - fw, 1.0, d);
                    float innerEdge = smoothstep(1.0 - band - fw, 1.0 - band + fw, d);
                    float ring = saturate(outerAA * innerEdge);

                    float innerFill = (_Mode < 1.5) ? _FillColor.a * (1.0 - ring) * (0.25 + 0.75 * d) : 0.0;
                    half3 rgb = lerp(_FillColor.rgb, _EdgeColor.rgb, ring);
                    half a = saturate(ring * _EdgeColor.a + innerFill) * outerAA * _Alpha;
                    return half4(rgb, a);
                }
            }
            ENDHLSL
        }
    }
}
