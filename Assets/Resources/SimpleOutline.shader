// Used by OutlinePass when Easy Performant Outline is not installed.
Shader "Hidden/DarkPattern/SimpleOutline"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        float4 _SimpleOutlineColor;
        float4 _SimpleOutlineOffset;

        struct Attributes
        {
            float4 positionOS : POSITION;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            output.positionCS.xy += _SimpleOutlineOffset.xy * output.positionCS.w;
            return output;
        }

        half4 Frag(Varyings input) : SV_Target
        {
            return _SimpleOutlineColor;
        }
        ENDHLSL

        Pass
        {
            Name "Mask"
            ColorMask 0
            Stencil { Ref 128 WriteMask 128 Pass Replace }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "Line"
            Blend SrcAlpha OneMinusSrcAlpha
            Stencil { Ref 128 ReadMask 128 WriteMask 128 Comp NotEqual Pass Replace }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
