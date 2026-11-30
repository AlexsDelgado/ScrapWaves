Shader "ScrapWaves/GameFeel/Chaser Charge Lane"
{
    Properties { _Progress("Windup", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Progress;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float x = abs(input.uv.x * 2.0 - 1.0);
                float y = input.uv.y;
                float edge = max(step(0.94, x), max(step(y, 0.018), step(0.982, y)));
                float filled = step(y, _Progress);
                float fromTip = _Progress - y;
                float arrow = step(0.001, _Progress) * step(0, fromTip)
                    * step(fromTip, 0.12) * step(x, fromTip / 0.12 * 0.87);
                float3 color = lerp(float3(0.93, 0.13, 0.055), float3(0.38, 0.008, 0.018), arrow);
                float alpha = max(0.10 + filled * 0.17, max(edge * 0.68, arrow * 0.92));
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
