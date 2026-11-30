Shader "ScrapWaves/GameFeel/Overheat Flame Tongue"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            // Tapered, curling flame with an asymmetric secondary lick.
            float Tongue(float2 uv, float tip, float width, float bend)
            {
                float y = uv.y / tip;
                float s = saturate(y);
                float rise = smoothstep(0, .18, s);
                float taper = pow(max(0, 1 - s), .72);
                float halfWidth = width * rise * taper * (.91 + .13 * sin(s * 11));
                float center = .5 + bend * s * s + .035 * sin(s * 9) * rise;
                float side = halfWidth - abs(uv.x - center);
                return min(side, min(y, 1 - y));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv - float2(0, .04);
                float mainTongue = Tongue(uv, .92, .35, .20);
                float fork = Tongue(uv + float2(.12, 0), .65, .21, -.16);
                float outer = max(mainTongue, fork);
                float edge = max(.004, fwidth(outer) * .7);
                float alpha = smoothstep(-edge, edge, outer) * input.color.a;
                float core = smoothstep(-.02, .06, Tongue(uv + float2(.005, -.005), .61, .23, .11));

                half3 body = lerp(half3(1.0, .36, .018), half3(.93, .05, .008), smoothstep(.35, .88, uv.y));
                half3 hot = lerp(half3(1.45, .97, .32), half3(1.18, .53, .035), smoothstep(.10, .64, uv.y));
                return half4(lerp(body, hot, core), alpha);
            }
            ENDHLSL
        }
    }
}
