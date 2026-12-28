Shader "Custom/URP/GroundPathFlow"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.5, 0.7, 1, 0.5)
        _HighlightColor ("Highlight Color", Color) = (1, 1, 1, 0.9)
        [HideInInspector] _RecordingTime ("Recording Time", Float) = -1
        _FlowSpeed ("Flow Speed", Float) = 0.5
        _HighlightWidth ("Highlight Width", Range(0.05, 0.5)) = 0.15
        _FadeDistance ("Fade Distance", Float) = 2.0
    }

    SubShader
    {
        Tags
        {
            "RenderType"="Transparent"
            "Queue"="Transparent"
            "RenderPipeline"="UniversalPipeline"
        }

        Pass
        {
            Name "PathFlow"

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _HighlightColor;
                float _FlowSpeed;
                float _RecordingTime;
                float _HighlightWidth;
                float _FadeDistance;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                // Transform position to clip space
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;

                // Pass through UV and vertex color
                output.uv = input.uv;
                output.color = input.color;

                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // Calculate animated highlight position along the path
                float highlightPos = frac((_RecordingTime >= 0 ? _RecordingTime : _Time.y) * _FlowSpeed);

                // Create smooth highlight pulse that travels along the line
                // Using UV.x as the position along the path (0 to 1)
                float distFromHighlight = abs(input.uv.x - highlightPos);

                // Handle wrapping for continuous flow
                distFromHighlight = min(distFromHighlight, 1.0 - distFromHighlight);

                // Smooth falloff for the highlight
                float highlight = smoothstep(_HighlightWidth, 0.0, distFromHighlight);

                // Blend between base color and highlight color
                float4 finalColor = lerp(_BaseColor, _HighlightColor, highlight);

                // Apply vertex color for additional control (can be used for end fading)
                finalColor *= input.color;

                // Soft fade at the ends of the path
                float endFade = smoothstep(0.0, 0.05, input.uv.x) * smoothstep(1.0, 0.95, input.uv.x);
                finalColor.a *= endFade;

                return finalColor;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/InternalErrorShader"
}
