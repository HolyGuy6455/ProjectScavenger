Shader "Hidden/ProjectScavenger/GroundIndicatorBlockStencil"
{
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "GroundIndicatorBlockStencil"
            ColorMask 0
            ZWrite Off
            ZTest LEqual
            Cull Back

            // Bit 0 (value 1) is reserved by PlayerStencilWrite / PlayerSilhouette.
            // Checking (Ref & ReadMask) == (Stencil & ReadMask) -> (0 == (Stencil & 1)) leaves Bit 0 pixels intact
            // while marking all other excluded opaque actors/walls with Bit 1 (value 2).
            Stencil
            {
                Ref 2
                ReadMask 1
                WriteMask 2
                Comp Equal
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return half4(0, 0, 0, 0);
            }
            ENDHLSL
        }
    }
}
