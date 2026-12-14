Shader "ScrapWaves/GameFeel/Guide Objective Beacon"
{
    Properties
    {
        [HDR] _BeaconColor ("Beacon Color", Color) = (.18, 1.3, 1.55, 1)
        _Opacity ("Opacity", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BeaconColor;
                half _Opacity;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS);
                o.uv = i.uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                if (i.uv.y < 0)
                    return half4(lerp(_BeaconColor.rgb, half3(.83, 1, 1), .25), .92 * _Opacity);

                float across = 1 - abs(i.uv.x * 2 - 1);
                float column = smoothstep(0, .9, across);
                float shaftFade = (1 - smoothstep(.34, 1, i.uv.y)) * (.80 + .20 * (1 - i.uv.y));
                float alpha = shaftFade * (.56 * column + .24 * pow(column, 5));
                half3 color = lerp(_BeaconColor.rgb, half3(.9, 1.25, 1.35), pow(column, 4) * (1 - i.uv.y) * .68);
                return half4(color, alpha * _Opacity);
            }
            ENDHLSL
        }
    }
}
