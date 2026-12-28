Shader "Custom/URP/ObjectOutline"
{
    Properties
    {
        _OutlineColor("Outline Color", Color) = (0, 1, 1, 1)
        _OutlineThickness("Outline Thickness", Range(0.0, 0.05)) = 0.01
        _Alpha("Alpha", Range(0,1)) = 1
        [Toggle] _XRay("X-Ray Mode (See Through Walls)", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType"="Transparent"
            "Queue"="Overlay"
            "RenderPipeline"="UniversalPipeline"
        }

        // First pass: Rim outline (only visible around edges, respects depth)
        Pass
        {
            Name "RimOutline"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual    // Respects depth for rim-only effect
            Cull Front      // Draw backfaces only

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            half4 _OutlineColor;
            float _OutlineThickness;
            float _Alpha;
            float _XRay;

            Varyings vert (Attributes IN)
            {
                Varyings OUT;

                // Object -> world
                float3 posWS    = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);

                // Push vertex along normal in world space
                posWS += normalWS * _OutlineThickness;

                // World -> clip
                OUT.positionCS = TransformWorldToHClip(posWS);
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                // Skip this pass if X-Ray mode is enabled
                if (_XRay > 0.5)
                    discard;

                half4 col = _OutlineColor;
                col.a *= _Alpha;
                return col;
            }

            ENDHLSL
        }

        // Second pass: X-Ray outline (visible through walls when enabled)
        Pass
        {
            Name "XRayOutline"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always    // Always visible through walls
            Cull Front      // Draw backfaces only

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            half4 _OutlineColor;
            float _OutlineThickness;
            float _Alpha;
            float _XRay;

            Varyings vert (Attributes IN)
            {
                Varyings OUT;

                // Object -> world
                float3 posWS    = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);

                // Push vertex along normal in world space
                posWS += normalWS * _OutlineThickness;

                // World -> clip
                OUT.positionCS = TransformWorldToHClip(posWS);
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                // Only render if X-Ray mode is enabled
                if (_XRay < 0.5)
                    discard;

                half4 col = _OutlineColor;
                col.a *= _Alpha * 0.5; // Slightly transparent for X-Ray effect
                return col;
            }

            ENDHLSL
        }
    }
}
