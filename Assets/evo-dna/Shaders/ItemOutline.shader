
Shader "EvoDNA/ItemOutline"
{
    Properties
    {
        [HDR] _OutlineColor ("Outline Color", Color) = (0.898, 0.929, 0.949, 1)
        _OutlineWidth ("Outline Width (Pixels)", Range(0, 5)) = 1.5
        _OutlineIntensity ("Outline Intensity", Range(0, 2)) = 0.25

        // NEW: Item Highlight
        _OutlineHDRIntensity ("Outline HDR Intensity", Range(1, 5)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
        }

        Pass
        {
            Name "ItemOutline"

            Tags
            {
                "LightMode" = "SRPDefaultUnlit"
            }

            Cull Front
            ZWrite Off
            ZTest LEqual

            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM

            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _OutlineColor;
                float _OutlineWidth;
                float _OutlineIntensity;

                // NEW: Item Highlight
                float _OutlineHDRIntensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;

                float3 positionWS =
                    TransformObjectToWorld(input.positionOS.xyz);

                float3 normalWS =
                    TransformObjectToWorldNormal(input.normalOS);

                float4 positionCS =
                    TransformWorldToHClip(positionWS);

                float4 normalPositionCS =
                    TransformWorldToHClip(positionWS + normalWS);

                float2 screenPosition =
                    positionCS.xy / max(positionCS.w, 0.0001);

                float2 screenNormal =
                    normalPositionCS.xy /
                    max(normalPositionCS.w, 0.0001);

                float2 direction =
                    screenNormal - screenPosition;

                float2 pixelDirection =
                    direction * _ScreenParams.xy;

                float directionLength =
                    max(length(pixelDirection), 0.0001);

                pixelDirection /= directionLength;

                float2 outlineOffset =
                    pixelDirection *
                    _OutlineWidth *
                    2.0 / _ScreenParams.xy;

                positionCS.xy +=
                    outlineOffset * positionCS.w;

                output.positionCS = positionCS;

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 color = _OutlineColor;

                color.rgb *= max(1.0, _OutlineIntensity);

                // NEW: Item Highlight
                color.rgb *= _OutlineHDRIntensity;

                color.a *= saturate(_OutlineIntensity);

                return color;
            }

            ENDHLSL
        }
    }

    FallBack Off
}
